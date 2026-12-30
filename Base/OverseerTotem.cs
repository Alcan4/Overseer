using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Overseer.Base;

/// <summary>The Overseer itself: marks a base, opens its report and is upgraded in place.</summary>
public class OverseerTotem : MonoBehaviour, Hoverable, Interactable
{
    internal static readonly int FavourKey = "overseer_favour".GetStableHashCode();
    internal static readonly int AutoOffKey = "overseer_auto_off".GetStableHashCode();
    internal static readonly int RaidKey = "overseer_raids".GetStableHashCode();

    /// <summary>The eye takes the colour of what it was last fed: one per tier.</summary>
    internal static readonly Color[] TierLight =
    {
        new(0.35f, 0.75f, 1f), // greydwarf eye blue
        new(0.3f, 0.95f, 0.85f), // black forest: brighter, greener
        new(0.45f, 0.9f, 0.2f), // guck green
        new(0.65f, 0.92f, 1f), // freeze gland ice blue
        new(0.32f, 0.4f, 0.36f), // black metal
        new(0.85f, 0.95f, 1f), // wisp white
        new(1f, 0.45f, 0.1f), // flametal
        new(0.4f, 0.95f, 1f) // frostcore cyan
    };

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private Renderer? iris, runes;
    private MaterialPropertyBlock? block;

    private ZNetView nview = null!;
    private Vector3 baseScale = Vector3.one;
    private int shownTier = -1;
    private List<Light>? lights;
    private EyeLook? eyeLook;

    internal bool Valid => nview.Live();

    private int cachedLevel = 1;
    private int cachedVersion = -1;
    private Vector3 cachedAt;

    /// <summary>1 for the Overseer alone, plus one for each biome's extension built next to it, in order.</summary>
    internal int Tier
    {
        get
        {
            if (cachedVersion != Registry.ExtensionVersion || cachedAt != transform.position)
            {
                cachedVersion = Registry.ExtensionVersion;
                cachedAt = transform.position;
                int level = 1;
                while (level < Tiers.Max && HasExtension(level + 1))
                {
                    level++;
                }

                if (level != cachedLevel)
                {
                    cachedLevel = level;
                    Report.ReportPage.Invalidate();
                    OverseerApi.OnTierChanged(this, level);
                }
            }

            return cachedLevel;
        }
    }

