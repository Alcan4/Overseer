using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Which minion does what, set on the report's Priorities page: for each minion and each kind of work (the trades) a number
/// from 1, done first, to 4, done last, or never. Everybody starts at 3, and then all of it is as if it weren't there. Kept
/// on the Overseer, by the minion's place in the crew, like its name.
/// </summary>
internal static class Works
{
    public const int Never = 0, First = 1, Usual = 3, Last = 4;
    public const int All = -1; // instead of a place or a kind of work

    private static readonly int Key = "overseer_minion_work".GetStableHashCode();
    private static readonly string plain = new((char)('0' + Usual), Trades.Count);

    private sealed class Sheet
    {
        public string Text = "";
        public readonly int[,] Of = new int[MinionNames.Most, Trades.Count];
        public int Crew = -1; // the size of the crew Nobody was worked out for
        public int Gone; // who was away then
        public int Nobody; // a bit for each kind of work that no minion does
    }

    private static readonly Dictionary<OverseerTotem, Sheet> sheets = new();

    public static bool On => Overseer.minionWork.Value;

    private static Sheet? Get(OverseerTotem totem)
    {
        if (!On || !totem.Valid) return null;
        string text = totem.NView.GetZDO().GetString(Key, "");
        if (!sheets.TryGetValue(totem, out Sheet? sheet))
        {
            if (text.Length == 0) return null; // nothing was ever set here
            Registry.Forget(sheets);
            sheets[totem] = sheet = new Sheet();
        }

        if (sheet.Crew < 0 || !ReferenceEquals(text, sheet.Text) && text != sheet.Text) Read(sheet, text);
        int crew = Mathf.Min(MinionNames.Most, Greylings.Crew(totem));
        int gone = Away.Gone(totem);
        if (sheet.Crew != crew || sheet.Gone != gone) Count(sheet, crew, gone);
        return sheet;
    }

    private static void Read(Sheet sheet, string text)
    {
        sheet.Text = text;
        sheet.Crew = -1;
        for (int place = 0; place < MinionNames.Most; place++) for (int skill = 0; skill < Trades.Count; skill++) sheet.Of[place, skill] = Usual;
        foreach (string part in text.Split(';'))
        {
            int colon = part.IndexOf(':');
            if (colon < 1 || !int.TryParse(part.Substring(0, colon), out int place) || place is < 0 or >= MinionNames.Most) continue;
            for (int skill = 0; skill < Trades.Count && colon + 1 + skill < part.Length; skill++)
            {
                if (part[colon + 1 + skill] - '0' is >= Never and <= Last and var value) sheet.Of[place, skill] = value;
            }
        }
    }

    private static void Count(Sheet sheet, int crew, int gone)
    {
        sheet.Crew = crew;
        sheet.Gone = gone;
        sheet.Nobody = (1 << Trades.Count) - 1;
        for (int place = 0; place < crew; place++)
        {
            if ((gone & (1 << place)) != 0) continue;
            for (int skill = 0; skill < Trades.Count; skill++) if (sheet.Of[place, skill] != Never) sheet.Nobody &= ~(1 << skill);
        }

        if (!Links.Gems.Here) sheet.Nobody |= 1 << Trades.Gems; // there is no such work
    }

    public static int Of(OverseerTotem totem, int place, int skill) =>
        skill >= 0 && place is >= 0 and < MinionNames.Most && Get(totem) is { } sheet ? sheet.Of[place, skill] : Usual;

    /// <summary>A bit for each kind of work that no minion of this base does; 0 as good as always.</summary>
    public static int Nobody(OverseerTotem totem) => Get(totem)?.Nobody ?? 0;

    public static bool Nobody(OverseerTotem totem, int skill) => skill >= 0 && (Nobody(totem) & (1 << skill)) != 0;

    private const int Crafts = (1 << Trades.Cooking) | (1 << Trades.Crafting) | (1 << Trades.Gems), Machines = (1 << Trades.Tending) | (1 << Trades.Gems);

