using UnityEngine;

namespace Overseer.Base;

/// <summary>What it does without a job: sits by the fire or on a chair, and greets who passes by.</summary>
public partial class GreylingHelper
{
    private const float GreetAgain = 240f; // seconds before it waves at someone passing by again
    private float nextGlance, nextGreeting;
    private Vector3 seat; // what it sits around
    private float sitAt;
    private Chair? chair; // the one it sits on or is going to
    private bool onChair;
    private float nextChair; // after one it couldn't get to, it stays off chairs for a while: looking for ways is dear
    private Vector3 beside; // where it stood before it sat down

    /// <summary>Nothing to do yet: finds itself a seat.</summary>
    internal void Settle() => GoSit();

    private void GoSit()
    {
        if (!Overseer.minionsIdle.Value)
        {
            Leave();
            return;
        }

        topSpeed = Overseer.helperSpeed.Value;
        GiveUpSeat();
        chair = home != null && Time.time >= nextChair ? Seats.Take(home, this) : null;
        Go(State.Home, chair != null ? chair.m_attachPoint.position : Seat());
    }

    /// <summary>
    /// Its own seat: in a ring around a fire or whatever stands under a roof, else around the Overseer, where they all
    /// huddle during a raid. Ten to a ring.
    /// </summary>
    private Vector3 Seat()
    {
        Shelter.Find(home!, out seat, out float ring);
        int row = Place / 10;
        return seat + Quaternion.Euler(0f, Place * 36f + row * 18f, 0f) * Vector3.forward * (ring + row);
    }

    /// <summary>A player wants the seat this one is on.</summary>
    internal void Shooed()
    {
        if (chair == null || Busy || state is not (State.Home or State.Resting)) return;
        Seats.Avoid(chair, 5f);
        GoSit();
    }

    /// <summary>Its chair can't be reached: sits down by the fire.</summary>
    private void NoWay()
    {
        if (chair != null) Seats.Avoid(chair);
        nextChair = Time.time + 60f;
        GoSit();
    }

    /// <summary>Climbs onto its chair. False when it didn't get close enough, or somebody sits there now.</summary>
    private bool ClimbOn()
    {
        Vector3 to = chair!.m_attachPoint.position, d = to - self.position;
        if (d.x * d.x + d.z * d.z > 6.25f || Mathf.Abs(d.y) > 1.8f || chair.IsInUse()) return false;
        beside = self.position;
        onChair = true;
        yaw = lookYaw = chair.m_attachPoint.eulerAngles.y;
        self.SetPositionAndRotation(Seats.Top(chair, beside.y), Quaternion.Euler(0f, yaw, 0f));
        lastPos = self.position; // it didn't run there
        groundOffset = snow = 0f;
        Sit(true);
        return true;
    }

    /// <summary>Gets off its chair, back to where it stood.</summary>
    private void GiveUpSeat()
    {
        if (chair is null) return;
        chair = null;
        Seats.Free(this);
        if (!onChair) return;
        onChair = false;
        if (!nview.Live() || !nview.IsOwner()) return;
        Sit(false);
        self.position = lastPos = beside;
    }

    /// <summary>Waves or cheers, a moment later than the one next to it. Not in the middle of a job.</summary>
    internal void React(Gesture gesture, Vector3 at)
    {
        if (!Overseer.minionsGreet.Value || !nview.Live() || !nview.IsOwner() || state == State.Working)
        {
            return;
        }

        reaction = gesture;
        reactAt = Time.time + Random.Range(0.1f, 0.7f);
        nextGreeting = Time.time + GreetAgain;
        if (state != State.Resting || onChair) return;
        lookYaw = YawTo(at);
        sitAt = reactAt + MinionRig.Length(gesture) + 0.3f;
        if (gesture == Gesture.Cheer) Sit(false);
    }

    private void StartRest(float now)
    {
        nextGlance = now + Random.Range(1f, 2f);
        if (chair is not null)
        {
            if (chair == null || !ClimbOn())
            {
                NoWay();
                return;
            }

            state = State.Resting;
            sitAt = float.MaxValue;
            return;
        }

        state = State.Resting;
        lookYaw = YawTo(seat);
        sitAt = now + Random.Range(0.3f, 1.5f);
    }

    /// <summary>Sits and watches the fire. About once a second it looks whether there is a reason to get up.</summary>
    private void Rest(float now)
    {
        if (!Sitting) TurnTo(lookYaw, 220f);
        if (now >= sitAt)
        {
            sitAt = float.MaxValue;
            lookYaw = YawTo(seat);
            Sit(true);
        }

        if (now < nextGlance)
        {
            return;
        }

        nextGlance = now + Random.Range(0.9f, 1.3f);
        if (home == null || !home.Valid || !home.NView.IsOwner())
        {
            Leave(); // someone else looks after this base now, with minions of their own
            return;
        }

        if (!Overseer.minionHats.Value) SetRole(-1);
        if (onChair)
        {
            // Taken down, a player on it, a raid, or rain on a chair outside.
            if (chair == null || chair.IsInUse() || !Seats.Fine(home, chair)) GoSit();
            return;
        }

        Shelter.Find(home, out Vector3 best, out _);
        if ((best - seat).sqrMagnitude > 0.25f || (now >= nextChair && Seats.Any(home)))
        {
            Sit(false); // the fire went out, it started raining, a raid came
            GoSit();
            return;
        }

        if (now < nextGreeting || !Overseer.minionsGreet.Value) return;
        foreach (Player p in Player.s_players)
        {
            if (p == null || (p.transform.position - self.position).sqrMagnitude > 25f) continue;
            nextGreeting = now + GreetAgain * Random.Range(0.7f, 1.3f);
            Play(Gesture.Wave);
            break;
        }
    }
}
