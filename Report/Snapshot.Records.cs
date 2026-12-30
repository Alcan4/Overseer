using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Overseer.Base;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

/// <summary>Writes the pages about access, raids, the loadout, the log and the minions.</summary>
internal sealed partial class Snapshot
{
    /// <summary>Who the Overseer works for, which wards it can use, and what has to happen for the others.</summary>
    private void BuildAccess()
    {
        string known = Access.BuilderName(totem);
        string builder = known.Length > 0 ? known : Text.T("access_builder");
        List<Access.Ward> wards = Access.Wards(totem);
        List<Access.Ward> around = wards.FindAll(w => w.Around);

        Head(Tab.Access, Text.T("access_for"));
        Plain(Tab.Access, Text.T("access_built", known.Length > 0 ? known : "?"));
        if (around.Count == 0)
        {
            Plain(Tab.Access, Text.Color(Text.T("access_unwarded"), Text.Warn));
        }

        foreach (Access.Ward w in around) Plain(Tab.Access, Text.T("access_shared", w.Owner, string.Join(", ", w.People)));

        List<Access.Ward> usable = wards.FindAll(w => w.Usable), blocked = wards.FindAll(w => !w.Usable);
        Head(Tab.Access, Text.T("access_can", usable.Count));
        if (usable.Count == 0) Empty(Tab.Access, Text.T("access_none"));
        foreach (Access.Ward w in usable)
        {
            WardLine(w, Text.Good, w.Around ? Text.T("access_inside") : w.Builder ? Text.T("access_member", builder) : Text.T("access_same"));
        }

        Head(Tab.Access, Text.T("access_cannot", blocked.Count));
        if (blocked.Count == 0) Empty(Tab.Access, Text.T("access_none"));
        foreach (Access.Ward w in blocked) WardLine(w, Text.Warn, Text.T("access_how", w.Owner, builder));

        Plain(Tab.Access, "\n" + Text.Color(Text.T("access_rules"), Text.Dim));
        Counts[Tab.Access] = blocked.Count;
    }

    private void WardLine(Access.Ward ward, string color, string why)
    {
        Group g = G(Tab.Access, "ward_" + ward.Id, Text.T("access_ward", ward.Owner), color);
        g.ShowCount = false;
        g.Suffix = Text.Color(Where(ward.Area), Text.Dim);
        g.Note = Text.Color(why, Text.Dim);
        // Clicking the ward highlights it; opened, it lists who is on it.
        for (int i = 0; i < ward.People.Count; i++) g.Items.Add(new Ref(i == 0 ? ward.Area.gameObject : null, ward.People[i]));
    }

    private void BuildRaids()
    {
        RandomEvent? active = RandEventSystem.instance != null ? RandEventSystem.instance.m_activeEvent : null;
        if (active != null && totem.Contains(active.m_pos))
        {
            Plain(Tab.Raids, Text.Color(Text.T("raid_now", Text.Localize(active.GetHudText())), Text.Warn) + "\n");
        }

        List<RaidEntry> list = RaidLog.Get(totem);
        Head(Tab.Raids, Text.T("raids_head", list.Count));
        if (list.Count == 0)
        {
            Plain(Tab.Raids, Text.T("raids_none"));
        }

        double now = ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            RaidEntry e = list[i];
            int day = EnvMan.instance != null ? EnvMan.instance.GetDay(e.Start) : 0;
            float daysAgo = EnvMan.instance != null ? (float)((now - e.Start) / EnvMan.instance.m_dayLengthSec) : 0f;
            string title = e.Event.Length > 0 ? Text.T("raid_event") : Text.T("raid_attack");
            Plain(Tab.Raids, Text.Color(Text.T("raid_line", title, day, daysAgo.ToString("0.0")), Text.Gold));
            Plain(Tab.Raids, "  " + Text.T("raid_detail", e.Hits, e.Destroyed, e.Attackers));
        }

