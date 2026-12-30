using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Leaves alone what something else keeps doing or undoing: another mod, or a friend.</summary>
internal static partial class Automation
{
    // Learning: machines whose job keeps getting done by something else before a minion gets there (another mod, a
    // friend) are left alone for a while, so two things don't fight over one smelter.
    private const int BeatenLimit = 3;
    private static readonly Dictionary<object, (int beaten, float until)> learned = new();

    /// <summary>Machines left alone right now, for the report.</summary>
    public static int LeftAlone
    {
        get
        {
            int n = 0;
            foreach (KeyValuePair<object, (int beaten, float until)> kv in learned) if (kv.Value.until > Time.time) n++;
            return n;
        }
    }

    // Moves between chests that keep having to be made again (another sorter putting things back, something draining a
    // stocked chest): after too many in a short while, that item is left alone there.
    private static readonly Dictionary<string, List<float>> repeats = new();

    /// <summary>Records a chest move; true when it keeps repeating and should be left alone from now on.</summary>
    private static bool Repeating(string key, string label, int limit, float window, Container a, Container b)
    {
        if (!Overseer.learnElsewhere.Value)
        {
            return false;
        }

        if (HandledLately(a, window) || HandledLately(b, window) || PlayerNear(a.transform.position) || PlayerNear(b.transform.position))
        {
            repeats.Remove(key); // someone is using these chests by hand: start counting again
            return false;
        }

        if (!repeats.TryGetValue(key, out List<float>? times))
        {
            if (repeats.Count > 512) repeats.Clear();
            repeats[key] = times = new List<float>();
        }

        times.RemoveAll(t => t < Time.time - window);
        times.Add(Time.time);
        if (times.Count < limit)
        {
            return false;
        }

        times.Clear();
        learned[key] = (0, Time.time + Overseer.learnMinutes.Value * 60f);
        Overseer.logger.LogInfo($"Overseer: \"{label}\" keeps being undone by something else, leaving it for {Overseer.learnMinutes.Value:0} min.");
        return true;
    }

    private static bool Skipped(object key) => learned.TryGetValue(key, out (int beaten, float until) l) && l.until > Time.time;

    /// <summary>A player stands within a few metres: whatever just happened here was probably done by hand.</summary>
    private static bool PlayerNear(Vector3 at)
    {
        foreach (Player p in Player.s_players)
        {
            if (p != null && (p.transform.position - at).sqrMagnitude < HandRange * HandRange) return true;
        }

        return false;
    }

    private const float HandRange = 6f;

    // Chests a player opened, and when: moves to or from them don't count towards learning for a while.
    private static readonly Dictionary<Container, float> opened = new();

    internal static void OpenedByHand(Container c)
    {
        if (c == null) return;
        if (opened.Count > 256) opened.Clear();
        opened[c] = Time.time;
    }

    private static bool HandledLately(Container c, float window) =>
        c != null && (c.IsInUse() || (opened.TryGetValue(c, out float at) && Time.time - at < window));

    /// <summary>Jobs are let go because their base is being unloaded: nobody beat us to them.</summary>
    internal static bool Unloading;

    private static void Beaten(object key, string label, Vector3 at)
    {
        if (Unloading || !Overseer.learnElsewhere.Value || PlayerNear(at))
        {
            return; // a person did it (or could have): that's not something else doing the job
        }

        int beaten = (learned.TryGetValue(key, out (int beaten, float until) l) ? l.beaten : 0) + 1;
        if (beaten < BeatenLimit)
        {
            learned[key] = (beaten, 0f);
            return;
        }

        learned[key] = (0, Time.time + Overseer.learnMinutes.Value * 60f);
        Overseer.logger.LogInfo($"Overseer: \"{label}\" keeps getting done by something else, leaving it for {Overseer.learnMinutes.Value:0} min.");
        if (learned.Count > 256)
        {
            var old = new List<object>();
            foreach (KeyValuePair<object, (int beaten, float until)> kv in learned)
            {
                if (kv.Value.until < Time.time || (kv.Key is Object o && o == null)) old.Add(kv.Key);
            }

            foreach (object k in old) learned.Remove(k);
        }
    }
}
