using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace CombatLoadouts
{
    /// <summary>
    /// Fetches and equips every item in job.targetQueueA, in order.
    /// Displaced apparel and weapons are moved into the pawn's inventory instead of being
    /// dropped, so they can be hauled away afterwards.
    /// </summary>
    public class JobDriver_EquipLoadout : JobDriver
    {
        private const int WeaponEquipTicks = 60;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (job.targetQueueA == null)
            {
                return false;
            }

            for (int i = 0; i < job.targetQueueA.Count; i++)
            {
                LocalTargetInfo target = job.targetQueueA[i];
                if (target.HasThing && !pawn.Reserve(target.Thing, job, 1, -1, null, errorOnFailed))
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

                Apparel apparel = thing as Apparel;
                bool isWeapon = thing is ThingWithComps && thing.def.IsWeapon;
                if (apparel == null && !isWeapon)
                {
                    continue;
                }

                IntVec3 cell = thing.PositionHeld;

                yield return Toils_Goto.GotoCell(cell, PathEndMode.ClosestTouch)
                    .FailOn(t => thing.Destroyed || !thing.Spawned || thing.IsForbidden(pawn));

                Toil delay = ToilMaker.MakeToil("CombatLoadouts_EquipDelay");
                delay.defaultCompleteMode = ToilCompleteMode.Delay;
                delay.defaultDuration = apparel != null
                    ? (int)(apparel.GetStatValue(StatDefOf.EquipDelay) * 60f)
                    : WeaponEquipTicks;
                yield return delay;

                Toil apply = Toils_General.Do(() =>
                {
                    if (thing.Destroyed)
                    {
                        return;
                    }
                    if (apparel != null)
                    {
                        WearApparel(apparel);
                    }
                    else
                    {
                        EquipWeapon((ThingWithComps)thing);
                    }
                });
                yield return apply;
            }

            // Whatever was displaced is now in the pawn's inventory: queue a store job for it.
            yield return Toils_General.Do(QueueDisplacedHaul);
        }

        private void QueueDisplacedHaul()
        {
            List<Thing> displaced = new List<Thing>();
            ThingOwner inventory = pawn.inventory?.innerContainer;
            if (inventory == null)
            {
                return;
            }

            for (int i = 0; i < inventory.Count; i++)
            {
                Thing thing = inventory[i];
                if (thing != null && (thing.def.IsApparel || thing.def.IsWeapon))
                {
                    displaced.Add(thing);
                }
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
            if (apparel == null || apparel.Destroyed)
            {
                return;
            }

            PawnLoadout loadout = CurrentLoadout;

            // Move conflicting apparel out of the way ourselves, so it does not hit the ground.
            List<Apparel> worn = pawn.apparel.WornApparel;
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                Apparel current = worn[i];
                if (current == apparel)
                {
                    continue;
                }
                if (ApparelUtility.CanWearTogether(apparel.def, current.def, pawn.RaceProps.body))
                {
                    continue;
                }

                // Remember what we take off, so unequipping can put it back on.
                loadout?.RememberDisplaced(current);
                loadout?.ForgetApplied(current);

                if (!pawn.apparel.TryMoveToInventory(current))
                {
                    // TryMoveToInventory removes the apparel even when the add fails, so make
                    // sure it always lands somewhere.
                    if (!current.Spawned)
                    {
                        GenPlace.TryPlaceThing(current, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                    }
                }
            }

            pawn.apparel.Wear(apparel, dropReplacedApparel: false);

            // Gear put back on after an unequip is not forced: the pawn's apparel policy keeps
            // managing it as before the loadout existed.
            bool restored = loadout != null && loadout.ForgetDisplaced(apparel);
            if (!restored)
            {
                pawn.outfits?.forcedHandler?.SetForced(apparel, true);
                loadout?.RememberApplied(apparel);
            }
        }

        private void EquipWeapon(ThingWithComps weapon)
        {
            if (weapon == null || weapon.Destroyed)
            {
                return;
            }

            PawnLoadout loadout = CurrentLoadout;
            ThingWithComps oldWeapon = pawn.equipment.Primary;
            if (oldWeapon != null && oldWeapon != weapon)
            {
                loadout?.RememberDisplaced(oldWeapon);
                loadout?.ForgetApplied(oldWeapon);
                pawn.equipment.Remove(oldWeapon);
                if (!pawn.inventory.innerContainer.TryAdd(oldWeapon))
                {
                    GenPlace.TryPlaceThing(oldWeapon, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                }
            }

            if (weapon.Spawned)
            {
                weapon.DeSpawn();
            }
            else if (weapon.ParentHolder is ThingOwner owner)
            {
                owner.Remove(weapon);
            }

            pawn.equipment.MakeRoomFor(weapon);
            pawn.equipment.AddEquipment(weapon);
            bool restored = loadout != null && loadout.ForgetDisplaced(weapon);
            if (!restored)
            {
                loadout?.RememberApplied(weapon);
            }
            weapon.def.soundInteract?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
        }
    }
}
