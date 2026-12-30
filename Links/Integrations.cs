using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace Overseer.Links;

/// <summary>
/// Optional links to other mods. Each is looked up once by reflection, so none of them is needed to run Overseer,
/// and any failure switches that one link off instead of breaking the report.
/// </summary>
internal static class Integrations
{
    internal const string ComfortTweaksGuid = "xyz.alcan.comfortcalc";
    internal const string BaseDoctorGuid = "xyz.alcan.basedoctor";
    internal const string HearthSenseGuid = "xyz.alcan.hearthsense";

    private static bool searched;
    private static MethodInfo? groupPlayers;
    private static MethodInfo? groupsLoaded;
    private static MethodInfo? ownGuild;
    private static MethodInfo? diagnose;
    private static bool hearthSenseFailed;

    public static bool ComfortTweaks => Overseer.useComfortTweaks.Value && Chainloader.PluginInfos.ContainsKey(ComfortTweaksGuid);

    public static bool HearthSense
    {
        get
        {
            if (!Overseer.useHearthSense.Value || hearthSenseFailed)
            {
                return false;
            }

            Search();
            return diagnose != null;
        }
    }

    private static void Search()
    {
        if (searched)
        {
            return;
        }

        searched = true;
        foreach (var plugin in Chainloader.PluginInfos.Values)
        {
            if (plugin.Instance == null)
            {
                continue;
            }

            Assembly asm = plugin.Instance.GetType().Assembly;
            try
            {
                Type? groups = asm.GetType("Groups.API");
                if (groups != null && groupPlayers == null)
                {
                    groupPlayers = groups.GetMethod("GroupPlayers", BindingFlags.Public | BindingFlags.Static);
                    groupsLoaded = groups.GetMethod("IsLoaded", BindingFlags.Public | BindingFlags.Static);
                }

                Type? guilds = asm.GetType("Guilds.API");
                if (guilds != null && ownGuild == null)
                {
                    ownGuild = guilds.GetMethod("GetOwnGuild", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                }

                if (plugin.Metadata.GUID is BaseDoctorGuid or HearthSenseGuid && diagnose == null)
                {
                    Type? checks = asm.GetType("HearthSense.Diagnosis.Checks") ?? asm.GetType("BaseDoctor.Diagnosis.Checks");
                    diagnose = checks?.GetMethod("Diagnose", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null,
                        new[] { typeof(GameObject), typeof(Player) }, null);
                }
            }
            catch (Exception e)
            {
                Overseer.logger.LogDebug($"Skipped {plugin.Metadata.Name} while looking for links: {e.Message}");
            }
        }

        if (groupPlayers != null || ownGuild != null || diagnose != null)
        {
            Overseer.logger.LogInfo($"Links found: groups {groupPlayers != null}, guilds {ownGuild != null}, Hearth Sense {diagnose != null}.");
        }
    }

    /// <summary>Names of the people in the local player's group and guild, or an empty set.</summary>
    public static HashSet<string> Members()
    {
        var names = new HashSet<string>();
        if (!Overseer.useGroups.Value)
        {
            return names;
        }

        Search();
        try
        {
            if (groupPlayers != null && (groupsLoaded == null || groupsLoaded.Invoke(null, null) is true) &&
                groupPlayers.Invoke(null, null) is IEnumerable members)
            {
                foreach (object member in members)
                {
                    AddName(names, member);
                }
            }

            if (ownGuild?.Invoke(null, null) is { } guild)
            {
                object? list = guild.GetType().GetField("Members")?.GetValue(guild) ?? guild.GetType().GetProperty("Members")?.GetValue(guild);
                if (list is IDictionary dict)
                {
                    foreach (object key in dict.Keys)
                    {
                        AddName(names, key);
                    }
                }
                else if (list is IEnumerable items)
                {
                    foreach (object item in items)
                    {
                        AddName(names, item);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Groups/Guilds link switched off: {e.Message}");
            groupPlayers = null;
            ownGuild = null;
        }

        return names;
    }

    private static void AddName(HashSet<string> names, object member)
    {
        Type t = member.GetType();
        object? name = t.GetField("name")?.GetValue(member) ?? t.GetField("Name")?.GetValue(member) ?? t.GetProperty("name")?.GetValue(member) ??
                       t.GetProperty("Name")?.GetValue(member);
        if (name is string s && s.Length > 0)
        {
            names.Add(s);
        }
    }

    /// <summary>Asks Hearth Sense what's wrong with a machine: (problem, fix) pairs, or null when it has nothing to say.</summary>
    public static List<(string problem, string? fix)>? Diagnose(GameObject target, Player player)
    {
        if (diagnose == null)
        {
            return null;
        }

        try
        {
            object? report = diagnose.Invoke(null, new object[] { target, player });
            if (report == null)
            {
                return null;
            }

            if (report.GetType().GetProperty("Findings")?.GetValue(report) is not IEnumerable findings)
            {
                return null;
            }

            var result = new List<(string, string?)>();
            foreach (object finding in findings)
            {
                Type ft = finding.GetType();
                string problem = ft.GetProperty("Problem")?.GetValue(finding) as string ?? "";
                string? fix = ft.GetProperty("Fix")?.GetValue(finding) as string;
                if (problem.Length > 0)
                {
                    result.Add((problem, fix));
                }
            }

            return result;
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Hearth Sense link switched off: {(e.InnerException ?? e).Message}");
            hearthSenseFailed = true;
            return null;
        }
    }

    /// <summary>The comfort the player has where they stand, as Comfort Tweaks counts it.</summary>
    public static int Comfort(Player player) => SE_Rested.CalculateComfortLevel(player);
}
