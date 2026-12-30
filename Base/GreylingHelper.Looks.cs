using UnityEngine;

namespace Overseer.Base;

/// <summary>What everyone sees of it, on every PC.</summary>
public partial class GreylingHelper
{
    // What is shown, on every client.
    private int seenGesture, seenCarry, seenRole, seenWant;
    private float lastYaw, shownTurn, nextTorch;
    private Vector3 lastPos;
    private float shownSpeed, nextPoll, nextGround, groundOffset;
    private float elapsed; // since it was last animated
    private bool nearby, distant, odd, seen, unseen;
    private const float RemotePoll = 0.1f, GroundPoll = 0.12f;

    private static readonly int GestureKey = "ov_greyling_work".GetStableHashCode();
    private static readonly int CarryKey = "ov_greyling_carry".GetStableHashCode();
    private static readonly int RoleKey = "ov_minion_role".GetStableHashCode();
    private static readonly int WantKey = "ov_minion_want".GetStableHashCode();
    private static readonly int NameKey = "ov_minion_name".GetStableHashCode();
    private static readonly int SitKey = "ov_minion_sit".GetStableHashCode();

    private void Play(Gesture g)
    {
        ZDO zdo = nview.GetZDO();
        int value = ((zdo.GetInt(GestureKey) >> 3) + 1) << 3 | (int)g;
        zdo.Set(GestureKey, value);
        ShowGesture(value);
    }

    private void Carry(int item)
    {
        if (item == seenCarry) return;
        nview.GetZDO().Set(CarryKey, item);
        ShowCarry(item);
    }

    internal void SetRole(int role)
    {
        if (role + 1 == seenRole) return;
        nview.GetZDO().Set(RoleKey, role + 1);
        ShowRole(role + 1);
    }

    private void Want(int item)
    {
        if (item == seenWant) return;
        nview.GetZDO().Set(WantKey, item);
        ShowWant(item);
    }

    private bool Sitting => rig is { Sitting: true };

    private void Sit(bool down)
    {
        if (rig == null || rig.Sitting == down) return;
        nview.GetZDO().Set(SitKey, down ? 1 : 0);
        rig.Sitting = down;
    }

    /// <summary>What the owner has it do, on everyone else's side.</summary>
    private void Poll()
    {
        ZDO zdo = nview.GetZDO();
        int gesture = zdo.GetInt(GestureKey), carry = zdo.GetInt(CarryKey), role = zdo.GetInt(RoleKey), want = zdo.GetInt(WantKey);
        if (gesture != seenGesture) ShowGesture(gesture);
        if (carry != seenCarry) ShowCarry(carry);
        if (role != seenRole) ShowRole(role);
        if (want != seenWant) ShowWant(want);
        ShownName = zdo.GetString(NameKey, "");
        if (rig != null) rig.Sitting = zdo.GetInt(SitKey) != 0;
    }

    private void ShowGesture(int value)
    {
        seenGesture = value;
        rig?.Play((Gesture)(value & 7));
    }

    private void ShowCarry(int item)
    {
        seenCarry = item;
        rig?.Carry(item);
    }

    private void ShowRole(int role)
    {
        seenRole = role;
        rig?.Dress(role - 1);
    }

