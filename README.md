# Catts Craptastic Mod Pack (7 Days to Die 3.x)

A modlet plus Harmony DLL that adds:

| Feature | What it does |
|---|---|
| **Quest tiers 7–70** | Every vanilla top-tier trader quest is cloned into tiers 7–70, with rewards scaling +15% per tier and extra minion spawns. |
| **Boss hunts** | A boss quest at every tier from 2 to 70: clear the POI and kill the boss plus their thralls. High tiers also pay out Prestige Kits. |
| **Bosses and minions** | 8 bosses × 6 grades (tier brackets 1–6, 7–15, 16–30, 31–45, 46–60, 61–70), each with a matching minion. HP goes up to 60×. |
| **Weapon XP** | Kills give XP to the weapon in your hand. XP raises the weapon's quality from 1 to 6. |
| **Weapon prestige** | When a weapon is quality 6 with full XP, a **Weapon Prestige Kit** resets it to level 1 and adds a ★. A starred weapon keeps quality‑6 stats, and each level after that adds +6% damage. Up to 10 stars. |
| **14 new weapons** | Ripper SMG, Marksman DMR, Hellfire LMG, Machine Pistol, Hand Cannon, Slugger, Dragon Auto-Shotgun, Anti-Materiel Rifle, Frontier Rifle, Predator Bow, Warhammer, Katana, Flanged Mace, Halberd. Craft them at a workbench from the base weapon plus parts. |
| **Vehicle variants** | Every vanilla vehicle gets a **Turbo** variant (+35% speed and torque) and an **Armored** variant (2.5× durability, heavier, slower). Craft them from the base vehicle. |

## Players: install and update

- **First time:** download `CattsCraptasticModPack-Installer.exe` from the [latest release](https://github.com/retrospective-dev/7dicks/releases/latest) and double-click it.
- **Updates:** double-click `CattsCraptasticModPack-Updater.exe` (same release page; keep it). It checks GitHub, downloads the newest release and installs it, or says you're up to date.

If Windows shows "Windows protected your PC", click More info → Run anyway. Start the game from Steam with EAC unticked.

## Server admin: build (once per update)

1. Download this repo (Code → Download ZIP) and unzip it.
2. Double-click **`Build.bat`**. It finds the game, downloads Python and the .NET SDK if missing, builds the mod against your game, installs it for you, and writes **`CattsCraptasticModPack-Installer.exe`** next to `Build.bat`.
3. Give players that .exe (attach it to a GitHub release, or commit it to the repo).
4. Copy `7 Days To Die/Mods/CattsCraptasticModPack` from your PC into the server's `Mods` folder.

Players and the server must all be on the same game version as the machine that ran `Build.bat`.

## Manual install

1. **Generate the XML from your own game files.** This is required for the quest and vehicle variants:
   ```bash
   python tools/generate.py --game "C:/Program Files (x86)/Steam/steamapps/common/7 Days To Die"
   ```
   The generator copies vanilla quests and vehicles out of *your* `Data/Config`, so the output matches the build you run. It also checks every vanilla name the mod extends and skips (with a warning) anything your build lacks. If you run it without `--game`, you only get the bosses, weapons and prestige parts.

2. **Build the DLL.** You need the .NET SDK.
   ```bash
   dotnet build Source -c Release -p:GamePath="C:/Program Files (x86)/Steam/steamapps/common/7 Days To Die"
   ```
   The build writes `Mods/CattsCraptasticModPack/CattsCraptasticModPack.dll`.

3. Copy `Mods/CattsCraptasticModPack` into the game's `Mods` folder.
4. **Turn off EAC.** The mod ships a DLL. On a server, install the mod on the server and on every client.

## How prestige works

- A weapon's **level** is its vanilla quality, 1 to 6. XP is stored on the item, so it survives dropping, trading and saving.
- The XP needed for the next level is `150 × level^1.35 × (1 + 0.35 × stars)`.
- **Effective level** = `level + 5 × stars`. So 1★ Lv1 has effective level 6 (vanilla Q6 stats), and 1★ Lv6 has effective level 11 (Q6 stats +30% damage).
- The item name shows `★N (xp/needed XP)` or `(PRESTIGE READY)`.
- To prestige, keep the ready weapon in your toolbelt, hold a Prestige Kit and use it. The kit is not used up if no weapon is ready.

You can change all the numbers in `Mods/CattsCraptasticModPack/Settings.xml` without rebuilding.

## Tuning content

Edit `tools/mod_data.py` (bosses, grades, weapons, vehicle variants, reward scaling), then run `generate.py` again.

## Custom weapon models

1. Put source models in `Models/Weapons/<item>/` (`.obj` or `.dae` + textures; folder names in `Models/Weapons/README.md`).
2. Run `python tools/prepare_models.py` (needs `pip install pillow numpy pycollada`). It writes game-ready copies to `Mods/CattsCraptasticModPack/Models/`.
3. Rebuild/copy the mod as usual. Players need the `Models` folder too (it's inside the mod folder).

In game the model is auto-scaled and lined up onto the vanilla weapon it replaces. If one points backwards, sits wrong or is the wrong size, edit `Mods/CattsCraptasticModPack/Models/models.xml` (`flip`, `rotate`, `scale`, `offset`) and restart; no rebuild needed. Models are static: gun parts don't animate on reload. Dedicated servers skip loading them.

## Layout

```
Mods/CattsCraptasticModPack/   the mod you install (Config/ is generated)
Source/                   C# Harmony DLL: weapon XP, prestige, star display, tier 7+ POI remap
tools/generate.py         XML generator (reads vanilla Data/Config)
tools/mod_data.py         all tunable content
tools/test_fixture/       tiny fake Data/Config for testing the generator
```

## Known limits / verify in-game

This mod was **not tested in a running game**. The C# compiles against API stubs, and the generator was tested against a fake vanilla config. Check these first:

- **Quest tiers 7+** point at real POI tiers 4–6 through each quest's `poi_tier` setting (tuned in `tools/mod_data.py`). The Harmony POI remap is only a backup.
- **Trader UI** may only show tiers up to 6 even when tier 7+ quests are offered.
- **Multiplayer weapon XP** runs on the client that owns the player (`EntityPlayerLocal`). If your build fires kill events only on the server, XP won't count for remote clients.
- **The ★ glyph** may show as a box in some fonts. If so, set `StarGlyph` to `*`.
- Each Harmony patch loads on its own. If an API changed, the log shows `[Catts] X not applied` and the rest of the mod keeps working.
