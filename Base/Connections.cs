using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The game's own workbench-extension connection beam, drawn between an extension and its Overseer: while hovering
/// either one, and while placing an extension. Each beam fades a second after it was last asked for.
/// </summary>
internal static class Connections
{
    private static GameObject? prefab;
    private static readonly Dictionary<Object, (GameObject beam, float until)> beams = new();
    private static readonly List<Object> expired = new();

    public static void Find(ZNetScene scene)
    {
        if (prefab != null)
        {
            return;
        }

        foreach (GameObject p in scene.m_prefabs)
        {
            StationExtension? ext = p != null ? p.GetComponent<StationExtension>() : null;
            if (ext != null && ext.m_connectionPrefab != null)
            {
                prefab = ext.m_connectionPrefab;
                return;
            }
        }

        Overseer.logger.LogWarning("No station extension connection effect found; extensions won't show their link.");
    }

    public static Vector3 TotemPoint(OverseerTotem totem) => totem.transform.position + Vector3.up * 1.5f;

    public static Vector3 ExtensionPoint(Transform ext) => ext.position + Vector3.up * 0.7f;

    public static void Show(Object key, Vector3 from, Vector3 to)
    {
        if (prefab == null || key == null || !Overseer.featBeams.Value || !Overseer.modEnabled.Value)
        {
            return;
        }

        if (!beams.TryGetValue(key, out (GameObject beam, float until) entry) || entry.beam == null)
        {
            entry.beam = Object.Instantiate(prefab, from, Quaternion.identity);
        }

        Vector3 d = to - from;
        if (d.sqrMagnitude > 0.0001f)
        {
            entry.beam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(d.normalized));
            entry.beam.transform.localScale = new Vector3(1f, 1f, d.magnitude);
        }

        entry.until = Time.time + 1f;
        beams[key] = entry;
    }

    /// <summary>Every extension linked to this Overseer.</summary>
    public static void ShowAll(OverseerTotem totem)
    {
        foreach (OverseerExtension ext in Registry.Extensions)
        {
            if (ext != null && ext.Valid && Extensions.TotemNear(ext.transform.position) == totem)
            {
                Show(ext, ExtensionPoint(ext.transform), TotemPoint(totem));
            }
        }
    }

    public static void Tick()
    {
        if (beams.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<Object, (GameObject beam, float until)> kv in beams)
        {
            if (kv.Key == null || kv.Value.until < Time.time)
            {
                if (kv.Value.beam != null) Object.Destroy(kv.Value.beam);
                expired.Add(kv.Key!);
            }
        }

        foreach (Object k in expired) beams.Remove(k);
        expired.Clear();
    }
}
