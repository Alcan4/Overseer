using Overseer.Base;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>The minions of the base around a place, by their place in its crew, as the guild needs them.</summary>
internal static class Minions
{
    /// <summary>There are minions at all. Without them the guild has only its own four.</summary>
    public static bool On => Overseer.automation.Value;

    private static OverseerTotem? Totem(Vector3 at) => OverseerTotem.Find(at) is { } totem && totem != null && totem.Contains(at) ? totem : null;

    private static bool Has(Vector3 at, int place, out OverseerTotem totem)
    {
        totem = Totem(at)!;
        return totem != null && place >= 0 && place < Greylings.Crew(totem);
    }

    /// <summary>How many the base has; 0 outside of one.</summary>
    public static int Count(Vector3 at) => Totem(at) is { } totem ? Mathf.Clamp(Greylings.Crew(totem), 0, GuildState.Most) : 0;

    public static string Name(Vector3 at, int place) => Has(at, place, out OverseerTotem totem) ? MinionNames.Of(totem, place) : "";

    /// <summary>What it does best in the base; -1 for nothing in particular.</summary>
    public static int Trade(Vector3 at, int place) => Has(at, place, out OverseerTotem totem) ? Trades.Trade(totem, place) : -1;

    /// <summary>By the world's clock, 0 when it is at home.</summary>
    public static double AwayUntil(Vector3 at, int place) => Has(at, place, out OverseerTotem totem) ? Base.Away.Until(totem, place) : 0.0;

    /// <summary>Takes it off work until then, or puts it back with a time that is over. False when there is no such minion just now.</summary>
    public static bool Away(Vector3 at, int place, double until, string why)
    {
        if (!Has(at, place, out OverseerTotem totem)) return false;
        Base.Away.Set(totem, place, until, why);
        return true;
    }

    /// <summary>The minion itself while it can be seen.</summary>
    public static GameObject? Figure(Vector3 at, int place) => Has(at, place, out OverseerTotem totem) && GreylingHelper.Find(totem, place) is { } it ? it.gameObject : null;

    /// <summary>How good it is at adventuring, 0 to 100, as its base remembers it. 0 while minions don't learn.</summary>
    public static float Skill(Vector3 at, int place) => Has(at, place, out OverseerTotem totem) ? Adventures.Of(totem, place) : 0f;

    /// <summary>It only ever goes up. False when there is no such minion just now, or minions don't learn.</summary>
    public static bool Learned(Vector3 at, int place, float now)
    {
        if (!Trades.On || !Has(at, place, out OverseerTotem totem)) return false;
        Adventures.Set(totem, place, now);
        return true;
    }
}
