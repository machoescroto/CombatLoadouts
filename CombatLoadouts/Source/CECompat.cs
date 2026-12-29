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

                Type ammoSetType = ceAssembly.GetType("CombatExtended.AmmoSetDef");
                Type ammoLinkType = ceAssembly.GetType("CombatExtended.AmmoLink");

                if (loadoutType == null || loadoutSlotType == null || loadoutManagerType == null
                    || utilityLoadoutsType == null || ammoPropsType == null || ammoDefType == null
                    || ammoSetType == null || ammoLinkType == null)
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

                if (loadoutCtor == null || loadoutSlotCtor == null || addSlotMethod == null || uniqueIdProp == null
                    || adHocField == null || adHocMagsField == null || dropUndefinedField == null || canBeDeletedField == null
                    || addLoadoutMethod == null || removeLoadoutMethod == null || getLoadoutByIdMethod == null
                    || defaultLoadoutProp == null || getLoadoutMethod == null || setLoadoutMethod == null
                    || magazineSizeField == null || ammoSetField == null || ammoTypesField == null || ammoField == null)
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
            return active && def != null && ammoDefType.IsInstanceOfType(def);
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
                    if (entry?.def != null && entry.slot == LoadoutSlot.Weapon)
                    {
                        return entry.def;
                    }
                }
            }
            return pawn?.equipment?.Primary?.def;
        }

        public static int GetAmmoStep(Pawn pawn, PawnLoadout loadout)
        {
            int mag = GetMagazineSize(GetWeaponDef(pawn, loadout));
            return mag > 0 ? mag : 30;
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
                loadout.cePreviousLoadoutId = 0;
                return;
            }
            if (!NeedsManagement(loadout))
            {
                RestoreOnUnequip(pawn, loadout);
                return;
            }

            try
            {
                object current = getLoadoutMethod.Invoke(null, new object[] { pawn });
                int currentId = GetId(current);
                bool alreadyOurs = loadout.ceManagedLoadoutId != 0 && currentId == loadout.ceManagedLoadoutId;
                if (!alreadyOurs)
                {
                    loadout.cePreviousLoadoutId = currentId;
                }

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
                loadout.cePreviousLoadoutId = 0;
                return;
            }
            if (loadout.ceManagedLoadoutId != 0)
            {
                OnLoadoutEquipped(pawn, loadout);
            }
        }

        /// <summary>Restores the pawn's previous CE loadout and removes the generated one.</summary>
        public static void RestoreOnUnequip(Pawn pawn, PawnLoadout loadout)
        {
            if (loadout == null)
            {
                return;
            }
            if (!IsActive)
            {
                loadout.ceManagedLoadoutId = 0;
                loadout.cePreviousLoadoutId = 0;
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
                    object previous = loadout.cePreviousLoadoutId != 0
                        ? getLoadoutByIdMethod.Invoke(null, new object[] { loadout.cePreviousLoadoutId })
                        : null;
                    if (previous == null)
                    {
                        previous = defaultLoadoutProp.GetValue(null);
                    }
                    if (previous != null)
                    {
                        setLoadoutMethod.Invoke(null, new object[] { pawn, previous });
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
                loadout.cePreviousLoadoutId = 0;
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
            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == null)
                {
                    continue;
                }
                if (entry.slot == LoadoutSlot.Weapon)
                {
                    object slot = loadoutSlotCtor.Invoke(new object[] { entry.def, 1 });
                    addSlotMethod.Invoke(ceLoadout, new[] { slot });
                    anySlot = true;
                }
                else if (entry.slot == LoadoutSlot.Ammo)
                {
                    object slot = loadoutSlotCtor.Invoke(new object[] { entry.def, Math.Max(1, entry.count) });
                    addSlotMethod.Invoke(ceLoadout, new[] { slot });
                    anySlot = true;
                }
            }
            return anySlot ? ceLoadout : null;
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
