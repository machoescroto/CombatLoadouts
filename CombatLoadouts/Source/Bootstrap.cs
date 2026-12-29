using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance == null || __result == null)
            {
                return;
            }
            __result = __result.Concat(PawnGizmos.GetGizmos(__instance));
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.AddEquipment))]
    public static class Patch_Pawn_EquipmentTracker_AddEquipment
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn_EquipmentTracker __instance, ThingWithComps newEq)
        {
            if (__instance?.pawn == null || newEq == null)
            {
                return;
            }
            CECompat.OnPrimaryWeaponEquipped(__instance.pawn, newEq);
        }
    }

    [StaticConstructorOnStartup]
    public static class CombatLoadoutsBootstrap
    {
        static CombatLoadoutsBootstrap()
        {
            new HarmonyLib.Harmony("felip.CombatLoadouts").PatchAll(typeof(CombatLoadoutsBootstrap).Assembly);
            Log.Message("[Combat Loadouts] initialized (v"
                + typeof(CombatLoadoutsBootstrap).Assembly.GetName().Version + ")");
        }
    }
}
