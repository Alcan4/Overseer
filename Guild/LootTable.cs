using System;
using System.Collections.Generic;
using System.Linq;

namespace Overseer.Guild;

/// <summary>Where in a biome a thing comes from. Each kind has its own share of a haul.</summary>
public enum Source
{
    World, // plants, rocks, ore and trees
    Monsters,
    Places, // dungeons and camps, from a list written by hand
    Mods // anything another mod added, wherever it comes from
}

/// <summary>One thing somebody can bring back: how many finds in a hundred are this, and how much of it one find is.</summary>
public sealed class Loot
{
    public string Item = "";
    public float Chance;
    public int Min = 1, Max = 1;
}

/// <summary>What one biome holds. Nothing in here knows the game, so it can be tested without it.</summary>
public sealed class LootTable
{
    public readonly List<Loot> Loots = new();

    /// <summary>
    /// Makes a table from what was found in the game's data and what the player wants different.
    /// Within a kind, the root of how much there is counts: a forest has hundreds of times more wood than thistle, and a haul shouldn't.
    /// </summary>
    public static LootTable Build(IEnumerable<Found> found, BiomeRules rules, Shares shares)
    {
        var fixedOnes = new Dictionary<string, Change>(rules.Set, StringComparer.OrdinalIgnoreCase);
        var never = new HashSet<string>(rules.Never, StringComparer.OrdinalIgnoreCase);
        var kinds = new Dictionary<Source, Dictionary<string, float>>();
        foreach (Found f in found)
        {
            if (!(f.Amount > 0f) || float.IsInfinity(f.Amount) || never.Contains(f.Item) || fixedOnes.ContainsKey(f.Item)) continue;
            if (!kinds.TryGetValue(f.Source, out Dictionary<string, float>? kind)) kinds[f.Source] = kind = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            kind.TryGetValue(f.Item, out float before);
            kind[f.Item] = before + f.Amount;
        }

        float wanted = 0f;
        foreach (KeyValuePair<string, Change> kv in fixedOnes) if (!never.Contains(kv.Key)) wanted += Math.Max(0f, kv.Value.Chance);
        float left = Math.Max(0f, 100f - wanted);
        float all = kinds.Keys.Sum(k => shares.Of(k, rules));
        var chances = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<Source, Dictionary<string, float>> kind in kinds)
        {
            float share = all > 0f ? shares.Of(kind.Key, rules) / all * left : 0f;
            float sum = kind.Value.Values.Sum(v => (float)Math.Sqrt(v));
            if (share <= 0f || sum <= 0f) continue;
            foreach (KeyValuePair<string, float> kv in kind.Value)
            {
                chances.TryGetValue(kv.Key, out float before);
                chances[kv.Key] = before + share * (float)Math.Sqrt(kv.Value) / sum;
            }
        }

        var table = new LootTable();
        foreach (KeyValuePair<string, float> kv in chances)
        {
            table.Loots.Add(new Loot { Item = kv.Key, Chance = kv.Value, Min = 1, Max = kv.Value >= 8f ? 3 : kv.Value >= 3f ? 2 : 1 });
        }

        foreach (KeyValuePair<string, Change> kv in fixedOnes)
        {
            if (never.Contains(kv.Key) || kv.Value.Chance <= 0f) continue;
            int min = Math.Max(1, kv.Value.Min);
            table.Loots.Add(new Loot { Item = kv.Key, Chance = kv.Value.Chance, Min = min, Max = Math.Max(min, kv.Value.Max) });
        }

        // More than a hundred was asked for, or nothing but fixed ones is there: they share the hundred.
        float total = table.Loots.Sum(l => l.Chance);
        if (total > 0f && Math.Abs(total - 100f) > 0.01f) foreach (Loot l in table.Loots) l.Chance *= 100f / total;
        table.Loots.Sort((a, b) => a.Chance != b.Chance ? b.Chance.CompareTo(a.Chance) : string.CompareOrdinal(a.Item, b.Item));
        return table;
    }

    /// <summary>With an order, that thing is found this much more often.</summary>
    public const float OrderTimes = 3f;

    /// <summary>Draws so many finds. <paramref name="random"/> gives numbers from 0 to below 1.</summary>
    public Dictionary<string, int> Draw(int finds, string order, Func<double> random)
    {
        var haul = new Dictionary<string, int>();
        double total = 0;
        foreach (Loot l in Loots) total += Weight(l, order);
        if (total <= 0) return haul;
        for (int i = 0; i < finds; i++)
        {
            double at = random() * total;
            Loot got = Loots[Loots.Count - 1];
            foreach (Loot l in Loots)
            {
                at -= Weight(l, order);
                if (at >= 0) continue;
                got = l;
                break;
            }

            haul.TryGetValue(got.Item, out int before);
            haul[got.Item] = before + got.Min + (int)(random() * (got.Max - got.Min + 1));
        }

        return haul;
    }

    private static float Weight(Loot l, string order) =>
        order.Length > 0 && string.Equals(l.Item, order, StringComparison.OrdinalIgnoreCase) ? l.Chance * OrderTimes : l.Chance;
}

/// <summary>One thing the game's data says is in a biome, and how much of it there is compared with the others of its kind.</summary>
public readonly struct Found
{
    public readonly string Item;
    public readonly Source Source;
    public readonly float Amount;

    public Found(string item, Source source, float amount)
    {
        Item = item;
        Source = source;
        Amount = amount;
    }
}
