# Justice LS - architecture

Justice LS is a ScriptHookVDotNet 3 (Legacy) script for GTA V story mode. It gives the city a justice system with memory: every arrest becomes a case that moves through the California criminal procedure on the game clock, whether or not the player is nearby. The player's own crimes stay on file too. Escaping the police leaves an arrest warrant behind, and being arrested produces a court date that has to be kept.

Assembly `JusticeLS`, script class `JusticeLS.JusticeScript`, about 1,560 lines of C# including tests.

## Problem it solves

Vanilla GTA V forgets everything: a 5-star escape and an arrest both reset to a blank slate, and the courts, prisons and protests that the world implies never appear. The mod keeps a persistent docket and makes three visible things out of it:

1. A pure rule engine that advances cases through arraignment, preliminary hearing, trial, sentencing and prison with realistic delays.
2. Prison buses that carry in-custody defendants between Bolingbroke and the courthouse.
3. Courthouse scenes (press, police line, protesters) around high-profile trials, ending in a verdict reaction: joy, or anger with dispersal orders and tear gas.

## File layout

| File | Role |
|------|------|
| `src/JusticeRules.cs` | Pure rules, no GTA reference: enums, `Case`, calendar maths, procedure, bail, sentences, crowd size, moods, slogans, save-file format |
| `src/JusticeScript.cs` | Script entry point: config, clock, main loop, key handling, spawning helpers, save/load, logging |
| `src/Cases.cs` | Docket tick, seeding, arrest watching, the player's wanted episodes, warrants, recognition, court dates and hearings |
| `src/Court.cs` | Courthouse scene: press, police line, crowd, moods, black bloc, dispersal orders, tear gas |
| `src/Bus.cs` | Prison bus runs between Bolingbroke and the courthouse |
| `tests/JusticeTests.cs` | Console test bench for `JusticeRules.cs` |

`JusticeScript` is one `sealed partial class` split over four files. Everything that touches the game lives there; everything that decides lives in `Rules`, a static class that takes numbers (minutes, random draws) and returns state changes and short strings. That split is what makes the procedure testable without the game.

## Main loop

`OnTick` runs every frame but returns immediately unless `Game.GameTime >= nextSlow`; the real logic runs every 500 ms. Each pass:

1. `PlayerTick` always runs. It tracks wanted episodes (see below) and publishes `Justice.Warrant`.
2. If a mission or a cutscene is active, the scene and buses are cleared once (`suspended`) and the pass ends. Missions are never decorated with courthouse extras.
3. `DocketTick`: spawns new cases, advances due cases, prunes, and checks the player's court date.
4. `CourtTick` (if `Protests`): builds or tears down the courthouse scene.
5. `BusTick` (if `Buses`): starts and cleans up bus runs.
6. If the docket changed, `Save()` at most every 5 seconds.

Any exception inside the pass is logged with its stack trace and the loop backs off for 3 seconds instead of killing the script. Key handlers have their own try/catch.

## The clock

`Now()` converts the game's calendar (`GET_CLOCK_YEAR`, `_MONTH`, `_DAY_OF_MONTH`, `_HOURS`, `_MINUTES`) into an absolute minute count with `Rules.GameMinute`, using .NET `DateTime` for weekday arithmetic. All case dates are stored as such minutes. Courts sit on weekdays 08:30-16:30 (`Rules.InSession`); `AfterCourtDays` skips weekends. If the game clock jumps (a loaded save, the player sleeping, a mod changing the time), `DocketTick` treats an elapsed value below zero or above 30 days as zero rather than generating a flood of arrests.

## The procedure (`Rules.Advance`)

Stages: `Arrested -> Prelim (felonies) -> Trial -> Sentencing -> Prison -> Closed`, plus `Warrant` for the player. (`Stage.Arraigned` exists in the enum but is never assigned: the arraignment is the first `Advance` from `Arrested`.) One call to `Advance` is one hearing. The caller supplies three random draws, so tests can force every branch.

- Arraignment within 48 h for felonies and anyone in custody (PC 825); a cited misdemeanor gets a date about 15 court days out.
- Misdemeanors plead guilty 70 % of the time at arraignment, otherwise go to a short trial.
- Felonies get a preliminary hearing 10 court days later (PC 859b). With weak evidence (< 30) it can be dismissed. Otherwise 75 % plead (20 % for high-profile cases), the rest go to jury trial.
- Trial length is 3-8 days (8-15 for high-profile cases), one `Advance` per trial day. On the last day: 5 % hung jury (new trial in 30 days), else guilt is drawn against `GuiltyChance(evidence)` (15 % at zero evidence, 95 % at 100).
- Sentencing 14-19 court days after a felony verdict (PC 1191); misdemeanors and the player are sentenced the same day. Sentences are in days (`Rules.Sentence`): homicide 15-25 years, robbery 2-5, burglary 1-3, a first DUI 2-4 days. More than a year in a felony means state prison (Bolingbroke); otherwise county jail and probation.
- Pace (`Docket.Pace`) scales only the long calendar gaps (trial dates, retrials), not the 48 h and 10-court-day statutory steps.

