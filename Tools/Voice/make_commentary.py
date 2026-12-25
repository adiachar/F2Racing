#!/usr/bin/env python3
# make_commentary.py — builds the race commentary's voice packs (Commentary.cs): Assets/Resources/Commentary/comm.bytes
# (the race start, always loaded) and race.bytes (in-race, Settings "Full race": loaded only then).
#
#   python3 make_commentary.py --models /path/to/kokoro                 (kokoro-v1.0.onnx + voices-v1.0.bin, README.md)
#   python3 make_commentary.py --models ... --preview /tmp/comm         (also a WAV per line and a sample race start)
#   python3 make_commentary.py --models ... --tour [--preview /tmp/t]   only the circuit tour's packs, track_<id>.bytes
#                                                                       (comm.bytes and race.bytes untouched)
#   python3 make_commentary.py --models ... --only 'open_q_.*|circ_.*'   only the lines whose names match are voiced again
#                                                                       (a changed line; every other clip kept byte for byte)
#
# Two men (Adi, Dec 6): the lead, am_michael (US), and the expert, bm_lewis (British). The lines: commentary_lines.py.
# 1. Speech: Kokoro-82M (Apache-2.0) through kokoro-onnx, a little fast. Raw takes are cached (--cache).
# 2. Energy (Adi: "there should be energy"), done here so the phone does nothing but play: the pitch raised and its swings
#    widened with the line's energy (PSOLA, Praat via parselmouth; swings up widened, swings down narrowed), a rise over
#    the last third of a big line; the lead's pitch stays in a man's range and his formants go down 5 % (a bigger voice).
#    Then a broadcast chain: trim, high-pass 110 Hz, presence lift (more on loud lines), a little drive, compression.
# 3. Storage: 16000 Hz mono IMA ADPCM, 4 bits a sample (8 kB per second of speech). The game decodes it itself
#    (Commentary.cs), the same on Android and WebGL, and plays it at 16 kHz (Unity resamples).
#
# Pack format (little-endian, as the team radio's): "CMT1", int32 sampleRate, int32 count, then per clip: byte nameLen,
# name (ASCII), int32 samples, int32 offset (bytes, from the start of the data block); then the data block. ADPCM per
# clip: predictor 0 / step index 0 at the start, low nibble first.
import argparse, hashlib, os, struct, sys
import numpy as np
from scipy import signal

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_radio as mr
from commentary_lines import lines, race_lines, tour_lines, TRACK_TOUR

SR_TTS, OUT_SR = 24000, 16000
VOICE = {"L": ("am_michael", "en-us"), "X": ("bm_lewis", "en-gb")}
OUT_DIR = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "Resources", "Commentary"))


def synth_all(models, cache, todo):
    os.makedirs(cache, exist_ok=True)
    tts = None; takes = {}
    for name, spk, text, speed, e, rise in todo:
        voice, lang = VOICE[spk]
        key = hashlib.sha1(f"{voice}|{lang}|{speed}|{text}".encode()).hexdigest()[:16]
        path = os.path.join(cache, key + ".npy")
        if os.path.exists(path): takes[name] = np.load(path); continue
        if tts is None:
            from kokoro_onnx import Kokoro
            tts = Kokoro(os.path.join(models, "kokoro-v1.0.onnx"), os.path.join(models, "voices-v1.0.bin"))
        s, sr = tts.create(text, voice=voice, speed=speed, lang=lang)
        assert sr == SR_TTS, sr
        s = np.asarray(s, np.float32); np.save(path, s); takes[name] = s
        print(f"  tts {name:22s} {len(s) / sr:5.2f} s  {text}")
    return takes


def excite(x, shift, rng, rise=0.0, formant=1.0):
    import parselmouth
    from parselmouth.praat import call
    snd = parselmouth.Sound(x.astype(np.float64), SR_TTS)
    man = call(snd, "To Manipulation", 0.01, 70, 400)
    pt = call(man, "Extract pitch tier")
    f = np.array([call(pt, "Get value at index", i + 1) for i in range(call(pt, "Get number of points"))])
    if len(f) > 3:
        m = float(np.exp(np.mean(np.log(f)))); dur = snd.duration
        call(pt, "Formula", f"{m} * {shift} * exp({rng} * max(0, ln(self / {m})) + 0.7 * min(0, ln(self / {m}))) * (1 + {rise} * max(0, (x / {dur} - 0.65) / 0.35))")
        call([pt, man], "Replace pitch tier")
        snd = call(man, "Get resynthesis (overlap-add)")
    if formant != 1.0: snd = call(snd, "Change gender", 60, 400, formant, 0, 1.0, 1.0)
    return snd.values[0].astype(np.float32)


