using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The doors minions go through. The game's path finding takes a shut door for a wall, so they look for one themselves
/// when a way is blocked, open it, and it is closed again once nobody is in it. Doors that need a key, can't be closed
/// again or stand on somebody else's ward stay shut, and so does any door with a monster near it or an animal next to it.
/// </summary>
internal static class Doorways
{
    private const float Hunting = 14f, Monsters = 8f, Animals = 4f, Strangers = 12f; // metres from the door
    private const float Clear = 1.7f; // nobody this close when it closes

    private sealed class Leaf
    {
        public bool Known; // only once it has been seen shut
        public Vector3 Middle; // of the shut leaf, seen from the door
        public float Sill; // how far its lower edge is below that
        public float Half; // of its width
    }

    private static readonly Dictionary<Door, Leaf> doors = new();

    /// <summary>Doors a minion opened, until when one is on its way through, and how to shut them when they are gone with their base.</summary>
    private static readonly List<(Door door, float until, ZDOID id, int shut)> opened = new();
    private static float nextLook;

    public static void Add(Door door)
    {
        if (door.m_nview == null || door.m_nview.GetZDO() == null) return; // a build preview
        doors[door] = new Leaf();
    }

    public static bool Any => Overseer.minionDoors.Value && doors.Count > 0;

    /// <summary>Open to walk through. The dvergr door's states are the other way round.</summary>
    public static bool IsOpen(Door door) => door.m_nview.GetZDO().GetInt(ZDOVars.s_state) != 0 != door.m_invertedOpenClosedText;

    /// <summary>
    /// Shut, or open only because a minion is going through. That is over before the game's map of where one can walk knows
    /// about it, so for whoever comes next such a door is still a wall there.
    /// </summary>
    private static bool ToOpen(Door door)
    {
        if (!IsOpen(door)) return true;
        foreach ((Door by, float _, ZDOID _, int _) in opened) if (by == door) return true;
        return false;
    }

    private static bool Valid(Door door) => door != null && door.m_nview.Live() && door.m_animator != null;

    /// <summary>Done swinging, so it can be used.</summary>
    public static bool Still(Door door)
    {
        // Its state changes a moment before the leaf starts to move, so the leaf has to be where the state says.
        return Valid(door) && door.CanInteract() &&
               door.m_animator.GetCurrentAnimatorStateInfo(0).IsTag(door.m_nview.GetZDO().GetInt(ZDOVars.s_state) != 0 ? "open" : "closed");
    }

    private static Leaf? LeafOf(Door door)
    {
        if (!doors.TryGetValue(door, out Leaf? leaf)) return null;
        if (leaf.Known) return leaf;
        if (IsOpen(door) || !Still(door)) return null; // only the shut leaf shows where the doorway is
        Transform? moving = door.transform.Find("door");
        Collider? c = moving != null ? moving.GetComponentInChildren<Collider>() : null;
        if (c == null) return null;
        Bounds b = c.bounds;
        Vector3 right = door.transform.right;
        leaf.Middle = door.transform.InverseTransformPoint(b.center);
        leaf.Half = Mathf.Max(0.5f, Mathf.Abs(right.x) * b.extents.x + Mathf.Abs(right.z) * b.extents.z);
        leaf.Sill = b.extents.y;
        leaf.Known = true;
        return leaf;
    }

    public static bool Middle(Door door, out Vector3 at)
    {
        Leaf? leaf = Valid(door) ? LeafOf(door) : null;
        at = leaf != null ? door.transform.TransformPoint(leaf.Middle) : Vector3.zero;
        return leaf != null;
    }

    /// <summary>The floor in the middle of the doorway. Many doors have their own origin a metre or two above it.</summary>
    public static bool Floor(Door door, out Vector3 at)
    {
        if (!Middle(door, out at)) return false;
        at.y -= doors[door].Sill;
        return true;
    }

    /// <summary>A minion may open this one, now.</summary>
    public static bool MayOpen(OverseerTotem totem, Door door) => Middle(door, out Vector3 middle) && MayOpen(totem, door, middle);

    /// <summary>When a door last stayed shut because of a creature, and which.</summary>
    internal static float Kept { get; private set; } = -100f;

    internal static string KeptBy { get; private set; } = "";

