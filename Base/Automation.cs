using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The extensions' automation. Each biome's extension lets the Overseer look after that biome's machines using what
/// is in the base's chests, paid for with favour: offerings sacrificed to the Overseer by hand. Any built biome's
/// offering pays for every older biome too. Runs on the Overseer's owner every few seconds, one job at a time.
/// </summary>
internal static partial class Automation
{
    private static float runWait = -1f;
    public const int JobFuel = 0, JobSmelt = 1, JobRepair = 2, JobFeed = 3, JobCollect = 4, JobHarvest = 5, JobShoo = 6, JobCook = 7, JobTidy = 8, JobStock = 9, JobCraft = 10,
        JobDefend = 11, JobUnload = 12, JobSnow = 13;
    /// <summary>Jobs the automation round goes through, in turn; Shoo is a switch for Defence, and SnowGround finds its own patches.</summary>
    private static readonly int[] Round = { JobFuel, JobSmelt, JobRepair, JobDefend, JobFeed, JobCollect, JobHarvest, JobCook, JobUnload, JobTidy, JobStock,
        JobCraft };
    public static readonly int[] JobLevel = { 1, 2, 3, 5, 2, 2, Tiers.Raids, 3, 3, 3, 3, 6, 2, Tiers.DeepNorth };
    /// <summary>What a minion on this job is doing, for the report: "Loading Spinning wheel".</summary>
    public static readonly string[] JobVerb =
        { "job_fuel", "job_load", "job_repair", "job_feed", "job_collect", "job_harvest", "job_shoo", "job_cook", "job_tidy", "job_stock", "job_craft",
            "job_defend", "job_unload", "job_snow" };

    public static readonly string[] JobKey =
        { "auto_fuel", "auto_smelt", "auto_repair", "auto_feed", "auto_collect", "auto_harvest", "auto_shoo", "auto_cook", "auto_tidy", "auto_stock", "auto_craft",
            "auto_defend", "auto_unload", "auto_snow" };

    // Jobs finished per Overseer, for the welcome-home note.
    private static readonly Dictionary<OverseerTotem, int[]> done = new();

    public static int[] Done(OverseerTotem totem)
    {
        if (!done.TryGetValue(totem, out int[]? counts))
        {
            if (done.Count > 8) Registry.Forget(done);

            done[totem] = counts = new int[JobKey.Length];
        }

        return counts;
    }

    private static float nextRun;
    private static int nextJob, nextFirst;
    private static bool firstTurn; // every other turn is for the jobs that go first, when there are any

    // A job runs a little each frame, within a small time budget, so a big base never makes a hitch.
    private const double BudgetMs = 0.5;
    private static readonly System.Diagnostics.Stopwatch budget = new();
    private static IEnumerator<object?>? running;

    private static bool Over => budget.Elapsed.TotalMilliseconds > BudgetMs;

    private static bool Alive(OverseerTotem totem) => totem != null && totem.Valid;

    /// <summary>One list for each kind: only one job is under way at a time, and none goes through the same kind twice at once.</summary>
    private static class Snapped<T>
    {
        public static readonly List<T> List = new();
    }

    /// <summary>A copy to go through at leisure, starting somewhere else each time: with few minions the first ones would always win.</summary>
    private static List<T> Snap<T>(HashSet<T> set)
    {
        List<T> list = Snapped<T>.List;
        list.Clear();
        list.AddRange(set);
        if (list.Count < 2) return list;
        int from = Random.Range(0, list.Count);
        list.Reverse(0, from);
        list.Reverse(from, list.Count - from);
        list.Reverse();
        return list;
    }

