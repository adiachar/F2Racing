# Step 6a: the HUD drawing helpers leave GameManager

Structure step 6 takes `GameManager` apart, one feature per commit (Docs/STRUCTURE.md). A feature that becomes its own
class still has to draw, and the lock lets no class reach back into `GameManager`. So the first move is the small
helpers every HUD part calls: they become a static class of their own.

## What moved
| was (private, in `GameManager`) | is now |
|---|---|
| `S`, `Panel` (`Core/GameManager.cs`), `T`, `TF`, `RR`, `Glass`, `Disc`, `Fade`, `Para`, `Tex` (`UI/RaceHud.cs`) | `internal static` in `UI/HudDraw.cs`, bodies unchanged |
| `GlassTop`, `GlassBot`, `GlassLine` (static readonly, `UI/RaceHud.cs`) | `UI/HudPalette.cs` |

The 23 files that hold parts of `GameManager` and call a helper get one line, `using static HudDraw;` (two of them
also `using static HudPalette;`). No call changes its text: `S(4)` is still `S(4)`. The one exception: two nested
classes held the game as `readonly GameManager g` and called `g.S(...)`, `g.RR(...)`; those 15 calls (13 in
`Core/GameManagerFormation.cs`, 2 in `Cinematics/PostRace.cs`) lose the `g.`.

`HudDraw` has no fields, on purpose. A static class without field initialisers has no static constructor, so IL2CPP
puts no "is this class set up" check in front of a call. Data goes in `HudPalette`.

## It is a script, not a hand edit
`python3 Docs/refactor/step6a-hud-helpers.py [--dry]` from the repo root does the whole move. It looks for each piece
of text it removes and stops, writing nothing, unless it finds it exactly once. If main moves before this merges
(another lane changes `RaceHud.cs`, or adds a file that calls `S`), throw the move away and run the script again on the
new main; nobody merges by hand.

## The proof
`cd Tools/CompileCheck && dotnet run -c Release -- ildiff <main>/Assets/Scripts ../../Assets/Scripts --moves --helpers ../../Docs/refactor/step6a-hud-helpers.plan`
(what the mode does: Tools/CompileCheck/README.md). Result on main 6c971e01, Android and WebGL defines:

- **Without optimisation: IL IDENTICAL**, 715 / 714 types. The only thing taken out of the comparison is the load of
  the object in front of the 1,098 calls of the moved methods: at 903 calls of the six that were instance methods (`S`, `T`, `RR`,
  `Panel`, `Para`, `Tex`) it was a plain `this`, at 15 it was `this.g`; the other 180 are calls of `Glass`, `Disc`,
  `Fade`, `TF`, which were static already. The compare follows the evaluation stack to find that load and stops if it
  is anything else, and it checks that none of the six used `this` inside.
- **With optimisation (what ships): identical except three methods, each two instructions and one local shorter**:
  `GameManager.RoundBtn` (77 -> 75), `GameManager.DashRect0` (45 -> 43), `GameManager.Formation.Hud` (258 -> 256).
  In each, a value that is used again now stays on the evaluation stack; before, the loaded object was in the way and
  the value went through a local. Same instructions otherwise, same order.
- The order of the types with `[RuntimeInitializeOnLoadMethod]` is the same.
- The tool was tested on this tree with seven planted changes (an argument, a helper's body, a colour, a radius, two
  values swapped inside one of the three shorter methods, a removed call, a helper called on another object): it
  printed `IL DIFFERS` for each, and passes the tree as it is.

## What is different, all of it
1. Calls of the six former instance methods pass one argument less (no `this`). Never slower.
2. The 15 calls through `g` no longer check `g` for null. `g` is set once in the constructor from `this`, and the same
   methods read other members of `g` first.
3. `GlassTop/Bot/Line` are made when `HudPalette` is first used instead of with `GameManager`'s other statics: three
   `new Color(...)` of constants, no order dependence.
4. Two more script files (`HudDraw.cs`, `HudPalette.cs`). The file count alone has moved the low-end gate's draw count
   by one or two before (memory of the far-car LOD order, fixed on main by `FarLodOrder`): the gate must confirm.

Checks on the commit: SyntaxCheck, CompileCheck (Android 2812416 bytes, WebGL 2799616; main 2813440 / 2800640), save
keys, structure lock (tightened: GameManager fields 953 -> 950), physics lock, calibration (identical to the locked
copy). Still to come before it is offered for main: a cloud test build, the low-end gate against main, the same
pictures on the HUD shots, both smoke races.

## Other lanes
`Core/GameManagerArrows.cs` (Car physics lane), `Race/Qualifying.cs` (AI and race flow) and `UI/RaceHud.cs` (Menus) are
among the 23 files. For the first two the change is the one `using` line at the top. A branch that changes those files
merges as usual; a branch that ADDS a file with a part of `GameManager` calling `S` needs the same `using static
HudDraw;` line in it (the compile check says so: "The name 'S' does not exist").
