using System.Collections.Generic;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// Tier 6: work the whole base from the report. Fuel comes from the base's chests first, then from your own inventory.
/// Runs only when clicked.
/// </summary>
internal static class RemoteWork
{
    /// <summary>What the machines of a base still take of one fuel.</summary>
    private sealed class Want
    {
        public string Name = "";
        public int Units;
        public readonly List<(int units, System.Action<int> add)> Machines = new();
    }

    /// <summary>How many of an item automation can use from the base's chests. Shopping chests are for you, so only crafting counts them.</summary>
    internal static int InChests(OverseerTotem totem, string item, bool shoppingToo = false) => ChestCounts.Of(totem, item, shoppingToo);

    // Fuel all waits a moment when chests or machines have to be handed over by another player's PC first.
    private static OverseerTotem? fuelAt;
    private static float fuelTime;
    private const float FuelWait = 1.5f;

    public static void FuelAll(Player player, OverseerTotem totem)
    {
        if (fuelAt is null) FuelAll(player, totem, true);
    }

    private static void FuelAll(Player player, OverseerTotem totem, bool mayWait)
    {
        int requests = Handover.Requests;
        Dictionary<string, Want> wants = Wants(totem, mayWait, out bool foreign);
        if (wants.Count == 0)
        {
            Text.Center(player, foreign ? "$msg_inuse" : Text.T("fuel_all_none"));
            return;
        }

        if (mayWait)
        {
            foreach (KeyValuePair<string, Want> kv in wants) CanTake(totem, kv.Key, kv.Value.Units, Access.Dest.UsedUp); // asks for the chests it will need
            if (Handover.Requests != requests)
            {
                fuelAt = totem;
                fuelTime = Time.time + FuelWait;
                return;
            }

            if (foreign)
            {
                FuelAll(player, totem, false); // the ones nobody will hand over are left out
                return;
            }
        }

        int added = 0, machines = 0;
        var shortOf = new List<string>();
        foreach (KeyValuePair<string, Want> kv in wants)
        {
            int got = Take(player, totem, kv.Key, kv.Value.Units, Access.Dest.UsedUp);
            if (got < kv.Value.Units) shortOf.Add(kv.Value.Name);
            foreach ((int units, System.Action<int> add) in kv.Value.Machines)
            {
                int give = Mathf.Min(units, got);
                if (give <= 0) break;
                got -= give;
                added += give;
                machines++;
                add(give);
            }
        }

        string msg = added > 0 ? Text.T("fuel_all_done", added, machines) : Text.T("fuel_all_none");
        if (shortOf.Count > 0) msg += "\n" + Text.T("fuel_all_short", Lines.Few(shortOf, 5));
        Text.Center(player, msg);
    }

    /// <summary>
    /// What every fire, smelter and cooking station in the base still takes, by the fuel's shared name. Those another PC runs are asked
    /// for, and only counted while there is still time to wait for them.
    /// </summary>
    private static Dictionary<string, Want> Wants(OverseerTotem totem, bool mayWait, out bool foreign)
    {
        var wants = new Dictionary<string, Want>();
        bool others = false;
        void Add(ZNetView nview, ItemDrop? fuel, float missing, System.Action<int> add)
        {
            int units = Mathf.FloorToInt(missing);
            if (fuel == null || units < 1 || !Access.Mine(nview.transform.position)) return;
            if (!Handover.Ours(nview))
            {
                others = true;
                if (!mayWait) return;
            }

            string name = fuel.Shared();
            if (!wants.TryGetValue(name, out Want? want)) wants[name] = want = new Want { Name = Text.Item(fuel) };
            want.Units += units;
            want.Machines.Add((units, add));
        }

        foreach (Fireplace f in Registry.Fires)
        {
            if (f != null && f.m_nview.Live() && Registry.Built(f) && totem.Keeps(f.transform.position) && !f.m_infiniteFuel && f.m_canRefill)
            {
                Add(f.m_nview, f.m_fuelItem, f.m_maxFuel - f.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel), n => Automation.AddFuel(f, n));
            }
        }

