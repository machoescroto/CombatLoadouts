# Combat Kit — build plan

Target: **RimWorld 1.7.5028**, vanilla first (Core + Harmony; no DLC required). Combat
Extended integration is **deferred** until CE ships a working 1.7 build.

Concept: per-pawn combat kit stored on a **custom combat-kit stand**; one toggle swaps the
pawn into armor + weapon(s) for a raid and back into work clothes afterwards. Full rationale
and the vanilla-stand limits: `DESIGN-CombatKit.md`. CE research:
`Research Resources/CombatExtended-NOTES.md`.

---

## 0. Status snapshot

| Area | State |
|---|---|
| Game | 1.7.5028 rev893 installed, .NET 10, Odyssey present |
| Tooling | .NET SDK 10.0.404, ilspycmd 11.2.0, git 2.56.1 |
| Decompile | `C:\Users\felip\dev\rimworld-decompiled` (read-only reference) |
| Workspace | `...\RimWorld Modding`, git `main`, clean |
| Docs | `AGENTS.md`, `DEPENDENCIES.md`, `DESIGN-CombatKit.md`, CE notes |
| Mod project | **not created** |
| Local mods folder | **exists** at `<game root>\Mods` (1.7 path), empty, writable |
| Dev mode | **on** (`Prefs.xml` → `<devMode>True</devMode>`), `logVerbose` off |
| Last played | 1.7.5028; active profile is 103 mods, no CE |
| CE | 1.6 install only; not active; no 1.7 release → out of scope now |

**1.7 path change:** local mods live in `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods`,
not in the LocalLow save folder. `GenFilePaths.ModsFolderPath` calls
`GetOrCreateModsFolder("Mods")`, which resolves to the game root and creates the folder.
Runtime logs are in `...\RimWorld by Ludeon Studios\Logs\Player.log`.

---

## 1. Review findings / corrections

- [x] Concept validated against vanilla 1.7: `Building_OutfitStand` +
  `JobDriver_UseOutfitStand` already perform a symmetric apparel+weapon swap.
- [x] **Vanilla stand is not sufficient.** In-game testing shows it behaves as clothing
  **or** weapon storage, not a combined kit. Code confirms one outfit max
  (`HasRoomForApparelOfDef`), one weapon max (`holdingWeaponCached`), default filter blocks
  weapons, no ammo, no assignment, and a hardcoded private swap job.
- [x] **Decision: build a custom stand** + custom swap job; use vanilla only as behavioral
  reference. See `DESIGN-CombatKit.md`.
- [x] CE conflict analysis done; integration recipe documented (deferred).
- [x] **Corrected a wrong assumption:** 1.7 has **no `About/Manifest.xml`**. Verified there
  is no Manifest parser in `Verse.ModMetaData` and no such file in the game folder.
- [x] **Corrected the Mods/log paths for 1.7.** Local mods are under the game root; logs are
  under `Logs\Player.log`. `AGENTS.md` and `DEPENDENCIES.md` updated.
- [x] Confirmed there is no CE 1.7 release; the installed CE copy is 1.6-only and inactive.
- [ ] The current profile has 103 mods. It must not be the test baseline; create a clean
  1.7 dev profile (Core + DLCs + Harmony) for mod testing.

---

## 2. Locked decisions

