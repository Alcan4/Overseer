using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The Deep North's snow on the ground. With the Frost Heart, minions shovel it off the base patch by patch, nearest to
/// the Overseer first, and it stays gone: each shovelled point carries a mark in the terrain's own save data, so no
/// new snow settles there, not after loading either. Tilled fields and growing crops keep theirs. Minions also wade through what
/// is left and tread it down.
/// The game rebuilds and saves a whole piece of terrain for every shovelful. Here only the changed points are written, shown at most a few
/// times a second, and saved every few seconds, packed on another thread.
/// </summary>
internal static class SnowGround
{
    public const float Deep = 2f; // metres of snow at a full mask, as the game has it
    private const float Cell = 6f; // metres, one patch
    private const float Rim = 4f; // metres over which it slopes up at the edge of the base
    private const float Little = 0.08f; // not worth a shovel
    private const float Heaped = 0.3f; // this much more than falls here: a tilled field, or somebody wanted it
    private const float CropRoom = 1.3f;
    private const float Mark = 2f / 255f; // in the mask's alpha: nothing there shows it, and it survives other paint
    private const int Enough = 3; // points with snow that make a patch worth going to
    private const double BudgetMs = 0.2;
    private const float SaveAfter = 5f, SaveAfterShared = 25f; // other players' PCs rebuild the ground after each save
    private const float ShowEvery = 0.15f;

    private sealed class Search
    {
        public readonly List<Vector2Int> Cells = new();
        public Vector3 At;
        public float Radius, Rest;
        public int Next;
        public bool Any;
    }

    private sealed class Changed
    {
        public bool Show;
        public float Since;
        public Task<byte[]>? Packing;
        public uint Revision;
    }

    private static readonly Dictionary<OverseerTotem, Search> searches = new();
    private static readonly HashSet<Vector2Int> sent = new();
    private static readonly Dictionary<Vector2Int, float> noWay = new(); // patches nobody can get to, and until when
    private static readonly Dictionary<TerrainComp, Changed> changed = new();
    private static readonly List<Heightmap> maps = new();
    private static readonly Collider[] near = new Collider[64];
    private static readonly List<Vector3> crops = new();
    private static readonly Stopwatch watch = new();
    private static int cropMask;
    private static int turn;
    private static float nextShow, saveWait = -1f;

    // ---------------------------------------------------------------- finding work

    /// <summary>Per frame: nothing, or a fraction of a millisecond of looking for snow, showing or saving what changed.</summary>
    public static void Tick()
    {
        if (changed.Count > 0) Keep();
        if (Registry.Totems.Count == 0 || Time.frameCount % 5 != 0) return;
        turn = (turn + 1) % Registry.Totems.Count;
        OverseerTotem? totem = null;
        int at = 0;
        foreach (OverseerTotem t in Registry.Totems) if (at++ == turn) totem = t;
        if (totem == null || !Automation.Runs(totem, Automation.JobSnow) || !Access.Ready) return;
        Search s = Of(totem);
        if (Time.time < s.Rest || sent.Count >= Greylings.Home(totem)) return;

        watch.Restart();
        while (s.Next < s.Cells.Count && sent.Count < Greylings.Home(totem) && watch.Elapsed.TotalMilliseconds < BudgetMs) Look(totem, s, s.Cells[s.Next++]);
        if (s.Next < s.Cells.Count) return;
        s.Next = 0;
        s.Rest = Time.time + (s.Any ? 60f : 600f); // then again: more may have loaded, or somebody took down a field
        s.Any = false;
    }

    private static readonly List<float> distances = new();

