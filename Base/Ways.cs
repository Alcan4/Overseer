using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.AI;
#pragma warning disable CS0618 // the engine's search in steps is marked as experimental
using UnityEngine.Experimental.AI;

namespace Overseer.Base;

/// <summary>
/// Finds ways on the game's own map of where one can walk, a slice each frame. The game's search does it in one go, and when
/// there is no way it looks at the whole neighbourhood first: that took three to five milliseconds, each time a minion stood
/// before a wall. One search is under way at a time; whoever asks for another waits for its turn.
/// Should the engine not play along, the game's own search does it, as before.
/// </summary>
internal static class Ways
{
    internal enum Result { No, Yes, Later }

    private const double Budget = 0.5; // milliseconds a frame
    private const int Slice = 48, Nodes = 4096, Longest = 1024;
    private const int Idle = 10; // frames after which a search nobody asks about any more is dropped
    private const int MostBroken = 20; // in a row, before the game's own search does it from then on

    /// <summary>The way found last leads all the way there, not only as near as it gets.</summary>
    public static bool Complete { get; private set; }

    private enum Stage { None, Search, Tidy }

    private static Stage stage;
    private static object? asker;
    private static Vector3 from, to;
    private static bool all;
    private static int lastAsked, broken;
    private static readonly List<Vector3> found = new();
    private static readonly List<(Vector3 left, Vector3 right)> portals = new();
    private static readonly Stopwatch watch = new();

    /// <summary>Somebody else's search is under way.</summary>
    public static bool Taken(object? who) => stage != Stage.None && asker != who && Time.frameCount - lastAsked <= Idle;

    /// <summary>
    /// The way from here to there. Asked again each frame, with the same two places, until it is known. Without
    /// <paramref name="all"/> a way that only gets as near as possible will do.
    /// </summary>
    public static Result Find(object who, Vector3 start, Vector3 end, List<Vector3> path, bool all)
    {
        if (Pathfinding.instance == null) return Result.No;
        if (broken >= MostBroken) return AtOnce(start, end, path, all);
        if (Taken(who)) return Result.Later;
        lastAsked = Time.frameCount;
        bool same = stage != Stage.None && asker == who && Ways.all == all && (start - from).sqrMagnitude < 0.01f && (end - to).sqrMagnitude < 0.01f;
        try
        {
            watch.Restart();
            if (!same)
            {
                asker = who;
                from = start;
                to = end;
                Ways.all = all;
                stage = Stage.None;
                if (!Steps.Begin(start, end)) return Over(path, false);
                stage = Stage.Search;
            }

            if (stage == Stage.Search)
            {
                bool? done = null;
                while (watch.Elapsed.TotalMilliseconds < Budget && (done = Steps.Go()) == null)
                {
                }

                if (done == null) return Result.Later;
                if (done == false)
                {
                    // The ground was built on meanwhile, most likely: from the start again.
                    stage = Stage.None;
                    if (++broken < MostBroken) return Result.Later;
                    Overseer.logger.LogInfo("Looking for ways in steps keeps failing here, the game's own search does it.");
                    return AtOnce(start, end, path, all);
                }

                broken = 0;
                if (!Steps.Read(end)) return Over(path, false);
                stage = Stage.Tidy;
                if (watch.Elapsed.TotalMilliseconds > Budget) return Result.Later;
            }

            Pathfinding.instance.CleanPath(found, Pathfinding.instance.GetSettings(Pathfinding.AgentType.Humanoid));
            return Over(path, found.Count > 0);
        }
        catch (Exception e)
        {
            if (broken < MostBroken) Overseer.logger.LogInfo($"Looking for ways in steps doesn't work here, the game's own search does it: {e.Message}");
            broken = MostBroken;
            stage = Stage.None;
            return AtOnce(start, end, path, all);
        }
    }

    private static Result Over(List<Vector3> path, bool there)
    {
        stage = Stage.None;
        asker = null;
        path.Clear();
        if (!there)
        {
            Complete = false; // not the last one's
            return Result.No;
        }

        path.AddRange(found);
        return Result.Yes;
    }

    private static Result AtOnce(Vector3 start, Vector3 end, List<Vector3> path, bool all)
    {
        bool there = Pathfinding.instance.GetPath(start, end, path, Pathfinding.AgentType.Humanoid, all, true, false) && path.Count > 0;
        Complete = there && Pathfinding.instance.m_path.status == NavMeshPathStatus.PathComplete;
        return there ? Result.Yes : Result.No;
    }

    /// <summary>The world is left, or the game closes: what the engine keeps for the search goes too.</summary>
    [HarmonyPatch(typeof(Pathfinding), nameof(Pathfinding.OnDestroy))]
    private static class Left
    {
        private static void Postfix()
        {
            stage = Stage.None;
            asker = null;
            try
            {
                Steps.Free();
            }
            catch (Exception e)
            {
                Overseer.logger.LogDebug($"Nothing to clear up from the search for ways: {e.Message}");
            }
        }
    }

    /// <summary>Everything that touches the engine's search, apart, so that a game without it only loses this class.</summary>
    private static class Steps
    {
        private static NavMeshQuery query;
        private static NativeArray<float> costs;
        private static NativeArray<PolygonId> polygons;
        private static Pathfinding? made;

