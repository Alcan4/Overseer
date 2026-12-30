using System.Collections.Generic;

namespace Overseer.Base;

/// <summary>The game's recipes by what they make. The game has one long list of them, and the crafting job asks a lot.</summary>
internal static class Recipes
{
    private static readonly Dictionary<string, List<Recipe>> byPrefab = new(), byItem = new();
    private static readonly Dictionary<Recipe, int> place = new(); // in the game's list
    private static readonly Dictionary<Recipe, bool> undoes = new();
    private static readonly List<Recipe> none = new();
    private static List<Recipe>? from;
    private static Recipe? last;
    private static int count;

    /// <summary>
    /// The recipe that makes this, by prefab name. One that is switched off only when there is no other. Another than the first
    /// is asked for as "prefab@recipe", see <see cref="KeyOf"/>.
    /// </summary>
    public static Recipe? For(string key)
    {
        if (!Known()) return null;
        int at = key.IndexOf('@');
        if (at < 0) return Best(byPrefab, key);
        if (!byPrefab.TryGetValue(key.Substring(0, at), out List<Recipe>? list)) return null;
        string name = key.Substring(at + 1);
        return list.Find(r => r != null && r.m_item != null && Names.Of(r) == name);
    }

    /// <summary>What <see cref="For"/> finds this recipe by: the item's prefab name, and the recipe's own where the item has more than one.</summary>
    public static string KeyOf(Recipe recipe)
    {
        string prefab = Names.Of(recipe.m_item), name = Names.Of(recipe);
        return For(prefab) == recipe || name.Length == 0 || name.IndexOfAny(reserved) >= 0 ? prefab : prefab + "@" + name;
    }

    private static readonly char[] reserved = { ':', ';', '@' };

    /// <summary>All recipes that make this, by the item's shared name, also ones that are switched off. Don't change the list.</summary>
    public static List<Recipe> Options(string item) => Known() && byItem.TryGetValue(item, out List<Recipe>? list) ? list : none;

    /// <summary>
    /// Takes something apart again, such as a sword for its bronze: gear goes in, or something that is itself made from this by a
    /// recipe that was there before. Only for who asks for just that, never to get at a material.
    /// </summary>
    public static bool TakesApart(Recipe recipe)
    {
        if (!Known()) return false;
        if (undoes.TryGetValue(recipe, out bool known)) return known;
        return undoes[recipe] = LooksLikeIt(recipe);
    }

    private static bool LooksLikeIt(Recipe recipe)
    {
        string made = recipe.m_item.Shared();
        int at = place.TryGetValue(recipe, out int n) ? n : int.MaxValue;
        foreach (Piece.Requirement req in recipe.m_resources)
        {
            if (req.m_resItem == null || req.m_upgraderResource || req.GetAmount(1) <= 0) continue;
            if (req.m_resItem.m_itemData.m_shared.m_maxStackSize <= 1) return true;
            foreach (Recipe other in Options(req.m_resItem.Shared()))
            {
                if (other == null || !place.TryGetValue(other, out int before) || before >= at) continue;
                foreach (Piece.Requirement back in other.m_resources) if (back.m_resItem != null && back.m_resItem.Shared() == made) return true;
            }
        }

        return false;
    }

    /// <summary>There is more to do with it than to put it into a machine: it can be eaten, or a recipe takes it.</summary>
    public static bool Useful(ItemDrop item) =>
        item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable || (Known() && used.Contains(item.Shared()));

    private static readonly HashSet<string> used = new(); // by some recipe, by shared name

    /// <summary>The same by the item's shared name, as chests keep it.</summary>
    public static Recipe? ForItem(string item) => Known() ? Best(byItem, item) : null;

    /// <summary>Every recipe there is. An item can have more than one.</summary>
    public static IEnumerable<Recipe> All()
    {
        if (!Known()) yield break;
        foreach (Recipe recipe in new List<Recipe>(place.Keys)) if (recipe != null && recipe.m_item != null) yield return recipe;
    }

    private static Recipe? Best(Dictionary<string, List<Recipe>> recipes, string name)
    {
        if (!recipes.TryGetValue(name, out List<Recipe>? list)) return null;
        Recipe? off = null;
        foreach (Recipe recipe in list)
        {
            if (recipe == null || recipe.m_item == null) continue;
            if (recipe.m_enabled) return recipe; // other mods switch them on and off
            off ??= recipe;
        }

        return off;
    }

    /// <summary>Sorted again when the list is another one, or longer: other mods add theirs as the world loads.</summary>
    private static bool Known()
    {
        if (ObjectDB.instance == null) return false;
        List<Recipe> all = ObjectDB.instance.m_recipes;
        if (ReferenceEquals(all, from) && all.Count == count && (count == 0 || ReferenceEquals(all[count - 1], last))) return true;
        from = all;
        count = all.Count;
        last = count > 0 ? all[count - 1] : null;
        byPrefab.Clear();
        byItem.Clear();
        place.Clear();
        undoes.Clear();
        used.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            Recipe recipe = all[i];
            if (recipe == null || recipe.m_item == null) continue;
            place[recipe] = i;
            Add(byPrefab, Names.Of(recipe.m_item), recipe);
            Add(byItem, recipe.m_item.Shared(), recipe);
            if (recipe.m_resources == null) continue;
            foreach (Piece.Requirement req in recipe.m_resources) if (req?.m_resItem != null) used.Add(req.m_resItem.Shared());
        }

        return true;
    }

    private static void Add(Dictionary<string, List<Recipe>> recipes, string name, Recipe recipe)
    {
        if (!recipes.TryGetValue(name, out List<Recipe>? list)) recipes[name] = list = new List<Recipe>(1);
        list.Add(recipe);
    }
}
