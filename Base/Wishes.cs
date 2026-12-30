using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Overseer.Base;

/// <summary>
/// When the Overseer wants something: after a random time either a request or a raid, never both at once. It is open for a
/// day, then gone, and the next one comes after another random time, whether anybody is there or not.
/// Only when the next one starts and what it asks for are kept on the Overseer. Everything after that, and whether it is a
/// request or a raid, follows from that one number, so every PC works out the same without the base being loaded.
/// </summary>
internal static class Wishes
{
    public const int None = 0, Request = 1, Raid = 2;
    private const float LookSeconds = 5f;

    private static readonly int AtKey = "overseer_wish_at".GetStableHashCode(); // when this one started, or the next one will
    private static float look;

    internal static long Now => ZNet.instance != null ? (long)ZNet.instance.GetTimeSeconds() : 0L;

    internal static long Day => EnvMan.instance != null ? EnvMan.instance.m_dayLengthSec : 1800L;

    // ---------------------------------------------------------------- the rhythm

    private static long Open => (long)(Mathf.Max(0.1f, Rules.Wishes.OpenDays) * Day);

    private static long Least => (long)(Rules.At(Rules.Wishes.WaitDays, 1) * Day);

    private static long Most => System.Math.Max(Least, (long)(Rules.At(Rules.Wishes.WaitDays, 2) * Day));

    private static long Between(long least, long most, float part) => least + (long)((most - least) * part);

    /// <summary>A number from 0 to 1 that looks random and is the same on every PC.</summary>
    internal static float Drawn(long at, uint what)
    {
        unchecked
        {
            ulong h = (ulong)at * 0x9E3779B97F4A7C15UL + what * 0xD1B54A32D192ED03UL;
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
            return ((h ^ (h >> 31)) >> 40) / (float)(1 << 24);
        }
    }

    /// <summary>The one that is open now, or else the next: those nobody answered are skipped.</summary>
    internal static long Current(long at, long now) => Roll(at, now, Open, Least, Most);

    internal static long Roll(long at, long now, long open, long least, long most)
    {
        for (int i = 0; i < 10000 && now >= at + open; i++) at += open + Between(least, most, Drawn(at, 1));
        return at;
    }

    internal static bool IsOpen(long at, long now) => at > 0L && now >= at && now < at + Open;

    /// <summary>Minutes until this one is gone.</summary>
    internal static int MinutesLeft(long at, long now) => (int)((at + Open - now + 59) / 60);

    /// <summary>A request or a raid: what was drawn, or the other when that can't be.</summary>
    internal static int Kind(long at, string item, int tier, Vector3 place)
    {
        if (!Tiers.Has(tier, 2)) return None;
        bool request = Requests.On && item.Length > 0 && Tiers.ItemFor(item) != null, raid = CalledRaid.CanCome(tier, place);
        if (request && raid) return Drawn(at, 2) < Rules.Wishes.RaidShare ? Raid : Request;
        return request ? Request : raid ? Raid : None;
    }

    // ---------------------------------------------------------------- one that is loaded

    /// <summary>It could want something here some time.</summary>
    internal static bool Any(OverseerTotem totem) => totem.Valid && Tiers.Has(totem.Tier, 2) && (Requests.On || CalledRaid.Offered(totem));

    /// <summary>What it wants now.</summary>
    internal static int Of(OverseerTotem totem)
    {
        long at = At(totem), now = Now;
        return !IsOpen(at, now) || CalledRaid.Running(totem) ? None : Kind(at, Requests.Item(totem), totem.Tier, totem.transform.position);
    }

    private static long At(OverseerTotem totem) => totem.Valid && Stored(totem.NView.GetZDO()) is > 0L and var at ? Current(at, Now) : 0L;

    internal static long Stored(ZDO zdo) => zdo.GetLong(AtKey);

    internal static int MinutesLeft(OverseerTotem totem) => MinutesLeft(At(totem), Now);

    /// <summary>
    /// Just built: it wants nothing for a day at least, so taking an Overseer down and building it again doesn't bring the next
    /// one closer.
    /// </summary>
    internal static void Built(OverseerTotem totem)
    {
        if (totem.Valid && totem.NView.IsOwner() && ZNet.instance != null && Stored(totem.NView.GetZDO()) == 0L) Draw(totem, true);
    }

    /// <summary>This one is done: draws when the next comes.</summary>
    internal static void Over(OverseerTotem totem) => Draw(totem, false);

    private static void Draw(OverseerTotem totem, bool fresh)
    {
        Requests.Choose(totem);
        Set(totem, System.Math.Max(1L, Now + System.Math.Max(fresh ? Day : 0L, Between(Least, Most, Random.value))));
    }

    private static void Set(OverseerTotem totem, long at)
    {
        totem.NView.GetZDO().Set(AtKey, at);
        totem.RefreshHover();
        Report.Calls.Share(totem);
    }

    /// <summary>Per frame: a time check. Every few seconds the PC that runs an Overseer looks at one number.</summary>
    public static void Tick()
    {
        if (Time.time < look) return;
        look = Time.time + LookSeconds;
        if (ZNet.instance == null || EnvMan.instance == null) return;
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid || !totem.NView.IsOwner() || !Tiers.Has(totem.Tier, 2)) continue;
            long stored = Stored(totem.NView.GetZDO()), now = Now;
            if (stored <= 0L)
            {
                Draw(totem, true); // from before there was a rhythm
                continue;
            }

            long at = Current(stored, now);
            long most = System.Math.Max(Day, Most);
            if (at - now > most) at = now + most; // the world's clock was turned back, or the rules changed
            bool waiting = at > now;
            // Not the same thing again after one that nobody brought, and something at last once the player knows anything.
            if (waiting && (at != stored || Tiers.ItemFor(Requests.Item(totem)) == null) && Requests.On && Requests.Choose(totem)) Set(totem, at);
            else if (at != stored) Set(totem, at);
        }
    }
}

/// <summary>Here, as a dedicated server has no player and so none of the mod's own rounds.</summary>
[HarmonyPatch(typeof(Game), nameof(Game.Start))]
internal static class WishesOnStart
{
    private static void Postfix()
    {
        CarriedItem.Learn();
        if (ZRoutedRpc.instance == null) return;
        Report.Calls.Meet(ZRoutedRpc.instance);
        Guild.Rescue.Listen();
    }
}
