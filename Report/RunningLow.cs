using System.Collections.Generic;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// Warnings while you are home: the favour is nearly used up, or a stocked chest is under half full and nothing in the
/// base's other chests can refill it. Each is said once, and again only after it had recovered.
/// </summary>
internal static class RunningLow
{
    internal struct Short
    {
        public Container Chest;
        public string Item;
        public int Have, Want;

        public readonly bool Bad => Have * 2 <= Want;
    }

    private const int MostNamed = 3;
    private const float RateNeeds = 180f; // seconds of spending to go by, so the rush on arriving home doesn't count

    private static float next;
    private static float wait = -1f;
    private static OverseerTotem? last;
    private static readonly HashSet<string> told = new();
    private static readonly HashSet<string> now = new();
    private const float FavourGap = 600f; // an offering now and then would have it said over and over
    private static float favourAgain;
    private static int favourTold; // 0 = fine, 1 = said it's low, 2 = said it's gone

    /// <summary>What stocked chests lack and the base has no more of. Reads every chest's mode, but only stocked ones' contents.</summary>
    internal static List<Short> Shorts(OverseerTotem totem)
    {
        var list = new List<Short>();
        List<Container>? sources = null;
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (c == null || Sorting.ModeOf(c) != Sorting.Mode.Stocked || c.GetInventory() == null || !Access.Chest(totem, c) || !Access.Mine(c)) continue;
            foreach (KeyValuePair<string, int> want in Sorting.Wants(c))
            {
                int have = c.GetInventory().CountItems(want.Key);
                if (have < want.Value) list.Add(new Short { Chest = c, Item = want.Key, Have = have, Want = want.Value });
            }
        }

        // Only what minions couldn't bring: other chests that may be taken from hold none.
        list.RemoveAll(s =>
        {
            if (ChestCounts.Of(totem, s.Item) <= s.Have) return false;
            sources ??= Registry.ChestsIn(totem).FindAll(c => c != null && c.m_nview.Live() && c.GetInventory() != null &&
                                                              Sorting.ModeOf(c) is Sorting.Mode.Normal or Sorting.Mode.DropOff && Access.Chest(totem, c));
            return sources.Exists(c => Access.Flows(c, s.Chest) && c.GetInventory().CountItems(s.Item) > 0);
        });
        return list;
    }

    /// <summary>Per frame while the report is closed; looks every so often, and only at the base you stand in.</summary>
    public static void Tick(Player player)
    {
        if (!Overseer.runningLow.Value || !Notes.Shows(true) || Registry.Totems.Count == 0 || Time.time < next || !Diagnostics.QuietFrame.Ready(ref wait))
        {
            return;
        }

        next = Time.time + Overseer.alertSeconds.Value;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem == null || !totem.Valid || !totem.Contains(player.transform.position))
        {
            return;
        }

        bool first = totem != last;
        if (first)
        {
            last = totem;
            told.Clear();
            favourTold = 0;
        }

        var news = new List<string>();
        if (Overseer.UsesFavour && Automation.Enabled(totem, Automation.JobFuel)) Favour(totem, first, news);
        bool favour = news.Count > 0;
        if (Notes.Shows(false) && Automation.Enabled(totem, Automation.JobStock)) Stock(totem, first, news);
        if (favour)
        {
            Notes.Warn(Text.T("alert_prefix") + " " + string.Join("; ", news));
        }
        else if (news.Count > 0)
        {
            Notes.Say(Text.T("alert_prefix") + " " + string.Join("; ", news));
        }
    }

    private static void Favour(OverseerTotem totem, bool first, List<string> news)
    {
        float favour = totem.Favour;
        if (favour < Rules.Costs.Item)
        {
            // Not when you come home to an empty one (the report and the welcome note say so), only when it runs out.
            if (favourTold < 2 && !first) news.Add(Text.T("low_favour_gone"));
            favourTold = 2;
            favourAgain = Time.time + FavourGap;
            return;
        }

        float minutes = Automation.MinutesLeft(totem, RateNeeds);
        if (minutes < Overseer.favourMinutes.Value)
        {
            if (favourTold == 0) favourAgain = Time.time + FavourGap;
            if (favourTold == 0) news.Add(Text.T("low_favour", Mathf.Max(1, Mathf.FloorToInt(minutes))));
            favourTold = 1;
        }
        else if (minutes > Overseer.favourMinutes.Value * 1.5f && Time.time >= favourAgain)
        {
            favourTold = 0; // well clear again, so the next time counts
        }
    }

    private static void Stock(OverseerTotem totem, bool first, List<string> news)
    {
        now.Clear();
        var names = new List<string>();
        foreach (Short s in Shorts(totem))
        {
            if (!s.Bad || !now.Add(s.Item) || told.Contains(s.Item) || first) continue;
            names.Add($"{Text.Localize(s.Item)} {s.Have}/{s.Want}");
        }

        // Remember what is short now; anything that recovered is said again if it runs short once more.
        told.Clear();
        told.UnionWith(now);
        if (names.Count == 0) return;
        int more = names.Count - MostNamed;
        if (more > 0) names.RemoveRange(MostNamed, more);
        news.Add(Text.T("low_stock", string.Join(", ", names) + (more > 0 ? $" +{more}" : "")));
    }
}
