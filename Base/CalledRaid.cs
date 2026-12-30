using System.Collections.Generic;
using HarmonyLib;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// A raid the Overseer calls on itself, when a player with access asks for it: three waves of the base's stage head for the
/// Overseer, and it gives favour for how many were beaten and how well it was protected. If it falls it isn't destroyed,
/// but gives nothing and rests for a while.
/// <para>
/// The PC that runs the Overseer runs the raid, and everything about it is written on the Overseer, so another player's PC
/// can carry on. The monsters drop nothing and disappear with the raid, so the favour is all there is to gain.
/// One look a second, one new monster at a time, never more than twelve at once.
/// </para>
/// </summary>
internal static partial class CalledRaid
{
    private const int Waves = 3, MostAtOnce = 12, MostExtra = 3;
    private const int LastSeconds = 480, WaveSeconds = 90;
    private const float AwaySeconds = 45f, ClearSeconds = 3f, OrphanSeconds = 30f;
    private const float Near = 35f, Far = 55f;
    private const float LookSeconds = 3f;
    private const int HeadStart = 20; // seconds to get to the eye before the first monsters come
    private const float AtEye = 15f;
    private const float Distracted = 12f; // a player closer than this is fought first

    private static readonly int MarkKey = "overseer_raider".GetStableHashCode(); // on each monster: which raid it belongs to
    private static readonly int IdKey = "overseer_cr_id".GetStableHashCode();
    private static readonly int OnKey = "overseer_cr_on".GetStableHashCode();
    private static readonly int StartKey = "overseer_cr_start".GetStableHashCode();
    private static readonly int LevelKey = "overseer_cr_level".GetStableHashCode();
    private static readonly int ExtraKey = "overseer_cr_extra".GetStableHashCode();
    private static readonly int WaveKey = "overseer_cr_wave".GetStableHashCode();
    private static readonly int WaveAtKey = "overseer_cr_waveat".GetStableHashCode();
    private static readonly int LeftKey = "overseer_cr_left".GetStableHashCode();
    private static readonly int SpawnedKey = "overseer_cr_spawned".GetStableHashCode();
    private static readonly int KilledKey = "overseer_cr_killed".GetStableHashCode();
    private static readonly int LowKey = "overseer_cr_low".GetStableHashCode();
    private static readonly int EyeKey = "overseer_cr_eye".GetStableHashCode(); // the eye is out in this raid
    private static readonly int EyeAtKey = "overseer_cr_eyeat".GetStableHashCode();
    private static readonly int EyeLeftKey = "overseer_cr_eyeleft".GetStableHashCode(); // when it left the staff, in thousandths of a second
    private static readonly int DownKey = "overseer_cr_down".GetStableHashCode();

    /// <summary>What only this PC needs to remember about a raid it runs.</summary>
    private sealed class Live
    {
        public float Away = -1f, Clear = -1f; // since when nobody is home, and no monster is left
        public float Angle = Random.Range(0f, 360f);
        public int Fails;
        public long Clock; // the world's time at the last look, and ours
        public float ClockAt = -1f;
    }

    private static readonly Dictionary<OverseerTotem, Live> live = new();
    private sealed class Raid
    {
        public int Id;
        public float Orphan = -1f; // since when its Overseer isn't there
        public float Look; // when to look for a way again
        public bool Beaten; // counted already; its body may still be falling
    }

    private static readonly Dictionary<MonsterAI, Raid> raiders = new();
    private static readonly List<MonsterAI> gone = new();
    private static float next, wait = -1f;

    internal enum News { Started, Wave, Won, Fell, Left, GameRaid, EyeOut }

    private static long Now => ZNet.instance != null ? (long)ZNet.instance.GetTimeSeconds() : 0L;

    private static bool On => Overseer.featCalledRaids.Value && Overseer.UsesFavour;

    /// <summary>A called raid is on at this base.</summary>
    internal static bool Running(OverseerTotem totem) => totem.Valid && totem.NView.GetZDO().GetInt(OnKey) != 0;

    /// <summary>It fell in a called raid and does nothing until it has rested.</summary>
    internal static bool Resting(OverseerTotem totem) => RestLeft(totem) > 0;

    /// <summary>Seconds until it is back at work.</summary>
    internal static long RestLeft(OverseerTotem totem)
    {
        long until = totem.Valid ? totem.NView.GetZDO().GetLong(DownKey) : 0L;
        return until == 0L ? 0L : until - Now;
    }

