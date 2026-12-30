using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overseer.Base;

/// <summary>What a minion is sent to do.</summary>
internal static partial class Greylings
{
    internal sealed class Job
    {
        public OverseerTotem Totem = null!;
        public Vector3 From, To;
        public List<ItemDrop>? Things; // what lies there to be carried off
        public Component? Target; // what is worked on; it can be a lot bigger than a point
        public Action Work = null!;
        public Func<bool> Needed = null!;
        public Action Dropped = null!;
        public Func<Vector3?>? Elsewhere; // where else it could end, for when there is no way to where it should
        public string Label = "";
        public int Kind; // one of Automation.Job*, or JobMissing
        public int Role = -1; // the station it belongs to; -1 = anyone's
        public int Item; // what is carried, as a prefab hash; 0 = nothing to show
        public string ItemName = ""; // the same item's shared name
        public int Skill = -1; // the trade it is in; -1 for none
        public bool Careful; // comes out better from a skilled hand
        public float Since; // when it was handed in
        public bool Done;
        public Automation.Hands? Hands; // it is about what the minion has in its hands already
        public bool Given; // some of the pile went straight to where it was needed

        /// <summary>Still worth doing? A player may have done it already.</summary>
        public bool StillNeeded()
        {
            try
            {
                return Totem != null && Needed();
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Not needed any more: let it go without doing anything.</summary>
        public void Drop()
        {
            if (Done)
            {
                return;
            }

            Done = true;
            Dropped();
        }

        /// <summary>Lets it go because the base is being unloaded, which says nothing about the job.</summary>
        public void Abandon()
        {
            Automation.Unloading = true;
            try
            {
                Drop();
            }
            finally
            {
                Automation.Unloading = false;
            }
        }

        /// <summary>Runs the job once, whatever happens to the minion. True when something came of it, which counts for the one on this place in the crew.</summary>
        public bool Finish(int place)
        {
            if (Done)
            {
                return false;
            }

            // Only whoever runs the Overseer does its work. When that changed on the way, the new one finds the job
            // itself; doing it here as well could take or store the same things twice.
            if (Totem == null || !Totem.Valid || !Totem.NView.IsOwner())
            {
                Drop();
                return false;
            }

            Done = true;
            Worked = false;
            Trades.Begin(this, place);
            try
            {
                Work();
            }
            catch (Exception e)
            {
                Overseer.logger.LogWarning($"A minion's job failed: {e.Message}");
            }
            finally
            {
                Trades.End();
            }

            if (!Worked) return false;
            MinionNames.Did(Totem, place);
            Trades.Did(this, place);
            return true;
        }
    }

    /// <summary>Set by a job that really did something, for the count of the minion that did it.</summary>
    internal static bool Worked;
}
