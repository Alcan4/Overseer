using System;

namespace Overseer.Base;

/// <summary>
/// Machines that make fuel for others. Most turn ore or wood into it one for one. A frigid kiln has no ore at all: it burns
/// ice as its fuel, several for each liquid frost, so what it is making has to be worked out from the ice in it.
/// </summary>
internal static class Kiln
{
    /// <summary>Works off its fuel alone.</summary>
    public static bool NoOre(Smelter s) => s.m_maxOre == 0 && s.m_maxFuel > 0 && s.m_fuelPerProduct > 0 && s.m_fuelItem != null &&
        s.m_conversion.Exists(c => c.m_from == null && c.m_to != null);

    /// <summary>What it has been given to make and hasn't let go of yet.</summary>
    public static int Making(Smelter s) => (NoOre(s) ? Products(s.GetFuel(), s.m_fuelPerProduct) : s.GetQueueSize()) + s.GetProcessedQueueSize();

    /// <summary>The same for one of its products, by prefab name: with other mods a kiln may make more than coal.</summary>
    public static int Making(Smelter s, string product)
    {
        if (NoOre(s) || !s.m_conversion.Exists(c => c.m_to != null && Names.Of(c.m_to) != product)) return Making(s);
        ZDO zdo = s.m_nview.GetZDO();
        int n = 0, queued = s.GetQueueSize();
        for (int i = 0; i < queued; i++) if (Turns(s, zdo.GetString("item" + i), product)) n++;
        return Turns(s, zdo.GetString(ZDOVars.s_spawnOre), product) ? n + s.GetProcessedQueueSize() : n;
    }

    private static bool Turns(Smelter s, string ore, string product)
    {
        foreach (Smelter.ItemConversion c in s.m_conversion)
        {
            if (c.m_from != null && c.m_to != null && Names.Of(c.m_from) == ore) return Names.Of(c.m_to) == product;
        }

        return false;
    }

    /// <summary>What it is still at work on.</summary>
    public static int Queued(Smelter s) => NoOre(s) ? Products(s.GetFuel(), s.m_fuelPerProduct) : s.GetQueueSize();

    /// <summary>For how many more it has room.</summary>
    public static int Room(Smelter s) => NoOre(s) ? RoomFor(s.GetFuel(), s.m_maxFuel, s.m_fuelPerProduct) : s.m_maxOre - s.GetQueueSize();

    public static int Holds(Smelter s) => NoOre(s) ? s.m_maxFuel / s.m_fuelPerProduct : s.m_maxOre;

    /// <summary>One that is partly burnt counts: it is on its way.</summary>
    internal static int Products(float fuel, int each) => (int)Math.Ceiling(Math.Max(0f, fuel) / each - 0.001f);

    internal static int RoomFor(float fuel, int most, int each) => Math.Max(0, (int)Math.Floor((most - fuel) / each + 0.001f));
}
