using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Overseer.Base;
using Overseer.Links;
using Overseer.Report;
using ServerSync;

namespace Overseer;

/// <summary>The settings. The ones made with <c>shared</c> decide how the game plays, so a server's own count for everyone on it.</summary>
public partial class Overseer
{
    // Nine sections at most: BepInEx sorts them as text, so a tenth would come before the second.
    private const string general = "1. General", area = "2. Base", jobs = "3. Jobs", crew = "4. Minions", guild = "4b. Adventurer Guild", favour = "5. Favour",
        report = "6. Report", alerts = "7. Alerts", mods = "8. Other Mods", keys = "9. Hotkeys";

    internal static ConfigEntry<bool> modEnabled = null!;
    internal static ConfigEntry<bool> serverLock = null!;

    /// <summary>Gameplay settings (costs, ranges, unlocks) come from the server when it locks them.</summary>
    private static readonly ConfigSync configSync = new(guid) { DisplayName = modname, CurrentVersion = version, MinimumRequiredVersion = version };
    internal static ConfigEntry<bool> unlockEverything = null!;

    internal static ConfigEntry<bool> onePerBase = null!;
    internal static ConfigEntry<bool> helpers = null!;
    internal static ConfigEntry<bool> catchUp = null!;
    internal static ConfigEntry<bool> learnElsewhere = null!;
    internal static ConfigEntry<float> learnMinutes = null!;
    internal static ConfigEntry<float> helperPatience = null!;
    internal static ConfigEntry<float> helperSpeed = null!;
    internal static ConfigEntry<float> helperWander = null!;
    internal static ConfigEntry<float> helperStagger = null!;
    internal static ConfigEntry<bool> helperMissing = null!;
    internal static ConfigEntry<bool> minionsIdle = null!;
    internal static ConfigEntry<bool> snowTracks = null!;
    internal static ConfigEntry<bool> minionSkills = null!;
    internal static ConfigEntry<float> skillSpeed = null!;
    internal static ConfigEntry<int> tradeLevel = null!;
    internal static ConfigEntry<bool> minionWork = null!;
    internal static ConfigEntry<bool> skillCounts = null!;
    internal static ConfigEntry<bool> minionHats = null!;
    internal static ConfigEntry<bool> minionTorches = null!;
    internal static ConfigEntry<bool> minionsGreet = null!;
    internal static ConfigEntry<bool> minionChairs = null!;
    internal static ConfigEntry<bool> minionDoors = null!;
    internal static ConfigEntry<bool> minionLadders = null!;
    internal static ConfigEntry<int>[] minionCount = null!;
    internal static ConfigEntry<float> automationSeconds = null!;
    internal static ConfigEntry<bool> onlyBuilt = null!;
    internal static ConfigEntry<string> tierRadius = null!;

    internal static ConfigEntry<float> refreshSeconds = null!;
    internal static ConfigEntry<float> lowFuelThreshold = null!;
    internal static ConfigEntry<bool> includeTorches = null!;
    internal static ConfigEntry<bool> inventoryButton = null!;
    internal static ConfigEntry<float> highlightSeconds = null!;
    internal static ConfigEntry<int> problemsPerRefresh = null!;
    internal static ConfigEntry<float> repairThreshold = null!;

