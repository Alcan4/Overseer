using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Sorting chests, filling stocked ones up and crafting for the shopping list.</summary>
internal static partial class Automation
{
    // ---------------------------------------------------------------- tidying and sorting chests

    /// <summary>A chest of this base that things can be moved in and out of right now.</summary>
    private static bool Sortable(OverseerTotem totem, Container? c) =>
        c != null && c.m_nview.Live() && !Handover.Unavailable(c) && totem.Keeps(c.transform.position) && Access.Chest(totem, c) &&
        c.GetInventory() != null;

    /// <summary>
    /// Sorts the base's chests, a few lots per round: empties drop-off chests into the chest where each item belongs,
    /// merges split stacks into the chest holding the most, and carries strays to the chest where their kind lives
    /// (metals with metals, food with food, your own groups from the YAML).
    /// </summary>
    private static IEnumerator<object?> Tidy(OverseerTotem totem)
    {
        // Sorted already, and nothing was moved or built since: no need to go through every chest again.
        (int, int, int, int) state = (ChestCounts.Version, Registry.ChestVersion, Overseer.ConfigVersion, Access.Version);
        if (tidied.TryGetValue(totem, out ((int, int, int, int) state, float until) last) && last.state == state && Time.time < last.until) yield break;
        var chests = new List<Sorting.Chest>();
        foreach (Container c in new List<Container>(Registry.ChestsIn(totem)))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (Sortable(totem, c))
            {
                chests.Add(new Sorting.Chest(c));
            }
        }

        if (chests.Count < 2)
        {
            yield break;
        }

