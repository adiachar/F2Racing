#!/bin/sh
# Fails if CarModel.MakeFx (the only maker of tyre smoke / spark particles) stops returning null on the Low level.
f="$(dirname "$0")/../../Assets/Scripts/Game/CarModel.cs"
awk '/ParticleSystem MakeFx\(/{f=1;next} f&&/LowDetail\) return null/{ok=1} f&&/fxTried\)/{exit} END{exit !ok}' "$f" || { echo "FAIL: MakeFx must start with 'if (LowDetail) return null;'"; exit 1; }
echo OK
