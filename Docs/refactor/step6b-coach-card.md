# Step 6b, first feature: the corner coach's card leaves GameManager

The first feature that becomes a class of its own, and the pattern for the ones that follow (`Docs/STRUCTURE.md`,
rules 2 and 3): `GameManager` makes the feature, keeps it in ONE field, calls it and hands it what it needs; the feature
never reaches back. It was picked first because it is the smallest (54 lines, 8 fields, 2 methods) and far from menus,
career and season.

## What moved
`Core/GameManagerCoach.cs` (a part of `GameManager`) is now `UI/CoachCard.cs`, `sealed class CoachCard`: the constant
`CoachShow`, the field `coachT`, the six static arrays `cxT cxX cxZ crT crX crZ`, the static `coachOn` with its
property `CoachOn`, and the methods `CoachLap` and `DrawCoachCard`. The bodies are the same lines. It is in `UI/`
because it draws (a feature that draws lives in `UI/`; it uses `Race/CornerCoach.cs` and `Core/Prefs.cs` below it).

What `GameManager` does now (7 places in 6 files, all of them parts of `GameManager`):
- `Core/GameManager.cs`: one new field, `readonly CoachCard coach = new CoachCard();`
- `coachT = 0f` -> `coach.coachT = 0f` (`Core/GameManagerTrain.cs`, `Core/GameManagerPractice.cs`,
  `Career/CareerSession.cs`)
- `CoachLap(prCur, prBest, lap)` -> `coach.CoachLap(prCur, prBest, lap, line, track)` (`Core/GameManagerPractice.cs`)
- `coachOn = -1` -> `CoachCard.SettingsChanged()` (`Core/GameManagerSettings.cs`; the new method is that one statement)
- `DrawCoachCard();` -> `if (!(coach.coachT <= 0f)) coach.DrawCoachCard(Paused, hudT);` (`UI/RaceHud.cs`). The test is
  the card's own first line turned round, so while no card is up nothing is handed over and nothing is called.

## Script
`python3 Docs/refactor/step6b-coach-card.py [--dry]` from the repo root, on a tree that has steps 6a and 6a2. It
stops, writing nothing, unless every text it replaces is there exactly as often as it expects. A second run stops
("already moved"). Run on a clean copy of main 1e283245 + 6a + 6a2 it gives exactly the committed tree.

## The proof (the "feature" kind of `ildiff --helpers`, new with this step)
`cd Tools/CompileCheck && dotnet run -c Release -- ildiff <step 6a2 tree>/Assets/Scripts ../../Assets/Scripts --moves --helpers ../../Docs/refactor/step6b-coach-card.plan`
prints `IL IDENTICAL except where the hub reaches the feature (5 methods, printed above)`: Android and WebGL, without
and with optimisation, 716 / 715 types. It cannot print a plain `IL IDENTICAL`, because the seven places above are
not the same code any more. So the tool proves four things instead, each by machine, none by reading:

1. **The card's code is the same code.** The old tree's `CoachLap` and `DrawCoachCard` are printed as methods of
   `CoachCard` with `this` meaning the card, a read of `this.line` / `this.track` / `this.Paused` / `this.hudT` printed
   as a read of that argument. They must then match the new tree's methods instruction for instruction, at both
   optimisation levels. Any other use of `GameManager` through `this` in them stops the compare.
2. **Every changed place in `GameManager` is exactly one of three kinds** (checked on the optimised code, which is
   what ships; the lined-up rest of each method must match exactly at both levels, jumps included):
   - the same member, reached through the field that holds the card (one added load of `coach`): 4 places;
   - the same call, now handed members of `GameManager` in the plan's order, with or without the method's own first
     test in front. The test must read a field of the card, compare it with the same constant and jump the opposite
     way to the method's own first test, which must return at once: so the call is skipped exactly when the method
     would have returned at its first line. 2 places (`CoachLap` without a test, `DrawCoachCard` behind one);
   - a statement on the card's own state that is now a call of a new method which is exactly that statement: 1 place.
3. **The card is reached only through `coach`.** Every load of that field must be the object of a read or write of one
   of the card's own fields or of a call of one of its own methods. It is never handed on, kept elsewhere, compared
   or tested, so nothing but `GameManager` and the card itself can change the card.
4. **A value handed over at the call is the value the old code read in place.** `line`, `track`, `hudT` (fields):
   nothing that can run before one of their reads in the old method writes them. The tool follows every call made
   before those reads, through the whole game, and stops on anything it cannot follow (a delegate, a virtual call in
   the game). `Paused` (a property): its getter writes nothing (2 methods followed), nothing that runs before its
   read writes what it reads, and it is the first thing the method reads after its first test, so with that test in
   front of the call it is worked out on exactly the same occasions as before.

Planted changes, each run against the real BEFORE tree (`Docs/refactor/step6b-planted-changes.py`, 18 cases, about a
minute each): the 15 wrong ones all print
`IL DIFFERS` (a number in the card; another value handed over; the test in front with another number, another
compare, the wrong way round, reading something else, or left out; another number stored in the card; a new method
that is not the statement; two arguments swapped; a dropped call; the card used for a null test; a value changed
behind the card's back before it is read; a handed-over property that writes; two same-type values handed over the
wrong way round). The 3 right ones pass (the real move; two same-type values in the right order; a field handed over
with no test in front). One gap was found this way and closed before the move was trusted: a property handed over
without the method's first test in front would be worked out on more occasions than before.

