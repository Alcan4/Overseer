# Changes in detail

In detail, from the test versions. Players see the short CHANGELOG.md.

## 1.2.0

- A minion that has picked something up at a machine, or made something, looks once for the nearest place within 25 m that needs it: smelters,
  fermenters, fires, ovens, cooking stations, and stations where something is to be made of it for a target, a stocked chest or the shopping
  list. It takes only what is in its hands there; the rest goes to the next such place, then to a chest. Each step costs the favour it
  always did, but nothing for the way to a chest that isn't needed. If there is no way, the chest it is. **Straight To The Next Job** switches it off.
- What a minion harvests falls as one stack of each kind in the frames after the picking. The game makes every piece on its own and all at once,
  which took up to 6 ms. Harvests by players are as they were.
- One thing a frame: the guild window writes and shows part by part, each trip that comes home and putting away its loot have a frame of their own,
  and so do the list of pages and the open page when the report is refreshed. Machines that load with a base ask only once for each zone whether
  everything around is there.
- The base log no longer copies names that need no cleaning.

## 1.1.0

- The report has a **Priorities** page, after the Minions page: a row for each minion and a column for each kind of work, with its level. Each can
  be 1 (first) to 4 (last) or never; everybody starts at 3, which is how it was before. Work nobody does isn't looked for at all. Of those with
  the same number the better one still gets the cooking, crafting and harvesting. **Minion Priorities** switches it off.
- The **adventurer guild**. The **Guild Ledger** (hammer, near a workbench) is its only piece; the guild is what stands within 12 m of it.
  - Up to four go together, for half a day, a day or two days. The base's minions go by default, and a button changes to the guild's own four, Bo,
    Pip, Nubbe and Tott. Minions who are out do no work in the base.
  - What they find is worked out from the game's own lists of plants, rocks and monsters, with what other mods add to them.
  - New skill **Adventuring**, 0 to 100, about 5 for a day out. Each biome asks for some of it.
  - Trips cost health. At home they get it back by a fire, with food from the chests. Who dies is back a day later, or as soon as somebody
    opens the grave that is marked on the map.
  - All numbers are in a rules file of its own, `xyz.alcan.overseer.guild.yml`. **Adventurer Guild** switches everything off.
- For other mods: minions can be sent off for a while through the API (version 2, docs/API.md), and come back by themselves. The guild's chests can be asked for, and where it could find an item.
  They can also add a page to the report, ask which chests minions take from, and make single minions slower or faster.
- Lighter: the game's own effects for a finished job come one a frame instead of all with it, chests without the item aren't opened to look for
  it, and whether coal is short is worked out only when something changed.
  Catching up after time away goes from one bar to the next instead of second by second, and puts out what was made as one stack without the puffs and sounds, and items the base doesn't have aren't looked for chest by chest.
- Fixed: kilns and smelters could lose part of the time away, because a chimney without a puff of smoke yet counted as blocked.
- Fixed: a called raid could end early when the world's time jumped, as when the night is slept through.
- The report names a place minions can't get to only when that lasts, not when the way was closed for a moment.
- Fixed: in the test versions the adventurer guild broke as soon as the game loaded, unless Mod Profiler's deep scan was on.
- Fixed: **Enabled** off left a good part of the mod on. Minions stood about, the mist and snow stayed away, the report opened empty, and kilns and smelters
  lost the time away. Now all of it is off, the Overseer says so when looked at, and a raid that was called still ends.
- Fixed: with **Surplus Offerings** off, the report still listed them.
- Fixed: a mead base was crafted too many when a minion filled a fermenter while the others were working out what is missing.

## 1.0.0

The first public release. Every player and the server need this version. What is new since the last test version, 0.5.4:

- Minions get better at what they do. Each has levels in cooking, crafting, gem cutting, farming, repairs, tending machines and hauling, shown on
  the report's **Minions** page.
  - From level 20 its best skill is its trade: it keeps that hat on, does those jobs first and others last. The config has the level, the speed
    and a switch.
  - Cooking, crafting, gem cutting and harvesting are left to the best one, but never for long: after 45 seconds at most, anybody does it.
  - Their level can give extra items as yours does, and counts for Smoothbrain's Cooking, Blacksmithing and Farming and for Cartur's Cooking.
- Minions make what you ask for from scratch: mead bases for mead, dough for bread, raw fish for cooked fish, bronze for the nails on your
  shopping list. Needs the Guck Lantern. **Crafting Makes What Is Missing** switches it off.
