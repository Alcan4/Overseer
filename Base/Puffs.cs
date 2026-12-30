using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>The little cloud a minion comes and goes in.</summary>
internal static class Puffs
{
    private static GameObject? kind;

    /// <summary>One of the game's own will do, whichever it has.</summary>
    public static void Find(ZNetScene scene)
    {
        foreach (string name in new[] { "vfx_spawn_small", "vfx_Potion_stamina_medium", "vfx_odin_despawn" })
        {
            kind = scene.GetPrefab(name);
            if (kind != null) return;
        }
    }

    // A few copies of the puff, made once and replayed: making a new effect each time costs over a millisecond.
    private static readonly GameObject?[] puffs = new GameObject?[6];
    private static readonly List<ParticleSystem>[] parts = new List<ParticleSystem>[6];
    private static int next;

    public static void Show(Vector3 at)
    {
        if (kind == null)
        {
            return;
        }

        int i = next;
        next = (next + 1) % puffs.Length;
        GameObject puff = Get(i);
        puff.transform.position = at + Vector3.up * 0.4f;
        foreach (ParticleSystem ps in parts[i])
        {
            ps.Clear(false);
            ps.Play(false);
        }
    }

    private static float wait = -1f;

    /// <summary>Makes the puffs ahead of time, one in each quiet frame, so the first minions of a visit don't cost a hitch.</summary>
    public static void Warm()
    {
        if (kind == null || Registry.Totems.Count == 0) return;
        for (int i = 0; i < puffs.Length; i++)
        {
            if (puffs[i] != null) continue;
            if (Diagnostics.QuietFrame.Ready(ref wait)) Get(i);
            return;
        }
    }

    private static GameObject Get(int i)
    {
        if (puffs[i] is { } made && made != null) return made;
        // Made under an inactive stand-in so nothing on it wakes up (no network object, no self-destruct), then
        // stripped to its particles.
        var temp = new GameObject("overseer_puff_temp");
        temp.SetActive(false);
        GameObject puff = Object.Instantiate(kind!, temp.transform, false);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (Component c in puff.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is ParticleSystem || c is Renderer || (pass == 0 && c is not MonoBehaviour)) continue;
                Object.DestroyImmediate(c);
            }
        }

        puff.name = "overseer_puff";
        puff.transform.SetParent(null, false);
        Object.Destroy(temp);
        puffs[i] = puff;
        parts[i] = new List<ParticleSystem>(puff.GetComponentsInChildren<ParticleSystem>(true));
        foreach (ParticleSystem ps in parts[i])
        {
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
        }

        return puff;
    }
}
