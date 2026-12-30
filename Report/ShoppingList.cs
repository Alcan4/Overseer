using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Overseer.Base;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// What you plan to craft or build, and what you still have to collect for it. Pick a recipe at a crafting station
/// (at the quality shown in the upgrade tab) or a piece on the hammer and press the shopping list key.
/// The list is saved with your character.
/// </summary>
internal static class ShoppingList
{
    private const string DataKey = "overseer_shopping";

    internal sealed class Entry
    {
        public bool IsPiece;
        public string Prefab = "";
        public string Recipe = ""; // its name, when it isn't the usual one for this item
        public int Quality = 1;
        public int Count;

        /// <summary>What <see cref="Recipes.For"/> finds the recipe by.</summary>
        public string Key => Recipe.Length == 0 ? Prefab : Prefab + "@" + Recipe;

        public static Entry Of(string key, int quality)
        {
            int at = key.IndexOf('@');
            return at < 0
                ? new Entry { Prefab = key, Quality = quality }
                : new Entry { Prefab = key.Substring(0, at), Recipe = key.Substring(at + 1), Quality = quality };
        }
    }

    private static readonly List<Entry> entries = new();
    private static Player? loadedFor;
    private static float clearConfirmUntil;

    internal static List<Entry> Entries
    {
        get
        {
            if (!Overseer.featShopping.Value) return new List<Entry>();
            Load(Player.m_localPlayer);
            return entries;
        }
    }

    /// <summary>Total materials the list needs, by shared name token.</summary>
    internal static Dictionary<string, int> Needs(OverseerTotem? totem = null)
    {
        if (!Overseer.featShopping.Value) return new Dictionary<string, int>();
        Player? player = Player.m_localPlayer;
        Load(player);
        int Have(string item) => (player != null ? player.GetInventory().CountItems(item) : 0) + (totem != null ? RemoteWork.InChests(totem, item, true) : 0);
        var need = new Dictionary<string, int>();
        foreach (Entry e in entries)
        {
            AddNeeds(e, need, Have);
        }

        return need;
    }

    /// <summary>Per frame: four key checks, nothing else unless one of them is pressed.</summary>
    public static void Tick(Player player)
    {
        bool add = Hotkeys.Pressed(Hotkeys.ShopAdd);
        bool remove = Hotkeys.Pressed(Hotkeys.ShopRemove);
        bool set = Hotkeys.Pressed(Hotkeys.ShopSet);
        bool clear = Hotkeys.Pressed(Hotkeys.ShopClear);
        if (!(add || remove || set || clear) || TextInputActive())
        {
            return;
        }

        Load(player);
        if (clear)
        {
            if (Time.time < clearConfirmUntil)
            {
                entries.Clear();
                Save(player);
                clearConfirmUntil = 0f;
                player.Message(MessageHud.MessageType.TopLeft, Text.T("shop_cleared"));
            }
            else
            {
                clearConfirmUntil = Time.time + 3f;
                player.Message(MessageHud.MessageType.TopLeft, Text.T("shop_clear_confirm"));
            }

            return;
        }

        if (!Selected(player, out Entry? selected, out Recipe? recipe) || selected == null)
        {
            player.Message(MessageHud.MessageType.TopLeft, Text.T("shop_nothing_selected"));
            return;
        }

        if (set && !selected.IsPiece && recipe != null)
        {
            AddSet(player, recipe, selected.Quality);
            return;
        }

        int now = Change(selected, remove ? -1 : 1);
        Save(player);
        string name = Name(selected);
        player.Message(MessageHud.MessageType.TopLeft, remove ? Text.T("shop_removed", name, now) : Text.T("shop_added", name, now));
    }

    private static bool TextInputActive() =>
        (Chat.instance != null && Chat.instance.HasFocus()) || Console.IsVisible() || TextInput.IsVisible() || Menu.IsVisible();

