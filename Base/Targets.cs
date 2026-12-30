using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Production targets: how many of a thing the base's machines and stations make should lie in its chests, such as 200 coal. The
/// minions make it until that many are there (counting what is still inside them) and then stop. Without a target
/// nothing changes: smelters work off all the ore there is and kilns make just what the base will burn. Kept on the Overseer.
/// </summary>
internal static class Targets
{
    private const int Step = 10, BigStep = 50;
    private const int Most = 9990;

    /// <summary>How many more one click asks for: one at a time for gear, which doesn't stack.</summary>
    public static int StepFor(ItemDrop? item, bool big) =>
        item != null && item.m_itemData.m_shared.m_maxStackSize <= 1 ? big ? 5 : 1 : big ? BigStep : Step;

    private const float MakingFor = 2f; // how long a count of what the machines hold is used again
    private static readonly int Key = "overseer_targets".GetStableHashCode();

    private static readonly Dictionary<OverseerTotem, (string text, Dictionary<string, int> map)> known = new();
    private static readonly Dictionary<(OverseerTotem, string), int> making = new();
    private static float makingUntil;

    private static readonly Dictionary<string, int> none = new(); // stays empty

    private static Dictionary<string, int> Map(OverseerTotem totem)
    {
        if (!Overseer.targets.Value) return none;
        string text = totem.Valid ? totem.NView.GetZDO().GetString(Key, "") : "";
        if (known.TryGetValue(totem, out (string text, Dictionary<string, int> map) had) && had.text == text)
        {
            return had.map;
        }

        if (known.Count > 8) known.Clear();
        Dictionary<string, int> map = Sorting.ParseCounts(text);
        known[totem] = (text, map);
        return map;
    }

    /// <summary>How many of this product (by prefab name) the base should keep, 0 for no target.</summary>
    public static int Of(OverseerTotem totem, string prefab) => Map(totem).TryGetValue(prefab, out int n) ? n : 0;

    /// <summary>All of them, by prefab name. Don't change it.</summary>
    internal static Dictionary<string, int> All(OverseerTotem totem) => Map(totem);

