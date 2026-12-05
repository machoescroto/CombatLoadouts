# Combat Kit — design notes

Working name: **Combat Kit** (a.k.a. "armory swap"). Status: design; pivot to a **custom kit
stand** (2026-12-05).

Goal: give each colonist a **combat kit** (armor + weapon + ammo) and a single toggle that
swaps them into it for a raid and back into work clothes afterwards, so they don't pay the
CE bulk/weight penalties while working.

---

## Design pivot: own the stand instead of borrowing Odyssey's

### What we originally found

RimWorld 1.7 (Odyssey) ships `Building_OutfitStand`, which already does a symmetric
apparel + weapon swap:

- stores one complete outfit (items that can be worn together) + one weapon
  (`ThingOwner`, `HeldWeapon`, `TryAddHeldWeapon`);
- is an `IApparelSource`, so pawns can wear directly from it;
- `JobDefOf.UseOutfitStand` → `JobDriver_UseOutfitStand` swaps the pawn's current
  outfit/weapon with the stand's contents in one job;
- the swap is symmetric: press once → combat gear on; press again → work clothes back on;
- def: `Building_OutfitStand`, 1×1, 35 stuff, research `ComplexFurniture`.

Verified in the installed game (`Data/Odyssey/.../Buildings_Furniture.xml`) and in the 1.7
decompile (`RimWorld/Building_OutfitStand.cs`, `JobDriver_UseOutfitStand.cs`).

### Why it is not enough (verified limits)

In-game testing showed the vanilla stand behaves, in practice, as **either a clothing stand
or a weapon stand** — not as a combined armory locker. The source explains the friction:

- **Default filter is clothing-only.** `OutfitStandBase.defaultStorageSettings` allows
  `Apparel` and explicitly disallows `Weapons` (and `ApparelUtility`). `fixedStorageSettings`
  permits weapons, but the player must edit each stand's storage filter before haulers will
  bring a weapon; there is no pawn job for placing a weapon on the stand.
- **One outfit, by design.** `HasRoomForApparelOfDef` rejects any apparel that
  `ApparelUtility.CanWearTogether` says conflicts with an item already stored, so the stand
  cannot hold a work set and a combat set, or spare clothing.
- **One weapon, hard-capped.** `holdingWeaponCached` / `TryAddHeldWeapon` allow exactly one
  weapon. No sidearm, no melee backup, no shield.
- **No ammo storage.** The fixed filter is Apparel + Weapons only, which blocks CE ammo and
  magazines.
- **No ownership or assignment.** Nothing links a stand to a pawn; the player must pick the
  stand and then pick the pawn every time.
- **The swap job is tied to the vanilla building.** `JobDriver_UseOutfitStand` casts
  `job.targetA.Thing` to `Building_OutfitStand`, and `DoTransfer` plus the storage fields are
  private. A custom building cannot use the vanilla job, and subclassing does not help
  because the useful members are not `protected`/`virtual`.
- **Vanilla swap is layer-conflict only.** It transfers only apparel that conflicts with the
  kit (`CanWearTogether`); non-conflicting work layers stay on the pawn.
- **Forced-apparel leak.** The job calls `SetForced(..., true)` on kit apparel but never
  clears `forced` on apparel that goes back to the stand.
- **1×1 and one outfit** makes "one stand per pawn" cheap, but it still cannot hold the kit
  plus the pawn's returned work gear without immediately overflowing.

**Decision: build our own stand and our own swap job.** Keep vanilla only as behavioral
reference; do **not** copy its decompiled code (see licence note in `PLAN.md`).

### Coexistence with the Odyssey stand

Our stand is a **separate, additive building — not a replacement or a patch of the Odyssey
one**:

- It ships its own `ThingDef` (`CombatKit_Stand`), its own texture under our mod folder, and
  its own `Building` class and JobDef/JobDriver. It never references Odyssey defs, textures or
  jobs, so it loads and works in Core + Harmony with **no DLC installed**.
- With Odyssey active both defs exist independently and both appear in the build menu, so the
  player chooses:
  - **Odyssey outfit stand** — cheap 1×1, one outfit + one weapon, vanilla behavior;
  - **Combat Kit stand** — our richer locker (armor + weapons + ammo under CE) with
    assignment and colony-wide arm/disarm.
