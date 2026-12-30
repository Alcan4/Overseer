using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Where minions can't get to. A job behind a wall costs its minion the full patience, so shutting them in is never
/// quicker than letting them walk. When there is no way out from the Overseer at all, those jobs aren't done until there is
/// one: the base is marked, for everybody and after loading too, and the players are told.
/// A door counts when they get to it and there is a way on behind it.
/// Looked at only after a minion couldn't get somewhere, one path a frame, at most twice a minute for a base.
/// </summary>
internal static class Enclosure
{
    private const int Directions = 8; // directions tried
    private const float Out = 25f, Room = 12f; // metres to where it tries to get, and how far it has to get at least
    private const float Again = 30f, SoonAgain = 60f, TellAgain = 600f, Shown = 600f;
    private const int Most = 300, MostRooms = 4, MostDoors = 4;
    private const float DoorStep = 1.1f; // metres before and behind a door
    private static readonly int Key = "overseer_shut".GetStableHashCode();
    private static readonly int MachineKey = "overseer_blocked".GetStableHashCode();

    /// <summary>A place a minion found no way to. The next ones plan with that at once, but often it is over in a moment: the players only hear of it when it lasts.</summary>
    private sealed class Place
    {
        public string Label = "", Why = ""; // what for, and what was in the way
        public float First, At; // when a minion first failed there, and when one last tried
        public bool Sure;
    }

    private const float SureAfter = 45f;

    private sealed class Places
    {
        public readonly Dictionary<Vector3Int, Place> Blocked = new();
        public readonly HashSet<Vector3Int> Reached = new();
        public float NextLook, NextTell;
        public int Closed; // times in a row no way out was found
    }

    private static readonly Dictionary<OverseerTotem, Places> places = new();
    private static readonly List<Vector3> path = new();
    private static OverseerTotem? looking;
    private static readonly List<Vector3> starts = new(); // where it looks from: the Overseer, then behind each door it gets to
    private static readonly List<Door> exits = new();
    private static readonly List<Crossing> climbs = new(), none = new();
    private static int rooms, climb; // doors it got through; which ladder, and which end of it, it looks at
    private static int way, seen, at, tries;
    private static bool open;
    private static float nextRound;

    /// <summary>Jobs being given out to hands nobody sees: they can't find out themselves where they get to.</summary>
    internal static bool Unseen;

    private static Places Of(OverseerTotem totem)
    {
        if (places.TryGetValue(totem, out Places? p)) return p;
        if (places.Count >= 8) places.Clear(); // bases left behind
        return places[totem] = new Places();
    }

    private static Vector3Int Spot(Vector3 at) => Vector3Int.RoundToInt(at);

    /// <summary>There is no way out from this Overseer.</summary>
    public static bool Shut(OverseerTotem totem) => totem.Valid && totem.NView.GetZDO().GetInt(Key) != 0;

    /// <summary>A minion found no way to this place the last time one tried.</summary>
    public static bool Known(OverseerTotem totem, Vector3 at) =>
        // tried again after a while
        places.TryGetValue(totem, out Places? p) && p.Blocked.TryGetValue(Spot(at), out Place last) && Time.time - last.At < Shown;

    /// <summary>The same, and it wasn't just for a moment: this is what the report shows.</summary>
    public static bool Sure(OverseerTotem totem, Vector3 at) => Known(totem, at) && places[totem].Blocked[Spot(at)].Sure;

    /// <summary>A job was done from afar, as nobody got there.</summary>
    public static void Afar(OverseerTotem totem, Stop s)
    {
        if (!Of(totem).Blocked.TryGetValue(Spot(s.At), out Place place)) return;
        place.Sure = true;
        Mark(s, true);
    }

    /// <summary>
    /// How many minions wait at places they can't get to at the same time. The others go on with what can be done, or a few
    /// such places would have the whole crew stand about.
    /// </summary>
    public static int AtOnce(OverseerTotem totem) => Mathf.Max(1, Greylings.Home(totem) / 4);

    /// <summary>A job there may be taken on: they get there, as far as is known, or few enough are busy with such places.</summary>
    public static bool Fits(OverseerTotem totem, Vector3 from, Vector3 to) =>
        !(Known(totem, to) || Known(totem, from)) || Greylings.Unreached(totem) < AtOnce(totem);

    /// <summary>What a job costs that can't be reached: always more than walking there.</summary>
    public static float Costs(float walk) => Mathf.Max(Overseer.helperPatience.Value, walk * 2f);

