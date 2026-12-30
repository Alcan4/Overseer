using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Report;

/// <summary>Which of the mod's own messages come up on the screen. Answers to something the player just did always do.</summary>
internal enum Messages { Important, All, None }

/// <summary>
/// Overseer's own notes in the corner of the screen, one at a time. The game puts a new message over the last one after a
/// second, so several at once (coming home, say) could never be read. The same note isn't said twice in a row.
/// </summary>
internal static class Notes
{
    private const float Gap = 5f; // seconds each one stays before the next
    private const float Repeat = 15f;
    private const int Most = 6;

    private static readonly List<string> waiting = new();
    private static Player? reader;
    private static string last = "";
    private static float next, lastAt = -100f;

    /// <summary>This kind of message is shown. Look before working one out.</summary>
    public static bool Shows(bool important) => Overseer.messages.Value == Messages.All || (important && Overseer.messages.Value == Messages.Important);

    /// <summary>Something nice to know, only shown when the player wants everything.</summary>
    public static void Say(string text)
    {
        if (Shows(false)) Add(text, false);
    }

    /// <summary>Something that needs the player. <paramref name="first"/>: before the others that wait, such as an intruder.</summary>
    public static void Warn(string text, bool first = false)
    {
        if (Shows(true)) Add(text, first);
    }

    private static void Add(string text, bool first)
    {
        if (waiting.Contains(text) || (text == last && Time.time < lastAt + Repeat)) return;
        if (waiting.Count >= Most)
        {
            if (!first) return;
            waiting.RemoveAt(waiting.Count - 1);
        }

        waiting.Insert(first ? 0 : waiting.Count, text);
    }

    /// <summary>Per frame: one comparison unless something waits.</summary>
    public static void Tick(Player player)
    {
        if (waiting.Count == 0) return;
        if (!ReferenceEquals(player, reader))
        {
            // Another character or world: what was meant for the last one is old news. What came in this frame goes too, and comes round again.
            bool known = reader is not null;
            reader = player;
            if (known)
            {
                waiting.Clear();
                return;
            }
        }

        if (Time.time < next) return;
        last = waiting[0];
        waiting.RemoveAt(0);
        lastAt = Time.time;
        next = Time.time + Gap;
        player.Message(MessageHud.MessageType.TopLeft, Lines.Wrap(last));
    }
}
