using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Overseer.Guild;

/// <summary>A party that is out: who went, where to, and when it is back by the world's clock.</summary>
public sealed class Trip
{
    public string Biome = "";
    public readonly List<int> Who = new();
    public double Back;
    public float Days = 1f;
    public float Finds = 1f; // times the usual haul
    public string Order = "";
    public float Care = 1f; // what armour and trophies leave of the damage
}

/// <summary>One trip in the ledger.</summary>
public sealed class Entry
{
    public int Day;
    public string Biome = "";
    public readonly List<int> Who = new();
    public readonly List<int> Damage = new(); // of each of them
    public readonly List<int> Dead = new();
    public readonly List<int> Saved = new(); // by a mead
    public int Lost; // things the dead ones had on them
    public int Story, Hero; // a line about one of them
    public readonly Dictionary<string, int> Loot = new();
}

/// <summary>Where somebody died, with what was lost there. It is gone when that one is back by itself.</summary>
public sealed class Grave
{
    public string Id = "";
    public int Who;
    public string Biome = "";
    public bool Placed; // a place for it was found
    public float X, Z;
    public readonly Dictionary<string, int> Loot = new();
}

public sealed class Adventurer
{
    public float Health = GuildState.Full; // at the time below
    public double At;
    public bool Resting; // has a seat by a fire
    public float Fed; // health still to come from what it ate
    public double NextMeal;
    public double DeadUntil; // 0 = alive
    public float Skill; // at adventuring, 0 to 100
    public double Told; // until when Overseer thinks it is away; 0 = not
    public string Name = ""; // as Overseer last called it
    public int Deaths, Saves, Close; // died, saved by a mead, came home with hardly any health
    public readonly Dictionary<string, int> Been = new();

    public bool Dead => DeadUntil > 0;
    /// <summary>Nothing worth writing down has happened to it.</summary>
    public bool New => Skill <= 0f && Told == 0 && Health >= GuildState.Full && !Resting && NextMeal == 0 && !Dead && Deaths == 0 && Name.Length == 0 && Been.Count == 0;

    public bool Hurt(double now, double day) => !Dead && (Fed > 0f || Now(now, day) < GuildState.Full - 0.5f);

    /// <summary>Its health now, with what it slept and ate back since.</summary>
    public float Now(double now, double day) => Dead ? 0f : Resting ? Health + Math.Min(Fed, Healed(now, day)) : Health;

    private float Healed(double now, double day) => (float)Math.Max(0.0, Math.Min(1e6, (now - At) / (day * GuildState.HealDays) * GuildState.Full));

    internal void Settle(double now, double day)
    {
        if (Resting)
        {
            float got = Math.Min(Fed, Healed(now, day));
            Health = Math.Min(GuildState.Full, Health + got);
            Fed = Health >= GuildState.Full ? 0f : Fed - got;
        }

        At = now;
    }
}

/// <summary>
/// Everything a guild remembers, as two texts on its ledger: how things are, and the trips made. Nothing in here knows the game, so it
/// can be tested without it.
/// </summary>
public sealed class GuildState
{
    /// <summary>The first are the guild's own; after them come Overseer's minions, by their place in the crew of the base.</summary>
    public const int Members = 4, Most = 30, All = Members + Most;

    public const int Party = 4, Stories = 10, DeathStories = 3;
    public const float Full = 100f;
    public const double HealDays = 0.5; // from nothing to full, with enough to eat
    public const float FindsPerDay = 10f; // for each one who goes
    public const int VeteranTrips = 10; // trips to a biome until somebody knows all of it
    public const float SkillPerDay = 5f, TopSkill = 100f;
    private const float VeteranBonus = 0.25f, SkillBonus = 0.25f, OrderCost = 0.75f;
    private const float LeastHurt = 0.4f, MostHurt = 1.6f; // of what a trip does on average
    private const float MeadLeaves = 10f, CloseCall = 12f; // health
    private const double BadLuck = 0.1, BadHurts = 1.3;

    public readonly List<Trip> Trips = new();
    public readonly List<Entry> Ledger = new(); // the newest first
    public readonly Dictionary<string, int> Haul = new(); // what found no room in the chests yet
    public readonly List<Grave> Graves = new();
    public readonly Adventurer[] Crew = Enumerable.Range(0, All).Select(_ => new Adventurer()).ToArray();

