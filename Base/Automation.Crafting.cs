using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Crafting what the base lacks, from scratch: what has a production target, what stocked chests are short of and the shopping list's
/// materials. What that takes in turn is crafted first, such as bronze for nails, dough for bread or mead bases for mead.
/// </summary>
internal static partial class Automation
{
    /// <summary>What a machine of the base makes something of.</summary>
    private struct Maker
    {
        public ItemDrop? From;
        public int Each;
        public bool Alone; // it is loaded as it is, or not by the minions: nothing is crafted for it
    }

    private sealed class Order
    {
        public Recipe Recipe = null!;
        public Vector3 Station;
        public int Lots;
        public int Had; // of what it makes, in the chests, when that was worked out
    }

    private const int Deepest = 6; // steps from the raw materials
    private const int LotsPerTrip = 5;
    private const int SeedsKept = 10; // carrots and the like that are never crafted away: their seeds grow from them
    private const float CraftAgain = 30f;

    // One base's plan at a time. By shared name.
    private static readonly Dictionary<string, Maker> makers = new();
    private static readonly Dictionary<string, List<Maker>> otherMakers = new(); // for what can be made of several things
    private static readonly HashSet<int> makerTypes = new(); // prefabs: copies made by other mods often share a name
    private static readonly HashSet<string> asked = new(); // has a target of its own
    private static readonly Dictionary<string, (ItemDrop item, int lack)> lacking = new();
    private static readonly Dictionary<string, int> kept = new(), held = new(), spare = new(), coming = new();
    private static readonly Dictionary<string, int> counted = new(); // in the chests when it was first looked at for this plan
    private static readonly HashSet<string> under = new(); // what is being worked out, so recipes that go in circles end
    private static readonly List<Order> orders = new();
    private static readonly Dictionary<OverseerTotem, ((int, int, int, int, int) state, float until)> crafted = new();
    private static readonly Dictionary<OverseerTotem, (List<Order> orders, float until)> wanted = new(); // what each base's last plan is still to make
    private const float WantedFor = 90f; // or two rounds, if those take longer

    private static IEnumerator<object?> CraftMissing(OverseerTotem totem)
    {
        if (!Overseer.craftMissing.Value || totem.Favour < Rules.Costs.Craft) yield break;

        // Nothing could be made the last time, and no chest has changed since.
        (int, int, int, int, int) state = (ChestCounts.Version, Registry.ChestVersion, Overseer.ConfigVersion, Access.Version, Targets.Version(totem));
        if (crafted.TryGetValue(totem, out ((int, int, int, int, int) state, float until) last) && last.state == state && Time.time < last.until) yield break;

        IEnumerator<object?> look = LookForLacking(totem);
        while (look.MoveNext())
        {
            yield return null;
            if (!Alive(totem)) yield break;
        }

        bool any = false;
        wanted.Remove(totem);
        if (lacking.Count > 0)
        {
            IEnumerator<object?> machines = LookForMakers(totem);
            while (machines.MoveNext())
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            spare.Clear();
            coming.Clear();
            counted.Clear();
            orders.Clear();
            foreach ((ItemDrop item, int _) in new List<(ItemDrop, int)>(lacking.Values))
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                // Counted again, in the same frame as what it is made of. In the frames since the first look a minion may have put a
                // mead base into a fermenter: missing in the chests, but not in what is still to be made, it was crafted once more.
                under.Clear();
                Produce(totem, item, LackOf(totem, item), 0);
            }

            foreach (Order order in orders)
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                any |= SendMake(totem, order);
            }

