# Code structure standard (read before you add a file, a class or a feature)

Adi, Dec 23: the code must be "properly structured and scalable", at "zero extra cost", safe for every lane, and it
must follow what large game studios do. The Dec 5 tidy-up put the files in feature folders and then slipped back,
because nothing checked it. So this standard is short, and **the build checks it** (`sh Tools/Guards/structure_lock.sh`).

## What it is taken from
- Unity's own advice for medium and large projects: small modules with no dependency loops, systems that talk through
  interfaces or events, one job per class, no "god" scripts, content as data, a named owner for every area
  (https://unity.com/en/blog/scaling-workflows-lessons-from-medium-to-large-projects).
- Unity's production sample "Boss Room": code split by domain, ONE entry point that wires the systems up (a
  "composition root"), a state machine for the flow of the app, messages between systems instead of direct references,
  no singletons everywhere (https://mp-docs.dl.it.unity3d.com/netcode/2.2.0/learn/bossroom/bossroom-architecture/).
- Architecture tests ("fitness functions"): the rules are checked by the build on every change, not by people.

## The layers: a folder uses only the layers BELOW its own
| Layer | Folders of `Assets/Scripts` | What lives there |
|---|---|---|
| 6 | `Diagnostics`, and the hub classes `GameManager` / `MenuUI` | test tools; the one place that wires the features up and runs the game's states |
| 5 | `UI`, `Cinematics` | menus, HUD, films |
| 4 | `Race`, `Career`, `Online` | the rules of a race, a season, an online room |
| 3 | `World`, `Car`, `People`, `Rendering`, `Sound` | what is drawn and heard |
| 2 | `Core` | settings, input, saving, small helpers |
| 1 | `Tracks` | the circuits as data: every circuit's definition and its road (step 3) |
| 0 | `Physics` (locked) | the car, the track and the AI as numbers; no Unity scene, no UI |

Today 32 links between folders still go up or sideways (listed as `edge` in `Tools/Guards/structure.lock`). They are old
debt: none may be added, and the structure steps below take them out one by one.

## The rules the build holds (the structure lock)
1. **No new wrong-way link.** A folder may start using a lower layer at any time. Up or sideways: no.
   Need something from above? The caller above passes it in (a value, an interface, a C# event it subscribes to).
2. **A new feature is its own class in its own file**, in the folder of its layer, with its own state. `GameManager`
   and `MenuUI` get no new files and no new fields: they hold ONE reference to the feature and call it.
3. **A feature never reaches back into `GameManager` or `MenuUI`.** They pass it what it needs.
4. **No new file over 1000 lines**, and a file already bigger does not grow past its locked size. New code goes in a
   new file; moving a class or a group of methods to its own file changes no compiled code.
5. **No new public changeable static.** State any feature can change from anywhere is how features get tangled. Make it
   private or `readonly`, or keep it in the feature's own object.
6. **Every script is in a feature folder** (`Docs/CODEMAP.md`); nothing in `Assets/Scripts` itself or in `Game/`.

Getting better never fails. If the lock fails on your change, put the code in the right place; do not loosen the lock.
`--tighten` (after an improvement) can only lower the numbers. `--relock` loosens them: only with Adi's OK.

## Zero cost: how the rules stay free
- Every rule above is about WHERE code is, not what it does: the same calls run in the same order.
- Per-frame code calls its feature directly (`feature.Tick(dt)`): no events, no interfaces, no allocation in the loop.
- C# events are for things that happen a few times in a race (lights out, a lap, a penalty, a setting changed), and
  are subscribed once at start-up.
- A step that only moves code must print `IL IDENTICAL` (`Tools/CompileCheck ... ildiff`). A step that changes running
  code is measured against main (frame time, draw calls, memory, GC) and must be the same or lower.

## How to add things (so the tenth one costs the same work as the first)
- **A feature** (a mode, a HUD part, a menu page, an assist): rules 1-3 above. One class, one folder, one owner lane.
- **A track**: one definition in `Tracks/Circuits.cs` with its own id and its own AI gains (`.Ai(...)`), added at
  the END of `Circuits.All`; then `sh Tools/Guards/circuit_order.sh --relock`. Find a circuit by its id
  (`Circuits.ById`, `Circuits.IndexOf`), never by a number written in code. Never reorder or remove: an online
  room's track and a "map" setting saved before step 4 still hold a circuit's place in the list.
- **A car, a team, a driver, an event of the season, the career or online**: a row in that feature's table (as in
  `Livery.Teams`, `MpRooms.Events`), found by id. The rules that use it stay in `Race` / `Career` / `Online`; the
  screen that shows it stays in `UI`. No `if (track == 3)` in code: what differs per item is a field of its row.
- **A setting or a saved value**: read and written through `Prefs` (`Core/Prefs.cs`, the same calls as PlayerPrefs:
  `Prefs.GetInt`, `Prefs.SetInt`, ...), never through PlayerPrefs itself: the structure lock fails when a file that
  did not call PlayerPrefs starts to. A constant key, listed in `Docs/SAVE-KEYS.md` (the build checks it); never
  rename. Read a value once and keep it; never read one in per-frame code.
- **A shader, a model, a texture**: the graphics lanes' files, as in `CLAUDE.md`.

## How lanes stay safe
- One owner per file (`CLAUDE.md`); ask for the rest in `Docs/COORDINATION.md`.
- Lanes never push `main`. The Builds lane merges one change at a time, and the build now runs every check by itself:
  syntax, full compile, save keys, physics lock, physics calibration, circuit order, online checks, structure lock,
  a search of the build logs for shader and C# errors, two smoke races and the low-end check.
- Files are moved or split only by the code-structure thread, inside an announced FREEZE, one step per commit, with
  `IL IDENTICAL` as the proof (`Docs/ARCHITECTURE-PLAN.md`).
- A branch made before the lock that fails it (a feature built as a new part of `MenuUI`, say) is put right on its
  branch, or the Builds lane asks Adi for a one-time relock and notes it in `Docs/COORDINATION.md`.

## The steps (1-3 on main Dec 24. Adi approved 4-7 on Dec 25: each merges alone, only when every proof passes at zero cost)
| Step | What | Makes true |
|---|---|---|
| 1 | the manual checks run in the build; the structure lock | nothing can slip back |
| 2 | `RealWorld`, `Trackside`, `Environment` split along their classes (moves only) | rule 4 for the three biggest files |
| 3 | the circuits' definitions and road data out of `Physics` into `Tracks/` (moves only). The AI tables stay: the AI code reads them by a circuit's place in the list, so they move with step 4 | a circuit is added without opening a physics file |
| 4 | tracks found by id, not by their place in a list; each circuit's AI tuning sits with its definition (`CircuitDef.aiGains`, `aiLowAero`); the chosen circuit is saved by its id (`mapId`). Left by place on purpose: an online room's track (both players' builds must agree, `MpUnity.CircuitsPrint`) | a track is one data entry |
| 5 | one settings class: `Prefs` (`Core/Prefs.cs`). First part (Dec 25): the class, the 241 calls of 21 files outside the menus and the career, and the lock rule. Left: the menu and career files (Menus lane, with its own work), and six files that read a value during a race or on a live screen (`RenderScale`, `SteeringWheel`, `TeamRadio`, `Livery`, `WorldBuilder`, `MpUiSignIn`): those first keep the value, then move | one place that reads and writes saved values |
| 6 | `GameManager` taken apart, one feature at a time. Started Dec 26 (Adi: "I need it scalable", "safely though"); **(a) is done on the Performance lane's branch** (`UI/HudDraw.cs`, `UI/HudPalette.cs`; how it was moved and proven: `Docs/refactor/step6a-hud-helpers.md`, and for the HUD's 16 shared colours `Docs/refactor/step6a2-hud-palette.md`; GameManager 953 fields -> 934). **(b) has its first feature there too**: the corner coach's card is the class `UI/CoachCard.cs` that `GameManager` holds in one field (`Docs/refactor/step6b-coach-card.md`: the pattern, the proof and its limits; GameManager 40 files / 934 fields -> 39 / 927). **What is left was surveyed** (`Docs/refactor/step6-survey.md`): eight small parts are loosely tied; every other part names 16 to 233 members of other parts, and taking one out would change frame code and could only be measured, not proven. **Closed Dec 26**: Adi chose "Merge three, stop there". The three moves are on main (4225034b, cbfc1b70, dfe1fb6a, build 1754) and the split ends with them: a new feature is its own class (the `CoachCard` pattern), the old parts of `GameManager` stay as they are. The plan as written Dec 25: it is a series, not one change (40 files, 953 fields), and most of it runs every frame, so each move is its own commit with its own cost measure. Order: (a) the HUD drawing helpers (`S`, `T`, `TF`, `Glass`, `Fade`, `Panel`: `Core/GameManager.cs`, `UI/RaceHud.cs`) into a class of their own, because a feature that draws needs them and the lock lets no new class reach back into `GameManager`; (b) then one feature per commit, the smallest and the furthest from menus, career and season first (`GameManagerCoach`, `GameManagerArrows`, `GameManagerMate`, `GameManagerLookBack`, `GameManagerTrain`): its fields and methods become a class that `GameManager` holds and passes what it needs; (c) the big ones last (`GameManagerPerf`, `GameManagerFormation`, `GameManagerProgress`, `GameManagerSettings`) | rules 2 and 3 for the old code too |
| 7 | one assembly per layer (asmdef), Physics first, with a phone A/B. Not merged (Dec 25). Ready: `Physics/` uses only `System`, compiles alone, and the rest of the game compiles against it (`Tools/CompileCheck asm ../../Assets/Scripts Physics FormulaSim.Physics`); no code finds a type by its name. Open: IL2CPP builds the car's code in another module then, so it merges only after a frame-time A/B on Adi's phone shows the same or better. The gain is small: the structure lock already holds rule 1 in the build | the compiler holds rule 1 |
