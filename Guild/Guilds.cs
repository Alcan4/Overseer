using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using ServerSync;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// The adventurer guild as a whole: its switch, its rules file and what runs of it each frame. Without a ledger near, that is two comparisons.
/// </summary>
internal static class Guilds
{
    public const string FileName = Overseer.Guid + ".guild";

    private static ConfigSync sync = null!;
    private static CustomSyncedValue<string> text = null!;
    private static FileSystemWatcher? watcher;
    private static volatile bool changedOnDisk;
    private static int reading;
    private static float nextLook;

    private static string RulesFile => Path.Combine(Paths.ConfigPath, FileName + ".yml");

    public static bool On => Overseer.guildOn.Value && Overseer.modEnabled.Value;

    /// <summary>From the plugin's Awake.</summary>
    public static void Init(ConfigSync configSync)
    {
        sync = configSync;
        text = new CustomSyncedValue<string>(configSync, "overseer guild rules", "");
        text.ValueChanged += () => Read(text.Value);
        Load();
    }

    /// <summary>Per frame, also without a player: a saved rules file is picked up here.</summary>
    public static void RulesTick()
    {
        if (!changedOnDisk) return;
        changedOnDisk = false;
        Load();
    }

    /// <summary>Per frame while a player is there.</summary>
    public static void Tick()
    {
        if (GuildLedger.All.Count == 0 && !Rescue.Marking || !On) return;
        if (GuildLedger.All.Count > 0) LootTables.Tick();
        GuildWindow.Tick();
        if (Time.time < nextLook || GuildWindow.Filling) return;
        nextLook = Time.time + (GuildLedger.Waiting ? 0.1f : 2f);
        bool more = false;
        foreach (GuildLedger ledger in GuildLedger.All) more |= ledger.Look();
        if (more) nextLook = 0f;
        if (Rescue.Marking) Rescue.Tick();
    }

    /// <summary>A setting changed, perhaps the guild's switch. Parties that are out stay written down and come home once it is on again.</summary>
    public static void Changed()
    {
        LedgerPrefab.Refresh();
        if (!On)
        {
            GuildWindow.Hide();
            Rescue.UnmarkAll();
        }

        foreach (GuildLedger ledger in GuildLedger.All) ledger.Switched();
    }

    // ---------------------------------------------------------------- the rules file

    private static void Load()
    {
        try
        {
            if (!File.Exists(RulesFile)) File.WriteAllText(RulesFile, LootRules.DefaultText());
            string now = File.ReadAllText(RulesFile);
            if (sync.IsSourceOfTruth)
            {
                if (text.Value == now) Read(now);
                else text.Value = now; // reads it, and sends it to everyone on a server
            }

            if (watcher == null)
            {
                watcher = new FileSystemWatcher(Paths.ConfigPath, FileName + ".yml");
                watcher.Changed += (_, _) => changedOnDisk = true;
                watcher.Created += (_, _) => changedOnDisk = true;
                watcher.Renamed += (_, _) => changedOnDisk = true;
                watcher.EnableRaisingEvents = true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Overseer.logger.LogWarning($"Couldn't read {RulesFile}: {e.Message}");
            LootTables.Rules ??= LootRules.Default;
        }
    }

    /// <summary>On another thread, as it takes longer than a frame may.</summary>
    private static void Read(string yaml)
    {
        if (string.IsNullOrEmpty(yaml)) return;
        int number = Interlocked.Increment(ref reading);
        Task.Run(() =>
        {
            try
            {
                LootRules rules = LootRules.Parse(yaml);
                if (number == Volatile.Read(ref reading)) LootTables.Rules = rules;
            }
            catch (Exception e)
            {
                Overseer.logger.LogError($"{FileName}.yml has a mistake and is ignored until it is fixed: {e.Message}");
                LootTables.Rules ??= LootRules.Default;
            }
        });
    }
}
