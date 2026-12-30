using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Restock me: the food, arrows and potions a character likes to carry, saved with it, and filled up from the base's
/// chests at the press of a key. It takes what the player could take by hand: only from chests they can open and the
/// Overseer may use, only from ones this PC runs (others are asked for first), and the item itself moves, out of the
/// chest first. One stack a frame, and nothing at all between restocks.
/// </summary>
internal static class Loadout
{
    private const string DataKey = "overseer_loadout";
    private const float Patience = 6f; // seconds for other players' PCs to hand their chests over
    private const float LookAgain = 0.25f;
    private const int Most = 9999;

    public static bool On(OverseerTotem totem) => Overseer.featRestock.Value && Tiers.Has(totem.Tier, Tiers.Storage);

    // ---------------------------------------------------------------- the list

    private static string parsedText = "";
    private static Dictionary<string, int> parsed = new();

    /// <summary>What this character wants to carry, by prefab name. Don't change it.</summary>
    public static Dictionary<string, int> Of(Player player)
    {
        string text = player.m_customData.TryGetValue(DataKey, out string saved) ? saved : "";
        if (text != parsedText)
        {
            parsedText = text;
            parsed = Sorting.ParseCounts(text);
        }

        return parsed;
    }

    private static void Write(Player player, Dictionary<string, int> list)
    {
        string text = Sorting.WriteCounts(list);
        if (text.Length == 0) player.m_customData.Remove(DataKey);
        else player.m_customData[DataKey] = text;
    }

    /// <summary>Food, potions, arrows, bombs: things that stack and get used up. No materials, trophies or gear.</summary>
    private static bool Fits(ItemDrop.ItemData item) =>
        item.m_dropPrefab != null && item.m_shared.m_maxStackSize > 1 && item.m_shared.m_itemType is not (ItemDrop.ItemData.ItemType.Material or
            ItemDrop.ItemData.ItemType.Trophy or ItemDrop.ItemData.ItemType.Fish or ItemDrop.ItemData.ItemType.Misc or ItemDrop.ItemData.ItemType.None);

    /// <summary>What the player carries now becomes what they want to carry.</summary>
    public static void Save(Player player)
    {
        if (!Overseer.featRestock.Value) return;
        var list = new Dictionary<string, int>();
        foreach (ItemDrop.ItemData item in player.GetInventory().GetAllItems())
        {
            if (Fits(item)) list[item.m_dropPrefab.name] = (list.TryGetValue(item.m_dropPrefab.name, out int n) ? n : 0) + item.m_stack;
        }

        if (list.Count == 0)
        {
            Text.Center(player, Text.T("load_nothing")); // the old one stays
            return;
        }

        Write(player, list);
        Text.Center(player, Text.T("load_saved", list.Count));
    }

    public static void Clear(Player player) => player.m_customData.Remove(DataKey);

    public static void Change(Player player, string prefab, int by)
    {
        var list = new Dictionary<string, int>(Of(player));
        if (!list.TryGetValue(prefab, out int n)) return;
        list[prefab] = Mathf.Clamp(n + by, 0, Most);
        Write(player, list);
    }

    // ---------------------------------------------------------------- filling up

    /// <summary>A chest it may take from: shared, for both the Overseer and the player, and not kept for something else.</summary>
    internal static bool MayUse(OverseerTotem totem, Container? c) =>
        c != null && c.m_nview.Live() && c.GetInventory() != null && Sorting.ModeOf(c) is not (Sorting.Mode.Shopping or Sorting.Mode.HandsOff) &&
        totem.Keeps(c.transform.position) && Access.Chest(totem, c) && Access.Mine(c);

    private sealed class Want
    {
        public string Name = ""; // its shared name
        public int Total; // how many to carry
        public int Left; // how many this restock may still take, however fast they are eaten meanwhile
        public int Got;
        public bool Full; // no room for more
        public bool Coming; // in a chest another PC was asked for
    }

    private static readonly List<Want> wants = new();
    private static OverseerTotem? at;
    private static Player? who;
    private static int next;
    private static float until, lookAt;

    public static void Restock(Player player)
    {
        if (!Overseer.featRestock.Value || at is not null || player.IsDead() || player.IsTeleporting()) return;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem == null || !totem.Contains(player.transform.position))
        {
            Text.Center(player, Text.T("load_away"));
            return;
        }

        if (!On(totem))
        {
            Text.Center(player, Text.T("load_locked", Text.Ext(Tiers.Storage)));
            return;
        }

        if (!Access.Check(totem.transform.position)) return;
        Dictionary<string, int> list = Of(player);
        if (list.Count == 0)
        {
            Text.Center(player, Text.T("load_none", Links.Hotkeys.Label(Links.Hotkeys.SaveLoadout)));
            return;
        }

        wants.Clear();
        foreach (KeyValuePair<string, int> kv in list)
        {
            if (Tiers.ItemFor(kv.Key) is not { } item) continue; // from a mod that is gone
            string name = item.Shared();
            int missing = kv.Value - player.GetInventory().CountItems(name);
            if (missing > 0) wants.Add(new Want { Name = name, Total = kv.Value, Left = missing });
        }

        if (wants.Count == 0)
        {
            Text.Center(player, Text.T("load_full"));
            return;
        }

