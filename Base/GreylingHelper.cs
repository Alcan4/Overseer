using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// One minion: fetches a hat, runs its rounds, a few jobs at a time, and sits by a fire or under a roof in between. Only its owner moves it;
/// everyone animates it from how it moves.
/// </summary>
public partial class GreylingHelper : MonoBehaviour
{
    private enum State { Resting, Errand, Working, Home, ToHat, AtHat, Waiting }

    // The errand, on the owner.
    private State state = State.Resting;
    private readonly List<Stop> stops = new(); // the round; [stop] is where it is going now
    private int stop;
    private int carrying; // the last thing picked up on this round and not yet delivered
    private OverseerTotem? home;
    private float nextCheck;
    private float pace, yaw; // how fast it runs, and where it faces
    private int hatWanted = -1; // the station whose hat it is fetching; -1 when it only hangs one back
    private float hatAt, hatEnds;
    private Gesture reaction;
    private float reactAt = float.MaxValue;

    private static readonly List<GreylingHelper> all = new();
    private static int groundMask;

    internal const string Visual = "visual";

    private ZNetView nview = null!;
    private Transform? visual;
    private MinionRig? rig;

    private Transform self = null!;
    private float idled, passed; // since its last look, and between the last two
    private int skipped;
    private bool real; // not the prefab or a preview

    private bool Busy => stop < stops.Count;

    /// <summary>Its number in the base, which gives it its own seat.</summary>
    internal int Place { get; private set; }

    /// <summary>On a round.</summary>
    internal bool HasJob => Busy;

    /// <summary>Out and without a job: sitting somewhere, or on its way there.</summary>
    internal bool Free => !Busy && home != null && pass != Pass.Crossing && state != State.Errand && state != State.Working && nview.Live() && nview.IsOwner();

    /// <summary>Waiting somewhere without a way on.</summary>
    internal bool Stuck => gave && Busy;

    /// <summary>How many of its jobs are at places nobody got to the last time.</summary>
    internal int Unreached(OverseerTotem totem)
    {
        int n = 0;
        for (int i = stop; i < stops.Count; i++) if (!stops[i].PickUp && Greylings.Far(totem, stops[i].Job)) n++;
        return n;
    }

    /// <summary>The station whose hat it wears; -1 for none.</summary>
    internal int Role => seenRole - 1;

    /// <summary>What it is on and what comes next on its round, for the report.</summary>
    internal void Report(List<string> working, List<string> next)
    {
        for (int i = stop; i < stops.Count; i++)
        {
            Greylings.Job j = stops[i].Job;
            if (j.Done || (stops[i].PickUp && i != stop)) continue;
            if (i == stop) working.Add(j.Label);
            else if (j != stops[stop].Job) next.Add(j.Label);
        }
    }

    private void Awake()
    {
        self = transform;
        nview = GetComponent<ZNetView>();
        visual = self.Find(Visual);
        if (visual != null) rig = MinionRig.Of(visual);
        if (groundMask == 0) groundMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
        lastPos = self.position;
        yaw = lookYaw = lastYaw = self.eulerAngles.y;
        if (nview != null && nview.GetZDO() != null)
        {
            all.Add(this);
            real = true;
            seenGesture = nview.GetZDO().GetInt(GestureKey);
            if (!nview.IsOwner()) Poll();
            Puffs.Show(self.position);
        }
    }

    private void OnDestroy()
    {
        all.Remove(this);
        Seats.Free(this);
        rig?.Unlight();
        if (ZNetScene.instance == null)
        {
            return; // leaving the world
        }

        if (real) Puffs.Show(self.position); // its network object is gone by now
        // Unloaded or removed mid-errand. The chests, or the wards around them, may be going too, so nothing is moved now:
        // what is still needed comes round again.
        for (int i = stop; i < stops.Count; i++) stops[i].Job.Abandon();
        stops.Clear();
    }

    internal static bool Any => all.Count > 0;

    /// <summary>The minion nearest to where the camera points, within this many metres of the player.</summary>
    internal static GreylingHelper? LookedAt(Vector3 from, Transform eyes, float range)
    {
        GreylingHelper? best = null;
        float bestDot = 0.97f; // about 14 degrees off the middle
        for (int i = 0; i < all.Count; i++)
        {
            GreylingHelper h = all[i];
            if (h == null || (h.lastPos - from).sqrMagnitude > range * range || h.rig is not { Visible: true }) continue;
            float dot = Vector3.Dot((h.lastPos + Vector3.up * 0.5f - eyes.position).normalized, eyes.forward);
            if (dot <= bestDot) continue;
            bestDot = dot;
            best = h;
        }

        return best;
    }

