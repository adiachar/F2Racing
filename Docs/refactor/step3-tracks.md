# Structure step 3: the circuits as data move out of Physics into `Assets/Scripts/Tracks/` (Dec 23, Performance lane)

Adi, Dec 23: "make it structured", zero cost, nothing may break. This step only MOVES code: no line of code changed.
The car physics lock (`Tools/Guards/physics_lock.sh`) is untouched and passes.

## What moved
| What | From | To | How |
|---|---|---|---|
| class `Circuits` (every circuit's definition, `Circuits.All`) | `Physics/Circuit.cs` (460 -> 279 lines) | `Tracks/Circuits.cs` | `CompileCheck split`, plan `step3-tracks.plan` |
| `TrackData.cs`, `TrackDataOriginal.cs` (the roads) | `Physics/` | `Tracks/` | `git mv`, 100 % renames |

Why: adding or changing a circuit no longer opens a file of the locked physics folder, and `Physics/Circuit.cs` is left
with what the car needs (surfaces, tyre compounds, `CircuitDef`, wheel contact). `Tracks` uses `Physics`; nothing in
`Physics` uses `Tracks` (the structure lock holds that from now on).

## What did NOT move, and why
- **The AI tables** (`AiTuning.Trained`, `LowAero36` in `Physics/AiDriver.cs`). `AiDriver` itself uses `AiTuning`, and
  the tables are read by a circuit's PLACE in `Circuits.All`. Moving them up would make the physics folder depend on a
  higher one; taking the tables out of the class changes code. They belong with each circuit's definition, found by
  id: that is step 4, a change of running code that needs Adi's OK.
- `DrsZones.cs`, `Runoffs.cs`, `TrackDataTum.cs`: physics code (`OvertakeRule`, `CircuitDef`) uses them directly, so
  they are part of layer 0 as the code stands.

## Proof
- `Tools/CompileCheck -- ildiff <before> <after>`: **IL IDENTICAL even without move mode**, Android and WebGL.
- Physics calibration identical (`Tools/Guards/calibration.sh`), `physics_lock.sh` OK, `circuit_order.sh` OK, `tcoff` PASS.
- The seven tools that compile the physics by path build with the new folder (PhysicsCheck, TerrainCheck, FilmCheck,
  Scenery, SoundLab, Voice/GuideLines, RealWorld/TrackDump: one more `Compile Include` line each). Three tools that
  read or write these files by path point at the new place: PhysicsCheck `fitgeo` (writes the corner fit into
  `Tracks/Circuits.cs`), `Tools/Voice/make_commentary.py` (reads the layouts; finds all ten circuits there),
  `Tools/TrackLayouts/export_cs.py` (writes `Tracks/TrackDataOriginal.cs`).
- Structure lock: OK, no wrong-way link added (`Tracks` is its own layer between `Physics` and `Core`).

## To make the move again on a newer main
```bash
git mv Assets/Scripts/Physics/TrackData.cs Assets/Scripts/Physics/TrackDataOriginal.cs Assets/Scripts/Tracks/
cd Tools/CompileCheck && dotnet run -c Release -- split ../../Assets/Scripts ../../Docs/refactor/step3-tracks.plan
dotnet run -c Release -- ildiff <tree before>/Assets/Scripts ../../Assets/Scripts     # must print IL IDENTICAL
```
A lane with unmerged changes to a circuit's definition in `Physics/Circuit.cs`: run these on your branch first, then rebase.
