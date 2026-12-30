using System;
using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Overseer.Base;

/// <summary>
/// The Overseer's minions: small one-eyed creatures that live in the base. While a player is near, as many as the settings
/// give a base of its level are out; they sit by a fire or under a roof until there is a job, fetch the hat of the station it
/// belongs to from the Overseer and walk the job (from a chest to a machine, or from a machine's output to a chest), up to four on one round.
/// They are the ones doing the work: a base never has more rounds going at once than it has minions, and the rest waits
/// its turn. While nobody is near to see them, or they are switched off, the same number of hands does the same rounds in
/// the time the walk would take (see <see cref="Unseen"/>).
/// </summary>
internal static partial class Greylings
{
    public const string PrefabName = "overseer_greyling";
    private const float SeenRange = 60f;
    private const int MostWaiting = 12; // of one kind, so a hundred repairs don't keep the fires waiting
    private const float GatherTime = 1.5f; // jobs found in one go get this long to pile up, so they can share a round
    private const float LeaveRange = 25f; // this much further away before they go in again, so they don't come and go

    /// <summary>Not work: goes to look at a machine that lacks something the chests don't have, and shows what.</summary>
    internal const int JobMissing = 100;

    private static GameObject? prefab;
    private static GameObject? holder;
    private static bool dressed;
    private static readonly Dictionary<OverseerTotem, List<GreylingHelper>> out_ = new();
    private static readonly Dictionary<OverseerTotem, List<Job>> waiting = new();
    private static readonly Dictionary<OverseerTotem, float> nextSpawn = new();

    /// <summary>The prefab, from the plugin's Awake: the model from the asset bundle with a network view and the minion's script on it.</summary>
    public static void Register()
    {
        AssetBundle? bundle = PieceManager.PiecePrefabManager.RegisterAssetBundle("overseer");
        GameObject? model = bundle != null ? bundle.LoadAsset<GameObject>("ov_minion") : null;
        if (model == null)
        {
            Overseer.logger.LogWarning("The minion model is missing; the Overseer's minions are off.");
            return;
        }

        holder = new GameObject("OverseerGreylingPrefab");
        holder.SetActive(false);
        Object.DontDestroyOnLoad(holder);
        prefab = new GameObject(PrefabName);
        prefab.transform.SetParent(holder.transform, false);
        Object.Instantiate(model, prefab.transform, false).name = GreylingHelper.Visual;
        ZNetView nview = prefab.AddComponent<ZNetView>();
        nview.m_persistent = false; // never saved: a minion left behind by a disconnect just goes away
        prefab.AddComponent<ZSyncTransform>();
        prefab.AddComponent<GreylingHelper>();
        PieceManager.PiecePrefabManager.AddRuntimePrefab(prefab);
        HatMeshes.Load();
    }

