using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// What a base's chests held when this character was last there, for a look at it from far away: the game only loads the
/// chests near the player. Only totals, only of chests this character can open, saved with the character.
/// Counted once a minute while home and once more on the way out, a little each frame. A chest at the far end of a big
/// base that is out of reach already keeps the count it had a moment ago.
/// </summary>
internal static class AwayStock
{
    private const float LookSeconds = 1f, NoteSeconds = 60f, FirstNote = 20f; // not while the base is still being loaded
    private const double BudgetMs = 0.25; // a frame
    private const int MostKinds = 400;
    private const string ItemPrefix = "$item_";

    private sealed class Held
    {
        public Vector3 At;
        public readonly Dictionary<string, int> Items = new();
    }

    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
    private static readonly Dictionary<ZDOID, Held> chests = new(); // of the base the player is in, or just left
    private static readonly List<ZDOID> gone = new();
    private static readonly System.Diagnostics.Stopwatch budget = new();
    private static Player? of;
    private static OverseerTotem? home;
    private static Vector3 homeAt;
    private static int sides; // which of the eight sides of the base were loaded for a count during this visit
    private const int AllSides = 0xff; // only then is the count complete enough to be saved
    private static bool inside;
    private static float nextLook, nextNote;
    private static List<Container>? walk;

    /// <summary>In the middle of counting, a slice each frame.</summary>
    internal static bool Busy => walk != null;

    private static int step;

    /// <summary>Per frame: a time check, or a few chests while a count is under way.</summary>
    public static void Tick(Player player)
    {
        if (!ReferenceEquals(player, of))
        {
            of = player;
            Leave();
        }

        if (walk != null)
        {
            Count(player);
            return;
        }

        if (Time.time < nextLook) return;
        nextLook = Time.time + LookSeconds;
        if (Registry.Totems.Count == 0 || !Access.Ready || ZNet.instance == null)
        {
            if (Registry.Totems.Count == 0) Leave();
            return;
        }

        Vector3 at = player.transform.position;
        OverseerTotem? here = OverseerTotem.Find(at, true);
        if (here != null && (!here.Contains(at) || !Tiers.Has(here.Tier, Tiers.Storage))) here = null;
        if (here != null && here != home)
        {
            Leave();
            home = here;
            homeAt = here.transform.position;
            nextNote = Time.time + FirstNote;
        }

        if (home == null)
        {
            Leave();
            return;
        }

        bool was = inside;
        inside = here != null;
        if (Time.time >= nextNote && inside)
        {
            Start();
        }
        else if (was && !inside && sides == AllSides)
        {
            Start(); // on the way out: what was taken along or left behind in the last minute counts too
        }
    }

    private static void Leave()
    {
        home = null;
        sides = 0;
        inside = false;
        walk = null;
        chests.Clear();
    }

    private static void Start()
    {
        nextNote = Time.time + NoteSeconds;
        sides |= Loaded(home!);
        walk = new List<Container>(Registry.ChestsIn(home!));
        step = 0;
    }

