using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Every machine Overseer reports on adds itself here when the game loads it and removes itself when it unloads.
/// Nothing ever searches the world: the report only walks these sets, and only while it is open.
/// </summary>
internal static class Registry
{
    public static readonly HashSet<Fireplace> Fires = new();
    public static readonly HashSet<Smelter> Smelters = new();
    public static readonly HashSet<Fermenter> Fermenters = new();
    public static readonly HashSet<Beehive> Beehives = new();
    public static readonly HashSet<CookingStation> CookingStations = new();
    public static readonly HashSet<Container> Containers = new();
    public static readonly HashSet<Ship> Ships = new();

    /// <summary>The holds of carts and ships. Never counted as base storage.</summary>
    public static readonly HashSet<Container> Cargo = new();
    public static readonly HashSet<Turret> Turrets = new();
    public static readonly HashSet<ShieldGenerator> Shields = new();
    public static readonly HashSet<SapCollector> SapCollectors = new();
    public static readonly HashSet<TeleportWorld> Portals = new();
    public static readonly HashSet<Pickable> Crops = new();
    public static readonly HashSet<CraftingStation> Stations = new();
    public static readonly HashSet<Bed> Beds = new();
    public static readonly HashSet<OverseerTotem> Totems = new();
    public static readonly HashSet<Tameable> Animals = new();
    public static readonly HashSet<OverseerExtension> Extensions = new();

    /// <summary>Pieces seen below full health, fed by load and health-change events, so repairs never walk every piece.
    /// Entries can be stale (healed or gone); users check and drop them.</summary>
    public static readonly HashSet<WearNTear> Damaged = new();

    /// <summary>Goes up whenever an extension loads or unloads, so Overseers know to count theirs again.</summary>
    public static int ExtensionVersion;

    private static HashSet<string>? cropNames;
    private static int cropPrefabs;

    internal static void Add(MonoBehaviour machine)
    {
        bool added = machine switch
        {
            Fireplace f => Fires.Add(f),
            Smelter s => Smelters.Add(s) && ++SmelterVersion > 0,
            Fermenter f => Fermenters.Add(f),
            Beehive b => Beehives.Add(b),
            CookingStation c => CookingStations.Add(c),
            Container c => IsBaseStorage(c) ? Containers.Add(c) && ++chestVersion > 0 : Base.Cargo.Is(c) && Cargo.Add(c),
            Ship s => Ships.Add(s),
            TeleportWorld t => Portals.Add(t),
            Pickable p => (IsCrop(p) || IsBush(p)) && Crops.Add(p),
            CraftingStation c => Stations.Add(c),
            Bed b => Beds.Add(b),
            Tameable t => Animals.Add(t) && ++AnimalVersion > 0,
            Turret t => Turrets.Add(t),
            ShieldGenerator s => Shields.Add(s),
            SapCollector s => SapCollectors.Add(s),
            _ => false
        };

        if (added)
        {
            if (machine is Container) Access.ChestLoaded();
            Tracker.Attach(machine);
            OverseerApi.OnMachineLoaded(machine);
        }
    }

    /// <summary>
    /// Somebody built it. Ruins, camps and treasure chests that came with the world are nobody's base, however close they stand.
    /// Things that aren't pieces, such as animals and crops, always count, but not what can break: vines on a rock are the world's.
    /// </summary>
    internal static bool Built(Component c) => !Overseer.onlyBuilt.Value ||
        (c.GetComponentInParent<Piece>() is { } piece ? piece.IsPlacedByPlayer() : c is not WearNTear);

    /// <summary>The same for a wall or anything else that can break, without looking for its piece.</summary>
    internal static bool Built(WearNTear w) => !Overseer.onlyBuilt.Value ||
        (w.m_piece is { } piece && piece != null ? piece.IsPlacedByPlayer() : Built((Component)w));

    /// <summary>A new chest only knows who built it a moment after it is there.</summary>
    internal static void Signed(Container c)
    {
        if (Containers.Contains(c)) chestVersion++;
    }

    // Each Overseer's chests, kept until a chest loads or unloads, or an Overseer, setting or ward changes, so jobs don't go over
    // every loaded chest in the world each time they look for one.
    private static int chestVersion;
    internal static int ChestVersion => chestVersion;

    /// <summary>Goes up when a smelter, kiln or other converter loads or unloads.</summary>
    internal static int SmelterVersion;

    /// <summary>Goes up when an animal loads, unloads or is born.</summary>
    internal static int AnimalVersion;
    private static readonly Dictionary<OverseerTotem, (int version, int totems, int config, int access, List<Container> list)> chestsIn = new();

