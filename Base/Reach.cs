using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// What a minion gets at from where it stands: whatever a player could use from the same spot, that is within arm's length
/// and with nothing in between. So a smelter built into a wall works from the side its hatches are on, one on top of
/// another from below, and a chest on a shelf from the floor, but nothing works through a closed wall.
/// Also where to stand: in front of what one uses first, then around it, and the place that worked is remembered.
/// Only asked at the end of a way, never per frame.
/// </summary>
internal static class Reach
{
    private const float Eye = 1.5f, Arm = 5f; // the game's own numbers for players
    private const int MostParts = 8, MostKnown = 300;
    private static int mask;
    private static bool sap; // it is about a sap extractor

    private static readonly List<Vector3> points = new();
    private static readonly List<Collider> parts = new();
    private static readonly List<Switch> switches = new();
    private static readonly RaycastHit[] hits = new RaycastHit[16];
    private static readonly Dictionary<Vector3Int, int> known = new(); // which side worked

    /// <summary>
    /// Chests and machines have to be in reach and in sight. Repairs and lamps on roofs, animals behind a fence and crops only
    /// have to be near.
    /// </summary>
    public static bool Strict(Stop s) => s.PickUp || s.Job.Kind is Automation.JobSmelt or Automation.JobCollect or Automation.JobCook or
        Automation.JobTidy or Automation.JobStock or Automation.JobDefend or Automation.JobUnload;

    /// <summary>Standing here, it can use what this stop is about.</summary>
    public static bool From(Vector3 feet, Stop s)
    {
        if (mask == 0) mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
        Vector3 at = s.At, eye = feet + Vector3.up * Eye;
        Component? target = Its(s);
        ZNetView? own = target != null ? target.GetComponentInParent<ZNetView>() : null;
        sap = AtExtractor(s);
        points.Clear();
        if (target != null)
        {
            Hatches(target);
            foreach (Switch h in switches) points.Add(Middle(h));
            target.GetComponentsInChildren(parts);
            int n = 0;
            foreach (Collider c in parts)
            {
                if (c.isTrigger || !c.enabled) continue;
                points.Add(c.bounds.ClosestPoint(eye));
                if (++n >= MostParts) break;
            }
        }

        // What lies at a machine may have rolled off a little.
        if (s.PickUp && s.Job.Things != null) foreach (ItemDrop thing in s.Job.Things) if (thing != null) points.Add(thing.transform.position + Vector3.up * 0.1f);
        Between = "nothing, out of reach";
        points.Add(at + Vector3.up * 0.3f);
        points.Add(at + Vector3.up * 0.8f);
        foreach (Vector3 p in points) if ((p - eye).sqrMagnitude <= Arm * Arm && Clear(eye, p, at, own)) return true;
        return false;
    }

    /// <summary>What was in between the last time, by the name the game gives it.</summary>
    internal static string Between { get; private set; } = "";

    private static bool Clear(Vector3 eye, Vector3 to, Vector3 at, ZNetView? own)
    {
        Vector3 way = to - eye;
        float far = way.magnitude;
        if (far < 0.05f) return true;
        int n = Physics.RaycastNonAlloc(eye, way / far, hits, far, mask, QueryTriggerInteraction.Ignore);
        if (n == hits.Length) return false; // that much in between
        for (int i = 0; i < n; i++) if (Blocks(hits[i], at, own))
        {
            Between = $"{hits[i].collider.name} of {hits[i].collider.transform.root.name}";
            return false;
        }

        return true;
    }

    /// <summary>
    /// A wall or the ground does. What is being used itself doesn't, nor the machine a pile lies at, nor the ancient root a sap
    /// extractor sits on. Those roots lie among rocks, so there only the ground and what somebody built is in the way.
    /// </summary>
    private static bool Blocks(RaycastHit hit, Vector3 at, ZNetView? own)
    {
        if (hit.collider.GetComponentInParent<ResourceRoot>() != null) return false;
        ZNetView? view = hit.collider.GetComponentInParent<ZNetView>();
        if (sap && hit.collider.GetComponentInParent<Piece>() == null && hit.collider.GetComponent<Heightmap>() == null) return false;
        if (view == null) return true;
        if (view == own || (view.transform.position - at).sqrMagnitude < 0.25f) return false;
        if (hit.rigidbody != null) return false; // carts, ships, things lying about
        return (hit.point - at).sqrMagnitude > 2.25f || !Machine(view);
    }

    private static bool AtExtractor(Stop s)
    {
        if (!s.PickUp) return false;
        foreach (SapCollector c in Registry.SapCollectors) if (c != null && (c.transform.position - s.At).sqrMagnitude < 2.25f) return true;
        return false;
    }

    private static bool Machine(ZNetView view)
    {
        return view.GetComponentInChildren<Switch>() != null || view.GetComponentInChildren<Container>() != null || view.GetComponent<Beehive>() != null ||
            view.GetComponent<SapCollector>() != null;
    }

    /// <summary>What stands at this stop, when that is what the job works on.</summary>
    private static Component? Its(Stop s) =>
        s.Job.Target is { } t && t != null && (t.transform.position - s.At).sqrMagnitude < 1f ? t : null;

    private static void Hatches(Component target)
    {
        switches.Clear();
        switch (target)
        {
            case Smelter s: Hatch(s.m_addOreSwitch); Hatch(s.m_addWoodSwitch); break;
            case Fermenter f: Hatch(f.m_addSwitch); Hatch(f.m_tapSwitch); break;
            case CookingStation c: Hatch(c.m_addFoodSwitch); Hatch(c.m_addFuelSwitch); break;
            case ShieldGenerator g: Hatch(g.m_addFuelSwitch); break;
        }
    }

    private static void Hatch(Switch? s)
    {
        if (s != null) switches.Add(s);
    }

    private static Vector3 Middle(Switch s) =>
        s.GetComponent<Collider>() is { } c && c != null && c.enabled && c.gameObject.activeInHierarchy ? c.bounds.center : s.transform.position;

    // ---------------------------------------------------------------- where to stand

    /// <summary>How many places to look from: in front of its hatch, the thing itself, and its four sides.</summary>
    public const int Sides = 6;

    public static int First(Stop s) => known.TryGetValue(Vector3Int.RoundToInt(s.At), out int side) ? side : 0;

    public static void Worked(Stop s, int side)
    {
        Vector3Int key = Vector3Int.RoundToInt(s.At);
        if (side == 0) known.Remove(key);
        else
        {
            if (known.Count >= MostKnown) known.Clear();
            known[key] = side;
        }
    }

    public static Vector3 Aim(Stop s, int side)
    {
        Vector3 at = s.At;
        if (side == 1) return at;
        Component? target = Its(s);
        if (side >= 2) return at + Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward * (target is Smelter or Fermenter or ShieldGenerator ? 2.5f : 1.3f);
        if (target == null) return at;
        Hatches(target);
        if (switches.Count == 0) return at;
        Vector3 hatch = Middle(switches[0]);
        var front = new Vector3(hatch.x - at.x, 0f, hatch.z - at.z);
        return front.sqrMagnitude < 0.09f ? at : new Vector3(hatch.x, at.y, hatch.z) + front.normalized;
    }
}
