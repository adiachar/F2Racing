# Sound lane: how the game's sound is built

Everything is synthesised (no recorded clips), in the audio callback, with no allocation. Files in `Assets/Scripts/Sound/`:
- `EngineVoices.cs`: the per-class engine numbers (index 0 Premier/F1, 1 Challenger/F2, 2 Rookie/F3). Retuning a car's voice = edit this file only.
- `EngineAudio.cs`: the player's car: engine, turbo, MGU-K, tyres, wind, kerbs, 3D camera view. `RivalAudio.cs`: the other cars (cheaper copy of the same engine).
- `TeamRadio.cs`, `Commentary*.cs`: voice lines.

## Hear a change without a phone: Tools/SoundLab
`cd Tools/SoundLab && dotnet run -c Release -- /tmp/snd [class 0|1|2|all] [view 0,1]` renders the real EngineAudio source
(Unity stubs in UnityStubs.cs) to WAV: idle, a full-throttle pull through the gears, a lift with downshifts. View 0 chase, 1 cockpit.
Refactors must be bit-identical: render before and after and `cmp` the files. Delete `bin/` `obj/` after.

## Log
- 2026-12-12 voices moved to EngineVoices.cs (output bit-identical). Rookie retune v1: fuller 2nd/3rd firing orders, less fundamental boom (band 500 Hz-2 kHz was ~10 dB down; now filled).
- 2026-12-12 tyre levels softened (rear squeal -4 dB, front groan -3, scrub -2.5, wheelspin -3), kerb rumble +3 dB; constants only, no extra audio CPU. SoundLab: `tyres` mode renders slide / kerb / spin.
- 2026-12-12 Rookie v3 (Adi: "very noisy"): timing jitter 0.012 -> 0.005, intake noise 1.4 -> 0.45, rasp 0.22 -> 0.12, tone opening 5400 -> 3600 (noise between the harmonics ~6 dB lower, 99 % harmonic at steady revs). Kerb rumble 0.30 -> 0.52 (+5 dB). SoundLab `steady` mode (env CLS RPM THR SPD VIEW ENG FX TYRE).
- 2026-12-13 engine (with rivals, turbo, MGU-K) -4 dB against tyres/effects by default (EngineAudio.EngineLevel 0.63); the Audio settings slider still scales it.
- 2026-12-17 no engine blip at startup: EngineAudio is silent until the first Feed (was: full until the first frame's mute; Adi heard a car for a moment after the Unity logo). Fed sound unchanged.
