using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Overseer.Base;

/// <summary>
/// Minions that another mod has sent off, such as on an expedition: until their time is over they do no jobs, aren't seen
/// and don't count as a hand. Kept on the Overseer by their place in the crew, with the time they are back, so they come
/// back by themselves even when that mod is gone.
/// </summary>
internal static class Away
{
    private const int LongestWhy = 60;
    private static readonly int Key = "overseer_minion_away".GetStableHashCode();

    private sealed class Sheet
    {
        public string Text = "";
        public readonly double[] Until = new double[MinionNames.Most];
        public readonly string[] Why = new string[MinionNames.Most];
        public int Gone; // a bit for each place that is away
        public double Next = double.MaxValue; // when the first of them is back
    }

    private static readonly Dictionary<OverseerTotem, Sheet> sheets = new();

    private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0;

    private static Sheet? Get(OverseerTotem totem)
    {
        if (!totem.Valid) return null;
        string text = totem.NView.GetZDO().GetString(Key, "");
        if (!sheets.TryGetValue(totem, out Sheet? sheet))
        {
            if (text.Length == 0) return null; // nobody was ever sent off here
            Registry.Forget(sheets);
            sheets[totem] = sheet = new Sheet();
        }

        if (!ReferenceEquals(text, sheet.Text) && text != sheet.Text) Read(sheet, text);
        else if (sheet.Next < double.MaxValue && Now >= sheet.Next) Count(sheet);
        return sheet;
    }

    private static void Read(Sheet sheet, string text)
    {
        sheet.Text = text;
        Array.Clear(sheet.Until, 0, sheet.Until.Length);
        foreach (string part in text.Split(';'))
        {
            string[] v = part.Split(':');
            if (v.Length != 3 || !int.TryParse(v[0], out int place) || place is < 0 or >= MinionNames.Most ||
                !double.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double until)) continue;
            sheet.Until[place] = until;
            sheet.Why[place] = v[2];
        }

        Count(sheet);
    }

    private static void Count(Sheet sheet)
    {
        double now = Now;
        sheet.Gone = 0;
        sheet.Next = double.MaxValue;
        for (int place = 0; place < MinionNames.Most; place++)
        {
            if (sheet.Until[place] <= now) continue;
            sheet.Gone |= 1 << place;
            sheet.Next = Math.Min(sheet.Next, sheet.Until[place]);
        }
    }

    /// <summary>A bit for each place in the crew whose minion is away.</summary>
    public static int Gone(OverseerTotem totem) => Get(totem)?.Gone ?? 0;

    public static bool Is(OverseerTotem totem, int place) => place is >= 0 and < MinionNames.Most && (Gone(totem) & (1 << place)) != 0;

    /// <summary>When it is back, in the world's seconds; 0 when it isn't away.</summary>
    public static double Until(OverseerTotem totem, int place) => Is(totem, place) ? sheets[totem].Until[place] : 0.0;

    /// <summary>Why it is away and how long still, for the report; "" when it is home.</summary>
    public static string Line(OverseerTotem totem, int place)
    {
        if (!Is(totem, place)) return "";
        Sheet sheet = sheets[totem];
        string back = Text.T("minion_back", (int)Math.Ceiling((sheet.Until[place] - Now) / 60.0));
        return sheet.Why[place].Length > 0 ? sheet.Why[place] + ", " + back : back;
    }

    public static void Set(OverseerTotem totem, int place, double until, string why) =>
        totem.NView.InvokeRPC("RPC_OverseerAway", place, until, BaseLog.Clean(why, LongestWhy)); // to whoever runs it, often ourselves

    /// <summary>The change itself, on the PC that runs the Overseer. A time that is over: it is back now.</summary>
    internal static void Changed(OverseerTotem totem, long sender, int place, double until, string why)
    {
        if (!totem.Valid || !totem.NView.IsOwner() || place is < 0 or >= MinionNames.Most || double.IsNaN(until) || double.IsInfinity(until) ||
            !Access.Sender(sender, totem.transform.position)) return;
        var sheet = new Sheet();
        Read(sheet, totem.NView.GetZDO().GetString(Key, ""));
        sheet.Until[place] = until;
        sheet.Why[place] = BaseLog.Clean(why, LongestWhy);
        double now = Now;
        var sb = new StringBuilder();
        for (int p = 0; p < MinionNames.Most; p++)
        {
            if (sheet.Until[p] <= now) continue;
            sb.Append(p).Append(':').Append(sheet.Until[p].ToString("0.#", CultureInfo.InvariantCulture)).Append(':').Append(sheet.Why[p]).Append(';');
        }

        totem.NView.GetZDO().Set(Key, sb.ToString());
        if (Is(totem, place)) Greylings.Dismiss(totem, place);
    }
}