        private static void Make()
        {
            if (made is not null && ReferenceEquals(made, Pathfinding.instance)) return;
            Free();
            query = new NavMeshQuery(NavMeshWorld.GetDefaultWorld(), Allocator.Persistent, Nodes);
            costs = new NativeArray<float>(32, Allocator.Persistent);
            polygons = new NativeArray<PolygonId>(Longest, Allocator.Persistent);
            for (int i = 0; i < 32; i++) costs[i] = Mathf.Max(1f, NavMesh.GetAreaCost(i));
            made = Pathfinding.instance;
        }

        public static void Free()
        {
            if (made is not null) query.Dispose();
            made = null;
            if (costs.IsCreated) costs.Dispose();
            if (polygons.IsCreated) polygons.Dispose();
        }

        public static bool Begin(Vector3 start, Vector3 end)
        {
            Make();
            Pathfinding game = Pathfinding.instance;
            Pathfinding.AgentSettings settings = game.GetSettings(Pathfinding.AgentType.Humanoid);
            // The game keeps its map up to date around where ways are asked for.
            game.PokeArea(start, Pathfinding.AgentType.Humanoid);
            game.PokeArea(end, Pathfinding.AgentType.Humanoid);
            if (!game.SnapToNavMesh(ref start, true, settings) || !game.SnapToNavMesh(ref end, true, settings)) return false;
            int agent = settings.m_build.agentTypeID, mask = settings.m_areaMask;
            Vector3 about = new(0.5f, 1f, 0.5f);
            NavMeshLocation a = query.MapLocation(start, about, agent, mask), b = query.MapLocation(end, about, agent, mask);
            return query.IsValid(a) && query.IsValid(b) && (query.BeginFindPath(a, b, mask, costs) & PathQueryStatus.Failure) == 0;
        }

        /// <summary>A slice. Null when there is more to do, false when it can't be finished.</summary>
        public static bool? Go()
        {
            PathQueryStatus status = query.UpdateFindPath(Slice, out int _);
            if ((status & PathQueryStatus.InProgress) != 0) return null;
            return (status & PathQueryStatus.Success) != 0;
        }

        /// <summary>From the tiles it crosses to the corners one walks around.</summary>
        public static bool Read(Vector3 end)
        {
            PathQueryStatus status = query.EndFindPath(out int size);
            size = Mathf.Min(size, Longest);
            if ((status & PathQueryStatus.Success) == 0 || size == 0) return false;
            query.GetPathResult(new NativeSlice<PolygonId>(polygons, 0, size));
            Complete = (status & PathQueryStatus.PartialResult) == 0;
            if (all && !Complete) return false;
            Vector3 first = query.CreateLocation(from, polygons[0]).position, last = query.CreateLocation(end, polygons[size - 1]).position;
            // The same as in the game's search: a way as near as possible that ends under the ground is none.
            if (!Complete && (Pathfinding.instance.IsUnderTerrain(first) || Pathfinding.instance.IsUnderTerrain(last))) return false;
            portals.Clear();
            for (int i = 1; i < size; i++)
            {
                if (!query.GetPortalPoints(polygons[i - 1], polygons[i], out Vector3 left, out Vector3 right)) return false;
                portals.Add((left, right));
            }

            Corners(first, last, portals, found);
            return true;
        }
    }

    // ---------------------------------------------------------------- pulling the string tight

    private static float Turn(Vector3 a, Vector3 b) => a.z * b.x - a.x * b.z;

    /// <summary>The shortest line from start to end through these gaps, seen from above: only the corners it bends around.</summary>
    internal static void Corners(Vector3 start, Vector3 end, List<(Vector3 left, Vector3 right)> gaps, List<Vector3> path)
    {
        path.Clear();
        path.Add(start);
        // Which end is left depends on where one comes from: the middle of the gap before, which is on this side for certain.
        Vector3 before = start;
        for (int i = 0; i < gaps.Count; i++)
        {
            (Vector3 l, Vector3 r) = gaps[i];
            if (Turn(l - before, r - before) < 0f) gaps[i] = (r, l);
            before = (l + r) * 0.5f;
        }

        Vector3 apex = start, left = start, right = start;
        int leftAt = -1, rightAt = -1;
        int guard = gaps.Count * 40 + 100; // it goes back to a corner each time; never for ever
        for (int i = 0; i <= gaps.Count && guard-- > 0; i++)
        {
            (Vector3 l, Vector3 r) = i < gaps.Count ? gaps[i] : (end, end);
            if (leftAt >= 0 && Turn(left - apex, r - apex) < 0f)
            {
                i = Bend(left, leftAt);
                continue;
            }

            if (rightAt >= 0 && Turn(right - apex, l - apex) > 0f)
            {
                i = Bend(right, rightAt);
                continue;
            }

            if (leftAt < 0 || Turn(left - apex, l - apex) >= 0f)
            {
                left = l;
                leftAt = i;
            }

            if (rightAt < 0 || Turn(right - apex, r - apex) <= 0f)
            {
                right = r;
                rightAt = i;
            }
        }

        if ((path[path.Count - 1] - end).sqrMagnitude > 0.0001f || path.Count == 1) path.Add(end);

        int Bend(Vector3 corner, int at)
        {
            if ((path[path.Count - 1] - corner).sqrMagnitude > 0.0001f) path.Add(corner);
            apex = corner;
            leftAt = rightAt = -1;
            return at;
        }
    }
}
