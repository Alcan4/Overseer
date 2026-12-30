using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// From the Frost Horn (tier 4): tells you when monsters walk into a base, names the base when a raid starts there and
/// sums it up when it ends, and, with the Shoo switch on, drives weak monsters back out for a little favour each.
/// Looks over the loaded creatures every few seconds (configurable), so it costs nothing when no base is loaded and very little when one is.
/// </summary>
internal static class Defence
{
    private static float scanWait = -1f;
    private const float AlertGap = 120f;
    private const float PinSeconds = 30f;
    private const float ShooSeconds = 4f;

    private static float nextScan;
    private static readonly HashSet<ZDOID> seen = new();
    private static readonly HashSet<ZDOID> stillHere = new();
    private static readonly HashSet<ZDOID> charged = new();
    private static readonly Dictionary<OverseerTotem, float> lastAlert = new();
    private static readonly Dictionary<OverseerTotem, Dictionary<string, int>> fresh = new();
    private static readonly List<(Minimap.PinData pin, float until)> pins = new();

    // Monsters being driven off, on the client that runs their AI: until when, and away from where.
    internal static readonly Dictionary<MonsterAI, (float until, Vector3 from)> shooed = new();

    // Raid banner: the event we last named, and the base it was at.
    private static RandomEvent? raid;
    private static OverseerTotem? raidAt;
    private static double raidStart;

    /// <summary>A raid is on at this base, as of the last scan.</summary>
    internal static bool UnderRaid(OverseerTotem totem) => (raid != null && raidAt == totem) || CalledRaid.Running(totem);

    private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;

    /// <summary>Takes a warning off the map once its time is over.</summary>
    internal static void OldPins()
    {
        if (pins.Count == 0 || Time.time <= pins[0].until) return;
        if (Minimap.instance != null && pins[0].pin != null) Minimap.instance.RemovePin(pins[0].pin);
        pins.RemoveAt(0);
    }

    public static void Tick()
    {
        OldPins();
        Wild.Tick();
        if (Time.time < nextScan || Registry.Totems.Count == 0 || !Diagnostics.QuietFrame.Ready(ref scanWait))
        {
            return;
        }

        nextScan = Time.time + Overseer.monsterScanSeconds.Value;
        if (shooed.Count > 0)
        {
            // Monsters that died or unloaded while running off.
            List<MonsterAI>? dead = null;
            foreach (KeyValuePair<MonsterAI, (float until, Vector3 from)> kv in shooed)
            {
                if (kv.Key == null || Time.time > kv.Value.until) (dead ??= new List<MonsterAI>()).Add(kv.Key!);
            }

            if (dead != null) foreach (MonsterAI ai in dead) shooed.Remove(ai);
        }

        Scan();
        Raids();
    }

    /// <summary>A monster that can be told off: not a player's, not tame, not a boss, and one that would attack.</summary>
    private static bool Hostile(Character c) =>
        c != null && !c.IsPlayer() && !c.IsTamed() && !c.IsBoss() && !c.IsDead() &&
        c.GetFaction() is not (Character.Faction.Players or Character.Faction.AnimalsVeg or Character.Faction.PlayerSpawned
            or Character.Faction.TrainingDummy or Character.Faction.Boss) && Wild.Attacks(c);

    private static void Scan()
    {
        stillHere.Clear();
        List<Character> all = Character.s_characters;
        for (int i = 0; i < all.Count; i++)
        {
            Character c = all[i];
            if (!Hostile(c) || !c.m_nview.Live() || CalledRaid.Raider(c.GetBaseAI()))
            {
                continue; // those of a called raid were asked for
            }

            Vector3 p = c.transform.position;
            OverseerTotem? totem = null;
            foreach (OverseerTotem t in Registry.Totems)
            {
                if (t != null && t.Valid && Tiers.Has(t.Tier, Tiers.Raids) && t.Contains(p))
                {
                    totem = t;
                    break;
                }
            }

            if (totem == null)
            {
                continue;
            }

            if (Wild.Taming(c)) continue; // neither an intruder nor to be driven off
            ZDOID id = c.m_nview.GetZDO().m_uid;
            stillHere.Add(id);
            // One that is being driven off is no news: it is in the base log.
            if (!Shoo(totem, c, id) && seen.Add(id) && Overseer.intruderAlerts.Value && Report.Notes.Shows(true))
            {
                if (!fresh.TryGetValue(totem, out Dictionary<string, int>? names))
                {
                    fresh[totem] = names = new Dictionary<string, int>();
                }

                string name = Text.Localize(c.m_name);
                names[name] = names.TryGetValue(name, out int n) ? n + 1 : 1;
            }
        }

        seen.IntersectWith(stillHere);
        charged.IntersectWith(stillHere);
        Announce();
    }

