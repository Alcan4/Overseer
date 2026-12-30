using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Diagnostics;

/// <summary>
/// The game puts each method together the first time it is needed. For a big one that takes milliseconds, so the first key
/// pressed or the first kiln loaded cost a slow frame. Here it is done while the world loads, a little each frame.
/// Not before: what other mods change in the game has to be in place by then.
/// </summary>
internal static class WarmUp
{
    private const double Loading = 4.0, Playing = 0.5; // milliseconds a frame
    private const BindingFlags All = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool begun;

    public static void Begin(MonoBehaviour on)
    {
        if (begun || on == null) return;
        begun = true;
        on.StartCoroutine(Run());
    }

    private static IEnumerator Run()
    {
        yield return null;
        var watch = Stopwatch.StartNew();
        var methods = new List<MethodBase>();
        foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(WarmUp).Assembly))
        {
            // Not the libraries packed in, nor what is only there for another mod that may be missing.
            if (type == null || type.ContainsGenericParameters || type.Namespace == null || !type.Namespace.StartsWith("Overseer") ||
                type.Namespace == "Overseer.Links") continue;
            methods.Clear();
            try
            {
                methods.AddRange(type.GetMethods(All));
                methods.AddRange(type.GetConstructors(All));
            }
            catch
            {
                continue; // something it is made of isn't there
            }

            foreach (MethodBase method in methods)
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                try
                {
                    method.MethodHandle.GetFunctionPointer();
                }
                catch
                {
                    // Then it is put together when it is needed, or never.
                }

                if (watch.Elapsed.TotalMilliseconds < (Player.m_localPlayer == null ? Loading : Playing)) continue;
                yield return null;
                watch.Restart();
            }
        }

        // Looking through the other mods for links, which the report would do otherwise.
        yield return null;
        _ = Links.Integrations.HearthSense;
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class WarmUpOnLoad
{
    private static void Postfix() => WarmUp.Begin(Overseer.self);
}
