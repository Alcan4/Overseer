using System.Collections.Generic;
using Overseer.Base;
using Overseer.Links;
using UnityEngine;

namespace Overseer.Report;

/// <summary>Looks at what stands in the base and what state it is in.</summary>
internal sealed partial class Snapshot
{
    private void CollectHome(Player player)
    {
        HashSet<string> members = Integrations.Members();
        var present = new HashSet<string>();
        foreach (Player p in Player.GetAllPlayers())
        {
            if (p == null || !totem.Contains(p.transform.position))
            {
                continue;
            }

            string name = p.GetPlayerName();
            present.Add(name);
            string line = $"{name}  {Text.Color(Text.T("hp", Mathf.RoundToInt(p.GetHealthPercentage() * 100f)), Text.Dim)}";
            if (p.IsSleeping())
            {
                line += "  " + Text.Color(Text.T("sleeping"), Text.Dim);
            }

            if (members.Contains(name))
            {
                line += "  " + Text.Color(Text.T("member"), Text.Gold);
            }

            home.Add(line);
        }

        var away = new List<string>();
        foreach (string member in members)
        {
            if (!present.Contains(member))
            {
                away.Add(member);
            }
        }

        Head(Tab.Home, Text.T("home_present", home.Count));
        Lines(Tab.Home, home, Text.T("home_nobody"));
        if (members.Count > 0)
        {
            Head(Tab.Home, Text.T("home_away", away.Count));
            Lines(Tab.Home, away, Text.T("home_all_in"));
        }

        if (Integrations.ComfortTweaks && totem.Contains(player.transform.position))
        {
            Head(Tab.Home, Text.T("comfort_head"));
            Plain(Tab.Home, Text.T("comfort_here", Integrations.Comfort(player)));
        }

        Counts[Tab.Home] = home.Count;
    }

    private void Lines(Tab tab, List<string> lines, string empty)
    {
        if (lines.Count == 0)
        {
            Empty(tab, empty);
            return;
        }

        foreach (string line in lines)
        {
            Plain(tab, line);
        }
    }

    internal static bool IsTorch(Fireplace f)
    {
        string n = f.m_name.ToLowerInvariant();
        return n.Contains("torch") || n.Contains("sconce") || n.Contains("brazier") || n.Contains("lantern");
    }

    private void Need(ItemDrop? fuel, float missing)
    {
        if (fuel == null || missing < 1f)
        {
            return;
        }

        string name = fuel.Shared();
        fuelNeeded.TryGetValue(name, out int have);
        fuelNeeded[name] = have + Mathf.FloorToInt(missing);
    }

    private readonly List<(string name, Component c, string line)> lowFuel = new();

    private void CollectFuel()
    {
        foreach (Fireplace f in Registry.Fires)
        {
            if (!Ours(f) || f.m_infiniteFuel || !f.m_canRefill || f.m_fuelItem == null || !f.m_nview.Live()) continue;
            float fuel = f.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel);
            Need(f.m_fuelItem, f.m_maxFuel - fuel);
            if (Overseer.includeTorches.Value || !IsTorch(f)) Fuel(f, f.m_name, fuel, f.m_maxFuel, f.m_fuelItem);
        }

        foreach (Smelter s in Registry.Smelters)
        {
            if (!Ours(s) || s.m_fuelItem == null || !s.m_nview.Live()) continue;
            float fuel = s.GetFuel();
            Need(s.m_fuelItem, s.m_maxFuel - fuel);
            Fuel(s, s.m_name, fuel, s.m_maxFuel, s.m_fuelItem);
        }