    /// <summary>Drives it off. False when the Overseer doesn't, so the player should know about it.</summary>
    private static bool Shoo(OverseerTotem totem, Character c, ZDOID id)
    {
        if (!Automation.Enabled(totem, Automation.JobShoo) || !totem.AutoOn(Automation.JobShoo))
        {
            return false;
        }

        if (c.GetBaseAI() is not MonsterAI ai || (ai.IsEventCreature() && RandEventSystem.HaveActiveEvent()))
        {
            return false; // raids are the game's own fight; the Overseer won't call them off
        }

        if (!Wild.Is(ai)) return true; // somebody's animal to be

        float cost = Rules.Costs.Shoo;
        if (!charged.Contains(id))
        {
            // The Overseer's owner pays once per monster; others only check there is favour to pay with.
            if (totem.NView.IsOwner() ? !totem.Spend(cost) : totem.Favour < cost)
            {
                return false;
            }

            charged.Add(id);
            if (totem.NView.IsOwner()) BaseLog.Did(totem, Automation.JobShoo, c.m_name, 1, c.transform.position);
        }

        if (c.m_nview.IsOwner())
        {
            shooed[ai] = (Time.time + Mathf.Max(ShooSeconds, Overseer.monsterScanSeconds.Value + 1f), totem.transform.position); // lasts until the next scan
        }

        return true;
    }

    private static void Announce()
    {
        if (fresh.Count == 0)
        {
            return;
        }

        Player? player = Player.m_localPlayer;
        foreach (KeyValuePair<OverseerTotem, Dictionary<string, int>> kv in fresh)
        {
            OverseerTotem totem = kv.Key;
            if (player == null || totem == null || kv.Value.Count == 0 || !Access.Mine(totem.transform.position) ||
                (lastAlert.TryGetValue(totem, out float at) && Time.time - at < AlertGap))
            {
                continue;
            }

            lastAlert[totem] = Time.time;
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> n in kv.Value) parts.Add(n.Value > 1 ? $"{n.Key} ×{n.Value}" : n.Key);
            kv.Value.Clear();
            float away = Vector3.Distance(player.transform.position, totem.transform.position);
            string where = totem.Contains(player.transform.position) ? Text.T("defence_here") : Text.T("defence_away", Mathf.RoundToInt(away));
            Report.Notes.Warn(Text.T("defence_intruder", Lines.Few(parts, 3), where), true);
            Ping(totem.transform.position, parts[0]);
        }

