using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What machines made and what was harvested, carried into the chests.</summary>
internal static partial class Automation
{
    private const float PickupRange = 2.5f;

    // Where crops were just harvested and what they drop, so collecting can carry the harvest in.
    // By that list, which each spot has to itself. A spot is forgotten once nothing has been lying there for a while and
    // somebody looked: the job may be off, or without favour, for longer than that.
    private static readonly Dictionary<HashSet<string>, (Vector3 at, float until, bool looked)> harvested = new();
    private static readonly List<HashSet<string>> bare = new();
    private const float HarvestLies = 150f;
    private const int MostHarvested = 2000;

    internal static HashSet<string> MakesOf(Smelter s)
    {
        int prefab = s.m_nview.GetZDO().GetPrefab();
        int kinds = s.m_conversion.Count;
        if (makesOf.TryGetValue(prefab, out (int kinds, HashSet<string> makes) known) && known.kinds == kinds) return known.makes;
        var makes = new HashSet<string>();
        makesOf[prefab] = (kinds, makes);
        foreach (Smelter.ItemConversion c in s.m_conversion)
        {
            if (c.m_to != null) makes.Add(Names.Of(c.m_to));
            if (Links.Gems.Shard(c.m_to) is { } shard) makes.Add(Names.Of(shard)); // when it breaks
        }

        return makes;
    }

    private static HashSet<string> MakesOf(Fermenter f)
    {
        int prefab = f.m_nview.GetZDO().GetPrefab();
        int kinds = f.m_conversion.Count;
        if (makesOf.TryGetValue(prefab, out (int kinds, HashSet<string> makes) known) && known.kinds == kinds) return known.makes;
        var makes = new HashSet<string>();
        makesOf[prefab] = (kinds, makes);
        foreach (Fermenter.ItemConversion c in f.m_conversion)
        {
            if (c.m_to != null) makes.Add(Names.Of(c.m_to));
        }

        return makes;
    }

    // By the machine's prefab. Other mods add to what a machine can make, some of them later on.
    private static readonly Dictionary<int, (int kinds, HashSet<string> makes)> makesOf = new();
    private static readonly Dictionary<string, HashSet<string>> only = new();

    private static HashSet<string> Only(ItemDrop item)
    {
        string name = Names.Of(item);
        if (!only.TryGetValue(name, out HashSet<string>? makes)) only[name] = makes = new HashSet<string> { name };
        return makes;
    }