    internal static ConfigEntry<Messages> messages = null!;
    internal static ConfigEntry<bool> hudAlerts = null!;
    internal static ConfigEntry<bool> intruderAlerts = null!;
    internal static ConfigEntry<float> monsterScanSeconds = null!;
    internal static ConfigEntry<bool> quietFrames = null!;
    internal static ConfigEntry<bool> runningLow = null!;
    internal static ConfigEntry<float> favourMinutes = null!;
    internal static ConfigEntry<bool> welcomeNote = null!;
    internal static ConfigEntry<float> welcomeMinutes = null!;
    internal static ConfigEntry<int> herdLimit = null!;
    // Server-wide switches. Off means the feature isn't there at all, whatever an Overseer's own switches say.
    internal static ConfigEntry<bool>[] jobEnabled = null!;
    internal static ConfigEntry<bool> automation = null!;
    internal static ConfigEntry<bool> targets = null!;
    internal static ConfigEntry<bool> jobOrder = null!;
    internal static ConfigEntry<bool> featSacrifice = null!;
    internal static ConfigEntry<bool> jobsCostFavour = null!;
    internal static ConfigEntry<bool> cookRefill = null!;
    internal static ConfigEntry<bool> fermenterRefill = null!;
    internal static ConfigEntry<bool> craftMissing = null!;
    internal static ConfigEntry<bool> straightOn = null!;
    internal static ConfigEntry<bool> featSurplus = null!;
    internal static ConfigEntry<bool> featTrophies = null!;
    internal static ConfigEntry<bool> featRequests = null!;
    internal static ConfigEntry<bool> featRaidFavour = null!;
    internal static ConfigEntry<bool> featCalledRaids = null!;
    internal static ConfigEntry<bool> featRaidLog = null!;
    internal static ConfigEntry<bool> featRemote = null!;
    internal static ConfigEntry<bool> featMist = null!;
    internal static ConfigEntry<bool> featSnow = null!;
    internal static ConfigEntry<bool> featBeams = null!;
    internal static ConfigEntry<bool> featEye = null!;
    internal static ConfigEntry<bool> featRestock = null!;
    internal static ConfigEntry<bool> featLog = null!;
    internal static ConfigEntry<bool> featShopping = null!;
    internal static ConfigEntry<bool> featBases = null!;
    internal static ConfigEntry<bool> featAwayStock = null!;
    internal static ConfigEntry<float> priorityFavour = null!;
    internal static ConfigEntry<bool> minionNames = null!;
    internal static ConfigEntry<bool> featWeather = null!;
    internal static ConfigEntry<bool> raidBanner = null!;
    internal static ConfigEntry<float> alertSeconds = null!;

    internal static ConfigEntry<bool> useGroups = null!;
    internal static ConfigEntry<bool> useComfortTweaks = null!;
    internal static ConfigEntry<bool> useHearthSense = null!;
    internal static ConfigEntry<bool> useAutoStore = null!;
    internal static ConfigEntry<bool> useGems = null!;
    internal static ConfigEntry<bool> useForeign = null!;

    internal static ConfigEntry<bool> guildOn = null!;
    internal static ConfigEntry<string> guildCost = null!;
    internal static ConfigEntry<bool> guildAllOpen = null!;
    internal static ConfigEntry<float> guildTripLength = null!, guildHaul = null!, guildRange = null!;

    internal static ConfigEntry<bool> areasOnMap = null!;
    internal static ConfigEntry<bool> areasOnMinimap = null!;

    /// <summary>Jobs are done at all: by minions, or unseen.</summary>
    internal static bool JobsRun => modEnabled.Value && automation.Value && (featSacrifice.Value || !jobsCostFavour.Value);

    /// <summary>There is something to spend favour on. Without that nobody hears of it.</summary>
    internal static bool UsesFavour => modEnabled.Value && automation.Value && featSacrifice.Value && jobsCostFavour.Value;

    private void BindSettings()
    {
        Config.SaveOnConfigSet = false; // or every setting writes the whole file
        BindGeneral();
        BindBase();
        BindJobs();
        BindMinions();
        BindGuild();
        BindFavour();
        BindReport();
        BindAlerts();
        BindMods();
        BindKeys();

        foreach (ConfigDefinition key in Config.Keys.ToList())
        {
            switch (Config[key])
            {
                case ConfigEntry<bool> e: e.SettingChanged += OnSettingChanged; break;
                case ConfigEntry<string> e: e.SettingChanged += OnSettingChanged; break;
                case ConfigEntry<float> e: e.SettingChanged += OnSettingChanged; break;
                case ConfigEntry<int> e: e.SettingChanged += OnSettingChanged; break;
            }
        }

        Config.SaveOnConfigSet = true;
        Config.Save();
    }

    private void BindGeneral()
    {
        modEnabled = config(general, "Enabled", true, "Turns all of Overseer on or off.");
        serverLock = config(general, "Lock Configuration", true,
            "On a server: when on, the server's costs, ranges and unlocks apply to everyone and only admins can change them.");
        configSync.AddLockingConfigEntry(serverLock);
        unlockEverything = shared(general, "Unlock Everything", false,
            "Gives every Overseer all features and the largest range, without extensions.");
        quietFrames = config(general, "Wait For Quiet Frames", true,
            "Timed checks (monster scan, alerts, automation, shopping chests) wait for a frame that isn't already slow, and never start two in the same " +
            "frame. Each waits at most 5 seconds.");
    }