    /// <summary>The recipe selected at a crafting station, or the piece selected on the hammer.</summary>
    private static bool Selected(Player player, out Entry? entry, out Recipe? recipe)
    {
        entry = null;
        recipe = null;
        InventoryGui? gui = InventoryGui.instance;
        if (InventoryGui.IsVisible() && gui != null && gui.m_selectedRecipe.Recipe != null)
        {
            recipe = gui.m_selectedRecipe.Recipe;
            if (recipe.m_item == null)
            {
                return false;
            }

            ItemDrop.ItemData? upgrading = gui.m_selectedRecipe.ItemData;
            entry = Entry.Of(Recipes.KeyOf(recipe), upgrading == null ? 1 : upgrading.m_quality + 1);
            return true;
        }

        if (!InventoryGui.IsVisible() && player.InPlaceMode())
        {
            Piece? piece = player.GetSelectedPiece();
            if (piece != null)
            {
                entry = new Entry { IsPiece = true, Prefab = Utils.GetPrefabName(piece.gameObject) };
                return true;
            }
        }

        return false;
    }

    private static void AddSet(Player player, Recipe selected, int quality)
    {
        string setName = selected.m_item.m_itemData.m_shared.m_setName;
        if (string.IsNullOrEmpty(setName) || ObjectDB.instance == null)
        {
            player.Message(MessageHud.MessageType.TopLeft, Text.T("shop_no_set"));
            return;
        }

        int added = 0;
        var seen = new HashSet<string>();
        foreach (Recipe recipe in ObjectDB.instance.m_recipes)
        {
            if (recipe == null || recipe.m_item == null || !recipe.m_enabled || !player.IsRecipeKnown(recipe.m_item.Shared()) ||
                recipe.m_item.m_itemData.m_shared.m_setName != setName ||
                !seen.Add(recipe.m_item.name))
            {
                continue;
            }

            int q = Mathf.Min(quality, recipe.m_item.m_itemData.m_shared.m_maxQuality);
            Change(new Entry { Prefab = recipe.m_item.name, Quality = q }, 1);
            added++;
        }

        Save(player);
        player.Message(MessageHud.MessageType.TopLeft, Text.T("shop_set_added", added, quality));
    }

    private static int Change(Entry entry, int delta)
    {
        foreach (Entry e in entries)
        {
            if (e.IsPiece == entry.IsPiece && e.Prefab == entry.Prefab && e.Recipe == entry.Recipe && e.Quality == entry.Quality)
            {
                e.Count = Mathf.Max(0, e.Count + delta);
                if (e.Count == 0)
                {
                    entries.Remove(e);
                }

                return e.Count;
            }
        }

        if (delta <= 0)
        {
            return 0;
        }

        entry.Count = delta;
        entries.Add(entry);
        return entry.Count;
    }

    private static void Load(Player? player)
    {
        if (player == null || player == loadedFor)
        {
            return;
        }

        loadedFor = player;
        entries.Clear();
        if (!player.m_customData.TryGetValue(DataKey, out string? data))
        {
            return;
        }

        foreach (string row in data.Split(';'))
        {
            string[] f = row.Split(':');
            if (f.Length < 4 || !int.TryParse(f[2], out int q) || !int.TryParse(f[3], out int n) || n <= 0)
            {
                continue;
            }

            entries.Add(new Entry { IsPiece = f[0] == "p", Prefab = f[1], Quality = Mathf.Max(1, q), Count = n, Recipe = f.Length > 4 ? f[4] : "" });
        }
    }

    private static void Save(Player player)
    {
        var sb = new StringBuilder();
        foreach (Entry e in entries)
        {
            sb.Append(e.IsPiece ? 'p' : 'i').Append(':').Append(e.Prefab).Append(':')
                .Append(e.Quality.ToString(CultureInfo.InvariantCulture)).Append(':').Append(e.Count.ToString(CultureInfo.InvariantCulture));
            if (e.Recipe.Length > 0) sb.Append(':').Append(e.Recipe);
            sb.Append(';');
        }

        player.m_customData[DataKey] = sb.ToString();
        OverseerApi.OnShoppingListChanged();
    }

    /// <summary>Plain (quality 1) item entries, for the crafting queue: prefab and how many crafts.</summary>
    internal static Dictionary<string, int> CraftRequests()
    {
        var map = new Dictionary<string, int>();
        if (!Overseer.featShopping.Value) return map;
        Load(Player.m_localPlayer);
        foreach (Entry e in entries)
        {
            if (!e.IsPiece && e.Quality == 1 && e.Count > 0) map[e.Key] = (map.TryGetValue(e.Key, out int n) ? n : 0) + e.Count;
        }

        return map;
    }

