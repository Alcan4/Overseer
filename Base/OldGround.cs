using HarmonyLib;

namespace Overseer.Base;

/// <summary>
/// The game maps the ground one walks on in squares, and forgets those nobody has asked for in half a minute. One that it
/// forgets while it is just being made is put into the world all the same, and nothing takes it out again: whoever comes back
/// later walks on the old ground and the new at once, and finds no way from one to the other. That happens when many squares
/// wait, as after a few portals in a row. Such a square is handed to the game's own clearing up.
/// Costs a look into a table each time a square is finished, a few times a second at most.
/// </summary>
[HarmonyPatch(typeof(Pathfinding), nameof(Pathfinding.UpdateAsyncBuild))]
internal static class OldGround
{
    /// <summary>How many were taken out since the game was started.</summary>
    internal static int Cleared { get; private set; }

    private static void Prefix(Pathfinding __instance, out Pathfinding.NavMeshTile? __state) => __state = __instance.m_buildTile;

    private static void Postfix(Pathfinding __instance, Pathfinding.NavMeshTile? __state)
    {
        if (__state == null || __instance.m_buildTile != null || !Overseer.modEnabled.Value) return; // not finished yet
        // Forgotten, or forgotten and asked for again since, which makes a new one.
        if (__instance.m_tiles.TryGetValue(__state.m_tile, out Pathfinding.NavMeshTile known) && ReferenceEquals(known, __state)) return;
        __instance.ClearLinks(__state);
        if (__state.m_instance.valid) __instance.m_tileRemoveQueue.Enqueue(__state.m_instance);
        Cleared++;
    }
}
