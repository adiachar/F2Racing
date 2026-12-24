# Structure step 2: the three biggest world files split along their own sections (Dec 23, Performance lane)

Adi, Dec 23: "make it structured", zero cost, nothing may break. This step only MOVES code: no line of code changed.

## What moved
| File | Before | After | New files |
|---|---|---|---|
| `World/RealWorld.cs` | 4,103 lines | 864 | 10 parts of the same `partial class RealWorld`, the biggest 699 lines |
| `World/Environment.cs` | 1,618 | 494 | `EnvDef.cs` (the data types) and 3 parts of `partial class Environment`, the biggest 573 |
| `World/Trackside.cs` | 3,227 | 2,715 | 3 parts of `partial class Trackside` |

The groups are the files' own `// -----` sections. Fields, constants and the tables stay in the first file, in the same
order, so the order of the static initialisers is the same. `Trackside.Build()` is ONE method of about 2,500 lines: it
stays whole. Cutting a method into stages changes compiled code, so it is not a move and not part of this step.

## Proof
- `Tools/CompileCheck -- ildiff <before> <after> --moves`: **IL IDENTICAL**, Android and WebGL (694 / 693 types).
  Move mode leaves out two things that follow a method's place and are not its code: the source line numbers passed to
  `WorldBuilder.LoadMark` (`[CallerLineNumber]`, 58 places in the game; they are only printed in the `[load] piece` log
  line) and the order of the cached delegates in the compiler-made `<>c` classes. A changed number in a moved method
  still prints `IL DIFFERS` (tried).
- Text: every line of the three old files is in the new files exactly once; the only new lines are the `using` lines,
  the `partial class` wrapper and one header comment per new file.
- `RuntimeInitializeOnLoad` type order: same. SyntaxCheck, CompileCheck, physics calibration, structure lock: OK.
- Cloud build with smoke races, low-end check and screenshots against main: see the Done log in `COORDINATION.md`.

## The move can be made again at any time (for the merge, and for a lane with its own changes to these files)
The plans name methods, not lines (`Docs/refactor/step2-*.plan`), so the same move works on a newer version of a file:
```bash
# on a tree where the three files are still whole (for example main's version of them, with your changes):
cd Tools/CompileCheck
for p in realworld environment trackside; do dotnet run -c Release -- split ../../Assets/Scripts ../../Docs/refactor/step2-$p.plan; done
dotnet run -c Release -- ildiff <tree before>/Assets/Scripts ../../Assets/Scripts --moves     # must print IL IDENTICAL
sh ../Guards/structure_lock.sh --tighten
```
`split` stops and writes nothing if a named method is gone or a new file is already there. A method added to one of the
three files since the plan was written simply stays in the first file.

**A lane with unmerged changes to `RealWorld.cs`, `Environment.cs` or `Trackside.cs`:** run the three `split` lines on
your own branch first (your changes move with their methods), commit, then rebase on main. Both sides then have the
same files, and git merges them file by file.

## Not done here
- `Trackside.Build()` (2,500 lines) and the 19 other files over 1,000 lines. The structure lock holds them where they
  are; taking a long method apart is a change of running code and needs its own OK, screenshots and measurements.
