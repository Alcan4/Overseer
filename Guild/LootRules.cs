using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Overseer.Guild;

/// <summary>How many finds in a hundred come from each kind of place. Kinds a biome has nothing of are left out, and the others share what is left.</summary>
public sealed class Shares
{
    public float World { get; set; } = 55f;
    public float Monsters { get; set; } = 25f;
    public float Places { get; set; } = 15f;
    public float Mods { get; set; } = 5f;

    public float Of(Source source, BiomeRules rules) => Math.Max(0f, source switch
    {
        Source.World => World,
        Source.Monsters => Monsters,
        Source.Places => Places,
        _ => rules.Mods ?? Mods
    });
}

/// <summary>What the player set for one item: that many finds in a hundred, whatever the game's data says.</summary>
public sealed class Change
{
    public float Chance { get; set; }
    public int Min { get; set; } = 1;
    public int Max { get; set; } = 1;
}

/// <summary>What going out does to adventurers.</summary>
public sealed class GuildRules
{
    public float Damage { get; set; } = 30f; // about, for a day in a biome whose skill they just have; they have 100 health
    public float DeathLoot { get; set; } = 75f; // percent of a dead one's part of the haul that is gone
    public float DeathDays { get; set; } = 1f; // until a dead one is back
    public bool Skill { get; set; } = true; // a biome's skill is needed to go there
    public float Armour { get; set; } = 40f; // percent less damage in a full set of the biome's armour, from a stand near the ledger
    public float Trophy { get; set; } = 5f; // percent less damage for each different trophy of the biome that hangs there
    public bool Mead { get; set; } = true; // a healing mead in the chests is used up instead of a death
    public bool Rescue { get; set; } = true; // the dead leave a grave with what they lost
    public bool Nicknames { get; set; } = true;
    public bool Stories { get; set; } = true; // by the fire, for whoever sits down with them
    public int Ledger { get; set; } = 20; // trips it remembers
}

public sealed class BiomeRules
{
    // What a guild has to have around its ledger, and the level each one who goes has to have. Left out: as in the default.
    public int? Skill { get; set; }
    public int? Storage { get; set; }
    public int? Comfort { get; set; }
    public float? Armour { get; set; }

    /// <summary>The world has to have one of these; the game sets them when a boss falls.</summary>
    public List<string> OpensWith { get; set; } = new();

    /// <summary>What is in dungeons and camps, and how much of it compared with the others here.</summary>
    public Dictionary<string, float> Places { get; set; } = new();

    public Dictionary<string, Change> Set { get; set; } = new();
    public List<string> Never { get; set; } = new();
    public float? Mods { get; set; }
}

/// <summary>The player's file, xyz.alcan.overseer.guild.yml.</summary>
public sealed class LootRules
{
    public GuildRules Guild { get; set; } = new();
    public Shares Shares { get; set; } = new();
    public Dictionary<string, BiomeRules> Biomes { get; set; } = new();