- Every feature can be switched off now. New switches: **Automation** (all jobs at once), **Production Targets**, **Job Order**, **Wear Hats**,
  **Carry Torches**, **Wave And Cheer**, **Sit On Chairs**, **Open Doors**, **Climb Ladders**, **Skilled Work**, **Jobs Cost Favour** (off: all work is
  free), **Shopping List**, **All My Bases**, **Remember Stored Items**, **Jewelcrafting** and **Use What Other Mods Added**. **Own Trade From
  Level** can be 0 for no trades.
- Called raids: the first wave waits until somebody is at the eye, or 20 seconds. At high levels it could be lost before you got there.
- Fixed: one minion on the wrong side of a wall no longer keeps most others away from a chest for ten minutes when they get there fine.
- The report has its own title at the top instead of the Compendium's.
- Fixed: jobs that were already waiting or under way were still done after their switch in the config was turned off.
- Production targets for anything you can craft at the base's stations, such as 100 arrows or 20 turnip stew.
- Stocked chests are refilled by crafting when no other chest has any more.
- Other mods' items, recipes and machines work like the game's own, as long as they are added to the game's lists. New for them:
  - Items with more than one recipe: minions use one the base has the station and the materials for, and the shopping list keeps the one you
    picked. Nobody takes gear apart for its materials.
  - Recipes that take any one of several materials are crafted from the shopping list too, and it only asks for one of them.
  - A kiln that also makes other things than coal gets what they need, taking turns with the coal while the base is short of it, and copies of
    a machine are told apart. Another mod's machine only
    gets wood, food or materials of recipes for a production target, so a compost heap doesn't eat all your meat.
  - Materials that have to be crafted before they go into a smelter or kiln are crafted.
  - Machines of other mods no longer need a late extension because of their name, such as a kitchen because of the "hen" in it.
- Jewelcrafting: minions cut gems at the Gemcutter's table and fill the gem furnace, for a production target or the shopping list. Cuts fail
  as often as those of a player with the minion's level, and the shards go into a chest. Uncut gems nobody asked for stay as they are.
- Planted bushes that bear again are picked, vineberries as well as those of other mods.
- Fixed: barley and flax stayed in the field once the mill or the spinning wheel had used up the last of it. They are sown from the harvest now.
- New hats: one with a loupe for cutting gems, a cook's and a smith's for minions who are good at it, and five odd ones for jobs nobody can
  place, such as at another mod's table.
- Minions climb ladders, up and down, and jump over gaps in stairs, such as a missing step or stairs that start a metre above the ground.
- Fixed: when the ground of a base was changed before its saved changes were loaded, the game could leave the levelled ground unlevelled,
  and what was built on it fell. A creature's footprint in the snow is enough, so it can happen to any base in the Deep North, also
  without mods.
- Fixed: a called raid could end while its last monster was still falling, and pay for one less.
- Only a few minions at a time go for things lying where nobody gets to, as with all other jobs, and they look for a way there less often.
- A minion that finds no way to a machine or chest leaves the rest of its round to the others. The jobs that came after used to wait with it,
  for two minutes or more, while everybody else had nothing to do.
- Minions get at a sap extractor that stands among rocks, and stand on top of snow that lies over a floor.
- Fixed: while one minion went through a door, the others took it for a wall. They went to the outside of the house and waited there.
- Fixed: a door stayed open for good when the players left the base while a minion was going through.
- A pile a machine made goes into the chest as stacks instead of piece by piece, which takes a fraction of the time.
- Minions only go through a shut door that brings them nearer. At a place nobody gets to they used to try the doors of the houses around.
- Smoother: an oven is filled in one go, a harvested crop is sown again a frame later, saving the world doesn't wait for shovelled snow, and
  the report is opened and put together over more frames.
- Less work each frame, not only better spread: minions nobody sees think and walk in fewer steps and aren't animated, most checks run every
  fourth frame, and the map's circles, the eye and the base log rest while nothing changes.
- Fewer changes to the game, for better compatibility with other mods: the build menu is only changed when you move a piece to another category
  or tool.
- The minions' jobs make far less garbage for the game to clean up, and chests that are sorted already aren't gone through again until something
  in one of them changes.
- Sparks and sounds at machines get a frame of their own, and aren't made where no player is near enough to notice.
- A minion that finds no way to a chest takes what it carries to another one, and chests nobody gets to are only used when no other will do. One
  walled-in chest could keep the foundries waiting for their liquid frost.