    /// <summary>Not to be done for now: the minions are shut in and don't get there.</summary>
    public static bool Off(Greylings.Job job)
    {
        if (!Shut(job.Totem)) return false;
        Places p = Of(job.Totem);
        bool fetch = !Rounds.Straight(job);
        if (Unseen) return !p.Reached.Contains(Spot(job.To)) || (fetch && !p.Reached.Contains(Spot(job.From)));
        return p.Blocked.ContainsKey(Spot(job.To)) || (fetch && p.Blocked.ContainsKey(Spot(job.From)));
    }

    /// <summary>Minions couldn't get to this machine, also as far as is known from before it was loaded: no catching up there.</summary>
    public static bool Marked(Component machine) => machine.GetComponentInParent<ZNetView>() is { } v && v.IsValid() && v.GetZDO().GetInt(MachineKey) != 0;

    internal static void Mark(Stop s, bool blocked)
    {
        if (s.PickUp || s.Job.Target is not Smelter machine || machine == null || !machine.m_nview.Live() || !machine.m_nview.IsOwner()) return;
        Mark(machine, blocked);
    }

    private static void Mark(Smelter machine, bool blocked)
    {
        if (Marked(machine) != blocked) machine.m_nview.GetZDO().Set(MachineKey, blocked ? 1 : 0);
    }

    public static void Reached(OverseerTotem totem, Stop s)
    {
        Vector3 at = s.At;
        Mark(s, false);
        Places p = Of(totem);
        p.Blocked.Remove(Spot(at));
        if (p.Reached.Count >= Most) p.Reached.Clear();
        p.Reached.Add(Spot(at));
    }

    /// <summary>A minion can't get there.</summary>
    /// <param name="soon">Something that goes away by itself was in the way: worth another try in a minute.</param>
    /// <param name="again">The same minion, still waiting there: that is known already, or somebody else got there meanwhile.</param>
    public static void Blocked(OverseerTotem totem, Stop s, string why, bool soon, bool again)
    {
        Places p = Of(totem);
        Vector3Int spot = Spot(s.At);
        p.Blocked.TryGetValue(spot, out Place? place);
        if (!again)
        {
            // Others got there: it may just be this minion that stands on the wrong side of a wall.
            if (p.Reached.Remove(spot)) soon = true;
            if (p.Blocked.Count >= Most) p.Blocked.Clear();
            if (place == null || Time.time - place.At > Shown * 2f) place = new Place { First = Time.time }; // the last time was long ago
            p.Blocked[spot] = place;
            place.Label = s.Job.Label;
            place.Why = why;
            place.At = soon ? Time.time - Shown + SoonAgain : Time.time;
        }

        if (place != null && Time.time >= place.First + SureAfter)
        {
            place.Sure = true;
            Mark(s, true);
        }

        Overseer.logger.LogDebug($"No way for a minion: {s.Job.Label}, {why}");
        if (looking == null && Time.time >= p.NextLook) Look(totem);
    }

    /// <summary>Tells the player at home that a job took so long because there is no way to it, now and then.</summary>
    public static void Tell(OverseerTotem totem, string label)
    {
        Places p = Of(totem);
        if (Time.time < p.NextTell || Shut(totem) || !Home(totem)) return;
        p.NextTell = Time.time + TellAgain;
        Notes.Say(Text.T("minion_blocked", label));
    }

    private static float nextShut;

    private static bool Home(OverseerTotem totem) => Player.m_localPlayer != null && totem.Contains(Player.m_localPlayer.transform.position);

    /// <summary>The jobs they couldn't get to lately, for the report.</summary>
    public static List<string> Labels(OverseerTotem totem)
    {
        var list = new List<string>();
        if (places.TryGetValue(totem, out Places? p)) foreach (Place b in p.Blocked.Values)
        {
            if (b.Sure && Time.time - b.At < Shown && !list.Contains(b.Label)) list.Add(b.Label);
        }

        return list;
    }

    /// <summary>The same with what was in the way, for the tests.</summary>
    internal static List<string> Reasons(OverseerTotem totem)
    {
        var list = new List<string>();
        if (places.TryGetValue(totem, out Places? p)) foreach (Place b in p.Blocked.Values)
        {
            if (Time.time - b.At < Shown) list.Add($"{b.Label}: {b.Why}");
        }

        return list;
    }

    private static void Look(OverseerTotem totem)
    {
        if (Defence.UnderRaid(totem)) return; // doors stay shut then
        looking = totem;
        way = seen = at = tries = 0;
        starts.Clear();
        starts.Add(totem.transform.position + totem.transform.forward * 1.2f);
        Doorways.Exits(totem, Room + 3f, exits, MostDoors);
        climbs.Clear();
        rooms = climb = 0;
        Climbs.Between(starts[0], starts[0], none, climbs);
        climbs.RemoveAll(c => (c.Low - starts[0]).sqrMagnitude > (Room + 3f) * (Room + 3f));
        open = false;
        Of(totem).NextLook = Time.time + Again;
    }

