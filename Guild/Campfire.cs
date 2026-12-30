using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// Stories by the fire: sit down near the adventurers, and one of them tells of a trip the ledger knows. Who hears it out stays rested
/// longer. For this player only, and each story once until the game is left. The rule "stories" switches it off.
/// </summary>
internal sealed class Campfire
{
    private const float Near = 6f, Telling = 10f, Pause = 15f, Longer = 60f, Most = 600f; // metres, then seconds

    private readonly HashSet<string> told = new();
    private GameObject? teller;
    private float until, next;

    /// <summary>With every look around, so every two seconds, while a player is near the guild.</summary>
    public void Look(GuildLedger guild, Player me)
    {
        GuildState state = guild.State;
        if (state.Ledger.Count == 0 && teller is null || LootTables.Rules is not { } rules || !rules.Guild.Stories && teller is null) return;
        bool sits = me.IsSitting() || me.IsAttached() && !me.IsAttachedToShip();
        if (teller is not null)
        {
            if (!sits || teller == null || !Hears(teller, me) || !teller.activeSelf) // left in the middle of it
            {
                if (teller != null) Chat.instance?.ClearNpcText(teller);
                teller = null;
                next = Time.time + Pause;
            }
            else if (Time.time >= until)
            {
                teller = null;
                next = Time.time + Pause;
                Stay(me);
            }

            return;
        }

        if (!sits || Time.time < next || Chat.instance == null) return;
        foreach (Entry e in state.Ledger)
        {
            string name = $"{e.Day}|{e.Biome}|{e.Hero}|{e.Story}";
            if (told.Contains(name)) continue;
            GameObject? who = Teller(e.Hero, guild, me, out int one);
            if (who == null) return; // nobody is close
            told.Add(name);
            teller = who;
            until = Time.time + Telling;
            Chat.instance.SetNpcText(who, Vector3.up * 1.1f, 15f, Telling, state.Name(one), Words.T("tale_" + e.Story, state.Name(e.Hero), Words.Biome(e.Biome)), false);
            return;
        }
    }

    private static bool Hears(GameObject who, Player me) => (who.transform.position - me.transform.position).sqrMagnitude < Near * Near;

    /// <summary>The others tell it better than the one it is about.</summary>
    private static GameObject? Teller(int hero, GuildLedger guild, Player me, out int one)
    {
        GameObject? itself = null;
        for (one = guild.First; one < guild.First + guild.People; one++)
        {
            GameObject? f = guild.Seen(one);
            if (f == null || !Hears(f, me)) continue;
            if (one != hero) return f;
            itself = f;
        }

        one = hero;
        return itself;
    }

    private static void Stay(Player me)
    {
        if (me.GetSEMan().GetStatusEffect(SEMan.s_statusEffectRested) is not SE_Rested rested) return;
        float usual = rested.m_baseTTL + (me.GetComfortLevel() - 1) * rested.m_TTLPerComfortLevel;
        if (rested.m_ttl - rested.m_time > usual + Most - Longer) return;
        rested.m_ttl += Longer;
        me.Message(MessageHud.MessageType.TopLeft, Words.T("good_story", Words.Time(Longer)));
    }
}