    /// <summary>One of a called raid's monsters.</summary>
    internal static bool Raider(BaseAI ai) => raiders.Count > 0 && ai is MonsterAI m && raiders.ContainsKey(m);

    internal static bool AnyRaiders => raiders.Count > 0;

    // ---------------------------------------------------------------- calling one

    /// <summary>One could be called at a base of this level there. Works without the base being loaded.</summary>
    internal static bool CanCome(int tier, Vector3 at) => On && Tiers.Has(tier, 2) && at.y <= OverseerTotem.Indoors && ZNetScene.instance != null &&
                                                          !ZoneSystem.instance.GetGlobalKey(GlobalKeys.PassiveMobs) && Pool(Tiers.Effective(tier)).Count > 0;

    /// <summary>For the report: it is on offer here at all.</summary>
    internal static bool Offered(OverseerTotem totem) => On && totem.Valid && Tiers.Has(totem.Tier, 2);

    private static int chosen; // the stage picked in the report, 0 for the base's own

    /// <summary>The stage the next raid called from this PC has: the base's own unless a lower one was picked.</summary>
    internal static int Stage(OverseerTotem totem) => chosen == 0 ? totem.EffectiveTier : Mathf.Clamp(chosen, 2, totem.EffectiveTier);

    internal static void ChangeStage(OverseerTotem totem, int by)
    {
        int stage = Mathf.Clamp(Stage(totem) + by, 2, Mathf.Max(2, totem.EffectiveTier));
        chosen = stage == totem.EffectiveTier ? 0 : stage;
        askedFor = null; // the second click is for the stage that was asked about
    }

    /// <summary>Follows the stage of the raid, not the base's.</summary>
    internal static float Pays(int stage) => Rules.At(Rules.Raids.CalledPays, stage);

    /// <summary>
    /// Everybody on the ward the Overseer stands in may call one. Without a ward only the player who built it: otherwise any
    /// stranger could set monsters on the base.
    /// </summary>
    private static bool MayCall(OverseerTotem totem, long player)
    {
        Access.Guard guard = Access.GuardAt(totem.transform.position);
        return guard.Free ? totem.Builder == player : guard.Lets(player);
    }

    /// <summary>Why it can't be called now, or null when it can.</summary>
    private static string? WhyNot(OverseerTotem totem, Player player)
    {
        if (!Offered(totem)) return "";
        if (!MayCall(totem, player.GetPlayerID())) return Text.T("raid_favour_access");
        if (Running(totem) || seek?.At == totem || Defence.UnderRaid(totem)) return Text.T("raid_favour_busy");
        if (Resting(totem)) return Text.T("raid_favour_resting", RestMinutes(totem));
        if (Wishes.Of(totem) != Wishes.Raid) return Text.T("wish_none");
        if (player.IsDead() || !totem.Contains(player.transform.position)) return Text.T("raid_favour_inside");
        if (totem.transform.position.y > OverseerTotem.Indoors || ZoneSystem.instance.GetGlobalKey(GlobalKeys.PassiveMobs) ||
            Pool(totem.EffectiveTier).Count == 0) return Text.T("raid_favour_nobody");
        WearNTear? body = totem.GetComponent<WearNTear>();
        return body != null && body.GetHealthPercentage() < 0.5f ? Text.T("raid_favour_hurt") : null;
    }

    /// <summary>What keeps a raid from being called just now, for the report. "" for nothing.</summary>
    internal static string Hindrance(OverseerTotem totem, Player player) => WhyNot(totem, player) ?? "";

    internal static int RestMinutes(OverseerTotem totem) => (int)((RestLeft(totem) + 59) / 60);

    private static float askedAt = -100f;
    private static OverseerTotem? askedFor;

    /// <summary>A click in the report. The second one within a few seconds calls it.</summary>
    internal static void Ask(Player player, OverseerTotem totem)
    {
        if (WhyNot(totem, player) is { } why)
        {
            Text.Center(player, why);
            return;
        }

        if (askedFor != totem || Time.time - askedAt > 8f)
        {
            askedFor = totem;
            askedAt = Time.time;
            Text.Center(player, Text.T("raid_favour_confirm", Planned(Extra(totem)), Text.Ext(Stage(totem))));
            return;
        }

        askedFor = null;
        totem.NView.InvokeRPC("RPC_OverseerCallRaid", Stage(totem)); // to whoever runs it, often ourselves
    }

