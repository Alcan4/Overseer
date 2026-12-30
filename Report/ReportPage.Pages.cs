using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Overseer.Base;
using Overseer.Links;
using Overseer.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overseer.Report;

/// <summary>The pages of the report: which there are, what the list calls them and what is on them.</summary>
internal static partial class ReportPage
{
    // ---- The list of pages. Making its sixteen rows in one go took ten milliseconds.

    private const int RowsPerFrame = 2;
    private static GameObject? stub; // stands in for the rows that are still to come
    private static int rowsMade = int.MaxValue;

    /// <summary>The game's own list of topics, with the page that is read first and the others over the next frames.</summary>
    internal static void Rows(TextsDialog dialog)
    {
        foreach (TextsDialog.TextInfo old in dialog.m_texts) UnityEngine.Object.Destroy(old.m_listElement);
        dialog.m_texts.Clear();
        dialog.UpdateTextsList();
        List<TextsDialog.TextInfo> texts = dialog.m_texts;
        if (stub != null) UnityEngine.Object.Destroy(stub);
        stub = new GameObject("overseer_row", typeof(RectTransform));
        stub.transform.SetParent(dialog.m_listRoot, false);
        stub.SetActive(false);
        foreach (TextsDialog.TextInfo info in texts) info.m_listElement = info.m_selected = stub;
        dialog.m_listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(dialog.m_baseListSize, texts.Count * dialog.m_spacing));
        rowsMade = 0;
        if (texts.Count == 0) return;
        // The row of the page that is read is made when it is shown, and the game scrolls to it then.
    }

    private static bool Missing(TextsDialog.TextInfo info) => stub is not null && ReferenceEquals(info.m_listElement, stub);

    private static void Row(TextsDialog dialog, TextsDialog.TextInfo info)
    {
        int i = dialog.m_texts.IndexOf(info);
        if (i < 0) return;
        GameObject row = UnityEngine.Object.Instantiate(dialog.m_elementPrefab, Vector3.zero, Quaternion.identity, dialog.m_listRoot);
        row.SetActive(true);
        ((RectTransform)row.transform).anchoredPosition = new Vector2(0f, -i * dialog.m_spacing);
        Utils.FindChild(row.transform, "name").GetComponent<TMP_Text>().text = Localization.instance.Localize(info.m_topic);
        info.m_listElement = row;
        info.m_selected = Utils.FindChild(row.transform, "selected").gameObject;
        info.m_selected.SetActive(false);
        row.GetComponent<Button>().onClick.AddListener(() => dialog.OnSelectText(info));
    }

    /// <summary>A few more rows. False when they are all there.</summary>
    private static bool MoreRows(TextsDialog dialog)
    {
        for (int n = 0; rowsMade < dialog.m_texts.Count; rowsMade++)
        {
            if (!Missing(dialog.m_texts[rowsMade])) continue;
            if (n++ == RowsPerFrame) return true;
            Row(dialog, dialog.m_texts[rowsMade]);
        }

        return false;
    }

    /// <summary>
    /// The game is about to show this page: only now is its text written. Writing out all of them, for every refresh and every
    /// click, was the costliest part of an open report.
    /// </summary>
    internal static void Write(TextsDialog.TextInfo info)
    {
        if (!showing) return;
        if (Missing(info) && InventoryGui.instance != null) Row(InventoryGui.instance.m_textsDialog, info);
        foreach (KeyValuePair<Tab, TextsDialog.TextInfo> kv in topics)
        {
            if (kv.Value != info) continue;
            lastTab = kv.Key;
            info.m_text = Body(kv.Key);
            return;
        }
    }

    /// <summary>The pages of this base, then those the next extension adds. What comes later isn't listed yet.</summary>
    private static List<Tab> WantedTabs()
    {
        var list = new List<Tab>();
        var soon = new List<Tab>();
        int tier = target != null ? target.Tier : Tiers.Max;
        foreach (Tab tab in Snapshot.AllTabs)
        {
            if (tab == Tab.Bases && ExtraPages.Any && target != null && target.Valid) ExtraPages.List(target, list);
            bool there = tab switch
            {
                Tab.Problems => Integrations.HearthSense,
                Tab.Loadout => Overseer.featRestock.Value,
                Tab.Log => Overseer.featLog.Value,
                Tab.Minions => Overseer.helpers.Value && Overseer.JobsRun,
                Tab.Priorities => Works.On && Overseer.JobsRun,
                Tab.Shopping => Overseer.featShopping.Value,
                Tab.Bases => Overseer.featBases.Value,
                _ => true
            };
            if (!there) continue;
            int need = Unlock(tab);
            if (Tiers.Has(tier, need)) list.Add(tab);
            else if (need == tier + 1) soon.Add(tab);
        }

        list.AddRange(soon);
        if (!showing || pagesOf != target) return list;
        // While it is read, pages stay where they are, and new ones come last.
        var kept = new List<Tab>(pages);
        foreach (Tab tab in list) if (!kept.Contains(tab)) kept.Add(tab);
        return kept;
    }

    /// <summary>Fills the Compendium's topic list with the report. Called by the game when the page opens.</summary>
    internal static void Fill(TextsDialog dialog)
    {
        topics.Clear();
        tabs.Clear();
        dialog.m_texts.Clear();
        noBaseShop = noBaseList = null;
        if (target == null || !target.Valid)
        {
            FillAway(dialog);
            return;
        }

        tabs.AddRange(wanted ?? WantedTabs());
        wanted = null;
        pagesOf = target;
        pages.Clear();
        pages.AddRange(tabs);
        foreach (Tab tab in tabs)
        {
            var info = new TextsDialog.TextInfo(Topic(tab), ""); // written when it is shown
            topics[tab] = info;
            dialog.m_texts.Add(info);
        }
    }

    /// <summary>Not at a base of theirs: all their bases, and the shopping list.</summary>
    private static void FillAway(TextsDialog dialog)
    {
        noBaseGroups.Clear();
        Player? player = Player.m_localPlayer;
        if (player != null && Overseer.featBases.Value && AllBases.Any(player))
        {
            noBaseBases.Clear();
            AllBases.Build(noBaseBases, noBaseGroups, player);
            noBaseList = new TextsDialog.TextInfo(Text.T("tab_bases"), Blocks.Render(noBaseBases, openGroups, true));
            dialog.m_texts.Add(noBaseList);
        }
        else
        {
            dialog.m_texts.Add(new TextsDialog.TextInfo(Text.T("report_title"), Text.T("report_no_overseer")));
        }

        if (player != null && Overseer.featShopping.Value)
        {
            // The shopping list works anywhere; without a base it counts only what you carry.
            noBaseShopping.Clear();
            ShoppingList.Build(noBaseShopping, noBaseGroups, player, null, false, out int _);
            noBaseShop = new TextsDialog.TextInfo(Text.T("tab_shopping"), Blocks.Render(noBaseShopping, openGroups, true));
            dialog.m_texts.Add(noBaseShop);
        }
    }

    /// <summary>Puts a fresh report into the open page without rebuilding it, so the selection and scroll stay put.</summary>
    private static void Apply(TextsDialog dialog)
    {
        if (Topics(dialog)) Page(dialog);
        else dialog.ShowText(Mathf.Max(0, tabs.IndexOf(lastTab)));
    }

    /// <summary>The list of pages. False when it had to be made anew, and the page is to be opened again.</summary>
    private static bool Topics(TextsDialog dialog)
    {
        if (tabs.Count == 0 || !tabs.SequenceEqual(WantedTabs()))
        {
            Tab reading = lastTab;
            dialog.FillTextList();
            lastTab = reading;
            return dialog.m_texts.Count == 0;
        }

        foreach (Tab tab in tabs)
        {
            if (!topics.TryGetValue(tab, out TextsDialog.TextInfo info))
            {
                continue;
            }

            string topic = Topic(tab);
            if (topic != info.m_topic && info.m_listElement != null)
            {
                info.m_topic = topic;
                Transform? label = Utils.FindChild(info.m_listElement.transform, "name");
                if (label != null && label.TryGetComponent(out TMP_Text name)) name.text = topic;
            }

        }

        return true;
    }

    /// <summary>What the page that is open says.</summary>
    private static void Page(TextsDialog dialog)
    {
        foreach (Tab tab in tabs)
        {
            if (!topics.TryGetValue(tab, out TextsDialog.TextInfo info) || info.m_selected == null || !info.m_selected.activeSelf) continue;
            info.m_text = Body(tab);
            dialog.m_textAreaTopic.text = info.m_topic;
            dialog.m_textArea.text = info.m_text;
        }
    }

    private static int Unlock(Tab tab) => tab switch
    {
        Tab.Home => Tiers.WhoIsHome,
        Tab.Fuel => Tiers.LowFuel,
        Tab.Chores => Tiers.Chores,
        Tab.Storage or Tab.Loadout or Tab.Log or Tab.Minions or Tab.Priorities => Tiers.Storage,
        Tab.Shopping => Tiers.Shopping,
        Tab.Repairs => Tiers.Repairs,
        Tab.Animals => Tiers.Animals,
        Tab.Ships => Tiers.Ships,
        Tab.Raids => Tiers.Raids,
        Tab.Problems => Tiers.Problems,
        _ => 1
    };

    private static readonly string[] keys = Array.ConvertAll((Tab[])Enum.GetValues(typeof(Tab)), tab => "tab_" + tab.ToString().ToLowerInvariant());

    private static string Topic(Tab tab)
    {
        if (ExtraPages.Is(tab)) return ExtraPages.Title(tab);
        string name = Text.T(keys[(int)tab]);
        if (target == null) return name;
        int need = Unlock(tab);
        if (!Tiers.Has(target.Tier, need)) return Text.Color(name + " " + Text.T("tab_locked", Text.Ext(need)), Text.Dim);
        if (shown == null || tab == Tab.Summary || !shown.Counts.TryGetValue(tab, out int n) || n <= 0) return name;
        return $"{name} ({(tab == Tab.Storage ? Text.T("full_short", n) : n.ToString())})";
    }

    private static string Body(Tab tab)
    {
        if (target == null)
        {
            return "";
        }

        if (ExtraPages.Is(tab)) return ExtraPages.Body(tab, target);
        int need = Unlock(tab);
        if (!Tiers.Has(target.Tier, need))
        {
            return Text.T("locked_body", Text.Ext(need)) + "\n\n" + OverseerTotem.CostLine(need, Player.m_localPlayer) +
                   (need > target.Tier + 1 ? "\n" + Text.Color(Text.T("locked_first", Text.Ext(target.Tier + 1)), Text.Dim) : "");
        }

        if (shown != null && shown.Blocks.TryGetValue(tab, out List<Block> blocks))
        {
            string text = Blocks.Render(blocks, openGroups, true);
            if (Highlights.Active)
            {
                text = $"<link=\"a:clear\"><color=#ffd27a>[{Text.T("act_clear")}]</color></link>\n\n" + text;
            }

            return text;
        }

        return Text.Color(Text.T("report_gathering"), Text.Dim);
    }

    /// <summary>Writes the open tab again after a click, keeping the scroll position.</summary>
    private static void Rerender()
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || !showing) // the click may have closed it
        {
            return;
        }

        TextsDialog dialog = gui.m_textsDialog;
        if (target == null || !target.Valid)
        {
            foreach ((TextsDialog.TextInfo? info, List<Block> blocks) in new[] { (noBaseShop, noBaseShopping), (noBaseList, noBaseBases) })
            {
                if (info == null) continue;
                info.m_text = Blocks.Render(blocks, openGroups, true);
                if (info.m_selected != null && info.m_selected.activeSelf) dialog.m_textArea.text = info.m_text;
            }

            return;
        }

        Apply(dialog);
    }
}

[HarmonyPatch(typeof(TextsDialog), nameof(TextsDialog.FillTextList))]
internal static class ReportRows
{
    private static bool Prefix(TextsDialog __instance)
    {
        if (!ReportPage.IsOpen) return true;
        ReportPage.Rows(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(TextsDialog), nameof(TextsDialog.UpdateTextsList))]
internal static class FillReport
{
    private static bool Prefix(TextsDialog __instance)
    {
        if (!ReportPage.IsOpen)
        {
            return true;
        }

        ReportPage.Fill(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(TextsDialog), nameof(TextsDialog.ShowText), typeof(TextsDialog.TextInfo))]
internal static class WriteShownPage
{
    private static void Prefix(TextsDialog.TextInfo text) => ReportPage.Write(text);
}

[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.OnOpenTexts))]
internal static class VanillaCompendium
{
    // Opening the real Compendium always shows the game's own texts.
    private static void Prefix() => ReportPage.Close();
}
