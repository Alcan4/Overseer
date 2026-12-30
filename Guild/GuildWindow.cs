using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overseer.Guild;

/// <summary>
/// The guild's window: where to, who, for how long and whether to look for something in particular, what the guild still lacks for it
/// and how dangerous it is; below, the ledger of the last trips. Built the first time it opens. Its texts are only written anew after a
/// click and once a second for the clocks.
/// </summary>
internal static class GuildWindow
{
    private const float Wide = 900f, High = 640f, Reach = 6f;
    private static readonly float[] lengths = { 0.5f, 1f, 2f };

    private static GuildLedger? table;
    private static GameObject? root;
    private static int closedAt = -10, openedAt;
    private static float nextLook;
    private static bool dirty;

    // What is chosen; kept until the game ends, for the next trip.
    private static string biome = "", order = "";
    private static int page;
    private static float days = 1f;
    private static readonly HashSet<int> who = new();
    private static int shownFrom; // the first of the members on the buttons

    private static Board board = null!;

    private static readonly List<(Button button, TMP_Text text, string biome)> biomes = new();
    private static readonly List<(Button button, TMP_Text text)> members = new();
    private static readonly List<(Button button, TMP_Text text, float days)> times = new();
    private static TMP_Text about = null!, orderText = null!, needs = null!, plan = null!, haul = null!, log = null!, out_ = null!, pageText = null!;
    private static Button go = null!, take = null!, back = null!, on = null!, pool = null!;
    private static TMP_Text whoText = null!, poolText = null!;

    private static readonly Color picked = Board.Picked, plain = Board.Plain, off = Board.Off;

    /// <summary>Open, or closed in this very frame: the key that closed it shouldn't do anything else.</summary>
    public static bool Visible => table is not null || Time.frameCount <= closedAt + 1;

    public static bool Shows(GuildLedger which) => ReferenceEquals(table, which);

    public static void Show(GuildLedger which)
    {
        if (InventoryGui.instance == null || InventoryGui.IsVisible()) return;
        if (root == null || !ReferenceEquals(game, InventoryGui.instance)) Begin();
        table = which;
        openedAt = Time.frameCount;
        if (biome.Length == 0 || !LootTables.Open(biome)) biome = LootRules.Order.LastOrDefault(LootTables.Open) ?? LootRules.Order[0];
        page = shownFrom = 0;
        dirty = true;
        board.Show(true); // the bare board: what is on it follows, a part a frame
    }

    public static void Hide()
    {
        if (table is null) return;
        table = null;
        closedAt = Time.frameCount;
        if (root == null) return;
        board.Show(false);
        Cover();
    }

    /// <summary>Another language: some of its texts are written only once, so it is made anew the next time.</summary>
    public static void Forget()
    {
        if (root == null) return;
        Hide();
        board.Remove();
        root = null;
        game = null;
    }

    public static void Gone(GuildLedger which)
    {
        if (Shows(which)) Hide();
    }

    public static void Changed(GuildLedger which)
    {
        if (Shows(which)) dirty = true;
    }

    /// <summary>Per frame while a ledger is near; two comparisons while it is closed.</summary>
    public static void Tick()
    {
        if (table is null)
        {
            if (made < Parts || !ReferenceEquals(game, InventoryGui.instance)) Prepare();
            return;
        }

        if (!table.Valid || root == null || Board.Leave(table.transform.position, Reach) || Time.frameCount > openedAt + 1 && Board.Closes())
        {
            Hide();
            return;
        }

        if (made < Parts)
        {
            Make(); // opened before it was ready
            return;
        }

        if (Time.frameCount == openedAt) return; // the bare board is enough for this one
        if (dirty || (written >= Pages && Time.time >= nextLook))
        {
            dirty = false;
            nextLook = Time.time + 1f;
            written = 0;
        }

        // One thing a frame: a part is written, then uncovered. The first has only headings.
        if (uncovered < parts.Count && uncovered <= written) parts[uncovered++].SetActive(true);
        else if (written < Pages) Refresh(written++);
    }

    private const int Pages = 5;
    private static int written = Pages; // the parts written since something changed

