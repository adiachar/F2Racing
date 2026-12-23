#!/bin/sh
# The car physics is finalized and locked (Adi, Dec 22: "We should lock the car physics because it is finalized").
# Fails if the car's physics code differs from the locked version (Tools/Guards/physics_lock.sha256): the car, its tyres,
# aero and engine (FormulaCar.cs), the road surfaces, tyre compounds and wheel contact (Circuit.cs), the road's height
# (HeightField.cs) and car-to-car contact (Traffic in AiDriver.cs). Comments and blank space don't count.
# Fixes to how the car feels go in the assists and controls (PlayerSteer.cs, PlayerThrottle.cs, GameManagerSettings.cs).
# Only when Adi himself asks for a physics change: change it, then "sh Tools/Guards/physics_lock.sh --relock", and quote
# his words in the commit message.
LC_ALL=C; export LC_ALL
here="$(cd "$(dirname "$0")" && pwd)"; d="$here/../../Assets/Scripts/Physics"; lock="$here/physics_lock.sha256"
strip() { sed -e 's|//.*$||' | tr -d ' \t\r\n' | sha256sum | cut -d' ' -f1; }
# one top-level class of a file: from its declaration to its closing brace (4 spaces deep, as all of them are)
cls() { awk -v c="$2" '$0 ~ "^    public (static |sealed )?class " c "([^A-Za-z0-9_]|$)" { on = 1 } on { print; n++ } on && /^    }/ { exit } END { if (n < 3) print "MISSING " c }' "$d/$1"; }
now() {
    echo "FormulaCar.cs $(strip < "$d/FormulaCar.cs")"
    echo "HeightField.cs $(strip < "$d/HeightField.cs")"
    for c in SurfaceTable CompoundTable WheelContact; do echo "Circuit.cs:$c $(cls Circuit.cs $c | strip)"; done
    echo "AiDriver.cs:Traffic $(cls AiDriver.cs Traffic | strip)"
}
if [ "$1" = "--relock" ]; then now > "$lock"; echo "physics locked at its present state"; exit 0; fi
if [ "$(now)" = "$(tr -d '\r' < "$lock")" ]; then echo "physics lock: OK"; exit 0; fi
echo "FAIL: the car physics is locked (Adi, Dec 22) and this changes it:"
now | while read -r n h; do grep -q "^$n $h" "$lock" || echo "  $n"; done
echo "Put the fix in the assists / controls instead, or see Tools/Guards/physics_lock.sh."
exit 1