    private static bool MayOpen(OverseerTotem totem, Door door, Vector3 middle)
    {
        if (!Overseer.minionDoors.Value || Player.m_localPlayer == null || door.m_keyItem != null || door.m_canNotBeClosed || Defence.UnderRaid(totem) || door.name.Contains("drawbridge") ||
            (door.m_checkGuardStone && !Access.Check(door.transform.position, false)))
        {
            return false;
        }

        if (door.m_checkGuardStone && Access.StrangerNear(middle, Strangers)) return false; // they would slip in behind it

        foreach (Character c in Character.s_characters)
        {
            if (c == null || c.IsPlayer() || c.IsDead()) continue;
            float d = (c.transform.position - middle).sqrMagnitude;
            if (d >= Hunting * Hunting) continue;
            float near = c.IsTamed() || !Wild.Attacks(c) ? Animals : c.GetBaseAI() is { } ai && ai.IsAlerted() ? Hunting : Monsters;
            if (d >= near * near) continue;
            Kept = Time.time;
            KeptBy = c.m_name;
            return false;
        }

        return true;
    }

    private static readonly List<Door> dead = new();

    /// <summary>
    /// The doors to open that could be the way from here to there, best first: close to the target and not too far around.
    /// </summary>
    public static void Between(OverseerTotem totem, Vector3 from, Vector3 to, List<Door> used, List<Door> found, int most)
    {
        found.Clear();
        ranks.Clear();
        Door? close = null; // the way out of the house it is in, however far the target is
        float closest = Near * Near;
        float direct = Vector3.Distance(from, to);
        foreach (Door door in doors.Keys)
        {
            if (door == null)
            {
                dead.Add(door!);
                continue;
            }

            Vector3 at = door.transform.position;
            float rest = Vector3.Distance(at, to);
            float way = Vector3.Distance(from, at) + rest;
            if (way > direct + 40f) continue;
            float rank = way + rest;
            float here = (at - from).sqrMagnitude;
            if (here < closest && Valid(door) && ToOpen(door) && !used.Contains(door) && MayOpen(totem, door))
            {
                closest = here;
                close = door;
            }

            if (ranks.Count == most && rank >= ranks[most - 1]) continue;
            if (!Valid(door) || !ToOpen(door) || used.Contains(door) || !Middle(door, out Vector3 middle) || !MayOpen(totem, door, middle)) continue;
            int i = ranks.Count;
            while (i > 0 && ranks[i - 1] > rank) i--;
            ranks.Insert(i, rank);
            found.Insert(i, door);
            if (ranks.Count <= most) continue;
            ranks.RemoveAt(most);
            found.RemoveAt(most);
        }

        if (close != null && !found.Contains(close)) found.Add(close);
        foreach (Door door in dead) doors.Remove(door);
        dead.Clear();
    }

    private const float Near = 15f;
    private static readonly List<float> ranks = new();

    /// <summary>
    /// The doors nearest to the Overseer that minions use, even if something stands in front of one just now. Those left
    /// open aren't among them: the game's own path finding goes through those.
    /// </summary>
    public static void Exits(OverseerTotem totem, float range, List<Door> found, int most)
    {
        found.Clear();
        if (!Overseer.minionDoors.Value) return;
        Vector3 from = totem.transform.position;
        foreach (Door door in doors.Keys)
        {
            if (door == null || (door.transform.position - from).sqrMagnitude > range * range || !Valid(door) || !ToOpen(door)) continue;
            if (door.m_keyItem == null && !door.m_canNotBeClosed && !door.name.Contains("drawbridge") &&
                (!door.m_checkGuardStone || Access.Check(door.transform.position, false))) found.Add(door);
        }

        found.Sort((a, b) => (a.transform.position - from).sqrMagnitude.CompareTo((b.transform.position - from).sqrMagnitude));
        if (found.Count > most) found.RemoveRange(most, found.Count - most);
    }

    /// <summary>
    /// A shut door right in front, on the straight line from here to there. The game's map of where one can walk is up to a
    /// minute old, so a way can lead through a door that was open a moment ago.
    /// </summary>
    public static Door? InTheWay(OverseerTotem totem, Vector3 from, Vector3 to, float within, out bool allowed)
    {
        allowed = false;
        foreach (Door door in doors.Keys)
        {
            if (door == null) continue;
            Vector3 d = door.transform.position - from;
            if (d.x * d.x + d.z * d.z > 25f || !Valid(door) || IsOpen(door) || !Middle(door, out Vector3 middle)) continue;
            if (Mathf.Abs(middle.y - 1f - from.y) > 2f || !Crosses(from, to, middle, door.transform.right, doors[door].Half, within)) continue;
            allowed = MayOpen(totem, door, middle);
            return door;
        }

        return null;
    }

