using System.Collections.Generic;
using Overseer.Base;
using Overseer.Diagnostics;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// From the Frost Horn: a short message in the corner when something new needs doing while you are home.
/// Checks every so often, and only while you stand inside such a base.
/// </summary>
internal static class Alerts
{
    private static float checkWait = -1f;
    private static float nextCheck;
    private static Snapshot? building;

    /// <summary>In the middle of counting, a slice each frame.</summary>
    internal static bool Busy => building != null;

    private static readonly Dictionary<Tab, int> last = new();
    private static OverseerTotem? lastTotem;
    private static Snapshot? latest;
    private static float latestAt;

    /// <summary>The last count of this base, if it is no older than this: nothing has to be counted twice.</summary>
    internal static Snapshot? Latest(OverseerTotem totem, float seconds) =>
        latest != null && latest.Totem == totem && Time.time - latestAt <= seconds ? latest : null;

    public static void Tick(Player player)
    {
        if (!Overseer.hudAlerts.Value || !Notes.Shows(false) || Registry.Totems.Count == 0)
        {
            building = null;
            return;
        }

        if (building != null)
        {
            if (building.Step(player))
            {
                latest = building;
                latestAt = Time.time;
                Announce(building);
                building = null;
            }

            return;
        }

        if (Time.time < nextCheck || !QuietFrame.Ready(ref checkWait))
        {
            return;
        }

        nextCheck = Time.time + Overseer.alertSeconds.Value;
        OverseerTotem? totem = OverseerTotem.Find(player.transform.position, true);
        if (totem != null && Tiers.Has(totem.Tier, Tiers.HudAlerts) && totem.Contains(player.transform.position))
        {
            building = new Snapshot(totem, alertsOnly: true);
        }
    }

    private static void Announce(Snapshot snapshot)
    {
        if (snapshot.Totem != lastTotem)
        {
            // First check in a base: remember the state without announcing everything already known.
            lastTotem = snapshot.Totem;
            last.Clear();
            foreach (KeyValuePair<Tab, int> kv in snapshot.Counts)
            {
                last[kv.Key] = kv.Value;
            }

            return;
        }

        var news = new List<string>();
        Check(snapshot, Tab.Fuel, "alert_fuel", news);
        Check(snapshot, Tab.Chores, "alert_chores", news);
        Check(snapshot, Tab.Storage, "alert_full", news);
        Check(snapshot, Tab.Repairs, "alert_repairs", news);
        Check(snapshot, Tab.Raids, "alert_raid", news);
        if (news.Count > 0)
        {
            Notes.Say(Text.T("alert_prefix") + " " + string.Join(", ", news));
        }
    }

    private static void Check(Snapshot snapshot, Tab tab, string key, List<string> news)
    {
        snapshot.Counts.TryGetValue(tab, out int now);
        last.TryGetValue(tab, out int before);
        last[tab] = now;
        if (now > before)
        {
            news.Add(Text.T(key, now));
        }
    }
}
