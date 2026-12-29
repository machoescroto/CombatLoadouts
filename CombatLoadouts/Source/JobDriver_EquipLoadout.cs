using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    /// <summary>
    /// Fetches and equips every item in job.targetQueueA, in order. Ammo entries carry their
    /// requested round count in job.countQueue and are split off into the pawn's inventory.
    /// Stackable throwable weapons equip one copy and carry the rest of the requested count in
    /// the inventory. Displaced apparel and weapons are moved into the pawn's inventory instead
    /// of being dropped, so they can be hauled away afterwards.
    /// </summary>
    public class JobDriver_EquipLoadout : JobDriver
    {
        private const int WeaponEquipTicks = 60;
        private const int AmmoPickupTicks = 30;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (job.targetQueueA == null)
            {
                return false;
            }

            // Items inside a deep container cannot be reserved themselves: reserve the container.
            HashSet<Thing> reserved = new HashSet<Thing>();
            for (int i = 0; i < job.targetQueueA.Count; i++)
            {
                Thing thing = job.targetQueueA[i].Thing;
                if (thing == null)
                {
                    continue;
                }
                if (thing.ParentHolder is Pawn_InventoryTracker ownInventory && ownInventory.pawn == pawn)
                {
                    continue;
                }

                Thing reserveTarget = ContainerUtility.GetPlayerContainer(thing) ?? thing;
                if (!reserved.Add(reserveTarget))
                {
                    continue;
                }
                if (!pawn.Reserve(reserveTarget, job, 1, -1, null, errorOnFailed))
                {
                    return false;
                }
            }
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            if (job.targetQueueA == null)
            {
                yield break;
            }

            for (int i = 0; i < job.targetQueueA.Count; i++)
            {
                Thing thing = job.targetQueueA[i].Thing;
                if (thing == null)
                {
                    continue;
                }
                int wantCount = job.countQueue != null && i < job.countQueue.Count ? job.countQueue[i] : 1;

                Apparel apparel = thing as Apparel;
                bool isWeapon = thing is ThingWithComps && thing.def.IsWeapon;
                bool isAmmo = CECompat.IsAmmo(thing);
                if (apparel == null && !isWeapon && !isAmmo)
                {
                    continue;
                }

                bool inOwnInventory = thing.ParentHolder is Pawn_InventoryTracker ownInventory
                    && ownInventory.pawn == pawn;

                // Deep container contents: walk to the building, then take the item out.
                Thing container = ContainerUtility.GetPlayerContainer(thing);
                if (!inOwnInventory)
                {
                    IntVec3 cell = container != null
                        ? (container.InteractionCell.IsValid ? container.InteractionCell : container.PositionHeld)
                        : thing.PositionHeld;

                    Toil go = Toils_Goto.GotoCell(cell, PathEndMode.ClosestTouch)
                        .FailOn(t => thing.Destroyed)
                        .FailOn(t => !thing.Spawned && ContainerUtility.GetPlayerContainer(thing) == null);
                    if (container != null)
                    {
                        go.FailOn(t => container.Destroyed || !container.Spawned);
                    }
                    yield return go;
                }

                Toil delay = ToilMaker.MakeToil("CombatLoadouts_EquipDelay");
                delay.defaultCompleteMode = ToilCompleteMode.Delay;
                delay.defaultDuration = apparel != null
                    ? (int)(apparel.GetStatValue(StatDefOf.EquipDelay) * 60f)
                    : (isWeapon ? WeaponEquipTicks : AmmoPickupTicks);
                yield return delay;

                Toil apply = Toils_General.Do(() =>
                {
                    if (thing.Destroyed)
                    {
                        return;
                    }

                    if (inOwnInventory)
                    {
                        if (!pawn.inventory.innerContainer.Contains(thing))
                        {
                            EndJobWith(JobCondition.Errored);
                            return;
                        }
                    }
                    else
                    {
                        // Moved or taken while we were walking: do not equip it from a distance.
                        if (container != null && !thing.Spawned
                            && ContainerUtility.GetPlayerContainer(thing) != container)
                        {
                            EndJobWith(JobCondition.Errored);
                            return;
                        }
                        if (thing.Spawned && !pawn.Position.InHorDistOf(thing.PositionHeld, 2.5f))
                        {
                            EndJobWith(JobCondition.Errored);
                            return;
                        }
                    }

                    if (isAmmo)
                    {
                        TakeItems(thing, wantCount);
                    }
                    else if (apparel != null)
                    {
                        WearApparel(apparel);
                    }
                    else if (CECompat.IsThrowableWeaponDef(thing.def))
                    {
                        EquipThrowable((ThingWithComps)thing, wantCount);
                    }
                    else
                    {
                        EquipWeapon((ThingWithComps)thing);
                    }
                });
                yield return apply;
            }

            yield return Toils_General.Do(FinishEquip);
        }

        private void FinishEquip()
        {
            // With CE active, hand ammo management for this loadout to a generated CE loadout.
            CECompat.OnLoadoutEquipped(pawn, CurrentLoadout);

            // Whatever was displaced is now in the pawn's inventory: queue a store job for it.
            QueueDisplacedHaul();
        }

        private void TakeItems(Thing stack, int want)
        {
            if (stack == null || stack.Destroyed || want <= 0)
            {
                return;
            }
            int take = Math.Min(want, stack.stackCount);
            if (take <= 0)
            {
                EndJobWith(JobCondition.Errored);
                return;
            }

            Thing part = stack.SplitOff(take);
            if (part == null)
            {
                EndJobWith(JobCondition.Errored);
                return;
            }

            if (pawn.inventory.innerContainer.TryAdd(part))
            {
                CurrentLoadout?.RememberApplied(part);
            }
            else
            {
                GenPlace.TryPlaceThing(part, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                Messages.Message(
                    "CombatLoadouts_MsgAmmoNotTaken".Translate(part.LabelShort, pawn.LabelShort),
                    pawn, MessageTypeDefOf.NegativeEvent, false);
            }
        }

        /// <summary>
        /// Equips one throwable and carries the rest of the requested count in the inventory.
        /// Subsequent targets for the same def then only add to the carried stack.
        /// </summary>
        private void EquipThrowable(ThingWithComps thing, int wantCount)
        {
            if (thing == null || thing.Destroyed || wantCount <= 0)
            {
                return;
            }
            int take = Math.Min(wantCount, thing.stackCount);
            if (take <= 0)
            {
                EndJobWith(JobCondition.Errored);
                return;
            }

            ThingWithComps primary = pawn.equipment?.Primary;
            bool primaryMatches = primary != null && primary.def == thing.def;
            if (!primaryMatches)
            {
                GearUtility.EquipWeapon(pawn, thing, CurrentLoadout);
                take -= 1;
            }

            if (take > 0 && !thing.Destroyed)
            {
                TakeItems(thing, take);
            }
        }

        private void QueueDisplacedHaul()
        {
            // A drafted pawn should stay at its post, not walk off to a stockpile. The gear
            // stays in the inventory and the unequip job puts it back on later.
            if (pawn.Drafted)
            {
                return;
            }

            List<Thing> displaced = new List<Thing>();
            ThingOwner inventory = pawn.inventory?.innerContainer;
            PawnLoadout loadout = CurrentLoadout;
            if (inventory == null || loadout?.displacedGear == null)
            {
                return;
            }

            for (int i = 0; i < inventory.Count; i++)
            {
                Thing thing = inventory[i];
                if (thing == null || thing.Destroyed)
                {
                    continue;
                }
                // Only haul gear that was displaced by equipping. Spare throwables carried for
                // the loadout itself also live in the inventory and must stay there.
                if (!loadout.displacedGear.Contains(thing))
                {
                    continue;
                }
                if (loadout.appliedGear != null && loadout.appliedGear.Contains(thing))
                {
                    continue;
                }
                displaced.Add(thing);
            }
            if (displaced.Count == 0)
            {
                return;
            }

            Job store = JobMaker.MakeJob(CombatLoadoutsDefOf.CombatLoadouts_Store);
            store.playerForced = true;
            store.targetQueueA = new List<LocalTargetInfo>();
            for (int i = 0; i < displaced.Count; i++)
            {
                store.targetQueueA.Add(displaced[i]);
            }
            pawn.jobs.jobQueue.EnqueueLast(store, JobTag.Misc);
        }

        private PawnLoadout CurrentLoadout => GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);

        private void WearApparel(Apparel apparel)
        {
            GearUtility.WearApparel(pawn, apparel, CurrentLoadout, force: true);
        }

        private void EquipWeapon(ThingWithComps weapon)
        {
            GearUtility.EquipWeapon(pawn, weapon, CurrentLoadout);
        }
    }
}
