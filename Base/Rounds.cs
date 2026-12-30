using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>One place a minion goes on its round, to pick something up or to do a job.</summary>
internal struct Stop
{
    public Greylings.Job Job;
    public bool PickUp;

    public Vector3 At => PickUp ? Job.From : Job.To;
}

/// <summary>
/// Plans a minion's round out of the waiting jobs: one trip to the chest for all the torches that need the same wood,
/// several piles into one chest, repairs from one to the next, then whatever else is close by. A minion goes for its own
/// station's jobs first, and big hauls and repairs are shared out over all that are free.
/// </summary>
internal static class Rounds
{
    /// <summary>Jobs on one round. More would leave the last ones waiting too long; the Flametal Engine's big crew can take it.</summary>
    private const int Max = 4, MaxLong = 6;
    private const int OwnHat = -2; // instead of a station's: this one keeps its trade's hat on, so no job costs it a way to another
    private const int MaxForeign = 2; // for a minion with another trade

    private static int Most(List<Greylings.Job> waiting) => waiting.Count > 0 && Tiers.Has(waiting[0].Totem.Tier, Tiers.LongRounds) ? MaxLong : Max;

    private const float Near = 25f;
    private const float NearerPerSecond = 1f; // metres nearer a job counts for each second it has waited
    private const float RankUpSeconds = 120f; // a job that comes later moves up after this long, so it gets its turn some time
    private const float SamePlace = 1f;
    private const float RankDetour = 10f; // metres further a minion goes for a job that comes before another

    private const float WorkDetour = 20f; // the same for each step of its own priorities

    private static readonly List<Greylings.Job> picked = new();

    /// <summary>These jobs have nothing to fetch first: repairs, snow, and crops whose seed isn't known.</summary>
    internal static bool Straight(Greylings.Job j) => j.Kind is Automation.JobRepair or Automation.JobSnow or Greylings.JobMissing ||
        (j.Kind == Automation.JobHarvest && j.Item == 0);

    /// <summary>Hauls and repairs: more hands make these quicker.</summary>
    public static bool Shared(Greylings.Job j) =>
        j.Kind is Automation.JobRepair or Automation.JobCollect or Automation.JobTidy or Automation.JobStock or >= 11 and < Greylings.JobMissing;

    /// <summary>How many waiting jobs one of a crew this big should take, so the others get their share.</summary>
    public static int Share(List<Greylings.Job> waiting, int crew)
    {
        int n = 0, max = Most(waiting);
        foreach (Greylings.Job j in waiting) if (Shared(j)) n++;
        return n < 3 ? max : Mathf.Clamp(Mathf.CeilToInt(n / (float)Mathf.Max(1, crew)), 1, max);
    }

    private static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < SamePlace * SamePlace;

    /// <summary>Fetches the same thing from the same chest, so it needs no pick-up of its own.</summary>
    public static bool SharesPickUp(Greylings.Job a, Greylings.Job b) => a.Item != 0 && a.Item == b.Item && Same(a.From, b.From);

    /// <summary>Takes the nearest waiting job (or one that can't wait) and what goes well with it, and fills in the stops in order.</summary>
    /// <param name="role">The station whose hat the minion wears now; -1 for none.</param>
    /// <param name="crew">How many could share the work.</param>
    /// <param name="place">Whose round it is. It takes nothing that is left to somebody better, so there may be nothing for it.</param>
    public static bool Plan(List<Greylings.Job> waiting, Vector3 from, List<Stop> stops, int role, int crew, int place)
    {
        int share = Share(waiting, crew), max = Most(waiting);
        stops.Clear();
        picked.Clear();
        if (!Overseer.minionHats.Value || waiting.Count > 0 && Trades.HatOf(waiting[0].Totem, place) >= 0) role = OwnHat;
        Greylings.Job? first = null;
        while (first == null && waiting.Count > 0)
        {
            int i = First(waiting, from, role, place);
            if (i < 0) return false;
            first = Accept(waiting, i);
        }

        if (first == null)
        {
            return false;
        }

        picked.Add(first);
        int most = Shared(first) ? share : max;
        bool foreign = Trades.Foreign(first, place);
        if (foreign) most = Mathf.Min(most, MaxForeign); // back soon, for its own trade
        if (first.Role >= 0 && role != OwnHat) role = first.Role; // it gets that hat
        bool wait = Waits(first); // a round is all to places they get to, or all to places they don't: one wait would hold up the rest
        Vector3 end;
        if (Straight(first))
        {
            stops.Add(new Stop { Job = first });
            end = first.To;
        }
        else
        {
            // Others for the same chest, at either end.
            Gather(waiting, j => !Straight(j) && SharesPickUp(first, j) && Waits(j) == wait && !Leaves(j, place), most);
            if (picked.Count > 1)
            {
                stops.Add(new Stop { Job = first, PickUp = true });
                end = Append(stops, first.From, false);
            }
            else
            {
                Gather(waiting, j => !Straight(j) && Same(first.To, j.To) && Waits(j) == wait && !Leaves(j, place), most);
                end = Append(stops, first.From, true);
                foreach (Greylings.Job j in picked) stops.Add(new Stop { Job = j });
                end = first.To;
            }
        }

        // Then whatever starts closest to where that ends.
        for (int count = picked.Count; count < most && !wait; count++)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < waiting.Count; i++)
            {
                float d = Vector3.Distance(Begins(waiting[i]), end);
                if (d > Near || Waits(waiting[i]) || Leaves(waiting[i], place) || (!foreign && Trades.Foreign(waiting[i], place))) continue;
                d += Extra(waiting[i], role) + Trades.Far(waiting[i], place) + Priorities.Rank(waiting[i].Totem, waiting[i].Kind) * RankDetour +
                     Works.Of(place, waiting[i].Skill) * WorkDetour;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }

