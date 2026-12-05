# Code structure plan (for scaling and debugging)

Status: **planned**. It will run after the frame-time investigation, in one coordinated step: the graphics account merges and pauses, the lead restructures, and the graphics account then rebases.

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
