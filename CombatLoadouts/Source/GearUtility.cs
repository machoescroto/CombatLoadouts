using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace CombatLoadouts
{
    /// <summary>Shared wear/equip logic for the equip and store job drivers.</summary>
    public static class GearUtility
    {
        /// <summary>
        /// Puts apparel on the pawn, moving conflicting pieces into the inventory and remembering
        /// them for restore. Loadout gear is forced; restored gear is not.
        /// </summary>
        public static void WearApparel(Pawn pawn, Apparel apparel, PawnLoadout loadout, bool force)
        {
            if (pawn == null || apparel == null || apparel.Destroyed)
            {
                return;
            }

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

                loadout?.RememberDisplaced(current);
                loadout?.ForgetApplied(current);

                if (!pawn.apparel.TryMoveToInventory(current) && !current.Spawned)
                {
                    // TryMoveToInventory removes the apparel even when the add fails.
                    GenPlace.TryPlaceThing(current, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
                }
            }

            // Take out a single piece: stacked apparel (modded stack limits) must not have the
            // whole stack moved into the wearer or the container.
            if (apparel.Wearer == null && apparel.stackCount > 1)
            {
                apparel = (Apparel)apparel.SplitOff(1);
            }

            // Take it out of a deep container (or any other holder) before wearing it.
            if (apparel.Wearer == null && apparel.holdingOwner != null)
            {
                apparel.holdingOwner.Remove(apparel);
            }

            pawn.apparel.Wear(apparel, dropReplacedApparel: false);

            // Gear put back on after an unequip is not forced: the apparel policy owns it again.
            bool restored = loadout != null && loadout.ForgetDisplaced(apparel);
            if (restored)
            {
                return;
            }

            if (force)
            {
                pawn.outfits?.forcedHandler?.SetForced(apparel, true);
            }
            loadout?.RememberApplied(apparel);
        }

        /// <summary>
        /// Equips a weapon, moving the old primary into the inventory and remembering it for
        /// restore.
        /// </summary>
        public static void EquipWeapon(Pawn pawn, ThingWithComps weapon, PawnLoadout loadout)
        {
            if (pawn == null || weapon == null || weapon.Destroyed)
            {
                return;
            }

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

            // Equip a single weapon: if it is stacked (modded stack limits), split one off so the
            // rest of the stack stays on the map or in the container.
            if (weapon.stackCount > 1)
            {
                weapon = (ThingWithComps)weapon.SplitOff(1);
            }

            if (weapon.Spawned)
            {
                weapon.DeSpawn();
            }
            else if (weapon.holdingOwner != null)
            {
                // Covers pawn inventories and deep containers alike.
                weapon.holdingOwner.Remove(weapon);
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
