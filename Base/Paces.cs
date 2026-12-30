using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// How fast another mod wants a minion to work, such as slower without a home of its own. Only in memory, and only for a while: when nobody
/// says so again, it is back to normal.
/// </summary>
internal static class Paces
{
    private const float Lasts = 600f, Slowest = 0.25f, Fastest = 2f;

    private sealed class Crew
    {
        public readonly float[] Pace = new float[MinionNames.Most], Until = new float[MinionNames.Most];
    }

    private static readonly Dictionary<OverseerTotem, Crew> crews = new();

    /// <summary>1 is normal.</summary>
    public static float Of(OverseerTotem? totem, int place)
    {
        if (crews.Count == 0 || totem is null || place is < 0 or >= MinionNames.Most || !crews.TryGetValue(totem, out Crew? crew) || Time.time >= crew.Until[place]) return 1f;
        return crew.Pace[place];
    }

    public static void Set(OverseerTotem totem, int place, float pace)
    {
        if (place is < 0 or >= MinionNames.Most || float.IsNaN(pace)) return;
        if (!crews.TryGetValue(totem, out Crew? crew))
        {
            Registry.Forget(crews);
            crews[totem] = crew = new Crew();
        }

        crew.Pace[place] = Mathf.Clamp(pace, Slowest, Fastest);
        crew.Until[place] = Time.time + Lasts;
    }
}
