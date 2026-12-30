using System.Collections.Generic;
using System.Globalization;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Report;

/// <summary>Writes the pages about the base itself: fuel, chores, storage, repairs, ships.</summary>
internal sealed partial class Snapshot
{
    private static string NameOf(Component c)
    {
        Piece? piece = c.GetComponent<Piece>();
        return piece != null ? Text.Localize(piece.m_name) : Utils.GetPrefabName(c.gameObject);
    }

    private void BuildFuel()
    {
        Head(Tab.Fuel, Text.T("fuel_low", lowFuel.Count, Mathf.RoundToInt(Overseer.lowFuelThreshold.Value * 100f)));
        if (lowFuel.Count == 0) Empty(Tab.Fuel, Text.T("fuel_all_good"));
        lowFuel.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach ((string name, Component c, string line) in lowFuel) G(Tab.Fuel, "low_" + name, name).Add(c, line);

        if (!Has(Tiers.FuelRun)) return;
        Head(Tab.Fuel, Text.T("fuel_run"));
        if (fuelNeeded.Count == 0) Plain(Tab.Fuel, Text.T("fuel_run_none"));
        foreach (KeyValuePair<string, int> kv in fuelNeeded)
        {
            string line = Text.Localize(kv.Key) + ": " + kv.Value;
            if (Has(Tiers.Storage))
            {
                int have = InStock(kv.Key);
                line += "  " + Text.Color(Text.T("in_storage", have), have >= kv.Value ? Text.Good : Text.Warn);
            }

            Plain(Tab.Fuel, line);
        }
    }

    /// <summary>The groups were made while collecting; this puts the heading in front.</summary>
    private void BuildChores()
    {
        Counts[Tab.Chores] = choreCount;
        List<Block> chores = For(Tab.Chores);
        chores.Insert(0, new TextBlock("<color=orange>" + Text.T("chores_head", choreCount) + "</color>\n"));
        if (chores.Count == 1) Empty(Tab.Chores, Text.T("chores_none"));
    }

    private void BuildStorage()
    {
        Head(Tab.Storage, Text.T("storage_head", chests, totalSlots - emptySlots, totalSlots));
        if (fullChests.Count == 0)
        {
            Empty(Tab.Storage, Text.T("storage_none_full"));
        }
        else
        {
            Group full = G(Tab.Storage, "full", Text.T("g_full_chests"), Text.Warn);
            foreach (Container c in fullChests)
            {
                full.Add(c, $"{Text.Localize(c.m_name)}  {Text.Color(Where(c), Text.Dim)}");
            }
        }

        if (Automation.Enabled(totem, Automation.JobStock))
        {
            foreach (RunningLow.Short s in RunningLow.Shorts(totem))
            {
                G(Tab.Storage, "low", Text.T("g_running_low"), Text.Warn).Add(s.Chest,
                    $"{Text.Localize(s.Item)}  {s.Have}/{s.Want}  {Text.Color(Text.Localize(s.Chest.m_name) + "  " + Where(s.Chest), Text.Dim)}");
            }
        }
    }

    private List<(string name, SortKey key, string item, Stored stored)>? stockRows;
    private List<KeyValuePair<string, Stored>>? stockLeft; // the same, as it was counted
    private int stockAt = -1;
    private const int StockSlice = 40;

    /// <summary>What is stored, a slice at a time. True when it is all there.</summary>
    private bool BuildStock()
    {
        if (stockRows == null)
        {
            stockRows = new List<(string, SortKey, string, Stored)>(stock.Count);
            stockLeft = new List<KeyValuePair<string, Stored>>(stock);
            return false;
        }

        if (stockRows.Count < stockLeft!.Count)
        {
            for (int n = 0; n < StockSlice && stockRows.Count < stockLeft.Count; n++)
            {
                KeyValuePair<string, Stored> kv = stockLeft[stockRows.Count];
                string name = Text.Localize(kv.Key);
                stockRows.Add((name, Alphabet(name), kv.Key, kv.Value));
            }

            return false;
        }

        if (stockAt < 0)
        {
            stockAt = 0;
            stockRows.Sort((a, b) => SortKey.Compare(a.key, b.key));
            return false;
        }

        if (stockAt == 0) Head(Tab.Storage, Text.T("storage_totals", stock.Count));
        if (stock.Count == 0)
        {
            Empty(Tab.Storage, Text.T("storage_empty"));
        }
        else if (stockAt == 0)
        {
            Plain(Tab.Storage, Text.Color(Text.T("storage_find"), Text.Dim));
        }

        // Click one to see where it is. The list of chests is only written for the ones that get opened.
        int end = Mathf.Min(stockRows.Count, stockAt + StockSlice);
        for (; stockAt < end; stockAt++)
        {
            (string name, SortKey _, string item, Stored stored) = stockRows[stockAt];
            Group g = G(Tab.Storage, "item_" + item, $"{name}: {stored.Total}");
            g.ShowCount = false;
            g.Fill = group =>
            {
                stored.Chests.Sort((a, b) => b.count.CompareTo(a.count));
                foreach ((Container c, int n) in stored.Chests)
                {
                    if (c != null) group.Add(c, $"{Text.Localize(c.m_name)}  ×{n}  {Text.Color(Where(c), Text.Dim)}");
                }
            };
        }

        return stockAt >= stockRows.Count;
    }

