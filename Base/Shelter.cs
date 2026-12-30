using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Whether it is dark or raining, and where minions with nothing to do sit: around the nearest burning fire, else under a
/// roof, else at the Overseer's feet. Looked at once a second and searched twice a minute, for all of them together.
/// </summary>
internal static class Shelter
{
    private const float Reach = 20f; // metres from the Overseer
    private const float SearchAgain = 30f;

    /// <summary>Where the minions of one base sit.</summary>
    private sealed class Spot
    {
        public float At;
        public bool Wet;
        public Vector3 Place;
        public float Ring;
    }

    private static readonly Dictionary<OverseerTotem, Spot> spots = new();
    private static float nextLook;
    private static bool dark, wet;
    private static int pieces;

    public static bool Dark
    {
        get
        {
            Look();
            return dark;
        }
    }

    public static bool Wet
    {
        get
        {
            Look();
            return wet;
        }
    }

    private static void Look()
    {
        if (Time.time < nextLook || EnvMan.instance == null)
        {
            return;
        }

        nextLook = Time.time + 1f;
        float day = EnvMan.instance.GetDayFraction();
        dark = day < 0.25f || day > 0.75f;
        wet = EnvMan.instance.GetCurrentEnvironment() is { m_isWet: true };
    }

    /// <summary>Where to sit down now: this far around <paramref name="centre"/>.</summary>
    public static void Find(OverseerTotem totem, out Vector3 centre, out float distance)
    {
        Look();
        if (Defence.UnderRaid(totem))
        {
            centre = totem.transform.position;
            distance = 1.4f;
            return;
        }

        if (!spots.TryGetValue(totem, out Spot? spot) || spot.Wet != wet || Time.time - spot.At > SearchAgain)
        {
            if (spot == null)
            {
                if (spots.Count >= 8) spots.Clear(); // bases left behind
                spots[totem] = spot = new Spot();
            }

            spot.Wet = wet;
            spot.At = Time.time;
            Search(totem, out spot.Place, out spot.Ring);
        }

        centre = spot.Place;
        distance = spot.Ring;
    }

    private static void Search(OverseerTotem totem, out Vector3 place, out float ring)
    {
        ring = 0f;
        Vector3 home = totem.transform.position;
        place = home;
        float best = Reach * Reach;
        foreach (Fireplace f in Registry.Fires)
        {
            if (f == null) continue;
            float d = (f.transform.position - home).sqrMagnitude;
            if (d >= best || Snapshot.IsTorch(f) || !f.IsBurning() || (wet && !Roofed(f.transform.position))) continue;
            best = d;
            place = f.transform.position;
            ring = 2.1f;
        }

        if (ring > 0f)
        {
            return;
        }

        ring = 1.8f;
        if (Roofed(home))
        {
            return;
        }

        // Chests usually stand indoors. A few of them will do.
        int tries = 6;
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || (c.transform.position - home).sqrMagnitude > Reach * Reach) continue;
            if (tries-- == 0) return;
            if (!Roofed(c.transform.position)) continue;
            place = c.transform.position;
            ring = 1.3f;
            return;
        }
    }

    internal static bool Roofed(Vector3 at)
    {
        if (pieces == 0) pieces = LayerMask.GetMask("piece", "static_solid");
        return Physics.Raycast(at + Vector3.up * 2f, Vector3.up, 25f, pieces, QueryTriggerInteraction.Ignore);
    }
}
