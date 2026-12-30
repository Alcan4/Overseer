using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using ServerSync;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Overseer.Base;

/// <summary>
/// The YAML side of the config (xyz.alcan.overseer.yml next to the .cfg): what offerings are worth, what automation
/// costs, and which things minions may touch. Read again whenever the file is saved; on a server, the server's
/// file is sent to everyone. A file that doesn't parse is reported in the log and the last good one stays in use.
/// </summary>
internal static class Rules
{
    public sealed class Offering
    {
        public float Favour { get; set; }
        public int Level { get; set; } = 2;
    }

    public sealed class CostTable
    {
        public float Item { get; set; } = 0.2f;
        public float Repair { get; set; } = 0.5f;
        public float Feed { get; set; } = 1f;
        public float Shoo { get; set; } = 1f;
        public float Tidy { get; set; } = 0.5f;
        public float Craft { get; set; } = 2f;
    }

    public sealed class Filter
    {
        public List<string> Allow { get; set; } = new();
        public List<string> Deny { get; set; } = new();
    }

    /// <summary>The most favour a base pays in an hour, by level: a big base stays affordable however much its minions do.</summary>
    public sealed class UpkeepTable
    {
        public List<float> MostPerHour { get; set; } = new() { 20f, 40f, 60f, 80f, 100f, 130f, 160f, 200f };
        public float FullDays { get; set; } = 10f;
    }

    /// <summary>When the Overseer wants a request or a raid.</summary>
    public sealed class WishTable
    {
        public List<float> WaitDays { get; set; } = new() { 1f, 4f };
        public float RaidShare { get; set; } = 0.33f;
        public float OpenDays { get; set; } = 1f;
    }

    public sealed class Wish
    {
        public int Amount { get; set; } = 1;
        public int Level { get; set; } = 2;
    }

    public sealed class RequestTable
    {
        public List<float> Pays { get; set; } = new() { 0f, 10f, 15f, 20f, 25f, 30f, 40f, 50f };
        public Dictionary<string, Wish>? Items { get; set; }
    }

    public sealed class RaidTable
    {
        public List<float> Pays { get; set; } = new() { 0f, 0f, 0f, 40f, 50f, 65f, 80f, 100f };
        public List<float> CalledPays { get; set; } = new() { 0f, 30f, 45f, 60f, 75f, 100f, 120f, 150f };
        public float DownMinutes { get; set; } = 10f;
        public bool EyeFlies { get; set; } = true;
        public Dictionary<int, List<string>>? Monsters { get; set; }
    }

    public sealed class File
    {
        public Dictionary<string, Offering> Offerings { get; set; } = new();
        public Dictionary<string, Offering> Surplus { get; set; } = new();
        public CostTable Costs { get; set; } = new();
        public UpkeepTable? Upkeep { get; set; }
        public Dictionary<string, Offering>? Trophies { get; set; }
        public WishTable? Wishes { get; set; }
        public RequestTable? Requests { get; set; }
        public RaidTable? Raids { get; set; }
        public Filter Minions { get; set; } = new();
        public Filter Chests { get; set; } = new();
        public Dictionary<string, List<string>> Groups { get; set; } = new();
    }

    private static readonly File builtIn; // what a section missing from the file falls back to
    private static File current;

    static Rules()
    {
        builtIn = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build()
            .Deserialize<File>(DefaultText());
        current = builtIn;
        Offerings = Sorted(current.Offerings);
        Surplus = Sorted(current.Surplus);
        Trophies = Sorted(current.Trophies!);
    }

    private static CustomSyncedValue<string>? synced;
    private static ConfigSync? configSync;
    private static FileSystemWatcher? watcher;
    private static volatile bool changedOnDisk;
    private static string Path => System.IO.Path.Combine(Paths.ConfigPath, Overseer.Guid + ".yml");

    /// <summary>What work costs: nothing when there is no favour in the game.</summary>
    public static CostTable Costs => Overseer.UsesFavour ? current.Costs : free;

    private static readonly CostTable free = new() { Item = 0f, Repair = 0f, Feed = 0f, Shoo = 0f, Tidy = 0f, Craft = 0f };

    /// <summary>Offerings by unlock tier, cheapest first: (prefab, favour, tier).</summary>
    public static List<(string prefab, float worth, int tier)> Offerings { get; private set; }

