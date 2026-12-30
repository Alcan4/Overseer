using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Links;

/// <summary>
/// WardIsLove's wards, which are no PrivateAreas, so the game's own ward check doesn't know them. Found by reflection once,
/// read through delegates after that. Without WardIsLove all this is one comparison a second.
/// </summary>
internal static class WardIsLove
{
    internal const string Guid = "Azumatt.WardIsLove";

    // Its access modes, as kept on the ward. 0 is the owner and the players on it.
    private const int OwnerOnly = 1, Everyone = 2, Group = 3, Guild = 4;
    private static readonly int AccessMode = "accessMode".GetStableHashCode();

    // The platform account of the ward's owner.
    private const string OwnerAccount = "steamID";

    /// <summary>Stands for those a ward's group or guild lets in and nobody here knows of. No player has such an id.</summary>
    private const long Members = long.MinValue + 1L;

    internal sealed class Ward
    {
        public readonly Component Body;
        public readonly ZNetView? View;
        private readonly Piece? piece;
        private readonly Func<bool> on;
        private readonly Func<bool>? openChests;
        private readonly Func<long, bool>? permitted;

        public Ward(Component body)
        {
            Body = body;
            View = body.GetComponentInParent<ZNetView>();
            piece = body.GetComponent<Piece>();
            on = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), body, isEnabled!);
            if (chestInteractOn != null) openChests = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), body, chestInteractOn);
            object? manager = permissions?.GetValue(body);
            if (manager != null && isPermitted != null) permitted = (Func<long, bool>)Delegate.CreateDelegate(typeof(Func<long, bool>), manager, isPermitted);
        }

        public bool Valid => Body != null && View != null && View.IsValid() && piece != null;

        /// <summary>Switched on and not run out.</summary>
        public bool On => on();

        public float Radius => radius!(Body);
        public long Owner => piece!.GetCreator();
        public string OwnerName => View!.GetZDO().GetString(ZDOVars.s_creatorName, "");

        /// <summary>Its owner lets everybody at the chests.</summary>
        public bool OpenChests => openChests != null && openChests();

        /// <summary>WardIsLove lets the player on this PC in: listed, in the owner's group or guild, or an admin where that counts.</summary>
        public bool LetsMe => permitted != null && Player.m_localPlayer != null && permitted(Player.m_localPlayer.GetPlayerID());

        /// <summary>The players on it besides the owner. Kept the way the game's own ward does.</summary>
        public IEnumerable<KeyValuePair<long, string>> Listed()
        {
            ZDO zdo = View!.GetZDO();
            int count = zdo.GetInt(ZDOVars.s_permitted);
            for (int i = 0; i < count; i++)
            {
                long id = zdo.GetLong("pu_id" + i, 0L);
                if (id != 0L) yield return new KeyValuePair<long, string>(id, zdo.GetString("pu_name" + i, ""));
            }
        }

        /// <summary>It lets in a whole group or guild.</summary>
        public bool ByMembers => View!.GetZDO().GetInt(AccessMode) is Group or Guild;

        /// <summary>
        /// Who it lets in, null for everybody. Of a group or guild: those players around and builders of Overseers who are
        /// known to be in it, see <see cref="Membership"/>.
        /// </summary>
        public HashSet<long>? Who()
        {
            int mode = View!.GetZDO().GetInt(AccessMode);
            if (mode == Everyone) return null;
            var who = new HashSet<long> { Owner };
            if (mode != OwnerOnly)
            {
                foreach (KeyValuePair<long, string> player in Listed()) who.Add(player.Key);
            }

            who.Remove(0L);
            if (mode == Group)
            {
                Membership.AddGroup(new HashSet<long>(who), who);
            }
            else if (mode == Guild)
            {
                var names = new HashSet<string>();
                foreach (KeyValuePair<long, string> player in Listed()) names.Add(player.Value);
                Membership.AddGuild(OwnerName, View.GetZDO().GetString(OwnerAccount, ""), names, who);
            }

            // One id for each ward: being in one owner's group says nothing about another's.
            if (mode is Group or Guild) who.Add(Members + View.GetZDO().m_uid.ID);
            if (LetsMe) who.Add(Player.m_localPlayer!.GetPlayerID());
            who.Remove(0L);
            return who;
        }
    }

    private static FieldInfo? instances;
    private static MethodInfo? isEnabled, isPermitted, chestInteractOn;
    private static FieldInfo? permissions;
    private static AccessTools.FieldRef<object, float>? radius;
    private static Func<Vector3, float, bool, bool, bool>? checkAccess;
    private static bool linked;

    /// <summary>
    /// It is installed, but its wards can't be read, so nobody knows what they protect. The Overseer leaves all chests alone.
    /// </summary>
    internal static bool Broken { get; private set; }

    /// <summary>The loaded wards, on or off, as of the last look.</summary>
    internal static readonly List<Ward> Wards = new();

    internal static void Connect()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || plugin.Instance == null) return;
        try
        {
            Assembly asm = plugin.Instance.GetType().Assembly;
            Type ward = asm.GetType("WardIsLove.Util.WardMonoscript") ?? throw new MissingMemberException("WardMonoscript");
            instances = Need(AccessTools.Field(ward, "m_wardInstances"), "m_wardInstances");
            isEnabled = Need(AccessTools.Method(ward, "IsEnabled", Type.EmptyTypes), "IsEnabled");
            Need(AccessTools.Field(ward, "m_radius"), "m_radius");
            radius = AccessTools.FieldRefAccess<float>(ward, "m_radius");

            // Without these only the owner and the players on the list count.
            permissions = AccessTools.Field(ward, "permissionsManager");
            if (permissions != null) isPermitted = AccessTools.Method(permissions.FieldType, "IsPermitted", new[] { typeof(long) });
            if (asm.GetType("WardIsLove.Extensions.WardMonoscriptExt") is { } extensions)
            {
                chestInteractOn = AccessTools.Method(extensions, "GetChestInteractOn", new[] { ward });
            }

            if (AccessTools.Method(ward, "CheckAccess", new[] { typeof(Vector3), typeof(float), typeof(bool), typeof(bool) }) is { } check)
            {
                checkAccess = (Func<Vector3, float, bool, bool, bool>)Delegate.CreateDelegate(typeof(Func<Vector3, float, bool, bool, bool>), check);
            }

            Membership.Connect();
            linked = true;
            Overseer.logger.LogInfo($"WardIsLove {plugin.Metadata.Version} found: its wards count like the game's.");
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private static T Need<T>(T? member, string name) where T : class => member ?? throw new MissingMemberException(name);

    private static void Fail(Exception e)
    {
        linked = false;
        Broken = true;
        Wards.Clear();
        Overseer.logger.LogError("WardIsLove's wards can't be read, probably because it changed. The Overseer leaves all chests alone, " +
                                 $"as it can't tell which are protected: {(e.InnerException ?? e).Message}");
    }

    /// <summary>
    /// Once a second: which wards are loaded, and a number that changes with anything about them that matters. A ward can run
    /// out, and groups change, without a change to the ward itself, so those are asked for each time.
    /// </summary>
    internal static int Look(int signature)
    {
        if (!linked) return signature;
        try
        {
            if (instances!.GetValue(null) is not IList all) return signature;
            bool same = all.Count == Wards.Count;
            for (int i = 0; same && i < Wards.Count; i++) same = ReferenceEquals(all[i], Wards[i].Body);
            if (!same)
            {
                Wards.Clear();
                foreach (object body in all) Wards.Add(new Ward((Component)body));
            }

            bool members = false;
            foreach (Ward ward in Wards) members |= ward.Valid && ward.On && ward.ByMembers;
            Membership.Look(members);
            foreach (Ward ward in Wards)
            {
                if (!ward.Valid || !ward.On) continue;
                ZDO zdo = ward.View!.GetZDO();
                int state = (ward.OpenChests ? 1 : 0) + (ward.LetsMe ? 2 : 0);
                signature = unchecked((((signature * 31 + zdo.m_uid.GetHashCode()) * 31 + (int)zdo.DataRevision) * 31 + ward.Radius.GetHashCode()) * 31 + state);
                if (!ward.ByMembers) continue;
                // Somebody came, went, or joined or left the group or guild. Added up, as a set has no order.
                int people = 0;
                foreach (long id in ward.Who()!) people = unchecked(people + id.GetHashCode() * 397);
                signature = unchecked(signature * 31 + people);
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }

        return signature;
    }

    /// <summary>The local player has access here as far as WardIsLove goes. With flash, the ward shows it when not.</summary>
    internal static bool CheckAccess(Vector3 point, bool flash) =>
        !linked || checkAccess == null || Wards.Count == 0 || Player.m_localPlayer == null || checkAccess(point, 0f, flash, true);
}
