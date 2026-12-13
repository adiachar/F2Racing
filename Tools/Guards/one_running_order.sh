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
# results: a rival's penalty taken off its finish place must also be shown on its row ("+5s"), and the results must
# say where the player crossed the line when penalties moved him (MenuUI.resRoadStr)
grep -q "rows\[i + 1\].progress -= RivalPen(i) / refLap; rows\[i + 1\].penalty = RivalPen(i);" "$d/Core/GameManagerProgress.cs" || { echo "FAIL: a rival's finish penalty must be taken off and shown together (GameManagerProgress.ProgressFinish)"; exit 1; }
grep -q "resRoadStr = \"Crossed the line P\"" "$d/UI/MenuUI.cs" || { echo "FAIL: the results must say where the player crossed the line (MenuUI.resRoadStr)"; exit 1; }
echo OK
