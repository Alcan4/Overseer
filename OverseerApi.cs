using System;
using System.Collections.Generic;
using Overseer.Base;
using Overseer.Report;
using UnityEngine;

namespace Overseer;

/// <summary>A base: one loaded Overseer and the area it watches.</summary>
public sealed class OverseerBase
{
    internal OverseerBase(OverseerTotem totem) => Totem = totem;

    internal OverseerTotem Totem { get; }

    /// <summary>False once the Overseer is unloaded or destroyed. Don't keep using an old instance after that.</summary>
    public bool IsValid => Totem != null && Totem.Valid;

    /// <summary>The Overseer's network id, stable across sessions.</summary>
    public ZDOID Id => IsValid ? Totem.NView.GetZDO().m_uid : ZDOID.None;

    public Vector3 Position => IsValid ? Totem.transform.position : Vector3.zero;

    /// <summary>The tier built, 1 to 8. Features follow <see cref="EffectiveTier"/>.</summary>
    public int Tier => IsValid ? Totem.Tier : 0;

    /// <summary>The tier features are unlocked for, which is 8 when "Unlock Everything" is on.</summary>
    public int EffectiveTier => IsValid ? Totem.EffectiveTier : 0;

    /// <summary>How far the base reaches, in metres, measured flat (height is ignored).</summary>
    public float Radius => IsValid ? Totem.Radius : 0f;

    public Bounds Bounds => new(Position, new Vector3(Radius * 2f, 2000f, Radius * 2f));

    public bool Contains(Vector3 point) => IsValid && Totem.Contains(point);
}

/// <summary>A chest inside a base and what it holds.</summary>
public sealed class OverseerChest
{
    public Container Container { get; internal set; } = null!;
    public string Name { get; internal set; } = "";
    public Vector3 Position { get; internal set; }
    public bool IsFull { get; internal set; }
    public int EmptySlots { get; internal set; }

    /// <summary>Item counts keyed by the item's shared name token, such as "$item_wood".</summary>
    public IReadOnlyDictionary<string, int> Contents { get; internal set; } = new Dictionary<string, int>();
}

/// <summary>One line on the shopping list.</summary>
public sealed class OverseerShoppingEntry
{
    public bool IsPiece { get; internal set; }

    /// <summary>The item or piece prefab name, such as "ArmorPaddedCuirass" or "piece_stonecutter".</summary>
    public string Prefab { get; internal set; } = "";

    /// <summary>Target quality for items (crafted from scratch up to it). Always 1 for pieces.</summary>
    public int Quality { get; internal set; }

    /// <summary>How many crafts or pieces are planned.</summary>
    public int Count { get; internal set; }
}

/// <summary>
/// API for other mods. All of it only reads, but for <see cref="SetMinionAway"/> and
/// <see cref="SetMinionAdventuring"/>. Soft-depend on "xyz.alcan.overseer" and either reference Overseer.dll or call this class
/// through reflection. Everything here is computed when you ask for it, from machines the game has loaded; nothing scans the
/// world. Call it from Unity's main thread. See docs/API.md for a guide.
/// </summary>
public static class OverseerApi
{
    public const string Guid = "xyz.alcan.overseer";
    public const int ApiVersion = 2;

    /// <summary>An Overseer was loaded (or built).</summary>
    public static event Action<OverseerBase>? BaseLoaded;

    /// <summary>An Overseer was unloaded or destroyed. The instance is no longer valid when this fires.</summary>
    public static event Action<OverseerBase>? BaseUnloaded;

    /// <summary>An Overseer was upgraded by the local player. Arguments: the base and its new tier.</summary>
    public static event Action<OverseerBase, int>? TierChanged;

    /// <summary>A machine (fire, smelter, chest, ...) was loaded. It may be outside every base.</summary>
    public static event Action<MonoBehaviour>? MachineLoaded;

    /// <summary>A machine was unloaded or destroyed.</summary>
    public static event Action<MonoBehaviour>? MachineUnloaded;