        // Names seen during the quiet gap are dropped, not saved up for later.
        foreach (Dictionary<string, int> names in fresh.Values) names.Clear();
        if (fresh.Count > 4) fresh.Clear();
        if (lastAlert.Count > 8) lastAlert.Clear();
    }

    internal static void Ping(Vector3 at, string label)
    {
        if (Minimap.instance == null)
        {
            return;
        }

        if (pins.Count >= 3)
        {
            Minimap.instance.RemovePin(pins[0].pin);
            pins.RemoveAt(0);
        }

        pins.Add((Minimap.instance.AddPin(at, Minimap.PinType.Ping, label, false, false), Time.time + PinSeconds));
    }

    /// <summary>Names the base when a raid starts at it, and sums it up and sends the repairs when it ends.</summary>
    private static void Raids()
    {
        RandomEvent? now = RandEventSystem.instance != null ? RandEventSystem.instance.GetCurrentRandomEvent() : null;
        if (now == raid)
        {
            // One that was on when the base loaded, or that moved here with the players.
            if (now != null && raidAt == null) raidAt = BaseAt(now);
            return;
        }

        Player? player = Player.m_localPlayer;
        if (raid != null && raidAt != null && raidAt.Valid)
        {
            // The raid we named is over.
            List<RaidEntry> log = RaidLog.Get(raidAt);
            RaidEntry? last = log.Count > 0 ? log[log.Count - 1] : null;
            if (player != null && Overseer.raidBanner.Value && Report.Notes.Shows(false) && last != null && last.End >= raidStart)
            {
                Text.Center(player, Text.T("defence_raid_over", last.Hits, last.Destroyed));
            }

            Survived(raidAt, raid);
            Automation.Soon(Automation.JobRepair);
        }

        raid = now;
        raidAt = now != null ? BaseAt(now) : null;
        raidStart = Now;
        if (now == null)
        {
            return;
        }

        if (raidAt != null && player != null && Overseer.raidBanner.Value && Report.Notes.Shows(true))
        {
            Text.Center(player, Text.T("defence_raid", Text.Localize(now.GetHudText())));
        }
    }

    /// <summary>The base a raid is at: the nearest, so every player's PC picks the same one.</summary>
    private static OverseerTotem? BaseAt(RandomEvent now)
    {
        OverseerTotem? best = null;
        float nearest = float.MaxValue;
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t == null || !t.Valid || !Tiers.Has(t.Tier, Tiers.Raids)) continue;
            float d = Vector3.Distance(Flat(t.transform.position), Flat(now.m_pos));
            if (d > t.Radius + now.m_eventRange * 0.5f || d >= nearest) continue;
            nearest = d;
            best = t;
        }

        return best;
    }

    private static readonly int RaidPaidKey = "overseer_raid_paid".GetStableHashCode();
    private const long RaidGap = 300; // seconds; the game never sends two raids this close together

    /// <summary>Favour for one of the game's raids: it ran its full time, somebody stayed home, and it is paid once, by the PC that runs the Overseer.</summary>
    private static void Survived(OverseerTotem totem, RandomEvent over)
    {
        if (!Overseer.featRaidFavour.Value || !Overseer.UsesFavour || !totem.NView.IsOwner() || over.m_time < over.m_duration - 15f ||
            CalledRaid.Home(totem) == 0) return;
        ZDO zdo = totem.NView.GetZDO();
        long now = (long)Now, paid = zdo.GetLong(RaidPaidKey);
        float pay = Rules.ByLevel(Rules.Raids.Pays, totem.Tier);
        if (pay <= 0f || (paid > 0 && now >= paid && now - paid < RaidGap)) return;
        zdo.Set(RaidPaidKey, now);
        totem.Earn(pay);
        Greylings.React(totem, Gesture.Cheer, totem.transform.position);
        CalledRaid.Tell(totem, CalledRaid.News.GameRaid, Mathf.RoundToInt(pay));
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}

/// <summary>While a monster is being shooed, it runs away from the Overseer instead of thinking for itself.</summary>
[HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
internal static class ShooMonster
{
    private static bool Prefix(MonsterAI __instance, float dt, ref bool __result)
    {
        if (Defence.shooed.Count == 0 || !Defence.shooed.TryGetValue(__instance, out (float until, Vector3 from) s))
        {
            return true;
        }

        if (Time.time > s.until || !__instance.m_nview.Live() || !__instance.m_nview.IsOwner() ||
            __instance.m_character == null || Wild.Taming(__instance.m_character))
        {
            Defence.shooed.Remove(__instance);
            return true;
        }

        // The bits of BaseAI.UpdateAI that keep the creature healthy, then flee like a crowned player scares it.
        __instance.UpdateRegeneration(dt);
        __instance.m_timeSinceHurt += dt;
        __instance.m_targetCreature = null;
        Run(__instance, dt, s.from);
        __result = true;
        return false;
    }

    private const float TryAgain = 0.2f;

    /// <summary>
    /// The game's own way of fleeing looks for up to ten ways in one frame. This looks for one at a time, and never in a
    /// frame where a minion looks for its own.
    /// </summary>
    private static void Run(MonsterAI ai, float dt, Vector3 from)
    {
        float now = Time.time;
        if (now - ai.m_fleeTargetUpdateTime > ai.m_fleeInterval && Greylings.TakePathSlot())
        {
            Vector3 at = ai.transform.position, away = at - from;
            away.y = 0f;
            Vector3 to = at + Quaternion.Euler(0f, UnityEngine.Random.Range(-ai.m_fleeAngle, ai.m_fleeAngle), 0f) * away.normalized * ai.m_fleeRange;
            if (ai.HavePath(to) && (!ai.m_avoidWater || ai.m_character.IsSwimming() || ZoneSystem.instance.GetSolidHeight(to) >= 30f) &&
                (!ai.m_avoidLavaFlee || !ZoneSystem.instance.IsLava(to)))
            {
                ai.m_fleeTarget = to;
                ai.m_lastFlee = ai.m_fleeTargetUpdateTime = now;
            }
            else ai.m_fleeTargetUpdateTime = now - ai.m_fleeInterval + TryAgain;
        }

        if (ai.m_fleeTarget != Vector3.zero) ai.MoveTo(dt, ai.m_fleeTarget, 1f, ai.IsAlerted());
        else ai.StopMoving();
    }
}
