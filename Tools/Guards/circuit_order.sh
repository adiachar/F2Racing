#!/bin/sh
# Fails if the list of circuits (Circuits.All in Physics/Circuit.cs) changes its order or length, or if an AI tuning
# table no longer has one entry per circuit. The AI tuning tables (AiTuning.Trained, LowAero36), the saved "map"
# setting and an online room's track all find a circuit by its PLACE in that list: a circuit added in the middle, moved
# or removed gives the AI another circuit's tuning and loads another track from a save, and nothing else fails
# (structure reviews, Dec 18 and Dec 23).
# A new circuit goes at the END of Circuits.All, with a new row at the end of AiTuning.Trained and of each LowAero36
# row; then "sh Tools/Guards/circuit_order.sh --relock" and say so in the commit message. Never reorder or remove.
LC_ALL=C; export LC_ALL
here="$(cd "$(dirname "$0")" && pwd)"; lock="$here/circuit_order.lock"
out="$(cd "$here/../PhysicsCheck" && dotnet run -c Release -- circuitlist 2>&1)"; rc=$?
now="$(printf '%s\n' "$out" | grep -E '^(circuit [0-9]+ |AiTuning\.)' | tr -d '\r')"
if [ $rc -ne 0 ] || [ -z "$now" ]; then echo "FAIL: circuit list check:"; printf '%s\n' "$out" | grep -v 'warning CS' | tail -n 20; exit 1; fi
if [ "$1" = "--relock" ]; then printf '%s\n' "$now" > "$lock"; echo "circuit order locked at its present state"; exit 0; fi
if [ "$now" = "$(tr -d '\r' < "$lock")" ]; then echo "circuit order: OK"; exit 0; fi
echo "FAIL: the circuit list changed (the AI tuning, saved settings and online rooms find a circuit by its place in it):"
printf '%s\n' "$now" > "$here/.circuit_order.now"; diff "$lock" "$here/.circuit_order.now" | sed 's/^/  /'; rm -f "$here/.circuit_order.now"
echo "A new circuit goes at the end, with its tuning rows; see Tools/Guards/circuit_order.sh."
exit 1
