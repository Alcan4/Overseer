using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// What each minion is good at. Every job done earns XP in its trade, levels go as a player's do, up to 100, and from a
/// certain level the best one is the minion's own trade: it keeps that hat on, does those jobs first and others last. Work
/// that comes out better from a skilled hand is left to the best one for a while, but never for good.
/// Kept on the Overseer, by the minion's place in the crew, like its name.
/// </summary>
internal static class Trades
{
    public const int Cooking = 0, Crafting = 1, Gems = 2, Farming = 3, Repairs = 4, Tending = 5, Hauling = 6;
    public const int Count = 7, MaxLevel = 100;

    /// <summary>So many levels apart, one is better at it than the other. Closer than that, whoever is nearer goes.</summary>
    private const int Better = 5;
    private const float OthersTrade = 40f; // metres further a job counts for a minion that has another trade
    private const float PerLevel = 0.3f; // metres nearer it counts for each level
    private const float Grace = 45f, FoodGrace = 8f; // seconds work is left to a better one that is busy; food burns

    private static readonly int Key = "overseer_minion_skills".GetStableHashCode();

    /// <summary>XP for one job. Cooking and crafting come up far less often than hauling.</summary>
    private static readonly float[] Worth = { 2f, 3f, 3f, 1f, 1f, 1f, 0.5f };

    private static readonly int[] hats = { Roles.Cook, Roles.Smith, Roles.Jewel, Roles.Drum, Roles.Guck, Roles.Engine, Roles.Tally };

    /// <summary>XP it takes in all to get to each level: the same steps as the game's own skills.</summary>
    private static readonly float[] needed = Needed();

    private static float[] Needed()
    {
        var all = new float[MaxLevel + 1];
        for (int level = 1; level <= MaxLevel; level++) all[level] = all[level - 1] + Mathf.Pow(level, 1.5f) * 0.5f + 0.5f;
        return all;
    }

    internal static int LevelAt(float xp)
    {
        int i = Array.BinarySearch(needed, xp);
        return Mathf.Clamp(i >= 0 ? i : ~i - 1, 0, MaxLevel);
    }

    public static bool On => Overseer.minionSkills.Value;

    // ---------------------------------------------------------------- which trade a job is

    /// <summary>The trade this kind of job is in; -1 for none. What is made at a cauldron or a preparation table is cooking.</summary>
    public static int Of(int kind, Component? target, int role)
    {
        if (role == Roles.Jewel) return Gems;
        switch (kind)
        {
            case Automation.JobCook: return Cooking;
            case Automation.JobCraft: return target is ItemDrop made && ForCooks(Recipes.ForItem(made.Shared())) ? Cooking : Crafting;
            case Automation.JobHarvest or Automation.JobFeed: return Farming;
            case Automation.JobRepair: return Repairs;
            case Automation.JobFuel or Automation.JobSmelt or Automation.JobDefend: return Tending;
            case Automation.JobCollect or Automation.JobTidy or Automation.JobStock or Automation.JobUnload or Automation.JobSnow: return Hauling;
            default: return -1;
        }
    }

    private static bool ForCooks(Recipe? recipe) =>
        recipe != null && recipe.m_craftingStation != null && recipe.m_craftingStation.m_craftingSkill == global::Skills.SkillType.Cooking;

    // ---------------------------------------------------------------- what a base's crew can do

    private sealed class Sheet
    {
        public string Text = "";
        public bool Changed; // XP that isn't written down yet
        public readonly float[,] Xp = new float[MinionNames.Most, Count];
        public readonly int[,] Level = new int[MinionNames.Most, Count];
        public readonly int[] Trade = new int[MinionNames.Most]; // -1 for none
        public int TradeFrom = -1; // the setting Trade was worked out with
    }

    private static readonly Dictionary<OverseerTotem, Sheet> sheets = new();

    private static Sheet Of(OverseerTotem totem)
    {
        if (!sheets.TryGetValue(totem, out Sheet? sheet))
        {
            Registry.Forget(sheets);
            sheets[totem] = sheet = new Sheet();
        }

        // Somebody else may have run the base in the meantime. Usually it is the very same text.
        if (!sheet.Changed && totem.Valid && totem.NView.GetZDO().GetString(Key, "") is var text && text != sheet.Text) Read(sheet, text);
        if (sheet.TradeFrom != Overseer.tradeLevel.Value)
        {
            sheet.TradeFrom = Overseer.tradeLevel.Value;
            for (int place = 0; place < MinionNames.Most; place++)
            {
                sheet.Trade[place] = -1;
                FindTrade(sheet, place);
            }
        }

        return sheet;
    }

