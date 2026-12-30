using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Overseer.Guild;

/// <summary>
/// The graves of adventurers: a real thing in the world somewhere in the biome they died in, marked on the map. Whoever opens one in
/// time gets what was lost there, and the adventurer is home at once. All of it is in this file and Graves in GuildState; the rule
/// "rescue" switches it off, which only means that nobody leaves a new one.
/// </summary>
internal static class Rescue
{
    public const string Prefab = "Overseer_Grave";
    private const string Model = "Player_tombstone", Opened = "Overseer_GuildRescued";
    private const float Edge = 9800f, Dry = 31.5f; // metres from the middle of the world; height, water is at 30
    private const double Budget = 0.4; // ms at a time
    private const int GiveUp = 20000; // tries

    internal static readonly int IdKey = "overseer_guild_grave".GetStableHashCode(), NameKey = "overseer_guild_name".GetStableHashCode(), LootKey = "overseer_guild_loot".GetStableHashCode(),
        UntilKey = "overseer_guild_until".GetStableHashCode(), LedgerKey = "overseer_guild_home".GetStableHashCode();

    private static GameObject? prefab;
    private static readonly Dictionary<string, (Minimap.PinData pin, double until, string who)> marks = new();
    private static readonly HashSet<string> opened = new();
    private static readonly List<string> over = new();
    private static Minimap? map;
    private static readonly Dictionary<string, int> tries = new();
    private static readonly Stopwatch watch = new();
    private static readonly System.Random random = new();
    private static readonly List<ZDO> found = new();

    public static bool Marking => marks.Count > 0;

    // ---------------------------------------------------------------- a place for it

    /// <summary>Looks for a place for one grave that has none yet, a little at a time. Only on the PC that runs the ledger; true if the state changed.</summary>
    public static bool Dig(GuildState state, Vector3 ledger)
    {
        Grave? grave = state.Graves.Find(g => !g.Placed);
        if (grave == null || WorldGenerator.instance == null || ZDOMan.instance == null) return false;
        if (!Enum.TryParse(grave.Biome, out Heightmap.Biome biome)) return state.Graves.Remove(grave);
        tries.TryGetValue(grave.Id, out int tried);
        watch.Restart();
        while (watch.Elapsed.TotalMilliseconds < Budget)
        {
            if (tried >= GiveUp) // this world has no such place
            {
                tries.Remove(grave.Id);
                return state.Graves.Remove(grave);
            }

            // Near the guild first, then further and further out.
            float far = 200f + (float)random.NextDouble() * Math.Min(2f * Edge, 300f + 10f * tried++), angle = (float)(random.NextDouble() * Math.PI * 2);
            float x = ledger.x + Mathf.Cos(angle) * far, z = ledger.z + Mathf.Sin(angle) * far;
            if (x * x + z * z > Edge * Edge || !Good(biome, x, z, out float height)) continue;
            grave.Placed = true;
            grave.X = x;
            grave.Z = z;
            tries.Remove(grave.Id);
            Put(grave, state.Name(grave.Who), state.Crew[grave.Who].DeadUntil, new Vector3(x, height, z), ledger);
            return true;
        }

        tries[grave.Id] = tried;
        return false;
    }

    /// <summary>In this biome, dry, not too steep, and not lava.</summary>
    internal static bool Good(Heightmap.Biome biome, float x, float z, out float height)
    {
        WorldGenerator world = WorldGenerator.instance;
        height = 0f;
        if (world.GetBiome(x, z) != biome) return false;
        height = world.GetHeight(x, z);
        if (height < Dry || Mathf.Abs(world.GetHeight(x + 3f, z) - height) > 1.5f || Mathf.Abs(world.GetHeight(x, z + 3f) - height) > 1.5f) return false;
        return biome != Heightmap.Biome.AshLands || !ZoneSystem.IsLavaPreHeightmap(new Vector3(x, height, z), 0.2f);
    }

    /// <summary>The place is far away, so it is only written into the world; the game makes the thing itself once somebody is near.</summary>
    private static void Put(Grave grave, string name, double until, Vector3 at, Vector3 ledger)
    {
        int hash = Prefab.GetStableHashCode();
        ZDO zdo = ZDOMan.instance.CreateNewZDO(at, hash);
        zdo.Persistent = true;
        zdo.Type = ZDO.ObjectType.Default;
        zdo.SetPrefab(hash);
        zdo.Set(IdKey, grave.Id);
        zdo.Set(NameKey, name);
        zdo.Set(LootKey, GuildState.Things(grave.Loot));
        zdo.Set(UntilKey, ((long)until).ToString());
        zdo.Set(LedgerKey, ledger);
    }