    public bool Own; // sends its own four, though it could send Overseer's minions

    private static readonly string[] names = { "Bo", "Pip", "Nubbe", "Tott" };

    public string Name(int who) => who < Members ? names[who] : Crew[who].Name.Length > 0 ? Crew[who].Name : "?";

    public string Names(IEnumerable<int> who) => string.Join(", ", who.Select(Name));

    /// <summary>Overseer calls it that now. True when that is new.</summary>
    public bool Rename(int who, string name)
    {
        name = name.Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ');
        if (Crew[who].Name == name) return false;
        Crew[who].Name = name;
        return true;
    }

    public bool Out(int who) => Trips.Any(t => t.Who.Contains(who));

    public bool Away(int who) => Crew[who].Dead || Out(who);

    /// <summary>How often this one has been there.</summary>
    public int Been(int who, string biome) => Crew[who].Been.TryGetValue(biome, out int n) ? n : 0;

    private float Knows(int who, string biome) => Math.Min(1f, Been(who, biome) / (float)VeteranTrips);

    /// <summary>About how many finds this party brings, before luck.</summary>
    public float Expected(string biome, IReadOnlyCollection<int> who, float days, float times, string order)
    {
        float hands = 0f;
        foreach (int w in who) hands += 1f + VeteranBonus * Knows(w, biome) + SkillBonus * Crew[w].Skill / TopSkill;
        return hands * FindsPerDay * days * times * (order.Length > 0 ? OrderCost : 1f);
    }

    /// <summary>What such a trip does to this one on average. Every point of skill above the biome's helps, every one below hurts.</summary>
    public float Hurt(int who, string biome, float days, float skill, float damage)
    {
        double way = Math.Pow(1.023, skill - Crew[who].Skill);
        return (float)(damage * days * Math.Min(3.0, Math.Max(0.35, way)) * (1f - 0.2f * Knows(who, biome)));
    }

    public const int MostTrophies = 4;

    /// <summary>
    /// What a party's preparation leaves of the damage: armour on stands, the best first, one stand for each who isn't out already, and
    /// different trophies of the biome.
    /// </summary>
    public static float Care(IReadOnlyList<float> stands, int taken, int going, float fullSet, int trophies, GuildRules rules)
    {
        float worn = 0f;
        for (int i = taken; i < taken + going && i < stands.Count; i++) worn += fullSet > 0f ? Math.Min(1f, stands[i] / fullSet) : 0f;
        float armour = going > 0 ? Part(rules.Armour) * worn / going : 0f;
        return (1f - armour) * (1f - Part(rules.Trophy) * Math.Min(MostTrophies, trophies));

        static float Part(float percent) => Math.Min(0.9f, Math.Max(0f, percent / 100f));
    }

    /// <summary>How likely this one dies on it, 0 to 1, leaving with this much health.</summary>
    public static double Risk(float health, float hurt)
    {
        return (1 - BadLuck) * Over(hurt) + BadLuck * Over(hurt * BadHurts);

        double Over(double average) => average <= 0 ? 0 : Math.Min(1.0, Math.Max(0.0, (MostHurt - health / average) / (MostHurt - LeastHurt)));
    }

    /// <summary>False when nobody goes or one of them can't.</summary>
    public bool Send(Trip trip, double now = 0, double day = 1800)
    {
        if (trip.Who.Count == 0 || trip.Who.Distinct().Count() != trip.Who.Count || trip.Who.Any(w => w < 0 || w >= All || Away(w))) return false;
        foreach (int w in trip.Who)
        {
            Crew[w].Settle(now, day);
            Crew[w].Resting = false;
        }

        Trips.Add(trip);
        return true;
    }

    /// <summary>The next party that should be back by now.</summary>
    public Trip? Due(double now)
    {
        foreach (Trip t in Trips) if (t.Back <= now) return t;
        return null;
    }

