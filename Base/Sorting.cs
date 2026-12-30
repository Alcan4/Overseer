using System.Collections.Generic;
using HarmonyLib;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Chest sorting for the Tidying job. Every item has a kind: your own groups from the YAML first, else metals (ores and
/// bars, the things portals refuse), materials, food, potions, fish, trophies, ammo and gear. A chest "is" for the kinds it
/// mostly holds, so things find their way to the chest their kind already lives in, and a new kind gets an empty chest.
/// A drop-off chest (marked with a hotkey) is only ever emptied, never filled.
/// </summary>
internal static partial class Sorting
{
    /// <summary>What a chest is for. Normal chests are sorted; the others are special.</summary>
    public enum Mode
    {
        Normal = 0,
        DropOff = 1, // only ever emptied
        Stocked = 2, // kept topped up to what it held when saved
        Shopping = 3, // gets what your shopping list is missing
        HandsOff = 4 // never touched
    }

    internal static readonly int ModeKey = "overseer_chestmode".GetStableHashCode();
    internal static readonly int WantsKey = "overseer_wants".GetStableHashCode();
    internal static readonly int CraftKey = "overseer_craft".GetStableHashCode();
    internal static readonly int CraftedKey = "overseer_crafted".GetStableHashCode();
    internal static readonly int ShopperKey = "overseer_shopper".GetStableHashCode();

    /// <summary>A "prefab:count;" list kept on a chest.</summary>
    public static Dictionary<string, int> ReadCounts(Container c, int key) =>
        ParseCounts(c != null && c.m_nview.Live() ? c.m_nview.GetZDO().GetString(key, "") : "");

    internal static Dictionary<string, int> ParseCounts(string text)
    {
        var map = new Dictionary<string, int>();
        if (text.Length == 0) return map;
        foreach (string part in text.Split(';'))
        {
            int colon = part.LastIndexOf(':');
            if (colon > 0 && int.TryParse(part.Substring(colon + 1), out int n) && n > 0) map[part.Substring(0, colon)] = n;
        }

        return map;
    }

    internal static string WriteCounts(Dictionary<string, int> map)
    {
        var sb = new System.Text.StringBuilder();
        foreach (KeyValuePair<string, int> kv in map) if (kv.Value > 0) sb.Append(kv.Key.Replace(";", "")).Append(':').Append(kv.Value).Append(';');
        return sb.ToString();
    }

    /// <summary>False when it has to change but the chest isn't ours yet (it has been asked for).</summary>
    public static bool WriteCounts(Container c, int key, Dictionary<string, int> map) => Write(c, key, WriteCounts(map));

    private static bool Write(Container c, int key, string text)
    {
        if (c.m_nview.GetZDO().GetString(key, "") == text) return true;
        if (!Handover.Ours(c)) return false;
        c.m_nview.GetZDO().Set(key, text);
        return true;
    }

    public static Mode ModeOf(Container c) =>
        c != null && c.m_nview.Live() ? (Mode)c.m_nview.GetZDO().GetInt(ModeKey) : Mode.Normal;

    /// <summary>A chest the Overseer and its minions never take from or put into, whatever the YAML says.</summary>
    public static bool IsLocked(Container c) => ModeOf(c) == Mode.HandsOff;

    /// <summary>Stocked and shopping chests: what they should hold, by item name token.</summary>
    public static Dictionary<string, int> Wants(Container c)
    {
        var wants = new Dictionary<string, int>();
        if (c == null || !c.m_nview.Live()) return wants;
        foreach (string part in c.m_nview.GetZDO().GetString(WantsKey, "").Split(';'))
        {
            int colon = part.LastIndexOf(':');
            if (colon > 0 && int.TryParse(part.Substring(colon + 1), out int n) && n > 0) wants[part.Substring(0, colon)] = n;
        }

        return wants;
    }

    /// <summary>False when it has to change but the chest isn't ours yet.</summary>
    public static bool SetWants(Container c, Dictionary<string, int> wants) => Write(c, WantsKey, WriteCounts(wants));

    /// <summary>What a chest holds, counted once per round.</summary>
    internal sealed class Chest
    {
        public readonly Container Container;
        public readonly bool DropOff;
        /// <summary>Stocked or shopping: never a target for sorting, never emptied by it.</summary>
        public readonly bool Kept;
        public readonly Dictionary<string, int> Items = new();
        public readonly Dictionary<string, ItemDrop.ItemData> Sample = new();
        public readonly Dictionary<string, int> Kinds = new();
        public int Total;

        /// <summary>Who can get at it: things only go to chests that are at least as safe.</summary>
        public readonly Access.Guard Guard;

        public Chest(Container c)
        {
            Container = c;
            Guard = Access.GuardAt(c.transform.position);
            Mode mode = ModeOf(c);
            DropOff = mode == Mode.DropOff;
            Kept = mode is Mode.Stocked or Mode.Shopping;
            foreach (ItemDrop.ItemData i in c.GetInventory().GetAllItems())
            {
                string n = i.m_shared.m_name;
                Items[n] = (Items.TryGetValue(n, out int k) ? k : 0) + i.m_stack;
                if (!Sample.ContainsKey(n)) Sample[n] = i;
                string kind = Kind(i);
                Kinds[kind] = (Kinds.TryGetValue(kind, out int g) ? g : 0) + i.m_stack;
                Total += i.m_stack;
            }
        }

        public float Share(string kind) => Total > 0 && Kinds.TryGetValue(kind, out int n) ? (float)n / Total : 0f;

        /// <summary>The whole stack, which is how things are moved.</summary>
        public bool FitsAll(ItemDrop.ItemData item) => ChestCounts.Fits(Container.GetInventory(), item, item.m_stack);
    }

    private static readonly Dictionary<string, string> kindCache = new();

    public static void ClearKinds() => kindCache.Clear();

    public static string Kind(ItemDrop.ItemData item)
    {
        string token = item.m_shared.m_name;
        if (kindCache.TryGetValue(token, out string cached)) return cached;
        string kind = KindOf(item);
        kindCache[token] = kind;
        return kind;
    }

    private static string KindOf(ItemDrop.ItemData item)
    {
        string prefab = item.m_dropPrefab != null ? item.m_dropPrefab.name : "";
        if (prefab.Length > 0 && Rules.GroupOf(prefab) is { } custom)
        {
            return custom;
        }

        return item.m_shared.m_itemType switch
        {
            ItemDrop.ItemData.ItemType.Material => item.m_shared.m_teleportable ? "material" : "metal",
            ItemDrop.ItemData.ItemType.Consumable => item.m_shared.m_food > 0f ? "food" : "potion",
            ItemDrop.ItemData.ItemType.Fish => "fish",
            ItemDrop.ItemData.ItemType.Trophy => "trophy",
            ItemDrop.ItemData.ItemType.Ammo or ItemDrop.ItemData.ItemType.AmmoNonEquipable => "ammo",
            ItemDrop.ItemData.ItemType.Misc or ItemDrop.ItemData.ItemType.None => "misc",
            _ => "gear"
        };
    }

    /// <summary>The chest this item belongs in: one holding it, else one its kind lives in, else an empty one, else any with room.</summary>
    internal static Chest? Home(List<Chest> chests, Chest? from, string name, ItemDrop.ItemData sample, Access.Guard guard)
    {
        Chest? best = null;
        int bestCount = 0;
        foreach (Chest c in chests)
        {
            if (c == from || c.DropOff || c.Kept || !c.Items.TryGetValue(name, out int n) || n <= bestCount || !c.Guard.Within(guard) ||
                !c.FitsAll(sample)) continue;
            best = c;
            bestCount = n;
        }

        if (best != null)
        {
            return best;
        }

        string kind = Kind(sample);
        float bestShare = 0.5f;
        foreach (Chest c in chests)
        {
            if (c == from || c.DropOff || c.Kept || !c.Guard.Within(guard)) continue;
            float share = c.Share(kind);
            if (share > bestShare && c.FitsAll(sample)) { best = c; bestShare = share; }
        }

        if (best != null)
        {
            return best;
        }

        foreach (Chest c in chests)
        {
            if (c != from && !c.DropOff && !c.Kept && c.Total == 0 && c.Guard.Within(guard)) return c;
        }

        return null;
    }

    /// <summary>
    /// Up to max moves: (from, to, item name). Drop-offs first, then split stacks, then strays. Yields (null, null, "") every so often
    /// so the caller can spread the planning over frames.
    /// </summary>
    public static IEnumerable<(Chest? from, Chest? to, string item)> Plan(List<Chest> chests, int max)
    {
        int planned = 0, steps = 0;

        // 1. Drop-off chests: everything goes home; whatever has no home waits there.
        foreach (Chest c in chests)
        {
            if (!c.DropOff) continue;
            foreach (KeyValuePair<string, ItemDrop.ItemData> kv in c.Sample)
            {
                if ((++steps & 15) == 0) yield return (null, null, "");
                Chest? to = Home(chests, c, kv.Key, kv.Value, c.Guard);
                if (to == null) continue;
                yield return (c, to, kv.Key);
                if (++planned >= max) yield break;
            }
        }

        // 2. Split stacks: the smaller lot joins the bigger one.
        var seen = new HashSet<string>();
        foreach (Chest c in chests)
        {
            if (c.DropOff || c.Kept) continue;
            foreach (KeyValuePair<string, int> kv in c.Items)
            {
                if ((++steps & 15) == 0) yield return (null, null, "");
                if (!seen.Add(kv.Key) || !c.Sample.TryGetValue(kv.Key, out ItemDrop.ItemData sample) || sample.m_shared.m_maxStackSize <= 1) continue;
                Chest? big = null, small = null;
                foreach (Chest o in chests)
                {
                    if (o.DropOff || o.Kept || !o.Items.TryGetValue(kv.Key, out int n)) continue;
                    if (big == null || n > big.Items[kv.Key]) big = o;
                }

                if (big == null) continue;
                foreach (Chest o in chests)
                {
                    // Only what can really go there, or the same move would be planned again every round.
                    if (o == big || o.DropOff || o.Kept || !o.Items.TryGetValue(kv.Key, out int n) || !big.Guard.Within(o.Guard) ||
                        !big.FitsAll(o.Sample[kv.Key])) continue;
                    if (small == null || n < small.Items[kv.Key]) small = o;
                }

                if (small == null) continue;
                yield return (small, big, kv.Key);
                if (++planned >= max) yield break;
            }
        }

        // 3. Strays: a lone kind in a chest that is mostly something else goes to where its kind lives.
        foreach (Chest c in chests)
        {
            if (c.DropOff || c.Kept || c.Total == 0) continue;
            foreach (KeyValuePair<string, ItemDrop.ItemData> kv in c.Sample)
            {
                if ((++steps & 15) == 0) yield return (null, null, "");
                string kind = Kind(kv.Value);
                if (c.Share(kind) >= 0.25f) continue;
                Chest? to = null;
                float best = 0.5f;
                foreach (Chest o in chests)
                {
                    if (o == c || o.DropOff || o.Kept || !o.Guard.Within(c.Guard)) continue;
                    float share = o.Share(kind);
                    if (share > best && o.FitsAll(kv.Value)) { to = o; best = share; }
                }

                if (to == null) continue;
                yield return (c, to, kv.Key);
                if (++planned >= max) yield break;
            }
        }
    }

    /// <summary>
    /// Carries up to this many of an item from one chest to the other. Returns how many went: none while either chest is
    /// open or run by another PC, which is then asked for it.
    /// </summary>
    public static int MoveCount(Container source, Container target, string item, int count)
    {
        if (!Handover.Ours(source) | !Handover.Ours(target)) return 0; // asks for both
        int moved = 0;
        foreach (ItemDrop.ItemData i in new List<ItemDrop.ItemData>(source.GetInventory().GetAllItems()))
        {
            if (moved >= count) break;
            if (i.m_shared.m_name != item) continue;
            int n = Mathf.Min(count - moved, i.m_stack);
            while (n > 0 && !ChestCounts.Fits(target.GetInventory(), i, n)) n /= 2; // nearly full: what goes in
            if (n <= 0) break;
            int went = Handover.Move(source, target, i, n);
            moved += went;
            if (went < n) break;
        }

        return moved;
    }

    /// <summary>Carries every stack of this item that fits from one chest to the other. Returns how many went.</summary>
    public static int Move(Container source, Container target, string item)
    {
        if (!Handover.Ours(source) | !Handover.Ours(target)) return 0;
        int moved = 0;
        foreach (ItemDrop.ItemData i in new List<ItemDrop.ItemData>(source.GetInventory().GetAllItems()))
        {
            if (i.m_shared.m_name != item || !ChestCounts.Fits(target.GetInventory(), i, i.m_stack)) continue;
            moved += Handover.Move(source, target, i, i.m_stack);
        }

        return moved;
    }

    private static Container? Hovered(Player player)
    {
        GameObject? hover = player.GetHoverObject();
        Container? c = hover != null ? hover.GetComponentInParent<Container>() : null;
        return c != null && (Registry.Containers.Contains(c) || Registry.Cargo.Contains(c)) && c.m_nview.Live() && Access.Check(c.transform.position) &&
               Access.MayOpen(c)
            ? c
            : null;
    }

    /// <summary>The chest mode key: normal, drop-off, stocked, shopping, hands off, and round again.</summary>
    public static void Toggle(Player player)
    {
        ShopDirty();
        if (Hovered(player) is { } c) Handover.When(c, () => Toggle(player, c), () => Taken(player));
    }

    /// <summary>Somebody else has the chest open, or their PC doesn't answer.</summary>
    private static void Taken(Player player) => player.Message(MessageHud.MessageType.Center, "$msg_inuse");

    private static void Toggle(Player player, Container c)
    {
        if (Registry.Cargo.Contains(c))
        {
            // A cart or ship: unload it at home, or leave it be.
            bool unload = !Cargo.Unloads(c);
            c.m_nview.GetZDO().Set(ModeKey, (int)(unload ? Mode.DropOff : Mode.Normal));
            Text.Center(player, Text.T(unload ? "cargo_on" : "cargo_off"));
            return;
        }

        Mode next = ModeOf(c);
        do next = next == Mode.HandsOff ? Mode.Normal : next + 1;
        while (!Offered(c, next));
        if (ModeOf(c) == Mode.Shopping)
        {
            // What it was to collect was the shopping list's, not something to keep in stock.
            c.m_nview.GetZDO().Set(WantsKey, "");
            c.m_nview.GetZDO().Set(CraftKey, "");
        }

        c.m_nview.GetZDO().Set(ModeKey, (int)next);
        if (next == Mode.Shopping) c.m_nview.GetZDO().Set(ShopperKey, player.GetPlayerID());
        ChestCounts.Changed(c);
        if (next == Mode.Stocked && Wants(c).Count == 0)
        {
            SaveStock(c); // what it holds now is what it keeps
        }

        Text.Center(player, Text.T("chest_mode_" + next.ToString().ToLowerInvariant()));
    }

    /// <summary>The save key on a stocked chest: what it holds right now becomes what the minions keep it stocked with.</summary>
    public static void Save(Player player)
    {
        if (Hovered(player) is not { } c || ModeOf(c) != Mode.Stocked)
        {
            return;
        }

        Handover.When(c, () =>
        {
            int n = SaveStock(c);
            Text.Center(player, n > 0 ? Text.T("stock_saved", n) : Text.T("stock_cleared"));
        }, () => Taken(player));
    }

    private static int SaveStock(Container c)
    {
        var wants = new Dictionary<string, int>();
        foreach (ItemDrop.ItemData i in c.GetInventory().GetAllItems())
        {
            wants[i.m_shared.m_name] = (wants.TryGetValue(i.m_shared.m_name, out int k) ? k : 0) + i.m_stack;
        }

        SetWants(c, wants);
        return wants.Count;
    }

    /// <summary>The base this chest is in has the job that this mode is for. Outside of any base, all of them can be set.</summary>
    private static bool Offered(Container c, Mode mode)
    {
        if (mode is Mode.Normal or Mode.HandsOff) return true;
        bool any = false;
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t == null || !t.Valid || !t.Keeps(c.transform.position)) continue;
            any = true;
            bool stock = Automation.Enabled(t, Automation.JobStock);
            if (mode switch
                {
                    Mode.DropOff => Automation.Enabled(t, Automation.JobTidy),
                    Mode.Shopping => Overseer.featShopping.Value && (stock || Automation.Enabled(t, Automation.JobCraft)),
                    _ => stock
                }) return true;
        }

        return !any;
    }

    /// <summary>Only chests in a base whose minions use them get the hint and the line with their mode.</summary>
    public static bool InWorkedBase(Container c)
    {
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t != null && t.Valid && t.Keeps(c.transform.position) && Overseer.JobsRun) return true;
        }

        return false;
    }
}

