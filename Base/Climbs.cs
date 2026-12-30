using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// A place where the game's map of where one can walk has a hole that a minion gets across: up a ladder, or with a jump over a gap in the
/// stairs. It works both ways.
/// </summary>
internal sealed class Crossing
{
    /// <summary>From where it stands on the lower side to where it stands on the upper one.</summary>
    public readonly List<Vector3> Points = new();
    public bool Ladder;

    public Vector3 Low => Points[0];
    public Vector3 High => Points[Points.Count - 1];

    /// <summary>The same crossing, also when it was looked at afresh in between.</summary>
    public bool Is(Crossing other) => (Low - other.Low).sqrMagnitude < 0.25f && (High - other.High).sqrMagnitude < 0.25f;
}

/// <summary>
/// The ladders and stairs of the world, and where they let a minion across. Only looked at when there is no other way, nearest ones
/// first, and what was found is kept for a while.
/// </summary>
internal static class Climbs
{
    private const int Most = 4; // looked at for one way
    private const float Around = 40f; // metres a way may be longer than the straight line
    private const float Keep = 20f; // seconds
    private const float Up = 1.3f, Down = 0.6f; // how much higher or lower than the end of the stairs one may land
    private const float Leap = 3f; // metres, for a jump
    private const float Head = 1.5f; // it needs this much room above its feet
    private const float Edge = 0.4f; // metres from the edge, which is as near as the game's map goes
    private const int Longest = 12; // ladders on top of each other

    private sealed class Climb
    {
        public bool Known, Ladder;
        public Vector3 Low, High; // the middle of either end
        public Vector3 Way; // from low to high, seen from above
        public float LookedAt = -100f;
        public readonly List<Crossing> Crossings = new();
    }

    private enum Kind { None, Stairs, Ladder }

    private static readonly Dictionary<int, Kind> kinds = new(); // by prefab
    private static readonly Dictionary<WearNTear, Climb> climbs = new();
    private static readonly List<WearNTear> dead = new(), near = new();
    private static readonly List<float> ranks = new();
    private static readonly List<Transform> snaps = new();
    private static readonly List<Collider> parts = new();
    private static int mask;

    public static bool Any => Overseer.minionLadders.Value && climbs.Count > 0;

    /// <summary>A building piece was loaded or built: a number to look up unless it is one of them.</summary>
    public static void Loaded(WearNTear piece)
    {
        if (piece.m_nview == null || piece.m_nview.GetZDO() is not { } zdo) return;
        int prefab = zdo.GetPrefab();
        if (!kinds.TryGetValue(prefab, out Kind kind)) kinds[prefab] = kind = KindOf(piece);
        if (kind != Kind.None) climbs[piece] = new Climb { Ladder = kind == Kind.Ladder };
    }

    private static Kind KindOf(WearNTear piece)
    {
        string name = piece.name;
        if (name.IndexOf("ladder", StringComparison.OrdinalIgnoreCase) >= 0) return Kind.Ladder;
        return name.IndexOf("stair", StringComparison.OrdinalIgnoreCase) >= 0 ? Kind.Stairs : Kind.None;
    }

    /// <summary>The crossings that could be on the way from here to there, best first.</summary>
    /// <param name="used">Crossed already on this way.</param>
    public static void Between(Vector3 from, Vector3 to, List<Crossing> used, List<Crossing> found)
    {
        found.Clear();
        if (!Overseer.minionLadders.Value) return;
        near.Clear();
        ranks.Clear();
        float direct = Vector3.Distance(from, to);
        foreach (WearNTear piece in climbs.Keys)
        {
            if (piece == null)
            {
                dead.Add(piece!);
                continue;
            }

            Vector3 at = piece.transform.position;
            float here = Vector3.Distance(from, at), there = Vector3.Distance(at, to);
            // Close to where it goes, or close to where it is, when it is up somewhere itself.
            if (here + there <= direct + Around) Rank(piece, Mathf.Min(here, there));
        }

        foreach (WearNTear piece in dead) climbs.Remove(piece);
        dead.Clear();
        foreach (WearNTear piece in near)
        {
            foreach (Crossing c in Of(piece))
            {
                if (found.Count < Most && !Has(found, c) && !Has(used, c)) found.Add(c);
            }
        }
    }