    /// <summary>A party comes home: its haul is drawn and put with what is waiting, and it is written down who got how hurt.</summary>
    public Entry Home(Trip trip, LootTable table, float skill, GuildRules rules, double now, double day, Func<double> random, Func<bool>? mead = null)
    {
        Trips.Remove(trip);
        double luck = random();
        bool bad = luck < BadLuck, good = luck > 0.9;
        var entry = new Entry { Biome = trip.Biome, Day = (int)(now / day) };
        entry.Who.AddRange(trip.Who);
        double finds = Expected(trip.Biome, trip.Who, trip.Days, trip.Finds, trip.Order) * (bad ? 0.5 : good ? 1.25 : 1.0);
        var lostThings = new List<KeyValuePair<string, int>>();
        foreach (int w in trip.Who)
        {
            Adventurer a = Crew[w];
            double hurt = Hurt(w, trip.Biome, trip.Days, skill, Math.Max(0f, rules.Damage) * trip.Care) * (LeastHurt + (MostHurt - LeastHurt) * random()) * (bad ? BadHurts : 1.0);
            entry.Damage.Add((int)Math.Round(hurt));
            a.Been[trip.Biome] = Been(w, trip.Biome) + 1;
            a.At = now;
            a.Resting = false;
            a.Fed = 0f;
            a.NextMeal = 0;
            bool alive = hurt < a.Health;
            if (!alive && rules.Mead && mead != null && mead())
            {
                alive = true;
                entry.Saved.Add(w);
                a.Saves++;
                a.Health = (float)hurt + MeadLeaves;
            }

            if (alive)
            {
                a.Health -= (float)hurt;
                if (a.Health < CloseCall) a.Close++;
                a.Skill = Math.Min(TopSkill, a.Skill + trip.Days * SkillPerDay);
            }
            else
            {
                a.Health = 0f;
                a.DeadUntil = now + Math.Max(0.01, rules.DeathDays) * day;
                entry.Dead.Add(w);
                a.Deaths++;
            }
        }

        double gone = entry.Dead.Count / (double)trip.Who.Count * Math.Min(100f, Math.Max(0f, rules.DeathLoot)) / 100.0;
        foreach (KeyValuePair<string, int> kv in table.Draw(Math.Max(1, (int)Math.Round(finds)), trip.Order, random))
        {
            int lost = Math.Min(kv.Value, (int)(kv.Value * gone + random() * 0.9999)); // a part of one thing is a chance to lose it
            if (gone <= 0) lost = 0;
            entry.Lost += lost;
            if (lost > 0) lostThings.Add(new KeyValuePair<string, int>(kv.Key, lost));
            int kept = kv.Value - lost;
            if (kept <= 0) continue;
            entry.Loot[kv.Key] = kept;
            Haul.TryGetValue(kv.Key, out int before);
            Haul[kv.Key] = before + kept;
        }

        if (rules.Rescue)
        {
            for (int i = 0; i < entry.Dead.Count; i++)
            {
                var grave = new Grave { Id = $"{(long)(now * 1000)}-{entry.Dead[i]}", Who = entry.Dead[i], Biome = trip.Biome };
                for (int j = i; j < lostThings.Count; j += entry.Dead.Count) grave.Loot[lostThings[j].Key] = lostThings[j].Value;
                Graves.Add(grave);
            }
        }

        // Stories 0 to 2 are bad trips, 3 to 5 good ones, 6 to 9 any, and those after for somebody who died.
        entry.Story = entry.Dead.Count > 0 ? Pick(Stories, DeathStories, random) : bad ? Pick(0, 3, random) : good ? Pick(3, 3, random) : Pick(6, Stories - 6, random);
        entry.Hero = entry.Dead.Count > 0 ? entry.Dead[0] : trip.Who[Pick(0, trip.Who.Count, random)];
        Ledger.Insert(0, entry);
        int most = Math.Min(100, Math.Max(1, rules.Ledger));
        if (Ledger.Count > most) Ledger.RemoveRange(most, Ledger.Count - most);
        return entry;
    }

    private static int Pick(int from, int count, Func<double> random) => from + Math.Min(count - 1, (int)(random() * count));

