using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace CombatLoadouts
{
    /// <summary>Builds the per-pawn gizmos: one equip/unequip toggle and one "edit" button.</summary>
    [StaticConstructorOnStartup]
    public static class PawnGizmos
    {
        private static readonly Texture2D ToggleIcon =
            ContentFinder<Texture2D>.Get("UI/Commands/LoadoutToggle");

        public static IEnumerable<Gizmo> GetGizmos(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || pawn.Map == null || !pawn.IsColonistPlayerControlled)
            {
                yield break;
            }

            GameComponent_CombatLoadouts component = GameComponent_CombatLoadouts.Instance;
            if (component == null)
            {
                yield break;
            }

            PawnLoadout loadout = component.GetLoadout(pawn);
            bool hasLoadout = loadout != null
                && (loadout.HasAnyItems || LoadoutResolver.GetEquippedLoadoutItems(pawn, loadout).Count > 0);
            bool busy = IsRunningLoadoutJob(pawn);
            bool equipped = hasLoadout && LoadoutResolver.GetEquippedLoadoutItems(pawn, loadout).Count > 0;

            Command_Action toggle = new Command_Action
            {
                icon = ToggleIcon,
                defaultLabel = equipped
                    ? "CombatLoadouts_GizmoUnequipLabel".Translate()
                    : "CombatLoadouts_GizmoEquipLabel".Translate(),
                defaultDesc = equipped
                    ? "CombatLoadouts_GizmoUnequipDesc".Translate()
                    : "CombatLoadouts_GizmoEquipDesc".Translate(),
                action = () =>
                {
                    if (equipped)
                    {
                        OrderStore(pawn);
                    }
                    else
                    {
                        OrderEquip(pawn);
                    }
                }
            };

            if (!hasLoadout)
            {
                toggle.Disabled = true;
                toggle.disabledReason = "CombatLoadouts_GizmoNoLoadoutDesc".Translate();
            }
            else if (busy)
            {
                toggle.Disabled = true;
                toggle.disabledReason = "CombatLoadouts_GizmoBusyDesc".Translate();
            }

            yield return toggle;

            Command_Action edit = new Command_Action
            {
                icon = TexButton.Rename,
                defaultLabel = "CombatLoadouts_GizmoEditLabel".Translate(),
                defaultDesc = "CombatLoadouts_GizmoEditDesc".Translate(),
                action = () => Find.WindowStack.Add(new Window_CombatLoadout(pawn))
            };
            yield return edit;
        }

        public static bool IsRunningLoadoutJob(Pawn pawn)
        {
            JobDef current = pawn?.CurJob?.def;
            return current == CombatLoadoutsDefOf.CombatLoadouts_Equip
                || current == CombatLoadoutsDefOf.CombatLoadouts_Store;
        }

        public static void OrderEquip(Pawn pawn)
        {
            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            if (loadout == null || !loadout.HasAnyItems)
            {
                return;
            }

            // Never equip two items that cannot be worn together (older saves may contain them).
            loadout.Sanitize(pawn);

            List<string> missing = new List<string>();
            List<LoadoutTarget> targets = LoadoutResolver.ResolveForEquip(pawn, loadout, missing);

            // With CE active all gear may already be on the pawn while the generated CE loadout
            // still has to be assigned (e.g. after an interrupted job or manual equipping).
            bool needsCEOnly = targets.Count == 0 && missing.Count == 0
                && CECompat.IsActive && loadout.HasWeaponOrAmmoEntries()
                && loadout.ceManagedLoadoutId == 0;

            if (targets.Count == 0 && !needsCEOnly)
            {
                Messages.Message(
                    "CombatLoadouts_MsgNothingToEquip".Translate(pawn.LabelShort, JoinReasons(missing)),
                    pawn, MessageTypeDefOf.NegativeEvent);
                return;
            }

            Job job = JobMaker.MakeJob(CombatLoadoutsDefOf.CombatLoadouts_Equip);
            job.playerForced = true;
            job.targetQueueA = new List<LocalTargetInfo>();
            job.countQueue = new List<int>();
            for (int i = 0; i < targets.Count; i++)
            {
                job.targetQueueA.Add(targets[i].thing);
                job.countQueue.Add(targets[i].count);
            }
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);

            if (missing.Count > 0)
            {
                Messages.Message(
                    "CombatLoadouts_MsgMissingOnEquip".Translate(pawn.LabelShort, JoinReasons(missing)),
                    pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        public static void OrderStore(Pawn pawn)
        {
            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn);
            if (loadout == null)
            {
                return;
            }

            List<Thing> equipped = LoadoutResolver.GetEquippedLoadoutItems(pawn, loadout);
            if (equipped.Count == 0)
            {
                return;
            }

            // Refuse to start unless every item has somewhere to go: the concept requires that
            // nothing is dropped on the floor when unequipping.
            for (int i = 0; i < equipped.Count; i++)
            {
                Thing item = equipped[i];
                if (!StoreUtility.TryFindBestBetterStorageFor(
                        item, pawn, pawn.MapHeld, StoragePriority.Unstored, pawn.Faction,
                        out IntVec3 cell, out IHaulDestination destination))
                {
                    Messages.Message(
                        "CombatLoadouts_MsgNoStorage".Translate(pawn.LabelShort, item.LabelShort),
                        pawn, MessageTypeDefOf.NegativeEvent);
                    return;
                }
                if (cell.IsValid && !pawn.CanReach(cell, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    Messages.Message(
                        "CombatLoadouts_MsgNoStorage".Translate(pawn.LabelShort, item.LabelShort),
                        pawn, MessageTypeDefOf.NegativeEvent);
                    return;
                }
            }

            Job job = JobMaker.MakeJob(CombatLoadoutsDefOf.CombatLoadouts_Store);
            job.playerForced = true;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private static string JoinReasons(List<string> reasons)
        {
            if (reasons == null || reasons.Count == 0)
            {
                return "";
            }
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < reasons.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("; ");
                }
                builder.Append(reasons[i]);
            }
            return builder.ToString();
        }
    }
}