    /// <summary>Another number whenever they are changed.</summary>
    internal static int Version(OverseerTotem totem) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Map(totem));

    public static bool Any(OverseerTotem totem) => Map(totem).Count > 0;

    public static void Change(OverseerTotem totem, string prefab, int by)
    {
        if (totem.Valid) totem.NView.InvokeRPC("RPC_OverseerTarget", prefab, by); // to whoever runs it, often ourselves
    }

    /// <summary>The change itself, on the PC that runs the Overseer.</summary>
    internal static void Changed(OverseerTotem totem, long sender, string prefab, int by)
    {
        if (!Overseer.targets.Value || !totem.Valid || !totem.NView.IsOwner() || Tiers.ItemFor(prefab) == null || !Access.Sender(sender, totem.transform.position)) return;
        var map = new Dictionary<string, int>(Map(totem));
        map[prefab] = Mathf.Clamp((map.TryGetValue(prefab, out int n) ? n : 0) + by, 0, Most);
        totem.NView.GetZDO().Set(Key, Sorting.WriteCounts(map));
    }

    /// <summary>A machine was loaded: count what they hold again when next asked.</summary>
    public static void Loaded()
    {
        making.Clear();
        Loads++;
    }

    /// <summary>Goes up whenever the minions load a machine.</summary>
    internal static int Loads { get; private set; }

    /// <summary>How many more of this the machines should make: no limit without a target.</summary>
    public static int Room(OverseerTotem totem, ItemDrop? made)
    {
        if (made == null) return int.MaxValue;
        string prefab = Names.Of(made);
        int target = Of(totem, prefab);
        if (target <= 0) return int.MaxValue;
        string name = made.Shared();
        return Mathf.Max(0, target - Report.RemoteWork.InChests(totem, name) - Making(totem, prefab, name));
    }

    /// <summary>What is on its way: queued in the base's machines, or lying in the base waiting to be carried in.</summary>
    internal static int Making(OverseerTotem totem, string prefab, string name)
    {
        if (Time.time > makingUntil)
        {
            makingUntil = Time.time + MakingFor;
            making.Clear();
        }

        if (making.TryGetValue((totem, prefab), out int n)) return n;
        foreach (Smelter s in Registry.Smelters)
        {
            if (s == null || !s.m_nview.Live() || !totem.Keeps(s.transform.position)) continue;
            foreach (Smelter.ItemConversion c in s.m_conversion)
            {
                if (c.m_to == null || Names.Of(c.m_to) != prefab) continue;
                if (c.m_from == null)
                {
                    if (Kiln.NoOre(s)) n += Kiln.Making(s);
                    continue;
                }

                ZDO zdo = s.m_nview.GetZDO();
                string from = Names.Of(c.m_from);
                int queued = s.GetQueueSize();
                if (s.m_conversion.Count == 1)
                {
                    n += queued;
                }
                else
                {
                    for (int i = 0; i < queued; i++) if (zdo.GetString("item" + i) == from) n++;
                }

                if (zdo.GetString(ZDOVars.s_spawnOre) == from) n += zdo.GetInt(ZDOVars.s_spawnAmount);
            }
        }

        foreach (Fermenter f in Registry.Fermenters)
        {
            if (f == null || !f.m_nview.Live() || !totem.Keeps(f.transform.position)) continue;
            // Between the tap and the mead dropping out it is empty already.
            int content = f.GetContent();
            if (content == 0 && f.IsInvoking(nameof(Fermenter.DelayedTap))) content = f.m_delayedTapItem;
            if (content != 0 && f.GetItemConversion(content) is { } c && c.m_to != null && Names.Of(c.m_to) == prefab) n += c.m_producedItems;
        }

        foreach (CookingStation s in Registry.CookingStations)
        {
            if (s == null || !s.m_nview.Live() || s.m_slots == null || !totem.Keeps(s.transform.position)) continue;
            for (int i = 0; i < s.m_slots.Length; i++)
            {
                s.GetSlot(i, out string item, out float _, out CookingStation.Status _, out bool _);
                if (item.Length == 0) continue;
                if (item == prefab) n++;
                else if (s.GetItemConversion(item) is { } c && c.m_to != null && Names.Of(c.m_to) == prefab) n++;
            }
        }

        foreach (ItemDrop d in ItemDrop.s_instances)
        {
            if (d != null && d.m_itemData != null && d.Shared() == name && totem.Keeps(d.transform.position)) n += d.m_itemData.m_stack;
        }

        making[(totem, prefab)] = n;
        return n;
    }

    internal enum Kind
    {
        Smelting,
        Brewing,
        Cooking
    }

    /// <summary>Everything the base's own machines can make, for the report.</summary>
    public static Dictionary<Kind, List<ItemDrop>> Makeable(System.Predicate<Component> ours)
    {
        var result = new Dictionary<Kind, List<ItemDrop>>();
        var seen = new HashSet<ItemDrop>();
        var types = new HashSet<int>();
        void Add(Kind kind, ItemDrop? made)
        {
            if (made is null || !seen.Add(made)) return;
            if (!result.TryGetValue(kind, out List<ItemDrop>? list)) result[kind] = list = new List<ItemDrop>();
            list.Add(made);
        }

        // One machine of each prefab is enough: they all make the same. Not by name, which copies made by other mods often share.
        foreach (Smelter s in Registry.Smelters)
        {
            if (s == null || !s.m_nview.Live() || types.Contains(s.m_nview.GetZDO().GetPrefab()) || !ours(s)) continue;
            types.Add(s.m_nview.GetZDO().GetPrefab());
            foreach (Smelter.ItemConversion c in s.m_conversion) Add(Kind.Smelting, c.m_to);
        }

        foreach (Fermenter f in Registry.Fermenters)
        {
            if (f == null || !f.m_nview.Live() || types.Contains(f.m_nview.GetZDO().GetPrefab()) || !ours(f)) continue;
            types.Add(f.m_nview.GetZDO().GetPrefab());
            foreach (Fermenter.ItemConversion c in f.m_conversion) Add(Kind.Brewing, c.m_to);
        }

        foreach (CookingStation s in Registry.CookingStations)
        {
            if (s == null || !s.m_nview.Live() || types.Contains(s.m_nview.GetZDO().GetPrefab()) || !ours(s)) continue;
            types.Add(s.m_nview.GetZDO().GetPrefab());
            foreach (CookingStation.ItemConversion c in s.m_conversion) Add(Kind.Cooking, c.m_to);
        }

        return result;
    }
}
