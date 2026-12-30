using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Chairs, benches and stools for minions with nothing to do, the nearest to the Overseer first, one minion each. Seats
/// add themselves when the game loads them, told apart by a number each piece has anyway. Which of them are in a base is
/// sorted out twice a minute. A player always gets the seat: the game only looks for players on it.
/// </summary>
internal static class Seats
{
    private const float SortAgain = 30f, AvoidSeconds = 300f;
    private const int Most = 40; // to look at for one base; more than there are minions

    private sealed class Room
    {
        public float At = float.MinValue;
        public bool Wet;
        public readonly List<Chair> Chairs = new();
    }

    private static readonly HashSet<int> kinds = new(); // prefabs with a seat on them
    private static readonly List<Chair> all = new();
    private static readonly Dictionary<OverseerTotem, Room> rooms = new();
    private static readonly Dictionary<Chair, GreylingHelper> taken = new();
    private static readonly Dictionary<Chair, float> avoid = new();
    private static readonly List<Chair> parts = new();

    /// <summary>While the world loads: which prefabs have seats, so no piece has to be searched when it loads.</summary>
    internal static void Learn(ZNetScene scene)
    {
        kinds.Clear();
        all.Clear();
        rooms.Clear();
        taken.Clear();
        avoid.Clear();
        foreach (GameObject prefab in scene.m_prefabs)
        {
            if (prefab == null || prefab.GetComponent<Piece>() == null || prefab.GetComponent<WearNTear>() == null || prefab.GetComponent<Ship>() != null) continue;
            if (prefab.GetComponentInChildren<Chair>(true) is { m_inShip: false }) kinds.Add(prefab.name.GetStableHashCode());
        }
    }

    /// <summary>A piece was loaded or built.</summary>
    internal static void Loaded(WearNTear piece)
    {
        if (kinds.Count == 0 || piece.m_nview == null || piece.m_nview.GetZDO() is not { } zdo || !kinds.Contains(zdo.GetPrefab())) return;
        piece.GetComponentsInChildren(false, parts);
        foreach (Chair chair in parts) if (chair.m_attachPoint != null && !chair.m_inShip) all.Add(chair);
        parts.Clear();
        if (all.Count > 300 && Time.time > nextClean)
        {
            nextClean = Time.time + 60f; // those of places left behind
            all.RemoveAll(c => c == null);
        }
    }

    private static float nextClean;

    private static Room In(OverseerTotem totem)
    {
        if (!rooms.TryGetValue(totem, out Room? room))
        {
            if (rooms.Count >= 8) rooms.Clear(); // bases left behind
            rooms[totem] = room = new Room();
        }

        bool wet = Shelter.Wet;
        if (room.Wet == wet && Time.time < room.At + SortAgain) return room;
        room.Wet = wet;
        room.At = Time.time;
        all.RemoveAll(c => c == null);
        room.Chairs.Clear();
        foreach (Chair c in all) if (totem.Keeps(c.transform.position) && Access.May(totem, c.transform.position)) room.Chairs.Add(c);
        Vector3 home = totem.transform.position;
        room.Chairs.Sort((a, b) => (a.transform.position - home).sqrMagnitude.CompareTo((b.transform.position - home).sqrMagnitude));
        if (room.Chairs.Count > Most) room.Chairs.RemoveRange(Most, room.Chairs.Count - Most);
        if (wet) room.Chairs.RemoveAll(c => !Shelter.Roofed(c.transform.position));
        return room;
    }

    private static Chair? Next(OverseerTotem totem)
    {
        if (!Overseer.minionChairs.Value || all.Count == 0 || Defence.UnderRaid(totem)) return null;
        foreach (Chair c in In(totem).Chairs)
        {
            if (c == null || (taken.TryGetValue(c, out GreylingHelper by) && by != null) || (avoid.TryGetValue(c, out float until) && Time.time < until) ||
                c.IsInUse()) continue;
            return c;
        }

        return null;
    }

    /// <summary>There is a free one.</summary>
    public static bool Any(OverseerTotem totem) => Next(totem) != null;

    /// <summary>The nearest free one, kept for this minion.</summary>
    public static Chair? Take(OverseerTotem totem, GreylingHelper minion)
    {
        Free(minion);
        Chair? chair = Next(totem);
        if (chair != null) taken[chair] = minion;
        return chair;
    }

    public static void Free(GreylingHelper minion)
    {
        Chair? had = null;
        foreach (KeyValuePair<Chair, GreylingHelper> kv in taken) if (ReferenceEquals(kv.Value, minion)) had = kv.Key;
        if (had is not null) taken.Remove(had);
    }

    /// <summary>A minion has it.</summary>
    public static bool Taken(Chair chair) => taken.TryGetValue(chair, out GreylingHelper by) && by != null;

    /// <summary>Still a good place to sit: no raid, and dry.</summary>
    public static bool Fine(OverseerTotem totem, Chair chair) => Overseer.minionChairs.Value && !Defence.UnderRaid(totem) && In(totem).Chairs.Contains(chair);

    /// <summary>Can't be reached, or somebody wants it: nobody tries it for a while.</summary>
    public static void Avoid(Chair chair, float seconds = AvoidSeconds)
    {
        if (avoid.Count > 100) avoid.Clear();
        avoid[chair] = Time.time + seconds;
    }

    /// <summary>On top of the seat, felt for from above, for one that stood on the floor at this height.</summary>
    public static Vector3 Top(Chair chair, float floor)
    {
        Vector3 at = chair.m_attachPoint.position;
        Transform piece = chair.GetComponentInParent<Piece>() is { } p ? p.transform : chair.transform;
        float height = 0f;
        int found = Physics.RaycastNonAlloc(new Vector3(at.x, floor + 1.5f, at.z), Vector3.down, hits, 1.5f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < found; i++)
        {
            RaycastHit hit = hits[i];
            float h = hit.point.y - floor;
            if (h is > 0.2f and < 0.8f && h > height && hit.collider.transform.IsChildOf(piece)) height = h;
        }

        at.y = floor + (height > 0f ? height : Usual);
        return at;
    }

    private const float Usual = 0.45f;
    private static readonly RaycastHit[] hits = new RaycastHit[16];

    /// <summary>A player uses this seat: the minion on it hops off.</summary>
    internal static void Wanted(Chair chair)
    {
        if (taken.TryGetValue(chair, out GreylingHelper by) && by != null) by.Shooed();
    }
}

[HarmonyPatch(typeof(Chair), nameof(Chair.Interact))]
internal static class PlayerSits
{
    private static void Postfix(Chair __instance, Humanoid human, bool hold)
    {
        if (!hold && human is Player && __instance.InUseDistance(human)) Seats.Wanted(__instance);
    }
}
