using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// What a minion has in its hands goes straight to where it is needed next, if that is close by: coal from the kiln into the smelter,
/// flour from the windmill to the table, dough from the table into the oven. Only what is left over goes into a chest. Asked when
/// it has just picked something up or made something, so it costs nothing while they walk.
/// </summary>
internal static partial class Automation
{
    internal static float OnwardRange = 25f;

    /// <summary>What a minion carries on without a chest in between.</summary>
    internal sealed class Hands
    {
        public string Item = ""; // its shared name
        public Vector3 At; // where it has it from
        public Greylings.Job? Haul; // the way to the chest it was on: the pile lies where it was until it is used. Null for what was just made
        public int Left; // of what was just made, which is in a chest already
        public bool Gave; // some of it was used
        public Greylings.Job? Next; // what it does with it

        /// <summary>Whose ward it comes from under.</summary>
        public Access.Guard From => Access.GuardAt(Haul != null ? Haul.From : At);

        /// <summary>There is still some of it.</summary>
        public bool Any(OverseerTotem totem) => Haul == null ? Left > 0 && RemoteWork.InChests(totem, Item) > 0 : Lies(Haul, Item);

        /// <summary>How many of this the pile has that can be taken now.</summary>
        public int Of(string item)
        {
            if (Haul?.Things == null || item != Item) return 0;
            int n = 0;
            foreach (ItemDrop drop in Haul.Things) if (drop != null && drop.m_nview.Live() && drop.Shared() == Item && Ready(drop)) n += drop.m_itemData.m_stack;
            return n;
        }

        /// <summary>Takes up to this many off the pile. Returns how many it got.</summary>
        public int Take(int most)
        {
            RemoteWork.Cheated = false;
            int got = 0;
            if (Haul?.Things == null) return 0;
            foreach (ItemDrop drop in Haul.Things)
            {
                if (got >= most) break;
                if (drop == null || !drop.m_nview.Live() || drop.Shared() != Item || !Ready(drop)) continue;
                int stack = drop.m_itemData.m_stack, n = Mathf.Min(stack, most - got);
                RemoteWork.Cheated |= drop.m_itemData.m_cheated;
                got += n;
                if (n < stack) drop.SetStack(stack - n);
                else ZNetScene.instance.Destroy(drop.gameObject);
            }

            if (got <= 0) return 0;
            Gave = Haul.Given = true;
            Targets.Loaded(); // it counted as on its way to the chests
            return got;
        }
    }

    private static bool Lies(Greylings.Job haul, string item) =>
        haul.Things != null && haul.Things.Exists(d => d != null && d.m_nview.Live() && (item.Length == 0 || d.Shared() == item));

    // What the craft under way put into a chest.
    private static (string item, int count) justMade;

    /// <summary>The minion that has just done this stop may have something in its hands that is of use elsewhere.</summary>
    internal static bool MayGoOn(Stop done)
    {
        Greylings.Job job = done.Job;
        if (!Overseer.straightOn.Value) return false;
        if (job.Hands is { } hands) return hands.Gave || (job.Kind == JobCraft && justMade.count > 0);
        return job.Kind == JobCollect ? done.PickUp && !job.Done : job.Kind == JobCraft && !done.PickUp && justMade.count > 0;
    }

    /// <summary>Looks for the nearest place that needs what this minion holds after the stop at <paramref name="at"/>, and makes that its next stop.</summary>
    internal static void Onward(List<Stop> stops, int at, int place, Vector3 from)
    {
        Greylings.Job job = stops[at].Job;
        OverseerTotem totem = job.Totem;
        (string item, int count) made = justMade;
        justMade = default;
        if (!Access.Ready || totem == null || !totem.Valid || !totem.NView.IsOwner()) return;
        Hands? had = job.Hands;
        Greylings.Job? haul = had != null ? had.Haul : job.Kind == JobCollect ? job : null, next = null;
        if (haul != null && !haul.Done && haul.Given && !Lies(haul, ""))
        {
            haul.Drop(); // all of it is used: no way to the chest
            haul = null;
        }

        if (job.Kind == JobCraft && job.Target is ItemDrop product && product != null && made.count > 0 && made.item == product.Shared())
        {
            next = NextFor(totem, new Hands { Item = made.item, Left = made.count, At = from }, place);
        }
        else if (had is { Haul: null, Left: > 0 }) next = NextFor(totem, new Hands { Item = had.Item, Left = had.Left, At = from }, place);

        if (next == null && haul is { Done: false }) next = NextFor(totem, new Hands { Item = haul.ItemName, Haul = haul, At = from }, place);
        if (next != null) stops.Insert(at + 1, new Stop { Job = next });
    }

