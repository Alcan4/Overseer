using System.Collections.Generic;
using Overseer.Base;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

/// <summary>Writes the overview.</summary>
internal sealed partial class Snapshot
{
    private void BuildSummary(Player player)
    {
        string top = Text.Color(Text.T("summary_tier", totem.Tier, totem.Radius.ToString("0")), Text.Gold);
        if (Overseer.unlockEverything.Value) top += "  " + Text.Color(Text.T("hover_unlocked"), Text.Dim);
        Plain(Tab.Summary, Text.Color(totem.GetHoverName(), Text.Gold) + "  " + Link("name" + MinionNames.Overseers, Text.T("minion_act")));
        Plain(Tab.Summary, top);
        string actions = Link("radius", Text.T(Visuals.RadiusRing.IsShown(totem) ? "act_radius_hide" : "act_radius_show"));
        if (Has(Tiers.Remote) && Overseer.featRemote.Value)
        {
            actions += "  " + Link("fuelall", Text.T("act_fuel_all")) + "  " + Link("repairall", Text.T("act_repair_all"));
        }

        Plain(Tab.Summary, actions + "\n");
        if (Has(Automation.JobLevel[Automation.JobFuel]) && Overseer.JobsRun)
        {
            if (Overseer.UsesFavour)
            {
                Favour();
                Wish(player);
            }

            Jobs();
            if (totem.NView.IsOwner()) Crew();
            if (Overseer.UsesFavour) OfferingLists();
            Plain(Tab.Summary, "");
        }

        ToDo();
        Plain(Tab.Summary, "\n" + Text.Color(Text.T("click_hint"), Text.Dim));
        if (totem.Tier < Tiers.Max && !Overseer.unlockEverything.Value) NextExtension(totem.Tier + 1, player);
    }

    private void Favour()
    {
        float favour = totem.Favour, rate = Automation.PerMinute(totem), most = Rules.MostPerHour(tier);
        string left = rate > 0.01f ? "  ·  " + Text.T("sum_favour_left", Mathf.FloorToInt(favour / rate)) : "";
        Plain(Tab.Summary, Text.Color(Text.T("hover_favour", totem.FavourOf, rate.ToString("0.#")) + left, favour < Rules.Costs.Item ? Text.Warn : Text.Gold));
        if (!float.IsInfinity(most)) Plain(Tab.Summary, Text.Color(Text.T("upkeep_hour", totem.PaidInHour.ToString("0"), most.ToString("0")), Text.Dim));
        if (CalledRaid.Resting(totem)) Plain(Tab.Summary, Text.Color(Text.T("raid_favour_resting", CalledRaid.RestMinutes(totem)), Text.Warn));
    }

    /// <summary>What the Overseer asks for right now: an item, a raid or nothing.</summary>
    private void Wish(Player player)
    {
        if (Requests.Of(totem) is { } wish)
        {
            int carried = Requests.Carried(player, wish.item);
            Plain(Tab.Summary, Text.T("req_hover", wish.amount, Text.Item(wish.item), wish.pays.ToString("0.#"), carried) + " " +
                               Text.T("wish_left", Wishes.MinutesLeft(totem)) + (carried >= wish.amount ? "  " + Link("request", Text.T("req_give")) : ""));
        }
        else if (CalledRaid.Running(totem))
        {
            Plain(Tab.Summary, Text.Color(Text.T("raid_favour_on"), Text.Warn));
        }
        else if (Wishes.Of(totem) == Wishes.Raid && CalledRaid.Offered(totem))
        {
            Plain(Tab.Summary, Text.T("wish_raid") + " " + Text.T("wish_left", Wishes.MinutesLeft(totem)));
            Plain(Tab.Summary, RaidOffer(player));
        }
        else if (Wishes.Any(totem))
        {
            Plain(Tab.Summary, Text.Color(Text.T("wish_none"), Text.Dim));
        }
    }

    /// <summary>The automation's switches, one word each: bright when on, dim when off.</summary>
    private void Jobs()
    {
        var jobs = new List<string>();
        for (int job = 0; job < Automation.JobLevel.Length; job++)
        {
            if (!Automation.Enabled(totem, job)) continue;
            jobs.Add(Link("auto" + job, Text.Color(Text.T(Automation.JobKey[job]), totem.AutoOn(job) ? Text.Good : Text.Dim)));
        }

        Plain(Tab.Summary, Text.T("sum_jobs") + " " + string.Join("  ", jobs));
        if (Overseer.jobOrder.Value) Order();
        if (totem.NView.IsOwner() && Automation.LeftAlone is > 0 and var alone) Plain(Tab.Summary, Text.Color(Text.T("sum_left_alone", alone), Text.Dim));
        if (Enclosure.Shut(totem)) Plain(Tab.Summary, Text.Color(Text.T("minions_shut"), Text.Warn));
    }

    /// <summary>What the minions can't get to, what they are at and what comes next. Only the PC that runs the Overseer knows.</summary>
    private void Crew()
    {
        if (!Enclosure.Shut(totem) && Enclosure.Labels(totem) is { Count: > 0 } far)
        {
            string more = far.Count > 3 ? ", …" : "";
            Plain(Tab.Summary, Text.Color(Text.T("sum_blocked", string.Join(", ", far.GetRange(0, Mathf.Min(3, far.Count))) + more), Text.Warn));
        }

        (List<string> working, List<string> next) = Greylings.Queue(totem);
        if (working.Count + next.Count == 0)
        {
            Plain(Tab.Summary, Text.Color(Text.T("sum_resting"), Text.Dim));
            return;
        }

        Group g = G(Tab.Summary, "greylings", Text.T("sum_greylings", working.Count, next.Count), Text.Dim);
        g.ShowCount = false;
        foreach ((string label, int n) in Tally(working)) g.Items.Add(new Ref(null, Times(label, n)));
        foreach ((string label, int n) in Tally(next)) g.Items.Add(new Ref(null, Text.Color(Text.T("sum_next_one", Times(label, n)), Text.Dim)));
    }

