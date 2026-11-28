<p align="center"><img src="docs/media/banner.png" alt="Justice LS - Arrests become persistent court cases, prison buses and courthouse protests" width="100%"></p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-JUSTICE-LS/releases/latest"><img alt="download" src="https://img.shields.io/badge/download-v1.0.0-FFC24D?style=for-the-badge&labelColor=0B1220"></a>
  <a href="#status"><img alt="status" src="https://img.shields.io/badge/status-loaded%20in%20game-FFC24D?style=for-the-badge&labelColor=0B1220"></a>
  <img alt="tests" src="https://img.shields.io/badge/tests-72%20checks-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="warnings" src="https://img.shields.io/badge/warnings-0-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="GTA V" src="https://img.shields.io/badge/GTA%20V-Legacy-E8F1FF?style=for-the-badge&labelColor=0B1220">
  <a href="#compatibility"><img alt="Enhanced" src="https://img.shields.io/badge/Enhanced-not%20yet-5A6478?style=for-the-badge&labelColor=0B1220"></a>
  <a href="LICENSE"><img alt="license" src="https://img.shields.io/badge/license-MIT-E8F1FF?style=for-the-badge&labelColor=0B1220"></a>
</p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-JUSTICE-LS/releases/latest"><b>Download</b></a> &nbsp;·&nbsp; <a href="#install">Install</a> &nbsp;·&nbsp; <a href="#controls">Controls</a> &nbsp;·&nbsp; <a href="#configuration">Configuration</a> &nbsp;·&nbsp; <a href="docs/ARCHITECTURE.md">Architecture</a> &nbsp;·&nbsp; <a href="https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER">Law & order mods in Los Santos Atelier</a>
</p>

---

**Justice LS** · Every arrest in Los Santos becomes a case that moves through California-style hearings, trial, sentencing and prison on the game clock, whether you are watching or not. If you escape the police an arrest warrant stays on file and patrols can recognize you; if you are arrested you get a court date to keep. Big trials draw press, police lines and protests to the courthouse steps.

## Highlights

- Persistent docket saved to JusticeLS.state: arraignment, preliminary hearing, jury trial, sentencing, prison, release
- Court sits weekdays 08:30-16:30; real-calendar delays (48 h arraignment, 10 court days, 60 days to trial), scalable with Pace
- Your escapes leave a warrant of 3, 7, 30 days or until arrest; patrols recognize you, less if you change clothes
- Prison buses and vans drive the real road network between Bolingbroke and the courthouse, with sheriff escort for high-profile prisoners
- High-profile trials: press van, barriers, police line, vigil, rally or march, then joy or anger at the verdict
- Anger ends with three dispersal orders (PC 409), tear gas, a few arrests that become new cases; capped crowds for integrated GPUs

## Status

> [!NOTE]
> **Loaded in game, lightly played.** JusticeLS.log in the game scripts folder has 25 lines from one session on 2026-11-15 (about 19:46-20:48, by file times; the log has no date stamps): the script started, seeded 18 cases, logged 5 PLAYER_WARRANT events (1-4 stars) and 2 PLAYER_RECOGNIZED events. No errors. No hearing, courthouse scene, bus or player arrest lines appear in the log. Bug reports from longer sessions are very welcome.

## Install

**1. Script-mod basics** (GTA V Legacy, story mode):