        Counts[Tab.Raids] = list.Count;
    }

    /// <summary>What this character wants to carry, what it carries, and what the base has of it.</summary>
    private void BuildLoadout(Player player)
    {
        Dictionary<string, int> list = Loadout.Of(player);
        Head(Tab.Loadout, Text.T("load_head"));
        string buttons = Link("loadsave", Text.T("load_act_save"));
        if (list.Count > 0) buttons = Link("loadnow", Text.T("load_act_now")) + "  " + buttons + "  " + Link("loadclear", Text.T("load_act_clear"));
        Plain(Tab.Loadout, buttons + "\n");
        if (list.Count == 0) Empty(Tab.Loadout, Text.T("load_empty"));
        var rows = new List<(string name, string line)>();
        int lacking = 0;
        foreach (KeyValuePair<string, int> kv in list)
        {
            if (Tiers.ItemFor(kv.Key) is not { } item) continue;
            string shared = item.Shared(), name = Text.Item(item);
            int have = player.GetInventory().CountItems(shared), stored = 0;
            if (stock.TryGetValue(shared, out Stored? where))
            {
                foreach ((Container c, int n) in where.Chests) if (Loadout.MayUse(totem, c)) stored += n;
            }

            if (have < kv.Value) lacking++;
            string count = Text.Color($"{have} / {kv.Value}", have >= kv.Value ? Text.Good : Text.Warn), inBase = Text.Color(Text.T("in_storage", stored), Text.Dim);
            rows.Add((name, $"{name}: {count}  {inBase}  {Link("load-" + kv.Key, "-")}  {Link("load+" + kv.Key, "+")}"));
        }

        rows.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.CurrentCultureIgnoreCase));
        foreach ((string _, string line) in rows) Plain(Tab.Loadout, line);
        Plain(Tab.Loadout, "\n" + Text.Color(Text.T("load_how", Hotkeys.Label(Hotkeys.Restock), Hotkeys.Label(Hotkeys.SaveLoadout)), Text.Dim));
        Counts[Tab.Loadout] = lacking;
    }

    private const int PlainVisits = 10;

    /// <summary>Who put what where, newest first, only for chests the player has access to; then the minions' work by day.</summary>
    private void BuildLog()
    {
        double now = ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;
        List<BaseLog.Visit> visits = BaseLog.Visits(totem);
        Head(Tab.Log, Text.T("log_chests"));
        if (visits.Count == 0) Empty(Tab.Log, Text.T("log_none"));
        for (int i = 0; i < visits.Count && i < PlainVisits; i++) Plain(Tab.Log, VisitLine(visits[i], now));
        if (visits.Count > PlainVisits)
        {
            Group older = G(Tab.Log, "older", Text.T("log_older", visits.Count - PlainVisits), Text.Dim);
            older.ShowCount = false;
            older.Fill = group =>
            {
                for (int i = PlainVisits; i < visits.Count; i++) group.Items.Add(new Ref(null, VisitLine(visits[i], now)));
            };
        }

        Head(Tab.Log, Text.T("log_minions"));
        List<BaseLog.Work> work = BaseLog.Jobs(totem);
        if (work.Count == 0) Empty(Tab.Log, Text.T("log_nothing"));
        int today = EnvMan.instance != null ? EnvMan.instance.GetDay() : 0;
        for (int from = 0; from < work.Count;)
        {
            int day = work[from].Day, to = from;
            while (to < work.Count && work[to].Day == day) to++;
            int first = from, end = to;
            Group g = G(Tab.Log, "day" + day, day == today ? Text.T("log_today") : Text.T("log_day", day), day == today ? Text.Gold : "");
            g.ShowCount = false;
            g.Fill = group =>
            {
                for (int i = first; i < end;)
                {
                    int job = work[i].Job;
                    var things = new List<string>();
                    for (; i < end && work[i].Job == job; i++)
                    {
                        string item = work[i].Item;
                        things.Add(work[i].Count + " " + (item.Length > 0 ? Text.Localize(item) : Text.T("log_other")));
                    }


                    group.Items.Add(new Ref(null, $"{Text.Color(Text.T(Automation.JobKey[job]), Text.Gold)}: {string.Join(", ", things)}"));
                }
            };
            from = to;
        }

        Plain(Tab.Log, "\n" + Text.Color(Text.T("log_how"), Text.Dim));
    }

    private string VisitLine(BaseLog.Visit v, double now)
    {
        var inside = new List<string>();
        var taken = new List<string>();
        foreach (KeyValuePair<string, int> kv in v.Items) (kv.Value > 0 ? inside : taken).Add($"{Mathf.Abs(kv.Value)} {Text.Localize(kv.Key)}");
        string text = Text.Color(v.Who.Length > 0 ? v.Who : Text.T("log_someone"), Text.Gold);
        if (taken.Count > 0) text += "  " + Text.Color(Text.T("log_took"), Text.Warn) + " " + string.Join(", ", taken);
        if (inside.Count > 0) text += "  " + Text.Color(Text.T("log_put"), Text.Good) + " " + string.Join(", ", inside);
        if (v.More > 0) text += "  " + Text.T("log_more", v.More);
        return $"{text}  {Text.Color($"{Text.Localize(v.Chest)}, {Text.Where(center, v.At)}, {Ago(now - v.Time)}", Text.Dim)}";
    }

    /// <summary>Real minutes for what just happened, days in the game for the rest.</summary>
    private static string Ago(double seconds)
    {
        double day = EnvMan.instance != null ? EnvMan.instance.m_dayLengthSec : 1200;
        return seconds < day ? Text.T("log_minutes", Mathf.Max(0, (int)(seconds / 60))) : Text.T("log_days", (seconds / day).ToString("0.0"));
    }

    private void BuildMinions()
    {
        List<MinionNames.Entry> crew = MinionNames.Crew(totem);
        Head(Tab.Minions, Text.T("minion_head", crew.Count));
        for (int place = 0; place < crew.Count; place++)
        {
            Plain(Tab.Minions, $"{Text.Color(crew[place].Name, Text.Gold)}  {Text.T("minion_jobs", crew[place].Jobs)}  {Link("name" + place, Text.T("minion_act"))}");
            if (Away.Line(totem, place) is { Length: > 0 } away) Plain(Tab.Minions, "    " + Text.Color(away, Text.Warn));
            if (Trades.Line(totem, place) is { Length: > 0 } skills) Plain(Tab.Minions, "    " + skills);
        }

        Plain(Tab.Minions, "\n" + Text.Color(Text.T("minion_how"), Text.Dim));
        if (Trades.On) Plain(Tab.Minions, Text.Color(Text.T("minion_skills_how"), Text.Dim));
    }

    private const float NameWide = 15f; // per cent of the page; the kinds of work share the rest
    private const int NameLetters = 11;
    private static readonly string[] workColors = { "#77706a", Text.Good, Text.Gold, "#ffffff", Text.Dim };

    /// <summary>A row for each minion, a column for each kind of work: when it does that, and how good it is at it.</summary>
    private void BuildPriorities()
    {
        const Tab tab = Tab.Priorities;
        var columns = new List<int>();
        for (int skill = 0; skill < Trades.Count; skill++) if (skill != Trades.Gems || Links.Gems.Here) columns.Add(skill);
        float wide = (100f - NameWide) / columns.Count;
        string At(int column) => "<pos=" + (NameWide + column * wide).ToString("0.#", CultureInfo.InvariantCulture) + "%>";

        var line = new StringBuilder("<nobr>");
        for (int i = 0; i < columns.Count; i++) line.Append(At(i)).Append("<size=85%>").Append(Text.Color(Text.T("work_" + columns[i]), Text.Head)).Append("</size>");
        Plain(tab, line.Append("</nobr>").ToString());
        line.Clear().Append("<nobr>").Append(Text.T("work_all"));
        for (int i = 0; i < columns.Count; i++) line.Append(At(i)).Append(Link($"work-1,{columns[i]},1", "+")).Append(' ').Append(Link($"work-1,{columns[i]},-1", "-"));
        Plain(tab, line.Append("</nobr>").ToString());

        List<MinionNames.Entry> crew = MinionNames.Crew(totem);
        for (int place = 0; place < crew.Count; place++)
        {
            string name = crew[place].Name;
            if (name.Length > NameLetters) name = name.Substring(0, NameLetters - 1).TrimEnd() + ".";
            int trade = Trades.Trade(totem, place);
            line.Clear().Append("<nobr>").Append(Text.Color(name, Away.Is(totem, place) ? Text.Dim : Text.Gold));
            for (int i = 0; i < columns.Count; i++)
            {
                int skill = columns[i], now = Works.Of(totem, place, skill), level = Trades.Level(totem, place, skill);
                line.Append(At(i)).Append($"<link=\"a:work{place},{skill}\">").Append(Text.Color(now == Works.Never ? "[-]" : $"[{now}]", workColors[now])).Append("</link>");
                if (level > 0) line.Append(" <size=75%>").Append(Text.Color(level.ToString(), skill == trade ? Text.Good : Text.Dim)).Append("</size>");
            }

            Plain(tab, line.Append("</nobr>").ToString());
        }

        foreach (int skill in columns) if (Works.Nobody(totem, skill)) Plain(tab, Text.Color(Text.T("work_nobody", Text.T("skill_" + skill)), Text.Warn));
        Plain(tab, "\n" + Text.Color(Text.T("work_how"), Text.Dim));
        if (Trades.On) Plain(tab, Text.Color(Text.T("work_levels"), Text.Dim));
        Plain(tab, Link("work-1,-1,3", Text.T("work_reset")));
    }
}
