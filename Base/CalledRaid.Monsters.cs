using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>The monsters of a called raid: where they come from, what they go for and what becomes of them.</summary>
internal static partial class CalledRaid
{
    private static readonly List<GameObject> pool = new();

    /// <summary>Who comes at this level, the leader last. A level this game version has no monsters for gets those of the one before.</summary>
    private static List<GameObject> Pool(int level)
    {
        pool.Clear();
        for (; level >= 2 && pool.Count == 0; level--)
        {
            if (Rules.Raids.Monsters == null || !Rules.Raids.Monsters.TryGetValue(level, out List<string>? names) || names == null) continue;
            foreach (string name in names)
            {
                GameObject? prefab = string.IsNullOrWhiteSpace(name) ? null : ZNetScene.instance.GetPrefab(name.Trim());
                // Tame ones would be animals for free, and a boss isn't for calling.
                if (prefab != null && prefab.GetComponent<MonsterAI>() != null && prefab.GetComponent<Tameable>() == null &&
                    prefab.GetComponent<Character>() is { m_boss: false }) pool.Add(prefab);
            }
        }

        return pool;
    }

    private static bool Spawn(OverseerTotem totem, Live l, int id, int level, int wave, int left)
    {
        List<GameObject> who = Pool(level);
        if (who.Count == 0 || Spot(totem, l) is not { } at)
        {
            l.Fails++;
            l.Angle = Random.Range(0f, 360f); // another side, then
            return false;
        }

        // The leader comes last in the last wave.
        bool leader = wave == Waves && left == 1;
        GameObject prefab = leader || who.Count == 1 ? who[who.Count - 1] : who[Random.Range(0, who.Count - 1)];
        Vector3 to = Centre(totem) - at;
        to.y = 0f;
        GameObject go = Object.Instantiate(prefab, at + Vector3.up * 0.2f, Quaternion.LookRotation(to));
        MonsterAI ai = go.GetComponent<MonsterAI>();
        ai.m_nview.GetZDO().Set(MarkKey, id);
        ai.SetDespawnInDay(false);
        Join(ai, id);
        ai.SetAlerted(true);
        return true;
    }

    /// <summary>What they come for: the Overseer, or its eye.</summary>
    private static Vector3 Centre(OverseerTotem totem) => EyeSpot(totem)?.at ?? totem.transform.position;

    /// <summary>A place on open ground some way off, outside the walls if there is one.</summary>
    private static Vector3? Spot(OverseerTotem totem, Live l)
    {
        Vector3 centre = Centre(totem);
        Vector2s zone = ZoneSystem.GetZone(ZNet.instance.GetReferencePosition());
        for (int i = 0; i < 4; i++)
        {
            float a = (l.Angle + Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
            Vector3 p = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Random.Range(Near, Far);
            if (!ZNetScene.InActiveArea(p, zone) || !ZoneSystem.instance.GetGroundHeight(p, out float ground) ||
                ground < ZoneSystem.instance.m_waterLevel + 0.3f) continue;
            p.y = ground;
            if (Mathf.Abs(ground - centre.y) > 25f || Player.IsPlayerInRange(p, 15f)) continue;
            // In a base that fills the whole ring they come in on open ground between the buildings.
            if (EffectArea.IsPointInsideArea(p, EffectArea.Type.PlayerBase) != null &&
                (l.Fails < 8 || !ZoneSystem.instance.GetSolidHeight(p, out float solid) || solid > ground + 0.5f)) continue;
            return p;
        }

        return null;
    }

    /// <summary>One of a raid's monsters came into being or was loaded here.</summary>
    internal static void Loaded(MonsterAI ai)
    {
        if (ai.m_nview == null || ai.m_nview.GetZDO() is not { } zdo) return;
        int id = zdo.GetInt(MarkKey);
        if (id != 0) Join(ai, id);
    }

    private static void Join(MonsterAI ai, int id)
    {
        if (raiders.ContainsKey(ai)) return;
        var raid = new Raid { Id = id };
        raiders[ai] = raid;
        ai.m_attackPlayerObjects = true;
        ai.m_afraidOfFire = false; // a hearth next to the Overseer would keep half of them away
        ai.m_avoidFire = false;
        ai.m_fleeIfLowHealth = 0f;
        ai.Wakeup();
        // Nothing to gain but favour. The list is this monster's own, not the prefab's.
        if (ai.GetComponent<CharacterDrop>() is { } drop)
        {
            drop.m_drops.Clear();
            drop.SetDropsEnabled(false);
        }

        if (ai.m_character == null) return;
        ai.m_character.m_defeatSetGlobalKey = ""; // beating it here doesn't count as progress in the world
        ai.m_character.m_onDeath += () => Died(raid);
        ai.m_character.m_onDeathAnim += () => Died(raid); // some lie there for a while first
    }

    /// <summary>Killed, on the PC that ran the monster.</summary>
    private static void Died(Raid raid)
    {
        if (raid.Beaten) return;
        raid.Beaten = true;
        int id = raid.Id;
        if (Of(id) is { } totem) totem.NView.InvokeRPC("RPC_OverseerRaiderDied", id);
    }

    internal static void CountKill(OverseerTotem totem, int id)
    {
        if (!Running(totem) || !totem.NView.IsOwner()) return;
        ZDO zdo = totem.NView.GetZDO();
        int killed = zdo.GetInt(KilledKey) + 1;
        if (zdo.GetInt(IdKey) == id && killed <= zdo.GetInt(SpawnedKey)) zdo.Set(KilledKey, killed);
    }

    private static OverseerTotem? Of(int id)
    {
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t != null && t.Valid && t.NView.GetZDO().GetInt(IdKey) == id) return t;
        }