- We do **not** hide or disable the vanilla stand when Odyssey is present. The choice belongs
  to the player. (A future optional setting could hide one for a tidier menu, but it is not
  planned.)
- No `MayRequire` on our def, no Odyssey dependency in `About.xml`. Compatibility is implicit:
  nothing we build collides with `Building_OutfitStand` or `JobDefOf.UseOutfitStand`.
- If our mod is removed from a save, our stands disappear and their contents drop like any
  destroyed container; the Odyssey stand and the player's gear are unaffected.

---

## Core loop

1. Player builds one **combat kit stand** per pawn and loads it with the combat outfit,
   weapon(s) and (optionally) ammo.
2. Player assigns pawn ↔ stand once.
3. Raid warning → press **Arm all** (or a hotkey). Each pawn walks to its stand and swaps
   into the kit.
4. Raid over → press **Disarm all**. Each pawn swaps back; work clothes were waiting on
   the stand.

State must be explicit (`Armed` / `Disarmed` / `Swapping` / `Broken`) so a second press
during a swap doesn't double-swap.

---

## Custom stand specification

### Building

`Building_CombatKitStand : Building` — a deep-container locker, not a map storage shelf.

- `ThingOwner<Thing>` for contents (apparel + weapons + optional ammo), deep-saved.
- `StorageSettings` with a fixed filter of **Apparel + Weapons** (plus an ammo category when
  CE is present), and hard capacity rules:
  - one complete outfit (all apparel must be mutually wearable);
  - up to **two weapons** (primary + sidearm/melee backup) — or one plus a shield, decided
    when the job is written;
  - **ammo/magazines when CE is present** — ammo is a CE-only capability, injected by the CE
    bridge (the core def stores Apparel + Weapons only).
- Implements the same useful interfaces as the vanilla stand: `IThingHolder`,
  `IStoreSettingsParent`, `IHaulDestination`, `IHaulSource`, `IApparelSource`,
  `ISearchableContents`, plus a custom contents tab.
- Assignment stored on the building (or in the manager) so it survives save/load and
  minification.
- Def: `CombatKit_Stand` (ThingDef; `thingClass` = `Building_CombatKitStand`), 1×2 (or 2×1),
  stuff-built, research `ComplexFurniture`, no DLC requirement. Art starts as a placeholder
  core texture; real custom art later.

### Swap job

`JobDriver_SwapCombatKit` — written from scratch, modeled on the vanilla behavior but not
copied:

1. **Pre-compute** which kit apparel the pawn can wear (`PawnCanWear`, `HasPartsToWear`,
   biocoding) and which worn apparel conflicts.
2. Remove conflicting worn apparel and place it on the stand.
3. Wear kit apparel and call `pawn.outfits.forcedHandler.SetForced(item, true)`.
4. Equip the stand's primary weapon, putting the pawn's old weapon back on the stand
   (`equipment.MakeRoomFor`).
5. Store all removed apparel on the stand; if the stand is full, drop beside it and alert.
6. Optional strict-strip mode: move all remaining non-kit apparel to the stand if it fits.
7. On disarm, call `SetForced(item, false)` for every item returned to the stand.

### Assignment and state

`GameComponent_CombatKits`

- `Dictionary<Pawn, Building_CombatKitStand> assignments` (one pawn ↔ one stand).
- `Dictionary<Pawn, KitState> states` (`Disarmed`, `Arming`, `Armed`, `Disarming`, `Broken`).
- `Dictionary<Pawn, Loadout> savedLoadouts` (CE only; null when CE absent).
- Validation pass on load and periodically: destroyed/minified/forbidden/unreachable stand,
  dead/captured/caravan pawn → `Broken` + alert, clear or keep the assignment for repair.
- `ExposeData` with `Scribe_References` / `Scribe_Collections`.

### UI / triggers

- **MVP:** gizmos on the stand ("Swap assigned pawn") and on the pawn ("Swap kit"); a dialog
  to assign a pawn to a stand.
- **Then:** colony-wide **Arm all / Disarm all** via `MainButtonDef` + `MainTabWindow_CombatKit`
  and a hotkey. The window lists assignments, states, distance and stand health.
- Alerts: "Combat kit not ready" (no stand, empty stand, missing expected items, unreachable,
  broken state, pawn cannot wear/wield an item).
