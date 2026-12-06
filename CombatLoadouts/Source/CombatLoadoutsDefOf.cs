using RimWorld;
using Verse;

namespace CombatLoadouts
{
    [DefOf]
    public static class CombatLoadoutsDefOf
    {
        public static JobDef CombatLoadouts_Equip;
        public static JobDef CombatLoadouts_Store;

        static CombatLoadoutsDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(CombatLoadoutsDefOf));
        }
    }
}