    /// <summary>The base storage inside this Overseer's range. Don't change the list; check entries for null.</summary>
    internal static List<Container> ChestsIn(OverseerTotem totem)
    {
        // Ranges, and which of two Overseers a chest belongs to, follow the extensions, the settings and the wards.
        if (chestsIn.TryGetValue(totem, out (int version, int totems, int config, int access, List<Container> list) known) && known.version == chestVersion &&
            known.totems == ExtensionVersion && known.config == Overseer.ConfigVersion && known.access == Access.Version)
        {
            return known.list;
        }

        var list = new List<Container>();
        foreach (Container c in Containers)
        {
            if (c != null && Built(c) && totem.Keeps(c.transform.position)) list.Add(c);
        }

        if (chestsIn.Count > 8) Forget(chestsIn);

        chestsIn[totem] = (chestVersion, ExtensionVersion, Overseer.ConfigVersion, Access.Version, list);
        return list;
    }

    /// <summary>Lets go of what is kept for Overseers that were unloaded or taken down.</summary>
    internal static void Forget<T>(Dictionary<OverseerTotem, T> kept)
    {
        List<OverseerTotem>? gone = null;
        foreach (OverseerTotem t in kept.Keys) if (t == null) (gone ??= new List<OverseerTotem>()).Add(t!);
        if (gone != null) foreach (OverseerTotem t in gone) kept.Remove(t);
    }

    internal static void Remove(MonoBehaviour machine)
    {
        switch (machine)
        {
            case Fireplace f: Fires.Remove(f); break;
            case Smelter s: Smelters.Remove(s); SmelterVersion++; break;
            case Fermenter f: Fermenters.Remove(f); break;
            case Beehive b: Beehives.Remove(b); break;
            case CookingStation c: CookingStations.Remove(c); break;
            case Container c:
                if (Containers.Remove(c)) chestVersion++;
                else Cargo.Remove(c);
                break;
            case Ship s: Ships.Remove(s); break;
            case TeleportWorld t: Portals.Remove(t); break;
            case Pickable p: Crops.Remove(p); break;
            case CraftingStation c: Stations.Remove(c); break;
            case Bed b: Beds.Remove(b); break;
            case Tameable t: Animals.Remove(t); AnimalVersion++; break;
            case Turret t: Turrets.Remove(t); break;
            case ShieldGenerator s: Shields.Remove(s); break;
            case SapCollector s: SapCollectors.Remove(s); break;
        }

        OverseerApi.OnMachineUnloaded(machine);
    }

    /// <summary>Chests and other storage built as pieces. Ship and cart holds, graves and drops are left out.</summary>
    private static bool IsBaseStorage(Container c)
    {
        return c.m_rootObjectOverride == null && c.GetComponent<Piece>() != null && c.GetComponent<TombStone>() == null &&
               c.GetComponentInParent<Incinerator>() == null; // what goes into an obliterator is meant to be destroyed
    }

    /// <summary>Crops are the grown form of something planted with the cultivator, so wild berries are left out.</summary>
    internal static bool IsCrop(Pickable p)
    {
        if (ZNetScene.instance == null) return false;
        if (cropNames == null || cropPrefabs != ZNetScene.instance.m_prefabs.Count) // other mods may add theirs late
        {
            cropPrefabs = ZNetScene.instance.m_prefabs.Count;
            cropNames = new HashSet<string>();
            saplings = new Dictionary<string, GameObject>();
            seedCrops.Clear();
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
            {
                Plant? plant = prefab != null ? prefab.GetComponent<Plant>() : null;
                if (plant == null || plant.m_grownPrefabs == null)
                {
                    continue;
                }

                foreach (GameObject grown in plant.m_grownPrefabs)
                {
                    if (grown != null && grown.GetComponent<Pickable>() != null)
                    {
                        cropNames.Add(grown.name);
                        saplings[grown.name] = plant.gameObject;
                        NoteSeed(plant.GetComponent<Piece>(), grown.GetComponent<Pickable>());
                    }
                }
            }
        }

        return cropNames.Contains(Utils.GetPrefabName(p.gameObject));
    }

    /// <summary>Something that bears again and can be built, as with mods that let you plant berry bushes. Who built it is only known a moment later.</summary>
    private static bool IsBush(Pickable p) => p.m_respawnTimeMinutes > 0f && p.GetComponent<Piece>() != null;

    /// <summary>Bears again after picking, and stands where it does because somebody planted it.</summary>
    internal static bool BearsAgain(Pickable p) =>
        p.m_respawnTimeMinutes > 0f && (p.GetComponent<Piece>() is { } piece ? piece.IsPlacedByPlayer() : IsCrop(p));

