using System.Collections.Generic;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Whose things an Overseer may use. Wards and private chests count for the Overseer and its minions as they do for
/// players, so nobody gets at something through an Overseer that they couldn't take by hand:
/// <list type="bullet">
/// <item>It only touches what the player who built it has access to, and what is covered by a ward it stands in itself.</item>
/// <item>Things from under a ward only go where nobody gets at them who couldn't before.</item>
/// <item>Private chests are never touched.</item>
/// </list>
/// Without a ward around all this is one comparison.
/// </summary>
internal static class Access
{
    /// <summary>Who has access to a place: everybody, or the players on the wards that cover it.</summary>
    internal sealed class Guard
    {
        public static readonly Guard Open = new(null);
        private readonly HashSet<long>? who; // who has access for certain
        private readonly HashSet<long>? may; // and everybody who might

        public Guard(HashSet<long>? who, HashSet<long>? may = null)
        {
            this.who = who;
            this.may = may ?? who;
        }

        /// <summary>No ward covers it.</summary>
        public bool Free => who == null;

        public bool Lets(long player) => who == null || who.Contains(player);

        public bool LetsAll(HashSet<long> players) => who == null || (players.Count > 0 && players.IsSubsetOf(who));

        /// <summary>Everybody with access here has access there too, so what lies there may be brought here.</summary>
        public bool Within(Guard there) => there.who == null || ReferenceEquals(this, there) || (may != null && may.IsSubsetOf(there.who));
    }

    /// <summary>Where items are going to.</summary>
    internal readonly struct Dest
    {
        private readonly Guard? guard; // null: used up there, so nobody can take it out again
        private readonly long builder;

        private Dest(Guard guard, long builder)
        {
            this.guard = guard;
            this.builder = builder;
        }

        /// <summary>Eaten, planted, or put in by the player who asked for it.</summary>
        public static readonly Dest UsedUp = default;

        /// <summary>Into a chest, where whoever can open it can take it out.</summary>
        public static Dest Chest(Container c) => new(GuardAt(c.transform.position), 0L);

        /// <summary>Into a machine. One outside the ward is fine when somebody with access to the ward built it.</summary>
        public static Dest Machine(Component c) => new(GuardAt(c.transform.position), c.GetComponentInParent<Piece>() is { } piece ? piece.GetCreator() : 0L);

        /// <summary>Things that lie under this guard may be brought here.</summary>
        public bool Takes(Guard from) => from.Free || guard == null || guard.Within(from) || (builder != 0L && from.Lets(builder));
    }

    // ---------------------------------------------------------------- the wards around

    private const float LookSeconds = 1f;
    private const int Loading = 15; // more new objects than this in a second: an area is still being loaded
    private const float Settle = 2f;

    /// <summary>What a ward covers and for whom.</summary>
    private readonly struct Cover
    {
        public readonly Vector3 At;
        public readonly float R2;
        public readonly HashSet<long>? Who; // null: a WardIsLove ward that lets everybody in
        public readonly bool Love; // one of WardIsLove's
        public readonly bool OpenChests; // and everybody may use the chests

        public Cover(Vector3 at, float radius, HashSet<long>? who, bool love = false, bool openChests = false)
        {
            At = at;
            R2 = radius * radius;
            Who = who;
            Love = love;
            OpenChests = openChests;
        }

        public bool Over(Vector3 point)
        {
            float dx = point.x - At.x, dz = point.z - At.z;
            return dx * dx + dz * dz < R2;
        }
    }

    private const long Anybody = long.MinValue; // an id no player has: on no ward, so things don't go where anybody gets at them

    private static readonly List<Cover> wards = new();
    private static readonly Dictionary<ulong, Guard> guards = new(); // by which wards cover it
    private static int signature;
    private static int lastObjects;
    private static float nextLook, busyUntil;

    /// <summary>Goes up when a ward is built, removed, switched or gets other players.</summary>
    internal static int Version { get; private set; }

