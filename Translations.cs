using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using YamlDotNet.Serialization;

namespace Overseer;

/// <summary>
/// Overseer's texts in every language, from translations/*.yml inside the DLL. A file named Overseer.&lt;Language&gt;.yml in the
/// plugins or config folder overrides them. Each language is read once and only when the game asks for it: the game sets a
/// language up in a dozen steps and several times while it starts, and reading the files anew at each took a third of a second.
/// </summary>
internal static class Translations
{
    private const string Fallback = "English";
    private static readonly Dictionary<string, Dictionary<string, string>> languages = new();
    private static Dictionary<string, string>? files;

    /// <summary>Gives the game all of Overseer's texts in this language, in English where one is missing.</summary>
    internal static void Fill(Localization game, string language)
    {
        foreach (KeyValuePair<string, string> kv in Of(language)) game.AddWord(kv.Key, kv.Value);
    }

    /// <summary>The English text of a "$ov_..." name, or null when it isn't one of Overseer's.</summary>
    internal static string? English(string token) =>
        token.Length > 1 && token[0] == '$' && Of(Fallback).TryGetValue(token.Substring(1), out string text) ? text : null;

    private static Dictionary<string, string> Of(string language)
    {
        if (languages.TryGetValue(language, out Dictionary<string, string> words)) return words;
        words = language == Fallback ? new Dictionary<string, string>() : new Dictionary<string, string>(Of(Fallback));
        using (Stream? own = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Overseer.translations.{language}.yml"))
        {
            if (own != null)
            {
                using var reader = new StreamReader(own);
                Read(reader, words);
            }
        }

        files ??= Files();
        if (files.TryGetValue(language, out string path))
        {
            try
            {
                Dictionary<string, string>? theirs = new DeserializerBuilder().Build().Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                if (theirs != null) foreach (KeyValuePair<string, string> kv in theirs) words[kv.Key] = kv.Value ?? "";
            }
            catch (Exception e)
            {
                Overseer.logger.LogWarning($"Left out {path}: {e.Message}");
            }
        }

        return languages[language] = words;
    }

    /// <summary>Overseer's own files are all lines of the form key: "text", with nothing escaped (checked when it's built).</summary>
    internal static void Read(TextReader from, Dictionary<string, string> words)
    {
        while (from.ReadLine() is { } line)
        {
            int colon = line.IndexOf(": \"", StringComparison.Ordinal), end = line.LastIndexOf('"');
            if (colon > 0 && line[0] != '#' && end >= colon + 3) words[line.Substring(0, colon)] = line.Substring(colon + 3, end - colon - 3);
        }
    }

    private static Dictionary<string, string> Files()
    {
        var found = new Dictionary<string, string>();
        foreach (string folder in new[] { Paths.PluginPath, Paths.ConfigPath })
        {
            try
            {
                foreach (string path in Directory.GetFiles(folder, "Overseer.*", SearchOption.AllDirectories))
                {
                    if (Path.GetExtension(path) is not (".yml" or ".json")) continue;
                    string[] parts = Path.GetFileNameWithoutExtension(path).Split('.');
                    if (parts.Length == 2 && !found.ContainsKey(parts[1])) found[parts[1]] = path;
                }
            }
            catch (Exception e)
            {
                Overseer.logger.LogDebug($"Didn't look for translations in {folder}: {e.Message}");
            }
        }

        return found;
    }
}
