#!/usr/bin/env python3
"""The track guide's narration (Adi, Dec 17: "a woman voice explaining the tracks"; he picked voice A, Kokoro af_heart).

1. GuideLines/ (C#, the game's own Physics + Race/TrackGuide.cs) writes every circuit's lines: the lap, then a line per
   turn, from the same turn data the guide page shows, worded so it holds for every car class (no speeds or gears).
2. Kokoro-82M speaks them (cached in ~/.cache/f2racing-guide by text), trimmed, levelled, 16 kHz.
3. One pack per circuit, Assets/Resources/Guide/<circuit id>.bytes, in the commentary's format (CMT1, IMA ADPCM, 4 bits
   a sample; GuideVoice.cs reads it). Loaded only while the guide page is open.

    python3 make_guide.py --models ~/kokoro [--preview DIR]
"""
import argparse, hashlib, json, os, struct, subprocess, sys
import numpy as np
from scipy.signal import resample_poly
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_radio as mr

OUT_SR = 16000
VOICE = "af_heart"
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))


def lines(path):
    subprocess.run(["dotnet", "run", "-c", "Release", "--", path], cwd=os.path.join(HERE, "GuideLines"), check=True, stdout=subprocess.DEVNULL)
    return json.load(open(path))


def speak(k, cache, text):
    key = hashlib.sha1((VOICE + "|" + text).encode()).hexdigest()
    p = os.path.join(cache, key + ".npy")
    if os.path.exists(p): return np.load(p)
    a, sr = k.create(text, voice=VOICE, speed=1.0, lang="en-us")
    a = resample_poly(a.astype(np.float64), OUT_SR, sr).astype(np.float32)
    np.save(p, a); return a


def tidy(a):
    # trim the silence at both ends (keep 60 ms), level to -1 dB peak with a gentle soft knee
    thr = 0.01 * np.max(np.abs(a)); idx = np.nonzero(np.abs(a) > thr)[0]
    pad = int(0.06 * OUT_SR)
    a = a[max(0, idx[0] - pad): idx[-1] + pad] if len(idx) else a
    a = a / max(1e-6, np.max(np.abs(a))) * 0.89
    return np.tanh(a * 1.1) / np.tanh(1.1)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--models", default=os.path.expanduser("~/kokoro"))
    ap.add_argument("--preview")
    a = ap.parse_args()
    from kokoro_onnx import Kokoro
    k = Kokoro(os.path.join(a.models, "kokoro-v1.0.onnx"), os.path.join(a.models, "voices-v1.0.bin"))
    cache = os.path.expanduser("~/.cache/f2racing-guide"); os.makedirs(cache, exist_ok=True)
    data = lines(os.path.join(cache, "narration.json"))
    out = os.path.join(REPO, "Assets", "Resources", "Guide"); os.makedirs(out, exist_ok=True)
    total_b = total_s = 0
    for c in data:
        if c["id"] in ("test", "marina"): continue   # (Dec 18: the Test track and Marina are out of the pickers)
        head = bytearray(b"CMT1") + struct.pack("<ii", OUT_SR, len(c["lines"])); body = bytearray()
        for name, text in c["lines"]:
            y = tidy(speak(k, cache, text)); blob = mr.adpcm_encode(y)
            nb = name.encode("ascii"); head += struct.pack("<B", len(nb)) + nb + struct.pack("<ii", len(y), len(body))
            body += blob; total_s += len(y) / OUT_SR
            if a.preview:
                import soundfile as sf
                os.makedirs(os.path.join(a.preview, c["id"]), exist_ok=True)
                sf.write(os.path.join(a.preview, c["id"], name + ".wav"), mr.adpcm_decode(blob, len(y)), OUT_SR)
        with open(os.path.join(out, c["id"] + ".bytes"), "wb") as f: f.write(head + body)
        total_b += len(head) + len(body)
        print(f"{c['id']}: {len(c['lines'])} lines", flush=True)
    print(f"{total_s:.0f} s of speech, {total_b / 1e6:.2f} MB")


if __name__ == "__main__":
    main()
