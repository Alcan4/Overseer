using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>The jobs of its round, one after the other, and the hat for them.</summary>
public partial class GreylingHelper
{
    // ---------------------------------------------------------------- jobs

    /// <summary>Stops being responsible for its jobs: another minion gets them.</summary>
    private void LetGo()
    {
        for (int i = stop; i < stops.Count; i++)
        {
            if (!stops[i].PickUp) Greylings.Return(stops[i].Job); // each job has one such stop
        }

        stops.Clear();
        stop = 0;
    }

    internal void Begin(OverseerTotem totem, List<Stop> round)
    {
        if (round != stops)
        {
            stops.Clear();
            stops.AddRange(round);
        }

        // Each one runs a little differently, and not always the same.
        topSpeed = Overseer.helperSpeed.Value * Random.Range(0.85f, 1.15f) * Paces.Of(totem, Place);
        swayPhase = Random.Range(0f, 6.3f);
        swayRate = Random.Range(1.8f, 2.8f);
        home = totem;
        stop = 0;
        carrying = 0;
        nextCheck = Time.time + Random.Range(1.5f, 2.5f);
        GiveUpSeat();
        Sit(false);
        // The right hat first. Food on the fire can't wait for that.
        if (!Overseer.minionHats.Value) SetRole(-1);
        Greylings.Job first = stops[0].Job;
        int hat = Greylings.HatFor(totem, first, Place);
        if (Roles.Same(hat, Role) || first.Kind == Automation.JobCook) ToStop();
        else ToHat(hat);
    }

    /// <summary>Done with a round: takes the next one, or hangs its hat back and sits down.</summary>
    private void Onward()
    {
        stops.Clear();
        stop = 0;
        if (home == null || !home.Valid)
        {
            Leave();
            return;
        }

        if (Greylings.Next(home, self.position, stops, Role, Place))
        {
            Begin(home, stops);
            return;
        }

        Carry(0);
        int own = Trades.HatOf(home, Place); // its trade's, which it keeps on
        if (!Roles.Same(Role, own) && Overseer.minionsIdle.Value) ToHat(own);
        else GoSit();
    }

    /// <summary>Sets off for the current stop, or finishes the round when there is none left.</summary>
    private void ToStop()
    {
        Want(0);
        while (Busy && stops[stop].Job.Done) stop++;
        if (!Busy)
        {
            Onward();
            return;
        }

        Stop s = stops[stop];
        Carry(s.PickUp ? carrying : s.Job.Kind == Greylings.JobMissing ? 0 : s.Job.Item);
        stopSince = Time.time;
        pause = Retry;
        gave = false;
        side = Reach.First(s);
        sidesSeen = 0;
        Go(State.Errand, Reach.Aim(s, side));
    }

    /// <summary>There is no way to where this should go: takes it, and whatever else was going there, to another chest that will do.</summary>
    private bool Elsewhere()
    {
        if (home == null || stops[stop].PickUp) return false;
        Vector3 shut = stops[stop].Job.To;
        bool any = false;
        for (int i = stop; i < stops.Count; i++)
        {
            Greylings.Job job = stops[i].Job;
            if (stops[i].PickUp || job.Done || job.Elsewhere == null || (job.To - shut).sqrMagnitude > 0.01f) continue;
            if (job.Elsewhere() is not { } other || Enclosure.Known(home, other)) continue;
            job.To = other;
            any |= i == stop;
        }

        return any;
    }

    /// <summary>Someone else did this job: takes it off the round. Others may still need what it was to fetch.</summary>
    private void Skip(Greylings.Job job)
    {
        job.Drop();
        for (int i = stops.Count - 1; i >= stop; i--)
        {
            if (stops[i].Job != job) continue;
            Greylings.Job? other = stops[i].PickUp ? NeedsPickUp(job, i + 1) : null;
            if (other != null) stops[i] = new Stop { Job = other, PickUp = true };
            else stops.RemoveAt(i);
        }
    }

    /// <summary>Another job on the round that counted on this one's pick-up.</summary>
    private Greylings.Job? NeedsPickUp(Greylings.Job job, int from)
    {
        for (int i = from; i < stops.Count; i++)
        {
            Greylings.Job j = stops[i].Job;
            if (j != job && !stops[i].PickUp && !j.Done && Rounds.SharesPickUp(job, j) && !stops.Exists(s => s.PickUp && s.Job == j)) return j;
        }

        return null;
    }

    // ---------------------------------------------------------------- hats

    private void ToHat(int hat)
    {
        hatWanted = Roles.Pick(hat);
        Vector3 side = Quaternion.Euler(0f, Place * 47f % 240f - 120f, 0f) * home!.transform.forward;
        Go(State.ToHat, home.transform.position + side * 1.4f);
    }

    private void StartHat(float now)
    {
        state = State.AtHat;
        lookYaw = YawTo(home!.transform.position);
        Play(Gesture.Reach);
        hatAt = now + MinionRig.HitAt(Gesture.Reach);
        hatEnds = now + MinionRig.Length(Gesture.Reach);
    }

    /// <summary>At the Overseer: reaches up, and has the other hat on, or none.</summary>
    private void ChangeHat(float now)
    {
        TurnTo(lookYaw, TurnRate);
        if (now >= hatAt)
        {
            hatAt = float.MaxValue;
            SetRole(hatWanted);
        }

        if (now < hatEnds) return;
        if (Busy) ToStop();
        else GoSit();
    }
}
