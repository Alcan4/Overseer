using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// An adventurer who is at home, for this PC's eyes only: nothing to bump into, nothing on the network. It sits or stands, and only its
/// head moves, and only while somebody can see it.
/// </summary>
internal sealed class Figure : MonoBehaviour
{
    private MeshFilter body = null!;
    private Transform head = null!;
    private float own;
    private bool sitting;

    public bool Sitting => sitting;

    public static Figure Make(int who)
    {
        int layer = Mathf.Max(0, LayerMask.NameToLayer("character_noenv"));
        var go = new GameObject("guild adventurer") { layer = layer };
        var figure = go.AddComponent<Figure>();
        figure.enabled = false; // until it is seen
        figure.body = go.AddComponent<MeshFilter>();
        var top = new GameObject("head") { layer = layer };
        top.transform.SetParent(go.transform, false);
        top.AddComponent<MeshFilter>().sharedMesh = Meshes.Get(Meshes.Heads + who); // with its hat on
        top.AddComponent<MeshRenderer>().sharedMaterials = Meshes.Look(who);
        figure.head = top.transform;
        figure.own = who * 17.3f;
        figure.Pose(false);
        go.AddComponent<MeshRenderer>().sharedMaterials = Meshes.Look(who);
        return figure;
    }

    private void Pose(bool sit)
    {
        sitting = sit;
        body.sharedMesh = Meshes.Get(sit ? Meshes.Sitting : Meshes.Standing);
        head.localPosition = sit ? Meshes.NeckSitting : Meshes.Neck;
    }

    /// <summary>On a seat, or standing around at a place.</summary>
    public void Be(bool sit, Vector3 at, float yaw)
    {
        if (sit != sitting) Pose(sit);
        if ((transform.position - at).sqrMagnitude > 0.0001f || Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) > 0.5f) transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        if (!gameObject.activeSelf) gameObject.SetActive(true);
    }

    private void OnBecameVisible() => enabled = true;

    private void OnBecameInvisible() => enabled = false;

    private float yaw;

    private void Update()
    {
        float now = Time.time + own;
        float want = Mathf.Sin(now * 0.7f) * 14f * Mathf.Sin(now * 0.23f);
        Player me = Player.m_localPlayer;
        if (me != null)
        {
            Vector3 to = me.transform.position - transform.position;
            float angle = Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
            if (to.sqrMagnitude < 16f && Mathf.Abs(angle) < 95f) want = Mathf.Clamp(angle, -65f, 65f);
        }

        yaw = Mathf.Lerp(yaw, want, 1f - Mathf.Exp(-4f * Time.deltaTime));
        head.localRotation = Quaternion.Euler(Mathf.Sin(now * 2.1f) * 1.5f, yaw, 0f);
    }
}
