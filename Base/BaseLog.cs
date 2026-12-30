using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The base log: what the minions did, day by day, and who put what into the shared chests or took it out. Written by the
/// PC that runs the Overseer. It remembers how many of each item a chest held; when that changes and it wasn't the
/// Overseer, a player did it. One chest at a time, a moment after it was closed, so a whole visit is one line.
/// Private chests, and chests on wards the Overseer may not use, are never written down, and a player is only shown
/// the chests they have access to.
/// Kept on the Tally Post, so that the Overseer itself, which changes with every bit of favour, stays small.
/// </summary>
internal static class BaseLog
{
    private static readonly int ChestKey = "overseer_chestlog".GetStableHashCode();
    private static readonly int WorkKey = "overseer_worklog".GetStableHashCode();

    private const int MostVisits = 40, MostItems = 12, MostTokens = 48, WorkDays = 5, MostWork = 120;
    private const double SameVisit = 300; // seconds in which the same player's next go at the same chest joins the last one
    private const float Settle = 1f; // seconds a chest has to be left alone
    private const float LongOpen = 60f; // a chest somebody keeps open is looked at this often anyway
    private const float FirstLook = 5f; // chests are still being loaded
    private const float LookSeconds = 10f, SaveChests = 5f, SaveWork = 30f, GiveUp = 30f;

    public static bool On(OverseerTotem totem) => Overseer.featLog.Value && Tiers.Has(totem.Tier, Tiers.Storage);

    private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;

    // ---------------------------------------------------------------- what is written down

    /// <summary>One player's go at one chest.</summary>
    internal sealed class Visit
    {
        public double Time;
        public string Who = ""; // "" when nobody can say
        public string Chest = ""; // its name token
        public Vector3 At;
        public readonly Dictionary<string, int> Items = new(); // by shared name: + put in, - taken out
        public int More; // kinds left out
    }

    /// <summary>A job done with one kind of thing on one day.</summary>
    internal struct Work
    {
        public int Day, Job, Count;
        public string Item; // "" when it isn't for everybody to see
    }

    /// <summary>Names from other players and mods: nothing in them may be mistaken for the log's own marks, or work as markup.</summary>
    internal static string Clean(string text, int most)
    {
        if (IsClean(text, most)) return text; // nearly always, and then nothing is made
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (sb.Length >= most) break;
            if (Allowed(c)) sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    private static bool Allowed(char c) => !char.IsControl(c) && c is not ('<' or '>' or '|' or ';' or ',' or ':');

    private static bool IsClean(string text, int most)
    {
        if (text.Length > most) return false;
        foreach (char c in text) if (!Allowed(c)) return false;
        return text.Length == 0 || (!char.IsWhiteSpace(text[0]) && !char.IsWhiteSpace(text[text.Length - 1]));
    }

    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    private static bool Int(string text, out int n) => int.TryParse(text, NumberStyles.Integer, Plain, out n);

    private static string Tenths(float v) => Mathf.RoundToInt(v * 10f).ToString(Plain);

    private static List<Visit> ReadVisits(string text)
    {
        var list = new List<Visit>();
        foreach (string line in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] v = line.Split('|');
            if (v.Length != 8 || !double.TryParse(v[0], NumberStyles.Float, Plain, out double time) || !Int(v[3], out int x) || !Int(v[4], out int y) ||
                !Int(v[5], out int z) ||
                !Int(v[6], out int more)) continue;
            var visit = new Visit { Time = time, Who = v[1], Chest = v[2], At = new Vector3(x * 0.1f, y * 0.1f, z * 0.1f), More = more };
            foreach (string part in v[7].Split(','))
            {
                int colon = part.LastIndexOf(':');
                if (colon > 0 && Int(part.Substring(colon + 1), out int n)) visit.Items[part.Substring(0, colon)] = n;
            }

            list.Add(visit);
        }

        return list;
    }

    private static string Write(List<Visit> list)
    {
        var sb = new StringBuilder();
        foreach (Visit v in list)
        {
            sb.Append(v.Time.ToString("0", Plain)).Append('|').Append(v.Who).Append('|').Append(v.Chest).Append('|').Append(Tenths(v.At.x)).Append('|')
                .Append(Tenths(v.At.y)).Append('|').Append(Tenths(v.At.z)).Append('|').Append(v.More.ToString(Plain)).Append('|');
            foreach (KeyValuePair<string, int> kv in v.Items) sb.Append(kv.Key).Append(':').Append(kv.Value.ToString(Plain)).Append(',');
            sb.Append(';');
        }

        return sb.ToString();
    }

