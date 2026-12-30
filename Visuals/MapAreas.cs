using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using Overseer.Base;
using UnityEngine;
using UnityEngine.UI;

namespace Overseer.Visuals;

/// <summary>
/// Shows how far each Overseer reaches on the map and the minimap. The game only sends what is near the player, so the
/// character remembers the Overseers it knows: the ones it built, and the ones it has been to and has access to. Nothing is
/// asked from the server, so nobody finds a base through the map that they haven't been to.
/// Once a second it goes over the few Overseers that are loaded; the circles only move when the game moves its map pins.
/// </summary>
internal static class MapAreas
{
    private const float TickSeconds = 1f;
    private const float Near = 60f; // everything this close is loaded, with room for the extensions around an Overseer
    private const int GoneAfter = 10; // looks without finding it before an Overseer is forgotten
    private const int LowerAfter = 5; // and before a lower level counts: extensions can load after their Overseer

    /// <summary>An Overseer this character knows.</summary>
    private sealed class Known
    {
        public Vector3 At;
        public int Tier;
        public int Doubts; // looks in a row that found less than what is remembered
        public bool Seen; // loaded right now
    }

    private static readonly List<Known> known = new();
    private static Player? knownBy;
    private static string key = "";
    private static float nextTick;
    private static int seenConfig = -1, version;

    /// <summary>The circle is still being drawn, a few rows each frame.</summary>
    internal static bool Busy => circle == null && known.Count > 0;

    /// <summary>A few times a second: a time check.</summary>
    public static void Tick(Player player)
    {
        if (circle == null && known.Count > 0) DrawCircle(8); // ready by the time the map wants it
        if (Time.time < nextTick && ReferenceEquals(player, knownBy)) return;
        nextTick = Time.time + TickSeconds;
        if (ZNet.instance == null) return;

        bool redraw = seenConfig != Overseer.ConfigVersion; // ranges and the switches are settings
        seenConfig = Overseer.ConfigVersion;
        if (!ReferenceEquals(player, knownBy))
        {
            Load(player);
            redraw = true;
        }

        // Wards can load after what they protect.
        if (Access.Ready && Look(player))
        {
            Save(player);
            redraw = true;
        }

        if (!redraw) return;
        version++;
        if (Minimap.instance != null) Minimap.instance.m_pinUpdateRequired = true;
    }

    /// <summary>Compares what is remembered with the Overseers that are loaded. True when something changed.</summary>
    private static bool Look(Player player)
    {
        bool changed = false;
        Vector3 me = player.transform.position;
        foreach (Known k in known) k.Seen = false;

        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid) continue;
            Vector3 at = totem.transform.position;
            Known? k = At(at);
            if (!Access.Mine(at))
            {
                if (k != null) changed |= known.Remove(k); // taken off its ward
                continue;
            }

            int tier = totem.Tier;
            if (k == null)
            {
                if (totem.Builder != player.GetPlayerID() && !totem.Contains(me)) continue; // only seen from outside
                known.Add(new Known { At = at, Tier = tier, Seen = true });
                changed = true;
                continue;
            }

