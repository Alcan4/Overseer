using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Finds the way, also over ladders and gaps and through shut doors.</summary>
public partial class GreylingHelper
{
    private readonly List<Vector3> path = new();
    private int corner;
    private bool pendingPath;
    private Vector3 pathTarget;
    private int side, sidesSeen; // from where it tries to get at its stop, and how many sides it has looked at
    private bool whole; // the last way looked for led all the way, before any door or ladder was tried
    private readonly List<Vector3> nearest = new(); // the way as far as it goes without one

    // Ladders to climb, gaps to jump over and shut doors that may be on the way, looked at in that order.
    private const int DoorsToTry = 3, DoorsPerWay = 4, ClimbsPerWay = 6;
    private const float DoorStep = 1.1f; // metres before and behind a door
    private readonly List<Crossing> climbs = new(), crossed = new(); // those that may be the way, and those it is past already
    private readonly List<Door> tries = new(), used = new(); // the same for doors
    private int attempt = -1; // which of them and which side of it to look at next; -1 = not looking
    private bool ahead; // whether the way goes on behind the one it can get to is being looked at
    private readonly List<Vector3> onward = new();
    private Door? other; // a door it gets to that leads no nearer
    private Vector3 otherBefore, otherBeyond;

    /// <summary>Off to somewhere. The way is worked out on a later frame, when no other minion is finding one.</summary>
    private void Go(State why, Vector3 target)
    {
        state = why;
        pass = Pass.None;
        door = null;
        used.Clear();
        crossed.Clear();
        AskPath(target);
    }

    private void AskPath(Vector3 target)
    {
        attempt = -1;
        over = null;
        path.Clear();
        pendingPath = true;
        pathTarget = target;
    }

    private enum Found { Yes, No, Later }

    /// <summary>
    /// Finds the way there. When it is blocked and there are ladders, gaps in stairs or shut doors about, it looks at those too, one
    /// search a frame: can it get to one side of one?
    /// </summary>
    private Found FindPath()
    {
        if (attempt >= 0) return NextDoor();

        path.Clear();
        ResetLeg();
        bool strict = state == State.Errand && Busy && Reach.Strict(stops[stop]);
        if (Vector3.Distance(self.position, pathTarget) < 1.5f && (!strict || Reach.From(self.position, stops[stop])))
        {
            path.Add(self.position); // close enough to reach it from here
            return Found.Yes;
        }

        // One search tells both: the whole way, or as close as it can get.
        Ways.Result way = Search(pathTarget, false);
        if (way == Ways.Result.Later) return Found.Later;
        if (way == Ways.Result.No) path.Clear();
        whole = Ways.Complete;
        if (strict)
        {
            // The way's end is what counts, not whether it leads right up to the thing: that may be in a wall or on a shelf.
            if (path.Count > 0 && Reach.From(path[path.Count - 1], stops[stop]))
            {
                if (Ways.Complete) Bend();
                return Found.Yes;
            }

            // From another side then, one a frame. Not when it ended far off: a shut door is likelier then. At places nobody got
            // to before, one side for each time it tries, until it is through a door.
            if (path.Count > 0 && (path[path.Count - 1] - stops[stop].At).sqrMagnitude < 7f * 7f && ++sidesSeen < Reach.Sides &&
                (used.Count > 0 || home == null || !Enclosure.Known(home, stops[stop].At)))
            {
                side = (side + 1) % Reach.Sides;
                pathTarget = Reach.Aim(stops[stop], side);
                return Found.Later;
            }
        }
        else if (path.Count > 0 && Ways.Complete)
        {
            Bend();
            return Found.Yes;
        }

        if (chair != null && path.Count > 0 && (path[path.Count - 1] - pathTarget).sqrMagnitude < 4f) return Found.Yes; // chairs stand close to tables
        return LookAround();
    }

    /// <summary>The way ends short of it. Are there ladders, gaps or doors that may lead on?</summary>
    private Found LookAround()
    {
        bool doors = Doorways.Any && used.Count < DoorsPerWay, ladders = Climbs.Any && crossed.Count < ClimbsPerWay;
        if ((!doors && !ladders) || home == null) return path.Count > 0 ? Found.Yes : Found.No;
        nearest.Clear();
        nearest.AddRange(path);
        climbs.Clear();
        if (ladders) Climbs.Between(self.position, pathTarget, crossed, climbs);
        tries.Clear();
        if (doors) Doorways.Between(home, self.position, pathTarget, used, tries, DoorsToTry);
        attempt = 0;
        ahead = false;
        other = null;
        return NextDoor(true);
    }

