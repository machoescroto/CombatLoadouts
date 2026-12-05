# Combat Kit — design notes

Working name: **Combat Kit** (a.k.a. "armory swap"). Status: design, not implemented.

Goal: give each colonist a **combat kit** (armor + weapon) and a single toggle that swaps
them into it for a raid and back into work clothes afterwards, so they don't pay the
CE bulk/weight penalties while working.

---

## Key discovery: vanilla already does the swap

RimWorld 1.7 (Odyssey) ships `Building_OutfitStand` — and it is almost exactly the
feature described:

- stores **one complete outfit** (items that can be worn together) **+ one weapon**
  (`ThingOwner`, `HeldWeapon`, `TryAddHeldWeapon`);
- is an `IApparelSource`, so pawns can wear directly from it;
- `JobDefOf.UseOutfitStand` → `JobDriver_UseOutfitStand` **swaps** the pawn's current
  outfit/weapon with the stand's contents in one job:
  - removes conflicting worn apparel and puts it on the stand,
  - wears the stand's apparel and calls
    `pawn.outfits.forcedHandler.SetForced(item, true)`,
  - takes the stand's weapon and puts the pawn's old weapon on the stand;
- the swap is **symmetric**: press once → combat gear on; press again → work clothes
  back on, combat gear back on the stand. That is the requested toggle;
- built-in gizmo "Swap outfit" and float-menu "Swap outfit";
- def: `Building_OutfitStand`, 1×1, 35 stuff, research `ComplexFurniture`, storage
  filter `Apparel` + `Weapons`.

Verified present in the installed game (`Data/Odyssey/...Buildings_Furniture.xml`) and in
the 1.7 decompile (`RimWorld/Building_OutfitStand.cs`, `JobDriver_UseOutfitStand.cs`).

**Consequence: do not rebuild the swap system.** Build the automation layer around it:

1. assign a stand to a pawn,
2. a colony-wide / per-pawn "swap kit" trigger,
3. CE integration (loadout + ammo + bulk),
4. alerts and state tracking.

This is a small, feasible mod instead of a large one.

---

## Core loop

1. Player builds one outfit stand per pawn (or per role) and loads it with the combat
   outfit + combat weapon.
2. Player assigns pawn ↔ stand once.
3. Raid warning → press **Arm all** (or a hotkey). Each pawn walks to its stand and
   swaps into the kit.
4. Raid over → press **Disarm all**. Each pawn swaps back; work clothes were waiting on
   the stand.

State must be explicit (`Armed` / `Disarmed` / `Swapping`) so a second press during a
swap doesn't double-swap.

---

## What the mod adds

| Feature | Notes |
|---|---|
| Pawn ↔ stand assignment | saved in a `GameComponent`; exact building reference |
| "Arm all" / "Disarm all" | orders `JobDefOf.UseOutfitStand` for every assigned pawn whose state differs |
| Per-pawn gizmo | "Arm/Disarm kit" |
| State tracking | inferred + explicit flag; survives save/load |
| Alerts | stand missing/destroyed/empty, pawn can't wear an item, kit not ready |
| CE bridge | save/restore `Loadout`, ad-hoc combat loadout, forced-apparel cleanup |
| Bulk readout (optional) | show work vs combat bulk/weight per pawn |
| Fallback (optional) | own `Building_CombatRack` if Odyssey absent |

---

## CE integration (verified in CE source)

1. **Save the pawn's CE loadout** before arming:
   `Loadout previous = pawn.GetLoadout();`
2. On arm, assign a per-pawn combat loadout built from the stand:
   ```csharp
   var lo = new Loadout($"Combat: {pawn.LabelShort}");
   lo.AddSlot(new LoadoutSlot(stand.HeldWeapon.def, 1)); // SlotCount 1 => TakeAndEquip backs off
   lo.adHoc = true;          // auto-manage ammo for the equipped weapon
   lo.adHocMags = 4;
   lo.dropUndefined = false; // never strip the pawn's other items
   pawn.SetLoadout(lo);
   ```
   Without a loadout CE will not **fetch** ammo (`JobGiver_CheckReload` only reloads from
   inventory), so this step is required for sustained combat.
