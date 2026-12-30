using System;
using System.Collections.Generic;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// One guild. What it knows is on its ledger; only the PC that runs that changes it, and whoever wants to change something asks for it
/// first. In single player it is always ours.
/// </summary>
public class GuildLedger : MonoBehaviour, Hoverable, Interactable
{
    internal static readonly List<GuildLedger> All = new();
    private static readonly int StateKey = "overseer_guild_guild".GetStableHashCode(), LedgerKey = "overseer_guild_ledger".GetStableHashCode();
    private const string AskFor = "Overseer_GuildMine";
    private const float FiguresWithin = 50f;
    private static readonly System.Random random = new();
    // Set in Awake: Unity allows neither question while a component is being made, which is when static fields may be filled.
    private static int floor;
    private static bool blind;

    /// <summary>Somebody here waits for another PC to hand a ledger over.</summary>
    internal static bool Waiting { get; private set; }

    private ZNetView nview = null!;
    private Piece piece = null!;
    private GuildState? state;
    private string read = "", readLedger = "";
    private uint readAt;
    private Action? then;
    private float askedAt, nextRest, nextStow;
    private bool looked; // around, for this turn
    private bool stow; // somebody just brought something home
    private readonly Figure?[] figures = new Figure?[GuildState.Members];
    private readonly float[] taught = new float[GuildState.Most]; // the skills Overseer has heard of
    private readonly Campfire campfire = new();
    private readonly List<Chair> seats = new();
    private readonly List<int> home = new();

    internal Hall Hall { get; private set; } = null!;

    public bool Valid => this != null && nview != null && nview.IsValid();

    public GuildState State
    {
        get
        {
            ZDO zdo = nview.GetZDO();
            if (state != null && readAt == zdo.DataRevision) return state;
            readAt = zdo.DataRevision;
            string text = zdo.GetString(StateKey, ""), ledger = zdo.GetString(LedgerKey, "");
            if (state != null && text == read && ledger == readLedger) return state;
            state = GuildState.Load(read = text, readLedger = ledger);
            Hold();
            return state;
        }
    }

    private void Awake()
    {
        if (floor == 0)
        {
            floor = LayerMask.GetMask("piece", "terrain", "static_solid", "Default");
            blind = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
        }

        nview = GetComponent<ZNetView>();
        piece = GetComponent<Piece>();
        if (nview == null || nview.GetZDO() == null) return; // the preview while building
        Hall = new Hall(transform);
        nview.Register(AskFor, Asked);
        if (TryGetComponent(out WearNTear wear)) wear.m_onDestroyed = (Action)Delegate.Combine(wear.m_onDestroyed, new Action(Broken));
        All.Add(this);
    }

    private void OnDestroy()
    {
        if (!All.Remove(this)) return;
        then = null;
        if (All.Count == 0) Waiting = false;
        foreach (Figure? f in figures) if (f != null) Destroy(f.gameObject);
        GuildWindow.Gone(this);
    }

    internal static readonly int Prefab = LedgerPrefab.Name.GetStableHashCode();

    /// <summary>For a ledger that nobody is near: what is written on it, without the thing itself.</summary>
    internal static GuildState Read(ZDO zdo) => GuildState.Load(zdo.GetString(StateKey, ""), zdo.GetString(LedgerKey, ""));

    internal static void Write(ZDO zdo, GuildState state) => zdo.Set(StateKey, state.Save());

    private void Save(bool ledger = false)
    {
        ZDO zdo = nview.GetZDO();
        zdo.Set(StateKey, read = State.Save());
        if (ledger) zdo.Set(LedgerKey, readLedger = state!.SaveLedger());
        readAt = zdo.DataRevision;
        Hold();
    }

    /// <summary>It can't be taken down while somebody is out.</summary>
    private void Hold() => piece.m_canBeRemoved = state == null || state.Trips.Count == 0 || !Guilds.On;

