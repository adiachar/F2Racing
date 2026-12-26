# Step 6a2: the race HUD's shared colours leave GameManager

Second half of the groundwork for step 6 (first half: `step6a-hud-helpers.md`). A feature that becomes its own class
draws with the HUD's colours, and they were private fields of `GameManager`.

## What moved
16 `static readonly Color` fields, from `GameManager` (declared in `UI/RaceHud.cs`) to `UI/HudPalette.cs`, as
`internal`: `HudAccent`, `HudPanel`, `HudPanel2`, `HudPurple`, `HudGreen`, `HudYellow`, `HudGrey`, `HudBlue`,
`HudCyan`, `HudRed`, `HudAmber`, `HudFaint`, `MeLeft`, `MeRight`, `DimSeg`, `Hair`. Same values, same order.
19 more files with a part of `GameManager` get the line `using static HudPalette;`. No use changes its text.

Stay where they are, because one feature owns them and they will move with it: `MateLeft`, `MateRight`, and the
tables `SectorCols`, `SetCol`, `SetLetter`, `SectorWords`.

## Script
`python3 Docs/refactor/step6a2-hud-palette.py [--dry]` from the repo root, on a tree that has step 6a. It stops,
writing nothing, unless each of the seven declaration lines is found exactly once and declares the names it expects.

## The proof
`cd Tools/CompileCheck && dotnet run -c Release -- ildiff <step 6a tree>/Assets/Scripts ../../Assets/Scripts --moves --helpers ../../Docs/refactor/step6a2-hud-palette.plan`
prints **IL IDENTICAL**: Android and WebGL, without and with optimisation, 715 / 714 types. What the mode does for a
moved field: every read of it must read the same field of the new class at the same place in the same method; the
16 initialisers leave `GameManager`'s static constructor and must stand, in the same order, at the end of
`HudPalette`'s. Planted changes the tool caught on this tree: one colour number, two declaration lines swapped, one
use naming another colour.

## What is different, all of it
1. The 16 colours are made when `HudPalette` is first used (with the three glass colours), not with `GameManager`'s
   other statics. Each is `new Color(constants)`.
2. A read of one of them goes to `HudPalette`'s static fields where it went to `GameManager`'s. What that is in the
   built app (a "is the class set up" check in front of the read, or none) is not something the compiled C# code
   shows: it is read from the test build's Android code, as for step 6a. See "Measured in the built app".
No new file, no new call.

Checks (on main 1e283245 + step 6a + this): SyntaxCheck, CompileCheck (Android 2818560 / WebGL 2806272 bytes), save
keys (157), structure lock (GameManager fields 950 -> 934), physics lock, calibration identical, circuit order.
Re-run on a clean copy of that main, the two scripts give exactly this tree; both proofs hold on it, and the tool
caught the ten planted changes again (seven for step 6a, three for this step).

## Measured in the built app
Not yet: this step gets its own test build, read the same way as step 6a's (low-end numbers, pictures, the size and
the instructions of the Android code against the step 6a build). Until that is written here, the step is proven only
as far as the compiled C# code goes.
