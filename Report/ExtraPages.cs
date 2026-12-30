using System;
using System.Collections.Generic;
using System.Text;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// Pages other mods add to the report. Each is asked for its rows when the list of pages is put together, once a second while it is read, and
/// after a click on it. They count as tabs from <see cref="First"/> on.
/// </summary>
internal static class ExtraPages
{
    public const int First = 100;
    private const float Fresh = 1f; // seconds

    private sealed class Page
    {
        public string Id = "";
        public Func<string> Title = null!;
        public Func<Vector3, List<string[]>> Rows = null!;
        public Action<Vector3, string> Clicked = null!;
        public List<string[]> Known = new();
        public OverseerTotem? Of;
        public float At;
        public readonly List<string> Commands = new(); // of the buttons that are shown
        public bool Told; // a fault of it is already in the log
    }

    private static readonly List<Page> pages = new(); // never gets shorter, so a tab always means the same page

    public static bool Is(Tab tab) => (int)tab >= First;

    public static bool Any => pages.Count > 0;

    /// <summary>A page with this id again replaces the one before.</summary>
    public static void Add(string id, Func<string> title, Func<Vector3, List<string[]>> rows, Action<Vector3, string> clicked)
    {
        Page? page = pages.Find(p => p.Id == id);
        if (page == null) pages.Add(page = new Page { Id = id });
        page.Title = title;
        page.Rows = rows;
        page.Clicked = clicked;
        page.Of = null;
        page.Told = false;
    }

    /// <summary>The pages that have something to show for this base.</summary>
    public static void List(OverseerTotem totem, List<Tab> into)
    {
        for (int i = 0; i < pages.Count; i++) if (Rows(pages[i], totem).Count > 0) into.Add((Tab)(First + i));
    }

    public static string Title(Tab tab)
    {
        Page page = pages[(int)tab - First];
        return Try(page, page.Title) is { Length: > 0 } title ? title : page.Id;
    }

    /// <summary>It is time to ask for the rows of this page again.</summary>
    public static bool Stale(Tab tab) => Is(tab) && Time.time >= pages[(int)tab - First].At + Fresh;

    public static string Body(Tab tab, OverseerTotem totem)
    {
        Page page = pages[(int)tab - First];
        page.Commands.Clear();
        var sb = new StringBuilder();
        foreach (string[] row in Rows(page, totem))
        {
            if (row == null || row.Length == 0) continue;
            sb.Append(row[0]);
            for (int i = 1; i + 1 < row.Length; i += 2)
            {
                sb.Append("  ").Append(Snapshot.Link($"page{(int)tab},{page.Commands.Count}", row[i]));
                page.Commands.Add(row[i + 1]);
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>"100,2": the third button of the first page.</summary>
    public static void Click(string which, OverseerTotem totem)
    {
        string[] v = which.Split(',');
        if (v.Length != 2 || !int.TryParse(v[0], out int tab) || !int.TryParse(v[1], out int button) || tab < First || tab >= First + pages.Count) return;
        Page page = pages[tab - First];
        if (button < 0 || button >= page.Commands.Count) return;
        string command = page.Commands[button];
        page.Of = null; // its rows may be others now
        Try(page, () =>
        {
            page.Clicked(totem.transform.position, command);
            return true;
        });
    }

    private static List<string[]> Rows(Page page, OverseerTotem totem)
    {
        if (ReferenceEquals(page.Of, totem) && Time.time < page.At + Fresh) return page.Known;
        page.Of = totem;
        page.At = Time.time;
        return page.Known = Try(page, () => page.Rows(totem.transform.position)) ?? new List<string[]>();
    }

    /// <summary>A fault in another mod must not break the report.</summary>
    private static T? Try<T>(Page page, Func<T> what)
    {
        try
        {
            return what();
        }
        catch (Exception e)
        {
            if (!page.Told) Overseer.logger.LogWarning($"The report's page \"{page.Id}\", which another mod added, has a fault: {e}");
            page.Told = true;
            return default;
        }
    }
}