    /// <summary>Per frame from the plugin: carries on the job under way, or starts the next one every few seconds.</summary>
    public static void Tick()
    {
        if (!Access.Ready) return; // the wards may not all be there yet
        if (running == null)
        {
            if (Time.time < nextRun || !Diagnostics.QuietFrame.Ready(ref runWait))
            {
                return;
            }

            // Those get turns of their own in between, so the others don't come round any later.
            int urgent = FirstJob();
            firstTurn = urgent >= 0 && !firstTurn;
            nextRun = Time.time + Mathf.Max(3f, Overseer.automationSeconds.Value / Round.Length) * (urgent >= 0 ? 0.5f : 1f);
            if (firstTurn)
            {
                nextFirst = (System.Array.IndexOf(Round, urgent) + 1) % Round.Length;
                running = Run(urgent, true);
                return;
            }

            // Jobs with nothing loaded to work on (no damaged pieces, no animals, no crops...) are skipped without
            // taking a turn, so the round goes straight to one that can do something.
            int job = -1;
            for (int tries = 0; tries < Round.Length && job < 0; tries++)
            {
                int candidate = Round[nextJob % Round.Length];
                nextJob = (nextJob + 1) % Round.Length;
                if (HasWork(candidate)) job = candidate;
            }

            if (job < 0)
            {
                return;
            }

            running = Run(job);
        }

        budget.Restart();
        bool more;
        try
        {
            more = running.MoveNext();
        }
        catch (System.Exception e)
        {
            Overseer.logger.LogWarning($"Overseer automation: {e.Message}");
            more = false;
        }

        if (!more)
        {
            running = null;
        }
    }

    /// <summary>Makes this job the next one, starting a moment from now (after a raid: the repairs).</summary>
    public static void Soon(int job)
    {
        nextJob = Mathf.Max(0, System.Array.IndexOf(Round, job));
        nextRun = Mathf.Min(nextRun, Time.time + 1f);
    }

    /// <summary>The job exists here: switched on server-wide and unlocked at this base.</summary>
    public static bool Enabled(OverseerTotem totem, int job) =>
        SwitchedOn(job) && Tiers.Has(totem.Tier, JobLevel[job]);

    /// <summary>In the settings, for every base.</summary>
    internal static bool SwitchedOn(int job) => Overseer.JobsRun && Overseer.jobEnabled[job].Value;

    /// <summary>The next job that a base has set to go first and that has something to work on, or -1.</summary>
    private static int FirstJob()
    {
        for (int i = 0; i < Round.Length; i++)
        {
            int job = Round[(nextFirst + i) % Round.Length];
            if (HasWork(job, true)) return job;
        }

        return -1;
    }

    private static IEnumerator<object?> Run(int job, bool onlyFirst = false)
    {
        foreach (OverseerTotem totem in Snap(Registry.Totems))
        {
            if (!Alive(totem) || !Runs(totem, job) || (onlyFirst && Priorities.Of(totem, job) != Priorities.First))
            {
                continue;
            }

            foreach (IEnumerator<object?> part in Parts(totem, job))
            {
                while (part.MoveNext()) yield return null;
                if (!Alive(totem)) break;
            }
        }
    }

    /// <summary>What a job goes through at one base, one after the other. Nothing of it runs before its turn.</summary>
    private static IEnumerator<object?>[] Parts(OverseerTotem totem, int job)
    {
        switch (job)
        {
            case JobFuel: return new[] { FuelFires(totem), FuelOvens(totem) };
            case JobSmelt: return new[] { Smelt(totem), Burn(totem), Brew(totem) };
            case JobRepair: return new[] { Repair(totem) };
            case JobFeed: return new[] { Feed(totem) };
            case JobCook: return new[] { Cook(totem) };
            case JobTidy: return new[] { Tidy(totem) };
            case JobStock: return new[] { Stock(totem) };
            case JobCraft: return new[] { Craft(totem), CraftMissing(totem) };
            case JobDefend: return new[] { Defend(totem) };
            case JobUnload: return new[] { Unload(totem) };
            case JobHarvest: return new[] { Harvest(totem) };
            case JobCollect:
            {
                // Smelters last: they never run dry, and with their piles at the head of the list hives and the like never got a turn.
                var outputs = new List<(Vector3 at, HashSet<string> makes)>();
                return new[] { EmptyHives(totem, outputs), EmptySap(totem, outputs), Tap(totem, outputs), EmptySmelters(totem, outputs), CarryIn(totem, outputs) };
            }
            default: return System.Array.Empty<IEnumerator<object?>>();
        }
    }