    /// <summary>On the PC that runs the Overseer: everything is checked again, for the player who really asked.</summary>
    internal static void Called(OverseerTotem totem, long sender, int stage)
    {
        if (!totem.Valid || !totem.NView.IsOwner() || PlayerOf(sender) is not { } player || WhyNot(totem, player) != null) return;
        stage = Mathf.Clamp(stage, 2, totem.EffectiveTier); // never above the base's own
        if (Rules.Raids.EyeFlies && totem.Look != null)
        {
            seek = new Seek { At = totem, Stage = stage }; // begins when a place for the eye is found
            return;
        }

        Begin(totem, stage, null);
    }

    private static void Begin(OverseerTotem totem, int stage, Vector3? eye)
    {
        ZDO zdo = totem.NView.GetZDO();
        long now = Now;
        zdo.Set(EyeKey, eye != null ? 1 : 0);
        if (eye is { } spot)
        {
            zdo.Set(EyeAtKey, spot);
            zdo.Set(EyeLeftKey, (long)(ZNet.instance.GetTimeSeconds() * 1000.0));
        }

        zdo.Set(IdKey, Random.Range(1, int.MaxValue));
        zdo.Set(StartKey, now);
        Wishes.Over(totem); // from the start: leaving or losing doesn't bring the next one closer
        zdo.Set(LevelKey, stage);
        zdo.Set(ExtraKey, Extra(totem));
        zdo.Set(WaveKey, 0);
        zdo.Set(WaveAtKey, now);
        zdo.Set(LeftKey, 0);
        zdo.Set(SpawnedKey, 0);
        zdo.Set(KilledKey, 0);
        zdo.Set(LowKey, 1f);
        zdo.Set(OnKey, 1);
        live.Remove(totem);
        next = 0f;
        Tell(totem, eye != null ? News.EyeOut : News.Started, Planned(zdo.GetInt(ExtraKey)));
        Automation.Soon(Automation.JobDefend);
    }

    internal static Vector3? NearestRaider(Vector3 at)
    {
        Vector3? best = null;
        float nearest = 30f * 30f;
        foreach (MonsterAI ai in raiders.Keys)
        {
            if (ai == null) continue;
            float d = (ai.transform.position - at).sqrMagnitude;
            if (d >= nearest) continue;
            nearest = d;
            best = ai.transform.position + Vector3.up;
        }

        return best;
    }

    /// <summary>Players who protect it: around the eye when it is out, else in the base.</summary>
    private static int Defenders(OverseerTotem totem)
    {
        return EyeSpot(totem) is { } eye ? Around(totem, eye.at, EyeArea) : Home(totem);
    }

    private static int Around(OverseerTotem totem, Vector3 at, float reach)
    {
        int n = 0;
        Access.Guard guard = Access.GuardAt(totem.transform.position);
        foreach (Player p in Player.s_players)
        {
            if (p != null && !p.IsDead() && guard.Lets(p.GetPlayerID()) && OverseerTotem.FlatSqr(p.transform.position, at) < reach * reach) n++;
        }

        return n;
    }

    private static Player? PlayerOf(long sender)
    {
        foreach (Player p in Player.s_players)
        {
            if (p != null && p.m_nview.Live() && p.m_nview.GetZDO().GetOwner() == sender) return p;
        }

        return null;
    }

    /// <summary>More players at home, more monsters.</summary>
    private static int Extra(OverseerTotem totem) => Mathf.Clamp(Home(totem) - 1, 0, MostExtra);

    /// <summary>Players in the base, alive and with access to it.</summary>
    internal static int Home(OverseerTotem totem)
    {
        int n = 0;
        Access.Guard guard = Access.GuardAt(totem.transform.position);
        foreach (Player p in Player.s_players)
        {
            if (p != null && !p.IsDead() && totem.Contains(p.transform.position) && guard.Lets(p.GetPlayerID())) n++;
        }

        return n;
    }

    private static int Size(int wave, int extra) => 3 + wave + extra;

    private static int Planned(int extra)
    {
        int n = 0;
        for (int wave = 1; wave <= Waves; wave++) n += Size(wave, extra);
        return n;
    }

    // ---------------------------------------------------------------- while it is on

