using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Two small notes while you are in a base. Coming home after a while: what the Overseer got done (including the
/// catch-up when the base loads), raids since you left, and the favour left. And from the Herd Drum: a warning when one
/// kind of tame animal goes over the herd limit, since big herds cost frames. Checks every two seconds, only for the
/// base you stand in.
/// </summary>
internal static class Homecoming
{
    private static float checkWait = -1f;
    private const float CheckSeconds = 5f;
    private const float NoteDelay = 20f; // lets the catch-up finish first
    private const float HerdRepeat = 300f;

    private static float nextCheck;
    private static OverseerTotem? inside;
    private static OverseerTotem? noteFor;
    private static double noteSince;
    private static float noteAt;
    private static int[]? noteBase;
    private static float nextHerd;
    private static float nextStamp;
    private static int herdVersion = -1;
    private static float herdFallback;

    private static string Key(OverseerTotem t) => "overseer_visit_" + t.NView.GetZDO().m_uid.ID.ToString(CultureInfo.InvariantCulture) + "_" +
                                                  t.NView.GetZDO().m_uid.UserID.ToString(CultureInfo.InvariantCulture);

    private static double Now => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;

    public static void Tick(Player player)
    {
        if (Time.time < nextCheck || !Diagnostics.QuietFrame.Ready(ref checkWait))
        {
            return;
        }

        nextCheck = Time.time + CheckSeconds;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem != null && (!totem.Valid || !totem.Contains(player.transform.position)))
        {
            totem = null;
        }

        if (totem != inside)
        {
            inside = totem;
            nextStamp = 0f;
            Sorting.ShopDirty();
            if (totem != null) Arrive(player, totem);
        }

        if (totem == null)
        {
            return;
        }

        // The "last here" stamp: on arrival and every half minute, not every check (it builds strings).
        if (Time.time >= nextStamp)
        {
            nextStamp = Time.time + 30f;
            player.m_customData[Key(totem)] = Now.ToString("0", CultureInfo.InvariantCulture);
        }
        if (noteFor == totem && Time.time >= noteAt)
        {
            Note(totem);
            noteFor = null;
        }

        // Herd count: only after animals load, unload or are born, plus a slow pass for newly tamed ones.
        if (Overseer.herdLimit.Value > 0 && Report.Notes.Shows(false) && Time.time >= nextHerd &&
            (Registry.AnimalVersion != herdVersion || Time.time >= herdFallback) &&
            Tiers.Has(totem.Tier, Tiers.Animals))
        {
            Herd(totem);
        }
    }

    private static void Arrive(Player player, OverseerTotem totem)
    {
        noteFor = null;
        if (!player.m_customData.TryGetValue(Key(totem), out string text) ||
            !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double last))
        {
            return;
        }

        if (Now - last < Overseer.welcomeMinutes.Value * 60f)
        {
            return;
        }

        Moments.CameHome(totem);
        if (!Overseer.welcomeNote.Value || !Report.Notes.Shows(false)) return;
        noteFor = totem;
        noteSince = last;
        noteAt = Time.time + NoteDelay;
        noteBase = (int[])Automation.Done(totem).Clone();
    }

    private static void Note(OverseerTotem totem)
    {
        var jobs = new List<(string text, int n)>();
        int[] now = Automation.Done(totem);
        for (int job = 0; job < now.Length; job++)
        {
            int n = now[job] - (noteBase != null && job < noteBase.Length ? noteBase[job] : 0);
            if (n > 0) jobs.Add(($"{Text.T(Automation.JobKey[job])} {n}", n));
        }

        jobs.Sort((a, b) => b.n.CompareTo(a.n)); // the most first, the rest is on the report's page
        int raids = 0, lost = 0;
        foreach (RaidEntry e in RaidLog.Get(totem))
        {
            if (e.Start >= noteSince)
            {
                raids++;
                lost += e.Destroyed;
            }
        }

        double hours = (Now - noteSince) / 3600.0;
        string away = hours >= 1
            ? Text.T("home_hours", hours.ToString("0.#", CultureInfo.InvariantCulture))
            : Text.T("home_minutes", Mathf.RoundToInt((float)(hours * 60)));
        string done = jobs.Count > 0 ? Text.T("home_done", Lines.Few(jobs.ConvertAll(j => j.text), 5)) : Text.T("home_quiet");
        string attacks = raids > 0 ? "  " + Text.T("home_raids", raids, lost) : "";
        string favour = Overseer.UsesFavour ? "  " + Text.T("home_favour", totem.Favour.ToString("0")) : "";
        Report.Notes.Say(Text.T("home_back", away) + " " + done + attacks + favour);
    }

    private static void Herd(OverseerTotem totem)
    {
        herdVersion = Registry.AnimalVersion;
        herdFallback = Time.time + 120f;
        var counts = new Dictionary<string, int>();
        foreach (Tameable t in Registry.Animals)
        {
            if (t == null || t.m_character == null || !t.IsTamed() || !totem.Contains(t.transform.position)) continue;
            string name = t.m_character.m_name;
            counts[name] = (counts.TryGetValue(name, out int n) ? n : 0) + 1;
        }

        foreach (KeyValuePair<string, int> kv in counts)
        {
            if (kv.Value > Overseer.herdLimit.Value)
            {
                Report.Notes.Say(Text.T("herd_over", Text.Localize(kv.Key), kv.Value, Overseer.herdLimit.Value));
                nextHerd = Time.time + HerdRepeat;
                return;
            }
        }

        nextHerd = Time.time + 30f;
    }
}
