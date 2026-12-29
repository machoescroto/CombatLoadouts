using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace CombatLoadouts
{
    /// <summary>
    /// Optional Combat Extended bridge. All CE members are accessed through reflection so the
    /// mod has no compile-time or runtime dependency on CE and loads normally without it.
    /// </summary>
    public static class CECompat
    {
        public const string PackageId = "CETeam.CombatExtended";
        private const int AdHocMags = 4;

        private static bool initialized;
        private static bool active;

        private static Type loadoutType;
        private static Type loadoutSlotType;
        private static Type loadoutManagerType;
        private static Type utilityLoadoutsType;
        private static Type ammoPropsType;
        private static Type ammoDefType;
        private static Type ammoUserType;

        private static ConstructorInfo loadoutCtor;
        private static ConstructorInfo loadoutSlotCtor;
        private static MethodInfo addSlotMethod;
        private static PropertyInfo uniqueIdProp;
        private static FieldInfo adHocField;
        private static FieldInfo adHocMagsField;
        private static FieldInfo dropUndefinedField;
        private static FieldInfo canBeDeletedField;

        private static MethodInfo addLoadoutMethod;
        private static MethodInfo removeLoadoutMethod;
        private static MethodInfo getLoadoutByIdMethod;
        private static PropertyInfo defaultLoadoutProp;
        private static MethodInfo getLoadoutMethod;
        private static MethodInfo setLoadoutMethod;

        private static FieldInfo magazineSizeField;
        private static FieldInfo ammoSetField;
        private static FieldInfo ammoTypesField;
        private static FieldInfo ammoField;
        private static PropertyInfo currentAmmoProp;
        private static PropertyInfo curMagCountProp;

        public static bool IsActive
        {
            get
            {
                EnsureInit();
                return active;
            }
        }

        private static void EnsureInit()
        {
            if (initialized)
            {
                return;
            }
            initialized = true;

            try
            {
                if (ModLister.GetActiveModWithIdentifier(PackageId, ignorePostfix: true) == null)
                {
                    return;
                }

                Assembly ceAssembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "CombatExtended");
                if (ceAssembly == null)
                {
                    ceAssembly = AppDomain.CurrentDomain.GetAssemblies()
                        .FirstOrDefault(a => a.GetType("CombatExtended.LoadoutManager", false) != null);
                }
                if (ceAssembly == null)
                {
                    return;
                }

                loadoutType = ceAssembly.GetType("CombatExtended.Loadout");
                loadoutSlotType = ceAssembly.GetType("CombatExtended.LoadoutSlot");
                loadoutManagerType = ceAssembly.GetType("CombatExtended.LoadoutManager");
                utilityLoadoutsType = ceAssembly.GetType("CombatExtended.Utility_Loadouts");
                ammoPropsType = ceAssembly.GetType("CombatExtended.CompProperties_AmmoUser");
                ammoDefType = ceAssembly.GetType("CombatExtended.AmmoDef");
                ammoUserType = ceAssembly.GetType("CombatExtended.CompAmmoUser");

                Type ammoSetType = ceAssembly.GetType("CombatExtended.AmmoSetDef");
                Type ammoLinkType = ceAssembly.GetType("CombatExtended.AmmoLink");

                if (loadoutType == null || loadoutSlotType == null || loadoutManagerType == null
                    || utilityLoadoutsType == null || ammoPropsType == null || ammoDefType == null
                    || ammoUserType == null || ammoSetType == null || ammoLinkType == null)
                {
                    return;
                }

                loadoutCtor = loadoutType.GetConstructor(new[] { typeof(string) });
                loadoutSlotCtor = loadoutSlotType.GetConstructor(new[] { typeof(ThingDef), typeof(int) });
                addSlotMethod = loadoutType.GetMethod("AddSlot", new[] { loadoutSlotType });
                uniqueIdProp = loadoutType.GetProperty("UniqueID");
                adHocField = loadoutType.GetField("adHoc");
                adHocMagsField = loadoutType.GetField("adHocMags");
                dropUndefinedField = loadoutType.GetField("dropUndefined");
                canBeDeletedField = loadoutType.GetField("canBeDeleted");

                addLoadoutMethod = loadoutManagerType.GetMethod("AddLoadout", BindingFlags.Public | BindingFlags.Static, null, new[] { loadoutType }, null);
                removeLoadoutMethod = loadoutManagerType.GetMethod("RemoveLoadout", BindingFlags.Public | BindingFlags.Static, null, new[] { loadoutType }, null);
                getLoadoutByIdMethod = loadoutManagerType.GetMethod("GetLoadoutById", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
                defaultLoadoutProp = loadoutManagerType.GetProperty("DefaultLoadout", BindingFlags.Public | BindingFlags.Static);

                getLoadoutMethod = utilityLoadoutsType.GetMethod("GetLoadout", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Pawn) }, null);
                setLoadoutMethod = utilityLoadoutsType.GetMethod("SetLoadout", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Pawn), loadoutType }, null);

                magazineSizeField = ammoPropsType.GetField("magazineSize");
                ammoSetField = ammoPropsType.GetField("ammoSet");
                ammoTypesField = ammoSetType.GetField("ammoTypes");
                ammoField = ammoLinkType.GetField("ammo");
                currentAmmoProp = ammoUserType.GetProperty("CurrentAmmo");
                curMagCountProp = ammoUserType.GetProperty("CurMagCount");

                if (loadoutCtor == null || loadoutSlotCtor == null || addSlotMethod == null || uniqueIdProp == null
                    || adHocField == null || adHocMagsField == null || dropUndefinedField == null || canBeDeletedField == null
                    || addLoadoutMethod == null || removeLoadoutMethod == null || getLoadoutByIdMethod == null
                    || defaultLoadoutProp == null || getLoadoutMethod == null || setLoadoutMethod == null
                    || magazineSizeField == null || ammoSetField == null || ammoTypesField == null || ammoField == null
                    || currentAmmoProp == null || curMagCountProp == null)
                {
                    Log.Warning("[Combat Loadouts] Combat Extended detected but its bridge API could not be resolved; CE features disabled.");
                    return;
                }

                active = true;
            }
            catch (Exception ex)
            {
                Log.Warning("[Combat Loadouts] Could not initialise Combat Extended bridge: " + ex);
                active = false;
            }
        }

        public static bool IsAmmoDef(ThingDef def)
        {
            EnsureInit();
            // CE also uses AmmoDef for throwable equipment (hand grenades, javelins). Those are
            // weapons, not ammunition for a firearm.
            return active && def != null && !def.IsWeapon && !def.IsApparel
                && ammoDefType.IsInstanceOfType(def);
        }

        /// <summary>True for CE throwables implemented as weapon AmmoDefs (grenades, javelins).</summary>
        public static bool IsThrowableWeaponDef(ThingDef def)
        {
            EnsureInit();
            return active && def != null && def.IsWeapon && ammoDefType.IsInstanceOfType(def);
        }

        public static bool IsAmmo(Thing thing)
        {
            return thing != null && IsAmmoDef(thing.def);
        }

        public static int GetMagazineSize(ThingDef weaponDef)
        {
            object props = GetAmmoProps(weaponDef);
            if (props == null)
            {
                return 0;
            }
            try
            {
                return (int)magazineSizeField.GetValue(props);
            }
            catch
            {
                return 0;
            }
        }

        public static List<ThingDef> GetAmmoDefs(ThingDef weaponDef)
        {
            List<ThingDef> result = new List<ThingDef>();
            object props = GetAmmoProps(weaponDef);
            if (props == null)
            {
                return result;
            }
            try
            {
                object ammoSet = ammoSetField.GetValue(props);
                if (ammoSet == null)
                {
                    return result;
                }
                if (ammoTypesField.GetValue(ammoSet) is System.Collections.IEnumerable links)
                {
                    foreach (object link in links)
                    {
                        if (link != null && ammoField.GetValue(link) is ThingDef ammoDef && !result.Contains(ammoDef))
                        {
                            result.Add(ammoDef);
                        }
                    }
                }
            }
            catch
            {
                // Ignore malformed CE data.
            }
            return result;
        }

        private static object GetAmmoProps(ThingDef weaponDef)
        {
            EnsureInit();
            if (!active || weaponDef?.comps == null)
            {
                return null;
            }
            for (int i = 0; i < weaponDef.comps.Count; i++)
            {
                CompProperties comp = weaponDef.comps[i];
                if (comp != null && ammoPropsType.IsInstanceOfType(comp))
                {
                    return comp;
                }
            }
            return null;
        }

        private static ThingDef GetWeaponDef(Pawn pawn, PawnLoadout loadout)
        {
            if (loadout?.entries != null)
            {
                for (int i = 0; i < loadout.entries.Count; i++)
                {
                    LoadoutEntry entry = loadout.entries[i];
                    if (entry?.def != null && entry.slot == LoadoutSlot.Weapon
                        && !IsThrowableWeaponDef(entry.def))
                    {
                        return entry.def;
                    }
                }
            }
            ThingWithComps primary = pawn?.equipment?.Primary;
            return primary != null && !IsThrowableWeaponDef(primary.def) ? primary.def : null;
        }

        public static int DefaultAmmoCount(Pawn pawn, PawnLoadout loadout)
        {
            int mag = GetMagazineSize(GetWeaponDef(pawn, loadout));
            return mag > 0 ? mag * AdHocMags : 100;
        }

        private static bool NeedsManagement(PawnLoadout loadout)
        {
            if (loadout?.entries == null)
            {
                return false;
            }
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def != null && (entry.slot == LoadoutSlot.Weapon || entry.slot == LoadoutSlot.Ammo))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Called at the end of a successful equip job: assigns a generated CE loadout so CE keeps
        /// the pawn supplied with ammunition for the equipped weapon.
        /// </summary>
        public static void OnLoadoutEquipped(Pawn pawn, PawnLoadout loadout)
        {
            if (pawn == null || loadout == null)
            {
                return;
            }
            if (!IsActive)
            {
                loadout.ceManagedLoadoutId = 0;
                return;
            }
            if (!NeedsManagement(loadout))
            {
                RestoreOnUnequip(pawn, loadout);
                return;
            }

            try
            {
                object newLoadout = BuildLoadout(pawn, loadout);
                if (newLoadout == null)
                {
                    RestoreOnUnequip(pawn, loadout);
                    return;
                }

                int oldManagedId = loadout.ceManagedLoadoutId;
                addLoadoutMethod.Invoke(null, new object[] { newLoadout });
                int newId = GetId(newLoadout);
                setLoadoutMethod.Invoke(null, new object[] { pawn, newLoadout });
                loadout.ceManagedLoadoutId = newId;

                if (oldManagedId != 0 && oldManagedId != newId)
                {
                    RemoveLoadout(oldManagedId);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[Combat Loadouts] CE loadout assignment failed: " + ex);
            }
        }

        /// <summary>
        /// Called after the pawn equips a primary weapon. If CE was managing a combat loadout with
        /// a different weapon entry (the player forced another weapon), reset CE to its default
        /// loadout so CE does not fetch the old loadout's weapon or top up its ammunition.
        /// </summary>
        public static void OnPrimaryWeaponEquipped(Pawn pawn, ThingWithComps equipped)
        {
            if (pawn == null || equipped == null || !IsActive)
            {
                return;
            }
            if (equipped.def.equipmentType != EquipmentType.Primary)
            {
                return;
            }
            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            if (loadout == null || loadout.ceManagedLoadoutId == 0)
            {
                return;
            }
            if (!HasLoadoutWeaponEntry(loadout) || MatchesLoadoutWeapon(loadout, equipped.def))
            {
                return;
            }
            RestoreOnUnequip(pawn, loadout);
        }

        /// <summary>
        /// After loading a save: clears CE management for loadouts whose weapon was replaced by
        /// a different weapon before the save (older saves could keep a stale generated loadout).
        /// </summary>
        public static void ReconcileAfterLoad(Pawn pawn, PawnLoadout loadout)
        {
            if (pawn == null || loadout == null || !IsActive || loadout.ceManagedLoadoutId == 0)
            {
                return;
            }
            if (!HasLoadoutWeaponEntry(loadout))
            {
                return;
            }
            ThingWithComps primary = pawn.equipment?.Primary;
            if (primary == null || MatchesLoadoutWeapon(loadout, primary.def))
            {
                return;
            }
            RestoreOnUnequip(pawn, loadout);
        }

        private static bool HasLoadoutWeaponEntry(PawnLoadout loadout)
        {
            if (loadout?.entries == null)
            {
                return false;
            }
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def != null && entry.slot == LoadoutSlot.Weapon)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool MatchesLoadoutWeapon(PawnLoadout loadout, ThingDef def)
        {
            if (loadout?.entries == null || def == null)
            {
                return false;
            }
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == def && entry.slot == LoadoutSlot.Weapon)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Rebuilds the generated CE loadout when the player edits the loadout while equipped.</summary>
        public static void RefreshIfManaged(Pawn pawn, PawnLoadout loadout)
        {
            if (pawn == null || loadout == null)
            {
                return;
            }
            if (!IsActive)
            {
                loadout.ceManagedLoadoutId = 0;
                return;
            }
            if (loadout.ceManagedLoadoutId != 0)
            {
                OnLoadoutEquipped(pawn, loadout);
            }
        }

        /// <summary>
        /// Assigns CE's default (unmanaged) loadout and removes the generated one. Restoring a
        /// saved custom CE loadout would make CE drop any weapon not listed in it.
        /// </summary>
        public static void RestoreOnUnequip(Pawn pawn, PawnLoadout loadout)
        {
            if (loadout == null)
            {
                return;
            }
            if (!IsActive)
            {
                loadout.ceManagedLoadoutId = 0;
                return;
            }
            if (loadout.ceManagedLoadoutId == 0)
            {
                return;
            }

            int managedId = loadout.ceManagedLoadoutId;
            try
            {
                object current = getLoadoutMethod.Invoke(null, new object[] { pawn });
                int currentId = GetId(current);
                if (currentId == managedId)
                {
                    object defaultLoadout = defaultLoadoutProp.GetValue(null);
                    if (defaultLoadout != null)
                    {
                        setLoadoutMethod.Invoke(null, new object[] { pawn, defaultLoadout });
                    }
                }
                RemoveLoadout(managedId);
            }
            catch (Exception ex)
            {
                Log.Warning("[Combat Loadouts] CE loadout restore failed: " + ex);
            }
            finally
            {
                loadout.ceManagedLoadoutId = 0;
            }
        }

        private static void RemoveLoadout(int loadoutId)
        {
            object old = getLoadoutByIdMethod.Invoke(null, new object[] { loadoutId });
            if (old != null)
            {
                removeLoadoutMethod.Invoke(null, new object[] { old });
            }
        }

        private static object BuildLoadout(Pawn pawn, PawnLoadout loadout)
        {
            string label = "CombatLoadouts_CE_LoadoutLabel".Translate(pawn.LabelShort).ToString();
            object ceLoadout = loadoutCtor.Invoke(new object[] { label });
            adHocField.SetValue(ceLoadout, true);
            adHocMagsField.SetValue(ceLoadout, AdHocMags);
            dropUndefinedField.SetValue(ceLoadout, false);
            canBeDeletedField.SetValue(ceLoadout, true);

            bool anySlot = false;
            HashSet<ThingDef> bonusAmmo = new HashSet<ThingDef>();
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == null)
                {
                    continue;
                }
                if (entry.slot == LoadoutSlot.Weapon)
                {
                    int count = IsThrowableWeaponDef(entry.def) ? Math.Max(1, entry.count) : 1;
                    object slot = loadoutSlotCtor.Invoke(new object[] { entry.def, count });
                    addSlotMethod.Invoke(ceLoadout, new[] { slot });
                    anySlot = true;
                }
                else if (entry.slot == LoadoutSlot.Ammo)
                {
                    int count = Math.Max(1, entry.count);
                    if (bonusAmmo.Add(entry.def))
                    {
                        count += GetLoadedMagazineBonus(pawn, entry.def);
                    }
                    object slot = loadoutSlotCtor.Invoke(new object[] { entry.def, count });
                    addSlotMethod.Invoke(ceLoadout, new[] { slot });
                    anySlot = true;
                }
            }
            return anySlot ? ceLoadout : null;
        }

        /// <summary>
        /// CE's hold tracker counts rounds loaded in the equipped weapon toward loadout slot counts.
        /// Add the magazine capacity of the currently loaded ammo type so CE leaves the requested
        /// carried rounds in the inventory instead of treating loaded rounds as part of them.
        /// </summary>
        private static int GetLoadedMagazineBonus(Pawn pawn, ThingDef ammoDef)
        {
            ThingWithComps primary = pawn?.equipment?.Primary;
            if (primary == null || ammoDef == null)
            {
                return 0;
            }
            ThingComp ammoUser = null;
            List<ThingComp> comps = primary.AllComps;
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++)
                {
                    if (comps[i] != null && ammoUserType.IsInstanceOfType(comps[i]))
                    {
                        ammoUser = comps[i];
                        break;
                    }
                }
            }
            if (ammoUser == null)
            {
                return 0;
            }
            try
            {
                if (!ReferenceEquals(currentAmmoProp.GetValue(ammoUser), ammoDef))
                {
                    return 0;
                }
                int loaded = (int)curMagCountProp.GetValue(ammoUser);
                if (loaded <= 0)
                {
                    return 0;
                }
                int mag = GetMagazineSize(primary.def);
                return mag > 0 ? mag : loaded;
            }
            catch
            {
                return 0;
            }
        }

        private static int GetId(object ceLoadout)
        {
            if (ceLoadout == null)
            {
                return 0;
            }
            return (int)uniqueIdProp.GetValue(ceLoadout);
        }
    }
}
