using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The minions' reactions: they wave when you come home after a while, cheer when a new station makes the Overseer
/// grow, and answer when you wave or cheer at them. Looks a couple of times a second, and only while something is about to happen.
/// </summary>
internal static class Moments
{
    private const float Close = 20f; // near enough to the Overseer to see them wave
    private const float Look = 0.6f;

    private static OverseerTotem? greetAt;
    private static float greetUntil;
    private static Vector3? built;
    private static int builtLevel;
    private static float next;

    /// <summary>The local player is home again after being away: they wave once the player gets to the Overseer.</summary>
    public static void CameHome(OverseerTotem totem)
    {
        if (!Overseer.minionsGreet.Value) return;
        greetAt = totem;
        greetUntil = Time.time + 180f;
    }

    /// <summary>The local player just built this station.</summary>
    public static void Built(OverseerExtension station)
    {
        if (!Overseer.minionsGreet.Value) return;
        built = station.transform.position;
        builtLevel = station.Level;
        next = Time.time + 1f; // once it is linked up and the Overseer has grown
    }

    private static float nextAnswer;

    /// <summary>The local player waved, cheered or danced: the minions nearby answer.</summary>
    public static void Emote(Player player, string emote)
    {
        if (!Overseer.minionsGreet.Value || !GreylingHelper.Any || Time.time < nextAnswer) return;
        Gesture? answer = emote.ToLowerInvariant() switch { "wave" => Gesture.Wave, "cheer" or "dance" => Gesture.Cheer, _ => null };
        if (answer is not { } gesture) return;
        Vector3 at = player.transform.position;
        OverseerTotem? totem = OverseerTotem.Find(at);
        if (totem == null || !totem.Valid || (totem.transform.position - at).sqrMagnitude > Close * Close) return;
        nextAnswer = Time.time + 3f;
        totem.NView.InvokeRPC("RPC_OverseerGreet", (int)gesture, at); // to the PC that moves them, often our own
    }

    /// <summary>The same on the PC that runs the base.</summary>
    internal static void Greeted(OverseerTotem totem, int gesture, Vector3 at)
    {
        if (totem.Valid && totem.NView.IsOwner() && (Gesture)gesture is Gesture.Wave or Gesture.Cheer) Greylings.React(totem, (Gesture)gesture, at);
    }

    public static void Tick()
    {
        if ((greetAt is null && built == null) || Time.time < next)
        {
            return;
        }

        next = Time.time + Look;
        Player player = Player.m_localPlayer;
        if (player == null)
        {
            greetAt = null;
            built = null;
            return;
        }

        Vector3 at = player.transform.position;
        if (built is { } place)
        {
            built = null;
            OverseerTotem? totem = OverseerTotem.Find(place);
            if (totem != null && totem.Tier >= builtLevel) Greylings.React(totem, Gesture.Cheer, at);
        }

        if (greetAt is not null)
        {
            if (greetAt == null || Time.time > greetUntil)
            {
                greetAt = null;
            }
            else if ((greetAt.transform.position - at).sqrMagnitude < Close * Close)
            {
                Greylings.React(greetAt, Gesture.Wave, at);
                greetAt = null;
            }
        }
    }
}

[HarmonyPatch(typeof(Piece), nameof(Piece.SetCreator))]
internal static class StationBuilt
{
    private static void Postfix(Piece __instance)
    {
        if (__instance.TryGetComponent(out OverseerExtension station)) Moments.Built(station);
        else if (__instance.TryGetComponent(out OverseerTotem totem)) Wishes.Built(totem);
        else if (__instance.GetComponentInChildren<Container>() is { } chest) Registry.Signed(chest);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.StartEmote))]
internal static class PlayerGreets
{
    private static void Postfix(Player __instance, string emote, bool __result)
    {
        if (__result && __instance == Player.m_localPlayer) Moments.Emote(__instance, emote);
    }
}