    private static readonly Dictionary<string, SortKey> alphabet = new();

    /// <summary>Where a name comes in the alphabet. Worked out once: comparing the names themselves is slow.</summary>
    private static SortKey Alphabet(string name)
    {
        if (alphabet.TryGetValue(name, out SortKey key)) return key;
        if (alphabet.Count > 2000) alphabet.Clear();
        return alphabet[name] = CultureInfo.CurrentCulture.CompareInfo.GetSortKey(name, CompareOptions.IgnoreCase);
    }

    internal const string TargetsId = "targets_";

    private Dictionary<Targets.Kind, List<ItemDrop>>? makeable; // by the base's machines; null when nobody makes anything

    private bool Crafts => Automation.Enabled(totem, Automation.JobCraft) && Overseer.craftMissing.Value;

    /// <summary>What the machines can make, a frame before it is written down.</summary>
    private void FindTargets()
    {
        if (Crafts || Automation.Enabled(totem, Automation.JobSmelt) || Automation.Enabled(totem, Automation.JobCook)) makeable = Targets.Makeable(Ours);
    }

    /// <summary>Production targets: what the base's machines and stations make, how many there are and how many to keep.</summary>
    private void BuildTargets(Dictionary<Targets.Kind, List<ItemDrop>> makeable)
    {
        bool crafts = Crafts;
        Dictionary<string, int> stations = crafts ? Stations() : new Dictionary<string, int>();
        if (makeable.Count + stations.Count == 0) return;
        Head(Tab.Storage, Text.T("targets_head"));
        Plain(Tab.Storage, Text.Color(Text.T("targets_how", Targets.StepFor(null, false), Targets.StepFor(null, true)), Text.Dim));
        var machines = new HashSet<string>(); // what these make isn't crafted
        foreach (KeyValuePair<Targets.Kind, List<ItemDrop>> kv in makeable)
        {
            foreach (ItemDrop item in kv.Value) if (item != null) machines.Add(item.Shared());
            if (!Automation.Enabled(totem, kv.Key == Targets.Kind.Cooking ? Automation.JobCook : Automation.JobSmelt)) continue;
            List<ItemDrop> made = kv.Value;
            TargetGroup(kv.Key.ToString(), Text.T("targets_" + kv.Key.ToString().ToLowerInvariant()), () => made, TargetsSet(made));
        }

        foreach (KeyValuePair<string, int> st in stations)
        {
            // Which recipes there are is only looked up for a group that gets opened.
            List<ItemDrop>? known = null;
            TargetGroup("craft_" + st.Key, Text.T("targets_crafting", Text.Localize(st.Key)), () => known ??= CraftedAt(st.Key, st.Value, machines),
                TargetsSet(SetAt(st.Key, machines)));
        }
    }