|  | Version |  |
|---|---|---|
| ScriptHookV | current build for GTA V Legacy | [link](http://www.dev-c.com/gtav/scripthookv/) |
| ScriptHookVDotNet 3 | 3.7.0 nightly (built against nightly.188) | [link](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases) |
| Road Law LS *(optional)* | any build that reads Justice.Warrant |  |

**2. [Download Justice LS](https://github.com/martzloffeyden-hub/GTA-JUSTICE-LS/releases/latest)** (`GTA-JUSTICE-LS-v1.0.0.zip`), right-click the zip → *Properties* → *Unblock*, then copy its `scripts` folder into your GTA V folder. It adds:

```
scripts/JusticeLS.dll
scripts/JusticeLS.ini
```

**3. Play.** Load story mode and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>J</kbd> to set the courthouse to where you stand, facing the doors; the position and facing are written to the INI.

Uninstall: delete those files (or run `scripts\uninstall.ps1 -GameDir "<GTA V>"` from a clone, which moves them aside). Your existing `.ini` is never overwritten by `scripts\install.ps1`.

> [!WARNING]
> Single-player only. Never load script mods in GTA Online.

## Controls

| Keys | Action |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>J</kbd> | Set the courthouse to where you stand, facing the doors; the position and facing are written to the INI |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>P</kbd> | Demo: turn a high-profile trial into verdict day (verdict in 30 game minutes if the court is sitting) |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>B</kbd> | Demo: send an escorted prison bus toward the nearer of courthouse or prison |

## How it works

JusticeScript is a SHVDN3 script whose logic runs every 500 ms. A pure rule engine (Rules in JusticeRules.cs, no GTA references) advances each Case one hearing at a time from random draws and the game calendar converted to absolute minutes; DocketTick creates background arrests and high-profile cases from per-day rates, advances up to six due cases per pass while the court sits, and watches peds cuffed near the player to open cases for arrests it sees. PlayerTick tracks wanted episodes and turns an escape into a Warrant case and an arrest into bail plus a court date; a patrol-recognition check runs once a second while a warrant is active. CourtTick builds the courthouse scene within 260 m and BusTick starts prison runs within 400 m of either end, both with entities that are persistent only while owned and deleted when the player leaves. State is written atomically to a text file, and the warrant level is published for Road Law LS through AppDomain data.

The full design (main loop, engine facts it relies on, decisions and their reasons) is in **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)**.

## Works with the rest of the Atelier

Mods in [Los Santos Atelier](https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER) never reference each other: they share values through `AppDomain.CurrentDomain.SetData/GetData`. Each one runs fine alone; together they react to each other.

|  | Key | Type / source | Meaning |
|---|---|---|---|
| publishes | `Justice.Warrant` | int | Stars of the player's active arrest warrant, 0 when none; read by Road Law LS at traffic stops |

**Player safety.** Nothing in the mod can kill the player. The rioters' broken windows skip the player's current and last vehicle, tear gas is a visual particle effect with no damage, buses and crowds only exist near the courthouse and prison, and a conviction costs a fine and at most 48 game hours of detention (a teleport to the Bolingbroke gate), never years.

## Configuration

Everything lives in `scripts/JusticeLS.ini` (created by the zip, commented in English, never overwritten by the installer).

<details><summary>All 20 settings</summary>

| Key | Default | Meaning |
|---|---|---|
| `[General]` `Enabled` | `true` | Master switch for the whole mod |
| `[General]` `Notifications` | `true` | Show most ticker messages (your own hearing result and the demo messages always show) |
| `[General]` `WeazelNews` | `true` | Weazel News banners for big cases, at most one every 20 s |
| `[Docket]` `Pace` | `1.0` | Scale of the long calendar gaps (trial dates, retrials); 1.0 is realistic, 0.5 brings trials twice as soon; clamped 0.05-10 |
| `[Docket]` `NotableArrestsPerDay` | `3` | Background arrests per game day, in addition to the ones you witness |
| `[Docket]` `BigCasesPerMonth` | `3` | High-profile cases (officer, activist, official, murder, star) opened per game month |
| `[Courthouse]` `Protests` | `true` | Build the courthouse scene and protests |
| `[Courthouse]` `MaxCrowd` | `14` | Maximum protesters at the courthouse (0-30) |
| `[Courthouse]` `MaxPolice` | `6` | Maximum police officers on the line (0-12) |
| `[Courthouse]` `X` | `-544.9` | Courthouse forecourt X; default is the Rockford Hills civic center |
| `[Courthouse]` `Y` | `-204.4` | Courthouse forecourt Y |
| `[Courthouse]` `Z` | `38.2` | Courthouse forecourt Z |
| `[Courthouse]` `FacingHeading` | `` | Not in the shipped file: written by Ctrl+Alt+J, direction the crowd faces; without it the front is found by raycasts |
| `[Prison]` `Buses` | `true` | Run prison buses between Bolingbroke and the courthouse |
| `[Prison]` `X` | `1847.5` | Bolingbroke gate X |
| `[Prison]` `Y` | `2586.0` | Bolingbroke gate Y |
| `[Prison]` `Z` | `45.7` | Bolingbroke gate Z |
| `[Player]` `Warrants` | `true` | An escaped wanted episode leaves an arrest warrant and patrol recognition |
| `[Player]` `CourtDates` | `true` | An arrest creates a court date; missing it creates a warrant (PC 1320) |
| `[Player]` `Sentences` | `true` | A felony conviction costs a fine and 48 h of detention; off means the fine only |

</details>

INI key names are kept from the original release so existing configurations keep working.

## Compatibility

|  |  |
|---|---|
| GTA V Legacy | supported (built and checked against game build 1.0.3889) |
| ScriptHookVDotNet | 3.7.0 nightly (built against nightly.188) |
| GTA V Enhanced | not yet: GTA.Ped.Create, GTA.Prop.Create, GTA.Vehicle.Create (compile probe against ScriptHookVDotNet Enhanced 3.9.0) |

Every PC owner of GTA V Enhanced also owns GTA V Legacy (Steam, Epic and Rockstar Launcher list both), which is where the script-mod ecosystem lives.

## Build from source

```powershell
.\scripts\build.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
.\scripts\install.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
```

The build uses the .NET Framework 4 compiler that ships with Windows, treats every warning as an error, runs the test benches, checks the script entry points by reflection and writes `build\BUILD_REPORT.txt` with SHA-256 hashes. The game folder is only read, for compile-time references. Add `-ShvdnEnhancedDir <folder>` to probe the API against ScriptHookVDotNet Enhanced.

**Test bench:** 72 automated checks in `tests/JusticeTests.cs` - Console bench on the pure rules: calendar and court-day maths, offense and bail tables, every procedure branch (plea, dismissal, hung jury, acquittal, sentencing, prison, release), bus windows, warrant duration and recognition odds, crowd size and moods, and a full save-file round trip with corrupted lines ignored

## Limitations

- Only warrants and patrol recognition have been seen in a game log; hearings, buses and courthouse scenes are covered by code and rule tests only
- No verified downtown courthouse coordinates: the default is the Rockford Hills civic center, movable with Ctrl+Alt+J
- Cases are abstract records with no victims, witnesses or lawyers beyond scene extras
- The player's hearing must be attended on foot within 40 m of the courthouse during the eight hours after the set time
- Legal values follow California practice loosely and are rounded for play
- Hotkeys are hard-coded; the [Keys] INI section only documents them

## Roadmap

- Field-test hearings, prison buses and protests over several play sessions and tune from the log
- Courthouse presets or a verified courthouse location
- Configurable hotkeys
- Use creation calls that also compile against SHVDN Enhanced

## Credits

Concept, game design, rules and in-game testing by **[martzloffeyden-hub](https://github.com/martzloffeyden-hub)**. Code, test benches and documentation written with **[Claude](https://www.anthropic.com/claude)** (Anthropic) in Claude Code, as an AI pair-programmer. Decisions that shaped this mod:

- Concept of a justice system with memory: crimes no longer vanish, escapes leave warrants, arrests lead to court dates
- Weekday court hours and the already-busy docket at first launch ('the court already has cases in progress')
- Player sentence kept playable: a fine and at most 48 h of detention for a felony, in line with the nothing-can-kill-me rule
- Integrated-graphics budget: nothing exists far from the player, crowd and police capped in the INI, logic twice a second
- Rioters never damage the player's car and tear gas is harmless to the player
- Courthouse position made movable in game because no verified downtown courthouse coordinates exist; Rockford Hills civic center as default
- Warrant published as Justice.Warrant so Road Law LS finds it at a traffic stop
- Demo hotkeys for verdict day and the prison bus so the scenes can be seen without waiting

Part of **[Los Santos Atelier](https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER)**, an ecosystem of GTA V mods built by one player and Claude.

## Legal

Justice LS is an independent, non-commercial fan project. It is not affiliated with or endorsed by Rockstar Games or Take-Two Interactive. *Grand Theft Auto* and *GTA V* are trademarks of Take-Two Interactive. This repository contains no game files; the mod uses the game you own at runtime. Code is released under the [MIT License](LICENSE).