    /// <summary>It is being opened or written, which is enough for a frame.</summary>
    internal static bool Filling => table is not null && (dirty || made < Parts || uncovered < parts.Count || written < Pages);

    // ---------------------------------------------------------------- what it says

    private static void Refresh(int part)
    {
        GuildState state = table!.State;
        LootRules rules = LootTables.Rules ?? LootRules.Default;
        switch (part)
        {
            case 0: WriteBiomes(rules); break;
            case 1: WriteMembers(state, rules); break;
            case 2: WriteChoices(); break;
            case 3: WritePlan(state, rules); break;
            default: WriteLog(state); break;
        }
    }

    /// <summary>Who can't go any more is taken off the list.</summary>
    private static void Sift() => who.RemoveWhere(w => !table!.Here(w) || !table.Able(w, biome));

    private static float Care() => table!.Care(biome, Math.Max(1, who.Count));

    private static void WriteBiomes(LootRules rules)
    {
        foreach ((Button button, TMP_Text text, string name) in biomes)
        {
            bool open = LootTables.Open(name);
            button.interactable = open;
            Set(text, open ? Words.Biome(name) + (rules.Guild.Skill && rules.Skill(name) > 0 ? "\n<size=75%>" + Words.Skill(rules.Skill(name)) + "</size>" : "") : Words.Biome(name) + "\n<size=75%>" + Words.T("closed", Boss(rules, name)) + "</size>",
                name == biome && open ? picked : open ? plain : off);
        }

    }

    private static void WriteMembers(GuildState state, LootRules rules)
    {
        double now = ZNet.instance.GetTimeSeconds();
        Sift();
        float care = Care();
        int people = table!.People;
        shownFrom = Mathf.Clamp(shownFrom, 0, Math.Max(0, (people - 1) / members.Count * members.Count));
        back.gameObject.SetActive(people > members.Count);
        on.gameObject.SetActive(people > members.Count);
        pool.gameObject.SetActive(Minions.On);
        Set(poolText, Words.T(table.Pool ? "pool" : "own"), plain);
        Set(whoText, Words.T("who") + (who.Count > 0 ? $" ({who.Count})" : ""), Board.Heading);
        for (int button = 0; button < members.Count; button++)
        {
            members[button].button.gameObject.SetActive(shownFrom + button < people);
            if (shownFrom + button >= people) continue;
            int i = table.First + shownFrom + button;
            Adventurer a = state.Crew[i];
            bool here = table.Here(i), can = here && table.Able(i, biome);
            members[button].button.interactable = can;
            double risk = can ? table.Risk(i, biome, days, care) : 0;
            string how = a.Dead ? Words.T("dead", Words.Time(a.DeadUntil - now)) : !here ? Words.T("away") : !can ? Words.T("too_low", Words.Skill(rules.Skill(biome))) :
                risk >= 0.005 ? Words.T("risk", Percent(risk)) : Words.T(a.Resting ? "resting" : table.Pool && !a.Hurt(now, GuildLedger.Day) ? "works" : "no_seat");
            string known = table.Trade(i) is >= 0 and var trade ? Text.T("skill_" + trade) : table.Nickname(i) is { Length: > 0 } nick ? $"<i>{nick}</i>" : "";
            string health = !here ? "" : Colored(a.Now(now, GuildLedger.Day) / GuildState.Full, Words.T("health", Mathf.CeilToInt(a.Now(now, GuildLedger.Day))));
            Set(members[button].text, $"{state.Name(i)}\n<size=75%>{(known.Length > 0 ? known + "\n" : "")}{Words.Skill((int)a.Skill)}\n{health}\n{how}</size>", !can ? off : who.Contains(i) ? picked : plain);
        }

    }

    private static void WriteChoices()
    {
        foreach ((Button _, TMP_Text text, float length) in times)
        {
            Set(text, Words.Time(length * GuildLedger.Day * Overseer.guildTripLength.Value), Mathf.Approximately(length, days) ? picked : plain);
        }

        LootTable? loot = LootTables.Of(biome);
        if (order.Length > 0 && loot != null && loot.Loots.All(l => l.Item != order)) order = "";
        Set(orderText, order.Length > 0 ? Words.T("order", Words.Item(order)) : Words.T("no_order"), plain);
        Set(about, loot != null ? Odds(loot) : Words.T("looking"), plain);
    }

