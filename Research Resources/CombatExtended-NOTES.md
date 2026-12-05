# Combat Extended — compatibility notes

Research done 2026-12-05 against:
- `github.com/CombatExtended-Continued/CombatExtended` (README, `About/About.xml`,
  `SupportedThirdPartyMods.md`, `ModPatches/`, source)
- CE wiki (`Compatibility-Patch-Guide.md`, `API-Reference.md`)
- branch `1.7-Test`

Local copies (third-party, **not committed**):
- `Research Resources/CombatExtended.wiki/` — official patch guide + API reference
- `Research Resources/CombatExtended-1.7-Test/` — sparse clone: 767 `ModPatches/` folders
  and `Source/CombatExtended/Compatibility/`

License: CE is **CC BY-NC-SA 4.0**. Read and learn; do not copy code wholesale, and never
redistribute CE assets.

---

## 1. Version reality check (important)

| | Stable (`master`) | `1.7-Test` branch |
|---|---|---|
| `supportedVersions` | `1.6` | `1.7` |
| `modVersion` | `16.7.4.0` | `17.0` |
| Target framework | `net472` | **`net10.0`** |
| Build refs | old-style csproj | SDK-style + `Krafs.Rimworld.Ref 1.7.4977-alpha.1`, `Lib.Harmony 2.4.2`, `LangVersion 14` |
| Release | latest tagged `v1.6.7.4.0` (2026-10-15) | unreleased WIP |

Consequences:

1. **There is no released 1.7 CE yet.** Our mod targeting 1.7 cannot be tested against CE
   today. Compatibility must be *designed in* now so it works when CE 1.7 lands.
2. The `1.7-Test` branch already uses the **same stack we do** (`net10.0`), which is good
   news: our project layout and CE's will match.
3. `1.7-Test`'s `LoadFolders.xml` still only has a `<v1.6>` block — it is genuinely WIP.

**Practical stance:** build the mod so that (a) nothing breaks without CE, and (b) a
compat patch can be added later without restructuring. Ship the patch gated behind
`IfModActive="CETeam.CombatExtended"` so it does nothing when CE is absent.

---

## 2. Does our mod even need a CE patch?

Rule of thumb from the official guide:

> **If it attacks or gets attacked, it likely needs a patch.**

Usually **needs** a patch:
- ranged / melee weapons
- pawns (animals, humanoids, mechanoids), custom `PawnKindDef`s
- turrets (manned and automated)
- vehicles with weapons or real armor
- custom artillery / mortar shells
- apparel, especially armor
- implants / body parts / xenotypes that add attacks
- materials used to craft armor or weapons

Usually **does not** need a patch:
- biomes without new animals or weapon/armor materials
- xenotypes/genes with no armor values or new attacks
- cosmetics (hair, retextures, lighting)
- furniture and workbenches
- ideologies, map-gen, UI/QoL mods

Hard incompatibilities are few: mods that duplicate CE features (stabilization, ammo) or
change vanilla things CE removes (e.g. vanilla mortar accuracy). Full list lives in CE's
`About.xml` → `<incompatibleWith>`; it is not exhaustive.

---

## 3. The five things that make compatibility easier

### 3.1 CE ships its own patch for us? Check first
`SupportedThirdPartyMods.md` lists every mod CE already patches internally (700+).
CE's full patch corpus is `ModPatches/<Mod Name>/`. **Before writing anything, check both.**
Our mod's packageId is ours, so it will not be there today — but re-check before release.

### 3.2 Auto-patchers (free partial support)
CE has runtime auto-patchers that reduce or remove the need for hand-written XML:

| Patcher | What it does |
|---|---|
| `ApparelAutoPatcher` | converts apparel armor/hp/bulk to CE values |
| `PawnKindAutoPatcher` | gives human `PawnKind`s with inventory a default ammo loadout |
| `GunAutoPatcher` | converts simple ranged weapons (`Bullet`/`Projectile_Explosive`) to CE verbs |
| `RaceAutoPatchers/*` | animal/race melee tool conversion |
| `WeaponToughnessAutoPatcher` | weapon HP/toughness |

They are toggled in CE settings (`EnableApparelAutopatcher`, `EnablePawnKindAutopatcher`, …).
So: **do not fight the autopatcher** — if it already handles our content, writing a patch
creates conflicts. Test once with autopatching on, once off.

Also `Controller.settings.LogUnpatchedDefs` → `LogUnpatchedTools` prints, at startup,
every `ThingDef`/`HediffDef` that still has vanilla `Tool` instead of `ToolCE`. That log is
the fastest way to find what our mod still needs patched.

### 3.3 Public C# API (source: `Source/CombatExtended/Compatibility/`)
For mods that do dynamic things, CE exposes real extension points:

