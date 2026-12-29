using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    public enum LoadoutSlot
    {
        Weapon,
        Apparel,
        Ammo
    }

    /// <summary>
    /// One line of a loadout. Stores the def only: any instance of that def can satisfy it.
    /// </summary>
    public class LoadoutEntry : IExposable
    {
        public ThingDef def;
        public LoadoutSlot slot = LoadoutSlot.Apparel;

        // Rounds for ammo entries; total carried/equipped copies for CE throwable weapons.
        // Always 1 for ordinary weapons and apparel.
        public int count = 1;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref slot, "slot", LoadoutSlot.Apparel);
            Scribe_Values.Look(ref count, "count", 1);
        }

        public LoadoutEntry Copy()
        {
            return new LoadoutEntry
            {
                def = def,
                slot = slot,
                count = count
            };
        }

        public override string ToString()
        {
            return (def?.defName ?? "<null>") + ":" + slot;
        }
    }

    public class PawnLoadout : IExposable
    {
        public Pawn pawn;
        public string name;
        public List<LoadoutEntry> entries = new List<LoadoutEntry>();

        /// <summary>
        /// Gear that the loadout displaced from the pawn (work clothes, old weapon).
        /// References are kept so the exact items can be put back on after unequipping.
        /// </summary>
        public List<Thing> displacedGear = new List<Thing>();

        /// <summary>
        /// The exact items this loadout put on the pawn. Used so unequip still removes gear
        /// whose entry was edited or deleted after it was equipped.
        /// </summary>
        public List<Thing> appliedGear = new List<Thing>();

        // Combat Extended bridge state: the generated CE loadout assigned to this pawn while the
        // combat loadout is equipped, and the CE loadout that was assigned before (to restore).
        // Zero means none. When CE is absent these are always zero.
        public int ceManagedLoadoutId;
        public int cePreviousLoadoutId;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref name, "name");
            Scribe_Collections.Look(ref entries, "entries", LookMode.Deep);
            Scribe_Collections.Look(ref displacedGear, "displacedGear", LookMode.Reference);
            Scribe_Collections.Look(ref appliedGear, "appliedGear", LookMode.Reference);
            Scribe_Values.Look(ref ceManagedLoadoutId, "ceManagedLoadoutId", 0);
            Scribe_Values.Look(ref cePreviousLoadoutId, "cePreviousLoadoutId", 0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (entries == null)
                {
                    entries = new List<LoadoutEntry>();
                }
                if (displacedGear == null)
                {
                    displacedGear = new List<Thing>();
                }
                if (appliedGear == null)
                {
                    appliedGear = new List<Thing>();
                }
                displacedGear.RemoveAll(t => t == null || t.Destroyed);
                appliedGear.RemoveAll(t => t == null || t.Destroyed);
            }
        }

        public LoadoutEntry Find(ThingDef thingDef)
        {
            if (entries == null || thingDef == null)
            {
                return null;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i]?.def == thingDef)
                {
                    return entries[i];
                }
            }
            return null;
        }

        /// <summary>
        /// Adds the def if absent, removes it if present. Adding an item that conflicts with an
        /// existing one (same wearable slot, or a second weapon) replaces the old entry, so a
        /// loadout never holds two helmets, two pairs of pants, two weapons, and so on.
        /// Returns true when the def was added.
        /// </summary>
        public bool Toggle(ThingDef thingDef, LoadoutSlot slot, Pawn owner)
        {
            if (thingDef == null)
            {
                return false;
            }
            if (entries == null)
            {
                entries = new List<LoadoutEntry>();
            }

            LoadoutEntry existing = Find(thingDef);
            if (existing != null)
            {
                entries.Remove(existing);
                return false;
            }

            RemoveConflicting(thingDef, slot, owner);

            entries.Add(new LoadoutEntry
            {
                def = thingDef,
                slot = slot
            });
            return true;
        }

        private void RemoveConflicting(ThingDef thingDef, LoadoutSlot slot, Pawn owner)
        {
            // Several ammunition types can coexist in one loadout; only apparel and weapons
            // replace conflicting entries.
            if (slot == LoadoutSlot.Ammo)
            {
                return;
            }

            BodyDef body = owner?.RaceProps?.body ?? BodyDefOf.Human;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                LoadoutEntry other = entries[i];
                if (other?.def == null || other.slot != slot)
                {
                    continue;
                }
                if (slot == LoadoutSlot.Weapon
                    || !ApparelUtility.CanWearTogether(thingDef, other.def, body))
                {
                    entries.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Drops duplicate/conflicting entries left by older saves or presets: one weapon, and
        /// apparel that can all be worn together.
        /// </summary>
        public void Sanitize(Pawn owner)
        {
            if (entries == null)
            {
                return;
            }

            BodyDef body = owner?.RaceProps?.body ?? BodyDefOf.Human;
            List<LoadoutEntry> kept = new List<LoadoutEntry>();
            bool weaponKept = false;

            for (int i = 0; i < entries.Count; i++)
            {
                LoadoutEntry entry = entries[i];
                if (entry?.def == null)
                {
                    continue;
                }

                // Older entries could classify CE throwable weapons (grenades, javelins) as ammo;
                // move them to their real slot with the default throwable count of 1.
                if (entry.slot == LoadoutSlot.Ammo && entry.def.IsWeapon)
                {
                    entry.slot = LoadoutSlot.Weapon;
                    entry.count = 1;
                }
                else if (entry.slot == LoadoutSlot.Ammo && entry.def.IsApparel)
                {
                    entry.slot = LoadoutSlot.Apparel;
                    entry.count = 1;
                }

                if (entry.slot == LoadoutSlot.Ammo
                    || (entry.slot == LoadoutSlot.Weapon && CECompat.IsThrowableWeaponDef(entry.def)))
                {
                    entry.count = System.Math.Max(1, System.Math.Min(9999, entry.count));
                }
                else
                {
                    entry.count = 1;
                }

                if (entry.slot == LoadoutSlot.Weapon)
                {
                    if (weaponKept)
                    {
                        continue;
                    }
                    weaponKept = true;
                    kept.Add(entry);
                    continue;
                }

                if (entry.slot == LoadoutSlot.Apparel)
                {
                    bool conflicts = false;
                    for (int j = 0; j < kept.Count; j++)
                    {
                        if (kept[j].slot == LoadoutSlot.Apparel
                            && !ApparelUtility.CanWearTogether(entry.def, kept[j].def, body))
                        {
                            conflicts = true;
                            break;
                        }
                    }
                    if (conflicts)
                    {
                        continue;
                    }
                }

                kept.Add(entry);
            }

            entries = kept;
        }

        public bool Remove(ThingDef thingDef)
        {
            LoadoutEntry existing = Find(thingDef);
            if (existing == null)
            {
                return false;
            }
            entries.Remove(existing);
            return true;
        }

        public void CopyEntriesFrom(List<LoadoutEntry> source)
        {
            entries = new List<LoadoutEntry>();
            if (source == null)
            {
                return;
            }
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i]?.def != null)
                {
                    entries.Add(source[i].Copy());
                }
            }
        }

        public bool HasAnyItems => entries != null && entries.Count > 0;

        /// <summary>True when CE would have something to manage: a weapon or ammo entry.</summary>
        public bool HasWeaponOrAmmoEntries()
        {
            if (entries == null)
            {
                return false;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                LoadoutEntry entry = entries[i];
                if (entry?.def != null && (entry.slot == LoadoutSlot.Weapon || entry.slot == LoadoutSlot.Ammo))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Remembers a piece of gear the loadout displaced, for restoring later.</summary>
        public void RememberDisplaced(Thing thing)
        {
            if (thing == null || thing.Destroyed)
            {
                return;
            }
            if (displacedGear == null)
            {
                displacedGear = new List<Thing>();
            }
            if (!displacedGear.Contains(thing))
            {
                displacedGear.Add(thing);
            }
        }

        /// <summary>Forgets a displaced item (used when it is put back on). True if it was remembered.</summary>
        public bool ForgetDisplaced(Thing thing)
        {
            if (thing == null || displacedGear == null)
            {
                return false;
            }
            return displacedGear.Remove(thing);
        }

        /// <summary>Records an item the loadout itself put on the pawn.</summary>
        public void RememberApplied(Thing thing)
        {
            if (thing == null || thing.Destroyed)
            {
                return;
            }
            if (appliedGear == null)
            {
                appliedGear = new List<Thing>();
            }
            if (!appliedGear.Contains(thing))
            {
                appliedGear.Add(thing);
            }
        }

        /// <summary>Forgets an applied item that is no longer part of the pawn's loadout gear.</summary>
        public bool ForgetApplied(Thing thing)
        {
            if (thing == null || appliedGear == null)
            {
                return false;
            }
            return appliedGear.Remove(thing);
        }

        /// <summary>
        /// Displaced items that can be fetched and put back on right now: spawned, reachable,
        /// not forbidden and not already worn. Destroyed or already-worn entries are pruned.
        /// </summary>
        public List<Thing> TakeRestorableGear(Pawn owner)
        {
            List<Thing> result = new List<Thing>();
            if (displacedGear == null || owner?.Map == null)
            {
                return result;
            }

            for (int i = displacedGear.Count - 1; i >= 0; i--)
            {
                Thing thing = displacedGear[i];
                if (thing == null || thing.Destroyed)
                {
                    displacedGear.RemoveAt(i);
                    continue;
                }
                if (thing is Apparel apparel && apparel.Wearer == owner)
                {
                    displacedGear.RemoveAt(i);
                    continue;
                }
                if (thing is ThingWithComps equipment && owner.equipment?.Primary == equipment)
                {
                    displacedGear.RemoveAt(i);
                    continue;
                }

                bool inInventory = thing.ParentHolder is Pawn_InventoryTracker inventory
                    && inventory.pawn == owner;

                if (!inInventory)
                {
                    if (!thing.Spawned || thing.Map != owner.Map)
                    {
                        continue;
                    }
                    if (thing.IsForbidden(owner))
                    {
                        continue;
                    }
                    if (!owner.CanReach(thing, PathEndMode.ClosestTouch, Danger.Deadly))
                    {
                        continue;
                    }
                }

                result.Add(thing);
            }
            return result;
        }
    }

    public class LoadoutPreset : IExposable
    {
        public string name;
        public List<LoadoutEntry> entries = new List<LoadoutEntry>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref name, "name");
            Scribe_Collections.Look(ref entries, "entries", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && entries == null)
            {
                entries = new List<LoadoutEntry>();
            }
        }
    }
}
