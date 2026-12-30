using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The minions' names and how many jobs each has done. A minion is known by its place in the base's crew, so the same
/// ones come back every time. Names given by players and the job counts are kept on the Overseer; without one, a minion
/// has a name of its own that everybody sees the same. Purely for fun.
/// </summary>
internal static class MinionNames
{
    public const int Longest = 20;
    public const int Overseers = -1; // the Overseer's own name instead of a minion's
    internal const int Most = 30; // as many as the settings allow
    private const float SaveSeconds = 30f;
    private static readonly int Key = "overseer_minions".GetStableHashCode();

    private static readonly string[] own =
    {
        "Knut", "Ylva", "Odd", "Tuva", "Gorm", "Sigrun", "Halvar", "Runa", "Ulf", "Embla", "Kari", "Torvald", "Astrid", "Egil", "Frida", "Bjorn", "Liv", "Snorri", "Thyra",
        "Ivar", "Hilda", "Ragnar", "Signe", "Orm", "Svala", "Finn", "Gudrun", "Leif", "Disa", "Skadi", "Toke", "Aslaug", "Vidar", "Solveig", "Arne", "Idun", "Brokk"
    };

    internal struct Entry
    {
        public string Name; // "" for its own
        public int Jobs;
    }

    // ---------------------------------------------------------------- kept on the Overseer

    private static Dictionary<int, Entry> Read(OverseerTotem totem)
    {
        var map = new Dictionary<int, Entry>();
        foreach (string part in totem.NView.GetZDO().GetString(Key, "").Split(';'))
        {
            string[] v = part.Split(':');
            if (v.Length != 3 || !int.TryParse(v[0], out int place) || place is < 0 or >= Most || !int.TryParse(v[2], out int jobs)) continue;
            map[place] = new Entry { Name = v[1], Jobs = jobs };
        }

        return map;
    }

