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
- 2026-12-17 (Camera lane) circuit tour commentary: per-circuit packs `Commentary/track_<id>.bytes` (tour_hist lead / tour_fact expert, + a `tour_layout` marker clip: its sample count is the CircuitDef.layout the facts were written for), made by `make_commentary.py --tour` from TRACK_TOUR in commentary_lines.py (Kokoro, same voices, lead 1.15 / expert 1.12). Commentary.cs: pack slot 2, one circuit at a time (LoadPack overwrites a name already in the table, so the clip table never grows); lines play over PreRace's tour (PreRace.TourEnd + 2.5 s in Full), a tour line fades if the intro is skipped. Each clip at most 8.6 s (the tool checks).
- 2026-12-18 (Camera lane) practice / qualifying: the circuit tour plays alone before them (PreRace.TourOnly, the game held under it); Commentary builds a tour-only script (Build -> BuildTourOnly: greet (no night-race greeting), the circuit's open_q_ / round opener (no "race day"), tour_hist / tour_fact or circ_), stops with the tour (a line still playing at a natural end finishes; a skip fades a tour line), never loads the race pack for it. No new clips.
- 2026-12-17 (Camera lane) the commentators say the circuits' new names (the Tracks lane's 8 new roads + Duinwind: Silvane Forest, Autodromo Verdano, Wexmoor Airfield, Kaminari Hills, Bluestem Ridge, Arany Valley Ring, Sol Roig (spoken "Sol Rotch"), Edelgrat Ring, Duinwind (spoken "Doon-wind")): `open_q_*`, `open_r*` (calendar rounds) and `circ_*` (flavour lines also made true for the new roads: no figure of eight, no climb to turn one, no banking) voiced again. New `make_commentary.py --only <regex>`: only matching lines are voiced, every other clip kept byte for byte (race.bytes unchanged, 36 of comm.bytes' 203 clips new).
- 2026-12-18 engine another 35 % lower (EngineLevel 0.63 -> 0.41, Adi: "Thirty to 35% quieter").
- 2026-12-19 engine another 40 % lower (EngineLevel 0.41 -> 0.25, Adi: "too heavy").
- 2026-12-25 understeer tyre sound 50 % quieter, same sound (Adi: front groan 1.1 -> 0.55, front scrub 0.45 -> 0.225; rear/oversteer bit-identical). Constants only. SoundLab tyres mode adds tyres_front_slide.
- 2026-12-25 slip / spin (rear scrub, squeal, wheelspin) at 70 % (EngineAudio.SlipVol 0.7, Adi). Constants only.
- 2026-12-25 air (wind roar, rush, hiss, helmet boom, slipstream buffeting) at 70 % (EngineAudio.WindVol 0.7, Adi; rain unchanged). Measured -3.0 dB air-only at 306 km/h cockpit.
