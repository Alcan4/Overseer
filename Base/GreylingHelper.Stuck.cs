using UnityEngine;

namespace Overseer.Base;

/// <summary>What it does when there is no way.</summary>
public partial class GreylingHelper
{
    private bool gave; // it is one of those that wait for this stop
    private float lastShrug = -100f;
    private float stopSince, retryAt; // when it set off for this stop, and when to look for a way again
    private float nextWait;
    private const float Retry = 20f;
    private float pause = Retry; // each look takes a few searches, so the next one comes later and later
    private int lost; // times in a row it got nowhere

    /// <summary>
    /// Got stuck, or there is no way there. It waits (see <see cref="WaitOut"/>). One that can't get to its seat sits down
    /// where it is.
    /// </summary>
    private void Lost(float now)
    {
        pace = 0f;
        if (state == State.ToHat)
        {
            SetRole(hatWanted);
            if (Busy) ToStop();
            else GoSit();
        }
        else if (Busy) LostOnErrand(now, stops[stop]);
        else if (chair != null) NoWay();
        else if ((self.position - home!.transform.position).sqrMagnitude < 30f * 30f) StartRest(now);
        else Leave();
    }

    private void LostOnErrand(float now, Stop s)
    {
        if (s.Job.Kind == Automation.JobSnow)
        {
            // Snow on a cliff or among rocks stays there.
            SnowGround.NoWay(s.At);
            Skip(s.Job);
            ToStop();
            return;
        }

        bool raid = home != null && Defence.UnderRaid(home);
        if (home != null && !raid) Enclosure.Blocked(home, s, Why(), now - Doorways.Kept < 1f, gave);
        if (Elsewhere())
        {
            ToStop();
            return;
        }

        // What it has in its hands goes into the chest then.
        if (s.Job.Hands != null)
        {
            Skip(s.Job);
            ToStop();
            return;
        }

        if (now - lastShrug > 10f)
        {
            lastShrug = now;
            Play(Gesture.Shrug);
        }

        // Enough of them wait at such places already. This job comes up again.
        if (home != null && !raid && !gave && Greylings.Stuck(home) >= Enclosure.AtOnce(home))
        {
            s.Job.Abandon();
            Skip(s.Job);
            if (++lost >= 3) Leave(); // it is the one shut in somewhere: another one comes out at the Overseer
            else ToStop();
            return;
        }

        if (!raid) HandOn(s);
        gave = true;
        state = State.Waiting;
        retryAt = now + pause;
        pause *= 2f;
        nextWait = 0f;
    }

    /// <summary>It will stand here for a while: the rest of its round, as far as that doesn't come by here, is for whoever is free.</summary>
    private void HandOn(Stop here)
    {
        for (int i = stops.Count - 1; i > stop; i--)
        {
            Greylings.Job job = stops[i].Job;
            if (job == here.Job || (job.To - here.At).sqrMagnitude < 0.01f || (here.PickUp && Rounds.SharesPickUp(here.Job, job))) continue;
            if (!stops[i].PickUp) Greylings.Return(job); // each job has one such stop
            stops.RemoveAt(i);
        }
    }

    /// <summary>What was in the way, for whoever looks into it.</summary>
    private string Why()
    {
        Stop s = stops[stop];
        string way = path.Count == 0 ? "no way at all" : $"the way {(whole ? "is whole" : "stops")} {Vector3.Distance(path[path.Count - 1], s.At):0.0} m off";
        string doors = Time.time - Doorways.Kept < 1f ? $"; a door is kept shut by {Doorways.KeptBy}" : tries.Count > 0 ? $"; {tries.Count} doors looked at" : "";
        if (climbs.Count > 0) doors += $"; {climbs.Count} ladders and gaps looked at, the first from {climbs[0].Low:0.0} to {climbs[0].High:0.0}";
        return $"{(s.PickUp ? "fetching at" : "going to")} {s.At:0.0} from {self.position:0.0}, {way}{doors}{(Reach.Strict(s) ? "; in between: " + Reach.Between : "")}";
    }

    /// <summary>
    /// There is no way to this stop: looks again now and then, and after the full patience does it from where it stands.
    /// That is always slower than walking. Not at all while the minions are shut in.
    /// </summary>
    private void WaitOut(float now)
    {
        if (now < nextWait) return;
        Stop s = stops[stop];
        if (home != null && Enclosure.Shut(home))
        {
            Skip(s.Job);
            ToStop();
            return;
        }

        float walk = Unseen.Walk(self.position, s.At);
        // Doors stay shut during a raid, which is not their fault.
        bool raid = s.Job.Kind == Automation.JobDefend && home != null && Defence.UnderRaid(home);
        if (now < stopSince + (raid ? walk : Enclosure.Costs(walk)))
        {
            nextWait = now + 0.25f;
            if (now < retryAt) return;
            state = State.Errand;
            used.Clear();
            side = (side + 1) % Reach.Sides;
            AskPath(Reach.Aim(s, side));
            return;
        }

        // The way back first: it takes a few frames.
        if (!Greylings.TakePathSlot(this)) return;
        Ways.Result back = Homewards();
        if (back == Ways.Result.Later || !Greylings.TakeWorkSlot()) return;
        if (home != null && !raid) Enclosure.Afar(home, s);
        if (s.PickUp)
        {
            carrying = s.Job.Item;
        }
        else
        {
            if (home != null && !raid) Enclosure.Tell(home, s.Job.Label);
            if (!s.Job.StillNeeded()) s.Job.Drop();
            else s.Job.Finish(Place);
            carrying = 0;
        }

        stop++;
        if (++lost >= 3 || back == Ways.Result.No) Leave(); // stuck, or shut in somewhere: another one comes out at the Overseer
        else ToStop();
    }

    /// <summary>It can get back to the Overseer.</summary>
    private Ways.Result Homewards()
    {
        if (home == null) return Ways.Result.No;
        if ((self.position - home.transform.position).sqrMagnitude < 9f) return Ways.Result.Yes;
        Ways.Result way = Search(home.transform.position, false);
        return way == Ways.Result.Yes && (path[path.Count - 1] - home.transform.position).sqrMagnitude >= 16f ? Ways.Result.No : way;
    }
}