    /// <summary>No minion of this base does this job at all, so there is no need to look for any.</summary>
    public static bool Off(OverseerTotem totem, int job)
    {
        if (Away.Gone(totem) != 0 && Greylings.Home(totem) == 0) return true;
        int nobody = Nobody(totem);
        if (nobody == 0) return false;
        int kinds = job switch
        {
            Automation.JobCraft => Crafts,
            Automation.JobSmelt => Machines, // the gem furnace is one too
            _ => Trades.Of(job, null, -1) is >= 0 and var skill ? 1 << skill : 0
        };
        return kinds != 0 && (nobody & kinds) == kinds;
    }

    // ---------------------------------------------------------------- who does what: for the crew looked at last

    private static Sheet? crew;
    private static int someone; // a bit for each kind of work that somebody free does

    /// <summary>With <see cref="Trades.Look"/>, before a base's jobs are given out.</summary>
    internal static void Look(OverseerTotem totem, Func<int, bool> free)
    {
        crew = Get(totem);
        if (crew == null) return;
        someone = 0;
        for (int place = 0; place < crew.Crew; place++)
        {
            if (!free(place)) continue;
            for (int skill = 0; skill < Trades.Count; skill++) if (crew.Of[place, skill] != Never) someone |= 1 << skill;
        }
    }

    internal static int Of(int place, int skill) => crew != null && skill >= 0 && place is >= 0 and < MinionNames.Most ? crew.Of[place, skill] : Usual;

    /// <summary>This one doesn't do that.</summary>
    internal static bool Refuses(Greylings.Job job, int place) => Of(place, job.Skill) == Never;

    /// <summary>Nobody who does that is free now.</summary>
    internal static bool Waits(Greylings.Job job) => crew != null && job.Skill >= 0 && (someone & (1 << job.Skill)) == 0;

    // ---------------------------------------------------------------- setting it

    /// <summary>What a click makes of it: one up (3, 2, 1, never, 4), or the other way round.</summary>
    internal static int After(int value, bool up) => up ? (value == Never ? Last : value - 1) : value == Last ? Never : value + 1;

    /// <summary>For one minion and kind of work the new value; for <see cref="All"/> of the crew 1 or -1 for a step up or down; for all work of all of them back to the usual.</summary>
    public static void Set(OverseerTotem totem, int place, int skill, int value)
    {
        if (totem.Valid) totem.NView.InvokeRPC("RPC_OverseerWork", place, skill, value); // to whoever runs it, often ourselves
    }

    /// <summary>The change itself, on the PC that runs the Overseer.</summary>
    internal static void Changed(OverseerTotem totem, long sender, int place, int skill, int value)
    {
        if (!On || !totem.Valid || !totem.NView.IsOwner() || place is < All or >= MinionNames.Most || skill is < All or >= Trades.Count || (skill == All && place != All) ||
            !Access.Sender(sender, totem.transform.position)) return;
        if (place == All ? skill != All && value is not (1 or -1) : value is < Never or > Last) return;
        var sheet = new Sheet();
        if (skill != All) Read(sheet, totem.NView.GetZDO().GetString(Key, ""));
        else Read(sheet, "");
        if (place != All) sheet.Of[place, skill] = value;
        else if (skill != All) for (int p = 0; p < MinionNames.Most; p++) sheet.Of[p, skill] = Step(sheet.Of[p, skill], value > 0);
        totem.NView.GetZDO().Set(Key, Write(sheet));
    }

    /// <summary>For the whole crew it stops at both ends, so a few clicks bring everybody to the same.</summary>
    internal static int Step(int value, bool up)
    {
        int at = value == Never ? Last + 1 : value;
        at = Mathf.Clamp(at + (up ? -1 : 1), First, Last + 1);
        return at > Last ? Never : at;
    }

    private static string Write(Sheet sheet)
    {
        var sb = new StringBuilder();
        var row = new char[Trades.Count];
        for (int place = 0; place < MinionNames.Most; place++)
        {
            for (int skill = 0; skill < Trades.Count; skill++) row[skill] = (char)('0' + sheet.Of[place, skill]);
            string set = new(row);
            if (set != plain) sb.Append(place).Append(':').Append(set).Append(';');
        }

        return sb.ToString();
    }
}
