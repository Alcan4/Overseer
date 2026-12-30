using System.Collections.Generic;
using HarmonyLib;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Repairs, hungry animals and ripe crops.</summary>
internal static partial class Automation
{
    // ---------------------------------------------------------------- repairs

    private const int MostRepairs = 20; // in a turn

    private static IEnumerator<object?> Repair(OverseerTotem totem)
    {
        float cost = Rules.Costs.Repair;
        int left = MostRepairs;
        Vector3 centre = totem.transform.position;
        float range = totem.Radius;
        // Only pieces known to be damaged (see Registry.Damaged), not every loaded piece.
        if (Registry.Damaged.Count == 0) yield break;
        List<WearNTear> damaged = Snap(Registry.Damaged);
        for (int i = 0; i < damaged.Count; i++)
        {
            if ((i & 63) == 0 && Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            WearNTear w = damaged[i];
            if (w == null || !w.m_nview.Live() || w.GetHealthPercentage() >= 0.999f)
            {
                Registry.Damaged.Remove(w!);
                continue;
            }

            Vector3 d = w.transform.position - centre;
            if (d.x * d.x + d.z * d.z > range * range)
            {
                continue;
            }

            if (!Rules.Greyling(w) || !Access.May(totem, w.transform.position))
            {
                continue;
            }

            if (left <= 0 || totem.Favour < cost * (MostRepairs + 1 - left))
            {
                break;
            }

            if (!totem.Keeps(w.transform.position) || w.GetComponent<OverseerTotem>() != null)
            {
                continue;
            }

            left--;
            SendRepair(totem, w, cost);
        }
    }

    private static void SendRepair(OverseerTotem totem, WearNTear w, float cost) =>
        Do(totem, w, JobRepair, w, totem.transform.position, w.transform.position, () => w != null && w.m_nview.IsValid() && w.GetHealthPercentage() < 0.999f, () =>
        {
            if (w != null && w.m_nview.IsValid() && totem.Favour >= cost && w.Repair())
            {
                totem.Spend(cost);
                BaseLog.Did(totem, JobRepair, w.GetComponent<Piece>() is { } piece ? piece.m_name : "", 1, w.transform.position);
            }
        });

    // ---------------------------------------------------------------- feeding

    private static IEnumerator<object?> Feed(OverseerTotem totem)
    {
        float cost = Rules.Costs.Feed;
        foreach (Tameable t in Snap(Registry.Animals))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (t == null || totem.Favour < cost || !t.m_nview.Live() || !t.m_nview.IsOwner() || !t.IsTamed() || !t.IsHungry() ||
                !Allowed(totem, t))
            {
                continue;
            }

            MonsterAI? ai = t.GetComponent<MonsterAI>();
            ItemDrop? food = null;
            if (ai != null && ai.m_consumeItems != null)
            {
                foreach (ItemDrop f in ai.m_consumeItems)
                {
                    if (f != null && RemoteWork.InChests(totem, f.Shared()) > 0)
                    {
                        food = f;
                        break;
                    }
                }
            }

            if (food == null)
            {
                if (ai != null && ai.m_consumeItems is { Count: > 0 } eats && eats[0] != null) Greylings.Missing(totem, JobFeed, t, eats[0].Shared());
                continue;
            }

            SendFeed(totem, t, food, cost);
        }
    }

    private static void SendFeed(OverseerTotem totem, Tameable t, ItemDrop food, float cost) =>
        Do(totem, t, JobFeed, t, ChestWith(totem, food.Shared(), Access.Dest.UsedUp), t.transform.position,
            () => t != null && t.m_nview.IsValid() && t.IsHungry(), () =>
        {
            if (t != null && t.m_nview.IsValid() && t.IsHungry() && totem.Favour >= cost &&
                RemoteWork.Take(null, totem, food.Shared(), 1, Access.Dest.UsedUp) == 1)
            {
                totem.Spend(cost);
                Effects.Apart(ref t.m_sootheEffect, t.m_character != null ? t.m_character.GetCenterPoint() : t.transform.position, Quaternion.identity, () =>
                {
                    t.OnConsumedItem(food);
                    return !t.IsHungry();
                });
                BaseLog.Did(totem, JobFeed, food.Shared(), 1, t.transform.position);
            }
        }, food.Shared());

    // ---------------------------------------------------------------- harvesting