    private static void WritePlan(GuildState state, LootRules rules)
    {
        Sift();
        float care = Care();
        double fine = 1; // that nobody dies
        foreach (int w in who) fine *= 1 - table!.Risk(w, biome, days, care);
        int people = table!.People;
        LootTable? loot = LootTables.Of(biome);
        Hall hall = table.Hall;
        var need = new GuildLedger.Needs(state, biome, who.Count);
        Set(needs, Have("storage", hall.Storage, need.Storage) + "\n" + Have("seats", hall.Seats.Count, need.Seats) + "\n" + Have("comfort", hall.Comfort, need.Comfort) + "\n" + (care < 0.995f ? Colored(1f, Words.T("care", Percent(1 - care))) : Words.T("no_care")), plain);
        go.interactable = who.Count > 0 && loot != null && LootTables.Open(biome) && need.Met(hall);
        float expected = state.Expected(biome, who, days, Overseer.guildHaul.Value, order);
        Set(plan, people == 0 ? Words.T("no_base") : who.Count == 0 ? Words.T("pick_somebody") : Words.T("plan", Mathf.RoundToInt(expected)) + "\n" + (fine <= 0.995 ? $"<color=#ff8a70>{Words.T("may_die", Percent(1 - fine))}</color>" + (rules.Guild.Mead && table.Hall.Meads() is > 0 and var meads ? "\n" + Words.T("meads", meads) : "") : Words.T("safe")), plain);

        Set(out_, state.Trips.Count == 0 ? Words.T("all_home") : string.Join("\n", state.Trips.Select(t => GuildLedger.TripLine(state, t))), plain);
    }

    private static void WriteLog(GuildState state)
    {
        take.gameObject.SetActive(state.Haul.Count > 0);
        Set(haul, state.Haul.Count == 0 ? "" : Words.T("no_space", Things(state.Haul)), plain);

        int pages = Math.Max(1, (state.Ledger.Count + PerPage - 1) / PerPage);
        page = Mathf.Clamp(page, 0, pages - 1);
        Set(pageText, $"{page + 1} / {pages}", plain);
        Set(log, state.Ledger.Count == 0 ? Words.T("no_trips") : string.Join("\n", state.Ledger.Skip(page * PerPage).Take(PerPage).Select(e => Line(state, e))), plain);
    }

    private const int PerPage = 4;

    /// <summary>One trip of the ledger: when, where, who came back how, what they brought and what they told.</summary>
    private static string Line(GuildState state, Entry e)
    {
        var people = new List<string>();
        for (int i = 0; i < e.Who.Count; i++)
        {
            string name = state.Name(e.Who[i]);
            people.Add(e.Dead.Contains(e.Who[i]) ? $"<color=#ff8a70>{Words.T("died", name)}</color>" : e.Damage[i] > 0 ? $"{name} <color=#ff8a70>-{e.Damage[i]}</color>" : name);
        }

        string text = $"<color=#ffd27a>{Words.T("day", e.Day)}, {Words.Biome(e.Biome)}:</color> {string.Join(", ", people)}  <color=#c8bfae><i>{Words.T("tale_" + e.Story, state.Name(e.Hero), Words.Biome(e.Biome))}</i></color>\n   {(e.Loot.Count > 0 ? Things(e.Loot) : Words.T("nothing"))}";
        if (e.Saved.Count > 0) text += $"  <color=#8be28b>{Words.T("saved", state.Names(e.Saved))}</color>";
        return e.Lost > 0 ? text + $"  <color=#ff8a70>{Words.T("lost", e.Lost)}</color>" : text;
    }