    private static string Times(string label, int n) => n > 1 ? $"{label}  ({n})" : label;

    private void OfferingLists()
    {
        Rows("offerings", "sum_offerings_title", Automation.OfferingRows(tier));
        List<string> heads = Automation.TrophyRows(tier);
        if (heads.Count > 0) Rows("trophies", "trophy_title", heads);
    }

    private void Rows(string id, string title, List<string> rows)
    {
        Group g = G(Tab.Summary, id, Text.T(title), Text.Dim);
        g.ShowCount = false;
        foreach (string row in rows) g.Items.Add(new Ref(null, row));
    }

    /// <summary>What needs doing, each line leading to its page. What is fine isn't listed one by one.</summary>
    private void ToDo()
    {
        bool fine = !Line(Tab.Fuel, "sum_fuel", Tiers.LowFuel, true);
        fine &= !Line(Tab.Chores, "sum_chores", Tiers.Chores, true);
        fine &= !Line(Tab.Storage, "sum_full", Tiers.Storage, true);
        fine &= !Line(Tab.Repairs, "sum_repairs", Tiers.Repairs, true);
        fine &= !Line(Tab.Animals, "sum_animals", Tiers.Animals, true);
        if (Integrations.HearthSense) fine &= !Line(Tab.Problems, "sum_problems", Tiers.Problems, true);
        Line(Tab.Access, "sum_access", 1, true);
        if (fine) Plain(Tab.Summary, Text.Color(Text.T("sum_fine"), Text.Good));
        Line(Tab.Home, "sum_home", Tiers.WhoIsHome);
        Line(Tab.Shopping, "sum_shopping", Tiers.Shopping);
        Line(Tab.Ships, "sum_ships", Tiers.Ships);
        Line(Tab.Raids, "sum_raids", Tiers.Raids);
    }

    private void NextExtension(int level, Player player)
    {
        Head(Tab.Summary, Text.T("next_ext", Text.T(Extensions.ForLevel(level)!.Key)));
        Plain(Tab.Summary, OverseerTotem.CostLine(level, player));
        Plain(Tab.Summary, Text.Color(Text.T("hover_unlocks", OverseerTotem.UnlockList(level)), Text.Dim));
        Plain(Tab.Summary, Text.Color(Text.T("how_upgrade"), Text.Dim));
    }

    /// <summary>The button for calling a raid, the stage it would have with a click for a lower or higher one, and what that pays.</summary>
    private string RaidOffer(Player player)
    {
        int stage = CalledRaid.Stage(totem), own = totem.EffectiveTier;
        string pick = (stage > 2 ? Link("raidstage-", "-") + " " : "") + Text.T("raid_favour_stage", Text.Ext(stage)) +
                      (stage < own ? " " + Link("raidstage+", "+") : "");
        string not = CalledRaid.Hindrance(totem, player);
        return (not.Length > 0 ? Text.Color(not, Text.Warn) + "\n" : "") + Link("callraid", Text.T("raid_favour_call")) + "  " + pick + "\n" +
               Text.Color(Text.T("raid_favour_what", CalledRaid.Pays(stage).ToString("0")), Text.Dim);
    }

    /// <summary>What the minions do first. Opens like any group; a click on First, Normal or Last sets it.</summary>
    private void Order()
    {
        int moved = 0;
        for (int job = 0; job < Automation.JobLevel.Length; job++) if (Automation.Enabled(totem, job) && Priorities.Of(totem, job) != Priorities.Normal) moved++;
        Group g = G(Tab.Summary, "order", Text.T("prio_title"), Text.Dim);
        g.ShowCount = false;
        g.Suffix = moved > 0 ? Text.Color(Text.T("prio_moved", moved), Text.Gold) : "";
        g.Fill = group =>
        {
            for (int job = 0; job < Automation.JobLevel.Length; job++)
            {
                if (job == Automation.JobShoo || !Automation.Enabled(totem, job)) continue; // that is no work for minions
                int now = Priorities.Of(totem, job);
                string line = Text.T(Automation.JobKey[job]) + " ";
                foreach ((int value, string key) in new[] { (Priorities.First, "prio_first"), (Priorities.Normal, "prio_normal"), (Priorities.Last, "prio_last") })
                {
                    line += " " + (value == now ? Text.Color(Text.T(key), Text.Good) : Link($"prio{job},{value}", Text.Color(Text.T(key), Text.Dim)));
                }

                group.Items.Add(new Ref(null, line));
            }

            if (Overseer.UsesFavour) group.Items.Add(new Ref(null, Text.Color(Text.T("prio_how", Overseer.priorityFavour.Value.ToString("0")), Text.Dim)));
        };
    }

    /// <summary>One line of the Overview, a click on which opens its page. False, and no line, when there is nothing to tell.</summary>
    private bool Line(Tab tab, string key, int feature, bool warn = false)
    {
        if (!Has(feature) || !Counts.TryGetValue(tab, out int n) || n <= 0) return false;
        string text = Text.T(key, n);
        Plain(Tab.Summary, $"<link=\"a:tab{(int)tab}\">{(warn ? Text.Color(text, Text.Warn) : text)}</link>");
        return true;
    }
}
