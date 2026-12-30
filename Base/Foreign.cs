using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Tells what other mods added from what is the game's own, by the list of prefabs the game comes with. Read once while the game starts, on a
/// thread of its own. Without that list nothing counts as another mod's.
/// </summary>
internal static class Foreign
{
    private static volatile HashSet<string>? own;
    private const string Line = "path in bundle:", End = ".prefab";

    internal static void Read()
    {
        string file = Path.Combine(Application.streamingAssetsPath, "SoftRef", "manifest_extended");
        Task.Run(() =>
        {
            try
            {
                var found = new HashSet<string>();
                foreach (string line in File.ReadLines(file))
                {
                    if (!line.EndsWith(End, StringComparison.Ordinal) || line.IndexOf(Line, StringComparison.Ordinal) < 0) continue;
                    int from = line.LastIndexOf('/') + 1;
                    found.Add(line.Substring(from, line.Length - End.Length - from));
                }

                if (found.Contains("piece_workbench")) own = found; // else the game keeps another kind of list by now
            }
            catch (Exception)
            {
                // Then nothing counts as another mod's.
            }
        });
    }

    public static bool Is(Component? thing)
    {
        if (own is not { } known || thing == null) return false;
        // Asked for machines on every round, and the answer never changes.
        int id = thing.gameObject.GetInstanceID();
        if (answers.TryGetValue(id, out bool foreign)) return foreign;
        if (answers.Count > 1024) answers.Clear();
        return answers[id] = !known.Contains(Utils.GetPrefabName(thing.gameObject));
    }

    private static readonly Dictionary<int, bool> answers = new();
}
