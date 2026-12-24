# Performance on low-end Android phones

**Newest (20 Nov 2026): `Docs/PERF-INVESTIGATION.md`** — "same spot, different laps: 60 to 20 fps": GC, physics, thermal, Auto, first-use hitches; the on-device Performance graph (FrameLog.cs).

**19 Nov 2026: `Docs/PERF-ARCHITECTURE.md`** — why the Redmi Note 12 Pro ran at 20-23 fps (GPU-bound: native 2.6 Mpx rendering and car triangles), the base render scale (RenderScale.cs), rival LODs (CarLod.cs), on-device timing and A/B switches (PerfLab.cs).

## Low-end phone check for UI work (Dec 13 2026, Performance lane)
Standing rule (Adi, Dec 13): new UI and visuals must feel premium, and performance is never compromised. Every UI test
build is measured on this profile before it merges, and the numbers go with the build.
- Run: `python3 Tools/PerfAudit/lowend.py --build <web.zip> --out <dir> [--runs 2] [--base <baseline>/lowend.json]`.
  It opens Home, the Driver page, the Career hub, the Multiplayer hub and a race with the HUD (Parkside, 21 rivals) at Low
  graphics, 1280x576, with the page's CPU slowed x4 (`shoot.py --cpu-throttle`; the game's CPU time rises x4.3).
