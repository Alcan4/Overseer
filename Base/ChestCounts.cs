using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// How many of each item a base's chests hold. Each chest is counted on its own, so when one changes only that chest is
/// counted again, not the whole base. What lies in shopping chests is kept apart: that is waiting for a player, so
/// only crafting may use it.
/// </summary>
internal static class ChestCounts
{
    private const float FullRecount = 60f; // a safety net, in case a change ever slips past

    private sealed class Counted
    {
        public readonly Dictionary<string, int> Items = new();
        public bool Shopping;
    }

    private sealed class Base
    {
        public readonly Dictionary<string, int> Free = new();
        public readonly Dictionary<string, int> Shopping = new();
        public readonly Dictionary<Container, Counted> Chests = new();
        public readonly HashSet<Container> Changed = new();
        public int ChestVersion, ConfigVersion, AccessVersion, TotemVersion;
        public float Until;
    }

    private static readonly Dictionary<OverseerTotem, Base> bases = new();

    /// <summary>Goes up when any chest's contents or mode changes.</summary>
    internal static int Version { get; private set; }

    /// <summary>A chest's contents or mode changed: note it, and count it when someone next asks. Cheap, so it's fine mid-drag.</summary>
    internal static void Changed(Container c)
    {
        Version++;
        foreach (Base b in bases.Values)
        {
            if (b.Chests.ContainsKey(c)) b.Changed.Add(c);
        }
    }

    /// <summary>How many of an item the base's chests hold, by its shared name.</summary>
    internal static int Of(OverseerTotem totem, string item, bool shoppingToo = false)
    {
        Base b = Get(totem);
        int n = b.Free.TryGetValue(item, out int free) ? free : 0;
        return shoppingToo && b.Shopping.TryGetValue(item, out int kept) ? n + kept : n;
    }

    /// <summary>This chest holds some of it, as last counted. Two lookups, where asking the chest goes through all that is in it.</summary>
    internal static bool Holds(OverseerTotem totem, Container? c, string item) =>
        c is not null && Get(totem).Chests.TryGetValue(c, out Counted counted) && counted.Items.ContainsKey(item);

    private static Base Get(OverseerTotem totem)
    {
        if (!bases.TryGetValue(totem, out Base? b))
        {
            Registry.Forget(bases);
            bases[totem] = b = new Base { ChestVersion = -1 };
        }

        if (b.ChestVersion != Registry.ChestVersion || b.ConfigVersion != Overseer.ConfigVersion || b.AccessVersion != Access.Version || Time.time >= b.Until ||
            b.TotemVersion != Registry.ExtensionVersion)
        {
            b.ChestVersion = Registry.ChestVersion;
            b.ConfigVersion = Overseer.ConfigVersion;
            b.AccessVersion = Access.Version;
            b.TotemVersion = Registry.ExtensionVersion;
            b.Until = Time.time + FullRecount;
            b.Free.Clear();
            b.Shopping.Clear();
            b.Chests.Clear();
            b.Changed.Clear();
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (c == null) continue;
                var counted = new Counted();
                b.Chests[c] = counted;
                Count(totem, b, c, counted);
            }
        }
        else if (b.Changed.Count > 0)
        {
            foreach (Container c in b.Changed)
            {
                Counted counted = b.Chests[c];
                Dictionary<string, int> total = counted.Shopping ? b.Shopping : b.Free;
                foreach (KeyValuePair<string, int> kv in counted.Items) total[kv.Key] -= kv.Value;
                counted.Items.Clear();
                if (c != null) Count(totem, b, c, counted);
            }

            b.Changed.Clear();
        }

        return b;
    }

    private static void Count(OverseerTotem totem, Base b, Container c, Counted counted)
    {
        if (!c.m_nview.Live() || c.GetInventory() == null || !Access.Chest(totem, c))
        {
            return;
        }

        counted.Shopping = Sorting.ModeOf(c) == Sorting.Mode.Shopping;
        Dictionary<string, int> total = counted.Shopping ? b.Shopping : b.Free;
        foreach (ItemDrop.ItemData i in c.GetInventory().GetAllItems())
        {
            string name = i.m_shared.m_name;
            counted.Items[name] = (counted.Items.TryGetValue(name, out int n) ? n : 0) + i.m_stack;
            total[name] = (total.TryGetValue(name, out int t) ? t : 0) + i.m_stack;
        }
    }

    /// <summary>
    /// Whether all of this stack fits. The game's own check also counts room on stacks of another quality (fish of
    /// different sizes), which adding then can't use: it would put in a part and report a failure.
    /// </summary>
    internal static bool Fits(Inventory inv, ItemDrop.ItemData item, int count)
    {
        int max = Mathf.Max(1, item.m_shared.m_maxStackSize);
        int room = inv.GetEmptySlots() * max;
        if (room >= count) return true;
        foreach (ItemDrop.ItemData i in inv.GetAllItems())
        {
            if (i.m_stack < max && i.m_shared.m_name == item.m_shared.m_name && i.m_quality == item.m_quality && i.m_worldLevel == item.m_worldLevel &&
                Links.CraftingMods.Stack(i, item))
            {
                room += max - i.m_stack;
                if (room >= count) return true;
            }
        }

        return false;
    }
}