    private void BindBase()
    {
        // Each piece's build cost, crafting station and category are PieceManager's settings, in the piece's own section.
        tierRadius = shared(area, "Range Per Level", "20,30,40,50,60,70,80,90",
            "How far the base reaches at each level, in metres: the Overseer alone, then with each biome's extension.");
        onePerBase = shared(area, "One Overseer Per Base", true,
            "An Overseer can't be built closer to another one than the last number of Range Per Level, so neither ever grows over the other. Ones that " +
            "already stand closer stay.");
        onlyBuilt = shared(area, "Only What Players Built", true,
            "Ruins, camps and treasure chests that came with the world are left alone: not repaired, fuelled, emptied or listed. Turn it off if you build " +
            "with a mod whose pieces have no builder.");
        areasOnMap = config(area, "Show Range On Map", true,
            "Shows how far each Overseer reaches as a circle on the map: the ones you built, and others you have been to and have access to.");
        areasOnMinimap = config(area, "Show Range On Minimap", true, "The same circles on the minimap.");
        featMist = shared(area, "Clear Mist", true, "The Wisp Beacon clears the mist across the base.");
        featSnow = shared(area, "Keep Snow Off", true, "The Frost Heart keeps snow off the base's buildings. The snow on the ground is shovelled by " +
            "minions (Shovelling Snow).");
        featBeams = config(area, "Connection Beams", true, "Beams between the Overseer and its extensions when you look at them.");
        featEye = config(area, "Moving Eye", true, "The Overseer's eye watches whoever used it last, then looks around.");
    }

    private void BindJobs()
    {
        automation = shared(jobs, "Automation", true,
            "The switch for all jobs at once. Off: minions do no work at all, whatever the switches below say, and the Overseer takes no offerings.");
        // In the order of the jobs themselves.
        (string name, string what)[] all =
        {
            ("Fuelling",
                "Minions refill fires, torches, sconces and cooking stations from the base's chests."),
            ("Machines",
                "Minions load smelters, kilns, mills, spinning wheels and fermenters, making just the charcoal or liquid frost needed."),
            ("Repairs",
                "Minions repair damaged pieces with materials from the chests."),
            ("Feeding",
                "Minions feed tame animals from the chests."),
            ("Collecting",
                "Minions carry finished bars, coal, honey, mead and harvests into chests."),
            ("Harvesting",
                "Minions pick ripe crops and replant them when the seed is in a chest."),
            ("Shooing Monsters",
                "The Overseer drives weak monsters out of the base for a little favour each. Animals that are being tamed, fed or kept in a pen are left alone."),
            ("Cooking",
                "Minions take food off cooking stations before it burns and carry it to a chest."),
            ("Sorting Chests",
                "Minions sort the base's chests: drop-off chests emptied, split stacks merged, things carried to where their kind lives."),
            ("Stocking Chests",
                "Minions keep stocked chests topped up, and bring your shopping list's materials to shopping chests."),
            ("Crafting Shopping List",
                "Plain shopping-list items are crafted at the base's stations once the chests hold the materials, into the shopping chest."),
            ("Defences",
                "Minions load ballistas with bolts and shield generators with fuel from the chests. During a raid that comes before everything else."),
            ("Unloading Carts And Ships",
                "Minions carry the cargo of parked carts and ships into the base's chests, only from holds set to unload with the chest mode key."),
            ("Shovelling Snow",
                "Minions shovel the Deep North's snow off the ground around the Overseer, once the Frost Heart is built, and it doesn't come back. Costs no " +
                "favour. Tilled fields and crops keep theirs.")
        };
        jobEnabled = new ConfigEntry<bool>[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            jobEnabled[i] = shared(jobs, all[i].name, true, all[i].what + " Off hides the switch in every base.");
        }

        cookRefill = shared(jobs, "Cooking Adds Raw Food", true,
            "With Cooking on, minions also put raw food from the chests on cooking stations while their fire burns. Off: they only take cooked food off.");
        fermenterRefill = shared(jobs, "Machines Include Fermenters", true,
            "With Machines on, minions also put mead bases from the chests into empty fermenters.");
        craftMissing = shared(jobs, "Crafting Makes What Is Missing", true,
            "With Crafting on, minions also craft what production targets, stocked chests and the shopping list still lack, from scratch: mead bases, " +
            "dough, bronze for nails. Off: they only craft shopping-list items whose materials are in the chests.");
        straightOn = shared(jobs, "Straight To The Next Job", true,
            "A minion with something in its hands takes it straight to a machine, fire or table within 25 m that needs it, such as coal from the kiln to the smelter, " +
            "and only the rest to a chest. Off: everything goes into a chest first.");
        targets = shared(jobs, "Production Targets", true,
            "How many of a thing the minions keep in stock, set on the report's Storage page. Off: those that are set don't count and the list is gone.");
        jobOrder = shared(jobs, "Job Order", true,
            "What minions do first and last, set in the report. Off: all jobs are the same, and no favour is kept for the first ones.");
        automationSeconds = shared(jobs, "Round Seconds", 30f,
            new ConfigDescription("How long one round of all jobs over the base takes. Higher is cheaper but slower to react.",
                new AcceptableValueRange<float>(5f, 300f)));
        catchUp = shared(jobs, "Catch Up After Time Away", true,
            "When a base with automated machines loads after you were away, the Overseer keeps its kilns and smelters loaded " +
            "through the time away (up to an hour, the game's own limit), spread over a few frames.");
        learnElsewhere = config(jobs, "Skip Machines Others Look After", true,
            "When a machine's job keeps getting done before a minion gets there (another automation mod, a friend), the Overseer " +
            "leaves that machine alone for a while instead of fighting over it.");
        learnMinutes = config(jobs, "Skip Minutes", 30f,
            new ConfigDescription("How long a machine that others look after is left alone.", new AcceptableValueRange<float>(1f, 1440f)));
    }

