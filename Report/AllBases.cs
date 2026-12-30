using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Overseer.Base;
using Overseer.Diagnostics;
using Overseer.Visuals;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// All my bases: every Overseer this character knows on one page, each with the favour and the warnings of when it was
/// last there, with what its chests held then (<see cref="AwayStock"/>) and who is there now. The game only sends what is
/// near the player, so that is all there is to know about the others. The list is the map's own (see <see cref="MapAreas"/>),
/// so a base you lost access to disappears from both.
/// While you are home the numbers are noted once a minute, a little each frame.
/// </summary>
internal static class AllBases
{
    private const float NoteSeconds = 60f, FirstNote = 20f; // not while the base is still being loaded
    private const int Unknown = -1;

    /// <summary>What a base looked like when this character was last there.</summary>
    private sealed class Seen
    {
        public Vector3 At;
        public double Time;
        public float Favour;
        public int Fuel = Unknown, Chores = Unknown, Full = Unknown, Repairs = Unknown; // unknown until the extension for it is built
        public double Raid; // when the last attack began, 0 for none
    }

    private static readonly List<Seen> seen = new();
    private static Player? seenBy, noteFor;
    private static string key = "";
    private static float next, wait = -1f;
    private static Snapshot? building;

    /// <summary>In the middle of counting, a slice each frame.</summary>
    internal static bool Busy => building != null;

    // ---------------------------------------------------------------- noting

