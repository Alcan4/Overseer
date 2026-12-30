using System;
using System.Collections.Generic;
using Overseer.Base;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// What the player built around a ledger: chests, seats by a burning fire, and how cosy those are. All pieces are only looked through
/// again when one near it was built, loaded or taken down.
/// </summary>
internal sealed class Hall
{
    private const float ByTheFire = 5f, Again = 60f, ScanAgain = 300f;
    private const int MostSeats = 12, Judged = GuildState.Members;

    [Flags]
    private enum Kind : byte { Nothing = 0, Chest = 1, Seat = 2, Fire = 4, Shelf = 8, Armour = 16 }

    private static readonly Dictionary<int, Kind> kinds = new(); // by prefab, so each kind of piece is only searched once
    private static readonly List<Piece> pieces = new();

    private readonly Transform ledger;
    private readonly List<Container> chests = new();
    private readonly List<Chair> chairs = new(), warm = new();
    private readonly List<Fireplace> fires = new();
    private readonly List<ItemStand> shelves = new();
    private readonly List<ArmorStand> armours = new();
    private int burning = -1, wards = -1, settings = -1;
    private bool stale = true;
    private float nextScan, nextComfort;

    public Hall(Transform ledger) => this.ledger = ledger;

    /// <summary>Slots in all chests here, whoever runs them.</summary>
    public int Storage { get; private set; }

    /// <summary>At the least cosy of the first few seats.</summary>
    public int Comfort { get; private set; }

    /// <summary>Seats by a fire that burns, the nearest to the ledger first.</summary>
    public List<Chair> Seats => warm;

    /// <summary>Every few seconds.</summary>
    public void Look()
    {
        bool changed = false;
        if (stale || Time.time > nextScan || wards != Access.Version || settings != Overseer.ConfigVersion || Gone())
        {
            stale = false;
            wards = Access.Version;
            settings = Overseer.ConfigVersion;
            nextScan = Time.time + ScanAgain;
            Scan();
            changed = true;
        }

        Storage = 0;
        foreach (Container c in chests) if (Used(c)) Storage += c.m_width * c.m_height;
        int now = 0;
        for (int i = 0; i < fires.Count; i++) if (fires[i] != null && fires[i].IsBurning()) now = now * 31 + i + 1;
        if (now != burning || changed)
        {
            burning = now;
            changed = true;
            warm.Clear();
            foreach (Chair c in chairs) if (c != null && warm.Count < MostSeats && fires.Exists(f => f != null && Near(f, c) && f.IsBurning())) warm.Add(c);
        }

        if (!changed && Time.time < nextComfort) return;
        nextComfort = Time.time + Again;
        Comfort = 0;
        for (int i = 0; i < warm.Count && i < Judged; i++)
        {
            Vector3 at = warm[i].m_attachPoint.position;
            Cover.GetCoverForPoint(at + Vector3.up * 0.8f, out float cover, out bool roof, 0.5f);
            int cosy = SE_Rested.CalculateComfortLevel(roof && cover >= 0.8f, at);
            Comfort = i == 0 ? cosy : Math.Min(Comfort, cosy);
        }
    }

    /// <summary>A piece was built or loaded, perhaps near a ledger.</summary>
    internal static void Loaded(WearNTear piece)
    {
        if (GuildLedger.All.Count == 0) return;
        Vector3 at = piece.transform.position;
        float range = Overseer.guildRange.Value;
        foreach (GuildLedger guild in GuildLedger.All) if ((guild.transform.position - at).sqrMagnitude <= range * range) guild.Hall.stale = true;
    }

    /// <summary>Something it knew was taken down.</summary>
    private bool Gone()
    {
        foreach (Container c in chests) if (c == null) return true;
        foreach (Chair c in chairs) if (c == null) return true;
        foreach (Fireplace f in fires) if (f == null) return true;
        foreach (ItemStand s in shelves) if (s == null) return true;
        foreach (ArmorStand a in armours) if (a == null) return true;
        return false;
    }

