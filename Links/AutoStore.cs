using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Overseer.Base;

namespace Overseer.Links;

/// <summary>
/// AzuAutoStore puts things from the ground and from your inventory into any chest nearby. With this it leaves out the ones
/// the Overseer keeps for something: hands off, stocked and shopping. Normal and drop-off chests are filled as before.
/// </summary>
internal static class AutoStore
{
    internal const string Guid = "Azumatt.AzuAutoStore";

    internal static void Connect(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || plugin.Instance == null) return;
        try
        {
            // Every item it puts into a chest, from wherever, goes through this one.
            Type functions = plugin.Instance.GetType().Assembly.GetType("AzuAutoStore.Util.Functions") ?? throw new MissingMemberException("Functions");
            MethodInfo? store = AccessTools.GetDeclaredMethods(functions).Find(m =>
                m.Name == "TryStore" && m.ReturnType == typeof(bool) && m.GetParameters() is { Length: > 0 } p && p[0].ParameterType == typeof(Container));
            if (store == null) throw new MissingMemberException("TryStore");
            harmony.Patch(store, prefix: new HarmonyMethod(typeof(AutoStore), nameof(Store)));

            // Once for each chest before it looks at what lies around: no range, and the chest isn't considered at all.
            MethodInfo? range = AccessTools.Method(functions, "GetContainerRange", new[] { typeof(Container) });
            if (range != null && range.ReturnType == typeof(float)) harmony.Patch(range, prefix: new HarmonyMethod(typeof(AutoStore), nameof(Range)));
            Overseer.logger.LogInfo($"AzuAutoStore {plugin.Metadata.Version} found: it follows the chest modes.");
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"AzuAutoStore doesn't follow the chest modes, probably because it changed: {(e.InnerException ?? e).Message}");
        }
    }

    private static bool Store(Container __0, ref bool __result)
    {
        if (!Kept(__0)) return true;
        __result = false;
        return false;
    }

    private static bool Range(Container __0, ref float __result)
    {
        if (!Kept(__0)) return true;
        __result = -1f;
        return false;
    }

    /// <summary>One number read for most chests: only those with a mode are looked up in the bases.</summary>
    private static bool Kept(Container c)
    {
        if (Registry.Totems.Count == 0 || !Overseer.useAutoStore.Value ||
            Sorting.ModeOf(c) is not (Sorting.Mode.HandsOff or Sorting.Mode.Stocked or Sorting.Mode.Shopping)) return false;
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem != null && totem.Valid && totem.Contains(c.transform.position)) return true;
        }

        return false;
    }
}
