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