    /// <summary>The job at the nearest place that takes this, for the one on this place in the crew; null when there is none.</summary>
    private static Greylings.Job? NextFor(OverseerTotem totem, Hands hands, int place)
    {
        if (!hands.Any(totem)) return null;
        string item = hands.Item;
        Trades.Look(totem, p => p == place);
        bool tends = Works.Of(place, Trades.Tending) != Works.Never;
        bool loads = tends && Runs(totem, JobSmelt), fuels = tends && Runs(totem, JobFuel);
        bool cooks = Overseer.cookRefill.Value && Works.Of(place, Trades.Cooking) != Works.Never && Runs(totem, JobCook);
        Access.Guard guard = hands.From;
        float best = OnwardRange * OnwardRange;
        System.Action? send = null;

        // Whether it could take the thing comes first: that rules out nearly all of them without asking the engine for anything.
        bool Near(Component c, ZNetView view, out float d)
        {
            d = float.MaxValue;
            if (!view.Live()) return false;
            d = (c.transform.position - hands.At).sqrMagnitude;
            return d < best && Allowed(totem, c) && !Enclosure.Known(totem, c.transform.position) && Untended(totem, c) && Access.Dest.Machine(c).Takes(guard);
        }

        if (loads)
        {
            foreach (Smelter s in Registry.Smelters)
            {
                if (s == null || !Handles(s, item) || !Near(s, s.m_nview, out float d) || !Needs(totem, s, item)) continue;
                best = d;
                send = () => SendHeld(totem, s, hands);
            }

            if (Overseer.fermenterRefill.Value)
            {
                foreach (Fermenter f in Registry.Fermenters)
                {
                    if (f == null || f.m_conversion.Find(c => c.m_from != null && c.m_from.Shared() == item) is not { } conv || !Near(f, f.m_nview, out float d) ||
                        f.GetStatus() != Fermenter.Status.Empty || Targets.Room(totem, conv.m_to) <= 0) continue;
                    best = d;
                    send = () => SendMead(totem, f, conv, hands);
                }
            }
        }

        if (fuels)
        {
            foreach (Fireplace f in Registry.Fires)
            {
                if (f == null || f.m_infiniteFuel || !f.m_canRefill || f.m_fuelItem == null || f.m_fuelItem.Shared() != item || !Near(f, f.m_nview, out float d) ||
                    FireMissing(f) < 1) continue;
                best = d;
                send = () => SendFuel(totem, f, item, hands);
            }
        }

        if (fuels || cooks)
        {
            foreach (CookingStation c in Registry.CookingStations)
            {
                if (c == null) continue;
                bool burns = fuels && c.m_useFuel && c.m_fuelItem != null && c.m_fuelItem.Shared() == item;
                CookingStation.ItemConversion? conv = cooks && c.m_slots != null ? c.m_conversion.Find(k => k.m_from != null && k.m_from.Shared() == item) : null;
                if ((!burns && conv == null) || !Near(c, c.m_nview, out float d)) continue;
                if (burns && CookerMissing(c) >= 1) send = () => SendFuel(totem, c, item, hands);
                else if (conv != null && Cooking(c) && c.GetFreeSlot() >= 0 && Targets.Room(totem, conv.m_to) > 0) send = () => SendRaw(totem, c, item, hands);
                else continue;
                best = d;
            }
        }

        if (Overseer.craftMissing.Value && wanted.TryGetValue(totem, out (List<Order> orders, float until) plan) && Time.time < plan.until && Runs(totem, JobCraft))
        {
            foreach (Order order in plan.orders)
            {
                Recipe recipe = order.Recipe;
                if (order.Lots <= 0 || recipe == null || recipe.m_item == null || !Uses(recipe, item) || !StationFor(totem, recipe, out Vector3 station)) continue;
                float d = (station - hands.At).sqrMagnitude;
                if (d >= best || Enclosure.Known(totem, station) || Works.Of(place, Trades.Of(JobCraft, recipe.m_item, Roles.For(recipe))) == Works.Never ||
                    LotsFor(totem, recipe, 1, hands) <= 0) continue;
                best = d;
                order.Station = station;
                send = () => SendMake(totem, order, hands);
            }
        }

        if (send == null) return null;
        send();
        if (hands.Next is not { } next) return null;
        if (!Enclosure.Off(next) && !Rounds.Leaves(next, place)) return next;
        next.Abandon(); // the chest it is, and somebody better comes for it
        return null;
    }

