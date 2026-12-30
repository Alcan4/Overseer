using System.Collections.Generic;
using HarmonyLib;
using PieceManager;
using UnityEngine;

namespace Overseer.Base;

/// <summary>One biome's extension: what it is called, what it is made of and what it looks like.</summary>
internal sealed class ExtensionDef
{
    public ExtensionDef(int level, string prefab, string key, (string item, int amount)[] cost, CraftingTable station)
    {
        Level = level;
        Prefab = prefab;
        Key = key;
        Cost = cost;
        Station = station;
    }

    /// <summary>The Overseer level this extension brings the base to: 2 for the Black Forest up to 7 for the Ashlands.</summary>
    public int Level { get; }
    public string Prefab { get; }
    public string Key { get; }
    public (string item, int amount)[] Cost { get; }
    public CraftingTable Station { get; }

    public BuildPiece? Piece { get; set; }

    public GameObject? Prefab3D => Piece?.Prefab;
}

/// <summary>
/// The extensions an Overseer grows with, one per biome, built within a few metres of it like workbench extensions.
/// Their prefabs come from the "overseer" asset bundle: two meshes each, sharing the Overseer's texture and materials.
/// </summary>
internal static class Extensions
{
    public const float Range = 6f;

    public static readonly ExtensionDef[] All =
    {
        new(2, "piece_overseer_tally", "ext_tally", new[] { ("FineWood", 10), ("Copper", 4), ("TrollHide", 2) }, CraftingTable.Workbench),
        new(3, "piece_overseer_guck", "ext_guck", new[] { ("Iron", 6), ("Guck", 8), ("ElderBark", 10) }, CraftingTable.Forge),
        new(4, "piece_overseer_horn", "ext_horn", new[] { ("Silver", 6), ("FreezeGland", 6), ("Crystal", 3) }, CraftingTable.Forge),
        new(5, "piece_overseer_drum", "ext_drum", new[] { ("BlackMetal", 6), ("LoxPelt", 4), ("GoblinTotem", 1) }, CraftingTable.Forge),
        new(6, "piece_overseer_wisp", "ext_wisp", new[] { ("Wisp", 6), ("BlackCore", 1), ("YggdrasilWood", 10) }, CraftingTable.BlackForge),
        new(7, "piece_overseer_engine", "ext_engine", new[] { ("FlametalNew", 10), ("BlackMetal", 10), ("Eitr", 10) }, CraftingTable.BlackForge),
        new(8, "piece_overseer_frost", "ext_frost", new[] { ("FrostCore", 10), ("Gold", 6), ("FrozenFuel", 5), ("Frostwood", 10) }, CraftingTable.BlackForge)
    };

    private static bool dressed;

    public static ExtensionDef? ForLevel(int level) => level >= 2 && level - 2 < All.Length ? All[level - 2] : null;

    /// <summary>Called from the plugin's Awake: hands each extension's prefab to PieceManager.</summary>
    public static void Register()
    {
        foreach (ExtensionDef def in All)
        {
            var build = new BuildPiece("overseer", def.Prefab);
            GameObject prefab = build.Prefab;

            // The game swaps between these as the piece wears down; the model looks the same throughout.
            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_worn = wear.m_broken = wear.m_new;
            wear.m_health = 600f + 200f * def.Level;

            prefab.AddComponent<OverseerExtension>().Level = def.Level;

            foreach ((string item, int amount) in def.Cost)
            {
                build.RequiredItems.Add(item, amount, true);
            }

            build.Category.Set(BuildPieceCategory.Misc);
            build.Crafting.Set(def.Station);
            def.Piece = build;
        }
    }

