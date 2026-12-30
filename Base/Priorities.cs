namespace Overseer.Base;

/// <summary>What the minions do first: each job of a base is first, as it comes, or last. Kept on the Overseer.</summary>
internal static class Priorities
{
    public const int Normal = 0, First = 1, Last = 2;
    private static readonly int Key = "overseer_priorities".GetStableHashCode();

    // Two bits for each job.
    private static long Bits(OverseerTotem totem) => Overseer.jobOrder.Value && totem.Valid ? totem.NView.GetZDO().GetLong(Key, 0L) : 0L;

    private static int In(long bits, int job) => (int)(bits >> (job * 2)) & 3;

    public static int Of(OverseerTotem totem, int job) => In(Bits(totem), job);

    /// <summary>0 for what goes first, 1 as it comes, 2 for last: lower is sooner. Snow can wait, unless it is set to go first.</summary>
    public static int Rank(OverseerTotem totem, int job)
    {
        if (job >= Automation.JobKey.Length) return 1; // no job, such as showing what is missing
        return Of(totem, job) switch { First => 0, Last => 2, _ => job == Automation.JobSnow ? 2 : 1 };
    }

    /// <summary>
    /// The favour this job leaves for more important ones: when it runs low, what goes last stops first, then the
    /// ordinary jobs, and what is left goes to the ones that are first. Nothing is kept while nothing is set.
    /// </summary>
    public static float Reserve(OverseerTotem totem, int job)
    {
        long bits = Overseer.UsesFavour ? Bits(totem) : 0L;
        if (bits == 0L) return 0f;
        int mine = In(bits, job);
        if (mine == First) return 0f;
        bool anyFirst = (bits & 0x5555555555555555L) != 0L;
        float keep = Overseer.priorityFavour.Value;
        return mine == Last ? (anyFirst ? keep * 2f : keep) : anyFirst ? keep : 0f;
    }

    public static void Set(OverseerTotem totem, int job, int value)
    {
        if (totem.Valid) totem.NView.InvokeRPC("RPC_OverseerPriority", job, value); // to whoever runs it, often ourselves
    }

    /// <summary>The change itself, on the PC that runs the Overseer.</summary>
    internal static void Changed(OverseerTotem totem, long sender, int job, int value)
    {
        if (!Overseer.jobOrder.Value || !totem.Valid || !totem.NView.IsOwner() || job < 0 || job >= Automation.JobKey.Length || value is < Normal or > Last ||
            !Access.Sender(sender, totem.transform.position)) return;
        long bits = Bits(totem) & ~(3L << (job * 2));
        totem.NView.GetZDO().Set(Key, bits | ((long)value << (job * 2)));
    }
}
