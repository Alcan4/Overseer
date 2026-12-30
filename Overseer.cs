using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Overseer.Base;
using Overseer.Guild;
using Overseer.Links;
using Overseer.Report;
using Overseer.Visuals;
using UnityEngine;

namespace Overseer;

[BepInPlugin(guid, modname, version)]
[BepInDependency(Integrations.ComfortTweaksGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Integrations.BaseDoctorGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Integrations.HearthSenseGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Hotkeys.KeymasterGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(WardIsLove.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(AutoStore.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Gems.Guid, BepInDependency.DependencyFlags.SoftDependency)]
public partial class Overseer : BaseUnityPlugin
{
    private const string guid = "xyz.alcan.overseer";
    internal const string Guid = guid;
    private const string modname = "Overseer";
    public const string version = "1.2.0";

    internal static ManualLogSource logger = null!;
    internal static Overseer self = null!;
    private Harmony harmony = null!;

    private void Awake()
    {
        logger = Logger;
        self = this;
        Translations.Fill(Localization.instance, Localization.instance.GetSelectedLanguage());

        BindSettings();
        Rules.Init(configSync);
        Guilds.Init(configSync);
        Rules.Changed += () => OnSettingChanged(null!, EventArgs.Empty);

        TotemPrefab.Register();
        Extensions.Register();
        Greylings.Register();

        harmony = new Harmony(guid);
        harmony.PatchAll();
        WardIsLove.Connect();
        AutoStore.Connect(harmony);
        Gems.Connect();
        Foreign.Read();
    }

    /// <summary>Goes up whenever a setting or the YAML rules change, so cached values know to refresh.</summary>
    internal static int ConfigVersion;

    private static void OnSettingChanged(object sender, EventArgs e)
    {
        ConfigVersion++;
        Tiers.Invalidate();
        ReportPage.Invalidate();
        if (!modEnabled.Value)
        {
            ReportPage.Leave();
            RadiusRing.Hide();
        }

        if (Minimap.instance != null) Minimap.instance.m_pinUpdateRequired = true; // the circles around the bases
        Guilds.Changed();
    }

    private int turn;

    private void Update()
    {
        Effects.Tick();
        GreylingHelper.TickAll();
        Player me = Player.m_localPlayer;
        // Closed report: a few checks per frame.
        if (!modEnabled.Value || me == null)
        {
            Rules.Tick();
            Guilds.RulesTick();
            if (me != null) WindDown(me);
            return;
        }

        if (Input.anyKeyDown) Keys(me);

        // These do a slice of something each frame, or have to be on time.
        Highlights.Tick();
        Handover.Tick();
        if (!Effects.Now) Automation.Tick();
        Greylings.Tick();
        CatchUp.Tick();
        SnowGround.Tick();
        CalledRaid.Tick();
        RemoteWork.Tick(me);
        Loadout.Tick(me);
        MinionNames.Tick(me);
        Guilds.Tick();

        // The rest only looks at the clock or at whether something changed: every fourth frame is plenty, and each frame
        // only while one of them is in the middle of something.
        turn = (turn + 1) & 3;
        if (turn == 0)
        {
            Rules.Tick();
            Guilds.RulesTick();
            Notes.Tick(me);
            Access.Tick();
            Wishes.Tick();
            Calls.Tick(me);
            RaidLog.Tick();
        }

        if (turn == 1)
        {
            Sorting.ShopTick(me);
            Homecoming.Tick(me);
            Connections.Tick(); // also with the beams switched off, for the ones still there
        }

        if (turn == 2)
        {
            if (featSnow.Value) SnowShield.Tick();
            Defence.Tick();
        }

        if (turn == 0 || MapAreas.Busy) MapAreas.Tick(me);
        if (turn == 1 || BaseLog.Busy) BaseLog.Tick();
        if (featBases.Value && (turn == 2 || AllBases.Busy)) AllBases.Tick(me);
        if (featAwayStock.Value && (turn == 3 || AwayStock.Busy)) AwayStock.Tick(me);
        bool open = ReportPage.Tick();
        if (!open && (turn == 3 || Alerts.Busy)) Alerts.Tick(me);
        if (!open && turn == 3) RunningLow.Tick(me);
    }

    /// <summary>
    /// Switched off while somebody plays: the minions let go of their jobs and leave, what other PCs wait for is answered, a raid that was
    /// called ends, and machines get back the time that was kept for them. A few comparisons once that is done.
    /// </summary>
    private static void WindDown(Player me)
    {
        Highlights.Tick();
        Handover.Tick();
        Greylings.Tick();
        CatchUp.Tick();
        CalledRaid.Tick();
        MinionNames.Tick(me);
        Connections.Tick();
        Defence.OldPins();
    }

    /// <summary>A key went down in this frame.</summary>
    private static void Keys(Player me)
    {
        if (featShopping.Value) ShoppingList.Tick(me);
        if (!CanUseHotkey()) return;
        if (Hotkeys.Pressed(Hotkeys.Report)) ReportPage.Toggle();
        if (Hotkeys.Pressed(Hotkeys.Radius))
        {
            GameObject? hover = me.GetHoverObject();
            OverseerTotem? hovered = hover != null ? hover.GetComponentInParent<OverseerTotem>() : null;
            if (hovered != null && hovered.Valid)
            {
                RadiusRing.Toggle(hovered);
                hovered.RefreshHover();
            }
        }

        if (Hotkeys.Pressed(Hotkeys.SaveStock)) Sorting.Save(me);
        else if (Hotkeys.Pressed(Hotkeys.DropOff)) Sorting.Toggle(me);

        if (Hotkeys.Pressed(Hotkeys.SaveLoadout)) Loadout.Save(me);
        else if (Hotkeys.Pressed(Hotkeys.Restock)) Loadout.Restock(me);
    }

    private static bool CanUseHotkey()
    {
        return !(Chat.instance != null && Chat.instance.HasFocus()) && !Console.IsVisible() && !Menu.IsVisible() && !TextInput.IsVisible() &&
               !Minimap.IsOpen() && !StoreGui.IsVisible() &&
               !(InventoryGui.IsVisible() && !ReportPage.IsOpen && InventoryGui.instance.m_textsDialog.gameObject.activeSelf);
    }
}