- The first time something was done, such as the first key pressed or the first kiln loaded, could cost a slow frame. That is prepared while the
  world loads now.
- Minions get at sap that lies behind the ancient root it came from.
- Minions no longer try to repair vines and the like that belong to the world.
- Fixed: a harvest stayed in the field when nobody carried anything in for a few minutes, such as with the job switched off or without favour.
- **Log Frame Cost** and the measuring behind it are gone. A profiling mod does that better.

## 0.5.4

Every player and the server need this version.

- Minions go through shut doors again. In 0.5.3 they stayed in the house, or in front of it.
- A harvest is carried in however long it takes. What lay in the field for more than a minute used to be left there.
- The report opens with less of a hitch.
- Shovelling snow, and saving the world right after, cost less at once.

## 0.5.3

Every player and the server need this version.

- Smoother. Minions work out their ways a slice each frame instead of in one go, only one of them does its job in a frame, and sparks get a frame
  of their own. The report's list of pages and its longer pages are put together over a few frames.
- Doors are kept shut for monsters that would come in, no longer for a deer or a bird 14 m away.
- Tame animals are fed over the fence when nobody gets into their pen.
- Hives, sap extractors and fermenters are emptied before the smelters, which never run dry and kept everybody busy.
- A place that couldn't be reached because something stood at the door is tried again after a minute, not ten.

## 0.5.2

Every player and the server need this version.

- Ruins, camps and treasure chests that came with the world are left alone. The Overseer used to repair ruins in its range, and to take from and
  put into the world's own chests. Turn it off with **Only What Players Built**, for building mods whose pieces have no builder.
- Minions no longer stand about in a corner by the dozen when something is out of reach: at most a quarter of them wait for such places, the
  others go on with what they can do.
- Minions find the way out of a house when the job is on the other side of the base, and don't push each other through fences any more.
- The report says why a raid can't be called just now.

## 0.5.1

Every player and the server need this version.

- Requests and raids come at random. One to four days after the last one the Overseer wants either a request or a raid, never both at once.
  About one in three is a raid, and it still only comes when you call it. Each is open for one day, then it is gone, and nothing is lost by that.
- "Overseer has a request!" comes up wherever you are, with what it wants and how long it stays, for every base you have access to. The report
  and the Overseer show how long is left.
- An Overseer can have a name of its own: **[Rename]** on the report's Overview.
- Far fewer messages. The new setting **Messages** starts at **Important**: requests, raids, intruders, the favour running out and minions that are
  shut in. **All** brings back new work, chests running low, coming home and the rest, **None** shows nothing.
- Shooing is silent, it is in the base log. It leaves animals that never attack alone, and dvergr nobody provoked. Intruder messages come at most
  every two minutes and leave out what the Overseer drives off.
- The Overseer gets full: with favour for ten days of the most your base pays it takes no more offerings, surplus and trophies until some is used.
  You keep what doesn't fit. Requests and raids always pay in full. The hover and the report show how full it is.
- Offerings are worth about half: resin 1, guck 2, freeze glands 3, tar and sap 4, sulfur 6, liquid frost 8.
- The rules file has a new `wishes` section (`waitDays`, `raidShare`, `openDays`) and `fullDays` under `upkeep`. `keepDays` and `calledEveryDays` are gone. An existing file keeps its
  old prices: delete it to get the new ones.

## 0.5.0

Every player and the server need this version.

- Minions shovel snow. With the Frost Heart they clear the Deep North's deep snow off the ground in the whole base, patch by patch, when there is
  nothing better to do. It costs no favour, and it never comes back. Tilled fields and crops keep theirs. Turn it off with **Snow** in the
  report or **Shovelling Snow** in the config.
- Minions no longer vanish in deep snow: they wade through it, a little slower, and leave tracks (**Tracks In The Snow**).
- Fixed: after time away the smelters sometimes had done nothing, because they loaded before the Overseer and the chests. They now wait a moment
  for the base to be there.
- Fixed: minions shut in behind walls weren't noticed when any door stood near the Overseer. A door only counts now when they can get to it and
  there is a way on behind it.
- Places minions couldn't get to are tried at the normal pace again after ten minutes, and right away once the way is open.

## 0.4.9

Every player and the server need this version.

