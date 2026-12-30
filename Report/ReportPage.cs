using System.Collections.Generic;
using Overseer.Base;
using TMPro;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// The base report. It borrows the Compendium window, so it looks and scrolls like the game's own pages:
/// each report section is a topic on the left. While it is closed nothing here runs.
/// </summary>
internal static partial class ReportPage
{
    private static float refreshWait = -1f;
    private static bool showing;
    private static OverseerTotem? target;
    private static Snapshot? building;
    private static Snapshot? shown;
    private static float nextRefresh;
    private static readonly Dictionary<Tab, TextsDialog.TextInfo> topics = new();
    private static readonly List<Tab> tabs = new(), pages = new(); // pages: those of the report that is open
    private static OverseerTotem? pagesOf;
    private static readonly HashSet<string> openGroups = new();
    private static bool pendingSetup;
    private static readonly List<Block> noBaseShopping = new();
    private static readonly Dictionary<string, Group> noBaseGroups = new();
    private static readonly List<Block> noBaseBases = new();
    private static TextsDialog.TextInfo? noBaseShop, noBaseList;

    public static bool IsOpen => showing;

    /// <summary>The open report has this page.</summary>
    internal static bool Lists(Tab tab) => showing && pages.Contains(tab);

    /// <summary>True while the report shows its Problems page.</summary>
    public static bool ProblemsVisible
    {
        get
        {
            if (!showing || InventoryGui.instance == null)
            {
                return false;
            }

            int selected = InventoryGui.instance.m_textsDialog.GetSelectedText();
            return selected >= 0 && selected < tabs.Count && tabs[selected] == Tab.Problems;
        }
    }

    // The page that was read last, so the report opens there again when it was closed a moment ago.
    private const float RememberSeconds = 300f;
    private static Tab lastTab = Tab.Summary;
    private static OverseerTotem? lastTarget;
    private static float closedAt = -1000f;

    public static void Invalidate()
    {
        nextRefresh = 0f;
    }

