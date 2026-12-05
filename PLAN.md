# Combat Kit — build plan

Target: **RimWorld 1.7.5028**, vanilla first. Combat Extended integration is **deferred**
until CE ships a working 1.7 build.

Concept: per-pawn combat kit stored on a vanilla **outfit stand**; one toggle swaps the
pawn into armor + weapon for a raid and back into work clothes afterwards. Full rationale
and CE research: `DESIGN-CombatKit.md`, `Research Resources/CombatExtended-NOTES.md`.

---

## 0. Status snapshot

| Area | State |
|---|---|
| Game | 1.7.5028 rev893 installed, .NET 10, Odyssey present |
| Tooling | .NET SDK 10.0.404, ilspycmd 11.2.0, git 2.56.1 |
| Decompile | `C:\Users\felip\dev\rimworld-decompiled` (read-only reference) |
| Workspace | `...\RimWorld Modding`, git `main`, clean, 5 commits |
| Docs | `AGENTS.md`, `DEPENDENCIES.md`, `DESIGN-CombatKit.md`, CE notes |
| Mod project | **not created** |
| Local mods folder | **does not exist** |
| Dev mode | **off** |
| Last played | 1.6.4871 (stale `ModsConfig.xml`, 221 mods) |
| CE | 1.6 only in mod list; no 1.7 release → out of scope now |

---

## 1. Review findings / corrections

- [x] Concept validated against vanilla 1.7: `Building_OutfitStand` +
  `JobDriver_UseOutfitStand` already perform the symmetric apparel+weapon swap.
- [x] CE conflict analysis done; integration recipe documented (deferred).
- [x] **Corrected a wrong assumption:** 1.7 has **no `About/Manifest.xml`**. Verified there
  is no Manifest parser in `Verse.ModMetaData` and no such file in the game folder.
  `AGENTS.md` and `DEPENDENCIES.md` were fixed.
- [x] Confirmed there is no CE 1.7 release; `1.7-Test` is WIP and its humanlike inventory
  wiring is incomplete.
- [ ] The user's `ModsConfig.xml` is a 1.6 list with 221 mods and Prepatcher; it must not
  be used to test a 1.7 mod. Create a clean 1.7 dev profile.

---

## 2. Locked decisions

- Mod files live in `C:\Users\felip\OneDrive\Área de Trabalho\RimWorld Modding\<ModName>\`.
- Decompiled game and build artifacts stay outside that folder.
- Single-version 1.7 mod: flat layout, no `LoadFolders.xml`.
- Use **vanilla outfit stands** as the gear container; do not rebuild the swap system.
- Do **not** add continuous job givers; only order the vanilla `UseOutfitStand` job.
- CE is a soft, later integration; never a hard dependency.
- Git identity stays `Opencode <opencode@example.com>`.

---

## 3. Open decisions (block Phase 2)

| # | Decision | Options | Recommendation |
|---|---|---|---|
| D1 | Mod name + packageId | e.g. `Combat Kit` / `felip.CombatKit` | pick before scaffolding; packageId is painful to change |
| D2 | Odyssey requirement | require Odyssey, or ship own rack fallback | **require Odyssey for v1**; fallback later |
| D3 | Swap strictness | layer-conflict swap (vanilla) vs strict strip | vanilla swap for M1; strict strip as an option in M3 |
| D4 | Stand ownership | one pawn per stand vs shared stands | one pawn per stand for M1 |
| D5 | Draft behaviour | arm while drafted vs auto-undraft/re-draft | no auto-draft; setting in M2 |
| D6 | Language | English only vs English + Portuguese | English only first; keys externalised |

---

## 4. Phase 0 — Workspace hygiene

- [ ] Create `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Mods`.
- [ ] Turn on **Dev Mode** (Options → Dev mode) and `logVerbose` if useful.
- [ ] Create a clean 1.7 test profile: only Core + DLCs + Harmony. Do not load the 221-mod
      1.6 list (Prepatcher is a known 1.7 exception).
- [ ] Confirm the game launches 1.7 once and `Player.log` is clean before adding our mod.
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
├─ Defs\                     (MainButtonDef in Phase 3)
├─ Languages\English\Keyed\
│  └─ <ModName>.xml
├─ Source\
│  ├─ <ModName>.csproj
│  ├─ <ModName>Mod.cs        (Mod subclass + Harmony bootstrap)
│  └─ ...
├─ Textures\UI\Commands\     (gizmo icons; reuse vanilla until custom)
└─ .gitignore                (repo-level one already covers bin/obj)
```

### Tasks

- [ ] `About/About.xml`:
  - `name`, `author`, `packageId` (D1), `supportedVersions` → `1.7`,
    `description`, `modIconPath`, `modDependencies` → `brrainz.harmony`.
  - No `Manifest.xml`, no `LoadFolders.xml`.