        int moves = 0;
        bool sorted = true;
        foreach ((Sorting.Chest? from, Sorting.Chest? to, string item) in Sorting.Plan(chests, MaxMoves))
        {
            if (from == null || to == null)
            {
                // A breather from the planner: carry on next frame if this one is used up.
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem)) yield break;
                }

                continue;
            }

            sorted = false;
            if (totem.Favour < Rules.Costs.Tidy || moves++ >= MaxMoves)
            {
                break;
            }

            SendTidy(totem, from.Container, to.Container, item);
        }

        if (!sorted) yield break;
        if (tidied.Count >= 8) tidied.Clear(); // bases left behind
        tidied[totem] = (state, Time.time + TidyAgain);
    }

    private static void SendTidy(OverseerTotem totem, Container source, Container target, string name)
    {
        string again = "sort:" + source.GetInstanceID() + ">" + target.GetInstanceID() + ":" + name;
        if (Skipped(again) || !Handover.Ours(target)) return;
        Do(totem, source.GetInstanceID() + ":" + name, JobTidy, source, source.transform.position, target.transform.position,
            () => source != null && target != null && source.GetInventory().CountItems(name) > 0, () =>
        {
            if (source == null || target == null || !Access.Chest(totem, source) || !Access.Chest(totem, target) || !Access.Flows(source, target)) return;
            int moved = Sorting.Move(source, target, name);
            if (moved <= 0) return;
            totem.Spend(Rules.Costs.Tidy);
            BaseLog.Did(totem, JobTidy, name, moved, source.transform.position);
            // The same move three times in half an hour: it's being put back.
            Repeating(again, Text.T("job_tidy") + " " + Text.Localize(name), 3, 1800f, source, target);
        }, name);
    }

    private const int MaxMoves = 4;
    private const float TidyAgain = 60f; // a chest may have been open, or run by another PC
    private static readonly Dictionary<OverseerTotem, ((int, int, int, int) state, float until)> tidied = new();

    // ---------------------------------------------------------------- crafting queue

    /// <summary>A crafting station in the base good enough for this recipe (or the recipe needs none).</summary>
    private static bool StationFor(OverseerTotem totem, Recipe recipe, out Vector3 at)
    {
        at = totem.transform.position;
        if (recipe.m_craftingStation == null)
        {
            return true;
        }

        foreach (CraftingStation st in CraftingStation.m_allStations)
        {
            if (st != null && st.m_name == recipe.m_craftingStation.m_name && totem.Keeps(st.transform.position) && st.GetLevel() >= recipe.m_minStationLevel)
            {
                at = st.transform.position;
                return true;
            }
        }

        return false;
    }

    /// <summary>Something a station makes from scratch. Some recipes only upgrade, and some stations do nothing else.</summary>
    internal static bool Craftable(Recipe? recipe) =>
        recipe != null && recipe.m_enabled && !recipe.m_noCraftOnlyUpgrade && recipe.m_item != null &&
        (recipe.m_craftingStation == null || !recipe.m_craftingStation.m_upgrader) && !Links.Gems.Leave(recipe) &&
        (Overseer.useForeign.Value || !Foreign.Is(recipe.m_craftingStation));

    /// <summary>How many of this material one lot takes, 0 for what is only used for upgrades.</summary>
    private static int PerLot(Piece.Requirement req) => req.m_resItem == null || req.m_upgraderResource ? 0 : req.GetAmount(1);

    private static bool HaveMaterials(OverseerTotem totem, Recipe recipe)
    {
        if (recipe.m_requireOnlyOneIngredient) return AnyOne(totem, recipe, null, true) != null;
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req);
            if (n > 0 && RemoteWork.InChests(totem, req.m_resItem.Shared(), true) < n) return false;
        }

        return true;
    }

    /// <summary>All of it can be taken right now: a chest someone has open can't give its share.</summary>
    private static bool CanTakeMaterials(OverseerTotem totem, Recipe recipe, Access.Dest to, bool shoppingToo = true, int lots = 1, Hands? hands = null)
    {
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req) * lots;
            if (n > 0 && hands != null) n -= hands.Of(req.m_resItem.Shared());
            if (n > 0 && !RemoteWork.CanTake(totem, req.m_resItem.Shared(), n, to, shoppingToo)) return false;
        }

        return true;
    }

    /// <summary>Shopping-list items (plain quality) crafted at the base's stations once the chests hold the materials, into the shopping chest.</summary>
    private static IEnumerator<object?> Craft(OverseerTotem totem)
    {
        foreach (Container c in new List<Container>(Registry.ChestsIn(totem)))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (c == null || Sorting.ModeOf(c) != Sorting.Mode.Shopping || !totem.Keeps(c.transform.position) || !Access.Chest(totem, c) ||
                totem.Favour < Rules.Costs.Craft)
            {
                continue;
            }

            Dictionary<string, int> requests = Sorting.ReadCounts(c, Sorting.CraftKey);
            Dictionary<string, int> made = Sorting.ReadCounts(c, Sorting.CraftedKey);
            foreach (KeyValuePair<string, int> kv in requests)
            {
                if (kv.Value - (made.TryGetValue(kv.Key, out int m) ? m : 0) <= 0 || Report.ShoppingList.RecipeFor(kv.Key) is not { } recipe ||
                    !Craftable(recipe) || !StationFor(totem, recipe, out Vector3 station) ||
                        !HaveMaterials(totem, recipe) ||
                    !Handover.Ours(c) || !(recipe.m_requireOnlyOneIngredient
                        ? AnyOne(totem, recipe, Access.Dest.Chest(c), true) != null
                        : CanTakeMaterials(totem, recipe, Access.Dest.Chest(c))))
                {
                    continue;
                }

                SendCraft(totem, c, kv.Key, recipe, station);
                break; // one craft per chest per round
            }
        }
    }

    private static void SendCraft(OverseerTotem totem, Container chest, string prefab, Recipe recipe, Vector3 station)
    {
        string first = recipe.m_requireOnlyOneIngredient ? AnyOne(totem, recipe, Access.Dest.Chest(chest), true)?.item.m_shared.m_name ?? "" :
            recipe.m_resources.Length > 0 && recipe.m_resources[0].m_resItem != null ? recipe.m_resources[0].m_resItem.Shared() : "";
        Do(totem, chest.GetInstanceID() + ":craft:" + prefab, JobCraft, recipe.m_item, ChestWith(totem, first, Access.Dest.Chest(chest), true), station,
            () => chest != null && HaveMaterials(totem, recipe), () => CraftOne(totem, chest, prefab, recipe), first, true, Roles.For(recipe));
    }

    private static void CraftOne(OverseerTotem totem, Container chest, string prefab, Recipe recipe)
    {
        Access.Dest to = Access.Dest.Chest(chest);
        if (!Handover.Ours(chest) || !Access.Chest(totem, chest)) return;
        ItemDrop.ItemData item;
        if (recipe.m_requireOnlyOneIngredient)
        {
            if (AnyOne(totem, recipe, to, true) is not { } one || !totem.Spend(Rules.Costs.Craft)) return;
            int gives = Gives(recipe, one.item, one.req);
            if (!UseUp(one.chest, one.item, PerLot(one.req))) return;
            item = Made(recipe, gives, one.item.m_cheated);
        }
        else
        {
            if (!CanTakeMaterials(totem, recipe, to) || !totem.Spend(Rules.Costs.Craft)) return;
            item = Make(totem, recipe, to, true);
            if (!Cut(totem, recipe, item, chest.transform.position)) return; // another try, as long as there are gems
        }

        int count = item.m_stack;
        if (Handover.Put(chest, item) < count && !StoreItem(totem, item, chest.transform.position))
        {
            ItemDrop.DropItem(item, item.m_stack, chest.transform.position + Vector3.up, Quaternion.identity);
        }

        Dictionary<string, int> crafted = Sorting.ReadCounts(chest, Sorting.CraftedKey);
        crafted[prefab] = (crafted.TryGetValue(prefab, out int before) ? before : 0) + 1;
        Sorting.WriteCounts(chest, Sorting.CraftedKey, crafted);
        BaseLog.Did(totem, JobCraft, item.m_shared.m_name, count, chest.transform.position);
    }

    /// <summary>Takes the materials out of the minion's hands and the chests and returns what is made of them.</summary>
    private static ItemDrop.ItemData Make(OverseerTotem totem, Recipe recipe, Access.Dest to, bool shoppingToo, int lots = 1, Hands? hands = null)
    {
        bool cheated = false;
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            int n = PerLot(req) * lots;
            if (n <= 0) continue;
            if (hands?.Haul != null && req.m_resItem.Shared() == hands.Item)
            {
                n -= hands.Take(n);
                cheated |= RemoteWork.Cheated;
                if (n <= 0) continue;
            }

            RemoteWork.Take(null, totem, req.m_resItem.Shared(), n, to, shoppingToo);
            cheated |= RemoteWork.Cheated;
        }

        return Made(recipe, recipe.m_amount * lots, cheated);
    }

    /// <summary>
    /// A gem may break when it is cut: takes the broken ones off what was made and puts their shards away. False when nothing is left.
    /// Anything else is always left as it is.
    /// </summary>
    private static bool Cut(OverseerTotem totem, Recipe recipe, ItemDrop.ItemData made, Vector3 at)
    {
        int failed = Links.Gems.Failed(recipe, made.m_stack, Mathf.Max(0, Trades.Working) * 0.01f);
        if (failed <= 0) return true;
        made.m_stack -= failed;
        if (Links.Gems.Shard(recipe.m_item) is { } shard)
        {
            ItemDrop.ItemData left = shard.m_itemData.Clone();
            left.m_stack = failed;
            left.m_dropPrefab = shard.gameObject;
            left.m_worldLevel = (byte)Game.m_worldLevel;
            left.m_cheated = made.m_cheated;
            if (!StoreItem(totem, left, at)) ItemDrop.DropItem(left, left.m_stack, at + Vector3.up, Quaternion.identity);
        }

        return made.m_stack > 0;
    }

    private static ItemDrop.ItemData Made(Recipe recipe, int count, bool cheated)
    {
        ItemDrop.ItemData item = recipe.m_item.m_itemData.Clone();
        item.m_stack = count;
        item.m_quality = 1;
        if (recipe.m_craftingStation != null && recipe.m_craftingStation.m_craftingSkill != global::Skills.SkillType.None)
        {
            item.m_stack += Skilled.Extra(item, Mathf.Max(1, count / Mathf.Max(1, recipe.m_amount)));
        }

        item = Skilled.Finished(item); // before its durability, which may depend on it
        item.m_durability = item.GetMaxDurability();
        item.m_dropPrefab = recipe.m_item.gameObject;
        item.m_worldLevel = (byte)Game.m_worldLevel;
        item.m_cheated = cheated;
        return item;
    }

    /// <summary>Tops up stocked and shopping chests from the base's other chests (drop-off chests included: they're the inbox).</summary>
    private static IEnumerator<object?> Stock(OverseerTotem totem)
    {
        var kept = new List<Container>();
        var sources = new List<Container>();
        foreach (Container c in new List<Container>(Registry.ChestsIn(totem)))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (c == null || !c.m_nview.Live() || !totem.Keeps(c.transform.position) || !Access.Chest(totem, c) || c.GetInventory() == null)
            {
                continue;
            }

            Sorting.Mode mode = Sorting.ModeOf(c);
            if (mode is Sorting.Mode.Stocked or Sorting.Mode.Shopping) kept.Add(c);
            else sources.Add(c);
        }

        int moves = 0;
        foreach (Container target in kept)
        {
            if (target == null) continue; // taken down since this round began
            foreach (KeyValuePair<string, int> want in Sorting.Wants(target))
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem) || target == null) yield break;
                }

                int missing = want.Value - target.GetInventory().CountItems(want.Key);
                if (missing <= 0 || totem.Favour < Rules.Costs.Tidy) continue; // a stocked chest is refilled however often it's emptied
                if (Fullest(sources, target, want.Key) is not { } source || source.GetInventory().GetItem(want.Key) is not { } sample ||
                    !ChestCounts.Fits(target.GetInventory(), sample, 1) || !Handover.Ours(source))
                {
                    continue;
                }

                SendStock(totem, source, target, want.Key, want.Value);
                if (++moves >= MaxMoves) yield break;
            }
        }
    }

    /// <summary>The chest that has the most of an item and may give it to this one.</summary>
    private static Container? Fullest(List<Container> sources, Container target, string item)
    {
        Container? source = null;
        int most = 0;
        foreach (Container c in sources)
        {
            if (c == null || Handover.Unavailable(c) || !Access.Flows(c, target)) continue;
            int n = c.GetInventory().CountItems(item);
            if (n <= most) continue;
            most = n;
            source = c;
        }

        return source;
    }

    private static void SendStock(OverseerTotem totem, Container from, Container target, string item, int wanted) =>
        Do(totem, target.GetInstanceID() + ":" + item, JobStock, target, from.transform.position, target.transform.position,
            () => target != null && from != null && target.GetInventory().CountItems(item) < wanted && from.GetInventory().CountItems(item) > 0, () =>
        {
            if (target == null || from == null || !Access.Chest(totem, from) || !Access.Chest(totem, target) || !Access.Flows(from, target)) return;
            int still = Mathf.Min(wanted - target.GetInventory().CountItems(item), from.GetInventory().CountItems(item));
            int moved = still > 0 ? Sorting.MoveCount(from, target, item, still) : 0;
            if (moved <= 0) return;
            totem.Spend(Rules.Costs.Tidy);
            BaseLog.Did(totem, JobStock, item, moved, from.transform.position);
        }, item);
}
