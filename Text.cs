using System;
using System.Collections.Generic;
using HarmonyLib;
using Overseer.Base;

namespace Overseer;

internal static class Text
{
    // Every text is looked up once. The game only remembers the last hundred, and one report asks for several times that.
    private static readonly Dictionary<string, string> texts = new(), names = new();

    /// <summary>Another language.</summary>
    internal static void Forget()
    {
        texts.Clear();
        names.Clear();
    }

    private static string Look(string key)
    {
        if (texts.TryGetValue(key, out string text)) return text;
        if (Localization.instance == null) return key;
        text = Localization.instance.Localize("$ov_" + key);
        if (text.Length > 0 && text[0] != '[') texts[key] = text; // in brackets: not there (yet)
        return text;
    }

    /// <summary>Looks up a $ov_ key from translations/*.yml and fills in {0}, {1} ...</summary>
    public static string T(string key, params object[] args)
    {
        string text = Look(key);
        if (args.Length == 0)
        {
            return text;
        }

        try
        {
            return string.Format(text, args);
        }
        catch (FormatException)
        {
            return text;
        }
    }

    public static string Localize(string token)
    {
        if (string.IsNullOrEmpty(token)) return token;
        if (names.TryGetValue(token, out string text)) return text;
        if (Localization.instance == null) return token;
        text = Localization.instance.Localize(token);
        if (IsName(token) && text.Length > 0 && text[0] != '[' && names.Count < 4096) names[token] = text;
        return text;
    }

    /// <summary>One plain token, the game's or another mod's. Not those of keys, which can be bound anew, and not whole texts, which could be anything.</summary>
    private static bool IsName(string token)
    {
        if (token[0] != '$' || token.StartsWith("$KEY_", StringComparison.Ordinal)) return false;
        for (int i = 1; i < token.Length; i++) if (!char.IsLetterOrDigit(token[i]) && token[i] != '_') return false;
        return true;
    }

    /// <summary>A message in the middle of the screen, on as many lines as it takes.</summary>
    public static void Center(Player player, string text) => player.Message(MessageHud.MessageType.Center, Lines.Wrap(text));

    public static string Item(ItemDrop? item) => item == null ? "?" : Localize(item.Shared());

    public static string Color(string text, string hex) => $"<color={hex}>{text}</color>";

    public const string Warn = "#ff9a5a";
    public const string Good = "#8be28b";
    public const string Dim = "#a8a8a8";
    public const string Head = "orange";
    public const string Gold = "#ffd27a";

    /// <summary>A compass direction and distance from the Overseer, such as "12 m NE".</summary>
    public static string Where(UnityEngine.Vector3 from, UnityEngine.Vector3 to)
    {
        UnityEngine.Vector3 d = to - from;
        d.y = 0f;
        float dist = d.magnitude;
        if (dist < 3f)
        {
            return T("here");
        }

        float angle = UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg;
        if (angle < 0f)
        {
            angle += 360f;
        }

        string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        string dir = dirs[(int)UnityEngine.Mathf.Round(angle / 45f) % 8];
        return $"{dist:0} m {dir}";
    }

    /// <summary>The name of the extension that brings an Overseer to this level.</summary>
    public static string Ext(int level) => Base.Extensions.ForLevel(level) is { } def ? T(def.Key) : T("piece_name");
}

[HarmonyPatch(typeof(Localization), nameof(Localization.SetupLanguage))]
internal static class LanguageChanged
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Localization __instance, string language)
    {
        Translations.Fill(__instance, language);
        Text.Forget();
        if (!ReferenceEquals(__instance, Localization.m_instance)) return; // somebody else's, only to look something up
        Guild.GuildWindow.Forget();
        Guild.Rescue.Rename();
        Report.ReportButton.Name();
        Report.ReportPage.Invalidate();
    }
}
