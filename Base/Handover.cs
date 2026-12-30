using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Who may change what. In multiplayer every object is run by one PC, and only that PC knows what is in it right now.
/// Taking an object over without asking (the game's ClaimOwnership) works on a copy that can be a moment old, and that is
/// how items get lost or doubled. So Overseer only changes what this PC runs, and asks the PC that runs the rest to hand
/// it over: chests through the game's own request to open one, which every player answers, and everything else through
/// Overseer's own request. Until it is ours nothing happens to it; the job comes round again. In single player everything
/// is ours, and all this costs is one comparison.
/// </summary>
internal static class Handover
{
    private const string HelloRpc = "Overseer_Hello", GiveRpc = "Overseer_HandOver";
    private const int Protocol = 1; // raise when old and new versions can't hand things over to each other
    private const float AskAgain = 4f; // seconds before the same thing is asked for again
    private const float AnswerTime = 5f;

    private static ZRoutedRpc? known;
    private static float helloAt;
    private static readonly HashSet<long> modded = new(); // the players who run Overseer too
    private static readonly Dictionary<ZDOID, float> asked = new();
    private static readonly HashSet<ZDOID> opening = new(); // chests asked for, whose answer isn't for the player
    private static readonly Dictionary<ZDOID, float> wanted = new(); // chests the player just asked to open
    private static readonly Dictionary<ZDOID, float> coming = new(); // machines asked for, not chests
    private static readonly Dictionary<ZDOID, (long to, float until)> given = new();

    /// <summary>Goes up with every request, so a caller can tell whether something is on its way.</summary>
    internal static int Requests { get; private set; }

    // ---------------------------------------------------------------- is it ours?

    /// <summary>Somebody has it open, here or on their own PC, or it is about to go out of range.</summary>
    internal static bool Unavailable(Container c) =>
        c.IsInUse() || (!c.m_nview.IsOwner() && c.m_nview.GetZDO().GetInt(ZDOVars.s_inUse) == 1) || AtEdge(c.transform.position);

    private const float EdgeMargin = 8f; // metres the player may run before the server's news gets here
    private static int edgeFrame = -1;
    private static readonly List<Vector2s> edgeZones = new(4); // empty on the server and in single player

    /// <summary>
    /// Near the edge of what this PC has loaded the server may be giving things to somebody else already, and we hear of
    /// it a moment later. The loaded area goes by zones and jumps when the player crosses into the next one, so close to
    /// that line a thing has to be loaded on both sides of it.
    /// </summary>
    private static bool AtEdge(Vector3 at)
    {
        if (edgeFrame != Time.frameCount)
        {
            edgeFrame = Time.frameCount;
            edgeZones.Clear();
            if (!ZNet.instance.IsServer())
            {
                Vector3 from = ZNet.instance.GetReferencePosition();
                for (int i = 0; i < 4; i++)
                {
                    Vector2s zone = ZoneSystem.GetZone(from + new Vector3((i & 1) == 0 ? -EdgeMargin : EdgeMargin, 0f, (i & 2) == 0 ? -EdgeMargin : EdgeMargin));
                    if (!edgeZones.Contains(zone)) edgeZones.Add(zone);
                }
            }
        }

        for (int i = 0; i < edgeZones.Count; i++)
        {
            if (!ZNetScene.InActiveArea(at, edgeZones[i])) return true;
        }

        return false;
    }

    /// <summary>This PC may change the chest now, and its contents are up to date. If not, asks for it.</summary>
    internal static bool Ours(Container? c)
    {
        if (c == null || !c.m_nview.Live() || Unavailable(c)) return false;
        if (!c.m_nview.IsOwner())
        {
            Ask(c.m_nview, c);
            return false;
        }

        c.Load(); // what the last owner put in; nothing when it hasn't changed
        return c.GetInventory() != null;
    }

    /// <summary>This PC may change it now. If not, asks for it.</summary>
    internal static bool Ours(ZNetView? v)
    {
        if (v == null || !v.IsValid() || AtEdge(v.transform.position)) return false;
        if (v.IsOwner()) return true;
        Ask(v, null);
        return false;
    }

    /// <summary>The same for any chest or machine.</summary>
    internal static bool Ours(Component? c) => c != null && (c is Container box ? Ours(box) : Ours(c.GetComponent<ZNetView>()));