    private static bool Near(Fireplace fire, Chair chair)
    {
        Vector3 d = fire.transform.position - chair.m_attachPoint.position;
        return Mathf.Abs(d.y) < 3f && d.x * d.x + d.z * d.z < ByTheFire * ByTheFire;
    }

    private void Scan()
    {
        chests.Clear();
        chairs.Clear();
        fires.Clear();
        shelves.Clear();
        armours.Clear();
        Vector3 at = ledger.position;
        Access.Guard here = Access.GuardAt(at);
        pieces.Clear();
        Piece.GetAllPiecesInRadius(at, Overseer.guildRange.Value, pieces);
        foreach (Piece piece in pieces)
        {
            if (piece.m_nview == null || piece.m_nview.GetZDO() is not { } zdo) continue;
            int prefab = zdo.GetPrefab();
            if (!kinds.TryGetValue(prefab, out Kind kind)) kinds[prefab] = kind = What(piece);
            if (kind == Kind.Nothing) continue;
            if ((kind & Kind.Fire) != 0 && piece.TryGetComponent(out Fireplace fire)) fires.Add(fire);
            if ((kind & Kind.Seat) != 0) foreach (Chair c in piece.GetComponentsInChildren<Chair>()) if (c.m_attachPoint != null) chairs.Add(c);
            if ((kind & Kind.Shelf) != 0 && piece.TryGetComponent(out ItemStand shelf)) shelves.Add(shelf);
            if ((kind & Kind.Armour) != 0 && piece.TryGetComponent(out ArmorStand armour)) armours.Add(armour);
            if ((kind & Kind.Chest) != 0 && piece.TryGetComponent(out Container chest) && Ours(chest) && here.Within(Access.GuardAt(chest.transform.position)))
            {
                chests.Add(chest);
            }
        }

        pieces.Clear();
        chests.Sort((a, b) => Order(a.transform.position, b.transform.position, at));
        chairs.Sort((a, b) => Order(a.m_attachPoint.position, b.m_attachPoint.position, at));
    }

