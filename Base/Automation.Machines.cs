using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>Fires, ovens, smelters, kilns and fermenters: what goes into them.</summary>
internal static partial class Automation
{
    // ---------------------------------------------------------------- fuel

    private static int FireMissing(Fireplace f) => Mathf.FloorToInt(f.m_maxFuel - f.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel));

    /// <summary>What the game does with fuel for a fire, with the sparks a frame later.</summary>
    internal static void AddFuel(CookingStation c, int n)
    {
        if (!c.m_nview.IsOwner())
        {
            for (int i = 0; i < n; i++) c.m_nview.InvokeRPC("RPC_AddFuel");
            return;
        }

        c.SetFuel(c.GetFuel() + n);
        Effects.Show(c.m_fuelAddedEffects, c.transform); // once, not for each piece of wood
    }

    internal static void AddFuel(Fireplace f, int n)
    {
        if (!f.m_nview.IsOwner())
        {
            f.m_nview.InvokeRPC("RPC_AddFuelAmount", (float)n);
            return;
        }

        ZDO zdo = f.m_nview.GetZDO();
        zdo.Set(ZDOVars.s_fuel, Mathf.Clamp(zdo.GetFloat(ZDOVars.s_fuel) + n, 0f, f.m_maxFuel));
        Effects.Show(f.m_fuelAddedEffects, f.transform);
        // The flame; the game looks at each fire every other second anyway.
        Effects.Soon(() =>
        {
            if (f != null && f.m_nview.Live()) f.UpdateState();
        });
    }

    private static int CookerMissing(CookingStation c) => Mathf.FloorToInt(c.m_maxFuel - c.m_nview.GetZDO().GetFloat(ZDOVars.s_fuel));

    private static IEnumerator<object?> FuelFires(OverseerTotem totem)
    {
        foreach (Fireplace f in Snap(Registry.Fires))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (f == null || f.m_infiniteFuel || !f.m_canRefill || f.m_fuelItem == null || !f.m_nview.Live() || !Allowed(totem, f) ||
                FireMissing(f) < 1)
            {
                continue;
            }

            string fuel = f.m_fuelItem.Shared();
            if (RemoteWork.InChests(totem, fuel) <= 0)
            {
                Greylings.Missing(totem, JobFuel, f, fuel);
                continue;
            }

            SendFuel(totem, f, fuel);
        }
    }

    private static IEnumerator<object?> FuelOvens(OverseerTotem totem)
    {
        foreach (CookingStation c in Snap(Registry.CookingStations))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (c == null || !c.m_useFuel || c.m_fuelItem == null || !c.m_nview.Live() || !Allowed(totem, c) || CookerMissing(c) < 1)
            {
                continue;
            }

            string fuel = c.m_fuelItem.Shared();
            if (RemoteWork.InChests(totem, fuel) <= 0)
            {
                Greylings.Missing(totem, JobFuel, c, fuel);
                continue;
            }

            SendFuel(totem, c, fuel);
        }
    }

    private static void SendFuel(OverseerTotem totem, CookingStation c, string fuel, Hands? hands = null) =>
        Do(totem, c, JobFuel, c, From(totem, fuel, Access.Dest.Machine(c), hands), c.transform.position,
            () => c != null && c.m_nview.IsValid() && CookerMissing(c) >= 1, () =>
        {
            if (c == null || !c.m_nview.IsValid()) return;
            int got = Take(totem, fuel, CookerMissing(c), Access.Dest.Machine(c), hands);
            if (got > 0) AddFuel(c, got);
            BaseLog.Did(totem, JobFuel, fuel, got, c.transform.position);
        }, fuel, hands: hands);

    // Apart from the loop: what the job holds on to would be made for each one looked at, not only for those with work.
    private static void SendFuel(OverseerTotem totem, Fireplace f, string fuel, Hands? hands = null) =>
        Do(totem, f, JobFuel, f, From(totem, fuel, Access.Dest.Machine(f), hands), f.transform.position,
            () => f != null && f.m_nview.IsValid() && FireMissing(f) >= 1, () =>
        {
            if (f == null || !f.m_nview.IsValid()) return;
            int got = Take(totem, fuel, FireMissing(f), Access.Dest.Machine(f), hands);
            if (got > 0) AddFuel(f, got);
            BaseLog.Did(totem, JobFuel, fuel, got, f.transform.position);
        }, fuel, hands: hands);

    // ---------------------------------------------------------------- smelting

    private static readonly HashSet<string> fuelNames = new();
    private static readonly Dictionary<Smelter, (string? fuel, bool mixed)> fuelMade = new();
    private static int fuelVersion = -1;

    /// <summary>
    /// The fuel this machine makes for other machines (a charcoal kiln's coal, a frigid kiln's liquid frost), or null.
    /// Those only get loaded for as much as the base's other machines will burn.
    /// </summary>
    internal static string? FuelMade(Smelter s) => KilnKind(s).fuel;

    /// <summary>A fuel maker that also makes other things, or that has to be fuelled itself. Only other mods have those.</summary>
    internal static bool Mixed(Smelter s) => KilnKind(s).mixed;

    private static (string? fuel, bool mixed) KilnKind(Smelter s)
    {
        // Worked out again only when a machine loads or unloads.
        if (fuelVersion != Registry.SmelterVersion)
        {
            fuelVersion = Registry.SmelterVersion;
            fuelMade.Clear();
            fuelNames.Clear();
            foreach (Smelter other in Registry.Smelters)
            {
                if (other != null && other.m_fuelItem != null) fuelNames.Add(Names.Of(other.m_fuelItem));
            }
        }

        if (fuelMade.TryGetValue(s, out (string? fuel, bool mixed) kind))
        {
            return kind;
        }

        foreach (Smelter.ItemConversion c in s.m_conversion)
        {
            // A charcoal kiln counts even with nothing around that burns coal: it would turn all the base's wood into coal.
            // So does a frigid kiln: what burns its liquid frost, a frost foundry, is a cooking station to the game.
            if (c.m_to != null && ((c.m_from == null && Kiln.NoOre(s)) || fuelNames.Contains(Names.Of(c.m_to)) ||
                (c.m_from != null && Names.Of(c.m_from) == PlainWood)))
            {
                kind.fuel = Names.Of(c.m_to);
                break;
            }
        }

        if (kind.fuel != null && !Kiln.NoOre(s))
        {
            kind.mixed = (s.m_fuelItem != null && s.m_maxFuel > 0) || s.m_conversion.Exists(c => c.m_from != null && c.m_to != null && Names.Of(c.m_to) != kind.fuel);
        }

        fuelMade[s] = kind;
        return kind;
    }

    private static bool Makes(Smelter.ItemConversion conv, string? product) => product != null && conv.m_to != null && Names.Of(conv.m_to) == product;

    internal static bool MakesCoal(Smelter s) => FuelMade(s) != null;

    private static bool Usable(OverseerTotem totem, Smelter s) => s != null && s.m_nview.Live() && Allowed(totem, s);

    /// <summary>Room for a few more, so nobody walks for every single piece of ore: that would keep a small crew busy all day.</summary>
    private static bool Roomy(Smelter s) => Kiln.Room(s) is var room && room > 0 && room >= Mathf.Min(3, Kiln.Holds(s));

    /// <summary>Something this smelter could take now: ore from the chests, or fuel for what it has queued.</summary>
    private static string? Wants(OverseerTotem totem, Smelter s)
    {
        if (Roomy(s))
        {
            string? fuel = FuelMade(s); // that is made by need, see Burn
            foreach (Smelter.ItemConversion conv in s.m_conversion)
            {
                if (conv.m_from != null && !Makes(conv, fuel) && RemoteWork.InChests(totem, conv.m_from.Shared()) > 0 && RoomFor(totem, s, conv) > 0)
                {
                    return conv.m_from.Shared();
                }
            }
        }

        return LacksFuel(s) && RemoteWork.InChests(totem, s.m_fuelItem.Shared()) > 0 ? s.m_fuelItem.Shared() : null;
    }

    /// <summary>It has less fuel than what is queued in it will burn.</summary>
    private static bool LacksFuel(Smelter s) =>
        s.m_fuelItem != null && s.GetQueueSize() > 0 && s.GetFuel() < s.GetQueueSize() * (float)s.m_fuelPerProduct && s.GetFuel() <= s.m_maxFuel - 1f;

    /// <summary>
    /// Queues ore like the game's own "add ore", but all at once with one effect instead of one effect and one log line
    /// per item. Through the game's call when someone else owns the machine.
    /// </summary>
    private static void AddOre(Smelter s, string prefab, int n)
    {
        if (n <= 0)
        {
            return;
        }

        Targets.Loaded();
        if (!s.m_nview.IsOwner())
        {
            for (int i = 0; i < n; i++) s.m_nview.InvokeRPC("RPC_AddOre", prefab, RemoteWork.Cheated);
            return;
        }

        for (int i = 0; i < n; i++) s.QueueOre(prefab, RemoteWork.Cheated);
        Effects.Show(s.m_oreAddedEffects, s.transform);
    }

    internal static void AddFuel(Smelter s, int n)
    {
        if (n <= 0)
        {
            return;
        }

        if (!s.m_nview.IsOwner())
        {
            for (int i = 0; i < n; i++) s.m_nview.InvokeRPC("RPC_AddFuel");
            return;
        }

        s.SetFuel(s.GetFuel() + n);
        Effects.Show(s.m_fuelAddedEffects, s.transform, true);
    }

    /// <summary>
    /// How much more of this the machine may be given: as much as it holds without a production target, else what the
    /// target still lacks. Charcoal for a target is only burned from plain wood, never from the finer kinds. Wood of any kind is
    /// for building: a machine of another mod that turns it into something, such as a sawmill, only gets it for a target.
    /// The same goes for gems: uncut ones are needed for building too, and cutting them is a gamble. And for what <see cref="Eats"/>.
    /// </summary>
    private static int RoomFor(OverseerTotem totem, Smelter s, Smelter.ItemConversion conv)
    {
        if (!Overseer.useGems.Value && Links.Gems.Is(conv.m_to)) return 0;
        int room = Targets.Room(totem, conv.m_to);
        return room == int.MaxValue ? IsWood(conv.m_from) || Links.Gems.Is(conv.m_to) || Eats(s, conv.m_from) ? 0 : room : Plain(s, conv) ? room : 0;
    }

    /// <summary>Another mod's machine that takes what is good for something else too, such as a compost heap that takes raw meat.</summary>
    private static bool Eats(Smelter s, ItemDrop? item) => item != null && Recipes.Useful(item) && Foreign.Is(s);

    private static readonly HashSet<string> woods = new();
    private static ZNetScene? woodsOf;

    /// <summary>One of the kinds of wood a charcoal kiln burns.</summary>
    private static bool IsWood(ItemDrop? item)
    {
        if (item == null) return false;
        if (woodsOf != ZNetScene.instance)
        {
            woodsOf = ZNetScene.instance;
            woods.Clear();
            woods.Add(PlainWood);
            GameObject? prefab = woodsOf != null ? woodsOf.GetPrefab("charcoal_kiln") : null;
            if (prefab != null && prefab.GetComponent<Smelter>() is { } kiln)
            {
                string? coal = kiln.m_conversion.Find(c => c.m_from != null && c.m_to != null && Names.Of(c.m_from) == PlainWood) is { } burnt
                    ? Names.Of(burnt.m_to)
                    : null;
                foreach (Smelter.ItemConversion c in kiln.m_conversion) if (c.m_from != null && Makes(c, coal)) woods.Add(Names.Of(c.m_from));
            }
        }

        return woods.Contains(Names.Of(item));
    }

    /// <summary>Plain wood, or anything at all that the machine doesn't make from plain wood too.</summary>
    private static bool Plain(Smelter s, Smelter.ItemConversion conv)
    {
        if (conv.m_from == null || Names.Of(conv.m_from) == PlainWood) return true;
        foreach (Smelter.ItemConversion c in s.m_conversion)
        {
            if (c.m_from != null && c.m_to != null && conv.m_to != null && Names.Of(c.m_from) == PlainWood && Makes(conv, Names.Of(c.m_to))) return false;
        }

        return true;
    }

    private const string PlainWood = "Wood";

    /// <summary>Ore first, then the fuel that ore needs.</summary>
    internal static void LoadSmelter(OverseerTotem totem, Smelter s)
    {
        Access.Dest to = Access.Dest.Machine(s);
        int free = s.m_maxOre - s.GetQueueSize();
        string? made = FuelMade(s);
        foreach (Smelter.ItemConversion conv in s.m_conversion)
        {
            if (free <= 0)
            {
                break;
            }

            if (conv.m_from == null || Makes(conv, made)) continue;

            int got = Take(totem, conv.m_from.Shared(), Mathf.Min(free, RoomFor(totem, s, conv)), to);
            AddOre(s, Names.Of(conv.m_from), got);
            BaseLog.Did(totem, JobSmelt, conv.m_from.Shared(), got, s.transform.position);

            free -= got;
        }

        if (s.m_fuelItem == null)
        {
            return;
        }

        int queued = s.m_maxOre - free;
        int fuelFor = Mathf.Min(Mathf.CeilToInt(queued * (float)s.m_fuelPerProduct - s.GetFuel()), Mathf.FloorToInt(s.m_maxFuel - s.GetFuel()));
        int fuel = fuelFor > 0 ? Take(totem, s.m_fuelItem.Shared(), fuelFor, to) : 0;
        AddFuel(s, fuel);
        BaseLog.Did(totem, JobSmelt, s.m_fuelItem.Shared(), fuel, s.transform.position);
    }

    /// <summary>
    /// Charcoal (or liquid frost) the base still needs: what the smelters that burn it will burn for what they have queued and what
    /// waits in the chests, and what ovens and foundries have room for, less the coal already there and what the kilns are already
    /// making. A production target comes on top: that much should be left over. <paramref name="toBurn"/> is the part without the target.
    /// </summary>
    internal static int CoalNeeded(OverseerTotem totem, string fuel, out int toBurn)
    {
        toBurn = 0;
        coalPerOre.Clear();
        oreWanted.Clear();
        kilns.Clear();
        int need = 0;
        string coalName = "";
        foreach (Smelter s in Registry.Smelters)
        {
            if (!Usable(totem, s))
            {
                continue;
            }

            if (FuelMade(s) is { } made)
            {
                if (made == fuel) kilns.Add(s);
                if (!Mixed(s)) continue;
            }

            if (s.m_fuelItem == null || Names.Of(s.m_fuelItem) != fuel)
            {
                continue;
            }

            coalName = s.m_fuelItem.Shared();
            need += Mathf.Max(0, Mathf.CeilToInt(s.GetQueueSize() * (float)s.m_fuelPerProduct - s.GetFuel()));
            foreach (Smelter.ItemConversion conv in s.m_conversion)
            {
                if (conv.m_from == null || Makes(conv, FuelMade(s))) continue;
                string ore = conv.m_from.Shared();
                coalPerOre[ore] = coalPerOre.TryGetValue(ore, out int had) ? Mathf.Min(had, s.m_fuelPerProduct) : s.m_fuelPerProduct;
                // Ore that stays in the chest because its target is met needs no coal.
                oreWanted[ore] = Mathf.Max(oreWanted.TryGetValue(ore, out int wanted) ? wanted : 0, RoomFor(totem, s, conv));
            }
        }

        foreach (CookingStation c in Registry.CookingStations)
        {
            if (c == null || !c.m_useFuel || c.m_fuelItem == null || Names.Of(c.m_fuelItem) != fuel || !c.m_nview.Live() || !Allowed(totem, c)) continue;
            coalName = c.m_fuelItem.Shared();
            need += Mathf.Max(0, CookerMissing(c));
        }

        int target = Targets.Of(totem, fuel);
        if (coalName.Length == 0)
        {
            if (target <= 0 || Tiers.ItemFor(fuel) is not { } made) return 0;
            coalName = made.Shared();
        }

        foreach (KeyValuePair<string, int> kv in coalPerOre)
        {
            need += Mathf.Min(RemoteWork.InChests(totem, kv.Key), oreWanted[kv.Key]) * kv.Value;
        }

        need -= RemoteWork.InChests(totem, coalName);
        foreach (Smelter kiln in kilns)
        {
            need -= Kiln.Making(kiln, fuel);
        }

        toBurn = need;
        return need + target;
    }

    // Each minion on its way to a kiln asks every other second, and one that takes a new round asks for each kiln that waits.
    private static readonly Dictionary<(OverseerTotem, string), ((int, int, int, int) state, float until, bool needed)> coalShort = new();

    /// <summary>Whether any is needed, as of the last second. Whoever loads a kiln works it out again.</summary>
    private static bool CoalShort(OverseerTotem totem, string fuel)
    {
        (int, int, int, int) state = (ChestCounts.Version, Targets.Loads, Registry.SmelterVersion, Targets.Version(totem));
        if (coalShort.TryGetValue((totem, fuel), out ((int, int, int, int) state, float until, bool needed) known) && known.state == state && Time.time < known.until) return known.needed;
        if (coalShort.Count >= 16) coalShort.Clear(); // bases left behind
        bool needed = CoalNeeded(totem, fuel, out _) > 0;
        coalShort[(totem, fuel)] = (state, Time.time + 1f, needed);
        return needed;
    }

    private static readonly Dictionary<string, int> coalPerOre = new(), oreWanted = new();
    private static readonly List<Smelter> kilns = new();

    /// <summary>Wood for as much coal as is needed, up to this much.</summary>
    internal static int LoadKiln(OverseerTotem totem, Smelter kiln, string fuel, int most = int.MaxValue)
    {
        int needed = CoalNeeded(totem, fuel, out int toBurn);
        int free = Mathf.Min(Kiln.Room(kiln), Mathf.Min(needed, most));
        int loaded = 0;
        Access.Dest to = Access.Dest.Machine(kiln);
        if (Kiln.NoOre(kiln))
        {
            if (free <= 0) return 0;
            string ice = kiln.m_fuelItem.Shared();
            int units = Take(totem, ice, free * kiln.m_fuelPerProduct, to);
            AddFuel(kiln, units);
            BaseLog.Did(totem, JobSmelt, ice, units, kiln.transform.position);
            return units / kiln.m_fuelPerProduct;
        }

        foreach (Smelter.ItemConversion conv in kiln.m_conversion)
        {
            if (free <= 0)
            {
                break;
            }

            if (conv.m_from == null || !Makes(conv, fuel)) continue;

            int got = Take(totem, conv.m_from.Shared(), Plain(kiln, conv) ? free : Mathf.Min(free, toBurn - loaded), to);
            AddOre(kiln, Names.Of(conv.m_from), got);
            BaseLog.Did(totem, JobSmelt, conv.m_from.Shared(), got, kiln.transform.position);

            free -= got;
            loaded += got;
        }

        return loaded;
    }

    private static string? KilnInput(OverseerTotem totem, Smelter kiln, string fuel, bool plainOnly)
    {
        if (Kiln.NoOre(kiln))
        {
            // Enough for at least one, or somebody would run for every single piece of ice.
            string ice = kiln.m_fuelItem.Shared();
            return RemoteWork.InChests(totem, ice) >= kiln.m_fuelPerProduct ? ice : null;
        }

        foreach (Smelter.ItemConversion conv in kiln.m_conversion)
        {
            if (conv.m_from != null && Makes(conv, fuel) && RemoteWork.InChests(totem, conv.m_from.Shared()) > 0 && (!plainOnly || Plain(kiln, conv)))
            {
                return conv.m_from.Shared();
            }
        }

        return null;
    }

    private static IEnumerator<object?> Smelt(OverseerTotem totem)
    {
        foreach (Smelter s in Snap(Registry.Smelters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (!Usable(totem, s) || MakesCoal(s) || Wants(totem, s) is not { } item)
            {
                continue;
            }

            SendOre(totem, s, item);
        }
    }

    /// <summary>Fuel makers (charcoal, liquid frost): only as much as the base's machines will burn.</summary>
    private static IEnumerator<object?> Burn(OverseerTotem totem)
    {
        var needed = new Dictionary<string, (int all, int toBurn)>();
        foreach (Smelter kiln in Snap(Registry.Smelters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (!Usable(totem, kiln) || FuelMade(kiln) is not { } fuel)
            {
                continue;
            }

            // Coal may be short for hours, so what somebody asked for gets its turn first, and coal the next.
            if (!Roomy(kiln) || Asked(totem, kiln, fuel))
            {
                SendOther(totem, kiln);
                continue;
            }

            if (!needed.TryGetValue(fuel, out (int all, int toBurn) need))
            {
                need.all = CoalNeeded(totem, fuel, out need.toBurn);
                needed[fuel] = need;
            }

            int share = Mathf.Min(need.all, Kiln.Room(kiln));
            if (share <= 0 || KilnInput(totem, kiln, fuel, need.toBurn <= 0) is not { } input)
            {
                SendOther(totem, kiln);
                continue;
            }

            needed[fuel] = (need.all - share, need.toBurn - share);
            SendKiln(totem, kiln, input, fuel, share);
        }
    }

    /// <summary>There is a target for something else this fuel maker makes, the chests have what it takes, and none of it is in there yet.</summary>
    private static bool Asked(OverseerTotem totem, Smelter kiln, string fuel)
    {
        if (!Mixed(kiln) || Kiln.Making(kiln) > Kiln.Making(kiln, fuel)) return false;
        foreach (Smelter.ItemConversion conv in kiln.m_conversion)
        {
            if (conv.m_from != null && conv.m_to != null && !Makes(conv, fuel) && Targets.Of(totem, Names.Of(conv.m_to)) > 0 &&
                RemoteWork.InChests(totem, conv.m_from.Shared()) > 0 && RoomFor(totem, kiln, conv) > 0) return true;
        }

        return false;
    }

    /// <summary>What else a fuel maker makes: when it is asked for, or there is enough of its fuel.</summary>
    private static void SendOther(OverseerTotem totem, Smelter kiln)
    {
        if (Mixed(kiln) && Wants(totem, kiln) is { } item) SendOre(totem, kiln, item);
    }

    /// <summary>An empty fermenter gets the first mead base the chests have.</summary>
    private static IEnumerator<object?> Brew(OverseerTotem totem)
    {
        if (!Overseer.fermenterRefill.Value) yield break;
        foreach (Fermenter f in Snap(Registry.Fermenters))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (f == null || !f.m_nview.Live() || !Allowed(totem, f) || f.GetStatus() != Fermenter.Status.Empty ||
                MeadBase(totem, f) is not { } conv)
            {
                continue;
            }

            SendMead(totem, f, conv);
        }
    }

    private static void SendOre(OverseerTotem totem, Smelter s, string item) =>
        Do(totem, s, JobSmelt, s, ChestWith(totem, item, Access.Dest.Machine(s)), s.transform.position,
            () => s != null && s.m_nview.IsValid() && Wants(totem, s) != null, () =>
        {
            if (s != null && s.m_nview.IsValid()) LoadSmelter(totem, s);
        }, item);

    private static void SendKiln(OverseerTotem totem, Smelter kiln, string input, string fuel, int share) =>
        Do(totem, kiln, JobSmelt, kiln, ChestWith(totem, input, Access.Dest.Machine(kiln)), kiln.transform.position,
            () => kiln != null && kiln.m_nview.IsValid() && Kiln.Room(kiln) > 0 && CoalShort(totem, fuel), () =>
        {
            if (kiln != null && kiln.m_nview.IsValid()) LoadKiln(totem, kiln, fuel, share);
        }, input);

    private static void SendMead(OverseerTotem totem, Fermenter f, Fermenter.ItemConversion conv, Hands? hands = null)
    {
        string name = conv.m_from.Shared();
        bool Waiting() => f != null && f.m_nview.IsValid() && f.GetStatus() == Fermenter.Status.Empty && Targets.Room(totem, conv.m_to) > 0;
        Do(totem, f, JobSmelt, f, From(totem, name, Access.Dest.Machine(f), hands), f.transform.position, Waiting, () =>
        {
            if (!Waiting() || Take(totem, name, 1, Access.Dest.Machine(f), hands) != 1) return;
            Targets.Loaded();
            Effects.Apart(ref f.m_addedEffects, f.transform.position, f.transform.rotation, () =>
            {
                f.m_nview.InvokeRPC("RPC_AddItem", Names.Of(conv.m_from).GetStableHashCode(), RemoteWork.Cheated);
                return f.GetContent() != 0;
            });
            BaseLog.Did(totem, JobSmelt, name, 1, f.transform.position);
        }, name, hands: hands);
    }

    private static Fermenter.ItemConversion? MeadBase(OverseerTotem totem, Fermenter f)
    {
        foreach (Fermenter.ItemConversion c in f.m_conversion)
        {
            if (c.m_from != null && RemoteWork.InChests(totem, c.m_from.Shared()) > 0 && Targets.Room(totem, c.m_to) > 0) return c;
        }

        return null;
    }
}
