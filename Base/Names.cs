using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Short ways to ask what a thing is called and whether it is still there.</summary>
internal static class Names
{
    private static readonly Dictionary<Object, string> known = new();

    /// <summary>A prefab's name. The engine makes a new string each time it is asked for one, and the jobs ask a lot.</summary>
    public static string Of(Object prefab)
    {
        if (known.TryGetValue(prefab, out string? name)) return name;
        if (known.Count >= 2048) known.Clear();
        return known[prefab] = prefab.name;
    }

    /// <summary>What the game and the chests know an item by: "$item_wood".</summary>
    public static string Shared(this ItemDrop drop) => drop.m_itemData.m_shared.m_name;

    /// <summary>In the world and not on its way out of it.</summary>
    public static bool Live(this ZNetView? view) => view != null && view.IsValid();

    /// <summary>The prefab a thing lying about comes from.</summary>
    public static string Of(ItemDrop.ItemData item, Component lying) =>
        item.m_dropPrefab is { } prefab && prefab != null ? Of(prefab) : Utils.GetPrefabName(lying.gameObject);
}
