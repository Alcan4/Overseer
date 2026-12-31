using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The game's sparks and sounds for what minions put into machines, one in a frame: making one takes about a millisecond,
/// and several minions often get where they are going at the same moment. In such a frame nothing else is done that can
/// wait (see <see cref="Now"/>), and nothing is made where no player is near enough to see or hear it.
/// </summary>
internal static class Effects
{
    private const int Most = 16; // more at once than anybody can tell apart
    private const float Noticed = 50f; // metres from the nearest player
    private static int frame = -10;

    /// <summary>This frame made one: whatever can wait for the next one does.</summary>
    public static bool Now => frame == Time.frameCount;

    private static readonly Queue<System.Action> queue = new();
    private static readonly Queue<(ZNetScene world, System.Action what)> work = new();

    /// <summary>What is done now was really done while nobody was there, so there is nothing to see.</summary>
    internal static bool Off;

    private static readonly EffectList none = new();

    /// <param name="on">It stays on the machine, rather than where that is.</param>
    public static void Show(EffectList effect, Transform at, bool on = false)
    {
        if (Off || at == null || !Seen(effect, at.position)) return;
        foreach (EffectList part in Parts(effect))
        {
            queue.Enqueue(() =>
            {
                if (at != null) part.Create(at.position, at.rotation, on ? at : null);
            });
        }
    }

    /// <summary>
    /// Has the game do something without the sparks and sounds it makes along with it, and shows those here in the next frames:
    /// they take most of the time, and what the game does stays as it is, also for other mods that listen in.
    /// </summary>
    /// <param name="effect">The game's field that holds them. It is empty while <paramref name="act"/> runs.</param>
    /// <param name="act">Says whether it was done: without that there is nothing to show.</param>
    /// <param name="player">The one whose controller may shake, as the game has it for picking.</param>
    public static void Apart(ref EffectList effect, Vector3 at, Quaternion facing, System.Func<bool> act, ZDOID player = default)
    {
        EffectList full = effect;
        effect = none;
        bool done;
        try
        {
            done = act();
        }
        finally
        {
            effect = full;
        }

        if (!done || !Seen(full, at)) return;
        foreach (EffectList part in Parts(full)) queue.Enqueue(() => part.Create(at, facing, null, 1f, -1, player));
    }

    private static bool Seen(EffectList effect, Vector3 at) => effect != null && effect.HasEffects() && Player.IsPlayerInRange(at, Noticed);

    /// <summary>The sparks, the smoke and the sound each on their own, as each takes a good part of a millisecond.</summary>
    private static List<EffectList> Parts(EffectList effect)
    {
        var parts = new List<EffectList>(effect.m_effectPrefabs.Length);
        // All of it or nothing: no sound without its sparks.
        if (queue.Count >= Most) return parts;
        foreach (EffectList.EffectData one in effect.m_effectPrefabs)
        {
            if (one != null && one.m_enabled && one.m_prefab != null) parts.Add(new EffectList { m_effectPrefabs = new[] { one } });
        }

        return parts;
    }

    /// <summary>Something for the eye only, in a frame of its own.</summary>
    public static void Soon(System.Action what)
    {
        if (queue.Count < Most) queue.Enqueue(what);
    }

    /// <summary>Not for the eye only: this is always done, in one of the next frames.</summary>
    public static void Then(System.Action what) => work.Enqueue((ZNetScene.instance, what));

    /// <summary>Per frame, before everything else: at most every other one, so the rest gets its turn.</summary>
    public static void Tick()
    {
        if ((queue.Count == 0 && work.Count == 0) || Time.frameCount - frame < 2) return;
        if (!Alive)
        {
            queue.Clear();
            work.Clear();
            return;
        }

        frame = Time.frameCount;
        if (work.Count > 0)
        {
            (ZNetScene world, System.Action what) = work.Dequeue();
            if (world != null && world == ZNetScene.instance) what();
            return;
        }

        queue.Dequeue()();
    }

    /// <summary>While a world closes there are still frames to come, in which nothing can be made any more.</summary>
    private static bool Alive => Game.instance != null && ZNetScene.instance != null && ZNetScene.instance.enabled;

    /// <summary>The world is about to be saved and closed: a harvest that was still to fall and be sown again does so now. The sparks don't matter any more.</summary>
    internal static void Finish()
    {
        queue.Clear();
        while (work.Count > 0)
        {
            (ZNetScene world, System.Action what) = work.Dequeue();
            if (!Alive || world != ZNetScene.instance) continue;
            try
            {
                what();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e); // the world has to be saved all the same
            }
        }
    }
}

[HarmonyPatch(typeof(Game), nameof(Game.Shutdown))]
internal static class EffectsOnLeaving
{
    private static void Prefix() => Effects.Finish();
}