[HarmonyPatch(typeof(Container), nameof(Container.GetHoverText))]
internal static class DropOffHover
{
    // The hover text is asked for every frame while you look at a chest: build our line once and reuse it briefly.
    private static Container? lastChest;
    private static float lastUntil;
    private static string lastExtra = "";

    private static void Postfix(Container __instance, ref string __result)
    {
        if (Registry.Totems.Count == 0)
        {
            return;
        }

        if (__instance == lastChest && Time.time < lastUntil)
        {
            __result += lastExtra;
            return;
        }

        string before = __result;
        lastChest = __instance;
        lastUntil = Time.time + 0.25f;
        Build(__instance, ref __result);
        lastExtra = Lines.Wrap(__result.Substring(before.Length));
        __result = before + lastExtra;
    }

    private static void Build(Container __instance, ref string __result)
    {
        if (Registry.Cargo.Contains(__instance))
        {
            bool unloads = Cargo.Unloads(__instance);
            if (!unloads && !Cargo.InUnloadBase(__instance)) return;
            if (unloads) __result += "\n" + Text.Color(Text.T("cargo_hover"), Text.Gold);
            string change = Hotkeys.Label(Hotkeys.DropOff);
            if (change.Length > 0) __result += $"\n[<color=yellow><b>{change}</b></color>] " + Text.T(unloads ? "cargo_unset" : "cargo_set");
            return;
        }

        if (!Registry.Containers.Contains(__instance) || !Sorting.InWorkedBase(__instance))
        {
            return;
        }

        string key = Hotkeys.Label(Hotkeys.DropOff);
        Sorting.Mode mode = Sorting.ModeOf(__instance);
        string hint = key.Length > 0 ? $"  [<color=yellow><b>{key}</b></color>] " + Text.T("chest_mode_next") : "";
        if (mode == Sorting.Mode.Normal)
        {
            if (key.Length > 0) __result += $"\n[<color=yellow><b>{key}</b></color>] " + Text.T("chest_mode_set");
            return;
        }

        __result += "\n" + Text.Color(Text.T("chest_hover_" + mode.ToString().ToLowerInvariant()), mode == Sorting.Mode.HandsOff ? Text.Warn : Text.Gold) + hint;
        if (mode == Sorting.Mode.Stocked)
        {
            string save = Hotkeys.Label(Hotkeys.SaveStock);
            if (save.Length > 0) __result += $"\n[<color=yellow><b>{save}</b></color>] " + Text.T("stock_save");
        }
    }
}

/// <summary>Remembers chests opened by a player, so the learning doesn't mistake a person for another mod.</summary>
[HarmonyPatch(typeof(Container), nameof(Container.SetInUse))]
internal static class ChestOpenedByHand
{
    private static void Postfix(Container __instance, bool inUse)
    {
        if (inUse) Automation.OpenedByHand(__instance);
    }
}

[HarmonyPatch(typeof(Container), nameof(Container.Interact))]
internal static class ChestInteractedByHand
{
    private static void Postfix(Container __instance) => Automation.OpenedByHand(__instance);
}
