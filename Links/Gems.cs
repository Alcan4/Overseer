using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Overseer.Links;

/// <summary>
/// Jewelcrafting's gems: a cut can fail, and then there is a shard instead of a gem. The mod rolls for that in the crafting window, which
/// minions don't use, so the same is done here for them. Nothing in the mod is changed. Its gem furnace rolls by itself.
/// </summary>
internal static class Gems
{
    internal const string Guid = "org.bepinex.plugins.jewelcrafting";

    private static Dictionary<string, ConfigEntry<float>>? chances; // of a cut, by the gem's shared name, in percent
    private static Dictionary<string, GameObject>? shards; // by the gem's prefab name
    private static ConfigEntry<int>? skillBonus; // percent more at the best skill
    private static ConfigEntryBase? additive;

    internal static void Connect()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || plugin.Instance == null) return;
        try
        {
            Type mod = plugin.Instance.GetType();
            Type stones = mod.Assembly.GetType("Jewelcrafting.GemStones") ?? throw new MissingMemberException("GemStones");
            shards = Read<Dictionary<string, GameObject>>(stones, "gemToShard");
            skillBonus = Read<ConfigEntry<int>>(mod, "upgradeChanceIncrease");
            additive = Read<ConfigEntryBase>(mod, "additiveSkillBonus");
            chances = Read<Dictionary<string, ConfigEntry<float>>>(mod, "gemUpgradeChances"); // last: with this it counts as found
            Overseer.logger.LogInfo($"Jewelcrafting {plugin.Metadata.Version} found: minions can cut gems.");
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Minions leave Jewelcrafting's gems alone, probably because it changed: {(e.InnerException ?? e).Message}");
            broken = true;
        }
    }

    private static bool broken;

    private static T Read<T>(Type type, string field) where T : class =>
        AccessTools.Field(type, field)?.GetValue(null) as T ?? throw new MissingFieldException(type.Name, field);

    /// <summary>Jewelcrafting is there and minions can cut its gems.</summary>
    public static bool Here => chances != null;

    /// <summary>A gem that is cut from another, by its shared name.</summary>
    public static bool Is(ItemDrop? item) => chances != null && item != null && chances.ContainsKey(item.m_itemData.m_shared.m_name);

    /// <summary>The furnace that cuts gems.</summary>
    public static bool CutIn(Smelter s)
    {
        if (chances == null) return false;
        foreach (Smelter.ItemConversion c in s.m_conversion) if (Is(c.m_to)) return true;
        return false;
    }

    /// <summary>The mod is there, but its chances aren't known: a minion's cuts would never fail, so it doesn't cut at all. Or that is switched off.</summary>
    public static bool Leave(Recipe recipe) =>
        (!Overseer.useGems.Value && Is(recipe.m_item)) || broken && recipe.m_craftingStation != null && global::Utils.GetPrefabName(recipe.m_craftingStation.gameObject) == Table;

    private const string Table = "op_transmution_table";

    /// <summary>What is left of a gem when the cut fails.</summary>
    public static ItemDrop? Shard(ItemDrop? gem) =>
        gem != null && shards != null && shards.TryGetValue(gem.name, out GameObject shard) && shard != null ? shard.GetComponent<ItemDrop>() : null;

    /// <summary>
    /// How many of these cuts fail, by the mod's own rule: a recipe that takes as many gems as it gives has a chance for each, any other
    /// is safe. <paramref name="skill"/> goes from 0 to 1 and counts as a player's Jewelcrafting skill does.
    /// </summary>
    public static int Failed(Recipe recipe, int made, float skill = 0f)
    {
        if (!Is(recipe.m_item) || recipe.m_resources.Length == 0 || recipe.m_resources[0].m_amount != recipe.m_amount) return 0;
        float chance = chances![recipe.m_item.m_itemData.m_shared.m_name].Value / 100f, more = skill * skillBonus!.Value / 100f;
        chance = Convert.ToInt32(additive!.BoxedValue) == 0 ? chance * (1f + more) : chance + more;
        int failed = 0;
        for (int i = 0; i < made; i++) if (Random.value > chance) failed++;
        return failed;
    }
}