    /// <summary>The nearer first, and the same for every player.</summary>
    private static int Order(Vector3 a, Vector3 b, Vector3 from)
    {
        int near = (a - from).sqrMagnitude.CompareTo((b - from).sqrMagnitude);
        return near != 0 ? near : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z);
    }

    private static Kind What(Piece piece)
    {
        var kind = Kind.Nothing;
        if (piece.GetComponent<Fireplace>() != null) kind |= Kind.Fire;
        if (piece.GetComponent<Container>() is { } chest && chest != null && chest.m_wagon == null) kind |= Kind.Chest;
        if (piece.GetComponentInChildren<Chair>(true) is { m_inShip: false }) kind |= Kind.Seat;
        if (piece.GetComponent<ItemStand>() != null) kind |= Kind.Shelf;
        if (piece.GetComponent<ArmorStand>() != null) kind |= Kind.Armour;
        return kind;
    }

    /// <summary>One a player built for everybody.</summary>
    private static bool Ours(Container chest) =>
        chest != null && chest.m_nview.Live() && chest.m_piece != null && chest.m_piece.IsPlacedByPlayer() && chest.m_privacy == Container.PrivacySetting.Public;

    private static bool Used(Container chest) => Ours(chest) && Rules.Chest(chest); // hands off and the rules can change at any time

    /// <summary>This PC may change it now.</summary>
    internal static bool Free(Container chest) => Used(chest) && chest.m_nview.IsOwner() && !chest.IsInUse();

    /// <summary>All chests here, also those another player has open.</summary>
    internal IEnumerable<Container> Every
    {
        get
        {
            foreach (Container c in chests) if (Used(c)) yield return c;
        }
    }

    /// <summary>The chests this PC may change now: another player may have the others open.</summary>
    public IEnumerable<Container> Chests()
    {
        foreach (Container c in chests) if (Free(c)) yield return c;
    }

    /// <summary>
    /// One food out of the chests for somebody who lacks this much health: the plainest that is enough, else the best there is.
    /// Gives back what it heals, which is the health the food gives a player.
    /// </summary>
    public float Eat(float missing)
    {
        Container? from = null;
        ItemDrop.ItemData? best = null;
        foreach (Container chest in Chests())
        {
            foreach (ItemDrop.ItemData item in chest.GetInventory().GetAllItems())
            {
                ItemDrop.ItemData.SharedData s = item.m_shared;
                if (s.m_itemType != ItemDrop.ItemData.ItemType.Consumable || s.m_isDrink || s.m_food <= 0f) continue;
                if (best != null)
                {
                    float had = best.m_shared.m_food;
                    if (had >= missing ? s.m_food < missing || s.m_food >= had : s.m_food <= had) continue;
                }

                best = item;
                from = chest;
            }
        }

        if (best == null) return 0f;
        float heals = best.m_shared.m_food;
        from!.GetInventory().RemoveItem(best, 1);
        return heals;
    }

    /// <summary>The weakest healing mead in the chests, or none.</summary>
    private (Container chest, ItemDrop.ItemData mead)? Mead(out int many)
    {
        many = 0;
        (Container, ItemDrop.ItemData)? found = null;
        float least = float.MaxValue;
        foreach (Container chest in Chests())
        {
            foreach (ItemDrop.ItemData item in chest.GetInventory().GetAllItems())
            {
                ItemDrop.ItemData.SharedData s = item.m_shared;
                if (s.m_itemType != ItemDrop.ItemData.ItemType.Consumable || s.m_food > 0f || s.m_consumeStatusEffect is not SE_Stats effect) continue;
                float heals = effect.m_healthUpFront + effect.m_healthOverTime;
                if (heals <= 0f) continue;
                many += item.m_stack;
                if (heals >= least) continue;
                least = heals;
                found = (chest, item);
            }
        }

        return found;
    }

    public int Meads()
    {
        Mead(out int many);
        return many;
    }

    /// <summary>Uses one up. False when there is none.</summary>
    public bool Drink() => Mead(out _) is { } it && it.chest.GetInventory().RemoveItem(it.mead, 1);

    /// <summary>The armour on each stand with any, the best first. As when it was new: that is all a stand tells.</summary>
    public List<float> Armour()
    {
        var sums = new List<float>();
        foreach (ArmorStand stand in armours)
        {
            if (stand == null || stand.m_nview == null || !stand.m_nview.IsValid()) continue;
            float sum = 0f;
            for (int i = 0; i < stand.m_slots.Count; i++)
            {
                int item = stand.GetAttachedItem(i);
                if (item != 0 && ObjectDB.instance.TryGetItemPrefab(item, out GameObject prefab) && prefab.TryGetComponent(out ItemDrop drop) && Worn(drop.m_itemData.m_shared.m_itemType)) sum += drop.m_itemData.m_shared.m_armor;
            }

            if (sum > 0f) sums.Add(sum);
        }

        sums.Sort((a, b) => b.CompareTo(a));
        return sums;
    }

    private static bool Worn(ItemDrop.ItemData.ItemType type) =>
        type is ItemDrop.ItemData.ItemType.Helmet or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Legs or ItemDrop.ItemData.ItemType.Shoulder;

    /// <summary>How many different ones of these trophies hang here.</summary>
    public int Trophies(HashSet<int> of)
    {
        var seen = new HashSet<int>();
        foreach (ItemStand shelf in shelves) if (shelf != null && shelf.m_nview != null && shelf.m_nview.IsValid() && shelf.GetAttachedItem() is var item && of.Contains(item)) seen.Add(item);
        return seen.Count;
    }

    /// <summary>The first seats nobody sits on, up to this many. They are kept free of the base's minions for a while.</summary>
    public void Free(int many, List<Chair> into)
    {
        into.Clear();
        foreach (Chair c in warm)
        {
            if (into.Count >= many) return;
            if (c == null || c.IsInUse() || Base.Seats.Taken(c)) continue;
            Base.Seats.Avoid(c, 20f);
            into.Add(c);
        }
    }
}
