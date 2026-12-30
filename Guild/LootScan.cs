using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// Reads out of the game's own data what is in each biome and how much of it: what it grows and places there, and who lives there and
/// what they drop. Other mods put their things into the same lists, so those are found too. Only prefabs are looked at, nothing in the
/// world. It is cut into steps of one plant, rock or creature each.
/// </summary>
internal static class LootScan
{
    private static readonly Dictionary<int, List<KeyValuePair<string, float>>> yields = new();

    /// <summary>The items the game itself has, noted before any mod adds its own.</summary>
    internal static readonly HashSet<string> OwnItems = new();

    /// <summary>The trophies of each biome's monsters, by the number the game writes down for an item on a stand.</summary>
    internal static readonly Dictionary<string, HashSet<int>> Trophies = new();

    /// <summary>Who has to fall for the world to get a key, as the game's name for it.</summary>
    internal static readonly Dictionary<string, string> Bosses = new(System.StringComparer.OrdinalIgnoreCase);

    public static IEnumerator<bool> Steps(ZoneSystem zones, SpawnSystem spawns, Dictionary<string, List<Found>> into)
    {
        yields.Clear();
        foreach (string biome in LootRules.Order)
        {
            into[biome] = new List<Found>();
            Trophies[biome] = new HashSet<int>();
        }

        GameObject[] prefabs = ZNetScene.instance.m_prefabs.ToArray();
        for (int i = 0; i < prefabs.Length; i++)
        {
            if (prefabs[i] != null && prefabs[i].TryGetComponent(out Character who) && who.m_defeatSetGlobalKey is { Length: > 0 } key && (who.m_boss || !Bosses.ContainsKey(key))) Bosses[key] = who.m_name;
            if (i % 50 == 49) yield return true;
        }

        // Another mod may change these lists meanwhile, so they are gone through as they are now.
        foreach (ZoneSystem.ZoneVegetation veg in zones.m_vegetation.ToArray())
        {
            if (veg == null || !veg.m_enable || veg.m_prefab == null) continue;
            // As the game places them: below one it is a chance, otherwise a number of groups for each area of the map.
            float groups = veg.m_max < 1f ? veg.m_max : ((int)veg.m_min + (int)veg.m_max) / 2f;
            float many = groups * Mathf.Max(1f, (veg.m_groupSizeMin + veg.m_groupSizeMax) / 2f);
            if (many <= 0f) continue;
            Add(into, veg.m_biome, Yield(veg.m_prefab), many, Source.World);
            yield return true;
        }

        foreach (SpawnSystemList list in spawns.m_spawnLists.ToArray())
        {
            if (list == null) continue;
            foreach (SpawnSystem.SpawnData spawn in list.m_spawners.ToArray())
            {
                if (spawn == null || !spawn.m_enabled || spawn.m_devDisabled || spawn.m_prefab == null || !string.IsNullOrEmpty(spawn.m_requiredPersistentEvent)) continue;
                if (!spawn.m_prefab.TryGetComponent(out Character lives) || lives.m_boss || !spawn.m_prefab.TryGetComponent(out CharacterDrop drops)) continue;
                float often = spawn.m_spawnChance / 100f / Mathf.Max(1f, spawn.m_spawnInterval) * Mathf.Max(1f, (spawn.m_groupSizeMin + spawn.m_groupSizeMax) / 2f);
                if (!spawn.m_spawnAtDay || !spawn.m_spawnAtNight) often /= 2f;
                if (spawn.m_requiredEnvironments is { Count: > 0 }) often /= 2f;
                var gives = new List<KeyValuePair<string, float>>();
                foreach (CharacterDrop.Drop drop in drops.m_drops)
                {
                    if (drop?.m_prefab == null) continue;
                    if (drop.m_prefab.TryGetComponent(out ItemDrop item) && item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy)
                    {
                        foreach (string biome in LootRules.Order) if ((spawn.m_biome & Of(biome)) != 0) Trophies[biome].Add(drop.m_prefab.name.GetStableHashCode());
                        continue;
                    }

                    gives.Add(new KeyValuePair<string, float>(drop.m_prefab.name, Mathf.Clamp01(drop.m_chance) * Mathf.Max(1f, (drop.m_amountMin + drop.m_amountMax) / 2f)));
                }

                Add(into, spawn.m_biome, gives, often, Source.Monsters);
                yield return true;
            }
        }

        yields.Clear();
    }

    private static void Add(Dictionary<string, List<Found>> into, Heightmap.Biome where, List<KeyValuePair<string, float>> gives, float many, Source source)
    {
        if (gives.Count == 0 || many <= 0f) return;
        foreach (string name in LootRules.Order)
        {
            if ((where & Of(name)) == 0) continue;
            foreach (KeyValuePair<string, float> kv in gives)
            {
                if (Allowed(kv.Key)) into[name].Add(new Found(kv.Key, IsModded(kv.Key) ? Source.Mods : source, kv.Value * many));
            }
        }
    }

