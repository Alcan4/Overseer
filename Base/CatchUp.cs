using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Catching up after the base was unloaded. The game's smelters work off the time they were away in one go when the
/// base loads (up to an hour). With smelting automation on, the Overseer takes that time over instead and hands it back
/// in pieces, loading ore, wood and fuel from the chests between pieces and carrying the output in, so kilns, smelters
/// and chests keep each other going as if someone had been home. Kilns go first, so their coal is there for the
/// smelters. The base's minions could only have carried so much in that time, so it stops there. Spread over frames with a small time
/// budget, so loading in doesn't stutter.
/// </summary>
internal static class CatchUp
{
    private const float MaxBank = 3600f; // the game's own limit
    private const float MinAway = 60f;
    private const double BudgetMs = 1.0;

    private static readonly Dictionary<Smelter, float> bank = new();
    private static readonly List<Smelter> order = new();
    private static readonly Stopwatch watch = new();
    internal static bool Running;

    /// <summary>Some machine still has time to catch up with.</summary>
    internal static bool Busy => order.Count > 0;

    /// <summary>Seconds that went by without anything made, for want of a roof, fuel or a way out for the smoke. For the tests.</summary>
    internal static float Lost;

    private static readonly EffectList none = new();

    // How many of the trips that a base's minions had time for while it was away are used up.
    private const float TripSeconds = 12f;
    private static readonly Dictionary<OverseerTotem, float> trips = new();

    private static void Walked(OverseerTotem totem)
    {
        trips.TryGetValue(totem, out float used);
        trips[totem] = used + 1f;
    }

    /// <summary>Time this machine was away and hasn't worked off yet is kept here: only this PC has it.</summary>
    internal static bool Holds(Smelter s) => bank.ContainsKey(s);

