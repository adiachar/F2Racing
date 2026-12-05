# build_anim.py — the game's own character clips (Tools/Anim) into Assets/Resources/People2/anim.bytes, a 'PPL2' pack with
# no bodies (People.cs LoadPack format, v2): per clip name, fps, frames, loop, stride (m per cycle, 0 = none), the 22
# joints' local rotations as int16 x 4 per frame and the pelvis position (clip units) per frame. People.cs appends them
# after its own clip ids and finds them by name (People.Clip("DWalk")).
#   python3 Tools/Anim/build_anim.py            (the walk: 100STYLE "Proud", Tools/Anim/mocap_src, restyled by walk_style)
#   WALK=82_12 python3 Tools/Anim/build_anim.py  (a CMU take from $MOCAP instead, default /tmp/mocap/bvh)
import glob, os, struct, sys
import numpy as np
import retarget_bvh as R, mocap_walk as M, walk_style as S, editorlib as E

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'People2', 'anim.bytes')
MOCAP = os.environ.get('MOCAP', '/tmp/mocap/bvh')
# The walk: the 100STYLE dataset's "Proud" forward walk (Ian Mason, CC BY 4.0; Tools/Anim/mocap_src/100style), its
# carriage kept, stretched to the game's pace (1.53 m/s, 1.63 m stride, 112 steps/min), the knees and heels as in normal
# gait, the arms swinging relaxed as the tracked walkers' (Adi: "a good man walking, like a hero or model").
# (Before: CMU Graphics Lab Motion Capture Database takes, mocap.cs.cmu.edu, BVH by B. Hahne: 82_12, 39_01, 35_01.)
WALK = os.environ.get('WALK', 'Proud')
SRC = os.path.join(HERE, 'mocap_src', '100style')


def pack(clips):
    o = b'PPL2' + struct.pack('<ii', 2, 22) + struct.pack('<I', 0) + struct.pack('<I', 0) + struct.pack('<i', 0)
    o += struct.pack('<i', len(clips))
    for c in clips:
        q = np.asarray(c['q'], float); p = np.asarray(c['p'], float); n = len(q)
        o += struct.pack('<B', len(c['name'])) + c['name'].encode() + struct.pack('<fiBf', c['fps'], n, 1 if c['loop'] else 0, c.get('stride', 0.0))
        qi = np.clip(np.round(q * 32767), -32767, 32767).astype('<i2')
        o += qi.tobytes() + p.astype('<f4').tobytes()
    return o


def designed(G):
    """the editor's designs -> clips (feet planted when the design asks: leg IK on the planted feet at the design's speed)"""
    out = {}
    for f in sorted(glob.glob(os.path.join(HERE, 'designs', '*.json'))):
        d = E.load(f); c = E.design_clip(G, d)
        if d.get('plant') and d.get('loop', True) and c['stride'] > 0.3: c = M.ground_and_lock(G, c)
        out[d['name']] = dict(name=d['name'], fps=c['fps'], loop=d.get('loop', True), stride=c['stride'], q=c['q'], p=c['p'])
    return out


def main():
    G = R.GameSkel()
    designs = designed(G)                                   # Adi's own designs (Tools/Anim/designs/*.json, the editor's export)
    clips = []
    if 'DWalk' not in designs:
        if WALK == 'Proud': walk = S.hero(G, os.path.join(SRC, 'Proud_FW.bvh'), **S.HERO)
        else: walk = M.build_walk(G, os.path.join(MOCAP, WALK + '.bvh'))
        clips.append(dict(name='DWalk', fps=walk['fps'], loop=True, stride=walk['stride'], q=walk['q'], p=walk['p']))
    clips += list(designs.values())
    data = pack(clips)
    open(OUT, 'wb').write(data)
    print('wrote', os.path.normpath(OUT), len(data), 'bytes:', ', '.join('%s %d frames @%g' % (c['name'], len(c['q']), c['fps']) for c in clips))


if __name__ == '__main__':
    main()
