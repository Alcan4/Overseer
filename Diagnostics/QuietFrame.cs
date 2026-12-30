using UnityEngine;

namespace Overseer.Diagnostics;

/// <summary>
/// Lets timed checks wait for a calm frame: one that isn't slower than usual and where no other Overseer check has
/// started yet. A check that has waited too long runs anyway, so nothing is put off forever.
/// </summary>
internal static class QuietFrame
{
    private const float MaxWait = 5f;
    private static float average = 1f / 60f;
    private static int lastFrame = -1;
    private static int usedFrame = -1;
    private static bool heavy;

    private static void Measure()
    {
        int frame = Time.frameCount;
        if (frame == lastFrame) return;
        lastFrame = frame;
        float dt = Time.unscaledDeltaTime;
        // A frame well over the recent average (a hitch, a save, chunks loading) counts as heavy, and so does the next.
        heavy = dt > average * 1.3f + 0.002f;
        average += (Mathf.Min(dt, 0.25f) - average) * 0.05f;
    }

    /// <summary>
    /// True when a check that is due should run in this frame. Each check keeps its own <paramref name="waiting"/>
    /// field (start it at -1): the time it began waiting, so it runs anyway after five seconds.
    /// </summary>
    public static bool Ready(ref float waiting)
    {
        if (!Overseer.quietFrames.Value) return true;
        Measure();
        if (waiting < 0f) waiting = Time.time;
        bool overdue = Time.time >= waiting + MaxWait;
        if (!overdue && (heavy || usedFrame == Time.frameCount)) return false;
        usedFrame = Time.frameCount;
        waiting = -1f;
        return true;
    }
}