    /// <summary>The minions made this many of an entry: it comes off the list.</summary>
    internal static void Crafted(Player player, string key, int count)
    {
        Load(player);
        if (count > 0 && Change(Entry.Of(key, 1), -count) >= 0)
        {
            Save(player);
        }
    }

    /// <summary>The recipe that makes this, by prefab name or the key of a certain one. One that is switched off only when there is no other.</summary>
    internal static Recipe? RecipeFor(string key) => Recipes.For(key);

    private static Piece? PieceFor(string prefab)
    {
        GameObject? go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
        return go != null ? go.GetComponent<Piece>() : null;
    }

    private static string Name(Entry e)
    {
        if (e.IsPiece)
        {
            Piece? piece = PieceFor(e.Prefab);
            return piece != null ? Text.Localize(piece.m_name) : e.Prefab;
        }

        Recipe? recipe = RecipeFor(e.Key);
        string name = recipe != null ? Text.Localize(recipe.m_item.Shared()) : e.Prefab;
        return e.Quality > 1 ? Text.T("shop_quality", name, e.Quality) : name;
    }

    /// <summary>
    /// Adds what one entry needs, crafting from scratch up to its quality. Of a recipe that takes any one of its materials, only the
    /// one there is enough of, or the most.
    /// </summary>
    private static void AddNeeds(Entry e, Dictionary<string, int> need, System.Func<string, int> have)
    {
        Recipe? recipe = e.IsPiece ? null : RecipeFor(e.Key);
        Piece.Requirement[]? reqs = e.IsPiece ? PieceFor(e.Prefab)?.m_resources : recipe?.m_resources;
        if (reqs == null) return;
        if (recipe != null && recipe.m_requireOnlyOneIngredient)
        {
            string best = "";
            int amountOf = 0;
            float share = -1f;
            foreach (Piece.Requirement req in reqs)
            {
                if (req.m_resItem == null || req.m_upgraderResource) continue;
                int amount = req.GetAmount(e.Quality) * e.Count;
                if (amount <= 0) continue;
                string item = req.m_resItem.Shared();
                need.TryGetValue(item, out int already);
                float covers = Mathf.Clamp01((have(item) - already) / (float)amount);
                if (covers <= share) continue;
                share = covers;
                best = item;
                amountOf = amount;
            }

            if (best.Length > 0) need[best] = (need.TryGetValue(best, out int had) ? had : 0) + amountOf;
            return;
        }

        foreach (Piece.Requirement req in reqs)
        {
            if (req.m_resItem == null) continue;
            int amount = e.IsPiece ? req.m_amount : 0;
            for (int level = 1; !e.IsPiece && level <= e.Quality; level++) amount += req.GetAmount(level);
            if (amount <= 0) continue;
            string key = req.m_resItem.Shared();
            need.TryGetValue(key, out int n);
            need[key] = n + amount * e.Count;
        }
    }

    /// <summary>The Shopping list page of a base. Once its storage is counted, also says which chests hold what you need.</summary>
    public static void Build(Snapshot snapshot, Player player, OverseerTotem? totem, bool countStorage, out int toCollect) =>
        Build(snapshot.For(Tab.Shopping), snapshot.Groups, player, totem, countStorage, out toCollect);

    private static string How()
    {
        static string Key(HotkeyAction action) => Hotkeys.Label(action) is { Length: > 0 } key ? key : "-";
        return Text.T("shop_how", Key(Hotkeys.ShopAdd), Key(Hotkeys.ShopRemove), Key(Hotkeys.ShopSet), Key(Hotkeys.ShopClear));
    }

