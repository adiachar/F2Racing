# People3: realistic people from Adi's asset pack (RacingSim_Assets.zip, 21 Nov 2026)

Source files only (not imported by Unity: outside Assets/). Microsoft Rocketbox avatars, MIT licence (LICENSE_rocketbox.md:
its text must ship in the game's credits), converted by the pack's maker:

- GLB, Y-up, facing +Z, feet at Y = 0, metres; Mixamo bone names (52 bones, `mixamorig:` prefix), A-pose, max 4 weights.
- One material each: `<name>_albedo.png` 1024 (+ `_normal` / `_rough` 512, OpenGL normals). Hair = alpha-clip cards.
- engineer_* also `_tint.png`: white = team colour (shirt).
- 6.4k - 10.3k tris each (the game's LODs: decimate to ~4k / 1.5k / 0.5k as Tools/People2/build.py does).

| Files | Who |
|---|---|
| marshal_01 .. 03 | orange-overall track marshals |
| engineer_01 .. 04 | team engineers with headsets (tintable shirts) |

Removed 2026-12-04 (Adi: remove the 3D models the game does not use; they stay in git history): driver_01 and driver_02 (the old pack drivers; the game's driver is now driver_anny / driver_new), fan_01..16, official_01/02, photographer_01 and tv_presenter_01 (the podium people pack people3p, never loaded by the game).