    public static Heightmap.Biome Of(string name) => System.Enum.TryParse(name, true, out Heightmap.Biome biome) ? biome : Heightmap.Biome.None;

    public static bool IsModded(string item) => OwnItems.Count > 0 && !OwnItems.Contains(item);

    /// <summary>Materials and food. No gear, no trophies, nothing that belongs to a quest.</summary>
    public static bool Allowed(string prefab)
    {
        GameObject go = ObjectDB.instance.GetItemPrefab(prefab);
        if (go == null || !go.TryGetComponent(out ItemDrop drop)) return false;
        ItemDrop.ItemData.SharedData item = drop.m_itemData.m_shared;
        return !item.m_questItem && item.m_icons is { Length: > 0 } && item.m_itemType is ItemDrop.ItemData.ItemType.Material or ItemDrop.ItemData.ItemType.Consumable or ItemDrop.ItemData.ItemType.Misc;
    }

    // ---------------------------------------------------------------- what one thing gives when it is picked, felled or mined

    private static List<KeyValuePair<string, float>> Yield(GameObject prefab)
    {
        int id = prefab.GetInstanceID();
        if (yields.TryGetValue(id, out List<KeyValuePair<string, float>> known)) return known;
        var gives = new List<KeyValuePair<string, float>>();
        yields[id] = gives; // before looking: something that turns into itself ends here
        Yield(prefab, 1f, gives, 0);
        return gives;
    }

    private static void Yield(GameObject? prefab, float many, List<KeyValuePair<string, float>> gives, int deep)
    {
        if (prefab == null || many <= 0f || deep > 5) return;
        if (prefab.TryGetComponent(out Pickable pick))
        {
            if (pick.m_itemPrefab != null) gives.Add(new KeyValuePair<string, float>(pick.m_itemPrefab.name, Mathf.Max(1, pick.m_amount) * many));
            Drops(pick.m_extraDrops, many, gives);
        }

        if (prefab.TryGetComponent(out PickableItem item))
        {
            if (item.m_itemPrefab != null) gives.Add(new KeyValuePair<string, float>(item.m_itemPrefab.gameObject.name, Mathf.Max(1, item.m_stack) * many));
            foreach (PickableItem.RandomItem r in item.m_randomItemPrefabs)
            {
                if (r.m_itemPrefab != null) gives.Add(new KeyValuePair<string, float>(r.m_itemPrefab.gameObject.name, (r.m_stackMin + r.m_stackMax) / 2f / item.m_randomItemPrefabs.Length * many));
            }
        }

        if (prefab.TryGetComponent(out TreeBase tree))
        {
            Drops(tree.m_dropWhenDestroyed, many, gives);
            Yield(tree.m_logPrefab, many, gives, deep + 1);
        }

        if (prefab.TryGetComponent(out TreeLog log))
        {
            Drops(log.m_dropWhenDestroyed, many, gives);
            Yield(log.m_subLogPrefab, many * log.m_subLogPoints.Length, gives, deep + 1);
        }

        if (prefab.TryGetComponent(out MineRock rock))
        {
            Drops(rock.m_dropItems, many * Mathf.Max(1, (rock.m_areaRoot != null ? rock.m_areaRoot : prefab).GetComponentsInChildren<Collider>(true).Length), gives);
        }

        if (prefab.TryGetComponent(out MineRock5 rock5))
        {
            Drops(rock5.m_dropItems, many * Mathf.Max(1, prefab.GetComponentsInChildren<Collider>(true).Length), gives);
        }

        if (prefab.TryGetComponent(out DropOnDestroyed drop)) Drops(drop.m_dropWhenDestroyed, many, gives);
        if (prefab.TryGetComponent(out Destructible whole)) Yield(whole.m_spawnWhenDestroyed, many, gives, deep + 1);
    }

    private static void Drops(DropTable? table, float many, List<KeyValuePair<string, float>> gives)
    {
        if (table == null || table.m_drops.Count == 0) return;
        float weights = 0f;
        foreach (DropTable.DropData d in table.m_drops) weights += Mathf.Max(0f, d.m_weight);
        if (weights <= 0f) return;
        float draws = Mathf.Clamp01(table.m_dropChance) * (table.m_dropMin + table.m_dropMax) / 2f;
        foreach (DropTable.DropData d in table.m_drops)
        {
            if (d.m_item == null || d.m_weight <= 0f) continue;
            float often = draws * d.m_weight / weights;
            if (table.m_oneOfEach) often = Mathf.Min(1f, often);
            gives.Add(new KeyValuePair<string, float>(d.m_item.name, often * Mathf.Max(1f, (d.m_stackMin + d.m_stackMax) / 2f) * many));
        }
    }
}