    /// <summary>Per frame: nothing, or one path of a look around.</summary>
    public static void Tick()
    {
        if (looking is null)
        {
            if (Time.time < nextRound) return;
            nextRound = Time.time + 5f;
            foreach (OverseerTotem totem in Registry.Totems)
            {
                if (totem == null || !totem.Valid || !totem.NView.IsOwner() || !Shut(totem) || Time.time < Of(totem).NextLook) continue;
                Look(totem); // is there a way out by now?
                return;
            }

            return;
        }

        if (looking == null || !looking.Valid || !looking.NView.IsOwner() || Pathfinding.instance == null || ZoneSystem.instance == null)
        {
            looking = null;
            return;
        }

        if (!open && at < starts.Count)
        {
            if (!Greylings.TakePathSlot(starts)) return;
            Vector3 from = starts[at];
            if (way < Directions) TryWay(from);
            else if (tries < exits.Count * 2) TryDoor(from);
            else if (climb < climbs.Count * 2) TryClimb(from);
            else
            {
                at++;
                way = tries = climb = 0;
            }

            return;
        }

        OverseerTotem done = looking;
        looking = null;
        Judge(done, open || seen < Directions / 2);
    }

    private static void TryWay(Vector3 from)
    {
        Vector3 to = from + Quaternion.Euler(0f, way * 360f / Directions, 0f) * Vector3.forward * Out;
        if (ZoneSystem.instance.GetGroundHeight(to, out float ground)) to.y = ground;
        Ways.Result found = Ways.Find(starts, from, to, path, false);
        if (found == Ways.Result.Later) return;
        way++;
        if (found == Ways.Result.No) return;
        if (at == 0) seen++;
        open = Far(path[path.Count - 1] - from);
    }

    /// <summary>Can it get to one side of this shut door? Then it goes on from the other side.</summary>
    private static void TryDoor(Vector3 from)
    {
        int i = tries;
        Door door = exits[i / 2];
        if (door == null || !Doorways.Floor(door, out Vector3 floor))
        {
            tries++;
            return;
        }

        Vector3 aside = door.transform.forward;
        aside.y = 0f;
        aside = aside.normalized * (i % 2 == 0 ? DoorStep : -DoorStep);
        Vector3 before = floor + aside;
        if ((from - before).sqrMagnitude > 1f)
        {
            Ways.Result found = Ways.Find(starts, from, before, path, true);
            if (found == Ways.Result.Later) return;
            tries++;
            if (found == Ways.Result.No || (path[path.Count - 1] - before).sqrMagnitude > 1f) return;
        }

        exits.RemoveAt(i / 2);
        tries = i / 2 * 2;
        if (++rooms < MostRooms) starts.Add(floor - aside);
        else open = true; // room after room: that is no cage
    }

    /// <summary>The same with a ladder, or a gap in the stairs. One that leads nowhere says nothing.</summary>
    private static void TryClimb(Vector3 from)
    {
        int i = climb / 2;
        Crossing c = climbs[i];
        bool down = climb % 2 == 1;
        Vector3 before = down ? c.High : c.Low;
        Ways.Result found = Ways.Find(starts, from, before, path, true);
        if (found == Ways.Result.Later) return;
        climb++;
        if (found == Ways.Result.No || (path[path.Count - 1] - before).sqrMagnitude > 1f) return;
        climbs.RemoveAt(i);
        climb = i * 2;
        starts.Add(down ? c.Low : c.High);
    }

    internal static bool Far(Vector3 d) => d.x * d.x + d.z * d.z > Room * Room;

    private static void Judge(OverseerTotem totem, bool wayOut)
    {
        Places p = Of(totem);
        // Twice, as the game's map of where one can walk is up to a minute old.
        p.Closed = wayOut ? 0 : p.Closed + 1;
        bool shut = Shut(totem);
        if (wayOut == !shut || (!wayOut && p.Closed < 2)) return;
        totem.NView.GetZDO().Set(Key, wayOut ? 0 : 1);
        if (wayOut)
        {
            // Whatever they couldn't get to while shut in is looked at afresh.
            p.Blocked.Clear();
            foreach (Smelter s in Registry.Smelters)
            {
                if (s != null && s.m_nview.Live() && s.m_nview.IsOwner() && totem.Keeps(s.transform.position)) Mark(s, false);
            }
        }
        else if (Home(totem) && Time.time >= nextShut)
        {
            nextShut = Time.time + TellAgain;
            Notes.Warn(Text.T("minions_shut"));
        }
    }
}
