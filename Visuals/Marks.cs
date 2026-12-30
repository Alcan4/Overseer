using System.Collections.Generic;
using Overseer.Base;
using UnityEngine;
using UnityEngine.Rendering;

namespace Overseer.Visuals;

/// <summary>Lines drawn on top of everything, so a highlighted chest shows through walls.</summary>
internal static class LineMaterial
{
    private static Material? material;

    public static Material Get()
    {
        if (material != null)
        {
            return material;
        }

        Shader? shader = Shader.Find("Hidden/Internal-Colored");
        if (shader != null)
        {
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)CompareFunction.Always);
        }
        else
        {
            material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
        }

        material.renderQueue = 4000;
        return material;
    }

    public static LineRenderer Line(Transform parent, Color color, float width, bool loop)
    {
        var go = new GameObject("OverseerLine");
        go.transform.SetParent(parent, false);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = Get();
        line.useWorldSpace = true;
        line.loop = loop;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = color;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 0;
        return line;
    }
}

/// <summary>
/// Highlights things picked in the report: a box around each one and a beam above it, visible through walls.
/// They are drawn over a few frames when there are many. Nothing runs while no highlight is showing.
/// </summary>
internal static class Highlights
{
    private const int MaxMarks = 400;
    private static readonly Color Box = new(1f, 0.82f, 0.3f, 0.95f);
    private static readonly Color Beam = new(1f, 0.82f, 0.3f, 0.45f);

    private static GameObject? root;
    private static float until;
    private const double BudgetMs = 0.5; // a frame
    private static readonly Queue<GameObject> toMark = new();
    private static readonly System.Diagnostics.Stopwatch budget = new();

    public static string Current { get; private set; } = "";

    public static bool Active => root != null;

    /// <summary>Highlights these, replacing what was highlighted. The same key again turns the highlight off.</summary>
    public static int Show(string key, IEnumerable<GameObject?> targets)
    {
        if (Active && key == Current)
        {
            Clear();
            return 0;
        }

        Clear();
        root = new GameObject("OverseerHighlights");
        Current = key;
        until = Time.time + Overseer.highlightSeconds.Value;
        foreach (GameObject? target in targets)
        {
            if (target != null && toMark.Count < MaxMarks) toMark.Enqueue(target);
        }

        int n = toMark.Count;

        if (n == 0)
        {
            Clear();
        }

        return n;
    }

    public static void Clear()
    {
        if (root != null)
        {
            Object.Destroy(root);
        }

        root = null;
        toMark.Clear();
        Current = "";
    }

    public static void Tick()
    {
        if (Current.Length == 0) return;
        if (root == null || Time.time > until)
        {
            Clear();
            return;
        }

        if (toMark.Count == 0) return;
        budget.Restart();
        do
        {
            if (toMark.Dequeue() is { } target && target != null) Mark(target);
        } while (toMark.Count > 0 && budget.Elapsed.TotalMilliseconds < BudgetMs);
    }

    private static void Mark(GameObject target)
    {
        Bounds b = BoundsOf(target);
        Vector3 min = b.min, max = b.max;
        LineRenderer box = LineMaterial.Line(root!.transform, Box, 0.05f, false);
        // One strip that walks every edge of the box.
        var p = new[]
        {
            new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z),
            new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z)
        };
        box.positionCount = p.Length;
        box.SetPositions(p);

        LineRenderer beam = LineMaterial.Line(root.transform, Beam, 0.12f, false);
        Vector3 top = new(b.center.x, max.y, b.center.z);
        beam.positionCount = 2;
        beam.SetPosition(0, top);
        beam.SetPosition(1, top + Vector3.up * 12f);
    }

    private static Bounds BoundsOf(GameObject target)
    {
        bool any = false;
        var bounds = new Bounds(target.transform.position, Vector3.one * 0.5f);
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer))
            {
                continue;
            }

            if (!any)
            {
                bounds = r.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        bounds.Expand(0.15f);
        return bounds;
    }
}

/// <summary>The ring that shows how far a base reaches. Drawn once when turned on; it costs nothing per frame.</summary>
internal static class RadiusRing
{
    private const int Points = 120;
    private static readonly Color RingColor = new(0.55f, 1f, 0.45f, 0.8f);

    private static GameObject? ring;
    private static OverseerTotem? shownFor;
    private static float shownRadius;

    public static bool IsShown(OverseerTotem totem) => ring != null && shownFor == totem;

    public static void Toggle(OverseerTotem totem)
    {
        if (IsShown(totem))
        {
            Hide();
            return;
        }

        Show(totem);
    }

    public static void Hide()
    {
        if (ring != null)
        {
            Object.Destroy(ring);
        }

        ring = null;
        shownFor = null;
    }

    /// <summary>Called by the totem when it loads, unloads or changes tier.</summary>
    public static void Refresh(OverseerTotem totem)
    {
        if (shownFor == null && ring != null)
        {
            Hide(); // its Overseer was unloaded
            return;
        }

        if (shownFor == totem && Mathf.Abs(totem.Radius - shownRadius) > 0.01f)
        {
            Show(totem);
        }
    }

    private static void Show(OverseerTotem totem)
    {
        Hide();
        shownFor = totem;
        shownRadius = totem.Radius;
        ring = new GameObject("OverseerRadius");
        ring.transform.SetParent(totem.transform, false);
        LineRenderer line = LineMaterial.Line(ring.transform, RingColor, 0.12f, true);
        line.positionCount = Points;
        Vector3 c = totem.transform.position;
        for (int i = 0; i < Points; i++)
        {
            float a = i * Mathf.PI * 2f / Points;
            var p = new Vector3(c.x + Mathf.Cos(a) * shownRadius, c.y, c.z + Mathf.Sin(a) * shownRadius);
            // The ground itself: anything solid would take in trees and roofs.
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(p, out float h))
            {
                p.y = Mathf.Max(h, ZoneSystem.instance.m_waterLevel);
            }

            p.y += 0.35f;
            line.SetPosition(i, p);
        }
    }
}
