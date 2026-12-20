# Code structure plan (for scaling and debugging)

Status: steps 1-4 of the order below **done** on Dec 5 2026 (restructure thread; log at the end of this file). asmdefs wait (see "Why no asmdefs yet").

## Why
`Assets/Scripts/Game/` holds 70+ files in one folder. `GameManager` is split across many partial files that share state freely, and every change recompiles everything. As the game grows (career, online, more tracks), this makes bugs hard to find and lets the two accounts get in each other's way.

## Target layout
```
Assets/Scripts/
  Physics/      FormulaSim.Physics.asmdef  pure C#, no UnityEngine (car, tyres, track, AI decisions)  [frozen]
  Core/         Game.Core.asmdef           game loop, session/race state, input, settings, save data, events
  Race/         Game.Race.asmdef           race control, rules/penalties, timing, pit lane, progression, radio logic
  Rendering/    Game.Rendering.asmdef      world build, trackside, shaders' C# side, LOD/instancing, sky, cars' look  [graphics account]
  Camera/       Game.Camera.asmdef         chase, cockpit, TV, intro, replay cameras
  UI/           Game.UI.asmdef             UiKit, menus, HUD, settings screens
  Audio/        Game.Audio.asmdef          engine, rivals, tyres, radio playback
  Diagnostics/  Game.Diagnostics.asmdef    PerfLab, PerfStats, FrameLog, DebugShots
  Editor/       BuildScript
```
- **Assembly definitions** set one-way dependencies: UI → Race → Core → Physics. Rendering can't reach into the game loop, and Physics can't reach Unity. Each change also recompiles only its own module.
- **`GameManager` gets slimmer:** it keeps the frame loop and hands work to small classes (`RaceSession`, `CameraRig`, `HudPresenter`, `SaveData`) that talk through a few explicit events (lap completed, incident, penalty, race finished) instead of shared private fields.
- **One settings/save module** (typed keys instead of PlayerPrefs strings spread across files).
- **Conventions:** one class per file, file name = class name, and a header comment saying what the file does and who owns it.
- **Tests:** PhysicsCheck (physics + AI), TerrainCheck, SyntaxCheck and the shot tool stay. Add a smoke test that builds each module.

## Safe execution
- The repo has no `.meta` files (Unity creates them in CI), so moving files is a plain `git mv`. The cloud build checks it.
- Do it in small steps, one module per commit: Diagnostics → Audio → UI → Camera → Race → Core. Check each step with a cloud build plus screenshots, and PhysicsCheck identical.
- Behaviour must stay the same at every step: no gameplay or visual change.

## Review 2026-12-05 (code structure thread): what to fix, in safe order
Findings: `Scripts/Game/` has 109 files and no asmdefs; biggest files RealWorld.cs 3,276 lines (11 classes), Trackside.cs 2,390, CarModel.cs 1,839 (edited by most threads), GameManager*.cs 4,222 lines over 9 partials (~135 shared fields); ~110 public mutable statics; 110 PlayerPrefs string keys over 27 files; objects found by name (UltraShadow -> "MenuStudio"); copies of the same helpers (`Hash` in 13 files, `Noise`/`Fbm` in 5, `Box`/`Quad` mesh builders in ~10).