    private void BindMinions()
    {
        helpers = config(crew, "Show Minions", true,
            "Little one-eyed minions live in the base and do its jobs, and you see them while you are near. " +
            "Off: the same work goes on at the same pace, without seeing anybody do it.");
        minionsIdle = shared(crew, "Idle Minions Stay Out", true,
            "Minions with nothing to do sit on free chairs and benches, or else by a fire or under a roof near the Overseer. Off: they poof out when there " +
            "is no job left and back in for the next one. Works straight away.");
        helperMissing = config(crew, "Show What Is Missing", true,
            "When a fire, an animal or a field needs something the chests don't have, a minion goes there, shrugs and shows what is missing " +
            "(once every five minutes for each thing).");
        minionNames = config(crew, "Show Names", true, "Looking at a minion up close shows its name. Give them names on the report's Minions page.");
        // One number for each level: the Overseer alone, then each extension in the order they are built.
        string[] stages = { "Overseer Alone", "Tally Post", "Guck Lantern", "Frost Horn", "Herd Drum", "Wisp Beacon", "Flametal Engine", "Frost Heart" };
        int[] counts = { 2, 3, 4, 5, 6, 8, 10, 12 };
        minionCount = new ConfigEntry<int>[stages.Length];
        for (int i = 0; i < stages.Length; i++)
        {
            minionCount[i] = shared(crew, $"Minions At Level {i + 1} ({stages[i]})", counts[i],
                new ConfigDescription($"How many minions a base has at level {i + 1} ({stages[i]}), which is also how many jobs it can do at the same time. " +
                    $"Each one costs a little frame time while you can see it.",
                    new AcceptableValueRange<int>(1, 30)));
        }

        minionSkills = shared(crew, "Minions Learn", true,
            "Minions get better at what they do. The best one gets the cooking, crafting and harvesting, and its level counts for what comes out, as yours does. " +
            "Off: they are all the same.");
        skillSpeed = shared(crew, "Learning Speed", 1f,
            new ConfigDescription("How fast minions learn. 2 is twice as fast.", new AcceptableValueRange<float>(0f, 20f)));
        tradeLevel = shared(crew, "Own Trade From Level", 20,
            new ConfigDescription("From this level a minion's best skill is its trade: it keeps that hat on, does those jobs first and other jobs last. " +
                "0 = no trades.", new AcceptableValueRange<int>(0, 100)));
        skillCounts = shared(crew, "Skilled Work", true,
            "A minion's level counts for what comes out, such as extra items, and the best one gets the cooking, crafting and harvesting. " +
            "Off: they still learn, but the work comes out the same whoever does it.");
        minionWork = shared(crew, "Minion Priorities", true,
            "The report's Priorities page: what each minion does first, last or never. Off: the page is gone, what was set there doesn't count, and every minion does everything.");
        minionHats = shared(crew, "Wear Hats", true, "Minions wear a hat for each job. Off: no hats, and no way back to the Overseer to change them.");
        minionTorches = config(crew, "Carry Torches", true, "Minions carry a torch in the dark.");
        minionsGreet = shared(crew, "Wave And Cheer", true,
            "Minions wave when you come home or pass by, cheer when there is a reason to, and answer when you do.");
        minionChairs = shared(crew, "Sit On Chairs", true, "Minions with nothing to do sit on free chairs and benches. Off: only by the fire.");
        minionDoors = shared(crew, "Open Doors", true,
            "Minions open doors on their way and close them again. Off: a shut door is a wall to them, and jobs behind it take much longer or aren't done.");
        minionLadders = shared(crew, "Climb Ladders", true,
            "Minions climb ladders and jump over gaps in stairs. Off: they only go where they can walk.");
        helperSpeed = shared(crew, "Speed", 5f,
            new ConfigDescription("How fast minions run, in metres per second; each one is a little faster or slower.", new AcceptableValueRange<float>(1f, 15f)));
        snowTracks = config(crew, "Tracks In The Snow", true,
            "Minions tread down the Deep North's deep snow where they walk.");
        helperWander = config(crew, "Wander", 0.5f,
            new ConfigDescription("How much minions weave off the straight line, in metres. 0 = on rails.", new AcceptableValueRange<float>(0f, 2f)));
        helperStagger = config(crew, "Seconds Between Minions", 1.2f,
            new ConfigDescription("About how long between one minion setting off and the next (varies a little).", new AcceptableValueRange<float>(0f, 10f)));
        helperPatience = shared(crew, "Patience Seconds", 120f,
            new ConfigDescription("How long a job takes when the minion can't get there, whether it is stuck or there is no way. It is busy with it all " +
                "that time, and it is always " +
                "at least twice as long as walking. When there is no way out from the Overseer at all, such jobs aren't done.", new AcceptableValueRange<float>(30f, 600f)));
    }