    private void TargetGroup(string id, string title, System.Func<List<ItemDrop>> items, string set)
    {
        Group g = G(Tab.Storage, TargetsId + id, title);
        g.ShowCount = false;
        g.Suffix = set;
        g.Fill = group =>
        {
            List<ItemDrop> made = items();
            group.Suffix = TargetsSet(made);
            var rows = new List<(string name, ItemDrop item)>();
            foreach (ItemDrop item in made) if (item != null) rows.Add((Text.Item(item), item));
            rows.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.CurrentCultureIgnoreCase));
            foreach ((string name, ItemDrop item) in rows)
            {
                string prefab = item.gameObject.name;
                int target = Targets.Of(totem, prefab), have = InStock(item.Shared());
                string text = target > 0
                    ? $"{name}: {Text.Color($"{have} / {target}", have >= target ? Text.Good : Text.Warn)}  {Link("target-" + prefab, "-")}"
                    : Text.Color($"{name}: {have}", Text.Dim);
                group.Items.Add(new Ref(null, text + "  " + Link("target+" + prefab, "+")));
            }
        };
    }

    /// <summary>The kinds of crafting station in the base, each with its best level.</summary>
    private Dictionary<string, int> Stations()
    {
        var found = new Dictionary<string, int>();
        foreach (CraftingStation st in CraftingStation.m_allStations)
        {
            if (st == null || st.m_upgrader || !Ours(st)) continue;
            int level = st.GetLevel();
            if (!found.TryGetValue(st.m_name, out int best) || level > best) found[st.m_name] = level;
        }

        return found;
    }

    /// <summary>What you know how to make at this station.</summary>
    private static List<ItemDrop> CraftedAt(string station, int level, HashSet<string> machines)
    {
        var made = new List<ItemDrop>();
        var seen = new HashSet<ItemDrop>();
        Player player = Player.m_localPlayer;
        if (player == null) return made;
        foreach (Recipe recipe in Recipes.All())
        {
            if (At(recipe, station) && recipe.m_minStationLevel <= level && !machines.Contains(recipe.m_item.Shared()) &&
                player.IsRecipeKnown(recipe.m_item.Shared()) && seen.Add(recipe.m_item)) made.Add(recipe.m_item);
        }

        return made;
    }

    /// <summary>Those made at this station that have a target.</summary>
    private List<ItemDrop> SetAt(string station, HashSet<string> machines)
    {
        var made = new List<ItemDrop>();
        foreach (string prefab in Targets.All(totem).Keys)
        {
            if (Tiers.ItemFor(prefab) is not { } item || machines.Contains(item.Shared())) continue;
            foreach (Recipe recipe in Recipes.Options(item.Shared()))
            {
                if (recipe == null || !At(recipe, station) || made.Contains(recipe.m_item)) continue;
                made.Add(recipe.m_item);
            }
        }

        return made;
    }

    private static bool At(Recipe recipe, string station) =>
        Automation.Craftable(recipe) && recipe.m_craftingStation != null && recipe.m_craftingStation.m_name == station;

    private string TargetsSet(List<ItemDrop> made)
    {
        int n = 0;
        foreach (ItemDrop item in made) if (item != null && Targets.Of(totem, item.gameObject.name) > 0) n++;
        return n > 0 ? Text.Color(Text.T("targets_set", n), Text.Gold) : "";
    }

    /// <summary>From the first tier on, counting the base's storage once it can.</summary>
    private void BuildShopping(Player player)
    {
        ShoppingList.Build(this, player, totem, Has(Tiers.Storage), out int toCollect);
        Counts[Tab.Shopping] = toCollect;
    }

    private void BuildRepairs()
    {
        damaged.Sort((a, b) => a.hp.CompareTo(b.hp));
        Head(Tab.Repairs, Text.T("repairs_head", damaged.Count, pieceCount, Mathf.RoundToInt(Overseer.repairThreshold.Value * 100f)));
        if (damaged.Count == 0) Empty(Tab.Repairs, Text.T("repairs_none"));
        foreach ((float hp, WearNTear w) in damaged)
        {
            string name = NameOf(w);
            G(Tab.Repairs, "dmg_" + name, name).Add(w, $"{Text.Color($"{Mathf.RoundToInt(hp * 100f)}%", Text.Warn)}  {Text.Color(Where(w), Text.Dim)}");
        }

        Counts[Tab.Repairs] = damaged.Count;
        if (weathering.Count == 0) return;
        Group wet = G(Tab.Repairs, "weathering", Text.T("repairs_weathering", weathering.Count), Text.Warn);
        foreach (WearNTear w in weathering) wet.Add(w, $"{NameOf(w)}  {Text.Color(Where(w), Text.Dim)}");
    }

    private void BuildShips()
    {
        Head(Tab.Ships, Text.T("ships_head", ships.Count));
        if (ships.Count == 0)
        {
            Empty(Tab.Ships, Text.T("ships_none"));
        }

        foreach (Ship s in ships)
        {
            WearNTear? w = s.GetComponent<WearNTear>();
            float hp = w != null ? w.GetHealthPercentage() : 1f;
            string name = NameOf(s);
            G(Tab.Ships, "ship_" + name, name).Add(s,
                $"{Text.Color($"{Mathf.RoundToInt(hp * 100f)}%", hp < 0.999f ? Text.Warn : Text.Good)}  {Text.Color(Where(s), Text.Dim)}");
        }

        Head(Tab.Ships, Text.T("portals_head", portals.Count));
        if (portals.Count == 0)
        {
            Empty(Tab.Ships, Text.T("portals_none"));
        }

        foreach (TeleportWorld t in portals)
        {
            string tag = t.GetText();
            string name = tag.Length > 0 ? $"\"{tag}\"" : Text.T("portal_untagged");
            bool linked = t.HaveTarget();
            G(Tab.Ships, linked ? "portal_linked" : "portal_unlinked", Text.T(linked ? "g_portal_linked" : "g_portal_unlinked"), linked ? Text.Good : Text.Warn)
                .Add(t, $"{name}  {Text.Color(Where(t), Text.Dim)}");
        }
    }
}