    /// <summary>The biomes in the order one gets to them, by the game's names for them.</summary>
    public static readonly string[] Order = { "Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "DeepNorth" };

    /// <summary>What a biome that isn't in the file goes by.</summary>
    public static readonly LootRules Default = Parse(DefaultText());

    public BiomeRules Of(string biome)
    {
        foreach (KeyValuePair<string, BiomeRules> kv in Biomes) if (string.Equals(kv.Key, biome, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return ReferenceEquals(this, Default) ? new BiomeRules() : Default.Of(biome);
    }

    public int Skill(string biome) => Of(biome).Skill ?? Default.Of(biome).Skill ?? 0;
    public int Storage(string biome) => Of(biome).Storage ?? Default.Of(biome).Storage ?? 0;
    public int Comfort(string biome) => Of(biome).Comfort ?? Default.Of(biome).Comfort ?? 0;

    public float Armour(string biome) => Of(biome).Armour ?? Default.Of(biome).Armour ?? 0f;

    /// <summary>Throws when the text has a mistake in it.</summary>
    public static LootRules Parse(string text)
    {
        LootRules rules = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build()
            .Deserialize<LootRules>(text) ?? new LootRules();
        rules.Guild ??= new GuildRules();
        rules.Shares ??= new Shares();
        rules.Biomes ??= new Dictionary<string, BiomeRules>();
        foreach (string name in rules.Biomes.Keys.ToList())
        {
            BiomeRules b = rules.Biomes[name] ??= new BiomeRules();
            b.OpensWith ??= new List<string>();
            b.Places ??= new Dictionary<string, float>();
            b.Set ??= new Dictionary<string, Change>();
            b.Never ??= new List<string>();
            foreach (string item in b.Set.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) b.Set.Remove(item);
        }

        return rules;
    }

    /// <summary>What is written for the player to read: the tables as they are now. Changing that file does nothing.</summary>
    public static string Show(IEnumerable<KeyValuePair<string, LootTable>> tables)
    {
        var w = new StringBuilder();
        w.Append("# What minions can find in each biome, worked out from the game and the mods you have. Written anew each time you play.\n");
        w.Append("# Changing this file does nothing. Make your changes in xyz.alcan.overseer.guild.yml.\n");
        foreach (KeyValuePair<string, LootTable> kv in tables)
        {
            w.Append('\n').Append(kv.Key).Append(":\n");
            foreach (Loot l in kv.Value.Loots)
            {
                w.Append("  ").Append(Quoted(l.Item)).Append(": { chance: ").Append(l.Chance.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(", min: ").Append(l.Min).Append(", max: ").Append(l.Max).Append(" }\n");
            }
        }

        return w.ToString();
    }

    private static string Quoted(string name) => name.All(c => char.IsLetterOrDigit(c) || c == '_') && name.Length > 0 && char.IsLetter(name[0]) ? name : "\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    public static string DefaultText() =>
        """
        # What the guild's minions bring back. Saved changes apply straight away; on a server, the server's file is used by everyone.
        # The tables are worked out from the game, other mods' items included. xyz.alcan.overseer.guild.found.yml shows the result.

        guild:
          damage: 30      # about what a day out costs an adventurer of the biome's skill, out of 100 health; 0 = nobody gets hurt
          deathLoot: 75   # percent of a dead adventurer's part of the haul that is lost
          deathDays: 1    # days until a dead adventurer is back
          skill: true     # false = a beaten boss is enough, but a low skill still gets hurt more
          armour: 40      # percent less damage with a full set of the biome's armour on a stand near the ledger, one stand each
          trophy: 5       # percent less damage for each different trophy of the biome's monsters on an item stand there, up to four
          mead: true      # a healing mead in the chests is used up instead of a death
          rescue: true    # the dead leave a grave on the map; who gets there in time brings back the loot and the adventurer
          nicknames: true # they earn names from what happened to them
          stories: true   # sit down with them, and they tell of their trips; hearing one makes Rested last longer
          ledger: 20      # trips the ledger remembers

        # How many finds in 100 come from each kind of place. A biome without one of them leaves its share to the others.
        shares:
          world: 55      # plants, rocks, ore and trees
          monsters: 25   # what monsters and animals drop
          places: 15     # dungeons and camps, from the lists below
          mods: 5        # items other mods added to the world

        # For each biome:
        #   opensWith: it opens once the world has one of these keys, which the game sets when a boss falls. [] = open from the start
        #   skill: the Adventuring each has to have to go there, 0 to 100; a day out teaches 5
        #   armour: what a full set there has, for the armour stands above
        #   storage: slots in chests around the ledger; comfort: at the seats by the fire
        #   places: what is in its dungeons and camps, and how much of it; more is more common
        #   set: your own chance for an item, in finds out of 100, and how many one find is, such as
        #        set: { Copper: { chance: 5, min: 1, max: 2 } }
        #   never: items that never turn up, such as never: [Stone, Dandelion]
        #   mods: this biome's own number for "mods" above
        biomes:
          Meadows:
            opensWith: [defeated_eikthyr]
            skill: 0
            storage: 10
            comfort: 3
            armour: 6
            places: { QueenBee: 2, Coins: 2 }
          BlackForest:
            opensWith: [defeated_gdking]
            skill: 5
            storage: 20
            comfort: 4
            armour: 18
            places: { SurtlingCore: 2, BoneFragments: 6, Amber: 2, Coins: 3, Ruby: 1 }
          Swamp:
            opensWith: [defeated_bonemass]
            skill: 15
            storage: 30
            comfort: 6
            armour: 42
            places: { IronScrap: 20, WitheredBone: 3, Chain: 1, Amber: 1, AmberPearl: 1 }
          Mountain:
            opensWith: [defeated_dragon]
            skill: 25
            storage: 40
            comfort: 8
            armour: 60
            places: { Crystal: 2, WolfHairBundle: 2, JuteRed: 1 }
          Plains:
            opensWith: [defeated_goblinking]
            skill: 35
            storage: 60
            comfort: 10
            armour: 78
            places: { Barley: 4, Flax: 4, BlackMetalScrap: 4, Coins: 3 }
          Mistlands:
            opensWith: [defeated_queen]
            skill: 45
            storage: 80
            comfort: 11
            armour: 96
            places: { BlackCore: 1, Softtissue: 4, IronScrap: 2, CopperScrap: 4, JuteBlue: 1 }
          AshLands:
            opensWith: [defeated_fader]
            skill: 55
            storage: 100
            comfort: 12
            armour: 114
            places: { CharredBone: 4, FlametalOreNew: 2 }
          DeepNorth:
            opensWith: [defeated_frozenking_p3]
            skill: 65
            storage: 120
            comfort: 13
            armour: 130
            places: { Gold: 1 }
        """ + "\n";
}
