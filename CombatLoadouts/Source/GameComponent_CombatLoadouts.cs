using System.Collections.Generic;
using Verse;

namespace CombatLoadouts
{
    /// <summary>
    /// Savegame storage for per-pawn loadouts and reusable presets.
    /// Game components are instantiated automatically by Verse.Game.
    /// </summary>
    public class GameComponent_CombatLoadouts : GameComponent
    {
        private List<PawnLoadout> loadouts = new List<PawnLoadout>();
        private List<LoadoutPreset> presets = new List<LoadoutPreset>();

        // Rebuilt from the list after loading; not scribed.
        private Dictionary<Pawn, PawnLoadout> lookup;

        public GameComponent_CombatLoadouts(Game game)
        {
        }

        public static GameComponent_CombatLoadouts Instance
        {
            get
            {
                if (Current.Game == null)
                {
                    return null;
                }
                return Current.Game.GetComponent<GameComponent_CombatLoadouts>();
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref loadouts, "loadouts", LookMode.Deep);
            Scribe_Collections.Look(ref presets, "presets", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (loadouts == null)
                {
                    loadouts = new List<PawnLoadout>();
                }
                if (presets == null)
                {
                    presets = new List<LoadoutPreset>();
                }
                RebuildLookup();
            }
        }

        public override void FinalizeInit()
        {
            RebuildLookup();
        }

        public override void StartedNewGame()
        {
            RebuildLookup();
        }

        public override void LoadedGame()
        {
            RebuildLookup();
            if (loadouts != null)
            {
                for (int i = 0; i < loadouts.Count; i++)
                {
                    PawnLoadout loadout = loadouts[i];
                    if (loadout?.pawn != null)
                    {
                        CECompat.ReconcileAfterLoad(loadout.pawn, loadout);
                    }
                }
            }
        }

        private void RebuildLookup()
        {
            if (loadouts == null)
            {
                loadouts = new List<PawnLoadout>();
            }

            lookup = new Dictionary<Pawn, PawnLoadout>();
            for (int i = loadouts.Count - 1; i >= 0; i--)
            {
                PawnLoadout loadout = loadouts[i];
                if (loadout?.pawn == null)
                {
                    loadouts.RemoveAt(i);
                    continue;
                }
                lookup[loadout.pawn] = loadout;
            }
        }

        private void EnsureLookup()
        {
            if (lookup == null)
            {
                RebuildLookup();
            }
        }

        public PawnLoadout GetLoadout(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }
            EnsureLookup();
            lookup.TryGetValue(pawn, out PawnLoadout loadout);
            return loadout;
        }

        public PawnLoadout GetOrCreateLoadout(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }
            PawnLoadout existing = GetLoadout(pawn);
            if (existing != null)
            {
                return existing;
            }

            existing = new PawnLoadout { pawn = pawn };
            loadouts.Add(existing);
            lookup[pawn] = existing;
            return existing;
        }

        public void RemoveLoadout(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }
            EnsureLookup();
            if (lookup.TryGetValue(pawn, out PawnLoadout loadout))
            {
                loadouts.Remove(loadout);
                lookup.Remove(pawn);
            }
        }

        public List<LoadoutPreset> AllPresets
        {
            get
            {
                if (presets == null)
                {
                    presets = new List<LoadoutPreset>();
                }
                return presets;
            }
        }

        public void SavePreset(string name, PawnLoadout loadout)
        {
            if (loadout == null || !loadout.HasAnyItems)
            {
                return;
            }
            if (name.NullOrEmpty())
            {
                name = GetNextLoadoutName();
            }

            LoadoutPreset preset = new LoadoutPreset { name = name.Trim() };
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                if (loadout.entries[i]?.def != null)
                {
                    preset.entries.Add(loadout.entries[i].Copy());
                }
            }

            // Replace a same-named preset instead of accumulating duplicates.
            for (int i = AllPresets.Count - 1; i >= 0; i--)
            {
                if (AllPresets[i].name == preset.name)
                {
                    AllPresets.RemoveAt(i);
                }
            }
            AllPresets.Add(preset);

            // The pawn's loadout now carries the name the player just saved it under.
            loadout.name = preset.name;
        }

        public bool ApplyPreset(string name, PawnLoadout loadout)
        {
            if (loadout == null)
            {
                return false;
            }
            for (int i = 0; i < AllPresets.Count; i++)
            {
                if (AllPresets[i].name == name)
                {
                    loadout.CopyEntriesFrom(AllPresets[i].entries);
                    loadout.Sanitize(loadout.pawn);
                    loadout.name = AllPresets[i].name;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A free "Loadout N" name, skipping names already used by presets or other pawns.
        /// </summary>
        public string GetNextLoadoutName()
        {
            HashSet<string> used = new HashSet<string>();
            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (!presets[i].name.NullOrEmpty())
                    {
                        used.Add(presets[i].name);
                    }
                }
            }
            if (loadouts != null)
            {
                for (int i = 0; i < loadouts.Count; i++)
                {
                    if (!loadouts[i].name.NullOrEmpty())
                    {
                        used.Add(loadouts[i].name);
                    }
                }
            }

            int index = 1;
            while (used.Contains("Loadout " + index))
            {
                index++;
            }
            return "Loadout " + index;
        }

        /// <summary>Returns the pawn's loadout name, assigning a default one on first use.</summary>
        public string EnsureLoadoutName(PawnLoadout loadout)
        {
            if (loadout == null)
            {
                return "";
            }
            if (loadout.name.NullOrEmpty())
            {
                loadout.name = GetNextLoadoutName();
            }
            return loadout.name;
        }

        public void DeletePreset(string name)
        {
            for (int i = AllPresets.Count - 1; i >= 0; i--)
            {
                if (AllPresets[i].name == name)
                {
                    AllPresets.RemoveAt(i);
                }
            }
        }

        public bool HasPreset(string name)
        {
            if (name.NullOrEmpty())
            {
                return false;
            }
            for (int i = 0; i < AllPresets.Count; i++)
            {
                if (AllPresets[i].name == name.Trim())
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Stores the loadout under its current name only when no preset with that name exists
        /// yet. Used as a safety net so a named colony loadout is never lost just because the
        /// player never pressed Save.
        /// </summary>
        public void SavePresetIfMissing(string name, PawnLoadout loadout)
        {
            if (loadout == null || !loadout.HasAnyItems)
            {
                return;
            }
            if (name.NullOrEmpty())
            {
                name = GetNextLoadoutName();
            }
            if (HasPreset(name))
            {
                return;
            }
            SavePreset(name, loadout);
        }
    }
}
