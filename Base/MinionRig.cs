using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What a minion does with its arms, on top of standing or walking. Sent to other players as a number: only add at the end.</summary>
internal enum Gesture { Swing, Throw, Hop, Reach, Shrug, Wave, Cheer }

/// <summary>
/// Moves a minion's six bones: a gait whose steps match how fast it really goes, plus gestures, carrying, sitting and
/// holding a torch. Plain sums, no animator and no physics, and only run while somebody can see it.
/// </summary>
internal sealed class MinionRig
{
    // How long each gesture takes, and when the hand gets to where it is going.
    private static readonly float[] Lasts = { 0.95f, 0.95f, 0.75f, 0.7f, 2.2f, 1.8f, 1.7f };
    private static readonly float[] Hits = { 0.5f, 0.5f, 0.3f, 0.35f, 0.8f, 0.6f, 0.6f };

    private const float IconSize = 0.32f;
    private const int MaxTorchLights = 3; // more torches than this only look lit

    internal static float Length(Gesture g) => Lasts[(int)g];
    internal static float HitAt(Gesture g) => Hits[(int)g];

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static int torchLights;

    private readonly Transform root, rig, body, head, armL, armR, legL, legR, torch;
    private readonly SkinnedMeshRenderer skin;
    private readonly MeshFilter hat;
    private readonly MeshRenderer hatRenderer;
    private readonly Light? light;
    private readonly CarriedItem carried;
    private readonly float own; // so no two of them move in step
    private SpriteRenderer? icon;

    private float phase, lean, sit, hold, bodyYaw;
    private Vector3 left, right, neck; // arm and head angles as shown, eased towards what they should be
    private Gesture gesture;
    private float gestureAt = -10f;
    private bool torchOut, lit, tool;

    public bool Sitting;

