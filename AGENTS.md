# AGENTS.md — RimWorld Modding

This folder is the working area for creating RimWorld mods (XML defs + C# + Harmony patches).

## Read this first

1. **`DEPENDENCIES.md`** — always check it before assuming a tool is available or
   before installing anything. It lists what is installed, versions, exact paths,
   what is missing, and verification commands. Keep it up to date when tooling changes.
2. **`Research Resources/`** — reference material. Consult it before searching the web
   or guessing an API/def format.
3. **`DESIGN-CombatKit.md`** — the current mod concept (combat-kit armory swap), why the
   vanilla outfit stand is insufficient, the custom stand/job design, CE integration plan
   and milestones.
4. **`PLAN.md`** — the phased implementation checklist. Check items off as work lands;
   update open decisions (section 3) before starting a phase.

## Research Resources

| Path | Contents |
|---|---|
| `Research Resources/CoreXML 1.0.html` | Core game XML reference (def schema/fields). Search it for def names and field shapes. |
| `Research Resources/Harmony.wiki/` | Clone of `github.com/pardeike/Harmony.wiki` — Harmony patching docs (`Patching.md`, `Execution-Flow.md`, `Bootstrapping.md`, annotations, utilities). |
| `Research Resources/ExampleMod-VanillaRacesExpanded-Sanguophage/` | Real mod **with full C# source** (1.6, net472). Best structural reference: csproj layout, Harmony bootstrap/patches, JobDrivers, comps, DefOfs, XML defs and patches. **Study only — do not copy code.** Read its `EXAMPLE-NOTES.md` first for caveats. |
| `Research Resources/CombatExtended-NOTES.md` | **Read before touching anything combat-related.** How CE compatibility works, version status, the auto-patchers, public C# API, how to ship our own gated compat patch. |
| `Research Resources/CombatExtended.wiki/` | Official CE `Compatibility-Patch-Guide.md` (templates for apparel/melee/ranged/turret/pawn/ammo) and `API-Reference.md` (`BlockerRegistry`). |
| `Research Resources/CombatExtended-1.7-Test/` | Sparse clone of CE's `1.7-Test` branch: **767 real `ModPatches/`** to copy shapes from, plus `Source/CombatExtended/Compatibility/`. CE is CC BY-NC-SA — study, don't copy code. |
| `Research Resources/AdaptiveStorageFramework-NOTES.md` | Evaluation of ASF (1.4–1.6 only, no 1.7 build). Verdict: **do not depend on/vendor it**; concepts only. |
| `Research Resources/Adaptive-Storage-Framework/` | Local clone of `github.com/bbradson/Adaptive-Storage-Framework` (MIT, study only, gitignored). Source and `Docs/modules/ROOT/pages/`. |

Rules for these:

- Treat `Research Resources/` as **read-only reference**. Do not edit, reformat, or
  "clean up" its contents, and do not commit inside `Harmony.wiki` (it is a separate
  git repository).
- If `Harmony.wiki` needs refreshing: `git -C "Research Resources/Harmony.wiki" pull`.
- `Research Resources/CombatExtended.wiki` and `Research Resources/CombatExtended-1.7-Test`
  are clones of CE's wiki and of the `1.7-Test` branch (sparse: `ModPatches/` +
  `Source/CombatExtended/Compatibility/`). Refresh with `git -C <path> pull`.

## Decompiled game source (primary API reference)

- Path: **`C:\Users\felip\dev\rimworld-decompiled`** — deliberately **outside OneDrive**
  (9,000+ small files; never move it back into a synced folder).
- Full decompile of RimWorld 1.7 `Assembly-CSharp.dll`: one `.cs` per type, grouped by
  namespace (`Verse/`, `Verse.AI/`, `RimWorld/`, `RimWorld.Planet/`, ...), plus
  `Assembly-CSharp.csproj`.
- Search it with grep instead of decompiling repeatedly, e.g.:
  ```powershell
  rg "class ThingComp" C:\Users\felip\dev\rimworld-decompiled
  rg "WorkSpeedGlobal" C:\Users\felip\dev\rimworld-decompiled
  ```
- It is a regenerated artifact: **do not edit it**. If the game updates, regenerate:
  ```powershell
  ilspycmd -p -o C:\Users\felip\dev\rimworld-decompiled "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll"
  ```
- Only `Assembly-CSharp.dll` is dumped. For other assemblies use `ilspycmd -t <Type> <dll>`.

## Git (repo identity and conventions)

This folder is a git repository (branch `main`). **Do not change the identity below** —
future sessions must commit with these credentials so history stays consistent.

```powershell
git config --local user.name  "Opencode"
git config --local user.email "opencode@example.com"
```

- If they are ever missing, restore them with those exact commands (local config, not `--global`).
- No remote is configured yet. When adding one, do not use credentials of the repo owner's
  personal accounts without asking.
- Commit style: short imperative subject line (`Add sanguophage gene defs`), no emoji.
- `.gitignore` intentionally excludes `Research Resources/Harmony.wiki/`,
  `Research Resources/ExampleMod-*/`, `Research Resources/CombatExtended.wiki/` and
  `Research Resources/CombatExtended-1.7-Test/` — third-party material, kept locally for
  study only. If one is missing after a fresh clone, re-clone/re-download it per this file.
- Build artifacts (`bin/`, `obj/`) and the decompiled game tree are never committed.

## Environment facts (do not re-discover)

- Target game: **RimWorld 1.7.5028 (Waylith engine)**, runtime **.NET 10**.
- 1.7 local mods live at `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods`
  (game root, created by the game), **not** in the LocalLow save folder. The folder is
  writable for this user, so a source junction can be placed there without elevation.
- New mods target **`net10.0`** and reference the game DLLs directly:
  - `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll`
  - `...\RimWorld.dll`
  - `...\UnityStubs.dll`
  - Harmony reference: `...\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll`
- The **decompiled game assemblies are the source of truth** for the 1.7 API, because
  online docs and 1.6-era tutorials lag behind the Waylith engine change. Prefer grepping
  the local dump at `C:\Users\felip\dev\rimworld-decompiled`; use `ilspycmd` directly
  only for other assemblies:
  ```powershell
  ilspycmd -l c "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll"
  ilspycmd -t Verse.Pawn "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll"
  ```
- Verify API names against the 1.7 assemblies instead of assuming a 1.6 signature still
  exists. Compile early (`dotnet build`) to catch API drift.
- Runtime behavior is verified via
  `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs\Player.log`
  (1.7 moved the log into the `Logs` subfolder).
- Do not ship game DLLs or `0Harmony.dll` inside a mod; declare Harmony as a dependency.

## Working conventions

- Mod layout (single-version 1.7 mod; flat, no `LoadFolders.xml` needed):
  `About/About.xml`, `Defs/`, `Patches/`, `Languages/`, `Textures/`,
  `Assemblies/<ModName>.dll`, `Source/`.
- **1.7 still uses only `About/About.xml`.** There is no `About/Manifest.xml`: the game
  has no Manifest parser (`Verse.ModMetaData`) and ships no such file. Multi-version mods
  use version folders + `LoadFolders.xml`; ours does not need them.
- Keep XML and C# in sync: def names referenced from code must match exactly.
- No editor/IDE is installed; code is written and built via CLI. That is intentional.