Not proven by the tool, stated so it can be judged: static constructors are taken to set only their own class's
fields, and Unity's own code is taken not to change the game's fields.

## What is different, all of it
1. The card's one changing value (`coachT`) lives in an object of its own, made once with `GameManager` (one small
   allocation at start-up, never again), instead of in `GameManager`. One more class in the game.
2. `coachOn = -1` is set by `CoachCard`'s own static initialiser the first time the class is used, not with
   `GameManager`'s other statics. Nothing reads it before.
3. While no card is up (all of a race, nearly all of a practice): the HUD reads `coach.coachT` and compares; no call.
   Before, it called `DrawCoachCard`, which returned at its first line.
4. While a card is up (9 s after a practice lap): `Paused` and `hudT` are read at the call instead of inside.
5. `coachT = 0f` in three places loads `coach` first. They run when a lap ends, a training starts or a career task
   starts, not per frame.
6. Saving the settings calls `CoachCard.SettingsChanged()` instead of storing -1 itself.
7. `CoachLap` and `DrawCoachCard` are called in another class, as the helpers since step 6a.

Checks (main 1e283245 + 6a + 6a2 + this): SyntaxCheck, CompileCheck (Android 2818560 / WebGL 2806272 bytes, the same
as before the move), save keys (157), structure lock (GameManager 40 files / 934 fields -> 39 / 927), physics lock,
calibration identical, circuit order. The three scripts run cleanly, one after the other, on main with the three open
lane branches merged in (Car physics, AI and race flow, Menus), and the three proofs hold on that tree.

## Measured in the built app (test build 1751 = this step, against test build 1750 = steps 6a + 6a2, same main 1e283245)
- Every job green: Android, web, the log search, both smoke races (the HUD reads `coach.coachT` in every frame of
  them), the low-end check.
- Low-end check, all five screens: draws, set-pass, texture and mesh memory identical to build 1750 and to main's
  build 1743 (race + HUD 219.67 draws, 137.33 set-pass, 83.7 MB textures, 55.0 MB meshes).
- Pictures, HUD on (chase and cockpit at 300 m and 2,500 m): against main and against build 1750 they differ in as
  many pixels as two runs of main differ from each other (85 / 65 / 4,156 / 4,579 against 81 / 65 / 6,315 / 4,545:
  the crowd and the map's dot move). A practice session's first picture is pixel-identical to build 1750's. No
  exception in the game's console.
- Not pictured: the card itself. It shows only after two valid practice laps and the picture tool has no way to
  get there; its drawing code is the part proven to be the same code.
- Android code (`libil2cpp.so`, section `il2cpp`): 12,608,388 -> 12,608,668 bytes, +280 (+70 instructions: `ldr` +23,
  `bl` +11, `cbz` +5, the rest shuffles), global-metadata +244 bytes. Web code (wasm, unpacked): +1,791 bytes. That is
  what one more class costs: its own set-up check, its constructor, the new method, and a "is there an object"
  check where the hub reaches it.
- All three steps together against main's build 1743: Android code +1,924 bytes (+0.015 %), web code 52,065 bytes
  smaller, every low-end number identical.

## On main (Dec 26, Adi's card tap "Merge three, stop there")
- The Builds lane merged the three steps as clean commits with exactly this branch's file trees: 4225034b (6a, build
  1752), cbfc1b70 (6a2, build 1753), dfe1fb6a (6b, build 1754 = the latest build).
- Android code (`il2cpp` section): 12,606,744 on main before, 12,608,764 after 6a, 12,608,388 after 6a2, 12,608,668
  after 6b. `libil2cpp.so` and the wasm of builds 1753 and 1754 are byte-identical to test builds 1750 and 1751, so
  two cloud builds of one source give the same code. Draws, set-pass, textures and meshes equal main on all five
  screens in all three builds.
- One reading was checked before it was believed: build 1754's race showed 2 garbage collections between the gate's
  samples at 1,450 m and 3,000 m (main: 1) and its test build 1751 a higher mean count. The gate's race profile was
  then run four times each on the web builds 1753 (without this step) and 1754 (with it), alternating, on one machine:
  1753 read 5/8/9, 5/8/9, 6/8/9, 5/8/9 and 1754 read 6/8/9, 5/7/9, 5/8/9, 6/8/9 (collections at 300 / 1,450 / 3,000 m).
  Every run of both ends on 9, so this step makes no more garbage; in the one 5/7/9 run the eighth collection came
  just after the middle sample instead of just before it (the heap there read 41.8 MB against 37.3 to 38.3 in the
  seven other runs). The Builds lane found the same spread between builds 1736 and 1737, which share one source tree.
  The "while driving" number is a difference between two sample points, so one collection near a sample moves it by
  one; the count at the last sample is the steadier reading.