- Mod files live in `C:\Users\felip\OneDrive\Área de Trabalho\RimWorld Modding\<ModName>\`.
- Decompiled game and build artifacts stay outside that folder.
- Single-version 1.7 mod: flat layout, no `LoadFolders.xml`.
- **Ship our own `Building_CombatKitStand` and `JobDriver_SwapCombatKit`.** Do not use
  `Building_OutfitStand` as the core container and do not patch its private swap method.
- No DLC requirement: the stand works in Core + Harmony.
- **Our stand is standalone; the Odyssey outfit stand is out of scope.** Never patch, replace,
  hide, subclass or integrate with `Building_OutfitStand`; our def, texture and jobs must never
  reference Odyssey assets or JobDefs, so the mod works with the DLC disabled and leaves the
  vanilla stand untouched.
- Do **not** add continuous job givers; only order one-shot swap jobs.
- Do not copy decompiled Ludeon code or CE code into the mod; reimplement behavior.
- CE is a soft, later integration; never a hard dependency.
- Git identity stays `Opencode <opencode@example.com>`.

---

## 3. Open decisions (block Phase 2/3)

| # | Decision | Options | Recommendation |
|---|---|---|---|
| D1 | Mod name + packageId | e.g. `Combat Kit` / `felip.CombatKit` | pick before scaffolding; packageId is painful to change |
| D2 | Stand footprint + model | 1×1 with virtual slots vs 1×2 locker vs 2×1 bench | **1×2 locker** for readable art and 2 weapons + ammo; finalize before art |
| D3 | Storage model | free filtered container vs explicit typed slots | **filtered `ThingOwner` with hard caps** (simpler, storage-tab friendly); typed slots only if UI demands it |
| D4 | Swap strictness | layer-conflict swap vs strict strip | conflict swap default; strict strip as an option |
| D5 | Stand ownership | one pawn per stand vs shared stands | one pawn per stand for M1 |
| D6 | Draft behaviour | arm while drafted vs auto-undraft/re-draft | no auto-draft; setting later |
| D7 | Second weapon meaning | backup on stand vs CE inventory vs sidearm slot | v1: stays on stand until manually equipped; revisit with CE |
| D8 | Language | English only vs English + Portuguese | English only first; keys externalised |
| D9 | Stand distinctness | distinct 1×2 locker vs a simpler 1×1 stand | **distinct 1×2 locker** with its own name/sprite; the richer kit is the point |

---

## 4. Phase 0 — Workspace hygiene

- [x] Local mods folder exists at `<game root>\Mods`; created by the game on launch.
- [x] Dev Mode is on.
- [ ] Create a clean 1.7 test profile: Core + DLCs + Harmony. Keep the 103-mod profile for
      normal play; do not use it to diagnose this mod.
- [ ] Confirm the game launches 1.7 once and `Logs\Player.log` is clean before adding our mod.
- [ ] Decide D1 (name/packageId) and create the mod folder.

**Exit:** game runs 1.7 vanilla, dev mode on, empty local Mods folder exists.

---

## 5. Phase 1 — Scaffold + smoke test

### Folder layout

```
<ModName>\
├─ About\
│  ├─ About.xml
│  └─ Preview.png            (later; placeholder ok)
├─ Assemblies\               (build output, gitignored)
├─ Defs\
│  └─ ThingDefs_Buildings\
│     └─ Building_CombatKitStand.xml
├─ Languages\English\Keyed\
│  └─ <ModName>.xml
├─ Source\
│  ├─ <ModName>.csproj
│  ├─ <ModName>Mod.cs        (Mod subclass + Harmony bootstrap)
│  ├─ Building_CombatKitStand.cs
│  ├─ JobDriver_SwapCombatKit.cs
│  └─ ...
├─ Textures\Things\Building\CombatKitStand\
│  └─ placeholder.png
└─ .gitignore                (repo-level one already covers bin/obj)
```

### Tasks

- [ ] `About/About.xml`:
  - `name`, `author`, `packageId` (D1), `supportedVersions` → `1.7`,
    `description`, `modIconPath`, `modDependencies` → `brrainz.harmony`.
  - No `Manifest.xml`, no `LoadFolders.xml`, no Odyssey dependency.
- [ ] `<ModName>.csproj` (SDK style):
  - `net10.0`, `AssemblyName` = mod name, `LangVersion` latest, nullable off.
  - References with `Private=false`:
    - `Assembly-CSharp.dll`, `RimWorld.dll`, `UnityStubs.dll` from the game root,
    - `0Harmony.dll` from the 1.7 workshop Harmony folder.
  - Post-build copy `$(TargetPath)` → `..\Assemblies\`.
  - `bin/obj` stay gitignored.
- [ ] Harmony bootstrap: `[StaticConstructorOnStartup]` → `new Harmony("<packageId>")` +
  `PatchAll()`; log a version line.
- [ ] Junction the game to the source folder (1.7 path):
  ```powershell
  New-Item -ItemType Junction `
    -Path "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods\<ModName>" `
    -Target "C:\Users\felip\OneDrive\Área de Trabalho\RimWorld Modding\<ModName>"
  ```
  Game root\Mods is writable for this user; no elevation needed as of today.
- [ ] Build (`dotnet build`), launch 1.7, enable the mod, check `Logs\Player.log`.
- [ ] Commit scaffold.

**Exit:** mod appears in the mod list, loads with no errors, Harmony init line in the log.

### Smoke-test patch (throwaway)

- [ ] Postfix `Pawn.GetGizmos` adding one harmless "Combat Kit OK" gizmo that logs on click.
- [ ] Confirms Harmony + gizmo + reference setup before real features.

---

## 6. Phase 2 — M1: the custom stand exists

Goal: a buildable, haulable container that can hold a full kit, saves/loads, and minifies.
**No swap job and no CE code in this phase.**

### Def + building

- [ ] `Building_CombatKitStand : Building` (new class, not a subclass of
  `Building_OutfitStand`).
  - `ThingOwner<Thing> holder` for contents, deep-saved.
  - `StorageSettings settings` + `fixedStorageSettings` allowing Apparel + Weapons (ammo
    added only by the CE patch later).
  - Implement `IThingHolder`, `IStoreSettingsParent`, `IHaulDestination`, `IHaulSource`,
    `IApparelSource`, `ISearchableContents`.
  - `Accepts(Thing)`: one complete outfit (mutually wearable), up to two weapons, no
    duplicate weapon-in-slot; reject everything else.
  - `Notify_ItemAdded` / `Notify_ItemRemoved` refresh cached state and CE bulk if present.
- [ ] XML def `CombatKit_Stand` (ThingDef; `thingClass` = `Building_CombatKitStand`):
  stuff-built, 1×2 (D2), 60 stuff, `WorkToBuild 500`, research `ComplexFurniture`,
  `designationCategory Furniture`, `uiOrder 2050`. Own texture; no `MayRequire`, no Odyssey
  references.
- [ ] Verify with **Odyssey disabled**: the stand builds, stores gear and saves/loads with no
  missing-def errors.
- [ ] Verify with **Odyssey enabled**: our stand appears and works, the vanilla outfit stand is
  untouched, and there are no def/JobDef collisions in `Logs\Player.log`.
- [ ] Placeholder texture under `Textures\Things\Building\CombatKitStand\` (simple PNG).
- [ ] Contents tab: reuse `ITab_ContentsBase` shape with a custom `ITab_ContentsCombatKitStand`
  (vanilla one casts to `Building_OutfitStand` and will not work).
- [ ] `GetInspectString` shows assigned pawn + contents summary.
- [ ] `DeSpawn`/`Destroy`/minify: drop contents like the vanilla stand; never lose items.

### Assignment plumbing (data only)

- [ ] `KitState` enum: `Disarmed`, `Arming`, `Armed`, `Disarming`, `Broken`.
- [ ] `CombatKitManager : GameComponent`
  - `Dictionary<Pawn, Building_CombatKitStand> assignments`
  - `Dictionary<Pawn, KitState> states`
  - `ExposeData` with `Scribe_Collections` (references + enum as byte).
  - Validation pass on load and every ~250 ticks; enforce one stand per pawn and one pawn
    per stand.

### M1 acceptance

- [ ] Build the stand, haul in armor + two weapons, contents persist through save/load.
- [ ] Three outfits cannot be stored (second conflicting outfit is rejected).
- [ ] Minify/reinstall keeps contents; destroying drops them.
- [ ] No errors in `Logs\Player.log`.

---

## 7. Phase 3 — M2: single-pawn swap job

Goal: assign one pawn, swap both ways, survive save/load, alert when broken.

### Assignment UI

- [ ] Stand gizmo: "Assign colonist…" opens a dialog listing free, capable colonists;
  "Unassign" when set.
- [ ] Pawn gizmo: "Combat kit: <stand>" / "Assign combat kit…" (free stands on the same map).
- [ ] Reject pawns that cannot wear/wield (violent incapacity, no manipulation) with a clear
  message.
- [ ] Prevent assigning a stand that is destroyed, forbidden or unreachable.

### Swap job

- [ ] `JobDriver_SwapCombatKit` (new; modeled on the vanilla behavior, not copied):
  - `Notify_Starting` computes kit apparel wearable by the pawn and conflicting worn apparel.
  - Toils: goto stand → equip delay → transfer.
  - Transfer removes conflicting worn apparel, wears kit apparel, forces kit apparel, equips
    the primary weapon, stores the old weapon and removed apparel on the stand.
  - Overflow: drop beside the stand and emit a message/alert.
- [ ] `pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefOf.SwapCombatKit, stand), JobTag.Misc)`.
- [ ] On completion, flip `Arming → Armed` / `Disarming → Disarmed`.
- [ ] On job end without transfer (interrupt, path fail), revert state and alert.
- [ ] Second press while `Arming`/`Disarming` is ignored.
- [ ] Clear `forced` on apparel returned to the stand (fix the vanilla leak in our code).

### Alerts

- [ ] `Alert_CombatKitNotReady : Alert` — assigned pawn has no valid stand, stand is empty,
  destroyed, unreachable, state `Broken`, or a kit item cannot be worn/wielded.
- [ ] Clicking the alert jumps to the first problem pawn/stand.

### M2 acceptance

- [ ] One pawn ↔ one stand; swap; armor + weapon move; swap back; clothes return.
- [ ] Save → load mid-armed → state and contents intact.
- [ ] Interrupted swap recovers to the previous state.
- [ ] Destroy the stand → alert appears; reassigning works.
- [ ] No errors in `Logs\Player.log`.

---

## 8. Phase 4 — M3: colony controls + robustness

- [ ] `MainButtonDef` + `MainTabWindow_CombatKit`:
  - list assignments with state, distance, stand status;
  - buttons: **Arm all**, **Disarm all**, **Swap selected**, **Reassign**.
- [ ] Hotkey via `MainButtonDef.hotKey` (`KeyBindingDef`).
- [ ] Per-stand gizmo: "Swap assigned pawn".
- [ ] Auto-label stands (`"Kit: <pawn>"`) when assigned, restore on unassign.
- [ ] Setting: auto-undraft → swap → re-draft (D6), default off.
- [ ] Handle pawns on caravans / other maps: skip with a clear status, never order jobs across
  maps.
- [ ] Pawn death, downed, captured, caravan, map change; stand destroyed/minified/forbidden/
  on fire.
- [ ] `Resync` gizmo + inference from stand contents when the player edits the stand manually.

**Exit:** one click arms/disarms the whole colony; hotkey works; no cross-map errors.

---

## 9. Phase 5 — M4: power features and polish

- [ ] Strict-strip option (D4): after the swap, move remaining non-kit apparel to the stand if
  it fits, else leave it and warn.
- [ ] Second weapon / sidearm semantics (D7) and shield handling.
- [ ] Empty/partial stand handling: allow a kit with only armor or only a weapon; alert only on
  missing pieces the player expected.
- [ ] Multi-pawn shared stands (D5) if desired.
- [ ] Custom art (stand + gizmo icons), `Preview.png`.
- [ ] Localization: move all strings to `Languages/English/Keyed/<ModName>.xml`.

---

## 10. Phase 6 — CE integration (deferred; blocked on CE 1.7)

Do not start until CE has a working 1.7 build (release or a locally built `1.7-Test`).

- [ ] Add a CE test profile (Harmony + CE + our mod).
- [ ] Detection helper:
  `ModLister.GetActiveModWithIdentifier("CETeam.CombatExtended", ignorePostfix: true)`.
- [ ] Decide reference strategy: compile-time ref with every CE touch guarded, or a
  reflection bridge. Start with guarded compile-time; fall back to reflection if load fails.
- [ ] Add the ammo category to the stand filter through a gated patch
  (`PatchOperationFindMod` / `IfModActive`), never in the core def.
- [ ] On arm:
  - save `Loadout previous = pawn.GetLoadout()`;
  - build a per-pawn combat loadout: weapon slot + `adHoc = true`, `adHocMags`,
    `dropUndefined = false`;
  - `pawn.SetLoadout(combat)`.
- [ ] On disarm: restore `previous`.
- [ ] Verify CE fetches ammo for the equipped weapon; add an alert if no reachable ammo
  stockpile.
- [ ] Verify bulk/weight refresh after the swap (`CompInventory` / `UpdateInventory`).
- [ ] Optional: show work vs combat bulk/weight in the UI.
- [ ] `About.xml`: no CE dependency; add `loadAfter CETeam.CombatExtended` only.
- [ ] Test with CE active and inactive (same save if possible).
- [ ] No XML compat patch expected beyond the ammo filter; if one is needed, use
  `Compat/CombatExtended/...` + `IfModActive` per `CombatExtended-NOTES.md`.

**Exit:** arming updates the CE loadout, ammo is fetched, disarming restores the previous
loadout, no CE errors when CE is absent.

---

## 11. Phase 7 — Release

- [ ] Final `About.xml` (description, `modIconPath`, `supportedVersions` 1.7).
- [ ] `Preview.png` (Steam-friendly).
- [ ] Version constant in code; changelog.
- [ ] Package zip: `About/`, `Assemblies/`, `Defs/`, `Languages/`, `Textures/` — no
  `Source/`, `bin/`, `obj/`, no game/Harmony DLLs.
- [ ] Test on a fresh save and on a save created before the mod was added.
- [ ] README with usage; no DLC requirement.
- [ ] License/credits (own code; no copied CE or Ludeon code).
- [ ] Optional Steam Workshop upload.

---

## 12. Test matrix

| # | Scenario | Expected |
|---|---|---|
| T1 | Build stand, haul in armor + 2 weapons | all stored; filter works |
| T2 | Attempt 3 conflicting outfits | second outfit rejected |
| T3 | Assign 1 pawn, swap, swap back | armor/weapon round-trip |
| T4 | 5 pawns, arm all, disarm all | all swap, no job spam |
| T5 | Save/load mid-armed | state and contents preserved, no drift |
| T6 | Save/load mid-swap | no stuck `Arming`/`Disarming` |
| T7 | Stand destroyed while assigned | alert, contents drop, no null-ref |
| T8 | Pawn dies while armed | cleanup, stand re-assignable |
| T9 | Pawn incapable of violence / no manipulation | assignment blocked with message |
| T10 | Biocoded / child-only apparel on stand | job skips it; mod reports |
| T11 | Stand unreachable / forbidden | job not ordered, alert |
| T12 | Pawn on caravan / other map | skipped, no cross-map job |
| T13 | Manual stand use (vanilla storage tab) | mod detects/resyncs or warns |
| T14 | Minify/reinstall stand | contents intact |
| T15 | CE active: arm | loadout set, ammo fetched, bulk updated |
| T16 | CE active: disarm | previous loadout restored |
| T17 | CE absent | no CE types touched, no errors |
| T18 | Odyssey disabled: build/load/save our stand | works with no missing defs or DLC assets |
| T19 | Odyssey enabled: our stand + vanilla stand | our stand works; vanilla stand unchanged; no collisions |

---

## 13. Risks

- **Custom swap job is the main risk.** Transfers, reservations, interruptions and save/load
  must all be handled explicitly; there is no vanilla job to fall back on.
- **State drift** if the player edits the stand manually. Mitigate with resync (Phase 4).
- **Two weapons + ammo** — the pawn still has one equipment slot; define what the extras mean.
- **Art and footprint** — decide D2 before building textures.
- **1.7 API drift** — compile early; verify every vanilla member against the decompile.
- **CE 1.7 unknown** — its loadout API may change; keep CE code isolated behind one bridge
  class.
- **Mod list** — use a clean dev profile, not the 103-mod normal profile.
- **Odyssey non-interference** — our def never depends on or modifies Odyssey content; test
  with the DLC both on and off so the vanilla stand is never affected.
- **Licence** — do not paste decompiled Ludeon or CE code; write original implementations.

---

## 14. Out of scope (do not build)

- A new loadout/tag/inventory system.
- Custom job givers that continuously move items.
- Patching or sub-classing `Building_OutfitStand` as the core container.
- Replacing, hiding, disabling or integrating with the Odyssey outfit stand.
- Copying vanilla/CE decompiled code.
- Bundling Harmony or game DLLs.
- CE compatibility before CE 1.7 exists.

---

## 15. Definition of done (v1, vanilla)

A player can build one combat-kit stand per colonist, load each with a combat outfit + weapon,
assign each pawn, press **Arm all** before a raid, and press **Disarm all** afterwards — with
correct round-trip, save/load safety, clear alerts for broken kits, and no errors in
`Logs\Player.log`.

The mod requires only Core + Harmony and does not touch the Odyssey outfit stand. With Odyssey
installed the vanilla stand keeps working exactly as before.