def booth(x, e):
    x = mr.trim(x, SR_TTS, pre=0.01, post=0.05)
    x = signal.sosfilt(mr.sos_hp(110, SR_TTS, 2), x)
    x = signal.sosfilt(mr.peaking(3000, 3.0 + 3.0 * e, 0.8, SR_TTS), x)
    x = signal.sosfilt(mr.peaking(1400, 1.5 * e, 0.7, SR_TTS), x)
    x = x / (np.abs(x).max() + 1e-9)
    x = np.tanh(x * (1.0 + 1.6 * e)) / np.tanh(1.0 + 1.6 * e)
    x = mr.compress(x, SR_TTS, thr_db=-24, ratio=4.0, att=0.003, rel=0.10)
    x = signal.resample_poly(x, 2, 3)
    x = x / (np.abs(x).max() + 1e-9) * 0.92
    return mr.fade(x, OUT_SR).astype(np.float32)


def process(raw, spk, e, rise):
    lead = spk == "L"
    shift = 1.0 + (0.10 if lead else 0.30) * e
    rng = 1.0 + (0.35 if lead else 0.5) * e
    return booth(excite(raw, shift, rng, rise, 0.95 if lead else 1.0), e)


def build(todo, takes, out, marks=(), keep=None):
    """the pack: every clip of todo voiced from its take, or, when it has no take (--only), kept as it is in keep"""
    names = [t[0] for t in todo]
    lens, blobs = {}, {}
    for name, spk, text, speed, e, rise in todo:
        if name in takes:
            y = process(takes[name], spk, e, rise)
            lens[name] = len(y); blobs[name] = mr.adpcm_encode(y)
        else:
            assert keep is not None and name in keep, f"{name}: a new line, voice it (--only)"
            lens[name], blobs[name] = keep[name]
    head = bytearray(b"CMT1") + struct.pack("<ii", OUT_SR, len(names)); data = bytearray()
    for nm in names:
        b = blobs[nm]; n = lens[nm]; off = len(data); data += b
        nb = nm.encode("ascii"); head += struct.pack("<B", len(nb)) + nb + struct.pack("<ii", n, off)
    for nm, n in marks:  # markers: a number in the sample count, no audio (never played)
        nb = nm.encode("ascii"); head += struct.pack("<B", len(nb)) + nb + struct.pack("<ii", n, 0)
    head[8:12] = struct.pack("<i", len(names) + len(marks))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "wb") as f: f.write(head + data)
    secs = sum(lens.values()) / OUT_SR
    longest = max(names, key=lambda k: lens[k])
    print(f"{out}: {len(names)} clips, {secs:.0f} s, {(len(head) + len(data)) / 1024:.0f} kB; longest {longest} {lens[longest] / OUT_SR:.2f} s")
    return {nm: mr.adpcm_decode(blobs[nm], lens[nm]) for nm in names}


