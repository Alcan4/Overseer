using System.Collections.Generic;
using Overseer.Report;
using UnityEngine;

namespace Overseer.Base;

/// <summary>The Defences job: ballistas get bolts and shield generators get fuel from the base's chests.</summary>
internal static partial class Automation
{
    /// <summary>Built by a player and loaded by hand; not the ones standing in fortresses out in the world.</summary>
    internal static bool IsOwnTurret(Turret t) =>
        t != null && t.m_nview.Live() && t.m_maxAmmo > 0 && t.m_targetEnemies && t.m_allowedAmmo.Count > 0 &&
        t.GetComponent<Piece>() is { } piece && piece.IsPlacedByPlayer();

    /// <summary>The bolt it is loaded with, if any.</summary>
    internal static ItemDrop? LoadedAmmo(Turret t)
    {
        if (t.GetAmmo() <= 0) return null;
        string type = t.GetAmmoType();
        foreach (Turret.AmmoType a in t.m_allowedAmmo) if (a.m_ammo != null && Names.Of(a.m_ammo) == type) return a.m_ammo;
        return null;
    }

    /// <summary>What to load: more of what is in it (it takes one kind at a time), or else the bolt the chests hold most of.</summary>
    private static ItemDrop? AmmoFor(OverseerTotem totem, Turret t)
    {
        bool loaded = t.GetAmmo() > 0;
        string type = loaded ? t.GetAmmoType() : "";
        ItemDrop? best = null;
        int most = 0;
        foreach (Turret.AmmoType a in t.m_allowedAmmo)
        {
            if (a.m_ammo == null || (loaded && Names.Of(a.m_ammo) != type)) continue;
            int n = RemoteWork.InChests(totem, a.m_ammo.Shared());
            if (n > most)
            {
                most = n;
                best = a.m_ammo;
            }
        }

        return best;
    }

    private static int AmmoMissing(Turret t) => t.m_maxAmmo - t.GetAmmo();

    private static void AddAmmo(Turret t, string prefab, int n)
    {
        if (n <= 0) return;
        if (!t.m_nview.IsOwner())
        {
            for (int i = 0; i < n; i++) t.m_nview.InvokeRPC("RPC_AddAmmo", prefab);
            return;
        }

        // The same as the game's "add ammo", but all at once with one effect and no log line per bolt.
        ZDO zdo = t.m_nview.GetZDO();
        zdo.Set(ZDOVars.s_ammo, t.GetAmmo() + n);
        zdo.Set(ZDOVars.s_ammoType, prefab);
        Effects.Show(t.m_addAmmoEffect, t.m_turretBody.transform);
        t.UpdateVisualBolt();
    }

    private static int ShieldMissing(ShieldGenerator s) => Mathf.FloorToInt(s.m_maxFuel - s.GetFuel());

    private static ItemDrop? ShieldFuel(OverseerTotem totem, ShieldGenerator s)
    {
        ItemDrop? best = null;
        int most = 0;
        foreach (ItemDrop f in s.m_fuelItems)
        {
            int n = f != null ? RemoteWork.InChests(totem, f.Shared()) : 0;
            if (n > most)
            {
                most = n;
                best = f;
            }
        }

        return best;
    }

    private static void AddShieldFuel(ShieldGenerator s, int n)
    {
        if (n <= 0) return;
        if (!s.m_nview.IsOwner())
        {
            for (int i = 0; i < n; i++) s.m_nview.InvokeRPC("RPC_AddFuel");
            return;
        }

        s.m_nview.GetZDO().Set(ZDOVars.s_fuel, s.GetFuel() + n);
        Effects.Show(s.m_fuelAddedEffects, s.transform, true);
    }

    private static IEnumerator<object?> Defend(OverseerTotem totem)
    {
        foreach (Turret t in Snap(Registry.Turrets))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (!IsOwnTurret(t) || !Allowed(totem, t) || AmmoMissing(t) < 1 || AmmoFor(totem, t) is not { } ammo)
            {
                continue;
            }

            string name = ammo.Shared();
            Do(totem, t, JobDefend, t, ChestWith(totem, name, Access.Dest.Machine(t)), t.transform.position,
                () => t != null && t.m_nview.IsValid() && AmmoMissing(t) >= 1, () =>
            {
                // Asked again: by now it may hold another kind.
                if (t == null || !t.m_nview.IsValid() || AmmoFor(totem, t) is not { } bolt) return;
                string kind = bolt.Shared();
                int got = Take(totem, kind, AmmoMissing(t), Access.Dest.Machine(t));
                AddAmmo(t, Names.Of(bolt), got);
                BaseLog.Did(totem, JobDefend, kind, got, t.transform.position);
            }, name);
        }

        foreach (ShieldGenerator s in Snap(Registry.Shields))
        {
            if (Over)
            {
                yield return null;
                if (!Alive(totem)) yield break;
            }

            if (s == null || !s.m_nview.Live() || !Allowed(totem, s) || ShieldMissing(s) < 1 || ShieldFuel(totem, s) is not { } fuel)
            {
                continue;
            }

            string name = fuel.Shared();
            Do(totem, s, JobDefend, s, ChestWith(totem, name, Access.Dest.Machine(s)), s.transform.position,
                () => s != null && s.m_nview.IsValid() && ShieldMissing(s) >= 1, () =>
            {
                if (s == null || !s.m_nview.IsValid()) return;
                int got = Take(totem, name, ShieldMissing(s), Access.Dest.Machine(s));
                AddShieldFuel(s, got);
                BaseLog.Did(totem, JobDefend, name, got, s.transform.position);
            }, name);
        }
    }
}
