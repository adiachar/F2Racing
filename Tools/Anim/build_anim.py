# build_anim.py — the game's own character clips (Tools/Anim) into Assets/Resources/People2/anim.bytes, a 'PPL2' pack with
# no bodies (People.cs LoadPack format, v2): per clip name, fps, frames, loop, stride (m per cycle, 0 = none), the 22
# joints' local rotations as int16 x 4 per frame and the pelvis position (clip units) per frame. People.cs appends them
# after its own clip ids and finds them by name (People.Clip("DWalk")).
#   python3 Tools/Anim/build_anim.py            (the walk: designed, walk_proc.py; the climb into the car and the halo lean: climb.py)
#   WALK=82_12 python3 Tools/Anim/build_anim.py  (a CMU take from $MOCAP instead, default /tmp/mocap/bvh)
import glob, os, struct, sys
import numpy as np
import retarget_bvh as R, mocap_walk as M, walk_style as S, walk_proc as P, posekit as K, climb as C

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'People2', 'anim.bytes')
MOCAP = os.environ.get('MOCAP', '/tmp/mocap/bvh')
# The walk (default 'designed', walk_proc.py): designed from how people walk, not copied: heel strike, foot roll, heel lift
# and toe-off, swing with clearance, pelvis bob / sway / turn, counter-turning chest, relaxed arm swing; 1.44 m stride, 112
# steps/min, feet planted exactly (Adi: "design the perfect movement"). WALK=82_12 etc.: a CMU Graphics Lab capture from
# $MOCAP instead (mocap.cs.cmu.edu, BVH by B. Hahne).
WALK = os.environ.get('WALK', 'designed')


def pack(clips):
    o = b'PPL2' + struct.pack('<ii', 2, 22) + struct.pack('<I', 0) + struct.pack('<I', 0) + struct.pack('<i', 0)
    o += struct.pack('<i', len(clips))
    for c in clips:
        q = np.asarray(c['q'], float); p = np.asarray(c['p'], float); n = len(q)
        o += struct.pack('<B', len(c['name'])) + c['name'].encode() + struct.pack('<fiBf', c['fps'], n, 1 if c['loop'] else 0, c.get('stride', 0.0))
        qi = np.clip(np.round(q * 32767), -32767, 32767).astype('<i2')
        o += qi.tobytes() + p.astype('<f4').tobytes()
    return o


def main():
    G = R.GameSkel()
    if WALK == 'designed':
        # a man's walk (Adi, Dec 12: "the walk feels like women walk"): feet on their own lines, not one in front of the
        # other (track +-9 cm, was +-6), half the hip drop and less hip sway / turn, more shoulder turn, the elbows a
        # little out, a firmer wrist (less flick), chest up
        walk = P.finish(G, P.design(G, sway=0.017, yaw=3.0, chest_yaw=8.5, obliq=1.4, step_w=0.092, verbose=False),
                        chest_up=5.5, head_pitch=-2.0, verbose=False, abduct=(19.0, 20.0), fore_abduct=(4.0, 5.0),
                        hand_gain=0.22, hand_zeta=0.6, swing=(-15.0, 17.0))
    else: walk = M.build_walk(G, os.path.join(MOCAP, WALK + '.bvh'))
    clips = [dict(name='DWalk', fps=walk['fps'], loop=True, stride=walk['stride'], q=walk['q'], p=walk['p'])]
    # the climb into the car (PreRace), from its right side and its mirror image from the left: in the car's frame
    for side in 'RL':
        c = C.clip(K.Poser(G), side=side)
        clips.append(dict(name='DClimb' + side, fps=c['fps'], loop=False, q=c['q'], p=c['p']))
    # the halo lean (PreRace's rival moment): hands resting on the halo's near tube, bowed over the cockpit
    for side in 'RL':
        c = C.lean(K.Poser(G), side=side)
        clips.append(dict(name='DLean' + side, fps=c['fps'], loop=False, q=c['q'], p=c['p']))
    data = pack(clips)
    open(OUT, 'wb').write(data)
    print('wrote', os.path.normpath(OUT), len(data), 'bytes:', ', '.join('%s %d frames @%g' % (c['name'], len(c['q']), c['fps']) for c in clips))


if __name__ == '__main__':
    main()
