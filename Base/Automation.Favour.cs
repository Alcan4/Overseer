using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What offerings, surplus and trophies are worth, and how fast the favour goes.</summary>
internal static partial class Automation
{
    /// <summary>What one of this item is worth as biome surplus here, 0 if it isn't any.</summary>
    public static float SurplusWorth(ItemDrop.ItemData item, int tier)
    {
        if (!Overseer.featSurplus.Value || !Overseer.UsesFavour)
        {
            return 0f;
        }

        string prefab = item.m_dropPrefab != null ? item.m_dropPrefab.name : "";
        foreach ((string p, float worth, int level) in Rules.Surplus)
        {
            if (p == prefab)
            {
                return Tiers.Has(tier, level) ? worth : 0f;
            }
        }

        return 0f;
    }

    /// <summary>What one of this trophy is worth here, 0 if it isn't taken.</summary>
    public static float TrophyWorth(ItemDrop.ItemData item, int tier)
    {
        if (!Overseer.featTrophies.Value || !Overseer.UsesFavour || item.m_dropPrefab == null) return 0f;
        string prefab = item.m_dropPrefab.name;
        foreach ((string p, float worth, int level) in Rules.Trophies)
        {
            if (p == prefab) return Tiers.Has(tier, level) ? Mathf.Max(0f, worth) : 0f;
        }

        return 0f;
    }

    /// <summary>One row per trophy taken here, for the report's collapsible list.</summary>
    public static List<string> TrophyRows(int tier)
    {
        var rows = new List<string>();
        if (!Overseer.featTrophies.Value) return rows;
        foreach ((string p, float worth, int level) in Rules.Trophies)
        {
            if (worth > 0f && Tiers.Has(tier, level) && Tiers.ItemFor(p) is { } item) rows.Add($"{Text.Item(item)}  {worth:0.##}");
        }

        return rows;
    }

    /// <summary>One row per offering and surplus item unlocked here, for the report's collapsible list.</summary>
    public static List<string> OfferingRows(int tier)
    {
        var rows = new List<string>();
        foreach ((string p, float worth, int level) in Rules.Offerings)
        {
            if (!Tiers.Has(tier, level)) continue;
            ItemDrop? item = Tiers.ItemFor(p);
            rows.Add($"{(item != null ? Text.Item(item) : p)}  {worth:0.##}  " + Text.Color(Text.T("offering_tag"), Text.Dim));
        }

        if (!Overseer.featSurplus.Value) return rows;
        foreach ((string p, float worth, int level) in Rules.Surplus)
        {
            if (Tiers.Has(tier, level))
            {
                ItemDrop? item = Tiers.ItemFor(p);
                rows.Add($"{(item != null ? Text.Item(item) : p)}  {worth:0.##}  " + Text.Color(Text.T("surplus_tag"), Text.Dim));
            }
        }

        return rows;
    }

    /// <summary>What one of this item is worth as an offering here: the n-th offering in the list needs the n-th extension.</summary>
    public static float Worth(ItemDrop.ItemData item, int tier)
    {
        if (!Overseer.UsesFavour)
        {
            return 0f;
        }

        string prefab = item.m_dropPrefab != null ? item.m_dropPrefab.name : "";
        foreach ((string p, float worth, int level) in Rules.Offerings)
        {
            if (p == prefab)
            {
                return Tiers.Has(tier, level) ? worth : 0f;
            }
        }

        return 0f;
    }

    /// <summary>The offering E would sacrifice: the least valuable one you carry, so the cheap stuff goes first.</summary>
    public static ItemDrop.ItemData? NextOffering(Player player, int tier)
    {
        ItemDrop.ItemData? best = null;
        float bestWorth = float.MaxValue;
        foreach (ItemDrop.ItemData item in player.GetInventory().GetAllItems())
        {
            float w = Worth(item, tier);
            if (w > 0f && w < bestWorth)
            {
                bestWorth = w;
                best = item;
            }
        }

        return best;
    }

    // Favour spent recently, per Overseer, to show a rate. Only the Overseer's owner runs automation, so others see 0.
    private static readonly Dictionary<OverseerTotem, List<(float time, float amount)>> spent = new();
    private const float RateWindow = 600f;

    public static void Record(OverseerTotem totem, float amount)
    {
        if (!spent.TryGetValue(totem, out List<(float, float)>? list))
        {
            spent[totem] = list = new List<(float, float)>();
        }

        list.Add((Time.time, amount));
        list.RemoveAll(e => e.Item1 < Time.time - RateWindow);
        if (spent.Count > 4) Registry.Forget(spent);
    }

    /// <summary>Favour spent per minute, averaged over the last ten minutes (or since the game started).</summary>
    public static float PerMinute(OverseerTotem totem)
    {
        if (!spent.TryGetValue(totem, out List<(float time, float amount)>? list) || list.Count == 0)
        {
            return 0f;
        }

        float total = 0f;
        foreach ((float time, float amount) in list)
        {
            if (time >= Time.time - RateWindow) total += amount;
        }

        float minutes = Mathf.Max(1f, Mathf.Min(RateWindow, Time.time) / 60f);
        return total / minutes;
    }

    /// <summary>Minutes the favour will last at the rate of the last ten minutes; endless until spending has been seen for this many seconds.</summary>
    internal static float MinutesLeft(OverseerTotem totem, float seenFor)
    {
        if (!spent.TryGetValue(totem, out List<(float time, float amount)>? list)) return float.PositiveInfinity;
        float first = Time.time, total = 0f;
        foreach ((float time, float amount) in list)
        {
            if (time < Time.time - RateWindow) continue;
            first = Mathf.Min(first, time);
            total += amount;
        }

        float seen = Time.time - first;
        return seen < seenFor || total <= 0f ? float.PositiveInfinity : totem.Favour / (total / (seen / 60f));
    }

    private const int MostNamed = 3;

    /// <summary>What the player carries that this Overseer takes from the hotbar or with E, the first few of it.</summary>
    public static string CarriedFor(Player player, int tier)
    {
        var names = new List<string>();
        foreach (ItemDrop.ItemData item in player.GetInventory().GetAllItems())
        {
            if (Worth(item, tier) <= 0f && SurplusWorth(item, tier) <= 0f && TrophyWorth(item, tier) <= 0f) continue;
            string name = Text.Localize(item.m_shared.m_name);
            if (!names.Contains(name)) names.Add(name);
        }

        return Lines.Few(names, MostNamed);
    }

    /// <summary>
    /// What to sacrifice here, in short: a few things the player carries, else the offering of the newest biome built.
    /// All of them are in the report. <paramref name="more"/>: there are others.
    /// </summary>
    public static string Takes(Player? player, int tier, out bool more)
    {
        more = true;
        string carried = player != null ? CarriedFor(player, tier) : "";
        if (carried.Length > 0) return carried;
        string best = "";
        int at = 0, taken = 0;
        foreach ((string p, float worth, int level) in Rules.Offerings)
        {
            if (worth <= 0f || !Tiers.Has(tier, level)) continue;
            taken++;
            // By what is really built: with everything unlocked in the settings that is still something the player can get.
            if ((best.Length > 0 && (level > tier || level <= at)) || Tiers.ItemFor(p) is not { } item) continue;
            best = Text.Item(item);
            at = level;
        }

        more = taken > 1 || (Overseer.featSurplus.Value && Rules.Surplus.Exists(o => Tiers.Has(tier, o.Item3))) ||
               (Overseer.featTrophies.Value && Rules.Trophies.Exists(o => Tiers.Has(tier, o.Item3)));
        return more ? best + ", …" : best;
    }
}
