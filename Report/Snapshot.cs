using System.Collections.Generic;
using Overseer.Base;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

internal enum Tab
{
    Summary,
    Home,
    Fuel,
    Chores,
    Storage,
    Shopping,
    Repairs,
    Animals,
    Ships,
    Raids,
    Problems,
    Access,
    Loadout,
    Log,
    Minions,
    Bases,
    Priorities
}

/// <summary>
/// Gathers one report for a base, a little each frame, so no single frame pays for the whole base.
/// Only runs while the report is open.
/// </summary>
internal sealed partial class Snapshot
{
    public static readonly Tab[] AllTabs =
    {
        Tab.Summary, Tab.Home, Tab.Fuel, Tab.Chores, Tab.Storage, Tab.Loadout, Tab.Shopping, Tab.Repairs, Tab.Animals, Tab.Ships, Tab.Raids, Tab.Log, Tab.Minions,
        Tab.Priorities, Tab.Bases, Tab.Access, Tab.Problems
    };

    private const int RepairSlice = 1500;

    private readonly OverseerTotem totem;
    private readonly Vector3 center;
    private readonly int tier;
    private int stage, part; // some stages take more than one frame
    private int repairIndex;

    public readonly Dictionary<Tab, int> Counts = new();

    // Collected data
    private readonly List<string> home = new();
    private readonly Dictionary<string, int> fuelNeeded = new();
    private readonly Dictionary<string, Stored> stock = new();

    /// <summary>One kind of item in the base's chests: how many, and where.</summary>
    private sealed class Stored
    {
        public int Total;
        public readonly List<(Container chest, int count)> Chests = new(1);

        public void Add(Container c, int n)
        {
            Total += n;
            int last = Chests.Count - 1;
            if (last >= 0 && ReferenceEquals(Chests[last].chest, c)) Chests[last] = (c, Chests[last].count + n);
            else Chests.Add((c, n));
        }
    }

    private int InStock(string item) => stock.TryGetValue(item, out Stored? s) ? s.Total : 0;
    private int chests;
    private int emptySlots;
    private int totalSlots;
    private readonly List<(float hp, WearNTear w)> damaged = new();
    private readonly List<WearNTear> known = new(); // the damaged ones, while they are looked at
    private readonly List<WearNTear> weathering = new();
    private int pieceCount;
    private readonly List<GameObject> diagnosable = new();

    /// <summary>Each tab's content, as text and groups the player can open and click.</summary>
    public readonly Dictionary<Tab, List<Block>> Blocks = new();

    /// <summary>Every group by id, so a click in the report can find what it points at.</summary>
    public readonly Dictionary<string, Group> Groups = new();

    public bool Done { get; private set; }

    public OverseerTotem Totem => totem;

    private readonly bool alertsOnly;

    /// <summary>Set for the report built at once when the page opens: it reuses earlier Hearth Sense answers instead of asking again.</summary>
    private readonly bool quick;

    public Snapshot(OverseerTotem totem, bool alertsOnly = false, bool ignoreTiers = false, bool quick = false)
    {
        this.quick = quick;
        this.alertsOnly = alertsOnly;
        this.totem = totem;
        center = totem.transform.position;
        tier = ignoreTiers ? Tiers.Max : totem.EffectiveTier;
    }

    private bool In(Component? c) => c != null && totem.Keeps(c.transform.position) && Registry.Built(c) && Access.Mine(c.transform.position);

    /// <summary>In the base, and from a biome whose extension is built.</summary>
    private bool Ours(Component? c) => In(c) && Has(Tiers.LevelOf(c!.gameObject));

    private string Where(Component c) => alertsOnly ? "" : Text.Where(center, c.transform.position);

    private bool Has(int feature) => tier >= feature;

    /// <summary>Does the next piece of work. Returns true when the report is complete.</summary>
    public bool Step(Player player)
    {
        if (Done) return true;
        if (totem == null || !totem.Valid)
        {
            Done = true;
            return true;
        }

        // A HUD alert only needs a few numbers: no texts, ships, animals or shopping list.
        if (alertsOnly && stage == 0) stage = 1;
        if (alertsOnly && stage > 4) CountForAlerts();
        else if (!Work(player)) part++;
        else
        {
            stage++;
            part = 0;
        }

        return Done;
    }