        at = totem;
        who = player;
        next = 0;
        until = Time.time + Patience;
        lookAt = 0f;
    }

    /// <summary>Per frame: one null check unless a restock is under way, then one stack.</summary>
    public static void Tick(Player player)
    {
        if (at is null) return;
        if (at == null || !at.Valid || player != who || player.IsDead() || player.IsTeleporting() || !at.Contains(player.transform.position) || Time.time > until)
        {
            Finish(player);
            return;
        }

        if (!Access.Ready || Time.time < lookAt) return;
        if (next >= wants.Count)
        {
            // Been through all of them. What other PCs are handing over gets another look, the rest is as good as it gets.
            wants.RemoveAll(Settled);
            if (wants.Count == 0)
            {
                Finish(player);
                return;
            }

            next = 0;
            lookAt = Time.time + LookAgain;
            return;
        }

        Want want = wants[next];
        want.Coming = false;
        if (!TakeStack(player, at, want)) next++;
    }

    private static readonly List<Want> settled = new(); // for the message at the end

    private static bool Settled(Want w)
    {
        if (w.Coming) return false;
        settled.Add(w);
        return true;
    }

    /// <summary>Moves one stack, or a part of it, from a chest to the player. False when there is no more to do for this item now.</summary>
    private static bool TakeStack(Player player, OverseerTotem totem, Want want)
    {
        Inventory own = player.GetInventory();
        int missing = Mathf.Min(want.Left, want.Total - own.CountItems(want.Name));
        if (missing <= 0 || RemoteWork.InChests(totem, want.Name) <= 0) return false;
        Container? stocked = null, foreign = null;
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || c.GetInventory() == null || c.GetInventory().CountItems(want.Name) <= 0 || !MayUse(totem, c) || Handover.Unavailable(c)) continue;
            if (!c.m_nview.IsOwner()) foreign ??= c;
            else if (Sorting.ModeOf(c) == Sorting.Mode.Stocked) stocked ??= c;
            else if (Move(player, c, want, missing)) return true;
            if (want.Full) return false;
        }

        if (stocked != null && Move(player, stocked, want, missing)) return true;
        if (foreign == null || want.Full) return false;
        want.Coming = true;
        Handover.Ours(foreign); // asks for it
        return false;
    }

    private static bool Move(Player player, Container chest, Want want, int count)
    {
        if (!Handover.Ours(chest)) return false;
        Inventory from = chest.GetInventory(), own = player.GetInventory();
        ItemDrop.ItemData? stack = from.GetAllItems().Find(i => i.m_shared.m_name == want.Name && i.m_worldLevel >= Game.m_worldLevel);
        if (stack == null) return false;
        int n = Mathf.Min(count, stack.m_stack);
        while (n > 0 && !ChestCounts.Fits(own, stack, n)) n /= 2; // nearly full: what goes in
        if (n <= 0)
        {
            want.Full = true;
            return false;
        }

        int went = Shift(from, own, stack, n, out ItemDrop.ItemData? over);
        if (went < n) want.Full = true;
        if (over != null) ItemDrop.DropItem(over, over.m_stack, player.transform.position + Vector3.up, Quaternion.identity);
        Handover.SendSoon(chest.m_nview);
        want.Left -= went;
        want.Got += went;
        return went > 0;
    }

    /// <summary>
    /// Moves this many of a stack from one inventory to another and returns how many went. Out first, and only what really
    /// came out goes in. The item itself moves, so it keeps its quality and maker. What the other one doesn't take goes
    /// back; <paramref name="over"/> is what then fits nowhere, which can't happen unless another mod interferes.
    /// </summary>
    private static int Shift(Inventory from, Inventory to, ItemDrop.ItemData stack, int n, out ItemDrop.ItemData? over)
    {
        over = null;
        ItemDrop.ItemData part = stack.Clone();
        part.m_stack = n;
        part.m_equipped = false;
        if (!from.RemoveItem(stack, n)) return 0;
        if (to.AddItem(part)) return n;
        int went = n - part.m_stack;
        if (!from.AddItem(part)) over = part;
        return went;
    }

    private static void Finish(Player player)
    {
        settled.AddRange(wants);
        wants.Clear();
        at = null;
        bool same = player == who;
        who = null;
        var got = new List<string>();
        var lacking = new List<string>();
        bool full = false;
        foreach (Want w in settled)
        {
            string name = Text.Localize(w.Name);
            if (w.Got > 0) got.Add($"{w.Got} {name}");
            int still = same ? Mathf.Min(w.Left, w.Total - player.GetInventory().CountItems(w.Name)) : 0;
            if (still <= 0) continue;
            if (w.Full) full = true;
            else lacking.Add($"{still} {name}");
        }

        settled.Clear();
        if (!same || player.IsDead()) return;
        string text = got.Count > 0 ? Text.T("load_done", Lines.Few(got, 5)) : "";
        if (full) text += (text.Length > 0 ? "\n" : "") + Text.T("load_noroom");
        if (lacking.Count > 0) text += (text.Length > 0 ? "\n" : "") + Text.T("load_short", Lines.Few(lacking, 5));
        if (text.Length > 0) player.Message(got.Count > 0 ? MessageHud.MessageType.TopLeft : MessageHud.MessageType.Center, Lines.Wrap(text));
        ReportPage.Refresh();
    }
}
