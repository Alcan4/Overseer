using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// The one piece the guild adds, its ledger: everything else is what the player builds around it. What a piece needs (network, sounds,
/// wear) comes from one of the game's own; all that can be seen or touched is ours.
/// </summary>
internal static class LedgerPrefab
{
    public const string Name = "piece_guild_ledger";
    private const string Base = "piece_cartographytable";

    private static GameObject? prefab;
    private static Transform? shelf;

    public static void Add(ZNetScene scene)
    {
        if (shelf == null)
        {
            // Copies are kept under something switched off, so that they never wake up as real ones.
            var off = new GameObject("Overseer guild");
            off.SetActive(false);
            Object.DontDestroyOnLoad(off);
            shelf = off.transform;
        }

        Rescue.Add(scene, shelf);
        if (prefab == null) prefab = Make(scene, shelf);
        if (prefab == null) return;
        int hash = Name.GetStableHashCode();
        if (scene.m_namedPrefabs.ContainsKey(hash)) return; // an early version of the guild was a mod of its own
        scene.m_prefabs.Add(prefab);
        scene.m_namedPrefabs.Add(hash, prefab);
        Refresh();
        PieceTable? hammer = scene.GetPrefab("Hammer") is { } go && go != null ? go.GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces : null;
        if (hammer == null) Overseer.logger.LogError("No hammer to add the guild's ledger to.");
        else if (!hammer.m_pieces.Contains(prefab)) hammer.m_pieces.Add(prefab);
    }

    /// <summary>What it costs and whether it can be built, as the settings are now. A server's only come once its world has loaded.</summary>
    public static void Refresh()
    {
        if (prefab == null || ZNetScene.instance == null) return;
        Piece piece = prefab.GetComponent<Piece>();
        piece.m_enabled = Guilds.On;
        if (cost == Overseer.guildCost.Value) return;
        cost = Overseer.guildCost.Value;
        piece.m_resources = Cost(ZNetScene.instance, cost);
    }

    private static string? cost;

    private static GameObject? Make(ZNetScene scene, Transform shelf)
    {
        GameObject model = scene.GetPrefab(Base);
        Renderer? wood = model != null ? model.GetComponentInChildren<MeshRenderer>(true) : null;
        if (model == null || wood == null || wood.sharedMaterial == null || !Meshes.Load(PieceShader(model) ?? wood.sharedMaterial.shader))
        {
            Overseer.logger.LogError($"Something is missing ({Base} or the guild's models), so there is no guild ledger.");
            return null;
        }

        GameObject copy = Object.Instantiate(model, shelf, false);
        copy.name = Name;
        for (int i = copy.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
        for (int round = 0; round < 3; round++) // some can only go after others
        {
            foreach (Component c in copy.GetComponents<Component>()) if (c is not (Transform or ZNetView or Piece or WearNTear)) Object.DestroyImmediate(c);
        }

        copy.layer = LayerMask.NameToLayer("piece");
        var look = new GameObject("model") { layer = copy.layer };
        look.transform.SetParent(copy.transform, false);
        look.AddComponent<MeshFilter>().sharedMesh = Meshes.Get(Meshes.Ledger);
        look.AddComponent<MeshRenderer>().sharedMaterials = Meshes.LedgerLook;
        WearNTear wear = copy.GetComponent<WearNTear>();
        wear.m_new = wear.m_worn = wear.m_broken = look;
        wear.m_wet = null;
        wear.m_snow = wear.m_snowWorn = wear.m_snowBroken = null;
        wear.m_nonSolidRenderers = new List<Renderer>();
        wear.m_fragmentRoots = System.Array.Empty<GameObject>();
        Piece piece = copy.GetComponent<Piece>();
        piece.m_name = "$ov_guild_ledger";
        piece.m_description = "$ov_guild_ledger_about";
        piece.m_icon = Meshes.Icon("icon") ?? piece.m_icon;
        GameObject bench = scene.GetPrefab("piece_workbench");
        if (bench != null) piece.m_craftingStation = bench.GetComponent<CraftingStation>();
        Box(copy, new Vector3(0f, 0.43f, 0f), new Vector3(0.26f, 0.86f, 0.26f), 0f);
        Box(copy, new Vector3(0f, 0.95f, 0f), new Vector3(0.74f, 0.1f, 0.54f), 24f);
        copy.AddComponent<GuildLedger>();
        return copy;
    }

    private static Shader? PieceShader(GameObject model)
    {
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in r.sharedMaterials) if (m != null && m.shader != null && m.shader.name == "Custom/Piece") return m.shader;
        return null;
    }

    private static void Box(GameObject to, Vector3 at, Vector3 size, float tilt)
    {
        var box = new GameObject("collider") { layer = to.layer };
        box.transform.SetParent(to.transform, false);
        box.transform.localPosition = at;
        box.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f); // the front, forward, is the lower side
        box.AddComponent<BoxCollider>().size = size;
    }

    private static Piece.Requirement[] Cost(ZNetScene scene, string text)
    {
        var cost = new List<Piece.Requirement>();
        foreach (string part in text.Split(','))
        {
            if (part.Trim().Length == 0) continue;
            string[] p = part.Split(':');
            GameObject item = scene.GetPrefab(p[0].Trim());
            if (item != null && item.TryGetComponent(out ItemDrop drop) && p.Length == 2 && int.TryParse(p[1], out int amount) && amount > 0)
            {
                cost.Add(new Piece.Requirement { m_resItem = drop, m_amount = amount, m_recover = true });
            }
            else Overseer.logger.LogWarning($"The guild ledger's cost has a part that makes no sense: {part}");
        }

        return cost.ToArray();
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class AddLedger
{
    private static void Postfix(ZNetScene __instance) => LedgerPrefab.Add(__instance);
}