    /// <summary>
    /// Now and then for one that isn't out: it comes back from the dead, sits down or gets up, and eats once a day while it is hurt.
    /// <paramref name="eat"/> gets how much health is missing and gives back what the food heals, 0 without any. True when something changed.
    /// </summary>
    public bool Rest(int who, bool seat, double now, double day, Func<float, float> eat)
    {
        Adventurer a = Crew[who];
        if (Out(who)) return false;
        bool changed = false;
        if (a.Dead)
        {
            if (now < a.DeadUntil) return false;
            Alive(who, now);
            Graves.RemoveAll(g => g.Who == who);
            changed = true;
        }

        if (a.Resting != seat)
        {
            a.Settle(now, day);
            a.Resting = seat;
            changed = true;
        }

        if (!seat) return changed;
        float health = a.Now(now, day);
        if (a.Fed > 0f && health - a.Health >= a.Fed - 0.001f)
        {
            a.Settle(now, day);
            a.Fed = 0f;
            changed = true;
        }

        if (a.Fed <= 0f && health < Full - 0.5f && now >= a.NextMeal)
        {
            float heals = eat(Full - health);
            if (heals > 0f)
            {
                a.Settle(now, day);
                a.Fed = Math.Min(heals, Full - a.Health);
                a.NextMeal = now + day;
                changed = true;
            }
        }

        return changed;
    }

    private void Alive(int who, double now)
    {
        Adventurer a = Crew[who];
        a.DeadUntil = 0;
        a.Health = Full / 2;
        a.Fed = 0f;
        a.At = now;
    }

    /// <summary>Somebody got to this grave: who lay there is home again at once. False when it came back by itself before.</summary>
    public bool Rescue(string id, double now)
    {
        Grave? grave = Graves.Find(g => g.Id == id);
        if (grave == null) return false;
        Graves.Remove(grave);
        if (Crew[grave.Who].Dead) Alive(grave.Who, now);
        return true;
    }

    /// <summary>What this one is called for what happened to it, as the key of a text, the rarest first; empty as long as nothing much did.</summary>
    public string Nickname(int who)
    {
        Adventurer a = Crew[who];
        if (a.Deaths >= 5) return "undying";
        if (a.Deaths >= 2) return "twice_dead";
        if (a.Close >= 3) return "lucky";
        if (a.Saves >= 3) return "mead";
        string most = "";
        foreach (string biome in LootRules.Order) if (Been(who, biome) >= VeteranTrips && (most.Length == 0 || Been(who, biome) > Been(who, most))) most = biome;
        return most;
    }

    /// <summary>So many of this were taken out.</summary>
    public void Took(string item, int count)
    {
        if (!Haul.TryGetValue(item, out int there)) return;
        if (there > count) Haul[item] = there - count;
        else Haul.Remove(item);
    }

    // ---------------------------------------------------------------- as text

    private static readonly CultureInfo plain = CultureInfo.InvariantCulture;

    private static string N(double n) => n.ToString("R", plain);
    private static string N(float n) => n.ToString("R", plain);
    private static string N(int n) => n.ToString(plain);

    public string Save()
    {
        var lines = new List<string> { "2" };
        foreach (Trip t in Trips) lines.Add(string.Join("|", "trip", t.Biome, string.Join(",", t.Who), N(t.Back), N(t.Days), N(t.Finds), t.Order, N(t.Care)));
        foreach (KeyValuePair<string, int> kv in Haul) lines.Add(string.Join("|", "haul", N(kv.Value), kv.Key));
        foreach (Grave g in Graves) lines.Add(string.Join("|", "grave", g.Id, N(g.Who), g.Biome, g.Placed ? "1" : "0", N(g.X), N(g.Z), Things(g.Loot)));
        if (Own) lines.Add("own");
        for (int i = 0; i < All; i++)
        {
            Adventurer a = Crew[i];
            if (a.New) continue;
            lines.Add(string.Join("|", "who", N(i), N(a.Health), N(a.At), a.Resting ? "1" : "0", N(a.Fed), N(a.NextMeal), N(a.DeadUntil), N(a.Skill), N(a.Deaths), N(a.Saves), N(a.Close), N(a.Told), a.Name));
            foreach (KeyValuePair<string, int> kv in a.Been) lines.Add(string.Join("|", "been", N(i), kv.Key, N(kv.Value)));
        }

        return string.Join("\n", lines);
    }

    /// <summary>The trips made, apart from the rest because it is the longer part and only changes when a party comes home.</summary>
    public string SaveLedger() => string.Join("\n", Ledger.Select(e => string.Join("|", N(e.Day), e.Biome, string.Join(",", e.Who), string.Join(",", e.Damage),
        string.Join(",", e.Dead), N(e.Lost), N(e.Story), N(e.Hero), Things(e.Loot), string.Join(",", e.Saved))));

