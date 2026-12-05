# Step 2 on paper: copied helpers (Hash, Noise, Fbm, Smooth, Box, Quad)

Status: **paper only, no code changed.** Made 2026-12-05 on main 7ef5a7b by the code structure thread. Every `static` method named Hash*, Noise*, Fbm*, Smooth*, Box or Quad in `Assets/Scripts` was cut out with a brace matcher and hashed twice: byte for byte, and with whitespace/comments ignored.

## Result in one line
Only **4 groups are byte-identical copies** (14 copies in total, ~70 lines that could go). **No Box or Quad is a copy:** each one writes into a different buffer type (`MB`, `Buf`, `Data`, `List<>`, `GL`, `GUI`), so a shared MeshKit would mean changing code, not moving it. **Drop MeshKit from step 2.** (The first review counted ~10 Box/Quad "copies" by name only; that was wrong.)

## Byte-identical groups (candidates)
| # | Helper | Copies (file:line) | Called from | Candidate? |
|---|---|---|---|---|
| A | `float Hash(int x, int y, int s)` (9 lines, int hash) | TracksideArt.cs:197, WorldBuilder.cs:113, Environment.cs:326, Sky.cs:576, EnvTex.cs:27, BarrierArt.cs:44 | load-time texture / mesh building only | yes |
| B | `float Noise(float x, float y, int s)` (6 lines, value noise on Hash A) | TracksideArt.cs:530, Environment.cs:335, BarrierArt.cs:53 | load time only | yes |
| C | `float Fbm(float u, float v, int cells, int oct, int s)` (14 lines, on Hash A) | WorldBuilder.cs:122, Sky.cs:586 | load time only (`AsphaltTex`, `GrassTex`, `KerbTex`, `RoadTex`, `CloudNoise`) | yes |
| D | `float Hash(int a, int b)` (1 line, sin hash) | PeoplePits.cs:65, People.cs:473, PostRace.cs:1293 | **per frame** (`People.Tick`, `PlayAll`, `PeoplePits.Walk`) | **no**, leave it |
| E | `float Smooth(float x)` (1 line, clamped smoothstep) | People.cs:919, PreRace.cs:887 | **per frame** (people animation, pre-race cameras) | **no**, leave it |

D and E stay where they are: they run every frame, and a call into another class could stop IL2CPP/the C++ compiler from inlining a one-line helper. That is a tiny cost, but the rule is that nothing gets heavier.

## Not copies (stay as they are)
- `Hash` PitGarage.cs:778: same maths as A, but written on one line, so not byte-identical. Stays (rule 4), unless the master says whitespace-only differences may be merged.
- `Hash(uint)` ModelLib.cs:196, `Hash(int, int)` FarSkyline.cs:317, `Hash(int, int)` RealWorld.cs:285: different maths.
- `Noise` FarSkyline.cs:305, RealWorld.cs:294 (built on RealWorld's own 2-arg Hash), RoadShadow.cs:307 (fills a lattice, not a noise function).
- `Fbm` Environment.cs:341 and BarrierArt.cs:59 (3-arg, different weights from each other), EnvTex.cs:43 (5-arg, but a different body from C).
- `Smooth` RealWorld.cs:284 / `Smooth01` GameManagerFormation.cs:548 (same maths as E but other names, also per frame), RacingLineView.cs:160 (double), UiKit.cs:294 (UI smoothing state), PitCrew.cs:514 (no clamp call), Physics/PitLane.cs:51 (physics, frozen).
- Box: SeasonUI.cs:164, Trackside.cs:220, FrameLog.cs:288, WorldBuilder.cs:1106, LightBake.cs:467, Environment.cs:448, RealWorld.cs:1519. All different.
- Quad: Trackside.cs:104, FrameLog.cs:307, SteeringWheel.cs:83, Environment.cs:418 + :432, Sky.cs:704, RealWorld.cs:1828, Scenery.cs:13. All different.

## Proposed change (when the freeze is clear)
1. New `Assets/Scripts/World/ProcNoise.cs`: `public static class ProcNoise` holding A, B and C pasted byte for byte, made `public` (no other change).
2. In TracksideArt, WorldBuilder, Environment, Sky, EnvTex and BarrierArt: delete the local copies of A/B/C and add `using static ProcNoise;` at the top. Every call site stays exactly as it is.
3. Checked on paper: none of these 6 classes is `partial`; none has another member called `Hash`/`Noise` that could clash. Environment, BarrierArt and EnvTex keep their own, different `Fbm`. A class's own member always wins over a `using static` import in C#, so those calls still reach the local `Fbm` and nothing else changes.
4. Files touched: the 6 above (graphics area) + 1 new file. About 70 lines removed, ~30 added.

## Checks for this step (on top of the general gates in ARCHITECTURE-PLAN.md)
- `grep` after the change: every removed body appears once in ProcNoise.cs, byte for byte.
- Texture output identical: dump the procedural textures these functions build (WorldBuilder road/grass/kerb, Sky clouds, EnvTex, TracksideArt atlas, BarrierArt) to PNG before and after on the same seeds, then compare their hashes. These are the only things A/B/C feed, so identical textures mean an identical game.
- Plus SyntaxCheck, PhysicsCheck identical, branch cloud build clean, screenshots identical.

## Honest value
Small: ~70 lines and one place to fix the noise maths in future. Worth doing as the first code step because it is the smallest and easiest to prove. The bigger wins are steps 3-5.