Why a rule engine with random draws instead of a scripted storyline: the docket has to run for dozens of cases in the background with no player involvement, and it has to be reproducible in a test.

## Docket and cases (`Cases.cs`)

- **Seeding.** On first run with an empty docket, `Seed` creates 16 ordinary cases at random stages plus two high-profile trials (one reaches verdict this week), so the court is never empty.
- **Background arrests.** `NotableArrestsPerDay` and `BigCasesPerMonth` are turned into per-tick probabilities from elapsed game minutes. Offense mix follows `Rules.StreetArrest` (roughly the shape of real arrest statistics: 18 % drug possession, 14 % assault, and so on).
- **Witnessed arrests.** Every 2 s `WatchArrests` scans peds within 60 m for `IS_PED_CUFFED` / `IS_PED_BEING_ARRESTED` and opens a case for each, so arrests by vanilla police, other mods, or the mod's own protest line enter the docket. Peds from the protest crowd get "unlawful assembly" (60 %) or vandalism.
- **High-profile cases** (`Rules.MakeHigh`): a police officer tried for a shooting, an arrested activist, a corrupt councilmember, a murder trial, or a Vinewood star's DUI. Each carries a `Feel` (who shows up: supporters, anger, or both camps) and gets Weazel News tickers.
- **Pruning.** Closed non-player cases are dropped 30 days after closing, and the list is capped at 160 cases (oldest ordinary case first). High-profile and player cases are kept.
- At most 6 cases advance per pass, and only while the court is in session (prison releases are exempt).

## The player's side

`PlayerTick` follows `Game.Player.Wanted.WantedLevel`. A wanted episode starts at the first star and remembers peak stars, the outfit (drawables for torso, legs, shoes and hair), whether the player was busted (`IS_PLAYER_BEING_ARRESTED`) and whether a mission was active. When the stars clear (`EndEpisode`):

- Mission episodes are ignored entirely, since scripted missions manage their own police.
- Busted: the player is booked, a bail agent takes 10 % of the bail schedule from the player's money, and the case gets a court date.
- Escaped: the case stays open as a `Warrant` stage, with length by stars (`WarrantDays`: 3, 7 and 30 days for 1-3 stars, until arrest for 4-5).

`Recognition` runs once a second while a warrant is active and the player has no wanted level. For each patrol officer within 30 m who faces the player and has line of sight, `Rules.RecognizePerSecond` gives a chance that grows with stars, fades with days since the crime (10-day time constant), drops to 25 % if the outfit changed and halves beyond 15 m. A hit sets the wanted level to 1-3 stars.

`PlayerDocket` handles the court date: the player must be on foot within 40 m of the courthouse between the scheduled time and eight game hours after it. Then `Hearing` fades the screen, advances the case, applies the fine (`PlayerFine`: 1,000 or 10,000) and, for a felony conviction, advances the clock by 48 hours and puts the player at the Bolingbroke gate. If the window passes, the case flips to a warrant (PC 1320, minimum 2 stars).

Design decision: the player's sentence is a fine and at most 48 hours, never years. The project rule is that nothing in the mod can end the playthrough, so the legal consequences stay playable. `DocketTick` skips player cases; only `Hearing` advances them.

## Prison buses (`Bus.cs`)

On weekdays 06:00-08:15 a morning run brings in-custody defendants who have a hearing that day (`Rules.RidesBus`); 16:15-18:30 an afternoon run takes some back (15 % chance per eligible defendant). A run only exists when the player is within 400 m of either end, so no bus drives across the map unobserved. If the player is near the courthouse, the bus is created 280 m up the road and arrives; if near the prison, it leaves from the gate. The driver uses `TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE`, so the bus drives the real road network. With three or more riders it is a `pbus`, otherwise a `policet`; a high-profile prisoner adds a sheriff car using `TASK_VEHICLE_ESCORT`. On arrival the guard and prisoners walk to the courthouse door. Runs are deleted 30 s after unloading or when 650 m from the player, at most two at a time.

## Courthouse scene (`Court.cs`)

`CourtTick` measures the distance to the courthouse. Beyond 340 m the scene is cleared; inside 260 m it is (re)built. It picks the case with the biggest `Rules.CrowdSize` (zero for ordinary cases, 30 % on hearing days, 50 % on trial days, 100 % on verdict day and for 6 game hours after, none at night) and builds a scene keyed by `session + case id + size`. A key change rebuilds; a mood change only re-tasks the same people.

The scene holds a deputy and three lawyers when the court sits; for a big case also a press van, two camera crews, barriers and a police line, a riot van when tense or at full size, candles for a vigil, a petition table and signs for a rally or march, and the crowd itself. A march starts 70 m away and walks in. The crowd is capped by `MaxCrowd` (default 14, hard max 30) and the police by `MaxPolice` (default 6, hard max 12).

