using System;
using System.Collections.Generic;
using Overseer.Base;
using Overseer.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Overseer.Report;

/// <summary>What a click in the report does.</summary>
internal static partial class ReportPage
{
    private static bool back; // with the right mouse button, which only the Priorities page knows

    /// <summary>A click on a link in the report text: open or close a group, highlight things, or run an action.</summary>
    internal static void OnLink(string id, bool other = false)
    {
        back = other;
        if (other && !id.StartsWith("a:work", StringComparison.Ordinal)) return;
        Player? player = Player.m_localPlayer;
        if (!showing || player == null || id.Length < 2) return;
        string rest = id.Substring(2);
        switch (id[0])
        {
            case 't': // [+] / [-]
                OpenOrClose(rest);
                break;
            case 'g' when FindGroup(rest) is { } group: // a group's title: highlight all of it
                List<GameObject?> targets = group.Items.ConvertAll(r => r.Target);
                if (targets.Exists(t => t != null)) Highlight("g:" + rest, targets, player);
                else OpenOrClose(rest); // nothing to show in the world, such as a list of numbers: like [+]
                break;
            case 'i': // one item: "i:<index>:<group id>"
                string[] at = rest.Split(new[] { ':' }, 2);
                if (at.Length == 2 && FindGroup(at[1]) is { } from && int.TryParse(at[0], out int index) && index >= 0 && index < from.Items.Count)
                {
                    Highlight(id, new[] { from.Items[index].Target }, player);
                }

                break;
            case 'a':
                RunAction(rest, player);
                break;
        }

        Rerender();
    }

    private static void OpenOrClose(string group)
    {
        if (!openGroups.Remove(group)) openGroups.Add(group);
    }

    private static Group? FindGroup(string id)
    {
        if (shown != null && shown.Groups.TryGetValue(id, out Group? g))
        {
            return g;
        }

        return noBaseGroups.TryGetValue(id, out g) ? g : null;
    }

    private static void Highlight(string key, IEnumerable<GameObject?> targets, Player player)
    {
        bool wasOn = Highlights.Active && Highlights.Current == key;
        int n = Highlights.Show(key, targets);
        if (!wasOn && n > 0)
        {
            player.Message(MessageHud.MessageType.TopLeft, Text.T("highlight_on", n, Mathf.RoundToInt(Overseer.highlightSeconds.Value)));
        }
    }

    private static void RunAction(string action, Player player)
    {
        if (action == "clear")
        {
            Highlights.Clear();
        }
        else if (Rest(action, "tab") is { } page)
        {
            // A line of the Overview: goes to its page.
            int at = int.TryParse(page, out int tab) ? tabs.IndexOf((Tab)tab) : -1;
            if (at >= 0) InventoryGui.instance.m_textsDialog.ShowText(at);
        }
        else if (Rest(action, "map") is { } place)
        {
            AllBases.ShowOnMap(place);
        }
        else if (target != null && target.Valid)
        {
            RunAction(action, player, target);
        }
    }

    /// <summary>What comes after this start, or null when the action is another one.</summary>
    private static string? Rest(string action, string start) => action.StartsWith(start, StringComparison.Ordinal) ? action.Substring(start.Length) : null;

    /// <summary>The actions of a base's own report. All but looking need access to it.</summary>
    private static void RunAction(string action, Player player, OverseerTotem totem)
    {
        if (action == "radius")
        {
            RadiusRing.Toggle(totem);
            Refresh();
            return;
        }

        if (Rest(action, "raidstage") is { } way)
        {
            CalledRaid.ChangeStage(totem, way == "-" ? -1 : 1);
            Refresh();
            return;
        }

        if (Rest(action, "load") is { } what)
        {
            LoadoutAction(what, player);
            return;
        }

        if (!Access.Check(totem.transform.position)) return;
        if (Rest(action, "page") is { } page)
        {
            ExtraPages.Click(page, totem);
        }
        else if (Rest(action, "prio") is { } prio)
        {
            // "prio2,1": this job, first
            string[] v = prio.Split(',');
            if (v.Length != 2 || !int.TryParse(v[0], out int moved) || !int.TryParse(v[1], out int to)) return;
            Priorities.Set(totem, moved, to);
            Refresh();
        }
        else if (Rest(action, "work") is { } work)
        {
            // "work2,1": this minion, this kind of work; with a third number for all of them
            string[] v = work.Split(',');
            if (!Works.On || v.Length < 2 || !int.TryParse(v[0], out int minion) || !int.TryParse(v[1], out int skill)) return;
            if (v.Length > 2 && int.TryParse(v[2], out int step)) Works.Set(totem, minion, skill, step);
            else if (minion >= 0) Works.Set(totem, minion, skill, Works.After(Works.Of(totem, minion, skill), !back));
            Refresh();
        }
        else if (Rest(action, "name") is { } who)
        {
            if (!int.TryParse(who, out int place)) return;
            // The text box is behind the inventory, so that closes first.
            InventoryGui.instance.Hide();
            Close();
            MinionNames.Ask(totem, place);
        }
        else if (Rest(action, "target") is { Length: > 1 } product)
        {
            ChangeTarget(totem, product);
        }
        else if (Rest(action, "auto") is { } auto)
        {
            if (int.TryParse(auto, out int job) && job >= 0 && job < Automation.JobKey.Length) totem.ToggleAuto(job);
            Refresh();
        }
        else
        {
            Order(action, player, totem);
        }
    }