    /// <summary>What needs the game's own prefabs: the puff, and the layer that nothing bumps into.</summary>
    public static void Dress(ZNetScene scene)
    {
        if (dressed || prefab == null) return;
        dressed = true;
        Puffs.Find(scene);
        int layer = Mathf.Max(0, LayerMask.NameToLayer("character_noenv"));
        foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    // Only one minion works out its way per frame: finding a path can take a couple of milliseconds.
    private static int pathFrame = -1;

    internal static bool TakePathSlot(object? who = null)
    {
        if (pathFrame == Time.frameCount || Effects.Now || Ways.Taken(who))
        {
            return false;
        }

        pathFrame = Time.frameCount;
        return true;
    }

    private static int workFrame = -1;

    /// <summary>One job is done in a frame: each moves items, and some have the game put up an effect.</summary>
    internal static bool TakeWorkSlot()
    {
        if (workFrame == Time.frameCount || Effects.Now) return false;
        workFrame = Time.frameCount;
        return true;
    }

    /// <summary>How many minions a base of this level has.</summary>
    internal static int Crew(OverseerTotem totem) => Mathf.Max(1, Overseer.minionCount[Tiers.Effective(totem.Tier) - 1].Value);

    /// <summary>How many of them are there to work: those that aren't away.</summary>
    internal static int Home(OverseerTotem totem)
    {
        int crew = Crew(totem), gone = Away.Gone(totem) & (int)((1L << crew) - 1L);
        for (; gone != 0; gone &= gone - 1) crew--;
        return crew;
    }

    /// <summary>The one on this place goes away now. What it was on goes to the others.</summary>
    internal static void Dismiss(OverseerTotem totem, int place)
    {
        Unseen.Dismiss(totem, place);
        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) return;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            GreylingHelper h = list[i];
            if (h == null || h.Place != place) continue;
            list.RemoveAt(i);
            h.Leave();
        }
    }

    /// <summary>Rounds under way in this base, whether anybody can see them or not.</summary>
    private static int AtWork(OverseerTotem totem)
    {
        int n = Unseen.Count(totem);
        if (out_.TryGetValue(totem, out List<GreylingHelper>? list))
        {
            foreach (GreylingHelper h in list) if (h != null && h.HasJob) n++;
        }

        return n;
    }

    /// <summary>Jobs taken on or under way at places no minion got to the last time.</summary>
    internal static int Unreached(OverseerTotem totem)
    {
        int n = Unseen.Unreached(totem);
        if (waiting.TryGetValue(totem, out List<Job>? queue)) foreach (Job j in queue) if (Far(totem, j)) n++;
        if (out_.TryGetValue(totem, out List<GreylingHelper>? list)) foreach (GreylingHelper h in list) if (h != null) n += h.Unreached(totem);
        return n;
    }

    internal static bool Far(OverseerTotem totem, Job j) => !j.Done && (Enclosure.Known(totem, j.To) || (!Rounds.Straight(j) && Enclosure.Known(totem, j.From)));

    /// <summary>Minions of this base that stand somewhere without a way on.</summary>
    internal static int Stuck(OverseerTotem totem)
    {
        int n = 0;
        if (out_.TryGetValue(totem, out List<GreylingHelper>? list)) foreach (GreylingHelper h in list) if (h != null && h.Stuck) n++;
        return n;
    }

    /// <summary>Enough of this kind is waiting already; the rest comes up again on a later round.</summary>
    internal static bool Full(OverseerTotem totem, int kind)
    {
        if (!waiting.TryGetValue(totem, out List<Job>? queue)) return false;
        int n = 0;
        foreach (Job j in queue) if (j.Kind == kind) n++;
        return n >= MostWaiting;
    }

    /// <summary>
    /// Jobs a minion couldn't get to go back to waiting, or are let go when this PC no longer runs the base. So are those for what it
    /// had in its hands: that is somewhere else now.
    /// </summary>
    internal static void Return(Job job)
    {
        if (job.Done) return;
        if (job.Hands != null || job.Totem == null || !job.Totem.Valid || !job.Totem.NView.IsOwner())
        {
            job.Abandon();
            return;
        }

        Waiting(job.Totem).Add(job);
    }

    internal static bool Seen(Vector3 a, Vector3 b)
    {
        foreach (Player p in Player.GetAllPlayers())
        {
            if (p != null && (Vector3.Distance(p.transform.position, a) < SeenRange || Vector3.Distance(p.transform.position, b) < SeenRange))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts a job on the list, for the next minion that comes free.</summary>
    public static void Send(Job job) => Waiting(job.Totem).Add(job); // sent out from Tick, not here, so a job round never pays for a spawn

    public static Job Make(OverseerTotem totem, int kind, string? item, string label, Vector3 from, Vector3 to, Func<bool> needed, Action work, Action dropped,
        int role = -1, Component? target = null, List<ItemDrop>? things = null, Func<Vector3?>? elsewhere = null, bool careful = false)
    {
        return new Job
        {
            Totem = totem, Kind = kind, Label = label, Role = role >= 0 ? role : Roles.Of(kind, null), Since = Time.time,
            From = from, To = to, Target = target, Things = things,
            ItemName = item ?? "", Item = kind == Automation.JobRepair ? HammerHash : CarriedItem.HashOf(item),
            Needed = needed, Work = work, Dropped = dropped, Elsewhere = elsewhere, Skill = Trades.Of(kind, target, role), Careful = careful && Overseer.skillCounts.Value
        };
    }

    /// <summary>The job at this machine that nobody has started on, if there is one.</summary>
    internal static Job? Queued(OverseerTotem totem, Component target)
    {
        if (!waiting.TryGetValue(totem, out List<Job>? queue)) return null;
        foreach (Job j in queue) if (!j.Done && j.Kind != JobMissing && ReferenceEquals(j.Target, target)) return j;
        return null;
    }

    /// <summary>Takes a job off the list that somebody else sees to.</summary>
    internal static void Withdraw(Job job)
    {
        Waiting(job.Totem).Remove(job);
        job.Abandon();
    }

    private static List<Job> Waiting(OverseerTotem totem)
    {
        if (!waiting.TryGetValue(totem, out List<Job>? queue)) waiting[totem] = queue = new List<Job>();
        return queue;
    }

    // When each base last had somebody go and look at a missing item: once every few minutes is plenty.
    private static readonly Dictionary<(OverseerTotem, string), float> shown = new();
    private const float ShowAgain = 300f;

    /// <summary>
    /// A machine can't be served because the chests lack this item: somebody goes there, shrugs and shows it. Costs a
    /// dictionary lookup when it was shown a while ago.
    /// </summary>
    public static void Missing(OverseerTotem totem, int kind, Component target, string item)
    {
        if (!Overseer.helperMissing.Value || !Overseer.helpers.Value || prefab == null || item.Length == 0 || !AnyOut(totem) ||
            (shown.TryGetValue((totem, item), out float at) && Time.time < at) || !Seen(target.transform.position, target.transform.position))
        {
            return;
        }

        if (shown.Count > 64) shown.Clear();
        shown[(totem, item)] = Time.time + ShowAgain;
        Vector3 there = target.transform.position;
        Send(Make(totem, JobMissing, item, Text.T("job_missing", Text.Localize(item)), there, there,
            () => target != null && RemoteWork.InChests(totem, item) <= 0, () => { }, () => { }, Roles.Of(kind, target)));
    }

    private static readonly List<Stop> round = new();
    internal static readonly int HammerHash = "Hammer".GetStableHashCode();

    /// <summary>Plans the next round for a minion that has just finished one. False when nothing is waiting.</summary>
    internal static bool Next(OverseerTotem totem, Vector3 from, List<Stop> stops, int role, int place)
    {
        stops.Clear();
        if (totem == null || !totem.Valid || !totem.NView.IsOwner() || Away.Is(totem, place) || AtWork(totem) >= Home(totem) || !waiting.TryGetValue(totem, out List<Job>? queue) ||
            queue.Count == 0) return false;
        // The one asking doesn't count as free yet. What is left to somebody better goes out with them, or later with anybody.
        out_.TryGetValue(totem, out List<GreylingHelper>? list);
        Trades.Look(totem, p => p == place || Ready(totem, list, p));
        return Rounds.Plan(queue, from, stops, role, 1 + Hands(totem), place);
    }

    /// <summary>The one on this place in the crew could take a round now, or come out for it.</summary>
    private static bool Ready(OverseerTotem totem, List<GreylingHelper>? list, int place)
    {
        if (Away.Is(totem, place)) return false;
        if (list != null) foreach (GreylingHelper h in list) if (h != null && h.Place == place) return h.Free;
        return !Overseer.minionsIdle.Value && !Unseen.Has(totem, place);
    }

    /// <summary>The same while nobody is out to be seen.</summary>
    private static bool Resting(OverseerTotem totem, List<GreylingHelper> list, int place)
    {
        if (Away.Is(totem, place)) return false;
        foreach (GreylingHelper h in list) if (h != null && h.Place == place && h.HasJob) return false;
        return !Unseen.Has(totem, place);
    }

    /// <summary>Someone is out to do a job, or can come out for it.</summary>
    private static bool AnyOut(OverseerTotem totem) =>
        Overseer.minionsIdle.Value ? out_.TryGetValue(totem, out List<GreylingHelper>? list) && list.Count > 0 : Home(totem) > 0;

    /// <summary>How many are free to share the waiting work, or can still come out for it.</summary>
    private static int Hands(OverseerTotem totem)
    {
        int free = 0;
        if (out_.TryGetValue(totem, out List<GreylingHelper>? list))
        {
            foreach (GreylingHelper h in list) if (h != null && h.Free) free++;
        }

        return Overseer.minionsIdle.Value ? free : free + Mathf.Max(0, Home(totem) - (list?.Count ?? 0) - Unseen.Count(totem));
    }

    /// <summary>The hat for a job: its own, or the Tally Post's when the station it comes from isn't built yet.</summary>
    internal static int HatFor(OverseerTotem totem, Job job) => HatAt(totem, job.Role);

    internal static int HatAt(OverseerTotem totem, int role)
    {
        if (!Overseer.minionHats.Value) return -1;
        int level = Tiers.Effective(totem.Tier);
        if (level < 2) return -1;
        return role >= Roles.Count || (role >= 0 && role < level - 1) ? role : Roles.Tally;
    }

    /// <summary>The hat this minion wears for a job: its own trade's once it has one, whatever the job.</summary>
    internal static int HatFor(OverseerTotem totem, Job job, int place) => Trades.HatOf(totem, place) is >= 0 and var own ? own : HatFor(totem, job);

    /// <summary>
    /// The free minion for this job: the one that gets there soonest, counting the way past the Overseer for another hat, what it
    /// is good at and whether that is its trade. Work that needs a skilled hand only goes to one of the best that are free.
    /// </summary>
    private static GreylingHelper? Free(OverseerTotem totem, List<GreylingHelper> list, Job job)
    {
        float fromHome = Vector3.Distance(totem.transform.position, job.From);
        GreylingHelper? best = null;
        float bestD = float.MaxValue;
        foreach (GreylingHelper h in list)
        {
            if (!h.Free || Works.Refuses(job, h.Place) || Trades.Outdone(job, h.Place)) continue;
            float d = Works.Of(h.Place, job.Skill) * PerWork + Trades.Far(job, h.Place) + (Roles.Same(h.Role, HatFor(totem, job, h.Place)) ? Vector3.Distance(h.transform.position, job.From) :
                Vector3.Distance(h.transform.position, totem.transform.position) + fromHome);
            if (d < bestD)
            {
                bestD = d;
                best = h;
            }
        }

        return best;
    }

    private const float PerWork = 1000f; // metres: who does this kind of work sooner goes, wherever they are

    private static float Later(Job job, int place) => Works.Of(place, job.Skill) * PerWork + Trades.Far(job, place);

    /// <summary>The place in the crew whose minion should come out for this job, of those that aren't out; -1 when all are.</summary>
    private static int PlaceFor(OverseerTotem totem, Job job, Func<int, bool> free)
    {
        int best = -1;
        for (int place = 0; place < Crew(totem); place++)
        {
            if (free(place) && !Away.Is(totem, place) && !Works.Refuses(job, place) && !Trades.Outdone(job, place) && (best < 0 || Later(job, place) < Later(job, best))) best = place;
        }

        return best;
    }

    /// <summary>The job somebody is sent out for: food on the fire, else the oldest. Null while all of them are left to a better one that is busy.</summary>
    private static Job? Lead(List<Job> queue)
    {
        Job? lead = null;
        foreach (Job job in queue)
        {
            if (Works.Waits(job) || Trades.Kept(job)) continue;
            if (Rounds.Urgent(job)) return job;
            if (lead == null || job.Since < lead.Since) lead = job;
        }

        return lead;
    }

    /// <summary>Per frame: sends out waiting jobs as minions come free. Cheap when there is nothing to do.</summary>
    public static void Tick()
    {
        Moments.Tick();
        Muster();
        Doorways.Tick();
        Unseen.Tick();
        Enclosure.Tick();
        // Nobody notices a job that waits a tenth of a second longer.
        if (waiting.Count == 0 || Time.time < nextTurn) return;
        nextTurn = Time.time + 0.1f;
        gone.Clear();
        foreach (KeyValuePair<OverseerTotem, List<Job>> kv in waiting)
        {
            OverseerTotem totem = kv.Key;
            List<Job> queue = kv.Value;
            if (totem == null || !totem.Valid || !totem.NView.IsOwner())
            {
                // The Overseer is gone or someone else runs it now: let the waiting jobs go (they come round again).
                foreach (Job job in queue) job.Drop();
                queue.Clear();
            }

            if (queue.Count > 0) SendOut(totem!, queue);
            if (queue.Count == 0) gone.Add(totem!);
        }

        foreach (OverseerTotem t in gone)
        {
            waiting.Remove(t);
            if (t != null && t.Valid) continue;
            out_.Remove(t!);
            nextSpawn.Remove(t!);
        }
    }

    private static readonly List<OverseerTotem> gone = new(); // with nothing waiting any more

    /// <summary>Drops the jobs that no minion of the base does any more. They come round again when one does.</summary>
    private static void LetGo(OverseerTotem totem, List<Job> queue)
    {
        bool all = Home(totem) == 0;
        for (int i = queue.Count - 1; i >= 0; i--)
        {
            Job job = queue[i];
            if (!all && !Works.Nobody(totem, job.Skill)) continue;
            queue.RemoveAt(i);
            job.Drop();
        }
    }

    /// <summary>Gives the waiting work of a base to the next one that is free. One at a time, a moment apart, so they don't come out in a stream.</summary>
    private static void SendOut(OverseerTotem totem, List<Job> queue)
    {
        if (Works.Nobody(totem) != 0 || Home(totem) == 0)
        {
            LetGo(totem, queue);
            if (queue.Count == 0) return;
        }

        Job oldest = queue[0];
        foreach (Job job in queue) if (job.Since < oldest.Since) oldest = job;
        float now = Time.time;
        if (now - oldest.Since < GatherTime || (nextSpawn.TryGetValue(totem, out float at) && now < at)) return;
        int crew = Home(totem), busy = AtWork(totem);
        if (busy >= crew) return;

        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) out_[totem] = list = new List<GreylingHelper>();
        list.RemoveAll(h => h == null);
        if (!Shown || !PlayerNear(totem, list.Count > 0))
        {
            bool Rests(int place) => Resting(totem, list, place);
            Trades.Look(totem, Rests);
            if (Lead(queue) is not { } next || PlaceFor(totem, next, Rests) is not (>= 0 and var hand)) return;
            Enclosure.Unseen = true;
            bool any = Rounds.Plan(queue, totem.transform.position, round, Trades.HatOf(totem, hand), crew - busy, hand);
            Enclosure.Unseen = false;
            if (!any) return;
            nextSpawn[totem] = now + Random.Range(0.3f, 0.7f);
            Unseen.Begin(totem, hand, round);
            return;
        }

        Trades.Look(totem, place => Ready(totem, list, place));
        if (Lead(queue) is not { } lead) return;
        GreylingHelper? free = Free(totem, list, lead);
        if (free == null && (Overseer.minionsIdle.Value || list.Count >= crew)) return; // no other one comes out
        int who = free != null ? free.Place : PlaceFor(totem, lead, place => !list.Exists(h => h.Place == place) && !Unseen.Has(totem, place));
        if (who < 0) return;
        Vector3 from = free != null ? free.transform.position : totem.transform.position;
        if (!Rounds.Plan(queue, from, round, free != null ? free.Role : Trades.HatOf(totem, who), Hands(totem), who)) return;
        float gap = Overseer.helperStagger.Value;
        nextSpawn[totem] = now + Random.Range(gap * 0.6f, gap * 1.4f);
        (free != null ? free : Spawn(totem, who)).Begin(totem, round);
    }

    /// <summary>They can be seen at all: not switched off, and their model is there.</summary>
    private static bool Shown => Overseer.helpers.Value && prefab != null && dressed;

    private static float nextMuster, nextTurn;
    private static GreylingHelper? arrived; // just made, and not looking for a seat yet

    /// <summary>
    /// A few times a second: brings one out where a base with a player near has too few, or lets one go where it has too
    /// many. With idle minions switched off, only those with a job stay.
    /// </summary>
    private static void Muster()
    {
        if (arrived is not null)
        {
            if (arrived != null && arrived.Free) arrived.Settle();
            arrived = null;
            return;
        }

        if (Time.time < nextMuster || prefab == null || !dressed)
        {
            return;
        }

        nextMuster = Time.time + 0.25f;
        if (Overseer.helpers.Value) Puffs.Warm();
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid || !totem.NView.IsOwner()) continue;
            out_.TryGetValue(totem, out List<GreylingHelper>? list);
            list?.RemoveAll(h => h == null);
            int have = list?.Count ?? 0;
            int most = Overseer.modEnabled.Value && Overseer.helpers.Value && PlayerNear(totem, have > 0) ? Home(totem) : 0;
            GreylingHelper? free = have > 0 ? list!.Find(h => h.Free) : null;
            if (have > most || (free != null && !Overseer.minionsIdle.Value))
            {
                GreylingHelper? extra = free ?? (most == 0 ? list![have - 1] : null);
                if (extra != null)
                {
                    list!.Remove(extra);
                    extra.Leave();
                }
            }
            else if (have < most && Overseer.minionsIdle.Value)
            {
                arrived = Spawn(totem); // it looks for a seat in the next frame
                return; // the next one a moment later
            }
        }
    }

    /// <summary>Poofs one in beside the Overseer.</summary>
    private static GreylingHelper Spawn(OverseerTotem totem, int place = -1)
    {
        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) out_[totem] = list = new List<GreylingHelper>();
        if (place < 0) place = 0; // the lowest number nobody has
        while (list.Exists(h => h != null && h.Place == place) || Away.Is(totem, place)) place++;
        Vector3 facing = Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * totem.transform.forward;
        GameObject go = Object.Instantiate(prefab!, totem.transform.position + facing * 1.2f, Quaternion.LookRotation(Flat(facing)));
        GreylingHelper h = go.GetComponent<GreylingHelper>();
        h.MoveIn(totem, place);
        list.Add(h);
        return h;
    }

    private static bool PlayerNear(OverseerTotem totem, bool already)
    {
        float range = Mathf.Max(SeenRange, totem.Radius) + (already ? LeaveRange : 0f);
        foreach (Player p in Player.s_players)
        {
            if (p != null && (p.transform.position - totem.transform.position).sqrMagnitude < range * range) return true;
        }

        return false;
    }

    /// <summary>Everyone who isn't in the middle of a job waves or cheers.</summary>
    internal static void React(OverseerTotem totem, Gesture gesture, Vector3 at)
    {
        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) return;
        foreach (GreylingHelper h in list) if (h != null) h.React(gesture, at);
    }

    /// <summary>Only the one on this place in the crew.</summary>
    internal static void React(OverseerTotem totem, int place, Gesture gesture, Vector3 at)
    {
        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) return;
        foreach (GreylingHelper h in list) if (h != null && h.Place == place) h.React(gesture, at);
    }

    /// <summary>The one on this place in the base's crew has another name now.</summary>
    internal static void Renamed(OverseerTotem totem, int place, string name)
    {
        if (!out_.TryGetValue(totem, out List<GreylingHelper>? list)) return;
        foreach (GreylingHelper h in list) if (h != null && h.Place == place) h.GiveName(name);
    }

    /// <summary>What this base's minions are doing, and what waits for them, for the report.</summary>
    public static (List<string> working, List<string> next) Queue(OverseerTotem totem)
    {
        var working = new List<string>();
        var next = new List<string>();
        if (out_.TryGetValue(totem, out List<GreylingHelper>? list))
        {
            foreach (GreylingHelper h in list)
            {
                if (h != null) h.Report(working, next);
            }
        }

        Unseen.Report(totem, working, next);
        if (waiting.TryGetValue(totem, out List<Job>? queue))
        {
            foreach (Job j in queue)
            {
                if (!j.Done) next.Add(j.Label);
            }
        }

        return (working, next);
    }

    internal static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }
}