    private void ShowWant(int item)
    {
        seenWant = item;
        GameObject? prefab = item != 0 && ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item) : null;
        ItemDrop? drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
        Sprite[]? icons = drop != null ? drop.m_itemData.m_shared.m_icons : null;
        rig?.Want(icons is { Length: > 0 } ? icons[0] : null);
    }

    private void Animate()
    {
        float dt = elapsed;
        if (dt <= 0f)
        {
            return;
        }

        seen = rig is { Visible: true };
        if (seen && distant && (odd = !odd)) return; // half as smooth from far off
        elapsed = 0f;
        Vector3 pos = self.position;
        float dx = pos.x - lastPos.x, dy = pos.y - lastPos.y, dz = pos.z - lastPos.z;
        lastPos = pos;
        if (Time.time >= nextPoll && !nview.IsOwner())
        {
            nextPoll = Time.time + RemotePoll;
            Poll();
        }

        if (rig == null)
        {
            return;
        }

        if (Time.time >= nextTorch)
        {
            nextTorch = Time.time + 1f;
            float off = Player.m_localPlayer != null ? (Player.m_localPlayer.transform.position - pos).sqrMagnitude : float.MaxValue;
            nearby = off < 12f * 12f;
            distant = off > 25f * 25f;
            rig.Torch(Overseer.minionTorches.Value && Shelter.Dark && !rig.Sitting);
        }

        if (!seen)
        {
            unseen = true;
            return; // nobody is looking
        }

        float facing = self.eulerAngles.y;
        bool back = unseen;
        unseen = false;
        if (back) lastYaw = facing; // it turned while nobody looked
        // Smoothed: other clients see it move in network steps.
        shownSpeed = Mathf.Lerp(shownSpeed, Mathf.Sqrt(dx * dx + dy * dy + dz * dz) / dt, 1f - Mathf.Exp(-12f * dt));
        shownTurn = Mathf.Lerp(shownTurn, Mathf.DeltaAngle(lastYaw, facing) / dt, 1f - Mathf.Exp(-8f * dt));
        lastYaw = facing;
        rig.Animate(dt, shownSpeed, shownTurn);
        StandOnGround(dt, back && !rig.Sitting); // under one that sits is its chair
    }

    private const float Sinks = 0.3f; // metres it sinks into snow; the rest of it stays on top
    private const float StandingPoll = 2.5f; // seconds; snow can fall on one that stands still, or a floor go from under it
    private float snow; // metres of it where it stands
    private Vector3 lastTread;

    /// <summary>Paths cut straight across bumps and steps, so the model is put on what is really under it.</summary>
    /// <param name="atOnce">It just came into view: it is where it belongs right away, not rising out of the snow.</param>
    private void StandOnGround(float dt, bool atOnce)
    {
        if (visual == null)
        {
            return;
        }

        // Each has its own time from when it stopped, so they don't all look in one frame. On a chair there is nothing to look for.
        bool moves = shownSpeed > 0.2f || snow > Sinks;
        if (atOnce || (Time.time >= nextGround + (moves ? 0f : StandingPoll) && (moves || rig is not { Sitting: true })))
        {
            nextGround = Time.time + GroundPoll;
            bool found = Physics.Raycast(self.position + Vector3.up * 0.6f, Vector3.down, out RaycastHit ground, 1.2f, groundMask, QueryTriggerInteraction.Ignore);
            groundOffset = found && pass != Pass.Crossing
                ? Mathf.Clamp(0.6f - ground.distance, -0.4f, 0.4f)
                : 0f;
            Heightmap? map = ground.collider != null ? ground.collider.GetComponent<Heightmap>() : null;
            bool bare = map == null; // on a floor, a stone or the like: snow from the ground beside it can lie over that
            if (bare) map = Heightmap.FindHeightmap(self.position);
            snow = map != null ? SnowGround.Depth(map, self.position) : 0f;
            if (bare && snow > 0f) snow = Heightmap.GetHeight(self.position, out float earth) ? Mathf.Max(0f, earth + snow - self.position.y - groundOffset) : 0f;
            if (snow > Sinks)
            {
                groundOffset += snow - Sinks;
                if (Overseer.snowTracks.Value && !bare && shownSpeed > 0.2f && nview.IsOwner() && (self.position - lastTread).sqrMagnitude > 0.64f)
                {
                    lastTread = self.position;
                    SnowGround.Tread(map!, lastTread);
                }
            }
        }

        Vector3 local = visual.localPosition;
        if (Mathf.Abs(local.y - groundOffset) > 0.002f)
        {
            local.y = atOnce ? groundOffset : Mathf.Lerp(local.y, groundOffset, 1f - Mathf.Exp(-12f * dt));
            visual.localPosition = local;
        }
    }
}
