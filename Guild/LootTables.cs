using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using BepInEx;
using HarmonyLib;

namespace Overseer.Guild;

/// <summary>
/// The loot tables of the world being played. They are only made once a guild is near, a fraction of a millisecond in each frame, and
/// made again from the same findings when the rules file changes.
/// </summary>
internal static class LootTables
{
    private const double Budget = 0.4; // milliseconds a frame

    /// <summary>Null until the file was read. Set from another thread, whole.</summary>
    internal static volatile LootRules? Rules;

    private static readonly Dictionary<string, List<Found>> found = new();
    private static readonly Dictionary<string, LootTable> tables = new();
    private static IEnumerator<bool>? steps;
    private static ZoneSystem? world;
    private static LootRules? madeWith;
    private static bool scanned;
    private static string? written;

    /// <summary>All tables are there. Goes up with each time they are made, so the window knows when to look again.</summary>
    public static bool Ready => scanned && madeWith != null && tables.Count == LootRules.Order.Length && ReferenceEquals(world, ZoneSystem.instance);

    public static int Made { get; private set; }

    public static LootTable? Of(string biome) => Ready && tables.TryGetValue(biome, out LootTable table) ? table : null;

    public static bool Open(string biome)
    {
        if (Overseer.guildAllOpen.Value) return true;
        if (Rules is not { } rules || ZoneSystem.instance == null) return false;
        List<string> keys = rules.Of(biome).OpensWith;
        foreach (string key in keys) if (ZoneSystem.instance.GetGlobalKey(key)) return true;
        return keys.Count == 0;
    }

    public static void Tick()
    {
        ZoneSystem zones = ZoneSystem.instance;
        if (zones == null || Player.m_localPlayer == null || Rules is not { } rules) return;
        if (!ReferenceEquals(world, zones))
        {
            world = zones;
            steps = null;
            scanned = false;
            tables.Clear();
        }

        if (!scanned)
        {
            if (steps == null)
            {
                if (SpawnSystem.m_instances.Count == 0) return; // nothing around has loaded yet
                found.Clear();
                steps = LootScan.Steps(zones, SpawnSystem.m_instances[0], found);
            }

            long start = Stopwatch.GetTimestamp();
            try
            {
                while (steps.MoveNext())
                {
                    if ((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency > Budget) return;
                }
            }
            catch (Exception e)
            {
                Overseer.logger.LogError($"Couldn't look through everything the biomes hold, so some of it is missing: {e}");
            }

            steps = null;
            scanned = true;
            madeWith = null;
            tables.Clear();
            return;
        }

        if (ReferenceEquals(madeWith, rules) && tables.Count == LootRules.Order.Length) return;
        if (!ReferenceEquals(madeWith, rules))
        {
            madeWith = rules;
            tables.Clear();
        }

        // One biome a frame.
        string biome = LootRules.Order[tables.Count];
        tables[biome] = Make(biome, rules);
        if (tables.Count < LootRules.Order.Length) return;
        Made++;
        Write();
    }

    private static LootTable Make(string biome, LootRules rules)
    {
        BiomeRules own = rules.Of(biome);
        var all = new List<Found>(found[biome]);
        foreach (KeyValuePair<string, float> kv in own.Places)
        {
            // A thing that is also lying about in the biome is found in both kinds of place.
            if (LootScan.Allowed(kv.Key)) all.Add(new Found(kv.Key, LootScan.IsModded(kv.Key) ? Source.Mods : Source.Places, kv.Value));
            else Overseer.logger.LogWarning($"{biome}, places: {kv.Key} isn't an item that can be brought back; left out.");
        }

        var good = new BiomeRules { Never = own.Never, Mods = own.Mods };
        foreach (KeyValuePair<string, Change> kv in own.Set)
        {
            if (ObjectDB.instance.GetItemPrefab(kv.Key) != null) good.Set[kv.Key] = kv.Value;
            else Overseer.logger.LogWarning($"{biome}, set: there is no item called {kv.Key}; left out.");
        }

        return LootTable.Build(all, good, rules.Shares);
    }

    private static void Write()
    {
        var shown = new List<KeyValuePair<string, LootTable>>();
        foreach (string biome in LootRules.Order) shown.Add(new KeyValuePair<string, LootTable>(biome, tables[biome]));
        string path = Path.Combine(Paths.ConfigPath, Guilds.FileName + ".found.yml");
        Task.Run(() =>
        {
            try
            {
                string text = LootRules.Show(shown);
                if (text == written) return;
                File.WriteAllText(path, text);
                written = text;
            }
            catch (Exception e)
            {
                Overseer.logger.LogWarning($"Couldn't write {path}: {e.Message}");
            }
        });
    }
}

/// <summary>The first list of items the game hands on is its own; mods add theirs after.</summary>
[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
internal static class NoteOwnItems
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ObjectDB other)
    {
        if (LootScan.OwnItems.Count > 0 || other == null) return;
        foreach (UnityEngine.GameObject item in other.m_items) if (item != null) LootScan.OwnItems.Add(item.name);
    }
}