            k.Seen = true;
            if (tier == k.Tier)
            {
                k.Doubts = 0;
            }
            else if (tier > k.Tier || (IsNear(me, at) && ++k.Doubts >= LowerAfter))
            {
                k.Tier = tier;
                k.Doubts = 0;
                changed = true;
            }
        }

        for (int i = known.Count - 1; i >= 0; i--)
        {
            Known k = known[i];
            if (k.Seen) continue;
            if (!IsNear(me, k.At))
            {
                k.Doubts = 0;
            }
            else if (++k.Doubts >= GoneAfter)
            {
                known.RemoveAt(i); // standing where it was, and it isn't there any more
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>An Overseer this character knows, for the list of bases.</summary>
    internal struct Base
    {
        public Vector3 At;
        public int Tier;
    }

    /// <summary>The Overseers this character knows. A new list every time.</summary>
    internal static List<Base> Bases(Player player)
    {
        var list = new List<Base>();
        if (!ReferenceEquals(player, knownBy)) return list;
        foreach (Known k in known) list.Add(new Base { At = k.At, Tier = k.Tier });
        return list;
    }

    private static Known? At(Vector3 point)
    {
        foreach (Known k in known)
        {
            if ((k.At - point).sqrMagnitude < 1f) return k;
        }

        return null;
    }

    // The height counts too: a dungeon lies far above its entrance, and what is below isn't loaded in there.
    private static bool IsNear(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < Near * Near;

    // ---------------------------------------------------------------- saved with the character, for each world

    private static void Load(Player player)
    {
        knownBy = player;
        known.Clear();
        key = "overseer_map_" + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture);
        if (!player.m_customData.TryGetValue(key, out string text)) return;
        foreach (string entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] v = entry.Split(',');
            if (v.Length == 4 && Number(v[0], out float x) && Number(v[1], out float y) && Number(v[2], out float z) && Number(v[3], out float tier))
            {
                known.Add(new Known { At = new Vector3(x, y, z), Tier = Mathf.Clamp((int)tier, 1, Tiers.Max) });
            }
        }
    }

    private static bool Number(string text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static void Save(Player player)
    {
        if (known.Count == 0)
        {
            player.m_customData.Remove(key);
            return;
        }

        var sb = new StringBuilder();
        foreach (Known k in known)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.0},{3};", k.At.x, k.At.y, k.At.z, k.Tier);
        }

        player.m_customData[key] = sb.ToString();
    }

    // ---------------------------------------------------------------- drawing

    private static readonly Color AreaColor = new(0.55f, 1f, 0.45f, 0.9f); // as the ring around the base
    private const float IconSize = 28f;

    private static Texture2D? circle;
    private static Layer? large, small;

    /// <summary>
    /// The circles on one of the two maps. Not map pins: the game hides a pin once its middle is off the map, and the
    /// edge of a base is what matters here. They are cut off at the map's border instead.
    /// </summary>
    private sealed class Layer
    {
        private readonly RawImage map;
        private readonly GameObject root;
        private readonly bool icons;
        private readonly List<(RectTransform circle, RectTransform? icon)> marks = new();

        public Layer(RawImage map, bool icons)
        {
            this.map = map;
            this.icons = icons;
            root = new GameObject("OverseerAreas", typeof(RectTransform), typeof(RectMask2D)) { layer = map.gameObject.layer };
            var rt = (RectTransform)root.transform;
            rt.SetParent(map.rectTransform, false);
            rt.SetAsFirstSibling(); // under the pins and the player's arrow
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            root.SetActive(false);
        }

        public bool Alive => root != null && map != null;

        public void Hide()
        {
            if (root.activeSelf) root.SetActive(false);
            drawnVersion = -1;
        }

        private Rect drawnUv, drawnRect; // as it was drawn the last time
        private int drawnVersion = -1;

        public void Draw(Minimap game)
        {
            Rect uv = map.uvRect, rect = map.rectTransform.rect;
            if (drawnVersion == version && uv == drawnUv && rect == drawnRect) return; // the pins changed, not the map
            drawnVersion = version;
            drawnUv = uv;
            drawnRect = rect;
            float world = game.m_pixelSize * game.m_textureSize; // metres across the whole map
            int used = 0;
            foreach (Known k in known)
            {
                game.WorldToMapPoint(k.At, out float mx, out float my);
                float diameter = 2f * Tiers.Radius(k.Tier) / world;
                float x = (mx - uv.xMin) / uv.width * rect.width, y = (my - uv.yMin) / uv.height * rect.height;
                float w = diameter / uv.width * rect.width, h = diameter / uv.height * rect.height;
                float reachX = Mathf.Max(w, IconSize) * 0.5f, reachY = Mathf.Max(h, IconSize) * 0.5f;
                if (x + reachX < 0f || x - reachX > rect.width || y + reachY < 0f || y - reachY > rect.height) continue;

                if (used == marks.Count) marks.Add(NewMark());
                (RectTransform area, RectTransform? icon) = marks[used++];
                if (!area.gameObject.activeSelf) area.gameObject.SetActive(true);
                area.anchoredPosition = new Vector2(x, y);
                area.sizeDelta = new Vector2(w, h);
                if (icon == null) continue;
                if (!icon.gameObject.activeSelf) icon.gameObject.SetActive(true);
                icon.anchoredPosition = new Vector2(x, y);
            }

            for (int i = used; i < marks.Count; i++)
            {
                if (!marks[i].circle.gameObject.activeSelf) break; // the rest are off already
                marks[i].circle.gameObject.SetActive(false);
                if (marks[i].icon is { } icon) icon.gameObject.SetActive(false);
            }

            if (root.activeSelf != used > 0) root.SetActive(used > 0);
        }

        private (RectTransform, RectTransform?) NewMark()
        {
            RawImage area = Child<RawImage>("area");
            area.texture = Circle();
            area.color = AreaColor;
            if (!icons || TotemPrefab.Icon is not { } sprite) return (area.rectTransform, null);
            Image icon = Child<Image>("icon");
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.rectTransform.sizeDelta = new Vector2(IconSize, IconSize);
            return (area.rectTransform, icon.rectTransform);
        }

        private T Child<T>(string name) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = root.layer };
            go.transform.SetParent(root.transform, false);
            T graphic = go.AddComponent<T>();
            graphic.raycastTarget = false; // clicks go to the map
            graphic.rectTransform.anchorMin = graphic.rectTransform.anchorMax = Vector2.zero;
            return graphic;
        }
    }

    /// <summary>A faint disc with a clear edge. Made once, a few rows each frame unless it is needed right now.</summary>
    private static Texture2D Circle()
    {
        if (circle == null) DrawCircle(CircleSize);
        return circle!;
    }

    private const int CircleSize = 256;
    private static Color32[]? pixels;
    private static int drawnRows;

    private static void DrawCircle(int rows)
    {
        const int size = CircleSize;
        const float half = size / 2f, edge = half - 2f, line = 4f;
        pixels ??= new Color32[size * size];
        int end = Mathf.Min(size, drawnRows + rows);
        for (int y = drawnRows; y < end; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half, dy = y + 0.5f - half, d = Mathf.Sqrt(dx * dx + dy * dy);
                float inside = Mathf.Clamp01(edge - d + 0.5f), ring = Mathf.Clamp01(d - (edge - line) + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * inside * Mathf.Lerp(0.16f, 1f, ring)));
            }
        }

        drawnRows = end;
        if (end < size) return;
        circle = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "OverseerArea", wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave };
        circle.SetPixels32(pixels);
        circle.Apply(true, true);
        pixels = null;
        drawnRows = 0;
    }

    /// <summary>Whenever the game places its pins again: the map moved, was zoomed or opened, or something on it changed.</summary>
    [HarmonyPatch(typeof(Minimap), nameof(Minimap.UpdatePins))]
    private static class DrawWithPins
    {
        private static void Postfix(Minimap __instance)
        {
            // In a world without a map the game shows neither, and the mode stays None.
            if (__instance.m_mode == Minimap.MapMode.None) return;
            bool open = __instance.m_mode == Minimap.MapMode.Large;
            ref Layer? layer = ref open ? ref large : ref small;
            if (layer is { Alive: false }) layer = null; // from the world before
            bool show = Overseer.modEnabled.Value && (open ? Overseer.areasOnMap.Value : Overseer.areasOnMinimap.Value) &&
                        known.Count > 0 && ReferenceEquals(knownBy, Player.m_localPlayer);
            if (!show)
            {
                layer?.Hide();
                return;
            }

            layer ??= new Layer(open ? __instance.m_mapImageLarge : __instance.m_mapImageSmall, open);
            layer.Draw(__instance);
        }
    }
}
