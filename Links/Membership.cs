using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Links;

/// <summary>
/// Who is in whose group or guild, for WardIsLove's Group and Guild wards. WardIsLove only answers for the player on its own
/// PC, but the PC that runs a base has to know it for everybody around.
/// <list type="bullet">
/// <item>Guilds: every PC has the server's whole list, so anyone can be looked up, also while they are away.</item>
/// <item>Groups: a PC only knows its own player's group, so each tells the others. Two players count as one group when both
/// of their PCs say so. Without Overseer on both it isn't known, and what isn't known isn't allowed.</item>
/// </list>
/// Only looked at while a Group or Guild ward is loaded, once a second. Nothing is sent unless a group changes.
/// </summary>
internal static class Membership
{
    private const string GroupsGuid = "org.bepinex.plugins.groups", GuildsGuid = "org.bepinex.plugins.guilds";
    private const string GroupRpc = "Overseer_Group";
    private const int MostMembers = 64; // far above what a group can have: anything longer is no real message

    // ---------------------------------------------------------------- the two mods

    private static FieldInfo? ownGroup, playerStates, stateId;
    private static Func<object?>? getGuilds;
    private static FieldInfo? guildMembers, referenceId, referenceName;

    internal static void Connect()
    {
        if (Assembly(GroupsGuid) is { } groups)
        {
            try
            {
                ownGroup = Need(AccessTools.Field(groups.GetType("Groups.Groups"), "ownGroup"), "ownGroup");
                playerStates = Need(AccessTools.Field(ownGroup.FieldType, "playerStates"), "playerStates");
                stateId = Need(AccessTools.Field(playerStates.FieldType.GetGenericArguments()[1], "playerId"), "playerId");
            }
            catch (Exception e)
            {
                NoGroups(e);
            }
        }

        if (Assembly(GuildsGuid) is { } guilds)
        {
            try
            {
                MethodInfo all = Need(AccessTools.Method(guilds.GetType("Guilds.API"), "GetGuilds", Type.EmptyTypes), "GetGuilds");
                Type guild = all.ReturnType.GetGenericArguments()[0];
                guildMembers = Need(AccessTools.Field(guild, "Members"), "Members");
                Type reference = guildMembers.FieldType.GetGenericArguments()[0];
                referenceId = Need(AccessTools.Field(reference, "id"), "id");
                referenceName = Need(AccessTools.Field(reference, "name"), "name");
                getGuilds = (Func<object?>)Delegate.CreateDelegate(typeof(Func<object?>), all);
            }
            catch (Exception e)
            {
                NoGuilds(e);
            }
        }
    }

    private static Assembly? Assembly(string guid) =>
        // The mods themselves, not the empty copies of their API that others carry along.
        Chainloader.PluginInfos.TryGetValue(guid, out var plugin) && plugin.Instance != null ? plugin.Instance.GetType().Assembly : null;

    private static T Need<T>(T? member, string name) where T : class => member ?? throw new MissingMemberException(name);

    private static void NoGroups(Exception e)
    {
        ownGroup = null;
        Overseer.logger.LogWarning("Groups can't be read, probably because it changed. On Group wards only the players on the ward's list count: " +
                                   (e.InnerException ?? e).Message);
    }

    private static void NoGuilds(Exception e)
    {
        getGuilds = null;
        guilds.Clear();
        Overseer.logger.LogWarning("Guilds can't be read, probably because it changed. On Guild wards only the players on the ward's list count: " +
                                   (e.InnerException ?? e).Message);
    }

    // ---------------------------------------------------------------- groups

    /// <summary>What a PC says about its player: who that is, and who is in the group.</summary>
    private sealed class Told
    {
        public long Player;
        public readonly HashSet<long> With = new();
    }

    private static readonly Dictionary<long, Told> told = new(); // by the PC that said it
    private static readonly HashSet<long> mine = new(), sent = new();
    private static long sentAs;