    public static List<(string prefab, float worth, int tier)> Surplus { get; private set; }

    /// <summary>Trophies the Overseer takes, one at a time from the hotbar.</summary>
    public static List<(string prefab, float worth, int tier)> Trophies { get; private set; }

    public static WishTable Wishes => current.Wishes!;
    public static RequestTable Requests => current.Requests!;
    public static RaidTable Raids => current.Raids!;

    /// <summary>The most favour a base of this level pays in an hour; endless when the list is empty or says 0.</summary>
    public static float MostPerHour(int tier) => ByLevel(current.Upkeep!.MostPerHour, tier) is var most && most > 0f ? most : float.PositiveInfinity;

    /// <summary>With this much favour it takes no more offerings: so many days of the most it pays. Endless when either is 0.</summary>
    public static float FullAt(int tier) => current.Upkeep!.FullDays > 0f
        ? MostPerHour(tier) * current.Upkeep.FullDays * global::Overseer.Base.Wishes.Day / 3600f
        : float.PositiveInfinity;

    /// <summary>The number for this level from a list with one for each; the last one counts for the levels a short list leaves out.</summary>
    internal static float ByLevel(List<float>? list, int tier) =>
        At(list, Tiers.Effective(tier));

    /// <summary>The same for exactly this level, also with everything unlocked.</summary>
    internal static float At(List<float>? list, int level) =>
        list == null || list.Count == 0 ? 0f : Mathf.Max(0f, list[Mathf.Clamp(level - 1, 0, list.Count - 1)]);

    public static event Action? Changed;

    public static void Init(ConfigSync sync)
    {
        if (!System.IO.File.Exists(Path))
        {
            System.IO.File.WriteAllText(Path, DefaultText());
        }

        configSync = sync;
        synced = new CustomSyncedValue<string>(sync, "overseer rules", "");
        synced.ValueChanged += () => Apply(synced.Value, "the server");
        Load();

        watcher = new FileSystemWatcher(Paths.ConfigPath, Overseer.Guid + ".yml");
        watcher.Changed += (_, _) => changedOnDisk = true;
        watcher.Created += (_, _) => changedOnDisk = true;
        watcher.Renamed += (_, _) => changedOnDisk = true;
        watcher.IncludeSubdirectories = false;
        watcher.SynchronizingObject = null;
        watcher.EnableRaisingEvents = true;
    }

    /// <summary>Per frame from the plugin: picks up a saved file on the main thread.</summary>
    public static void Tick()
    {
        if (changedOnDisk)
        {
            changedOnDisk = false;
            Load();
        }
    }

    private static void Load()
    {
        string text;
        try
        {
            text = System.IO.File.ReadAllText(Path);
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Couldn't read {Path}: {e.Message}");
            return;
        }

        if (Parse(text) == null)
        {
            return; // keep what we have; don't send a broken file to others
        }

        if (configSync != null && !configSync.IsSourceOfTruth)
        {
            Overseer.logger.LogInfo("Connected to a server: its Overseer rules are used, not this file.");
            return;
        }

        if (synced != null && synced.Value != text)
        {
            synced.Value = text; // fires ValueChanged, which applies it (and sends it on, on a server)
        }
        else
        {
            Apply(text, "the file");
        }
    }

    private static File? Parse(string text)
    {
        try
        {
            IDeserializer d = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build();
            File f = d.Deserialize<File>(text) ?? new File();
            f.Offerings ??= new Dictionary<string, Offering>();
            f.Surplus ??= new Dictionary<string, Offering>();
            f.Costs ??= new CostTable();
            f.Minions ??= new Filter();
            f.Chests ??= new Filter();
            f.Groups ??= new Dictionary<string, List<string>>();
            f.Upkeep ??= builtIn.Upkeep;
            f.Trophies ??= builtIn.Trophies;
            f.Wishes ??= builtIn.Wishes;
            f.Requests ??= builtIn.Requests;
            f.Requests!.Items ??= builtIn.Requests!.Items;
            f.Raids ??= builtIn.Raids;
            f.Raids!.Monsters ??= builtIn.Raids!.Monsters;
            return f;
        }
        catch (Exception e)
        {
            Overseer.logger.LogError($"{Overseer.Guid}.yml has an error and is ignored until fixed: {e.Message}");
            return null;
        }
    }

