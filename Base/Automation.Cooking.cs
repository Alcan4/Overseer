using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Cooking stations: done food off, raw food on.</summary>
internal static partial class Automation
{
    private static bool Cooking(CookingStation c) =>
        (c.m_requireFire && c.IsFireLit()) || (c.m_useFuel && c.GetFuel() > 0f);

    /// <summary>The first cooked or burnt slot, or -1.</summary>
    private static int DoneSlot(CookingStation c)
    {
        for (int i = 0; i < c.m_slots.Length; i++)
        {
            c.GetSlot(i, out string name, out float _, out CookingStation.Status _, out bool _);
            if (name != "" && c.IsItemDone(name)) return i;
        }

        return -1;
    }

    /// <summary>Takes food off before it burns (into a chest), and puts raw food from the chests on while the fire burns.</summary>
    private static IEnumerator<object?> Cook(OverseerTotem totem)
    {
        foreach (CookingStation c in Snap(Registry.CookingStations))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (c == null || !c.m_nview.Live() || c.m_slots == null || !Allowed(totem, c) || totem.Favour < Rules.Costs.Item)
            {
                continue;
            }

            int slot = DoneSlot(c);
            if (slot >= 0)
            {
                c.GetSlot(slot, out string name, out float _, out CookingStation.Status _, out bool _);
                GameObject? prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
                if (prefab == null || prefab.GetComponent<ItemDrop>() is not { } drop || ChestFor(totem, drop.m_itemData, c.transform.position) is not { } chest)
                {
                    continue;
                }

                SendDone(totem, c, chest, drop.Shared());
                continue;
            }

            if (!Overseer.cookRefill.Value || !Cooking(c) || c.GetFreeSlot() < 0)
            {
                continue;
            }

            if (RawFor(totem, c) is { } raw) SendRaw(totem, c, raw);
        }
    }

    /// <summary>Everything cooked or burnt comes off in one trip.</summary>
    private static void SendDone(OverseerTotem totem, CookingStation c, Container chest, string item) =>
        Do(totem, c, JobCook, c, c.transform.position, chest.transform.position, () => c != null && c.m_nview.IsValid() && DoneSlot(c) >= 0, () =>
        {
            if (c == null || !c.m_nview.IsValid()) return;
            for (int i = DoneSlot(c); i >= 0; i = DoneSlot(c))
            {
                c.GetSlot(i, out string name, out float _, out CookingStation.Status _, out bool cheated);
                GameObject? prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
                if (prefab == null || prefab.GetComponent<ItemDrop>() is not { } drop) break;
                ItemDrop.ItemData data = drop.m_itemData.Clone();
                data.m_stack = 1;
                data.m_dropPrefab = prefab;
                data.m_worldLevel = (byte)Game.m_worldLevel;
                data.m_cheated = cheated;
                if (c.m_canGiveBonusYield) data.m_stack += Skilled.Extra(data, 1);
                data = Skilled.Finished(data);
                int made = data.m_stack;
                // Checked before storing: food that went into a chest has to come off the station, favour or not.
                if (totem.Favour < Rules.Costs.Item || !totem.NView.IsOwner() || !StoreItem(totem, data, c.transform.position)) break;
                totem.Spend(Rules.Costs.Item);
                c.SetSlot(i, "", 0f, CookingStation.Status.NotDone, false);
                BaseLog.Did(totem, JobCook, data.m_shared.m_name, made, c.transform.position);
                c.m_nview.InvokeRPC(ZNetView.Everybody, "RPC_SetSlotVisual", i, "");
            }
        }, item, true);

    /// <summary>The first raw food the chests have that this station cooks and that is wanted, by its shared name.</summary>
    private static string? RawFor(OverseerTotem totem, CookingStation c)
    {
        foreach (CookingStation.ItemConversion conv in c.m_conversion)
        {
            if (conv.m_from != null && RemoteWork.InChests(totem, conv.m_from.Shared()) > 0 && Targets.Room(totem, conv.m_to) > 0)
            {
                return conv.m_from.Shared();
            }
        }

        return null;
    }

    private static void SendRaw(OverseerTotem totem, CookingStation c, string raw, Hands? hands = null) =>
        Do(totem, c, JobCook, c, From(totem, raw, Access.Dest.Machine(c), hands), c.transform.position,
            () => c != null && c.m_nview.IsValid() && c.GetFreeSlot() >= 0 && Cooking(c), () =>
        {
            if (c == null || !c.m_nview.IsValid()) return;
            foreach (CookingStation.ItemConversion conv in c.m_conversion)
            {
                if (conv.m_from == null || conv.m_from.Shared() != raw) continue;
                int room = Targets.Room(totem, conv.m_to);
                Targets.Loaded();
                for (int free = c.GetFreeSlot(); free >= 0 && room-- > 0 && Take(totem, raw, 1, Access.Dest.Machine(c), hands) == 1; free = c.GetFreeSlot())
                {
                    c.SetSlot(free, conv.m_from.name, 0f, CookingStation.Status.NotDone, RemoteWork.Cheated);
                    BaseLog.Did(totem, JobCook, raw, 1, c.transform.position);
                    c.m_nview.InvokeRPC(ZNetView.Everybody, "RPC_SetSlotVisual", free, conv.m_from.name);
                }

                break;
            }
        }, raw, hands: hands);
}