- [ ] `<ModName>.csproj` (SDK style):
  - `net10.0`, `AssemblyName` = mod name, `LangVersion` latest, nullable off.
  - References with `Private=false`:
    - `Assembly-CSharp.dll`, `RimWorld.dll`, `UnityStubs.dll` from the game root,
    - `0Harmony.dll` from the 1.7 workshop Harmony folder.
  - Post-build copy `$(TargetPath)` → `..\Assemblies\`.
  - `bin/obj` stay gitignored; no need to redirect now that OneDrive is uninstalled.
- [ ] Harmony bootstrap: `[StaticConstructorOnStartup]` → `new Harmony("<packageId>")` +
  `PatchAll()`; log a version line.
- [ ] Junction the game to the source folder:
  ```powershell
  New-Item -ItemType Junction `
    -Path "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Mods\<ModName>" `
    -Target "C:\Users\felip\OneDrive\Área de Trabalho\RimWorld Modding\<ModName>"
  ```
- [ ] Build (`dotnet build`), launch 1.7, enable the mod, check `Player.log`.
- [ ] Commit scaffold.

**Exit:** mod appears in the mod list, loads with no errors, Harmony init line in the log.

### Smoke-test patch (throwaway)

- [ ] Postfix `Pawn.GetGizmos` adding one harmless "Combat Kit OK" gizmo that logs on click.
- [ ] Confirms Harmony + gizmo + reference setup before real features.

---

## 6. Phase 2 — M1: core vanilla automation

Goal: assign pawn ↔ stand, swap both ways, survive save/load, alert when broken.
**No CE code in this phase.**

### Data

- [ ] `KitState` enum: `Disarmed`, `Arming`, `Armed`, `Disarming`, `Broken`.
- [ ] `CombatKitManager : GameComponent`
  - `Dictionary<Pawn, Building_OutfitStand> assignments`
  - `Dictionary<Pawn, KitState> states`
  - `ExposeData` with `Scribe_Collections` (reference/reference + enum as byte).
  - Validation pass on load and every ~250 ticks: null/destroyed pawn or stand → `Broken`,
    clear or keep assignment for the alert.
  - Enforce one pawn per stand and one stand per pawn.

### Assignment UI

- [ ] Postfix `Building_OutfitStand.GetGizmos`: "Assign colonist…" opens a dialog listing
  free, capable colonists; "Unassign" when set.
- [ ] Postfix `Pawn.GetGizmos`: "Combat kit: <stand>" / "Assign combat kit…" (list of free
  stands on the same map).
- [ ] Postfix `Building_OutfitStand.GetInspectString` (or the gizmo label) showing the
  assigned pawn — optional but useful.
- [ ] Prevent assigning a stand to a pawn that cannot wear/wield (violent incapacity,
  no manipulation) with a clear message.

### Swap

- [ ] Validation helper: stand spawned, same map, not forbidden, reachable
  (`pawn.CanReach(stand, PathEndMode.InteractionCell, Danger.Deadly)`), has at least one
  wearable/equippable item, pawn not downed.
- [ ] Order: `pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.UseOutfitStand, stand),
  JobTag.Misc)` with forced/queued semantics as appropriate.
- [ ] Postfix `JobDriver_UseOutfitStand.DoTransfer` (private method; Harmony can patch it)
  to flip the state to `Armed`/`Disarmed` on completion.
- [ ] If the job ends without `DoTransfer` (interrupted, path fail), revert state and
  alert/message.
- [ ] Second press while `Arming`/`Disarming` is ignored.

### Alerts

- [ ] `Alert_CombatKitNotReady : Alert` — assigned pawn has no valid stand, stand is empty,
  destroyed, unpowered? (no), unreachable, or the state is `Broken`.
- [ ] Clicking the alert jumps to the first problem pawn/stand.

### M1 acceptance

- [ ] 3 pawns ↔ 3 stands; swap each; armor + weapon move; swap back; clothes return.
- [ ] Save → load → assignments and states intact.
- [ ] Destroy a stand → alert appears; reassigning works.
- [ ] Pawn dies / leaves map → no null-refs, assignment cleaned.
- [ ] No errors in `Player.log`.

---

## 7. Phase 3 — M2: colony controls

- [ ] `MainButtonDef` + `MainTabWindow_CombatKit`:
  - list assignments with state, distance, stand status;
  - buttons: **Arm all**, **Disarm all**, **Swap selected**, **Reassign**.
- [ ] Hotkey via `MainButtonDef.hotKey` (`KeyBindingDef`).
- [ ] Per-stand gizmo: "Swap assigned pawn".
- [ ] Auto-label stands (`"Kit: <pawn>"`) when assigned, restore on unassign (optional).
- [ ] Setting: auto-undraft → swap → re-draft (D5), default off.
- [ ] Handle pawns on caravans / other maps: skip with a clear status, never order jobs
  across maps.

**Exit:** one click arms/disarms the whole colony; hotkey works; no cross-map errors.

---

## 8. Phase 4 — M3: robustness and polish

- [ ] Fix vanilla forced-apparel leak: `SetForced(apparel, false)` for items returned to
  the stand (the vanilla job only forces, never unforces).
- [ ] Strict-strip option (D3): after the swap, move remaining non-kit apparel to the
  stand if it fits, else leave it and warn.
- [ ] Empty/partial stand handling: allow a kit with only armor or only a weapon; alert
  only on missing pieces the player expected.
- [ ] Multi-pawn shared stands (D4) if desired.
- [ ] Second stand support for sidearm/melee/shield.
- [ ] Stand destroyed/minified/forbidden/on fire handling.
- [ ] Pawn death, downed, captured, caravan, map change.
- [ ] "State out of sync" recovery (player manually used the stand): a `Resync` gizmo and
  an inference check from stand contents.
- [ ] Localization: move all strings to `Languages/English/Keyed/<ModName>.xml`.
- [ ] Custom gizmo icons under `Textures/UI/Commands/`.
- [ ] `Preview.png`.

---

## 9. Phase 5 — CE integration (deferred; blocked on CE 1.7)

Do not start until CE has a working 1.7 build (release or a locally built `1.7-Test`).

- [ ] Add a CE test profile (Harmony + CE + our mod).
- [ ] Detection helper:
  `ModLister.GetActiveModWithIdentifier("CETeam.CombatExtended", ignorePostfix: true)`.
- [ ] Decide reference strategy: compile-time ref with every CE touch guarded, or a
  reflection bridge. Start with guarded compile-time; fall back to reflection if load fails.
- [ ] On arm:
  - save `Loadout previous = pawn.GetLoadout()`;
  - build a per-pawn combat loadout: weapon slot + `adHoc = true`, `adHocMags`,
    `dropUndefined = false`;
  - `pawn.SetLoadout(combat)`.
- [ ] On disarm: restore `previous`.
- [ ] Verify CE fetches ammo for the equipped weapon; add an alert if no reachable ammo
  stockpile.
- [ ] Verify bulk/weight refresh after the stand swap (`CompInventory` / `UpdateInventory`).
- [ ] Optional: show work vs combat bulk/weight in the UI.
- [ ] `About.xml`: no CE dependency; add `loadAfter CETeam.CombatExtended` only.
- [ ] Test with CE active and inactive (same save if possible).
- [ ] No XML compat patch expected; if one is needed, use
  `Compat/CombatExtended/...` + `IfModActive` per `CombatExtended-NOTES.md`.

**Exit:** arming updates the CE loadout, ammo is fetched, disarming restores the previous
loadout, no CE errors when CE is absent.

---

## 10. Phase 6 — Release

- [ ] Final `About.xml` (description, `modIconPath`, `supportedVersions` 1.7).
- [ ] `Preview.png` (Steam-friendly).
- [ ] Version constant in code; changelog.
- [ ] Package zip: `About/`, `Assemblies/`, `Defs/`, `Languages/`, `Textures/` — no
  `Source/`, `bin/`, `obj/`, no game/Harmony DLLs.
- [ ] Test on a fresh save and on a save created before the mod was added.
- [ ] README with usage and Odyssey requirement.
- [ ] License/credits (own code; no copied CE or Ludeon code).
- [ ] Optional Steam Workshop upload.

---

## 11. Test matrix

| # | Scenario | Expected |
|---|---|---|
| T1 | Assign 1 pawn, swap, swap back | armor/weapon round-trip |
| T2 | 5 pawns, arm all, disarm all | all swap, no job spam |
| T3 | Save/load mid-armed | state preserved, no drift |
| T4 | Stand destroyed while assigned | alert, no null-ref |
| T5 | Pawn dies while armed | cleanup, stand re-assignable |
| T6 | Pawn incapable of violence / no manipulation | assignment blocked with message |
| T7 | Biocoded / child-only apparel on stand | vanilla skips it; mod reports |
| T8 | Stand unreachable / forbidden | job not ordered, alert |
| T9 | Pawn on caravan | skipped, no cross-map job |
| T10 | Manual stand use (vanilla gizmo) | mod detects/resyncs or warns |
| T11 | CE active: arm | loadout set, ammo fetched, bulk updated |
| T12 | CE active: disarm | previous loadout restored |
| T13 | CE absent | no CE types touched, no errors |

---

## 12. Risks

- **Odyssey dependency.** If the DLC is disabled, the mod has nothing to hook. Require it
  for v1; consider own rack later.
- **State drift** if the player uses the vanilla stand gizmo directly. Mitigate with
  resync in M3.
- **One weapon and one outfit per stand** — sidearms/shields need a second stand.
- **1.7 API drift** — compile early; verify every vanilla member against the decompile.
- **CE 1.7 unknown** — its loadout API may change; keep CE code isolated behind one bridge
  class.
- **Mod list** — the old 221-mod 1.6 profile must not be used for testing.

---

## 13. Out of scope (do not build)

- A new loadout/tag/inventory system.
- Custom job givers that continuously move items.
- Reimplementing the outfit-stand swap.
- Bundling Harmony or game DLLs.
- CE compatibility before CE 1.7 exists.

---

## 14. Definition of done (v1, vanilla)

A player can build one outfit stand per colonist, load each with a combat outfit + weapon,
assign each pawn, press **Arm all** before a raid, and press **Disarm all** afterwards —
with correct round-trip, save/load safety, clear alerts for broken kits, and no errors in
`Player.log`.
