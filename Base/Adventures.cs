using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// How good each minion is at adventuring, 0 to 100. Another mod sends them out and works it out; it is only kept and shown
/// here, by the minion's place in the crew. There are no jobs in it, so it is no trade.
/// </summary>
internal static class Adventures
{
    private const float Best = 100f;
    private static readonly int Key = "overseer_minion_adventuring".GetStableHashCode();

    private static Dictionary<int, float> Read(OverseerTotem totem)
    {
        var map = new Dictionary<int, float>();
        foreach (string part in totem.NView.GetZDO().GetString(Key, "").Split(';'))
        {
            string[] v = part.Split(':');
            if (v.Length == 2 && int.TryParse(v[0], out int place) && place is >= 0 and < MinionNames.Most &&
                float.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float skill) && skill > 0f) map[place] = Mathf.Min(Best, skill);
        }

        return map;
    }

    /// <summary>0 for one that never went out, and for all while minions don't learn.</summary>
    public static float Of(OverseerTotem totem, int place) => Trades.On && totem.Valid && Read(totem).TryGetValue(place, out float skill) ? skill : 0f;

    public static void Set(OverseerTotem totem, int place, float skill) => totem.NView.InvokeRPC("RPC_OverseerAdventuring", place, skill); // to whoever runs it, often ourselves

    /// <summary>The change itself, on the PC that runs the Overseer. It only goes up.</summary>
    internal static void Changed(OverseerTotem totem, long sender, int place, float skill)
    {
        if (!Trades.On || !totem.Valid || !totem.NView.IsOwner() || place is < 0 or >= MinionNames.Most || !(skill > Of(totem, place)) ||
            !Access.Sender(sender, totem.transform.position)) return;
        Dictionary<int, float> map = Read(totem);
        map[place] = Mathf.Min(Best, skill);
        var sb = new StringBuilder();
        foreach (KeyValuePair<int, float> kv in map) sb.Append(kv.Key).Append(':').Append(kv.Value.ToString("0.##", CultureInfo.InvariantCulture)).Append(';');
        totem.NView.GetZDO().Set(Key, sb.ToString());
    }
}
