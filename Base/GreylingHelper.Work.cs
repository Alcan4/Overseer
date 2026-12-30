using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What it does where the job is.</summary>
public partial class GreylingHelper
{
    private Gesture does;
    private int swings;
    private bool failing; // the chest it came to no longer has the thing
    private float nextSwing, hitAt, workEnds, lookYaw;
    private bool hit;
    private bool more; // it is still at this chest with other jobs that end here, one a frame
    private const int Strokes = 3; // of the shovel, for one patch

    /// <summary>Close enough to where it was going to do something there.</summary>
    private bool AtStop(Stop s)
    {
        if (Reach.Strict(s))
        {
            if (Reach.From(self.position, s)) return true;
            // It stops a little short of where the way ends.
            return path.Count > 0 && (path[path.Count - 1] - self.position).sqrMagnitude < 1f && Reach.From(path[path.Count - 1], s);
        }

        Vector3 pos = self.position, d = s.At - pos;
        float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z);
        if (s.Job.Kind == Automation.JobSnow) return flat <= 6.5f && Mathf.Abs(d.y) <= 5f; // a patch is six metres wide
        bool high = s.Job.Kind is Automation.JobRepair or Automation.JobFuel; // roofs, and lamps under them
        if (Mathf.Abs(d.y) > (high ? 12f : 3.5f)) return false;
        if (flat <= (s.Job.Kind == Automation.JobRepair ? 5f : 3.5f)) return true;
        // Food can be thrown over a fence, without opening the pen.
        if (s.Job.Kind == Automation.JobFeed && flat <= 7f &&
            !Physics.Linecast(pos + Vector3.up * 2.2f, s.At + Vector3.up, groundMask, QueryTriggerInteraction.Ignore)) return true;
        // Something big: from its edge.
        Component? target = s.Job.Target;
        if (target == null || (target.transform.position - s.At).sqrMagnitude > 1f) return false;
        foreach (Collider c in target.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            Vector3 edge = c.bounds.ClosestPoint(pos) - pos;
            if (edge.x * edge.x + edge.z * edge.z < 4f) return true;
        }

        return false;
    }

    private void StartWork(float now)
    {
        Stop s = stops[stop];
        state = State.Working;
        hit = more = false;
        lookYaw = YawTo(s.At);
        does = s.PickUp ? Gesture.Reach : s.Job.Kind switch
        {
            Automation.JobRepair or Automation.JobCraft or Automation.JobSnow => Gesture.Swing,
            Automation.JobFeed => Gesture.Throw,
            Greylings.JobMissing => Gesture.Shrug,
            _ => Gesture.Reach
        };
        failing = s.PickUp && Emptied(s.Job);
        if (failing) does = Gesture.Shrug;
        if (does == Gesture.Shrug) Want(s.Job.Item);
        swings = does is Gesture.Swing || (does == Gesture.Shrug && !failing) ? 2 : 1;
        if (s.Job.Kind == Automation.JobSnow) swings = Strokes;
        nextSwing = now + 0.1f;
        hitAt = workEnds = float.MaxValue;
    }

    /// <summary>It came to fetch something from the chests that they no longer hold.</summary>
    private static bool Emptied(Greylings.Job j) =>
        j.Item != 0 && (j.Kind is Automation.JobFuel or Automation.JobSmelt or Automation.JobFeed or Automation.JobHarvest) &&
        j.Totem != null && RemoteWork.InChests(j.Totem, j.ItemName) <= 0;

    private void WorkOn(float now)
    {
        TurnTo(lookYaw, TurnRate);
        Stop s = stops[stop];
        if (swings > 0)
        {
            if (now < nextSwing) return;
            if (s.Job.Kind == Automation.JobSnow && swings < Strokes && home != null) SnowGround.Stroke(home, s.At);
            swings--;
            Play(does);
            nextSwing = now + MinionRig.Length(does) / Mathf.Min(1f, Paces.Of(home, Place)); // a slow one stops for breath
            if (swings == 0)
            {
                hitAt = now + MinionRig.HitAt(does);
                workEnds = nextSwing;
            }

            return;
        }

        // The hand reaches the chest or machine: that's when the item changes hands and the job gets done.
        if (!hit && now >= hitAt)
        {
            if (!Greylings.TakeWorkSlot()) return; // somebody else is just doing theirs
            hit = true;
            if (failing)
            {
                // Everything on this round that was waiting for it is off; it will come up again once there is some.
                for (int i = stops.Count - 1; i > stop; i--)
                {
                    if (Rounds.SharesPickUp(s.Job, stops[i].Job)) stops[i].Job.Drop();
                }

                s.Job.Drop();
            }
            else if (s.PickUp)
            {
                carrying = s.Job.Item;
                Carry(carrying);
            }
            else
            {
                Deliver(s, now);
            }
        }

        if (more)
        {
            if (Greylings.TakeWorkSlot()) More();
            return;
        }

        if (now >= workEnds)
        {
            // With something in its hands it looks where that is needed. In a frame of its own, like a job.
            if (!failing && Automation.MayGoOn(stops[stop]))
            {
                if (!Greylings.TakeWorkSlot()) return;
                Automation.Onward(stops, stop, Place, self.position);
            }

            stop++;
            ToStop();
        }
    }

    /// <summary>Does the job here, and any others on the round that end at the same chest.</summary>
    private void Deliver(Stop s, float now)
    {
        s.Job.Finish(Place);
        if (s.Job.Kind == Automation.JobCollect && s.Job.StillNeeded())
        {
            // No chest had room: the pile is still lying there.
            Want(s.Job.Item);
            Play(Gesture.Shrug);
            workEnds = now + MinionRig.Length(Gesture.Shrug);
        }

        more = true;
        More();
    }

    /// <summary>The next job that ends at the same place, or lets go of what it holds.</summary>
    private void More()
    {
        Stop s = stops[stop];
        if (stop + 1 < stops.Count && !stops[stop + 1].PickUp && s.Job.Kind != Automation.JobRepair &&
            s.Job.Kind != Greylings.JobMissing && stops[stop + 1].Job.Kind != Greylings.JobMissing &&
            (stops[stop + 1].At - s.At).sqrMagnitude < 0.25f)
        {
            stop++;
            Greylings.Job also = stops[stop].Job;
            if (!also.StillNeeded()) also.Drop();
            else also.Finish(Place);
            return;
        }

        more = false;
        carrying = 0;
        // Keeps hold of it when the next stop needs the same thing.
        if (stop + 1 >= stops.Count || stops[stop + 1].PickUp || stops[stop + 1].Job.Item != s.Job.Item) Carry(0);
    }
}