- Minions cope with odd bases. They use a chest or a machine the way you would: from wherever it's in reach and in sight. Smelters built into a
  wall, stacked on each other or up on a platform, and chests on shelves, no longer leave them shrugging. When one side doesn't work they try the
  others, and they remember which one did.
- In return they no longer reach chests and machines through a closed wall or floor.

## 0.4.8

Every player and the server need this version.

- Minions now look after frigid kilns: with the Frost Heart they load them with ice, just enough for the liquid frost that the base's frost
  foundries have room for, plus your production target. Kilns that are working are no longer listed as idle.

## 0.4.7

Every player and the server need this version.

- The Overseer no longer lists everything it takes across the whole screen. It names up to three things you carry that it takes, or a good one
  for your base's level when you carry none. The full list is in the report.
- Long messages and hover texts break into lines, in every language, and long lists end in "+3" instead of going on.
- Shooing leaves alone any animal that is being tamed, has just eaten, has food lying near it, or can't get out because it's penned in, such as
  a boar you just trapped. Such an animal also no longer counts as an intruder once taming has begun.
- Pages of the report stay where they are while it's open, even when the mod they come from stops answering.
- The ring that shows the base's range follows the ground instead of climbing trees and roofs.
- Minions that can't get somewhere look for a way once instead of twice, and driven-off monsters look for one way at a time. That
  removes most of the small stutters.
- The game starts faster: texts are read once per language, and settings are saved once instead of for every one of them.
- No more warning about a missing font the first time you look at a minion.
- "Smelting" is now called "Machines", since it covers mills, spinning wheels and fermenters too.

## 0.4.6

Every player and the server need this version.

- Fixed errors when an Overseer is taken down, or its base unloads, while a minion is on its way somewhere: the minion now simply leaves.
- Fixed a minion that got stuck with errors when another player's PC took it over in the middle of a job and handed it back.

## 0.4.5

Every player and the server need this version. The new levels for resin and trophies only come with a new `xyz.alcan.overseer.yml`.

- **The Overseer alone** has work for its two minions: they keep fires, torches, hot tubs and ovens fuelled from your chests. It takes resin and
  deer, boar and neck trophies for that, at most 10 resin an hour.
- **E** sacrifices from the start when you carry an offering, and the report has its own key. With nothing to give, **E** still opens the report
  until the Tally Post is built. Looking at a new Overseer says what favour is for and what it takes.
- Chests can be set to hands off from the start.

## 0.4.4

Every player and the server need this version. Favour values only change in a new `xyz.alcan.overseer.yml`: delete yours to get them.

- **Guck Lantern:** cooking, sorting chests, keeping chests stocked and their chest modes moved here from the Tally Post, next to repairs and
  crafting. With the Tally Post alone, a chest can be normal or hands off.
- **Wisp Beacon:** has **Fuel all** and **Repair all** now, before it was the Flametal Engine.
- **Flametal Engine:** minions do up to six jobs on a round instead of four.
- **Favour:** a request and called raids together used to pay for well over twice of what a base can use, so offerings didn't matter. Requests
  pay 10 to 50 (was 20 to 75), called raids up to 30 to 150 (was 60 to 300), the game's raids 40 to 100 (was 50 to 120).
- **Offerings:** guck, freeze glands, tar, sulfur and liquid frost are worth more, 4, 6, 7, 12 and 15. Surplus is worth about half an hour
  of work a stack at every level: more from wolf fangs on, less for bone fragments.
- Minions wear the Guck Lantern's hat for cooking, sorting and stocking.
- What the next extension adds is listed in full.

## 0.4.3

Every player and the server need this version.

- Fixed work that could go on for free for ever: with some amounts of favour left, rounding made the last payment fail after the minions had
  already moved the items.
- A request pays for the level the base had when it was asked, so taking extensions down for an easy one no longer pays the full amount. Taking
  extensions down before handing it in still pays for the lower level.
- When the Overseer falls in a called raid, or a job is switched off, minions already on their way no longer finish that job for free.
- A newly built Overseer waits a day (30 minutes of play) before its first request and before a raid can be called, so taking it down and building
  it again no longer skips the wait. Overseers that already stand aren't affected.

## 0.4.2

Every player and the server need this version.

- Shutting minions in no longer gets work done. A job a minion can't get to costs it the full **Patience Seconds** (two minutes, and
  at least twice the walk), each one, and it does nothing else meanwhile. It looks for a way again every 20 seconds.
