# RimWorld Modding — Dependency Status

Last checked: 2026-12-05

Target: **RimWorld 1.7.5028 (Waylith engine, .NET 10)**
Modding stack: XML defs + C# (`net10.0`) + Harmony patches.

Legend: ✅ installed and verified · ⚠️ installed with caveats · ❌ missing

**Layout note:** these docs live on the Desktop (OneDrive). Heavy generated code lives
outside OneDrive at `C:\Users\felip\dev\` — see the decompiled source entry below.

---

## Required

### ✅ .NET 10 SDK — 10.0.404

- Location: `C:\Program Files\dotnet\sdk`
- Why: RimWorld 1.7 runs on **.NET 10** (`net10.0`), not Unity/Mono and not .NET Framework 4.7.2.
  Older tutorials telling you to target `net472` are for 1.6 and earlier.
- Verify: `dotnet --list-sdks`
- Verified working: a throwaway `net10.0` class library referencing the game's
  `Assembly-CSharp.dll`, `RimWorld.dll` and `UnityStubs.dll` compiled with 0 errors
  (~3 s build), including calls to `Verse.Log.Message` and `typeof(Verse.Pawn)`.

### ✅ Git — 2.56.1

- Why: version control for the mod source.
- Verify: `git --version`
- Global identity configured: `Opencode <opencode@example.com>` (change before publishing).
- Note: the mod repo itself does not exist yet.

### ✅ RimWorld game install — 1.7.5028 rev893

- Location: `C:\Program Files (x86)\Steam\steamapps\common\RimWorld`
- Runtime: `.NETCoreApp,Version=v10.0` (custom "Waylith" CLR)
- Assemblies referenced when building:
  - `Assembly-CSharp.dll` (1.7.9833.26819)
  - `RimWorld.dll`
  - `UnityStubs.dll`
- DLC installed: Royalty, Ideology, Biotech, Odyssey
- Not a dependency to install — just confirms the build target.

### ✅ Harmony — 3.0.4.0 (Steam Workshop mod 2009463077)

- Location: `C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2009463077`
- Reference DLL: `...\1.7\Assemblies\0Harmony.dll` (also targets `net10.0`)
- Why: required for any C# patch (`HarmonyPatch` attributes).
- Note: a published mod should list Harmony as a dependency/requirement, not ship it.

### ✅ Local mods folder

- Path: `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods`
- Status: **exists** (created by the game on launch), currently empty, writable by this user.
- **1.7 path change:** local mods are under the **game root**, not the LocalLow save folder.
  `Verse.GenFilePaths.ModsFolderPath` calls `GetOrCreateModsFolder("Mods")`, which resolves to
  `Application.dataPath`'s parent and creates the folder.
- Save data and config still live in `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\`
  (`Saves`, `Config`).
- Runtime log path in 1.7: `...\RimWorld by Ludeon Studios\Logs\Player.log`.

---

## Recommended

### ✅ ilspycmd — 11.2.0.10050

- Location: `C:\Users\felip\.dotnet\tools\ilspycmd.cmd`
- Why: RimWorld 1.7 API reference. Official/community docs lag behind 1.7, so the
  decompiled game assemblies are the source of truth.
- Verify: `ilspycmd --version`
- Verified working: listed 15,261 classes from the 1.7 `Assembly-CSharp.dll`.
- Useful commands:
  - List classes: `ilspycmd -l c "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll"`
  - Decompile a type: `ilspycmd -t Verse.Pawn "C:\...\Assembly-CSharp.dll"`
  - Full dump for searching: `ilspycmd -p -o .\decompiled "C:\...\Assembly-CSharp.dll"`
- PATH note: new terminals pick up `%USERPROFILE%\.dotnet\tools` automatically.

### ✅ Decompiled game source — `C:\Users\felip\dev\rimworld-decompiled`

- Full decompile of the 1.7 `Assembly-CSharp.dll`: 9,257 files, ~23.4 MB, one `.cs` per
  type grouped by namespace, plus `Assembly-CSharp.csproj`.
- Kept **outside OneDrive on purpose** (too many small files to sync safely).
- This is the primary API reference and the thing search agents grep.
- Regenerate after a game update:
  `ilspycmd -p -o C:\Users\felip\dev\rimworld-decompiled "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll"`
- Only `Assembly-CSharp` is dumped; use `ilspycmd -t <Type> <dll>` for other assemblies
  (e.g. `RimWorld.dll`, `UnityStubs.dll`).

---

## Optional / not installed

### ❌ Code editor (VS Code / Rider)

- Not required: code is written and built via CLI (`dotnet build`), runtime behavior
  is checked via `Player.log`.
- Add only if **you** want to browse the code yourself, or want breakpoint debugging.
- Cheap option: `winget install Microsoft.VisualStudioCode` + C# extension.
- Heavier option: JetBrains Rider (free for non-commercial use).

### ❌ Mod manager (RimSort)

- Not required. The in-game mod manager is enough for a single mod under development.
- `winget search RimSort` if you later want load-order tooling.

### ❌ Image editor (Aseprite / Krita / Photoshop)

- Only needed for custom textures/art. No code dependency.

### ✅ Steam Workshop uploader

- Built into the game (Dev Mode). No install needed.
- Workshop content root: `C:\Program Files (x86)\Steam\steamapps\workshop\content\294100`

---

## Compatibility notes (1.7 / Waylith)

- Ludeon's official 1.7 announcement: "Your mods shouldn't need any changes to work on 1.7."
  1.6 mods load through a Unity/Mono compatibility shim (`WaylithClr.AssemblyNameRedirects`,
  `LaxAssemblyBinding`, `UnityStubs.dll`).
- Known exception: mods built on **Prepatcher** need the updated 1.7 Prepatcher dependency.
- Yellow "potentially unsupported" tags in the mod list are cosmetic (version number only).
- For **new** mods, target `net10.0` and reference the 1.7 assemblies.
  A `net472` build would be needed only for dual 1.6 + 1.7 support (requires the 1.6
  reference assemblies via Steam beta rollback — not set up).

---

## Ready-to-work checklist

- [x] .NET 10 SDK installed
- [x] Build against 1.7 game assemblies verified
- [x] ilspycmd installed and reading 1.7 assemblies
- [x] Git installed and configured
- [x] Harmony 1.7 reference assembly available
- [x] Local mods folder exists (`<game root>\Mods`, created automatically)
- [x] Dump decompiled `Assembly-CSharp` for searching
- [ ] Create the mod project (folder layout + `.csproj` + `About/About.xml`)
- [ ] Enable Dev Mode in-game and confirm a test mod loads

---

## Quick verification commands

```powershell
dotnet --list-sdks
ilspycmd --version
git --version
Get-Content "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Version.txt"
Test-Path "C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods"
Test-Path "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs\Player.log"
Test-Path "C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll"
```
