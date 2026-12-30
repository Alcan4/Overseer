using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Gets it there: running, climbing, jumping and opening doors.</summary>
public partial class GreylingHelper
{
    private enum Pass { None, Approach, Opening, Through, Crossing }

    private const float TurnRate = 540f, Accelerate = 10f, Brake = 18f;
    private const float Personal = 0.7f; // metres they keep from each other
    private float topSpeed = 5f, swayPhase, swayRate;
    private float legStart, lastProgress, bestDistance;
    private Vector3 pushed; // which way it was last found free to step aside
    private float pushedUntil;

    // The door or ladder it is going to or through.
    private Pass pass;
    private Door? door;
    private Vector3 beyond; // the spot behind it
    private float doorSince, nextDoorLook;
    private Crossing? over;
    private readonly List<Vector3> leaps = new(); // the points of a ladder or jump, in the order it takes them
    private int leg; // the part it is on
    private float legDone, nextGrip;

    private void Travel(float now)
    {
        if (pendingPath)
        {
            if (!Greylings.TakePathSlot(this)) return;
            Found found = FindPath();
            if (found == Found.Later) return;
            pendingPath = false;
            if (found == Found.No)
            {
                Lost(now);
                return;
            }
        }

        if (pass == Pass.Opening)
        {
            OpenDoor(now);
            return;
        }

        if (door != null)
        {
            // Not from far off: it can be open for somebody else, and would stay so until this one gets there.
            if (pass != Pass.Approach || (self.position - beyond).sqrMagnitude < 16f) Doorways.Using(door);
        }
        else if (now >= nextDoorLook && corner < path.Count && home != null && DoorAhead(now, home)) return;

        if (corner < path.Count && !Move(now)) MindTheTime(now);
        else if (pass == Pass.Approach)
        {
            if (over != null) StartCrossing();
            else StopAtDoor(now);
        }
        else if (pass == Pass.Through)
        {
            // On from here. It closes by itself once everybody is through.
            used.Add(door!);
            door = null;
            pass = Pass.None;
            sidesSeen = 0; // from in here another side may be the one
            AskPath(pathTarget);
        }
        else Arrive(now);
    }

    /// <summary>Few enough to look a few times a second: is there a shut door right ahead? Stops at it then, or gives up at one that stays shut.</summary>
    private bool DoorAhead(float now, OverseerTotem totem)
    {
        nextDoorLook = now + 0.15f;
        Door? shut = Doorways.InTheWay(totem, self.position, path[corner], 1.4f, out bool allowed);
        if (shut == null) return false;
        if (!allowed)
        {
            Lost(now); // locked, or something is standing by it
            return true;
        }

        if (!Doorways.Middle(shut, out Vector3 middle)) return false;
        Vector3 across = shut.transform.forward;
        across.y = 0f;
        if (Vector3.Dot(across, self.position - middle) > 0f) across = -across;
        door = shut;
        beyond = new Vector3(middle.x, self.position.y, middle.z) + across * DoorStep;
        StopAtDoor(now);
        return true;
    }

    /// <summary>In front of a shut door: opens it and goes straight through once it is open.</summary>
    private void OpenDoor(float now)
    {
        if (door == null || now - doorSince > 5f)
        {
            Lost(now); // it won't open
            return;
        }

        TurnTo(YawTo(beyond), TurnRate);
        Doorways.Using(door);
        if (!Doorways.Still(door)) return;
        if (!Doorways.IsOpen(door))
        {
            if (now < nextDoorLook) return;
            nextDoorLook = now + 2f; // the answer can take a moment
            if (home == null || !Doorways.MayOpen(home, door))
            {
                Lost(now); // something came by in the meantime
                return;
            }

            Play(Gesture.Reach);
            Doorways.Open(door, self.position);
            return;
        }

        pass = Pass.Through;
        path.Clear();
        path.Add(beyond);
        ResetLeg();
    }

    private void StopAtDoor(float now)
    {
        pass = Pass.Opening;
        over = null;
        doorSince = now;
        nextDoorLook = 0f;
        pace = 0f;
    }

    private void StartCrossing()
    {
        pass = Pass.Crossing;
        pace = 0f;
        leg = 0;
        legDone = nextGrip = 0f;
        leaps.Clear();
        leaps.AddRange(over!.Points);
        if ((beyond - over.Low).sqrMagnitude < 0.01f) leaps.Reverse();
        leaps[0] = self.position;
        if (!over.Ladder) Play(Gesture.Hop);
    }

    /// <summary>Up or down the ladder, or through the air. Nothing else gets its attention until it is across.</summary>
    private void Cross(float now)
    {
        Vector3 a = leaps[leg], b = leaps[leg + 1];
        float far = Vector3.Distance(a, b);
        bool ladder = over!.Ladder;
        legDone += passed / (ladder ? far / (topSpeed * 0.4f) + 0.01f : 0.4f + far * 0.08f);
        float t = Mathf.Min(legDone, 1f);
        Vector3 pos = Vector3.Lerp(a, b, t);
        if (!ladder) pos.y += (0.3f + 0.25f * Mathf.Abs(b.y - a.y)) * 4f * t * (1f - t);
        // Facing the ladder, also on the way down.
        Vector3 to = ladder ? over.High : b;
        if (ladder && leg == leaps.Count - 2) to = b;
        yaw = Mathf.MoveTowardsAngle(yaw, YawTo(to), TurnRate * passed);
        self.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (ladder && now >= nextGrip && leg > 0 && leg < leaps.Count - 2)
        {
            nextGrip = now + MinionRig.Length(Gesture.Reach);
            Play(Gesture.Reach);
        }

        if (legDone < 1f) return;
        legDone = 0f;
        if (++leg < leaps.Count - 1) return;
        // On from here.
        crossed.Add(over);
        pass = Pass.None;
        AskPath(pathTarget);
    }