    private static void Ask(ZNetView v, Container? chest)
    {
        ZDO zdo = v.GetZDO();
        long owner = zdo.GetOwner();
        // Without an owner the server gives it to somebody within two seconds.
        if (owner == 0L || (chest == null && !modded.Contains(owner))) return;
        float now = Time.time;
        ZDOID id = zdo.m_uid;
        if (asked.TryGetValue(id, out float at) && now < at) return;
        if (chest != null && wanted.TryGetValue(id, out float opens) && now < opens) return; // the player goes first
        if (asked.Count > 256) asked.Clear();
        asked[id] = now + AskAgain;
        Requests++;
        if (chest != null)
        {
            if (opening.Count > 256) opening.Clear();
            opening.Add(id);
            BaseLog.Asked(chest);
            v.InvokeRPC(owner, "RPC_RequestOpen", Game.instance.GetPlayerProfile().GetPlayerID());
        }
        else
        {
            if (coming.Count > 256) coming.Clear();
            coming[id] = now + AnswerTime;
            given.Remove(id); // it is coming back: messages for it wait here
            ZRoutedRpc.instance.InvokeRoutedRPC(owner, GiveRpc, id);
        }
    }

    /// <summary>An answer to our own request for a chest: it must not open on the player's screen.</summary>
    internal static bool Swallow(Container c) =>
        opening.Count > 0 && c.m_nview.Live() && opening.Remove(c.m_nview.GetZDO().m_uid);

    /// <summary>The player opens this chest: the next answer is for them, and nothing else asks for it meanwhile.</summary>
    internal static void PlayerOpens(Container c)
    {
        if (!c.m_nview.Live()) return;
        ZDOID id = c.m_nview.GetZDO().m_uid;
        opening.Remove(id);
        if (c.m_nview.IsOwner()) return; // opens at once
        if (wanted.Count > 64) wanted.Clear();
        wanted[id] = Time.time + 2f;
    }

    // ---------------------------------------------------------------- giving

    /// <summary>Another player's Overseer asks for something this PC runs.</summary>
    private static void Give(long sender, ZDOID id)
    {
        ZDO? zdo = ZDOMan.instance.GetZDO(id);
        if (zdo == null || !zdo.IsOwner() || sender == 0L || sender == ZDOMan.GetSessionID()) return;
        GameObject? go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(id) : null;
        if (go == null || !MayGive(go)) return;
        ZDOMan.instance.ForceSendZDO(sender, id);
        zdo.SetOwner(sender);
        if (given.Count > 256) given.Clear();
        coming.Remove(id);
        given[id] = (sender, Time.time + AnswerTime);
    }

    private static bool MayGive(GameObject go)
    {
        if (go.GetComponent<Character>() != null || go.GetComponentInChildren<Container>(true) != null || go.GetComponent<Ship>() != null ||
            go.GetComponent<Vagon>() != null)
        {
            return false; // chests have the game's own request
        }

        if (go.GetComponent<Smelter>() is { } smelter && CatchUp.Holds(smelter)) return false; // still working off its time away
        // Mead that was tapped but hasn't come out yet only exists on this PC.
        return go.GetComponent<Fermenter>() is not { } fermenter || !fermenter.IsInvoking(nameof(Fermenter.DelayedTap));
    }

    // ---------------------------------------------------------------- messages that cross a hand-over

    // A player who doesn't know yet that a machine changed hands sends their ore or fuel to the PC that ran it before.
    // The game drops such a message, item and all, and a few of its machines even act on it although they no longer may
    // (a beehive would give its honey twice). So the old PC passes it on, and the new one keeps it until the machine is its.
    private static readonly List<(ZNetView view, ZRoutedRpc.RoutedRPCData data, float until)> held = new();

    // Meant for one player, not for whoever runs the cooking station.
    private static readonly int CrafterStat = "RPC_SetCrafterStat".GetStableHashCode();