- Optional: auto-label stands with the pawn's name.
- Draft behaviour: default does not auto-undraft; a setting can undraft → swap → re-draft.

---

## CE integration (verified recipe from CE source; still deferred)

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
4. Apparel: the swap job must force kit apparel; the disarm path must unforce it. This is now
   our own code, so fix the vanilla leak directly.
5. CE refreshes bulk/weight via `Harmony_ThingOwner` (container add/remove). Our stand's
   `ThingOwner` should trigger the same refresh; verify `CompInventory.UpdateInventory()`
   after a swap.
6. Do not add any continuous `JobGiver`. Only order one-shot swap jobs.

### Ammo storage

The custom stand can store ammo directly (unlike vanilla), but CE types must stay isolated
behind the CE bridge. Until CE 1.7 ships:

- keep the ammo category out of the core def;
- add it through a gated `PatchOperation` / `MayRequire` only when CE is active;
- MVP without CE: no ammo concept at all.

---

## Swap semantics to be aware of

- **Layer conflicts are normal.** A shirt under a vest does not conflict, so it stays on the
  pawn unless strict-strip is enabled.
- **One outfit on the stand.** The stand holds the *other* set; the swap swaps them. Capacity
  must accommodate the returned set (same size by definition).
- **Two weapons on the stand, one equipped.** A pawn has a single equipment slot. The second
  weapon is a backup (or CE inventory item) and does not get equipped automatically.
- **Vanilla guards to reimplement:** `PawnCanWear`, `HasPartsToWear`, biocoding,
  `PawnCanWieldWeapon`, work-tag restrictions, manipulation capacity. Pawns silently skip
  items they can't use — surface that as an alert.
- **Interrupted jobs** must roll state back to the previous state, never leave `Arming`
  stuck.

---

## UI / data model summary

- `Building_CombatKitStand` owns contents + assignment.
- `GameComponent_CombatKits` owns pairings, states, saved CE loadouts, validation.
- `JobDriver_SwapCombatKit` does the physical swap.
- `Alert_CombatKitNotReady` reports broken/empty/unreachable kits.
- Optional `MainTabWindow_CombatKit` + `MainButtonDef` for colony controls.

---

## Milestones

1. **M1 — stand exists**: XML def + placeholder texture + `Building_CombatKitStand` with
   `ThingOwner`, storage filter, inspect string, contents tab, save/load. Place, haul in
   apparel + weapons + ammo, minify, save/load. Verify it works with Odyssey disabled and that
   both stands appear when Odyssey is enabled. No swap job yet.
2. **M2 — single-pawn swap**: assignment UI + `JobDriver_SwapCombatKit` + explicit state,
   round-trip apparel and one weapon. Forced-apparel set/clear. Test on 1.7 vanilla.
3. **M3 — colony controls and safety**: Arm all / Disarm all, hotkey, alerts, multi-pawn,
   save/load mid-swap, broken-stand handling, pawn death/caravan/map change.
4. **M4 — power features**: strict strip option, second weapon/sidearm, shield handling,
   resync when the player edits the stand manually, labels, custom art (distinct sprite, no
   Odyssey assets).
5. **M5 — CE bridge** (deferred until CE 1.7): ammo storage, loadout save/restore, ad-hoc
   combat loadout, bulk refresh, ammo-fetch verification.

---

## Risks / open questions

- **Custom job complexity.** Better than patching a private vanilla method, but it is the
  core risk: transfer, interruption, reservations and save/load all need care.
- **Art.** Need at least one placeholder texture that ships with the mod; do not reference
  Odyssey textures if the mod is DLC-independent.
- **Two weapons vs one.** Decide what the second slot means (backup in stand vs inventory)
  before writing the job.
- **Strict strip vs layer-conflict swap** — affects the job design.
- **Draft coupling** — arm before drafting vs auto-undraft/re-draft (default: no auto).
- **CE 1.7 not released**; CE bridge is testable only against a local `1.7-Test` build or
  after release. Design against the 1.6 API documented in `CombatExtended-NOTES.md`.
- **Save compatibility.** Custom `ThingOwner` contents and assignment references must be
  deep-scribed; never store a `Pawn` reference without null checks after load.