    /// <summary>Whether the extension that brings an Overseer to this level stands next to this one.</summary>
    internal bool HasExtension(int level)
    {
        foreach (OverseerExtension ext in Registry.Extensions)
        {
            if (ext != null && ext.Level == level && ext.Valid &&
                (ext.transform.position - transform.position).sqrMagnitude <= Extensions.Range * Extensions.Range)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What has been sacrificed to this Overseer and not yet spent on automation.</summary>
    internal float Favour => Valid ? nview.GetZDO().GetFloat(FavourKey) : 0f;

    /// <summary>The favour it has, and how much makes it full: "120 / 500".</summary>
    internal string FavourOf => Favour.ToString("0") + (float.IsInfinity(Rules.FullAt(Tier)) ? "" : " / " + Rules.FullAt(Tier).ToString("0"));

    /// <summary>Pays for work. The last bit of favour also pays when rounding left it a hair short, or that work would be free for ever.</summary>
    internal bool Spend(float amount)
    {
        if (!Valid || !nview.IsOwner() || Favour + RoundingSlack < amount || CalledRaid.Resting(this))
        {
            return false;
        }

        if (!Overseer.UsesFavour) return true;
        // Past the most a base pays in an hour, the rest of that hour's work is free.
        ZDO zdo = nview.GetZDO();
        long now = (long)ZNet.instance.GetTimeSeconds(), since = zdo.GetLong(HourKey);
        float paid = PaidInHour;
        if (now - since >= Hour || now < since) zdo.Set(HourKey, now);
        float pay = Mathf.Min(amount, Rules.MostPerHour(Tier) - paid);
        zdo.Set(HourPaidKey, paid + Mathf.Max(0f, pay));
        if (pay <= 0f) return true;
        zdo.Set(FavourKey, Mathf.Max(0f, Favour - pay));
        Automation.Record(this, pay);
        return true;
    }

    private const float RoundingSlack = 0.01f;
    private const long Hour = 3600L;
    private static readonly int HourKey = "overseer_hour".GetStableHashCode();
    private static readonly int HourPaidKey = "overseer_hour_paid".GetStableHashCode();

    /// <summary>Favour paid in the current hour of play, for the most it pays in one.</summary>
    internal float PaidInHour
    {
        get
        {
            if (!Valid || ZNet.instance == null) return 0f;
            long since = nview.GetZDO().GetLong(HourKey), now = (long)ZNet.instance.GetTimeSeconds();
            return now - since >= Hour || now < since ? 0f : nview.GetZDO().GetFloat(HourPaidKey);
        }
    }

    /// <summary>Favour for something done, not sacrificed. Only on the PC that runs the Overseer, so it counts once.</summary>
    internal void Earn(float amount)
    {
        if (!Valid || !nview.IsOwner() || amount <= 0f) return;
        nview.GetZDO().Set(FavourKey, Favour + amount);
        RefreshHover();
    }

    internal bool AutoOn(int job) => Valid && Automation.SwitchedOn(job) && !CalledRaid.Resting(this) && (nview.GetZDO().GetInt(AutoOffKey) & (1 << job)) == 0;

    internal void ToggleAuto(int job)
    {
        if (Valid) nview.InvokeRPC("RPC_OverseerAuto", job); // to whoever runs it, often ourselves
    }

    private void RPC_Auto(long sender, int job)
    {
        if (!Valid || !nview.IsOwner() || job < 0 || job >= Automation.JobKey.Length || !Access.Sender(sender, transform.position)) return;
        nview.GetZDO().Set(AutoOffKey, nview.GetZDO().GetInt(AutoOffKey) ^ (1 << job));
    }

    internal int EffectiveTier => Tiers.Effective(Tier);

    internal float Radius => Tiers.Radius(Tier);

    internal ZNetView NView => nview;

    private Piece? piece;

    /// <summary>What monsters of a called raid go for.</summary>
    internal StaticTarget Body => piece!;

    internal EyeLook? Look => eyeLook;

    /// <summary>The player who built it, 0 if nobody did.</summary>
    internal long Builder => piece != null ? piece.GetCreator() : 0L;

    private static readonly int BuilderKey = "overseer_builder".GetStableHashCode();
    private bool signed;

    /// <summary>The builder's name, once their PC has written it down.</summary>
    internal string SignedBy => nview.GetZDO().GetString(BuilderKey, "");

    private static readonly int AccountKey = "overseer_builder_id".GetStableHashCode();

    /// <summary>The builder's platform account, to find them in a guild while they are away. Only kept where Guilds is installed.</summary>
    internal string BuilderAccount => nview.GetZDO().GetString(AccountKey, "");

    /// <summary>Writes down the builder's name when this is their PC and it runs the Overseer.</summary>
    internal void SignBuilder()
    {
        if (signed || !Valid || Player.m_localPlayer == null || Builder == 0L) return;
        if (Builder != Player.m_localPlayer.GetPlayerID())
        {
            signed = true; // not ours to sign
            return;
        }

        if (!nview.IsOwner()) return;
        string name = Player.m_localPlayer.GetPlayerName();
        if (SignedBy != name) nview.GetZDO().Set(BuilderKey, name);
        if (Links.Membership.NeedsAccounts)
        {
            string account = Links.Membership.MyAccount;
            if (account.Length == 0) return; // not heard from the server yet
            if (BuilderAccount != account) nview.GetZDO().Set(AccountKey, account);
        }

        signed = true;
    }

    // Centre and squared range, worked out once a frame: Contains is asked thousands of times per report.
    private int containsFrame = -1;
    private Vector3 containsAt;
    private float containsR2;
    internal const float Indoors = 3000f;

    /// <summary>The point is within this Overseer's range.</summary>
    internal bool Contains(Vector3 point) => Depth(point) <= containsR2;

    // Overseers whose range reaches into this one's: hardly ever any. Looked up again when one of them could have changed.
    private readonly List<OverseerTotem> rivals = new();
    private int rivalsVersion = -1, rivalsConfig = -1;

    private List<OverseerTotem> Rivals
    {
        get
        {
            if (rivalsVersion == Registry.ExtensionVersion && rivalsConfig == Overseer.ConfigVersion) return rivals;
            rivalsVersion = Registry.ExtensionVersion;
            rivalsConfig = Overseer.ConfigVersion;
            rivals.Clear();
            foreach (OverseerTotem other in Registry.Totems)
            {
                if (other == null || other == this || !other.Valid) continue;
                float reach = Radius + other.Radius;
                if (FlatSqr(other.transform.position, transform.position) < reach * reach) rivals.Add(other);
            }

            return rivals;
        }
    }

    /// <summary>
    /// What stands at this point is this Overseer's to look after. Where the ranges of several overlap, each thing belongs to
    /// one of them: the one whose range it is deepest in, measured against how far each reaches, so that a small base next
    /// to a big one keeps its own middle and an Overseer without extensions doesn't take half of a grown base. One that may
    /// not work there because of a ward leaves it to the others.
    /// </summary>
    internal bool Keeps(Vector3 point)
    {
        float depth = Depth(point);
        if (depth > containsR2) return false;
        List<OverseerTotem> others = Rivals;
        if (others.Count == 0) return true;
        float share = depth / containsR2;
        foreach (OverseerTotem other in others)
        {
            if (other == null || !other.Valid) continue;
            float d = other.Depth(point);
            if (d > other.containsR2) continue;
            float theirs = d / other.containsR2;
            if (theirs > share || (theirs == share && string.CompareOrdinal(other.nview.GetZDO().m_uid.ToString(), nview.GetZDO().m_uid.ToString()) > 0)) continue;
            if (Access.May(other, point)) return false;
        }

        return true;
    }

    internal static float FlatSqr(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    /// <summary>Squared distance to the centre, for comparing with <see cref="containsR2"/>, which this brings up to date.</summary>
    private float Depth(Vector3 point)
    {
        if (containsFrame != Time.frameCount)
        {
            containsFrame = Time.frameCount;
            containsAt = transform.position;
            float r = Radius;
            containsR2 = r * r;
        }

        // Height is ignored, but not the insides of dungeons: the game keeps those far above the land they belong to.
        if (point.y > Indoors != containsAt.y > Indoors) return float.MaxValue;
        return FlatSqr(point, containsAt);
    }

    private void Awake()
    {
        nview = GetComponent<ZNetView>();
        piece = GetComponent<Piece>();
        baseScale = transform.localScale;
        if (nview == null || nview.GetZDO() == null)
        {
            return; // build preview
        }

        eyeLook = EyeLook.Attach(gameObject);
        nview.Register<ZDOID>("RPC_OverseerWatch", RPC_Watch);
        nview.Register<int>("RPC_OverseerAuto", RPC_Auto);
        nview.Register<int>("RPC_OverseerCallRaid", (sender, stage) => CalledRaid.Called(this, sender, stage));
        nview.Register<int>("RPC_OverseerRaiderDied", (_, id) => CalledRaid.CountKill(this, id));
        nview.Register<int, int, int>("RPC_OverseerNews", (sender, what, a, b) => CalledRaid.Hear(this, sender, what, a, b));
        nview.Register<string, int>("RPC_OverseerTarget", (sender, prefab, by) => Targets.Changed(this, sender, prefab, by));
        nview.Register<int, int>("RPC_OverseerPriority", (sender, job, value) => Priorities.Changed(this, sender, job, value));
        nview.Register<int, int, int>("RPC_OverseerWork", (sender, place, skill, value) => Works.Changed(this, sender, place, skill, value));
        nview.Register<int, double, string>("RPC_OverseerAway", (sender, place, until, why) => Away.Changed(this, sender, place, until, why));
        nview.Register<int, float>("RPC_OverseerAdventuring", (sender, place, skill) => Adventures.Changed(this, sender, place, skill));
        nview.Register<int, string>("RPC_OverseerRename", (sender, place, name) => MinionNames.Renamed(this, sender, place, name));
        nview.Register<int, Vector3>("RPC_OverseerGreet", (_, gesture, at) => Moments.Greeted(this, gesture, at));
        Registry.Totems.Add(this);
        Registry.ExtensionVersion++;
        ApplyLook();
        OverseerApi.OnBaseLoaded(this);
    }

    private void OnDestroy()
    {
        if (Registry.Totems.Remove(this))
        {
            Registry.ExtensionVersion++;
            if (Visuals.RadiusRing.IsShown(this))
            {
                Visuals.RadiusRing.Hide();
            }

            OverseerApi.OnBaseUnloaded(this);
        }
    }

    /// <summary>Each tier grows the Overseer a little and changes the colour of its eye.</summary>
    internal void ApplyLook()
    {
        int tier = Tier;
        if (tier == shownTier)
        {
            return;
        }

        shownTier = tier;
        Visuals.RadiusRing.Refresh(this);
        transform.localScale = baseScale * (1f + 0.06f * (tier - 1));
        lights ??= new List<Light>(GetComponentsInChildren<Light>(true));
        foreach (Light light in lights)
        {
            if (light != null)
            {
                light.color = TierLight[tier - 1];
            }
        }

        // The iris and the carved runes glow in this level's colour.
        if (iris == null)
        {
            iris = PartRenderer("model/eye/iris");
            runes = PartRenderer("model/runes");
        }

        Color c = TierLight[tier - 1];
        block ??= new MaterialPropertyBlock();
        block.SetColor(ColorId, Color.Lerp(Color.white, c, 0.85f));
        block.SetColor(EmissionId, c * (tier == 5 ? 0.3f : 0.8f));
        if (iris != null) iris.SetPropertyBlock(block);
        if (runes != null) runes.SetPropertyBlock(block);
    }

    private Renderer? PartRenderer(string path)
    {
        Transform? part = transform.Find(path);
        return part != null ? part.GetComponent<Renderer>() : null;
    }

    public string GetHoverName() => Valid && NameOf(nview.GetZDO()) is { Length: > 0 } name ? name : Text.T("piece_name");

    private static readonly int NameKey = "overseer_name".GetStableHashCode();

    /// <summary>The name somebody gave it, "" for none.</summary>
    internal static string NameOf(ZDO zdo) => zdo.GetString(NameKey, "");

    /// <summary>On the PC that runs it.</summary>
    internal void Rename(string name)
    {
        nview.GetZDO().Set(NameKey, name);
        RefreshHover();
        Report.Calls.Share(this);
    }

    public float GetHoverOffset() => 0f;

    public string GetHoverText()
    {
        if (!Valid)
        {
            return "";
        }

        ApplyLook();
        // The hover text is asked for every frame while looking at the Overseer; build it a few times a second.
        if (Time.time < hoverUntil && hoverCache != null)
        {
            return hoverCache;
        }

        hoverUntil = Time.time + 0.25f;
        Connections.ShowAll(this);
        hoverCache = BuildHover();
        return hoverCache;
    }

    private string? hoverCache;
    private float hoverUntil;

    /// <summary>Forget the cached hover, after something on it changed.</summary>
    internal void RefreshHover() => hoverUntil = 0f;

    private string BuildHover()
    {
        if (!Overseer.modEnabled.Value) return GetHoverName() + "\n" + Text.T("hover_off");
        int tier = Tier;
        Player? player = Player.m_localPlayer;
        var sb = new StringBuilder(Text.T("hover_title", GetHoverName(), tier, Radius.ToString("0")));
        // From before the rule, or two players built at the same moment.
        if (Overseer.onePerBase.Value && TooClose() is { } close)
        {
            Row(sb, Text.T("hover_overlap", Mathf.Sqrt(FlatSqr(close.transform.position, transform.position)).ToString("0")), Text.Warn);
        }

        if (Overseer.UsesFavour)
        {
            Row(sb, Text.T("hover_favour", FavourOf, Automation.PerMinute(this).ToString("0.#")), Text.Gold);
            // The first time somebody hears of favour: what it is for, and what brings it.
            if (tier < 2 && Favour < Rules.Costs.Item && Automation.Enabled(this, Automation.JobFuel))
            {
                sb.Append('\n').Append(Text.T("hover_first", Automation.Takes(player, tier, out _)));
            }
        }

        HoverWish(sb, player);
        if (Enclosure.Shut(this)) Row(sb, Text.T("minions_shut"), Text.Warn);
        HoverKeys(sb, player, tier);
        // What it costs is on the report; here only once the player has something for it.
        if (tier < Tiers.Max && CarriesFor(tier + 1, player))
        {
            sb.Append('\n').Append(Text.T("next_ext", Text.T(Extensions.ForLevel(tier + 1)!.Key))).Append(": ").Append(CostLine(tier + 1, player));
        }

        return Lines.Wrap(Localization.instance.Localize(sb.ToString()));
    }

    private static void Row(StringBuilder sb, string text, string color) => sb.Append('\n').Append(Text.Color(text, color));

    /// <summary>What it asks for, unless it rests after a raid it lost.</summary>
    private void HoverWish(StringBuilder sb, Player? player)
    {
        if (CalledRaid.Resting(this))
        {
            Row(sb, Text.T("raid_favour_resting", CalledRaid.RestMinutes(this)), Text.Warn);
        }
        else if (Requests.Of(this) is { } wish)
        {
            int carried = player != null ? Requests.Carried(player, wish.item) : 0;
            string text = Text.T("req_hover", wish.amount, Text.Item(wish.item), wish.pays.ToString("0.#"), carried);
            Row(sb, text + " " + Text.T("wish_left", Wishes.MinutesLeft(this)), carried >= wish.amount ? Text.Good : Text.Gold);
        }
        else if (Wishes.Of(this) == Wishes.Raid)
        {
            Row(sb, Text.T("wish_raid") + " " + Text.T("wish_left", Wishes.MinutesLeft(this)), Text.Gold);
        }
    }

    /// <summary>
    /// Fixed keys, like a smelter: E sacrifices (Shift+E the whole stack) and the report has its own key. Without an offering to give, E
    /// opens the report while the Overseer stands alone, and for those who can't press that key: it isn't set, or they play with a gamepad.
    /// </summary>
    private void HoverKeys(StringBuilder sb, Player? player, int tier)
    {
        string reportKey = "$KEY_Use";
        if (Overseer.UsesFavour)
        {
            ItemDrop.ItemData? offering = player != null ? Automation.NextOffering(player, tier) : null;
            if (offering != null)
            {
                float worth = Automation.Worth(offering, tier);
                string name = Text.Localize(offering.m_shared.m_name);
                Key(sb.Append('\n'), "$KEY_Use", Text.T("hover_sacrifice_one", name, worth.ToString("0.#")));
                Key(sb.Append("  "), "$KEY_AltPlace + $KEY_Use", Text.T("hover_sacrifice_all", offering.m_stack, name, (worth * offering.m_stack).ToString("0.#")));
            }

            if (offering != null || !UseOpensReport(tier)) reportKey = Links.Hotkeys.Label(Links.Hotkeys.Report);
            if (offering == null && !UseOpensReport(tier)) Row(sb, "[$KEY_Use] " + Text.T("hover_sacrifice_none"), Text.Dim);
        }

        // Report and radius share one line.
        sb.Append('\n');
        if (reportKey.Length > 0) Key(sb, reportKey, Text.T("hover_open")).Append("  ");
        string radiusKey = Links.Hotkeys.Label(Links.Hotkeys.Radius);
        if (radiusKey.Length > 0) Key(sb, radiusKey, Text.T(Visuals.RadiusRing.IsShown(this) ? "act_radius_hide" : "act_radius_show"));
    }

    private static StringBuilder Key(StringBuilder sb, string key, string does) =>
        sb.Append("[<color=yellow><b>").Append(key).Append("</b></color>] ").Append(does);

    /// <summary>With nothing to sacrifice, use opens the report in a new base, and for a player who has no key for it.</summary>
    private static bool UseOpensReport(int tier) => tier < 2 || ZInput.IsGamepadActive() || Links.Hotkeys.Label(Links.Hotkeys.Report).Length == 0;

    /// <summary>The player has some of what the extension for this level is made of.</summary>
    private static bool CarriesFor(int tier, Player? player)
    {
        if (player == null || Extensions.ForLevel(tier)?.Prefab3D is not { } extension || extension.GetComponent<Piece>() is not { } wanted) return false;
        foreach (Piece.Requirement req in wanted.m_resources)
        {
            if (req.m_resItem != null && player.GetInventory().CountItems(req.m_resItem.Shared()) > 0) return true;
        }

        return false;
    }

    internal static string UnlockList(int tier)
    {
        string[] keys = Tiers.Unlocks(tier);
        var names = new string[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            names[i] = Text.T(keys[i]);
        }

        return string.Join(", ", names);
    }

    /// <summary>What the extension for this level costs to build, with how much of it you carry.</summary>
    internal static string CostLine(int tier, Player? player)
    {
        Piece? piece = Extensions.ForLevel(tier)?.Prefab3D?.GetComponent<Piece>();
        if (piece == null)
        {
            return "";
        }

        var parts = new List<string>();
        foreach (Piece.Requirement req in piece.m_resources)
        {
            if (req.m_resItem == null)
            {
                continue;
            }

            int have = player != null ? player.GetInventory().CountItems(req.m_resItem.Shared()) : 0;
            parts.Add(Text.Color($"{Text.Item(req.m_resItem)} {have}/{req.m_amount}", have >= req.m_amount ? Text.Good : Text.Warn));
        }

        return string.Join(", ", parts);
    }

    public bool Interact(Humanoid user, bool hold, bool alt)
    {
        if (hold || !Valid || !Overseer.modEnabled.Value || user is not Player player || player != Player.m_localPlayer)
        {
            return false;
        }

        Watch(player);
        if (!Overseer.UsesFavour)
        {
            Report.ReportPage.Open(this); // nothing to sacrifice for
            return true;
        }

        ItemDrop.ItemData? offering = Automation.NextOffering(player, Tier);
        if (offering == null && UseOpensReport(Tier))
        {
            Report.ReportPage.Open(this);
            return true;
        }

        if (offering == null)
        {
            Text.Center(player, Refusal("sacrifice_none", player));
            return true;
        }

        Sacrifice(player, offering, alt ? offering.m_stack : 1);
        return true;
    }

    /// <summary>Sacrificing: use a biome's offering on the Overseer to pay for its automation.</summary>
    public bool UseItem(Humanoid user, ItemDrop.ItemData item)
    {
        if (!Valid || user is not Player player || player != Player.m_localPlayer || !Overseer.UsesFavour)
        {
            return false;
        }

        float trophy = Automation.TrophyWorth(item, Tier);
        float worth = Mathf.Max(trophy, Automation.Worth(item, Tier), Automation.SurplusWorth(item, Tier));
        if (Requests.Of(this) is { } wish && Requests.Asks(this, item) &&
            (worth <= 0f || Requests.Carried(player, wish.item) >= wish.amount))
        {
            Watch(player);
            Requests.Give(player, this); // says so when it isn't enough yet
            return true;
        }

        if (worth <= 0f)
        {
            Text.Center(player, Refusal("sacrifice_no", player));
            return true;
        }

        Watch(player);
        bool stack = trophy <= 0f || ZInput.GetButton("AltPlace") || ZInput.GetButton("JoyAltPlace");
        Sacrifice(player, item, stack ? item.m_stack : 1);
        return true;
    }

    /// <summary>What it says to somebody without an offering: a few things it takes, not all of them. Those are in the report.</summary>
    private string Refusal(string key, Player player)
    {
        // Trophies and surplus aren't for E, so they would seem to be refused.
        string carried = Automation.CarriedFor(player, Tier);
        if (carried.Length > 0) return Text.T("sacrifice_bar", carried);
        string takes = Automation.Takes(null, Tier, out bool more);
        return Text.T(key, takes) + (more ? "\n" + Text.T("sacrifice_list") : "");
    }

    /// <summary>
    /// The offering only leaves the player once this PC runs the Overseer, so it always counts, and counts once.
    /// </summary>
    private void Sacrifice(Player player, ItemDrop.ItemData item, int count) =>
        Handover.When(this, () => Offer(player, item, count), () => player.Message(MessageHud.MessageType.Center, "$msg_inuse"));

    private void Offer(Player player, ItemDrop.ItemData item, int count)
    {
        if (player == null || !player.GetInventory().ContainsItem(item)) return; // dropped or used in the meantime
        float trophy = Automation.TrophyWorth(item, Tier);
        float worth = Mathf.Max(trophy, Automation.Worth(item, Tier), Automation.SurplusWorth(item, Tier));
        count = Mathf.Clamp(count, 1, item.m_stack);
        float room = Rules.FullAt(Tier) - Favour;
        if (worth > 0f && room <= 0f)
        {
            Text.Center(player, Text.T("sacrifice_full", FavourOf));
            return;
        }

        if (worth > 0f && worth * count > room) count = Mathf.Clamp(Mathf.CeilToInt(room / worth), 1, count); // the rest stays with the player
        string name = Text.Localize(item.m_shared.m_name);
        if (worth <= 0f || !player.GetInventory().RemoveItem(item, count)) return;
        nview.GetZDO().Set(FavourKey, Favour + worth * count);
        Text.Center(player, Text.T("sacrifice_done", count, name, Favour.ToString("0.#")));
        if (trophy > 0f) Greylings.React(this, Gesture.Cheer, player.transform.position);
        RefreshHover();
    }

    /// <summary>Tells everyone nearby that this player used the Overseer, so its eye turns to them.</summary>
    private void Watch(Player player)
    {
        if (Valid)
        {
            nview.InvokeRPC(ZNetView.Everybody, "RPC_OverseerWatch", player.GetZDOID());
        }
    }

    private void RPC_Watch(long sender, ZDOID who)
    {
        GameObject? go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(who) : null;
        if (eyeLook != null && go != null)
        {
            eyeLook.Watch(go.GetComponent<Character>());
        }
    }

    /// <summary>The nearest other Overseer that stands closer than the rule for new ones allows.</summary>
    private OverseerTotem? TooClose()
    {
        OverseerTotem? close = null;
        float best = Tiers.MaxRadius * Tiers.MaxRadius;
        foreach (OverseerTotem other in Registry.Totems)
        {
            if (other == null || other == this || !other.Valid || other.transform.position.y > Indoors != transform.position.y > Indoors) continue;
            float d = FlatSqr(other.transform.position, transform.position);
            if (d >= best) continue;
            best = d;
            close = other;
        }

        return close;
    }

    /// <summary>The base the player stands in, or else the nearest loaded Overseer; <paramref name="mine"/>: only those the local player has access to.</summary>
    internal static OverseerTotem? Find(Vector3 point, bool mine = false)
    {
        OverseerTotem? inside = null;
        OverseerTotem? nearest = null;
        float best = float.MaxValue;
        foreach (OverseerTotem totem in Registry.Totems)
        {
            if (totem == null || !totem.Valid)
            {
                continue;
            }

            if (mine && !Access.Mine(totem.transform.position)) continue;
            float d = (totem.transform.position - point).sqrMagnitude;
            if (totem.Contains(point) && (inside == null || d < (inside.transform.position - point).sqrMagnitude))
            {
                inside = totem;
            }

            if (d < best)
            {
                best = d;
                nearest = totem;
            }
        }

        return inside != null ? inside : nearest;
    }
}