    /// <summary>True when this message was passed on or kept, and must not be handled now.</summary>
    internal static bool Redirect(ZNetView view, ZRoutedRpc.RoutedRPCData data)
    {
        if ((given.Count == 0 && coming.Count == 0) || data.m_targetPeerID != ZDOMan.GetSessionID() || !view.IsValid() || view.IsOwner() ||
            data.m_methodHash == CrafterStat) return false;
        ZDOID id = view.GetZDO().m_uid;
        if (given.TryGetValue(id, out (long to, float until) g) && Time.time < g.until)
        {
            ZRoutedRpc.RoutedRPCData on = Copy(data);
            on.m_targetPeerID = g.to;
            ZRoutedRpc.instance.RouteRPC(on);
            return true;
        }

        if (!coming.TryGetValue(id, out float until) || Time.time >= until) return false;
        held.Add((view, Copy(data), Time.time + AnswerTime));
        return true;
    }

    private static ZRoutedRpc.RoutedRPCData Copy(ZRoutedRpc.RoutedRPCData data) => new()
    {
        m_msgID = data.m_msgID, m_senderPeerID = data.m_senderPeerID, m_targetPeerID = data.m_targetPeerID, m_targetZDO = data.m_targetZDO,
        m_methodHash = data.m_methodHash, m_parameters = new ZPackage(data.m_parameters.GetArray())
    };

    private static void Deliver()
    {
        for (int i = 0; i < held.Count; i++)
        {
            (ZNetView view, ZRoutedRpc.RoutedRPCData data, float until) = held[i];
            bool there = view.Live();
            bool ours = there && view!.IsOwner();
            if (there && !ours && Time.time < until) continue;
            held.RemoveAt(i--);
            if (ours)
            {
                view!.HandleRoutedRPC(data);
            }
            else if (there && view!.GetZDO().GetOwner() is var owner && owner != 0L)
            {
                data.m_targetPeerID = owner; // it never came: whoever runs it now
                ZRoutedRpc.instance.RouteRPC(data);
            }
        }
    }

    // ---------------------------------------------------------------- waiting for it

    private sealed class Wait
    {
        public Component On = null!;
        public Action Then = null!, Failed = null!;
        public float Until;
    }

    private static readonly List<Wait> waits = new();

    /// <summary>Does this as soon as the thing is ours, which is usually at once. One at a time for each thing.</summary>
    internal static void When(Component on, Action then, Action failed)
    {
        if (waits.Exists(w => w.On == on))
        {
            failed(); // still waiting for it: say so rather than ignore the key
            return;
        }

        if (Ours(on)) then();
        else waits.Add(new Wait { On = on, Then = then, Failed = failed, Until = Time.time + AnswerTime });
    }