```csharp
// Stop / redirect CE projectiles (area shields, walls of force, etc.)
CombatExtended.Compatibility.BlockerRegistry.RegisterCheckForCollisionCallback(
    (ProjectileCE p, IntVec3 cell, Thing launcher) => false);
BlockerRegistry.RegisterCheckForCollisionBetweenCallback(
    (ProjectileCE p, Vector3 from, Vector3 to) => false);
BlockerRegistry.RegisterImpactSomethingCallback((ProjectileCE p, Thing launcher) => false);
BlockerRegistry.RegisterBeforeCollideWithCallback((ProjectileCE p, Thing t) => false);
BlockerRegistry.RegisterShieldZonesCallback(
    Thing t => new[] { new[] { IntVec3.Zero } });
BlockerRegistry.RegisterUnsuppresableFromCallback((Pawn p, IntVec3 origin) => false);
```

- **CE projectiles are not `Bullet`** — they are `ProjectileCE`; scanning for `Projectile`
  will miss them. Fast projectiles move >1 cell/tick, so per-tick position checks leak hits —
  use the callbacks.
- Callbacks run for every projectile: **cache per tick**, don't iterate the map each call.
- Custom reloadable turrets: `TurretRegistry.RegisterReloadableTurret(type, setReload, getReload, getGun, getAmmo)`.

`Compatibility/IPatch.cs` (`CanInstall()` / `Install()`) is CE's *internal* module loader;
it is **not** a third-party plugin contract. Don't rely on it.

### 3.4 Per-content patch templates
`Compatibility-Patch-Guide.md` has copy-paste templates in increasing complexity:
Material → Apparel → Melee Weapon → Ranged Weapon → Turret → Humanoid/Animal → AmmoSet.
Key CE field names you will meet:

- Melee: `li Class="CombatExtended.ToolCE"` with `power`, `cooldownTime`,
  `armorPenetrationSharp`, `armorPenetrationBlunt`, `linkedBodyPartsGroup`, `chanceFactor`.
- Ranged: `VerbPropertiesCE` (`range`, `warmupTime`, `spread`, `recoil`, `ammoDef`...),
  `CombatExtended.CompProperties_AmmoUser` (`ammoSet`, `magazineSize`, `reloadTime`,
  `ammoGenPerMagOverride`), `CompProperties_FireModes`, `projectileClass`.
- Apparel: `statBases/StuffEffectMultiplierArmor`, `ArmorRating_Sharp`, `ArmorRating_Blunt`,
  `Bulk`, `WornBulk`, `equippedStatOffsets/CarryWeight`, `CarryBulk`, `MaxHitPoints`.
- Ammo: `CombatExtended.AmmoSetDef` + `ThingCategoryDef` per caliber
  (templates and stats in `Defs/Ammo/...`).

### 3.5 Stat spreadsheets
`CombatExtended.wiki/Stat-&-Balance-Spreadsheets.md` links the spreadsheets CE uses to
derive weapon/projectile stats. Numbers go in; balance comes out. Use them instead of
guessing.

---

## 4. How to ship a compat patch from *our* mod (recommended)

Do **not** wait for CE to merge a patch. Ship ours, gated by CE presence.

`LoadFolders.xml`:

```xml
<loadFolders>
  <v1.7>
    <li>/</li>
    <!-- our own CE patch, loaded only when CE is active -->
    <li IfModActive="CETeam.CombatExtended">Compat/CombatExtended</li>
  </v1.7>
</loadFolders>
```

`About/About.xml` (relevant bits):

```xml
<modDependencies>
  <li>
    <packageId>brrainz.harmony</packageId>
    <displayName>Harmony</displayName>
  </li>
</modDependencies>
<loadAfter>
  <li>CETeam.CombatExtended</li>
</loadAfter>
```

- Use `loadAfter`, **not** a hard dependency — our mod must still run without CE.
- `IfModActive` needs CE's exact `packageId`: **`CETeam.CombatExtended`**.
- CE's `About.xml` has a long `loadBefore`/`loadAfter`/`incompatibleWith` list; our
  packageId is not in it, so we control our own order.

### The LoadFolders trap
Multiple folders in one mod can contain **the same relative path**, and the later one
wins (silently overwrites). CE solved this by nesting patch paths:

```
Compat/CombatExtended/
  Patches/OurMod/OurPatch.xml
  Defs/OurMod/OurDefs.xml
```

Keep that convention for anything that might collide.

### Alternative: `PatchOperationFindMod`
Still valid, and simpler if you only have a couple of patches:

```xml
<Operation Class="PatchOperationFindMod">
  <mods><li>Combat Extended</li></mods>
  <match Class="PatchOperationReplace">
    <xpath>Defs/ThingDef[defName="OurGun"]/tools</xpath>
    <value>…ToolCE…</value>
  </match>
</Operation>
```

CE itself moved away from this to LoadFolders (1.5+), but for third-party mods it remains
the most common and least error-prone option. Note it matches the **mod name**, not the
packageId.

---

## 5. Where to look when writing a patch

1. Find a CE-patched mod with similar content in
   `Research Resources/CombatExtended-1.7-Test/ModPatches/<Mod>/`.
2. Copy that patch shape, swap the xpath and values.
3. Derive numbers from the spreadsheets, or from an existing CE weapon of the same class.
4. Keep patches compact; consolidate operations on the same element.
5. Preserve the *relative* balance between our items, not absolute vanilla numbers.

Debugging loop: enable `LogUnpatchedDefs` in CE settings → launch → read the CE log lines
→ patch what it lists → repeat.