        foreach (CookingStation c in Registry.CookingStations)
        {
            if (!Ours(c) || !c.m_useFuel || c.m_fuelItem == null || !c.m_nview.Live()) continue;
            float fuel = c.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel);
            Need(c.m_fuelItem, c.m_maxFuel - fuel);
            Fuel(c, c.m_name, fuel, c.m_maxFuel, c.m_fuelItem);
        }

        foreach (Turret t in Registry.Turrets)
        {
            if (Automation.IsOwnTurret(t) && Ours(t)) Fuel(t, t.m_name, t.GetAmmo(), t.m_maxAmmo, Automation.LoadedAmmo(t));
        }

        foreach (ShieldGenerator s in Registry.Shields)
        {
            if (Ours(s) && s.m_nview.Live() && s.m_fuelItems.Count > 0) Fuel(s, s.m_name, s.GetFuel(), s.m_maxFuel, null);
        }

        Counts[Tab.Fuel] = lowFuel.Count;
    }

    /// <summary>Notes a machine that is running low.</summary>
    private void Fuel(Component c, string name, float fuel, float max, ItemDrop? item)
    {
        if (fuel < max * Overseer.lowFuelThreshold.Value) lowFuel.Add((Text.Localize(name), c, FuelLine(fuel, max, item, Where(c))));
    }

    private string FuelLine(float fuel, float max, ItemDrop? fuelItem, string where)
    {
        if (alertsOnly) return "";
        return $"{Text.Color($"{Mathf.FloorToInt(fuel)}/{max:0}{(fuelItem != null ? " " + Text.Item(fuelItem) : "")}", Text.Warn)}  {Text.Color(where, Text.Dim)}";
    }

    private int choreCount;

    private void Chore(string id, string title, Component c, string line, bool counts = true, string color = "")
    {
        G(Tab.Chores, id, title, color).Add(c, line);
        if (counts)
        {
            choreCount++;
        }
    }

    private void CollectChores()
    {
        // Real chores first, then the dim "could be doing something" groups.
        CollectFinished();
        List<(CookingStation c, int n)> burnt = CollectFood();
        CollectCrops();
        CollectIdle(burnt);
    }

    private void CollectFinished()
    {
        foreach (Fermenter f in Registry.Fermenters)
        {
            if (!Ours(f) || !f.m_nview.Live()) continue;
            switch (f.GetStatus())
            {
                case Fermenter.Status.Ready:
                    Chore("mead", Text.T("g_mead_ready"), f, $"{Text.Localize(f.GetContentName())}  {Text.Color(Where(f), Text.Dim)}");
                    break;
                case Fermenter.Status.Exposed:
                    Chore("exposed", Text.T("g_barrel_exposed"), f, Text.Color(Where(f), Text.Dim));
                    break;
            }
        }

        foreach (Beehive b in Registry.Beehives)
        {
            if (Ours(b) && b.m_nview.Live() && b.GetHoneyLevel() >= b.m_maxHoney) Chore("honey_full", Text.T("g_honey_full"), b, Text.Color(Where(b), Text.Dim));
        }

        foreach (SapCollector s in Registry.SapCollectors)
        {
            if (Ours(s) && s.m_nview.Live() && s.GetLevel() >= s.m_maxLevel) Chore("sap_full", Text.T("g_sap_full"), s, Text.Color(Where(s), Text.Dim));
        }

        foreach (Smelter s in Registry.Smelters)
        {
            if (!Ours(s) || !s.m_nview.Live() || s.m_fuelItem == null) continue;
            int queue = s.GetQueueSize();
            if (queue > 0 && s.GetFuel() < 1f)
            {
                Chore("stalled", Text.T("g_smelter_stalled"), s,
                    $"{Text.Localize(s.m_name)}  {Text.T("queued", queue)}  {Text.Color(Where(s), Text.Dim)}");
            }
        }
    }

    /// <summary>Food that is done. Returns where some is burnt already.</summary>
    private List<(CookingStation c, int n)> CollectFood()
    {
        var burnt = new List<(CookingStation c, int n)>();
        foreach (CookingStation c in Registry.CookingStations)
        {
            if (!Ours(c) || !c.m_nview.Live()) continue;
            int done = 0, black = 0;
            string burntName = c.m_overCookedItem != null ? c.m_overCookedItem.name : "";
            for (int i = 0; i < c.m_slots.Length; i++)
            {
                c.GetSlot(i, out string item, out float _, out CookingStation.Status status, out bool _);
                if (item.Length == 0) continue;
                if (status == CookingStation.Status.Burnt || item == burntName) black++;
                else if (status == CookingStation.Status.Done) done++;
            }

            if (black > 0) burnt.Add((c, black));
            if (done == 0) continue;
            string line = $"{Text.Localize(c.m_name)}  ×{done}  {Text.Color(Where(c), Text.Dim)}";
            if (c.m_canOvercookItems) Chore("burning", Text.T("g_food_burning"), c, line, color: Text.Warn);
            else Chore("food", Text.T("g_food_ready"), c, line);
        }

        return burnt;
    }

    /// <summary>Ripe crops. Each kind counts as one chore, not one per plant.</summary>
    private void CollectCrops()
    {
        var kinds = new HashSet<string>();
        foreach (Pickable p in Registry.Crops)
        {
            if (!Ours(p) || !p.m_nview.Live() || !p.CanBePicked()) continue;
            string name = Text.Localize(p.GetHoverName());
            Chore("crop_" + name, Text.T("g_crops", name), p, Text.Color(Where(p), Text.Dim), counts: kinds.Add(name));
        }
    }

    private void CollectIdle(List<(CookingStation c, int n)> burnt)
    {
        foreach (Beehive b in Registry.Beehives)
        {
            if (!Ours(b) || !b.m_nview.Live()) continue;
            int honey = b.GetHoneyLevel();
            if (honey > 0 && honey < b.m_maxHoney)
            {
                Chore("honey", Text.T("g_honey"), b, $"{honey}/{b.m_maxHoney}  {Text.Color(Where(b), Text.Dim)}", false, Text.Dim);
            }
        }

        foreach ((CookingStation c, int n) in burnt)
        {
            Chore("burnt", Text.T("g_food_burnt"), c, $"{Text.Localize(c.m_name)}  ×{n}  {Text.Color(Where(c), Text.Dim)}", false, Text.Dim);
        }

        foreach (Smelter s in Registry.Smelters)
        {
            if (Ours(s) && s.m_nview.Live() && Kiln.Queued(s) == 0)
            {
                Chore("idle", Text.T("g_smelter_idle"), s, $"{Text.Localize(s.m_name)}  {Text.Color(Where(s), Text.Dim)}", false, Text.Dim);
            }
        }

        foreach (Fermenter f in Registry.Fermenters)
        {
            if (Ours(f) && f.m_nview.Live() && f.GetStatus() == Fermenter.Status.Empty)
            {
                Chore("barrel_empty", Text.T("g_barrel_empty"), f, Text.Color(Where(f), Text.Dim), false, Text.Dim);
            }
        }
    }

    private void CollectStorage()
    {
        foreach (Container c in Registry.ChestsIn(totem))
        {
            if (!In(c) || !Access.Mine(c) || !c.m_nview.Live())
            {
                continue;
            }

            Inventory inv = c.GetInventory();
            if (inv == null)
            {
                continue;
            }

            chests++;
            int empty = inv.GetEmptySlots();
            emptySlots += empty;
            totalSlots += inv.GetWidth() * inv.GetHeight();
            if (empty == 0)
            {
                fullChests.Add(c);
            }

            if (alertsOnly) continue;
            foreach (ItemDrop.ItemData item in inv.GetAllItems())
            {
                if (!stock.TryGetValue(item.m_shared.m_name, out Stored? s)) stock[item.m_shared.m_name] = s = new Stored();
                s.Add(c, item.m_stack);
            }
        }

        Counts[Tab.Storage] = fullChests.Count;
    }

    private readonly List<Container> fullChests = new();

    private static readonly System.Diagnostics.Stopwatch repairWatch = new();

    /// <summary>
    /// The HUD alert only needs the damaged ones, and those are already known: no walk over every piece.
    /// After a raid that can still be hundreds, so in slices too.
    /// </summary>
    private bool CountDamaged()
    {
        float limit = Overseer.repairThreshold.Value, r2 = totem.Radius * totem.Radius;
        if (repairIndex == 0) known.AddRange(Registry.Damaged);
        repairWatch.Restart();
        while (repairIndex < known.Count)
        {
            if ((repairIndex & 7) == 0 && repairWatch.Elapsed.TotalMilliseconds > 0.3) return false;
            WearNTear w = known[repairIndex++];
            if (w == null || !w.m_nview.Live()) continue;
            Vector3 d = w.transform.position - center;
            float hp = w.GetHealthPercentage();
            if (d.x * d.x + d.z * d.z <= r2 && hp < limit && Registry.Built(w) && totem.Keeps(w.transform.position)) damaged.Add((hp, w));
        }

        known.Clear();
        return true;
    }

    private bool CollectRepairs()
    {
        if (alertsOnly) return CountDamaged();

        // A slice per frame within a small time budget; a cheap distance test first, since most loaded pieces are elsewhere.
        List<WearNTear> all = WearNTear.s_allInstances;
        float threshold = Overseer.repairThreshold.Value;
        float r = totem.Radius, r2 = r * r;
        repairWatch.Restart();
        int end = Mathf.Min(all.Count, repairIndex + RepairSlice);
        for (; repairIndex < end; repairIndex++)
        {
            if ((repairIndex & 15) == 0 && repairWatch.Elapsed.TotalMilliseconds > 0.5)
            {
                return false;
            }

            WearNTear w = all[repairIndex];
            if (w == null)
            {
                continue;
            }

            Vector3 d = w.transform.position - center;
            if (d.x * d.x + d.z * d.z > r2 || !w.m_nview.Live())
            {
                continue;
            }

            if (!Registry.Built(w)) continue; // a ruin
            pieceCount++;
            float hp = w.GetHealthPercentage();
            if (hp < threshold && totem.Keeps(w.transform.position))
            {
                damaged.Add((hp, w));
            }

            // Out in the rain without a roof: the game wears these down to half health. (Known after it last rained.)
            if (w.m_noRoofWear && !w.m_haveRoof && hp > 0.5f && Overseer.featWeather.Value)
            {
                weathering.Add(w);
            }
        }

        return repairIndex >= all.Count;
    }

    private readonly List<Ship> ships = new();
    private readonly List<TeleportWorld> portals = new();

    private void CollectShipsAndPortals()
    {
        foreach (Ship s in Registry.Ships)
        {
            if (In(s) && s.m_nview.Live())
            {
                ships.Add(s);
            }
        }

        foreach (TeleportWorld t in Registry.Portals)
        {
            if (In(t) && t.m_nview.Live())
            {
                portals.Add(t);
            }
        }

        Counts[Tab.Ships] = ships.Count + portals.Count;
    }

    private void CollectAnimals()
    {
        int hungry = 0, tame = 0;
        foreach (Tameable t in Registry.Animals)
        {
            if (t == null || !t.m_nview.Live() || !t.IsTamed() || !Ours(t))
            {
                continue;
            }

            tame++;
            Character? ch = t.GetComponent<Character>();
            string name = ch != null ? Text.Localize(ch.GetHoverName()) : Utils.GetPrefabName(t.gameObject);
            float health = ch != null ? ch.GetHealthPercentage() : 1f;
            string hp = ch != null ? Text.Color($"{Mathf.RoundToInt(health * 100f)}%", health < 0.5f ? Text.Warn : Text.Dim) : "";
            string line = $"{name}  {hp}  {Text.Color(Where(t), Text.Dim)}";
            if (t.IsHungry())
            {
                hungry++;
                G(Tab.Animals, "hungry", Text.T("g_hungry"), Text.Warn).Add(t, line);
            }
            else
            {
                G(Tab.Animals, "fed_" + name, name, Text.Dim).Add(t, line);
            }
        }

        For(Tab.Animals).Insert(0, new TextBlock("<color=orange>" + Text.T("animals_head", tame) + "</color>\n"));
        if (tame == 0)
        {
            Empty(Tab.Animals, Text.T("animals_none"));
        }

        Counts[Tab.Animals] = hungry;
    }

    internal void AddDiagnosable(List<GameObject> list)
    {
        foreach (Fireplace f in Registry.Fires) if (Ours(f) && !IsTorch(f)) list.Add(f.gameObject);
        foreach (Smelter s in Registry.Smelters) if (Ours(s)) list.Add(s.gameObject);
        foreach (Fermenter f in Registry.Fermenters) if (Ours(f)) list.Add(f.gameObject);
        foreach (Beehive b in Registry.Beehives) if (Ours(b)) list.Add(b.gameObject);
        foreach (CraftingStation c in Registry.Stations) if (Ours(c)) list.Add(c.gameObject);
        foreach (Bed b in Registry.Beds) if (Ours(b)) list.Add(b.gameObject);
    }

    internal Vector3 Center => center;
}