    /// <summary>
    /// Harvests ripe crops and plants them again on the spot. A crop is only harvested when its seed (what planting it
    /// costs) is in the base's chests or part of the harvest itself, as with barley, so fields never empty. Collecting then
    /// carries the harvest in.
    /// </summary>
    private static IEnumerator<object?> Harvest(OverseerTotem totem)
    {
        float cost = Rules.Costs.Item;
        int left = MostCrops;
        foreach (Pickable crop in Snap(Registry.Crops))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (left <= 0 || totem.Favour < cost)
            {
                break;
            }

            if (crop == null || crop.m_picked || !crop.m_nview.Live() || !Allowed(totem, crop))
            {
                continue;
            }

            if (crop.m_respawnTimeMinutes > 0f)
            {
                if (!Bears(crop)) continue;
                left--;
                SendPick(totem, crop, cost);
                continue;
            }

            GameObject? sapling = Registry.SaplingFor(crop);
            Piece? piece = sapling != null ? sapling.GetComponent<Piece>() : null;
            bool stored = piece != null && HasAll(totem, piece);
            if (piece == null || (!stored && !SowsItself(crop, piece)))
            {
                if (piece != null && FirstLacking(totem, piece) is { } lacking) Greylings.Missing(totem, JobHarvest, crop, lacking);
                continue;
            }

            left--;
            string seed = "";
            foreach (Piece.Requirement req in piece.m_resources)
            {
                if (stored && req.m_resItem != null) seed = req.m_resItem.Shared();
            }

            SendHarvest(totem, crop, sapling!, piece, seed, cost);
        }
    }

    private const int MostCrops = 20; // in a turn

    private static void SendHarvest(OverseerTotem totem, Pickable crop, GameObject sapling, Piece piece, string seed, float cost) =>
        Do(totem, crop, JobHarvest, crop, seed.Length > 0 ? ChestWith(totem, seed, Access.Dest.UsedUp) : totem.transform.position, crop.transform.position,
            () => crop != null && crop.m_nview.IsValid() && !crop.m_picked, () =>
        {
            if (crop != null && crop.m_nview.IsValid() && !crop.m_picked && totem.Favour >= cost &&
                (CanTakeSeed(totem, piece) || SowsItself(crop, piece)))
            {
                HarvestOne(totem, crop, sapling, piece);
            }
        }, seed, true);

    /// <summary>Planted, ripe, and nothing gets angry when it is picked.</summary>
    private static bool Bears(Pickable crop) =>
        crop != null && crop.m_nview.IsValid() && !crop.m_picked && crop.GetEnabled != 0 && crop.m_aggravateRange <= 0f && Registry.BearsAgain(crop);

    private static void SendPick(OverseerTotem totem, Pickable crop, float cost) =>
        Do(totem, crop, JobHarvest, crop, totem.transform.position, crop.transform.position, () => Bears(crop), () =>
        {
            if (!Bears(crop) || totem.Favour < cost) return;
            Pick(crop);
            totem.Spend(cost);
            BaseLog.Did(totem, JobHarvest, Yields(crop), 1, crop.transform.position);
        }, null, true);

    private static string Yields(Pickable crop) =>
        crop.m_itemPrefab != null && crop.m_itemPrefab.GetComponent<ItemDrop>() is { } made ? made.Shared() : "";

    /// <summary>Picks it, and notes where the harvest lies so that it is carried in.</summary>
    private static void Pick(Pickable crop)
    {
        var makes = new HashSet<string>();
        if (crop.m_itemPrefab != null) makes.Add(crop.m_itemPrefab.name);
        foreach (DropTable.DropData d in crop.m_extraDrops.m_drops)
        {
            if (d.m_item != null) makes.Add(d.m_item.name);
        }

        if (harvested.Count >= MostHarvested) harvested.Clear(); // bases left behind
        harvested[makes] = (crop.transform.position, Time.time + HarvestLies, false);
        Vector3 at = crop.transform.position;
        if (crop.m_pickEffectAtSpawnPoint) at += crop.GetSpawnOffset();
        Effects.Apart(ref crop.m_pickEffector, at, Quaternion.identity, () =>
        {
            Vector3 from = crop.transform.position + crop.GetSpawnOffset(); // the crop itself may be gone afterwards
            Fallen.Clear();
            holdDrops = true;
            try
            {
                crop.m_nview.InvokeRPC("RPC_Pick", Skilled.Extra(crop));
            }
            finally
            {
                holdDrops = false;
            }

            for (int i = 0; i < Fallen.Count; i++)
            {
                (GameObject what, int stack) = Fallen[i];
                int height = i;
                Effects.Then(() => LetFall(what, stack, from + 0.5f * height * Vector3.up));
            }

            Fallen.Clear();
            return crop == null || crop.m_picked;
        }, Player.m_localPlayer != null ? Player.m_localPlayer.GetZDOID() : ZDOID.None);
    }

    private static readonly List<(GameObject What, int Stack)> Fallen = new();
    private static bool holdDrops; // while the game picks a crop for a minion

    /// <summary>
    /// The game drops a harvest one by one, all in the frame it is picked in, and each takes a millisecond or more. What a
    /// minion picks falls as one stack of each kind, in the next frames. A player's harvest stays as it is.
    /// </summary>
    [HarmonyPatch(typeof(Pickable), nameof(Pickable.Drop))]
    private static class DropsLater
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(GameObject prefab, int stack)
        {
            if (!holdDrops || prefab == null || prefab.GetComponent<ItemDrop>() is not { } item) return true;
            int most = item.m_itemData.m_shared.m_maxStackSize;
            for (int i = 0; i < Fallen.Count; i++)
            {
                if (Fallen[i].What != prefab || Fallen[i].Stack + stack > most) continue;
                Fallen[i] = (prefab, Fallen[i].Stack + stack);
                return false;
            }

            Fallen.Add((prefab, stack));
            return false;
        }
    }

    /// <summary>As Pickable.Drop does it.</summary>
    private static void LetFall(GameObject what, int stack, Vector3 at)
    {
        Vector2 aside = Random.insideUnitCircle * 0.2f;
        GameObject made = Object.Instantiate(what, at + new Vector3(aside.x, 0f, aside.y), Quaternion.Euler(0f, Random.Range(0, 360), 0f));
        if (made.GetComponent<ItemDrop>() is { } drop)
        {
            drop.SetStack(stack);
            ItemDrop.OnCreateNew(drop);
        }

        if (made.GetComponent<Rigidbody>() is { } body && body != null) body.linearVelocity = Vector3.up * 4f;
    }

    private static void HarvestOne(OverseerTotem totem, Pickable crop, GameObject sapling, Piece piece)
    {
        bool stored = CanTakeSeed(totem, piece);
        if (stored) TakeSeed(totem, piece);
        Vector3 pos = crop.transform.position;
        Quaternion rot = crop.transform.rotation;
        string yields = Yields(crop);
        Pick(crop);
        int level = Trades.Working; // by the time it is sown, nobody is at work any more
        Effects.Then(() =>
        {
            if (!stored && !TakeFallen(piece, pos) && totem != null && totem.Valid) TakeSeed(totem, piece); // something else picked it up already
            Links.CraftingMods.SownBy(Object.Instantiate(sapling, pos, rot), level);
        }); // picking and sowing in one frame was three milliseconds
        totem.Spend(Rules.Costs.Item);
        BaseLog.Did(totem, JobHarvest, yields, 1, pos);
    }

    private static void TakeSeed(OverseerTotem totem, Piece piece)
    {
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && req.m_amount > 0) RemoteWork.Take(null, totem, req.m_resItem.Shared(), req.m_amount, Access.Dest.UsedUp);
        }
    }

    /// <summary>What it drops is its own seed, and enough of it: barley, flax. Then none has to be left in the chests.</summary>
    private static bool SowsItself(Pickable crop, Piece piece)
    {
        if (crop.m_itemPrefab == null || crop.m_itemPrefab.GetComponent<ItemDrop>() is not { } made) return false;
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && req.m_amount > 0 && (req.m_resItem.Shared() != made.Shared() || req.m_amount > crop.m_amount)) return false;
        }

        return true;
    }

    /// <summary>Takes the seed out of what was just harvested here. The newest drops are last in the game's list.</summary>
    private static bool TakeFallen(Piece piece, Vector3 at)
    {
        List<ItemDrop> all = ItemDrop.s_instances;
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem == null) continue;
            string seed = req.m_resItem.Shared();
            int left = req.m_amount;
            for (int i = all.Count - 1; i >= 0 && left > 0; i--)
            {
                ItemDrop drop = all[i];
                if (drop == null || !drop.m_nview.Live() || !drop.m_nview.IsOwner() || drop.m_itemData == null ||
                    (drop.transform.position - at).sqrMagnitude > PickupRange * PickupRange || drop.Shared() != seed || busy.Contains(drop)) continue;
                int n = Mathf.Min(left, drop.m_itemData.m_stack);
                left -= n;
                if (n < drop.m_itemData.m_stack) drop.SetStack(drop.m_itemData.m_stack - n);
                else ZNetScene.instance.Destroy(drop.gameObject);
            }

            if (left > 0) return false;
        }

        return true;
    }

    private static bool CanTakeSeed(OverseerTotem totem, Piece piece)
    {
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && req.m_amount > 0 && !RemoteWork.CanTake(totem, req.m_resItem.Shared(), req.m_amount, Access.Dest.UsedUp)) return false;
        }

        return true;
    }

    private static string? FirstLacking(OverseerTotem totem, Piece piece)
    {
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && RemoteWork.InChests(totem, req.m_resItem.Shared()) <= 0) return req.m_resItem.Shared();
        }

        return null;
    }

    private static bool HasAll(OverseerTotem totem, Piece piece)
    {
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && req.m_amount > 0 && RemoteWork.InChests(totem, req.m_resItem.Shared()) < req.m_amount)
            {
                return false;
            }
        }

        return true;
    }
}