            // For a minion that comes by with what is still lacking.
            if (wanted.Count >= 8) wanted.Clear(); // bases left behind
            if (Overseer.straightOn.Value && orders.Count > 0) wanted[totem] = (new List<Order>(orders), Time.time + Mathf.Max(WantedFor, 2f * Overseer.automationSeconds.Value));
        }

        if (any)
        {
            crafted.Remove(totem);
            yield break;
        }

        if (crafted.Count >= 8) crafted.Clear(); // bases left behind
        crafted[totem] = (state, Time.time + CraftAgain);
    }

    // ---------------------------------------------------------------- what is lacking

    /// <summary>What targets, stocked chests and shopping chests lack that the base doesn't have, into <see cref="lacking"/>.</summary>
    private static IEnumerator<object?> LookForLacking(OverseerTotem totem)
    {
        lacking.Clear();
        kept.Clear();
        held.Clear();
        asked.Clear();
        products.Clear();
        productsKnown = false;
        foreach (Container c in new List<Container>(Registry.ChestsIn(totem)))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            Sorting.Mode mode = Sorting.ModeOf(c);
            if (mode is not (Sorting.Mode.Stocked or Sorting.Mode.Shopping) || !totem.Keeps(c.transform.position) || !Access.Chest(totem, c) ||
                c.GetInventory() is not { } inv) continue;
            foreach (KeyValuePair<string, int> want in Sorting.Wants(c))
            {
                int have = inv.CountItems(want.Key);
                if (mode == Sorting.Mode.Stocked) Add(held, want.Key, have);
                if (have < want.Value && Known(want.Key) is { } item &&
                    (mode == Sorting.Mode.Shopping || Stacks(item))) Add(kept, want.Key, want.Value - have);
            }
        }

        foreach (KeyValuePair<string, int> kv in kept)
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (NotHeld(totem, kv.Key, kv.Value) > 0 && Known(kv.Key) is { } item) Lacks(item, LackOf(totem, item));
        }

        foreach (string prefab in Targets.All(totem).Keys)
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (Tiers.ItemFor(prefab) is not { } item) continue;
            asked.Add(item.Shared());
            Lacks(item, LackOf(totem, item));
        }
    }

    /// <summary>How many of what chests are to keep the other chests don't have. What lies there is brought, not made.</summary>
    private static int NotHeld(OverseerTotem totem, string name, int want) =>
        want - RemoteWork.InChests(totem, name) + (held.TryGetValue(name, out int n) ? n : 0);

    /// <summary>How many of it have to be made as things are now, for the chests that keep it or for its target, whichever is more.</summary>
    private static int LackOf(OverseerTotem totem, ItemDrop item)
    {
        string name = item.Shared(), prefab = Names.Of(item);
        int lack = kept.TryGetValue(name, out int want) && NotHeld(totem, name, want) is > 0 and var missing ? missing - Targets.Making(totem, prefab, name) : 0;
        return asked.Contains(name) && Targets.Of(totem, prefab) > 0 ? Mathf.Max(lack, Targets.Room(totem, item)) : lack;
    }

    /// <summary>A sword taken out of its chest is in use, not used up: no new one for that.</summary>
    private static bool Stacks(ItemDrop item) => item.m_itemData.m_shared.m_maxStackSize > 1;

    private static void Add(Dictionary<string, int> counts, string item, int n) => counts[item] = (counts.TryGetValue(item, out int had) ? had : 0) + n;

    private static void Lacks(ItemDrop item, int n)
    {
        if (n > 0 && (!lacking.TryGetValue(item.Shared(), out (ItemDrop item, int lack) had) || had.lack < n)) lacking[item.Shared()] = (item, n);
    }

    /// <summary>The item of this shared name, if it is one that can be made.</summary>
    private static ItemDrop? Known(string item)
    {
        if (Recipes.ForItem(item) is { } recipe) return recipe.m_item;
        if (!productsKnown) FindProducts();
        return products.TryGetValue(item, out ItemDrop made) ? made : null;
    }

    // What the machines make, by shared name. Looked up at most once in a round, and only when no recipe is known for something.
    private static readonly Dictionary<string, ItemDrop> products = new();
    private static bool productsKnown;

    private static void FindProducts()
    {
        productsKnown = true;
        makerTypes.Clear();
        foreach (Smelter s in Registry.Smelters)
        {
            if (s == null || !NewType(s.m_nview)) continue;
            foreach (Smelter.ItemConversion c in s.m_conversion) if (c.m_to != null) products[c.m_to.Shared()] = c.m_to;
        }

        foreach (Fermenter f in Registry.Fermenters)
        {
            if (f == null || !NewType(f.m_nview)) continue;
            foreach (Fermenter.ItemConversion c in f.m_conversion) if (c.m_to != null) products[c.m_to.Shared()] = c.m_to;
        }

        foreach (CookingStation s in Registry.CookingStations)
        {
            if (s == null || !NewType(s.m_nview)) continue;
            foreach (CookingStation.ItemConversion c in s.m_conversion) if (c.m_to != null) products[c.m_to.Shared()] = c.m_to;
        }
    }

    /// <summary>The first machine of its prefab that is looked at. The others make the same.</summary>
    private static bool NewType(ZNetView view) => view.Live() && makerTypes.Add(view.GetZDO().GetPrefab());

    // ---------------------------------------------------------------- how to make it

    private static IEnumerator<object?> LookForMakers(OverseerTotem totem)
    {
        makers.Clear();
        otherMakers.Clear();
        makerTypes.Clear();
        bool smelts = Runs(totem, JobSmelt), brews = Runs(totem, JobSmelt) && Overseer.fermenterRefill.Value, cooks = Runs(totem, JobCook) && Overseer.cookRefill.Value;
        foreach (Smelter s in Snap(Registry.Smelters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (s == null || !Usable(totem, s) || !NewType(s.m_nview)) continue;
            // Loaded as it is. Only what has to be crafted before it goes in, as with some mods, is seen to.
            foreach (Smelter.ItemConversion c in s.m_conversion)
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                if (Links.Gems.Is(c.m_to) && CutHere(totem, c.m_to)) continue;
                NoteMaker(c.m_to, new Maker { From = c.m_from, Each = 1, Alone = !smelts || c.m_from == null || Recipes.Options(c.m_from.Shared()).Count == 0 });
            }
        }

        foreach (Fermenter f in Snap(Registry.Fermenters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (f == null || !f.m_nview.Live() || !Allowed(totem, f) || !NewType(f.m_nview)) continue;
            foreach (Fermenter.ItemConversion c in f.m_conversion)
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                NoteMaker(c.m_to, new Maker { From = c.m_from, Each = Mathf.Max(1, c.m_producedItems), Alone = !brews });
            }
        }

        foreach (CookingStation s in Snap(Registry.CookingStations))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (s == null || !s.m_nview.Live() || !Allowed(totem, s) || !NewType(s.m_nview)) continue;
            foreach (CookingStation.ItemConversion c in s.m_conversion)
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                NoteMaker(c.m_to, new Maker { From = c.m_from, Each = 1, Alone = !cooks });
            }
        }
    }

    /// <summary>The base has a table to cut this gem at. The gem furnace helps with it, but doesn't keep the minions from cutting.</summary>
    private static bool CutHere(OverseerTotem totem, ItemDrop gem)
    {
        foreach (Recipe recipe in Recipes.Options(gem.Shared())) if (Craftable(recipe) && StationFor(totem, recipe, out _)) return true;
        return false;
    }

    private static void NoteMaker(ItemDrop? made, Maker maker)
    {
        if (made == null) return;
        string name = made.Shared();
        if (!makers.ContainsKey(name))
        {
            makers[name] = maker;
            return;
        }

        if (!otherMakers.TryGetValue(name, out List<Maker>? others)) otherMakers[name] = others = new List<Maker>(1);
        others.Add(maker);
    }

    /// <summary>
    /// Which of the machines' ways to go for: one the chests have enough for, else one they have some for, else one whose material can
    /// be made. Null when there is none of these and the item can be crafted instead.
    /// </summary>
    private static Maker? WayFor(OverseerTotem totem, string name, Maker first, int lack)
    {
        otherMakers.TryGetValue(name, out List<Maker>? others);
        Maker? some = null, makeable = null;
        for (int i = -1; i < (others?.Count ?? 0); i++)
        {
            Maker m = i < 0 ? first : others![i];
            if (m.From == null) return m; // works off its fuel alone
            string from = m.From.Shared();
            int have = Free(totem, from);
            if (have * m.Each >= lack) return m;
            if (have > 0) some ??= m;
            else if (!m.Alone && (makers.ContainsKey(from) || Recipes.Options(from).Count > 0)) makeable ??= m;
        }

        return some ?? makeable ?? (Recipes.Options(name).Count > 0 ? null : first);
    }

    /// <summary>
    /// The recipe to make this with here: the first one the chests have the materials for, else the first whose materials can all be got,
    /// else the first with a station. Things are only taken apart for somebody who wants just that.
    /// </summary>
    private static Recipe? RecipeHere(OverseerTotem totem, string item, bool wanted, out Vector3 station)
    {
        station = default;
        Recipe? best = null;
        bool gettable = false;
        foreach (Recipe recipe in Recipes.Options(item))
        {
            if (!Craftable(recipe) || (!wanted && Recipes.TakesApart(recipe)) || !StationFor(totem, recipe, out Vector3 at)) continue;
            if (LotsFor(totem, recipe, 1) > 0)
            {
                station = at;
                return recipe;
            }

            if (best != null && (gettable || !Gettable(totem, recipe))) continue;
            gettable = best != null || Gettable(totem, recipe);
            best = recipe;
            station = at;
        }

        return best;
    }

    /// <summary>What the chests lack for one lot can be made, as far as one look tells.</summary>
    private static bool Gettable(OverseerTotem totem, Recipe recipe)
    {
        bool any = false;
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req);
            if (n <= 0) continue;
            string name = req.m_resItem.Shared();
            bool can = Free(totem, name) >= n || makers.ContainsKey(name) || Recipes.Options(name).Count > 0;
            if (!can && !recipe.m_requireOnlyOneIngredient) return false;
            any |= can;
        }

        return any;
    }

    /// <summary>Orders what has to be crafted for this many of an item, and for that in turn.</summary>
    private static void Produce(OverseerTotem totem, ItemDrop item, int lack, int depth)
    {
        string name = item.Shared();
        if (lack <= 0 || depth >= Deepest || !under.Add(name)) return;
        if (makers.TryGetValue(name, out Maker maker) && WayFor(totem, name, maker, lack) is { } way)
        {
            if (way.From != null && !way.Alone) Require(totem, way.From, Mathf.CeilToInt(lack / (float)way.Each), depth);
        }
        else if (RecipeHere(totem, name, depth == 0 && asked.Contains(name), out Vector3 station) is { } recipe)
        {
            int lots = Mathf.CeilToInt(lack / (float)Mathf.Max(1, recipe.m_amount));
            if (orders.Find(o => o.Recipe == recipe) is { } same) same.Lots += lots;
            else orders.Add(new Order { Recipe = recipe, Station = station, Lots = lots, Had = Counted(totem, name) });
            if (!recipe.m_requireOnlyOneIngredient)
            {
                foreach (Piece.Requirement req in recipe.m_resources)
                {
                    int n = PerLot(req);
                    if (n > 0) Require(totem, req.m_resItem, n * lots, depth);
                }
            }
        }

        under.Remove(name);
    }

    /// <summary>Sets this many aside from what the chests have, and orders the rest.</summary>
    private static void Require(OverseerTotem totem, ItemDrop item, int n, int depth)
    {
        string name = item.Shared();
        if (!spare.TryGetValue(name, out int left))
        {
            left = Free(totem, name);
            Counted(totem, name);
        }

        n = SetAside(spare, name, left, n);
        if (n <= 0 || (!makers.ContainsKey(name) && Recipes.ForItem(name) == null)) return;
        // Only now, as it looks into every machine.
        if (!coming.TryGetValue(name, out int made)) made = Targets.Making(totem, Names.Of(item), name);
        Produce(totem, item, SetAside(coming, name, made, n), depth + 1);
    }

    /// <summary>How many the chests had when this plan first looked.</summary>
    private static int Counted(OverseerTotem totem, string name)
    {
        if (!counted.TryGetValue(name, out int n)) counted[name] = n = RemoteWork.InChests(totem, name, true);
        return n;
    }

    /// <summary>Uses up to this many of what is left, and returns how many are still needed.</summary>
    private static int SetAside(Dictionary<string, int> from, string item, int left, int n)
    {
        int used = Mathf.Min(left, n);
        from[item] = left - used;
        return n - used;
    }

    /// <summary>How many the chests have for crafting. Shopping chests are left alone: that is someone's order.</summary>
    private static int Free(OverseerTotem totem, string item, int more = 0) =>
        Mathf.Max(0, RemoteWork.InChests(totem, item) + more - (Registry.GrowsSeeds(item) ? SeedsKept : 0));

    // ---------------------------------------------------------------- making it

    /// <summary>For how many lots the chests have the materials, up to this many and to a full stack.</summary>
    private static int LotsFor(OverseerTotem totem, Recipe recipe, int most, Hands? hands = null)
    {
        most = Mathf.Min(most, LotsPerTrip);
        if (recipe.m_requireOnlyOneIngredient) return hands?.Haul == null && AnyOne(totem, recipe, null) != null ? most : 0;
        most = Mathf.Min(most, Mathf.Max(1, recipe.m_item.m_itemData.m_shared.m_maxStackSize / Mathf.Max(1, recipe.m_amount)));
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req);
            if (n > 0) most = Mathf.Min(most, Free(totem, req.m_resItem.Shared(), hands?.Of(req.m_resItem.Shared()) ?? 0) / n);
        }

        return most;
    }

    /// <summary>Has a minion make some of it, if the chests hold what it takes. False when nothing can be made now.</summary>
    private static bool SendMake(OverseerTotem totem, Order order, Hands? hands = null)
    {
        Recipe recipe = order.Recipe;
        Vector3 station = order.Station;
        int lots = LotsFor(totem, recipe, order.Lots, hands);
        if (lots <= 0 || ChestFor(totem, recipe.m_item.m_itemData, station) is not { } chest) return false;
        Access.Dest to = Access.Dest.Chest(chest);
        if (hands != null && !to.Takes(hands.From)) return false;
        string first = "";
        if (recipe.m_requireOnlyOneIngredient)
        {
            if (AnyOne(totem, recipe, to) is not { } one) return false;
            first = one.item.m_shared.m_name;
        }
        else
        {
            if (!CanTakeMaterials(totem, recipe, to, false, lots, hands)) return false;
            foreach (Piece.Requirement req in recipe.m_resources)
            {
                if (PerLot(req) <= 0) continue;
                first = req.m_resItem.Shared();
                break;
            }
        }

        if (hands != null) first = hands.Item;
        // By the time somebody gets there, you may have brought some yourself. And since it was planned, a minion may have.
        string name = recipe.m_item.Shared();
        int amount = Mathf.Max(1, recipe.m_amount), goal = order.Had + lots * amount;
        int Still() => Mathf.Min(lots, Mathf.CeilToInt((goal - RemoteWork.InChests(totem, name, true)) / (float)amount));
        if (Still() <= 0) return false;
        Do(totem, totem.GetInstanceID() + ":make:" + Names.Of(recipe.m_item), JobCraft, recipe.m_item, From(totem, first, to, hands), station,
            () => Still() > 0 && LotsFor(totem, recipe, 1, hands) > 0, () =>
        {
            int now = Still();
            if (now <= 0) return;
            if (recipe.m_requireOnlyOneIngredient) MakeOfOne(totem, recipe, now, station);
            else MakeLots(totem, recipe, LotsFor(totem, recipe, now, hands), station, hands);
        }, first, true, Roles.For(recipe), hands);
        if (hands != null && hands.Next == null) return false;
        order.Lots -= lots; // what is left is for whoever comes by with the rest
        order.Had += lots * amount;
        return true;
    }

    private static void MakeLots(OverseerTotem totem, Recipe recipe, int lots, Vector3 station, Hands? hands = null)
    {
        float cost = Rules.Costs.Craft;
        if (cost > 0f) lots = Mathf.Min(lots, Mathf.FloorToInt(totem.Favour / cost));
        // Room first: what is left on the ground may not be counted, and they would make another.
        if (lots <= 0) return;
        Container? chest = RoomFor(totem, recipe, recipe.m_amount * lots, station);
        if (chest == null && lots > 1) chest = RoomFor(totem, recipe, recipe.m_amount * (lots = 1), station); // nearly full
        if (chest == null) return;
        Access.Dest to = Access.Dest.Chest(chest);
        if (!CanTakeMaterials(totem, recipe, to, false, lots, hands) || !totem.Spend(cost * lots)) return;
        ItemDrop.ItemData made = Make(totem, recipe, to, false, lots, hands);
        if (Cut(totem, recipe, made, station)) PutMade(totem, chest, made, station);
    }

    private static Container? RoomFor(OverseerTotem totem, Recipe recipe, int count, Vector3 station)
    {
        ItemDrop.ItemData sample = recipe.m_item.m_itemData.Clone();
        sample.m_stack = count;
        sample.m_worldLevel = (byte)Game.m_worldLevel;
        return ChestFor(totem, sample, station) is { } chest && Handover.Ours(chest) ? chest : null;
    }

    private static void PutMade(OverseerTotem totem, Container chest, ItemDrop.ItemData item, Vector3 station)
    {
        int count = item.m_stack;
        justMade = (item.m_shared.m_name, count);
        if (Handover.Put(chest, item) < count && !StoreItem(totem, item, station))
        {
            ItemDrop.DropItem(item, item.m_stack, station + Vector3.up, Quaternion.identity);
        }

        BaseLog.Did(totem, JobCraft, item.m_shared.m_name, count, station);
    }

    // ---------------------------------------------------------------- recipes that take any one of their materials, such as raw fish

    /// <summary>A stack in the chests that is enough for one lot. With <paramref name="to"/> only one that can be taken right now.</summary>
    private static (Container chest, ItemDrop.ItemData item, Piece.Requirement req)? AnyOne(OverseerTotem totem, Recipe recipe, Access.Dest? to,
        bool shoppingToo = false)
    {
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req);
            if (n <= 0 || (shoppingToo ? RemoteWork.InChests(totem, req.m_resItem.Shared(), true) : Free(totem, req.m_resItem.Shared())) < n) continue;
            string name = req.m_resItem.Shared();
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (c == null || !totem.Keeps(c.transform.position) || !c.m_nview.Live() || (!shoppingToo && Sorting.ModeOf(c) == Sorting.Mode.Shopping) ||
                    !Access.Chest(totem, c) || c.GetInventory() is not { } inv) continue;
                if (to is { } dest && (Handover.Unavailable(c) || !dest.Takes(Access.GuardAt(c.transform.position)))) continue;
                foreach (ItemDrop.ItemData item in inv.GetAllItems())
                {
                    if (item.m_shared.m_name != name || item.m_stack < n) continue;
                    if (to != null && !Handover.Ours(c)) break; // asked for: next round
                    return (c, item, req);
                }
            }
        }

        return null;
    }

    /// <summary>A bigger fish gives more, as it does when you cut it up yourself.</summary>
    private static int Gives(Recipe recipe, ItemDrop.ItemData item, Piece.Requirement req) => recipe.m_amount + req.m_extraAmountOnlyOneIngredient +
        Mathf.CeilToInt((item.m_quality - 1) * recipe.m_amount * recipe.m_qualityResultAmountMultiplier);

    private static bool UseUp(Container chest, ItemDrop.ItemData item, int n)
    {
        if (!chest.GetInventory().RemoveItem(item, n)) return false;
        BaseLog.Moved(chest, item.m_shared.m_name, -n);
        Handover.SendSoon(chest.m_nview);
        return true;
    }

    private static void MakeOfOne(OverseerTotem totem, Recipe recipe, int lots, Vector3 station)
    {
        int count = 0;
        bool cheated = false;
        if (RoomFor(totem, recipe, recipe.m_amount, station) is not { } chest) return;
        for (int i = 0; i < lots && count < lots * recipe.m_amount; i++)
        {
            if (AnyOne(totem, recipe, Access.Dest.Chest(chest)) is not { } one) break;
            int gives = Gives(recipe, one.item, one.req);
            if (count + gives > recipe.m_item.m_itemData.m_shared.m_maxStackSize && count > 0) break;
            if (!ChestCounts.Fits(chest.GetInventory(), recipe.m_item.m_itemData, count + gives) || !totem.Spend(Rules.Costs.Craft)) break;
            if (!UseUp(one.chest, one.item, PerLot(one.req))) break;
            cheated |= one.item.m_cheated;
            count += gives;
        }

        if (count > 0) PutMade(totem, chest, Made(recipe, count, cheated), station);
    }
}
