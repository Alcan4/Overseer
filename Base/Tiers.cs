using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// An Overseer's level comes from the extensions built next to it, one per biome, in order: the Overseer alone is
/// level 1, with the Tally Post it is level 2, and so on up to the Frost Heart at level 8.
/// </summary>
internal static class Tiers
{
    public const int Max = 8;

    // Features and the level that unlocks them.
    public const int WhoIsHome = 1;
    public const int LowFuel = 1;
    public const int Shopping = 1;
    public const int Storage = 2; // Black Forest: Tally Post
    public const int Chores = 2;
    public const int FuelRun = 2;
    public const int Repairs = 3; // Swamp: Guck Lantern
    public const int Raids = 4; // Mountains: Frost Horn
    public const int HudAlerts = 4;
    public const int Problems = 4;
    public const int Animals = 5; // Plains: Herd Drum
    public const int Ships = 5;
    public const int Portals = 5;
    public const int Mist = 6; // Mistlands: Wisp Beacon
    public const int Remote = 6;
    public const int LongRounds = 7; // Ashlands: Flametal Engine
    public const int DeepNorth = 8; // Deep North: Frost Heart

    private static float[]? radii;

    public static void Invalidate() => radii = null;

    public static int Effective(int tier) => Overseer.unlockEverything.Value ? Max : Mathf.Clamp(tier, 1, Max);

    public static bool Has(int tier, int feature) => Effective(tier) >= feature;

    public static float Radius(int tier)
    {
        radii ??= ParseRadii(Overseer.tierRadius.Value);
        return radii[Effective(tier) - 1];
    }

    /// <summary>How far an Overseer reaches with every extension built.</summary>
    public static float MaxRadius => Radius(Max);

    /// <summary>The report sections a level adds, as translation keys.</summary>
    public static string[] Unlocks(int tier) => tier switch
    {
        1 => new[] { "tab_home", "tab_fuel", "tab_shopping", "auto_fuel" },
        2 => new[] { "tab_storage", "tab_chores", "sec_fuelrun", "sec_shop_storage", "tab_loadout", "tab_log", "auto_smelt", "auto_collect", "auto_harvest",
            "auto_unload" },
        3 => new[] { "tab_repairs", "auto_cook", "auto_tidy", "auto_stock", "auto_craft" },
        4 => new[] { "tab_raids", "unlock_alerts", "unlock_defence", "tab_problems" },
        5 => new[] { "tab_animals", "auto_feed", "tab_ships" },
        6 => new[] { "unlock_mist", "unlock_ballista", "unlock_remote" },
        7 => new[] { "unlock_shield", "unlock_rounds" },
        _ => new[] { "unlock_deepnorth" }
    };

    /// <summary>
    /// The level a machine, crop or animal belongs to, so the Overseer only looks after a biome's things once that
    /// biome's extension is built. Fires, beds, chests and the like are from the start.
    /// </summary>
    public static int LevelOf(GameObject go)
    {
        // Asked for every machine, crop and animal on every round, and the answer never changes.
        int id = go.GetInstanceID();
        if (!levels.TryGetValue(id, out int level))
        {
            if (levels.Count > 4096) levels.Clear();
            levels[id] = level = FindLevel(go);
        }

        return level;
    }

    private static readonly Dictionary<int, int> levels = new();

    private static int FindLevel(GameObject go)
    {
        string name = Utils.GetPrefabName(go), n = name.ToLowerInvariant();
        // Defences first: their names say nothing about the biome they come from.
        if (n.Contains("shieldgenerator")) return 7;
        if (n.Contains("turret") || n.Contains("sapcollector")) return 6;
        if (n.Contains("frigid") || n.Contains("frost") || n.Contains("foundry") || n.Contains("kale") || n.Contains("poteitr") ||
            n.Contains("pickable_oat") || n.Contains("sapling_oat") || n.Contains("frozenfuel"))
        {
            return 8;
        }

        if (n.Contains("eitr") || n.Contains("blackforge") || n.Contains("magecap") || n.Contains("jotunpuff") || Word(name, "hen") || n.Contains("chicken"))
        {
            return 6;
        }

        if (n.Contains("blastfurnace") || n.Contains("windmill") || n.Contains("spinningwheel") || n.Contains("barley") || n.Contains("flax") ||
            Word(name, "lox"))
        {
            return 5;
        }

        if (n.Contains("onion") || Word(name, "wolf"))
        {
            return 4;
        }

        if (n.Contains("turnip"))
        {
            return 3;
        }

        if (n.Contains("smelter") || n.Contains("kiln") || n.Contains("fermenter") || n.Contains("carrot") || n.Contains("forge"))
        {
            return 2;
        }

        if (Word(name, "ash") || n.Contains("vineberry") || n.Contains("fiddlehead") || n.Contains("smoothberry") || n.Contains("asksvin"))
        {
            return 7;
        }

        return 1;
    }

    /// <summary>The name has a word that starts with this: "VineAsh" and "ash_oven" with "ash", but not another mod's "WashTub", nor "kitchen" with "hen".</summary>
    private static bool Word(string name, string start)
    {
        for (int at = name.IndexOf(start, StringComparison.OrdinalIgnoreCase); at >= 0; at = name.IndexOf(start, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (at == 0 || !char.IsLetter(name[at - 1]) || (char.IsUpper(name[at]) && char.IsLower(name[at - 1]))) return true;
        }

        return false;
    }

    private static float[] ParseRadii(string text)
    {
        var result = new float[] { 20f, 30f, 40f, 50f, 60f, 70f, 80f, 90f };
        string[] parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < Math.Min(parts.Length, Max); i++)
        {
            if (float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) && r > 1f)
            {
                result[i] = Mathf.Min(r, 200f);
            }
        }

        // Later levels never shrink the base.
        for (int i = 1; i < Max; i++)
        {
            result[i] = Mathf.Max(result[i], result[i - 1]);
        }

        return result;
    }

    public static ItemDrop? ItemFor(string prefab)
    {
        GameObject? go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
        return go != null ? go.GetComponent<ItemDrop>() : null;
    }
}
