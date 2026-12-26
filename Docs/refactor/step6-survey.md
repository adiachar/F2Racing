# Step 6: how far a proven move can go (survey of GameManager's parts, Dec 26)

After steps 6a, 6a2 and 6b (`step6a-hud-helpers.md`, `step6a2-hud-palette.md`, `step6b-coach-card.md`) every part of
`GameManager` was looked at for what it would take to make it a class of its own under the same proof. The table is
rough on purpose (it counts names, it does not bind them): for each file with a part of `GameManager`, its lines, the
fields and the methods / properties it declares, how many members declared in OTHER parts it names (fields /
properties / methods), and how many of its own members other parts name. Sorted by how tied it is. A file that
opens the class twice (`Cinematics/PostRace.cs`) has two rows.

| part | lines | fields | methods | names of other parts it uses (f/p/m) | its names used by other parts |
|---|---|---|---|---|---|
| `Diagnostics/TreeStudio.cs` | 105 | 4 | 5 | 2 (2/0/0) | 3 |
| `Online/GameManagerAccount.cs` | 61 | 5 | 3 | 4 (1/1/2) | 1 |
| `Core/GameManagerArrows.cs` | 85 | 5 | 10 | 4 (2/1/1) | 11 |
| `Sound/CommentaryRace.cs` | 429 | 0 | 2 | 5 (3/0/2) | 0 |
| `Race/GameManagerMate.cs` | 77 | 0 | 6 | 5 (3/1/1) | 6 |
| `Cinematics/PostRace.cs` | 1588 | 0 | 0 | 6 (5/0/1) | 15 |
| `Core/GameManagerWheel.cs` | 176 | 9 | 12 | 8 (6/1/1) | 9 |
| `Diagnostics/ShotCine.cs` | 171 | 13 | 5 | 10 (8/0/2) | 4 |
| `Race/WeatherLive.cs` | 160 | 16 | 6 | 14 (10/2/2) | 3 |
| `Cinematics/StoryFilm.cs` | 1989 | 3 | 8 | 16 (9/1/6) | 3 |
| `Cinematics/PostRace.cs` | 1588 | 8 | 17 | 17 (14/1/2) | 15 |
| `Core/GameManagerFormation.cs` | 564 | 2 | 10 | 17 (14/1/2) | 10 |
| `Race/PitRoad.cs` | 178 | 5 | 7 | 22 (16/3/3) | 7 |
| `UI/HudEditor.cs` | 231 | 21 | 25 | 25 (12/11/2) | 18 |
| `Cinematics/PreRace.cs` | 2012 | 7 | 11 | 26 (17/2/7) | 15 |
| `Diagnostics/ShotRaceFilm.cs` | 160 | 9 | 10 | 28 (24/0/4) | 3 |
| `Race/PenaltyServe.cs` | 349 | 22 | 22 | 28 (27/1/0) | 16 |
| `Core/GameManagerPractice.cs` | 154 | 21 | 9 | 28 (23/1/4) | 6 |
| `Core/GameManagerRaceControl.cs` | 224 | 21 | 12 | 29 (21/2/6) | 12 |
| `Sound/Commentary.cs` | 525 | 1 | 4 | 31 (24/5/2) | 1 |
| `Sound/TeamRadio.cs` | 856 | 0 | 1 | 32 (28/3/1) | 0 |
| `Core/GameManagerTrain.cs` | 169 | 24 | 7 | 33 (26/2/5) | 13 |
| `Core/GameManagerPerf.cs` | 491 | 49 | 35 | 34 (29/2/3) | 20 |
| `Core/GameManagerLookBack.cs` | 170 | 14 | 10 | 35 (29/3/3) | 14 |
| `Race/RaceRetire.cs` | 52 | 0 | 2 | 36 (23/3/10) | 2 |
| `Core/GameManagerProgress.cs` | 592 | 60 | 52 | 36 (27/1/8) | 19 |
| `Cinematics/ReplayHud.cs` | 249 | 12 | 5 | 37 (30/0/7) | 1 |
| `Core/GameManagerStart.cs` | 240 | 12 | 21 | 40 (27/4/9) | 23 |
| `People/PitCrew.cs` | 1036 | 10 | 13 | 41 (29/3/9) | 13 |
| `Race/TyrePit.cs` | 343 | 31 | 23 | 41 (28/3/10) | 28 |
| `UI/Radar.cs` | 317 | 28 | 16 | 42 (31/3/8) | 7 |
| `Online/GameManagerOnline.cs` | 291 | 27 | 21 | 42 (35/0/7) | 16 |
| `Race/Qualifying.cs` | 620 | 27 | 26 | 47 (30/4/13) | 21 |
| `Diagnostics/DebugShots.cs` | 797 | 21 | 14 | 52 (47/0/5) | 10 |
| `Cinematics/GameManagerVideo.cs` | 573 | 30 | 29 | 53 (35/1/17) | 16 |
| `Career/CareerSession.cs` | 227 | 2 | 15 | 57 (47/3/7) | 10 |
| `Cinematics/GameManagerReplay.cs` | 368 | 26 | 17 | 58 (42/0/16) | 27 |
| `Core/GameManagerSettings.cs` | 560 | 81 | 43 | 80 (51/11/18) | 61 |
| `UI/RaceHud.cs` | 1415 | 126 | 67 | 99 (69/13/17) | 49 |
| `Core/GameManager.cs` | 1747 | 175 | 89 | 233 (60/19/154) | 153 |