        return null;
    }

    /// <summary>Monsters whose raid is over disappear, also those left in the world by a raid nobody was there to end.</summary>
    private static void SendHome()
    {
        foreach (KeyValuePair<MonsterAI, Raid> kv in raiders)
        {
            MonsterAI ai = kv.Key;
            if (ai == null || !ai.m_nview.Live())
            {
                gone.Add(ai!);
                continue;
            }

            Raid raid = kv.Value;
            OverseerTotem? totem = Of(raid.Id);
            if (totem != null && Running(totem))
            {
                raid.Orphan = -1f;
                continue;
            }

            if (totem == null)
            {
                if (raid.Orphan < 0f) raid.Orphan = Time.time; // the Overseer may not be loaded yet
                if (Time.time - raid.Orphan < OrphanSeconds) continue;
            }

            if (ai.m_nview.IsOwner()) gone.Add(ai);
        }

        foreach (MonsterAI ai in gone)
        {
            raiders.Remove(ai);
            if (ai == null || !ai.m_nview.Live()) continue;
            Puffs.Show(ai.transform.position);
            ai.m_nview.Destroy();
        }

        gone.Clear();
    }

    /// <summary>
    /// After the game picked a target: with nobody close by, a raider goes for the Overseer. Every few seconds it looks for a
    /// way there; when walls close it off, it breaks what is next to it, as raiders do when they can't get to a player.
    /// </summary>
    internal static void Aim(MonsterAI ai)
    {
        if (!raiders.TryGetValue(ai, out Raid? raid) || Of(raid.Id) is not { } totem) return;
        if (ai.m_targetCreature != null &&
            (ai.m_targetCreature.transform.position - ai.transform.position).sqrMagnitude < Distracted * Distracted) return;
        ai.m_targetCreature = null;
        // The game lets go of a building, and calms down, when no player was seen for a while.
        ai.m_timeSinceSensedTargetCreature = 0f;
        ai.m_timeSinceAttacking = 0f;
        if (!ai.IsAlerted()) ai.SetAlerted(true);
        if (Time.time >= raid.Look)
        {
            raid.Look = Time.time + LookSeconds + Random.value; // not all of them in one frame
            StaticTarget body = Goal(totem);
            ai.m_targetStatic = (ai.HavePath(Beside(totem, ai.transform.position, out Vector3 beside)) && Clear(beside, body)) ||
                ai.FindRandomStaticTarget(10f) is not { } wall ? body : wall;
        }
        else if (ai.m_targetStatic == null)
        {
            ai.m_targetStatic = Goal(totem);
        }
    }

    /// <summary>
    /// Ground next to what they go for, on the monster's side. The game only counts a way as one when it ends within a metre
    /// of walkable ground, which neither the hovering eye nor the middle of the Overseer is.
    /// </summary>
    private static Vector3 Beside(OverseerTotem totem, Vector3 from, out Vector3 beside)
    {
        Vector3 at = Centre(totem);
        if (EyeSpot(totem) != null) at.y -= FlyingEye.Hover;
        Vector3 side = from - at;
        side.y = 0f;
        if (side.sqrMagnitude < 2.5f * 2.5f) return beside = from;
        at += side.normalized * 2.5f;
        if (EyeSpot(totem) != null && ZoneSystem.instance.GetGroundHeight(at, out float ground)) at.y = ground;
        return beside = at;
    }

    /// <summary>No wall stands in the last bit between that ground and what they go for.</summary>
    private static bool Clear(Vector3 beside, StaticTarget body) =>
        !Physics.Linecast(beside + Vector3.up, body.GetCenter(), out RaycastHit hit, Solid) || hit.collider.GetComponentInParent<StaticTarget>() == body;

    private static StaticTarget Goal(OverseerTotem totem) => FlyingEye.Of(totem) is { } eye ? eye.Target : totem.Body;
}
