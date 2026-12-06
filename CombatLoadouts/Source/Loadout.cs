using System.Collections.Generic;
using Verse;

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

        // Only meaningful for ammo entries (CE bridge, currently inert).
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
        public List<LoadoutEntry> entries = new List<LoadoutEntry>();

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Collections.Look(ref entries, "entries", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && entries == null)
            {
                entries = new List<LoadoutEntry>();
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

        /// <summary>Adds the def if absent, removes it if present. Returns true when it was added.</summary>
        public bool Toggle(ThingDef thingDef, LoadoutSlot slot)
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

            entries.Add(new LoadoutEntry
            {
                def = thingDef,
                slot = slot
            });
            return true;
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