    internal static void ResetCropNames()
    {
        cropNames = null;
        saplings = null;
    }

    private static Dictionary<string, GameObject>? saplings;

    // Crops that are planted to get something else, by shared name: a carrot grows carrot seeds.
    private static readonly HashSet<string> seedCrops = new();

    private static void NoteSeed(Piece? piece, Pickable grown)
    {
        if (piece == null || grown.m_itemPrefab == null || grown.m_itemPrefab.GetComponent<ItemDrop>() is not { } made) return;
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem != null && req.m_resItem.Shared() != made.Shared()) seedCrops.Add(req.m_resItem.Shared());
        }
    }

    /// <summary>This item is planted to grow something else. With the last one eaten its field would stand still.</summary>
    internal static bool GrowsSeeds(string item) => seedCrops.Contains(item);

    /// <summary>What was planted to grow this crop, to plant it again after harvesting.</summary>
    internal static GameObject? SaplingFor(Pickable crop)
    {
        IsCrop(crop);
        return saplings != null && saplings.TryGetValue(Utils.GetPrefabName(crop.gameObject), out GameObject sapling) ? sapling : null;
    }

    internal static bool IsLive(MonoBehaviour? m)
    {
        if (m == null)
        {
            return false;
        }

        ZNetView? nview = m.GetComponentInParent<ZNetView>();
        return nview.Live();
    }
}

/// <summary>Removes a machine from the registry when the game unloads or destroys it.</summary>
internal sealed class Tracker : MonoBehaviour
{
    private readonly List<MonoBehaviour> machines = new(1);

    public static void Attach(MonoBehaviour machine)
    {
        Tracker tracker = machine.gameObject.GetComponent<Tracker>() ?? machine.gameObject.AddComponent<Tracker>();
        tracker.machines.Add(machine);
    }

    private void OnDestroy()
    {
        foreach (MonoBehaviour machine in machines)
        {
            Registry.Remove(machine);
        }

        machines.Clear();
    }
}

[HarmonyPatch]
internal static class RegisterOnLoad
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        Type[] types =
        {
            typeof(Fireplace), typeof(Smelter), typeof(Fermenter), typeof(Beehive), typeof(CookingStation), typeof(Container), typeof(Ship),
            typeof(TeleportWorld), typeof(Pickable), typeof(CraftingStation), typeof(Bed), typeof(Tameable),
            typeof(Turret), typeof(ShieldGenerator), typeof(SapCollector)
        };
        foreach (Type type in types)
        {
            // Looked up quietly: most machines set up in Awake, crafting stations in Start.
            MethodInfo? awake = Find(type, "Awake") ?? Find(type, "Start");
            if (awake != null)
            {
                yield return awake;
            }
            else
            {
                Overseer.logger.LogWarning($"No Awake on {type.Name}; it won't be listed in the report.");
            }
        }
    }

    private static MethodInfo? Find(Type type, string name)
    {
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
        {
            if (method.Name == name && method.GetParameters().Length == 0)
            {
                return method;
            }
        }

        return null;
    }

    private static void Postfix(MonoBehaviour __instance)
    {
        // Build previews and other copies with no network object are not real machines.
        if (Registry.IsLive(__instance))
        {
            Registry.Add(__instance);
        }
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class ResetCropsOnScene
{
    private static void Prefix() => Registry.ResetCropNames();
}

/// <summary>Notes damaged pieces as they load or their health changes (for everyone in range, owner or not).</summary>
[HarmonyPatch]
internal static class NoteDamage
{
    [HarmonyPostfix, HarmonyPatch(typeof(WearNTear), nameof(WearNTear.Awake))]
    private static void Loaded(WearNTear __instance)
    {
        Note(__instance);
        Seats.Loaded(__instance);
        Climbs.Loaded(__instance);
        Guild.Hall.Loaded(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(WearNTear), nameof(WearNTear.RPC_HealthChanged))]
    private static void Changed(WearNTear __instance) => Note(__instance);

    private static void Note(WearNTear w)
    {
        if (w.m_healthPercentage < 0.999f && w.m_nview.Live()) Registry.Damaged.Add(w);
        else if (Registry.Damaged.Count > 0) Registry.Damaged.Remove(w);
    }

    /// <summary>Gone with the area or destroyed. Without this every ruin ever walked past would stay on the list.</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(WearNTear), nameof(WearNTear.OnDestroy))]
    private static void Unloaded(WearNTear __instance)
    {
        if (Registry.Damaged.Count > 0) Registry.Damaged.Remove(__instance);
    }
}