    private static void Write(OverseerTotem totem, Dictionary<int, Entry> map)
    {
        var sb = new StringBuilder();
        foreach (KeyValuePair<int, Entry> kv in map)
        {
            sb.Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append(':').Append(kv.Value.Name).Append(':').Append(kv.Value.Jobs.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        totem.NView.GetZDO().Set(Key, sb.ToString());
    }

    /// <summary>The name it has when nobody gave it one: different for every base, and never the same twice in one.</summary>
    private static string Own(OverseerTotem totem, int place)
    {
        Vector3 at = totem.transform.position;
        int seed = Mathf.Abs(Mathf.RoundToInt(at.x) * 31 + Mathf.RoundToInt(at.z)) % own.Length;
        return own[(seed + place * 7) % own.Length];
    }

    public static string Of(OverseerTotem totem, int place) =>
        Read(totem).TryGetValue(place, out Entry e) && e.Name.Length > 0 ? e.Name : Own(totem, place);

    /// <summary>The whole crew, for the report.</summary>
    public static List<Entry> Crew(OverseerTotem totem)
    {
        Dictionary<int, Entry> map = Read(totem);
        fresh.TryGetValue(totem, out Dictionary<int, int>? more);
        var list = new List<Entry>();
        for (int place = 0; place < Greylings.Crew(totem); place++)
        {
            map.TryGetValue(place, out Entry e);
            if (string.IsNullOrEmpty(e.Name)) e.Name = Own(totem, place);
            if (more != null && more.TryGetValue(place, out int n)) e.Jobs += n;
            list.Add(e);
        }

        return list;
    }

    // ---------------------------------------------------------------- jobs done

    private static readonly Dictionary<OverseerTotem, Dictionary<int, int>> fresh = new(); // not written down yet
    private static readonly List<OverseerTotem> done = new();
    private static float nextSave;

    public static void Did(OverseerTotem totem, int place)
    {
        if (!fresh.TryGetValue(totem, out Dictionary<int, int>? map)) fresh[totem] = map = new Dictionary<int, int>();
        map[place] = (map.TryGetValue(place, out int n) ? n : 0) + 1;
    }

    private static void Save()
    {
        foreach (KeyValuePair<OverseerTotem, Dictionary<int, int>> kv in fresh)
        {
            OverseerTotem totem = kv.Key;
            done.Add(totem);
            Trades.Save(totem);
            if (totem == null || !totem.Valid || !totem.NView.IsOwner()) continue;
            Dictionary<int, Entry> map = Read(totem);
            foreach (KeyValuePair<int, int> more in kv.Value)
            {
                map.TryGetValue(more.Key, out Entry e);
                map[more.Key] = new Entry { Name = e.Name ?? "", Jobs = e.Jobs + more.Value };
                if (Milestone(e.Jobs, e.Jobs + more.Value) is > 0 and var jobs) Celebrate(totem, more.Key, name => Text.T("minion_milestone", name, jobs));
            }

            Write(totem, map);
        }

        foreach (OverseerTotem t in done) fresh.Remove(t);
        done.Clear();
    }

    /// <summary>The round number of jobs passed on the way from one count to the other, 0 for none: 100, 500 and every 1000.</summary>
    internal static int Milestone(int before, int after)
    {
        int thousand = after / 1000 * 1000;
        if (thousand > before) return thousand;
        if (before < 500 && after >= 500) return 500;
        return before < 100 && after >= 100 ? 100 : 0;
    }

    /// <summary>It cheers, and the player hears about it when they are home.</summary>
    internal static void Celebrate(OverseerTotem totem, int place, Func<string, string> what)
    {
        Player player = Player.m_localPlayer;
        if (!Overseer.minionNames.Value || player == null || !totem.Contains(player.transform.position)) return;
        Report.Notes.Say(what(Of(totem, place)));
        Greylings.React(totem, place, Gesture.Cheer, player.transform.position);
    }

    // ---------------------------------------------------------------- renaming

    private sealed class Asking : TextReceiver
    {
        public OverseerTotem Totem = null!;
        public int Place;

        public string GetText() => Totem == null || !Totem.Valid ? "" : Place == Overseers ? OverseerTotem.NameOf(Totem.NView.GetZDO()) : Of(Totem, Place);

        public void SetText(string text)
        {
            // to whoever runs it, often ourselves
            if (Totem != null && Totem.Valid) Totem.NView.InvokeRPC("RPC_OverseerRename", Place, BaseLog.Clean(text, Longest));
        }
    }

    /// <summary>Asks the player for a name with the game's own text box, as for a sign or a tamed animal.</summary>
    public static void Ask(OverseerTotem totem, int place)
    {
        if (TextInput.instance == null || place < Overseers || place >= Most) return;
        TextInput.instance.RequestText(new Asking { Totem = totem, Place = place }, Text.T(place == Overseers ? "base_rename" : "minion_rename"), Longest);
    }

    /// <summary>The change itself, on the PC that runs the Overseer. No name: its own again.</summary>
    internal static void Renamed(OverseerTotem totem, long sender, int place, string name)
    {
        if (!totem.Valid || !totem.NView.IsOwner() || place is < Overseers or >= Most || !Access.Sender(sender, totem.transform.position)) return;
        name = BaseLog.Clean(name, Longest);
        if (place == Overseers)
        {
            totem.Rename(name);
            return;
        }

        if (name == Own(totem, place)) name = "";
        Dictionary<int, Entry> map = Read(totem);
        map.TryGetValue(place, out Entry e);
        map[place] = new Entry { Name = name, Jobs = e.Jobs };
        Write(totem, map);
        Greylings.Renamed(totem, place, Of(totem, place));
    }

    // ---------------------------------------------------------------- the name over the one you look at

    private const float LookSeconds = 0.2f, Range = 8f, Above = 1.15f;
    private static float nextLook;
    private static GreylingHelper? looked;
    private static TextMeshPro? label;

    /// <summary>Per frame: a time check, and turning the one label to the camera while it shows.</summary>
    public static void Tick(Player player)
    {
        float now = Time.time;
        if (fresh.Count > 0 && now >= nextSave)
        {
            nextSave = now + SaveSeconds;
            Save();
        }

        if (now >= nextLook)
        {
            nextLook = now + LookSeconds;
            Camera? eyes = Utils.GetMainCamera();
            bool look = Overseer.minionNames.Value && GreylingHelper.Any && eyes != null;
            GreylingHelper? at = look ? GreylingHelper.LookedAt(player.transform.position, eyes!.transform, Range) : null;
            if (at != looked || (at != null && label != null && label.text != at!.ShownName)) Show(at);
        }

        if (looked is null) return;
        if (looked == null || label == null)
        {
            Show(null);
            return;
        }

        if (Utils.GetMainCamera() is not { } camera) return;
        Transform t = label.transform;
        t.SetPositionAndRotation(looked.transform.position + Vector3.up * Above, camera.transform.rotation);
    }

    private static void Show(GreylingHelper? at)
    {
        looked = at != null && at.ShownName.Length > 0 ? at : null;
        if (looked == null)
        {
            looked = null;
            if (label != null) label.gameObject.SetActive(false);
            return;
        }

        if (label == null && (label = Make()) == null)
        {
            looked = null;
            return;
        }

        label.text = looked.ShownName;
        label.gameObject.SetActive(true);
    }

    /// <summary>One label for all of them, in the game's own font.</summary>
    private static TextMeshPro? Make()
    {
        if (Hud.instance == null || Hud.instance.m_actionName == null) return null;
        var go = new GameObject("OverseerMinionName");
        go.SetActive(false); // or it looks for a default font first, which the game doesn't have, and warns
        TextMeshPro text = go.AddComponent<TextMeshPro>();
        text.m_fontAsset = Hud.instance.m_actionName.font;
        go.SetActive(true);
        text.richText = false;
        text.fontSize = 1.6f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(1f, 0.83f, 0.48f);
        text.rectTransform.sizeDelta = new Vector2(4f, 0.4f);
        return text;
    }
}