- Read: UI ms (the game's OnGUI: menus or race HUD), scripts' Update ms, draw calls, texture / mesh MB, managed heap and
  GC count (PerfStats.cs). Draws and memory are exact; times vary by about 1 ms between runs. The GPU frame rate can't
  be measured there (software GPU).
- Baseline (main 804e29b, two passes): Home UI 5.6 ms / 62 draws, Driver page 8.9 / 119, Career hub 13.1 / 221,
  Multiplayer hub 99 draws (its screens draw in their own OnGUI: not timed), race + HUD 7.6-8.7 ms / 214-252 draws;
  textures 80-85 MB, meshes 58 MB. A 30 fps frame is 33 ms: the race HUD is already a quarter of it on a slow CPU, so
  HUD animations must add close to nothing.
- Cheap premium UI: nothing allocated per frame (strings built when the value changes), reuse the atlases (UiKit,
  Ui/*.png), no extra RenderTextures or cameras, animate what is already drawn (alpha, scale, position, colour) and only
  while it moves (the menus idle at 30 fps), nothing heavy in a race.

## The far rivals' draw order, and why the draw count moved with the number of script files (Dec 24 2026, Performance lane)

**What was seen.** A branch that only split files (identical compiled code, 18 more `.cs` files) showed +2 / +1 / +2 draws on the low-end gate (207 / 225 / 241 against 205 / 224 / 239), same triangles.

**Cause (measured, not guessed).** Every `.cs` file is one object in the build's data, and Unity numbers its objects by their count. Unity's order for solid things is: distance band, then material, then a weak key for the mesh, then the order the things were made. For the far rivals' two detail levels (one material, two meshes) that weak key holds or fails with the object numbers. When it fails, the cars come in the order they were made and the levels mix: level 1 x2, level 2 x2, level 1 x1, level 2 x11 (4 draws) in place of x3 and x13 (2 draws). Proof: main's own WebGL build, repacked with dummy objects and no code change, gives 205 with 0 to 7 more objects, 207 with 8 to 36, 205 with 60, 207 with 150. On High and Ultra main already drew them mixed. Also, even when the key holds, another material sorting between two distance bands cuts a level into 2 or 3 draws, with the material set again each time.

**Fix (`Car/CarLod.cs`, `FarLodOrder`).** The far model's renderers (the full mesh, both levels, a damaged car's split pieces) get a `Renderer.sortingOrder`, so all far rivals are one run after the other solid things: one draw per level, the material set once. The near model is left to Unity (one of its parts is the same renderer at both levels; ordering its levels cost a material switch). The picture is the same: solid, depth-tested.

**Numbers against main (84954abc), Parkside, 21 cars.** Low-end gate: draws 205 / 222 / 238 (main 205 / 224 / 239), SetPass 137 / 139 / 142 (main 137 / 141 / 143). High, chase: 164 / 199 / 256 (main 166 / 202 / 259); TV cameras equal. Shaded fragments (every fragment that passes the depth test, counted in the browser): Low -142 / +74 / -22 of 1.7 million, the car paint -153 / -6 / -22, and exactly 0 change outside the rivals' pixels.

**For every lane.** If the gate's race draws move by 1 or 2 with the same triangles, look at the draw order before the code: a new file can move it. The tools (a GL draw list and a fragment counter on top of `Tools/Shots/shoot.py`, a repack of the build with dummy objects) are the Performance lane's scratch scripts for now; ask that lane to run them.

## Photo textures, wave 1 (20 Nov 2026, gfx; Docs/ASSETS.md "Photo textures")

CC0 photo scans replace procedural / low-res surfaces at about the same per-pixel cost. Estimates, untested in a build.

| Surface | Before | After | Reads per pixel | GPU memory |
|---|---|---|---|---|
| Grass, verges, terrain (green circuits) | 512² RGBA32 runtime texture from a photo | 1024² ASTC 6x6 photo (ambientCG Grass001) x `_Gain` | same (HQ 2, Low 1) + 1 MUL; ~9x less texel bandwidth | 1.4 -> 0.62 MB |
| Gravel traps | 512² RGBA32 | 1024² ASTC 6x6 (Poly Haven gravel_floor_02) | same + 1 MUL | 1.4 -> 0.62 MB |
| Road fine grain (HQ) | 512² R8, 1.6 m tile | 1024² RG8, 3.2 m tile (same texel size, half the repeats); G = kerb concrete | same 2 (G comes free), +2 ALU on kerbs | 0.35 -> 2.8 MB |
| Sky (afternoon) | Unity procedural skybox + cloud dome (2 reads Low, 4 HQ) | 8192 x 2048 ASTC 6x6 photo panorama, 1 read + atan2; dome draws only its haze band in the dry (cloud reads skipped by a uniform branch) | sky pixels: Low 2 -> 1, HQ 4 -> 1 | +7.5 MB |
| Tree cards | 1024 x 512 RGBA32, procedural leaves | 2048 x 1024 with real leaf sprays (ambientCG LeafSet), ETC2 / DXT5 at load | same 1; 4x lower bandwidth per texel | 2.8 -> 2.8 MB |

Net: GPU texture memory about +8.5 MB (sky +7.5, road +2.5, grass and gravel -1.6; the old docs' 38-42 MB -> ~47-50
MB; budget 150 MB on High); APK about +10 MB (ASTC sky 7.5 MB, grass + gravel 1.2 MB, JPEG / PNG bytes +0.9 MB; the
PNG sources in git are 17 MB). Load time:
RoadDetail builds 2 x 1 M texels (was 0.26 M), the tree atlas paints 4x the texels plus a runtime ETC2 compress
(~0.3-0.8 s more on a phone, a guess: measure); transient managed heap +~30 MB while the atlas is painted (float
arrays, freed after). A/B: shot parameter `photo=0` (procedural textures and sky, EnvTex.NoPhotos / Sky.NoPhotoSky).

### Photo textures, wave 2 (20 Nov 2026, gfx; untested in a build)

| Surface | Before | After | Reads per pixel | GPU memory |
|---|---|---|---|---|
| Sky, morning / evening / wet | procedural skybox + cloud dome (2 / 4 reads) | 4K CC0 panoramas (morning, evening ASTC 4x4, overcast 6x6); dome haze only (dry) | 4 -> 1 (HQ), 2 -> 1 (Low) | only the session's sky is loaded (others unloaded): +4.2 MB evening / morning, +1.9 MB when wet |
| Barriers (Armco, precast blocks, tyre-wall belts and tops, scuffed concrete) | 64 / 128 px regions of the trackside atlas | 4x the texels (256-512 px regions), painted detail x CC0 zinc / concrete; atlas 1024 x 512 -> 2048 x 512 RGBA32 | same 1 | 2.8 -> 5.6 MB |
| Poured concrete walls, cladding, wall panels | painted | same size, CC0 photo detail baked in | same | +0 |
| Building facades / roofs (map buildings) | 128 px cells, 256 px photos, RGBA32 1024 x 512 | 256 px cells, 512 px photos, 2048 x 1024 ETC2 / DXT5 at load | same 1 (Baked F2_ATLAS: 256 px cell, 4 px margin, lod clamp 5) | 2.8 -> 2.8 MB |
| Grandstand seats + crowd | 512 x 128 | 1024 x 256, anti-aliased shapes, moulded seat shells | same | 0.35 -> 1.4 MB |

Wave 2 net: GPU about +4 MB plus the session's sky (+1.9 to +4.2 MB); APK about +11 MB (three ASTC skies 10.3 MB, photo
bytes +0.5 MB). Totals after both waves: GPU textures ~55-60 MB on High, APK ~+21 MB. Load time: the building atlas
paints 4x the texels and compresses (ETC2), the trackside atlas adds 0.65 M upscaled texels, the crowd 4x (in
parallel rows): est. +0.3-0.6 s on a phone, measure.

## Clarity (20 Nov 2026, gfx)

What made the picture soft on the Redmi (WebGL shots at the phone's 1700x765 3D size, Parkside s=300/850/2500, High and
Low), ranked by visual effect per cost, and what was done. GPU ms are estimates for the Mali-G68 at a 0.71 scale.

| # | Cause | Fix | Cost |
|---|---|---|---|
| 1 | The whole screen, HUD included, was drawn at 0.71 and stretched by the compositor: soft text and icons, soft 3D | **HUD native** (RenderScale.cs, default on, PerfLab "HUD res"): the race camera draws into a 0.71 off-screen target (MSAA samples and depth memoryless on Vulkan), one pass (Upscale.shader, 1 read, "sharp bilinear" 0.5) stretches it, IMGUI draws at native | +0.8-1.2 ms GPU |
| 2 | Spare GPU time under the lock not used for pixels | **Adaptive scale** (Auto only): +0.05 at the next session start when every 10 s GPU window stayed < 60% of the lock's budget (>= 30 s, not hot), -0.05 when one was > 85% or hot; 0.71 .. 0.85 of native | 0 when idle; each step ~+15% fragment work, only where measured headroom |
| 3 | Boards / barriers went to mush ~30 m out (atlas aniso 2x at grazing angles) | TracksideArt atlas aniso 8, mip bias -0.25 (Medium/High; Low has aniso off) | ~0.1-0.3 ms |
| 4 | Converging road lines and kerb edges over-blurred: fwidth = |ddx|+|ddy| is ~1.4x the footprint on diagonals | Road.cginc: gradient length instead | ~0.02 ms |
| 5 | Low: near verges / run-offs smeared (no aniso + mip bias 0.6) | Ground.cginc Low bias 0.3 | ~0.1 ms |
| - | Not changed: grade contrast and haze (haze is ~1% at 100 m, not a cause near the track); RoadShadow mask 0.27 m/texel (soft shadow edges near the camera; 2x finer = 4x memory and bake time); far ground at aniso 4 (8 on the grass costs ~0.5-1 ms); board text is baked (VectorFont) into 46 px/m ads, sharp enough at race distances | | |

Verify the HUD-native path in WebGL: `shoot.py --param rs=0.71` (and `rsharp=0` for plain bilinear).

**Round 2 (20 Nov 2026).** Measured: gfx build b10, `shoot.py --w 2400 --h 1080 --param rs=0.71` (1704x766 3D, 4x
MSAA), Parkside and Greenwood s=300/2500, chase and cockpit, High and Medium; plus the same spots shot at 1704x767 and
upscaled offline (numpy copy of Upscale.shader) to compare filters. What read soft, zoomed 2x: the whole 3D a little
(the 1.4x stretch plus the MSAA resolve: board text 40+ m out, kerb stripes, leaf clumps, the distant road grain),
the Greenwood backdrop hill flat and pale. Not soft: HUD (native), car silhouettes (MSAA + the Fresnel sky edge already
separate them from the road), near road lines and kerbs (round 1).

| # | Change | Cost (Mali-G68, 2400x1080, estimate) |
|---|---|---|
| 6 | **Contrast-adaptive sharpen in the upscale pass** (Upscale.shader, `RenderScale.Cas` 0.6, URL `rcas=`; Medium/High only, Low keeps the 1-read pass): 5-tap cross (4 extra bilinear reads inside the same 3x3 texels, L1 hits), negative lobe -0.12 x amp, amp = sqrt(min(min, 1-max)/max) per channel, so flat detail gains contrast and hard edges do not halo. Offline: mean gradient +30% (Parkside 6.6 -> 8.5, Greenwood 5.7 -> 7.4), clipped pixels +0.4%. 1.0 (-0.2 lobe) doubled it and started to crunch aliasing: not used | texture unit ~0.2 -> ~0.8 ms in a pass bound by its 10 MB screen write (~0.8-1 ms), ~30 ALU: **+0.1-0.4 ms**; worst case (texture-bound, no overlap) +0.7 ms. A/B on the phone: `rcas` is shot-only, so compare by the PerfLab "HUD res" toggle (HUD scaled = no pass at all) |
| 7 | Foliage.cginc: the alpha-to-coverage value fed to clip() was a `half` (rule 3); now float | 0 |
| - | Already in place, not changed: alpha to coverage on tree cards (Foliage, FoliageInst) and fences (BakedCutout) with a one-pixel alpha ramp; road detail aniso 8; ground aniso 4 (8 on the grass ~0.5-1 ms, not worth it); car paint has no textures (procedural livery, weave by maths), so no mip bias to tune; no car rim added (silhouettes read in every shot, a rim term would only add ALU on ~10% of pixels); no grade fine-contrast lift (the sharpen already lifts flat areas; the pale Greenwood backdrop is content, the far-hill forest round) | |

This is a static audit. It was done without an editor or a phone, so every number below is an estimate from the code, the asset sizes and the `Tools/PhysicsCheck` timings. Check the numbers on a device with the checklist at the end.

## Steady frame pacing (Nov 2026)

Report from a Redmi Note 12 Pro 5G (Dimensity 1080, Mali-G68 MC4, 2400x1080, 120 Hz): "33 FPS · 75% RES", feels laggy.
33 fps against a 60 target is a mix of 16.7 / 25 / 33 ms frames (judder), and the resolution was being hunted up and down.

- **Frame rate = a steady divisor of the panel** (`GameManagerPerf.FramePacing`, setting "Frame rate: Auto / 60 / 40 / 30",
  PlayerPrefs `fpsMode`; the old `fps` key is migrated: 30 stays 30, 60 becomes Auto). Rates come from the panel's modes
  (`Screen.resolutions`): 120 Hz -> 60 / 40 / 30, 90 Hz -> 45 / 30, 60 Hz -> 60 / 30 (Unity rounds `targetFrameRate` down to
  a divisor; Optimized Frame Pacing asks the display for a mode the target divides). Auto starts at 60; a 3 s window that
  averages under 92% of the lock or has over 10% late frames (> 1.25 frame intervals) drops one rate for the rest of the
  session (remembered per circuit for the app run; any graphics setting change forgets it). One-way: no bouncing. A single
  hitch never counts. Measuring pauses in menus/replays and waits 3 s after a session start, 2 s after a pause, 1.5 s after a step.
- **Then** (lock at its lowest, or a fixed rate chosen) Auto graphics steps (shadows, level), **last** one resolution
  step of 15% per session (floor 75%), never back up mid-race: no resolution shimmer. The manual Resolution setting is kept.
- HUD: "40 FPS LOCK" while it holds, "33 FPS · 60 LOCK" while it doesn't, "· 85% RES" when scaled (strings cached per value).
- **No HDR buffer** (`cam.allowHDR = false`): every shader grades and tone-maps itself (Grade.cginc) and there is no
  post-processing, so the FP16 4x MSAA off-screen target (256 bits/pixel of tile memory on Mali: half-size tiles), its
  resolve and the full-screen copy to the screen were pure cost. Expected 2-4 ms GPU and ~1.5-2 GB/s of bandwidth at
  2400x1080, 60 fps. **Dynamic resolution only while scaled** (`allowDynamicResolution` false at 100%): no scaled
  intermediate target and upscale pass at full resolution.
- **Safety car drawn between steps** (`ScRenderPose`): race control moves it at 60 Hz (4 steps at once); it is now drawn at
  the same in-between moment as the cars (player: lerp of the last two 240 Hz states; rivals: back-extrapolated by
  `(1 - acc/H) H - RivalBehind`), heading blended between line points. Drawing only.
- VSC delta text cached per value (was a string per frame under VSC/SC). BuildScript: incremental GC, Vulkan + GLES3
  fallback explicit, multithreaded rendering, ASTC subtarget.
- Checked, unchanged: shadow maps are off on every baked circuit (all of them on a phone), no depth prepass / depth
  texture, no extra pixel lights, no full-screen effects; clouds/glare draw after the opaques on sky pixels only; MSAA kept.
- On the phone: Auto should settle on "40 FPS LOCK" (or 60) within ~5 s of the green light and stay there.

## GPU instancing of repeated objects (Nov 2026)

Question: draw repeated objects (trees, shrubs, crowd, posts, lamps, trackside props) with GPU instancing instead of
merged static meshes, with no visible change and no physics change. Answer per category, from the code and the
baseline `shoot.py --cam chase,cockpit,far --s 300,850,1450,2500 --quality High --param stats=1` (Parkside; the WebGL
build ran the Medium model budgets: `ModelLib: 1324 trees (LOD0 13, LOD1 61, impostor 1250), 35 shrubs, 16 props`).
Baseline: 97-135 draw calls, 46-56 SetPass, 0.65-0.77 M triangles a frame, mesh memory 86.3 MB, textures 38.3 MB.

The key fact: **every world vertex carries its own baked light** (LightBake: a sun ray march over the roof map with
soft shadows, ambient occlusion rings, crown self-shading, night floodlights), and the world is already static-batched
by material. So (a) a merged mesh is already a handful of draw calls, instancing cannot cut many more; (b) a plain
per-instance colour or light probe would change the look (a crown's sun side, its self-shadow, the shade of a nearby
building all vary per leaf clump). Instancing pays only where one mesh of thousands of vertices is repeated: memory
(one mesh instead of N copies), per-instance culling and per-instance LOD.

| Category | Mesh size | Copies | Decision | Why |
|---|---|---|---|---|
| Model trees LOD 0 / LOD 1 (ModelLib, Poly Haven) | 3.9k / 1.0k verts | 13 / 61 (Medium), ~23 / ~99 (High) | **instanced** | big meshes, few species: 7.5 MB (Medium) / 12.6 MB (High) of merged copies, plus their CPU copies and static-batch copy; and now LOD by camera distance |
| Model shrubs | 360-440 verts | 35 / ~60 | **instanced** | same reasons, 2 meshes |
| Model-tree impostors (static LOD 2) | 8 verts | 1250 | merged (as before) | 8 vertices per instance is less than the per-instance data and setup; already 0 extra draws |
| Street lamps (ModelLib props) | 312 verts | 16-25 | merged | 5k vertices in all, in the paddock only (1-2 draws); would need an instanced Baked.shader |
| Card trees, wood bands (Environment / RealWorld) | 8-12 verts | thousands | merged | quads; see impostors |
| Grandstand crowd (Trackside, TracksideArt.Crowd) | texture strips | - | merged | there is no person mesh: the crowd is a painted texture on one quad per row section (2 triangles for ~16 seats). 3D people (People.cs LOD1, ~300 triangles) in the seats would be 20-40k spectators x 300 = 6-12 M triangles, a new look and 10x the frame's triangles |
| Pit people / crew (People.cs, PitCrew, PeoplePits) | 0.3-1.3k tris, skinned | ~30 | unchanged | each is animated with its own pose (22 bones); instancing needs per-instance bone palettes (GPU skinning by texture), a separate project |
| Posts, fence posts, Armco profile, marshal posts, boards (Trackside / Scenery / TracksideArt) | 12-24 verts, every one a different size | thousands | merged | tiny boxes of varying height and width with per-vertex AO and bake; instancing small meshes is slower than merged on Mali / Adreno |

### What was built (`ModelInstancing.cs`, `FoliageInst.shader`, `Foliage.cginc`)

- **Build**: `ModelLib.Put` queues LOD 0 / LOD 1 trees and shrubs (`ModelInstancing.Queue`) instead of copying their
  vertices; budgets, LOD choice, placement and every random number are unchanged (the same trees in the same places,
  `TreeFeet` unchanged, so the tree collision solids and road shadows are the same). `Flush` makes 13 shared meshes
  (5 species x LOD 0/1, ONE mesh holding all five impostors, 2 shrubs; ~25k vertices, non-readable) and per instance
  a matrix, a box, a sway code and its texel ranges.
- **Light, exactly as before**: `LightBake.AddOccluders` rasterises each instance's triangles into the roof map (the
  same triangles the merged mesh had; refactored into `LightBake.Occluder`), and `LightBake.Apply` bakes every instance
  vertex of every LOD it may show (`LightBake.BakeFoliage`: the same `BakeVertex`, same world position and normal
  arithmetic as `ModelLib.Put`, same parallel chunks) and multiplies the BakeTint leaf / wood tint in. The result is an
  RGBA half-float texture 2048 wide (`ModelInstBake`, ~1.1 MB Medium / ~1.9 MB High) that `FoliageInst.shader` reads
  per vertex (texel = instance base + vertex index in uv1.x). The shading itself is `Foliage.cginc`, now shared by
  Foliage.shader and FoliageInst.shader (moved, not changed), so the pixels are the same maths.
- **Drawing** (`LateUpdate`, after SectorVisibility): per instance, the sector set (`SectorVisibility.ExtraOn`: each
  instance's box goes through the same size / terrain tests as a renderer, a second bitset per 50 m sector), the
  frustum, then the LOD by camera distance: full mesh within `ModelLib.Lod0Dist` (48 m High / 36 m Medium), LOD 1 to
  `Lod1Dist` (100 m), impostor beyond; the switch is a dithered cross-fade (screen-space interleaved gradient noise,
  complementary for the two LODs) over the 8 / 12 m beyond each distance, so within it the finer mesh is always whole;
  never finer than the build gave the tree; a zoomed lens (TV, under 45 degrees) scales the distance down. Up to 13
  `Graphics.DrawMeshInstanced` calls with a `MaterialPropertyBlock` array `_Inst` (texel base, sway phase, sway amount
  + 4 x species, fade); arrays, blocks and planes are allocated at load: 0 bytes per frame. (DrawMeshInstanced rather
  than RenderMeshInstanced: per-instance MaterialPropertyBlock arrays are documented for it.)
- **Fallback**: `SystemInfo.supportsInstancing`, vertex texture reads (shader level 3.0), RGBA half textures, 2048 px
  textures and `FoliageInst` supported, else ModelLib merges exactly as before. Shot parameter `inst=0` forces the
  merged path for A/B pictures. `BuildScript` adds `FoliageInstInstanced.mat` / `CarPaintInstanced.mat` with GPU
  instancing on, so the INSTANCING_ON variants survive Unity's default "Strip Unused" instancing stripping (all the
  game's materials are made at runtime; the CarPaint one also protects the rivals' instancing).
- **Stats**: the overlay / `PERF_STATS` line has `inst draws= shown=/n tris=`; `audit.py` prints them.

### Expected numbers (estimates: confirm with `audit.py` / the overlay)

| Parkside, chase | Before (measured) | After (estimate) |
|---|---|---|
| Mesh memory (overlay, readable counted twice) | 86.3 MB | ~66-72 MB (-15 MB merged copies + their static-batch copies, +1 MB shared meshes); High ~ -25-35 MB |
| Texture memory | 38.3 MB | +1.1 MB (bake texture; High +1.9 MB) |
| Draw calls | 97-135 | about the same: +6-10 instanced calls, -3-6 merged shrub blocks; SetPass +1-2. Not fewer: the merged trees were already one call per 400 m block |
| Triangles | 0.65-0.77 M | -10-40 k (LOD 0 trees beyond 56 m drop to LOD 1, LOD 1 beyond 112 m to the impostor; per-tree culling instead of per 400 m block) |
| CPU per frame | - | ~0.05 ms (~110 instances: sector bit, AABB test, distance) + 6-13 draw submissions |
| Load | LightBake 795k vertices, 477 ms (WebGL, 1 core) | +~65k vertices baked (the fallback LODs), ~+40 ms there, ~+10-20 ms on a 4-core phone |

### Risks

- Not compiled here (no Unity): the C# passes the syntax check; the shaders were checked by reading. First build:
  watch for FoliageInst compile errors and for the `ModelLib: instanced N` log line.
- The far LODs are new for these trees at those distances (they existed for trees farther from the track): a LOD 0
  tree at the fence now shows as LOD 1 from 56 m and as two cards from 112 m. Compare `inst=0` and default shots;
  if a switch shows, widen `Fade0` / `Fade1` or raise the distances in `ModelInstancing`.
- The bake is stored as half floats (the same precision as the shader's half colour interpolator: invisible).
- If the instancing variants were stripped anyway, the instanced trees would draw at the wrong place: check one
  device build (trees present and in place at Parkside on Medium/High).

## Rendering architecture audit (Nov 2026): track-sector visibility

The sections further down are older (Sept-Oct); the quality tiers and Auto now live in `GameManager.cs`
(`SetGraphics`, `AutoQuality`) and `GameManagerPerf.cs` (`ApplyPerfLevel`). This section is the newer world-render pass.

### How to measure (headless or on a phone)

- **On a phone**: Settings > GRAPHICS > **Render stats (debug)** (off by default). Top-left overlay, refreshed twice a second
  (`Assets/Scripts/Diagnostics/PerfStats.cs`): engine draw calls / batches / SetPass / triangles (ProfilerRecorder, "n/a" where
  the player has no counters), world renderers drawn + triangles **now** and **before** (frustum only, i.e. what
  Unity alone would draw without the sector sets), other renderers (cars, people, sky), alpha-tested card overdraw in
  screens (now / before), distinct materials and shader variants drawn, the sector and how many renderers its set
  hides, texture memory (runtime-generated part separately; readable textures count twice) and mesh memory.
- **Headless**: `python3 Tools/PerfAudit/audit.py --out /tmp/perf` runs the WebGL shot harness for Low/Medium/High at
  Parkside s = 0, 1450, 2500, 5150 with `stats=1`; the game logs one `PERF_STATS` line per shot and the script prints a
  markdown table (+ `perf_audit.json`). `--parse console.log` re-reads an old run. The overlay is in the PNGs too.

### Findings (static, from the code)

| # | Finding | Cost |
|---|---|---|
| 1 | **Circuit-wide single meshes** are never frustum-culled: the card trees (`Trees`, up to 2500 trees x 2-3 cards + 3000 wood-band cards on the 10 procedural circuits), `EnvProps`, `EnvBlocks`, `Town`/`TownRoofs`, the procedural `Terrain` grid (~180 x 180 cells), RealWorld's `EnvFarTrees` (whole region, Parkside). Every vertex is shaded every frame, behind the camera too. | the largest single vertex cost on procedural circuits; ~60-75% of it is off-screen at any moment |
| 2 | **RealWorld blocks were 1-1.3 km** (EB = 2 on Medium/High). Buildings, roads and trees are LOD-culled per block by distance to the *block centre*, so a block whose near edge is 700 m away kept trees 1.7 km away; frustum culling worked on 1 km pieces. | Parkside: most visible building / tree vertices are beyond the intended reach |
| 3 | **Trackside chunks** (250 m, atlas, crowd, fences) have no distance limit at all; only the posts (TracksideLod, 85 m). | draw calls and vertices of 1-2 km-away barriers, a pixel tall |
| 4 | **No occlusion**: hills (Greenwood, Austria, Thunder Hills, the Brianza terrain round Parkside) hide whole sectors of the circuit that are still drawn. | circuit-dependent |
| 5 | **Shader variants**: every world shader used `multi_compile_fog` (4 fog variants) but the game only ever uses linear fog (Sky.cs). | 2x the world-shader variants: memory, load-time warm-up |
| 6 | **RealLand** colour map (RealWorld) is RGBA32 with mips: 1280^2 = 8.7 MB on Medium, 2048^2 = 22 MB on High, read on every terrain pixel. The model atlas and wheel atlas were already compressed; the other generated textures are small or already non-readable. | memory + texture bandwidth |
| 7 | Already good: rivals merged + instanced, player car LOD, people LOD (LOD1 > 40 m, hidden > 230 m), posts LOD, foliage LOD 150 on Low (no alpha-to-coverage, no sway, mip bias), static batching of the world, all big generated textures non-readable. | - |

### What was changed

- **`SectorVisibility.cs`** (hooked by one line in `WorldBuilder.Build`, before static batching):
  1. *Split*: any world mesh wider than 600 m with 2000+ triangles (not under a LODGroup, no scripts/children, not
     the `Road`) is cut into tiles of >= 256 m and >= ~600 triangles by triangle centre, keeping every vertex attribute
     in its format (normals, colours, uv0-3). Same pixels, but now frustum-culled per tile (finding 1).
  2. *View sets* (the GT / F1 approach): the lap is cut into 50 m sectors. A sector's camera region = its centreline
     +-15 m, half width + 30 m each side (pit lane, chase offsets), 3 m below to 9 m above the road. A renderer is in the
     sector's set unless from the whole region it is (a) under 0.5 px (High) / 0.8 px (Medium) / 1.3 px (Low) of
     contrast at 1080p and a 45 degree lens, measured by the height of the tallest thing in it (per 16 m cell, not
     its bounds) and the dry haze (finding 3), or (b) behind the terrain: a horizon profile (256 directions x 64 steps
     of 36 m) from 9 eye points per sector over a lower bound of the terrain, 2 m margin, top face of the bounds tested,
     never within 200 m, only when the terrain has 15 m+ relief (finding 4). Ground-like layers (terrain, road,
     verges, water, far tree lines, flat ribbons) are never size-culled.
  3. *Run time*: the camera's nearest centreline point picks the sector; only renderers whose state changes are
     touched (`Renderer.forceRenderingOff`, so TracksideLod's and the LODGroups' own switching is untouched). TV/replay
     zoom under 44 degrees, the test pad, menu views and any camera outside the region draw everything as before.
     Cost: ~120 point distance checks per frame; one pass over the renderers per sector change (every ~0.6 s at 300 km/h).
  Since a set is a superset of what can be seen from anywhere in its region, there is no popping by construction:
  what goes is either under a pixel or behind a hill.
- **RealWorld blocks** = one terrain chunk (512 m High, 640 m Medium, 768 m Low; were 1024 / 1280 / 768): 4x finer
  frustum and distance culling of buildings, roads and trees on High/Medium (finding 2).
- **RealLand** compressed on Low/Medium (`Texture2D.Compress`, ETC2/DXT5: 8.7 -> 2.2 MB on Medium); High keeps RGBA32.
- **Fog variants**: Baked, BakedCutout, Foliage, Road, Ground use `multi_compile __ FOG_LINEAR` (2 variants instead of
  4; halves those shaders' variant count). The car / FX shaders were left alone.
- **Debug overlay + headless audit** (above).

### Before / after (estimates; confirm with `audit.py`, numbers are per frame, Medium, chase view)

| | Before | After (expected) |
|---|---|---|
| Procedural circuit, circuit-wide meshes (trees, props, town, terrain) | 100% of their vertices | ~25-45% (only the tiles in the frustum) |
| Parkside, RealWorld buildings/trees beyond their reach still drawn (block granularity) | blocks of 1.28 km | blocks of 640 m: ~half the overshoot |
| Parkside, `EnvFarTrees` (whole region, never culled) | 100% | ~30-40% (tiles in the frustum) |
| Trackside chunks 1.5-2.5 km away (sub-pixel barriers) | drawn | culled by the sector sets |
| Hilly circuits, sectors behind hills | drawn | culled when hidden from the whole sector region |
| World shader variants (5 shaders) | x4 fog | x2 fog |
| RealLand memory, Medium / Low | 8.7 / 5.6 MB | 2.2 / 1.4 MB |
| Draw calls | - | up a little where tiles add pieces (split meshes, 4x RealWorld blocks), down where sets cull; static batching keeps SetPass calls unchanged |
| Load time | - | + the split and the sets: tens of ms flat, ~0.1-0.3 s on a phone with occlusion (logged: "SectorVisibility ... ms") |

### Considered, not done (and why)

- **Alpha-to-coverage only on High**: Medium has 4x MSAA, and A2C *is* the anti-aliasing of the foliage edges there;
  turning it off makes the tree line crawl (a visible loss). Low already has no A2C (Foliage LOD 150).
- **Distance-faded detail reads** in Ground/Baked: the second detail read is already Medium/High only (LOD 300 vs 150);
  far pixels read the top mips (cache-resident), so skipping them saves ALU only, and a branch around a sample needs
  explicit gradients, which are half-rate on some Mali GPUs.
- ~~**Camera-distance LOD for ModelLib trees**~~: done with GPU instancing (see "GPU instancing of repeated objects").
- **Far plane = fog end**: Unity's fog uses view depth, so at the screen edge an object is fully fogged only at
  ~1.47x fog end (2870 m at Parkside), beyond today's 2500 m far plane: no gain.
- **EnvTex atlas compression** belongs with the EnvTex caching work (other engineer): `Compress` must run before the
  textures are made non-readable there.

## Budget per graphics level

The target phone is a low-end Android phone (Cortex-A53/A55 CPU, Mali-G52 / Adreno 610 class GPU, 3-4 GB RAM, 720p-1080p screen).

| | Low | Medium (Auto starts here) | High |
|---|---|---|---|
| Frame target | 30 or 60 fps (setting) | 60 fps | 60 fps |
| CPU main thread | ≤ 12 ms | ≤ 10 ms | ≤ 10 ms |
| Draw calls (3D) | ≤ 250 | ≤ 400 | ≤ 600 |
| Player car | car_lod, about 65k triangles drawn (full car in cockpit/halo view) | same as Low | full car, about 190k triangles drawn |
| Rival cars | car_lod within ~30 m, car_far beyond; not drawn beyond 450 m | not drawn beyond 800 m | no distance cull |
| Car paint shader | per-vertex SubShader (LOD 100) | full per-pixel (cubemap, 2 speculars) | full |
| Colour grade | cheap (tone curve + saturation) | full | full |
| Wheel faces, sparks, tyre smoke | off | on | on |
| Spray | off | on, within 70 m | on |
| Rain | 160 drops | 420 | 420 |
| Sun glare | off | on | on |
| Fences, ground decals | off (TracksideLod) | on | on |
| Road | 1 texture read (LOD 150) | 2 reads + sheen (LOD 300) | same (Ultra: + kerb relief lit per pixel, kerb pixels only) |
| Shadows | off | on (1 cascade, 55 m) unless the circuit is baked | 2 cascades, 90 m |
| MSAA / aniso | off / off | 2x / on | 4x / on |
| Far clip | 1500 m | 2500 m | 2500 m |
| Memory (game) | ≤ 350 MB | ≤ 450 MB | ≤ 600 MB |

Road shader, per vertex (2026-12-05): every value that depends only on the distance along the track or on which
stretch a point is in (paving sections and repair patches, sealed cracks, tyre-mark pairs, the edge-dirt reach, the
kerbs' tyre tracks) is worked out in Road.cginc's vertex shader (rows ~2 m apart; each value is smooth along the
track or zero on the rows either side of a stretch's ends) and interpolated, in half precision where it fits. The
pixel shader keeps only the crisp edges. Ops per pixel (glslang -> spirv-opt -O on the HLSL, dry, one path each):
asphalt near the camera High 860 -> 650, far 689 -> 533, Low 422 -> 324; grid area High 911 -> 810, Low 473 -> 443;
sines per pixel 11 -> 2 (High). Kerb pixels run the asphalt path too, so they are cheaper overall although their
own branch grew (block paint age, tyre tracks). The vertex shader grew by ~300 ops (High) per road vertex: ~3 M ops
a frame against ~100 M saved. 11 interpolators on High, 9 on Low.
Round 2 (2026-12-05), same picture, cheaper: every wet term sits in uniform branches on `_Wet > 0` (dry races run none
of it), the timing loops are per vertex (signed metres past the nearest cut, "none" away from them), one-sided bands
where one edge is never reached, and the tyre marks' darkness is folded into their per-vertex amounts. Dry: asphalt
near High 644 -> 527, far 527 -> 415, kerb 634 -> 541, grid 798 -> 681, Ultra kerb 679 -> 588; Low near 319 -> 254,
kerb 415 -> 356, grid 437 -> 372 (~15-21 % on every level). Wet: as before. (A look change tried in the same round,
redder kerbs, lanes, crisper grain, was dropped: Adi found the old look more realistic.)

## Where the time goes (from the code)

### CPU: physics

- The physics runs at 240 Hz for the player and every rival. At 60 fps that is 4 ticks per frame. At 30 fps it is 8.
- `Tools/PhysicsCheck -- race` (21 cars, all 11 circuits) races 3933 s in about 37 s on the build machine. That is about **1.9 µs per car-step**, including AI thinking (60 Hz), car-to-car contact and wheel contact.
- A phone running IL2CPP on ARM is roughly 6-10x slower, so about **12-19 µs per car-step**.
- The player plus 21 rivals is 22 cars × 240 Hz = 5280 car-steps per second. That is **about 1.0-1.7 ms per frame at 60 fps**.
- The player's own step also runs `Track.Nearest`, `WheelContact` and `Weather.Apply` on every tick. The rivals run these 60 times a second.

### CPU: drawing

Draw calls per car (counted from the code and the `.bytes` files; contact shadow included):

| Car | Before | Now | Now, GPU instancing (GLES3, Vulkan, Metal) |
|---|---|---|---|
| Player (car or car_lod) | 34 + 4 wheel faces + shift lights | the same (not changed) | the same |
| Rival, car_lod (within ~30 m), safety car | 34 (19 parts, 9 wing pieces, 4 stripes, helmet, shadow) | **8** (body, 4 wheels, 2 front uprights, shadow); **13** while a wing is damaged | 7 instanced calls shared by ALL near rivals, + 1 shadow each |
| Rival, car_far | 28 (18 parts, 8 wing pieces, helmet, shadow) | **2** (one mesh, shadow); 7 while a wing is damaged | 1 instanced call for ALL far rivals, + 1 shadow each |

- Before, every car had its own materials (livery, brake glow, wear), so nothing batched, and a full field in view was 500+ draw calls.
- Now every rival shares ONE material; what differs per car goes through a `MaterialPropertyBlock` (see "Rival cars: merged meshes" below).
- A full field of 21 rivals in view: about **60** draw calls on GLES2 (5 near, 16 far: 5 × 8 + 16 × 2) instead of about 620; with instancing about 30 (8 instanced calls + 21 shadows).

### CPU: HUD

- The HUD and menus use IMGUI. Every `Fill` and every label is its own draw call: 80-150 for the race HUD.
- OnGUI ran at least twice a frame (Layout and Repaint).

### GPU

- The player's car is large on screen, and its full paint shader is about 70 ALU per pixel plus a cubemap read. In the cockpit it covers 40% of the screen.
- Shadows on Medium/High draw every caster a second time.

### Fill-rate risks (overdraw)

- **Clouds**: a dome alpha-blended over every sky pixel, with 2 texture reads. It is kept on every level and is cheap per pixel.
- **Sun glare**: an additive quad about 50° across, up to a quarter of the screen. **Now off on Low.**
- **Spray**: each puff is up to 0.35 of the screen (`maxParticleSize`), soft and alpha-blended, up to 30 per car within 70 m. Puffs behind the player's car in chase view stack 3-6 layers deep. It was already off on Low.
- **Fences**: alpha-tested (`BakedCutout`). Alpha test breaks early-Z on Mali/Adreno tile GPUs. They are hidden on Low.
- **Rain**: stretched streaks, cheap, 160 on Low.
- **Wheel faces**: 4 transparent quads. **Now off on Low.**

### Memory and load time

- **Textures generated at runtime**: all small. Clouds 256², trackside atlas 256², boards 256×64, mini-map 128², and several 64² and 32² textures. The total is under 3 MB.
- **Car meshes**:
  - `car.bytes` is 6 MB: 129k source triangles, 191k drawn after the two-sided twins.
  - `car_lod` is 2.3 MB and 38k triangles (56k drawn).
  - `car_far` is 1.2 MB and 25k drawn.
  - The converter stores `halo_pillar` with the whole shared carbon vertex list: 53k vertices for 447 triangles, doubled to 106k by the twin. That was about 3 MB of vertex buffer, kept twice (CPU copy and GPU copy). **Now compacted at load.**
- **TextAsset copies**: `TextAsset.bytes` returns a copy. Every rival re-read all of its arrays even when the meshes were cached: about 2-3 MB of garbage per rival, so about 50 MB of GC at every race start with 21 rivals. **Now skipped for cached meshes.** The full car's TextAsset is unloaded after parsing.
- **LightBake bake** (load time): a sun march and two occlusion rings over a roof map, for every world vertex. Expect 1-3 s on a phone at Greenwood-size circuits. The roof map is about 600×900 floats there. It writes `mesh.colors` (`Color`, 16 bytes per vertex) where `Color32` would be 4 bytes. It is not changed, because the baked light goes slightly above 1.0.
- **Terrain/world building**: HeightField hashing, the environment and trackside meshes, and `RecalculateNormals` on every chunk. All of it is one-off, on the "Loading…" frame.

## What was changed

### Per-frame garbage (GC)

- `GameManager.ReadInput`: `Input.touches` allocated a new array every frame. It now uses `Input.touchCount` / `GetTouch`.
- `CarModel.Apply`: a `float[]` was allocated every frame for the player's wheel blur. It is now a scalar.
- Replay caption: a string was built every OnGUI call. It is now cached per second.
- Qualifying live timing (`Qualifying.cs`): a new list and sort ran every OnGUI call, plus about 60 interpolated strings per pass. Now the list is reused (sorted once a frame), row strings are rebuilt only when what they show changes, the clock string once per second, and position numbers come from `HudNum`.
- `Haptics.Pulse`: the `VibrationEffect` JNI class is now looked up once, not on every pulse (up to 12 a second on kerbs).
- `GameManager.Awake`: `useGUILayout = false`. Nothing uses GUILayout, so Unity skips the extra Layout pass of OnGUI each frame. This roughly halves the HUD's script cost.

The race HUD (`RaceHud.cs`) already cached its strings. The rest of the hot paths (`Sky.LateUpdate`, `SkidMarks`, `WeatherFx`, `AiDriver.Think`, `FormulaCar.Step`, `DriverFeel`) were checked and allocate nothing per frame. No LINQ, `Camera.main` loops, `Shader.Find` or `GetComponent` runs per frame (`Sky` reads `Camera.main` only until it has a camera). No `renderer.material` clones were found: every car has its own material instances, made once at load.

### Material writes

- `CarModel`: the brake glow and dust, tyre wear and dirt, and wheel blur now use cached property IDs.
- The glow, dust, wear and dirt are written only when they change. A cold disc stays black for most of a lap, so about 8 `SetColor`/`SetFloat` calls per car per frame mostly go away.

### Physics: rivals at 120 Hz when nobody can see them

- This is in `GameManagerPerf.RivalCoarse`. It applies to a rival that is:
  - more than 150 m along the track from the player,
  - outside the camera's detail range (`rivalNear`),
  - and racing for more than 60 s, so the lap-1 pack stays at 240 Hz.
- Such a rival skips one tick and then steps twice the time on the next. While it is one tick behind, it is drawn one tick further forward. When it leaves 120 Hz it catches up with one double step.
- The player's car is never changed.
- Checked with `COARSE=1 dotnet run -c Release -- race`, the same logic with car 0 standing in for the player:
  - 3 resets, the same as without it.
  - With `DAMAGE=full`: 3 resets against 4.
  - Best laps differ by +0.006 s on average and 0.18 s at most.
- The golden test still prints MATCH twice. The default race test still gives 3 resets.
- Expected saving on a phone: about **0.35-0.6 ms per frame** at 60 fps with 15-21 rivals spread out, and double that per frame at 30 fps.

### Player car level of detail (`GameManagerPerf.PickPlayerModel`)

- **On High**: the full car (`car.bytes`) is always used.
- **In the cockpit and halo views**: the full car is always used. A software render of the cockpit view (`Tools/render_car_model.py`, view `cockpit`) shows that car_lod's simplified sidepods next to the cockpit break into spiky triangles with gaps. car_lod is not good enough there, so the cockpit view looks exactly as before.
- **On Low/Medium in the chase, far-chase and TV views and in replays**: `car_lod` is used.
  - Its body paint is drawn two-sided (`twinPaint`), because some of its decimated body triangles face inwards and would show as holes.
  - This is about 65k triangles drawn instead of about 190k. The shadow-map pass (Medium, unbaked circuits) gets the same cut.
- **Building and switching**:
  - Each model is built on first use, so on Low/Medium the full car is never parsed unless the cockpit is chosen.
  - Switching only toggles two objects. The livery (player or team) and the tyre stripe are copied across, and `DriverFeel` re-attaches the shift lights.

### Graphics levels now really cut the expensive things (`GameManagerPerf.ApplyPerfLevel`)

These apply on Low:

- **Car paint**: a new per-vertex SubShader (LOD 100, about a third of the full pass).
  - It keeps the livery split, the AO, the helmet visor and the brake-disc glow.
  - It drops the carbon weave, the tyre sheen and the reflection-probe read.
- **Colour grade**: the global keyword `F2_GRADE_LOW` gives a cheap grade: white balance, exposure, tone curve and saturation, without the sqrt-space contrast/lift/gamma/gain.
  - It is compiled only into the shaders drawn on Low: Baked, BakedCutout, CarFx, Clouds, WeatherFx, the Low Road SubShader and the Low CarPaint.
  - The look on Low is slightly flatter than Medium.
- **Other effects**: the wheel faces (CarWheelFace), plank sparks and tyre smoke (CarFx) and the sun glare are off. Spray was already off.
- **Rival distance cull**: cars are not drawn beyond 450 m on Low and 800 m on Medium (`Camera.layerCullDistances` on the car layer). This is turned off in the TV camera and in replays, where a zoomed lens can show a far car big.
- **Tyre stripes on far rivals**: `car_far` rivals have no tyre-stripe objects. That is 4 draw calls less per far rival, and the stripe is under a pixel at 30 m and beyond.

### Rival cars: merged meshes, one shared material (`CarModel.CreateMergedRival`)

- **What is built.** The first rival merges the parts of `car_lod` / `car_far` into a few meshes, cached for every other rival (and the safety car, which uses car_lod):
  - `car_far`: the whole car in **one mesh**, wheels and helmet included. The wheels stand still and do not steer (the car is under about 20 px tall beyond 30 m). About 37k vertices.
  - `car_lod`: one body mesh (bodywork, wings, halo with its pillar, mirrors, rear uprights, steering wheel at rest, helmet; about 59k vertices, 16-bit indices). Per wheel one spinning mesh (tyre, rim, compound stripe), and on the two front wheels one steering-only mesh (caliper, upright). So the wheels still spin and steer.
  - The two-sided parts are twinned exactly as before. The part meshes are not built for rivals at all, and the `.bytes` file is unloaded after the merge.
- **Part IDs in the vertex colour.** Alpha = part ID (0 body paint, 1 wings, 2 carbon, 3 metal, 4/5 tyre front/rear, 6/7 rim and brake front/rear, 8 rear lights, 9 tyre stripe, 10 helmet, 11 steering wheel). R = baked AO with the old per-material strength already applied; G = brake-disc mask. `CarPaint.shader` has a new keyword `_MERGED`: the part ID picks the colour, clear coat, gloss and metal the old material had, and the carbon weave, tyre sheen and wear, brake dust and disc glow (per axle), rear-light glow, livery split and helmet visor are all still done, in the full and the Low SubShader.
- **Per car: a `MaterialPropertyBlock`.** Livery (`_LivA/B/C`), stripe colour, brake glow front/rear, brake dust, tyre wear/dirt front/rear and the rear-light colour (brake, rain light, harvest blink). The block is written only when a value changes, at most once a frame (`LateUpdate`).
- **GPU instancing.** These properties are declared as instanced properties (`#pragma multi_compile_instancing`, `enableInstancing` on the shared material). Where instancing works (GLES3, Vulkan, Metal), the same mesh on many rivals is one draw call. On GLES2 Unity has no instancing; the same shader variant without `INSTANCING_ON` reads the properties as plain uniforms, so it is one draw call per renderer, but with no material switch between cars.
- **Damage.** The merged body is split into the five wing pieces only when a wing of that car is damaged (+5 draw calls, cached per model), and put back together when it is repaired. Wheel triangles never go with a wing piece. Bent wheels, flat tyres, debris and smoke work as before on car_lod. A flat tyre now squashes the rim with the tyre (they are one mesh); this is small and only on a punctured rival.
- **Not changed.** The player's car (full and car_lod, `twinPaint`) is still built part by part with its own materials and all its effects. `car.bytes`, `car_lod.bytes` and `car_far.bytes` are unchanged: the merge is done at load.
- **Fallback.** If `CarPaint` is not supported on a phone, rivals are built part by part as before.
- **Check.** `python3 Tools/render_car_model.py game Assets/Resources/Car/car_lod.bytes before|after out.png front34,rear34,side,chase` draws a rival the old way (24 objects) and the merged way (7 objects). The two are pixel-identical for car_lod and car_far: `Docs/car-previews/rival_lod_before.png`, `rival_lod_after.png`, `rival_far_before.png`, `rival_far_after.png`. This checks the merge logic as written again in Python, not the C# itself or the shader.
- **Expected saving:** about 550 draw calls less with a full field in view: about **3-6 ms of render thread** on a low-end phone, more on GLES2 drivers, where each draw call costs more.

### Dynamic resolution and the 30/60 fps setting

- **The problem**: `ScalableBufferManager` only works on Vulkan, Metal and D3D12. On OpenGL ES (which many low-end phones run, and Unity's fallback where Vulkan is blocked) it does nothing. `AutoQuality` waited for "resolution at minimum" before cutting effects, so on GLES it spent about 10 s lowering a resolution that never changed. The Resolution scale setting did nothing at all.
- **The fix**:
  - On GLES, dynamic resolution is skipped, so Auto goes straight to lowering the graphics level.
  - The Resolution scale setting sets a smaller screen buffer instead (`Screen.SetResolution`). The HUD scales with `Screen.height`, so its layout stays the same, only softer.
- **The 30/60 fps setting**: both `AutoQuality` and `DynamicResolution` measure against `FpsTarget`: "too slow" is under 83% of it and "fast enough" is over 96%. 30 fps and 60 fps therefore both work with them. At 30 fps there are 8 physics ticks per frame instead of 4.

### Load time and memory

- The vertex lists are compacted (the halo pillar was 106k vertices for 447 triangles), saving about 3 MB on the GPU and 3 MB on the CPU for the full car, and about 1 MB for each LOD.
- Cached rival meshes are no longer re-read.
- The full car's 6 MB TextAsset is unloaded after parsing.
- On Low/Medium the full car is not loaded at all unless the cockpit or halo view is used.

### Estimated gain on a low-end phone, Medium, chase view, 15 rivals

| Change | Saving per frame |
|---|---|
| Player car LOD (main pass + shadow pass) | 1-3 ms GPU |
| No Layout pass in OnGUI | 0.5-1 ms CPU |
| Rivals at 120 Hz | 0.35-0.6 ms CPU |
| Fewer material writes | about 0.1 ms CPU |

- On top of that, there are fewer GC spikes: the qualifying HUD alone made about 10 KB of garbage a frame.
- **Rivals merged** (with a full field in view): about 3-6 ms render thread.
- **On Low**, also:
  - Car paint: 1-2 ms GPU in chase view, more in the cockpit.
  - Glare and grade: about 0.5-1 ms GPU.
  - Fewer far draw calls: 1-3 ms render thread with a long straight in view.
- **Overall**: about 2-5 ms on Medium and 4-9 ms on Low. On a phone that was at 40-50 fps, that is the gap to a steady 60.

## Still to do (not changed: bigger or riskier)

1. ~~One draw call per far rival.~~ Done, also for the near rivals: see "Rival cars: merged meshes".
2. **HUD off IMGUI.** One dynamic mesh for all the HUD panels, and text from a font atlas. IMGUI costs 80-150 draw calls and 1-2 ms.
3. **LightBake cache.** Store the baked vertex colours per circuit, time of day and weather in `persistentDataPath`, or spread the bake over several frames behind the loading screen. Use `Color32` with a 0..2 range for the baked colours.
4. **Make the player's car meshes non-readable once built** (`UploadMeshData(true)`) after the damage split has been cached. The rivals now share one set of merged meshes (about 3 MB in all, not per car); they stay readable because the wing pieces are split off lazily, on the first wing damage.
5. **Fix the inward-facing triangles in `car_lod`** in `Tools/convert_car_model.py`. Then rivals would not show small holes either, and the player LOD would not need the two-sided paint.
6. **Spray**: shrink `maxParticleSize` on Medium (0.35 → 0.2), or cap it at 15 particles behind the player's car in chase view.
7. **Clouds on Low**: draw a static gradient instead of the 2-read cloud dome.
8. **Player tick work**: `Track.Nearest` and `WheelContact` run at 240 Hz for the player. Running them at 120 Hz would change the player's physics, so it was not done (golden test).

## On-device test checklist

1. **Build and setup.** Build the APK (GameCI) and install it on the slowest phone you have. Use a Vulkan phone and, if you can, a GLES-only one too.
2. **FPS counter.**
   - Turn it on in Settings → GRAPHICS → **Show FPS** (on by default).
   - It is the small grey text at the top right, under the Settings / Cam / Restart buttons.
   - It shows the smoothed frame rate: "57 fps".
   - When dynamic resolution has lowered the picture it adds "(80% res)". On GLES this appears only when Resolution scale is under 100.
   - The number is an average over about the last 20 frames. A short hitch shows as a dip of a few fps, not as a single bad frame.
3. **Quick race.**
   - Set Parkside, 15 rivals, Auto graphics, 60 fps.
   - Watch the counter on the grid, through the first chicane and on the straights.
   - Auto should keep about 50+ fps.
   - If it shows "Graphics lowered to keep it smooth", note which level it settled on: Settings → GRAPHICS → Graphics level still says Auto, and the effects you can see tell you the level.
4. **Each level.** Set Low, Medium and High by hand and do one lap each in chase view and in cockpit view. Expect:
   - Low: no glare, no sparks or smoke, plain car paint (no carbon weave), slightly flatter colours.
   - Medium: like before.
   - High: the full car in every view.
5. **Cockpit look.** Switch Cam to Cockpit on Medium. There should be a short one-time pause the first time while the full car is built. Then check the sidepods and halo look like before (no gaps). Switch back to Chase: no pause.
6. **Livery after a switch.** In a season round (team livery), switch Chase → Cockpit → Chase. The colours and the tyre stripe must stay the same.
7. **Far rivals.**
   - Run 2 minutes into a race. Rivals more than 150 m away now run at 120 Hz.
   - In the TV camera, watch a car far ahead: it must move smoothly, without shaking.
   - Check the lap times in the timing tower look normal.
8. **30 fps.** Set Frame rate to 30 fps. The counter should sit at about 30. Auto and the resolution scaling should not fight: the resolution may drop if it shows under 25.
9. **GLES phone.** Set Resolution scale to 70%. The picture gets softer, the HUD stays in place and touch still works.
10. **Thermal.** Do a 10-minute race at 60 fps. If the counter slowly falls, the phone is throttling. Recommend 30 fps on it.
11. **Rival cars (merged meshes).** In a race with 20 rivals:
    - Liveries: every rival has its team's two colours and accent line, near and far; the front wing and rear-wing flaps take the secondary colour.
    - Tyre stripes on near rivals match their compound, and change after a pit stop.
    - Brake discs of near rivals glow at night or in a tunnel under hard braking; rear lights light up on braking and blink in the rain.
    - Wheels of near rivals spin and the fronts steer.
    - Crash into a rival's front wing (Damage: Full): the wing droops or comes off; after its pit stop it is whole again.
    - The far/near swap at about 30 m shows no colour jump.
    - Frame Debugger (Editor) or the profiler: a far rival is 1 draw (+ shadow), a near one 7 (+ shadow). On a GLES3/Vulkan phone they show as "Draw Mesh (instanced)".
    - On a GLES2-only phone (if you have one), rivals must look the same.
12. **Optional profiler pass.** Use a Development build with the Unity Profiler over USB. Look for:
    - GC.Alloc in `GameManager.Update` / `OnGUI`: it should be about 0 B per frame in a race. Qualifying shows a few strings when a time changes.
    - Render-thread draw calls: below the budget above.

## CPU & load

Measured offline on the build machine (.NET 8, x64, 2 cores, `DOTNET_TieredCompilation=0`). A phone running IL2CPP on ARM is roughly 6-10x slower per core. New bench modes in `Tools/PhysicsCheck`:

- `dotnet run -c Release -- perf [circuit]`: the game's per-tick loop for 22 cars (car 0 = player), ms per 240 Hz tick by part, and bytes allocated. `LOD=1` turns on the rivals' level of detail.
- `dotnet run -c Release -- loadperf`: the pure-C# load steps of every circuit (track, racing line, height field, 300k ground samples).
- `LOD=1 dotnet run -c Release -- race`: the AI race with the rival LOD (car 0 stands in for the player); prints the share of rival steps run.

### Physics and AI per frame

Where the time goes (Parkside-size circuit, 22 cars, per 240 Hz tick, before): `car.Step` about 17-22 µs (75%), `Think` + walls about 5 µs, ground grade (`HeightField.Grade`) about 3.3 µs, `Nearest` + `WheelContact` about 1 µs, car-to-car contact 0.3 µs. **0 bytes allocated per tick** (checked with `GC.GetAllocatedBytesForCurrentThread` over 43,200 ticks). There is no LINQ, no per-step array and no string work in the simulation.

| Change | Before | After |
|---|---|---|
| `HeightField.Sample` (the player's grade every tick, the rivals' at 60 Hz, and every terrain/scenery vertex at load): the 9 `Dictionary<long, List<int>>` lookups per sample replaced with a flat bucket grid (same buckets, same order) | 1019 ms / 3.3M samples | **327 ms** (3.1x) |
| Rival physics LOD (`AiLod`, below), 22 cars, Parkside, `perf`, best of 3 | 23.7 µs/tick | **19.2 µs/tick** (LOD only after 60 s of the 3-minute run) |
| Same, over the full AI race (`race`, 11 circuits) | 100% of rival steps | **64.7%** of rival steps |

**Rival level of detail (`AiLod` in `AiDriver.cs`, used by `GameManager.StepRivals` / `PickRivalRates`).** Replaces `GameManagerPerf.RivalCoarse` (120 Hz only; that method is now unused). From one minute after the start, a rival outside the camera's detail range runs at:

- 240 Hz within 150 m (along the track) of the player;
- 120 Hz beyond 150 m;
- 60 Hz beyond 400 m when no other car is within 60 m of it, so contacts are resolved on fresh positions.

Time stays exact. The car counts the ticks it is behind, and its next step covers all of them, so it never gains or loses time. It is drawn that much further forward (`RivalBehind`). Back in range, it catches up in one step. The player's car is never touched.

Fairness check (`race`, 11 circuits × 20 drivers, against the plain 240 Hz run):

- Without damage: same finishing position for 220/220 drivers. Best laps differ by -0.002 s on average (0.013 s mean absolute). 2 resets in both runs.
- With `DAMAGE=full`: 198/220 drivers finish in the same place. Mean best-lap change: -0.44 s. These figures are the same as the old 120 Hz scheme (`COARSE=1`: 198/220, -0.44 s). With damage on, any perturbation sends the contacts down a different path, so the run is chaotic. No NaN, no extra resets.

**Calibration and race output are IDENTICAL** with the LOD off (`dotnet run` and `race`, diffed apart from the timing columns). The player's physics is unchanged bit for bit. The `HeightField` changes give bit-identical heights (checksum over 300k samples equal to the last digit).

### Audio

- `EngineAudio` per sample: the turbo whistle, gearbox whine (2 harmonics), MGU-K whine (2) and kerb thump called `Mathf.Sin` (a double-precision sin) on every sample, up to 6 per sample at 48 kHz.
- They now read a 4096-step sine table with linear interpolation (`SinCyc`). The error is under 3e-7, about 130 dB down, so it is inaudible.
- The biquad coefficients were already updated only every 32 samples. `RivalAudio` has no per-sample transcendental functions.

### HUD and game loop (allocations)

- Checked: `RaceHud` / `UiKit` already format every number through cached strings (`HudNum`, `HudSlot`, `UiKit.Caps`). `GUI.Label(string)` uses `GUIContent.Temp`, so it does not allocate.
- Only event banners (pit stop, fastest lap) build a string, once per event.
- No `GetComponent`, `Find` or LINQ runs per frame in the loop.
- Nothing needed changing here.

### People

- `People.AnimDue` controls how often the pit-lane people (`PeoplePits`) are animated:
  - every frame within 30 m;
  - every 2nd frame to 60 m;
  - every 4th frame to 120 m, staggered per person;
  - beyond that, the last pose holds.
- Before: every frame to 40 m, then every 2nd frame to 120 m. That is about half the clip sampling and bone writes for the people 60-120 m away.

### Load time

| Step (pure C#, all 11 circuits) | Before | After |
|---|---|---|
| `HeightField` terrain grid (every 5 m cell × every 8 m track point) | 2041 ms | **779 ms** on 2 cores (2.6x); about 4-6x on a 4-8 core phone |
| 300k ground samples (stand-in for terrain/scenery draping) | 1019 ms | **327 ms** |

- **HeightField grid**:
  - Blocks of 8×8 cells that are surely more than 382 m from the circuit are filled straight with the base level. This is exactly what the formula gives there: u = 1.
  - The other rows run in `Parallel.For`.
  - The grid is cached on disk per circuit (`LoadCache.cs`, `persistentDataPath/gen`, key = hash of the sampled points + `GridVersion`, at most 24 files, about 1 MB each). A second load of the same circuit skips the grid.
- **LightBake** per-vertex bake: meshes of 4096+ vertices are baked in parallel chunks of 2048 vertices.
  - Each vertex only reads the roof map, height field, track and lamps. The colours are set on the main thread.
  - The only difference: each chunk starts its `Track.Nearest` search afresh, which can only make it more exact.
  - It logs `LightBake: N vertices in X ms (cores)`.
  - Expected: 1-3 s → about 0.3-0.8 s on a 4-core phone.
- **EnvTex** procedural textures (`Albedo`): the pixel functions run in parallel rows. The mean is still summed in pixel order, so the textures are bit-identical. They were already made once per run and uploaded non-readable.
- **RoadShadow**: the mask read-back runs in parallel rows. The triangle rasterisation stays serial, because it writes a shared grid. It already logged its time.
- Not measured: Unity-side steps (mesh upload, RealWorld, ModelLib, people rigs). Read the `LightBake:` / `RoadShadow:` lines in `adb logcat -s Unity` on a device.

### Memory

- Generated textures (`EnvTex`, `RoadShadow` mask) were already uploaded with `Apply(…, makeNoLongerReadable: true)`.
- World meshes must stay readable, because `RoadShadow` reads them and static batching runs after the bake. Making them non-readable after batching belongs to the batching code (GPU owner).
- `LightBake` still writes `Color` (float4) vertex colours. A 16-bit format would save 8 bytes per world vertex. It is not changed.

### Not done (CPU/load)

- **Smooth loading progress**: the circuit is built in one frame (`GameManager.StartSession` → `WorldBuilder.Build`). A real progress bar needs the build split into stages over several frames, which touches WorldBuilder and the GPU-owned builders. It is listed as the next step. The parallel steps above shorten that frame instead.
- `RacingLine.Compute` (100-230 ms per circuit and car class here) could be cached per circuit and class the same way as the height field.
- `FormulaCar.Step` micro-optimisations (`Math.Pow` → multiplications) were not done, because they change the last bits of the player's physics.