    /// <summary>Gives the Wisp Beacon the mist clearing of the game's wisp fountain, once the game's prefabs are loaded.</summary>
    public static void Dress(ZNetScene scene)
    {
        if (dressed)
        {
            return;
        }

        dressed = true;
        Transform? model = ForLevel(6)?.Prefab3D is { } beacon ? beacon.transform.Find("model") : null;
        ParticleSystemForceField? field = null;
        foreach (string name in new[] { "piece_Demister", "piece_groundtorch_mist" })
        {
            GameObject? source = scene.GetPrefab(name);
            field = source != null ? source.GetComponentInChildren<ParticleSystemForceField>(true) : null;
            if (field != null) break;
        }

        if (model == null || field == null)
        {
            Overseer.logger.LogWarning("No wisp fountain found to borrow from; the Wisp Beacon won't clear the mist.");
            return;
        }

        // Copied under an inactive stand-in, so nothing wakes up before it is stripped down to the mist clearing.
        var temp = new GameObject("overseer_copy");
        temp.SetActive(false);
        GameObject copy = Object.Instantiate(field.gameObject, temp.transform, false);
        copy.name = "demister";
        for (int i = copy.transform.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
        }

        foreach (Component c in copy.GetComponents<Component>())
        {
            if (c is Light || c is MeshRenderer || c is MeshFilter || c is Collider)
            {
                Object.DestroyImmediate(c);
            }
        }

        copy.transform.SetParent(model, false);
        Object.Destroy(temp);
        copy.transform.localPosition = new Vector3(0f, 0.95f, 0f); // the wisp's place
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one; // its range is in metres
        copy.layer = model.gameObject.layer;
    }

    /// <summary>The Overseer an extension at this point would join, if any.</summary>
    public static OverseerTotem? TotemNear(Vector3 point)
    {
        OverseerTotem? best = null;
        float bestD = Range * Range;
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid)
            {
                continue;
            }

            float d = (totem.transform.position - point).sqrMagnitude;
            if (d <= bestD)
            {
                bestD = d;
                best = totem;
            }
        }

        return best;
    }
}

/// <summary>One built extension. It finds its Overseer by distance; the Overseer counts the extensions around it.</summary>
public class OverseerExtension : MonoBehaviour, Hoverable
{
    public int Level;

    private ZNetView nview = null!;
    private ParticleSystemForceField? demister;
    private int seenVersion = -1, seenConfig = -1;

    internal bool Valid => nview.Live();

    internal ZNetView NView => nview;

    private void Awake()
    {
        nview = GetComponent<ZNetView>();
        if (nview == null || nview.GetZDO() == null)
        {
            return; // build preview
        }

        demister = GetComponentInChildren<ParticleSystemForceField>(true);
        if (demister != null)
        {
            demister.gameObject.SetActive(false); // only once it's linked to an Overseer
        }

        Registry.Extensions.Add(this);
        Registry.ExtensionVersion++;
    }

    private void OnDestroy()
    {
        if (Registry.Extensions.Remove(this))
        {
            Registry.ExtensionVersion++;
        }
    }

    private void Update()
    {
        // Only the Wisp Beacon has work to do: keep the mist cleared across the whole base.
        // Only after an Overseer or extension loads, unloads or a setting changes.
        if (demister == null || (seenVersion == Registry.ExtensionVersion && seenConfig == Overseer.ConfigVersion))
        {
            return;
        }

        seenVersion = Registry.ExtensionVersion;
        seenConfig = Overseer.ConfigVersion;
        OverseerTotem? totem = Extensions.TotemNear(transform.position);
        bool on = Overseer.modEnabled.Value && Overseer.featMist.Value && totem != null && Tiers.Has(totem.Tier, Tiers.Mist);
        if (demister.gameObject.activeSelf != on)
        {
            demister.gameObject.SetActive(on);
        }

        if (on)
        {
            // The field is centred on the beacon, a few metres from the Overseer, so reach a little further.
            demister.endRange = totem!.Radius + Extensions.Range;
        }
    }

    public string GetHoverName() => Localization.instance.Localize("$ov_" + (Extensions.ForLevel(Level)?.Key ?? "ext_tally"));

    public float GetHoverOffset() => 0f;

