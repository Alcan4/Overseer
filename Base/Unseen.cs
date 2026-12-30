using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The minions' work while nobody can see them: with no player near, or with minions switched off. No walking and no
/// paths, but the same rounds by the same number of hands, each stop done when a minion could have got there. Places a
/// minion couldn't get to take as long as they take a minion (see <see cref="Enclosure"/>).
/// </summary>
internal static class Unseen
{
    private const float Around = 1.3f; // how much longer a way is than the straight line
    private const float AtStop = 1f; // seconds spent at a chest or machine

    private sealed class Hand
    {
        public OverseerTotem Totem = null!;
        public readonly List<Stop> Stops = new();
        public int Stop, Place;
        public float Due;
    }

    private static readonly List<Hand> hands = new();

    public static int Count(OverseerTotem totem)
    {
        int n = 0;
        foreach (Hand h in hands) if (h.Totem == totem) n++;
        return n;
    }

    /// <summary>See <see cref="Greylings.Unreached"/>.</summary>
    public static int Unreached(OverseerTotem totem)
    {
        int n = 0;
        foreach (Hand h in hands)
        {
            if (h.Totem != totem) continue;
            for (int i = h.Stop; i < h.Stops.Count; i++) if (!h.Stops[i].PickUp && Greylings.Far(totem, h.Stops[i].Job)) n++;
        }

        return n;
    }

    /// <summary>The one on this place in the crew is at work.</summary>
    public static bool Has(OverseerTotem totem, int place)
    {
        foreach (Hand h in hands) if (h.Place == place && h.Totem == totem) return true;
        return false;
    }

    /// <summary>The one on this place goes away: others get what it was on.</summary>
    public static void Dismiss(OverseerTotem totem, int place)
    {
        for (int i = hands.Count - 1; i >= 0; i--)
        {
            Hand hand = hands[i];
            if (hand.Place != place || hand.Totem != totem) continue;
            hands.RemoveAt(i);
            for (int s = hand.Stop; s < hand.Stops.Count; s++) if (!hand.Stops[s].PickUp) Greylings.Return(hand.Stops[s].Job);
        }
    }

    public static void Begin(OverseerTotem totem, int place, List<Stop> round)
    {
        var hand = new Hand { Totem = totem, Place = place };
        hand.Stops.AddRange(round);
        hand.Due = Time.time + Takes(totem, place, totem.transform.position, hand.Stops[0].At);
        hands.Add(hand);
    }

    private static float Takes(OverseerTotem totem, int place, Vector3 from, Vector3 to)
    {
        float walk = Walk(from, to);
        return (AtStop + (Enclosure.Known(totem, to) ? Enclosure.Costs(walk) : walk)) / Paces.Of(totem, place);
    }

    internal static float Walk(Vector3 from, Vector3 to) => Vector3.Distance(from, to) * Around / Mathf.Max(1f, Overseer.helperSpeed.Value);

    /// <summary>Per frame: a time check for each hand at work.</summary>
    public static void Tick()
    {
        for (int i = hands.Count - 1; i >= 0; i--)
        {
            Hand hand = hands[i];
            if (hand.Totem == null || !hand.Totem.Valid || !hand.Totem.NView.IsOwner())
            {
                // Unloaded, or someone else runs it now.
                hands.RemoveAt(i);
                for (int s = hand.Stop; s < hand.Stops.Count; s++) hand.Stops[s].Job.Abandon();
                continue;
            }

            if (Time.time < hand.Due) continue;
            Stop stop = hand.Stops[hand.Stop++];
            if (!Enclosure.Known(hand.Totem, stop.At)) Enclosure.Mark(stop, false);
            if (!stop.PickUp && !stop.Job.Done)
            {
                if (!stop.Job.StillNeeded()) stop.Job.Drop();
                else stop.Job.Finish(hand.Place);
            }

            if (Automation.MayGoOn(stop)) Automation.Onward(hand.Stops, hand.Stop - 1, hand.Place, stop.At);
            while (hand.Stop < hand.Stops.Count && hand.Stops[hand.Stop].Job.Done) hand.Stop++;
            if (hand.Stop < hand.Stops.Count) hand.Due = Time.time + Takes(hand.Totem, hand.Place, stop.At, hand.Stops[hand.Stop].At);
            else hands.RemoveAt(i);
            return; // one a frame
        }
    }

    public static void Report(OverseerTotem totem, List<string> working, List<string> next)
    {
        foreach (Hand hand in hands)
        {
            if (hand.Totem != totem) continue;
            Greylings.Job now = hand.Stops[hand.Stop].Job;
            working.Add(now.Label);
            for (int s = hand.Stop + 1; s < hand.Stops.Count; s++)
            {
                if (!hand.Stops[s].PickUp && !hand.Stops[s].Job.Done && hand.Stops[s].Job != now) next.Add(hand.Stops[s].Job.Label);
            }
        }
    }
}