    /// <summary>Things and how many, such as "3*Wood,1*Flint".</summary>
    public static string Things(Dictionary<string, int> things) => string.Join(",", things.Select(kv => N(kv.Value) + "*" + kv.Key));

    public static void Things(string text, Dictionary<string, int> into)
    {
        foreach (string thing in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int star = thing.IndexOf('*');
            into[thing.Substring(star + 1)] = int.Parse(thing.Substring(0, Math.Max(0, star)), plain);
        }
    }

    /// <summary>Lines that make no sense are left out, the rest is kept.</summary>
    public static GuildState Load(string text, string ledger = "")
    {
        var state = new GuildState();
        var trips = new List<Trip>();
        foreach (string line in text.Split('\n'))
        {
            string[] p = line.Split('|');
            Try(() =>
            {
                switch (p[0])
                {
                    case "trip":
                        var trip = new Trip { Biome = p[1], Back = double.Parse(p[3], plain), Days = float.Parse(p[4], plain), Finds = float.Parse(p[5], plain), Order = p[6], Care = float.Parse(p[7], plain) };
                        trip.Who.AddRange(Numbers(p[2]));
                        trips.Add(trip);
                        break;
                    case "own":
                        state.Own = true;
                        break;
                    case "haul":
                        int count = int.Parse(p[1], plain);
                        if (count > 0) state.Haul[p[2]] = count;
                        break;
                    case "grave":
                        var grave = new Grave { Id = p[1], Who = int.Parse(p[2], plain), Biome = p[3], Placed = p[4] == "1", X = float.Parse(p[5], plain), Z = float.Parse(p[6], plain) };
                        Things(p[7], grave.Loot);
                        if (grave.Who is >= 0 and < All) state.Graves.Add(grave);
                        break;
                    case "who":
                        var a = new Adventurer
                        {
                            Health = Math.Min(Full, Math.Max(0f, float.Parse(p[2], plain))), At = double.Parse(p[3], plain), Resting = p[4] == "1", Fed = float.Parse(p[5], plain),
                            NextMeal = double.Parse(p[6], plain), DeadUntil = double.Parse(p[7], plain), Skill = Math.Min(TopSkill, Math.Max(0f, float.Parse(p[8], plain))),
                            Deaths = int.Parse(p[9], plain), Saves = int.Parse(p[10], plain), Close = int.Parse(p[11], plain),
                            Told = double.Parse(p[12], plain), Name = p[13]
                        };
                        state.Crew[int.Parse(p[1], plain)] = a;
                        break;
                    case "been":
                        state.Crew[int.Parse(p[1], plain)].Been[p[2]] = int.Parse(p[3], plain);
                        break;
                }
            });
        }

        // As they were, without settling anybody's health anew.
        foreach (Trip t in trips) if (t.Who.Count > 0 && t.Who.All(w => w >= 0 && w < All && !state.Away(w))) state.Trips.Add(t);
        foreach (string line in ledger.Split('\n'))
        {
            string[] p = line.Split('|');
            Try(() =>
            {
                var e = new Entry { Day = int.Parse(p[0], plain), Biome = p[1], Lost = int.Parse(p[5], plain), Story = int.Parse(p[6], plain), Hero = int.Parse(p[7], plain) };
                e.Who.AddRange(Numbers(p[2]));
                e.Damage.AddRange(Numbers(p[3]));
                e.Dead.AddRange(Numbers(p[4]));
                Things(p[8], e.Loot);

                e.Saved.AddRange(Numbers(p[9]));
                if (e.Who.Count > 0 && e.Damage.Count == e.Who.Count && e.Who.Concat(e.Dead).Concat(e.Saved).Append(e.Hero).All(w => w >= 0 && w < All) && e.Story >= 0 && e.Story < Stories + DeathStories) state.Ledger.Add(e);
            });
        }

        return state;
    }

    private static IEnumerable<int> Numbers(string text) => text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => int.Parse(n, plain));

    private static void Try(Action what)
    {
        try
        {
            what();
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
        {
        }
    }
}