    /// <summary>Per frame: a time check. Once a second a number or two for each loaded Overseer.</summary>
    public static void Tick()
    {
        if (seek != null) Search();
        if (Time.time < next || (Registry.Totems.Count == 0 && raiders.Count == 0) || !Diagnostics.QuietFrame.Ready(ref wait)) return;
        next = Time.time + 1f;
        Guarded = false;
        bool ours = false;
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !Running(totem)) continue;
            Guarded = true;
            if (EyeSpot(totem) != null) FlyingEye.Launch(totem);
            if (!totem.NView.IsOwner()) continue;
            ours = true;
            Step(totem);
        }

        if (!ours && live.Count > 0) live.Clear();
        if (raiders.Count > 0) SendHome();
    }

    /// <summary>A raid is on at some loaded base, so hits on the Overseer are looked at.</summary>
    internal static bool Guarded { get; private set; }

    private static void Step(OverseerTotem totem)
    {
        if (!live.TryGetValue(totem, out Live? l)) live[totem] = l = new Live();
        ZDO zdo = totem.NView.GetZDO();
        int id = zdo.GetInt(IdKey);
        long now = Now;
        // The world's time can jump, as when everybody sleeps through the night. The raid goes on where it was.
        long jump = l.ClockAt < 0f ? 0L : now - l.Clock - (long)(Time.time - l.ClockAt);
        if (jump is > 10L or < -10L)
        {
            zdo.Set(StartKey, zdo.GetLong(StartKey) + jump);
            zdo.Set(WaveAtKey, zdo.GetLong(WaveAtKey) + jump);
        }

        l.Clock = now;
        l.ClockAt = Time.time;
        long ran = now - zdo.GetLong(StartKey);

        // Nobody has to die for it, but somebody has to stay: a raid everybody ran from gives nothing.
        if (Defenders(totem) > 0) l.Away = -1f;
        else if (l.Away < 0f) l.Away = Time.time;
        else if (Time.time - l.Away > AwaySeconds)
        {
            End(totem, News.Left, 0);
            return;
        }

        // Its time ran out while nobody was near enough to have the base loaded.
        if (ran > LastSeconds + 30)
        {
            End(totem, News.Left, 0);
            return;
        }

        int wave = zdo.GetInt(WaveKey), left = zdo.GetInt(LeftKey), extra = zdo.GetInt(ExtraKey), alive = 0;
        foreach (KeyValuePair<MonsterAI, Raid> kv in raiders)
        {
            // One that takes its time to die isn't counted yet, so it isn't over yet either.
            if (kv.Value.Id == id && kv.Key != null && kv.Key.m_character != null && !kv.Value.Beaten) alive++;
        }

        if (ran < 0 || ran > LastSeconds || zdo.GetInt(KilledKey) >= Planned(extra))
        {
            Win(totem);
        }
        else if (left > 0)
        {
            l.Clear = -1f;
            if (alive >= MostAtOnce) return;
            if (Spawn(totem, l, id, zdo.GetInt(LevelKey), wave, left))
            {
                zdo.Set(LeftKey, left - 1);
                zdo.Set(SpawnedKey, zdo.GetInt(SpawnedKey) + 1);
            }
            else if (l.Fails > 40)
            {
                Win(totem); // nowhere for them to come from: what was beaten counts
            }
        }
        else if (wave < Waves)
        {
            if (wave > 0 && alive > 1 && now - zdo.GetLong(WaveAtKey) < WaveSeconds) return;
            if (wave == 0 && ran < HeadStart && EyeSpot(totem) is { } eye && Around(totem, eye.at, AtEye) == 0) return;
            l.Angle = Random.Range(0f, 360f);
            l.Fails = 0;
            zdo.Set(WaveKey, wave + 1);
            zdo.Set(WaveAtKey, now);
            zdo.Set(LeftKey, Size(wave + 1, extra));
            Tell(totem, News.Wave, wave + 1);
        }
        else if (alive > 0)
        {
            l.Clear = -1f;
        }
        else if (l.Clear < 0f)
        {
            l.Clear = Time.time; // the last kills may still be on their way from another player's PC
        }
        else if (Time.time - l.Clear > ClearSeconds)
        {
            Win(totem);
        }
    }

    private static void Win(OverseerTotem totem)
    {
        ZDO zdo = totem.NView.GetZDO();
        float beaten = Mathf.Clamp01(zdo.GetInt(KilledKey) / (float)Planned(zdo.GetInt(ExtraKey)));
        float whole = Mathf.Clamp01(zdo.GetFloat(LowKey, 1f));
        float pay = Mathf.Round(Pays(zdo.GetInt(LevelKey)) * beaten * (0.5f + 0.5f * whole));
        End(totem, News.Won, (int)pay, Mathf.RoundToInt(beaten * 100f));
        totem.Earn(pay);
        Greylings.React(totem, Gesture.Cheer, totem.transform.position);
    }

    private static void End(OverseerTotem totem, News what, int a, int b = 0)
    {
        totem.NView.GetZDO().Set(OnKey, 0); // before anything else: it is only ever paid once
        live.Remove(totem);
        next = 0f;
        totem.RefreshHover();
        Tell(totem, what, a, b);
        if (what != News.Fell) Automation.Soon(Automation.JobRepair);
    }

    /// <summary>
    /// Damage to a piece while a raid is on, on the PC that runs it. False: it was the Overseer's last, and it doesn't break.
    /// </summary>
    internal static bool Hit(WearNTear body, float damage)
    {
        if (body.GetComponent<OverseerTotem>() is not { } totem || !Running(totem) || !totem.NView.IsOwner()) return true;
        ZDO zdo = totem.NView.GetZDO();
        float after = zdo.GetFloat(ZDOVars.s_health, body.m_health) - damage;
        if (after > 0f)
        {
            float share = after / Mathf.Max(1f, body.m_health);
            if (share < zdo.GetFloat(LowKey, 1f)) zdo.Set(LowKey, share); // repairing it doesn't undo this
            return true;
        }

        float minutes = Mathf.Max(0f, Rules.Raids.DownMinutes);
        zdo.Set(DownKey, Now + (long)(minutes * 60f));
        float health = body.m_health * 0.25f;
        zdo.Set(ZDOVars.s_health, health);
        totem.NView.InvokeRPC(ZNetView.Everybody, "RPC_HealthChanged", health);
        End(totem, News.Fell, Mathf.CeilToInt(minutes));
        return false;
    }

    // ---------------------------------------------------------------- telling everyone

    internal static void Tell(OverseerTotem totem, News what, int a, int b = 0) =>
        totem.NView.InvokeRPC(ZNetView.Everybody, "RPC_OverseerNews", (int)what, a, b);

    private static float Hearing(OverseerTotem totem) => Mathf.Max(totem.Radius + 30f, EyeFarthest + EyeArea);

    internal static void Hear(OverseerTotem totem, long sender, int what, int a, int b)
    {
        Player player = Player.m_localPlayer;
        if (!totem.Valid || player == null || sender != totem.NView.GetZDO().GetOwner() ||
            OverseerTotem.FlatSqr(player.transform.position, totem.transform.position) > Hearing(totem) * Hearing(totem)) return;
        next = 0f; // monsters of a raid that ended go now
        string text = (News)what switch
        {
            News.Started => Text.T("raid_favour_started", a),
            News.Wave => Text.T("raid_favour_wave", a, Waves),
            News.Won => Text.T("raid_favour_won", a, b),
            News.Fell => Text.T("raid_favour_fell", a),
            News.Left => Text.T("raid_favour_left"),
            News.EyeOut => Text.T("raid_favour_eye", a),
            News.GameRaid => Text.T("raid_favour_game", a),
            _ => ""
        };
        if ((News)what == News.EyeOut && EyeSpot(totem) is { } eye) Defence.Ping(eye.at, Text.T("raid_favour_eye_pin"));
        if (text.Length > 0 && Notes.Shows((News)what != News.Wave)) Text.Center(player, text);
    }
}

[HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.Awake))]
internal static class RaiderLoaded
{
    private static void Postfix(MonsterAI __instance) => CalledRaid.Loaded(__instance);
}

[HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateTarget))]
internal static class RaiderAims
{
    private static void Postfix(MonsterAI __instance)
    {
        if (CalledRaid.AnyRaiders) CalledRaid.Aim(__instance);
    }
}

/// <summary>An Overseer that falls in a called raid stays standing, with its favour. One flag to look at the rest of the time.</summary>
[HarmonyPatch(typeof(WearNTear), nameof(WearNTear.ApplyDamage))]
internal static class OverseerFalls
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(WearNTear __instance, float damage, ref bool __result)
    {
        if (!CalledRaid.Guarded || CalledRaid.Hit(__instance, damage)) return true;
        __result = true;
        return false;
    }
}
