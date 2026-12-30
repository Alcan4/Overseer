using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The Overseer's eye: it watches whoever used it last for a few seconds, then idly looks around.
/// Does nothing while nobody is near.
/// </summary>
internal sealed class EyeLook : MonoBehaviour
{
    private const float WatchSeconds = 6f;
    private const float ActiveRange = 40f;
    private const float TurnSpeed = 5f;

    private Transform eye = null!;
    private Vector3 restAt;

    internal Transform Eye => eye;

    /// <summary>Where it sits on the staff.</summary>
    internal Vector3 Home => eye.parent.TransformPoint(restAt);

    /// <summary>It is off its staff, and moved by <see cref="FlyingEye"/>.</summary>
    internal bool Out { get; set; }

    internal void GoHome()
    {
        Out = false;
        if (eye == null) return;
        eye.localPosition = restAt;
        eye.localRotation = rest;
        goal = rest;
        still = false;
    }

    private Quaternion rest;
    private Quaternion goal;
    private Character? watched;
    private float watchUntil;
    private float nextGlance, nextNear, nextLook;
    private bool still; // looks where it wants to

    internal static EyeLook? Attach(GameObject root)
    {
        Transform? eye = root.transform.Find("model/eye");
        if (eye == null)
        {
            return null;
        }

        EyeLook look = root.AddComponent<EyeLook>();
        look.eye = eye;
        look.rest = eye.localRotation;
        look.restAt = eye.localPosition;
        look.goal = look.rest;
        return look;
    }

    /// <summary>Starts watching this character.</summary>
    internal void Watch(Character? who)
    {
        watched = who;
        watchUntil = Time.time + WatchSeconds;
        nextNear = 0f;
    }

    private void Update()
    {
        float now = Time.time;
        // Already looking where it wants to, or nobody near: nothing to do until the next glance.
        if (Out || now < nextNear || (still && watched is null && now < nextGlance)) return;
        if (now >= nextLook)
        {
            nextLook = now + 0.5f;
            Camera? cam = Utils.GetMainCamera();
            if (!Overseer.featEye.Value || cam == null || (cam.transform.position - eye.position).sqrMagnitude > ActiveRange * ActiveRange)
            {
                nextNear = nextLook;
                nextLook = 0f;
                return;
            }
        }

        if (watched != null && now < watchUntil)
        {
            Vector3 to = watched.GetHeadPoint() - eye.position;
            if (to.sqrMagnitude > 0.01f)
            {
                // Look in world space, kept as a rotation relative to the eye's parent.
                Quaternion world = Quaternion.LookRotation(to.normalized, Vector3.up);
                goal = Quaternion.Inverse(eye.parent.rotation) * world;
            }
        }
        else
        {
            watched = null;
            if (now >= nextGlance)
            {
                // Glance somewhere new every few seconds.
                nextGlance = now + Random.Range(2f, 5f);
                goal = rest * Quaternion.Euler(Random.Range(-20f, 12f), Random.Range(-75f, 75f), 0f);
            }
        }

        Quaternion looks = eye.localRotation;
        still = Quaternion.Angle(looks, goal) < 0.2f;
        if (still) return;
        eye.localRotation = Quaternion.Slerp(looks, goal, 1f - Mathf.Exp(-TurnSpeed * Time.deltaTime));
    }
}