    private void BindGuild()
    {
        guildOn = shared(guild, "Adventurer Guild", true,
            "Build a guild ledger, and send minions on expeditions to biomes whose boss you have beaten. Off: it can't be built, and ledgers that stand " +
            "already do nothing. Parties that are out come home once it is on again.");
        guildCost = shared(guild, "Guild Ledger Cost", "Wood:10,LeatherScraps:4,Feathers:2,Resin:2", "What the guild's ledger costs, as item:amount with commas between them.");
        guildAllOpen = shared(guild, "All Biomes Open", false, "Every biome can be sent to, whichever bosses have fallen.");
        guildTripLength = shared(guild, "Trip Length", 1f,
            new ConfigDescription("How long trips take. 0.5 is half as long, for the same haul.", new AcceptableValueRange<float>(0.01f, 10f)));
        guildHaul = shared(guild, "Haul Size", 1f, new ConfigDescription("How much parties bring back. 2 is twice as much.", new AcceptableValueRange<float>(0.1f, 10f)));
        guildRange = shared(guild, "Guild Range", 12f,
            new ConfigDescription("How far from the ledger chests, seats and fires belong to the guild, in metres.", new AcceptableValueRange<float>(4f, 30f)));
    }

    private void BindFavour()
    {
        featSacrifice = shared(favour, "Offerings", true, "Offerings can be sacrificed to the Overseer for favour. Off also stops all jobs, unless Jobs Cost Favour is off too.");
        jobsCostFavour = shared(favour, "Jobs Cost Favour", true,
            "Off: all jobs are free and there is no favour any more: no offerings, requests or called raids.");
        featSurplus = shared(favour, "Surplus Offerings", true, "Biome surplus (bone fragments, entrails...) can be used on the Overseer from the hotbar.");
        featTrophies = shared(favour, "Trophy Offerings", true, "Trophies can be used on the Overseer from the hotbar for favour, one at a time (Shift for the stack).");
        featRequests = shared(favour, "Requests", true, "The Overseer asks for something now and then and gives a good amount of favour for it.");
        featRaidFavour = shared(favour, "Favour For Raids", true, "A base with the Frost Horn earns favour when it gets through one of the game's raids " +
            "with somebody home.");
        featCalledRaids = shared(favour, "Called Raids", true,
            "Now and then the Overseer wants a raid. A player with access can then call it from the report: monsters of the base's stage go for it, and " +
            "protecting it earns favour.");
        priorityFavour = shared(favour, "Favour Kept For First Jobs", 20f,
            new ConfigDescription("Job order, set in the report: below this much favour only the jobs set to go first are done. Jobs set to go last " +
                "already stop at twice this. " +
                "No effect in a base where no job was moved.", new AcceptableValueRange<float>(0f, 1000f)));
    }