    /// <summary>Opens the report for this Overseer, from interacting with it.</summary>
    public static void Open(OverseerTotem totem)
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || Player.m_localPlayer == null || !Overseer.modEnabled.Value)
        {
            return;
        }

        if (!Access.Check(totem.transform.position)) return; // somebody else's: the ward flashes, as for a door
        target = totem;
        Show(gui);
    }

    /// <summary>Closes the report with the inventory it is in.</summary>
    internal static void Leave()
    {
        if (!showing) return;
        if (InventoryGui.instance != null && InventoryGui.IsVisible()) InventoryGui.instance.Hide();
        Close();
    }

    /// <summary>The base the player stands in and has access to.</summary>
    internal static OverseerTotem? BaseHere()
    {
        if (Registry.Totems.Count == 0 || Player.m_localPlayer == null) return null;
        Vector3 at = Player.m_localPlayer.transform.position;
        OverseerTotem? totem = OverseerTotem.Find(at, true);
        return totem != null && totem.Contains(at) ? totem : null;
    }

    /// <summary>Opens the report of the base the player is in. Anywhere else: all their bases, and the shopping list.</summary>
    internal static void OpenHere()
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || Player.m_localPlayer == null)
        {
            return;
        }

        target = BaseHere();
        Show(gui);
    }

    /// <summary>The hotkey: opens the report, of the Overseer the player looks at if any, or closes it when it is showing.</summary>
    public static void Toggle()
    {
        if (showing && InventoryGui.IsVisible())
        {
            InventoryGui.instance.Hide();
            Close();
            return;
        }

        if (!InventoryGui.IsVisible() && Player.m_localPlayer != null && Player.m_localPlayer.GetHoverObject() is { } hover && hover != null &&
            hover.GetComponentInParent<OverseerTotem>() is { } looked && looked != null && looked.Valid)
        {
            Open(looked);
            return;
        }

        OpenHere();
    }

    /// <summary>Sets the page up, on the one that was read last if that was in this base a moment ago.</summary>
    private static void SetUp(TextsDialog dialog)
    {
        bool back = target != null && target == lastTarget && Time.time < closedAt + RememberSeconds;
        if (!back) lastTab = Tab.Summary;
        // As the game does it, but straight to the page wanted.
        dialog.gameObject.SetActive(true);
        Title(dialog, Text.T("report_title"));
        dialog.m_textAreaTopic.text = dialog.m_textArea.text = "";
        opening = target != null ? Opening.Tabs : Opening.List;
        openedAt = Time.frameCount;
    }

    /// <summary>The line at the top of the window. The game sets it only once, so the Compendium gets its own back on closing.</summary>
    private static void Title(TextsDialog dialog, string text)
    {
        Transform? line = dialog.transform.Find("Texts_frame/topic");
        if (line != null && line.TryGetComponent(out TMP_Text label)) label.text = text;
    }

    /// <summary>What is still to do for the window, one thing a frame: opening it is enough for the first.</summary>
    private enum Opening { None, Tabs, List, Page }

    private static Opening opening;
    private static int openedAt;

    private static void Show(InventoryGui gui)
    {
        // The game's own work for its inventory is enough for this frame. The page is set up in the next one, or in the first
        // with the panel there: before that the Compendium can't start its scroll animation.
        if (!InventoryGui.IsVisible()) gui.Show(null, 2);
        showing = true;
        tabs.Clear();
        building = null;
        wanted = null;
        untold = unwritten = false;
        // Never built in one go (that took over 30 ms): the last report for this base shows at once, if there is
        // one, while a fresh one is put together over the next frames.
        shown = target != null && lastShown != null && lastShown.Totem == target ? lastShown : null;
        fresh = target != null;
        // A full one (with Hearth Sense's checks) follows right after the quick one.
        nextRefresh = Time.time + 0.5f;
        pendingSetup = true;
        opening = Opening.None;
        openedAt = Time.frameCount;
    }

    private static bool fresh; // the quick report of a page just opened is still to be begun
    private static bool unwritten; // the open page still shows the report before
    private static bool untold; // other mods haven't heard of the newest report yet
    private static List<Tab>? wanted; // the pages, worked out a frame before they are listed

    /// <summary>Per frame. Returns false at once when the report is closed.</summary>
    public static bool Tick()
    {
        if (!showing) return false;
        InventoryGui? gui = InventoryGui.instance;
        if (pendingSetup && gui != null && Player.m_localPlayer != null) return WaitForPanel(gui);
        if (gui == null || !gui.m_textsDialog.gameObject.activeInHierarchy || Player.m_localPlayer == null)
        {
            Close();
            return false;
        }

        if (opening != Opening.None) Unfold(gui.m_textsDialog);
        else if (!MoreRows(gui.m_textsDialog))
        {
            if (target == null || !target.Valid) UpdateAway(Player.m_localPlayer);
            else
            {
                UpdateReport(gui.m_textsDialog, Player.m_localPlayer, target);
                if (ExtraPages.Stale(lastTab) && target != null && target.Valid) Rerender();
            }
        }

        return true;
    }

    /// <summary>The inventory was opened for the report: the page is set up once its panel is there. False when it was closed again.</summary>
    private static bool WaitForPanel(InventoryGui gui)
    {
        if (Time.frameCount == openedAt) return true;
        if (gui.m_textsDialog.transform.parent.gameObject.activeInHierarchy)
        {
            pendingSetup = false;
            gui.SetActiveGroup(2);
            SetUp(gui.m_textsDialog);
            return true;
        }

        if (InventoryGui.IsVisible()) return true; // still opening
        Close();
        return false;
    }

    /// <summary>The next step of showing the window: the list of pages, then the page itself.</summary>
    private static void Unfold(TextsDialog dialog)
    {
        if (Time.frameCount == openedAt) return;
        if (opening == Opening.Tabs)
        {
            opening = Opening.List;
            wanted = WantedTabs();
            return;
        }

        if (opening == Opening.List)
        {
            opening = Opening.Page;
            dialog.FillTextList();
            return;
        }

        opening = Opening.None;
        if (dialog.m_texts.Count > 0) dialog.ShowText(Mathf.Clamp(tabs.IndexOf(lastTab), 0, dialog.m_texts.Count - 1));
    }

    /// <summary>Away from home only who is where changes, so that is all that is looked at again, and only while it is read.</summary>
    private static void UpdateAway(Player player)
    {
        if (noBaseList?.m_selected == null || !noBaseList.m_selected.activeSelf || Time.time < nextRefresh) return;
        nextRefresh = Time.time + Overseer.refreshSeconds.Value;
        noBaseBases.Clear();
        foreach (string id in new List<string>(noBaseGroups.Keys)) if (id.StartsWith("stock_")) noBaseGroups.Remove(id);
        AllBases.Build(noBaseBases, noBaseGroups, player);
        Rerender();
    }

    /// <summary>A step of the report that is being put together, or the start of the next one.</summary>
    private static void UpdateReport(TextsDialog dialog, Player player, OverseerTotem totem)
    {
        if (fresh)
        {
            fresh = false;
            building = new Snapshot(totem, quick: true);
        }
        else if (building != null)
        {
            // Its last piece, putting it on the page and telling other mods: a frame each.
            if (!building.Done)
            {
                building.Step(player);
                return;
            }

            shown = building;
            building = null;
            untold = true;
            if (Topics(dialog)) unwritten = true;
            else opening = Opening.Page; // the page follows, as when the window opens
        }
        else if (unwritten)
        {
            unwritten = false;
            Page(dialog);
        }
        else if (untold)
        {
            untold = false;
            if (shown != null) OverseerApi.OnReportRefreshed(shown.Totem, shown.Counts);
        }
        else if (Time.time >= nextRefresh && Diagnostics.QuietFrame.Ready(ref refreshWait))
        {
            nextRefresh = Time.time + Overseer.refreshSeconds.Value;
            building = new Snapshot(totem);
        }
    }

    // The last report shown, kept after closing so the next opening has something to show straight away.
    private static Snapshot? lastShown;

    internal static void Close()
    {
        if (shown != null) lastShown = shown;
        if (showing)
        {
            lastTarget = target;
            closedAt = Time.time;
            if (InventoryGui.instance != null) Title(InventoryGui.instance.m_textsDialog, Localization.instance.Localize("$inventory_texts"));
        }

        showing = false;
        pagesOf = null;
        noBaseShop = noBaseList = null;
        pendingSetup = false;
        opening = Opening.None;
        building = null;
        wanted = null;
        fresh = untold = unwritten = false;
        shown = null;
        topics.Clear();
        tabs.Clear();
    }
}
