using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The Frost Heart keeps the Deep North's snow off the base: inside its range, buildings don't gather snow, as under a
/// shield generator, and snow already on them is cleared a little at a time. Free once the Frost Heart is built, like
/// the Wisp Beacon's mist clearing.
/// </summary>
internal static class SnowShield
{
    private const double BudgetMs = 0.3;
    private static readonly List<(Vector3 at, float r2)> covered = new();
    private static int coveredVersion = -1;
    private static int coveredConfig = -1;
    private static bool sweep;
    private static int seenPieces;
    private static int cursor;
    private static readonly Stopwatch watch = new();

    /// <summary>Is this point inside a base with a Frost Heart? The list is rebuilt only when an Overseer or extension
    /// loads, unloads or a setting changes; otherwise a few distance checks.</summary>
    public static bool Covers(Vector3 p)
    {
        if (!Any())
        {
            return false;
        }

        for (int i = 0; i < covered.Count; i++)
        {
            float dx = p.x - covered[i].at.x, dz = p.z - covered[i].at.z;
            if (dx * dx + dz * dz <= covered[i].r2)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>There is a shielded area at all.</summary>
    internal static bool Any()
    {
        if (!Overseer.featSnow.Value || !Overseer.modEnabled.Value)
        {
            return false;
        }

        if (coveredVersion != Registry.ExtensionVersion || coveredConfig != Overseer.ConfigVersion)
        {
            coveredVersion = Registry.ExtensionVersion;
            coveredConfig = Overseer.ConfigVersion;
            sweep = true;
            covered.Clear();
            foreach (OverseerTotem totem in Registry.Totems)
            {
                if (totem != null && totem.Valid && Tiers.Has(totem.Tier, Tiers.DeepNorth))
                {
                    float r = totem.Radius;
                    covered.Add((totem.transform.position, r * r));
                }
            }
        }

        return covered.Count > 0;
    }

    /// <summary>Per frame, but only does anything after something changed: the shielded area, or more pieces loaded in.
    /// New snow can't land inside, so snow already there only needs clearing once.</summary>
    public static void Tick()
    {
        Any(); // picks up a changed area (cheap when nothing changed)
        int pieces = WearNTear.s_allInstances.Count;
        if (pieces > seenPieces) sweep = true;
        seenPieces = pieces;
        if (cursor == 0 && !sweep)
        {
            return;
        }

        if (covered.Count == 0)
        {
            cursor = 0;
            sweep = false;
            return;
        }

        if (cursor == 0) sweep = false;
        watch.Restart();
        List<WearNTear> all = WearNTear.s_allInstances;
        while (cursor < all.Count && watch.Elapsed.TotalMilliseconds < BudgetMs)
        {
            WearNTear w = all[cursor++];
            if (w != null && w.m_snowBuildup > 0.01f && w.m_nview.Live() && w.m_nview.IsOwner() && Covers(w.transform.position))
            {
                w.ChangeSnow(-1f);
            }
        }

        if (cursor >= all.Count)
        {
            cursor = 0;
        }
    }
}

[HarmonyPatch(typeof(WearNTear), nameof(WearNTear.CanHaveSnow), typeof(bool), typeof(bool))]
internal static class SnowShieldPatch
{
    private static void Prefix(WearNTear __instance, ref bool isShielded)
    {
        if (!isShielded && SnowShield.Any() && SnowShield.Covers(__instance.transform.position))
        {
            isShielded = true;
        }
    }
}
