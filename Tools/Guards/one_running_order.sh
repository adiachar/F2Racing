#!/bin/sh
# Fails if anything ranks the cars during a race its own way instead of GameManager.LiveProg (Adi, Dec 12: the race
# card, the timing tower and the order on the track disagreed because some read-outs took rivals' time penalties off
# and others did not). A rival's penalty (RivalPen) may only be read by the results / penalty code and the tower's
# "+5s" chip; the player's race progress (laps less pitLoss) may only be built in LiveProg (TeamRadio's copy reads the
# same values through its view).
d="$(dirname "$0")/../../Assets/Scripts"
bad=$(grep -rn "RivalPen(" "$d" --include=*.cs | grep -v "Core/GameManagerProgress.cs" | grep -v "RivalPen(e - 1)); // a time penalty")
[ -n "$bad" ] && { echo "FAIL: RivalPen used outside the results / tower chip (rank with LiveProg instead):"; echo "$bad"; exit 1; }
bad=$(grep -rn "pitLoss / " "$d" --include=*.cs | grep -v "/Physics/" | grep -v "double LiveProg(int e)" | grep -v "Sound/TeamRadio.cs:.*double Progress() =>")
[ -n "$bad" ] && { echo "FAIL: the player's race progress built outside GameManager.LiveProg:"; echo "$bad"; exit 1; }
echo OK
