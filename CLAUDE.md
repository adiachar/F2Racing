# READ THIS FIRST — rules for every Claude session on this repo

Several Claude threads work on this game at the same time: one **master** thread ("Lead gameplay and non-graphics work") and **worker** threads, each with one job. This file is how they stay aligned. Read it in full, and read `Docs/COORDINATION.md`, **before you start and before every commit**.

## The game
Mobile F1-style racing game (Android + WebGL), owner **Adi**. Unity 6000.0.85f2, built-in render pipeline, everything built from C# at runtime (no editor; `Assets/Editor/BuildScript.cs` sets the build up). Target: Real Racing 3-level graphics or better, GRID-level handling, smooth on Adi's Redmi Note 12 Pro 5G (Mali-G68, 120 Hz). Made-up names only (no real teams, brands or logos).

## Hard rules
1. **Physics is locked** (Adi, Dec 22: "it is finalized"). `sh Tools/Guards/physics_lock.sh` fails the build if the car's physics code changes; put fixes in the assists and controls. Only Adi's own ask unlocks it. Never change `Assets/Scripts/Physics/*` behaviour for the car (FormulaCar, tyres, aero, ERS, collisions, HeightField, Track). AI *decision* code (`AiDriver.cs`, `AiRacecraft.cs`) may change, but solo AI pace must stay identical. Run `cd Tools/PhysicsCheck && dotnet run -c Release` before and after any change near the game loop; the calibration output must be identical.
2. **Performance first: zero cost or lower.** Every change must cost zero frame time or less (Adi, Dec 19: even ~1% is not approved). Measure it before it merges; a look change that costs anything is made cheaper or sent back. Nothing may make a race heavier. No per-frame allocations (no string building, LINQ, closures, `new` arrays, `GetComponent`, `renderer.material` in per-frame code).
3. **Shaders:** never use `step()` or comparisons on `half` values (they break silently on GLES3/Vulkan). Use `float`.
4. **WebGL has no threads:** use `FormulaSim.Par.For`, never `Parallel.For`. The game has its own `Environment` class, so write `System.Environment`. `var a = 1, b = 2;` is a compile error (CS0819). Check every Unity API exists in Unity 6000.0.
5. **Never write secrets** (Unity password, keys) anywhere.

## Where the code is
Scripts live in feature folders under `Assets/Scripts/`: `Core` (game loop, input, settings), `Race`, `Career`, `Car`, `People`, `World`, `Rendering`, `Cinematics`, `UI`, `Sound`, `Diagnostics`, `Tracks` (the circuits as data: add or change a circuit here) and `Physics` (frozen). `Docs/CODEMAP.md` lists every file with one line. All of them still build into one assembly, so the folder of a file changes nothing in the game. Put a new file in its feature's folder (a new part of `GameManager` goes next to its feature, like `RaceHud.cs` in `UI`); `Assets/Scripts/Game/` only collects new files from branches made before the move. Save keys: `Docs/SAVE-KEYS.md` (never rename a key); read and write saved values through `Prefs` (`Core/Prefs.cs`), not PlayerPrefs. **Structure rules: `Docs/STRUCTURE.md`** (the layers, where new code goes, how to add a feature, a track or an event). The build holds them: a new feature is its own class in its own file, not a new part or field of `GameManager` / `MenuUI`; a folder uses only the layers below its own; no new file over 1000 lines.

## Who owns which files (edit only your own; ask for the rest in Docs/COORDINATION.md)
Ownership is by area. A worker thread owns the files its brief names; everything else is "ask first".
- **Master / gameplay area:** game loop, cameras, UI/menus/HUD (`GameManager*.cs`, `RaceHud.cs`, `UiKit.cs`, `Menu*.cs`, `SeasonUI.cs`, `SettingsUI.cs`, `PreRace.cs`, `Progression.cs`), AI decisions, audio/radio, frame pacing, CI (`.github/`), `CLAUDE.md`.
- **Graphics area (graphics threads):** shaders and cginc in `Assets/Resources/` (not `People/`), `EnvTex.cs`, `RoadSurface.cs`, `WorldBuilder.cs`, `LightBake.cs`, `LensFlare.cs`, `ModelLib.cs`, `ModelInstancing.cs`, `Trackside.cs`, `TracksideArt.cs`, `Scenery.cs`, `Sky.cs`, `RealWorld.cs`, `CarEnv*.cs`, `CarLod.cs`, `RenderScale.cs`, `RoadShadow.cs`, `Tools/Models`.
- **Shared, small edits only, note them in COORDINATION:** `PerfLab.cs`, `PerfStats.cs`, `DebugShots.cs`, `CarModel.cs`, `Docs/PERFORMANCE.md`.
- **Code-structure work** (moving files, shared helpers, asmdefs) follows `Docs/ARCHITECTURE-PLAN.md` and its safety rules; nobody else moves or renames files.