    private static void Read(Sheet sheet, string text)
    {
        sheet.Text = text;
        sheet.TradeFrom = -1;
        Array.Clear(sheet.Xp, 0, sheet.Xp.Length);
        Array.Clear(sheet.Level, 0, sheet.Level.Length);
        foreach (string part in text.Split(';'))
        {
            string[] v = part.Split(':');
            if (v.Length != 2 || !int.TryParse(v[0], out int place) || place is < 0 or >= MinionNames.Most) continue;
            string[] xp = v[1].Split(',');
            for (int skill = 0; skill < Mathf.Min(Count, xp.Length); skill++)
            {
                if (!float.TryParse(xp[skill], NumberStyles.Float, CultureInfo.InvariantCulture, out float n) || !(n > 0f)) continue;
                sheet.Xp[place, skill] = Mathf.Min(n, needed[MaxLevel]);
                sheet.Level[place, skill] = LevelAt(n);
            }
        }
    }

    /// <summary>Its best one. The one it has stays until another is really better, so hats don't change back and forth.</summary>
    private static void FindTrade(Sheet sheet, int place)
    {
        if (Overseer.tradeLevel.Value <= 0) return; // no trades
        int own = sheet.Trade[place], best = own;
        for (int skill = 0; skill < Count; skill++)
        {
            if (sheet.Level[place, skill] >= Overseer.tradeLevel.Value && (best < 0 || sheet.Xp[place, skill] > sheet.Xp[place, best])) best = skill;
        }

        if (own < 0 || sheet.Level[place, best] >= sheet.Level[place, own] + Better) sheet.Trade[place] = best;
    }

    /// <summary>Writes down what was learned since the last time, with the jobs done.</summary>
    internal static void Save(OverseerTotem totem)
    {
        if (!sheets.TryGetValue(totem, out Sheet? sheet) || !sheet.Changed) return;
        sheet.Changed = false;
        if (totem == null || !totem.Valid || !totem.NView.IsOwner()) return; // whoever runs it now has their own count
        var sb = new StringBuilder();
        for (int place = 0; place < MinionNames.Most; place++)
        {
            int last = Count - 1;
            while (last >= 0 && sheet.Xp[place, last] <= 0f) last--;
            if (last < 0) continue;
            sb.Append(place.ToString(CultureInfo.InvariantCulture)).Append(':');
            for (int skill = 0; skill <= last; skill++)
            {
                if (skill > 0) sb.Append(',');
                sb.Append(sheet.Xp[place, skill].ToString("0.#", CultureInfo.InvariantCulture));
            }

            sb.Append(';');
        }

        sheet.Text = sb.ToString();
        totem.NView.GetZDO().Set(Key, sheet.Text);
    }

    private static bool Known(int place, int skill) => On && place is >= 0 and < MinionNames.Most && skill >= 0;

    public static int Level(OverseerTotem totem, int place, int skill) => Known(place, skill) ? Of(totem).Level[place, skill] : 0;

    /// <summary>The trade it has made its own; -1 for none.</summary>
    public static int Trade(OverseerTotem totem, int place) => Known(place, 0) ? Of(totem).Trade[place] : -1;

    /// <summary>The hat it keeps on, whatever it does; -1 when it has no trade yet, or no hat at this level of the base.</summary>
    public static int HatOf(OverseerTotem totem, int place) => Trade(totem, place) is >= 0 and var trade ? Greylings.HatAt(totem, hats[trade]) : -1;

    /// <summary>What it can do, the best first, for the report.</summary>
    public static string Line(OverseerTotem totem, int place)
    {
        if (!Known(place, 0)) return "";
        Sheet sheet = Of(totem);
        var learned = new List<int>();
        for (int skill = 0; skill < Count; skill++) if (sheet.Level[place, skill] > 0) learned.Add(skill);
        learned.Sort((a, b) => sheet.Xp[place, b].CompareTo(sheet.Xp[place, a]));
        List<string> all = learned.ConvertAll(skill =>
        {
            string text = Text.T("skill_" + skill) + " " + sheet.Level[place, skill];
            return skill == sheet.Trade[place] ? Text.Color(text, Text.Good) : text;
        });
        if ((int)Adventures.Of(totem, place) is > 0 and var trips) all.Add(Text.T("skill_adventuring") + " " + trips);
        return string.Join(", ", all);
    }

    // ---------------------------------------------------------------- learning

    /// <summary>The level of whoever does the job under way, in its trade; -1 when nobody in particular does.</summary>
    internal static int Working { get; private set; } = -1;

    internal static void Begin(Greylings.Job job, int place) => Working = Overseer.skillCounts.Value && Known(place, job.Skill) ? Level(job.Totem, place, job.Skill) : -1;

    internal static void End() => Working = -1;

    internal static void Did(Greylings.Job job, int place)
    {
        if (!Known(place, job.Skill)) return;
        Learn(job.Totem, place, job.Skill, Worth[job.Skill] * Overseer.skillSpeed.Value);
    }

