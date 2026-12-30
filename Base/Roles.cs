using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Every job belongs to one of the Overseer's stations, and a minion fetches that station's hat before it goes. With the
/// hat on, it looks for more of the same first, but takes others that are on its way.
/// </summary>
internal static class Roles
{
    public const int Tally = 0, Guck = 1, Horn = 2, Drum = 3, Wisp = 4, Engine = 5, Frost = 6;

    /// <summary>One per station, in the order they are built: role 0 comes with level 2.</summary>
    public const int Count = 7;

    // Hats without a station: a trade each, and from Odd on the ones for a job nobody can place. As a job's role, Odd stands for any of those.
    public const int Jewel = 7, Cook = 8, Smith = 9, Odd = 10;

    /// <summary>All hats there are, the odd ones included.</summary>
    public const int Hats = 15;

    /// <summary>How many metres further a job that belongs to someone else counts as.</summary>
    public const float Detour = 18f;

    /// <summary>The hats' names in the model.</summary>
    public static readonly string[] Hat = { "tally", "guck", "horn", "drum", "wisp", "engine", "frost", "jewel", "cook", "smith", "riddle", "bucket", "nest", "whirl", "fish" };

    // Without a hat (-1) it is the Overseer's own blue. Black metal hardly glows, so the Herd Drum's eye is gold like its bells.
    public static Color Eye(int role) => role switch
    {
        Drum => new Color(0.95f, 0.62f, 0.2f),
        Jewel => new Color(1f, 0.4f, 0.8f),
        Cook => new Color(1f, 0.85f, 0.55f),
        Smith => new Color(1f, 0.3f, 0.18f),
        >= Odd => new Color(0.72f, 0.48f, 1f),
        _ => OverseerTotem.TierLight[role + 1]
    };

    /// <summary>One hat is as good as the other: the same, or both odd.</summary>
    public static bool Same(int a, int b) => a == b || (a >= Odd && b >= Odd);

    /// <summary>The hat to fetch for this role: for an odd job any of the odd ones.</summary>
    public static int Pick(int role) => role == Odd ? Random.Range(Odd, Hats) : role;

    /// <summary>
    /// Whose job this is. A machine, crop or animal belongs to its own biome's station; what isn't from any biome goes by
    /// the kind of work.
    /// </summary>
    public static int Of(int kind, Component? target)
    {
        if (target != null && kind is Automation.JobSmelt or Automation.JobHarvest or Automation.JobFeed or Automation.JobCook)
        {
            if (target is Smelter s)
            {
                if (Links.Gems.CutIn(s)) return Jewel;
                if (Foreign.Is(s)) return Odd; // it could be anything, from a sawmill to a loom
            }

            int level = Tiers.LevelOf(target.gameObject);
            if (level > 1) return Mathf.Clamp(level - 2, 0, Count - 1);
        }

        return kind switch
        {
            Automation.JobRepair or Automation.JobCraft or Automation.JobCook or Automation.JobTidy or Automation.JobStock => Guck,
            Automation.JobFeed or Automation.JobHarvest => Drum,
            Automation.JobFuel or Automation.JobSmelt => Engine,
            Automation.JobCollect => Tally,
            Automation.JobSnow => Frost,
            >= 11 and < Greylings.JobMissing => Horn, // guarding, and unloading carts and ships
            _ => -1
        };
    }

    /// <summary>Whose job it is to make this. Nobody can tell what another mod's table is for.</summary>
    public static int For(Recipe recipe) =>
        Links.Gems.Is(recipe.m_item) ? Jewel : Foreign.Is(recipe.m_craftingStation) ? Odd : Of(Automation.JobCraft, null);
}