Moods (`Rules.MoodOf`): vigil for homicide and police shootings before the verdict, rally for the activist, march otherwise. After the verdict the same people turn to celebration or tension, depending on the case: an officer acquitted or a councilmember cleared means anger (a conviction in the remaining cases is a rally, an acquittal is anger). In tension, the crowd gets flares; a black bloc fringe of up to three peds smashes parked, empty, non-persistent cars nearby (never the player's current or last vehicle); then three LSPD dispersal orders 25 s apart (PC 409), then tear gas particles, the crowd flees, and up to two black bloc peds are arrested by the police line, which produces cases of their own. After a dispersal the street stays empty for the rest of that game day.

Unknown courthouse position: no verified downtown courthouse coordinates were available. The default is the Rockford Hills civic center (-544.9, -204.4, 38.2). Ctrl+Alt+J on the steps, facing the doors, rewrites `[Courthouse]` X/Y/Z and `FacingHeading` in the INI. Without a heading, `FindFront` casts 12 rays and takes the open side as the front.

## Game-engine facts it relies on

- `GET_CLOSEST_VEHICLE_NODE_WITH_HEADING` gives a road node near the courthouse and the prison, so a bus starts on a road with a heading.
- Peds created from script need `IsPersistent = true` to survive; the mod sets it on everything it spawns and clears it before `Delete()`, so nothing leaks (`Drop`).
- `TASK_START_SCENARIO_IN_PLACE` provides the crowd animations (cheering, signs, phone, paparazzi).
- Smoke and flares use looped particle effects from the `core` asset (`exp_grd_flare`, `exp_grd_bzgas_smoke`); the gas is visual only and does no damage.
- `IS_PED_CUFFED` and `IS_PED_BEING_ARRESTED` identify arrests no matter who caused them.
- Models are checked with `IsInCdImage` before requesting, and failed spawns return `null` and are skipped.

## Interop

Published through `AppDomain.CurrentDomain.SetData`:

| Key | Type | Meaning |
|-----|------|---------|
| `Justice.Warrant` | `int` | stars of the player's active arrest warrant, 0 if none. Road Law LS reads it at a traffic stop and arrests the player |

The mod reads no keys from other mods.

## State and persistence

`scripts\JusticeLS.state` is one text line per case: `C|id|name|offense|stage|feel|outcome|player|custody|high|arrested|next|release|evidence|trialDays|dayOfTrial|sentenceDays|stars|decidedAt|outfit`, preceded by a comment line. `Rules.Parse` ignores lines that do not start with `C` or have fewer than 20 fields, skips lines with number format errors, and clamps enum values into range. `Save` writes a `.tmp` file and swaps it in with `File.Replace`; a failed load copies the bad file to `.bak_<timestamp>`. Names and outfits have `|` and newlines stripped on write. Enum values are stored as numbers, so new members must be appended and the clamp bounds in `Parse` extended.

## Performance budget

The project owner plays on integrated graphics (Intel Iris Xe), so: nothing exists unless the player is near (courthouse 260 m, buses 400 m), crowd and police are capped by INI, logic runs twice a second, and the main loop is a no-op between passes. The log rotates by deleting itself above 1 MB.

## Test bench

`tests/JusticeTests.cs` compiles `JusticeRules.cs` alone into a console program (72 checks, exit code 1 on any failure). It proves:

- Calendar: weekday maths, "next court day after Friday is Monday", 10 court days is two weeks, session hours, `Pace` shortens timelines.
- Offenses: felony/misdemeanor split, bail ordering, custody rule, the 18 % drug share over 10,000 draws, every offense has a label, sentence floors, readable durations.
- Procedure: robbery walks arraignment, preliminary hearing, plea, sentencing, prison, release; a weak-evidence homicide goes to an 8+ day trial and an acquittal; hung juries reschedule; dismissals; misdemeanor summons; bus eligibility and the weekday bus windows.
- Player: warrant length by stars, warrants never expire at 4 stars, recognition is helped by the outfit, hurt by time and zero beyond 30 m; fines and the 48 h cap.
- Street: crowd size by day type, moods before and after verdicts, slogans, tension growth.
- Save: a full round trip of every field, and corrupted lines ignored.

It does not cover anything that calls the game: spawning, tasks, particle effects, the clock natives.

## Limitations

- Gameplay evidence is thin (see `facts.json`): only warrants and recognition appear in the sample log; hearings, buses and courthouse scenes have not been seen in a log.
- The default courthouse is a civic building standing in for a courthouse, so the scene may not fit the geometry of a custom location until `FacingHeading` is set.
- The player's hearing blocks the script thread for about 1.6 s (two `Wait` calls around the screen fade).
- Ambient speech calls and scenario names are not validated; a missing one does nothing.
- Cases are abstract: they have no victims, witnesses or lawyers beyond the scene extras.
- The rule values follow California practice loosely and are rounded for play. This is a game simulation, not legal reference.
- Text is in English only; the former French user-facing text was translated for this release.