    private static void Apply(string text, string from)
    {
        if (string.IsNullOrEmpty(text) || Parse(text) is not { } f)
        {
            return;
        }

        current = f;
        Offerings = Sorted(f.Offerings);
        Surplus = Sorted(f.Surplus);
        Trophies = Sorted(f.Trophies!);
        greyCache.Clear();
        chestCache.Clear();
        groupOf.Clear();
        Sorting.ClearKinds();
        foreach (KeyValuePair<string, List<string>> g in f.Groups)
        {
            if (g.Value == null) continue;
            foreach (string item in g.Value) if (!string.IsNullOrWhiteSpace(item)) groupOf[item.Trim()] = g.Key;
        }
        Overseer.logger.LogInfo($"Overseer rules loaded from {from}: {Offerings.Count} offerings, {Surplus.Count} surplus items.");
        Changed?.Invoke();
    }

    private static List<(string, float, int)> Sorted(Dictionary<string, Offering> map)
    {
        var list = new List<(string prefab, float worth, int tier)>();
        foreach (KeyValuePair<string, Offering> kv in map)
        {
            if (kv.Value != null && kv.Key.Trim().Length > 0) list.Add((kv.Key.Trim(), kv.Value.Favour, Mathf.Clamp(kv.Value.Level, 1, Tiers.Max)));
        }

        list.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : a.worth.CompareTo(b.worth));
        return list;
    }

    // ---------------------------------------------------------------- sorting groups

    private static readonly Dictionary<string, string> groupOf = new(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>The sorting group this item prefab is put in by the YAML, if any.</summary>
    public static string? GroupOf(string prefab) => groupOf.TryGetValue(prefab, out string g) ? g : null;

    // ---------------------------------------------------------------- allow and deny lists

    private static readonly Dictionary<int, bool> greyCache = new();
    private static readonly Dictionary<int, bool> chestCache = new();

    /// <summary>Minions may work on this machine, crop, animal or piece: one that somebody built, and the lists don't rule out.</summary>
    public static bool Greyling(Component c) => Registry.Built(c) && Check(c, current.Minions, greyCache);

    /// <summary>The Overseer may take from and put into this chest.</summary>
    public static bool Chest(Component c) => !(c is Container box && Sorting.IsLocked(box)) && Check(c, current.Chests, chestCache);

    private static bool Check(Component c, Filter filter, Dictionary<int, bool> cache)
    {
        if (filter.Allow.Count == 0 && filter.Deny.Count == 0)
        {
            return true;
        }

        ZNetView? nview = c.GetComponent<ZNetView>() ?? c.GetComponentInParent<ZNetView>();
        ZDO? zdo = nview.Live() ? nview.GetZDO() : null;
        int hash = zdo != null ? zdo.GetPrefab() : 0;
        if (hash != 0 && cache.TryGetValue(hash, out bool ok))
        {
            return ok;
        }

        string name = Utils.GetPrefabName(nview != null ? nview.gameObject : c.gameObject);
        ok = (filter.Allow.Count == 0 || Matches(name, filter.Allow)) && !Matches(name, filter.Deny);
        if (hash != 0)
        {
            cache[hash] = ok;
        }

        return ok;
    }

    /// <summary>Prefab names, case ignored; * at either end matches anything there (piece_chest*, *_wood).</summary>
    private static bool Matches(string name, List<string> patterns)
    {
        foreach (string raw in patterns)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string p = raw.Trim();
            bool start = p.StartsWith("*"), end = p.EndsWith("*");
            string core = p.Trim('*');
            bool hit = start && end ? name.IndexOf(core, StringComparison.OrdinalIgnoreCase) >= 0
                : start ? name.EndsWith(core, StringComparison.OrdinalIgnoreCase)
                : end ? name.StartsWith(core, StringComparison.OrdinalIgnoreCase)
                : string.Equals(name, core, StringComparison.OrdinalIgnoreCase);
            if (hit) return true;
        }

        return false;
    }

    // ---------------------------------------------------------------- the first file

    private static string DefaultText()
    {
        var w = new System.Text.StringBuilder();
        w.AppendLine("# Overseer: favour and minion rules. Saved changes apply straight away, even in game.");
        w.AppendLine("# On a server, the server's file is used by everyone. A file with a mistake is ignored (see the log) and the");
        w.AppendLine("# last good one stays in use. Item and piece names are prefab names, like in spawn commands.");
        w.AppendLine("#");
        w.AppendLine("# Levels: 1 the Overseer alone, 2 Tally Post (Black Forest), 3 Guck Lantern (Swamp), 4 Frost Horn (Mountains), 5 Herd Drum (Plains),");
        w.AppendLine("#         6 Wisp Beacon (Mistlands), 7 Flametal Engine (Ashlands), 8 Frost Heart (Deep North).");
        w.AppendLine();
        w.AppendLine("# Offerings: sacrificed with E (Shift+E for the stack). favour: what one is worth. level: the extension that unlocks it.");
        w.AppendLine("offerings:");
        w.AppendLine("  Resin: { favour: 1, level: 1 }");
        w.AppendLine("  Guck: { favour: 2, level: 3 }");
        w.AppendLine("  FreezeGland: { favour: 3, level: 4 }");
        w.AppendLine("  Tar: { favour: 4, level: 5 }");
        w.AppendLine("  Sap: { favour: 4, level: 6 }");
        w.AppendLine("  SulfurStone: { favour: 6, level: 7 }");
        w.AppendLine("  FrozenFuel: { favour: 8, level: 8 }");
        w.AppendLine();
        w.AppendLine("# Biome surplus: used on the Overseer from the hotbar, the whole stack at once.");
        w.AppendLine("surplus:");
        w.AppendLine("  BoneFragments: { favour: 0.4, level: 2 }");
        w.AppendLine("  Entrails: { favour: 0.6, level: 3 }");
        w.AppendLine("  WolfFang: { favour: 0.8, level: 4 }");
        w.AppendLine("  Needle: { favour: 1, level: 5 }");
        w.AppendLine("  RoyalJelly: { favour: 1.3, level: 6 }");
        w.AppendLine("  CharredBone: { favour: 1.6, level: 7 }");
        w.AppendLine();
        w.AppendLine("# What automation costs, in favour.");
        w.AppendLine("costs:");
        w.AppendLine("  item: 0.2      # each item a minion moves (fuel, ore, wood, harvests)");
        w.AppendLine("  repair: 0.5    # each piece repaired");
        w.AppendLine("  feed: 1        # each tame animal fed");
        w.AppendLine("  shoo: 1        # each monster driven out of the base");
        w.AppendLine("  tidy: 0.5      # each lot of items a minion carries between chests (sorting, stocking)");
        w.AppendLine("  craft: 2       # each shopping-list item crafted at a base station");
        w.AppendLine();
        UpkeepText(w);
        TrophyText(w);
        RequestText(w);
        RaidText(w);
        w.AppendLine("# What minions may work on: smelters, kilns, fires, torches, cooking stations, beehives, fermenters, crops,");
        w.AppendLine("# animals and pieces to repair. allow: if not empty, only these. deny: never these. * at either end is a wildcard\n# (put a name that starts with * in quotes).");
        w.AppendLine("minions:");
        w.AppendLine("  allow: []");
        w.AppendLine("  deny: []        # e.g. [piece_brazierceiling01, \"*_torch\", portal_wood]");
        w.AppendLine();
        w.AppendLine("# Chests the Overseer and its minions may take from and put into (also Fuel all and Repair all).");
        w.AppendLine("chests:");
        w.AppendLine("  allow: []");
        w.AppendLine("  deny: []        # e.g. [piece_chest_blackmetal]");
        w.AppendLine();
        w.AppendLine("# Chest sorting (Tidying): your own item groups. Things in one group end up in the same chest. Items not listed");
        w.AppendLine("# sort by kind: metal (ores and bars), material, food, potion, fish, trophy, ammo, gear, misc.");
        w.AppendLine("groups:");
        w.AppendLine("  wood: [Wood, FineWood, RoundLog, YggdrasilWood, Blackwood, Frostwood]");
        w.AppendLine("  stone: [Stone, Flint, Obsidian, Grausten, BlackMarble, Crystal]");
        w.AppendLine("  seeds: [CarrotSeeds, TurnipSeeds, OnionSeeds, Acorn, BeechSeeds, BirchSeeds, FirCone, PineCone, AncientSeed]");
        return w.ToString();
    }

    private static void UpkeepText(System.Text.StringBuilder w)
    {
        w.AppendLine("# The most favour a base pays per hour of play, for each level (the Overseer alone, then with each extension).");
        w.AppendLine("# Work beyond that is free until the hour is over, as long as there is any favour left. 0 = no limit.");
        w.AppendLine("# fullDays: with favour for this many days (30 minutes each) of the most it pays, it takes no more offerings, surplus and trophies.");
        w.AppendLine("# Requests and raids always pay in full. 0 = no limit.");
        w.AppendLine("upkeep:");
        w.AppendLine("  mostPerHour: [20, 40, 60, 80, 100, 130, 160, 200]");
        w.AppendLine("  fullDays: 10");
        w.AppendLine();
    }

    private static void TrophyText(System.Text.StringBuilder w)
    {
        w.AppendLine("# Trophies: used on the Overseer from the hotbar, one at a time (Shift for the stack). The harder to get, the more they give.");
        w.AppendLine("# Boss trophies aren't listed, so nobody gives one away by mistake.");
        w.AppendLine("trophies:");
        w.AppendLine("  TrophyDeer: { favour: 2, level: 1 }");
        w.AppendLine("  TrophyBoar: { favour: 3, level: 1 }");
        w.AppendLine("  TrophyNeck: { favour: 3, level: 1 }");
        w.AppendLine("  TrophyGreydwarf: { favour: 3, level: 2 }");
        w.AppendLine("  TrophySkeleton: { favour: 4, level: 2 }");
        w.AppendLine("  TrophyGreydwarfShaman: { favour: 5, level: 2 }");
        w.AppendLine("  TrophyGreydwarfBrute: { favour: 6, level: 2 }");
        w.AppendLine("  TrophyBjorn: { favour: 8, level: 2 }");
        w.AppendLine("  TrophyFrostTroll: { favour: 8, level: 2 }");
        w.AppendLine("  TrophyGhost: { favour: 10, level: 2 }");
        w.AppendLine("  TrophySkeletonPoison: { favour: 10, level: 2 }");
        w.AppendLine("  TrophyBlob: { favour: 5, level: 3 }");
        w.AppendLine("  TrophyLeech: { favour: 5, level: 3 }");
        w.AppendLine("  TrophyDraugr: { favour: 5, level: 3 }");
        w.AppendLine("  TrophySurtling: { favour: 7, level: 3 }");
        w.AppendLine("  TrophyDraugrElite: { favour: 9, level: 3 }");
        w.AppendLine("  TrophyWraith: { favour: 12, level: 3 }");
        w.AppendLine("  TrophyAbomination: { favour: 12, level: 3 }");
        w.AppendLine("  TrophyKvastur: { favour: 12, level: 3 }");
        w.AppendLine("  TrophyWrithan: { favour: 12, level: 3 }");
        w.AppendLine("  TrophySerpent: { favour: 20, level: 3 }");
        w.AppendLine("  TrophyHatchling: { favour: 7, level: 4 }");
        w.AppendLine("  TrophyWolf: { favour: 7, level: 4 }");
        w.AppendLine("  TrophyUlv: { favour: 10, level: 4 }");
        w.AppendLine("  TrophyCultist: { favour: 11, level: 4 }");
        w.AppendLine("  TrophyFenring: { favour: 14, level: 4 }");
        w.AppendLine("  TrophySGolem: { favour: 18, level: 4 }");
        w.AppendLine("  TrophyDeathsquito: { favour: 9, level: 5 }");
        w.AppendLine("  TrophyGoblin: { favour: 8, level: 5 }");
        w.AppendLine("  TrophyLox: { favour: 10, level: 5 }");
        w.AppendLine("  TrophyGrowth: { favour: 11, level: 5 }");
        w.AppendLine("  TrophyGoblinShaman: { favour: 12, level: 5 }");
        w.AppendLine("  TrophyBjornUndead: { favour: 14, level: 5 }");
        w.AppendLine("  TrophyGoblinBrute: { favour: 18, level: 5 }");
        w.AppendLine("  TrophyHare: { favour: 9, level: 6 }");
        w.AppendLine("  TrophyTick: { favour: 11, level: 6 }");
        w.AppendLine("  TrophySeeker: { favour: 11, level: 6 }");
        w.AppendLine("  TrophyDvergr: { favour: 18, level: 6 }");
        w.AppendLine("  TrophySeekerBrute: { favour: 22, level: 6 }");
        w.AppendLine("  TrophyGjall: { favour: 22, level: 6 }");
        w.AppendLine("  TrophyVolture: { favour: 12, level: 7 }");
        w.AppendLine("  TrophyAsksvin: { favour: 13, level: 7 }");
        w.AppendLine("  TrophyCharredMelee: { favour: 13, level: 7 }");
        w.AppendLine("  TrophyCharredArcher: { favour: 13, level: 7 }");
        w.AppendLine("  TrophyBlob_Lava: { favour: 13, level: 7 }");
        w.AppendLine("  TrophyCharredMage: { favour: 18, level: 7 }");
        w.AppendLine("  TrophyMorgen: { favour: 24, level: 7 }");
        w.AppendLine("  TrophyFallenValkyrie: { favour: 26, level: 7 }");
        w.AppendLine("  TrophyBonemawSerpent: { favour: 28, level: 7 }");
        w.AppendLine("  TrophySeal: { favour: 8, level: 8 }");
        w.AppendLine("  TrophyMoose: { favour: 12, level: 8 }");
        w.AppendLine("  TrophyBlob_Frost: { favour: 14, level: 8 }");
        w.AppendLine("  TrophyBlob_Morkhalla: { favour: 14, level: 8 }");
        w.AppendLine("  TrophyElaking: { favour: 15, level: 8 }");
        w.AppendLine("  TrophyMole: { favour: 15, level: 8 }");
        w.AppendLine("  TrophyBarka: { favour: 18, level: 8 }");
        w.AppendLine("  TrophyJotunWarrior: { favour: 26, level: 8 }");
        w.AppendLine("  TrophyJotunWitch: { favour: 28, level: 8 }");
        w.AppendLine();
    }

    private static void RequestText(System.Text.StringBuilder w)
    {
        w.AppendLine("# When the Overseer wants something: either a request or a raid, never both at once. waitDays: it waits a random time between");
        w.AppendLine("# these two after each (days of 30 minutes). raidShare: how many of them are raids, 0.33 = one in three.");
        w.AppendLine("# openDays: how long one is open before it is gone, also with nobody at home. A raid only comes when somebody calls it.");
        w.AppendLine("wishes:");
        w.AppendLine("  waitDays: [1, 4]");
        w.AppendLine("  raidShare: 0.33");
        w.AppendLine("  openDays: 1");
        w.AppendLine();
        w.AppendLine("# Requests. pays: favour for one, for each level.");
        w.AppendLine("# It only asks for items from the base's level or below that the player knows.");
        w.AppendLine("requests:");
        w.AppendLine("  pays: [0, 10, 15, 20, 25, 30, 40, 50]");
        w.AppendLine("  items:");
        w.AppendLine("    Carrot: { amount: 20, level: 2 }");
        w.AppendLine("    Honey: { amount: 10, level: 2 }");
        w.AppendLine("    Raspberry: { amount: 20, level: 2 }");
        w.AppendLine("    Blueberries: { amount: 20, level: 2 }");
        w.AppendLine("    Mushroom: { amount: 20, level: 2 }");
        w.AppendLine("    CookedMeat: { amount: 10, level: 2 }");
        w.AppendLine("    CookedDeerMeat: { amount: 8, level: 2 }");
        w.AppendLine("    NeckTailGrilled: { amount: 8, level: 2 }");
        w.AppendLine("    FishCooked: { amount: 5, level: 2 }");
        w.AppendLine("    CarrotSoup: { amount: 4, level: 2 }");
        w.AppendLine("    QueensJam: { amount: 5, level: 2 }");
        w.AppendLine("    Coal: { amount: 40, level: 2 }");
        w.AppendLine("    Copper: { amount: 8, level: 2 }");
        w.AppendLine("    Tin: { amount: 8, level: 2 }");
        w.AppendLine("    Bronze: { amount: 5, level: 2 }");
        w.AppendLine("    Turnip: { amount: 15, level: 3 }");
        w.AppendLine("    TurnipStew: { amount: 4, level: 3 }");
        w.AppendLine("    Sausages: { amount: 6, level: 3 }");
        w.AppendLine("    Iron: { amount: 8, level: 3 }");
        w.AppendLine("    SerpentStew: { amount: 2, level: 3 }");
        w.AppendLine("    Onion: { amount: 15, level: 4 }");
        w.AppendLine("    OnionSoup: { amount: 4, level: 4 }");
        w.AppendLine("    CookedWolfMeat: { amount: 6, level: 4 }");
        w.AppendLine("    WolfJerky: { amount: 6, level: 4 }");
        w.AppendLine("    WolfMeatSkewer: { amount: 4, level: 4 }");
        w.AppendLine("    Silver: { amount: 6, level: 4 }");
        w.AppendLine("    BarleyFlour: { amount: 20, level: 5 }");
        w.AppendLine("    Bread: { amount: 5, level: 5 }");
        w.AppendLine("    LinenThread: { amount: 15, level: 5 }");
        w.AppendLine("    BlackMetal: { amount: 8, level: 5 }");
        w.AppendLine("    CookedLoxMeat: { amount: 5, level: 5 }");
        w.AppendLine("    LoxPie: { amount: 3, level: 5 }");
        w.AppendLine("    Cloudberry: { amount: 20, level: 5 }");
        w.AppendLine("    FishWraps: { amount: 3, level: 5 }");
        w.AppendLine("    CookedChickenMeat: { amount: 5, level: 6 }");
        w.AppendLine("    CookedHareMeat: { amount: 5, level: 6 }");
        w.AppendLine("    CookedEgg: { amount: 6, level: 6 }");
        w.AppendLine("    MushroomJotunPuffs: { amount: 15, level: 6 }");
        w.AppendLine("    MushroomMagecap: { amount: 15, level: 6 }");
        w.AppendLine("    Eitr: { amount: 5, level: 6 }");
        w.AppendLine("    YggdrasilPorridge: { amount: 3, level: 6 }");
        w.AppendLine("    MisthareSupreme: { amount: 2, level: 6 }");
        w.AppendLine("    Vineberry: { amount: 12, level: 7 }");
        w.AppendLine("    Fiddleheadfern: { amount: 12, level: 7 }");
        w.AppendLine("    FlametalNew: { amount: 4, level: 7 }");
        w.AppendLine("    CookedVoltureMeat: { amount: 4, level: 7 }");
        w.AppendLine("    CookedAsksvinMeat: { amount: 4, level: 7 }");
        w.AppendLine("    Kale: { amount: 15, level: 8 }");
        w.AppendLine("    OatFlour: { amount: 20, level: 8 }");
        w.AppendLine("    Lingonberry: { amount: 20, level: 8 }");
        w.AppendLine("    CookedMooseMeat: { amount: 4, level: 8 }");
        w.AppendLine("    KaleChips: { amount: 5, level: 8 }");
        w.AppendLine();
    }

    private static void RaidText(System.Text.StringBuilder w)
    {
        w.AppendLine("# Raids. pays: favour for a raid of the game's own that a base with the Frost Horn got through, for each level.");
        w.AppendLine("# calledPays: the most a raid called with the Overseer gives, by the stage it was called for; less for monsters left over and for a hurt Overseer.");
        w.AppendLine("# downMinutes: how long the Overseer rests after it fell.");
        w.AppendLine("# monsters: who comes to a called raid at each level; the last one leads. Tameable monsters and bosses are skipped.");
        w.AppendLine("raids:");
        w.AppendLine("  pays: [0, 0, 0, 40, 50, 65, 80, 100]");
        w.AppendLine("  calledPays: [0, 30, 45, 60, 75, 100, 120, 150]");
        w.AppendLine("  downMinutes: 10");
        w.AppendLine("  eyeFlies: true   # its eye flies to open ground outside the walls and is what they go for. false: it stays on its staff");
        w.AppendLine("  monsters:");
        w.AppendLine("    2: [Greydwarf, Greydwarf_Shaman, Greydwarf_Elite]");
        w.AppendLine("    3: [Draugr, Draugr_Ranged, Draugr_Elite]");
        w.AppendLine("    4: [Ulv, Fenring_Cultist, StoneGolem]");
        w.AppendLine("    5: [Goblin, GoblinArcher, GoblinBrute]");
        w.AppendLine("    6: [SeekerBrood, Seeker, SeekerBrute]");
        w.AppendLine("    7: [Charred_Melee, Charred_Archer, Charred_Mage]");
        w.AppendLine("    8: [Elaking, FallenWarrior, JotunWarrior]");
        w.AppendLine();
    }
}