    private static Search Of(OverseerTotem totem)
    {
        if (!searches.TryGetValue(totem, out Search? s))
        {
            if (searches.Count >= 8) searches.Clear();
            searches[totem] = s = new Search();
        }

        Vector3 at = totem.transform.position;
        float r = totem.Radius;
        if (s.Cells.Count > 0 && Mathf.Approximately(s.Radius, r) && s.At == at) return s;
        s.At = at;
        s.Radius = r;
        s.Rest = 0f;
        s.Next = 0;
        s.Cells.Clear();
        distances.Clear();
        Vector2Int from = CellAt(at - new Vector3(r, 0f, r)), to = CellAt(at + new Vector3(r, 0f, r));
        for (int x = from.x; x <= to.x; x++)
        {
            for (int z = from.y; z <= to.y; z++)
            {
                var c = new Vector2Int(x, z);
                float far = Flat(Middle(c) - at);
                if (far >= r + Cell * 0.5f) continue;
                s.Cells.Add(c);
                distances.Add(far);
            }
        }

        Vector2Int[] cells = s.Cells.ToArray();
        Array.Sort(distances.ToArray(), cells);
        s.Cells.Clear();
        s.Cells.AddRange(cells);
        return s;
    }

    private static Vector2Int CellAt(Vector3 p) => new(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

    private static Vector3 Middle(Vector2Int c) => new((c.x + 0.5f) * Cell, 0f, (c.y + 0.5f) * Cell);

    private static float Flat(Vector3 d) => Mathf.Sqrt(d.x * d.x + d.z * d.z);

    private static void Look(OverseerTotem totem, Search search, Vector2Int cell)
    {
        if (sent.Contains(cell) || (noWay.TryGetValue(cell, out float until) && Time.time < until)) return;
        Vector3 at = Middle(cell);
        Heightmap map = Heightmap.FindHeightmap(at);
        if (map == null || map.IsDistantLod || map.GetBiome(at) != Heightmap.Biome.DeepNorth || !ZoneSystem.instance.IsZoneLoaded(ZoneSystem.GetZone(at))) return;
        search.Any = true;
        if (!Work(totem, cell, 0f, false)) return;
        if (!totem.Keeps(at) || !Access.May(totem, at) || !map.GetWorldHeight(at, out float height) || height < ZoneSystem.instance.m_waterLevel) return;
        at.y = height;
        sent.Add(cell);
        Greylings.Send(Greylings.Make(totem, Automation.JobSnow, Shovel(), Text.T(Automation.JobVerb[Automation.JobSnow]), at, at,
            () => totem.AutoOn(Automation.JobSnow) && Work(totem, cell, 0f, false),
            () =>
            {
                sent.Remove(cell);
                if (!totem.AutoOn(Automation.JobSnow) || !Work(totem, cell, 1f, true)) return;
                Puff(at);
                BaseLog.Did(totem, Automation.JobSnow, "$ov_snow_patches", 1, at);
                Automation.Done(totem)[Automation.JobSnow]++;
            },
            () => sent.Remove(cell)));
    }

    /// <summary>A minion found no way there: left alone for a while.</summary>
    public static void NoWay(Vector3 at)
    {
        if (noWay.Count > 1000) noWay.Clear();
        noWay[CellAt(at)] = Time.time + 900f;
    }

    // ---------------------------------------------------------------- shovelling

    /// <summary>One stroke before the last: part of the patch's snow goes.</summary>
    public static void Stroke(OverseerTotem totem, Vector3 at)
    {
        if (Work(totem, CellAt(at), 0.45f, true)) Puff(at);
    }

    /// <summary>
    /// Goes over the points of one patch that have snow to clear. Digging takes this part of it away; otherwise it only
    /// says whether there is enough to be worth it.
    /// </summary>
    private static bool Work(OverseerTotem totem, Vector2Int cell, float part, bool dig)
    {
        if (totem == null || !totem.Valid) return false;
        Vector3 home = totem.transform.position, middle = Middle(cell);
        float radius = totem.Radius, x0 = cell.x * Cell, z0 = cell.y * Cell;
        maps.Clear();
        Heightmap.FindHeightmap(middle, Cell * 0.5f + 1f, maps);
        bool lookedForCrops = false;
        int n = 0;
        foreach (Heightmap map in maps)
        {
            if (map.IsDistantLod || map.m_buildData == null || map.m_paintMask == null) continue;
            TerrainComp? comp = TerrainComp.FindTerrainCompiler(map.transform.position);
            if (comp != null && (!comp.m_initialized || !Handover.Ours(comp.m_nview))) continue;
            Color[] falls = map.m_buildData.m_baseMask;
            int side = map.m_width + 1;
            // The points inside the patch. Those on a seam belong to both pieces of terrain and get the same on each.
            Vector3 first = map.VertexMaskToWorld(0, 0);
            int fromX = Mathf.Max(0, Mathf.CeilToInt((x0 - first.x) / map.m_scale - 0.001f));
            int toX = Mathf.Min(side - 1, Mathf.CeilToInt((x0 + Cell - first.x) / map.m_scale - 0.001f) - 1);
            int fromZ = Mathf.Max(0, Mathf.CeilToInt((z0 - first.z) / map.m_scale - 0.001f));
            int toZ = Mathf.Min(side - 1, Mathf.CeilToInt((z0 + Cell - first.z) / map.m_scale - 0.001f) - 1);
            for (int z = fromZ; z <= toZ; z++)
            {
                for (int x = fromX; x <= toX; x++)
                {
                    int i = z * side + x;
                    float natural = falls[i].g;
                    if (natural < Little || falls[i].a > 0.02f) continue; // other ground
                    float now = map.m_paintMask.GetPixel(x, z).g;
                    if (now > natural + Heaped) continue;
                    var at = new Vector3(first.x + x * map.m_scale, 0f, first.z + z * map.m_scale);
                    float goal = natural * Mathf.Clamp01((Flat(at - home) - (radius - Rim)) / Rim);
                    if (now <= goal + (dig ? 0.005f : Little)) continue;
                    if (!lookedForCrops)
                    {
                        lookedForCrops = true;
                        FindCrops(middle, Cell * 0.75f + CropRoom);
                    }

                    if (NextToCrop(at)) continue;
                    n++;
                    if (!dig)
                    {
                        if (n >= Enough) return true;
                        continue;
                    }

                    if (comp == null)
                    {
                        // The saved one may still be loading. A second one next to it would leave the ground without its levelling.
                        if (!ZNetScene.instance.IsAreaReady(map.transform.position)) return false;
                        comp = map.GetAndCreateTerrainCompiler();
                    }

                    if (comp == null || !comp.m_initialized) break;
                    Lower(map, comp, x, z, i, Mathf.Lerp(now, goal, part), true);
                }
            }
        }

        return dig && n > 0;
    }

    private static void Lower(Heightmap map, TerrainComp comp, int x, int z, int i, float to, bool stays)
    {
        Color c = comp.m_modifiedPaint[i] ? comp.m_paintMask[i] : map.m_paintMask.GetPixel(x, z);
        c.g = to;
        if (stays) c.a = Mark;
        comp.m_paintMask[i] = c;
        comp.m_modifiedPaint[i] = true;
        comp.m_snowSettled[i] = stays || Marked(c.a);
        map.m_paintMask.SetPixel(x, z, c);
        if (!changed.TryGetValue(comp, out Changed? was)) changed[comp] = was = new Changed { Since = Time.time };
        was.Show = true;
        if (was.Since < 0f) was.Since = Time.time;
    }

    private static bool Marked(float a) => a is > 1.5f / 255f and < 2.5f / 255f;

    /// <summary>No new snow on what was shovelled.</summary>
    public static void Settle(TerrainComp comp)
    {
        Color[] paint = comp.m_paintMask;
        bool[] settled = comp.m_snowSettled;
        if (paint == null || settled == null) return;
        for (int i = 0; i < paint.Length; i++) if (Marked(paint[i].a)) settled[i] = true;
    }

    /// <summary>What was planted here, crops that need tilled ground and ripe ones: they are grown in the snow.</summary>
    private static void FindCrops(Vector3 middle, float radius)
    {
        crops.Clear();
        if (cropMask == 0) cropMask = LayerMask.GetMask("piece", "piece_nonsolid", "item", "Default_small");
        if (!ZoneSystem.instance.GetGroundHeight(middle, out float height)) return;
        middle.y = height;
        int n = Physics.OverlapSphereNonAlloc(middle, radius, near, cropMask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            if (near[i].GetComponentInParent<Plant>() is { } plant && plant != null)
            {
                if (plant.m_needCultivatedGround) crops.Add(plant.transform.position);
            }
            else if (near[i].GetComponentInParent<Pickable>() is { } ripe && ripe != null && Registry.IsCrop(ripe))
            {
                crops.Add(ripe.transform.position);
            }
        }
    }

    private static bool NextToCrop(Vector3 at)
    {
        foreach (Vector3 c in crops) if (Mathf.Abs(c.x - at.x) < CropRoom && Mathf.Abs(c.z - at.z) < CropRoom) return true;
        return false;
    }

    // ---------------------------------------------------------------- minions in the snow

    /// <summary>Metres of snow on this ground.</summary>
    public static float Depth(Heightmap map, Vector3 at) =>
        map.m_paintMask != null && map.GetBiome(at) == Heightmap.Biome.DeepNorth ? map.GetCultivationMask(at) * Deep : 0f;

    /// <summary>A footprint: the point it stands on goes down by half. Not in fields, and only on ground this PC runs.</summary>
    public static void Tread(Heightmap map, Vector3 at)
    {
        if (map.m_buildData == null || map.IsDistantLod) return;
        TerrainComp comp = TerrainComp.FindTerrainCompiler(map.transform.position);
        if (comp == null || !comp.m_initialized || !comp.m_nview.Live() || !comp.m_nview.IsOwner()) return;
        map.WorldToVertexMask(at, out int x, out int z);
        // Not on the seams, which the piece of terrain next to this one has too.
        if (x < 1 || z < 1 || x >= map.m_width || z >= map.m_width) return;
        int i = z * (map.m_width + 1) + x;
        Color falls = map.m_buildData.m_baseMask[i];
        float now = map.m_paintMask.GetPixel(x, z).g;
        if (falls.a > 0.02f || now < 0.15f || now > falls.g + 0.05f) return;
        FindCrops(at, CropRoom);
        if (crops.Count == 0) Lower(map, comp, x, z, i, Mathf.Max(0.1f, now * 0.5f), false);
    }

    private static float nextPuff;

    /// <summary>The game's own flying snow, for players close enough to see it.</summary>
    private static void Puff(Vector3 at)
    {
        Player p = Player.m_localPlayer;
        if (p == null || Time.time < nextPuff || (p.transform.position - at).sqrMagnitude > 40f * 40f) return;
        nextPuff = Time.time + 0.3f;
        p.m_snowShovelEffect.Create(at + Vector3.up * 0.2f, Quaternion.identity);
    }

    // ---------------------------------------------------------------- the shovel

    private static ObjectDB? known;
    private static string shovel = "";
    private static int shovelHash;

    /// <summary>The game's tool that is best at this, or the hoe: its shared name.</summary>
    private static string Shovel()
    {
        ObjectDB db = ObjectDB.instance;
        if (db == null || known == db) return shovel;
        known = db;
        GameObject? tool = null;
        foreach (GameObject go in db.m_items)
        {
            if (go == null || go.GetComponent<ItemDrop>() is not { } drop) continue;
            ItemDrop.ItemData.SharedData shared = drop.m_itemData.m_shared;
            if (shared.m_attack is not { m_snowShovelStrong: true } || shared.m_icons is not { Length: > 0 }) continue;
            tool = go;
            break;
        }

        if (tool == null) tool = db.GetItemPrefab("Hoe");
        shovel = tool != null ? tool.GetComponent<ItemDrop>().Shared() : "";
        shovelHash = CarriedItem.HashOf(shovel);
        return shovel;
    }

    public static bool IsShovel(int item)
    {
        if (item == 0) return false;
        Shovel();
        return item == shovelHash;
    }

    // ---------------------------------------------------------------- showing and saving it

    private static readonly List<TerrainComp> done = new();

    private static void Keep()
    {
        bool shown = Time.time < nextShow;
        float wait = ZNet.instance != null && ZNet.instance.GetNrOfPlayers() > 1 ? SaveAfterShared : SaveAfter;
        foreach (KeyValuePair<TerrainComp, Changed> kv in changed)
        {
            TerrainComp comp = kv.Key;
            Changed c = kv.Value;
            if (comp == null || !comp.m_nview.Live() || !comp.m_nview.IsOwner())
            {
                done.Add(comp!);
                continue;
            }

            if (c.Show && !shown)
            {
                shown = true;
                nextShow = Time.time + ShowEvery;
                c.Show = false;
                if (comp.m_hmap != null && comp.m_hmap.m_paintMask != null) comp.m_hmap.m_paintMask.Apply();
            }

            if (c.Packing is { } packing)
            {
                if (!packing.IsCompleted) continue;
                c.Packing = null;
                ZDO zdo = comp.m_nview.GetZDO();
                // Changed by somebody else meanwhile, a player with a hoe: what they saved has our snow in it as well.
                if (packing.IsFaulted || packing.IsCanceled || zdo.DataRevision != c.Revision)
                {
                    if (c.Since < 0f) c.Since = Time.time;
                    continue;
                }

                zdo.Set(ZDOVars.s_TCData, packing.Result);
                comp.m_lastDataRevision = zdo.DataRevision;
            }
            else if (c.Since >= 0f)
            {
                if (Time.time < c.Since + wait || !Diagnostics.QuietFrame.Ready(ref saveWait)) continue;
                c.Since = -1f;
                c.Revision = comp.m_nview.GetZDO().DataRevision;
                c.Packing = Pack(comp);
            }
            else if (!c.Show)
            {
                done.Add(comp);
            }
        }

        foreach (TerrainComp comp in done) changed.Remove(comp);
        done.Clear();
    }

    /// <summary>What the game's TerrainComp.Save writes, put together on another thread from copies.</summary>
    private static Task<byte[]> Pack(TerrainComp comp)
    {
        if (!sheets.TryTake(out Sheet? sheet)) sheet = new Sheet();
        int operations = comp.m_operations;
        Vector3 at = comp.m_lastOpPoint;
        float radius = comp.m_lastOpRadius;
        double snowed = comp.m_lastSnowTimerIncrement;
        bool[] heights = Copy(comp.m_modifiedHeight, ref sheet.Heights), painted = Copy(comp.m_modifiedPaint, ref sheet.Painted);
        float[] level = Copy(comp.m_levelDelta, ref sheet.Level), smooth = Copy(comp.m_smoothDelta, ref sheet.Smooth);
        Color[] paint = Copy(comp.m_paintMask, ref sheet.Paint);
        return Task.Run(() =>
        {
            ZPackage pkg = sheet.Pkg;
            pkg.Clear();
            pkg.Write(2);
            pkg.Write(operations);
            pkg.Write(at);
            pkg.Write(radius);
            pkg.Write(heights.Length);
            for (int i = 0; i < heights.Length; i++)
            {
                pkg.Write(heights[i]);
                if (!heights[i]) continue;
                pkg.Write(level[i]);
                pkg.Write(smooth[i]);
            }

            pkg.Write(painted.Length);
            for (int i = 0; i < painted.Length; i++)
            {
                pkg.Write(painted[i]);
                if (!painted[i]) continue;
                pkg.Write(paint[i].r);
                pkg.Write(paint[i].g);
                pkg.Write(paint[i].b);
                pkg.Write(paint[i].a);
            }

            pkg.Write(snowed);
            byte[] all = pkg.GetArray();
            if (sheets.Count < MostSheets) sheets.Add(sheet);
            return Utils.Compress(all);
        });
    }

    /// <summary>What a piece of terrain is copied to while it is packed. Used again: they are over a hundred kilobytes each.</summary>
    private sealed class Sheet
    {
        public bool[] Heights = Array.Empty<bool>(), Painted = Array.Empty<bool>();
        public float[] Level = Array.Empty<float>(), Smooth = Array.Empty<float>();
        public Color[] Paint = Array.Empty<Color>();
        public readonly ZPackage Pkg = new();
    }

    private const int MostSheets = 2;
    private static readonly System.Collections.Concurrent.ConcurrentBag<Sheet> sheets = new();

    private static T[] Copy<T>(T[] from, ref T[] to)
    {
        if (to.Length != from.Length) to = new T[from.Length];
        Array.Copy(from, to, from.Length);
        return to;
    }

    public static bool Unsaved => changed.Count > 0;

    /// <summary>A piece of terrain is unloaded: what isn't saved yet is saved now, so it is still gone next time.</summary>
    /// <param name="packed">What is to be saved, when that was put together before.</param>
    public static void Unloading(TerrainComp comp, Task<byte[]>? packed = null)
    {
        if (!changed.TryGetValue(comp, out Changed? c)) return;
        changed.Remove(comp);
        if (c.Show && comp.m_hmap != null && comp.m_hmap.m_paintMask != null) comp.m_hmap.m_paintMask.Apply();
        if ((c.Since < 0f && c.Packing == null) || !comp.m_nview.Live() || !comp.m_nview.IsOwner()) return;
        try
        {
            ZDO zdo = comp.m_nview.GetZDO();
            zdo.Set(ZDOVars.s_TCData, (packed ?? Pack(comp)).Result);
            comp.m_lastDataRevision = zdo.DataRevision;
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Overseer couldn't save shovelled ground: {e.Message}");
        }
    }

    /// <summary>The world is about to be saved, or left.</summary>
    /// <param name="last">The game waits for this save, as when leaving. While playing on, what was shovelled in the last few seconds
    /// can wait for the next one.</param>
    public static void SaveAll(bool last)
    {
        if (changed.Count == 0 || !last) return;
        // All of them at the same time, each on a thread of its own.
        var all = new List<(TerrainComp comp, Task<byte[]>? packed)>();
        foreach (KeyValuePair<TerrainComp, Changed> kv in changed)
        {
            if (kv.Key != null) all.Add((kv.Key, kv.Value.Since < 0f && kv.Value.Packing == null ? null : Pack(kv.Key)));
        }

        foreach ((TerrainComp comp, Task<byte[]>? packed) in all) Unloading(comp, packed);
    }
}

[HarmonyPatch(typeof(TerrainComp), nameof(TerrainComp.IncrementSnowMask))]
internal static class SnowStaysGone
{
    private static void Prefix(TerrainComp __instance) => SnowGround.Settle(__instance);
}

/// <summary>Just before anything loses its saved data. It costs one check unless something was shovelled a moment ago.</summary>
[HarmonyPatch(typeof(ZNetView), nameof(ZNetView.ResetZDO))]
internal static class SnowSavedOnUnload
{
    private static void Prefix(ZNetView __instance)
    {
        if (SnowGround.Unsaved && __instance != null && __instance.GetComponent<TerrainComp>() is { } comp && comp != null) SnowGround.Unloading(comp);
    }
}

[HarmonyPatch(typeof(ZNet), nameof(ZNet.Save))]
internal static class SnowSavedWithWorld
{
    private static void Prefix(bool sync) => SnowGround.SaveAll(sync);
}

/// <summary>
/// Something changed the ground before its saved changes were loaded, so the game has two sets of them for one place and removes
/// the smaller. It then leaves the ground one walks on as it was with the wrong one, and what was built on levelled ground falls.
/// Here the ground is worked out again. And with two such places at once, the game would remove the good one of the other place too:
/// it gets to see one place at a time. Costs nothing unless there are two.
/// </summary>
[HarmonyPatch(typeof(TerrainComp), nameof(TerrainComp.TryCleanInvalidTCs))]
internal static class GroundKeptOnLoad
{
    private static void Prefix(TerrainComp __instance, out List<TerrainComp>? __state)
    {
        __state = null;
        HashSet<TerrainComp> twice = TerrainComp.s_duplicateInstances;
        if (twice.Count == 0 || !twice.Contains(__instance)) return;
        Vector3 at = __instance.transform.position;
        var others = new List<TerrainComp>();
        foreach (TerrainComp c in twice) if (c != null && c.transform.position != at) others.Add(c);
        twice.RemoveWhere(c => c == null || c.transform.position != at);
        __state = others;
    }

    private static void Postfix(TerrainComp __instance, List<TerrainComp>? __state)
    {
        if (__state == null) return;
        foreach (TerrainComp c in __state) TerrainComp.s_duplicateInstances.Add(c);
        if (__instance.m_hmap != null) __instance.m_hmap.Poke(1);
    }
}
