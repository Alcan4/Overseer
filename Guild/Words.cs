using System;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>The guild's texts: those in translations/*.yml whose names begin with ov_guild_.</summary>
internal static class Words
{
    public static string T(string key, params object[] args) => Text.T("guild_" + key, args);

    /// <summary>"Adventuring 15", as on the report's Minions page.</summary>
    public static string Skill(int level) => Text.T("skill_adventuring") + " " + level;

    public static string Item(string prefab)
    {
        GameObject? item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
        return item != null && item.TryGetComponent(out ItemDrop drop) ? Text.Item(drop) : prefab;
    }

    public static string Biome(string biome) => Text.Localize("$biome_" + biome.ToLowerInvariant());

    /// <summary>"12 min" or "1 h 5 min"; what is left of a minute counts as one.</summary>
    public static string Time(double seconds)
    {
        int minutes = Math.Max(1, (int)Math.Ceiling(seconds / 60.0));
        return minutes < 60 ? T("minutes", minutes) : minutes % 60 == 0 ? T("hour", minutes / 60) : T("hours", minutes / 60, minutes % 60);
    }
}