    public string GetHoverText()
    {
        if (!Valid)
        {
            return "";
        }

        OverseerTotem? totem = Extensions.TotemNear(transform.position);
        if (totem != null)
        {
            Connections.Show(this, Connections.ExtensionPoint(transform), Connections.TotemPoint(totem));
        }

        string state;
        if (totem == null)
        {
            state = Text.Color(Text.T("ext_unlinked", Extensions.Range.ToString("0")), Text.Warn);
        }
        else if (totem.Tier >= Level)
        {
            state = Text.Color(Text.T("ext_linked"), Text.Good) + "\n" + Text.Color(Text.T("hover_unlocks", OverseerTotem.UnlockList(Level)), Text.Dim);
        }
        else
        {
            ExtensionDef? missing = Extensions.ForLevel(totem.Tier + 1);
            state = Text.Color(Text.T("ext_waiting", missing != null ? Text.T(missing.Key) : "?"), Text.Warn);
        }

        return Lines.Wrap(GetHoverName() + "\n" + state);
    }
}

/// <summary>Extensions only go near an Overseer, one of each kind per Overseer.</summary>
[HarmonyPatch(typeof(Player), nameof(Player.UpdatePlacementGhost))]
internal static class ExtensionPlacement
{
    internal static string? Blocked(GameObject ghost)
    {
        OverseerExtension? ext = ghost.GetComponent<OverseerExtension>();
        if (ext == null)
        {
            return null;
        }

        OverseerTotem? totem = Extensions.TotemNear(ghost.transform.position);
        if (totem == null)
        {
            return Text.T("ext_need_overseer", Extensions.Range.ToString("0"));
        }

        return totem.HasExtension(ext.Level) ? Text.T("ext_already") : null;
    }

    private static void Postfix(Player __instance)
    {
        GameObject? ghost = __instance.m_placementGhost;
        if (ghost != null && ghost.activeSelf && ghost.GetComponent<OverseerExtension>() != null &&
            Extensions.TotemNear(ghost.transform.position) is { } near)
        {
            Connections.Show(ghost, Connections.ExtensionPoint(ghost.transform), Connections.TotemPoint(near));
        }

        if (ghost == null || __instance.m_placementStatus != Player.PlacementStatus.Valid || Blocked(ghost) == null)
        {
            return;
        }

        __instance.m_placementStatus = Player.PlacementStatus.Invalid;
        __instance.SetPlacementGhostValid(false);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
internal static class ExtensionPlacementMessage
{
    private static bool Prefix(Player __instance, Piece piece, ref bool __result)
    {
        if (piece == null || piece.GetComponent<OverseerExtension>() == null || __instance.m_placementGhost == null)
        {
            return true;
        }

        string? why = ExtensionPlacement.Blocked(__instance.m_placementGhost);
        if (why == null)
        {
            return true;
        }

        Text.Center(__instance, why);
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class DressExtensions
{
    /// <summary>Warns about item names in the defaults or config that this game version doesn't have.</summary>
    private static void CheckNames(ZNetScene scene)
    {
        var names = new List<string>();
        foreach (ExtensionDef def in Extensions.All)
        {
            foreach ((string item, int _) in def.Cost) names.Add(item);
        }

        foreach ((string p, float _, int _) in Rules.Offerings) names.Add(p);
        foreach ((string p, float _, int _) in Rules.Surplus) names.Add(p);
        foreach ((string p, float _, int _) in Rules.Trophies) names.Add(p);
        if (Rules.Requests.Items != null) names.AddRange(Rules.Requests.Items.Keys);
        if (Rules.Raids.Monsters != null) foreach (List<string> who in Rules.Raids.Monsters.Values) if (who != null) names.AddRange(who);

        var missing = names.FindAll(n => scene.GetPrefab(n) == null);
        if (missing.Count > 0)
        {
            Overseer.logger.LogWarning("These items don't exist in this game version and are skipped: " + string.Join(", ", missing));
        }
    }

    [HarmonyPriority(Priority.Low)]
    private static void Postfix(ZNetScene __instance)
    {
        Extensions.Dress(__instance);
        Connections.Find(__instance);
        Greylings.Dress(__instance);
        Seats.Learn(__instance);
        CheckNames(__instance);
    }
}
