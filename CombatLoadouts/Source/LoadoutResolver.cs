using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    public class LoadoutTarget
    {
        public Thing thing;
        public int count;

        public LoadoutTarget(Thing thing, int count)
        {
            this.thing = thing;
            this.count = count;
        }
    }

    public static class LoadoutResolver
    {
        /// <summary>True when the pawn already wears/equips/carries enough to satisfy the entry.</summary>
        public static bool IsSatisfied(Pawn pawn, LoadoutEntry entry)
        {
            if (pawn == null || entry?.def == null)
            {
                return false;
            }

            if (entry.slot == LoadoutSlot.Apparel)
            {
                List<Apparel> worn = pawn.apparel?.WornApparel;
                if (worn != null)
                {
                    for (int i = 0; i < worn.Count; i++)
                    {
                        if (worn[i].def == entry.def)
                        {
                            return true;
                        }
                    }
                }
                return false;
            }

            if (entry.slot == LoadoutSlot.Weapon)
            {
                ThingWithComps primary = pawn.equipment?.Primary;
                if (primary == null || primary.def != entry.def)
                {
                    return false;
                }
                if (CECompat.IsThrowableWeaponDef(entry.def))
                {
                    return CountOnPawn(pawn, entry.def) >= Math.Max(1, entry.count);
                }
                return true;
            }

            if (entry.slot == LoadoutSlot.Ammo)
            {
                return CountInInventory(pawn, entry.def) >= Math.Max(1, entry.count);
            }

            return false;
        }

        public static int CountInInventory(Pawn pawn, ThingDef def)
        {
            int total = 0;
            ThingOwner inventory = pawn?.inventory?.innerContainer;
            if (inventory == null || def == null)
            {
                return total;
            }
            for (int i = 0; i < inventory.Count; i++)
            {
                Thing thing = inventory[i];
                if (thing != null && !thing.Destroyed && thing.def == def)
                {
                    total += thing.stackCount;
                }
            }
            return total;
        }

        /// <summary>Copies of a def the pawn has equipped as primary plus carried in inventory.</summary>
        public static int CountOnPawn(Pawn pawn, ThingDef def)
        {
            if (pawn == null || def == null)
            {
                return 0;
            }
            int total = CountInInventory(pawn, def);
            ThingWithComps primary = pawn.equipment?.Primary;
            if (primary != null && !primary.Destroyed && primary.def == def)
            {
                total += primary.stackCount;
            }
            return total;
        }

        /// <summary>
        /// Resolves every entry to concrete things on the map (ammo and throwables can resolve to
        /// several stacks with per-target counts; a throwable can also equip one from the pawn's
        /// inventory). Entries that are already satisfied are dropped from the list; entries with
        /// no usable instance are reported.
        /// </summary>
        public static List<LoadoutTarget> ResolveForEquip(Pawn pawn, PawnLoadout loadout, List<string> missing)
        {
            List<LoadoutTarget> result = new List<LoadoutTarget>();
            if (pawn?.Map == null || loadout?.entries == null)
            {
                return result;
            }

            // Snapshot once so containers are not rescanned for every entry.
            Dictionary<ThingDef, List<Thing>> candidates = GatherCandidates(pawn);

            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == null)
                {
                    continue;
                }
                if (IsSatisfied(pawn, entry))
                {
                    continue;
                }

                candidates.TryGetValue(entry.def, out List<Thing> instances);

                if (entry.slot == LoadoutSlot.Ammo)
                {
                    int want = Math.Max(1, entry.count) - CountInInventory(pawn, entry.def);
                    if (want > 0)
                    {
                        ResolveStacks(pawn, entry.def, want, LoadoutSlot.Ammo, instances, result, missing);
                    }
                    continue;
                }

                if (entry.slot == LoadoutSlot.Weapon && CECompat.IsThrowableWeaponDef(entry.def))
                {
                    ResolveThrowableWeapon(pawn, entry, instances, result, missing);
                    continue;
                }

                Thing best = FindBest(pawn, entry.def, entry.slot, instances, out string reason);
                if (best != null)
                {
                    result.Add(new LoadoutTarget(best, 1));
                }
                else
                {
                    missing?.Add(entry.def.label + (reason.NullOrEmpty() ? "" : " (" + reason + ")"));
                }
            }
            return result;
        }

        private static void ResolveStacks(Pawn pawn, ThingDef def, int need, LoadoutSlot slot,
            List<Thing> candidates, List<LoadoutTarget> result, List<string> missing)
        {
            string firstReason = null;
            List<KeyValuePair<Thing, float>> usable = new List<KeyValuePair<Thing, float>>();
            if (candidates != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    Thing candidate = candidates[i];
                    if (!IsUsable(pawn, candidate, slot, out string candidateReason))
                    {
                        if (firstReason == null)
                        {
                            firstReason = candidateReason;
                        }
                        continue;
                    }
                    Thing location = candidate.Spawned
                        ? candidate
                        : ContainerUtility.GetPlayerContainer(candidate);
                    if (location == null)
                    {
                        continue;
                    }
                    usable.Add(new KeyValuePair<Thing, float>(
                        candidate, pawn.Position.DistanceToSquared(location.PositionHeld)));
                }
            }
            usable.Sort((a, b) => a.Value.CompareTo(b.Value));

            int remaining = need;
            for (int i = 0; i < usable.Count && remaining > 0; i++)
            {
                Thing stack = usable[i].Key;
                if (stack == null || stack.Destroyed || stack.stackCount <= 0)
                {
                    continue;
                }
                int take = Math.Min(remaining, stack.stackCount);
                result.Add(new LoadoutTarget(stack, take));
                remaining -= take;
            }

            if (remaining > 0 && missing != null)
            {
                string reason = usable.Count == 0 && !firstReason.NullOrEmpty()
                    ? firstReason
                    : "CombatLoadouts_ReasonNotEnough".Translate();
                missing.Add(def.label + " x" + remaining + " (" + reason + ")");
            }
        }

        private static void ResolveThrowableWeapon(Pawn pawn, LoadoutEntry entry, List<Thing> candidates,
            List<LoadoutTarget> result, List<string> missing)
        {
            if (entry?.def == null)
            {
                return;
            }

            int want = Math.Max(1, entry.count);
            int have = CountOnPawn(pawn, entry.def);
            ThingWithComps primary = pawn?.equipment?.Primary;
            bool primaryMatches = primary != null && primary.def == entry.def;

            // If all copies are in the inventory, equip one straight from there instead of
            // fetching another stack from the map.
            if (!primaryMatches)
            {
                Thing inventoryStack = FindInventoryStack(pawn, entry.def);
                if (inventoryStack != null)
                {
                    result.Add(new LoadoutTarget(inventoryStack, 1));
                }
            }

            int need = want - have;
            if (need > 0)
            {
                ResolveStacks(pawn, entry.def, need, LoadoutSlot.Weapon, candidates, result, missing);
            }
        }

        private static Thing FindInventoryStack(Pawn pawn, ThingDef def)
        {
            ThingOwner inventory = pawn?.inventory?.innerContainer;
            if (inventory == null || def == null)
            {
                return null;
            }
            for (int i = 0; i < inventory.Count; i++)
            {
                Thing thing = inventory[i];
                if (thing != null && !thing.Destroyed && thing.def == def)
                {
                    return thing;
                }
            }
            return null;
        }

        /// <summary>
        /// Every apparel/weapon the pawn could consider, grouped by def: spawned things on the map
        /// plus the contents of player-owned deep containers (lockers, outfit stands, crates).
        /// </summary>
        public static Dictionary<ThingDef, List<Thing>> GatherCandidates(Pawn pawn)
        {
            Dictionary<ThingDef, List<Thing>> result = new Dictionary<ThingDef, List<Thing>>();
            Map map = pawn?.Map;
            if (map == null)
            {
                return result;
            }

            List<Thing> all = map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing thing = all[i];
                if (thing == null || thing.Destroyed || !thing.Spawned)
                {
                    continue;
                }

                if (IsCandidateDef(thing.def))
                {
                    AddCandidate(result, thing);
                }

                if (thing is Pawn || thing.Faction != Faction.OfPlayer)
                {
                    continue;
                }
                if (!(thing is IThingHolder holder))
                {
                    continue;
                }

                ThingOwner contents = holder.GetDirectlyHeldThings();
                if (contents == null)
                {
                    continue;
                }
                for (int j = 0; j < contents.Count; j++)
                {
                    Thing inner = contents[j];
                    if (inner != null && !inner.Destroyed && IsCandidateDef(inner.def))
                    {
                        AddCandidate(result, inner);
                    }
                }
            }
            return result;
        }

        private static bool IsCandidateDef(ThingDef def)
        {
            return def != null && (def.IsApparel || def.IsWeapon || CECompat.IsAmmoDef(def));
        }

        private static void AddCandidate(Dictionary<ThingDef, List<Thing>> map, Thing thing)
        {
            if (!map.TryGetValue(thing.def, out List<Thing> list))
            {
                list = new List<Thing>();
                map[thing.def] = list;
            }
            if (!list.Contains(thing))
            {
                list.Add(thing);
            }
        }

        /// <summary>Best usable instance from the supplied candidates, or null with a reason.</summary>
        public static Thing FindBest(Pawn pawn, ThingDef def, LoadoutSlot slot, List<Thing> candidates, out string reason)
        {
            reason = null;
            if (pawn?.Map == null || def == null)
            {
                return null;
            }

            Thing best = null;
            float bestDistance = float.MaxValue;
            string firstReason = null;

            if (candidates != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    Thing candidate = candidates[i];
                    if (!IsUsable(pawn, candidate, slot, out string candidateReason))
                    {
                        if (firstReason == null)
                        {
                            firstReason = candidateReason;
                        }
                        continue;
                    }

                    Thing location = candidate.Spawned
                        ? candidate
                        : ContainerUtility.GetPlayerContainer(candidate);
                    if (location == null)
                    {
                        continue;
                    }

                    float distance = pawn.Position.DistanceToSquared(location.PositionHeld);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = candidate;
                    }
                }
            }

            reason = best == null ? (firstReason ?? "CombatLoadouts_ReasonNotOnMap".Translate()) : null;
            return best;
        }

        public static bool IsUsable(Pawn pawn, Thing thing, LoadoutSlot slot, out string reason)
        {
            reason = null;
            if (thing == null || thing.Destroyed)
            {
                reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                return false;
            }

            if (!thing.Spawned)
            {
                // Deep container: validate the building instead of the item.
                Thing container = ContainerUtility.GetPlayerContainer(thing);
                if (container == null)
                {
                    reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                    return false;
                }
                if (ContainerUtility.IsLocked(container))
                {
                    reason = "CombatLoadouts_ReasonContainerLocked".Translate();
                    return false;
                }
                if (container.IsForbidden(pawn))
                {
                    reason = "CombatLoadouts_ReasonForbidden".Translate();
                    return false;
                }
                if (container.IsBurning())
                {
                    reason = "CombatLoadouts_ReasonBurning".Translate();
                    return false;
                }
                if (!pawn.CanReserve(container, 1, -1, null, false))
                {
                    reason = "CombatLoadouts_ReasonReserved".Translate();
                    return false;
                }
                if (!pawn.CanReach(container, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    reason = "CombatLoadouts_ReasonUnreachable".Translate();
                    return false;
                }
            }
            else
            {
                if (thing.Map != pawn.Map)
                {
                    reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                    return false;
                }
                if (thing.IsForbidden(pawn))
                {
                    reason = "CombatLoadouts_ReasonForbidden".Translate();
                    return false;
                }
                if (thing.IsBurning())
                {
                    reason = "CombatLoadouts_ReasonBurning".Translate();
                    return false;
                }
                if (!pawn.CanReserve(thing, 1, -1, null, false))
                {
                    reason = "CombatLoadouts_ReasonReserved".Translate();
                    return false;
                }
                if (!pawn.CanReach(thing, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    reason = "CombatLoadouts_ReasonUnreachable".Translate();
                    return false;
                }
            }

            if (slot == LoadoutSlot.Apparel)
            {
                return IsUsableApparel(pawn, thing as Apparel, out reason);
            }
            if (slot == LoadoutSlot.Weapon)
            {
                return IsUsableWeapon(pawn, thing as ThingWithComps, out reason);
            }
            if (slot == LoadoutSlot.Ammo)
            {
                if (!CECompat.IsAmmo(thing))
                {
                    reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                    return false;
                }
                return true;
            }
            return false;
        }

        private static bool IsUsableApparel(Pawn pawn, Apparel apparel, out string reason)
        {
            reason = null;
            if (apparel == null)
            {
                reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                return false;
            }
            if (apparel.Wearer != null)
            {
                reason = apparel.Wearer == pawn
                    ? null
                    : "CombatLoadouts_ReasonWornByOther".Translate(apparel.Wearer.LabelShort);
                return false;
            }
            if (!apparel.PawnCanWear(pawn, ignoreGender: true))
            {
                reason = "CombatLoadouts_ReasonCannotWear".Translate();
                return false;
            }
            if (!ApparelUtility.HasPartsToWear(pawn, apparel.def))
            {
                reason = "CombatLoadouts_ReasonCannotWear".Translate();
                return false;
            }
            if (CompBiocodable.IsBiocoded(apparel) && !CompBiocodable.IsBiocodedFor(apparel, pawn))
            {
                reason = "CombatLoadouts_ReasonBiocoded".Translate();
                return false;
            }

            if (!PassesDurabilityRule(pawn, apparel))
            {
                reason = "CombatLoadouts_ReasonPolicy".Translate();
                return false;
            }
            return true;
        }

        /// <summary>
        /// Loadout apparel only respects the apparel policy's hit-point range: the policy's def
        /// allowlist and quality range are deliberately ignored, so combat gear can be worn
        /// even when the pawn's everyday policy is work clothes only.
        /// Mirrors the hit-point half of ThingFilter.Allows(Thing).
        /// </summary>
        private static bool PassesDurabilityRule(Pawn pawn, Apparel apparel)
        {
            ThingFilter filter = pawn.outfits?.CurrentApparelPolicy?.filter;
            if (filter == null || apparel.def == null || !apparel.def.useHitPoints || apparel.MaxHitPoints <= 0)
            {
                return true;
            }

            float percent = (float)apparel.HitPoints / (float)apparel.MaxHitPoints;
            percent = GenMath.RoundedHundredth(percent);
            return filter.AllowedHitPointsPercents.IncludesEpsilon(Mathf.Clamp01(percent));
        }

        private static bool IsUsableWeapon(Pawn pawn, ThingWithComps weapon, out string reason)
        {
            reason = null;
            if (weapon == null || !weapon.def.IsWeapon)
            {
                reason = "CombatLoadouts_ReasonNotOnMap".Translate();
                return false;
            }
            if (pawn.equipment != null && pawn.equipment.Contains(weapon))
            {
                reason = null;
                return false;
            }
            if (weapon.ParentHolder is Pawn_EquipmentTracker otherEquipment
                && otherEquipment.pawn != null && otherEquipment.pawn != pawn)
            {
                reason = "CombatLoadouts_ReasonEquippedByOther".Translate(otherEquipment.pawn.LabelShort);
                return false;
            }
            if (weapon.ParentHolder is Pawn_InventoryTracker otherInventory
                && otherInventory.pawn != null && otherInventory.pawn != pawn)
            {
                reason = "CombatLoadouts_ReasonReserved".Translate();
                return false;
            }
            if (CompBiocodable.IsBiocoded(weapon) && !CompBiocodable.IsBiocodedFor(weapon, pawn))
            {
                reason = "CombatLoadouts_ReasonBiocoded".Translate();
                return false;
            }
            if (!EquipmentUtility.CanEquip(weapon, pawn, out string cantReason))
            {
                reason = cantReason.NullOrEmpty()
                    ? "CombatLoadouts_ReasonCannotWield".Translate()
                    : cantReason;
                return false;
            }
            return true;
        }

        /// <summary>Apparel and weapons currently worn/equipped that belong to the loadout.</summary>
        public static List<Thing> GetEquippedLoadoutItems(Pawn pawn, PawnLoadout loadout)
        {
            List<Thing> result = new List<Thing>();
            if (pawn == null || loadout == null)
            {
                return result;
            }

            // First, the exact items this loadout put on. This survives edits to the entries,
            // e.g. swapping the helmet def while the old helmet is still worn.
            List<Thing> applied = loadout.appliedGear;
            if (applied != null)
            {
                for (int i = applied.Count - 1; i >= 0; i--)
                {
                    Thing thing = applied[i];
                    if (thing == null || thing.Destroyed)
                    {
                        applied.RemoveAt(i);
                        continue;
                    }
                    if (!IsStillOnPawn(pawn, thing))
                    {
                        // No longer worn, equipped or carried (stored or dropped): stop tracking.
                        applied.RemoveAt(i);
                        continue;
                    }
                    if (!result.Contains(thing))
                    {
                        result.Add(thing);
                    }
                }
            }

            if (loadout.entries == null)
            {
                return result;
            }

            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == null)
                {
                    continue;
                }

                if (entry.slot == LoadoutSlot.Apparel)
                {
                    List<Apparel> worn = pawn.apparel?.WornApparel;
                    if (worn == null)
                    {
                        continue;
                    }
                    for (int j = 0; j < worn.Count; j++)
                    {
                        if (worn[j].def == entry.def && !result.Contains(worn[j]))
                        {
                            result.Add(worn[j]);
                        }
                    }
                }
                else if (entry.slot == LoadoutSlot.Weapon)
                {
                    ThingWithComps primary = pawn.equipment?.Primary;
                    if (primary != null && primary.def == entry.def && !result.Contains(primary))
                    {
                        result.Add(primary);
                    }
                }
            }

            // Ammo carried for the loadout only counts as equipped gear once something else from
            // the loadout is on the pawn (or applied ammo is tracked above); otherwise pre-existing
            // ammo in the inventory would make an unequipped loadout look equipped. The same
            // applies to spare copies carried for a throwable weapon entry.
            if (result.Count > 0)
            {
                for (int i = 0; i < loadout.entries.Count; i++)
                {
                    LoadoutEntry entry = loadout.entries[i];
                    if (entry?.def == null)
                    {
                        continue;
                    }
                    bool isAmmoEntry = entry.slot == LoadoutSlot.Ammo;
                    bool isThrowableEntry = entry.slot == LoadoutSlot.Weapon
                        && CECompat.IsThrowableWeaponDef(entry.def);
                    if (!isAmmoEntry && !isThrowableEntry)
                    {
                        continue;
                    }

                    int want = Math.Max(1, entry.count);
                    if (isThrowableEntry)
                    {
                        ThingWithComps primary = pawn.equipment?.Primary;
                        int equipped = primary != null && primary.def == entry.def ? primary.stackCount : 0;
                        want = Math.Max(0, want - equipped);
                    }
                    if (want <= 0)
                    {
                        continue;
                    }

                    int counted = 0;
                    ThingOwner inventory = pawn.inventory?.innerContainer;
                    if (inventory == null)
                    {
                        continue;
                    }
                    for (int k = 0; k < result.Count; k++)
                    {
                        Thing existing = result[k];
                        if (existing != null && existing.def == entry.def && inventory.Contains(existing))
                        {
                            counted += existing.stackCount;
                        }
                    }
                    for (int k = 0; k < inventory.Count && counted < want; k++)
                    {
                        Thing thing = inventory[k];
                        if (thing != null && !thing.Destroyed && thing.def == entry.def && !result.Contains(thing))
                        {
                            result.Add(thing);
                            counted += thing.stackCount;
                        }
                    }
                }
            }
            return result;
        }

        private static bool IsStillOnPawn(Pawn pawn, Thing thing)
        {
            if (thing is Apparel apparel && apparel.Wearer == pawn)
            {
                return true;
            }
            if (pawn.equipment != null && pawn.equipment.Contains(thing))
            {
                return true;
            }
            // Removed but not stored yet (e.g. an interrupted unequip): still considered
            // loadout gear so the job can be finished.
            return pawn.inventory != null && pawn.inventory.innerContainer.Contains(thing);
        }
    }
}
