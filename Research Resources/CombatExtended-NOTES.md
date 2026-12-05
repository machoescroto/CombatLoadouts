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

---

## 6. Loadout mods — the real conflict surface

If the mod being built is a **loadout mod**, this is the section that matters. CE does
not merely "have a loadout feature"; its loadout system is load-bearing.

### What CE owns

CE's loadout system is the replacement for vanilla inventory behaviour. It is **not
optional** and has no on/off setting (`EnableAmmoSystem` toggles ammo, not loadouts).

| Piece | File |
|---|---|
| Data + save/load (`LoadoutManager : GameComponent`) | `Loadouts/GameComp_LoadoutManager.cs` |
| `Loadout`, `LoadoutSlot`, `LoadoutGenericDef` | `Loadouts/Loadout.cs`, `LoadoutSlot.cs`, `Defs/LoadoutGenericDef.cs` |
| Job giver that fetches/drops items | `Jobs/JobGiver_UpdateLoadout.cs` |
| "Don't drop this" tracking | `Loadouts/Utility_HoldTracker.cs` |
| UI tab + column | `Loadouts/MainTabWindow_OutfitsAndLoadouts.cs`, `PawnColumnWorker_Loadout.cs` |
| NPC loadout generation | `Defs/LoadoutPropertiesExtension.cs` (DefModExtension on `PawnKindDef`) |

Think-tree wiring (XML patches, `Patches/Core/ThinkTreeDefs/Humanlike.xml`):
- `JobGiver_UpdateLoadout`, `JobGiver_CheckReload`, `JobGiver_ModifyCarriedWeapon`
  are added to `MainColonistBehaviorCore`.
- `JobGiver_PackFood` is replaced by `ThinkNode_ConditionalHasLoadout`.
- `JobGiver_TakeAndEquip` is inserted into `HumanlikeConstant`.

So any mod that also injects "go pick up / drop item" job givers into the same trees
will fight CE, and pawns will thrash between jobs. This is the actual mechanism behind
"incompatible with CE", not a vague feature overlap.

### What CE does NOT own: apparel

`JobGiver_UpdateLoadout` handles inventory and equipment only, and at the end delegates
apparel to vanilla:

```csharp
return pawn.thinker?.TryGetMainTreeThinkNode<JobGiver_OptimizeApparel>()?.TryGiveJob(pawn);
```

CE keeps vanilla `Outfit`s for apparel. That is the seam the community exploit uses.

### The known case: Compositable Loadouts

- `simplyWiri/Loadout-Compositing` — tags + composable loadouts + procurement bills,
  covers **apparel and held items**. Alive, has a 1.7 folder.
- Steam guide states: *"Officially Compositable Loadout is NOT COMPATIBLE with Combat
  Extended."* The workaround given: use CE for weapons/inventory, and Compositable
  Loadouts **only for apparel**. Conflict comes from held items, not apparel.