- With no way out from the Overseer at all, such jobs aren't done until there is one. That also holds with nobody near, with minions switched
  off afterwards, for catching up after time away and after loading the world again.
- A minion that only got as far as the wall no longer does the job through it.
- You are told: on the Overseer, on the report's Overview and with a message. A minion that can't get somewhere shrugs.
- **Patience Seconds** and **Speed** are the server's.

## 0.4.1

Every player and the server need this version. Settings start fresh: names and sections changed, and old ones aren't read.

- Minions really do the work: a base does as many rounds of jobs at once as it has minions, and the rest waits its turn in the job order
  set in the report. That also holds while nobody is near, with minions switched off, and for catching up after time away.
- A job is no longer done by itself after 45 seconds of waiting. Only when a minion is stuck is it done without getting there, after two minutes
  (**Patience Seconds**, was 30) or half a minute without headway. The other jobs of its round are no longer done with it.
- What waits longest gets nearer in line, so nothing waits forever, and no kind of job crowds out the others.
- During a raid, loading ballistas and shield generators comes before everything else, but takes minions too.
- Smelters and kilns are refilled once there is room for three, instead of for every single piece.
- Minions with nothing to do sit on free chairs, benches and stools, the nearest to the Overseer first. A player always gets the
  seat. Without a free one, or in the rain without a roof, they sit by a fire as before.
- Settings are sorted into **Base**, **Jobs**, **Minions**, **Favour**, **Report**, **Alerts**, **Other Mods** and **Hotkeys**, with clearer names.
- In the rules file **greylings** is now **minions**, and **tier** is **level**.

## 0.4.0

Every player and the server need this version.

- All my bases shows who is at each base right now (only players who share their position on the map), and what its chests held
  when you were last there.
- Shopping list: away from home it counts what the base you were in last held when you left it.
- The **Base** button in the inventory only shows while you are inside a base you have access to. **Inventory Button** hides it
  completely. Anywhere else the report hotkey opens All my bases and the shopping list, no longer the nearest base's report.
- The report opens on the page you read last, and the hotkey opens the Overseer you are looking at.
- The Overview lists only what needs doing, and each line goes to its page. Pages that are more than one extension away are
  no longer listed.
- Clearing the loadout needs a second click.
- Shorter text on the Overseer: what the next extension costs shows only when you carry some of it.
- With a gamepad, or without a key for the report, use opens the report when you carry nothing to sacrifice.
- Corner messages wait for each other instead of covering each other up. Intruders go first.
- The shopping list's help shows the keys you have set. The minion settings are called that in the config manager.
- Minions cheer when you bring what the Overseer asked for or a trophy and when the base gets through a raid, and answer when
  you wave, cheer or dance near them. A message tells you when one has done 100, 500 and every 1000 jobs.
- Smoother: automation rounds, highlights, map circles, the report's refresh and the minions' puffs are spread over more
  frames, and only the report page being read is written out.
- **Log Frame Cost** also covers the minions and every step of the report.

## 0.3.0

- Restock me: press **Shift+K** to save the food, arrows and potions you carry as your loadout, and **K** in a base to fill
  up to it from the base's chests. The report's **Loadout** page changes the numbers. Needs the Tally Post, costs no favour and
  only takes from chests you could open yourself.
- Base log: a report page with who took what from the shared chests and put what in, and what the minions did each day. It
  lists only chests you have access to, and never private ones.
- Job order: set any job to go first or last in the report. When favour runs low, what is left is kept for the first ones
  (**Favour Kept For First Jobs**).
- All my bases: a report page with every base you know, its favour and warnings when you were last there, and a link to the map.
  It opens away from home too.
- Minions have names. Look at one up close to see it, and rename them on the report's **Minions** page, which also counts the
  jobs each has done.
- Upkeep has a limit: a base pays at most a set amount of favour per hour of play, from 20 with the Overseer alone to 200 with
  the Frost Heart. Work beyond that is free until the hour is over.
- Requests: at most once a day the Overseer asks for something the base can make, and gives a good amount of favour for it.
- Trophies can be sacrificed from the hotbar, one at a time or the stack with Shift. Boss trophies aren't taken.
- A base with the Frost Horn earns favour when it gets through one of the game's raids.
- Called raids: have the Overseer call monsters on itself from the report, and protect it for favour. If it falls it isn't
  destroyed, but gives nothing and rests for ten minutes. Its eye flies out of the base for it, and has to be protected there.
