using UnityEngine;

namespace Overseer.Base;

/// <summary>Where the eye that they go for flies to, and who looks after it.</summary>
internal static partial class CalledRaid
{
    private const float EyeNearest = 18f, EyeFarthest = 62f, EyeArea = 45f;
    private const int EyeTries = 60, EyePathTries = 4;

    /// <summary>Looking for a place for the eye: a few cheap looks a frame, and for one that fits up to six seconds for the game to
    /// work out the ways there.</summary>
    private sealed class Seek
    {
        public OverseerTotem At = null!;
        public Vector3? Spot;
        public float Until, Again;
        public int Stage, Tries, Paths;
    }

    private static Seek? seek;

    private static void Search()
    {
        Seek s = seek!;
        OverseerTotem totem = s.At;
        if (totem == null || !totem.Valid || !totem.NView.IsOwner())
        {
            seek = null; // nothing has begun yet, so nothing is lost
            return;
        }

        if (s.Spot is { } spot)
        {
            if (Time.time < s.Again) return;
            s.Again = Time.time + 0.25f;
            if (Reachable(spot))
            {
                seek = null;
                Begin(totem, s.Stage, spot + Vector3.up * FlyingEye.Hover);
            }
            else if (Time.time > s.Until)
            {
                s.Spot = null;
                s.Paths++;
            }

            return;
        }

        for (int i = 0; i < 2 && s.Spot == null; i++)
        {
            if (s.Tries++ >= EyeTries || s.Paths >= EyePathTries)
            {
                seek = null;
                Begin(totem, s.Stage, null); // no such place around here: the eye stays on its staff and is defended there
                return;
            }

            // Close by first, further out the longer nothing fits.
            float reach = Mathf.Lerp(EyeNearest, EyeFarthest, s.Tries / (float)EyeTries);
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector3 p = totem.transform.position + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * reach;
            if (!Fits(totem, ref p)) continue;
            s.Spot = p;
            s.Until = Time.time + 6f;
            s.Again = 0f;
        }
    }

    /// <summary>Open, dry, fairly level ground, off every base and off wards this Overseer may not use, with dry land all the way.</summary>
    private static bool Fits(OverseerTotem totem, ref Vector3 p)
    {
        Vector3 from = totem.transform.position;
        float dry = ZoneSystem.instance.m_waterLevel + 0.5f;
        if (!ZNetScene.InActiveArea(p, ZoneSystem.GetZone(ZNet.instance.GetReferencePosition())) ||
            !ZoneSystem.instance.GetGroundHeight(p, out float ground) || ground < dry || Mathf.Abs(ground - from.y) > 15f) return false;
        p.y = ground;
        if (EffectArea.IsPointInsideArea(p, EffectArea.Type.PlayerBase) != null || !Access.May(totem, p)) return false;
        foreach (OverseerTotem other in Registry.Totems)
        {
            if (other != null && other != totem && other.Valid && other.Contains(p)) return false;
        }

        if (!ZoneSystem.instance.GetSolidHeight(p, out float solid) || solid > ground + 0.3f ||
            Physics.CheckSphere(p + Vector3.up * 2.6f, 2f, Solid)) return false;
        for (int i = 0; i < 4; i++)
        {
            Vector3 side = p + Quaternion.Euler(0f, 90f * i, 0f) * Vector3.forward * 3f;
            if (!ZoneSystem.instance.GetGroundHeight(side, out float h) || Mathf.Abs(h - ground) > 2f) return false;
        }

        float far = Mathf.Sqrt(OverseerTotem.FlatSqr(from, p));
        for (float d = 6f; d < far; d += 6f)
        {
            if (!ZoneSystem.instance.GetGroundHeight(Vector3.Lerp(from, p, d / far), out float h) || h < dry - 1f) return false;
        }

        return true;
    }

    private static int solid;
    private static int Solid => solid != 0 ? solid : solid = LayerMask.GetMask("piece", "Default", "static_solid", "Default_small");

    /// <summary>Monsters can walk there from at least two sides.</summary>
    private static bool Reachable(Vector3 spot)
    {
        int ways = 0;
        for (int i = 0; i < 4; i++)
        {
            Vector3 from = spot + Quaternion.Euler(0f, 90f * i + 45f, 0f) * Vector3.forward * 20f;
            if (ZoneSystem.instance.GetGroundHeight(from, out float h)) from.y = h;
            if (Pathfinding.instance.HavePath(from, spot, Pathfinding.AgentType.Humanoid)) ways++;
        }

        return ways >= 2;
    }

    /// <summary>Where the eye is in a raid that has it out, and when it left; null when it belongs on its staff.</summary>
    internal static (Vector3 at, long left)? EyeSpot(OverseerTotem totem)
    {
        if (!Running(totem)) return null;
        ZDO zdo = totem.NView.GetZDO();
        return zdo.GetInt(EyeKey) == 0 ? null : (zdo.GetVec3(EyeAtKey, totem.transform.position), zdo.GetLong(EyeLeftKey));
    }
}
