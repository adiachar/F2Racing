# lod0_obj.py — the suit's LOD 0 from the driver glb as an OBJ in the Anny frame (z up, front -y, metres; OBJ uvs, v up)
# for suit_paint.py, which lays the suit design on the mesh the game draws close up.
#   python3 -I lod0_obj.py <driver_anny.glb> <out.obj>
import sys, os, numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
from p2io import Model
SC, DZ = 1.045, 0.845411
d = [p for p in Model(sys.argv[1]).prims if p['name'] == 'Suit_LOD0'][0]
R = d['P']; Pa = np.c_[-R[:, 0], -R[:, 2], R[:, 1]] / SC - np.array([0, 0, DZ])
with open(sys.argv[2], 'w') as f:
    for p in Pa: f.write('v %.6f %.6f %.6f\n' % tuple(p))
    for t in d['uv']: f.write('vt %.6f %.6f\n' % (t[0], 1 - t[1]))
    for t in d['I'] + 1: f.write('f %d/%d %d/%d %d/%d\n' % (t[0], t[0], t[1], t[1], t[2], t[2]))
print('wrote', sys.argv[2], len(Pa))