    /// <summary>
    /// Collecting empties finished machines (beehives, sap extractors, fermenters, smelters and kilns), noting where each puts what, and
    /// then carries what lies there into the base's chests: one favour charge per stack carried. Only drops lying at a machine's output
    /// that the machine makes are touched.
    /// </summary>
    private static IEnumerator<object?> EmptyHives(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        foreach (Beehive b in Snap(Registry.Beehives))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (b == null || !b.m_nview.Live() || b.m_spawnPoint == null || b.m_honeyItem == null || !Allowed(totem, b))
            {
                continue;
            }

            // With every chest full it stays in the hive, where it is safe, instead of piling up on the ground. The game lets
            // anybody empty a hive, twice at the same moment even, so only the PC that runs it does.
            if (b.GetHoneyLevel() > 0 && Handover.Ours(b) && ChestFor(totem, b.m_honeyItem.m_itemData, b.m_spawnPoint.position) != null)
            {
                Effects.Apart(ref b.m_spawnEffect, b.m_spawnPoint.position, Quaternion.identity, () =>
                {
                    b.Extract();
                    return b.GetHoneyLevel() == 0;
                });
            }

            outputs.Add((b.m_spawnPoint.position, Only(b.m_honeyItem)));
        }
    }

    private static IEnumerator<object?> EmptySap(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        foreach (SapCollector s in Snap(Registry.SapCollectors))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (s == null || !s.m_nview.Live() || s.m_spawnPoint == null || s.m_spawnItem == null || !Allowed(totem, s))
            {
                continue;
            }

            // Half full or more, so nobody runs for a single drop.
            if (s.GetLevel() * 2 >= s.m_maxLevel && s.GetLevel() > 0 && Handover.Ours(s) &&
                ChestFor(totem, s.m_spawnItem.m_itemData, s.m_spawnPoint.position) != null)
            {
                Effects.Apart(ref s.m_spawnEffect, s.m_spawnPoint.position, Quaternion.identity, () =>
                {
                    s.Extract();
                    return s.GetLevel() == 0;
                });
            }

            outputs.Add((s.m_spawnPoint.position, Only(s.m_spawnItem)));
        }
    }

    private static IEnumerator<object?> Tap(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        foreach (Fermenter f in Snap(Registry.Fermenters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (f == null || !f.m_nview.Live() || f.m_outputPoint == null || !Allowed(totem, f))
            {
                continue;
            }

            if (f.GetStatus() == Fermenter.Status.Ready && Handover.Ours(f) &&
                (f.GetItemConversion(f.GetContent())?.m_to is not { } mead || ChestFor(totem, mead.m_itemData, f.m_outputPoint.position) != null))
            {
                Effects.Apart(ref f.m_tapEffects, f.transform.position, f.transform.rotation, () =>
                {
                    f.m_nview.InvokeRPC("RPC_Tap");
                    return f.GetContent() == 0;
                });
            }

            outputs.Add((f.m_outputPoint.position, MakesOf(f)));
        }
    }

    private static IEnumerator<object?> EmptySmelters(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        foreach (Smelter s in Snap(Registry.Smelters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (!Usable(totem, s) || s.m_outputPoint == null)
            {
                continue;
            }

            if (s.GetProcessedQueueSize() > 0 && Handover.Ours(s))
            {
                Effects.Apart(ref s.m_produceEffects, s.transform.position, s.transform.rotation, () =>
                {
                    s.m_nview.InvokeRPC("RPC_EmptyProcessed");
                    return s.GetProcessedQueueSize() == 0;
                });
            }

            outputs.Add((s.m_outputPoint.position, MakesOf(s)));
        }
    }

    /// <summary>The harvest in the fields is carried in with what the machines made.</summary>
    private static IEnumerator<object?> CarryIn(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        bare.Clear();
        foreach (KeyValuePair<HashSet<string>, (Vector3 at, float until, bool looked)> h in harvested)
        {
            if (!totem.Keeps(h.Value.at)) continue; // another base's, or left behind with it
            bool late = h.Value.until < Time.time;
            if (!late || !h.Value.looked) outputs.Add((h.Value.at, h.Key));
            if (late) bare.Add(h.Key);
        }

        foreach (HashSet<string> makes in bare)
        {
            (Vector3 at, float until, bool looked) spot = harvested[makes];
            if (spot.looked) harvested.Remove(makes);
            else harvested[makes] = (spot.at, spot.until, true); // one last look, now
        }

        IEnumerator<object?> sweep = Sweeping(totem, outputs, true);
        while (sweep.MoveNext())
        {
            yield return null;
            if (!Alive(totem)) yield break;
        }
    }

    /// <summary>The same at once, for the one output of a machine that catches up.</summary>
    internal static void Sweep(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs)
    {
        IEnumerator<object?> sweep = Sweeping(totem, outputs, false);
        while (sweep.MoveNext())
        {
        }
    }

    /// <summary>Carries the drops lying at these outputs into chests, by minion or at once. Pauses when a frame's time is used up.</summary>
    private static IEnumerator<object?> Sweeping(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs, bool minions)
    {
        if (outputs.Count == 0)
        {
            yield break;
        }

        // Drops per output, so one minion carries a machine's whole pile instead of one minion per drop.
        var piles = new List<ItemDrop>[outputs.Count];
        IEnumerator<object?> look = Lying(totem, outputs, piles, minions);
        while (look.MoveNext())
        {
            yield return null;
            if (!Alive(totem)) yield break;
        }

        float cost = Rules.Costs.Item;
        for (int o = 0; o < piles.Length; o++)
        {
            if (piles[o] is not { } pile) continue;
            if (minions && Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            // Some of it may be gone since it was looked at.
            pile.RemoveAll(d => d == null || !d.m_nview.Live() || busy.Contains(d));
            string outKey = "out:" + Mathf.RoundToInt(outputs[o].at.x) + "," + Mathf.RoundToInt(outputs[o].at.z);
            if (pile.Count == 0 || totem.Favour < cost || Skipped(outKey) || ChestFor(totem, pile[0].m_itemData, pile[0].transform.position) is not { } chest)
            {
                continue;
            }

            if (!minions)
            {
                StoreAll(totem, pile, cost, 0f);
                continue;
            }

            // One pile is one trip; a big one is shared out over a few of them.
            int trips = Mathf.Clamp(Mathf.CeilToInt(pile.Count / (float)DropsPerTrip), 1, TripsPerPile);
            int each = Mathf.CeilToInt(pile.Count / (float)trips);
            Vector3 lies = outputs[o].at, to = chest.transform.position;
            for (int at = 0; at < pile.Count && !Greylings.Full(totem, JobCollect) && Enclosure.Fits(totem, lies, to); at += each)
            {
                Haul(totem, pile.GetRange(at, Mathf.Min(each, pile.Count - at)), at == 0 ? outKey : "", lies, to, cost);
            }
        }
    }

    /// <summary>Finds what lies at each output. Pauses like the rest of it when the minions do the carrying.</summary>
    private static IEnumerator<object?> Lying(OverseerTotem totem, List<(Vector3 at, HashSet<string> makes)> outputs, List<ItemDrop>?[] piles, bool pauses)
    {
        List<ItemDrop> all = ItemDrop.s_instances;
        Vector3 centre = totem.transform.position;
        float reach = totem.Radius + 10f; // an output can stick out over the edge a little
        reach *= reach;
        // Backwards: what is picked up while this pauses makes the list shorter, and then nothing is skipped or counted twice.
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (pauses && (i & 15) == 0 && Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (i >= all.Count) continue; // a base that was left took many with it meanwhile
            ItemDrop drop = all[i];
            if (drop == null || !drop.m_nview.Live() || drop.m_itemData == null) continue;
            Vector3 pos = drop.transform.position;
            float dx = pos.x - centre.x, dz = pos.z - centre.z;
            if (dx * dx + dz * dz > reach) continue; // most loaded drops are out in the world
            for (int o = 0; o < outputs.Count; o++)
            {
                if ((pos - outputs[o].at).sqrMagnitude < PickupRange * PickupRange && outputs[o].makes.Contains(Names.Of(drop.m_itemData, drop)))
                {
                    if (harvested.TryGetValue(outputs[o].makes, out (Vector3 at, float until, bool looked) spot))
                    {
                        harvested[outputs[o].makes] = (spot.at, Time.time + HarvestLies, false);
                    }
                    if (busy.Contains(drop)) break; // somebody is on the way
                    // One another PC runs may be on its way into somebody's pocket: asked for, like picking it up does.
                    if (drop.m_nview.IsOwner())
                    {
                        List<ItemDrop> lying = piles[o] ??= new List<ItemDrop>();
                        if (!lying.Contains(drop)) lying.Add(drop);
                    }
                    else drop.RequestOwn();
                    break;
                }
            }
        }
    }

    private const int DropsPerTrip = 4, TripsPerPile = 3;

    /// <summary>Has one minion carry these drops from a machine's output into a chest. No key: not the pile's first trip.</summary>
    private static void Haul(OverseerTotem totem, List<ItemDrop> pile, string outKey, Vector3 from, Vector3 to, float cost)
    {
        foreach (ItemDrop drop in pile) busy.Add(drop);
        void Release()
        {
            foreach (ItemDrop drop in pile) busy.Remove(drop);
        }

        int count = 0;
        foreach (ItemDrop drop in pile) count += drop.m_itemData.m_stack;
        string label = Text.T("job_collect") + " " + Text.Localize(pile[0].Shared()) + (count > 1 ? " ×" + count : "");
        Greylings.Job? haul = null;
        haul = Greylings.Make(totem, JobCollect, pile[0].Shared(), label, from, to,
            () => pile.Exists(d => d != null && d.m_nview.Live()),
            () =>
            {
                Release();
                learned.Remove(outKey);
                if (!totem.AutoOn(JobCollect)) return; // it fell in a raid or the job was switched off on the way
                StoreAll(totem, pile, cost, Priorities.Reserve(totem, JobCollect));
            },
            () =>
            {
                Release();
                // The whole pile vanished before the minion got there: something else picks this output up.
                if (outKey.Length > 0 && !haul!.Given && !pile.Exists(d => d != null && d.m_nview.Live())) Beaten(outKey, label, from);
            }, things: pile, elsewhere: () =>
            {
                ItemDrop? drop = pile.Find(d => d != null && d.m_nview.Live());
                Container? chest = drop != null ? ChestFor(totem, drop.m_itemData, drop.transform.position) : null;
                return chest != null ? chest.transform.position : null;
            });
        Greylings.Send(haul);
    }

    /// <summary>
    /// A base chest with room for this, an ordinary one already holding it first. Failing those a drop-off chest, which
    /// gets sorted out later, or a stocked chest that already holds it. Never a shopping chest: that is someone's order.
    /// One the minions found no way to only when there is no other.
    /// </summary>
    private static Container? ChestFor(OverseerTotem totem, ItemDrop.ItemData item, Vector3 from)
    {
        if (!Access.Ready) return null;
        Access.Guard guard = Access.GuardAt(from);
        Container? best = null, dropOff = null, stocked = null, foreign = null, shut = null;
        bool foreignHas = false;
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || !totem.Keeps(c.transform.position) || !c.m_nview.Live() || Handover.Unavailable(c) || !Access.Chest(totem, c) ||
                !Access.Dest.Chest(c).Takes(guard))
            {
                continue;
            }

            Sorting.Mode mode = Sorting.ModeOf(c);
            Inventory inv = c.GetInventory();
            if (mode == Sorting.Mode.Shopping || inv == null || !ChestCounts.Fits(inv, item, item.m_stack))
            {
                continue;
            }

            if (!c.m_nview.IsOwner())
            {
                bool has = inv.ContainsItemByName(item.m_shared.m_name);
                if ((foreign == null || (has && !foreignHas)) && (has || mode != Sorting.Mode.Stocked))
                {
                    foreign = c;
                    foreignHas = has;
                }

                continue;
            }

            if (Enclosure.Known(totem, c.transform.position))
            {
                if (shut == null && (mode != Sorting.Mode.Stocked || inv.ContainsItemByName(item.m_shared.m_name))) shut = c;
                continue;
            }

            if (mode == Sorting.Mode.DropOff)
            {
                dropOff ??= c;
                continue;
            }

            if (mode == Sorting.Mode.Stocked)
            {
                if (stocked == null && inv.ContainsItemByName(item.m_shared.m_name)) stocked = c;
                continue;
            }

            if (inv.ContainsItemByName(item.m_shared.m_name))
            {
                return c;
            }

            best ??= c;
        }

        Container? found = best != null ? best : dropOff != null ? dropOff : stocked != null ? stocked : shut;
        // A chest run by another PC that suits better, or the only one with room: ours by the next round.
        if (foreign != null && (foreignHas || found == null || found == shut)) Handover.Ours(foreign);
        return found;
    }

    private static readonly List<ItemDrop> together = new();

    /// <summary>
    /// Puts these drops into base chests. Machines drop everything one by one, so what is alike goes in as one stack: that looks for
    /// a chest, changes it and writes it down once instead of for each piece.
    /// </summary>
    private static void StoreAll(OverseerTotem totem, List<ItemDrop> pile, float cost, float reserve)
    {
        string full = ""; // no chest has room for this
        bool alone = false; // a whole stack of it fits nowhere, but one by one it may
        for (int i = 0; i < pile.Count; i++)
        {
            ItemDrop first = pile[i];
            if (first == null || !first.m_nview.Live() || first.Shared() == full || !Ready(first)) continue;
            float left = totem.Favour - cost;
            if (left < 0f || totem.Favour < reserve) return;
            ItemDrop.ItemData item = first.m_itemData;
            int count = item.m_stack;
            together.Clear();
            together.Add(first);
            for (int j = i + 1; j < pile.Count && !alone && left >= cost && left >= reserve; j++)
            {
                ItemDrop next = pile[j];
                if (next == null || !next.m_nview.Live() || !Alike(item, next.m_itemData) || !Ready(next)) continue;
                if (count + next.m_itemData.m_stack > item.m_shared.m_maxStackSize) continue;
                count += next.m_itemData.m_stack;
                left -= cost;
                together.Add(next);
            }

            if (Store(totem, together, count)) totem.Spend(cost * together.Count);
            else if (together.Count > 1)
            {
                alone = true;
                i--; // this one again
            }
            else full = item.m_shared.m_name;
        }

        together.Clear();
    }

    /// <summary>Only the PC that runs a drop can take it off the ground. Storing one it doesn't run would leave the drop lying there.</summary>
    private static bool Ready(ItemDrop drop)
    {
        if (!drop.m_nview.IsOwner())
        {
            drop.RequestOwn();
            return false;
        }

        if (!Handover.Ours(drop.m_nview)) return false; // too far away to be sure
        drop.Load(); // the stack may have changed since it was last looked at
        return true;
    }

    /// <summary>They go into one stack without anything getting lost.</summary>
    private static bool Alike(ItemDrop.ItemData a, ItemDrop.ItemData b) =>
        a.m_shared.m_name == b.m_shared.m_name && a.m_shared.m_maxStackSize > 1 && a.m_quality == b.m_quality && a.m_variant == b.m_variant &&
        a.m_worldLevel == b.m_worldLevel && a.m_cheated == b.m_cheated && a.m_customData.Count == 0 && b.m_customData.Count == 0;

    /// <summary>Puts these drops into a base chest as one stack. False if no chest has room for it.</summary>
    private static bool Store(OverseerTotem totem, List<ItemDrop> drops, int count)
    {
        Vector3 at = drops[0].transform.position;
        ItemDrop.ItemData item = drops[0].m_itemData.Clone();
        item.m_stack = count;
        Container? best = ChestFor(totem, item, at);
        if (!Handover.Ours(best)) return false;
        int went = Handover.Put(best!, item);
        BaseLog.Did(totem, JobCollect, item.m_shared.m_name, went, at);
        for (int i = 0, rest = went; i < drops.Count && rest > 0; i++)
        {
            int stack = drops[i].m_itemData.m_stack;
            if (rest >= stack) ZNetScene.instance.Destroy(drops[i].gameObject);
            else drops[i].SetStack(stack - rest);
            rest -= stack;
        }

        return went > 0;
    }

    /// <summary>Puts a made item (not lying on the ground) into a base chest. False when no chest has room; the stack is then what is left.</summary>
    private static bool StoreItem(OverseerTotem totem, ItemDrop.ItemData item, Vector3 from)
    {
        Container? best = ChestFor(totem, item, from);
        int count = item.m_stack;
        return Handover.Ours(best) && Handover.Put(best!, item) >= count;
    }
}