    /// <summary>A new world: nothing said in the last one counts.</summary>
    internal static void Meet(ZRoutedRpc rpc)
    {
        told.Clear();
        sent.Clear();
        sentAs = 0L;
        rpc.Register<ZPackage>(GroupRpc, Hear);
    }

    /// <summary>Somebody with Overseer joined and doesn't know this player's group yet.</summary>
    internal static void Greet(long peer)
    {
        if (sent.Count > 0) Tell(peer);
    }

    private static void Tell(long peer)
    {
        var pkg = new ZPackage();
        pkg.Write(sentAs);
        pkg.Write(sent.Count);
        foreach (long id in sent) pkg.Write(id);
        ZRoutedRpc.instance.InvokeRoutedRPC(peer, GroupRpc, pkg);
    }

    private static void Hear(long sender, ZPackage pkg)
    {
        if (sender == ZDOMan.GetSessionID()) return;
        told.Remove(sender);
        try
        {
            var says = new Told { Player = pkg.ReadLong() };
            int count = pkg.ReadInt();
            if (says.Player == 0L || count <= 0 || count > MostMembers) return; // 0: not in a group any more
            for (int i = 0; i < count; i++) says.With.Add(pkg.ReadLong());
            told[sender] = says;
        }
        catch (Exception)
        {
            // Cut short or not ours: as if nothing was said.
        }
    }

    /// <summary>Once a second: tells the others when this player's group changed.</summary>
    private static void Share()
    {
        if (ownGroup == null || ZRoutedRpc.instance == null || Player.m_localPlayer == null) return;
        long me = Player.m_localPlayer.GetPlayerID();
        mine.Clear();
        try
        {
            if (ownGroup.GetValue(null) is { } group && playerStates!.GetValue(group) is IDictionary states)
            {
                foreach (object state in states.Values)
                {
                    long id = Convert.ToInt64(stateId!.GetValue(state));
                    if (id != 0L && id != me && mine.Count < MostMembers) mine.Add(id);
                }
            }
        }
        catch (Exception e)
        {
            mine.Clear();
            NoGroups(e);
        }

        if (mine.SetEquals(sent) && (me == sentAs || mine.Count == 0)) return;
        sent.Clear();
        sent.UnionWith(mine);
        sentAs = me;
        Tell(ZRoutedRpc.Everybody);
    }

    /// <summary>Who a player's own PC says is in their group. Null when it says nothing, or two PCs claim to be that player.</summary>
    private static HashSet<long>? GroupOf(long player)
    {
        if (player == sentAs && player != 0L) return sent;
        HashSet<long>? found = null;
        foreach (Told says in told.Values)
        {
            if (says.Player != player) continue;
            if (found != null) return null;
            found = says.With;
        }

        return found;
    }

    private static bool Together(long a, long b) =>
        GroupOf(a) is { } withA && withA.Contains(b) && GroupOf(b) is { } withB && withB.Contains(a);

    // ---------------------------------------------------------------- guilds

    private const float GuildSeconds = 3f;
    private static readonly List<HashSet<(string id, string name)>> guilds = new();
    private static float nextGuilds;

    private static void ReadGuilds()
    {
        if (getGuilds == null || Time.time < nextGuilds) return;
        nextGuilds = Time.time + GuildSeconds;
        guilds.Clear();
        try
        {
            if (getGuilds() is not IEnumerable all) return;
            foreach (object guild in all)
            {
                if (guildMembers!.GetValue(guild) is not IDictionary members) continue;
                var people = new HashSet<(string, string)>();
                foreach (object member in members.Keys)
                {
                    people.Add((Bare(referenceId!.GetValue(member) as string), referenceName!.GetValue(member) as string ?? ""));
                }

                guilds.Add(people);
            }
        }
        catch (Exception e)
        {
            NoGuilds(e);
        }
    }