- CE patch request #3574 → closed; CE instead merged its own
  "Composable and Ad-Hoc Loadouts" (PR #3927, 2025-06): parent-loadout inheritance,
  ad-hoc ammo loadouts, `dropUndefined` toggle. It did **not** add tag compositing,
  alternatives, quality filters, or procurement bills. Those gaps remain.

### Integration API (public, usable from our mod)

If we build on CE's model instead of competing with it:

```csharp
// global list, managed by CE
List<Loadout> loadouts = CombatExtended.LoadoutManager.Loadouts;
CombatExtended.LoadoutManager.AddLoadout(loadout);
CombatExtended.LoadoutManager.RemoveLoadout(loadout);
CombatExtended.LoadoutManager.GetLoadoutByLabel("Sniper");
CombatExtended.LoadoutManager.GetLoadoutById(id);

// per-pawn
Loadout l = pawn.GetLoadout();
pawn.SetLoadout(l);
pawn.SetLoadoutById(id);

// build a loadout
var lo = new Loadout("Sniper");
lo.AddSlot(new LoadoutSlot(ThingDefOf.Gun_AssaultRifle, 1));
lo.AddSlot(new LoadoutSlot(DefDatabase<LoadoutGenericDef>.GetNamed("GenericAmmo-Gun_AssaultRifle")));
lo.parentID = parentLoadout.UniqueID;     // composable parent
lo.adHoc = true; lo.adHocMags = 6;        // auto ammo
lo.dropUndefined = false;                 // keep unlisted items

// import/export (what CE's own save/load dialogs use)
LoadoutConfig cfg = lo.ToConfig();
Loadout back = Loadout.FromConfig(cfg, out List<string> unloadable);
```

Limits to know:
- `LoadoutSlot` = one `ThingDef` or one `LoadoutGenericDef`, with a count. **No
  alternatives, no quality/HP filters, no apparel.**
- `LoadoutGenericDef` predicates are set in C# (a `private Predicate<ThingDef>`), so you
  cannot author new generics purely in XML — code is required.
- `LoadoutPropertiesExtension` *is* XML-authorable: it's a `DefModExtension` for
  `PawnKindDef` (ammo counts, sidearms, shields) and works without code.

### Three viable designs

| Design | CE conflict | Effort | Notes |
|---|---|---|---|
| **A. Apparel-only** (outfits/tags/alternatives) | none — CE defers apparel to vanilla | low | Proven formula (CL's workaround). Safe. |
| **B. Complement CE** (tags/templates/UI that compile to CE `Loadout`s) | none if we never issue jobs ourselves | medium | Uses public API above; we become a front-end, CE stays the executor. |
| **C. Replace CE loadouts** | total | high | Must `incompatibleWith` CE, or disable ourselves when CE present. Don't. |

Option B detail: the mod must **not** add its own `JobGiver` for inventory. It may only
mutate `Loadout`/`LoadoutSlot` data and let CE's `JobGiver_UpdateLoadout` do the work.
If the mod needs alerts/bills, those are pure UI/data and are safe.

### Soft dependency in C#

CE's assembly does not exist without CE, so a hard reference will crash the mod. Use a
bridge assembly + runtime detection, or reflection. Recommended:

```csharp
static bool CEActive =>
    ModLister.GetActiveModWithIdentifier("CETeam.CombatExtended", ignorePostfix: true) != null;
```

and keep every CE type touch behind that check (in a separate class/assembly, or via
reflection). Compile-time reference can be `<Private>false</Private>` /
`ExcludeAssets="runtime"` so we don't ship `CombatExtended.dll`.

### Version caveat for 1.7

In `1.7-Test`, `Human` never gets `CompProperties_Inventory` (only `Races_Animal_Base`
does; HAR races get it via `RaceUtils.cs`). Since `JobGiver_UpdateLoadout.GetPriority`
returns 0 without `CompInventory`, CE's 1.7 loadouts may currently be **inert for
humanlikes** — i.e. that branch is still WIP. Don't build against CE 1.7 internals;
build against the 1.6-documented API and re-verify when CE 1.7 releases.

---

## 7. Gear-swap / "combat kit" mods (one-shot toggle)

Different from a loadout manager: save per-pawn weapon + armor, press a button to arm,
press again to disarm. Compatibility story is much better because CE only fights
*continuous* inventory management, not user-initiated one-shot jobs.

### Why CE makes this worthwhile (exact numbers)

`CompInventory` (`Comps/CompInventory.cs`) sums `CE_StatDefOf.WornBulk` for worn apparel
into `currentBulk`, and `StatDefOf.Mass` into `currentWeight`. Penalties
(`MassBulkUtility.cs`), human capacity = body size × 20 bulk / × 35 weight:

| Factor | Threshold | Curve |
|---|---|---|
| WorkSpeedFactor | >35% bulk | 1.0 → 0.75 |
| HitChanceBulkFactor | >25% bulk | 1.0 → 0.75 |
| DodgeChanceFactor | >50% bulk | 1.0 → 0.87 |
| MoveSpeedFactor | >25% weight | 1.0 → 0.75 |

Example (human, capacity 20): ReconArmor `WornBulk 12` + helmet `1` = 13/20 = 65%
→ aim ×0.84, workspeed ×0.93, dodge ×0.94. PowerArmor `15` + helmet = 16/20 = 80%
→ aim ×0.80. Stripping armor for work is a real ~10–20% gain, not cosmetic.

### Integration recipe (no Harmony patches needed for CE)

Verified in CE source:

1. **Only pawns with a non-default `Loadout` are managed by CE**
   (`JobGiver_UpdateLoadout.GetPriority` → `loadout != null && !loadout.defaultLoadout`).
   So a pawn with no loadout is untouched — but then CE will *not* fetch ammo either
   (`JobGiver_CheckReload` needs a loadout for fetching, only reloads from inventory otherwise).
2. **On arm**: assign a generated "Combat: <pawn>" `Loadout`:
   ```csharp
   var lo = new Loadout($"Combat: {pawn.LabelShort}");
   lo.AddSlot(new LoadoutSlot(primaryWeaponDef, 1));   // explicit slot => SlotCount 1
   lo.adHoc = true;            // auto-manage ammo for the equipped weapon
   lo.adHocMags = 4;
   lo.dropUndefined = false;   // do NOT strip everything else
   ```
   `SlotCount > 0` also makes `JobGiver_TakeAndEquip` back off (`SlotCount` = own slots).
   Save `pawn.GetLoadout()` and restore it on disarm.
3. **On arm, force the armor**: `pawn.outfits.forcedHandler.SetForced(apparel, true)`.
   `JobGiver_OptimizeApparel` checks `AllowedToAutomaticallyDrop` before removing apparel
   not allowed by the policy, so forcing stops vanilla from stripping it. Unforce on disarm.
4. **Never add a continuous `JobGiver`** for pickup/drop. Use one-shot `JobDriver`s from a
   gizmo/button; those preempt the think tree and don't thrash.
5. Vanilla jobs to reuse: `JobDefOf.Equip`, `JobDefOf.Wear`, `JobDefOf.RemoveApparel`,
   `JobDefOf.DropEquipment`.
6. Apparel policies in 1.7 are `ApparelPolicy` (not `Outfit`); `Current.Game.outfitDatabase
   .MakeNewOutfit()` creates one. For exact items, `forcedHandler` is better than policy filters.

### The actual hard part: storage and logistics

Bulk means the pawn can't carry both kits, so the off-duty set must live somewhere:

| Storage model | Pros | Cons |
|---|---|---|
| Dropped at pawn's feet | trivial to code | clutter, hauled away, hard to find |
| Designated armory stockpile/zone | native hauling, no new building | pawns may haul gear elsewhere; stockpile filters |
| "Gear locker" building (ThingOwner) | per-pawn, safe, tidy | new building + ITab + haul jobs |
| Pawn inventory | instant | defeats the bulk purpose |

Also decide: arm = walk-and-fetch (realistic, slow) vs pre-positioned gear near defenses;
and whether arming auto-drafts.

Open design questions for this mod: storage model, instant vs fetch, draft coupling,
what happens when a kit item is missing/destroyed, per-pawn vs shared kits.