    /// <summary>Writes the shopping list tab: what is planned, then one row per material with the chests that hold it.</summary>
    public static void Build(List<Block> blocks, Dictionary<string, Group> groups, Player player, OverseerTotem? totem, bool countStorage,
        out int toCollect)
    {
        Load(player);
        toCollect = 0;
        void Head(string text) => blocks.Add(new TextBlock((blocks.Count > 0 ? "\n" : "") + "<color=orange>" + text + "</color>\n"));
        void Plain(string text) => blocks.Add(new TextBlock(text + "\n"));

        Head(Text.T("shop_planned", entries.Count));
        if (entries.Count == 0)
        {
            Plain(Text.Color(Text.T("shop_empty"), Text.Dim));
            Plain("\n" + Text.Color(How(), Text.Dim));
            return;
        }

        // Away from home: what the base they were in last held then.
        (Vector3 at, double time, Dictionary<string, int> items)? away = totem == null ? AwayStock.Last(player) : null;
        int Have(string item) => player.GetInventory().CountItems(item) +
            (totem != null ? countStorage ? RemoteWork.InChests(totem, item, true) : 0 : away is { } last && last.items.TryGetValue(item, out int n) ? n : 0);
        var need = new Dictionary<string, int>();
        foreach (Entry e in entries)
        {
            Plain(Name(e) + " ×" + e.Count);
            AddNeeds(e, need, Have);
        }

        // Where the materials are: base chests, then the player's own inventory.
        var stored = new Dictionary<string, int>();
        var where = new Dictionary<string, List<(Container c, int n)>>();
        if (countStorage && totem != null) CountChests(totem, need.Keys, stored, where);

        if (away != null) stored = away.Value.items;
        bool counted = (countStorage && totem != null) || away != null;

        Inventory inv = player.GetInventory();
        var rows = new List<(int missing, Group g)>();
        foreach (KeyValuePair<string, int> kv in need)
        {
            int carried = inv.CountItems(kv.Key);
            stored.TryGetValue(kv.Key, out int inBase);
            int missing = Mathf.Max(0, kv.Value - carried - inBase);
            if (missing > 0) toCollect++;
            string name = Text.Localize(kv.Key);
            string title = missing > 0 ? Text.Color(Text.T("shop_missing", name, missing), Text.Warn) : Text.Color(Text.T("shop_have_all", name), Text.Good);
            var g = new Group((int)Tab.Shopping + ".m_" + kv.Key, title)
            {
                ShowCount = false,
                Suffix = Text.Color(Text.T(counted ? "shop_counts_base" : "shop_counts", kv.Value, carried, inBase), Text.Dim)
            };
            rows.Add((missing, g));
            if (!where.TryGetValue(kv.Key, out List<(Container c, int n)>? chests)) continue;
            foreach ((Container c, int n) in chests)
            {
                g.Add(c, $"{Text.Localize(c.m_name)} ({n})  {Text.Color(Text.Where(totem!.transform.position, c.transform.position), Text.Dim)}");
            }
        }

        rows.Sort((a, b) => b.missing.CompareTo(a.missing));
        Head(Text.T("shop_collect", toCollect));
        foreach ((int _, Group g) in rows)
        {
            groups[g.Id] = g;
            blocks.Add(g);
        }

        if (away is { } then)
        {
            Plain("\n" + Text.Color(Text.T("shop_away", AllBases.Place(then.at), AllBases.Days(ZNet.instance.GetTimeSeconds() - then.time)), Text.Dim));
        }
        else if (!countStorage || totem == null)
        {
            Plain("\n" + Text.Color(Text.T(totem == null ? "shop_no_base" : "shop_storage_tier", Text.Ext(Tiers.Storage)), Text.Dim));
        }

        Plain("\n" + Text.Color(How(), Text.Dim));
    }

    private static void CountChests(OverseerTotem totem, ICollection<string> items, Dictionary<string, int> stored,
        Dictionary<string, List<(Container c, int n)>> where)
    {
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || !Access.Mine(c) || !c.m_nview.Live() || c.GetInventory() is not { } inv) continue;
            foreach (string item in items)
            {
                int n = inv.CountItems(item);
                if (n <= 0) continue;
                stored[item] = (stored.TryGetValue(item, out int had) ? had : 0) + n;
                if (!where.TryGetValue(item, out List<(Container, int)>? list)) where[item] = list = new List<(Container, int)>();
                list.Add((c, n));
            }
        }
    }
}