    private Found NextDoor(bool searched = false)
    {
        for (; attempt < (climbs.Count + tries.Count) * 2; attempt++)
        {
            int at = attempt / 2;
            Crossing? climb = at < climbs.Count ? climbs[at] : null;
            Door? d = climb == null ? tries[at - climbs.Count] : null;
            if (!Sides(climb, d, attempt % 2 == 1, out Vector3 before, out Vector3 behind))
            {
                ahead = false;
                continue;
            }

            if (searched) return Found.Later; // the next search is for the next frame
            searched = true;
            if (!ahead)
            {
                if ((self.position - before).sqrMagnitude < 1f)
                {
                    path.Clear();
                    path.Add(before);
                }
                else
                {
                    Ways.Result way = Search(before, true);
                    if (way == Ways.Result.Later) return Found.Later;
                    if (way == Ways.Result.No || (path[path.Count - 1] - before).sqrMagnitude > 1f) continue;
                }

                ahead = true;
                return Found.Later;
            }

            // It gets there. Only worth going through if that brings it nearer.
            Ways.Result on = Ways.Find(this, behind, pathTarget, onward, false);
            if (on == Ways.Result.Later) return Found.Later;
            ahead = false;
            if (on == Ways.Result.Yes && Nearer(onward[onward.Count - 1], Ways.Complete)) return Through(d, climb, behind);
            if (other != null || d == null) continue;
            other = d;
            otherBefore = before;
            otherBeyond = behind;
        }

        // Out of the back of a house, or through several rooms: the way to the next door may lead away from the target at first. Not
        // when it stands outside and gets close to it without any door, as at a yard without a gate.
        if (other != null && (nearest.Count == 0 || (nearest[nearest.Count - 1] - pathTarget).sqrMagnitude > 7f * 7f || Cover.IsUnderRoof(self.position)))
        {
            if (searched) return Found.Later;
            Ways.Result way = Search(otherBefore, true);
            if (way == Ways.Result.Later) return Found.Later;
            if (way == Ways.Result.Yes) return Through(other, null, otherBeyond);
        }

        attempt = -1;
        path.Clear();
        path.AddRange(nearest);
        ResetLeg();
        return path.Count > 0 ? Found.Yes : Found.No;
    }

    /// <summary>Where to stand before and behind it, from the likelier side first.</summary>
    private bool Sides(Crossing? climb, Door? d, bool turned, out Vector3 before, out Vector3 behind)
    {
        before = behind = Vector3.zero;
        if (climb != null)
        {
            bool down = self.position.y > (climb.Low.y + climb.High.y) * 0.5f != turned;
            before = down ? climb.High : climb.Low;
            behind = down ? climb.Low : climb.High;
            return true;
        }

        if (d == null || !Doorways.Floor(d, out Vector3 floor)) return false;
        // The side away from the target first.
        Vector3 aside = d.transform.forward;
        aside.y = 0f;
        if (Vector3.Dot(aside, pathTarget - floor) > 0f != turned) aside = -aside;
        before = floor + aside * DoorStep;
        behind = floor - aside * DoorStep;
        return true;
    }

    private Found Through(Door? d, Crossing? climb, Vector3 behind)
    {
        attempt = -1;
        door = d;
        over = climb;
        beyond = behind;
        pass = Pass.Approach;
        ResetLeg();
        return Found.Yes;
    }

    /// <summary>A way that ends here is better than the one without a door.</summary>
    private bool Nearer(Vector3 end, bool there)
    {
        if (there && !whole) return true;
        if (state == State.Errand && Busy && Reach.Strict(stops[stop]) && Reach.From(end, stops[stop])) return true;
        return nearest.Count > 0 && Vector3.Distance(end, pathTarget) + 2f < Vector3.Distance(nearest[nearest.Count - 1], pathTarget);
    }

    private Ways.Result Search(Vector3 to, bool all) => Ways.Find(this, self.position, to, path, all);

    private void ResetLeg()
    {
        corner = 0;
        legStart = lastProgress = Time.time;
        bestDistance = float.MaxValue;
    }

    /// <summary>
    /// Across open ground a path is one straight line. This bows its longest stretch out to one side, if nothing is in
    /// the way there, so they don't all run the same line back and forth.
    /// </summary>
    private void Bend()
    {
        float wander = Overseer.helperWander.Value;
        int at = -1;
        float longest = 6f;
        for (int i = 1; i < path.Count; i++)
        {
            float d = Vector3.Distance(path[i - 1], path[i]);
            if (d > longest)
            {
                longest = d;
                at = i;
            }
        }

        if (at < 0 || wander <= 0f)
        {
            return;
        }

        Vector3 a = path[at - 1], b = path[at];
        Vector3 along = Greylings.Flat(b - a);
        var side = new Vector3(along.z, 0f, -along.x);
        float bow = Mathf.Min(longest * 0.2f, 4f) * Mathf.Min(1f, wander * 2f) * Random.Range(0.4f, 1f) * (Random.value < 0.5f ? -1f : 1f);
        Vector3 middle = Vector3.Lerp(a, b, Random.Range(0.35f, 0.65f)) + side * bow;
        // The ground there has to be about level with the line, and both halves clear.
        if (!Physics.Raycast(middle + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 3f, groundMask, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        middle.y = ground.point.y;
        if (middle.y < ZoneSystem.instance.m_waterLevel) return;
        Vector3 up = Vector3.up * 0.7f;
        if (Physics.CheckSphere(middle + up, 0.4f, groundMask, QueryTriggerInteraction.Ignore) ||
            Physics.Linecast(a + up, middle + up, groundMask, QueryTriggerInteraction.Ignore) ||
            Physics.Linecast(middle + up, b + up, groundMask, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        path.Insert(at, middle);
    }
}