    private static List<Work> ReadWork(string text)
    {
        var list = new List<Work>();
        foreach (string line in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] v = line.Split('|');
            if (v.Length == 4 && Int(v[0], out int day) && Int(v[1], out int job) && job >= 0 && job < Automation.JobKey.Length && Int(v[3], out int n))
            {
                list.Add(new Work { Day = day, Job = job, Item = v[2], Count = n });
            }
        }

        return list;
    }

    private static string Write(List<Work> list)
    {
        var sb = new StringBuilder();
        foreach (Work w in list)
        {
            sb.Append(w.Day.ToString(Plain)).Append('|').Append(w.Job.ToString(Plain)).Append('|').Append(w.Item).Append('|').Append(w.Count.ToString(Plain)).Append(';');
        }

        return sb.ToString();
    }

    // ---------------------------------------------------------------- where it is kept

    private static ZNetView? TallyPost(OverseerTotem totem)
    {
        foreach (OverseerExtension ext in Registry.Extensions)
        {
            if (ext != null && ext.Level == Tiers.Storage && ext.Valid &&
                (ext.transform.position - totem.transform.position).sqrMagnitude <= Extensions.Range * Extensions.Range)
            {
                return ext.NView;
            }
        }

        return null;
    }

    /// <summary>
    /// Where to write now: the Tally Post, once it is ours. On the Overseer itself when there is none (everything unlocked),
    /// or when whoever runs the Tally Post doesn't hand it over. Reading looks at both.
    /// </summary>
    private static ZNetView? Book(OverseerTotem totem, float waited)
    {
        ZNetView? post = TallyPost(totem);
        if (post == null) return totem.NView;
        if (Handover.Ours(post)) return post;
        return waited > GiveUp ? totem.NView : null;
    }

    /// <summary>The visits this player may know of, newest first.</summary>
    public static List<Visit> Visits(OverseerTotem totem)
    {
        List<Visit> list = ReadVisits(totem.NView.GetZDO().GetString(ChestKey, ""));
        if (TallyPost(totem) is { } post) list.AddRange(ReadVisits(post.GetZDO().GetString(ChestKey, "")));
        list.RemoveAll(v => !Access.Mine(v.At));
        list.Sort((a, b) => b.Time.CompareTo(a.Time));
        return list;
    }

    /// <summary>What the minions did, newest day first, with what isn't saved yet when this PC runs the Overseer.</summary>
    public static List<Work> Jobs(OverseerTotem totem)
    {
        List<Work> list = ReadWork(totem.NView.GetZDO().GetString(WorkKey, ""));
        if (TallyPost(totem) is { } post) Join(list, ReadWork(post.GetZDO().GetString(WorkKey, "")));
        if (books.TryGetValue(totem, out Pages? pages)) Join(list, pages.Work);
        Sort(list);
        return list;
    }

    private static void Join(List<Work> to, List<Work> more)
    {
        foreach (Work w in more) Add(to, w.Day, w.Job, w.Item, w.Count);
    }

    private static void Add(List<Work> to, int day, int job, string item, int n)
    {
        for (int i = 0; i < to.Count; i++)
        {
            Work w = to[i];
            if (w.Day != day || w.Job != job || w.Item != item) continue;
            w.Count += n;
            to[i] = w;
            return;
        }

        to.Add(new Work { Day = day, Job = job, Item = item, Count = n });
    }

    private static void Sort(List<Work> list) =>
        list.Sort((a, b) => a.Day != b.Day ? b.Day.CompareTo(a.Day) : a.Job != b.Job ? a.Job.CompareTo(b.Job) : b.Count.CompareTo(a.Count));

    // ---------------------------------------------------------------- not saved yet

    private sealed class Pages
    {
        public readonly List<Visit> Visits = new();
        public readonly List<Work> Work = new();
        public float VisitsSince, WorkSince; // when the first unsaved one came in
        public float NextTry;
    }

    private static readonly Dictionary<OverseerTotem, Pages> books = new();

    private static Pages PagesOf(OverseerTotem totem)
    {
        if (!books.TryGetValue(totem, out Pages? pages)) books[totem] = pages = new Pages();
        return pages;
    }

    /// <summary>
    /// A minion, or the Overseer when nobody sees one, did this much of a job. The thing is only named when everybody with
    /// access to the Overseer has access to where it was done.
    /// </summary>
    public static void Did(OverseerTotem totem, int job, string item, int n, Vector3 place)
    {
        if (n <= 0) return;
        Greylings.Worked = true;
        if (totem == null || !totem.Valid || !totem.NView.IsOwner() || !On(totem) || EnvMan.instance == null) return;
        bool known = Access.GuardAt(totem.transform.position).Within(Access.GuardAt(place));
        Pages pages = PagesOf(totem);
        if (pages.Work.Count == 0) pages.WorkSince = Time.time;
        Add(pages.Work, EnvMan.instance.GetDay(), job, known ? Clean(item, MostTokens) : "", n);
    }

    private static readonly List<OverseerTotem> done = new();

    /// <summary>Saves one base's pages when they are due.</summary>
    private static void Save()
    {
        foreach (KeyValuePair<OverseerTotem, Pages> kv in books)
        {
            OverseerTotem totem = kv.Key;
            Pages pages = kv.Value;
            if (totem == null || !totem.Valid || !totem.NView.IsOwner())
            {
                done.Add(totem!);
                continue;
            }

            float visits = pages.Visits.Count > 0 ? Time.time - pages.VisitsSince : 0f, work = pages.Work.Count > 0 ? Time.time - pages.WorkSince : 0f;
            if (Time.time < pages.NextTry || (visits < SaveChests && work < SaveWork)) continue;
            pages.NextTry = Time.time + 1f;
            if (Book(totem, Mathf.Max(visits - SaveChests, work - SaveWork)) is not { } book) continue;
            ZDO zdo = book.GetZDO();
            if (pages.Visits.Count > 0)
            {
                List<Visit> list = ReadVisits(zdo.GetString(ChestKey, ""));
                foreach (Visit v in pages.Visits) Join(list, v);
                if (list.Count > MostVisits) list.RemoveRange(0, list.Count - MostVisits);
                zdo.Set(ChestKey, Write(list));
                pages.Visits.Clear();
            }
            else
            {
                List<Work> list = ReadWork(zdo.GetString(WorkKey, ""));
                Join(list, pages.Work);
                int today = EnvMan.instance != null ? EnvMan.instance.GetDay() : 0;
                list.RemoveAll(w => w.Day <= today - WorkDays);
                Sort(list);
                if (list.Count > MostWork) list.RemoveRange(MostWork, list.Count - MostWork);
                zdo.Set(WorkKey, Write(list));
                pages.Work.Clear();
            }

            break; // one a frame
        }

        if (done.Count == 0) return;
        foreach (OverseerTotem t in done) books.Remove(t);
        done.Clear();
    }

    /// <summary>Adds a visit, to the same player's last one at this chest when that wasn't long ago.</summary>
    private static void Join(List<Visit> list, Visit v)
    {
        int at = list.FindLastIndex(o => (o.At - v.At).sqrMagnitude < 0.05f && v.Time - o.Time < SameVisit);
        if (at < 0 || list[at].Who != v.Who || list[at].More > 0 || v.More > 0)
        {
            list.Add(v);
            return;
        }

        Visit last = list[at];
        foreach (KeyValuePair<string, int> kv in v.Items)
        {
            int n = (last.Items.TryGetValue(kv.Key, out int had) ? had : 0) + kv.Value;
            if (n == 0) last.Items.Remove(kv.Key); // put back
            else last.Items[kv.Key] = n;
        }

        list.RemoveAt(at);
        if (last.Items.Count == 0) return;
        last.Time = v.Time;
        Trim(last);
        list.Add(last);
    }

    private static void Trim(Visit v)
    {
        if (v.Items.Count <= MostItems) return;
        var names = new List<string>(v.Items.Keys);
        names.Sort((a, b) => Mathf.Abs(v.Items[b]).CompareTo(Mathf.Abs(v.Items[a])));
        for (int i = MostItems; i < names.Count; i++) v.Items.Remove(names[i]);
        v.More += names.Count - MostItems;
    }

    // ---------------------------------------------------------------- watching the chests

    private sealed class Watch
    {
        public OverseerTotem Totem = null!;
        public Dictionary<string, int>? Held; // by shared name; null until first counted
        public float FirstAt; // when to count it for the first time
        public long LastOwner; // the last other PC that ran it
        public string Who = "", Also = "";
        public float DirtySince = -1f, Due;
    }

    private static readonly Dictionary<Container, Watch> watches = new();
    private static readonly List<Container> order = new(); // the same chests, to go round
    private static readonly HashSet<Container> dirty = new();
    private static readonly HashSet<Container> wanted = new();
    private static readonly List<Container> gone = new();
    private static int turn, seenChests = -1, seenTotems = -1, seenAccess = -1, seenConfig = -1;
    private static float nextLook;
    private static readonly Dictionary<long, string> names = new(); // players by the session of their PC

    private static int uncounted; // chests not looked into yet
    private static bool alone; // nobody else's PC could run a chest

    /// <summary>It has chests to look into for the first time, and would like each frame.</summary>
    internal static bool Busy => uncounted > 0;

    /// <summary>A few times a second: two of the chests are looked at in passing, and at most one that changed is counted.</summary>
    public static void Tick()
    {
        if (Registry.Totems.Count == 0 && watches.Count == 0 && books.Count == 0) return;
        if (Time.time >= nextLook || seenChests != Registry.ChestVersion || seenTotems != Registry.ExtensionVersion || seenAccess != Access.Version ||
            seenConfig != Overseer.ConfigVersion)
        {
            Look();
        }

        // On its own PC nobody else ever has a chest, so there is only something to see until all were counted.
        if (alone && uncounted <= 0) turn = 0;
        else for (int i = 0; i < 2 && order.Count > 0; i++)
        {
            turn = (turn + 1) % order.Count;
            Container c = order[turn];
            if (c == null || !c.m_nview.Live() || !watches.TryGetValue(c, out Watch? w)) continue;
            NoteOwner(c, w);
            if (w.Held == null && Time.time >= w.FirstAt && c.GetInventory() != null)
            {
                w.Held = new Dictionary<string, int>();
                uncounted--;
                Count(c, w.Held);
                break;
            }
        }

        if (dirty.Count > 0) Settled();
        if (books.Count > 0) Save();
    }

    /// <summary>Which chests to watch: the shared ones in bases this PC runs that the Overseer may use.</summary>
    private static void Look()
    {
        if (!Access.Ready) return;
        nextLook = Time.time + LookSeconds;
        seenChests = Registry.ChestVersion;
        seenTotems = Registry.ExtensionVersion;
        seenAccess = Access.Version;
        seenConfig = Overseer.ConfigVersion;
        alone = ZNet.instance != null && ZNet.instance.GetNrOfPlayers() <= 1;
        wanted.Clear();
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid || !totem.NView.IsOwner() || !On(totem)) continue;
            foreach (Container c in Registry.ChestsIn(totem))
            {
                if (c == null || !c.m_nview.Live() || !Access.Shows(totem, c)) continue;
                wanted.Add(c);
                if (watches.TryGetValue(c, out Watch? w))
                {
                    w.Totem = totem;
                    continue;
                }

                watches[c] = new Watch { Totem = totem, FirstAt = Time.time + FirstLook };
                order.Add(c);
                uncounted++;
            }
        }

        if (watches.Count == wanted.Count) return;
        foreach (Container c in watches.Keys) if (!wanted.Contains(c)) gone.Add(c);
        foreach (Container c in gone)
        {
            if (watches.TryGetValue(c, out Watch? w) && w.Held == null) uncounted--;
            watches.Remove(c);
            dirty.Remove(c);
        }

        gone.Clear();
        order.RemoveAll(c => !watches.ContainsKey(c));
    }

    private static void Count(Container c, Dictionary<string, int> held)
    {
        foreach (ItemDrop.ItemData i in c.GetInventory().GetAllItems())
        {
            string name = i.m_shared.m_name;
            held[name] = (held.TryGetValue(name, out int n) ? n : 0) + i.m_stack;
        }
    }

    private static void NoteOwner(Container c, Watch w)
    {
        long owner = c.m_nview.GetZDO().GetOwner();
        if (owner != 0L && owner != ZDOMan.GetSessionID()) w.LastOwner = owner;
    }

    /// <summary>This PC asks for a chest: what comes with it was the doing of whoever ran it until now.</summary>
    internal static void Asked(Container c)
    {
        if (watches.TryGetValue(c, out Watch? w)) NoteOwner(c, w);
    }

    /// <summary>The Overseer itself put this many in, or took them out when negative.</summary>
    internal static void Moved(Container c, string item, int n)
    {
        if (n == 0 || !watches.TryGetValue(c, out Watch? w) || w.Held == null) return;
        w.Held[item] = (w.Held.TryGetValue(item, out int had) ? had : 0) + n;
    }

    /// <summary>Something about a chest's contents changed. Only notes who has it now; the counting is done later.</summary>
    internal static void Changed(Container c)
    {
        if (watches.Count == 0 || !watches.TryGetValue(c, out Watch? w) || w.Held == null || !c.m_nview.Live()) return;
        long owner = c.m_nview.GetZDO().GetOwner(), me = ZDOMan.GetSessionID();
        // News from another PC that comes along with the chest itself: whoever had it before did it.
        if (owner == me && c.m_loading) owner = w.LastOwner;
        string who = NameOf(owner);
        if (dirty.Add(c))
        {
            w.DirtySince = Time.time;
            w.Who = who;
            w.Also = "";
        }
        else if (who.Length > 0 && who != w.Who && w.Also.Length == 0)
        {
            if (w.Who.Length == 0) w.Who = who;
            else w.Also = who;
        }

        w.Due = Time.time + Settle;
    }

    private static string NameOf(long session)
    {
        if (session == 0L) return "";
        if (names.TryGetValue(session, out string? known)) return known;
        string name = "";
        if (session == ZDOMan.GetSessionID())
        {
            if (Player.m_localPlayer == null) return "";
            name = Player.m_localPlayer.GetPlayerName();
        }
        else if (ZNet.instance != null)
        {
            foreach (ZNet.PlayerInfo info in ZNet.instance.m_players) if (info.m_characterID.UserID == session) name = info.m_name;
        }

        name = Clean(name, 24);
        if (name.Length == 0) return "";
        if (names.Count > 64) names.Clear();
        return names[session] = name;
    }

    /// <summary>Another world, or another character: sessions and chests start over.</summary>
    internal static void Reset()
    {
        names.Clear();
        books.Clear();
        watches.Clear();
        order.Clear();
        uncounted = 0;
        dirty.Clear();
        seenChests = -1;
    }

    /// <summary>Counts one chest that was left alone for a moment and writes down what changed.</summary>
    private static void Settled()
    {
        Container? chest = null;
        foreach (Container c in dirty)
        {
            if (c == null || !c.m_nview.Live() || !watches.TryGetValue(c, out Watch? w))
            {
                chest = c;
                break;
            }

            if (Time.time < w.Due) continue;
            if (Time.time < w.DirtySince + LongOpen && (c.IsInUse() || c.m_nview.GetZDO().GetInt(ZDOVars.s_inUse) == 1)) continue;
            chest = c;
            break;
        }

        if (chest is null) return;
        dirty.Remove(chest);
        if (chest == null || !watches.TryGetValue(chest, out Watch? watch) || watch.Held == null || chest.GetInventory() == null) return;
        Dictionary<string, int> before = watch.Held, now = new();
        Count(chest, now);
        watch.Held = now;
        Visit? visit = null;
        foreach (KeyValuePair<string, int> kv in now) Compare(kv.Key, kv.Value - (before.TryGetValue(kv.Key, out int had) ? had : 0));
        foreach (KeyValuePair<string, int> kv in before) if (!now.ContainsKey(kv.Key)) Compare(kv.Key, -kv.Value);
        if (visit == null || watch.Totem == null || !Access.Shows(watch.Totem, chest)) return;
        visit.Who = watch.Also.Length > 0 ? watch.Who + " + " + watch.Also : watch.Who;
        visit.Time = Now;
        visit.Chest = Clean(chest.m_name, MostTokens);
        Vector3 at = chest.transform.position;
        visit.At = at;
        Trim(visit);
        Pages pages = PagesOf(watch.Totem);
        if (pages.Visits.Count == 0) pages.VisitsSince = Time.time;
        Join(pages.Visits, visit);
        return;

        void Compare(string item, int by)
        {
            if (by == 0) return;
            string name = Clean(item, MostTokens);
            if (name.Length > 0) (visit ??= new Visit()).Items[name] = by;
        }
    }
}
