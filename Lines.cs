using System.Collections.Generic;
using System.Text;

namespace Overseer;

/// <summary>
/// The game writes messages and hover texts on one line however long they are, so ours are broken into lines that fit
/// any screen. Tags such as colours don't count for the length and are never cut.
/// </summary>
internal static class Lines
{
    public const int Most = 60; // letters on a line: about half of a 16:9 screen in the middle message's font

    /// <summary>Breaks lines that are too long at a space, into lines of about the same length.</summary>
    public static string Wrap(string text, int most = Most)
    {
        if (text.Length <= most) return text;
        var sb = new StringBuilder(text.Length + 8);
        bool first = true;
        foreach (string line in text.Split('\n'))
        {
            // Two keys on one line: each gets its own first.
            foreach (string part in (Length(line) > most ? line.Replace("  [", "\n[") : line).Split('\n'))
            {
                if (!first) sb.Append('\n');
                first = false;
                Break(sb, part, most);
            }
        }

        return sb.ToString();
    }

    private static void Break(StringBuilder sb, string line, int most)
    {
        int length = Length(line);
        if (length <= most)
        {
            sb.Append(line);
            return;
        }

        int rows = (length + most - 1) / most;
        int row = System.Math.Min(most, length / rows + 6); // no single word left over on the last line
        int used = 0;
        foreach (string word in line.Split(' '))
        {
            int n = Length(word);
            if (used > 0 && used + 1 + n > row)
            {
                sb.Append('\n');
                used = 0;
            }
            else if (used > 0)
            {
                sb.Append(' ');
                used++;
            }

            sb.Append(word);
            used += n;
        }
    }

    /// <summary>Letters that show: without what is between &lt; and &gt;.</summary>
    private static int Length(string text)
    {
        int n = 0;
        bool tag = false;
        foreach (char c in text)
        {
            if (c == '<') tag = true;
            else if (c == '>' && tag) tag = false;
            else if (!tag) n++;
        }

        return n;
    }

    /// <summary>The first few of a list, and how many more there are.</summary>
    public static string Few(List<string> names, int most)
    {
        int more = names.Count - most;
        return more <= 0 ? string.Join(", ", names) : string.Join(", ", names.GetRange(0, most)) + " +" + more;
    }
}
