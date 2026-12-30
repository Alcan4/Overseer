using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>One attack on the base: when it started, how many hits and lost pieces, and who did it.</summary>
internal sealed class RaidEntry
{
    public double Start;
    public double End;
    public int Hits;
    public int Destroyed;
    public string Attackers = "";
    public string Event = "";
}

/// <summary>
/// Records damage done by monsters to pieces inside an Overseer's range. The game already reports every such hit to wards,
/// so this listens to that call and costs nothing between attacks. History is kept on the Overseer itself.
/// </summary>
internal static class RaidLog
{
    private const int MaxEntries = 15;
    private const double SameRaidSeconds = 180;

    private static readonly Dictionary<ZDOID, (string text, List<RaidEntry> list)> cache = new();

    public static List<RaidEntry> Get(OverseerTotem totem)
    {
        ZDOID id = totem.NView.GetZDO().m_uid;
        string text = totem.NView.GetZDO().GetString(OverseerTotem.RaidKey, "");
        // Read again when another PC has written it; otherwise this PC would write its old copy over that later.
        if (!cache.TryGetValue(id, out (string text, List<RaidEntry> list) known) || known.text != text)
        {
            cache[id] = known = (text, Parse(text));
        }

        return known.list;
    }

    internal static void OnDamaged(Vector3 point, Character attacker, bool destroyed)
    {
        if (attacker == null || attacker.IsPlayer() || attacker.IsTamed())
        {
            return;
        }

        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid || !Tiers.Has(totem.Tier, Tiers.Raids) || !totem.Contains(point))
            {
                continue;
            }

            List<RaidEntry> list = Get(totem);
            double now = ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0;
            RaidEntry? entry = list.Count > 0 ? list[list.Count - 1] : null;
            if (entry == null || now - entry.End > SameRaidSeconds)
            {
                entry = new RaidEntry { Start = now };
                list.Add(entry);
                if (list.Count > MaxEntries)
                {
                    list.RemoveAt(0);
                }
            }

            entry.End = now;
            entry.Hits++;
            if (destroyed)
            {
                entry.Destroyed++;
            }

            string name = Text.Localize(attacker.m_name);
            if (System.Array.IndexOf(entry.Attackers.Split(Separator, System.StringSplitOptions.None), name) < 0)
            {
                entry.Attackers = entry.Attackers.Length == 0 ? name : entry.Attackers + ", " + name;
            }

            RandomEvent? raid = RandEventSystem.instance != null ? RandEventSystem.instance.m_activeEvent : null;
            if (raid != null && entry.Event.Length == 0)
            {
                entry.Event = raid.m_name;
            }

            // Written at once when an attack starts, then every few seconds: a raid lands many hits, and each write is
            // sent to everyone.
            if (entry.Hits == 1 || Time.time >= nextSave) Save(totem, list);
            else unsaved.Add(totem);
        }
    }

    private const float SaveSeconds = 5f;
    private static readonly string[] Separator = { ", " };
    private static readonly HashSet<OverseerTotem> unsaved = new();
    private static float nextSave;

    /// <summary>Per frame: writes what the last hits left unwritten.</summary>
    public static void Tick()
    {
        if (unsaved.Count == 0 || Time.time < nextSave)
        {
            return;
        }

        foreach (OverseerTotem totem in new List<OverseerTotem>(unsaved))
        {
            if (totem != null && totem.Valid) Save(totem, Get(totem));
        }

        unsaved.Clear();
    }

    /// <summary>Writes the history to the Overseer.</summary>
    private static void Save(OverseerTotem totem, List<RaidEntry> list)
    {
        unsaved.Remove(totem);
        nextSave = Time.time + SaveSeconds;
        if (!totem.NView.IsOwner())
        {
            return; // the owner records it too, so history isn't written twice
        }

        var sb = new StringBuilder();
        foreach (RaidEntry e in list)
        {
            sb.Append(e.Start.ToString("0", CultureInfo.InvariantCulture)).Append('|')
                .Append(e.End.ToString("0", CultureInfo.InvariantCulture)).Append('|')
                .Append(e.Hits).Append('|').Append(e.Destroyed).Append('|')
                .Append(e.Attackers.Replace("|", "").Replace(";", "")).Append('|')
                .Append(e.Event.Replace("|", "").Replace(";", "")).Append(';');
        }

        string text = sb.ToString();
        cache[totem.NView.GetZDO().m_uid] = (text, list);
        totem.NView.GetZDO().Set(OverseerTotem.RaidKey, text);
    }

    private static List<RaidEntry> Parse(string text)
    {
        var list = new List<RaidEntry>();
        foreach (string row in text.Split(';'))
        {
            string[] f = row.Split('|');
            if (f.Length < 6)
            {
                continue;
            }

            double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double start);
            double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double end);
            int.TryParse(f[2], out int hits);
            int.TryParse(f[3], out int destroyed);
            list.Add(new RaidEntry { Start = start, End = end, Hits = hits, Destroyed = destroyed, Attackers = f[4], Event = f[5] });
        }

        return list;
    }
}

[HarmonyPatch(typeof(PrivateArea), nameof(PrivateArea.OnObjectDamaged), typeof(Vector3), typeof(Character), typeof(bool))]
internal static class RecordRaidDamage
{
    private static void Postfix(Vector3 point, Character attacker, bool destroyed)
    {
        if (Registry.Totems.Count > 0 && Overseer.featRaidLog.Value && Overseer.modEnabled.Value)
        {
            RaidLog.OnDamaged(point, attacker, destroyed);
        }
    }
}
