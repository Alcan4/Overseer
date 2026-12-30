using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// What a minion holds: the look of a game item, shown on one mesh between its hands, or a tool in its right one. Nothing is spawned; the item's own mesh
/// and materials are shared, and each item is looked up once.
/// </summary>
internal sealed class CarriedItem
{
    private const float MinSize = 0.22f, MaxSize = 0.42f; // metres, along the longest side

    private sealed class Look
    {
        public Mesh Mesh = null!;
        public Material[] Materials = null!;
        public Vector3 Scale;
        public Vector3 Long; // the direction it is longest in
        public Vector3 Grip; // where it is held as a tool, and from there which way it points
        public Vector3 Points;
    }

    private static readonly Dictionary<int, Look?> looks = new();
    private static readonly Dictionary<string, int> hashes = new();
    private static ObjectDB? known;
    private static int learnt; // how many of its items

    private static readonly Vector3 Between = new(0f, 0.185f, 0.335f); // the two hands, seen from the body, with the arms out in front

    private readonly Transform body, hand;
    private GameObject? held;
    private MeshFilter? filter;
    private MeshRenderer? renderer;

    public CarriedItem(Transform body, Transform hand)
    {
        this.body = body;
        this.hand = hand;
    }

    public bool Shown => held != null && held.activeSelf;

    /// <summary>The prefab hash of the item with this shared name ("$item_wood"), 0 if there is none.</summary>
    public static int HashOf(string? sharedName)
    {
        if (string.IsNullOrEmpty(sharedName) || ObjectDB.instance == null) return 0;
        Learn();
        return hashes.TryGetValue(sharedName!, out int hash) ? hash : 0;
    }

    /// <summary>Goes through the game's items once, while the world loads, and later only through those that mods have added since.</summary>
    internal static void Learn()
    {
        ObjectDB db = ObjectDB.instance;
        if (db == null) return;
        if (!ReferenceEquals(known, db) || db.m_items.Count < learnt)
        {
            known = db;
            learnt = 0;
            hashes.Clear();
            looks.Clear();
        }

        for (; learnt < db.m_items.Count; learnt++)
        {
            GameObject go = db.m_items[learnt];
            if (go == null || go.GetComponent<ItemDrop>() is not { } drop || drop.Shared() is not { Length: > 0 } name || hashes.ContainsKey(name)) continue;
            hashes[name] = go.name.GetStableHashCode();
        }
    }

    public void Show(int hash, bool tool)
    {
        Look? look = hash != 0 ? LookOf(hash) : null;
        if (look == null)
        {
            if (held != null) held.SetActive(false);
            return;
        }

        if (held == null)
        {
            held = new GameObject("carried") { layer = hand.gameObject.layer };
            filter = held.AddComponent<MeshFilter>();
            renderer = held.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        filter!.sharedMesh = look.Mesh;
        renderer!.sharedMaterials = look.Materials;
        Transform t = held.transform;
        t.SetParent(tool ? hand : body, false);
        // Long things go sideways across both arms; a tool sticks out of the fist.
        Quaternion turn = tool ? Quaternion.FromToRotation(look.Points, Vector3.forward) : Quaternion.FromToRotation(look.Long, Vector3.right);
        t.localScale = look.Scale;
        t.localRotation = turn;
        t.localPosition = (tool ? Vector3.zero : Between) - turn * Vector3.Scale(tool ? look.Grip : look.Mesh.bounds.center, look.Scale);
        held.SetActive(true);
    }

    private static Look? LookOf(int hash)
    {
        if (looks.TryGetValue(hash, out Look? look))
        {
            return look;
        }

        GameObject? prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(hash) : null;
        if (prefab == null)
        {
            return null;
        }

        foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            MeshRenderer? mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled || !mf.gameObject.activeSelf)
            {
                continue;
            }

            Vector3 scale = mf.transform.lossyScale;
            Vector3 size = Vector3.Scale(mf.sharedMesh.bounds.size, scale);
            float longest = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            if (longest < 0.001f)
            {
                continue;
            }

            Vector3 to = Mathf.Abs(size.x) >= longest ? Vector3.right : Mathf.Abs(size.y) >= longest ? Vector3.up : Vector3.forward;
            look = new Look
            {
                Mesh = mf.sharedMesh, Materials = mr.sharedMaterials, Scale = scale * (Mathf.Clamp(longest, MinSize, MaxSize) / longest),
                Long = to, Grip = mf.sharedMesh.bounds.center, Points = to
            };
            // Things you can wield hang on an "attach" point at their grip.
            Transform? attach = prefab.transform.Find("attach");
            if (attach != null && mf.transform.IsChildOf(attach))
            {
                look.Grip = mf.transform.InverseTransformPoint(attach.position);
                Vector3 points = Vector3.Scale(mf.sharedMesh.bounds.center - look.Grip, look.Scale);
                if (points.sqrMagnitude > 0.0009f) look.Points = points.normalized;
            }

            break;
        }

        looks[hash] = look;
        return look;
    }
}
