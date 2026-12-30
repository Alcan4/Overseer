using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// One Overseer per base: the build ghost turns red within the range another Overseer can grow to, so a base can't be
/// covered by several cheap Overseers instead of upgrading one, and two never grow into each other's middle.
/// </summary>
[HarmonyPatch(typeof(Player), nameof(Player.UpdatePlacementGhost))]
internal static class OneOverseerPerBase
{
    private static void Postfix(Player __instance)
    {
        GameObject? ghost = __instance.m_placementGhost;
        if (ghost == null || __instance.m_placementStatus != Player.PlacementStatus.Valid || ghost.GetComponent<OverseerTotem>() == null)
        {
            return;
        }

        if (Neighbours.Block(ghost.transform.position))
        {
            __instance.m_placementStatus = Player.PlacementStatus.Invalid;
            __instance.SetPlacementGhostValid(false);
        }
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
internal static class OneOverseerPerBaseMessage
{
    private static bool Prefix(Player __instance, Piece piece, ref bool __result)
    {
        if (piece == null || piece.GetComponent<OverseerTotem>() == null || __instance.m_placementGhost == null ||
            !Neighbours.Block(__instance.m_placementGhost.transform.position, true))
        {
            return true;
        }

        Text.Center(__instance, Text.T("place_blocked", Tiers.MaxRadius.ToString("0")));
        __result = false;
        return false;
    }
}

/// <summary>
/// The Overseers around the place where one is being built. This PC only knows what lies near it or where it has been, and
/// how far "near" goes is a graphics setting, so the server is asked too. Only while somebody holds an Overseer to build.
/// </summary>
internal static class Neighbours
{
    private const string AskRpc = "Overseer_AskNear", NearRpc = "Overseer_Near";
    private const float Zone = 64f, Moved = 16f, LookSeconds = 2f;
    private const float BuildReach = 100f; // nobody builds further from where they stand than this
    private const int Most = 64;

    private static readonly int PrefabHash = TotemPrefab.PrefabName.GetStableHashCode();
    private static readonly List<ZDO> around = new();
    private static readonly List<Vector3> seen = new(), told = new();
    private static Vector3 lookedAt;
    private static float lookAgain;

    /// <summary>A new world.</summary>
    internal static void Meet(ZRoutedRpc rpc)
    {
        seen.Clear();
        told.Clear();
        lookAgain = 0f;
        rpc.Register<Vector3>(AskRpc, Ask);
        rpc.Register<ZPackage>(NearRpc, Near);
    }

    /// <summary>
    /// A new Overseer may not be built here: another one stands so close that one of them would be inside the other's base
    /// once that has every extension. With <paramref name="now"/> the world is looked at again, for the moment of building.
    /// </summary>
    internal static bool Block(Vector3 point, bool now = false)
    {
        if (!Overseer.onePerBase.Value || ZDOMan.instance == null || ZNet.instance == null) return false;
        bool due = Time.time >= lookAgain || OverseerTotem.FlatSqr(point, lookedAt) > Moved * Moved;
        if (due || now) Find(point, Tiers.MaxRadius + Moved, seen);
        if (due)
        {
            lookAgain = Time.time + LookSeconds;
            lookedAt = point;
            if (!ZNet.instance.IsServer()) ZRoutedRpc.instance.InvokeRoutedRPC(AskRpc, point); // goes to the server
        }

        return Close(seen, point) || Close(told, point);
    }

    private static bool Close(List<Vector3> all, Vector3 point)
    {
        float reach = Tiers.MaxRadius;
        foreach (Vector3 at in all)
        {
            if (at.y > OverseerTotem.Indoors == point.y > OverseerTotem.Indoors && OverseerTotem.FlatSqr(at, point) < reach * reach) return true;
        }

        return false;
    }

    /// <summary>Everything this PC knows of around the point, loaded or not.</summary>
    private static void Find(Vector3 point, float reach, List<Vector3> found)
    {
        found.Clear();
        around.Clear();
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(point), new SimulationDistance(Mathf.CeilToInt(reach / Zone), 0, true), around);
        foreach (ZDO zdo in around)
        {
            if (zdo.GetPrefab() != PrefabHash) continue;
            Vector3 at = zdo.GetPosition();
            if (OverseerTotem.FlatSqr(at, point) < reach * reach) found.Add(at);
        }

        around.Clear();
    }

    /// <summary>On the server. Only for places near the player who asks, so nobody can search the world for bases with it.</summary>
    private static void Ask(long sender, Vector3 point)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNet.instance.GetPeer(sender) is not { } peer ||
            OverseerTotem.FlatSqr(peer.m_refPos, point) > BuildReach * BuildReach) return;
        var near = new List<Vector3>();
        Find(point, Tiers.MaxRadius + Moved, near);
        int count = Mathf.Min(near.Count, Most);
        var pkg = new ZPackage();
        pkg.Write(count);
        for (int i = 0; i < count; i++) pkg.Write(near[i]);
        ZRoutedRpc.instance.InvokeRoutedRPC(sender, NearRpc, pkg);
    }

    private static void Near(long sender, ZPackage pkg)
    {
        if (ZRoutedRpc.instance == null || sender != ZRoutedRpc.instance.GetServerPeerID()) return;
        told.Clear();
        int count = Mathf.Min(pkg.ReadInt(), Most);
        for (int i = 0; i < count; i++) told.Add(pkg.ReadVector3());
    }
}

/// <summary>Here, as a dedicated server has no player and so none of the mod's own rounds.</summary>
[HarmonyPatch(typeof(Game), nameof(Game.Start))]
internal static class NeighboursOnStart
{
    private static void Postfix()
    {
        if (ZRoutedRpc.instance != null) Neighbours.Meet(ZRoutedRpc.instance);
    }
}
