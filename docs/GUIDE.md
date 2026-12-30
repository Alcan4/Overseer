# Overseer guide

Everything in detail. For a quick start, see the [README](../README.md).

- [The Overseer](#the-overseer)
- [The base report](#the-base-report)
- [Shopping list](#shopping-list)
- [Restock me](#restock-me)
- [Automation](#automation)
- [Minions](#minions)
- [Adventurer guild](#adventurer-guild)
- [Favour](#favour)
- [Multiplayer](#multiplayer)
- [Configuration](#configuration)
- [Performance](#performance)
- [Works with](#works-with)

## The Overseer

One Overseer per base: a new one has to stand at least 90 m from any other (the last number of **Range Per Level**), the
range it can grow to, so neither ever covers the middle of the other's base. Overseers that already stand closer stay, and
say so when you look at them. Where two ranges overlap, each chest, machine and animal is looked after by only one of them:
the one whose range it is deeper in, or the other when a ward keeps that one out. Press **Y** while
looking at an Overseer, or click **Show radius** in the report, to see the ring around its base. Its eye watches whoever
used it last and takes the colour of the newest biome.

The map and the minimap show the same area as a circle, which grows with each extension. Your character remembers the
Overseers it built and the ones it has been to and has access to, so a base you haven't visited never shows up. One that was
upgraded or removed while you were away is updated when you are back there. Switch the circles off with **Show Range On Map** and
**Show Range On Minimap** in the config; worlds without a map don't show them.

Hovering an extension or the Overseer shows the link between them,
like workbench upgrades, and so does placing an extension.

### Costs and unlocks

All pieces are added with PieceManager, so their costs, crafting stations and hammer categories are in the config, one
section per piece. On a server, those costs, the ranges, the offerings and unlocks come from the server's config
(**Lock Configuration**). **Unlock Everything** gives every Overseer all features at once.

The Tally Post is built near a workbench, the Guck Lantern, Frost Horn and Herd Drum near a forge, and the later ones near a black forge.

## The base report

The report looks like the Compendium, with each section as a topic on the left. Open it by using an Overseer, with the
**Base** button next to the Compendium button in the inventory, or with the hotkey (Home by default). It opens again on the page
you read last, if that was in the same base within five minutes.

The **Base** button is only there while you are inside a base you have access to; **Inventory Button** in the config hides it for
good. Anywhere else, the hotkey opens **All my bases** and the shopping list. While you look at an Overseer, the hotkey opens the
report of that one.

The **Overview** lists only what needs doing. Click a line to go to its page. Pages of the next extension are listed last,
later ones not at all.

Lists are grouped, such as "Full beehives (10)". Click **[+]** to open a group and click one entry to highlight it,
or click the group's name to highlight all of it. Highlights show through walls and fade after a minute (**Highlight Seconds**).

The Storage tab finds things: click an item to highlight every chest holding it, or **[+]** to see how many are in each. It also
lists stocked chests that can't be refilled. While you are home, a message tells you when the favour is nearly used up (**Running Low Messages**,
**Favour Low Minutes**), and with **Messages** on **All** also when one of those chests is under half full.

With the Wisp Beacon, **Fuel all** tops up every fire, smelter and cooking station in the base, taking the fuel from the base's chests
first and then from your inventory. **Repair all** repairs every damaged piece in the base. Both need access to the ward, and leave out what stands on a ward you have no access to.

### Base log

The **Base log** page shows who took what from the shared chests and put what in (the last 40 visits), and what the minions made,
moved and repaired on each of the last five days. You only see chests you have access to. Private chests, and chests on wards the
Overseer may not use, are never recorded.

It is written by the PC that runs the base, so nothing is recorded while nobody with the mod is there. What another mod moves
between a player and a chest counts as that player's doing. It is meant for finding out where the iron went; it isn't proof.

### All my bases

The **All my bases** page lists every Overseer you built or visited and have access to, the nearest first: its level, its favour and
warnings, when it was last attacked and a link to the map. The game only knows what is near you, so other bases are shown as
they were when you were last there. It also opens away from home, with the report hotkey.

- **Who's home:** the other players who are at each base right now, so you know who to ask to bring something. Only those who
  share their position on the map are listed. The game doesn't tell anybody where the others are.
- **Stored items:** what the base's chests held when you were last there, and how long ago that was. Only totals, only of
  chests you can open, and only for a base with the Tally Post. It is counted while you are home and as you leave, and saved
  with your character. The whole base has to be loaded for it, so with a low simulation distance a very large base may never
  get a count.

## Shopping list

Plan what you want to make and see what you still have to collect. Select a recipe at a crafting station (choose the
quality in the upgrade tab, for example padded armour at quality 3) or a piece on the hammer, and press **L**.
**Shift+L** takes one off, **Ctrl+L** adds the whole armour set at that quality, and **Ctrl+Shift+L** twice clears the list.
The Shopping list page shows each material: how many you need, how many you carry, how many are in the base's chests
(with the Tally Post), how many you still have to collect, and which chests hold them. The list is saved with your character.

Away from home it counts what the base you were in last held when you left it, and says which base that is and how
long ago.

## Restock me

Press **Shift+K** to save what you carry of food, arrows, potions, bombs and the like as your loadout, and **K** in a base with the Tally
Post to fill up to it from the base's chests. The report's **Loadout** page shows what you have and what is in the chests, and
**[-]** and **[+]** change a number (with Shift by 10). The loadout is saved with your character and works in every base you have
access to.

It costs no favour. It takes from chests you could open yourself and that the Overseer may use, stocked chests last, and never
from shopping or hands off chests.

## Automation

Each extension lets the Overseer work its biome's machines from the base's chests: topping up fires, torches, hot tubs
and cooking stations, loading smelters, kilns, windmills, spinning wheels and refineries with ore and fuel, repairing
damaged pieces, feeding hungry tame animals, and collecting finished bars, coal, honey and mead into the base's chests
(one charge per stack carried), and harvesting ripe crops and planting them again, but only when the seed is in a
chest so fields never empty (barley, flax and others that are their own seed are sown from the harvest). Kilns only get as much wood as the ore in the base will need in coal,
frigid kilns only as much ice as the frost foundries have room for in liquid frost,
and smelters and kilns are refilled once there is room for three.
Each job can be switched on or off in the report.

With the Frost Horn the Overseer can also drive weak monsters out of the base. Animals you may want to keep are left alone:
tamed ones, any that are being tamed or have just eaten, any with food lying near them, and any that can't walk away
because they're penned in.

The Overseer alone keeps fires, torches, hot tubs and ovens fuelled. Most other jobs start with the Tally Post. Repairs, cooking, chest sorting, keeping chests stocked and crafting your shopping list need the
Guck Lantern, feeding the Herd Drum, and ballistas the Wisp Beacon.

**Job order** on the report's first page sets which jobs go first and which last. First ones get extra turns, and minions do them
before anything else. When favour runs low, what is left is kept for them: below **Favour Kept For First Jobs** (20) only those are
done, and the last ones already stop at twice that. As long as you set nothing, nothing changes.

Ballistas are loaded with bolts and shield generators with fuel (**Defences**). A ballista keeps the kind of bolt it holds; an
empty one gets the kind the chests have most of. During a raid they come before every other job. Sap extractors are emptied once
they are half full.

**Snow.** In the Deep North, with the Frost Heart, minions shovel the snow off the ground inside the base when nothing else needs
doing, the patches nearest to the Overseer first. It costs no favour, and what they shovelled stays clear for good, also if the
Frost Heart goes. Tilled fields and growing crops keep their snow, and so do places nobody can walk to. For a snowy corner,
till it. The switch is **Snow** in the report and **Shovelling Snow** in the config.

**Carts and ships** can be unloaded: look at the hold and press the chest mode key (**J**). From then on minions carry its cargo
into the base's chests whenever it is parked in a base, with nobody pulling it or aboard. Press it again before loading up
for a trip.

**Production targets** in the Storage tab say how many of a thing to keep: anything the base's smelters, kilns, mills, fermenters and
cooking stations make, and with the Guck Lantern anything you know how to craft at the stations in the base, such as arrows, stew or
bronze. They work until that many are in the chests and then stop. Kilns make a coal target on top of what the smelters will burn, and
use only plain wood for it. Without a target nothing changes.

**Other mods.** Items, recipes, smelters, kilns, fermenters, cooking stations, crops and chests that other mods add to the game work like
the game's own. If something can be made in more than one way, minions choose one your base has the station and the materials for. A machine
of another mod that takes something you may want for other things, such as wood, raw meat or food, only gets it while there is a production
target for what it makes. Machines with their own way of working, that only their mod knows, are left alone.

**From scratch.** With the Guck Lantern, minions also craft what is missing on the way: bronze for nails, dough for bread, raw fish for
cooked fish, mead bases for mead. They do that for production targets, for the materials on your shopping list, and for stocked chests, so
arrows you take out of one are made again. All they need is the raw materials in the chests and the stations in the base.

- What is in the chests, in the machines or waiting to be carried in counts first. Some things are made several at a time, so you can end up
  with a few more than you asked for.
- Each craft costs the usual favour. Nothing is taken out of shopping chests for it.
- Weapons, armour and other gear that doesn't stack isn't made again when you take it out of a stocked chest. A production target does that.
- Ten carrots, turnips or onions each are always left over: their seeds grow from them.
- **Crafting** must be on in the report, and **Machines** or **Cooking** for what those make. **Crafting Makes What Is Missing** in the config
  switches it off.

When a base loads after you were away, automation catches up on up to an hour of smelting, at the pace its minions would have
worked (**Catch Up After Time Away**). It is spread over many frames, so loading in doesn't stutter.

### Chest modes

Look at a chest in the base and press **J** to change its mode. Up to the Tally Post there are only **Normal** and **Hands off**;
the others come with the Guck Lantern.

- **Normal**
- **Drop-off:** minions sort out what is in it.
- **Stocked:** kept topped up, from the other chests or by crafting more. **Shift+J** saves what it holds now as what to keep in it; an empty chest clears that.
- **Shopping:** gets the materials on your shopping list.
- **Hands off:** never touched.

## Minions

Little one-eyed minions live in your base and do the jobs. A base does as many rounds at once as it has minions, and the rest
waits its turn in the job order. What waits longest moves up, so nothing waits forever.

When there is work, a minion runs to the Overseer, puts on the hat of the station whose job it is and does a round of up to four
jobs (six with the Flametal Engine), such as one trip to the wood chest for every torch that needs some. Then it hangs the hat back and rests: on a free chair,
bench or stool, the nearest to the Overseer first, or else by a fire or under a roof. A player always gets the seat. During a raid
they huddle around the Overseer.

- **How many** is up to you: the config's **4. Minions** section has a number for every level, from 2 with the Overseer
  alone to 12 with the Frost Heart. **Idle Minions Stay Out** switches the idle ones off: then they poof in for a job and
  out when none is left. Both work straight away, and on a server they are the server's, so everyone sees the same minions.
- **Hats show the work:** Guck Lantern for repairs, cooking, sorting and crafting, Herd Drum for animals, Flametal Engine for fires, and a biome's machines
  belong to that biome's station. Cutting gems has a hat of its own, and for a job they can't place, such as at another mod's table,
  they wear whatever they find: a bucket, a nest, a propeller cap, a fish or a big question mark. With a hat on, a minion looks for more of the same first.
- **They wade through snow.** In the Deep North's deep snow they are slower, stay in sight and leave tracks (**Tracks In The Snow**).
- **They use doors,** and close the ones they opened. They leave a door shut that needs a key, is on someone else's ward,
  or has an animal right next to it, a monster within 8 m or one on the hunt within 14 m, and all doors during a raid.
- **They climb ladders,** up and down, and jump over gaps in stairs of up to 3 m across and about 1.3 m up.
  Tame animals get their food thrown over the fence if need be.
- **They show what is missing.** When a fire, an animal or a field needs something your chests don't have, one goes there,
  shrugs and holds up a picture of it (at most every five minutes for each thing; **Show What Is Missing**).
- **They share big work.** Three or more repairs or hauls are split between all the minions that are free, and a big pile
  takes up to three of them.
- **They take things straight on.** A minion that has just picked something up at a machine or made something looks for a place within
  25 m that needs it, and goes there instead of to a chest: coal into the smelter, flour to the table, dough into the oven. What is
  left over goes to the next such place or into a chest. For the table there has to be something to make, such as a production
  target, with the other ingredients in the chests, and work for a skilled hand is still left to the best one. **Straight To
  The Next Job** switches it off.
- **They carry torches after dark.**
- **They wave** when you come home after a while, and **cheer** when a new extension makes the Overseer grow, when you bring
  what it asked for or a trophy, and when the base gets through a raid. Wave, cheer or dance near them and they answer.
- **They have names.** Look at one up close to see it (**Show Names**). The report's **Minions** page renames them and counts the
  jobs each has done. With **Messages** on **All** you hear when one reaches 100, 500 and every 1000 jobs.
- **They get better at what they do.** Every job gives XP in its skill: cooking, crafting, gem cutting, farming, repairs, tending
  machines and fires, or hauling. Levels go up to 100, at the same steps as yours, and the **Minions** page shows them.
  - From level 20 (**Own Trade From Level**) a minion's best skill is its trade. It keeps that hat on, does those jobs first and
    others last.
  - Cooking, crafting, gem cutting and harvesting are left to the best one. If that one is busy, the job waits for up to 45 seconds, or 8 for
    food on the fire, then anybody does it. Your job order still comes first.
  - A cook's, smith's or farmer's level can give extra items, with the same chance as yours. It also counts for Smoothbrain's
    Cooking, Blacksmithing and Farming and for Cartur's Cooking: better food, tougher gear and bigger harvests. Those keep food
    from cooks of different levels on separate stacks.
  - **Learning Speed** makes it faster, **Minions Learn** switches it off.
- **You say who does what.** The report's **Priorities** page has a row for each minion and a column for each kind of work, with its level.
  Click a number to change it: 1 is done first, 4 last, and [-] means this minion never does it. A right click goes the other way, and
  + and - at the top change it for everyone. Everybody starts at 3, and as long as you leave it at that, nothing changes.
  - For a single crafter: click - over Crafting twice, then set that one minion to 1.
  - A minion's priorities come before the job order. Of those with the same number, the better one still gets the careful work.
  - The page tells you when nobody is left for a kind of work. It isn't done then. What is under way is still finished.
  - Food that is about to burn and ballistas in a raid come first for everyone who does that work.
  - It needs the Tally Post. **Minion Priorities** switches it off.

Work goes at the same pace when nobody is near or when **Show Minions** is off; you just don't see them. When a minion
can't get to a job, it keeps looking for a way and does nothing else. That job is only done after two minutes (**Patience
Seconds**), or twice the walk if that is longer. At most a quarter of the minions wait like that, the others go on. If there is no way out from the Overseer at all, jobs the minions can't reach aren't done until there is one. The
Overseer, the report's **Overview** and a message tell you so.

A minion whose job someone else already did moves on to the next, and the report shows what they are on and what
is next. **Speed**, **Wander** and **Seconds Between Minions** are also in the config.

## Adventurer guild

Build the **Guild Ledger** with the hammer, near a workbench. It is the only new piece: the guild itself is what you build around it, within
12 m. That is chests, seats by a burning fire, and comfort at those seats. Harder biomes ask for more of each.

Press **E** to send up to four adventurers to a biome whose boss you have beaten, for half a day, a day or two days.

- **Who goes** is up to you, with a button in the window: the minions of the base the ledger is in, or the guild's own four, Bo, Pip, Nubbe
  and Tott. A minion that is out does no work, and the window shows what each is good at, so you see who you would miss.
- **Each needs a seat** to come back to, and the **Adventuring** the biome asks for. A day out teaches about 5 of 100. More of it means less damage,
  fewer deaths and up to a quarter more finds. The Minions page shows it with the other skills.
- **What they find** is what grows, lies and lives in that biome, with what other mods add to the world. The haul goes into the guild's chests, not
  into hands off, stocked or shopping chests. You can ask them to look for one thing in particular; they find more of it, but less in all.
- **Trips cost health.** Who is hurt gets well on a seat by your fire and eats one food a day out of the chests, which heals as much as its health
  value. Low health never stops a trip, but the window shows how likely somebody is to die.
- **Armour** on armour stands and the biome's **trophies** on item stands near the ledger mean less damage. A healing mead in the chests is used up instead
  of a death.
- **Who dies** loses most of their part of the loot and is back a day later with all skills. A grave somewhere in that biome is marked on your
  map. Reach it in time, and you get the lost loot and the adventurer is home at once.
- They earn **nicknames**, and when you sit down by the fire with them they tell of their trips. Hear a story out, and you stay rested a minute longer.

Everything the guild goes by is in `BepInEx/config/xyz.alcan.overseer.guild.yml`, with a comment on each line: damage, deaths, switches for skill,
meads, graves, nicknames and stories, and what each biome asks for and holds. Saved changes apply while you play. On a server its file counts for
everybody. `xyz.alcan.overseer.guild.found.yml` shows the finished tables; changing that one does nothing.

**Adventurer Guild** in the config switches it all off. Ledgers that stand already do nothing then, and parties that are out come home once it is on
again. Below it are the ledger's cost, **All Biomes Open**, **Trip Length**, **Haul Size** and **Guild Range**.

## Favour

Automation isn't free: it spends **favour**. Sacrifice offerings to the Overseer like fuelling a smelter: **E** gives one,
**Shift+E** the whole stack, and the hover shows which offering and how much favour it gives (the cheapest one you carry
goes first). Offerings are resin, guck, freeze glands, tar, sap, sulfur and liquid frost, one per biome. A newer biome's offering is worth more and pays for
every older biome's automation too. Nothing is taken from your chests to pay for it; when the favour runs out,
automation pauses. The report shows your favour, how much automation uses per minute and how long it will last. Values and
prices are in the config. E always sacrifices and the report has its own
key (**Open Base Report**, shown on the hover). When you carry nothing to sacrifice, E opens the report while the Overseer has no
extension, or when you play with a gamepad or have no key set for the report.

Each biome's surplus can be sacrificed too, by using it on the Overseer from the hotbar (the whole stack): bone
fragments, entrails, wolf fangs, deathsquito needles, royal jelly and charred bone. A stack of 50 buys about half an hour of
automation at its own level; the real offerings are worth more.

### Upkeep

A base never pays more than a set amount of favour per hour of play, whatever its minions do: 20 with the Overseer alone, then 40,
60, 80, 100, 130, 160 and 200 with the Frost Heart. Work beyond that is free until the hour is over, as long as some favour is
left. An hour takes 20 to 40 of the newest offering. The report shows what this hour has cost so far. Change it with `upkeep` in the rules file.

The Overseer can be **full**: with favour for ten days of the most your base pays it takes no more offerings, surplus and trophies until some
is used, and you keep what doesn't fit. Requests and raids always pay in full. Coming home after a long trip costs two of those days at most,
because the minions catch up on an hour of work. `fullDays` in the rules file changes the limit.

### Other ways to earn favour

One to four days after the last one, at random, the Overseer wants either a request or a raid, never both at once. A message says so wherever
you are, for every base you have access to. It stays open for one day (30 minutes), whether anybody is home or not, and letting it go costs
nothing. A new Overseer wants nothing for a day at least. `wishes` in the rules file changes all of that. On a dedicated server the messages
away from home need the mod on the server.

- **Requests:** the Overseer asks for something, such as 20 carrots or 5 cooked fish, from the base's own
  biomes and only things you know. Use the item on it from the hotbar, or click **[Give]** in the report, once you carry
  all of it. Pays 10 to 50.
- **Trophies:** use a trophy on the Overseer from the hotbar; **Shift** gives the stack. Rarer ones are worth more. It doesn't
  take boss trophies.
- **The game's raids:** a base with the Frost Horn earns 40 to 100 when it gets through one with somebody home.
- **Called raids:** when it wants one, click **[Call a raid]** twice in the report, and three waves of your biome's monsters come for the
  Overseer. Protect it for up to 30 favour with the Tally Post and 150 with the Frost Heart. Monsters left over and damage to the
  Overseer cost a part of it, and repairing it meanwhile doesn't bring that back.
  - Its eye leaves the staff and flies to open ground 20 to 60 m away, outside the walls, and is what the monsters go for. A
    ping on the map shows where. The first monsters come when you get there, or after 20 seconds. Stay within 45 m of it: with nobody there for 45 seconds the raid is lost. Hits on the eye
    count as damage to the Overseer, except from players. It flies home when the raid ends. Where there is no such place, or
    with `eyeFlies: false`, the eye stays put and the Overseer is defended where it stands.
  - If it falls, it isn't destroyed and keeps its favour, but gives nothing and rests for 10 minutes. The rest of the base can
    be damaged as in any raid.
  - **[-]** and **[+]** pick the stage: any extension's, up to the base's own. The monsters and the pay follow the stage, not the
    base.
  - More players at home bring more monsters: 15 in all for one player, up to 24 for four. They drop nothing and disappear
    when the raid ends.
  - If everybody leaves the base it ends without favour.
  - Only players on the ward the Overseer stands in can call one, or the player who built it if it stands in none.

Each has its own switch in **5. Favour**, and the numbers are in the rules file.

## Multiplayer

- One PC runs each base: that of a player who is there. The others see the same minions, favour and switches. Chests and
  machines run by another player's PC are asked for and used once it has handed them over, usually by the next round.
- Everybody who plays at the base should have the mod. Machines run by the PC of a player without it are left alone until
  that player leaves; chests work either way.
- When a player hosts the world from their own game, that player needs the mod. The game deletes buildings the host doesn't
  know as soon as the host comes near, the Overseer and its favour included.
- Install it on a dedicated server too if everyone should play by the same costs, ranges and rules.

### Wards and private chests

An Overseer is no way around a ward. It and its minions:

- use everything covered by a ward the Overseer stands in. Share one ward, and the Overseer works for everybody on it.
- leave everything on other wards alone, until the player who built the Overseer is added to them. That goes for chests,
  machines, animals, crops, carts and ships.
- never carry things from under a ward to a chest that somebody without access to that ward can open. Machines outside the ward
  are still supplied from it when a player with access built them.
- never touch private chests, and don't open warded doors while somebody without access is near.

The report's **Access** page shows who the Overseer works for, which wards in its range it can use, which it can't, and what
has to happen to change that: the ward's owner switches it off, the Overseer's builder presses **E** on it, and the owner switches
it on again. Click a ward to highlight it.

The report, the Storage tab, the shopping list and the item search only show chests you could open yourself, and an Overseer
on somebody else's ward can't be opened or switched. Things that aren't on a ward are free for everyone, as they are without
the mod, so put a ward up on a server with strangers.

## Configuration

The settings are in `BepInEx/config/xyz.alcan.overseer.cfg`. On a server, the server's gameplay settings apply to everyone.

| Section | What is in it |
|---|---|
| **1. General** | Turning the mod off, **Lock Configuration**, **Unlock Everything**, **Wait For Quiet Frames** |
| **2. Base** | Range per level, range on the maps, mist, snow, connection beams, the eye |
| **3. Jobs** | **Automation** for all jobs at once, a switch for each job, production targets, job order, taking things straight on, how often they run, catching up |
| **4. Minions** | Showing them, how many at each level, speed and patience, learning, priorities, hats, torches, waving, chairs, doors, ladders |
| **4b. Adventurer Guild** | Its switch, the ledger's cost, open biomes, how long trips take, how much they bring, how far the guild reaches |
| **5. Favour** | **Jobs Cost Favour**, offerings, trophies, requests, raids, favour kept for first jobs |
| **6. Report** | The **Base** button, what is listed, Fuel all and Repair all, Restock me, shopping list, all my bases, base log, raid log |
| **7. Alerts** | **Messages** (Important, All or None), and a switch for each kind: new work, running low, intruders, raids, coming home |
| **8. Other Mods** | Groups and Guilds, Comfort Tweaks, Hearth Sense, AzuAutoStore, Jewelcrafting, what other mods added |
| **9. Hotkeys** | All keys |

Each piece also has its own section with its cost and crafting station.

### Switching things off

Features have a switch each, and what is off isn't worked on in the background either. The ones that do most:

- **Automation** off: minions do no jobs at all. They still live in the base unless **Show Minions** is off too.
- **Jobs Cost Favour** off: everything minions do is free, and offerings, requests and called raids are gone.
- **Minions Learn** off: no levels and no trades. To keep the levels but not what they bring, switch off **Skilled Work**, and set
  **Own Trade From Level** to 0 for no trades.
- **Adventurer Guild** off: no guild ledger in the hammer, and no expeditions.
- **Minion Priorities** off: no Priorities page, and every minion does everything again. What you set is kept for when it is back on.
- **Wear Hats** off: no hats, and no way back to the Overseer to change them.

Chest modes have no switch of their own: each goes with its job. Hands off always counts, as wards do, so nobody gets at those chests by accident.

### Rules file

Favour and minion rules live in `BepInEx/config/xyz.alcan.overseer.yml`, written on first start. Saved changes apply straight away, even in game; on a server, the server's file is used by everyone:

```yaml
offerings:            # sacrificed with E; level = the extension that unlocks it
  Resin: { favour: 1, level: 1 }
surplus:              # used from the hotbar
  BoneFragments: { favour: 0.4, level: 2 }
costs: { item: 0.2, repair: 0.5, feed: 1, shoo: 1 }
upkeep:               # the most a base pays per hour, for each level
  mostPerHour: [20, 40, 60, 80, 100, 130, 160, 200]
  fullDays: 10        # with favour for so many days it takes no more offerings
wishes:               # when it wants a request or a raid; days are 30 minutes
  waitDays: [1, 4]
  raidShare: 0.33
  openDays: 1
trophies:             # used from the hotbar
  TrophyDeer: { favour: 2, level: 1 }
requests:             # what it may ask for, and what it pays at each level
  pays: [0, 10, 15, 20, 25, 30, 40, 50]
  items:
    Carrot: { amount: 20, level: 2 }
raids:                # the game's raids, and called ones with who comes at each level
  pays: [0, 0, 0, 40, 50, 65, 80, 100]
  calledPays: [0, 30, 45, 60, 75, 100, 120, 150]
  downMinutes: 10
  eyeFlies: true
  monsters:
    2: [Greydwarf, Greydwarf_Shaman, Greydwarf_Elite]
minions:              # what minions may work on, by prefab name; * at either end is a wildcard
  allow: []
  deny: [piece_brazierceiling01, "*_torch"]
chests:               # chests the Overseer may take from and put into
  allow: []
  deny: [piece_chest_blackmetal]
groups:               # chest sorting: things in one group end up in the same chest
  wood: [Wood, FineWood, RoundLog]
```

A file with a mistake is reported in the log and the last good one stays in use.

## Performance

- Machines (fires, smelters, barrels, hives, cooking stations, chests, ships, portals, crops, stations, beds) add
  themselves to a list when the game loads them and remove themselves when it unloads them. Nothing searches the world.
- While the report is open it refreshes every few seconds, and each refresh is spread over several frames. Only the page you
  are reading is written out.
- While it is closed, the regular work (automation rounds, warnings, counting stored items) is cut into small steps, a
  fraction of a millisecond each, and most of it waits for quiet frames.
- Whether the **Base** button shows is checked when the inventory opens, and who is at your other bases only while that page
  is open.
- Corner messages wait for each other, so several at once don't cover each other up.
- The base log looks at two chests a frame and only counts one after its contents changed. Restock me moves one stack a frame.
- Shovelled snow changes only the points that were shovelled and is saved every few seconds, packed on another thread. The game
  itself rebuilds and saves a whole piece of terrain for every shovelful.

## Works with

- **Groups** and **Guilds**: members are marked in Who's home, and members who are away are listed.
- **Comfort Tweaks**: adds your comfort level to Who's home.
- **Hearth Sense**: adds a Problems tab listing what isn't working in the base and how to fix it.
- **WardIsLove**: its wards count like the game's own, with their range, owner and players. A ward set to **Everyone** protects
  nothing. **Group** and **Guild** let in the members too, whichever player's PC runs the base, and stop as soon as somebody
  leaves. A builder in the guild counts while they are away. Groups only exist while their members are online, and count when
  both players have Overseer installed. An Overseer that stands in the ward works there either way. Where several of its wards overlap, all of them have to let you in.
- **AzuAutoStore**: puts nothing into hands off, stocked and shopping chests in an Overseer's base, neither from the ground nor from
  your inventory. Normal and drop-off chests are filled as usual. Switch it off with **AzuAutoStore Follows Chest Modes**.
- **Jewelcrafting**: minions cut gems when you ask for some with a production target or the shopping list. They use the Gemcutter's table
  and the gem furnace. A cut fails as often as that of a player with the minion's level and leaves a shard, so have more uncut gems than you want cut ones.

None of these is required.
