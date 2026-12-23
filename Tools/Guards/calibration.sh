#!/bin/sh
# Fails if the physics calibration prints anything different from its locked copy (Tools/Guards/calibration.lock).
# The calibration is PhysicsCheck with no arguments: the car's launch, braking and cornering against the real figures,
# fuel and AI laps on three circuits, brake bias, wind, the track geometry and the racing lines. CLAUDE.md hard rule 1
# asks for it to be identical before and after any change near the game loop; until Dec 23 that was a check run by
# hand (structure reviews, Dec 18 and Dec 23). Timings (", 78 ms") and the float noise of the JS comparison line are
# left out, so the same code gives the same text on every machine.
# Only for a change that is MEANT to move these numbers and that Adi has OK'd (an AI retune, a track's road):
# "sh Tools/Guards/calibration.sh --relock", and say why in the commit message. The car physics itself stays locked
# (Tools/Guards/physics_lock.sh).
LC_ALL=C; export LC_ALL
here="$(cd "$(dirname "$0")" && pwd)"; lock="$here/calibration.lock"
out="$(cd "$here/../PhysicsCheck" && dotnet run -c Release 2>&1)"; rc=$?
now="$(printf '%s\n' "$out" | tr -d '\r' | grep -v ': warning ' | sed -e 's/, [0-9][0-9]* ms$//' -e '/^Racing line JS vs C#/s/[0-9][0-9.]*E-[0-9][0-9]*/~0/g')"
if [ $rc -ne 0 ] || [ -z "$now" ]; then echo "FAIL: the calibration did not run:"; printf '%s\n' "$out" | grep -v ': warning ' | tail -n 20; exit 1; fi
if [ "$1" = "--relock" ]; then printf '%s\n' "$now" > "$lock"; echo "calibration locked at its present state ($(printf '%s\n' "$now" | wc -l) lines)"; exit 0; fi
if [ "$now" = "$(tr -d '\r' < "$lock")" ]; then echo "calibration: OK (identical to the locked copy)"; exit 0; fi
echo "FAIL: the physics calibration changed (CLAUDE.md hard rule 1: it must stay identical). Locked (<) and now (>):"
printf '%s\n' "$now" > "$here/.calibration.now"; diff "$lock" "$here/.calibration.now" | sed 's/^/  /'; rm -f "$here/.calibration.now"
echo "If this change is meant to move these numbers and Adi has OK'd it, see Tools/Guards/calibration.sh."
exit 1