    private static bool Has(List<Crossing> list, Crossing c)
    {
        foreach (Crossing o in list) if (o.Is(c)) return true;
        return false;
    }

    private const int MostNear = 12; // pieces: several belong to one flight of stairs

    private static void Rank(WearNTear piece, float rank)
    {
        if (ranks.Count == MostNear && rank >= ranks[MostNear - 1]) return;
        int i = ranks.Count;
        while (i > 0 && ranks[i - 1] > rank) i--;
        ranks.Insert(i, rank);
        near.Insert(i, piece);
        if (ranks.Count <= MostNear) return;
        ranks.RemoveAt(MostNear);
        near.RemoveAt(MostNear);
    }

    private static List<Crossing> Of(WearNTear piece)
    {
        Climb c = climbs[piece];
        if (Time.time < c.LookedAt + Keep) return c.Crossings;
        c.LookedAt = Time.time;
        c.Crossings.Clear();
        if (!Ends(piece, c)) return c.Crossings;
        if (mask == 0) mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
        if (c.Ladder) Ladder(c);
        else Stairs(c);
        return c.Crossings;
    }

    // ---------------------------------------------------------------- the shape of a piece

    /// <summary>Where its low and high end are. Its snap points sit at the ends; without any, it is felt for from above.</summary>
    private static bool Ends(WearNTear piece, Climb c)
    {
        if (c.Known) return c.High.y - c.Low.y > 0.3f;
        c.Known = true;
        Transform self = piece.transform;
        c.Low = c.High = self.position;
        snaps.Clear();
        if (piece.m_piece != null) piece.m_piece.GetSnapPoints(snaps);
        float low = float.MaxValue, high = float.MinValue;
        foreach (Transform s in snaps)
        {
            low = Mathf.Min(low, s.position.y);
            high = Mathf.Max(high, s.position.y);
        }

        if (high - low > 0.3f)
        {
            c.Low = Middle(low);
            c.High = Middle(high);
        }
        else if (!Feel(piece, c)) return false;

        Vector3 way = c.High - c.Low;
        way.y = 0f;
        c.Way = way.sqrMagnitude > 0.04f ? way.normalized : Greylings.Flat(self.forward); // one that goes straight up
        return true;
    }

    private static Vector3 Middle(float height)
    {
        Vector3 sum = Vector3.zero;
        int n = 0;
        foreach (Transform s in snaps)
        {
            if (Mathf.Abs(s.position.y - height) > 0.2f) continue;
            sum += s.position;
            n++;
        }

        return sum / n;
    }

    private static bool Feel(WearNTear piece, Climb c)
    {
        piece.GetComponentsInChildren(parts);
        parts.RemoveAll(p => p.isTrigger || !p.enabled);
        if (parts.Count == 0) return false;
        Bounds all = parts[0].bounds;
        foreach (Collider p in parts) all.Encapsulate(p.bounds);
        Vector3 along = Greylings.Flat(piece.transform.forward);
        float reach = Mathf.Abs(along.x) * all.extents.x + Mathf.Abs(along.z) * all.extents.z - 0.1f;
        if (!Touch(all, along * reach, out Vector3 front) || !Touch(all, along * -reach, out Vector3 back)) return false;
        c.Low = front.y < back.y ? front : back;
        c.High = front.y < back.y ? back : front;
        return c.High.y - c.Low.y > 0.3f;
    }

    private static bool Touch(Bounds all, Vector3 off, out Vector3 at)
    {
        at = Vector3.zero;
        float best = float.MaxValue;
        var ray = new Ray(new Vector3(all.center.x + off.x, all.max.y + 0.5f, all.center.z + off.z), Vector3.down);
        foreach (Collider p in parts)
        {
            if (!p.Raycast(ray, out RaycastHit hit, all.size.y + 1f) || hit.distance >= best) continue;
            best = hit.distance;
            at = hit.point;
        }

        return best < float.MaxValue;
    }

    // ---------------------------------------------------------------- where they lead