    internal static void Learn(OverseerTotem totem, int place, int skill, float xp)
    {
        Sheet sheet = Of(totem);
        if (xp <= 0f || sheet.Xp[place, skill] >= needed[MaxLevel]) return;
        sheet.Xp[place, skill] = Mathf.Min(needed[MaxLevel], sheet.Xp[place, skill] + xp);
        sheet.Changed = true;
        int before = sheet.Level[place, skill], now = LevelAt(sheet.Xp[place, skill]);
        if (now != before) sheet.Level[place, skill] = now;
        if (now >= Overseer.tradeLevel.Value) FindTrade(sheet, place);
        if (now / 10 > before / 10) MinionNames.Celebrate(totem, place, name => Text.T("minion_level", name, Text.T("skill_" + skill), now));
    }

    // ---------------------------------------------------------------- who does what

    // For each trade the best level of those who do it at this priority or before it (see Works), so nobody waits for one who does it later.
    private static readonly int[,] bestOfAll = new int[Count, Works.Last + 1], bestFree = new int[Count, Works.Last + 1];
    private static readonly bool[,] freeAt = new bool[Count, Works.Last + 1]; // somebody free does it at just this priority
    private static Sheet? crew;

    /// <summary>Looks at a base's crew before its jobs are given out. <paramref name="free"/> says who could go now.</summary>
    internal static void Look(OverseerTotem totem, Func<int, bool> free)
    {
        Works.Look(totem, free);
        crew = On ? Of(totem) : null;
        if (crew == null) return;
        int most = Mathf.Min(MinionNames.Most, Greylings.Crew(totem)), gone = Away.Gone(totem);
        Array.Clear(bestOfAll, 0, bestOfAll.Length);
        Array.Clear(bestFree, 0, bestFree.Length);
        Array.Clear(freeAt, 0, freeAt.Length);
        for (int place = 0; place < most; place++)
        {
            if ((gone & (1 << place)) != 0) continue; // nobody waits for one that is away
            bool can = free(place);
            for (int skill = 0; skill < Count; skill++)
            {
                int at = Works.Of(place, skill), level = crew.Level[place, skill];
                if (at == Works.Never) continue;
                if (level > bestOfAll[skill, at]) bestOfAll[skill, at] = level;
                if (!can) continue;
                freeAt[skill, at] = true;
                if (level > bestFree[skill, at]) bestFree[skill, at] = level;
            }
        }

        for (int skill = 0; skill < Count; skill++)
        {
            for (int at = Works.First + 1; at <= Works.Last; at++)
            {
                bestOfAll[skill, at] = Mathf.Max(bestOfAll[skill, at], bestOfAll[skill, at - 1]);
                bestFree[skill, at] = Mathf.Max(bestFree[skill, at], bestFree[skill, at - 1]);
            }
        }
    }

    /// <summary>It has waited long enough for the best one: now anybody does it.</summary>
    private static bool Overdue(Greylings.Job job) => Time.time - job.Since >= (job.Kind == Automation.JobCook ? FoodGrace : Grace);

    /// <summary>Left for one that is much better at it and busy just now.</summary>
    internal static bool Kept(Greylings.Job job)
    {
        if (crew == null || !job.Careful || job.Skill < 0 || Overdue(job)) return false;
        for (int at = Works.First; at <= Works.Last; at++) if (freeAt[job.Skill, at] && bestFree[job.Skill, at] + Better > bestOfAll[job.Skill, at]) return false;
        return true;
    }

    /// <summary>This one leaves the job to somebody much better, whether they are free or busy.</summary>
    internal static bool Leaves(Greylings.Job job, int place) =>
        crew != null && job.Careful && Known(place, job.Skill) && crew.Level[place, job.Skill] + Better <= bestOfAll[job.Skill, Works.Of(place, job.Skill)] && !Overdue(job);

    /// <summary>Of those free now, one that is much better should go.</summary>
    internal static bool Outdone(Greylings.Job job, int place) =>
        crew != null && job.Careful && Known(place, job.Skill) && crew.Level[place, job.Skill] + Better <= bestFree[job.Skill, Works.Of(place, job.Skill)];

    /// <summary>It has a trade, and this isn't it. What a player wants it to do first is as good as its own.</summary>
    internal static bool Foreign(Greylings.Job job, int place) =>
        crew != null && Known(place, 0) && crew.Trade[place] is >= 0 and var trade && job.Skill != trade &&
        Works.Of(place, job.Skill) is Works.Usual or Works.Last && Works.Of(place, trade) != Works.Never;

    /// <summary>How many metres further away this job counts as for this minion: less for what it is good at, more for another's trade.</summary>
    internal static float Far(Greylings.Job job, int place)
    {
        if (crew == null || !Known(place, job.Skill)) return 0f;
        return (Foreign(job, place) ? OthersTrade : 0f) - crew.Level[place, job.Skill] * PerLevel;
    }
}