    // ---------------------------------------------------------------- the map

    /// <summary>Marks this guild's graves on this player's map. The marks stay when the ledger is too far away to know about.</summary>
    public static void Mark(GuildState state)
    {
        if (state.Graves.Count == 0 || Minimap.instance == null) return;
        NewMap();
        foreach (Grave g in state.Graves)
        {
            if (!g.Placed || opened.Contains(g.Id) || marks.ContainsKey(g.Id)) continue;
            marks[g.Id] = (Pin(new Vector3(g.X, 0f, g.Z), state.Name(g.Who)), state.Crew[g.Who].DeadUntil, state.Name(g.Who));
        }
    }

    private static Minimap.PinData Pin(Vector3 at, string who) => Minimap.instance.AddPin(at, Minimap.PinType.Death, Words.T("grave_pin", who), false, false);

    /// <summary>Another language: the marks get their names in it.</summary>
    public static void Rename()
    {
        if (marks.Count == 0 || map == null || !ReferenceEquals(map, Minimap.instance)) return;
        foreach (string id in new List<string>(marks.Keys))
        {
            (Minimap.PinData pin, double until, string who) = marks[id];
            map.RemovePin(pin);
            marks[id] = (Pin(pin.m_pos, who), until, who);
        }
    }

    /// <summary>Takes off the marks of graves whose time is over.</summary>
    public static void Tick()
    {
        NewMap();
        if (marks.Count == 0 || ZNet.instance == null) return;
        double now = ZNet.instance.GetTimeSeconds();
        over.Clear();
        foreach (var kv in marks) if (now > kv.Value.until) over.Add(kv.Key);
        foreach (string id in over) Unmark(id);
    }

    private static void NewMap()
    {
        if (ReferenceEquals(map, Minimap.instance)) return;
        map = Minimap.instance; // another world, and its map knows nothing of our marks
        marks.Clear();
        opened.Clear();
        tries.Clear();
    }

    /// <summary>The guild was switched off.</summary>
    public static void UnmarkAll()
    {
        foreach (string id in new List<string>(marks.Keys)) Unmark(id);
    }

    private static void Unmark(string id)
    {
        if (!marks.TryGetValue(id, out var mark)) return;
        marks.Remove(id);
        if (Minimap.instance != null) Minimap.instance.RemovePin(mark.pin);
    }

    // ---------------------------------------------------------------- somebody got there

    /// <summary>Tells everyone; the one that runs the guild's ledger, or the server if nobody does, brings the adventurer home.</summary>
    public static void Tell(string id, string who, Vector3 ledger) => ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Opened, id, who, ledger);

    public static void Listen() => ZRoutedRpc.instance.Register<string, string, Vector3>(Opened, Heard);

    private static void Heard(long sender, string id, string who, Vector3 ledger)
    {
        opened.Add(id); // a ledger here may only hear of it later
        Unmark(id);
        Player.m_localPlayer?.Message(MessageHud.MessageType.Center, Words.T("rescued", who));
        // The ledger is most likely far away, so there is only what is written about it. Its own number changes when the world is loaded
        // again, but it can't move.
        ZDO? zdo = At(ledger, GuildLedger.Prefab, null, id);
        if (zdo == null || !zdo.IsOwner() && !(ZNet.instance.IsServer() && !zdo.HasOwner())) return;
        if (!zdo.IsOwner()) zdo.SetOwner(ZDOMan.GetSessionID());
        GuildState state = GuildLedger.Read(zdo);
        if (state.Rescue(id, ZNet.instance.GetTimeSeconds())) GuildLedger.Write(zdo, state);
    }

    /// <summary>Whoever lay there is home by itself. What can't be found here is gone as soon as somebody comes near.</summary>
    public static void Fill(Grave grave)
    {
        tries.Remove(grave.Id);
        if (!grave.Placed) return;
        ZDO? zdo = At(new Vector3(grave.X, 0f, grave.Z), Prefab.GetStableHashCode(), grave.Id, null);
        if (zdo == null) return;
        zdo.SetOwner(ZDOMan.GetSessionID());
        ZDOMan.instance.DestroyZDO(zdo);
    }

    /// <summary>What is written about the grave with this name, or the ledger that knows of it, in the zone of this place.</summary>
    private static ZDO? At(Vector3 place, int kind, string? grave, string? knows)
    {
        found.Clear();
        ZDOMan.instance.FindObjects(ZoneSystem.GetZone(place), found, new HashSet<ZoneSystem.SectorIndex>());
        ZDO? it = found.Find(z => z.GetPrefab() == kind && (grave == null || z.GetString(IdKey, "") == grave) && (knows == null || GuildLedger.Read(z).Graves.Exists(g => g.Id == knows)));
        found.Clear();
        return it;
    }

    // ---------------------------------------------------------------- the thing itself

    /// <summary>Always there, also when switched off: a world may still have some.</summary>
    public static void Add(ZNetScene scene, Transform shelf)
    {
        if (prefab == null) prefab = Make(scene, shelf);
        if (prefab == null) return;
        int hash = Prefab.GetStableHashCode();
        if (scene.m_namedPrefabs.ContainsKey(hash)) return;
        scene.m_prefabs.Add(prefab);
        scene.m_namedPrefabs.Add(hash, prefab);
    }

    /// <summary>Looks like a player's tombstone, and is nothing else of it.</summary>
    private static GameObject? Make(ZNetScene scene, Transform shelf)
    {
        GameObject model = scene.GetPrefab(Model);
        if (model == null)
        {
            Overseer.logger.LogError($"{Model} is missing, so there are no graves.");
            return null;
        }

        GameObject copy = Object.Instantiate(model, shelf, false);
        copy.name = Prefab;
        foreach (Canvas text in copy.GetComponentsInChildren<Canvas>(true)) if (text.gameObject != copy) Object.DestroyImmediate(text.gameObject);
        for (int round = 0; round < 3; round++) // some can only go after others
        {
            foreach (Component c in copy.GetComponentsInChildren<Component>(true)) if (c != null && c is not (Transform or ZNetView or MeshFilter or Renderer or Collider or Light or ParticleSystem)) Object.DestroyImmediate(c);
        }

        ZNetView view = copy.GetComponent<ZNetView>();
        view.m_persistent = true;
        view.m_distant = false;
        view.m_type = ZDO.ObjectType.Default;
        copy.AddComponent<AdventurerGrave>();
        return copy;
    }
}

