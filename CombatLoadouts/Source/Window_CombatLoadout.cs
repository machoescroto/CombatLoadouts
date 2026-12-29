using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CombatLoadouts
{
    /// <summary>
    /// Loadout editor: current entries on the left, searchable map items on the right.
    /// Clicking an item toggles its def in the loadout; instances are only shown, never stored.
    /// </summary>
    public class Window_CombatLoadout : Window
    {
        private const float RowHeight = 30f;

        private enum ItemFilter
        {
            All,
            Apparel,
            Weapons,
            Ammo
        }

        private readonly Pawn pawn;
        private readonly QuickSearchWidget search = new QuickSearchWidget();
        private readonly List<ItemRow> rows = new List<ItemRow>();
        private readonly Dictionary<LoadoutEntry, string> countBuffers = new Dictionary<LoadoutEntry, string>();

        private Vector2 loadoutScroll;
        private Vector2 itemScroll;
        private string presetName = "";
        private ItemFilter itemFilter = ItemFilter.All;

        public override Vector2 InitialSize => new Vector2(960f, 620f);

        public Window_CombatLoadout(Pawn pawn)
        {
            this.pawn = pawn;
            doCloseX = true;
            doCloseButton = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;
            preventCameraMotion = false;
            search.inactiveTextColor = new Color(1f, 1f, 1f, 0.5f);
        }

        public override void PostOpen()
        {
            base.PostOpen();

            GameComponent_CombatLoadouts component = GameComponent_CombatLoadouts.Instance;
            PawnLoadout loadout = GameComponent_CombatLoadouts.Instance?.GetOrCreateLoadout(pawn);
            presetName = component != null && loadout != null
                ? component.EnsureLoadoutName(loadout)
                : "";

            // Drop conflicting entries written by older versions or imported presets.
            loadout?.Sanitize(pawn);
            RebuildRows();
        }

        public override void PostClose()
        {
            base.PostClose();

            // Safety net: a named loadout should survive even if the player never pressed Save.
            // Only creates a preset when the name does not exist yet, so shared presets are not
            // overwritten by unsaved experiments.
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            GameComponent_CombatLoadouts component = GameComponent_CombatLoadouts.Instance;
            PawnLoadout loadout = component?.GetLoadout(pawn);
            if (loadout != null)
            {
                if (loadout.HasAnyItems)
                {
                    component.SavePresetIfMissing(component.EnsureLoadoutName(loadout), loadout);
                }
                CECompat.RefreshIfManaged(pawn, loadout);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (pawn == null || pawn.Dead || pawn.Map == null)
            {
                Close();
                return;
            }

            GameComponent_CombatLoadouts component = GameComponent_CombatLoadouts.Instance;
            if (component == null)
            {
                Close();
                return;
            }

            PawnLoadout loadout = component.GetOrCreateLoadout(pawn);
            string loadoutName = component.EnsureLoadoutName(loadout);

            Rect header = new Rect(inRect.x, inRect.y, inRect.width, 34f);
            using (new TextBlock(GameFont.Medium, TextAnchor.MiddleLeft, true, null))
            {
                Widgets.Label(header, "CombatLoadouts_WindowTitle".Translate(pawn.LabelShortCap, loadoutName));
            }

            Rect body = new Rect(inRect.x, header.yMax + 4f, inRect.width, inRect.height - header.height - 8f);
            float leftWidth = Mathf.Clamp(body.width * 0.38f, 300f, 420f);
            Rect leftRect = new Rect(body.x, body.y, leftWidth, body.height);
            Rect rightRect = new Rect(leftRect.xMax + 10f, body.y, body.width - leftWidth - 10f, body.height);

            DrawLoadoutPanel(leftRect, component, loadout);
            DrawItemsPanel(rightRect, loadout);
        }

        private void DrawLoadoutPanel(Rect rect, GameComponent_CombatLoadouts component, PawnLoadout loadout)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(8f);

            Rect headerRect = new Rect(inner.x, inner.y, inner.width - 26f, 24f);
            Widgets.Label(headerRect, "CombatLoadouts_LoadoutHeader".Translate());

            Rect deleteRect = new Rect(inner.xMax - 22f, inner.y, 22f, 22f);
            if (Widgets.ButtonImage(deleteRect, TexButton.Delete))
            {
                TryDeleteLoadout(component, loadout);
            }
            TooltipHandler.TipRegion(deleteRect, "CombatLoadouts_DeleteLoadoutDesc".Translate());

            Rect presetsRect = new Rect(inner.x, inner.yMax - 92f, inner.width, 92f);
            Rect listRect = new Rect(inner.x, inner.y + 26f, inner.width, presetsRect.y - inner.y - 32f);

            int removeIndex = -1;
            Rect view = new Rect(0f, 0f, listRect.width - 18f,
                Mathf.Max((loadout.entries.Count + 1) * RowHeight, listRect.height - 2f));

            Widgets.BeginScrollView(listRect, ref loadoutScroll, view);
            float y = 0f;

            if (!loadout.HasAnyItems)
            {
                using (new TextBlock(GameFont.Small))
                {
                    Widgets.Label(new Rect(0f, 0f, view.width, 44f), "CombatLoadouts_LoadoutEmpty".Translate());
                }
                y += 44f;
            }

            for (int i = 0; i < loadout.entries.Count; i++)
            {
                LoadoutEntry entry = loadout.entries[i];
                if (entry?.def == null)
                {
                    continue;
                }

                Rect row = new Rect(0f, y, view.width, RowHeight - 2f);
                if (i % 2 == 0)
                {
                    Widgets.DrawAltRect(row);
                }

                Widgets.ThingIcon(new Rect(row.x + 2f, row.y + 3f, 22f, 22f), entry.def);

                bool isAmmo = entry.slot == LoadoutSlot.Ammo;
                bool isThrowable = entry.slot == LoadoutSlot.Weapon
                    && CECompat.IsThrowableWeaponDef(entry.def);
                bool showCount = isAmmo || isThrowable;
                using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, true, null))
                {
                    Widgets.Label(new Rect(row.x + 28f, row.y, row.width - (showCount ? 124f : 58f), row.height), entry.def.LabelCap);
                }

                if (showCount)
                {
                    entry.count = Math.Max(1, Math.Min(9999, entry.count));
                    Rect countRect = new Rect(row.xMax - 92f, row.y + 2f, 60f, 24f);
                    if (!countBuffers.TryGetValue(entry, out string buffer))
                    {
                        buffer = entry.count.ToString();
                    }
                    Widgets.TextFieldNumeric<int>(countRect, ref entry.count, ref buffer, 1f, 9999f);
                    countBuffers[entry] = buffer;
                }

                if (Widgets.ButtonImage(new Rect(row.xMax - 26f, row.y + 5f, 20f, 20f), TexButton.Delete))
                {
                    removeIndex = i;
                }
                y += RowHeight;
            }

            Widgets.EndScrollView();

            if (removeIndex >= 0 && removeIndex < loadout.entries.Count)
            {
                loadout.entries.RemoveAt(removeIndex);
                RebuildRows();
            }

            DrawPresets(presetsRect, component, loadout);
        }

        private void TryDeleteLoadout(GameComponent_CombatLoadouts component, PawnLoadout loadout)
        {
            if (LoadoutResolver.GetEquippedLoadoutItems(pawn, loadout).Count > 0
                || PawnGizmos.IsRunningLoadoutJob(pawn))
            {
                Messages.Message(
                    "CombatLoadouts_DeleteLoadoutEquipped".Translate(pawn.LabelShort),
                    pawn, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "CombatLoadouts_DeleteLoadoutConfirm".Translate(pawn.LabelShort),
                () =>
                {
                    CECompat.RestoreOnUnequip(pawn, loadout);
                    component.RemoveLoadout(pawn);
                    Close();
                },
                destructive: true));
        }

        private void DrawPresets(Rect rect, GameComponent_CombatLoadouts component, PawnLoadout loadout)
        {
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 22f), "CombatLoadouts_PresetsHeader".Translate());

            float saveWidth = 64f;
            Rect nameRect = new Rect(rect.x, rect.y + 24f, rect.width - saveWidth - 4f, 26f);
            presetName = Widgets.TextField(nameRect, presetName);

            if (Widgets.ButtonText(new Rect(nameRect.xMax + 4f, nameRect.y, saveWidth, 26f),
                    "CombatLoadouts_SavePreset".Translate()))
            {
                string name = presetName.NullOrEmpty()
                    ? component.GetNextLoadoutName()
                    : presetName.Trim();
                component.SavePreset(name, loadout);
                presetName = component.EnsureLoadoutName(loadout);
                Messages.Message("CombatLoadouts_MsgPresetSaved".Translate(presetName),
                    MessageTypeDefOf.TaskCompletion, false);
            }

            Rect applyRect = new Rect(rect.x, nameRect.yMax + 6f, rect.width - 26f, 28f);
            if (Widgets.ButtonText(applyRect, "CombatLoadouts_ApplyPreset".Translate()))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                if (component.AllPresets.Count == 0)
                {
                    options.Add(new FloatMenuOption("CombatLoadouts_NoPresets".Translate(), null));
                }
                else
                {
                    string currentName = component.EnsureLoadoutName(loadout);
                    for (int i = 0; i < component.AllPresets.Count; i++)
                    {
                        string preset = component.AllPresets[i].name;
                        string label = preset == currentName
                            ? "CombatLoadouts_CurrentPreset".Translate(preset)
                            : preset;
                        options.Add(new FloatMenuOption(label, () =>
                        {
                            // Never lose the set the pawn is leaving: store it under its own
                            // name before switching, unless that is the preset being applied.
                            string leavingName = component.EnsureLoadoutName(loadout);
                            if (leavingName != preset)
                            {
                                component.SavePresetIfMissing(leavingName, loadout);
                            }

                            component.ApplyPreset(preset, loadout);
                            presetName = component.EnsureLoadoutName(loadout);
                            RebuildRows();
                        }));
                    }
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }

            Rect deletePresetRect = new Rect(rect.xMax - 22f, applyRect.y + 3f, 22f, 22f);
            if (Widgets.ButtonImage(deletePresetRect, TexButton.Delete))
            {
                OpenDeletePresetMenu(component);
            }
            TooltipHandler.TipRegion(deletePresetRect, "CombatLoadouts_DeletePresetDesc".Translate());
        }

        private void OpenDeletePresetMenu(GameComponent_CombatLoadouts component)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            if (component.AllPresets.Count == 0)
            {
                options.Add(new FloatMenuOption("CombatLoadouts_NoPresets".Translate(), null));
            }
            else
            {
                for (int i = 0; i < component.AllPresets.Count; i++)
                {
                    string preset = component.AllPresets[i].name;
                    options.Add(new FloatMenuOption(preset, () =>
                    {
                        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                            "CombatLoadouts_DeletePresetConfirm".Translate(preset),
                            () => component.DeletePreset(preset),
                            destructive: true));
                    }));
                }
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void DrawItemsPanel(Rect rect, PawnLoadout loadout)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(8f);

            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 24f), "CombatLoadouts_ItemsHeader".Translate());
            using (new TextBlock(GameFont.Tiny))
            {
                Widgets.Label(new Rect(inner.x, inner.y + 21f, inner.width, 18f),
                    "CombatLoadouts_AddHint".Translate());
            }

            Rect tabsRect = new Rect(inner.x, inner.y + 41f, inner.width, 22f);
            DrawItemFilterTabs(tabsRect);

            Rect searchRect = new Rect(inner.x, inner.y + 67f, inner.width, 26f);
            search.OnGUI(searchRect, RebuildRows);

            Rect listRect = new Rect(inner.x, searchRect.yMax + 6f, inner.width, inner.yMax - searchRect.yMax - 6f);

            if (rows.Count == 0)
            {
                string label = search.filter.Active
                    ? "CombatLoadouts_NoItemsMatch".Translate()
                    : "CombatLoadouts_NoItemsOnMap".Translate();
                Widgets.Label(listRect, label);
                return;
            }

            Rect view = new Rect(0f, 0f, listRect.width - 18f, Mathf.Max(rows.Count * RowHeight, listRect.height - 2f));
            Widgets.BeginScrollView(listRect, ref itemScroll, view);
            float y = 0f;

            for (int i = 0; i < rows.Count; i++)
            {
                ItemRow row = rows[i];
                Rect rowRect = new Rect(0f, y, view.width, RowHeight - 2f);
                Widgets.DrawHighlightIfMouseover(rowRect);

                if (row.thing != null)
                {
                    Widgets.ThingIcon(new Rect(rowRect.x + 2f, rowRect.y + 3f, 22f, 22f), row.thing);
                }
                else
                {
                    Widgets.ThingIcon(new Rect(rowRect.x + 2f, rowRect.y + 3f, 22f, 22f), row.def);
                }

                LoadoutEntry entry = loadout.Find(row.def);
                bool inLoadout = entry != null;
                bool available = row.thing != null || inLoadout;

                Color oldColor = GUI.color;
                if (!available)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.45f);
                }

                using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, true, null))
                {
                    Widgets.Label(new Rect(rowRect.x + 28f, rowRect.y, rowRect.width - 190f, rowRect.height),
                        row.def.LabelCap);
                }

                using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight, true, null))
                {
                    Widgets.Label(new Rect(rowRect.xMax - 186f, rowRect.y, 46f, rowRect.height),
                        "x" + row.count);
                }

                using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight, true, null))
                {
                    Widgets.Label(new Rect(rowRect.xMax - 136f, rowRect.y, 104f, rowRect.height), StatusText(row));
                }

                GUI.color = oldColor;

                Rect buttonRect = new Rect(rowRect.xMax - 28f, rowRect.y + 5f, 26f, 20f);
                if (Widgets.ButtonImage(buttonRect, inLoadout ? TexButton.Minus : TexButton.Plus))
                {
                    ToggleEntry(loadout, row);
                }
                else if (Widgets.ButtonInvisible(rowRect))
                {
                    ToggleEntry(loadout, row);
                }

                if (row.reason != null && !inLoadout)
                {
                    TooltipHandler.TipRegion(rowRect, row.reason);
                }

                y += RowHeight;
            }

            Widgets.EndScrollView();
        }

        private void DrawItemFilterTabs(Rect rect)
        {
            int count = CECompat.IsActive ? 4 : 3;
            float width = (rect.width - (count - 1) * 4f) / count;
            for (int i = 0; i < count; i++)
            {
                ItemFilter filter;
                string label;
                switch (i)
                {
                    case 0:
                        filter = ItemFilter.All;
                        label = "CombatLoadouts_TabAll".Translate();
                        break;
                    case 1:
                        filter = ItemFilter.Apparel;
                        label = "CombatLoadouts_TabApparel".Translate();
                        break;
                    case 2:
                        filter = ItemFilter.Weapons;
                        label = "CombatLoadouts_TabWeapons".Translate();
                        break;
                    default:
                        filter = ItemFilter.Ammo;
                        label = "CombatLoadouts_TabAmmo".Translate();
                        break;
                }

                Rect tabRect = new Rect(rect.x + i * (width + 4f), rect.y, width, rect.height);
                if (Widgets.ButtonText(tabRect, label))
                {
                    if (itemFilter != filter)
                    {
                        itemFilter = filter;
                        RebuildRows();
                    }
                }
                if (itemFilter == filter)
                {
                    Widgets.DrawBox(tabRect, 2);
                }
            }

            if (!CECompat.IsActive && itemFilter == ItemFilter.Ammo)
            {
                itemFilter = ItemFilter.All;
                RebuildRows();
            }
        }

        private ThingDef GetAmmoWeaponDef(PawnLoadout loadout)
        {
            if (loadout?.entries != null)
            {
                for (int i = 0; i < loadout.entries.Count; i++)
                {
                    LoadoutEntry entry = loadout.entries[i];
                    if (entry?.def != null && entry.slot == LoadoutSlot.Weapon
                        && !CECompat.IsThrowableWeaponDef(entry.def))
                    {
                        return entry.def;
                    }
                }
            }
            ThingWithComps primary = pawn?.equipment?.Primary;
            return primary != null && !CECompat.IsThrowableWeaponDef(primary.def) ? primary.def : null;
        }

        private string StatusText(ItemRow row)
        {
            LoadoutEntry entry = GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn)?.Find(row.def);
            if (entry != null)
            {
                if (entry.slot == LoadoutSlot.Ammo)
                {
                    return "CombatLoadouts_StatusAmmo".Translate(
                        LoadoutResolver.CountInInventory(pawn, entry.def), Math.Max(1, entry.count));
                }
                if (entry.slot == LoadoutSlot.Weapon && CECompat.IsThrowableWeaponDef(entry.def))
                {
                    return "CombatLoadouts_StatusThrowable".Translate(
                        LoadoutResolver.CountOnPawn(pawn, entry.def), Math.Max(1, entry.count));
                }
                return LoadoutResolver.IsSatisfied(pawn, entry)
                    ? (entry.slot == LoadoutSlot.Apparel
                        ? "CombatLoadouts_StatusWorn".Translate()
                        : "CombatLoadouts_StatusEquipped".Translate())
                    : "";
            }
            return row.thing == null ? "CombatLoadouts_StatusNoInstance".Translate() : "";
        }

        private void ToggleEntry(PawnLoadout loadout, ItemRow row)
        {
            bool added = loadout.Toggle(row.def, row.slot, pawn);
            if (added)
            {
                LoadoutEntry entry = loadout.Find(row.def);
                if (entry != null)
                {
                    if (row.slot == LoadoutSlot.Ammo)
                    {
                        entry.count = Math.Max(1, CECompat.DefaultAmmoCount(pawn, loadout));
                    }
                    else if (row.slot == LoadoutSlot.Weapon && CECompat.IsThrowableWeaponDef(row.def))
                    {
                        entry.count = 1;
                    }
                }
            }
            else
            {
                // Removing an entry should not leave forced apparel behind on the pawn.
                List<Apparel> worn = pawn.apparel?.WornApparel;
                if (worn != null)
                {
                    for (int i = 0; i < worn.Count; i++)
                    {
                        if (worn[i].def == row.def)
                        {
                            pawn.outfits?.forcedHandler?.SetForced(worn[i], false);
                        }
                    }
                }
            }
            RebuildRows();
        }

        private void RebuildRows()
        {
            rows.Clear();
            Map map = pawn?.Map;
            if (map == null)
            {
                return;
            }

            // Count every spawned instance of each apparel/weapon/ammo def on the map.
            // Spawned items plus the contents of player-owned deep containers.
            Dictionary<ThingDef, List<Thing>> candidates = LoadoutResolver.GatherCandidates(pawn);

            HashSet<ThingDef> allowedAmmo = null;
            if (CECompat.IsActive && itemFilter == ItemFilter.Ammo)
            {
                ThingDef weaponDef = GetAmmoWeaponDef(GameComponent_CombatLoadouts.Instance?.GetLoadout(pawn));
                if (weaponDef != null)
                {
                    List<ThingDef> ammoSet = CECompat.GetAmmoDefs(weaponDef);
                    if (ammoSet.Count > 0)
                    {
                        allowedAmmo = new HashSet<ThingDef>(ammoSet);
                    }
                }
            }

            foreach (KeyValuePair<ThingDef, List<Thing>> pair in candidates)
            {
                ThingDef def = pair.Key;
                LoadoutSlot slot;
                if (def.IsApparel)
                {
                    slot = LoadoutSlot.Apparel;
                }
                else if (def.IsWeapon)
                {
                    // Includes CE throwable weapons (grenades, javelins).
                    slot = LoadoutSlot.Weapon;
                }
                else if (CECompat.IsAmmoDef(def))
                {
                    slot = LoadoutSlot.Ammo;
                }
                else
                {
                    slot = LoadoutSlot.Weapon;
                }

                if (slot == LoadoutSlot.Ammo && !CECompat.IsActive)
                {
                    continue;
                }
                if (itemFilter == ItemFilter.Apparel && slot != LoadoutSlot.Apparel)
                {
                    continue;
                }
                if (itemFilter == ItemFilter.Weapons && slot != LoadoutSlot.Weapon)
                {
                    continue;
                }
                if (itemFilter == ItemFilter.Ammo && slot != LoadoutSlot.Ammo)
                {
                    continue;
                }
                if (slot == LoadoutSlot.Ammo && allowedAmmo != null && !allowedAmmo.Contains(def))
                {
                    continue;
                }
                if (!search.filter.Matches(def.label))
                {
                    continue;
                }

                Thing best = LoadoutResolver.FindBest(pawn, def, slot, pair.Value, out string reason);
                int count = 0;
                for (int k = 0; k < pair.Value.Count; k++)
                {
                    Thing thing = pair.Value[k];
                    if (thing != null)
                    {
                        count += thing.stackCount;
                    }
                }
                rows.Add(new ItemRow
                {
                    def = def,
                    thing = best,
                    slot = slot,
                    reason = reason,
                    count = count
                });
            }

            rows.Sort((a, b) => string.Compare(a.def.label, b.def.label, StringComparison.OrdinalIgnoreCase));
        }

        private class ItemRow
        {
            public ThingDef def;
            public Thing thing;
            public LoadoutSlot slot;
            public string reason;
            public int count;
        }
    }
}