    /// <summary>The one on this place in the crew, if it is out. On another PC than the one that runs the base it is known by its name.</summary>
    internal static GreylingHelper? Find(OverseerTotem totem, int place)
    {
        string? name = null;
        foreach (GreylingHelper h in all)
        {
            if (h == null || !h.nview.Live()) continue;
            if (h.home != null)
            {
                if (h.home == totem && h.Place == place) return h;
            }
            else if (totem.Contains(h.lastPos) && h.ShownName == (name ??= MinionNames.Of(totem, place))) return h;
        }

        return null;
    }

    /// <summary>New in this base.</summary>
    internal void MoveIn(OverseerTotem totem, int place)
    {
        home = totem;
        Place = place;
        SetRole(Trades.HatOf(totem, place));
        GiveName(MinionNames.Of(totem, place));
    }

    /// <summary>The name everybody sees when they look at it.</summary>
    internal string ShownName { get; private set; } = "";

    internal void GiveName(string name)
    {
        if (!nview.Live() || !nview.IsOwner()) return;
        nview.GetZDO().Set(NameKey, name);
        ShownName = name;
    }

    /// <summary>Per frame, all of them in one go: cheaper than the engine calling each.</summary>
    internal static void TickAll()
    {
        if (all.Count == 0) return;
        float dt = Time.deltaTime;
        for (int i = 0; i < all.Count; i++)
        {
            GreylingHelper h = all[i];
            h.idled += dt;
            h.skipped++;
            if (h.CanWait()) continue;
            try
            {
                h.Look();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e, h);
            }
        }
    }

    /// <summary>
    /// Sitting ones need a look now and then, and so do those nobody sees: they get as far with fewer, longer steps. The
    /// steps stay short enough not to cut a corner, and one that looks for its way asks each frame.
    /// </summary>
    private bool CanWait()
    {
        if (Sitting) return skipped < (nearby ? 2 : seen ? 5 : 10) && idled < 0.2f;
        return !seen && !pendingPath && pass != Pass.Crossing && skipped < (distant ? 4 : 2) && idled < 0.05f;
    }

    private void Look()
    {
        skipped = 0;
        passed = idled;
        idled = 0f;
        elapsed += passed;
        if (!nview.Live())
        {
            return;
        }

        if (nview.IsOwner())
        {
            Act();
            if (!nview.Live()) return; // it left
        }
        else
        {
            // Someone else moves it now, and they don't know the job.
            if (Busy) LetGo();
            GiveUpSeat();
            pass = Pass.None;
            state = State.Resting; // should it come back to this PC, it starts over without a job
        }

        Animate();
    }

    private void Act()
    {
        float now = Time.time;
        if (home == null || !home.Valid)
        {
            Leave(); // its Overseer was taken down or unloaded, wherever it was going
            return;
        }

        if (pass == Pass.Crossing)
        {
            Cross(now);
            return;
        }

        if (Busy && now >= nextCheck && (state is State.Errand or State.Working or State.Waiting))
        {
            nextCheck = now + Random.Range(1.5f, 2.5f); // spread out so that they never all check in one frame
            Greylings.Job job = stops[stop].Job;
            if (!(state == State.Working && hit) && !job.StillNeeded())
            {
                Skip(job); // someone did it already
                ToStop();
                return;
            }
        }

        if (now >= reactAt)
        {
            reactAt = float.MaxValue;
            if (state != State.Working) Play(reaction);
        }

        switch (state)
        {
            case State.Resting:
                Rest(now);
                break;
            case State.Working:
                WorkOn(now);
                break;
            case State.AtHat:
                ChangeHat(now);
                break;
            case State.Waiting:
                WaitOut(now);
                break;
            default:
                Travel(now);
                break;
        }
    }

    /// <summary>Poofs out. What it still had to do goes to another.</summary>
    internal void Leave()
    {
        LetGo();
        GiveUpSeat();
        if (nview.Live() && nview.IsOwner())
        {
            ZNetScene.instance.Destroy(gameObject);
        }
    }
}
