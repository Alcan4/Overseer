using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Overseer.Report;

/// <summary>One piece of a report tab: plain text, or a group of things you can open and highlight.</summary>
internal abstract class Block
{
}

internal sealed class TextBlock : Block
{
    public TextBlock(string text) => Text = text;

    public string Text { get; }
}

/// <summary>Something the report points at, such as one beehive.</summary>
internal readonly struct Ref
{
    public Ref(GameObject? target, string text)
    {
        Target = target;
        Text = text;
    }

    public GameObject? Target { get; }
    public string Text { get; }
}

/// <summary>
/// A collapsible group, such as "Full beehives (10)". Clicking the title highlights all of them,
/// clicking [+] opens the list so one can be picked.
/// </summary>
internal sealed class Group : Block
{
    public Group(string id, string title, string color = "")
    {
        Id = id;
        Title = title;
        Color = color;
    }

    public string Id { get; }
    public string Title { get; set; }
    public string Color { get; set; }

    /// <summary>Shown under the title whether or not the group is open, such as how to fix a problem.</summary>
    public string? Note { get; set; }

    /// <summary>Text after the count, such as how much is in storage.</summary>
    public string? Suffix { get; set; }

    /// <summary>False when the title is a full line already, such as a shopping list row.</summary>
    public bool ShowCount { get; set; } = true;

    /// <summary>What is in the group. With <see cref="Fill"/> set, worked out when first needed.</summary>
    public List<Ref> Items
    {
        get
        {
            if (Fill != null && !filled)
            {
                filled = true;
                Fill(this);
            }

            return items;
        }
    }

    private readonly List<Ref> items = new();
    private bool filled;

    /// <summary>Writes the entries only once the player opens or clicks the group: most are never looked at.</summary>
    public System.Action<Group>? Fill { get; set; }

    /// <summary>Write the entries again the next time they are shown.</summary>
    public void Refill()
    {
        items.Clear();
        filled = false;
    }

    public void Add(Component c, string text) => Items.Add(new Ref(c != null ? c.gameObject : null, text));
}

internal static class Blocks
{
    /// <summary>Adds the group to the tab, or puts it with the group of the same id.</summary>
    public static Group Get(List<Block> blocks, Dictionary<string, Group> index, string id, string title, string color = "")
    {
        if (!index.TryGetValue(id, out Group? g))
        {
            g = new Group(id, title, color);
            index[id] = g;
            blocks.Add(g);
        }

        return g;
    }

    /// <summary>Writes a tab. With links, groups are clickable and closed unless the player opened them.</summary>
    public static string Render(List<Block> blocks, HashSet<string>? open, bool links)
    {
        var sb = new StringBuilder();
        foreach (Block block in blocks)
        {
            switch (block)
            {
                case TextBlock t:
                    sb.Append(t.Text);
                    break;
                case Group g:
                    RenderGroup(sb, g, open, links);
                    break;
            }
        }

        return sb.ToString();
    }

    private static void RenderGroup(StringBuilder sb, Group g, HashSet<string>? open, bool links)
    {
        bool isOpen = links ? open != null && open.Contains(g.Id) : g.Fill == null;
        bool clickable = links && (g.Fill != null || g.Items.Count > 0);
        int count = isOpen || g.Fill == null ? g.Items.Count : 0; // filling a group may change its suffix, so that comes first
        string title = g.ShowCount ? $"{g.Title} ({count})" : g.Title;
        if (g.Color.Length > 0)
        {
            title = global::Overseer.Text.Color(title, g.Color);
        }

        if (clickable)
        {
            sb.Append("<link=\"t:").Append(g.Id).Append("\"><color=#ffd27a>").Append(isOpen ? "[-]" : "[+]").Append("</color></link> ");
            sb.Append("<link=\"g:").Append(g.Id).Append("\">").Append(title).Append("</link>");
        }
        else
        {
            sb.Append(links ? "      " : "").Append(title);
        }

        if (!string.IsNullOrEmpty(g.Suffix))
        {
            sb.Append("  ").Append(g.Suffix);
        }

        sb.Append('\n');
        if (!string.IsNullOrEmpty(g.Note))
        {
            sb.Append("      ").Append(g.Note).Append('\n');
        }

        if (!isOpen)
        {
            return;
        }

        for (int i = 0; i < g.Items.Count; i++)
        {
            sb.Append("      ");
            if (links && g.Items[i].Target != null)
            {
                sb.Append("<link=\"i:").Append(i).Append(':').Append(g.Id).Append("\">").Append(g.Items[i].Text).Append("</link>");
            }
            else
            {
                sb.Append(g.Items[i].Text);
            }

            sb.Append('\n');
        }
    }
}