    /// <summary>The account's number without the platform in front, which not every mod writes down.</summary>
    private static string Bare(string? id) => id == null ? "" : id.Substring(id.LastIndexOf('_') + 1);

    // ---------------------------------------------------------------- the players it matters for

    /// <summary>A player around, or one who built an Overseer here and may be away.</summary>
    private readonly struct Someone
    {
        public readonly long Id;
        public readonly string Account, Name;

        public Someone(long id, string account, string name)
        {
            Id = id;
            Account = Bare(account);
            Name = name;
        }
    }

    private static readonly List<Someone> people = new();
    private static readonly HashSet<long> here = new(), listed = new();
    private static readonly List<long> left = new();

    /// <summary>The account a player is on, as the server tells it, "" while it hasn't.</summary>
    private static string Account(Player player, out string name)
    {
        name = "";
        if (ZNet.instance == null || !player.m_nview.Live()) return "";
        ZDOID character = player.GetZDOID();
        foreach (ZNet.PlayerInfo info in ZNet.instance.m_players)
        {
            if (info.m_characterID != character) continue;
            name = info.m_name;
            return info.m_userInfo.m_id.ToString();
        }

        return "";
    }

    /// <summary>The local player's account, to be kept on the Overseers they build. "" without Guilds, where nobody needs it.</summary>
    internal static string MyAccount => getGuilds == null || Player.m_localPlayer == null ? "" : Account(Player.m_localPlayer, out _);

    internal static bool NeedsAccounts => getGuilds != null;

    /// <summary>Once a second. With <paramref name="asked"/>, a Group or Guild ward is loaded.</summary>
    internal static void Look(bool asked)
    {
        Share();
        if (!asked || ZNet.instance == null) return;

        // Players who left the game are in no group. Their PC can't say so any more.
        if (told.Count > 0)
        {
            here.Clear();
            foreach (ZNet.PlayerInfo info in ZNet.instance.m_players) here.Add(info.m_characterID.UserID);
            left.Clear();
            foreach (long peer in told.Keys) if (!here.Contains(peer)) left.Add(peer);
            foreach (long peer in left) told.Remove(peer);
        }

        ReadGuilds();
        people.Clear();
        listed.Clear();
        foreach (Player player in Player.s_players)
        {
            if (player == null) continue;
            long id = player.GetPlayerID();
            if (id == 0L || !listed.Add(id)) continue;
            string account = "", name = "";
            if (getGuilds != null) account = Account(player, out name);
            people.Add(new Someone(id, account, name));
        }

        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid || totem.Builder == 0L || !listed.Add(totem.Builder)) continue;
            people.Add(new Someone(totem.Builder, totem.BuilderAccount, totem.SignedBy));
        }
    }

    /// <summary>Adds everyone in a group with the ward's owner or a player on it.</summary>
    internal static void AddGroup(HashSet<long> on, HashSet<long> to)
    {
        foreach (Someone p in people)
        {
            if (on.Contains(p.Id)) continue;
            foreach (long member in on)
            {
                if (!Together(p.Id, member)) continue;
                to.Add(p.Id);
                break;
            }
        }
    }

    /// <summary>
    /// Adds everyone whose guild the ward belongs to, by WardIsLove's rule: its owner is a member, or a player on it is.
    /// </summary>
    internal static void AddGuild(string owner, string ownerAccount, HashSet<string> names, HashSet<long> to)
    {
        ownerAccount = Bare(ownerAccount);
        foreach (HashSet<(string id, string name)> guild in guilds)
        {
            bool covers = false;
            foreach ((string id, string name) in guild)
            {
                if (name.Length == 0) continue;
                covers = (name == owner && (id.Length == 0 || ownerAccount.Length == 0 || id == ownerAccount)) || names.Contains(name);
                if (covers) break;
            }

            if (!covers) continue;
            foreach (Someone p in people)
            {
                if (p.Account.Length > 0 && guild.Contains((p.Account, p.Name))) to.Add(p.Id);
            }
        }
    }
}