    /// <summary>The sides of the base that are close enough to be loaded, a bit for each. With a short view distance never all at once.</summary>
    private static int Loaded(OverseerTotem totem)
    {
        float r = totem.Radius;
        int near = 0;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            if (Near(homeAt + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r))) near |= 1 << i;
        }

        return near;
    }

    private static bool Near(Vector3 point) => ZNetScene.InActiveArea(point, ZoneSystem.GetZone(ZNet.instance.GetReferencePosition()));

    private static void Count(Player player)
    {
        budget.Restart();
        for (; home != null && home.Valid && step < walk!.Count; step++)
        {
            if (budget.Elapsed.TotalMilliseconds > BudgetMs) return;
            Container c = walk[step];
            if (c == null || !c.m_nview.Live() || c.GetInventory() == null) continue;
            ZDOID id = c.m_nview.GetZDO().m_uid;
            Vector3 at = c.transform.position;
            if (!home.Keeps(at) || !Access.Mine(c))
            {
                chests.Remove(id);
                continue;
            }

            if (!chests.TryGetValue(id, out Held held)) chests[id] = held = new Held();
            held.At = at;
            held.Items.Clear();
            foreach (ItemDrop.ItemData item in c.GetInventory().GetAllItems())
            {
                string name = item.m_shared.m_name;
                held.Items[name] = (held.Items.TryGetValue(name, out int n) ? n : 0) + item.m_stack;
            }
        }

        // Ones that should be loaded and aren't in the walk any more were taken down.
        if (home != null && home.Valid && ZNet.instance != null)
        {
            var there = new HashSet<ZDOID>();
            foreach (Container c in walk!) if (c != null && c.m_nview.Live()) there.Add(c.m_nview.GetZDO().m_uid);
            foreach (KeyValuePair<ZDOID, Held> kv in chests) if (!there.Contains(kv.Key) && Near(kv.Value.At)) gone.Add(kv.Key);
            foreach (ZDOID id in gone) chests.Remove(id);
            gone.Clear();
        }

        walk = null;
        if (sides == AllSides && ZNet.instance != null) Save(player);
    }

    // ---------------------------------------------------------------- saved with the character, for each base

    private static string Key(Vector3 at) =>
        string.Format(Plain, "overseer_stock_{0}_{1}_{2}", ZNet.instance.GetWorldUID(), Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.z));

    private static void Save(Player player)
    {
        var totals = new Dictionary<string, int>();
        foreach (Held held in chests.Values)
        {
            foreach (KeyValuePair<string, int> kv in held.Items) totals[kv.Key] = (totals.TryGetValue(kv.Key, out int n) ? n : 0) + kv.Value;
        }

        player.m_customData[Key(homeAt)] = Write(ZNet.instance.GetTimeSeconds(), totals);
    }

    /// <summary>"time;Name:count;..." with the game's own item names shortened. About ten characters for each kind of item.</summary>
    internal static string Write(double time, Dictionary<string, int> totals)
    {
        var sb = new StringBuilder(time.ToString("0", Plain)).Append(';');
        int kinds = 0;
        foreach (KeyValuePair<string, int> kv in totals)
        {
            if (kv.Key.Length == 0 || kv.Key.IndexOfAny(Separators) >= 0 || ++kinds > MostKinds) continue;
            if (kv.Key.StartsWith(ItemPrefix, StringComparison.Ordinal)) sb.Append(kv.Key, ItemPrefix.Length, kv.Key.Length - ItemPrefix.Length);
            else sb.Append('=').Append(kv.Key);
            sb.Append(':').Append(kv.Value.ToString(Plain)).Append(';');
        }

        return sb.ToString();
    }

    private static readonly char[] Separators = { ';' };

    internal static Dictionary<string, int> Read(string text, out double time)
    {
        var totals = new Dictionary<string, int>();
        string[] parts = text.Split(';');
        double.TryParse(parts[0], NumberStyles.Float, Plain, out time);
        for (int i = 1; i < parts.Length; i++)
        {
            int colon = parts[i].LastIndexOf(':'); // some mods have one in an item's name
            if (colon < 1 || !int.TryParse(parts[i].Substring(colon + 1), NumberStyles.Integer, Plain, out int n) || n <= 0) continue;
            string name = parts[i].Substring(0, colon);
            totals[name[0] == '=' ? name.Substring(1) : ItemPrefix + name] = n;
        }

        return totals;
    }

    public static bool Has(Player player, Vector3 at) => Overseer.featAwayStock.Value && player.m_customData.ContainsKey(Key(at));

    /// <summary>What the base at this place held, by the items' shared names.</summary>
    public static Dictionary<string, int> At(Player player, Vector3 at, out double time)
    {
        time = 0;
        return player.m_customData.TryGetValue(Key(at), out string text) ? Read(text, out time) : new Dictionary<string, int>();
    }

    /// <summary>The base this character was in last, of those with a count.</summary>
    public static (Vector3 at, double time, Dictionary<string, int> items)? Last(Player player)
    {
        if (!Overseer.featAwayStock.Value) return null;
        (Vector3, double, Dictionary<string, int>)? last = null;
        double latest = double.MinValue;
        foreach (Visuals.MapAreas.Base b in Visuals.MapAreas.Bases(player))
        {
            if (!player.m_customData.TryGetValue(Key(b.At), out string text)) continue;
            int end = text.IndexOf(';');
            if (end < 1 || !double.TryParse(text.Substring(0, end), NumberStyles.Float, Plain, out double time) || time <= latest) continue;
            latest = time;
            last = (b.At, time, Read(text, out _));
        }

        return last;
    }

    /// <summary>A base that is gone, or that the character has no access to any more.</summary>
    public static void Forget(Player player, Vector3 at) => player.m_customData.Remove(Key(at));
}
