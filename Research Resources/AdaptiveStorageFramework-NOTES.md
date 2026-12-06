# Adaptive Storage Framework (ASF) — evaluation notes

Reference: <https://github.com/bbradson/Adaptive-Storage-Framework>
Local clone: `Research Resources/Adaptive-Storage-Framework/` (gitignored, study only)

- packageId: `adaptive.storage.framework`
- authors: Soul, Phaneron, Bradson
- license: MIT (Copyright (c) 2023 bradson, Soul, Phaneron) — MIT allows reuse with
  attribution, but we do not need to copy anything.
- last upstream commit at evaluation: `31ee88b` (2026-03-26), branch `main`.

## Version status (decisive caveat)

ASF ships **1.4 / 1.5 / 1.6 only**: three version folders (`1.4/`, `1.5/`, `1.6/`), no `1.7/`,
and `About.xml` `supportedVersions` lists 1.4–1.6. Source projects are built against
`Krafs.Rimworld.Ref` 1.4/1.5/1.6 (`AdaptiveStorage.1.x.csproj`), i.e. the pre-Waylith
reference assemblies. It has **not** been built or tested against RimWorld 1.7 / .NET 10.

Consequences:

- Do **not** add ASF as a dependency for the Combat Kit stand. Depending on it would tie our
  mod to a framework that may not load at all on 1.7.
- Do **not** vendor its assembly. Recompiling 1.6 sources against 1.7 is a separate,
  unscheduled project and not needed for our feature set.
- Treat ASF as an optional research reference only. If upstream ships a 1.7 build later, its
  ideas (not code) can be revisited.

## What ASF actually is

A rendering/UI framework for storage buildings, not a kit or loadout system. Its headline
features:

- `AdaptiveStorage.ThingClass : Building_Storage` — a storage building class with cached
  rendering, a contents list, events, and its own drawer (`drawerType MapMeshAndRealTime`).
- `AdaptiveStorage.Extension : DefModExtension` with:
  - `graphics` (list of `GraphicsDef`), `labelFormat`
  - `maxItemsPerCellByQuality`, `maxItemsByCell` — finer capacity control
  - `lockStorageSettingsToStuff` — storage filter locked to the building's stuff
  - `itemStatFactors` / `itemStatOffsets` (+ by-quality variants)
  - `temperature` (`coolingOffset`, `heatingOffset`, min/max, power/switch/fuel requirements)
  - custom `frameClass`
- `GraphicsDef` / `StorageGraphic` / `StorageGraphicData` — switch the building texture by
  contents (`minimumStackCount`, allowed/forbidden filters), color sources (stuff, graphic,
  dominant content color, 1st–12th content color), multi-layer graphics, per-layer
  `altitudeLayer`.
- `ItemGraphic` — per-cell rendering of stored items: `visible`, `drawScale`, `rotation`,
  `stackRotation`, `textureOrientation`, `maxDrawSize`, `multipleItemsDrawSizeFactor`,
  `stackBehaviour` (`Default` / `Circle` / `Stack` / `Weapons`), per-direction offsets, and
  `rotateInShelvesMode` (notably `Reverse` handles the vanilla 90° weapon rotation in shelves).
- UI: `ContentsITab` (contents tab replacing per-stack "Select item" gizmos),
  `GroupContentsITab` for storage groups, smarter selection brackets, auto-open tab on
  selection, god-mode graphics editing gizmos.
- Harmony patches in `Source/AdaptiveStorage/HarmonyPatches/` — rendering/labels/selection/
  temperature/minify/blueprint fixes. Every patch is conditional on an ASF `ThingClass`, an
  ASF `Extension`, or `ISlotGroupParent`; the framework does not rewrite haul AI.

## What ASF does **not** provide

No pawn assignment, no outfit/weapon swapping, no kit state, no equipment transfer jobs, no
ammo handling, no ownership/assignment UI, no loadout save/restore. All of that remains ours
(`JobDriver_SwapCombatKit`, `Building_CombatKitStand`, `GameComponent_CombatKits`).

## Fit with our design

Our stand is deliberately a **deep container** (`Building` + `ThingOwner` + fixed
`StorageSettings`), not a map storage shelf (`Building_Storage` / `ISlotGroupParent`).
ASF's value is concentrated in the `AdaptiveStorage.ThingClass` storage-building model:
to use its graphics, contents tab, capacity and temperature features we would have to derive
from / adopt `AdaptiveStorage.ThingClass`, which turns the stand into a slot-group storage
building and conflicts with the deep-container model. So the core of ASF is a **poor fit for
M1**.

Useful ideas to borrow conceptually (reimplemented by us, not copied):

- The `Weapons` stack behaviour and `rotateInShelvesMode` confirm that stored weapons need
  special 90° handling when drawn on a stand; useful if/when we render kit contents.
- A dedicated contents tab (instead of one gizmo per stack) is a good UX target for our
  custom tab — we already planned a custom contents tab.
- Contents-driven texture switching (`minimumStackCount`) and dominant-content color are nice
  art polish options for a future "filled stand" look, but not needed for the placeholder art.

Conflict surface if ASF is installed alongside ours (both 1.6-and-earlier ASF and any future
1.7 build):

- `Thing.GetInspectTabs` postfix (`AddITabToLegacyStorages`) injects ASF's contents tab into
  **any non-ASF `ISlotGroupParent`**. Our stand is a plain `Building`, not `ISlotGroupParent`,
  so it is unaffected — this is a point in favour of keeping the deep-container model.
- `Building_Storage.GetGizmos`, `Thing.AmbientTemperature`, section-layer/overlay hiding and
  selection patches all check for an ASF `ThingClass` / `Extension` / stored-in-ASF building.
  No effect on our stand.
- ASF's XML patches target defs with `thingClass = AdaptiveStorage.ThingClass`, its own
  `ASFstorage` designation category, and stone-chunk stuff props. They do not target our def.
- The only real friction is user expectation: players may assume our stand works exactly like
  an ASF shelf. We should not claim ASF compatibility unless we test it.

## Decision

- **Do not depend on, vendor, or require ASF.** Core + Harmony remains the dependency set.
- Keep the clone locally as reference; it is already excluded from git.
- Revisit only if (a) upstream publishes a 1.7 build, **and** (b) we decide to adopt a
  shelf-style storage model for the stand. Neither is planned.
- No changes to `DESIGN-CombatKit.md` or `PLAN.md` decisions are required by this evaluation;
  it reinforces D3 (filtered `ThingOwner`, deep container) over a storage-shelf model.