        foreach (Smelter s in Registry.Smelters)
        {
            if (s != null && s.m_nview.Live() && totem.Keeps(s.transform.position))
            {
                Add(s.m_nview, s.m_fuelItem, s.m_maxFuel - s.GetFuel(), n => Automation.AddFuel(s, n));
            }
        }

        foreach (CookingStation c in Registry.CookingStations)
        {
            if (c != null && c.m_nview.Live() && totem.Keeps(c.transform.position) && c.m_useFuel)
            {
                Add(c.m_nview, c.m_fuelItem, c.m_maxFuel - c.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel), n => Automation.AddFuel(c, n));
            }
        }

        foreign = others;
        return wants;
    }

    // Which chests are used up first: ordinary and drop-off ones, then stocked ones, and shopping chests only for crafting.
    private const int LastPass = 1, ShoppingPass = 2;

    private static int PassOf(Container c) => Sorting.ModeOf(c) switch
    {
        Sorting.Mode.Stocked => 1,
        Sorting.Mode.Shopping => ShoppingPass,
        _ => 0
    };

    private static bool Open(OverseerTotem totem, Container c, int pass, Access.Dest to) =>
        c != null && totem.Keeps(c.transform.position) && c.m_nview.Live() && !Handover.Unavailable(c) && PassOf(c) == pass && Access.Ready &&
        Access.Chest(totem, c) && to.Takes(Access.GuardAt(c.transform.position)) && c.GetInventory() != null;

    /// <summary>
    /// The chest the next one of this item will come from, if any. When only chests run by another PC have it, asks for
    /// one of those: none now, but there will be one next time. One the minions found no way to only when no other has it.
    /// </summary>
    internal static Container? SourceOf(OverseerTotem totem, string item, Access.Dest to, bool shoppingToo = false)
    {
        if (ChestCounts.Of(totem, item, shoppingToo) <= 0) return null;
        Container? foreign = null, shut = null;
        for (int pass = 0; pass <= (shoppingToo ? ShoppingPass : LastPass); pass++)
        {
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (!ChestCounts.Holds(totem, c, item) || !Open(totem, c, pass, to) || c.GetInventory().CountItems(item) <= 0) continue;
                if (!c.m_nview.IsOwner()) foreign ??= c;
                else if (!Enclosure.Known(totem, c.transform.position)) return c;
                else shut ??= c;
            }
        }

        if (shut != null) return shut;
        if (foreign != null) Handover.Ours(foreign);
        return null;
    }

    /// <summary>Whether this many can be taken right now. Unlike the count, leaves out chests someone has open or another PC runs.</summary>
    internal static bool CanTake(OverseerTotem totem, string item, int amount, Access.Dest to, bool shoppingToo = false)
    {
        if (amount > 0 && ChestCounts.Of(totem, item, shoppingToo) <= 0) return false; // with too few, those chests are still asked for
        int promised = 0; // in chests that were just asked for
        for (int pass = 0; pass <= (shoppingToo ? ShoppingPass : LastPass) && amount > promised; pass++)
        {
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (amount <= promised) break;
                if (!ChestCounts.Holds(totem, c, item) || !Open(totem, c, pass, to) || c.GetInventory().CountItems(item) <= 0) continue;
                if (Handover.Ours(c)) amount -= c.GetInventory().CountItems(item);
                else promised += c.GetInventory().CountItems(item);
            }
        }

        return amount <= 0;
    }

    /// <summary>Whether anything in the last Take was spawned with cheats. The game keeps that mark on what is made of it.</summary>
    internal static bool Cheated;

    private static void NoteCheated(Inventory inv, string item)
    {
        foreach (ItemDrop.ItemData i in inv.GetAllItems())
        {
            if (i.m_cheated && i.m_shared.m_name == item) Cheated = true;
        }
    }

    /// <summary>
    /// Takes up to this many of an item from the base's chests, then from the player if given. Returns how many it got.
    /// Only from chests this PC runs; when those don't have enough, one of the others is asked for.
    /// </summary>
    internal static int Take(Player? player, OverseerTotem totem, string item, int amount, Access.Dest to, bool shoppingToo = false)
    {
        int got = 0;
        Cheated = false;
        Container? foreign = null;
        shutIn.Clear();
        int last = ChestCounts.Of(totem, item, shoppingToo) <= 0 ? -1 : shoppingToo ? ShoppingPass : LastPass; // most of what is asked for isn't there at all
        for (int pass = 0; pass <= last && got < amount; pass++)
        {
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (got >= amount)
                {
                    break;
                }

                if (!ChestCounts.Holds(totem, c, item) || !Open(totem, c, pass, to) || (player != null && !Access.Mine(c)) || c.GetInventory().CountItems(item) <= 0)
                {
                    continue;
                }

                if (!c.m_nview.IsOwner())
                {
                    foreign ??= c;
                    continue;
                }

                if (!Handover.Ours(c)) continue;
                if (player == null && Enclosure.Known(totem, c.transform.position)) shutIn.Add(c);
                else got += TakeFrom(c, item, amount - got, player);
            }
        }

        // Where the minions found no way to comes last.
        for (int i = 0; i < shutIn.Count && got < amount; i++) got += TakeFrom(shutIn[i], item, amount - got, player);
        shutIn.Clear();

        if (got < amount && foreign != null) Handover.Ours(foreign);

        if (got < amount && player != null)
        {
            Inventory own = player.GetInventory();
            int n = Mathf.Min(own.CountItems(item), amount - got);
            if (n > 0)
            {
                own.RemoveItem(item, n);
                got += n;
            }
        }

        return got;
    }

    private static readonly List<Container> shutIn = new();

    private static int TakeFrom(Container c, string item, int most, Player? player)
    {
        // Counts what is gone afterwards, not what should be.
        Inventory inv = c.GetInventory();
        int had = inv.CountItems(item);
        if (had <= 0) return 0;
        NoteCheated(inv, item);
        inv.RemoveItem(item, Mathf.Min(had, most));
        int gone = had - inv.CountItems(item);
        if (player == null) BaseLog.Moved(c, item, -gone); // Fuel all is the player's doing
        Handover.SendSoon(c.m_nview);
        return gone;
    }

    // Repair all, a few pieces per frame.
    private const double RepairBudgetMs = 0.5;
    private static readonly System.Diagnostics.Stopwatch watch = new();
    private static readonly List<WearNTear> toRepair = new();
    private static OverseerTotem? repairAt;
    private static int repaired;

    public static void RepairAll(OverseerTotem totem)
    {
        if (repairAt != null)
        {
            return; // still at it
        }

        toRepair.Clear();
        toRepair.AddRange(Registry.Damaged); // only pieces known to be damaged, not every loaded one
        repairAt = totem;
        repaired = 0;
    }

    /// <summary>Per frame: goes on with a Fuel all or Repair all, if one is under way.</summary>
    public static void Tick(Player player)
    {
        if (fuelAt is not null && Time.time >= fuelTime)
        {
            OverseerTotem at = fuelAt;
            fuelAt = null;
            if (at != null && at.Valid) FuelAll(player, at, false);
        }

        if (repairAt is null)
        {
            return;
        }

        OverseerTotem totem = repairAt;
        watch.Restart();
        while (toRepair.Count > 0 && totem != null && totem.Valid)
        {
            if (watch.Elapsed.TotalMilliseconds > RepairBudgetMs)
            {
                return;
            }

            int last = toRepair.Count - 1;
            WearNTear w = toRepair[last];
            toRepair.RemoveAt(last);
            if (w != null && w.m_nview.Live() && w.GetHealthPercentage() < 0.999f && Registry.Built(w) && totem.Keeps(w.transform.position) &&
                Access.Mine(w.transform.position) && w.Repair())
            {
                repaired++;
            }
        }

        toRepair.Clear();
        repairAt = null;
        Text.Center(player, repaired > 0 ? Text.T("repair_all_done", repaired) : Text.T("repair_all_none"));
    }
}

/// <summary>Runs for every change to a chest, by hand, by automation or from another player, so counts stay right.</summary>
[HarmonyLib.HarmonyPatch(typeof(Container), nameof(Container.OnContainerChanged))]
internal static class ChestContentsChanged
{
    private static void Postfix(Container __instance)
    {
        ChestCounts.Changed(__instance);
        BaseLog.Changed(__instance);
    }
}