    /// <summary>Whether the line from a to b goes through a leaf this wide, no further than this from a. Seen from above.</summary>
    internal static bool Crosses(Vector3 a, Vector3 b, Vector3 middle, Vector3 right, float half, float within)
    {
        float dx = b.x - a.x, dz = b.z - a.z;
        float length = Mathf.Sqrt(dx * dx + dz * dz);
        float turn = dx * right.z - dz * right.x;
        if (length < 0.01f || Mathf.Abs(turn) < 0.01f * length) return false; // along the wall
        float mx = middle.x - a.x, mz = middle.z - a.z;
        float along = (mx * right.z - mz * right.x) / turn; // share of the way from a to b
        float side = (mx * dz - mz * dx) / turn; // metres from the middle of the leaf
        return along >= 0f && along <= 1f && along * length <= within && Mathf.Abs(side) <= half;
    }

    /// <summary>Asks for the door to open, away from this side.</summary>
    public static void Open(Door door, Vector3 from)
    {
        // The game's own message turns the door round whatever it is, so it is only sent to one that is shut and still.
        if (!Still(door) || IsOpen(door)) return;
        ZDO zdo = door.m_nview.GetZDO();
        int shut = zdo.GetInt(ZDOVars.s_state);
        door.m_nview.InvokeRPC("UseDoor", Vector3.Dot(door.transform.forward, from - door.transform.position) < 0f);
        if (!Held(door, 2.5f)) opened.Add((door, Time.time + 2.5f, zdo.m_uid, shut));
    }

    /// <summary>Somebody is going through: it stays open a little longer. Doors that stood open already aren't closed.</summary>
    public static void Using(Door door) => Held(door, 1f);

    private static bool Held(Door door, float seconds)
    {
        for (int i = 0; i < opened.Count; i++)
        {
            if (opened[i].door != door) continue;
            Until(i, seconds);
            return true;
        }

        return false;
    }

    private static void Until(int i, float seconds)
    {
        (Door door, float until, ZDOID id, int shut) o = opened[i];
        o.until = Time.time + seconds;
        opened[i] = o;
    }

    /// <summary>Everybody left the base, or the world, before it was closed: it would stay open for good.</summary>
    private static void Shut(ZDOID id, int shut)
    {
        ZDO? zdo = ZDOMan.instance?.GetZDO(id);
        if (zdo == null || zdo.GetInt(ZDOVars.s_state) == shut) return; // torn down, or closed by somebody else
        if (zdo.HasOwner() && !zdo.IsOwner())
        {
            ZRoutedRpc.instance?.InvokeRoutedRPC(zdo.GetOwner(), id, "UseDoor", false); // somebody else is there
            return;
        }

        zdo.SetOwner(ZDOMan.GetSessionID());
        zdo.Set(ZDOVars.s_state, shut);
    }

    /// <summary>The world is about to be saved for the last time.</summary>
    public static void ShutAll()
    {
        foreach ((Door _, float _, ZDOID id, int shut) in opened) Shut(id, shut);
        opened.Clear();
    }

    /// <summary>Closes the doors minions opened, once nobody stands in them.</summary>
    public static void Tick()
    {
        if (opened.Count == 0 || Time.time < nextLook)
        {
            return;
        }

        nextLook = Time.time + 0.25f;
        for (int i = opened.Count - 1; i >= 0; i--)
        {
            (Door door, float until, ZDOID id, int shut) = opened[i];
            if (!Valid(door))
            {
                Shut(id, shut);
                opened.RemoveAt(i);
                continue;
            }

            if (Time.time < until || !Still(door)) continue;
            if (!IsOpen(door))
            {
                opened.RemoveAt(i); // closed, by us or by somebody else
                continue;
            }

            if (!Middle(door, out Vector3 middle) || Somebody(middle)) continue;
            door.m_nview.InvokeRPC("UseDoor", false);
            Until(i, 2f); // looks again whether it did; asking twice would open it again
        }
    }

    private static bool Somebody(Vector3 middle)
    {
        foreach (Player p in Player.s_players)
        {
            if (p != null && (p.transform.position + Vector3.up - middle).sqrMagnitude < Clear * Clear) return true;
        }

        return false;
    }
}

[HarmonyPatch(typeof(ZNet), nameof(ZNet.Shutdown))]
internal static class DoorsShutOnLeaving
{
    private static void Prefix() => Doorways.ShutAll();
}

[HarmonyPatch(typeof(Door), nameof(Door.Awake))]
internal static class DoorLoaded
{
    private static void Postfix(Door __instance) => Doorways.Add(__instance);
}