    /// <summary>Per frame: a time check, and a step of the count when one is under way.</summary>
    public static void Tick(Player player)
    {
        if (!ReferenceEquals(player, noteFor))
        {
            noteFor = player;
            building = null;
            next = Time.time + FirstNote;
        }

        if (CatchUp.Busy) return; // it would only count what is about to change
        if (building != null)
        {
            if (!building.Step(player)) return;
            Note(player, building);
            building = null;
            return;
        }

        if (Time.time < next || Registry.Totems.Count == 0 || !Access.Ready || !QuietFrame.Ready(ref wait)) return;
        next = Time.time + NoteSeconds;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem == null || !totem.Valid || !totem.Contains(player.transform.position)) return;
        if (Alerts.Latest(totem, NoteSeconds) is { } counted) Note(player, counted);
        else building = new Snapshot(totem, alertsOnly: true);
    }

    private static void Note(Player player, Snapshot snapshot)
    {
        OverseerTotem totem = snapshot.Totem;
        if (totem == null || !totem.Valid || ZNet.instance == null) return;
        Load(player);
        Vector3 at = totem.transform.position;
        Seen? s = At(at);
        if (s == null) seen.Add(s = new Seen { At = at });
        s.Time = ZNet.instance.GetTimeSeconds();
        s.Favour = totem.Favour;
        s.Fuel = Of(snapshot, Tab.Fuel);
        s.Chores = Of(snapshot, Tab.Chores);
        s.Full = Of(snapshot, Tab.Storage);
        s.Repairs = Of(snapshot, Tab.Repairs);
        s.Raid = snapshot.Counts.TryGetValue(Tab.Raids, out int raid) ? raid : 0;
        Save(player);
    }

    private static int Of(Snapshot snapshot, Tab tab) => snapshot.Counts.TryGetValue(tab, out int n) ? n : Unknown;

    private static Seen? At(Vector3 point)
    {
        foreach (Seen s in seen) if ((s.At - point).sqrMagnitude < 1f) return s;
        return null;
    }

    // ---------------------------------------------------------------- saved with the character, for each world

    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    private static void Load(Player player)
    {
        if (ReferenceEquals(player, seenBy)) return;
        seenBy = player;
        seen.Clear();
        key = "overseer_bases_" + ZNet.instance.GetWorldUID().ToString(Plain);
        if (!player.m_customData.TryGetValue(key, out string text)) return;
        foreach (string entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split(',');
            var v = new double[10];
            bool ok = parts.Length == v.Length;
            for (int i = 0; ok && i < v.Length; i++) ok = double.TryParse(parts[i], NumberStyles.Float, Plain, out v[i]);
            if (!ok) continue;
            seen.Add(new Seen
            {
                At = new Vector3((float)v[0], (float)v[1], (float)v[2]), Time = v[3], Favour = (float)v[4], Fuel = (int)v[5], Chores = (int)v[6], Full = (int)v[7],
                Repairs = (int)v[8], Raid = v[9]
            });
        }
    }

    private static void Save(Player player)
    {
        // Forgotten by the map: removed, or this character has no access any more.
        List<MapAreas.Base> known = MapAreas.Bases(player);
        seen.RemoveAll(s =>
        {
            if (known.Exists(k => (k.At - s.At).sqrMagnitude < 1f)) return false;
            AwayStock.Forget(player, s.At);
            return true;
        });
        var sb = new StringBuilder();
        foreach (Seen s in seen)
        {
            sb.AppendFormat(Plain, "{0:0.0},{1:0.0},{2:0.0},{3:0},{4:0.#},{5},{6},{7},{8},{9:0};",
                s.At.x, s.At.y, s.At.z, s.Time, s.Favour, s.Fuel, s.Chores, s.Full, s.Repairs, s.Raid);
        }

        if (sb.Length == 0) player.m_customData.Remove(key);
        else player.m_customData[key] = sb.ToString();
    }

    // ---------------------------------------------------------------- the page

    public static bool Any(Player player) => MapAreas.Bases(player).Count > 0;

    /// <summary>One entry for each base, the nearest first.</summary>
    public static void Build(List<Block> blocks, Dictionary<string, Group> index, Player player)
    {
        if (ZNet.instance == null) return;
        Load(player);
        List<MapAreas.Base> known = MapAreas.Bases(player);
        Vector3 me = player.transform.position;
        known.Sort((a, b) => OverseerTotem.FlatSqr(a.At, me).CompareTo(OverseerTotem.FlatSqr(b.At, me)));
        blocks.Add(new TextBlock("<color=orange>" + Text.T("bases_head", known.Count) + "</color>\n"));
        if (known.Count == 0) blocks.Add(new TextBlock(Text.Color(Text.T("bases_none"), Text.Dim) + "\n"));
        double now = ZNet.instance.GetTimeSeconds();
        // Only those who share their position on the map: the server doesn't tell where anybody else is.
        others.Clear();
        ZNet.instance.GetOtherPublicPlayers(others);
        foreach (MapAreas.Base b in known)
        {
            blocks.Add(new TextBlock(Entry(b, me, now)));
            Vector3 at = b.At;
            // at home the Storage page has it
            if (OverseerTotem.FlatSqr(at, me) < Tiers.Radius(b.Tier) * Tiers.Radius(b.Tier) || !AwayStock.Has(player, at)) continue;
            Group g = Blocks.Get(blocks, index, string.Format(Plain, "stock_{0:0}_{1:0}", at.x, at.z), Text.T("bases_stock"));
            g.ShowCount = false;
            g.Fill = group =>
            {
                var rows = new List<(string name, int count)>();
                foreach (KeyValuePair<string, int> kv in AwayStock.At(player, at, out _)) rows.Add((Text.Localize(kv.Key), kv.Value));
                rows.Sort((a, c) => string.Compare(a.name, c.name, StringComparison.CurrentCultureIgnoreCase));
                foreach ((string name, int count) in rows) group.Items.Add(new Ref(null, $"{name}: {count}"));
                if (rows.Count == 0) group.Items.Add(new Ref(null, Text.Color(Text.T("storage_empty"), Text.Dim)));
            };
        }

        blocks.Add(new TextBlock("\n" + Text.Color(Text.T("bases_how") + (ZNet.instance.GetNrOfPlayers() > 1 ? " " + Text.T("bases_share") : ""), Text.Dim) + "\n"));
    }

    private static readonly List<ZNet.PlayerInfo> others = new();

    /// <summary>Who of the other players is at this base, as far as they show themselves on the map.</summary>
    private static string Home(MapAreas.Base b)
    {
        float r = Tiers.Radius(b.Tier);
        var names = new List<string>();
        foreach (ZNet.PlayerInfo p in others)
        {
            if (p.m_position.y > OverseerTotem.Indoors == b.At.y > OverseerTotem.Indoors && OverseerTotem.FlatSqr(p.m_position, b.At) < r * r)
            {
                names.Add(p.m_name.Replace("<", "").Replace(">", ""));
            }
        }

        return string.Join(", ", names);
    }

    private static string Entry(MapAreas.Base b, Vector3 me, double now)
    {
        var sb = new StringBuilder("\n");
        string name = Calls.NameAt(b.At), place = Place(b.At);
        sb.Append(Text.Color(name.Length > 0 ? $"{name} ({place})" : place, Text.Gold));
        sb.Append("  ").Append(Text.T("bases_level", b.Tier)).Append("  ").Append(Text.Color(Text.Where(me, b.At), Text.Dim));
        if (!Game.m_noMap) sb.Append("  ").Append(Snapshot.Link(string.Format(Plain, "map{0:0.0}/{1:0.0}/{2:0.0}", b.At.x, b.At.y, b.At.z), Text.T("bases_map")));
        sb.Append('\n');
        string home = Home(b);
        if (home.Length > 0) sb.Append("  ").Append(Text.T("bases_home", Text.Color(home, Text.Gold))).Append('\n');
        Seen? s = At(b.At);
        if (s == null) return sb.Append("  ").Append(Text.Color(Text.T("bases_unseen"), Text.Dim)).Append('\n').ToString();

        // One that is loaded says for itself what favour it has.
        OverseerTotem? here = Loaded(b.At);
        float favour = here != null ? here.Favour : s.Favour;
        sb.Append("  ").Append(Text.Color(here != null ? Text.T("bases_now") : Text.T("bases_seen", Days(now - s.Time)), Text.Dim)).Append('\n');
        if (Overseer.UsesFavour)
        {
            sb.Append("  ").Append(Text.Color(Text.T("bases_favour", favour.ToString("0")), favour < Rules.Costs.Item ? Text.Warn : Text.Good)).Append('\n');
        }

        var warn = new List<string>();
        if (s.Fuel > 0) warn.Add(Text.T("sum_fuel", s.Fuel));
        if (s.Chores > 0) warn.Add(Text.T("sum_chores", s.Chores));
        if (s.Full > 0) warn.Add(Text.T("sum_full", s.Full));
        if (s.Repairs > 0) warn.Add(Text.T("sum_repairs", s.Repairs));
        sb.Append("  ").Append(warn.Count > 0 ? Text.Color(string.Join("  ·  ", warn), Text.Warn) : Text.Color(Text.T("bases_fine"), Text.Good)).Append('\n');
        if (s.Raid > 0) sb.Append("  ").Append(Text.Color(Text.T("bases_raid", Days(now - s.Raid)), Text.Dim)).Append('\n');
        return sb.ToString();
    }

    private static OverseerTotem? Loaded(Vector3 at)
    {
        foreach (OverseerTotem t in Registry.Totems) if (t != null && t.Valid && (t.transform.position - at).sqrMagnitude < 1f) return t;
        return null;
    }

    internal static string Days(double seconds)
    {
        double day = EnvMan.instance != null ? EnvMan.instance.m_dayLengthSec : 1200;
        return Math.Max(0, seconds / day).ToString("0.0");
    }

    /// <summary>A base without a name goes by the land it stands in.</summary>
    internal static string Place(Vector3 at) =>
        WorldGenerator.instance != null ? Text.Localize("$biome_" + WorldGenerator.instance.GetBiome(at).ToString().ToLowerInvariant()) : Text.T("piece_name");

    /// <summary>The [Map] button: closes the report and shows that place on the map.</summary>
    public static void ShowOnMap(string where)
    {
        string[] v = where.Split('/');
        if (v.Length != 3 || Game.m_noMap || Minimap.instance == null || !float.TryParse(v[0], NumberStyles.Float, Plain, out float x) ||
            !float.TryParse(v[1], NumberStyles.Float, Plain, out float y) || !float.TryParse(v[2], NumberStyles.Float, Plain, out float z)) return;
        InventoryGui.instance.Hide();
        ReportPage.Close();
        Minimap.instance.ShowPointOnMap(new Vector3(x, y, z));
    }
}
