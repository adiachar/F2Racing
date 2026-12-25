#!/bin/sh
# Fails if the list of circuits (Circuits.All in Tracks/Circuits.cs) changes its order or length, or if a circuit's AI
# gains change or are missing.
# Since structure step 4 (Dec 25) each circuit carries its own AI gains (.Ai(...) in its definition) and the chosen
# circuit is saved by its id ("mapId"), so those no longer depend on a circuit's PLACE in the list. Two things still
# do: an online room's track, and a "map" setting saved by a build from before step 4. A circuit added in the middle,
# moved or removed would load another track there, and nothing else fails (structure reviews, Dec 18 and Dec 23).
# The gains are locked as numbers because the rivals' pace must not change by accident (CLAUDE.md, hard rule 1).
# A new circuit goes at the END of Circuits.All, with its own .Ai(...) gains; a deliberate change of gains (the
# trainer, a retune) changes the numbers. Then "sh Tools/Guards/circuit_order.sh --relock" and say so in the commit
# message. Never reorder or remove.
LC_ALL=C; export LC_ALL
here="$(cd "$(dirname "$0")" && pwd)"; lock="$here/circuit_order.lock"
out="$(cd "$here/../PhysicsCheck" && dotnet run -c Release -- circuitlist 2>&1)"; rc=$?
now="$(printf '%s\n' "$out" | grep -E '^(circuit [0-9]+ |AiTuning\.)' | tr -d '\r')"
if [ $rc -ne 0 ] || [ -z "$now" ]; then echo "FAIL: circuit list check:"; printf '%s\n' "$out" | grep -v 'warning CS' | tail -n 20; exit 1; fi
if [ "$1" = "--relock" ]; then printf '%s\n' "$now" > "$lock"; echo "circuit order locked at its present state"; exit 0; fi
if [ "$now" = "$(tr -d '\r' < "$lock")" ]; then echo "circuit order: OK"; exit 0; fi
echo "FAIL: the circuit list or a circuit's AI gains changed (online rooms and old saves find a circuit by its place; the gains set the rivals' pace):"
printf '%s\n' "$now" > "$here/.circuit_order.now"; diff "$lock" "$here/.circuit_order.now" | sed 's/^/  /'; rm -f "$here/.circuit_order.now"
echo "A new circuit goes at the end, with its own .Ai(...) gains; see Tools/Guards/circuit_order.sh."
exit 1