    private void BindReport()
    {
        inventoryButton = config(report, "Inventory Button", true,
            "The Base button in the inventory, next to the Compendium's. It is only there while you are inside a base you have access to.");
        refreshSeconds = config(report, "Refresh Seconds", 5f,
            new ConfigDescription("How often the open report updates. Nothing is checked while it is closed.", new AcceptableValueRange<float>(1f, 30f)));
        highlightSeconds = config(report, "Highlight Seconds", 60f,
            new ConfigDescription("How long things clicked in the report stay highlighted through walls.", new AcceptableValueRange<float>(5f, 600f)));
        lowFuelThreshold = config(report, "Low Fuel Threshold", 0.25f,
            new ConfigDescription("Fires, hot tubs and smelters are listed when their fuel is below this share of full.", new AcceptableValueRange<float>(0f, 1f)));
        includeTorches = config(report, "List Torches", true, "Also lists torches and sconces that are low on fuel.");
        repairThreshold = config(report, "Repair Threshold", 0.9f,
            new ConfigDescription("Pieces below this share of full health are listed as needing repair.", new AcceptableValueRange<float>(0.1f, 1f)));
        featWeather = config(report, "List Pieces In The Rain", true,
            "The Repairs tab lists pieces standing in the rain without a roof, which the game wears down to half health.");
        featRemote = shared(report, "Fuel All And Repair All", true, "The report's Fuel all and Repair all buttons (Wisp Beacon).");
        featRestock = shared(report, "Restock Me", true,
            "Players can save what they like to carry (food, arrows, potions) and fill it up from the base's chests with a key.");
        featLog = shared(report, "Base Log", true,
            "The report's Base log page: what the minions did each day, and who put what into the shared chests or took it out.");
        featShopping = config(report, "Shopping List", true, "The report's Shopping list page and its keys. Off keeps what is on your list for later.");
        featBases = config(report, "All My Bases", true, "The report's page about all your bases, wherever you are.");
        featAwayStock = config(report, "Remember Stored Items", true,
            "Your character remembers what was in a base's chests, for the shopping list and All my bases when you are away.");
        featRaidLog = shared(report, "Raid Log", true, "Attacks on the base are recorded for the Raids tab.");
    }