    /// <summary>The open report finished a refresh. Arguments: the base and the counts per section (see <see cref="GetReportCounts"/>).</summary>
    public static event Action<OverseerBase, IReadOnlyDictionary<string, int>>? ReportRefreshed;

    /// <summary>The local player's shopping list changed.</summary>
    public static event Action? ShoppingListChanged;

    private static readonly Dictionary<OverseerTotem, OverseerBase> wrappers = new();

    // --- Bases -------------------------------------------------------------------------------------------------

    /// <summary>Every loaded Overseer.</summary>
    public static List<OverseerBase> GetBases()
    {
        var list = new List<OverseerBase>();
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem != null && totem.Valid)
            {
                list.Add(Wrap(totem));
            }
        }

        return list;
    }

    /// <summary>The base containing this point (the closest Overseer if several overlap), or null.</summary>
    public static OverseerBase? GetBaseAt(Vector3 point)
    {
        OverseerTotem? totem = OverseerTotem.Find(point);
        return totem != null && totem.Contains(point) ? Wrap(totem) : null;
    }

    public static bool IsInBase(Vector3 point) => GetBaseAt(point) != null;

    // --- Machines ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Loaded machines of one kind inside the base. Supported kinds: Fireplace, Smelter, Fermenter, Beehive, CookingStation,
    /// Container, Ship, TeleportWorld, Pickable (planted crops only), CraftingStation, Bed, Turret, ShieldGenerator, SapCollector.
    /// </summary>
    public static List<T> GetMachines<T>(OverseerBase area) where T : MonoBehaviour
    {
        var list = new List<T>();
        if (!area.IsValid)
        {
            return list;
        }

        IEnumerable<MonoBehaviour>? set = typeof(T).Name switch
        {
            nameof(Fireplace) => Registry.Fires,
            nameof(Smelter) => Registry.Smelters,
            nameof(Fermenter) => Registry.Fermenters,
            nameof(Beehive) => Registry.Beehives,
            nameof(CookingStation) => Registry.CookingStations,
            nameof(Container) => Registry.Containers,
            nameof(Ship) => Registry.Ships,
            nameof(TeleportWorld) => Registry.Portals,
            nameof(Pickable) => Registry.Crops,
            nameof(CraftingStation) => Registry.Stations,
            nameof(Bed) => Registry.Beds,
            nameof(Turret) => Registry.Turrets,
            nameof(ShieldGenerator) => Registry.Shields,
            nameof(SapCollector) => Registry.SapCollectors,
            _ => null
        };
        if (set == null)
        {
            return list;
        }

        foreach (MonoBehaviour m in set)
        {
            if (m is T t && m != null && area.Contains(m.transform.position))
            {
                list.Add(t);
            }
        }

        return list;
    }

    // --- Storage -----------------------------------------------------------------------------------------------

    /// <summary>The chests in the base that the local player can open, and their contents.</summary>
    public static List<OverseerChest> GetChests(OverseerBase area)
    {
        var list = new List<OverseerChest>();
        foreach (Container c in GetMachines<Container>(area))
        {
            Inventory? inv = c.m_nview.Live() && Access.Mine(c) ? c.GetInventory() : null;
            if (inv == null)
            {
                continue;
            }

            var contents = new Dictionary<string, int>();
            foreach (ItemDrop.ItemData item in inv.GetAllItems())
            {
                contents.TryGetValue(item.m_shared.m_name, out int n);
                contents[item.m_shared.m_name] = n + item.m_stack;
            }

            int empty = inv.GetEmptySlots();
            list.Add(new OverseerChest
            {
                Container = c, Name = c.m_name, Position = c.transform.position, IsFull = empty == 0, EmptySlots = empty, Contents = contents
            });
        }

        return list;
    }

    /// <summary>Everything stored in the base's chests the local player can open, keyed by shared name token such as "$item_wood".</summary>
    public static Dictionary<string, int> GetStorageTotals(OverseerBase area)
    {
        var totals = new Dictionary<string, int>();
        foreach (OverseerChest chest in GetChests(area))
        {
            foreach (KeyValuePair<string, int> kv in chest.Contents)
            {
                totals.TryGetValue(kv.Key, out int n);
                totals[kv.Key] = n + kv.Value;
            }
        }

        return totals;
    }

    // --- Report ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Builds the base report now, in one go, ignoring tier locks, and returns the count per section:
    /// "Home", "Fuel" (low on fuel), "Chores", "Storage" (full chests), "Shopping" (materials still to collect),
    /// "Repairs", "Ships" (ships and portals), "Raids", "Problems", "Loadout" (things under what the player wants to carry). This
    /// walks every machine in the base, so call it
    /// when something happens rather than every frame.
    /// </summary>
    public static Dictionary<string, int> GetReportCounts(OverseerBase area) => BuildReport(area).counts;

    /// <summary>The same report as <see cref="GetReportCounts"/>, as the localized rich text each section shows.</summary>
    public static Dictionary<string, string> GetReportTexts(OverseerBase area) => BuildReport(area).texts;

    private static (Dictionary<string, int> counts, Dictionary<string, string> texts) BuildReport(OverseerBase area)
    {
        var counts = new Dictionary<string, int>();
        var texts = new Dictionary<string, string>();
        Player? player = Player.m_localPlayer;
        if (!area.IsValid || player == null)
        {
            return (counts, texts);
        }

        var snapshot = new Snapshot(area.Totem, alertsOnly: false, ignoreTiers: true);
        while (!snapshot.Step(player))
        {
        }

        foreach (KeyValuePair<Tab, int> kv in snapshot.Counts) counts[kv.Key.ToString()] = kv.Value;
        foreach (Tab tab in snapshot.Blocks.Keys) texts[tab.ToString()] = snapshot.PlainText(tab);
        return (counts, texts);
    }

    // --- Shopping list -----------------------------------------------------------------------------------------

    /// <summary>The local player's shopping list.</summary>
    public static List<OverseerShoppingEntry> GetShoppingList()
    {
        var list = new List<OverseerShoppingEntry>();
        foreach (ShoppingList.Entry e in ShoppingList.Entries)
        {
            list.Add(new OverseerShoppingEntry { IsPiece = e.IsPiece, Prefab = e.Prefab, Quality = e.Quality, Count = e.Count });
        }

        return list;
    }

    /// <summary>Total materials the shopping list needs, keyed by shared name token, before subtracting anything owned.</summary>
    public static Dictionary<string, int> GetShoppingNeeds() => ShoppingList.Needs();

    // --- Minions (since version 2) -----------------------------------------------------------------------------

    private static OverseerTotem? TotemAt(Vector3 point) => GetBaseAt(point)?.Totem;

    private static bool Minion(Vector3 point, int place, out OverseerTotem totem)
    {
        totem = TotemAt(point)!;
        return totem != null && place >= 0 && place < Greylings.Crew(totem);
    }

    /// <summary>How many minions the base at this point has, with those that are away. 0 where no base is.</summary>
    public static int GetMinionCount(Vector3 point) => TotemAt(point) is { } totem ? Greylings.Crew(totem) : 0;

    /// <summary>The name of the minion on this place in the crew, from 0. "" when there is none.</summary>
    public static string GetMinionName(Vector3 point, int place) => Minion(point, place, out OverseerTotem totem) ? MinionNames.Of(totem, place) : "";

    /// <summary>Its trade: 0 cooking, 1 crafting, 2 gem cutting, 3 farming, 4 repairs, 5 tending machines, 6 hauling; -1 for none.</summary>
    public static int GetMinionTrade(Vector3 point, int place) => Minion(point, place, out OverseerTotem totem) ? Trades.Trade(totem, place) : -1;

    /// <summary>How good it is at one kind of work, numbered as the trades are, 0 to 100. 0 when there is no such minion or kind, or while "Minions Learn" is off.</summary>
    public static int GetMinionSkill(Vector3 point, int place, int skill) =>
        Trades.On && skill is >= 0 and < Trades.Count && Minion(point, place, out OverseerTotem totem) ? Trades.Level(totem, place, skill) : 0;

    /// <summary>When it is back, in ZNet.GetTimeSeconds. 0 when it isn't away.</summary>
    public static double GetMinionAwayUntil(Vector3 point, int place) => Minion(point, place, out OverseerTotem totem) ? Away.Until(totem, place) : 0.0;

    /// <summary>
    /// Sends a minion off until this time, in ZNet.GetTimeSeconds: it does no jobs, isn't seen and comes back by itself. A time
    /// that is over brings it back now. The PC that runs the Overseer makes the change, so it can take a moment to show.
    /// </summary>
    /// <param name="why">For the report, in the player's language, such as "on an expedition".</param>
    /// <returns>False when no such minion is there. The local player also needs access to the base, or nothing happens.</returns>
    public static bool SetMinionAway(Vector3 point, int place, double until, string why)
    {
        if (!Minion(point, place, out OverseerTotem totem)) return false;
        Away.Set(totem, place, until, why ?? "");
        return true;
    }

    /// <summary>The minion while it is out to be seen, else null. Look again each time: it comes and goes.</summary>
    public static GameObject? GetMinionFigure(Vector3 point, int place) =>
        Minion(point, place, out OverseerTotem totem) && GreylingHelper.Find(totem, place) is { } h ? h.gameObject : null;

    /// <summary>How good it is at adventuring, 0 to 100. 0 while the setting "Minions Learn" is off.</summary>
    public static float GetMinionAdventuring(Vector3 point, int place) => Minion(point, place, out OverseerTotem totem) ? Adventures.Of(totem, place) : 0f;

    /// <summary>Raises its adventuring to this, up to 100; it never goes down. Shown with its other skills.</summary>
    /// <returns>False when no such minion is there or minions don't learn.</returns>
    public static bool SetMinionAdventuring(Vector3 point, int place, float skill)
    {
        if (!Trades.On || !Minion(point, place, out OverseerTotem totem)) return false;
        Adventures.Set(totem, place, skill);
        return true;
    }

    // --- Adventurer guild (since version 2) --------------------------------------------------------------------

    private static IEnumerable<Guild.GuildLedger> Guilds(Vector3 point, float range)
    {
        if (!Guild.Guilds.On) yield break;
        foreach (Guild.GuildLedger g in Guild.GuildLedger.All) if (g.Valid && (g.transform.position - point).sqrMagnitude <= range * range) yield return g;
    }

    /// <summary>The chests of all guild ledgers this close, also those a player has open. A new list; empty when there are none.</summary>
    public static List<Container> GetGuildChests(Vector3 point, float range)
    {
        var chests = new List<Container>();
        foreach (Guild.GuildLedger g in Guilds(point, range)) foreach (Container c in g.Hall.Every) if (!chests.Contains(c)) chests.Add(c);
        return chests;
    }

    /// <summary>
    /// The first open biome a guild this close could bring this item from, by its name in the guild's rules, such as "Swamp".
    /// "" when no ledger is near, its tables aren't made yet, or the item is in none of them.
    /// </summary>
    public static string GetGuildBiome(Vector3 point, float range, string item)
    {
        foreach (Guild.GuildLedger _ in Guilds(point, range))
        {
            foreach (string biome in Guild.LootRules.Order)
            {
                if (Guild.LootTables.Open(biome) && Guild.LootTables.Of(biome) is { } table && table.Loots.Exists(l => string.Equals(l.Item, item, StringComparison.OrdinalIgnoreCase))) return biome;
            }

            break;
        }

        return "";
    }

    // --- Pages, pace and chests for other mods (since version 2) ----------------------------------------------

    /// <summary>
    /// One more page in the report, called by an id of yours; the same id again replaces it. All three are only called while the report is
    /// open, with the Overseer's position.
    /// </summary>
    /// <param name="title">Its name in the list, in the player's language.</param>
    /// <param name="rows">Each row is its text, then a label and a command for each button. TMP tags and line breaks are fine. No rows: this
    /// base doesn't have the page. Asked about once a second while the page is read, so it should be cheap.</param>
    /// <param name="clicked">Gets the command of the button that was clicked, by a player with access to the base.</param>
    /// <returns>False when something is missing.</returns>
    public static bool AddPage(string id, Func<string> title, Func<Vector3, List<string[]>> rows, Action<Vector3, string> clicked)
    {
        if (string.IsNullOrEmpty(id) || title == null || rows == null || clicked == null) return false;
        ExtraPages.Add(id, title, rows, clicked);
        return true;
    }

    /// <summary>
    /// How fast a minion walks and works: 1 is normal, 0.8 a fifth slower, from 0.25 to 2. It lasts ten minutes and isn't saved, so say it
    /// again now and then. It counts on the PC that runs the base, so say it on every PC, or on that one.
    /// </summary>
    public static void SetMinionPace(Vector3 point, int place, float pace)
    {
        if (Minion(point, place, out OverseerTotem totem)) Paces.Set(totem, place, pace);
    }

    /// <summary>
    /// The base's chests that minions take from: not private ones, not those set to hands off, for the shopping list or closed to them by a ward or the
    /// rules. A new list; nothing in them is counted.
    /// </summary>
    public static List<Container> GetWorkChests(Vector3 point)
    {
        var chests = new List<Container>();
        if (TotemAt(point) is not { } totem) return chests;
        foreach (Container c in Registry.ChestsIn(totem)) if (c != null && c.m_nview.Live() && Access.Chest(totem, c) && Sorting.ModeOf(c) != Sorting.Mode.Shopping) chests.Add(c);
        return chests;
    }

    // --- Internal hooks ----------------------------------------------------------------------------------------

    internal static OverseerBase Wrap(OverseerTotem totem)
    {
        if (!wrappers.TryGetValue(totem, out OverseerBase? area))
        {
            wrappers[totem] = area = new OverseerBase(totem);
        }

        return area;
    }

    internal static void OnBaseLoaded(OverseerTotem totem) => Raise(() => BaseLoaded?.Invoke(Wrap(totem)));

    internal static void OnBaseUnloaded(OverseerTotem totem)
    {
        if (wrappers.TryGetValue(totem, out OverseerBase? area))
        {
            wrappers.Remove(totem);
            Raise(() => BaseUnloaded?.Invoke(area));
        }
    }

    internal static void OnTierChanged(OverseerTotem totem, int tier) => Raise(() => TierChanged?.Invoke(Wrap(totem), tier));

    internal static void OnMachineLoaded(MonoBehaviour m)
    {
        if (MachineLoaded != null) Raise(() => MachineLoaded?.Invoke(m));
    }

    internal static void OnMachineUnloaded(MonoBehaviour m)
    {
        if (MachineUnloaded != null) Raise(() => MachineUnloaded?.Invoke(m));
    }

    internal static void OnReportRefreshed(OverseerTotem totem, Dictionary<Tab, int> counts)
    {
        if (ReportRefreshed == null)
        {
            return;
        }

        var named = new Dictionary<string, int>();
        foreach (KeyValuePair<Tab, int> kv in counts) named[kv.Key.ToString()] = kv.Value;
        Raise(() => ReportRefreshed?.Invoke(Wrap(totem), named));
    }

    internal static void OnShoppingListChanged()
    {
        Base.Sorting.ShopDirty();
        Raise(() => ShoppingListChanged?.Invoke());
    }

    /// <summary>A listener that throws never breaks Overseer.</summary>
    private static void Raise(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"An Overseer API listener threw: {e}");
        }
    }
}
