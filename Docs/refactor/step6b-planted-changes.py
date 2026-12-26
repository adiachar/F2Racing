#!/usr/bin/env python3
"""Planted changes for structure step 6b (the corner coach's card): the proof tool must catch every wrong one.

    python3 Docs/refactor/step6b-planted-changes.py <BEFORE Scripts dir> <AFTER Scripts dir> [case ...]

BEFORE is Assets/Scripts of the tree after step 6a2, AFTER the same after step 6b (the script
step6b-coach-card.py). Each case copies both trees to a temporary folder, plants one change and runs
`ildiff --moves --helpers` with this step's plan. A wrong change must print IL DIFFERS; the three right ones must
pass. The last line is ALL AS EXPECTED or SOMETHING IS NOT AS EXPECTED. About a minute per case; name cases
(F3 F12 ...) to run only those. The tool is built once into the temporary folder.
"""
import os, shutil, subprocess, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.dirname(os.path.dirname(HERE))
if len(sys.argv) < 3: sys.exit(__doc__)
A0, B0 = os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2]); ONLY = sys.argv[3:]
PLAN0 = os.path.join(HERE, 'step6b-coach-card.plan')
W = tempfile.mkdtemp(prefix='step6b-planted-')
TOOL = os.path.join(W, 'tool')
r = subprocess.run(['dotnet', 'build', '-c', 'Release', '-o', TOOL, '--nologo', '-v', 'q'], cwd=os.path.join(REPO, 'Tools', 'CompileCheck'), capture_output=True, text=True)
for d in ('bin', 'obj'): shutil.rmtree(os.path.join(REPO, 'Tools', 'CompileCheck', d), ignore_errors=True)
if r.returncode != 0: sys.exit('the tool does not build:\n' + r.stdout[-2000:])
def fresh():
    for d in (W + '/before', W + '/after'):
        shutil.rmtree(d, ignore_errors=True)
    shutil.copytree(A0, W + '/before'); shutil.copytree(B0, W + '/after'); shutil.copy(PLAN0, W + '/plan')
def ed(side, rel, old, new, n=1):
    p = '%s/%s/%s' % (W, side, rel); s = open(p, encoding='utf-8').read()
    assert s.count(old) == n, (rel, old, s.count(old)); open(p, 'w', encoding='utf-8').write(s.replace(old, new))
def plan(old, new):
    s = open(W + '/plan').read(); assert s.count(old) == 1; open(W + '/plan', 'w').write(s.replace(old, new))
def run(name, expect_fail=True):
    if ONLY and name.split()[0] not in ONLY: return True
    out = subprocess.run(['dotnet', os.path.join(TOOL, 'CompileCheck.dll'), 'ildiff', W + '/before', W + '/after', '--moves', '--helpers', W + '/plan'],
                         cwd=os.path.join(REPO, 'Tools', 'CompileCheck'), capture_output=True, text=True).stdout.strip().split('\n')
    last = out[-1]; failed = last.startswith('IL DIFFERS')
    why = [l for l in out if 'NOT an expected' in l or 'helper mode: ' in l and 'maxstack' not in l or 'compile failed' in l]
    print(('ok  ' if failed == expect_fail else 'BAD ') + name + ' -> ' + last[:60]); print('      ' + (why[0][:330] if why else ''))
    return failed == expect_fail