    /// <summary>Cheap test: is anything loaded that this job could work on, at any base this machine runs?</summary>
    private static bool HasWork(int job, bool onlyFirst = false)
    {
        bool any = false;
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (Runs(t, job) && (!onlyFirst || Priorities.Of(t, job) == Priorities.First))
            {
                any = true;
                break;
            }
        }

        if (!any) return false;
        return job switch
        {
            JobFuel => Registry.Fires.Count + Registry.Smelters.Count + Registry.CookingStations.Count > 0,
            JobSmelt => Registry.Smelters.Count + Registry.Fermenters.Count > 0,
            JobRepair => Registry.Damaged.Count > 0,
            JobFeed => Registry.Animals.Count > 0,
            JobCook => Registry.CookingStations.Count > 0,
            JobHarvest => Registry.Crops.Count > 0,
            JobDefend => Registry.Turrets.Count + Registry.Shields.Count > 0,
            JobUnload => Registry.Cargo.Count > 0,
            JobTidy or JobStock or JobCraft => Registry.Containers.Count > 0,
            _ => true
        };
    }

    private static bool Allowed(OverseerTotem totem, Component c) =>
        totem.Keeps(c.transform.position) && Tiers.Has(totem.Tier, Tiers.LevelOf(c.gameObject)) && Rules.Greyling(c) && (Overseer.useForeign.Value || !Foreign.Is(c)) &&
        Access.May(totem, c.transform.position);

    internal static bool Runs(OverseerTotem totem, int job) =>
        totem != null && totem.Valid && totem.NView.IsOwner() && Enabled(totem, job) && totem.AutoOn(job) &&
        totem.Favour >= Rules.Costs.Item && totem.Favour >= Priorities.Reserve(totem, job) && !Works.Off(totem, job);

    // Machines a minion is already on its way to, so the next round doesn't send another.
    private static readonly HashSet<object> busy = new();

    /// <summary>
    /// Hands one machine's work to the minions. Skips machines that already have one coming.
    /// <paramref name="item"/> is what the minion is seen carrying, by its shared name; <paramref name="careful"/> work comes
    /// out better from a skilled hand. With <paramref name="hands"/> it isn't put on the list: whoever has the thing does it next.
    /// </summary>
    private static void Do(OverseerTotem totem, object key, int job, Component target, Vector3? start, Vector3 to, System.Func<bool> needed,
        System.Action work, string? item = null, bool careful = false, int role = -1, Hands? hands = null)
    {
        // Nowhere to fetch it from right now: the chest is open, or another PC runs it and has been asked.
        if (Skipped(key) || start is not { } from || (hands == null && Greylings.Full(totem, job)))
        {
            return;
        }

        // Only what this PC runs is worked on; anything else is asked for and done next round. Repairs go through the
        // game's own message and move no items, and what a craft makes isn't an object in the world.
        bool handsOn = job is not (JobRepair or JobCraft);
        if (handsOn && !Handover.Ours(target))
        {
            return;
        }

        if (hands != null && busy.Contains(key))
        {
            // Somebody was to bring it: this one is there sooner. If they were to bring something else, both go.
            if (job == JobCraft || Greylings.Queued(totem, target) is not { } waiting) return;
            if (waiting.ItemName == item) Greylings.Withdraw(waiting);
            else key = HandsKey(target);
        }

        if (role < 0) role = Roles.Of(job, target);
        if (Works.Nobody(totem, Trades.Of(job, target, role)) || !Enclosure.Fits(totem, from, to) || !busy.Add(key))
        {
            return;
        }

        string label = Text.T(JobVerb[job]) + " " + NameOf(target);
        System.Func<bool> stillNeeded = () => (key is not Object o || o != null) && (totem == null || totem.AutoOn(job)) && (hands == null || hands.Any(totem!)) && needed();
        Greylings.Job made = Greylings.Make(totem, job, item, label, from, to, stillNeeded, () =>
        {
            busy.Remove(key);
            learned.Remove(key);
            if (handsOn && !Handover.Ours(target)) return; // changed hands or was opened on the way: next round
            if (totem != null && !totem.AutoOn(job)) return; // it fell in a raid or the job was switched off on the way
            if (totem != null && totem.Favour < Priorities.Reserve(totem, job)) return; // what is left is for other jobs
            justMade = default;
            work();
            if (handsOn && target != null) Handover.SendSoon(target.GetComponent<ZNetView>());
            if (totem != null) Done(totem)[job]++;
        }, () =>
        {
            busy.Remove(key);
            bool gone;
            try
            {
                gone = (key is not Object o || o != null) && !needed();
            }
            catch
            {
                gone = false;
            }

            // Not needed because there is enough by now, or a cart drove off: nobody beat us to it.
            if (job is JobUnload or JobCraft || (job is JobSmelt or JobCook && totem != null && Targets.Any(totem))) gone = false;
            if (hands != null) gone = false; // what it had in its hands is gone, or there was no way
            if (gone) Beaten(key, label, target != null ? target.transform.position : to); // done before we got to it
        }, role, target, careful: careful);
        if (hands == null)
        {
            Greylings.Send(made);
            return;
        }

        made.Hands = hands;
        hands.Next = made;
    }

    private static string NameOf(Component c)
    {
        if (c == null) return "?";
        if (c.GetComponent<Piece>() is { } piece) return Text.Localize(piece.m_name);
        if (c is Container box) return Text.Localize(box.m_name);
        if (c.GetComponent<Character>() is { } ch) return Text.Localize(ch.m_name);
        if (c is ItemDrop drop && drop.m_itemData != null) return Text.Localize(drop.Shared());
        if (c is Pickable p && p.m_itemPrefab != null && p.m_itemPrefab.GetComponent<ItemDrop>() is { } item) return Text.Item(item);
        return Utils.GetPrefabName(c.gameObject);
    }

    /// <summary>Where a minion fetches this item: a base chest holding it that can be used now. The Overseer for no item.</summary>
    private static Vector3? ChestWith(OverseerTotem totem, string item, Access.Dest to, bool shoppingToo = false)
    {
        if (item.Length == 0) return totem.transform.position;
        Container? c = RemoteWork.SourceOf(totem, item, to, shoppingToo);
        return c != null ? c.transform.position : null;
    }

    /// <summary>The same, or where it has the thing from already.</summary>
    private static Vector3? From(OverseerTotem totem, string item, Access.Dest to, Hands? hands) => hands != null ? hands.At : ChestWith(totem, item, to);

    /// <summary>Takes up to this many from the chests, or out of a minion's hands, as far as the favour pays for, and spends it.</summary>
    private static int Take(OverseerTotem totem, string item, int amount, Access.Dest to, Hands? hands = null)
    {
        float cost = Rules.Costs.Item;
        int affordable = cost > 0f ? Mathf.FloorToInt(totem.Favour / cost) : amount;
        int most = Mathf.Min(amount, affordable), got = 0;
        if (hands?.Haul != null) got = hands.Take(most);
        else if (hands != null)
        {
            got = most > 0 ? RemoteWork.Take(null, totem, item, Mathf.Min(most, hands.Left), to) : 0;
            hands.Left -= got;
            hands.Gave |= got > 0;
        }
        else if (most > 0) got = RemoteWork.Take(null, totem, item, most, to);

        if (got > 0)
        {
            totem.Spend(got * cost);
        }

        return got;
    }
}