    /// <summary>All ladders on top of each other are one climb.</summary>
    private static void Ladder(Climb c)
    {
        Climb bottom = c;
        for (int i = 0; i < Longest && Next(bottom, false) is { } below; i++) bottom = below;
        var crossing = new Crossing { Ladder = true };
        List<Vector3> points = crossing.Points;
        Climb top = bottom;
        points.Add(bottom.Low);
        points.Add(bottom.High);
        for (int i = 0; i < Longest && Next(top, true) is { } above; i++)
        {
            top = above;
            points.Add(top.Low);
            points.Add(top.High);
        }

        // One that goes straight up can be left to either side.
        for (int turn = 1; turn >= -1; turn -= 2)
        {
            if (!Land(top.High, top.Way * turn, 0.2f, 2f, Down, Up, out Vector3 up) ||
                !Land(bottom.Low, bottom.Way * -turn, 0.3f, 1.5f, Up, Down, out Vector3 down)) continue;
            points.Insert(0, down);
            points.Add(up);
            c.Crossings.Add(crossing);
            return;
        }
    }

    /// <summary>The ladder that goes on where this one ends.</summary>
    private static Climb? Next(Climb c, bool up)
    {
        Vector3 end = up ? c.High : c.Low;
        foreach (KeyValuePair<WearNTear, Climb> kv in climbs)
        {
            Climb o = kv.Value;
            if (!o.Ladder || o == c || kv.Key == null || (kv.Key.transform.position - end).sqrMagnitude > 36f || !Ends(kv.Key, o)) continue;
            Vector3 d = (up ? o.Low : o.High) - end;
            if (Mathf.Abs(d.y) < 0.6f && d.x * d.x + d.z * d.z < 1.7f && (up ? o.High.y > c.High.y : o.Low.y < c.Low.y)) return o;
        }

        return null;
    }

    /// <summary>A jump at the upper end, and one at the lower, where the stairs don't go on.</summary>
    private static void Stairs(Climb c)
    {
        Vector3 top = c.High - c.Way * Edge, bottom = c.Low + c.Way * Edge;
        if (Open(c.High, c.Way) && Land(c.High, c.Way, 0.75f, Leap, Down, Up, out Vector3 up)) Jump(c, top, up);
        if (Open(c.Low, -c.Way) && Land(c.Low, -c.Way, 0.25f, Leap, Up, Down, out Vector3 down)) Jump(c, bottom, down);
    }

    private static void Jump(Climb c, Vector3 a, Vector3 b)
    {
        // The end of the stairs was reckoned level; it is a step or two off that.
        if (Physics.Raycast(a + Vector3.up, Vector3.down, out RaycastHit hit, 2f, mask, QueryTriggerInteraction.Ignore)) a = hit.point;
        var crossing = new Crossing();
        crossing.Points.Add(a.y < b.y ? a : b);
        crossing.Points.Add(a.y < b.y ? b : a);
        c.Crossings.Add(crossing);
    }

    /// <summary>Nothing to step on right behind this end.</summary>
    private static bool Open(Vector3 end, Vector3 way) =>
        !Physics.Raycast(end + way * 0.4f + Vector3.up * 0.8f, Vector3.down, 1.25f, mask, QueryTriggerInteraction.Ignore);

    /// <summary>The nearest place to stand that way, at most this much lower or higher, with nothing in between.</summary>
    private static bool Land(Vector3 end, Vector3 way, float first, float far, float lower, float higher, out Vector3 at)
    {
        at = Vector3.zero;
        float over = Mathf.Max(Head, higher + 0.3f);
        for (float d = first; d <= far; d += 0.25f)
        {
            if (!Stand(end, way * d, over, lower, higher, out at)) continue;
            // Not on the very edge.
            if (!Stand(end, way * (d + Edge), over, lower, higher, out Vector3 further)) continue;
            at = further;
            return at.y > ZoneSystem.instance.m_waterLevel;
        }

        return false;
    }

    private static bool Stand(Vector3 end, Vector3 off, float over, float lower, float higher, out Vector3 at)
    {
        at = Vector3.zero;
        Vector3 from = end + Vector3.up * over, above = from + off;
        if (!Physics.Raycast(above, Vector3.down, out RaycastHit hit, over + lower, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.6f ||
            hit.distance < over - higher) return false;
        at = hit.point;
        return !Physics.Linecast(from, above, mask, QueryTriggerInteraction.Ignore);
    }
}
