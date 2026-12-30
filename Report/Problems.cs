using System.Collections.Generic;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// The Problems tab, filled in by Hearth Sense. Each refresh checks a few machines, one per frame, and keeps the answers,
/// so a big base is covered over several refreshes without a heavy frame.
/// </summary>
internal static class Problems
{
    private static readonly Dictionary<GameObject, List<(string problem, string? fix)>> results = new();
    private static readonly List<GameObject> queue = new();
    private static readonly List<GameObject> gone = new();
    private static int next;
    private static Vector3 lastCenter = Vector3.positiveInfinity;
    private static Snapshot? current;
    private static int checkedThisRefresh;

    /// <summary>Checks one machine. Returns true when this refresh has checked enough.</summary>
    public static bool Step(Snapshot snapshot, Player player, List<GameObject> scratch)
    {
        if (snapshot != current)
        {
            // A new refresh: work out which machines are in the base now.
            current = snapshot;
            checkedThisRefresh = 0;
            if (snapshot.Center != lastCenter)
            {
                results.Clear();
                next = 0;
                lastCenter = snapshot.Center;
            }

            scratch.Clear();
            snapshot.AddDiagnosable(scratch);
            queue.Clear();
            queue.AddRange(scratch);
            var inBase = new HashSet<GameObject>(queue);
            gone.Clear();
            foreach (GameObject key in results.Keys)
            {
                if (key == null || !inBase.Contains(key))
                {
                    gone.Add(key!);
                }
            }

            foreach (GameObject key in gone)
            {
                results.Remove(key);
            }
        }

        if (queue.Count == 0 || checkedThisRefresh >= Mathf.Min(Overseer.problemsPerRefresh.Value, queue.Count))
        {
            current = null;
            return true;
        }

        next %= queue.Count;
        GameObject target = queue[next++];
        checkedThisRefresh++;
        if (target != null)
        {
            float started = Time.realtimeSinceStartup;
            List<(string, string?)>? found = Integrations.Diagnose(target, player);
            if (Time.realtimeSinceStartup - started > 0.008f)
            {
                // A slow check (smoke routing, for one): that's enough for this refresh, so only one frame hitches.
                checkedThisRefresh = int.MaxValue / 2;
            }

            if (found == null || found.Count == 0)
            {
                results.Remove(target);
            }
            else
            {
                results[target] = found;
            }
        }

        return false;
    }

    public static void Build(Snapshot snapshot, out int count)
    {
        count = 0;
        snapshot.Head(Tab.Problems, Text.T("problems_head", CountAll()));
        snapshot.Plain(Tab.Problems, Text.Color(Text.T("problems_note", Mathf.Max(queue.Count, results.Count)), Text.Dim));
        if (results.Count == 0)
        {
            snapshot.Empty(Tab.Problems, Text.T("problems_none"));
            return;
        }

        // One group per problem, listing every machine that has it.
        foreach (KeyValuePair<GameObject, List<(string problem, string? fix)>> kv in results)
        {
            if (kv.Key == null)
            {
                continue;
            }

            Piece? piece = kv.Key.GetComponentInParent<Piece>();
            string name = piece != null ? Text.Localize(piece.m_name) : Utils.GetPrefabName(kv.Key);
            string line = $"{name}  {Text.Color(Text.Where(snapshot.Center, kv.Key.transform.position), Text.Dim)}";
            foreach ((string problem, string? fix) in kv.Value)
            {
                count++;
                Group g = snapshot.G(Tab.Problems, "p_" + problem, problem, Text.Warn);
                if (!string.IsNullOrEmpty(fix) && g.Note == null)
                {
                    g.Note = Text.Color(fix!, Text.Dim);
                }

                g.Items.Add(new Ref(kv.Key, line));
            }
        }
    }

    private static int CountAll()
    {
        int n = 0;
        foreach (List<(string, string?)> list in results.Values)
        {
            n += list.Count;
        }

        return n;
    }
}