- New sections **upkeep**, **trophies**, **requests** and **raids** in the rules file. They are added to the end of a file you
  already have; nothing in it is changed.
- New switches: **Restock Me** and **Base Log** (the server's), and **Show Names**.

## 0.2.0

- The map and the minimap show how far your Overseers reach, as a circle that grows with each extension: the ones you built,
  and others you have been to and have access to. New **9. Map** settings: **Areas On Map** and **Areas On Minimap**.
- The greylings are now minions, with a model of their own: small one-eyed things made of the same wood and rope as the
  Overseer, each wearing the hat of one station with an eye in its colour. One mesh and one hat, moved in code only while
  somebody sees them. Settings and the rules file keep their old names, so nothing you changed is lost.
- Minions live in the base: while someone is near they sit by a fire or under a roof near the Overseer. For a job they run
  to the Overseer, take the hat of the station it belongs to, and hang it back afterwards. New **8. Minions** settings:
  how many for each level (2 to 12, replacing **Max Helpers Per Base**) and **Idle Minions Stay Out**, both the server's.
- Minions open doors in their way and close them behind them. Not ones that are locked, warded or have a monster or an
  animal next to them, and none during a raid.
- Minions look for more jobs of the hat they wear first, share big hauls and repairs between them and carry torches after
  dark.
- Minions show what is missing: when a fire, an animal or a field needs something the chests don't have, one goes there,
  shrugs and shows the item (**Show What Is Missing**).
- Minions wave when you come home and cheer when a new extension makes the Overseer grow.
- Minions move better than the greylings did: their steps match their speed, they speed up, slow down and turn into
  corners, keep out of each other's way and stay on the ground over steps and bumps. They carry the actual item, swing a
  hammer at repairs and toss feed to animals.
- Defences job (Wisp Beacon): minions load ballistas with bolts, always the kind already in them, or else the one the
  chests hold most of. Shield generators get fuel too (Flametal Engine). During a raid both are filled at once, without a
  walk. Those running low are listed in the Fuel tab.
- Sap extractors are emptied into the chests once half full (Wisp Beacon, part of Collecting).
- Find an item: click one in the Storage tab to highlight every chest holding it, or open it to see how many are where.
- Running-low warnings while you are home: the favour is nearly used up, or a stocked chest is under half full and the base
  has nothing left to refill it. The Storage tab lists every stocked chest that can't be refilled.
- Carts and ships can unload themselves: press the chest mode key (J) while looking at the hold, and minions carry the cargo
  into your chests whenever it is parked in a base with nobody aboard. Off until you set it, so trips can be loaded in peace.
- Production targets, set in the Storage tab: how many of anything the base's smelters, kilns, fermenters and cooking
  stations make to keep, such as 200 coal. They make it until that many are there, then stop. Kilns burn only plain wood
  for a target.
- Fixed a kiln in a base with no smelter burning all the wood there is, fine wood and core wood too.
- Fixed a tidying move being planned over and over when the chest had room for a part of the stack only.
- Switching a job or the radius in the report no longer builds the whole report in one frame.
- Shopping chests are left alone: minions no longer burn, smelt or feed away what waits there for you, nor put finished
  goods into them; only the crafting queue uses it. Fuel and ore come from ordinary chests first and stocked chests last.
- Each shopping chest follows the list of the player who set it, so two players at home no longer overwrite each other's.
  With more than one of your own, materials and crafts are no longer brought twice.
- Multiplayer: nothing is taken over from another player's PC without asking any more. Minions only touch chests, machines
  and drops their own PC is in charge of, and ask the other PC to hand over the rest, so two PCs never change the same chest
  at once. A chest somebody has open is left alone, also when it is open on another PC. This closes the ways items could get
  lost or doubled when several players share a base.
- Wards and private chests count for the Overseer and its minions too. They use what is covered by a ward the Overseer stands
  in, and other wards only once the player who built the Overseer is on them. They never carry things out of a ward to where
  others get at them, never touch private chests, and don't open a warded door while somebody without access is near. This goes
  for chests, machines, their output, crops, animals, carts, ships, ballistas, Fuel all and Repair all.
- Works with **WardIsLove**: its wards count like the game's own, access modes and ranges included, and are on the Access page.
  Group and Guild wards let in the members whichever player's PC runs the base.
- **One Overseer Per Base** checks the range an Overseer can grow to (90 m) instead of the one it has, and also sees Overseers
  too far away to be loaded. Ones that already stand closer stay and say so when you look at them.
- Where two Overseers' ranges overlap, each chest, machine and animal is looked after by only one of them.
- Works with **AzuAutoStore**: it no longer puts things into hands off, stocked and shopping chests in an Overseer's base
  (**AzuAutoStore Follows Chest Modes**).
- New **Access** page in the report: who the Overseer works for, which wards in range it can use, and for the others who has to
  add whom.
- The report, Storage tab, shopping list, item search and running-low warnings only show chests you could open yourself. An
  Overseer on somebody else's ward can't be opened, and its owner's PC ignores switches and targets sent by players without access.
- Nothing is moved while an area is still loading, when a chest can be there before the ward that protects it.
- Dungeons above a base no longer count as part of it: no more shooing or alerts for monsters in a crypt.
- Minions no longer walk for moves that can't be made: whole stacks that don't fit, or refills for a full chest.
- Leaving a base while minions are at work no longer finishes their jobs on the way out.
- The raid log no longer loses entries when another player's PC takes over the base.
- Crafted and cooked items get the world's level, as items made by hand do, and what minions make from items spawned with cheats
  keeps that mark.
- **Ctrl+L** only adds the pieces of an armour set whose recipes you know.
- A shopping chest switched to another mode no longer keeps the shopping list as its stock.
- Fixed cooked food being doubled when the favour ran out while it was being taken off the cooking station.
- Sacrificing always counts, also when another player's PC runs the Overseer. Job switches and production targets are sent
  to that PC instead of taking the Overseer away from it.
- The Overseer keeps working when a player without the mod was at the base first.
- The crafting queue leaves recipes alone that need only one of several ingredients; it used to take all of them.
- Fixed fish of different sizes being doubled when moved into a nearly full chest.
- Fixed crafting and replanting going ahead for free when the materials were in a chest someone had open.
- Fixed the "base attacked" alert going quiet after 15 recorded attacks, and attackers missing from the raid log when
  their name is part of another's (Greydwarf after Greydwarf brute).
- Honey and mead stay in the hive or barrel while every chest is full, instead of piling up on the ground.
- Cheaper: when a chest changes only that chest is counted again; HUD alerts count without writing any texts; Repair all is
  spread over frames and only looks at damaged pieces; Fuel all plays one effect per smelter instead of one per coal; the
  raid log is sent every few seconds instead of on every hit; damaged ruins no longer pile up in memory while exploring.
- Minions run rounds of up to four jobs: one trip to the chest for everything that needs the same item, several piles
  into one chest, repairs one after another, then whatever is nearby. They bow their routes across open ground instead of
  all running the same straight line.
- New Overseer model: a rooted trunk whose wooden claws hold the eye, with carved runes that glow in the level's colour.
  Drawn in 4 parts instead of 11, from one small texture.
- New models and hammer icons for all seven extensions in the same style, each glowing in its biome's colour. Drawn in
  2 parts each, sharing the Overseer's texture, and clearly smaller than the Overseer.
- Biome extensions replace upgrading: Tally Post, Guck Lantern, Frost Horn, Herd Drum, Wisp Beacon and Flametal Engine,
  built next to the Overseer. Each biome's machines, crops and animals are only looked after once its extension is built.
- Automation per biome (fuel, smelting with just-enough charcoal, repairs, feeding), paid with favour from offerings
  sacrificed to the Overseer. Each job toggles in the report.
- Animals tab (Herd Drum). The Wisp Beacon clears the mist across the base.
- Collecting: finished bars, coal, honey and mead are carried into the base's chests (Tally Post, costs favour).
- Harvesting: ripe crops are picked and planted again when their seed is in a chest (Tally Post, costs favour).
- Biome surplus offerings: bone fragments, entrails, wolf fangs, needles, royal jelly and charred bone can be used on the
  Overseer from the hotbar; a stack buys about 15 minutes of automation. Real offerings are worth twice as much as before.
- Frost Heart, the Deep North extension: frigid kilns make only the liquid frost the base's foundries burn; Deep North
  crops; liquid frost offering; 90 m range.
- Frost Heart keeps snow off the base, like a shield generator does, and clears snow already on it.
- Opening the report no longer builds it all in one frame: the last report shows at once and a fresh one fills in.
- Cheaper: pooled minion puffs, one path search per frame, ore and fuel added in one go, cached hover text, no hotkey checks
  when no key was pressed, faster in-base test.
- Base defence (Frost Horn): a message and a short map ping when monsters walk into a loaded base; the base is named when a
  raid starts there and hits and losses are summed up when it ends, then repairs go first. A Shoo switch drives weak
  monsters out for a little favour each (not bosses, not raid monsters while the raid runs).
- Every feature has an on/off switch (7. Features, synced from the server).
- Favour values, automation costs and minion/chest allow and deny lists moved to xyz.alcan.overseer.yml, reloaded
  on save and synced from the server. The old .cfg values are carried over the first time.
- Cooking job: minions take food off cooking stations before it burns and put raw food on while the fire burns.
- Chest tidying sorts smarter: things go to the chest their kind lives in (metals, materials, food, potions, fish,
  trophies, ammo, gear, or your own groups in the YAML), split stacks are merged, strays are moved, and a chest marked
  as drop-off (J while looking at it) is emptied into the right chests.
- Chest modes (J cycles): normal, drop-off, stocked (kept topped up with what it held when saved, Shift+J to save
  again), shopping (gets your shopping list's missing materials), hands off (never touched). New Stocking job.
- Crafting queue: plain items on your shopping list are crafted at the base's stations once the chests hold the
  materials, and land in the shopping chest; they come off the list (costs favour, Swamp tier).
- Weathering warning: the Repairs tab lists pieces in the rain without a roof.
- Smelting also fills empty fermenters with mead bases from the chests.
- Works around other automation mods without linking to them: a machine whose job keeps getting done before a
  minion arrives (another mod, a friend) is left alone for 30 minutes. The same goes for a machine output whose drops
  keep vanishing before collection (an auto-store mod), and a sorting move that keeps being put back (another sorter). Anything
  a player does by hand never counts, and stocked chests are refilled however often they are emptied.
- Welcome-home note: what got done while you were away, raids since, and the favour left.
- Herd limit warning (Herd Drum), 25 of one kind by default.
- Automation runs a little each frame within 0.5 ms instead of all at once, so big bases don't hitch.
- Minions: about 5 m/s with some variety, weave a little, come out a moment apart, and poof as soon as their job is done by someone else. The report shows what they are on and what is next.
- Minions walk the automation jobs while someone is near; instant otherwise, never slower.
- Automation catches up after the base was unloaded, like the game's smelters, spread over frames.
- Automation counts chest contents once per frame instead of per machine.
- Extensions show the game's connection beam to their Overseer while hovered or placed.
- Sacrificing works like fuelling: E gives one offering, Shift+E the whole stack; the hover says which and how much favour.

- Report lists are grouped and collapsible; click an entry or a whole group to highlight it through walls. No more "...and N more".
- Show radius: Y while looking at an Overseer, or the button in the report.
- One Overseer per base: the build ghost turns red inside another Overseer's range (**One Overseer Per Base**).
- Fixed a log error when opening the report from the Overseer.
- Smoother report: Hearth Sense checks run only while the Problems page is open, at most one slow check per refresh, and opening the report doesn't wait for them.
- The eye watches whoever used the Overseer for a few seconds, then looks around.
- The staff is the game's corewood log, and the Overseer now costs 10 corewood instead of 10 wood.
- The Show radius hint follows the key set in Keymaster.
- Fixed an error when the Overseer piece loads or is placed (wear states).
- The Base button shrinks the row's icons to fit instead of running past the bar.
- New Overseer model (fuling eye on a stick), added with PieceManager: build cost, crafting station and category are configurable.
- Server sync (ServerSync): the server's costs, ranges and unlocks apply to everyone when **Lock Configuration** is on.
- **Max Lines Per List** and the tier cost settings are gone (each piece's cost is its PieceManager setting); **Highlight Seconds**, **Offerings** and the favour prices are new.

## 0.1.0

- First version: the Overseer piece with five tiers, and the base report in the Compendium window.
- Report sections: overview, who's home, fuel and fuel-run totals, chores, storage and full chests, shopping list,
  repairs, ships and portals, raid history, and Problems from Hearth Sense.
- Machines register when loaded and unregister when unloaded; the report costs nothing while closed.
- Shopping list: plan items (at a quality, or a whole armour set) and pieces, and see what's left to collect and which chests hold it.
- Read-only API for other mods (docs/API.md).
- Optional links to Keymaster (hotkey), Groups, Guilds, Comfort Tweaks and Hearth Sense.
- Translations: English, French, German, Polish, Portuguese (Brazil), Russian, Spanish, Ukrainian.