    /// <summary>Per frame. Almost always two comparisons and a time check.</summary>
    public static void Tick()
    {
        if (known != ZRoutedRpc.instance) Meet();
        if (held.Count > 0) Deliver();
        for (int i = waits.Count - 1; i >= 0; i--)
        {
            Wait w = waits[i];
            bool ours = Ours(w.On);
            if (!ours && w.On != null && Time.time < w.Until) continue;
            waits.RemoveAt(i);
            if (ours) w.Then();
            else if (w.On != null) w.Failed();
        }

        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 5f;
            Adopt();
            Forget();
        }
    }

    private static readonly List<ZDOID> old = new();

    /// <summary>Lets go of finished hand-overs, so messages aren't looked at any longer than needed.</summary>
    private static void Forget()
    {
        foreach (KeyValuePair<ZDOID, (long to, float until)> kv in given) if (Time.time >= kv.Value.until) old.Add(kv.Key);
        foreach (ZDOID id in old) given.Remove(id);
        old.Clear();
        foreach (KeyValuePair<ZDOID, float> kv in coming) if (Time.time >= kv.Value) old.Add(kv.Key);
        foreach (ZDOID id in old) coming.Remove(id);
        old.Clear();
    }

    // ---------------------------------------------------------------- who has the mod

    /// <summary>A new world: tells the others that this PC runs Overseer, and hears it from them.</summary>
    private static void Meet()
    {
        known = ZRoutedRpc.instance;
        modded.Clear();
        asked.Clear();
        opening.Clear();
        wanted.Clear();
        coming.Clear();
        given.Clear();
        held.Clear();
        waits.Clear();
        BaseLog.Reset();
        if (known == null) return;
        known.Register<int, bool>(HelloRpc, Hello);
        known.Register<ZDOID>(GiveRpc, Give);
        Links.Membership.Meet(known);
        helloAt = Time.time;
        known.InvokeRoutedRPC(ZRoutedRpc.Everybody, HelloRpc, Protocol, true);
    }

    private static void Hello(long sender, int protocol, bool answer)
    {
        if (protocol != Protocol || sender == ZDOMan.GetSessionID()) return;
        modded.Add(sender);
        Links.Membership.Greet(sender);
        if (answer) ZRoutedRpc.instance.InvokeRoutedRPC(sender, HelloRpc, Protocol, false);
    }

    private static float nextLook;

    /// <summary>
    /// An Overseer run by the PC of a player without the mod does nothing. Nothing on their side ever changes it, so one
    /// player with the mod takes it over: the one with the lowest id nearby, so that two never do it at once.
    /// </summary>
    private static void Adopt()
    {
        if (Registry.Totems.Count == 0 || Time.time < helloAt + 10f) return;
        long me = ZDOMan.GetSessionID();
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t == null || !t.Valid || t.NView.IsOwner()) continue;
            long owner = t.NView.GetZDO().GetOwner();
            if (owner == 0L || modded.Contains(owner) || !Near(Player.m_localPlayer, t)) continue;
            bool first = true;
            foreach (Player p in Player.s_players)
            {
                if (p == null || !p.m_nview.Live() || !Near(p, t)) continue;
                long id = p.m_nview.GetZDO().GetOwner();
                if (id < me && modded.Contains(id)) first = false;
            }

            if (first) t.NView.ClaimOwnership();
        }
    }

    private static bool Near(Player? p, OverseerTotem t) => p != null && (p.transform.position - t.transform.position).sqrMagnitude < 64f * 64f;

    // ---------------------------------------------------------------- moving items

    /// <summary>
    /// Sends this first, with the next packet: two things that changed together also travel together, so a lost
    /// connection has next to no chance of coming in between.
    /// </summary>
    internal static void SendSoon(ZNetView? v)
    {
        if (v != null && v.IsValid() && ZNet.instance != null && !ZNet.instance.IsServer()) ZDOMan.instance.ForceSendZDO(v.GetZDO().m_uid);
    }

    /// <summary>
    /// Puts this into a chest that is ours and returns how many went in. The game's own call can put in a part and still
    /// report a failure. What is left stays in the item's stack; the item itself belongs to the chest afterwards if any
    /// of it took a new slot, so never pass one that lies somewhere else.
    /// </summary>
    internal static int Put(Container c, ItemDrop.ItemData item)
    {
        int count = item.m_stack;
        int went = c.GetInventory().AddItem(item) ? count : count - item.m_stack;
        if (went > 0)
        {
            BaseLog.Moved(c, item.m_shared.m_name, went);
            SendSoon(c.m_nview);
        }

        return went;
    }

    /// <summary>Moves this many of one stack between two chests that are ours. Returns how many went.</summary>
    internal static int Move(Container from, Container to, ItemDrop.ItemData stack, int count)
    {
        count = Mathf.Min(count, stack.m_stack);
        if (count <= 0 || from == to) return 0;
        ItemDrop.ItemData part = stack.Clone();
        part.m_stack = count;
        // Out first, and only what really came out goes in.
        if (!from.GetInventory().RemoveItem(stack, count)) return 0;
        BaseLog.Moved(from, stack.m_shared.m_name, -count);
        int went = Put(to, part);
        if (went < count)
        {
            part.m_stack = count - went;
            Put(from, part);
        }

        SendSoon(from.m_nview);
        return went;
    }
}

/// <summary>The answer to a request for a chest that a minion needs is not the player opening it.</summary>
[HarmonyPatch(typeof(Container), nameof(Container.RPC_OpenResponse))]
internal static class ChestHandedOver
{
    private static bool Prefix(Container __instance) => !Handover.Swallow(__instance);
}

[HarmonyPatch(typeof(Container), nameof(Container.Interact))]
internal static class ChestAskedByPlayer
{
    private static void Prefix(Container __instance, bool hold)
    {
        if (!hold) Handover.PlayerOpens(__instance);
    }
}

/// <summary>Messages for a machine that is just changing hands. One look at two counts unless something was handed over in the last seconds.</summary>
[HarmonyPatch(typeof(ZNetView), nameof(ZNetView.HandleRoutedRPC))]
internal static class MessageCrossesHandover
{
    private static bool Prefix(ZNetView __instance, ZRoutedRpc.RoutedRPCData __0) => !Handover.Redirect(__instance, __0);
}