            if (best < 0) break;
            if (Accept(waiting, best) is not { } next)
            {
                count--; // gone already: look for another
                continue;
            }

            if (!Straight(next)) stops.Add(new Stop { Job = next, PickUp = true });
            stops.Add(new Stop { Job = next });
            end = next.To;
        }

        picked.Clear();
        return true;
    }

    /// <summary>The one to start with; -1 when all of it is left to others.</summary>
    private static int First(List<Greylings.Job> waiting, Vector3 from, int role, int place)
    {
        int best = -1, bestRank = int.MaxValue;
        float bestD = float.MaxValue;
        for (int i = 0; i < waiting.Count; i++)
        {
            Greylings.Job j = waiting[i];
            if (Leaves(j, place)) continue;
            if (Urgent(j)) return i;
            float waited = Time.time - j.Since;
            int rank = Rank(Works.Of(place, j.Skill), Priorities.Rank(j.Totem, j.Kind), waited); // what this minion does first, then the base, then the nearest
            float d = Vector3.Distance(Begins(j), from) + Extra(j, role) + Trades.Far(j, place) - waited * NearerPerSecond;
            if (Waits(j)) d += Overseer.helperPatience.Value * NearerPerSecond; // what can be done comes first
            if (rank < bestRank || (rank == bestRank && d < bestD))
            {
                bestRank = rank;
                bestD = d;
                best = i;
            }
        }

        return best;
    }

    /// <summary>Food on the fire, and ballistas during a raid.</summary>
    internal static bool Urgent(Greylings.Job j) => j.Kind == Automation.JobCook || (j.Kind == Automation.JobDefend && Defence.UnderRaid(j.Totem));

    /// <summary>It isn't this minion's to do: somebody much better does it, or a player said so.</summary>
    internal static bool Leaves(Greylings.Job j, int place) => Works.Refuses(j, place) || Trades.Leaves(j, place);

    internal static int Rank(int rank, float waited) => Mathf.Max(0, rank - (int)(waited / RankUpSeconds));

    /// <summary>
    /// The minion's own priority for this work, then the base's for the job. Waiting moves a job up, but never before what this
    /// minion is to do first.
    /// </summary>
    internal static int Rank(int work, int rank, float waited)
    {
        const int ranks = 3;
        return Mathf.Max(Mathf.Min(work, Works.Usual) * ranks, work * ranks + rank - (int)(waited / RankUpSeconds));
    }

    private static float Extra(Greylings.Job j, int role) => j.Role < 0 || role == OwnHat || Roles.Same(j.Role, role) ? 0f : Roles.Detour;

    /// <summary>Nobody got there the last time, so whoever goes will most likely stand there for the full patience.</summary>
    private static bool Waits(Greylings.Job j) => Greylings.Far(j.Totem, j);

    private static Vector3 Begins(Greylings.Job j) => Straight(j) ? j.To : j.From;

    /// <summary>Takes a job off the waiting list; null if it isn't worth doing any more.</summary>
    private static Greylings.Job? Accept(List<Greylings.Job> waiting, int i)
    {
        Greylings.Job job = waiting[i];
        waiting.RemoveAt(i);
        if (Enclosure.Off(job))
        {
            job.Abandon();
            return null;
        }

        if (job.StillNeeded()) return job;
        job.Drop();
        return null;
    }

    private static void Gather(List<Greylings.Job> waiting, System.Predicate<Greylings.Job> fits, int most)
    {
        for (int i = 0; i < waiting.Count && picked.Count < most;)
        {
            if (!fits(waiting[i])) i++;
            else if (Accept(waiting, i) is { } job) picked.Add(job);
        }
    }

    /// <summary>Adds a stop for each picked job, always the nearest next. Returns where that ends.</summary>
    private static Vector3 Append(List<Stop> stops, Vector3 at, bool pickUp)
    {
        int from = stops.Count;
        foreach (Greylings.Job j in picked) stops.Add(new Stop { Job = j, PickUp = pickUp });
        for (int i = from; i < stops.Count; i++)
        {
            int best = i;
            for (int k = i + 1; k < stops.Count; k++)
            {
                if ((stops[k].At - at).sqrMagnitude < (stops[best].At - at).sqrMagnitude) best = k;
            }

            (stops[i], stops[best]) = (stops[best], stops[i]);
            at = stops[i].At;
        }

        return at;
    }
}