HUD = "if (!(coach.coachT <= 0f)) coach.DrawCoachCard(Paused, hudT);"
ok = True
fresh(); ok &= run('F0 the real move', expect_fail=False)
fresh(); ed('after', 'UI/CoachCard.cs', 'w = S(236)', 'w = S(237)'); ok &= run('F1 a number in the card changed')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('hudT)', 'hudB)')); ok &= run('F2 the hub hands over another value')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('<= 0f', '<= 1f')); ok &= run('F3 the test in front of the call uses another number')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('<= 0f', '< 0f')); ok &= run('F4 the test in front of the call uses another compare')
fresh(); ed('after', 'Core/GameManagerTrain.cs', 'coach.coachT = 0f;', 'coach.coachT = 1f;'); ok &= run('F5 the hub stores another number in the card')
fresh(); ed('after', 'UI/CoachCard.cs', 'SettingsChanged() => coachOn = -1;', 'SettingsChanged() => coachOn = 0;'); ok &= run('F6 the new method is not the statement it replaces')
fresh(); ed('after', 'Core/GameManagerPractice.cs', 'coach.CoachLap(prCur, prBest, lap, line, track)', 'coach.CoachLap(prBest, prCur, lap, line, track)'); ok &= run('F7 two arguments of a call swapped')
fresh(); ed('after', 'Core/GameManagerSettings.cs', ' CoachCard.SettingsChanged();', ''); ok &= run('F8 the hub drops a call')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('if (!(', 'if (coach != null && !(')); ok &= run('F9 the held object is used for something else')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('if (!(coach.coachT <= 0f))', 'if (coach.coachT <= 0f)')); ok &= run('F10 the test in front of the call is the wrong way round')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('coach.coachT <= 0f', 'hudT <= 0f')); ok &= run('F11 the test in front of the call reads something else')
fresh(); ed('after', 'UI/RaceHud.cs', HUD, 'coach.DrawCoachCard(Paused, hudT);'); ok &= run('F12 the test in front of the call is left out (the property would be read on more occasions)')
# F16: only a field is handed over and no test stands in front: allowed
fresh()
ed('before', 'Core/GameManagerCoach.cs', 'if (!Paused && Event.current.type', 'if (Event.current.type')
ed('after', 'UI/CoachCard.cs', 'if (!Paused && Event.current.type', 'if (Event.current.type')
ed('after', 'UI/CoachCard.cs', 'DrawCoachCard(bool Paused, float hudT)', 'DrawCoachCard(float hudT)')
ed('after', 'UI/RaceHud.cs', HUD, 'coach.DrawCoachCard(hudT);'); plan('(Paused, hudT)', '(hudT)')
ok &= run('F16 only a field handed over, no test in front', expect_fail=False)
# F13: something that runs before the read changes the value that is now handed over
BUMP = "    internal static void Bump() { var g = FindObjectOfType<GameManager>(); if (g != null) g.hudT += 1f; }\n"
fresh()
for side in ('before', 'after'):
    ed(side, 'Core/GameManager.cs', "public partial class GameManager : MonoBehaviour\n{\n", "public partial class GameManager : MonoBehaviour\n{\n" + BUMP)
ed('before', 'Core/GameManagerCoach.cs', '        float pad = S(9)', '        Bump();\n        float pad = S(9)')
ed('after', 'UI/CoachCard.cs', '        float pad = S(9)', '        GameManager.Bump();\n        float pad = S(9)')
ok &= run('F13 the handed-over value is changed before the card reads it')
# F14: a handed-over property whose getter writes
fresh()
for side in ('before', 'after'):
    ed(side, 'Core/GameManager.cs', "    bool Paused => ", "    int pausedReads;\n    bool Paused => ++pausedReads < 0 || ")
ok &= run('F14 the handed-over property changes something when it is read')
# F15: two handed-over values of the same type: right order passes, swapped fails
def two_floats(swapped):
    fresh()
    ed('before', 'Core/GameManagerCoach.cs', 'y = hudT + S(78)', 'y = hudT + hudB * 0f + S(78)')
    ed('after', 'UI/CoachCard.cs', 'y = hudT + S(78)', 'y = hudT + hudB * 0f + S(78)')
    ed('after', 'UI/CoachCard.cs', 'DrawCoachCard(bool Paused, float hudT)', 'DrawCoachCard(bool Paused, float hudT, float hudB)')
    ed('after', 'UI/RaceHud.cs', HUD, HUD.replace('(Paused, hudT)', '(Paused, hudB, hudT)' if swapped else '(Paused, hudT, hudB)'))
    plan('(Paused, hudT)', '(Paused, hudT, hudB)')
two_floats(False); ok &= run('F15a two values of one type handed over in the right order', expect_fail=False)
two_floats(True); ok &= run('F15b the same two handed over the wrong way round')
print('ALL AS EXPECTED' if ok else 'SOMETHING IS NOT AS EXPECTED')
shutil.rmtree(W, ignore_errors=True)
sys.exit(0 if ok else 1)
