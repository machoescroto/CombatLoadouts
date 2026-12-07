using RimWorld;
using Verse;

namespace CombatLoadouts
{
    /// <summary>
    /// Helpers for gear that lives inside a deep container (a building with its own ThingOwner:
    /// gear lockers, the Odyssey outfit stand, modded crates) instead of being spawned on the map.
    /// </summary>
    public static class ContainerUtility
    {
        /// <summary>
        /// The player-owned, spawned thing that directly holds this item, or null when the item is
        /// spawned on the map, carried in a pawn inventory, or inside a container we may not use.
        /// </summary>
        public static Thing GetPlayerContainer(Thing thing)
        {
            if (thing == null)
            {
                return null;
            }

            Thing container = thing.ParentHolder as Thing;
            if (container == null || container.Destroyed || !container.Spawned || container.Map == null)
            {
                return null;
            }
            return container.Faction == Faction.OfPlayer ? container : null;
        }

        /// <summary>Some containers can be told to stop giving their contents back.</summary>
        public static bool IsLocked(Thing container)
        {
            return container is IApparelSource source && !source.ApparelSourceEnabled;
        }
    }
}
