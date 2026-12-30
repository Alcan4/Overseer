using System.Collections.Generic;
using HarmonyLib;
using Overseer.Base;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overseer.Report;

/// <summary>The button next to the Compendium's that opens the report. Only there inside a base the player has access to.</summary>
internal static class ReportButton
{
    private static GameObject? reportButton;
    private static Button? nextTo;
    private static readonly List<(RectTransform button, Vector2 at, Vector3 scale)> before = new(); // the row without it

    /// <summary>
    /// When the inventory opens, and only then: the button is there inside a base the player has access to, and the row is as
    /// the game made it everywhere else.
    /// </summary>
    internal static void Show()
    {
        if (reportButton == null || nextTo == null) return;
        bool there = Overseer.modEnabled.Value && Overseer.inventoryButton.Value && ReportPage.BaseHere() != null;
        if (reportButton.activeSelf == there) return;
        reportButton.SetActive(there);
        if (there)
        {
            Name();
            Place(nextTo, reportButton);
            return;
        }

        foreach ((RectTransform button, Vector2 at, Vector3 scale) in before)
        {
            if (button == null) continue;
            button.anchoredPosition = at;
            button.localScale = scale;
        }

        before.Clear();
    }

    /// <summary>Its text, also after a change of the language: it stays switched on while the inventory is closed.</summary>
    internal static void Name()
    {
        if (reportButton == null) return;
        foreach (TMP_Text label in reportButton.GetComponentsInChildren<TMP_Text>(true)) label.text = Text.T("report_button_short");
    }

    /// <summary>Makes the button, switched off until <see cref="Show"/> wants it.</summary>
    internal static void Add(InventoryGui gui)
    {
        before.Clear();
        Button? compendium = null;
        foreach (Button button in gui.GetComponentsInChildren<Button>(true))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentMethodName(i) == nameof(InventoryGui.OnOpenTexts))
                {
                    compendium = button;
                }
            }
        }

        if (compendium == null)
        {
            Overseer.logger.LogWarning("Could not find the Compendium button; open the base report from an Overseer instead.");
            return;
        }

        GameObject clone = Object.Instantiate(compendium.gameObject, compendium.transform.parent);
        clone.name = "OverseerReportButton";
        Button button2 = clone.GetComponent<Button>();
        button2.onClick = new Button.ButtonClickedEvent();
        button2.onClick.AddListener(ReportPage.OpenHere);

        UITooltip? tooltip = clone.GetComponent<UITooltip>();
        if (tooltip != null)
        {
            tooltip.m_text = "$ov_report_button";
            tooltip.m_topic = "";
        }

        Sprite? icon = TotemPrefab.Icon;
        if (icon != null)
        {
            foreach (Image image in clone.GetComponentsInChildren<Image>(true))
            {
                if (image.gameObject != clone && image.sprite == FirstIcon(compendium))
                {
                    image.sprite = icon;
                }
            }
        }

        clone.SetActive(false);
        reportButton = clone;
        nextTo = compendium;
    }

    private static Sprite? FirstIcon(Button button)
    {
        foreach (Image image in button.GetComponentsInChildren<Image>(true))
        {
            if (image.gameObject != button.gameObject && image.sprite != null)
            {
                return image.sprite;
            }
        }

        return null;
    }

    /// <summary>
    /// Puts the new button at the end of the Compendium's row, then shrinks the row's buttons so all of them fit
    /// in the space the original buttons used. The bar itself is not stretched.
    /// </summary>
    private static void Place(Button compendium, GameObject clone)
    {
        clone.transform.SetSiblingIndex(compendium.transform.GetSiblingIndex() + 1);
        Transform parent = compendium.transform.parent;
        var rt = (RectTransform)compendium.transform;
        var mine = (RectTransform)clone.transform;

        // The row: active buttons lined up with the Compendium button, across or else down.
        var across = new List<RectTransform>();
        var down = new List<RectTransform>();
        foreach (Transform child in parent)
        {
            if (child == clone.transform || child.GetComponent<Selectable>() == null || !child.gameObject.activeSelf)
            {
                continue;
            }

            var other = (RectTransform)child;
            if (Mathf.Abs(other.anchoredPosition.y - rt.anchoredPosition.y) < 4f) across.Add(other);
            if (Mathf.Abs(other.anchoredPosition.x - rt.anchoredPosition.x) < 4f) down.Add(other);
        }

        bool horizontal = across.Count >= down.Count;
        List<RectTransform> row = horizontal ? across : down;

        LayoutGroup? layout = parent.GetComponent<LayoutGroup>();
        before.Clear();
        foreach (RectTransform r in row) before.Add((r, r.anchoredPosition, r.localScale));

        if (layout is HorizontalOrVerticalLayoutGroup group)
        {
            // The layout places the button; scale the row so it keeps its length.
            int n = Mathf.Max(1, row.Count);
            float scale = (float)n / (n + 1);
            group.childScaleWidth = true;
            group.childScaleHeight = true;
            foreach (RectTransform r in row) r.localScale = Vector3.one * scale;
            mine.localScale = Vector3.one * scale;
            return;
        }

        if (layout != null || row.Count < 2)
        {
            if (layout == null)
            {
                mine.anchoredPosition = rt.anchoredPosition + new Vector2(0f, -(rt.rect.height + 4f));
            }

            return;
        }

        // Which way the row runs, and its two ends.
        int axis = horizontal ? 0 : 1;
        row.Sort((a, b) => a.anchoredPosition[axis].CompareTo(b.anchoredPosition[axis]));
        RectTransform first = row[0], last = row[row.Count - 1];
        Vector2 firstPos = first.anchoredPosition;
        float size = rt.rect.size[axis];
        float step = (last.anchoredPosition[axis] - first.anchoredPosition[axis]) / (row.Count - 1);
        float gap = Mathf.Abs(step) - size;
        float span = Mathf.Abs(last.anchoredPosition[axis] - first.anchoredPosition[axis]) + size;
        int count = row.Count + 1;
        float s = Mathf.Min(1f, span / (count * size + (count - 1) * gap));
        float start = first.anchoredPosition[axis] - Mathf.Sign(step) * size / 2f;

        // Keep the buttons' order, with the new one last.
        row.Add(mine);
        for (int i = 0; i < row.Count; i++)
        {
            RectTransform r = row[i];
            r.localScale = new Vector3(s, s, 1f);
            Vector2 pos = firstPos;
            pos[axis] = start + Mathf.Sign(step) * (s * size / 2f + i * s * (size + gap));
            r.anchoredPosition = pos;
        }
    }
}

[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
internal static class ReportButtonAtHome
{
    private static void Postfix() => ReportButton.Show();
}

[HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Awake))]
internal static class AddReportButton
{
    private static void Postfix(InventoryGui __instance)
    {
        try
        {
            ReportPage.AddClicks(__instance);
            ReportButton.Add(__instance);
        }
        catch (System.Exception e)
        {
            Overseer.logger.LogWarning($"Could not add the base report button: {e}");
        }
    }
}
