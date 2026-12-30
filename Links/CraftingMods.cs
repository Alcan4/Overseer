using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Overseer.Links;

/// <summary>
/// Mods in which the crafter's skill stays with what they made: Cooking and Blacksmithing by Smoothbrain, and Cartur's Cooking.
/// They note it on the item as the player crafts, which a minion never does, so it is noted here in the same way. Mods that go
/// by the skill of whoever eats or uses something need nothing.
/// </summary>
internal static class CraftingMods
{
    private const string CookingGuid = "org.bepinex.plugins.cooking", SmithingGuid = "org.bepinex.plugins.blacksmithing",
        FarmingGuid = "org.bepinex.plugins.farming", CarturGuid = "com.jekkle.valheim.carturcooking";
    private const string CookingData = "Cooking.Cooking+CookingSkill", SmithingData = "ItemDataManager.StringItemData";
    private const string CookingKey = CookingGuid + "#" + CookingData, SmithingKey = SmithingGuid + "#" + SmithingData + "#Blacksmithing";
    private const string CarturKey = "cartur_cook", CarturPerfect = "cartur_perfect";
    private static readonly int FarmingKey = "Farming Skill Level".GetStableHashCode();

    private static bool searched, smithing, farming;
    private static ConfigFile? cooking, cartur;

    private static void Search()
    {
        if (searched) return;
        searched = true;
        cooking = Has(CookingGuid, CookingData);
        smithing = Has(SmithingGuid, SmithingData) != null;
        farming = Has(FarmingGuid, null) != null;
        cartur = Has(CarturGuid, null);
    }

    /// <summary>The settings of a mod, if it is there and still keeps its notes under this name.</summary>
    private static ConfigFile? Has(string guid, string? data)
    {
        if (!Chainloader.PluginInfos.TryGetValue(guid, out var plugin) || plugin.Instance == null) return null;
        bool known = data == null || plugin.Instance.GetType().Assembly.GetType(data) != null;
        if (known) Overseer.logger.LogInfo($"{plugin.Metadata.Name} {plugin.Metadata.Version} found: the minions' levels count for it.");
        else Overseer.logger.LogWarning($"The minions' levels don't count for {plugin.Metadata.Name} {plugin.Metadata.Version}, because it changed.");
        return known ? plugin.Instance.Config : null;
    }

    private static int Setting(ConfigFile file, string group, string name, int otherwise) =>
        file.TryGetEntry(new ConfigDefinition(group, name), out ConfigEntry<int> entry) ? entry.Value : otherwise;

    /// <summary>Notes on the item who made it. Returns the item to use from now on.</summary>
    public static ItemDrop.ItemData MadeBy(ItemDrop.ItemData item, int level)
    {
        Search();
        bool noted = false;
        ItemDrop.ItemData.SharedData food = item.m_shared.m_appendToolTip != null ? item.m_shared.m_appendToolTip.m_itemData.m_shared : item.m_shared; // a feast's
        if (cooking != null && food.m_food > 0f && food.m_foodStamina > 0f)
        {
            int step = Mathf.Max(1, Setting(cooking, "2 - Cooking", "Cooking Skill Interval", 5));
            int skill = Mathf.RoundToInt(level / (float)step) * step, perfect = Setting(cooking, "3 - Happy", "Happy Required Level", 50);
            bool happy = perfect > 0 && Random.Range(0, 100) <= skill - perfect;
            item.m_customData[CookingKey] = (happy ? "1" : "0") + skill.ToString(CultureInfo.InvariantCulture);
            // It works the bonus into these values, which all food of the kind shares until somebody makes a copy.
            item.m_shared = (ItemDrop.ItemData.SharedData)copy.Invoke(item.m_shared, null);
            noted = true;
        }

        if (smithing && Forged(item.m_shared))
        {
            item.m_customData[SmithingKey] = level.ToString(CultureInfo.InvariantCulture);
            noted = true;
        }

        if (cartur != null && item.m_shared.m_food > 0f && item.m_shared.m_foodStamina > 0f)
        {
            int step = Mathf.Max(1, Setting(cartur, "1 - Server", "LevelStep", 5)), perfect = Setting(cartur, "1 - Server", "PerfectLevel", 50);
            int skill = Mathf.Clamp(Mathf.RoundToInt(level / (float)step) * step, 0, 100);
            if (skill > 0) item.m_customData[CarturKey] = skill.ToString(CultureInfo.InvariantCulture);
            if (perfect > 0 && Random.Range(0, 100) < skill - perfect) item.m_customData[CarturPerfect] = "1";
        }

        return noted ? item.Clone() : item; // these two read their notes when an item is copied or loaded
    }

    private static readonly System.Reflection.MethodInfo copy = HarmonyLib.AccessTools.Method(typeof(object), "MemberwiseClone");

    /// <summary>What Blacksmithing counts as a smith's work.</summary>
    private static bool Forged(ItemDrop.ItemData.SharedData item) => item.m_itemType switch
    {
        ItemDrop.ItemData.ItemType.Bow or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Hands or ItemDrop.ItemData.ItemType.Helmet or
            ItemDrop.ItemData.ItemType.Legs or ItemDrop.ItemData.ItemType.Shield or ItemDrop.ItemData.ItemType.Shoulder or
            ItemDrop.ItemData.ItemType.TwoHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft => true,
        ItemDrop.ItemData.ItemType.OneHandedWeapon => !item.m_attack.m_consumeItem,
        _ => false
    };

    /// <summary>Farming goes by who planted a crop.</summary>
    public static void SownBy(GameObject plant, int level)
    {
        Search();
        if (farming && level > 0 && plant.GetComponent<ZNetView>() is { } nview && nview.IsValid()) nview.GetZDO().Set(FarmingKey, level * 0.01f);
    }

    /// <summary>Two stacks that a cooking mod lets become one. It keeps food from cooks of different levels apart.</summary>
    public static bool Stack(ItemDrop.ItemData a, ItemDrop.ItemData b)
    {
        Search();
        return (cooking == null || Same(a, b, CookingKey)) && (cartur == null || (Same(a, b, CarturKey) && Same(a, b, CarturPerfect)));
    }

    private static bool Same(ItemDrop.ItemData a, ItemDrop.ItemData b, string key) =>
        a.m_customData.TryGetValue(key, out string x) == b.m_customData.TryGetValue(key, out string y) && x == y;
}
