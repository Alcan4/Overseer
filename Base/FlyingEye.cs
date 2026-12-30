using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The Overseer's eye while a called raid has it off its staff. It is no network object of its own: every PC works out where
/// it is from what is written on the Overseer (where to, and when it left), so everybody sees it in the same place and there
/// is nothing that could be left behind. Once the raid isn't on any more, for whatever reason, it flies home and this is gone.
/// What hits it counts as a hit on the Overseer. Only exists during a raid, so it costs nothing at any other time.
/// </summary>
internal sealed class FlyingEye : MonoBehaviour, IDestructible
{
    private const float FlySeconds = 4f, Arc = 9f;
    internal const float Hover = 1.1f; // low enough for anything with fists

    private static readonly Dictionary<OverseerTotem, FlyingEye> all = new();

    private OverseerTotem totem = null!;
    private EyeLook look = null!;
    private WearNTear? body;
    private float home = -1f; // how much of the way back is left, once it is on it
    private float nextLook;
    private Vector3 lookAt;

    internal StaticTarget Target { get; private set; } = null!;

    internal static FlyingEye? Of(OverseerTotem totem) =>
        all.Count > 0 && all.TryGetValue(totem, out FlyingEye? eye) && eye != null ? eye : null;

    /// <summary>Makes sure the eye is out here too. Asked once a second while a raid is on.</summary>
    internal static void Launch(OverseerTotem totem)
    {
        if (Of(totem) != null || totem.Look is not { } look) return;
        var go = new GameObject("overseer_flying_eye") { layer = LayerMask.NameToLayer("piece") };
        go.transform.position = look.Eye.position;
        SphereCollider ball = go.AddComponent<SphereCollider>();
        ball.radius = 0.5f;
        FlyingEye eye = go.AddComponent<FlyingEye>();
        eye.Target = go.AddComponent<StaticTarget>();
        eye.Target.m_randomTarget = false; // only for those of the raid
        eye.Target.m_localCenter = Vector3.zero; // the game would work it out from where physics last saw the ball
        eye.Target.m_haveCenter = true;
        eye.totem = totem;
        eye.look = look;
        eye.body = totem.GetComponent<WearNTear>();
        look.Out = true;
        all[totem] = eye;
    }

    private void Update()
    {
        if (totem == null || !totem.Valid || look == null)
        {
            Destroy(gameObject);
            return;
        }

        float way;
        if (home < 0f && CalledRaid.EyeSpot(totem) is { } out_)
        {
            way = Mathf.Clamp01((float)((ZNet.instance.GetTimeSeconds() * 1000.0 - out_.left) / (FlySeconds * 1000.0)));
            Place(out_.at, way);
            return;
        }

        if (home < 0f) (home, back) = (flown, goal);
        home -= Time.deltaTime / FlySeconds;
        if (home <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        Place(back, home);
    }

    private float flown;
    private Vector3 goal, back;

    private void Place(Vector3 spot, float way)
    {
        flown = way;
        goal = spot;
        Vector3 at = Vector3.Lerp(look.Home, spot, Mathf.SmoothStep(0f, 1f, way));
        at.y += Mathf.Sin(way * Mathf.PI) * Arc; // over the walls
        transform.position = at;
        at.y += Mathf.Sin(Time.time * 2f) * 0.08f;
        look.Eye.position = at;

        // It keeps its eye on the nearest monster, or looks where it is going.
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.5f;
            lookAt = CalledRaid.NearestRaider(at) ?? (way < 1f ? spot : at + Quaternion.Euler(0f, Time.time * 40f, 0f) * Vector3.forward);
        }

        Vector3 to = lookAt - at;
        if (to.sqrMagnitude > 0.05f)
        {
            look.Eye.rotation = Quaternion.Slerp(look.Eye.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-5f * Time.deltaTime));
        }
    }

    private void OnDestroy()
    {
        if (look != null) look.GoHome();
        if (totem is not null) all.Remove(totem);
    }

    /// <summary>A hit on the eye is a hit on the Overseer. Not from players: nobody loses a raid to a friend's axe, or on purpose.</summary>
    public void Damage(HitData hit)
    {
        if (body == null || !totem.Valid || hit.GetAttacker() is not { } who || who == null || who.IsPlayer() || who.IsTamed()) return;
        body.Damage(hit);
    }

    public DestructibleType GetDestructibleType() => DestructibleType.Default;
}