## What it says
- **The coach card was the clean case**: its own state, two methods, four values of the hub. It is out (step 6b).
- **A few parts are loosely tied** (2 to 14 names): `TreeStudio` (a test tool), `GameManagerAccount`, `GameManagerArrows`
  (the Car physics lane is changing it now), `CommentaryRace`, `GameManagerMate`, `GameManagerWheel`, `ShotCine`,
  `WeatherLive`. Loosely tied is not the same as movable under the proof: `GameManagerAccount` builds its rows from
  lambdas that call back into the hub (`CloseSettings`, `Flash`, `InRace`), and `GameManagerMate` has no state of its
  own (six methods on the hub's session values). Each needs a small design of what it is handed, and each is menu or
  session code, not frame code.
- **Everything else names 16 to 233 members of other parts**, and most of it is named back by 10 to 153. `LookBack` (35),
  `Train` (33), `Practice` (28), `Perf` (34), `RaceHud` (99), `Settings` (80): these are not features that happen to
  sit in `GameManager`, they are `GameManager`. To take one out, the values it shares (the car, the camera mode,
  paused, the HUD's layout, the session's kind ...) would first have to become objects that several features read.
  That changes code that runs every frame, and a change of that kind **cannot be proven identical**: it can only be
  measured, on the low-end check and on the phone.

## What follows for the plan
1. What step 6 was for is reached with the three moves: a NEW feature can be a class of its own, because what it needs
   to draw (`HudDraw`, `HudPalette`) no longer belongs to `GameManager`, the pattern is written down and proven once
   (`CoachCard`), and the structure lock lets `GameManager` and `MenuUI` grow by no file and no field. `GameManager`
   stops growing from here on.
2. Taking the OLD tangled parts out is a different kind of work (a redesign of shared state, measured, not proven)
   and touches the race's frame code, which Adi asked not to change. It is not started, and is Adi's call.
3. If more is wanted under the proof, the order is the loosely tied parts above, one per commit, each with its own
   test build, menu and session code first.

## Decided (Adi, Dec 26, 2:02 PM IST, card "Merge the three proven structure moves and stop the split there?")
"Merge three, stop there." The three moves are on main (4225034b, cbfc1b70, dfe1fb6a, build 1754) and the split of
`GameManager` ends with them: points 2 and 3 above are not planned work. From here on a new feature is a class of its
own (the `CoachCard` pattern, `Docs/refactor/step6b-coach-card.md`), and the old race code is left as it is.

