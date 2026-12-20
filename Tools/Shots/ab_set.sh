#!/bin/bash
# The fixed shot set for A/B checks of a refactor (no change may show): Parkside and Greenwood, chase and cockpit at s=300 and
# 2500, High, plus the start menu. usage: Tools/Shots/ab_set.sh <F2Racing-WebGL.zip> <outdir>
# Shoot main's build twice (noise floor: trees and crowd sway with time) and the step's build once, then:
#   python3 Tools/Shots/cmp_masked.py <main1> <main2> <step>
set -u
Z=$1; O=$2; mkdir -p "$O"
cd "$(dirname "$0")/../.."
for T in Parkside Greenwood; do
  timeout 1500 python3 Tools/Shots/shoot.py --build "$Z" --out "$O/$T" --track $T --cam chase,cockpit --s 300,2500 --quality High > "$O/$T.log" 2>&1 || echo "FAIL $T"
done
timeout 600 python3 Tools/Shots/shoot.py --build "$Z" --out "$O/menu" --menu > "$O/menu.log" 2>&1 || echo "FAIL menu"
find "$O" -name '*.png' ! -name contact_sheet.png | sort