    /// <summary>
    /// False while an area is still being loaded. A chest can be there before the ward that protects it, so nothing is
    /// taken from any until things have settled. Nor when WardIsLove is there but can't be asked.
    /// </summary>
    internal static bool Ready => Time.time >= busyUntil && !WardIsLove.Broken;

    internal static void ChestLoaded() => busyUntil = Mathf.Max(busyUntil, Time.time + Settle);

    /// <summary>Per frame: a time check, and once a second a look at the few wards that are loaded.</summary>
    public static void Tick()
    {
        if (Time.time < nextLook || ZNetScene.instance == null) return;
        nextLook = Time.time + LookSeconds;
        int objects = ZNetScene.instance.m_instances.Count;
        if (objects - lastObjects > Loading) busyUntil = Mathf.Max(busyUntil, Time.time + Settle);
        lastObjects = objects;

        // The builder's PC writes its player's name on the Overseer, for the report: the game only keeps the number.
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem != null) totem.SignBuilder();
        }

        // A ward's data revision goes up with every change to it, so unchanged ones aren't read again.
        int now = 17;
        foreach (PrivateArea area in PrivateArea.m_allAreas)
        {
            if (!Valid(area)) continue;
            ZDO zdo = area.m_nview.GetZDO();
            now = unchecked((now * 31 + zdo.m_uid.GetHashCode()) * 31 + (int)zdo.DataRevision);
        }

        now = WardIsLove.Look(now);
        if (now == signature) return;
        signature = now;
        Version++;
        wards.Clear();
        guards.Clear();
        foreach (PrivateArea area in PrivateArea.m_allAreas)
        {
            if (!Valid(area) || !area.IsEnabled()) continue;
            var who = new HashSet<long> { area.m_piece.GetCreator() };
            foreach (KeyValuePair<long, string> player in area.GetPermittedPlayers()) who.Add(player.Key);
            who.Remove(0L);
            wards.Add(new Cover(area.transform.position, area.m_radius, who));
        }

        foreach (WardIsLove.Ward ward in WardIsLove.Wards)
        {
            if (ward.Valid && ward.On) wards.Add(new Cover(ward.Body.transform.position, ward.Radius, ward.Who(), true, ward.OpenChests));
        }
    }

    private static bool Valid(PrivateArea area) => area != null && area.m_nview.Live() && area.m_piece != null;

    /// <summary>
    /// Who has access here. As in the game, one ward that lets you in is enough where several overlap. Of WardIsLove's all
    /// have to: which one it asks depends on the order they were loaded in.
    /// </summary>
    internal static Guard GuardAt(Vector3 point)
    {
        if (wards.Count == 0) return Guard.Open;
        ulong key = 0;
        int covering = 0;
        for (int i = 0; i < wards.Count; i++)
        {
            if (!wards[i].Over(point)) continue;
            covering++;
            if (i < 64) key |= 1UL << i;
        }

        if (covering == 0) return Guard.Open;
        bool known = wards.Count <= 64;
        if (known && guards.TryGetValue(key, out Guard? guard)) return guard;
        guard = Read(point);
        if (known) guards[key] = guard;
        return guard;
    }

    private static Guard Read(Vector3 point)
    {
        HashSet<long>? game = null; // on any of the game's own wards
        HashSet<long>? all = null, any = null; // on all, and on any, of WardIsLove's
        bool anybody = false;
        foreach (Cover ward in wards)
        {
            if (!ward.Over(point)) continue;
            if (!ward.Love)
            {
                (game ??= new HashSet<long>()).UnionWith(ward.Who!);
                continue;
            }

            anybody |= ward.OpenChests || ward.Who == null;
            if (ward.Who == null) continue;
            if (all == null)
            {
                all = new HashSet<long>(ward.Who);
                any = new HashSet<long>(ward.Who);
            }
            else
            {
                all.IntersectWith(ward.Who);
                any!.UnionWith(ward.Who);
            }
        }

        if (all == null || any == null) return game == null ? Guard.Open : new Guard(game);
        if (game == null)
        {
            if (anybody) any.Add(Anybody);
            return new Guard(all, any);
        }

        // Both kinds: each has to let you in.
        all.IntersectWith(game);
        if (anybody) any = game;
        else any.IntersectWith(game);
        return new Guard(all, any);
    }

    // ---------------------------------------------------------------- the Overseer

    /// <summary>The Overseer may work here.</summary>
    internal static bool May(OverseerTotem totem, Vector3 point) => wards.Count == 0 || May(totem, GuardAt(point));

    private static bool May(OverseerTotem totem, Guard guard)
    {
        if (guard.Free) return true;
        long builder = totem.Builder;
        if (builder != 0L && guard.Lets(builder)) return true;

        // Everybody on a ward it stands in has access there: it works for all of them.
        Vector3 at = totem.transform.position;
        foreach (Cover ward in wards)
        {
            if (ward.Who != null && ward.Over(at) && guard.LetsAll(ward.Who)) return true;
        }

        return false;
    }

    /// <summary>The Overseer may take from and put into this chest.</summary>
    internal static bool Chest(OverseerTotem totem, Container c) => Rules.Chest(c) && Shared(c) && May(totem, c.transform.position);

    /// <summary>What players do with this chest may be written in the base log: it is shared, and the Overseer may work there.</summary>
    internal static bool Shows(OverseerTotem totem, Container c) => Shared(c) && May(totem, c.transform.position);

    /// <summary>Not a private chest, which only the player who built it can open.</summary>
    private static bool Shared(Container c) => c.m_privacy == Container.PrivacySetting.Public;

    /// <summary>What lies in the one chest may be put into the other.</summary>
    internal static bool Flows(Container from, Container to) =>
        wards.Count == 0 || GuardAt(to.transform.position).Within(GuardAt(from.transform.position));

    /// <summary>A ward that covers part of a base, for the report.</summary>
    internal sealed class Ward
    {
        public Component Area = null!;
        public ZDOID Id;
        public string Owner = "";
        public readonly List<string> People = new(); // the owner first
        public bool Usable; // the Overseer may use what it covers
        public bool Around; // the Overseer stands in it
        public bool Builder; // whoever built the Overseer is on it
    }

    /// <summary>The wards that are on and reach into this base. Goes over the loaded wards: only for the report.</summary>
    internal static List<Ward> Wards(OverseerTotem totem)
    {
        var list = new List<Ward>();
        Vector3 centre = totem.transform.position;
        long builder = totem.Builder;
        foreach (PrivateArea area in PrivateArea.m_allAreas)
        {
            if (!Valid(area) || !area.IsEnabled() || area.m_piece.GetCreator() == 0L) continue;
            ZDO zdo = area.m_nview.GetZDO();
            var who = new HashSet<long> { area.m_piece.GetCreator() };
            Add(area, zdo.m_uid, area.m_radius, zdo.GetString(ZDOVars.s_creatorName, ""), who, area.GetPermittedPlayers());
        }

        foreach (WardIsLove.Ward love in WardIsLove.Wards)
        {
            // One that lets everybody in keeps nobody out.
            if (!love.Valid || !love.On || love.Owner == 0L || love.Who() is not { } who) continue;
            List<KeyValuePair<long, string>> listed = new(love.Listed());
            listed.RemoveAll(player => !who.Contains(player.Key)); // it is set to its owner only
            Add(love.Body, love.View!.GetZDO().m_uid, love.Radius, love.OwnerName, who, listed);
        }

        return list;

        void Add(Component area, ZDOID id, float radius, string owner, HashSet<long> who, List<KeyValuePair<long, string>> listed)
        {
            Vector3 at = area.transform.position;
            float dx = at.x - centre.x, dz = at.z - centre.z, d2 = dx * dx + dz * dz, reach = totem.Radius + radius;
            if (d2 >= reach * reach) return;
            var ward = new Ward { Area = area, Id = id, Owner = Name(owner), Around = d2 < radius * radius };
            ward.People.Add(ward.Owner);
            var named = new HashSet<long> { area.GetComponent<Piece>().GetCreator() };
            foreach (KeyValuePair<long, string> player in listed)
            {
                who.Add(player.Key);
                if (named.Add(player.Key)) ward.People.Add(Name(player.Value));
            }

            ward.Builder = builder != 0L && who.Contains(builder);
            ward.Usable = May(totem, new Guard(who));
            list.Add(ward);
        }
    }

    /// <summary>Names come from other players: nothing in them may work as markup in the report.</summary>
    private static string Name(string name)
    {
        name = name.Replace("<", "").Replace(">", "").Trim();
        return name.Length > 0 ? name : "?";
    }

    /// <summary>The name of the player who built this Overseer, "" when it isn't known.</summary>
    internal static string BuilderName(OverseerTotem totem)
    {
        long builder = totem.Builder;
        if (builder == 0L) return "";
        string name = totem.SignedBy;
        if (name.Length == 0 && Player.GetPlayer(builder) is { } player && player != null) name = player.GetPlayerName();
        foreach (PrivateArea area in PrivateArea.m_allAreas)
        {
            if (name.Length > 0) break;
            if (!Valid(area)) continue;
            if (area.m_piece.GetCreator() == builder) name = area.m_nview.GetZDO().GetString(ZDOVars.s_creatorName, "");
            foreach (KeyValuePair<long, string> on in area.GetPermittedPlayers()) if (on.Key == builder) name = on.Value;
        }

        foreach (WardIsLove.Ward ward in WardIsLove.Wards)
        {
            if (name.Length > 0) break;
            if (!ward.Valid) continue;
            if (ward.Owner == builder) name = ward.OwnerName;
            foreach (KeyValuePair<long, string> on in ward.Listed()) if (on.Key == builder) name = on.Value;
        }

        return name.Length > 0 ? Name(name) : "";
    }

    // ---------------------------------------------------------------- players

    /// <summary>The game's own check for the local player, with WardIsLove's wards. The ward flashes when it keeps them out.</summary>
    internal static bool Check(Vector3 point, bool flash = true) =>
        PrivateArea.CheckAccess(point, 0f, flash) && WardIsLove.CheckAccess(point, flash);

    /// <summary>The local player has access here.</summary>
    internal static bool Mine(Vector3 point) => wards.Count == 0 || (Player.m_localPlayer != null && GuardAt(point).Lets(Player.m_localPlayer.GetPlayerID()));

    /// <summary>The local player could open this chest, so may see what is in it.</summary>
    internal static bool Mine(Container c) =>
        Mine(c.transform.position) && MayOpen(c);

    /// <summary>Not somebody else's private chest.</summary>
    internal static bool MayOpen(Container c) =>
        Shared(c) || (Player.m_localPlayer != null && c.m_piece != null && c.CheckAccess(Player.m_localPlayer.GetPlayerID()));

    /// <summary>Somebody near this place has no access to it.</summary>
    internal static bool StrangerNear(Vector3 point, float range)
    {
        Guard guard = GuardAt(point);
        if (guard.Free) return false;
        foreach (Player p in Player.s_players)
        {
            if (p != null && (p.transform.position - point).sqrMagnitude < range * range && !guard.Lets(p.GetPlayerID())) return true;
        }

        return false;
    }

    /// <summary>The player whose PC sent this has access here. The report's own buttons check it too, before sending.</summary>
    internal static bool Sender(long sender, Vector3 point)
    {
        Guard guard = GuardAt(point);
        if (guard.Free || sender == ZDOMan.GetSessionID()) return true;
        foreach (Player p in Player.s_players)
        {
            if (p != null && p.m_nview.Live() && p.m_nview.GetZDO().GetOwner() == sender) return guard.Lets(p.GetPlayerID());
        }

        return false;
    }
}