    private static void Order(string action, Player player, OverseerTotem totem)
    {
        bool remote = Overseer.featRemote.Value && Tiers.Has(totem.Tier, Tiers.Remote);
        switch (action)
        {
            case "request": Requests.Give(player, totem); break;
            case "callraid": CalledRaid.Ask(player, totem); break;
            case "fuelall" when remote: RemoteWork.FuelAll(player, totem); break;
            case "repairall" when remote: RemoteWork.RepairAll(totem); break;
            default: return;
        }

        Invalidate();
    }

    private static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

    /// <summary>"+Coal" or "-Coal": more or fewer of it to keep.</summary>
    private static void ChangeTarget(OverseerTotem totem, string what)
    {
        string prefab = what.Substring(1);
        int step = Targets.StepFor(Tiers.ItemFor(prefab), Shift);
        Targets.Change(totem, prefab, what[0] == '-' ? -step : step);
        if (shown == null) return;
        foreach (Group g in shown.Groups.Values) if (g.Id.Contains("." + Snapshot.TargetsId)) g.Refill();
    }

    private static float clearUntil;

    /// <summary>The page's own buttons: "+Name", "-Name", "save", "clear", "now".</summary>
    private static void LoadoutAction(string what, Player player)
    {
        if (!Overseer.featRestock.Value || what.Length == 0) return;
        switch (what)
        {
            case "save": Loadout.Save(player); break;
            case "clear" when Time.time > clearUntil:
                clearUntil = Time.time + 5f;
                Text.Center(player, Text.T("load_clear_confirm"));
                return;
            case "clear":
                clearUntil = 0f;
                Loadout.Clear(player);
                break;
            case "now": Loadout.Restock(player); break;
            default:
                int step = Shift ? 10 : 1;
                Loadout.Change(player, what.Substring(1), what[0] == '-' ? -step : step);
                break;
        }

        Refresh();
    }

    /// <summary>Something on the open report changed: a fresh one, ready a few frames from now.</summary>
    internal static void Refresh()
    {
        if (showing && target != null && target.Valid && shown != null) building = new Snapshot(target, quick: true);
    }

    internal static void AddClicks(InventoryGui gui)
    {
        TMP_Text area = gui.m_textsDialog.m_textArea;
        if (area.GetComponent<ReportClicks>() == null)
        {
            area.gameObject.AddComponent<ReportClicks>().Text = area;
        }

        area.raycastTarget = true;
    }
}

/// <summary>Finds which link in the report text was clicked.</summary>
internal sealed class ReportClicks : MonoBehaviour, IPointerClickHandler
{
    public TMP_Text Text = null!;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!ReportPage.IsOpen || Text == null || eventData.button is not (PointerEventData.InputButton.Left or PointerEventData.InputButton.Right))
        {
            return;
        }

        Canvas? canvas = Text.canvas;
        Camera? cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        int link = TMP_TextUtilities.FindIntersectingLink(Text, eventData.position, cam);
        if (link < 0 || link >= Text.textInfo.linkCount)
        {
            return;
        }

        ReportPage.OnLink(Text.textInfo.linkInfo[link].GetLinkID(), eventData.button == PointerEventData.InputButton.Right);
    }
}