/// <summary>A grave somebody is near.</summary>
public class AdventurerGrave : MonoBehaviour, Hoverable, Interactable
{
    private const string Open = "Overseer_GuildOpen";
    private static int ground; // set in Awake, Unity allows it no earlier
    private ZNetView nview = null!;
    private bool opened;

    private void Awake()
    {
        if (ground == 0) ground = LayerMask.GetMask("terrain");
        nview = GetComponent<ZNetView>();
        if (nview == null || nview.GetZDO() == null) return;
        nview.Register(Open, Opened);
        InvokeRepeating(nameof(Settle), 0.5f, 5f);
    }

    private double Left => double.TryParse(nview.GetZDO().GetString(Rescue.UntilKey, "0"), out double until) ? until - ZNet.instance.GetTimeSeconds() : 0;

    /// <summary>Onto the real ground, which may have been dug since; and away once its time is over.</summary>
    private void Settle()
    {
        if (!nview.IsValid()) return;
        if (Left <= 0)
        {
            if (!nview.HasOwner()) nview.ClaimOwnership();
            if (nview.IsOwner()) nview.Destroy();
            return;
        }

        Vector3 at = transform.position;
        if (Physics.Raycast(new Vector3(at.x, at.y + 200f, at.z), Vector3.down, out RaycastHit hit, 400f, ground)) transform.position = hit.point;
    }

    /// <summary>Only the PC that runs it opens it, so that two players can't both get the loot.</summary>
    private void Opened(long sender)
    {
        if (opened || !nview.IsOwner()) return;
        opened = true;
        ZDO zdo = nview.GetZDO();
        var loot = new Dictionary<string, int>();
        GuildState.Things(zdo.GetString(Rescue.LootKey, ""), loot);
        GuildLedger.Spill(loot, transform.position + Vector3.up);
        Rescue.Tell(zdo.GetString(Rescue.IdKey, ""), zdo.GetString(Rescue.NameKey, "?"), zdo.GetVec3(Rescue.LedgerKey, Vector3.zero));
        nview.Destroy();
    }

    private string Name => nview.GetZDO().GetString(Rescue.NameKey, "?");

    public string GetHoverName() => nview.IsValid() ? Words.T("grave", Name) : "";

    public float GetHoverOffset() => 0f;

    public string GetHoverText() => !nview.IsValid() ? "" : GetHoverName() + "\n" + Words.T("grave_left", Words.Time(Math.Max(0, Left))) + Localization.instance.Localize("\n[<color=yellow><b>$KEY_Use</b></color>] $ov_guild_rescue");

    public bool Interact(Humanoid user, bool hold, bool alt)
    {
        if (hold || !nview.IsValid() || user != Player.m_localPlayer) return false;
        if (!nview.HasOwner()) nview.ClaimOwnership();
        nview.InvokeRPC(Open);
        return true;
    }

    public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
}
