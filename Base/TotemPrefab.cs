using HarmonyLib;
using PieceManager;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The Overseer piece, from the "overseer" asset bundle, added to the hammer through PieceManager.
/// Its build cost, crafting station and category are in the config (synced from the server).
/// </summary>
internal static class TotemPrefab
{
    public const string PrefabName = "piece_overseer";

    private static BuildPiece? piece;

    public static Sprite? Icon => piece?.Prefab != null ? piece.Prefab.GetComponent<Piece>().m_icon : null;

    /// <summary>Called from the plugin's Awake.</summary>
    public static void Register()
    {
        piece = new BuildPiece("overseer", PrefabName);
        piece.RequiredItems.Add("RoundLog", 10, true);
        piece.RequiredItems.Add("GreydwarfEye", 4, true);
        piece.Category.Set(BuildPieceCategory.Misc);
        piece.Crafting.Set(CraftingTable.None);

        GameObject prefab = piece.Prefab;

        // The eye's glow, which takes each tier's colour.
        if (prefab.GetComponentInChildren<Light>(true) == null)
        {
            var glow = new GameObject("eye_light");
            glow.transform.SetParent(prefab.transform, false);
            glow.transform.localPosition = new Vector3(0f, 1.75f, 0f);
            Light light = glow.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 4f;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
        }

        // The game swaps between these as the piece wears down; a piece with only some of them set throws when it loads.
        WearNTear? wear = prefab.GetComponent<WearNTear>();
        if (wear != null)
        {
            GameObject? look = wear.m_new ?? wear.m_worn ?? wear.m_broken;
            if (look == null)
            {
                Transform? model = prefab.transform.Find("model");
                look = model != null ? model.gameObject : null;
            }

            if (look != null)
            {
                wear.m_new = wear.m_new ? wear.m_new : look;
                wear.m_worn = wear.m_worn ? wear.m_worn : look;
                wear.m_broken = wear.m_broken ? wear.m_broken : look;
            }
        }

        if (prefab.GetComponent<OverseerTotem>() == null)
        {
            prefab.AddComponent<OverseerTotem>();
        }
    }

    private static bool dressed;

    /// <summary>
    /// Gives the Overseer's wooden body the game's piece shader, for wetness, snow and wear, once the game's shaders
    /// are loaded. The eye and the runes keep their own glowing look; they take each level's colour.
    /// </summary>
    public static void Dress()
    {
        Transform? body = piece?.Prefab != null ? piece.Prefab.transform.Find("model/body") : null;
        if (dressed || body == null)
        {
            return;
        }

        dressed = true;
        Material? material = body.GetComponent<Renderer>().sharedMaterial;
        if (material == null || material.shader == null || material.shader.name != "Standard")
        {
            return; // PieceManager already swapped it
        }

        foreach (Shader sh in Resources.FindObjectsOfTypeAll<Shader>())
        {
            if (sh.name == "Custom/Piece")
            {
                material.shader = sh;
                return;
            }
        }
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class DressOverseer
{
    [HarmonyPriority(Priority.Low)]
    private static void Postfix()
    {
        TotemPrefab.Dress();
        // while the world loads, not at the first ring
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) Visuals.LineMaterial.Get();
    }
}