    private static OverseerTotem? TotemFor(Smelter s)
    {
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem != null && totem.Keeps(s.transform.position) && Automation.Runs(totem, Automation.JobSmelt) &&
                Tiers.Has(totem.Tier, Tiers.LevelOf(s.gameObject)) && Access.May(totem, s.transform.position))
            {
                return totem;
            }
        }

        return null;
    }

    /// <summary>Before a smelter works off its time away: take that time over if this base automates smelting.</summary>
    internal static void Claim(Smelter s)
    {
        if (Running || !Overseer.catchUp.Value || !Overseer.modEnabled.Value || !s.m_nview.Live() || !s.m_nview.IsOwner())
        {
            return;
        }

        ZDO zdo = s.m_nview.GetZDO();
        long now = ZNet.instance.GetTime().Ticks;
        float away = (float)((now - zdo.GetLong(ZDOVars.s_startTime, now)) / 1e7);
        // While the base is still loading, its Overseer may not be there yet: the time is kept until it is known.
        if (away < MinAway || (TotemFor(s) == null && Loaded(s)))
        {
            return;
        }

        longest = Mathf.Max(longest, Mathf.Min(MaxBank, away));
        float had = bank.TryGetValue(s, out float b) ? b : 0f;
        bank[s] = Mathf.Min(MaxBank, had + away + s.GetAccumulator());
        if (had <= 0f)
        {
            order.Add(s);
        }

        zdo.Set(ZDOVars.s_startTime, now);
        s.SetAccumulator(0f);
    }

    /// <summary>Per frame: a few catch-up steps, within the time budget.</summary>
    public static void Tick()
    {
        if (order.Count == 0 || !Access.Ready || !Settled() || Effects.Now)
        {
            return;
        }

        watch.Restart();
        while (order.Count > 0 && watch.Elapsed.TotalMilliseconds < BudgetMs)
        {
            // The one it is at, else kilns first: their coal is what the smelters burn.
            int pick = doing is null ? order.FindIndex(k => k != null && Automation.MakesCoal(k)) : order.IndexOf(doing);
            if (pick < 0)
            {
                doing = null;
                pick = 0;
            }

            Smelter s = order[pick];
            if (!Step(s))
            {
                order.RemoveAt(pick);
                if (s is not null) bank.Remove(s);
            }
        }

        if (order.Count > 0) return;
        trips.Clear();
        longest = 0f;
        started = -1f;
    }

    private static float longest; // the time away
    private static float started = -1f, nextLook, readyAt;
    private const float LongestLoad = 30f, Settle = 3f;

    private static int askedAt = -1;
    private static readonly Dictionary<Vector2s, bool> ready = new(); // by zone, for this frame

    /// <summary>
    /// The game goes through everything around for this, a third of a millisecond, and the answer is the same for a whole zone. All
    /// machines of a base may ask in one frame.
    /// </summary>
    private static bool Loaded(Smelter s)
    {
        if (ZNetScene.instance == null) return true;
        if (askedAt != Time.frameCount)
        {
            askedAt = Time.frameCount;
            ready.Clear();
        }

        Vector3 at = s.transform.position;
        Vector2s zone = ZoneSystem.GetZone(at);
        if (!ready.TryGetValue(zone, out bool there)) ready[zone] = there = ZNetScene.instance.IsAreaReady(at);
        return there;
    }

    /// <summary>
    /// Everything around has loaded, and a moment has passed for it to get its owner: the Overseer, the chests with the ore and the fuel, and the other machines.
    /// Looked at once a second, and only while something waits to catch up.
    /// </summary>
    private static bool Settled()
    {
        float now = Time.time;
        if (started < 0f)
        {
            started = now;
            nextLook = 0f;
            readyAt = float.MaxValue;
        }

        if (now >= readyAt || now > started + LongestLoad) return true;
        if (readyAt < float.MaxValue || now < nextLook) return false;
        nextLook = now + 1f;
        Smelter? any = order.Find(s => s != null);
        if (any == null || Loaded(any)) readyAt = now + Settle;
        return false;
    }

    private static float Trips(OverseerTotem totem) => (Enclosure.Shut(totem) ? 0 : Greylings.Home(totem)) * longest / TripSeconds;

    // One machine at a time: loaded, then its time in pieces, then its output is carried in. Each of those can wait for the next frame.
    private static Smelter? doing;
    private static float todo;

    /// <summary>One piece of catch-up for one machine. False when it is done.</summary>
    private static bool Step(Smelter s)
    {
        if (s == null || !s.m_nview.Live() || !s.m_nview.IsOwner() || !bank.TryGetValue(s, out float left) || left < 1f && doing is null)
        {
            doing = null;
            return false;
        }

        OverseerTotem? totem = TotemFor(s);
        if (totem == null || Enclosure.Marked(s) || doing is null && (trips.TryGetValue(totem, out float used) && used >= Trips(totem) || Trips(totem) <= 0f))
        {
            // No longer automated, out of favour, or more than the minions could have carried, or they can't get there: the game works off the rest itself.
            doing = null;
            s.SetAccumulator(Mathf.Min(MaxBank, s.GetAccumulator() + left));
            return false;
        }

        if (doing is null) return Load(totem, s, left);
        if (todo > 0f)
        {
            Work(totem, s, left);
            return true;
        }

        doing = null;
        bool collect = Automation.Runs(totem, Automation.JobCollect) && s.m_outputPoint != null;
        if (collect || !s.m_spawnStack) Quietly(s, false);
        if (collect)
        {
            Walked(totem);
            Automation.Sweep(totem, new List<(Vector3, HashSet<string>)> { (s.m_outputPoint!.position, Automation.MakesOf(s)) });
        }

        return left >= 1f;
    }

    /// <summary>
    /// Lets the machine work, or put out what it made. What it made comes as one stack and without the puff and the sound for each piece:
    /// making those things is most of the work, and nobody was there to see it.
    /// </summary>
    private static void Quietly(Smelter s, bool work)
    {
        EffectList effects = s.m_produceEffects;
        bool stack = s.m_spawnStack;
        s.m_produceEffects = none;
        s.m_spawnStack = true;
        Running = true;
        try
        {
            if (work) s.UpdateSmelter();
            else s.SpawnProcessed();
        }
        finally
        {
            Running = false;
            s.m_spawnStack = stack;
            s.m_produceEffects = effects;
        }
    }

    /// <summary>Fills it up. False when there is nothing left for it to work on.</summary>
    private static bool Load(OverseerTotem totem, Smelter s, float left)
    {
        int before = Kiln.Queued(s);
        Effects.Off = true;
        try
        {
            if (Automation.FuelMade(s) is { } fuel)
            {
                Automation.LoadKiln(totem, s, fuel);
                if (Automation.Mixed(s)) Automation.LoadSmelter(totem, s);
            }
            else
            {
                Automation.LoadSmelter(totem, s);
            }
        }
        finally
        {
            Effects.Off = false;
        }

        int queued = Kiln.Queued(s);
        if (queued > before) Walked(totem);
        if (queued <= 0 || (s.m_maxFuel > 0 && s.GetFuel() <= 0f)) return false;

        float power = s.m_windmill != null ? Mathf.Max(0.1f, s.m_windmill.GetPowerOutput()) : 1f;
        float chunk = Mathf.Min(left, queued * s.m_secPerProduct / power);
        if (s.m_maxFuel > 0 && s.m_fuelPerProduct > 0)
        {
            chunk = Mathf.Min(chunk, s.GetFuel() / s.m_fuelPerProduct * s.m_secPerProduct / power);
        }

        s.UpdateRoof();
        Smoke(s);
        doing = s;
        todo = Mathf.Max(1f, Mathf.Ceil(chunk));
        return true;
    }

    /// <summary>
    /// Whether the smoke gets out. The game goes by the last puff, and on a machine that has just loaded there was none yet: that counts as
    /// blocked, although nothing is in the way. After a puff something may be: the puff itself. So it takes both.
    /// </summary>
    private static void Smoke(Smelter s)
    {
        SmokeSpawner smoke = s.m_smokeSpawner;
        s.m_blockedSmoke = smoke != null && smoke.IsBlocked() && smoke.TestBlocked();
        if (smoke != null && !s.m_blockedSmoke) smoke.m_lastSpawnTime = Time.time;
    }

    /// <summary>
    /// Up to the next thing it makes. The game goes second by second, writing down fuel and progress each time; here all but the last of them
    /// go at once, and that last one is the game's own.
    /// </summary>
    private static void Work(OverseerTotem totem, Smelter s, float left)
    {
        if (!s.IsActive() || s.m_secPerProduct <= 0f)
        {
            Lost += todo;
            bank[s] = left - todo; // no roof, no way out for the smoke or no fuel: the time goes by without anything made
            todo = 0f;
            return;
        }

        float power = s.m_windmill != null ? s.m_windmill.GetPowerOutput() : 1f, baked = s.GetBakeTimer(), piece = todo;
        if (power > 0f) piece = Mathf.Min(piece, Mathf.Ceil((s.m_secPerProduct - baked) / power));
        float burns = s.m_maxFuel > 0 ? power * s.m_fuelPerProduct / s.m_secPerProduct : 0f, fuel = burns > 0f ? s.GetFuel() : 0f;
        if (burns > 0f) piece = Mathf.Min(piece, Mathf.Ceil(fuel / burns));
        piece = Mathf.Max(1f, piece);
        if (piece > 1f)
        {
            s.SetBakeTimer(baked + (piece - 1f) * power);
            if (burns > 0f) s.SetFuel(Mathf.Max(0.0001f, fuel - (piece - 1f) * burns));
        }

        todo -= piece;
        bank[s] = left - piece;
        int queued = Kiln.Queued(s);
        s.SetAccumulator(Mathf.Min(MaxBank, s.GetAccumulator() + 1f));
        Quietly(s, true);
        Automation.Done(totem)[Automation.JobSmelt] += Mathf.Max(0, queued - Kiln.Queued(s));
    }
}

[HarmonyPatch(typeof(Smelter), nameof(Smelter.UpdateSmelter))]
internal static class CatchUpClaim
{
    private static void Prefix(Smelter __instance) => CatchUp.Claim(__instance);
}
