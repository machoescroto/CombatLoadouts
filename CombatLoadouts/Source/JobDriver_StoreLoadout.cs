using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    /// <summary>
    /// Removes the loadout gear the pawn is wearing/carrying, walks it to storage, puts it away,
    /// and finally puts the gear the loadout displaced back on. PawnGizmos.OrderStore cancels
    /// before anything is removed when an item has no destination; mid-job failures fall back to
    /// dropping with a message. Also resets the pawn's CE loadout to CE's default at the start.
    /// </summary>
    public class JobDriver_StoreLoadout : JobDriver
    {
        private List<Thing> pending = new List<Thing>();
        private Thing current;
        private IntVec3 destCell = IntVec3.Invalid;
        private IHaulDestination destination;
        private bool retriedDestination;
        private bool displacedHaulMode;

        private List<Thing> restoreQueue = new List<Thing>();
        private int restoreIndex;
        private Thing restoreTarget;
        private bool restorePhase;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref displacedHaulMode, "displacedHaulMode");
            Scribe_Values.Look(ref retriedDestination, "retriedDestination");
            Scribe_Values.Look(ref restorePhase, "restorePhase");
            Scribe_Values.Look(ref restoreIndex, "restoreIndex");
            Scribe_Collections.Look(ref pending, "pending", LookMode.Reference);
            Scribe_Collections.Look(ref restoreQueue, "restoreQueue", LookMode.Reference);
            Scribe_References.Look(ref current, "current");
            Scribe_References.Look(ref restoreTarget, "restoreTarget");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (pending == null)
                {
                    pending = new List<Thing>();
                }
                if (restoreQueue == null)
                {
                    restoreQueue = new List<Thing>();
                }
                pending.RemoveAll(t => t == null || t.Destroyed);
                restoreQueue.RemoveAll(t => t == null || t.Destroyed);
            }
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

            // Stop CE from managing this pawn's ammo before stripping the combat kit.
            CECompat.RestoreOnUnequip(pawn, loadout);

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

            // Gear already taken off by an earlier (interrupted) unequip: finish storing it.
            for (int i = 0; i < loadoutGear.Count; i++)
            {
                Thing held = loadoutGear[i];
                if (held != null && !held.Destroyed
                    && pawn.inventory.innerContainer.Contains(held)
                    && !pending.Contains(held))
                {
                    loadout.ForgetApplied(held);
                    pending.Add(held);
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

            BeginRestoreOrFinish();
        }

        private void TickStore()
        {
            if (restoreTarget != null)
            {
                TickRestore();
                return;
            }

            if (current == null)
            {
                return;
            }

            // After a reload the destination is not scribed: recompute it.
            if (!destCell.IsValid && destination == null)
            {
                if (!TryAssignDestination(current))
                {
                    DropCurrent();
                    BeginNextItem();
                    return;
                }
                if (destCell.IsValid)
                {
                    pawn.pather.StartPath(destCell, PathEndMode.ClosestTouch);
                    return;
                }
                PlaceCurrent();
                BeginNextItem();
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

        private void TickRestore()
        {
            if (restoreTarget == null)
            {
                return;
            }
            if (restoreTarget.Destroyed)
            {
                restoreTarget = null;
                NextRestoreTarget();
                return;
            }
            if (!restoreTarget.Spawned)
            {
                // Picked up while walking: put it on directly.
                ApplyRestore();
                NextRestoreTarget();
                return;
            }
            if (pawn.pather.Moving)
            {
                return;
            }

            if (pawn.Position.InHorDistOf(restoreTarget.PositionHeld, 1.9f))
            {
                pawn.pather.StopDead();
                ApplyRestore();
            }
            else
            {
                pawn.pather.StopDead();
                if (!pawn.CanReach(restoreTarget, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    restoreTarget = null;
                }
                else
                {
                    pawn.pather.StartPath(restoreTarget.PositionHeld, PathEndMode.ClosestTouch);
                    if (pawn.pather.Moving)
                    {
                        return;
                    }
                    restoreTarget = null;
                }
            }
            NextRestoreTarget();
        }

        private void BeginRestoreOrFinish()
        {
            if (displacedHaulMode)
            {
                Finish();
                return;
            }

            if (!restorePhase)
            {
                restorePhase = true;
                restoreQueue.Clear();
                PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
                List<Thing> restorable = loadout?.TakeRestorableGear(pawn);
                if (restorable != null)
                {
                    restoreQueue.AddRange(restorable);
                }
                restoreIndex = 0;
            }

            NextRestoreTarget();
        }

        private void NextRestoreTarget()
        {
            while (restoreIndex < restoreQueue.Count)
            {
                Thing thing = restoreQueue[restoreIndex++];
                if (thing == null || thing.Destroyed)
                {
                    continue;
                }
                if (thing is Apparel alreadyWorn && alreadyWorn.Wearer == pawn)
                {
                    continue;
                }
                if (pawn.equipment?.Primary == thing)
                {
                    continue;
                }

                restoreTarget = thing;

                if (thing.ParentHolder is Pawn_InventoryTracker inventory && inventory.pawn == pawn)
                {
                    ApplyRestore();
                    continue;
                }
                if (thing.Spawned && thing.Map == pawn.MapHeld)
                {
                    pawn.pather.StartPath(thing.PositionHeld, PathEndMode.ClosestTouch);
                    return;
                }

                // Inside another container or on another map: leave it for next time.
                restoreTarget = null;
            }

            Finish();
        }

        private void ApplyRestore()
        {
            Thing thing = restoreTarget;
            restoreTarget = null;
            if (thing == null || thing.Destroyed)
            {
                return;
            }

            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            if (thing is Apparel apparel)
            {
                GearUtility.WearApparel(pawn, apparel, loadout, force: false);
            }
            else if (thing is ThingWithComps equipment && thing.def.IsWeapon)
            {
                GearUtility.EquipWeapon(pawn, equipment, loadout);
            }
            else
            {
                loadout?.ForgetDisplaced(thing);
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
            restoreTarget = null;
            ReadyForNextToil();
        }
    }
}
