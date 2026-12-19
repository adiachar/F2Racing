#!/bin/bash
# Tests RaceExport.java's frame copy (fill: the replay video's NV12 frame into the phone encoder's input Image) on the
# plane layouts Android's MediaCodec hands out: NV12, NV21 and I420, tight and padded rows, three frames in a row.
# Needs only a JDK: the method is copied out of Assets/Plugins/Android/RaceExport.java into Harness.java.in (which has a
# stand-in Image) and run. Dec 18: the old copy threw IndexOutOfBounds on all 18 layouts (every save failed on a phone).
set -eo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; out="$(mktemp -d)"
awk '/^    static void fill\(Image img\)/,/^    }$/' "$here/../../Assets/Plugins/Android/RaceExport.java" > "$out/fill.txt"
python3 - "$here/Harness.java.in" "$out/fill.txt" "$out/Harness.java" <<'PY'
import sys
src = open(sys.argv[1]).read(); f = open(sys.argv[2]).read()
assert f.strip(), "fill() not found in RaceExport.java"
open(sys.argv[3], "w").write(src.replace("//FILL", f))
PY
javac -d "$out" "$out/Harness.java" 2>&1 | grep -v "^Picked up" || true
java -cp "$out" Harness 2>&1 | grep -v "^Picked up"