3. On disarm, restore `previous` (`pawn.SetLoadout(previous)`).
4. Apparel: the vanilla swap already calls `forcedHandler.SetForced(..., true)`, which is
   what stops `JobGiver_OptimizeApparel` from removing combat armor. **Bug to fix:** the
   vanilla job never unforces apparel that goes back to the stand, so the forced list
   leaks. On disarm, `SetForced(apparel, false)` for every item moved to the stand.
5. CE refreshes bulk/weight via `Harmony_ThingOwner` (container add/remove) → the stand
   swap should refresh `CompInventory` automatically. If not, call `UpdateInventory()`.
6. Do not add any continuous `JobGiver`. Only order one-shot vanilla jobs.

### Ammo storage

Outfit stands cannot store ammo (`fixedStorageSettings` = Apparel + Weapons only; one
weapon slot). Options:

- rely on CE ad-hoc loadout → pawn fetches ammo from any stockpile after arming (may walk);
- designate a high-priority ammo stockpile next to the stands (MVP-friendly);
- later: extend the rack to accept ammo, or pair each stand with an ammo shelf.

---

## Swap semantics to be aware of

`JobDriver_UseOutfitStand` only transfers apparel that **conflicts** with the stand's
apparel (`ApparelUtility.CanWearTogether`). Non-conflicting layers (e.g. a shirt under a
vest) stay on the pawn. That is usually desirable (low-bulk clothing stays), but it means
the swap is not a full strip.

If a strict "remove everything except the kit" is wanted, add a pre-step that removes
remaining non-kit apparel to the stand — but check stand capacity (one outfit).

Other vanilla guards already handled: `PawnCanWear`, `HasPartsToWear`, biocoding,
`PawnCanWieldWeapon`, work-tag restrictions, manipulation capacity. Pawns silently skip
items they can't use — the mod should surface that as an alert.

---

## Data model (sketch)

`GameComponent_CombatKits : GameComponent`
- `Dictionary<Pawn, Building_OutfitStand> assignedStands`
- `Dictionary<Pawn, KitState> states` (`Disarmed`, `Arming`, `Armed`, `Disarming`)
- `Dictionary<Pawn, Loadout> savedLoadouts` (CE only; null when CE absent)
- `ExposeData` with `Scribe_References` / `Scribe_Collections`

Storing a `Building` reference is save-safe (deep-scribed by reference). Handle
`Destroyed`/`DeSpawned` (stand destroyed or minified) → clear assignment + alert.

---

## UI / triggers

- **MVP:** a gizmo on each assigned stand: "Swap assigned pawn"; a gizmo on the pawn:
  "Swap kit".
- **Then:** colony-wide button ("Arm all"/"Disarm all") in a small `MainTabWindow` or a
  `MainButtonDef`; hotkey.
- Alert: "Combat kit not ready" listing pawns without a stand / with an empty stand.
- Optional: label stands with the pawn's name automatically.

Draft interaction: a drafted pawn can still be ordered to use a stand, but will path
oddly. Decide whether "Arm" temporarily undrafts and re-drafts (default: no auto-draft;
arm before drafting). Make it a setting.

---

## Milestones

1. **M1 — vanilla swap automation (no CE code)**
   assignment, per-pawn gizmo, state, alert. Test on 1.7.
2. **M2 — CE bridge**
   save/restore loadout, ad-hoc combat loadout, forced-apparel cleanup, ammo verify.
3. **M3 — colony controls**
   arm/disarm all, hotkey, stand labels, kit-readiness alert.
4. **M4 — optional**
   strict strip, ammo storage, sidearm/second stand, non-Odyssey `Building_CombatRack`,
   bulk readout.

---

## Risks / open questions

- **Odyssey dependency.** `Building_OutfitStand` is Odyssey content. Installed here, but
  the mod should either require Odyssey or ship its own rack. Decide at M4.
- **One weapon only.** Sidearm/melee/shield need a second stand or custom rack.
- **Stand is 1×1 and cheap**, so one per pawn is practical.
- **Strict strip vs layer-conflict swap** — affects the job design.
- **Draft coupling** — arm before drafting vs auto-undraft/re-draft.
- CE 1.7 not released; CE bridge is testable only against a locally built `1.7-Test` or
  after release. Design against the 1.6 API documented in `CombatExtended-NOTES.md`.