    /// <summary>Set by the prefab's looks; null when the parts aren't there.</summary>
    public static MinionRig? Of(Transform root)
    {
        try
        {
            return new MinionRig(root);
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"The minion model is incomplete: {e.Message}");
            return null;
        }
    }

    private MinionRig(Transform root)
    {
        this.root = root;
        rig = Part(root, "rig");
        body = Part(rig, "body");
        head = Part(body, "head");
        armL = Part(body, "arm_l");
        armR = Part(body, "arm_r");
        legL = Part(rig, "leg_l");
        legR = Part(rig, "leg_r");
        torch = Part(armL, "hand/torch");
        light = torch.GetComponentInChildren<Light>(true);
        skin = Part(root, "skin").GetComponent<SkinnedMeshRenderer>();
        Transform worn = Part(head, "hat");
        hat = worn.GetComponent<MeshFilter>();
        hatRenderer = worn.GetComponent<MeshRenderer>();
        carried = new CarriedItem(body, Part(armR, "hand"));
        own = UnityEngine.Random.Range(0f, 100f);
    }

    private static Transform Part(Transform parent, string path) => parent.Find(path) ?? throw new Exception("no " + path);

    public bool Visible => skin.isVisible;

    // ---------------------------------------------------------------- what it wears and holds

    private static readonly Dictionary<int, (Mesh mesh, Material[] materials)> hats = new();
    private static readonly MaterialPropertyBlock?[] tints = new MaterialPropertyBlock?[Roles.Hats + 1];

    /// <summary>A hat and an eye in its colour; -1 for a bare head.</summary>
    public void Dress(int role)
    {
        role = Mathf.Clamp(role, -1, Roles.Hats - 1);
        hatRenderer.enabled = role >= 0;
        if (role >= 0) PutOn(role);
        MaterialPropertyBlock? tint = tints[role + 1];
        if (tint == null)
        {
            Color c = Roles.Eye(role);
            tints[role + 1] = tint = new MaterialPropertyBlock();
            tint.SetColor(ColorId, Color.Lerp(Color.white, c, 0.85f));
            tint.SetColor(EmissionId, c * 0.8f);
        }

        skin.SetPropertyBlock(tint, 1);
    }

    private void PutOn(int role)
    {
        if (!hats.TryGetValue(role, out (Mesh mesh, Material[] materials) h) || h.mesh == null)
        {
            // The stations' hats are part of the model. The Guck Lantern's has both materials, the plain and the glowing one.
            Transform source = Part(root, "hats/" + Roles.Hat[role < Roles.Count ? role : Roles.Guck]);
            Mesh mesh = role < Roles.Count ? source.GetComponent<MeshFilter>().sharedMesh : HatMeshes.Get(role - Roles.Count);
            Material[] materials = source.GetComponent<MeshRenderer>().sharedMaterials;
            hats[role] = h = (mesh, mesh.subMeshCount < materials.Length ? new[] { materials[0] } : materials);
        }

        hat.sharedMesh = h.mesh;
        hatRenderer.sharedMaterials = h.materials;
    }

    public void Carry(int item)
    {
        tool = item == Greylings.HammerHash || SnowGround.IsShovel(item);
        carried.Show(item, tool);
    }

    /// <summary>The item it is missing, above its head; null takes it away.</summary>
    public void Want(Sprite? item)
    {
        if (item == null)
        {
            if (icon != null) icon.gameObject.SetActive(false);
            return;
        }

        if (icon == null)
        {
            var go = new GameObject("missing") { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.up * 1.35f;
            icon = go.AddComponent<SpriteRenderer>();
        }

        icon.sprite = item;
        float size = Mathf.Max(item.bounds.size.x, item.bounds.size.y);
        icon.transform.localScale = Vector3.one * (size > 0.001f ? IconSize / size : 1f);
        icon.gameObject.SetActive(true);
    }

    /// <summary>Asked for now and then: takes the torch out or puts it away, and lights it if not too many are lit.</summary>
    public void Torch(bool wanted)
    {
        if (wanted != torchOut)
        {
            torchOut = wanted;
            torch.gameObject.SetActive(wanted);
            if (!wanted) Unlight();
        }

        if (wanted && !lit && light != null && torchLights < MaxTorchLights)
        {
            torchLights++;
            light.enabled = lit = true;
        }
    }

    /// <summary>Gives its torch light back; also when it goes away.</summary>
    public void Unlight()
    {
        if (!lit) return;
        torchLights--;
        lit = false;
        if (light != null) light.enabled = false;
    }

    public void Play(Gesture g)
    {
        gesture = g;
        gestureAt = Time.time;
    }

    // ---------------------------------------------------------------- moving

    /// <summary>One frame, going this fast (m/s) and turning this fast (degrees/s).</summary>
    public void Animate(float dt, float speed, float turn)
    {
        float now = Time.time + own;
        float ease = 1f - Mathf.Exp(-14f * dt);

        // Steps get longer with speed, and as many are taken as it needs to cover the ground: the feet don't slide.
        float quick = Mathf.InverseLerp(1f, 5f, speed);
        float going = Mathf.Clamp01(speed / 0.7f);
        phase = (phase + speed / Mathf.Lerp(0.55f, 1.5f, quick) * dt) % 1f;
        float swing = Mathf.Sin(phase * 2f * Mathf.PI) * going;
        float stride = Mathf.Lerp(28f, 52f, quick);
        float breath = Mathf.Sin(now * 2.1f);

        sit = Mathf.MoveTowards(sit, Sitting && speed < 0.2f ? 1f : 0f, dt * 3f);
        hold = Mathf.MoveTowards(hold, carried.Shown && !tool ? 1f : 0f, dt * 5f);
        lean = Mathf.Lerp(lean, Mathf.Clamp(turn * 0.05f, -14f, 14f) * going, ease);

        float up = Mathf.Abs(swing) * Mathf.Lerp(0.015f, 0.06f, quick) - 0.2f * sit;
        float pitch = Mathf.Lerp(0f, 15f, speed / 5f) - 6f * sit;
        float roll = -lean;
        float wantYaw = -swing * 7f;

        // Arms: x forward (negative) and up, y inwards, z out to the side.
        float arm = swing * Mathf.Lerp(24f, 48f, quick);
        var l = new Vector3(arm - 22f * sit, 0f, -7f - breath * 1.5f);
        var r = new Vector3(-arm - 22f * sit, 0f, 7f + breath * 1.5f);
        var n = new Vector3(-pitch * 0.7f + breath * 1.2f + 6f * sit, Mathf.Sin(now * 0.7f) * 10f * (1f - going), 0f);
        if (hold > 0f)
        {
            float bounce = Mathf.Abs(swing) * 5f;
            r = Vector3.Lerp(r, new Vector3(-72f - bounce, -14f, 0f), hold);
            l = Vector3.Lerp(l, new Vector3(-72f - bounce, 14f, 0f), hold);
        }

        if (tool) r.x = r.x * 0.5f - 25f;
        if (torchOut) l = new Vector3(-80f + arm * 0.12f, -8f, -6f);

        Gestures(ref l, ref r, ref n, ref up, ref pitch, ref wantYaw);

        left = Vector3.Lerp(left, l, ease);
        right = Vector3.Lerp(right, r, ease);
        neck = Vector3.Lerp(neck, n, ease);
        bodyYaw = Mathf.Lerp(bodyYaw, wantYaw, ease);

        rig.localPosition = new Vector3(0f, up, 0f);
        body.localRotation = Quaternion.Euler(pitch, bodyYaw, roll);
        head.localRotation = Quaternion.Euler(neck);
        armL.localRotation = Quaternion.Euler(left);
        armR.localRotation = Quaternion.Euler(right);
        float seated = -84f * sit;
        legL.localRotation = Quaternion.Euler(-swing * stride + seated, -9f * sit, 0f);
        legR.localRotation = Quaternion.Euler(swing * stride + seated, 9f * sit, 0f);

        if (torchOut)
        {
            torch.rotation = root.rotation * Quaternion.Euler(8f, 0f, 0f); // upright, whatever the arm does
            if (lit) light!.intensity = 1.05f + Mathf.PerlinNoise(now * 6f, own) * 0.35f;
        }

        if (icon != null && icon.gameObject.activeSelf && Utils.GetMainCamera() is { } camera)
        {
            icon.transform.rotation = camera.transform.rotation;
        }
    }

    private void Gestures(ref Vector3 l, ref Vector3 r, ref Vector3 n, ref float up, ref float pitch, ref float yaw)
    {
        float t = Time.time - gestureAt;
        if (t >= Length(gesture))
        {
            return;
        }

        float whole = Mathf.Sin(Mathf.Clamp01(t / Length(gesture)) * Mathf.PI); // 0, 1 half way, 0
        float hit = HitAt(gesture);
        switch (gesture)
        {
            case Gesture.Swing:
            case Gesture.Throw:
            {
                // Up and back, then down hard.
                float wind = Mathf.Clamp01(t / (hit * 0.7f));
                float strike = Mathf.Clamp01((t - hit * 0.7f) / (hit * 0.3f));
                float over = gesture == Gesture.Throw ? -75f : -35f;
                r = t < hit * 0.7f ? Vector3.Lerp(r, new Vector3(-165f, 0f, 8f), wind) : new Vector3(Mathf.Lerp(-165f, over, strike), 0f, 4f);
                pitch += Mathf.Lerp(-10f * wind, 16f, strike) * whole;
                yaw += Mathf.Lerp(18f * wind, -14f, strike) * whole;
                break;
            }
            case Gesture.Reach:
                r = Vector3.Lerp(r, new Vector3(-88f, -8f, 0f), whole);
                if (!torchOut) l = Vector3.Lerp(l, new Vector3(-88f, 8f, 0f), whole);
                pitch += 24f * whole;
                n.x += 8f * whole;
                break;
            case Gesture.Hop:
                up += whole * 0.22f;
                r.z += 55f * whole;
                if (!torchOut) l.z -= 55f * whole;
                break;
            case Gesture.Shrug:
            {
                float held = Mathf.Clamp01(whole * 2.5f);
                r = Vector3.Lerp(r, new Vector3(-52f, 28f, 34f), held);
                if (!torchOut) l = Vector3.Lerp(l, new Vector3(-52f, -28f, -34f), held);
                up += 0.015f * held;
                n += new Vector3(-6f, Mathf.Sin(t * 9f) * 16f, 12f) * held; // shakes its head
                break;
            }
            case Gesture.Wave:
            {
                float held = Mathf.Clamp01(whole * 2.5f);
                r = Vector3.Lerp(r, new Vector3(0f, 0f, 148f + Mathf.Sin(t * 14f) * 22f), held);
                n += new Vector3(-10f, 0f, -8f) * held;
                break;
            }
            case Gesture.Cheer:
            {
                float held = Mathf.Clamp01(whole * 2.5f);
                r = Vector3.Lerp(r, new Vector3(0f, 0f, 160f + Mathf.Sin(t * 16f) * 12f), held);
                if (!torchOut) l = Vector3.Lerp(l, new Vector3(0f, 0f, -160f - Mathf.Sin(t * 16f) * 12f), held);
                up += Mathf.Abs(Mathf.Sin(t / Length(gesture) * 3f * Mathf.PI)) * 0.2f;
                n.x -= 14f * held;
                break;
            }
        }
    }
}