def read_pack(path):
    """a pack's clips as they are: name -> (samples, ADPCM bytes); markers left out"""
    b = open(path, "rb").read(); count = struct.unpack_from("<i", b, 8)[0]; p = 12; ents = []
    for _ in range(count):
        nl = b[p]; p += 1; nm = b[p:p + nl].decode("ascii"); p += nl; n, off = struct.unpack_from("<ii", b, p); p += 8
        ents.append((nm, n, off))
    return {nm: (n, bytes(b[p + off:p + off + (n + 1) // 2])) for nm, n, off in ents if n > 16}


def circuit_layout(src, cid):
    """CircuitDef.layout of circuit cid, read from Tracks/Circuits.cs (its definition: `id = "cid"` or `Tum("cid"`, up to the ';')."""
    import re
    m = re.search(r'(id = "%s"|Tum\("%s")' % (cid, cid), src)
    assert m, f"circuit {cid} not found in Tracks/Circuits.cs"
    stmt = src[m.start():src.index(";", m.start())]
    l = re.search(r"layout\s*[:=]\s*(\d+)", stmt)
    return int(l.group(1)) if l else 0


def sequence(dec, seq, path):
    parts = []
    for nm, gap in seq: parts += [dec[nm], np.zeros(int(gap * OUT_SR), np.float32)]
    mr.write_wav(path, np.concatenate(parts), OUT_SR)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--models", default=os.path.expanduser("~/kokoro"))
    ap.add_argument("--cache", default=os.path.expanduser("~/.cache/f2racing-comm"))
    ap.add_argument("--out", default=OUT_DIR)
    ap.add_argument("--preview", default=None)
    ap.add_argument("--tour", action="store_true", help="only the circuit tour's packs (track_<id>.bytes)")
    ap.add_argument("--only", default=None, help="a regex of clip names: only those lines are voiced again, the packs' other clips are kept as they are")
    a = ap.parse_args()

    if a.tour:
        src = open(os.path.join(HERE, "..", "..", "Assets", "Scripts", "Tracks", "Circuits.cs"), encoding="utf-8").read()
        for cid in TRACK_TOUR:
            layout = circuit_layout(src, cid)
            todo = tour_lines(cid, layout)
            print(f"{cid}: layout {layout}" + ("" if len(todo) > 1 else "  (no facts for this layout: history only)"))
            # synthesised under names of their own (the cache and the takes are shared), packed under the game's names
            uniq = [(t[0] + "_" + cid,) + t[1:] for t in todo]
            takes = synth_all(a.models, a.cache, uniq)
            takes = {t[0]: takes[t[0] + "_" + cid] for t in todo}
            dec = build(todo, takes, os.path.join(a.out, f"track_{cid}.bytes"), marks=[("tour_layout", layout)])
            for nm, y in dec.items():  # Commentary.cs plays at most 8.8 s of a clip (MaxLen)
                assert len(y) <= 8.6 * OUT_SR, f"{cid} {nm}: {len(y) / OUT_SR:.2f} s, too long (8.6 s at most)"
            if a.preview:
                os.makedirs(a.preview, exist_ok=True)
                for nm, y in dec.items(): mr.write_wav(os.path.join(a.preview, f"{cid}_{nm}.wav"), y, OUT_SR)
        return

    start, race = lines(), race_lines()
    names = [t[0] for t in start + race]
    assert len(set(names)) == len(names), "duplicate clip names"
    if a.only:  # only the lines that changed are voiced again; every other clip stays byte for byte as it is
        import re
        todo = [t for t in start + race if re.fullmatch(a.only, t[0])]
        assert todo, f"no line matches {a.only}"
        print(f"--only: {len(todo)} lines: " + " ".join(t[0] for t in todo))
        takes = synth_all(a.models, a.cache, todo)
        dec = build(start, takes, os.path.join(a.out, "comm.bytes"), keep=read_pack(os.path.join(a.out, "comm.bytes")))
        dec.update(build(race, takes, os.path.join(a.out, "race.bytes"), keep=read_pack(os.path.join(a.out, "race.bytes"))))
    else:
        takes = synth_all(a.models, a.cache, start + race)
        dec = build(start, takes, os.path.join(a.out, "comm.bytes"))
        dec.update(build(race, takes, os.path.join(a.out, "race.bytes")))

    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        for nm, y in dec.items(): mr.write_wav(os.path.join(a.preview, nm + ".wav"), y, OUT_SR)
        # a race start as the game plays it: Parkside, quick race, P7, 53 laps, dry
        sequence(dec, [("greet_1", 0.3), ("open_q_parkside_a", 0.35), ("mode_quick_0", 0.35), ("circ_parkside", 0.35), ("pole_lindqvist", 0.3), ("row2_voss", 0.3), ("grid_p7", 0.4), ("exp_mid", 1.2),
                       ("pit_open", 0.5), ("laps_53", 0.4), ("wx_dry", 2.0), ("tyres_dry", 2.0), ("form_go", 1.0), ("form_x_a", 4.6),
                       ("lights_a", 4.0), ("go_a", 4.0), ("leads_lindqvist", 0.35), ("st_up2", 1.0)], os.path.join(a.preview, "_race_start.wav"))
        # moments of a race (Full race)
        sequence(dec, [("on_voss", 0.4), ("ovx_a", 3.0), ("battle_p3", 3.0), ("pass_pascoe", 3.0), ("hit_a", 0.4), ("hitx_a", 3.0), ("pit_haddad", 3.0), ("lead_hartwell", 3.0), ("fl_rowe", 3.0), ("by_rowe", 3.0),
                       ("chase_a", 0.4), ("battlex", 3.0), ("sc_out", 3.0), ("green", 3.0), ("final_lead", 3.0),
                       ("fin_win", 0.4), ("fin_winx", 1.0)], os.path.join(a.preview, "_race_moments.wav"))


if __name__ == "__main__":
    main()
