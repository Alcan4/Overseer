using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace Overseer.Links;

/// <summary>One of Overseer's hotkeys.</summary>
internal sealed class HotkeyAction
{
    public HotkeyAction(string id, string configKey, KeyboardShortcut defaultKey, string context, string description)
    {
        Id = id;
        ConfigKey = configKey;
        DefaultKey = defaultKey;
        Context = context;
        Description = description;
    }

    public string Id { get; }
    public string ConfigKey { get; }
    public KeyboardShortcut DefaultKey { get; }
    public string Context { get; }
    public string Description { get; }

    /// <summary>Set when Keymaster isn't installed and the key lives in Overseer's own config.</summary>
    public ConfigEntry<KeyboardShortcut>? Entry { get; set; }
}

/// <summary>
/// Overseer's hotkeys go through Keymaster's API when Keymaster is installed, so they show up there under Overseer's name
/// and can be rebound with clash checks. Without Keymaster they are ordinary settings in Overseer's own config.
/// </summary>
internal static class Hotkeys
{
    internal const string KeymasterGuid = "xyz.alcan.keymaster";

    public static readonly HotkeyAction Report = new("Open base report", "Open Base Report", new KeyboardShortcut(KeyCode.Home), "in-game",
        "Opens and closes the base report.");

    public static readonly HotkeyAction ShopAdd = new("Add to shopping list", "Add To Shopping List", new KeyboardShortcut(KeyCode.L), "any",
        "Adds the recipe selected at a crafting station, or the piece selected on the hammer, to the shopping list.");

    public static readonly HotkeyAction ShopRemove = new("Remove from shopping list", "Remove From Shopping List",
        new KeyboardShortcut(KeyCode.L, KeyCode.LeftShift), "any", "Takes one of the selected recipe or piece off the shopping list.");

    public static readonly HotkeyAction ShopSet = new("Add whole set to shopping list", "Add Whole Set To Shopping List",
        new KeyboardShortcut(KeyCode.L, KeyCode.LeftControl), "any",
        "Adds every piece of the selected armour set, at the selected quality, to the shopping list.");

    public static readonly HotkeyAction ShopClear = new("Clear shopping list", "Clear Shopping List",
        new KeyboardShortcut(KeyCode.L, KeyCode.LeftControl, KeyCode.LeftShift), "any", "Empties the shopping list. Press twice to confirm.");

    public static readonly HotkeyAction Radius = new("Show base radius", "Show Base Radius", new KeyboardShortcut(KeyCode.Y), "in-game",
        "While looking at an Overseer: shows or hides the ring around its base.");

    public static readonly HotkeyAction DropOff = new("Chest mode", "Chest Mode", new KeyboardShortcut(KeyCode.J), "in-game",
        "While looking at a chest in a base: normal, drop-off (minions sort it out), stocked (kept topped up), shopping (gets your shopping list's materials), hands off (never touched), and round again. On a cart's or ship's hold: unload it in a base, or not.");

    public static readonly HotkeyAction SaveStock = new("Save chest stock", "Save Chest Stock", new KeyboardShortcut(KeyCode.J, KeyCode.LeftShift), "in-game",
        "While looking at a stocked chest: what it holds now becomes what minions keep it stocked with (empty clears it).");

    public static readonly HotkeyAction Restock = new("Restock me", "Restock Me", new KeyboardShortcut(KeyCode.K), "in-game",
        "In a base: fills your saved loadout (food, arrows, potions) up from the base's chests.");

    public static readonly HotkeyAction SaveLoadout = new("Save loadout", "Save Loadout", new KeyboardShortcut(KeyCode.K, KeyCode.LeftShift), "in-game",
        "What you carry now of food, arrows, potions and the like becomes the loadout that Restock me fills up to.");

    public static readonly HotkeyAction[] All = { Report, ShopAdd, ShopRemove, ShopSet, ShopClear, Radius, DropOff, SaveStock, Restock, SaveLoadout };

    private static Func<string, string, KeyboardShortcut>? keymasterKey;

    /// <summary>
    /// Called from Overseer's Awake. Keymaster is a soft dependency, so its Awake has already run when it is installed.
    /// Returns true when Keymaster now owns the keys.
    /// </summary>
    public static bool RegisterWithKeymaster()
    {
        if (!Chainloader.PluginInfos.TryGetValue(KeymasterGuid, out BepInEx.PluginInfo? info) || info.Instance == null)
        {
            return false;
        }

        try
        {
            Type? api = info.Instance.GetType().Assembly.GetType("Keymaster.KeymasterApi");
            MethodInfo? register = api?.GetMethod("Register", BindingFlags.Public | BindingFlags.Static);
            MethodInfo? get = api?.GetMethod("GetKey", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(string) }, null);
            if (register == null || get == null)
            {
                return false;
            }

            foreach (HotkeyAction action in All)
            {
                string context = action.Context == "in-game" ? api!.GetField("ContextInGame")?.GetValue(null) as string ?? "in-game" : "any";
                if (register.Invoke(null, new object[] { Overseer.Guid, action.Id, action.DefaultKey, context, action.Description }) is not true)
                {
                    return false;
                }
            }

            keymasterKey = (Func<string, string, KeyboardShortcut>)Delegate.CreateDelegate(typeof(Func<string, string, KeyboardShortcut>), get);
            Overseer.logger.LogInfo("Hotkeys registered with Keymaster.");
            return true;
        }
        catch (Exception e)
        {
            Overseer.logger.LogWarning($"Could not register with Keymaster, using Overseer's own hotkeys: {(e.InnerException ?? e).Message}");
            return false;
        }
    }

    public static bool Pressed(HotkeyAction action)
    {
        // Nothing was pressed this frame: skip asking (asking Keymaster costs a little garbage every frame).
        if (!Input.anyKeyDown)
        {
            return false;
        }

        return Down(Key(action));
    }

    private static readonly KeyCode[] Modifiers =
    {
        KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.AltGr,
        KeyCode.LeftCommand, KeyCode.RightCommand
    };

    /// <summary>
    /// BepInEx's own check fails while any other key is held, so no key would work while walking. A key on its own only
    /// minds Shift, Ctrl and Alt. A combination stays strict: Shift is also the key to run, and running with it must not
    /// turn "restock" into "save the loadout".
    /// </summary>
    private static bool Down(KeyboardShortcut key)
    {
        if (key.MainKey == KeyCode.None || !Input.GetKeyDown(key.MainKey)) return false;
        foreach (KeyCode _ in key.Modifiers) return key.IsDown();
        foreach (KeyCode k in Modifiers)
        {
            if (k != key.MainKey && Input.GetKey(k)) return false;
        }

        return true;
    }

    /// <summary>The key as shown in hover text.</summary>
    public static string Label(HotkeyAction action)
    {
        if (labels.TryGetValue(action, out (float until, string text) cached) && Time.time < cached.until)
        {
            return cached.text;
        }

        KeyboardShortcut key = Key(action);
        string text = key.MainKey == KeyCode.None ? "" : key.ToString();
        labels[action] = (Time.time + 2f, text);
        return text;
    }

    private static readonly System.Collections.Generic.Dictionary<HotkeyAction, (float, string)> labels = new();

    /// <summary>The key as it is set now, in Keymaster or in Overseer's own config.</summary>
    private static KeyboardShortcut Key(HotkeyAction action)
    {
        if (keymasterKey == null) return action.Entry?.Value ?? action.DefaultKey;
        try
        {
            return keymasterKey(Overseer.Guid, action.Id);
        }
        catch (Exception)
        {
            keymasterKey = null; // from here on the default keys
            return action.DefaultKey;
        }
    }
}
