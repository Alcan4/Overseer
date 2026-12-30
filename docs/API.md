# Overseer API

Overseer has a small API so other mods can use what it knows about a base: where the base is, what its chests
hold, which machines are in it, what needs doing, and the player's shopping list. Everything is in `OverseerApi`
(namespace `Overseer`), with API version `OverseerApi.ApiVersion` = 2.

Nothing in the API scans the world. Machines add themselves to Overseer's lists when the game loads them, and the API reads
those lists when you call it. Call it from Unity's main thread.

## 1. Soft dependency

Overseer should stay optional for your users. Add a soft dependency so Overseer loads first when it is installed:

```csharp
[BepInDependency("xyz.alcan.overseer", BepInDependency.DependencyFlags.SoftDependency)]
public class MyMod : BaseUnityPlugin { ... }
```

Then pick one of the two ways below.

### a) Reference Overseer.dll (simplest)

Reference `Overseer.dll` with `Private=false` (don't ship it), and only touch Overseer types inside a method that runs after
you've checked Overseer is installed. Keeping those calls in their own class stops the runtime from loading Overseer
types when it isn't there:

```csharp
internal static class OverseerBridge
{
    public static bool Installed => BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("xyz.alcan.overseer");

    // Only call these when Installed is true.
    public static Dictionary<string, int> StorageAt(Vector3 point)
    {
        Overseer.OverseerBase? home = Overseer.OverseerApi.GetBaseAt(point);
        return home != null ? Overseer.OverseerApi.GetStorageTotals(home) : new Dictionary<string, int>();
    }
}
```

### b) Reflection (no reference at all)

```csharp
Type? api = Type.GetType("Overseer.OverseerApi, Overseer");
MethodInfo? isInBase = api?.GetMethod("IsInBase");
bool home = isInBase != null && (bool)isInBase.Invoke(null, new object[] { player.transform.position });
```

## 2. Bases

| Call | Returns |
|---|---|
| `GetBases()` | Every loaded Overseer as an `OverseerBase`. |
| `GetBaseAt(Vector3)` | The base containing the point, or `null`. |
| `IsInBase(Vector3)` | `true` inside any base. |

`OverseerBase` has `IsValid`, `Id` (the Overseer's `ZDOID`, stable across sessions), `Position`, `Tier` (built, 1 to 8),
`EffectiveTier` (8 when "Unlock Everything" is on), `Radius` (metres, measured flat), `Bounds` and `Contains(Vector3)`.
Where two bases overlap, `Contains` is true for both, though only one of them works on what stands there.
Don't hold on to an `OverseerBase` after `IsValid` turns false. Ask again with `GetBaseAt`.

Only loaded bases are known. A base far from every player isn't loaded, so it isn't returned.

## 3. Machines

```csharp
List<Smelter> smelters = OverseerApi.GetMachines<Smelter>(home);
```

Supported types: `Fireplace` (fires, torches, hot tubs), `Smelter` (smelters, kilns, refineries, windmills, spinning wheels),
`Fermenter`, `Beehive`, `CookingStation`, `Container` (chests built as pieces, not ship or cart holds or graves), `Ship`,
`TeleportWorld`, `Pickable` (planted crops only, no wild berries), `CraftingStation`, `Bed`, `Turret`, `ShieldGenerator` and `SapCollector`. Any other type returns an
empty list. You get the game's own components, so read their state with the game's methods, such as `Smelter.GetFuel()`.

## 4. Storage

| Call | Returns |
|---|---|
| `GetChests(base)` | Each chest as an `OverseerChest`: `Container`, `Name` (a `$` token), `Position`, `IsFull`, `EmptySlots`, `Contents`. |
| `GetStorageTotals(base)` | Everything stored in the base's chests. |

Item counts are keyed by the item's shared name token, for example `"$item_wood"`. Use `Localization.instance.Localize` to
show them.

## 5. Report

```csharp
Dictionary<string, int> counts = OverseerApi.GetReportCounts(home);
int chores = counts.TryGetValue("Chores", out int n) ? n : 0;
```

`GetReportCounts(base)` builds the base report at once, ignoring tier locks, and returns a count per section:

| Key | Count |
|---|---|
| `Home` | Players in the base |
| `Fuel` | Fires, hot tubs, smelters, cooking stations, ballistas and shield generators under the low-fuel threshold |
| `Chores` | Things to do: mead to tap, honey, crops, idle or stalled smelters, food about to burn |
| `Storage` | Full chests |
| `Shopping` | Shopping-list materials the player still has to collect |
| `Repairs` | Pieces under the repair threshold |
| `Ships` | Ships and portals |
| `Raids` | Recorded attacks |
| `Access` | Wards in range the Overseer may not use |
| `Problems` | Problems found by Hearth Sense (only when it is installed) |
| `Loadout` | Things the player carries less of than their saved loadout says |

`GetReportTexts(base)` returns the same sections as the localized rich text Overseer shows, and those without a count: `Log`
(base log), `Minions` and `Bases` (all bases the player knows). Both walk every machine in
the base, so call them when something happens, not every frame. If you only want to know when the open report changes,
listen to `ReportRefreshed` instead.

## 6. Shopping list

| Call | Returns |
|---|---|
| `GetShoppingList()` | The local player's list: `IsPiece`, `Prefab`, `Quality`, `Count`. |
| `GetShoppingNeeds()` | Total materials the list needs, by shared name token, before anything owned is subtracted. |

Items are counted as crafted from scratch up to `Quality`. `Count` is the number of crafts (or pieces).

## 7. Events

| Event | When |
|---|---|
| `BaseLoaded(OverseerBase)` | An Overseer is loaded or built. |
| `BaseUnloaded(OverseerBase)` | An Overseer is unloaded or destroyed. The base is no longer valid. |
| `TierChanged(OverseerBase, int)` | The local player upgraded an Overseer. |
| `MachineLoaded(MonoBehaviour)` / `MachineUnloaded(MonoBehaviour)` | A supported machine is loaded or unloaded, inside a base or not. |
| `ReportRefreshed(OverseerBase, IReadOnlyDictionary<string, int>)` | The open report finished a refresh, with the counts from section 5. |
| `ShoppingListChanged()` | The shopping list changed. |

```csharp
OverseerApi.ReportRefreshed += (home, counts) => Logger.LogInfo($"Chores: {counts["Chores"]}");
```

Events fire on the main thread. A listener that throws is logged and never breaks Overseer. `MachineLoaded` fires
for every chest and fire the game loads, so keep that listener light.

## 8. Minions

Since API version 2. `point` is any place inside the base, `place` a minion's place in the crew, from 0. A minion keeps its place, and with it
its name, levels and priorities.

| Call | Returns |
|---|---|
| `GetMinionCount(point)` | How many minions the base has, with those that are away. 0 where no base is. |
| `GetMinionName(point, place)` | Its name, or `""`. |
| `GetMinionTrade(point, place)` | 0 cooking, 1 crafting, 2 gem cutting, 3 farming, 4 repairs, 5 tending machines, 6 hauling, -1 for none. |
| `GetMinionSkill(point, place, skill)` | Its level in one of these seven, 0 to 100. 0 while **Minions Learn** is off. |
| `GetMinionAwayUntil(point, place)` | When it is back, in `ZNet.instance.GetTimeSeconds()`. 0 when it isn't away. |
| `SetMinionAway(point, place, until, why)` | Sends it off until then, or back now with a time that is over. `false` when no such minion is there. |
| `GetMinionFigure(point, place)` | Its `GameObject` while it is out to be seen, else `null`. |
| `GetMinionAdventuring(point, place)` | How good it is at adventuring, 0 to 100. Trips of the adventurer guild raise it. 0 while **Minions Learn** is off. |
| `SetMinionAdventuring(point, place, skill)` | Raises it to this; it never goes down. The report shows it with the other skills. |

Only the two `Set` calls change anything. A minion that is away does no jobs and isn't seen, others take over what it was on,
and the report shows `why` (a finished text such as "on an expedition") and how long it still takes. It comes back by itself, even if
your mod is gone by then. The local player needs access to the base, or nothing happens. Another PC may run the base, so ask
`GetMinionAwayUntil` a moment later to see that it worked.

## 9. Adventurer guild

Since API version 2.

| Call | Returns |
|---|---|
| `GetGuildChests(point, range)` | The `Container`s of all guild ledgers within `range` metres, also those a player has open. A new list, empty when there are none. |
| `GetGuildBiome(point, range, item)` | The first open biome such a guild could bring this item (prefab name) from, such as `"Swamp"`. `""` when there is no ledger, its tables aren't made yet, or the item is in none. |

Both give nothing while the setting **Adventurer Guild** is off.

## 10. A page of your own, the base's chests and a minion's pace

Since API version 2. All three use plain types only, so they can be called without a reference to Overseer.

| Call | What it does |
|---|---|
| `AddPage(id, title, rows, clicked)` | One more page in the report, after the Priorities page. |
| `GetWorkChests(point)` | The base's `Container`s that minions take from. Not private ones, not those set to hands off or for the shopping list, and none a ward or the rules file closes to them. |
| `SetMinionPace(point, place, pace)` | How fast a minion walks and works: 1 is normal, 0.8 a fifth slower. From 0.25 to 2. |

`title` gives the page's name. `rows` gets the Overseer's position and gives the rows: each is an array of its text, then a label and a command for
each button. The text may hold TMP tags and line breaks. No rows means that this base doesn't have the page. `clicked` gets the position and the
command, and only when the player has access to the base.

```csharp
OverseerApi.AddPage("my.mod", () => "Village", at => new List<string[]>
{
    new[] { "A smithy: 40 Wood, 10 Stone", "Start project", "start:smithy" }
}, (at, command) => { /* "start:smithy" */ });
```

They are called while the report is open: when the list of pages is made, about once a second while your page is read, and after a click. An error in
them goes to the log once, and the report goes on without your page.

A pace lasts ten minutes and isn't saved, so set it again every few minutes. It counts on the PC that runs the base. Set it on every PC, or only
there. Work done while nobody was near the base at all goes at the normal pace.

## 11. Version check

```csharp
if (OverseerApi.ApiVersion < 2) { /* too old */ }
```

New calls will be added without changing existing ones. The version goes up when something is added.