    /// <summary>The guild may have been switched on or off.</summary>
    internal void Switched()
    {
        if (!Valid) return;
        Hold();
        if (!Guilds.On) foreach (Figure? f in figures) if (f != null) f.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- whose ledger it is

    /// <summary>Does this as soon as this PC runs the ledger, which is at once unless another player's does.</summary>
    internal void Mine(Action what)
    {
        if (!Valid) return;
        if (!nview.HasOwner()) nview.ClaimOwnership();
        if (nview.IsOwner())
        {
            what();
            return;
        }

        then = what;
        askedAt = Time.time;
        Waiting = true;
        nview.InvokeRPC(AskFor);
    }

    private void Asked(long sender)
    {
        if (nview.IsOwner() && !GuildWindow.Shows(this)) nview.GetZDO().SetOwner(sender);
    }

    /// <summary>Every two seconds, or more often while a ledger is being handed over. True when it has more to do in the next frame.</summary>
    internal bool Look()
    {
        if (!Valid) return false;
        if (then != null)
        {
            if (nview.IsOwner())
            {
                Action what = then;
                then = null;
                what();
            }
            else if (Time.time > askedAt + 3f)
            {
                then = null;
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, Words.T("in_use"));
            }

            Waiting = All.Exists(t => t.then != null);
        }

        if (Time.time < nextRest || LootTables.Rules == null) return false;
        // Looking around, somebody coming home and putting away what they brought have a frame each.
        if (!looked)
        {
            looked = true;
            Hall.Look();
            if (nview.IsOwner() && State.Due(ZNet.instance.GetTimeSeconds()) != null) return true;
        }

        if (nview.IsOwner())
        {
            if (LootTables.Ready && State.Trips.Count > 0 && Homecoming())
            {
                stow = true;
                return true;
            }

            if (stow)
            {
                stow = false;
                if (Stow())
                {
                    Save();
                    GuildWindow.Changed(this);
                }

                return true;
            }
        }

        nextRest = Time.time + 2f;
        looked = false;
        if (nview.IsOwner())
        {
            Rest();
            if (Minions.On && TellOverseer()) Save();
            if (State.Graves.Count > 0 && Rescue.Dig(State, transform.position)) Save();
            if (State.Haul.Count > 0 && Time.time >= nextStow)
            {
                nextStow = Time.time + 10f;
                if (Stow()) Save();
            }
        }

        Rescue.Mark(State);
        ShowFigures();
        return false;
    }