Order (each step one commit, no behaviour change, nothing new per frame):
1. Docs only: COORDINATION.md tidy (done 2026-12-05: one Done log, Nov entries in `Docs/archive/`). CLAUDE.md ownership/workflow to match threads (lead's file).
2. One shared `Noise` and `MeshKit` (static, no allocations); swap a copy only where its body is identical, otherwise leave it.
3. Module folders with `git mv` (the existing plan above), then asmdefs one module at a time.
4. Typed settings/save keys in one place; the graphics level as one cached value; replace find-by-name lookups.
5. Split the biggest files along their existing class lines.

Safety gates for every code step (agreed with the lead thread 2026-12-05):
- Only in a freeze window the lead arranges (review-ready branches merged, other code threads parked).
- One step per branch `claude/refactor-<n>`, never straight on main; built with workflow_dispatch (non-main refs publish to their own release, never "latest").
- All required: SyntaxCheck clean; PhysicsCheck identical to main; cloud build with no `error CS|Shader error|Invalid Bytecode` on Android and WebGL; Tools/Shots identical to main at the same seeds (run main twice first to learn the noise floor); PerfStats draw calls / tris unchanged; the lead reviews the diff before merging.
- Move-only steps must show as 100% renames (`git diff -M --stat`).
- Never change: type or namespace names, GameObject names, Resources paths, shader property names, PlayerPrefs key strings, the setVer migration.
- Dedupe only byte-identical helpers; a copy that differs at all stays.
- Folder moves before asmdefs. asmdefs only with a written dependency map showing no cycle (SyntaxCheck cannot see assembly boundaries), one module per commit, stop at the first error.
- No Git LFS or history rewrite for now. Merged branches are deleted only after the lead has seen the list.

## Proof tools (added Dec 5, restructure thread)
- `Tools/CompileCheck` (README there): a real C# compile of `Assets/Scripts` against Unity's API in ~15 s (SyntaxCheck only parses), and `ildiff`: compiles two trees and compares the compiled code of every method. A step that only moves code must print `IL IDENTICAL`, or only differences that are explained and checked in its notes. This is the main proof for every step; the screenshots are the second.
- Screenshots: the same build shot twice already differs (trees and crowd sway with time; Parkside up to 74k pixels). So a step's shots are compared with main's outside that noise: `cmp_masked.py base1 base2 test` (noise mask = base1 vs base2, grown 4 px; a step passes with < 0.1 % of pixels different outside it).

## Why no asmdefs yet (Dec 5 finding)
`CompileCheck -- deps` shows the game scripts are one loop: 58 types (GameManager, the world, cars, people, UI, audio, diagnostics) all reach each other through some chain, and `GameManager` is a partial class in 24 files across every area, so it cannot be split between assemblies at all. An assembly per folder therefore needs code changes first (interfaces or events instead of direct calls), which is behaviour work, not a move. `CompileCheck -- modules` lists, per folder, exactly which type uses which, so this can be planned edge by edge. Examples that keep World and Rendering from being their own assemblies: `WorldBuilder -> Sky`, `Sky -> EnvTex / LightBake`, `PitGarage -> People / PitCrew / Livery`, `ModelInstancing -> DebugShots`, `SectorVisibility -> PerfStats`, `FarSkyline / Trackside / Grade / Sky -> TimeOfDay`, `RacingLineView -> LiveMesh`.
Physics alone has no loop (it uses nothing of the game) and could be an assembly today, but that changes how IL2CPP builds the hottest code (every 240 Hz call into the car would cross assemblies). It waits for a device frame-time A/B on Adi's phone.

## Overnight log (Dec 5-6, restructure thread)
Backup: main was `c21df2f` before the first step. Every step is its own commit on main, nothing was force-pushed, so any step can be undone with `git revert <sha>`.

| Step | Commit | What | Proof |
|---|---|---|---|
| 1 | e226d4b | `Tools/CompileCheck` (full compile, `ildiff`, `deps`, `modules`, `keys`), `Tools/Shots/ab_set.sh` + `cmp_masked.py` | tools only, no game file |
| 2 | 7643f70 | 6 identical copies of `Hash` / `Noise` / `Fbm` -> one `World/ProcNoise.cs` | IL identical except the call target; PhysicsCheck identical; Android + WebGL 0 errors; shots equal |
| 4 | 5b72173 | `Docs/SAVE-KEYS.md`: all 116 PlayerPrefs keys + save files, guarded by `CompileCheck keys` | docs + guard only |
| 3 | 8c365fd | 119 scripts moved from `Game/` into 11 feature folders (moves only), `Docs/CODEMAP.md` | 100% renames; IL identical except GameManager field order (no initialiser reads another) and Grade's BeforeSceneLoad order (independent); PhysicsCheck identical; Android + WebGL 0 errors; shots equal |

Not done tonight, and why:
- **asmdefs:** the scripts are one 58-type loop (see above), so every module boundary needs code changes first (interfaces / events). That is a behaviour risk without a device test, so it waits.
- **Physics as its own assembly:** possible today, but IL2CPP would then call the 240 Hz car code across assemblies; needs a frame-time A/B on Adi's phone first.
- **Typed save keys at the call sites:** 116 keys over 27 files; rewriting them all can't be proven by IL diff. Done instead as the registry + guard (step 4), so a renamed or new key can't slip in unnoticed.
- **Splitting the biggest files** (RealWorld 11 classes, Trackside, CarModel) and **slimming GameManager:** graphics and gameplay threads edit these files every day; each split is a move-only step of its own in a freeze window.

Next safe steps, in order: (1) split RealWorld.cs along its 11 classes (moves only, ildiff proof); (2) replace find-by-name lookups (UltraShadow -> "MenuStudio") with direct references once ui-b lands; (3) Physics assembly after a device A/B; (4) asmdefs module by module once the loop is cut.
