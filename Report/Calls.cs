using System.Collections.Generic;
using Overseer.Base;
using Overseer.Visuals;
using UnityEngine;

namespace Overseer.Report;

/// <summary>
/// "Your Overseer has a request!", wherever you are: for every base this character knows and has access to (the map's own
/// list). When the next one comes is known beforehand, so nothing is loaded and nobody is asked all the time: the server is
/// asked once for each base, once more when a request is due, and everybody hears when that changes.
/// Each is said once, and again after logging in while it is still open.
/// </summary>
internal static class Calls
{
    private const string AskRpc = "Overseer_WishAsk", TellRpc = "Overseer_Wish";
    private const float TickSeconds = 5f, FirstLook = 15f; // not while the world is still being loaded
    private const float AskAgain = 20f, AskSeldom = 600f;

    private sealed class Seen
    {
        public Vector3 At;
        public int Tier, Amount;
        public long Wish, Told; // when it starts, and the one that was said
        public string Item = "", Name = "";
        public float NextAsk, Gap = AskAgain;
        public bool Kept;
    }

    private static readonly int PrefabHash = TotemPrefab.PrefabName.GetStableHashCode();
    private static readonly List<Seen> seen = new();
    private static readonly List<ZDO> around = new();
    private static Player? player;
    private static long playerId;
    private static float next;

    /// <summary>A new world.</summary>
    internal static void Meet(ZRoutedRpc rpc)
    {
        seen.Clear();
        player = null;
        playerId = 0L;
        rpc.Register<Vector3>(AskRpc, Asked);
        rpc.Register<ZPackage>(TellRpc, Told);
    }

    /// <summary>The name somebody gave the Overseer there, "" for none.</summary>
    internal static string NameAt(Vector3 at) => Find(at)?.Name ?? "";

    /// <summary>Per frame: a time check. Every few seconds two numbers for each base.</summary>
    public static void Tick(Player me)
    {
        if (Time.time < next) return;
        next = Time.time + TickSeconds;
        if (ZNet.instance == null || ZRoutedRpc.instance == null || EnvMan.instance == null || !Access.Ready) return;
        if (!ReferenceEquals(me, player))
        {
            player = me;
            if (me.GetPlayerID() != playerId)
            {
                // Another character. The same one again after dying was told already.
                playerId = me.GetPlayerID();
                seen.Clear();
                next = Time.time + FirstLook;
                return;
            }
        }

        foreach (Seen s in seen) s.Kept = false;
        foreach (MapAreas.Base b in MapAreas.Bases(me))
        {
            Seen? s = Find(b.At);
            if (s == null) seen.Add(s = new Seen { At = b.At });
            s.Tier = b.Tier;
            s.Kept = true;
        }

        seen.RemoveAll(s => !s.Kept); // gone, or no access any more
        long now = Wishes.Now;
        foreach (Seen s in seen)
        {
            if (!Tiers.Has(s.Tier, 2)) continue;
            if (Loaded(s.At) is { } totem)
            {
                Take(s, totem.NView.GetZDO());
                if (!CalledRaid.Running(totem)) Say(s, now);
                continue;
            }

            if (s.Wish > 0L && (!Due(s, now) || !Notes.Shows(true))) continue;
            if (Time.time < s.NextAsk) continue;
            s.NextAsk = Time.time + s.Gap;
            s.Gap = Mathf.Min(AskSeldom, s.Gap * 2f); // a server without the mod never answers, nor one where the base is gone
            ZRoutedRpc.instance.InvokeRoutedRPC(AskRpc, s.At); // goes to the server, often ourselves
        }
    }

    private static bool Due(Seen s, long now) => Wishes.Current(s.Wish, now) is var at && Wishes.IsOpen(at, now) && s.Told != at;

    private static void Say(Seen s, long now)
    {
        if (s.Wish <= 0L || !Due(s, now)) return;
        long at = Wishes.Current(s.Wish, now);
        int kind = Wishes.Kind(at, s.Item, s.Tier, s.At);
        if (kind == Wishes.None) return;
        s.Told = at;
        string who = s.Name.Length > 0 ? s.Name : seen.Count > 1 ? $"{Text.T("piece_name")} ({AllBases.Place(s.At)})" : Text.T("piece_name");
        string what = kind == Wishes.Raid || Tiers.ItemFor(s.Item) is not { } item ? Text.T("call_raid") : s.Amount + " " + Text.Item(item);
        Notes.Warn(Text.T("call_new", who) + "\n" + what + "  ·  " + Text.T("wish_left", Wishes.MinutesLeft(at, now)));
    }

    // ---------------------------------------------------------------- between PCs

    /// <summary>On the server. Only for somebody who knows to the metre where the base is, so nobody can search for bases with it.</summary>
    private static void Asked(long sender, Vector3 at)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null) return;
        around.Clear();
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(at), new SimulationDistance(1, 0, true), around);
        foreach (ZDO zdo in around)
        {
            if (zdo.GetPrefab() != PrefabHash || (zdo.GetPosition() - at).sqrMagnitude >= 1f) continue;
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, TellRpc, Pack(zdo, true));
            break;
        }

        around.Clear();
    }

    /// <summary>From the PC that runs an Overseer to everybody: something about its next request changed.</summary>
    internal static void Share(OverseerTotem totem)
    {
        if (ZRoutedRpc.instance != null && totem.Valid) ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, TellRpc, Pack(totem.NView.GetZDO(), false));
    }

    private static ZPackage Pack(ZDO zdo, bool answer)
    {
        var pkg = new ZPackage();
        pkg.Write(zdo.GetPosition());
        pkg.Write(answer);
        pkg.Write(Wishes.Stored(zdo));
        pkg.Write(Requests.Item(zdo));
        pkg.Write(Requests.Amount(zdo));
        pkg.Write(OverseerTotem.NameOf(zdo));
        return pkg;
    }

    private static void Told(long sender, ZPackage pkg)
    {
        if (Find(pkg.ReadVector3()) is not { } s) return; // a base this character doesn't know
        bool answer = pkg.ReadBool();
        s.Wish = pkg.ReadLong();
        s.Item = pkg.ReadString();
        s.Amount = pkg.ReadInt();
        s.Name = BaseLog.Clean(pkg.ReadString(), MinionNames.Longest);
        s.Gap = AskAgain;
        if (answer) Say(s, Wishes.Now); // only what the server just confirmed: it may be done, or the base gone
    }

    private static void Take(Seen s, ZDO zdo)
    {
        s.Wish = Wishes.Stored(zdo);
        s.Item = Requests.Item(zdo);
        s.Amount = Requests.Amount(zdo);
        s.Name = OverseerTotem.NameOf(zdo);
    }

    private static Seen? Find(Vector3 at)
    {
        foreach (Seen s in seen) if ((s.At - at).sqrMagnitude < 1f) return s;
        return null;
    }

    private static OverseerTotem? Loaded(Vector3 at)
    {
        foreach (OverseerTotem t in Registry.Totems) if (t != null && t.Valid && (t.transform.position - at).sqrMagnitude < 1f) return t;
        return null;
    }
}