    /// <summary>One part of a stage. The pages are written one or two a frame: they are the costliest part of a refresh. True when the stage is over.</summary>
    private bool Work(Player player)
    {
        switch (stage)
        {
            case 0: CollectHome(player); return true;
            case 1: CollectFuel(); return true;
            case 2: if (Has(Tiers.Chores)) CollectChores(); return true;
            case 3: if (Has(Tiers.Storage)) CollectStorage(); return true;
            case 4: return !Has(Tiers.Repairs) || CollectRepairs();
            case 5:
                if (Has(Tiers.Ships)) CollectShipsAndPortals();
                if (Has(Tiers.Animals)) CollectAnimals();
                return true;
            case 6:
                // Hearth Sense checks one machine per frame, a few per refresh; the answers are kept between refreshes.
                // Only while the Problems page is the one being read: each Hearth Sense check can take tens of ms.
                return quick || !ReportPage.ProblemsVisible || !Has(Tiers.Problems) || !Integrations.HearthSense || Problems.Step(this, player, diagnosable);
            case 7:
                if (Has(Tiers.LowFuel)) BuildFuel();
                if (Has(Tiers.Chores)) BuildChores();
                return true;
            case 8:
                if (!Has(Tiers.Storage)) return true;
                if (part == 0) BuildStorage();
                else if (part == 1 && Overseer.targets.Value) FindTargets();
                else if (part == 2 && makeable != null) BuildTargets(makeable);
                return part > 2 && BuildStock();
            case 9: if (Overseer.featShopping.Value) BuildShopping(player); return true;
            case 10: if (Has(Tiers.Storage) && Overseer.featRestock.Value) BuildLoadout(player); return true;
            case 11: if (Has(Tiers.Storage) && Overseer.featLog.Value) BuildLog(); return true;
            case 12:
                if (!Has(Tiers.Storage) || !Overseer.JobsRun) return true;
                if (Overseer.helpers.Value) BuildMinions();
                if (Works.On) BuildPriorities();
                return true;
            case 13: if (Overseer.featBases.Value) AllBases.Build(For(Tab.Bases), Groups, player); return true;
            case 14: if (Has(Tiers.Repairs)) BuildRepairs(); return true;
            case 15:
                if (Has(Tiers.Ships)) BuildShips();
                if (Has(Tiers.Raids)) BuildRaids();
                if (Has(Tiers.Problems) && (Integrations.HearthSense || ReportPage.Lists(Tab.Problems)))
                {
                    Problems.Build(this, out int problems);
                    Counts[Tab.Problems] = problems;
                }

                return true;
            case 16: BuildAccess(); return true;
            default:
                BuildSummary(player);
                return Done = true;
        }
    }

    private void CountForAlerts()
    {
        if (Has(Tiers.Chores)) Counts[Tab.Chores] = choreCount;
        if (Has(Tiers.Repairs)) Counts[Tab.Repairs] = damaged.Count;
        if (Has(Tiers.Raids))
        {
            // When the last attack began, not how many there were: the log keeps 15, so that number stops going up.
            List<RaidEntry> raids = RaidLog.Get(totem);
            Counts[Tab.Raids] = raids.Count > 0 ? (int)raids[raids.Count - 1].Start : 0;
        }

        Done = true;
    }

    // --- Blocks ---------------------------------------------------------------------------------------------

    internal List<Block> For(Tab tab)
    {
        if (!Blocks.TryGetValue(tab, out List<Block>? list))
        {
            Blocks[tab] = list = new List<Block>();
        }

        return list;
    }

    internal void Head(Tab tab, string text)
    {
        List<Block> list = For(tab);
        list.Add(new TextBlock((list.Count > 0 ? "\n" : "") + "<color=orange>" + text + "</color>\n"));
    }

    /// <summary>Same lines counted once each, in the order first seen.</summary>
    private static List<(string, int)> Tally(List<string> lines)
    {
        var result = new List<(string, int)>();
        foreach (string line in lines)
        {
            int i = result.FindIndex(r => r.Item1 == line);
            if (i >= 0) result[i] = (line, result[i].Item2 + 1);
            else result.Add((line, 1));
        }

        return result;
    }

    internal void Plain(Tab tab, string text) => For(tab).Add(new TextBlock(text + "\n"));

    internal void Empty(Tab tab, string text) => Plain(tab, Text.Color(text, Text.Dim));

    /// <summary>The group with this id in this tab, made on first use.</summary>
    internal Group G(Tab tab, string id, string title, string color = "")
    {
        id = (int)tab + "." + id;
        if (!Groups.TryGetValue(id, out Group? g))
        {
            g = new Group(id, title, color);
            Groups[id] = g;
            For(tab).Add(g);
        }

        return g;
    }

    /// <summary>A tab as plain text with every group open, for the API.</summary>
    internal string PlainText(Tab tab) => Blocks.TryGetValue(tab, out List<Block>? list) ? Report.Blocks.Render(list, null, false) : "";

    internal static string Link(string id, string label) => $"<link=\"a:{id}\"><color=#ffd27a>[{label}]</color></link>";
}
