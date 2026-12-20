# F2 Racing

Mobile formula-car racing game in Unity, with physics calibrated to the FIA Formula 2 car
(0-100 km/h 2.7 s, 3.5 g braking, 3.85 g cornering at 250 km/h).

- `Assets/Scripts/Physics` — the car model (pure C#, no Unity dependency): Pacejka tyres with combined slip,
  rear wheel-speed state, load transfer, aero, turbo engine, gearbox, clutch, TC/ABS. A line-by-line port of
  the web prototype, verified identical (`Tools/PhysicsCheck`: `dotnet run`).
- `Assets/Scripts/<Core, Race, Career, Car, People, World, Rendering, Cinematics, UI, Sound, Diagnostics>` — the game, which builds itself at runtime (track, playground, car, cameras, touch/tilt controls, HUD), in feature folders; `Docs/CODEMAP.md` lists every file.
- `Assets/Editor/BuildScript.cs` — used by the cloud build; no need to open the project in the editor.
- `.github/workflows/build.yml` — every push builds an Android APK and a WebGL build (GameCI).

## Credits
- RG-01 bodywork adapted from "2026 Ferrari SF-26" by Tyler_Dave (https://sketchfab.com/3d-models/2026-ferrari-sf-26-e5ca6cecdc42449283f4bed27360f2a7),
  licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
  The source model was simplified and repainted, with the original logos, markings and cockpit interior removed.
  The RG-01 retains the original nose and has swept sidepod inlets and a tapered engine cover.
  [The offline shaping tool](Tools/CarMesh/rg01.py) applies the same profiles to all three mesh levels.

- Circuit data: [f1-circuits](https://github.com/bacinger/f1-circuits) by Tomislav Bacinger, MIT licence.

## Physics reference (2026 Formula 1)

The car model (`Assets/Scripts/Physics/FormulaCar.cs`) uses published 2026 F1 figures: 768 kg minimum mass, 3.40 m wheelbase,
1.9 m width, 705/710 mm tyres, about 400 kW combustion engine plus a 350 kW MGU-K with the regulation speed ramp-down,
a 4 MJ battery, 8.5 MJ harvest per lap, and active aero (wings open on straights). Tyre grip, drag and downforce are not
published; they are estimates checked against real performance figures. Run `dotnet run` in `Tools/PhysicsCheck` to see the comparison.

### Chassis detail

On top of the basic car, the model includes: suspension (ride height, pitch and roll from the loads), ground-effect
aero that depends on ride height and rake, downforce loss when sliding and in another car's dirty air, slipstream,
camber and toe, tyre temperature with a grip window, a locking differential, and a rubbered-in racing line.
All of it is a few dozen arithmetic operations per step. Teams do not publish these numbers; they are typical
values, tuned so that whole-car performance still matches measured figures (`Tools/PhysicsCheck`).

## Physics lab (maths, formulas and charts)

`cd Tools/PhysicsCheck && dotnet run -c Release -- lab /tmp/lab && python3 plot_lab.py /tmp/lab ../../Docs/physics-lab.png`
drives the car through standard vehicle-dynamics tests and compares them with formulas and real data:
tyre force curves, the braking / acceleration / cornering envelope against the closed-form grip formula,
understeer gradient, step-steer yaw response, a lap trace against the ideal speed profile, a 25-lap tyre stint,
and Marina corner speeds against real ones. Result: `Docs/physics-lab.png`.

* Marina: the public outline has a point only every ~20 m, which squeezes bends into single vertices. Each bend's
  curvature spread is fitted (`dotnet run -- fitgeo`) to published real minimum corner speeds. The lap time was
  not fitted, and still lands within 2% of the real 2026 pole (70.7 s ideal vs 72.05 s).
* Greenwood: centre line and widths from the TUM racetrack database (OpenStreetMap, LGPL-3.0). Ideal lap 109.5 s vs
  104.4 s real: elevation (the uphill esses, the long straight) is not modelled yet.

### Car classes
F1 2026, Formula 2 and Formula 3 (Settings → Car). F2/F3 grip and downforce are fitted so their gap to the F1 car at
Marina and Greenwood matches the real gap between 2025 F2/F3 poles (Marina 1:21.142 / 1:24.882, Greenwood 1:57.151 / 2:04.253)
and 2026 F1 poles. Circuits: test track, Marina, Greenwood, Parkside, Airfield, Thunder Hills, Red Hill, Gold Valley, Red Sun,
Alpine Ring, Sand Dunes (all but Marina and the test track from the TUM racetrack database).
