using Overseer.Links;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What a skilled minion gets out of its work: the same as a player of that level, from the game and from mods that go by the crafter's skill.</summary>
internal static class Skilled
{
    /// <summary>How likely something is that is certain at level 100, for whoever does the job under way.</summary>
    private static bool Lucky(float atBest) => Trades.Working > 0 && Random.value < Trades.Working * 0.01f * atBest;

    /// <summary>More of what was cooked or crafted, one try for each lot, as far as the stack holds it.</summary>
    public static int Extra(ItemDrop.ItemData item, int lots)
    {
        if (Trades.Working <= 0 || InventoryGui.instance is not { } gui) return 0;
        int extra = 0;
        for (int i = 0; i < lots; i++) if (Lucky(gui.m_craftBonusChance)) extra += gui.m_craftBonusAmount;
        return Mathf.Clamp(item.m_shared.m_maxStackSize - item.m_stack, 0, extra);
    }

    /// <summary>More of a crop.</summary>
    public static int Extra(Pickable crop) =>
        crop.m_pickRaiseSkill != global::Skills.SkillType.None && Lucky(crop.m_maxLevelBonusChance) ? crop.m_bonusYieldAmount : 0;

    /// <summary>The item as this minion makes it. Use what comes back: it may be another object.</summary>
    public static ItemDrop.ItemData Finished(ItemDrop.ItemData item) => Trades.Working < 0 ? item : CraftingMods.MadeBy(item, Trades.Working);
}
