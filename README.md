# Combat Loadouts

Per-pawn combat loadouts for **RimWorld 1.7**, built on top of normal colony storage.

Give a colonist a named loadout — armour, a weapon, whatever the kit needs — then press one
gizmo to make them fetch and equip it. Press it again to send the gear back to storage and put
their work clothes back on.

## Features

- **By-def loadouts.** Any short bow satisfies "short bow"; two pawns can share a type.
- **One item per wearable slot.** Picking a different helmet, pair of pants or weapon swaps the
  old entry out, so a loadout never holds two things the game would not let a pawn wear together.
- **Policy-aware apparel.** Only the durability range of the pawn's apparel policy is applied,
  so a work-clothes policy does not block combat armour.
- **Nothing is lost on unequip.** Gear the loadout displaced (work clothes, old weapon) is
  remembered and put back on afterwards, without being forced.
- **Storage-aware.** Equips from stockpiles, shelves, the ground **and deep containers** such as
  gear lockers or the Odyssey outfit stand; unequip walks the kit to a valid stockpile and
  refuses to start if there is nowhere to put it.
- **Optional Combat Extended support.** With CE active, pick ammunition in the Ammo tab; the
  pawn fetches it with the kit and a generated CE combat loadout keeps them supplied. CE
  throwables such as grenades and javelins stay under Weapons and get a count box (default 1)
  so a colonist can carry several. CE is never required and no CE types are touched when CE is
  absent.
- **Named loadouts and presets** saved in the colony save, with a picker, search and colony
  item counts.
- **Draft-safe jobs.** Drafting or undrafting does not cancel an equip/unequip in progress.
- **No new buildings, no DLC requirement.**

## Requirements

- RimWorld **1.7** (tested on 1.7.5028)
- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)

## Install

1. Download the latest release `.zip`.
2. Extract the `CombatLoadouts` folder into your RimWorld `Mods` folder.
3. Enable **Combat Loadouts** after Harmony and restart the game.

## Usage

- Select a colonist → gizmo **Edit combat loadout** → pick apparel and weapons from the map.
- The other gizmo toggles the kit: **Equip** when idle, **Unequip** when something from the
  loadout is on the pawn.
- In the editor: give the loadout a name, **Save** it as a reusable preset, **Select preset…**
  to switch, trash icons to delete a loadout or a preset.

## Known limitations

- Combat Extended is optional: the Ammo tab and CE loadout management appear only while CE is
  active. Without CE, loadouts have no ammunition entries.
- Deep containers are searched when they are player-owned buildings implementing `IThingHolder`;
  pawn inventories, ancient/other-faction containers and containers that lock themselves
  (e.g. an outfit stand with "allow removing items" off) are ignored.
- English only for now.

## Building from source

```powershell
dotnet build CombatLoadouts/Source/CombatLoadouts.csproj
```

The DLL is copied to `CombatLoadouts/Assemblies/`. The project references the installed game's
assemblies (`Assembly-CSharp.dll`, `RimWorld.dll`, `UnityStubs.dll`) and Harmony's `0Harmony.dll`
from the Workshop folder.

## Notes for contributors

- `main` is released; work happens on `feature/…` or `fix/…` branches and lands through a pull
  request.
- No Ludeon or Combat Extended code is copied; behaviour is reimplemented against the 1.7
  decompile.

## License

MIT — see [LICENSE](LICENSE).
