using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// Holds of carts and ships. One set to unload (the chest mode key while looking at it) is emptied into the base's
/// chests whenever it is parked in a base. Never by itself: a hold you are loading for a trip stays as it is.
/// </summary>
internal static class Cargo
{
    /// <summary>The hold of a cart or ship, not a chest.</summary>
    internal static bool Is(Container c) => c.m_wagon != null ||
        (c.m_rootObjectOverride != null && (c.m_rootObjectOverride.GetComponent<Ship>() != null || c.m_rootObjectOverride.GetComponent<Vagon>() != null));

    internal static bool Unloads(Container c) => Sorting.ModeOf(c) == Sorting.Mode.DropOff;

    /// <summary>In a base that unloads carts and ships, so the hover text offers it.</summary>
    internal static bool InUnloadBase(Container c)
    {
        foreach (OverseerTotem t in Registry.Totems)
        {
            if (t != null && t.Valid && t.Keeps(c.transform.position) && Automation.Enabled(t, Automation.JobUnload) && t.AutoOn(Automation.JobUnload)) return true;
        }

        return false;
    }

    /// <summary>Being pulled or sailed (or just with people aboard): not the moment to take it over.</summary>
    internal static bool Busy(Container c)
    {
        Vagon? cart = c.m_wagon != null ? c.m_wagon : c.GetComponentInParent<Vagon>();
        if (cart != null && cart.IsAttached()) return true;
        Ship? ship = c.GetComponentInParent<Ship>();
        return ship != null && ship.HasPlayerOnboard();
    }

    /// <summary>Standing still in this base with nobody using it, so minions may unload it.</summary>
    internal static bool Parked(OverseerTotem totem, Container? c)
    {
        if (c == null || !c.m_nview.Live() || c.GetInventory() == null || !totem.Keeps(c.transform.position) || Handover.Unavailable(c) || Busy(c))
        {
            return false;
        }

        Rigidbody? body = c.GetComponentInParent<Rigidbody>();
        return body == null || body.linearVelocity.sqrMagnitude < 1f;
    }
}

internal static partial class Automation
{
    private const int MaxUnload = 8; // lots per round, over all holds

    private static IEnumerator<object?> Unload(OverseerTotem totem)
    {
        List<Container>? holds = null;
        foreach (Container c in Registry.Cargo)
        {
            if (c != null && Cargo.Unloads(c) && Access.Chest(totem, c) && Cargo.Parked(totem, c) && c.GetInventory().NrOfItems() > 0)
            {
                (holds ??= new List<Container>()).Add(c);
            }
        }

        if (holds == null)
        {
            yield break;
        }

        // The chests are only gone through when there is something to unload.
        var chests = new List<Sorting.Chest>();
        foreach (Container c in new List<Container>(Registry.ChestsIn(totem)))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (Sortable(totem, c))
            {
                chests.Add(new Sorting.Chest(c));
            }
        }

        int lots = 0;
        var kinds = new HashSet<string>();
        foreach (Container hold in holds)
        {
            if (hold == null || hold.GetInventory() == null) continue;
            kinds.Clear();
            foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(hold.GetInventory().GetAllItems()))
            {
                if (Over)
                {
                    yield return null;
                    if (!Alive(totem) || hold == null) yield break;
                }

                string name = item.m_shared.m_name;
                if (!kinds.Add(name)) continue; // its other stacks go along
                if (totem.Favour < Rules.Costs.Tidy) yield break;
                Access.Guard guard = Access.GuardAt(hold.transform.position);
                Container? target = Sorting.Home(chests, null, name, item, guard)?.Container ?? ChestFor(totem, item, hold.transform.position);
                if (target == null) continue; // no room: it stays aboard
                if (!Handover.Ours(target)) continue; // asked for: next round

                Container from = hold, to = target;
                Do(totem, from.GetInstanceID() + ":unload:" + name, JobUnload, from, from.transform.position, to.transform.position,
                    () => to != null && Cargo.Parked(totem, from) && Cargo.Unloads(from) && from.GetInventory().CountItems(name) > 0, () =>
                    {
                        if (to == null || !Cargo.Parked(totem, from) || !Cargo.Unloads(from)) return;
                        if (!Access.Chest(totem, from) || !Access.Chest(totem, to) || !Access.Flows(from, to)) return;
                        int moved = Sorting.Move(from, to, name);
                        if (moved <= 0) return;
                        totem.Spend(Rules.Costs.Tidy);
                        BaseLog.Did(totem, JobUnload, name, moved, from.transform.position);
                    }, name);
                if (++lots >= MaxUnload) yield break;
            }
        }
    }
}