    /// <summary>Nobody is on the way there, or only planned to go: then this one is there sooner.</summary>
    private static bool Untended(OverseerTotem totem, Component machine) =>
        !busy.Contains(machine) || (Greylings.Queued(totem, machine) != null && !busy.Contains(HandsKey(machine)));

    private static string HandsKey(Component machine) => "hands:" + machine.GetInstanceID();

    private static bool Uses(Recipe recipe, string item)
    {
        foreach (Piece.Requirement req in recipe.m_resources) if (PerLot(req) > 0 && req.m_resItem.Shared() == item) return true;
        return false;
    }

    // ---------------------------------------------------------------- smelters

    private static bool Handles(Smelter s, string item)
    {
        if (s.m_fuelItem != null && s.m_fuelItem.Shared() == item) return true;
        foreach (Smelter.ItemConversion conv in s.m_conversion) if (conv.m_from != null && conv.m_from.Shared() == item) return true;
        return false;
    }

    /// <summary>This smelter wants just this. What is burnt to fuel goes by need and is left to <see cref="Burn"/>.</summary>
    private static bool Needs(OverseerTotem totem, Smelter s, string item)
    {
        if (Roomy(s))
        {
            string? made = FuelMade(s);
            foreach (Smelter.ItemConversion conv in s.m_conversion)
            {
                if (conv.m_from != null && conv.m_from.Shared() == item && !Makes(conv, made) && RoomFor(totem, s, conv) > 0) return true;
            }
        }

        return s.m_fuelItem != null && s.m_fuelItem.Shared() == item && LacksFuel(s);
    }

    private static void SendHeld(OverseerTotem totem, Smelter s, Hands hands) =>
        Do(totem, s, JobSmelt, s, hands.At, s.transform.position, () => s != null && s.m_nview.IsValid() && Needs(totem, s, hands.Item), () =>
        {
            if (s != null && s.m_nview.IsValid()) LoadHeld(totem, s, hands);
        }, hands.Item, hands: hands);

    /// <summary>Only what is in its hands goes in; the rest somebody else brings.</summary>
    private static void LoadHeld(OverseerTotem totem, Smelter s, Hands hands)
    {
        Access.Dest to = Access.Dest.Machine(s);
        string? made = FuelMade(s);
        foreach (Smelter.ItemConversion conv in s.m_conversion)
        {
            if (conv.m_from == null || conv.m_from.Shared() != hands.Item || Makes(conv, made)) continue;
            int got = Take(totem, hands.Item, Mathf.Min(s.m_maxOre - s.GetQueueSize(), RoomFor(totem, s, conv)), to, hands);
            AddOre(s, Names.Of(conv.m_from), got);
            BaseLog.Did(totem, JobSmelt, hands.Item, got, s.transform.position);
        }

        if (s.m_fuelItem == null || s.m_fuelItem.Shared() != hands.Item || !LacksFuel(s)) return;
        int fuel = Take(totem, hands.Item, Mathf.Min(Mathf.CeilToInt(s.GetQueueSize() * (float)s.m_fuelPerProduct - s.GetFuel()), Mathf.FloorToInt(s.m_maxFuel - s.GetFuel())),
            to, hands);
        AddFuel(s, fuel);
        BaseLog.Did(totem, JobSmelt, hands.Item, fuel, s.transform.position);
    }
}
