using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    /// <summary>
    /// Removes the loadout items the pawn is wearing/carrying, then walks them to storage and
    /// puts them away. Nothing is dropped on the spot: if an item has no destination the job is
    /// cancelled before anything is removed.
    /// </summary>
    public class JobDriver_StoreLoadout : JobDriver
    {
        private readonly List<Thing> pending = new List<Thing>();
        private Thing current;
        private IntVec3 destCell = IntVec3.Invalid;
        private IHaulDestination destination;
        private bool retriedDestination;
        private bool displacedHaulMode;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref displacedHaulMode, "displacedHaulMode");
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil collect = Toils_General.Do(CollectLoadoutItems);
            yield return collect;
            yield return MakeStoreToil();
        }

        private void CollectLoadoutItems()
        {
            pending.Clear();

            // Explicit queue: used by the equip job to haul displaced gear away.
            if (job.targetQueueA != null && job.targetQueueA.Count > 0)
            {
                displacedHaulMode = true;
                for (int i = 0; i < job.targetQueueA.Count; i++)
                {
                    Thing queued = job.targetQueueA[i].Thing;
                    if (queued != null && !queued.Destroyed && pawn.inventory.innerContainer.Contains(queued))
                    {
                        pending.Add(queued);
                    }
                }
                if (pending.Count == 0)
                {
                    EndJobWith(JobCondition.Incompletable);
                }
                return;
            }

            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            if (loadout == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            // The exact gear this loadout put on, including items whose entry was edited or
            // deleted after equipping.
            List<Thing> loadoutGear = LoadoutResolver.GetEquippedLoadoutItems(pawn, loadout);
            if (loadoutGear.Count == 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            // Apparel first (outer layers go last when dressing, first when undressing).
            List<Apparel> worn = pawn.apparel?.WornApparel;
            if (worn != null)
            {
                for (int i = worn.Count - 1; i >= 0; i--)
                {
                    Apparel apparel = worn[i];
                    if (!loadoutGear.Contains(apparel))
                    {
                        continue;
                    }

                    pawn.outfits?.forcedHandler?.SetForced(apparel, false);
                    loadout.ForgetApplied(apparel);
                    if (pawn.apparel.TryMoveToInventory(apparel))
                    {
                        pending.Add(apparel);
                    }
                    else
                    {
                        // TryMoveToInventory removes the apparel even if the add fails.
                        GenPlace.TryPlaceThing(apparel, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                        Messages.Message(
                            "CombatLoadouts_MsgItemDropped".Translate(apparel.LabelShort, pawn.LabelShort),
                            pawn, MessageTypeDefOf.NegativeEvent, false);
                    }
                }
            }

            ThingWithComps primary = pawn.equipment?.Primary;
            if (primary != null && loadoutGear.Contains(primary))
            {
                pawn.equipment.Remove(primary);
                loadout.ForgetApplied(primary);
                if (pawn.inventory.innerContainer.TryAdd(primary))
                {
                    pending.Add(primary);
                }
                else
                {
                    GenPlace.TryPlaceThing(primary, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                    Messages.Message(
                        "CombatLoadouts_MsgItemDropped".Translate(primary.LabelShort, pawn.LabelShort),
                        pawn, MessageTypeDefOf.NegativeEvent, false);
                }
            }

            if (pending.Count == 0)
            {
                EndJobWith(JobCondition.Incompletable);
            }
        }

        private Toil MakeStoreToil()
        {
            Toil toil = ToilMaker.MakeToil("CombatLoadouts_StoreItem");
            toil.defaultCompleteMode = ToilCompleteMode.Never;
            toil.initAction = BeginNextItem;
            toil.tickIntervalAction = delta => TickStore();
            return toil;
        }

        private void BeginNextItem()
        {
            retriedDestination = false;
            while (pending.Count > 0)
            {
                current = pending[0];
                pending.RemoveAt(0);

                if (current == null || current.Destroyed)
                {
                    continue;
                }
                if (!pawn.inventory.innerContainer.Contains(current))
                {
                    continue;
                }

                if (!TryAssignDestination(current))
                {
                    DropCurrent();
                    continue;
                }

                if (destCell.IsValid)
                {
                    pawn.pather.StartPath(destCell, PathEndMode.ClosestTouch);
                    return;
                }

                // Container destination (no cell to walk to): place immediately.
                PlaceCurrent();
            }

            Finish();
        }

        private void TickStore()
        {
            if (current == null)
            {
                return;
            }

            if (!pawn.pather.Moving)
            {
                if (!destCell.IsValid || pawn.Position.InHorDistOf(destCell, 1.9f))
                {
                    PlaceCurrent();
                    BeginNextItem();
                    return;
                }

                if (!retriedDestination)
                {
                    retriedDestination = true;
                    if (TryAssignDestination(current))
                    {
                        if (destCell.IsValid)
                        {
                            pawn.pather.StartPath(destCell, PathEndMode.ClosestTouch);
                            if (pawn.pather.Moving)
                            {
                                return;
                            }
                        }
                        else
                        {
                            PlaceCurrent();
                            BeginNextItem();
                            return;
                        }
                    }
                }

                pawn.pather.StopDead();
                DropCurrent();
                BeginNextItem();
            }
        }

        private bool TryAssignDestination(Thing thing)
        {
            destCell = IntVec3.Invalid;
            destination = null;

            Map map = pawn.MapHeld;
            if (map == null)
            {
                return false;
            }

            if (!StoreUtility.TryFindBestBetterStorageFor(
                    thing, pawn, map, StoragePriority.Unstored, pawn.Faction,
                    out destCell, out destination, needAccurateResult: true))
            {
                return false;
            }

            if (destCell.IsValid && !pawn.CanReach(destCell, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                destCell = IntVec3.Invalid;
                destination = null;
                return false;
            }
            return true;
        }

        private void PlaceCurrent()
        {
            Thing thing = current;
            current = null;
            if (thing == null || thing.Destroyed)
            {
                return;
            }

            if (destCell.IsValid && destCell.IsValidStorageFor(pawn.MapHeld, thing))
            {
                thing.holdingOwner?.Remove(thing);
                if (GenPlace.TryPlaceThing(thing, destCell, pawn.MapHeld, ThingPlaceMode.Direct))
                {
                    return;
                }
            }
            else if (destination is IThingHolder holder && holder.GetDirectlyHeldThings() != null)
            {
                thing.holdingOwner?.Remove(thing);
                if (holder.GetDirectlyHeldThings().TryAdd(thing))
                {
                    return;
                }
            }

            // Destination disappeared while walking; try once more, then drop.
            destination = null;
            destCell = IntVec3.Invalid;
            if (!retriedDestination && TryAssignDestination(thing) && !destCell.IsValid)
            {
                retriedDestination = true;
                if (destination is IThingHolder holder2
                    && holder2.GetDirectlyHeldThings() != null
                    && holder2.GetDirectlyHeldThings().TryAdd(thing))
                {
                    return;
                }
            }

            DropThing(thing);
        }

        private void DropCurrent()
        {
            Thing thing = current;
            current = null;
            if (thing != null)
            {
                DropThing(thing);
            }
        }

        private void DropThing(Thing thing)
        {
            if (thing == null || thing.Destroyed)
            {
                return;
            }
            thing.holdingOwner?.Remove(thing);
            GenPlace.TryPlaceThing(thing, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
            Messages.Message(
                "CombatLoadouts_MsgItemDropped".Translate(thing.LabelShort, pawn.LabelShort),
                pawn, MessageTypeDefOf.NegativeEvent, false);
        }

        private void Finish()
        {
            current = null;
            if (!displacedHaulMode)
            {
                QueueRestoreJob();
            }
            ReadyForNextToil();
        }

        /// <summary>
        /// After a real unequip, fetch and put back on whatever the loadout displaced
        /// (the pawn's own clothes and weapon), so it ends up dressed as it was before.
        /// </summary>
        private void QueueRestoreJob()
        {
            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            List<Thing> restore = loadout?.TakeRestorableGear(pawn);
            if (restore == null || restore.Count == 0)
            {
                return;
            }

            Job job = JobMaker.MakeJob(CombatLoadoutsDefOf.CombatLoadouts_Equip);
            job.playerForced = true;
            job.targetQueueA = new List<LocalTargetInfo>();
            for (int i = 0; i < restore.Count; i++)
            {
                job.targetQueueA.Add(restore[i]);
            }
            pawn.jobs.jobQueue.EnqueueLast(job, JobTag.Misc);
        }
    }
}