    /// <summary>At the end of the way.</summary>
    private void Arrive(float now)
    {
        pace = 0f;
        if (state == State.Errand)
        {
            if (!AtStop(stops[stop]))
            {
                Lost(now); // as near as it gets, on this side of a wall
                return;
            }

            if (home != null && stops[stop].Job.Kind != Automation.JobSnow) Enclosure.Reached(home, stops[stop]);
            Reach.Worked(stops[stop], side);
        }

        lost = 0;
        if (state == State.Home) StartRest(now);
        else if (state == State.ToHat) StartHat(now);
        else StartWork(now);
    }

    /// <summary>Gives up when it gets no nearer for a while, or is under way for too long.</summary>
    private void MindTheTime(float now)
    {
        float d = Vector3.Distance(self.position, path[corner]);
        if (d < bestDistance - 0.2f)
        {
            bestDistance = d;
            lastProgress = now;
        }

        float patience = Overseer.helperPatience.Value;
        if (now - lastProgress > Mathf.Max(3f, patience * 0.25f) || now - legStart > patience) Lost(now);
    }

    /// <summary>
    /// One step along the path: turns towards the next corner and runs where it faces, speeding up from a stand,
    /// easing off in sharp turns and slowing down to stop. True when it has arrived.
    /// </summary>
    private bool Move(float now)
    {
        float dt = passed;
        Vector3 pos = self.position;
        bool last = corner == path.Count - 1;
        Vector3 to = path[corner] - pos;
        float climb = to.y;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist <= Mathf.Max(last ? 0.15f : 0.4f, last ? 0f : pace * dt))
        {
            corner++;
            bestDistance = float.MaxValue;
            lastProgress = now;
            return corner >= path.Count;
        }

        float top = topSpeed * (Busy ? 1f : 0.6f); // no hurry without a job
        float desired = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        if (dist > 2f)
        {
            desired += Mathf.Sin(now * swayRate + swayPhase) * Overseer.helperWander.Value * 22f; // weave, without skating sideways
        }

        float off = Mathf.Abs(Mathf.DeltaAngle(yaw, desired));
        yaw = Mathf.MoveTowardsAngle(yaw, desired, TurnRate * Mathf.Max(1f, topSpeed / 5f) * dt);
        top *= 1f - 0.35f * Mathf.Clamp01(snow / SnowGround.Deep); // wading
        float want = top * Mathf.Clamp01(1f - (off - 30f) / 90f);
        if (last) want = Mathf.Min(want, Mathf.Max(1f, dist * 4f));
        pace = Mathf.MoveTowards(pace, want, (want > pace ? Accelerate : Brake) * dt);

        float step = Mathf.Min(pace * dt, dist);
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
        pos += facing * Vector3.forward * step;
        pos.y += climb * (step / dist);
        if (dist > 1f) pos += KeepApart(pos) * dt;
        self.SetPositionAndRotation(pos, facing);
        return false;
    }

    /// <summary>A gentle push away from the others, so they pass each other instead of running through.</summary>
    private Vector3 KeepApart(Vector3 pos)
    {
        float x = 0f, z = 0f;
        for (int i = 0; i < all.Count; i++)
        {
            GreylingHelper other = all[i];
            float dx = pos.x - other.lastPos.x;
            if (dx is > Personal or < -Personal || other == (object)this) continue;
            float dz = pos.z - other.lastPos.z, d = dx * dx + dz * dz;
            if (d is <= 0.0001f or >= Personal * Personal) continue;
            d = Mathf.Sqrt(d);
            float by = (1f - d / Personal) / d;
            x += dx * by;
            z += dz * by;
        }

        float much = x * x + z * z;
        if (much < 0.0001f) return Vector3.zero;
        var push = new Vector3(x, 0f, z);
        // Not through a fence or a wall: it would be on the wrong side then, without a way back. Free for a few centimetres.
        if (Time.time >= pushedUntil || Vector3.Dot(push, pushed) < 0.95f * Mathf.Sqrt(much))
        {
            if (Physics.Raycast(pos + Vector3.up * 0.5f, push, 0.6f, groundMask, QueryTriggerInteraction.Ignore)) return Vector3.zero;
            pushed = push / Mathf.Sqrt(much);
            pushedUntil = Time.time + 0.1f;
        }

        return push * 1.5f;
    }

    private void TurnTo(float to, float rate)
    {
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, to)) < 0.5f)
        {
            return;
        }

        yaw = Mathf.MoveTowardsAngle(yaw, to, rate * passed);
        self.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private float YawTo(Vector3 point)
    {
        Vector3 d = point - self.position;
        return d.x * d.x + d.z * d.z > 0.01f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : yaw;
    }
}
