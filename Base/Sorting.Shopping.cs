using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// While you are in a base: your shopping list's missing materials go to its shopping chests. Only after something that matters
/// changed (your inventory, the list, a chest mode, chests loading, entering a base), plus a slow safety pass for changes made on
/// another player's machine.
/// </summary>
internal static partial class Sorting
{
    private static float nextShop, shopWait = -1f;
    private static float lastShop = -10f;
    private static bool shopDirty = true;
    private static int shopChests = -1, shopConfig = -1;
    private static readonly List<Container> shopping = new();

    internal static void ShopDirty() => shopDirty = true;

    private static Inventory? watched;

    private static bool shopCleared; // the list is switched off, and the chests here don't ask for it any more

    public static void ShopTick(Player player)
    {
        if (Overseer.featShopping.Value) shopCleared = false;
        else if (shopCleared && Registry.ChestVersion == shopChests && Overseer.ConfigVersion == shopConfig) return;
        // Your own inventory: the shopping chests may want something else once it changes. A new body has a new one.
        if (!ReferenceEquals(watched, player.m_inventory))
        {
            if (watched != null) watched.m_onChanged -= ShopDirty;
            watched = player.m_inventory;
            watched.m_onChanged += ShopDirty;
            shopDirty = true;
        }

        if (Registry.ChestVersion != shopChests || Overseer.ConfigVersion != shopConfig)
        {
            shopChests = Registry.ChestVersion;
            shopConfig = Overseer.ConfigVersion;
            shopDirty = true;
        }

        // Changes come in bursts (picking things up, shooting arrows): handle them at most once a second.
        if ((!shopDirty && Time.time < nextShop) || Time.time < lastShop + 1f || !Diagnostics.QuietFrame.Ready(ref shopWait)) return;
        shopDirty = false;
        lastShop = Time.time;
        nextShop = Time.time + 30f;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem == null || !totem.Contains(player.transform.position)) return;
        bool crafts = Automation.Enabled(totem, Automation.JobCraft);
        if (!crafts && !Automation.Enabled(totem, Automation.JobStock)) return;
        ShoppingChests(totem, player.GetPlayerID());
        shopCleared = !Overseer.featShopping.Value;
        if (shopping.Count == 0) return;

        Dictionary<string, int> needs = ShoppingList.Needs(totem);
        var items = new List<string>(needs.Keys);
        foreach (string item in items) needs[item] -= player.GetInventory().CountItems(item);
        bool all = true; // everything could be written
        for (int at = shopping.Count - 1; at >= 0; at--)
        {
            Container c = shopping[at];
            if (at > 0)
            {
                // A further chest keeps what it has of the list; the first one gets the rest.
                var keeps = new Dictionary<string, int>();
                foreach (string item in items)
                {
                    keeps[item] = Mathf.Clamp(c.GetInventory().CountItems(item), 0, Mathf.Max(0, needs[item]));
                    needs[item] -= keeps[item];
                }

                all &= SetWants(c, keeps);
            }
            else
            {
                all &= SetWants(c, needs);
            }

            all &= TakeOff(player, c) && WriteCounts(c, CraftKey, at == 0 && crafts ? ShoppingList.CraftRequests() : new Dictionary<string, int>());
        }

        shopCleared &= all;
        if (!all) nextShop = Time.time + 2f; // a chest is open or on its way to us: again shortly
    }

    /// <summary>
    /// Your own shopping chests: whoever set one to shopping gets their list there. (Chests set before that was kept take anyone's.) With
    /// more than one, the list goes to the first with room and is never brought twice.
    /// </summary>
    private static void ShoppingChests(OverseerTotem totem, long me)
    {
        shopping.Clear();
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || ModeOf(c) != Mode.Shopping || !totem.Keeps(c.transform.position) || c.GetInventory() == null || !Access.Mine(c)) continue;
            long shopper = c.m_nview.GetZDO().GetLong(ShopperKey, 0L);
            if (shopper == 0L || shopper == me) shopping.Add(c);
        }

        int main = shopping.FindIndex(c => c.GetInventory().GetEmptySlots() > 0);
        if (main > 0) (shopping[0], shopping[main]) = (shopping[main], shopping[0]);
    }

    /// <summary>What the minions crafted for this chest comes off the list. False when that has to wait: list and chest go together.</summary>
    private static bool TakeOff(Player player, Container c)
    {
        Dictionary<string, int> made = ReadCounts(c, CraftedKey);
        if (made.Count == 0) return true;
        if (!Handover.Ours(c)) return false;
        foreach (KeyValuePair<string, int> kv in made) ShoppingList.Crafted(player, kv.Key, kv.Value);
        WriteCounts(c, CraftedKey, new Dictionary<string, int>());
        return true;
    }
}