    /// <summary>One trip that is over, if there is any.</summary>
    private bool Homecoming()
    {
        double now = ZNet.instance.GetTimeSeconds();
        if (State.Due(now) is not { } trip) return false;
        LootRules rules = LootTables.Rules!;
        Entry e = state!.Home(trip, LootTables.Of(trip.Biome) ?? new LootTable(), rules.Skill(trip.Biome), rules.Guild, now, Day, random.NextDouble, Hall.Drink);
        int things = 0;
        foreach (int n in e.Loot.Values) things += n;
        string text = Words.T("home", state.Names(trip.Who), Words.Biome(trip.Biome), things);
        if (e.Dead.Count > 0) text += " " + Words.T("home_dead", state.Names(e.Dead), e.Lost) + (rules.Guild.Rescue ? " " + Words.T("home_grave") : "");
        Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, text);
        Save(true);
        GuildWindow.Changed(this);
        return true;
    }

    /// <summary>Who is at home sits down as far as there are seats, and eats if it is hurt.</summary>
    private void Rest()
    {
        double now = ZNet.instance.GetTimeSeconds();
        FindSeats();
        bool changed = false;
        var graves = State.Graves.Count > 0 ? new List<Grave>(State.Graves) : null;
        int free = Pool ? Hall.Seats.Count : seats.Count;
        for (int who = 0; who < GuildState.All; who++)
        {
            if (state!.Crew[who].New && who >= GuildState.Members) continue;
            int place = home.IndexOf(who);
            changed |= state.Rest(who, place >= 0 && place < free, now, Day, Hall.Eat);
        }

        if (!changed) return;
        if (graves != null) foreach (Grave g in graves) if (!state!.Graves.Contains(g)) Rescue.Fill(g);
        Save();
        GuildWindow.Changed(this);
    }

    // ---------------------------------------------------------------- the guild's own four, or the base's minions

    /// <summary>It sends the minions of the Overseer around it.</summary>
    internal bool Pool => Minions.On && !State.Own;

    /// <summary>The first one it can send, and how many there are.</summary>
    internal int First => Pool ? GuildState.Members : 0;

    internal int People => Pool ? Minions.Count(transform.position) : GuildState.Members;

    private static int Place(int who) => who - GuildState.Members;

    /// <summary>What a minion does in the base, which waits while it is out; -1 for nothing in particular.</summary>
    internal int Trade(int who) => who >= GuildState.Members && Minions.On ? Minions.Trade(transform.position, Place(who)) : -1;

    /// <summary>Somebody who is here to be seen, for the stories.</summary>
    internal GameObject? Seen(int who)
    {
        if (who >= GuildState.Members) return State.Away(who) ? null : Minions.Figure(transform.position, Place(who));
        Figure? f = figures[who];
        return f != null && f.gameObject.activeSelf && f.Sitting ? f.gameObject : null;
    }

    internal void Switch()
    {
        if (!nview.IsOwner()) return;
        State.Own = !State.Own;
        Save();
        Meet();
        nextRest = 0f;
    }

    /// <summary>Learns what the minions are called and can do by now. When somebody opens the ledger.</summary>
    internal void Meet()
    {
        if (!Pool || !nview.IsOwner()) return;
        bool changed = false;
        Vector3 at = transform.position;
        for (int place = 0; place < Minions.Count(at); place++)
        {
            int who = GuildState.Members + place;
            changed |= State.Rename(who, Minions.Name(at, place));
            float skill = Mathf.Clamp(Minions.Skill(at, place), 0f, GuildState.TopSkill);
            if (skill <= state!.Crew[who].Skill) continue;
            state.Crew[who].Skill = skill; // from another guild, or one that was torn down
            changed = true;
        }

        if (changed) Save();
    }

    /// <summary>
    /// Who is out or dead is away from work in the base. Overseer is told once, and again if it couldn't listen; who was rescued is called
    /// back. True when something is to be written down.
    /// </summary>
    private bool TellOverseer()
    {
        bool changed = false;
        Vector3 at = transform.position;
        for (int place = 0; place < GuildState.Most; place++)
        {
            int who = GuildState.Members + place;
            Adventurer a = State.Crew[who];
            if (a.New) continue;
            double until = a.DeadUntil;
            foreach (Trip t in state!.Trips) if (t.Who.Contains(who)) until = t.Back;
            if (until != a.Told && (until > 0 ? Minions.Away(at, place, until, Words.T(a.Dead ? "why_dead" : "why_out")) :
                    Math.Abs(Minions.AwayUntil(at, place) - a.Told) > 1.0 || Minions.Away(at, place, 0, "")))
            {
                a.Told = until;
                changed = true;
            }

            if (a.Skill > taught[place] && Minions.Learned(at, place, a.Skill)) taught[place] = a.Skill;
        }

        return changed;
    }

    private void FindSeats()
    {
        home.Clear();
        GuildState s = State;
        if (Pool)
        {
            // They live and sit as Overseer has them. Only who is hurt needs one of the seats here to get well.
            double now = ZNet.instance.GetTimeSeconds();
            for (int who = GuildState.Members; who < GuildState.All; who++) if (!s.Away(who) && s.Crew[who].Hurt(now, Day)) home.Add(who);
            return;
        }

        for (int who = 0; who < GuildState.Members; who++) if (!s.Away(who)) home.Add(who);
        Hall.Free(home.Count, seats);
    }

    private void ShowFigures()
    {
        if (blind) return;
        Player me = Player.m_localPlayer;
        bool near = me != null && (me.transform.position - transform.position).sqrMagnitude < FiguresWithin * FiguresWithin;
        bool own = near && !Pool;
        if (own && !nview.IsOwner()) FindSeats(); // else just done
        for (int who = 0; who < GuildState.Members; who++)
        {
            int place = own ? home.IndexOf(who) : -1;
            Figure? f = figures[who];
            if (place < 0)
            {
                if (f != null && f.gameObject.activeSelf) f.gameObject.SetActive(false);
                continue;
            }

            if (f == null) figures[who] = f = Figure.Make(who);
            if (place < seats.Count)
            {
                Chair chair = seats[place];
                Piece seat = chair.GetComponentInParent<Piece>();
                f.Be(true, Seats.Top(chair, (seat != null ? seat.transform : chair.transform).position.y), chair.m_attachPoint.eulerAngles.y);
            }
            else
            {
                // No seat: hangs around beside the ledger.
                Vector3 at = transform.position + transform.right * (0.8f + 0.55f * (who / 2)) * (who % 2 == 0 ? 1f : -1f) + transform.forward * 0.25f;
                if (Physics.Raycast(at + Vector3.up, Vector3.down, out RaycastHit hit, 3f, floor)) at = hit.point;
                f.Be(false, at, transform.eulerAngles.y);
            }
        }

        if (near) campfire.Look(this, me!);
    }

    /// <summary>What this one is called by now, or nothing.</summary>
    internal string Nickname(int who) => LootTables.Rules is { Guild.Nicknames: true } && State.Nickname(who) is { Length: > 0 } nick ? Words.T("nick_" + nick) : "";

    // ---------------------------------------------------------------- what the window does

    /// <summary>What a party of so many needs here to go there.</summary>
    internal readonly struct Needs
    {
        public readonly int Storage, Seats, Comfort;

        public Needs(GuildState state, string biome, int going)
        {
            LootRules rules = LootTables.Rules ?? LootRules.Default;
            Storage = rules.Storage(biome);
            Comfort = rules.Comfort(biome);
            Seats = going;
            foreach (Trip t in state.Trips) Seats += t.Who.Count; // everybody wants a place to come back to
        }

        public bool Met(Hall hall) => hall.Storage >= Storage && hall.Seats.Count >= Seats && hall.Comfort >= Comfort;
    }

    /// <summary>One of those it sends now, and at home.</summary>
    internal bool Here(int who) => who >= First && who < First + People && !State.Away(who) &&
        (who < GuildState.Members || Minions.AwayUntil(transform.position, Place(who)) <= ZNet.instance.GetTimeSeconds());

    /// <summary>Has the skill to go there, or doesn't need it.</summary>
    internal bool Able(int who, string biome)
    {
        LootRules rules = LootTables.Rules ?? LootRules.Default;
        return !rules.Guild.Skill || State.Crew[who].Skill >= rules.Skill(biome);
    }

    /// <summary>What armour on stands and trophies near the ledger leave of the damage.</summary>
    internal float Care(string biome, int going)
    {
        LootRules rules = LootTables.Rules ?? LootRules.Default;
        int taken = 0;
        foreach (Trip t in State.Trips) taken += t.Who.Count;
        return GuildState.Care(Hall.Armour(), taken, going, rules.Armour(biome), LootScan.Trophies.TryGetValue(biome, out HashSet<int> trophies) ? Hall.Trophies(trophies) : 0, rules.Guild);
    }

    internal double Risk(int who, string biome, float days, float care)
    {
        LootRules rules = LootTables.Rules ?? LootRules.Default;
        return GuildState.Risk(State.Crew[who].Now(ZNet.instance.GetTimeSeconds(), Day), State.Hurt(who, biome, days, rules.Skill(biome), Math.Max(0f, rules.Guild.Damage) * care));
    }

    /// <summary>Sends a party off, however hurt they are.</summary>
    internal bool Send(Trip trip)
    {
        if (!Guilds.On || !nview.IsOwner() || !LootTables.Ready || !LootTables.Open(trip.Biome) || !new Needs(State, trip.Biome, trip.Who.Count).Met(Hall)) return false;
        if (trip.Who.Count > GuildState.Party) return false;
        foreach (int w in trip.Who) if (!Here(w) || !Able(w, trip.Biome)) return false;
        double now = ZNet.instance.GetTimeSeconds();
        trip.Care = Care(trip.Biome, trip.Who.Count);
        trip.Finds = Overseer.guildHaul.Value;
        trip.Back = now + trip.Days * Day * Overseer.guildTripLength.Value;
        if (!State.Send(trip, now, Day)) return false;
        if (Minions.On) TellOverseer();
        Save();
        nextRest = 0f; // they get up
        return true;
    }

    internal static double Day => EnvMan.instance != null ? EnvMan.instance.m_dayLengthSec : 1800;

    /// <summary>Takes as much as fits of what found no room in the chests. Gives back whether anything did.</summary>
    internal bool Take(Player player)
    {
        if (!nview.IsOwner()) return false;
        bool moved = Move(player.GetInventory(), _ => true) > 0;
        if (moved) Save();
        return moved;
    }

    /// <summary>Puts what waits into the chests: with more of the same first, then wherever there is room.</summary>
    private bool Stow()
    {
        var chests = new List<Container>();
        foreach (Container c in Hall.Chests()) if (Sorting.ModeOf(c) is Sorting.Mode.Normal or Sorting.Mode.DropOff) chests.Add(c); // the others hold what the player picked
        int moved = 0;
        foreach (Container chest in chests)
        {
            Inventory box = chest.GetInventory();
            moved += Move(box, item => box.HaveItem(item.m_shared.m_name));
        }

        foreach (Container chest in chests)
        {
            if (state!.Haul.Count == 0) break;
            moved += Move(chest.GetInventory(), _ => true);
        }

        return moved > 0;
    }

    /// <summary>The inventory only hears of it once at the end: a chest writes itself down in full each time.</summary>
    private int Move(Inventory to, Func<ItemDrop.ItemData, bool> wanted)
    {
        if (State.Haul.Count == 0) return 0;
        Action heard = to.m_onChanged;
        to.m_onChanged = null;
        int moved = 0;
        try
        {
            moved = Fill(to, wanted);
        }
        finally
        {
            to.m_onChanged = heard;
            if (moved > 0) heard?.Invoke();
        }

        return moved;
    }

    private int Fill(Inventory to, Func<ItemDrop.ItemData, bool> wanted)
    {
        int moved = 0;
        foreach (KeyValuePair<string, int> kv in new List<KeyValuePair<string, int>>(State.Haul))
        {
            GameObject item = ObjectDB.instance.GetItemPrefab(kv.Key);
            if (item == null) continue; // its mod is gone; it stays until that is back
            ItemDrop.ItemData data = item.GetComponent<ItemDrop>().m_itemData;
            if (!wanted(data)) continue;
            int room = to.FindFreeStackSpace(data.m_shared.m_name, Game.m_worldLevel) + (to.GetWidth() * to.GetHeight() - to.NrOfItems()) * data.m_shared.m_maxStackSize;
            int left = Math.Min(kv.Value, room), took = 0;
            while (left > 0)
            {
                int stack = Math.Min(left, data.m_shared.m_maxStackSize);
                ItemDrop.ItemData put = data.Clone(); // the game's own call by prefab writes a line into the log for each
                put.m_dropPrefab = item;
                put.m_stack = stack;
                put.m_worldLevel = (byte)Game.m_worldLevel;
                if (!to.AddItem(put)) break;
                left -= stack;
                took += stack;
            }

            state!.Took(kv.Key, took);
            moved += took;
        }

        return moved;
    }

    /// <summary>The ledger is gone: what was waiting on it lies on the ground.</summary>
    private void Broken()
    {
        if (nview.IsOwner()) Spill(State.Haul, transform.position + Vector3.up);
    }

    internal static void Spill(Dictionary<string, int> things, Vector3 at)
    {
        foreach (KeyValuePair<string, int> kv in things)
        {
            GameObject item = ObjectDB.instance.GetItemPrefab(kv.Key);
            if (item == null) continue;
            ItemDrop.ItemData data = item.GetComponent<ItemDrop>().m_itemData.Clone();
            data.m_dropPrefab = item;
            data.m_worldLevel = (byte)Game.m_worldLevel;
            for (int left = kv.Value; left > 0; left -= data.m_shared.m_maxStackSize)
            {
                ItemDrop.DropItem(data, Math.Min(left, data.m_shared.m_maxStackSize), at + UnityEngine.Random.insideUnitSphere * 0.5f, Quaternion.identity);
            }
        }
    }

    // ---------------------------------------------------------------- looking at it and using it

    public string GetHoverName() => Words.T("ledger");

    public float GetHoverOffset() => 0f;

    public string GetHoverText()
    {
        if (!Valid) return "";
        if (!Guilds.On) return Words.T("ledger") + "\n" + Words.T("off");
        if (!PrivateArea.CheckAccess(transform.position, 0f, false)) return Localization.instance.Localize("$ov_guild_ledger\n$piece_noaccess");
        GuildState now = State;
        string text = Localization.instance.Localize("$ov_guild_ledger\n[<color=yellow><b>$KEY_Use</b></color>] $ov_guild_open");
        if (now.Haul.Count > 0) text += "\n" + Words.T("hover_haul");
        foreach (Trip trip in now.Trips) text += "\n" + TripLine(now, trip);
        return text;
    }

    internal static string TripLine(GuildState state, Trip trip)
    {
        double left = trip.Back - ZNet.instance.GetTimeSeconds();
        return left > 0 ? Words.T("out", state.Names(trip.Who), Words.Biome(trip.Biome), Words.Time(left)) : Words.T("nearly", state.Names(trip.Who));
    }

    public bool Interact(Humanoid user, bool hold, bool alt)
    {
        if (hold || !Valid || !Guilds.On || user is not Player player || player != Player.m_localPlayer) return false;
        if (!PrivateArea.CheckAccess(transform.position)) return true;
        Mine(() =>
        {
            Meet();
            GuildWindow.Show(this);
        });
        return true;
    }

    public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
}
