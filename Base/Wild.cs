using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Which animals are really wild. One that is being tamed is left alone: it has begun, it ate a moment ago, food lies there
/// for it, or it is shut in somewhere, as right after it was trapped. The last two take a search for a way, so they are
/// worked out one animal at a time, one search a frame, and until then the animal is left alone too.
/// </summary>
internal static class Wild
{
    private const float Away = 20f; // metres it has to be able to walk off
    private const float Known = 15f; // seconds an answer counts: a gate may be shut any moment
    private const int Sides = 4;

    private static readonly Dictionary<MonsterAI, (bool wild, float until)> answers = new();
    private static readonly List<MonsterAI> waiting = new();
    private static int step; // 0: food; then a way out to each side
    private static float turn;

    private static readonly Dictionary<int, bool> armed = new(); // by prefab

    /// <summary>
    /// It goes for people. Animals that only run away have an AI of their own or nothing to attack with, and dvergr mind their
    /// own business until somebody provokes them.
    /// </summary>
    public static bool Attacks(Character c)
    {
        if (c.GetBaseAI() is not MonsterAI ai || c is not Humanoid h || !c.m_nview.Live()) return false;
        if (ai.m_aggravatable && !ai.IsAggravated()) return false;
        int prefab = c.m_nview.GetZDO().GetPrefab();
        if (armed.TryGetValue(prefab, out bool can)) return can;
        can = Weapon(h.m_defaultItems) || Weapon(h.m_randomWeapon) || (h.m_unarmedWeapon != null && Weapon(h.m_unarmedWeapon.gameObject));
        if (!can && h.m_randomSets != null) foreach (Humanoid.ItemSet set in h.m_randomSets) can |= set != null && Weapon(set.m_items);
        if (!can && h.m_randomItems != null) foreach (Humanoid.RandomItem item in h.m_randomItems) can |= item != null && Weapon(item.m_prefab);
        return armed[prefab] = can;
    }

    private static bool Weapon(GameObject[]? items)
    {
        if (items != null) foreach (GameObject item in items) if (Weapon(item)) return true;
        return false;
    }

    private static bool Weapon(GameObject? item) =>
        item != null && item.GetComponent<ItemDrop>() is { } drop && drop.m_itemData.m_shared is { m_aiTargetType: ItemDrop.ItemData.AiTarget.Enemy } s &&
        s.m_attack != null && !string.IsNullOrEmpty(s.m_attack.m_attackAnimation);

    /// <summary>Being tamed for certain. Cheap: two numbers on the animal.</summary>
    public static bool Taming(Character c) =>
        c.GetComponent<Tameable>() is { } t && !t.IsTamed() && (t.GetRemainingTime() < t.m_tamingTime || !t.IsHungry());

    /// <summary>Nobody tames it, as far as anyone can tell. Monsters that can't be tamed always are.</summary>
    public static bool Is(MonsterAI ai)
    {
        if (ai.GetComponent<Tameable>() == null) return true;
        if (Taming(ai.m_character)) return false;
        bool known = answers.TryGetValue(ai, out (bool wild, float until) a);
        if (known && Time.time < a.until) return a.wild;
        if (!waiting.Contains(ai)) waiting.Add(ai);
        // The last answer holds for the moment it takes to look again, or a boar on its way out would stop halfway.
        return known && a.wild && Time.time < a.until + Overseer.monsterScanSeconds.Value + 5f;
    }

    /// <summary>Per frame: one comparison unless an animal waits for its answer.</summary>
    public static void Tick()
    {
        if (waiting.Count == 0) return;
        MonsterAI ai = waiting[0];
        if (ai == null || !ai.m_nview.Live() || Pathfinding.instance == null || ZoneSystem.instance == null)
        {
            Next();
            return;
        }

        if (!Greylings.TakePathSlot()) return;
        if (step == 0)
        {
            turn = Random.Range(0f, 360f);
            if (ai.m_consumeItems is { Count: > 0 } && ai.FindClosestConsumableItem(ai.m_consumeSearchRange) != null) Answer(ai, false);
            else step = 1;
            return;
        }

        Vector3 to = ai.transform.position + Quaternion.Euler(0f, turn + step * 360f / Sides, 0f) * Vector3.forward * Away;
        if (ZoneSystem.instance.GetGroundHeight(to, out float ground)) to.y = ground;
        if (ai.HavePath(to)) Answer(ai, true);
        else if (step++ >= Sides) Answer(ai, false);
    }

    private static void Answer(MonsterAI ai, bool wild)
    {
        if (answers.Count > 64) Forget();
        answers[ai] = (wild, Time.time + Known);
        if (!wild) Defence.shooed.Remove(ai); // on its way out when the gate was shut
        Next();
    }

    private static void Next()
    {
        waiting.RemoveAt(0);
        step = 0;
    }

    private static readonly List<MonsterAI> old = new();

    private static void Forget()
    {
        foreach (KeyValuePair<MonsterAI, (bool wild, float until)> kv in answers) if (kv.Key == null || Time.time >= kv.Value.until) old.Add(kv.Key!);
        foreach (MonsterAI ai in old) answers.Remove(ai);
        old.Clear();
    }
}
