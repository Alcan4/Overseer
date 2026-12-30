using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// What the Overseer asks for: something the base can produce, for a good amount of favour. When it asks is up to
/// <see cref="Wishes"/>. The PC that runs the Overseer picks it and writes it on the Overseer, so everybody sees the same one.
/// </summary>
internal static class Requests
{
    private static readonly int ItemKey = "overseer_req_item".GetStableHashCode();
    private static readonly int AmountKey = "overseer_req_amount".GetStableHashCode();
    private static readonly int LevelKey = "overseer_req_level".GetStableHashCode(); // the base's when it was picked
    internal static bool On => Overseer.featRequests.Value && Overseer.UsesFavour;

    /// <summary>What this Overseer asks for now, or null when it has what it wanted.</summary>
    internal static (ItemDrop item, int amount, float pays)? Of(OverseerTotem totem)
    {
        if (!On || Wishes.Of(totem) != Wishes.Request) return null;
        ZDO zdo = totem.NView.GetZDO();
        string prefab = zdo.GetString(ItemKey, "");
        if (prefab.Length == 0 || Tiers.ItemFor(prefab) is not { } item) return null;
        // What it pays goes with what it could ask for: no easy request from a small base for a big one's favour.
        int level = Mathf.Min(totem.EffectiveTier, zdo.GetInt(LevelKey, Tiers.Max));
        return (item, Mathf.Max(1, zdo.GetInt(AmountKey)), Rules.At(Rules.Requests.Pays, level));
    }

    /// <summary>This item is what the Overseer asks for now.</summary>
    internal static bool Asks(OverseerTotem totem, ItemDrop.ItemData item) =>
        Of(totem) is { } r && item.m_dropPrefab != null && item.m_dropPrefab.name == r.item.gameObject.name;

    internal static int Carried(Player player, ItemDrop item) => player.GetInventory().CountItems(item.Shared());

    /// <summary>Hands over everything it asked for, or nothing. The items only leave the player once this PC runs the Overseer.</summary>
    internal static void Give(Player player, OverseerTotem totem)
    {
        if (Of(totem) is not { } shown) return;
        Handover.When(totem, () => Deliver(player, totem, shown.item), () => player.Message(MessageHud.MessageType.Center, "$msg_inuse"));
    }

    private static void Deliver(Player player, OverseerTotem totem, ItemDrop shown)
    {
        // Looked at again now that it is ours: somebody else may have been first, and nothing may be taken then.
        if (player == null || player.IsDead()) return;
        if (Of(totem) is not { } r || r.item != shown)
        {
            Text.Center(player, Text.T("req_gone"));
            return;
        }

        string name = r.item.Shared();
        int had = Carried(player, r.item);
        if (had < r.amount)
        {
            Text.Center(player, Text.T("req_short", r.amount, Text.Item(r.item), had));
            return;
        }

        player.GetInventory().RemoveItem(name, r.amount);
        if (had - Carried(player, r.item) < r.amount) return; // another mod kept some of it back: no favour for that
        Wishes.Over(totem);
        totem.Earn(r.pays);
        totem.RefreshHover();
        Greylings.React(totem, Gesture.Cheer, player.transform.position);
        Text.Center(player, Text.T("req_done", r.amount, Text.Item(r.item), r.pays.ToString("0.#"), totem.Favour.ToString("0.#")));
    }

    /// <summary>What it asks for next time, or now when a request is open. "" when there is nothing.</summary>
    internal static string Item(ZDO zdo) => zdo.GetString(ItemKey, "");

    internal static string Item(OverseerTotem totem) => totem.Valid ? Item(totem.NView.GetZDO()) : "";

    internal static int Amount(ZDO zdo) => Mathf.Max(1, zdo.GetInt(AmountKey));

    /// <summary>Picks what to ask for and writes it on the Overseer. False when there is nothing the player knows.</summary>
    internal static bool Choose(OverseerTotem totem)
    {
        ZDO zdo = totem.NView.GetZDO();
        if (Pick(totem.EffectiveTier, zdo.GetString(ItemKey, "")) is not { } pick) return false;
        zdo.Set(ItemKey, pick.prefab);
        zdo.Set(AmountKey, pick.amount);
        zdo.Set(LevelKey, totem.EffectiveTier);
        return true;
    }

    /// <summary>Something the player knows, twice as likely from the base's two newest biomes, and not the same again.</summary>
    private static (string prefab, int amount)? Pick(int tier, string old)
    {
        Player player = Player.m_localPlayer;
        if (player == null || Rules.Requests.Items == null) return null;
        (string, int)? pick = null;
        int weight = 0;
        foreach (KeyValuePair<string, Rules.Wish> kv in Rules.Requests.Items)
        {
            if (kv.Value == null || kv.Value.Amount < 1 || kv.Value.Level > tier || kv.Key == old || Tiers.ItemFor(kv.Key) is not { } item ||
                !player.m_knownMaterial.Contains(item.Shared())) continue;
            int w = kv.Value.Level >= tier - 1 ? 2 : 1;
            weight += w;
            if (Random.Range(0, weight) < w) pick = (kv.Key, kv.Value.Amount);
        }

        return pick;
    }
}