    private static string Things(Dictionary<string, int> things) => string.Join(", ", things.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {Words.Item(kv.Key)}"));

    /// <summary>Who has to be beaten to go there, by the first of its keys; the key itself when nobody gives it.</summary>
    private static string Boss(LootRules rules, string name) =>
        rules.Of(name).OpensWith is { Count: > 0 } keys ? LootScan.Bosses.TryGetValue(keys[0], out string boss) ? Text.Localize(boss) : keys[0] : "?";

    private static string Percent(double part) => Math.Max(1, (int)Math.Round(part * 100)) + "%";

    private static string Colored(float part, string text) => $"<color={(part > 0.66f ? "#8be28b" : part > 0.33f ? "#ffd27a" : "#ff8a70")}>{text}</color>";

    private static string Have(string what, int have, int need) => $"<color={(have >= need ? "#8be28b" : "#ff8a70")}>{Words.T(what, have, need)}</color>";

    private static string Odds(LootTable loot)
    {
        var text = new StringBuilder();
        foreach (Loot l in loot.Loots.Take(14))
        {
            text.Append("<color=#ffd27a>").Append(l.Chance.ToString(l.Chance < 10f ? "0.#" : "0")).Append("%</color> ").Append(Words.Item(l.Item)).Append('\n');
        }

        if (loot.Loots.Count > 14) text.Append(Words.T("more", loot.Loots.Count - 14));
        return text.ToString();
    }

    private static void Set(TMP_Text text, string to, Color color) => Board.Set(text, to, color);

    // ---------------------------------------------------------------- what the buttons do

    private static string Next(List<string> all, string now, int by)
    {
        all.Insert(0, ""); // none
        int at = Math.Max(0, all.IndexOf(now));
        return all[(at + by + all.Count) % all.Count];
    }

    private static void NextOrder(int by)
    {
        if (LootTables.Of(biome) is { } loot) order = Next(loot.Loots.Select(l => l.Item).ToList(), order, by);
    }

    private static void Go()
    {
        var trip = new Trip { Biome = biome, Days = days, Order = order };
        trip.Who.AddRange(who.OrderBy(w => w));
        if (table!.Send(trip)) who.Clear();
        else Player.m_localPlayer.Message(MessageHud.MessageType.Center, Words.T("cant_go"));
    }

    // ---------------------------------------------------------------- building it

    // Making and showing some forty texts and buttons in one go took up to ten milliseconds. They are made while a ledger is
    // near and nothing else is going on, in parts that stay covered, and uncovered one part a frame when the window opens.
    private const int Parts = 6;
    private static readonly List<GameObject> parts = new();
    private static InventoryGui? game; // whose looks it has; another one in each world
    private static int made, uncovered;
    private static float makeWait = -1f;
    private static Transform holder = null!; // the part being made

    /// <summary>The next step ahead of time, in a quiet frame.</summary>
    private static void Prepare()
    {
        if (GuildLedger.All.Count == 0 || InventoryGui.instance == null || !Diagnostics.QuietFrame.Ready(ref makeWait)) return;
        if (root == null || !ReferenceEquals(game, InventoryGui.instance)) Begin();
        else Make();
    }

    private static void Cover()
    {
        uncovered = 0;
        foreach (GameObject part in parts) if (part != null) part.SetActive(false);
    }

    /// <summary>The bare board.</summary>
    private static void Begin()
    {
        if (root != null) board.Remove();
        made = uncovered = 0;
        written = Pages;
        parts.Clear();
        biomes.Clear();
        members.Clear();
        times.Clear();
        game = InventoryGui.instance;
        board = new Board("MinionGuild", Wide, High, () => table is not null && table.Valid && Player.m_localPlayer != null, () => dirty = true);
        root = board.Root;
    }

    /// <summary>The next part of what is on it.</summary>
    private static void Make()
    {
        GameObject part = board.Group();
        part.SetActive(false);
        holder = part.transform;
        switch (made)
        {
            case 0: MakeHeads(); break;
            case 1: MakeBiomes(); break;
            case 2: MakeMembers(); break;
            case 3: MakeChoices(); break;
            case 4: MakePlan(); break;
            default: MakeLog(); break;
        }

        parts.Add(part);
        made++;
    }

    private static void MakeHeads()
    {
        Label("$ov_guild_guild", 0f, 12f, Wide, 34f, 28f, TextAlignmentOptions.Center).color = picked;
        Head("$ov_guild_where", 30f, 50f, 200f);
        Head("$ov_guild_finds", 250f, 50f, 200f);
        whoText = Head("$ov_guild_who", 470f, 50f, 160f);
        Head("$ov_guild_how_long", 470f, 166f, 400f);
        Head("$ov_guild_log", 30f, 410f, 300f);
    }

    private static void MakeBiomes()
    {
        for (int i = 0; i < LootRules.Order.Length; i++)
        {
            string name = LootRules.Order[i];
            (Button b, TMP_Text t) = Press(30f, 78f + i * 41f, 200f, 38f, () => { biome = name; order = ""; });
            biomes.Add((b, t, name));
        }
    }

    private static void MakeMembers()
    {
        (back, TMP_Text backText) = Press(634f, 50f, 28f, 25f, () => shownFrom -= GuildState.Party);
        backText.text = "<";
        (on, TMP_Text onText) = Press(666f, 50f, 28f, 25f, () => shownFrom += GuildState.Party);
        onText.text = ">";
        (pool, poolText) = Press(700f, 50f, 170f, 25f, () =>
        {
            table!.Switch();
            who.Clear();
            shownFrom = 0;
        });
        for (int i = 0; i < GuildState.Party; i++)
        {
            int button = i;
            members.Add(Press(470f + i * 101f, 78f, 97f, 84f, () =>
            {
                int one = table!.First + shownFrom + button;
                if (!who.Remove(one) && who.Count < GuildState.Party) who.Add(one);
            }));
        }
    }

    private static void MakeChoices()
    {
        about = Label("", 250f, 78f, 200f, 325f, 15f, TextAlignmentOptions.TopLeft);
        for (int i = 0; i < lengths.Length; i++)
        {
            float length = lengths[i];
            (Button b, TMP_Text t) = Press(470f + i * 135f, 192f, 130f, 32f, () => days = length);
            times.Add((b, t, length));
        }

        orderText = Chooser(230f, NextOrder);
    }

    private static void MakePlan()
    {
        needs = Label("", 470f, 268f, 230f, 72f, 14f, TextAlignmentOptions.TopLeft);
        plan = Label("", 706f, 268f, 164f, 50f, 14f, TextAlignmentOptions.TopLeft);
        (go, TMP_Text goText) = Press(706f, 320f, 164f, 32f, Go);
        goText.text = Words.T("go");
        out_ = Label("", 470f, 356f, 400f, 50f, 14f, TextAlignmentOptions.TopLeft);
    }

    private static void MakeLog()
    {
        Press(770f, 408f, 30f, 28f, () => page--).text.text = "<";
        pageText = Label("", 800f, 408f, 40f, 28f, 14f, TextAlignmentOptions.Center);
        Press(840f, 408f, 30f, 28f, () => page++).text.text = ">";
        log = Label("", 30f, 440f, 840f, 150f, 14f, TextAlignmentOptions.TopLeft);
        haul = Label("", 30f, 594f, 690f, 30f, 14f, TextAlignmentOptions.Left);
        (take, TMP_Text takeText) = Press(730f, 594f, 140f, 30f, () =>
        {
            if (!table!.Take(Player.m_localPlayer)) Player.m_localPlayer.Message(MessageHud.MessageType.Center, Words.T("no_room"));
        });
        takeText.text = Words.T("take");
    }

    private static TMP_Text Chooser(float y, Action<int> next)
    {
        Press(470f, y, 34f, 34f, () => next(-1)).text.text = "<";
        TMP_Text text = Label("", 510f, y, 320f, 34f, 15f, TextAlignmentOptions.Center);
        Press(836f, y, 34f, 34f, () => next(1)).text.text = ">";
        return text;
    }

    private static TMP_Text Head(string text, float x, float y, float w) => board.Head(text, x, y, w, holder);

    private static TMP_Text Label(string text, float x, float y, float w, float h, float size, TextAlignmentOptions align) => board.Label(text, x, y, w, h, size, align, holder);

    private static (Button button, TMP_Text text) Press(float x, float y, float w, float h, Action what) => board.Press(x, y, w, h, what, holder);
}

/// <summary>While the window is open the game does as with a trader's: the mouse is free, and clicks don't swing the axe.</summary>
[HarmonyPatch(typeof(StoreGui), nameof(StoreGui.IsVisible))]
internal static class LikeATrader
{
    private static void Postfix(ref bool __result) => __result |= GuildWindow.Visible;
}
