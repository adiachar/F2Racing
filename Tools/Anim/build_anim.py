# build_anim.py — the game's own character clips (Tools/Anim) into Assets/Resources/People2/anim.bytes, a 'PPL2' pack with
# no bodies (People.cs LoadPack format, v2): per clip name, fps, frames, loop, stride (m per cycle, 0 = none), the 22
# joints' local rotations as int16 x 4 per frame and the pelvis position (clip units) per frame. People.cs appends them
# after its own clip ids and finds them by name (People.Clip("DWalk")).
#   python3 Tools/Anim/build_anim.py            (needs the CMU walk take in $MOCAP, default /tmp/mocap/bvh)
import os, struct, sys
import numpy as np
import retarget_bvh as R, mocap_walk as M

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'People2', 'anim.bytes')
MOCAP = os.environ.get('MOCAP', '/tmp/mocap/bvh')
# CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu, free for commercial use), BVH by B. Hahne (cgspeed)
WALK = os.environ.get('WALK', '82_12')   # "confident" (Adi: walk with class; B 35_01 looked uninterested)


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
    walk = M.build_walk(G, os.path.join(MOCAP, WALK + '.bvh'))
    clips = [dict(name='DWalk', fps=walk['fps'], loop=True, stride=walk['stride'], q=walk['q'], p=walk['p'])]
    data = pack(clips)
    open(OUT, 'wb').write(data)
    print('wrote', os.path.normpath(OUT), len(data), 'bytes:', ', '.join('%s %d frames @%g' % (c['name'], len(c['q']), c['fps']) for c in clips))


if __name__ == '__main__':
    main()
