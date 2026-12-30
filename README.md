# Overseer

**A totem that looks after your base, and little one-eyed minions that do the chores.**

![Overseer. A totem that looks after your base, and little one-eyed minions that do the chores. Here they sit around a fire at night.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/title.jpg)

![Meet your minions: the cook, the smith, the fixer, the farmer, the hauler and the climber. They carry things from your own chests, wear a hat for each job, get better at it, and rest by the fire.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/crew.jpg)

![Getting started. 1. Build the Overseer from 10 Corewood and 4 Greydwarf eyes. 2. Sacrifice resin with E, or the whole stack with Shift+E, for favour, which pays for the work. 3. Its minions keep fires and torches burning. 4. Press Home for the base report. 5. Build the Tally Post within 6 m, then the next piece in every new biome.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/start.jpg)

![Eight pieces, one for each biome, with cost, what they add and range: Overseer 20 m, Tally Post 30 m, Guck Lantern 40 m, Frost Horn 50 m, Herd Drum 60 m, Wisp Beacon 70 m, Flametal Engine 80 m, Frost Heart 90 m.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/journey.jpg)

!["We are out!" When something needs what your chests don't have, a minion goes there, shrugs and holds up a picture of it.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/missing.jpg)

![The base report, opened with Home: everything that needs attention on one page, with a shopping list, storage search, restocking, your other bases, automation and the minions.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/report.jpg)

![The adventurer guild. Build a Guild Ledger and send up to four minions to a biome whose boss you have beaten. They bring loot, get hurt, and tell stories by the fire.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/guild.jpg)

![Call a raid when the Overseer asks for one, defend your base, and it rewards you.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/raid.jpg)

![Hotkeys: Home opens the report. On the Overseer E and Shift+E sacrifice, Y shows the ring. J changes a chest's mode or lets minions unload a cart or ship, Shift+J saves a stocked chest. K restocks, Shift+K saves your loadout. L and Shift+L add to and take off the shopping list, Ctrl+L adds the armour set, Ctrl+Shift+L twice clears it.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/keys.jpg)

![Every feature has a switch: favour, automation, visible minions, learning, priorities, the guild, and items from other mods.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/your-way.jpg)

![Works well with Hearth Sense, Comfort Tweaks, Jewelcrafting, Groups, Guilds, WardIsLove and AzuAutoStore. None of them is needed.](https://raw.githubusercontent.com/Alcan4/Overseer/main/docs/pictures/with-other-mods.jpg)

## Installation

Needs [BepInExPack Valheim](https://valheim.hexium.gg/mods/denikson/BepInExPack_Valheim). Install Overseer with a mod manager, or put
`Overseer.dll` into `BepInEx/plugins`.

### Multiplayer

- **Everybody who plays at the base** should have the mod, in the same version.
- **Whoever hosts the world from their own game needs it.** Without it the game deletes the Overseer as soon as the host comes near.
- **On a dedicated server,** install it on the server too. Its costs, ranges and rules then apply to everyone.
- Wards are respected, and private chests are never touched.

## Configuration

The files are in `BepInEx/config` after the first start:

- `xyz.alcan.overseer.cfg`: features, costs, ranges, alerts, hotkeys, number of minions.
- `xyz.alcan.overseer.yml`: offerings, prices, requests, raids, and what minions may touch.
- `xyz.alcan.overseer.guild.yml`: what each biome asks of the adventurer guild and what is found there, damage, deaths, graves.

Changes to the rules in the `.yml` files apply while you play.

<details>
<summary><b>Performance</b></summary>

Overseer never searches the world. Machines and chests add themselves to a list when they load, and the regular work is cut into steps of
a fraction of a millisecond that mostly wait for quiet frames.

</details>

<details>
<summary><b>Languages</b></summary>

English, French, German, Polish, Portuguese (Brazil), Russian, Spanish and Ukrainian. To add or change one, put an
`Overseer.<Language>.yml` next to the DLL.

</details>

## More help

The **FAQ** on this page explains everything in detail: automation, chest modes, minions, favour, raids, wards and the rules file. There is
also a page for mod authors who want to use Overseer's API.