## Git workflow
1. **Before starting and before every commit:** `git fetch origin && git rebase origin/main` (on your branch), then re-read `Docs/COORDINATION.md` for requests to you.
2. **Single merger (Adi, Dec 6):** lane threads never push to `main`. Each lane keeps its own long-lived branch (`claude/<lane>`), tests there, shows Adi the preview for visual changes, and when Adi has OK'd it, tells the **Builds and merges lane** the branch and commit. That lane rebases on `origin/main`, runs the checks (syntax check, CompileCheck, PhysicsCheck for anything near the game loop, `tcoff`, screenshots when the look changed), fast-forwards `main`, reads the build logs and posts the APK link. Rebase your lane branch on `main` after every merge.
3. A pushed `main` becomes the "latest" build Adi installs. To test something first, run the build on your branch (`workflow_dispatch`): a non-main ref publishes to its own release, never to "latest". After your push, read the build logs (see below) and say so if it fails.
4. Never force-push `main`. On a conflict in a file you don't own, keep the other side's version and write a request.
5. **Freeze:** when the code-structure cleanup needs to move files, the master announces it at the top of `Docs/COORDINATION.md` ("FREEZE: ..." with the files or folders and the end condition). While a freeze is up, do not push changes to the named files; wait or ask. Remove nothing from it except the thread that raised it.
6. Write one short dated line in `Docs/COORDINATION.md` (under the first "## Done log") for every finished piece of work and every request.

## Before every push
- C# syntax check: `cd Tools/SyntaxCheck && dotnet run -c Release -- ../../Assets` (install with `apt-get install -y dotnet-sdk-8.0`), then delete `bin/` and `obj/` under Tools.
- Structure lock: `sh Tools/Guards/structure_lock.sh` (fails when the structure gets worse; what to do: `Docs/STRUCTURE.md`. Never `--relock` without Adi's OK).
- Full compile in ~15 s (finds type errors SyntaxCheck cannot see): `cd Tools/CompileCheck && dotnet run -c Release`; touched a save key: `dotnet run -c Release -- keys ../../Assets/Scripts` (Docs/SAVE-KEYS.md).
- After the cloud build, read the Android and WebGL job logs and grep for `Shader error|Invalid Bytecode|error CS` (must find nothing). Shader errors do NOT fail the build. If Android fails with "Gradle plugin not found", it's transient: re-run the failed job. GitHub: use `gh api` (REST) or the GitHub tools you have; `gh pr`, `gh run view` and other porcelain commands are refused.
- Screenshots: `python3 Tools/Shots/shoot.py --out /tmp/s --cam chase,cockpit --s 300,2500 --quality High [--param hud=1 stats=1]`.
- Smoke test (touched the game loop, penalties, Back to track or anything that runs every frame): on the branch's WebGL build, `python3 Tools/Shots/shoot.py --build <zip> --out /tmp/smoke --cam chase --s 300 --quality Low --strict --param film=race filmdur=4 fps=10 flags=0 ev=0.5:0.6:r:0`, and once more with `flags=1`. It runs a real race, presses Back to track and fails on any exception in the game's console (one exception in `Update` stops the sound and the HUD for good: Dec 10).

## Builds Adi downloads
- `main` → https://github.com/adiachar/F2Racing/releases/tag/latest
- any other branch (manual `workflow_dispatch` on that ref) → a release named after the branch, e.g. https://github.com/adiachar/F2Racing/releases/tag/<branch>

## Talking to Adi
Very short replies in simple English (1–2 lines). Always give the APK link after a build.