    private void BindAlerts()
    {
        messages = config(alerts, "Messages", Messages.Important,
            "Which messages come up on the screen. Important: only what needs you, which is a request, a raid or intruders, the favour running out and minions " +
            "that are shut in. All: also new work, chests running low, coming home, big herds and what minions reached. None: nothing. Everything is in " +
            "the report either way.");
        hudAlerts = config(alerts, "New Work Messages", true,
            "With Messages on All. From the Frost Horn, shows a short message when something new needs doing while you are home.");
        runningLow = config(alerts, "Running Low Messages", true,
            "While you are home: a message when the favour is nearly used up and, with Messages on All, when a stocked chest is under half full with " +
            "nothing left in the base to refill it.");
        favourMinutes = config(alerts, "Favour Low Minutes", 10f,
            new ConfigDescription("Running low: warns when the favour will last less than this many minutes at the current rate.",
                new AcceptableValueRange<float>(1f, 120f)));
        alertSeconds = config(alerts, "Check Seconds", 30f,
            new ConfigDescription("How often the base is checked for new work and things running low while you are home.",
                new AcceptableValueRange<float>(5f, 300f)));
        intruderAlerts = config(alerts, "Intruder Messages", true,
            "From the Frost Horn, a message and a short map ping when monsters walk into a base that is loaded (you or a friend is near), at most every " +
            "two minutes. Not for those the Overseer drives off.");
        monsterScanSeconds = config(alerts, "Monster Scan Seconds", 10f,
            new ConfigDescription("How often the Frost Horn looks for monsters in loaded bases (intruder messages and shooing). Higher is cheaper but reacts later.",
                new AcceptableValueRange<float>(1f, 60f)));
        raidBanner = config(alerts, "Raid Messages", true,
            "From the Frost Horn, names the base when a raid starts at it, and sums up hits and losses when it ends.");
        welcomeNote = config(alerts, "Welcome Home Message", true,
            "With Messages on All. Coming back to a base after a while: a note on what the Overseer got done, raids since you left and the favour left.");
        welcomeMinutes = config(alerts, "Welcome Home After Minutes", 10f,
            new ConfigDescription("How long you need to have been away for the welcome home message.", new AcceptableValueRange<float>(1f, 1440f)));
        herdLimit = config(alerts, "Large Herd Size", 25,
            new ConfigDescription("With Messages on All. From the Herd Drum: warns when a base has more than this many tame animals of one kind (big herds " +
                "cost frames). 0 = off.",
                new AcceptableValueRange<int>(0, 500)));
    }

    private void BindMods()
    {
        useGroups = config(mods, "Groups And Guilds", true,
            "When Groups or Guilds is installed, marks members in Who's home and lists who is away.");
        useComfortTweaks = config(mods, "Comfort Tweaks", true, "When Comfort Tweaks is installed, adds a comfort summary to the report.");
        useHearthSense = config(mods, "Hearth Sense", true, "When Hearth Sense is installed, adds a Problems tab listing what isn't working.");
        problemsPerRefresh = config(mods, "Hearth Sense Checks Per Refresh", 8,
            new ConfigDescription("How many machines Hearth Sense checks each time the open report updates, to keep big bases smooth.",
                new AcceptableValueRange<int>(1, 100)));
        useAutoStore = config(mods, "AzuAutoStore Follows Chest Modes", true,
            "When AzuAutoStore is installed, it puts nothing into hands off, stocked and shopping chests in an Overseer's base.");
        useGems = shared(mods, "Jewelcrafting", true, "When Jewelcrafting is installed, minions cut gems for a production target or the shopping list.");
        useForeign = shared(mods, "Use What Other Mods Added", true,
            "Minions also look after machines, fires, crops and animals of other mods, and craft at their tables. Off: they leave those alone. " +
            "Repairs are done either way.");
    }

    private void BindKeys()
    {
        // With Keymaster the keys live there (listed under Overseer); otherwise they are ordinary settings here.
        if (!Hotkeys.RegisterWithKeymaster())
        {
            foreach (HotkeyAction action in Hotkeys.All)
            {
                action.Entry = config(keys, action.ConfigKey, action.DefaultKey,
                    action.Description + " Install Keymaster to set it there with clash checks.");
            }
        }
    }

    private int order;

    private ConfigEntry<T> config<T>(string group, string key, T value, ConfigDescription description)
    {
        // Keep entries in the order they are declared in ConfigurationManager.
        description = new ConfigDescription(description.Description, description.AcceptableValues,
            description.Tags.AddItem(new ConfigurationManagerAttributes { Order = --order }).ToArray());
        return Config.Bind(group, key, value, description);
    }

    private ConfigEntry<T> config<T>(string group, string key, T value, string description) => config(group, key, value, new ConfigDescription(description));

    private ConfigEntry<T> shared<T>(string group, string key, T value, ConfigDescription description)
    {
        ConfigEntry<T> entry = config(group, key, value, description);
        configSync.AddConfigEntry(entry).SynchronizedConfig = true;
        return entry;
    }

    private ConfigEntry<T> shared<T>(string group, string key, T value, string description) => shared(group, key, value, new ConfigDescription(description));
}

// ReSharper disable once ClassNeverInstantiated.Global
internal sealed class ConfigurationManagerAttributes
{
    public int? Order;
}
