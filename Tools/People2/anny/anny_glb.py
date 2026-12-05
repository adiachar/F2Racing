# anny_glb.py — Adi's Anny-based race driver (the "coded human": Anny body, CC0 MakeHuman data via NAVER LABS' Anny;
# a cloth-simulated suit, separate neckband / zip placket / cuffs, boots and gloves) -> a Mixamo-named, skinned,
# A-pose glTF with Suit / Boots / Gloves / Body_Suited _LOD0..3, the same layout as Art/People3/driver_new, so
# driver_new.py builds the game's "Driver" from it.  Blender 4.0+, numpy:
#   blender -b -P anny_glb.py -- <in_dir> <out.glb>
# in_dir: anny_adi.npz (body: v, f, h, t, wi, ww, names), suit_uv.obj, suit_albedo_game.png, patch_uv.npy, pieces.obj,
#         boots_col.ply, gloves_col.ply (vertex colours), or (v2, preferred when present) boots_lod1.obj / gloves_lod1.obj +
#         boots_albedo.png / gloves_albedo.png (the boots-and-gloves thread's textured gear); the bare head (Adi: "he is
#         the main person of the story"): head_uv.obj + head_albedo.png (Anny's own head and neck faces, painted skin,
#         brows, fine beard, fade haircut), eyes_game.obj + eye_albedo.png (MakeHuman CC0 high-poly eyes fitted by their
#         mhclo, catchlights painted in), hair_game.obj + hair_game.png (hair and beard shells, alpha = strand coverage)
# Source frame: z up, front -y, metres, feet at z = -0.845 -> shifted so the feet stand on z = 0 (glTF: y up).
import bpy, bmesh, sys, os
import numpy as np
from mathutils import Vector, kdtree

a = sys.argv[sys.argv.index('--') + 1:]; IN, OUT = a[0], a[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
D = np.load(f'{IN}/anny_adi.npz', allow_pickle=True)
names = [str(n) for n in D['names']]; par = D['par']; H = D['h']; T = D['t']
BV = D['v']; WI = D['wi']; WW = D['ww']
DZ = -float(BV[:, 2].min())
MIXN = {'pelvis': 'Hips', 'spine_01': 'Spine', 'spine_02': 'Spine1', 'spine_03': 'Spine2', 'neck_01': 'Neck', 'head': 'Head'}
for s, S in (('l', 'Left'), ('r', 'Right')):
    MIXN.update({f'clavicle_{s}': f'{S}Shoulder', f'upperarm_{s}': f'{S}Arm', f'lowerarm_{s}': f'{S}ForeArm', f'hand_{s}': f'{S}Hand',
                 f'thigh_{s}': f'{S}UpLeg', f'calf_{s}': f'{S}Leg', f'foot_{s}': f'{S}Foot', f'ball_{s}': f'{S}ToeBase'})
    for fg, F in (('index', 'Index'), ('middle', 'Middle'), ('ring', 'Ring'), ('pinky', 'Pinky'), ('thumb', 'Thumb')):
        for k in (1, 2, 3): MIXN[f'{fg}_0{k}_{s}'] = f'{S}Hand{F}{k}'
def bname(i):
    n = names[i]; return MIXN.get(n, 'Hips' if n == 'Root' else n)
sh = Vector((0, 0, DZ))
SC = 1.045   # (Adi: 1.68 m read as a child next to the helmet -> 1.75 m, a typical driver's height)

# ---- armature (Root dropped: its weights go to Hips)
ad = bpy.data.armatures.new('Armature'); arm = bpy.data.objects.new('Armature', ad); bpy.context.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
eb = {}
for i, n in enumerate(names):
    if n == 'Root': continue
    b = ad.edit_bones.new(bname(i)); b.head = (Vector(H[i]) + sh) * SC; b.tail = (Vector(T[i]) + sh) * SC
    if (b.tail - b.head).length < 1e-4: b.tail = b.head + Vector((0, 0, 0.02))
    eb[i] = b
for i, b in eb.items():
    p = par[i]
    if p in eb: b.parent = eb[p]
bpy.ops.object.mode_set(mode='OBJECT')

# ---- skin weights: from the body by its 4 nearest vertices (inverse distance)
kd = kdtree.KDTree(len(BV))
for i, p in enumerate(BV): kd.insert((Vector(p) + sh) * SC, i)
kd.balance()
def dense(idx):
    w = np.zeros(len(names))
    np.add.at(w, WI[idx], WW[idx]); return w
BW = np.zeros((len(BV), len(names)))
for k in range(WI.shape[1]): np.add.at(BW, (np.arange(len(BV)), WI[:, k]), WW[:, k])
def skin(obj, only=None):
    """vertex groups from the body; only = set of bone indices allowed (else all)"""
    me = obj.data; W = np.zeros((len(me.vertices), len(names)))
    for v in me.vertices:
        hits = kd.find_n(v.co, 4); ws = 0
        for co, j, d in hits:
            w = 1.0 / (d + 1e-3); W[v.index] += w * BW[j]; ws += w
        W[v.index] /= ws
    if only is not None:
        m = np.zeros(len(names)); m[list(only)] = 1; W *= m; W /= np.maximum(W.sum(1, keepdims=True), 1e-9)
    # max 4 influences, renormalised
    for vi in range(len(W)):
        r = W[vi]; keep = np.argsort(r)[-4:]; z = np.zeros_like(r); z[keep] = r[keep]; W[vi] = z / max(z.sum(), 1e-9)
    groups = {}
    for j in range(len(names)):
        col = W[:, j]
        if col.max() < 1e-4: continue
        g = obj.vertex_groups.get(bname(j)) or obj.vertex_groups.new(name=bname(j))
        for vi in np.nonzero(col > 1e-4)[0]: g.add([int(vi)], float(col[vi]), 'ADD')
    mod = obj.modifiers.new('arm', 'ARMATURE'); mod.object = arm; obj.parent = arm

def imp_obj(p):
    bpy.ops.wm.obj_import(filepath=p, forward_axis='Y', up_axis='Z'); o = bpy.context.selected_objects[0]
    o.location = (0, 0, 0); return o
def shift(o):
    for v in o.data.vertices: v.co = (v.co + sh) * SC

def image_mat(name, img):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; p = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = img; nt.links.new(t.outputs['Color'], p.inputs['Base Color'])
    p.inputs['Roughness'].default_value = 0.75; return m

# ---- suit + pieces (pieces get the uv of a solid patch: black trim / dark red placket)
# (suit_uv_fit.obj / pieces_fit.obj when present: the draped suit pulled in where it stood off the body by more than
#  6-7 mm, a little more ease at the crotch, armpits and seat; Adi: "the dress fit is not looking good")
FIT = os.path.exists(f'{IN}/suit_uv_fit.obj')
suit = imp_obj(f'{IN}/suit_uv_fit.obj' if FIT else f'{IN}/suit_uv.obj'); suit.name = 'Suit'
pu = np.load(f'{IN}/patch_uv.npy')
# the trouser legs go over the boot tops (as a real race suit; the boots' padded collars bunched up out of the suit
# looked like crumpled socks): below the calf the suit is let out to just clear the boot shaft
# the trouser legs hang straight from the knee (Adi: "the leg is not matching": the reference's legs are straight tubes
# down to the boots, the suit clung to the calf and narrowed to the ankle)
sv = np.zeros(len(suit.data.vertices) * 3); suit.data.vertices.foreach_get('co', sv); sv = sv.reshape(-1, 3)
for sd, sg in (('l', 1.0), ('r', -1.0)):
    K = H[names.index('calf_' + sd)]; F = H[names.index('foot_' + sd)]; zk, za = K[2] - 0.02, F[2] + 0.02
    leg = np.where((sv[:, 0] * sg > 0.02) & (sv[:, 2] < zk + 0.04) & (sv[:, 2] > za - 0.12))[0]
    ring = leg[np.abs(sv[leg, 2] - (zk - 0.02)) < 0.025]
    if len(ring) < 8: continue
    def ang(p, c): d = p[:, :2] - c[:2]; return np.arctan2(d[:, 1], d[:, 0]), np.linalg.norm(d, axis=1)
    thk, rk = ang(sv[ring], K)
    for i in leg:
        z = sv[i, 2]
        if z > zk: continue
        u = min((zk - z) / max(zk - za, 1e-6), 1.2); c = K + (F - K) * min(u, 1.0)
        th, r = ang(sv[i:i + 1], c); th, r = th[0], r[0]
        dth = np.abs(((thk - th + np.pi) % (2 * np.pi)) - np.pi); m = dth < 0.35
        if not m.any(): continue
        rt = np.median(rk[m]) * (1.0 - 0.10 * min(u, 1.0))
        w = min((zk - z) / 0.06, 1.0); w = w * w * (3 - 2 * w)
        if rt > r: sv[i, :2] = c[:2] + (sv[i, :2] - c[:2]) / max(r, 1e-6) * (r + (rt - r) * w)
# the sleeve ends made a clean round tube that narrows a little to the wrist (Adi: the cuffs looked frilled and the glove
# wrists wide): the last 4 cm of each sleeve set to its smoothed radius round the forearm, tapering 8% to the end
for _sd in ('l', 'r'):
    _Hn = H[names.index('hand_' + _sd)]; _En = H[names.index('lowerarm_' + _sd)]; _ax = (_Hn - _En) / np.linalg.norm(_Hn - _En)
    _e1 = np.cross(_ax, [0, 0, 1.0]); _e1 /= np.linalg.norm(_e1); _e2 = np.cross(_ax, _e1)
    _d = sv - _Hn; _t = _d @ _ax; _q = _d - np.outer(_t, _ax); _r = np.linalg.norm(_q, axis=1)
    _arm = np.where((_t > -0.20) & (_t < 0.03) & (_r < 0.08))[0]
    if len(_arm) < 20: continue
    _tend = np.percentile(_t[_arm], 99.5); _L0 = _tend - 0.04
    _th = np.arctan2(_q @ _e2, _q @ _e1)
    _band = _arm[(_t[_arm] > _L0 - 0.015) & (_t[_arm] < _L0 + 0.005)]
    _NS = 24; _sec = ((_th + np.pi) / (2 * np.pi) * _NS).astype(int) % _NS
    _rs = np.array([np.median(_r[_band][_sec[_band] == _k]) if (_sec[_band] == _k).sum() > 2 else np.median(_r[_band]) for _k in range(_NS)])
    _rs = (np.roll(_rs, 1) + 2 * _rs + np.roll(_rs, -1)) / 4
    for _i in _arm[_t[_arm] > _L0]:
        _u = min((_t[_i] - _L0) / 0.04, 1.0); _w = min(_u / 0.35, 1.0); _w = _w * _w * (3 - 2 * _w)
        _fk = (_th[_i] + np.pi) / (2 * np.pi) * _NS - 0.5; _k0 = int(np.floor(_fk)) % _NS; _f = _fk - np.floor(_fk)
        _rt = (_rs[_k0] * (1 - _f) + _rs[(_k0 + 1) % _NS] * _f) * (1.0 - 0.08 * _u)
        sv[_i] = _Hn + _t[_i] * _ax + _q[_i] / max(_r[_i], 1e-9) * (_r[_i] + (_rt - _r[_i]) * _w)
suit.data.vertices.foreach_set('co', sv.ravel()); suit.data.update()
if os.path.exists(f'{IN}/boots_lod1.obj'):
    BT = np.array([[float(x) for x in l.split()[1:4]] for l in open(f'{IN}/boots_lod1.obj') if l.startswith('v ')])
    sv = np.zeros(len(suit.data.vertices) * 3); suit.data.vertices.foreach_get('co', sv); sv = sv.reshape(-1, 3)
    for sg in (1.0, -1.0):
        B = BT[BT[:, 0] * sg > 0]
        sel = np.where((sv[:, 0] * sg > 0) & (sv[:, 2] < -0.60))[0]
        for i in sel:
            v = sv[i]; z = v[2]
            sl = B[np.abs(B[:, 2] - min(z, B[:, 2].max() - 0.004)) < 0.008]
            if len(sl) < 6: continue
            c = sl[:, :2].mean(0); d = v[:2] - c; r = np.linalg.norm(d); th = np.arctan2(d[1], d[0])
            bd = sl[:, :2] - c; bth = np.arctan2(bd[:, 1], bd[:, 0])
            sec = np.abs(((bth - th + np.pi) % (2 * np.pi)) - np.pi) < 0.35
            if not sec.any(): continue
            rb = np.linalg.norm(bd[sec], axis=1).max() + 0.004
            t = min(max((-0.615 - z) / 0.045, 0.0), 1.0); t = t * t * (3 - 2 * t)
            if rb > r: sv[i, :2] = c + d / max(r, 1e-6) * (r + (rb - r) * t)
    # the hem raised 2 cm (the reference shows the boots' padded ankle strap and its number below the trouser leg)
    low = sv[:, 2] < -0.70; sv[low, 2] = -0.70 + (sv[low, 2] + 0.70) * 0.45
    suit.data.vertices.foreach_set('co', sv.ravel()); suit.data.update()
pieces = imp_obj(f'{IN}/pieces_fit.obj' if FIT else f'{IN}/pieces.obj')
pcs = [o for o in bpy.context.selected_objects]
# (the zip placket strip was a ragged ribbon of slivers down the chest: dropped, the suit's own paint and seams show the
#  placket, as on the reference)
for o in [o for o in pcs if o.name.startswith('placket')]: pcs.remove(o); bpy.data.objects.remove(o)
for o in [o for o in pcs if o.name.startswith('cuff')]:   # (all cuffs: the wrist rings stood off the sleeve like bracelets; the sleeve's painted white strip is the cuff, the glove tucks in under it)
    pcs.remove(o); bpy.data.objects.remove(o)
if os.path.exists(f'{IN}/collar.obj'):   # (collar.py: a clean stand-up collar on the suit's neckline for the ragged neckband)
    for o in [o for o in pcs if o.name.startswith('neckband')]: pcs.remove(o); bpy.data.objects.remove(o)
    bpy.ops.object.select_all(action='DESELECT'); cl = imp_obj(f'{IN}/collar.obj'); cl.name = 'neckband_collar'; pcs.append(cl)
for o in pcs:
    if not o.data.uv_layers: o.data.uv_layers.new(name='UVMap')
    # (suit_paint.py's swatches: pu[0] white for the collar and the wrist cuffs, pu[1] suit red for the zip placket and
    #  the ankle cuffs, as the reference suit)
    wrist = o.name.startswith('cuff') and max(abs(v.co.x) for v in o.data.vertices) > 0.3
    uvp = pu[0] if (o.name.startswith('neckband') or wrist or len(pu) < 2) else pu[1]
    for l in o.data.uv_layers[0].data: l.uv = (float(uvp[0]), float(uvp[1]))
# (the collar stays its own mesh until the LODs: joined whole into LOD 0 after the suit's decimation, which notched its
#  clean lower edge into teeth; LOD 1-3 take it decimated with the suit)
collar_o = next((o for o in pcs if o.name.startswith('neckband_collar')), None)
if collar_o is not None: pcs.remove(collar_o)
bpy.ops.object.select_all(action='DESELECT')
for o in pcs: o.select_set(True)
suit.select_set(True); bpy.context.view_layer.objects.active = suit; bpy.ops.object.join()
# the OBJs carry the normals of the suit before the fit moved it: drop them (smooth normals of the fitted surface; the
# stale ones read in the game as lumps and creases all over the suit)
if suit.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
shift(suit)
img = bpy.data.images.load(f'{IN}/suit_albedo_game.png'); img.pack()
suit.data.materials.clear(); suit.data.materials.append(image_mat('Suit', img))
if collar_o is not None:
    shift(collar_o); collar_o.data.materials.clear(); collar_o.data.materials.append(suit.data.materials[0])

# ---- boots / gloves: vertex colours baked into their own texture (smart uv)
def gear(fn, name, res):
    bpy.ops.wm.ply_import(filepath=fn); o = bpy.context.selected_objects[0]; o.name = name; shift(o)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.006); bpy.ops.object.mode_set(mode='OBJECT')
    # the vertex colours rasterised into the uv layout (numpy; Cycles' EMIT bake gives black in a headless 4.0 build)
    me = o.data; me.calc_loop_triangles()
    ca = me.color_attributes[0]; col = np.zeros(len(me.vertices) * 4, np.float32); ca.data.foreach_get('color', col); col = col.reshape(-1, 4)
    lt = np.zeros(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get('loops', lt); lt = lt.reshape(-1, 3)
    lv = np.zeros(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', lv)
    uv = np.zeros(len(me.loops) * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
    out = np.zeros((res, res, 3), np.float32); cov = np.zeros((res, res), bool)
    for tri in lt:
        t = uv[tri] * res; c = col[lv[tri], :3]
        x0, y0 = np.maximum(np.floor(t.min(0)).astype(int), 0); x1, y1 = np.minimum(np.ceil(t.max(0)).astype(int), res - 1)
        if x1 < x0 or y1 < y0: continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = t
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12: continue
        w0 = ((by - cy) * (X - cx) + (cx - bx) * (Y - cy)) / den; w1 = ((cy - ay) * (X - cx) + (ax - cx) * (Y - cy)) / den; w2 = 1 - w0 - w1
        m = (w0 >= -0.05) & (w1 >= -0.05) & (w2 >= -0.05)
        if not m.any(): continue
        # nearest corner colour (keeps the region edges sharp) blended lightly
        W = np.stack([w0[m], w1[m], w2[m]], 1); k = W.argmax(1)
        out[(Y[m] - 0.5).astype(int), (X[m] - 0.5).astype(int)] = c[k]; cov[(Y[m] - 0.5).astype(int), (X[m] - 0.5).astype(int)] = True
    for _ in range(8):  # grow the islands into the gutters (mips / bilinear)
        nb = np.zeros_like(out); nc = np.zeros(cov.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sc_ = np.roll(cov, (dy, dx), (0, 1)); so = np.roll(out, (dy, dx), (0, 1)); nb += so * sc_[..., None]; nc += sc_
        add = (~cov) & (nc > 0); out[add] = nb[add] / nc[add][:, None]; cov |= add
    im = bpy.data.images.new(name + '_albedo', res, res); im.colorspace_settings.name = 'sRGB'
    # (vertex colours are linear; the image is sRGB: encode)
    srgb = np.where(out <= 0.0031308, out * 12.92, 1.055 * np.power(np.clip(out, 0, 1), 1 / 2.4) - 0.055)
    px = np.concatenate([srgb, np.ones((res, res, 1), np.float32)], 2)
    im.pixels.foreach_set(px.reshape(-1)); im.update()
    fnp = f'/tmp/{name}_albedo.png'; im.filepath_raw = fnp; im.file_format = 'PNG'; im.save(); im.pack()
    # final material: the baked image as base colour
    o.data.materials.clear(); o.data.materials.append(image_mat(name, im))
    o.data.color_attributes.remove(o.data.color_attributes[0])
    return o
NECK_DROP = 0.012  # (Adi: the neck read long) the head sits 1.2 cm lower: the neck compressed between z 0.55 and 0.62
def drop(z): t = min(max((z - 0.55) / 0.07, 0.0), 1.0); return -NECK_DROP * t * t * (3 - 2 * t)
def lower_head(o):
    for v in o.data.vertices: v.co.z += drop(v.co.z)
def textured(fn, name, albedo, head=False):
    o = imp_obj(fn); o.name = name
    if head: lower_head(o)
    shift(o)
    im = bpy.data.images.load(albedo); im.pack()
    o.data.materials.clear(); o.data.materials.append(image_mat(name, im)); return o
if os.path.exists(f'{IN}/boots_lod1.obj'):
    boots = textured(f'{IN}/boots_lod1.obj', 'Boots', f'{IN}/boots_albedo.png')
    gloves = textured(f'{IN}/gloves_tuck.obj' if os.path.exists(f'{IN}/gloves_tuck.obj') else f'{IN}/gloves_lod1.obj', 'Gloves', f'{IN}/gloves_albedo.png')   # (glove_tuck.py: the gauntlets inside the sleeves)
else:
    boots = gear(f'{IN}/boots_col.ply', 'Boots', 1024)
    gloves = gear(f'{IN}/gloves_col.ply', 'Gloves', 1024)
# ---- the bare head: face + neck, eyes, hair / beard shells (the "bare" gear: helmet off)
heads = []
if os.path.exists(f'{IN}/head_uv.obj'):
    for fn, name, tex in (('head_uv.obj', 'Head', 'head_albedo.png'), ('eyes_game.obj', 'Eyes', 'eye_albedo.png'), ('hair_game.obj', 'Hair', 'hair_game.png')):
        heads.append(textured(f'{IN}/{fn}', name, f'{IN}/{tex}', head=True))

# ---- neck (balaclava under the helmet): body faces round the neck
bm = bmesh.new()
vs = [bm.verts.new((Vector((p[0], p[1], p[2] + drop(p[2]))) + sh) * SC) for p in BV]
F = D['f']
for f in F:
    z = BV[f][:, 2]
    if z.min() > 0.50 and z.max() < 0.66 and np.abs(BV[f][:, 0]).max() < 0.13:
        try: bm.faces.new([vs[i] for i in f if i >= 0])
        except ValueError: pass
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
nm = bpy.data.meshes.new('Body_Suited'); bm.to_mesh(nm); bm.free()
neck = bpy.data.objects.new('Body_Suited', nm); bpy.context.collection.objects.link(neck)
neck.data.materials.append(image_mat('Neck', img))

# ---- skin (hands' gloves: arm + hand + finger bones; boots: leg + foot bones)
legset = {i for i, n in enumerate(names) if n.startswith(('calf', 'foot', 'ball'))}
handset = {i for i, n in enumerate(names) if n.startswith(('lowerarm', 'hand', 'index', 'middle', 'ring', 'pinky', 'thumb'))}
headset = {i for i, n in enumerate(names) if n in ('head', 'neck_01')}
for o, only in [(suit, None), (boots, legset), (gloves, handset), (neck, None)] + ([(collar_o, None)] if collar_o is not None else []) + [(h, None if h.name == 'Head' else headset) for h in heads]:
    skin(o, only); print('skinned', o.name, len(o.data.vertices), flush=True)

# ---- LODs (collapse decimation keeps uvs and weights): triangle targets per part (LOD 0 is the hero, seen only up close in
# the menu, the story films and the pre-race walk: Adi, "more detailed and clear": the suit 24k, was 9.2k)
TGT = {'Suit': [24000, 2300, 900, 320], 'Boots': [3200, 500, 160, 50], 'Gloves': [3600, 560, 180, 60], 'Body_Suited': [300, 120, 60, 24],
       'Head': [4200, 1400, 500, 160], 'Eyes': [600, 200, 60, 24], 'Hair': [1700, 600, 200, 60]}
def tris(o):
    bpy.context.view_layer.objects.active = o; bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.quads_convert_to_tris(); bpy.ops.object.mode_set(mode='OBJECT')
def join_copy(dst, src):
    s_ = src.copy(); s_.data = src.data.copy(); bpy.context.collection.objects.link(s_)
    bpy.ops.object.select_all(action='DESELECT'); s_.select_set(True); dst.select_set(True); bpy.context.view_layer.objects.active = dst
    bpy.ops.object.join()
if collar_o is not None: tris(collar_o)
for o in [suit, boots, gloves, neck] + heads:
    tris(o)
    base = o.name
    for k, tgt in enumerate(TGT[base]):
        c = o.copy(); c.data = o.data.copy(); bpy.context.collection.objects.link(c)
        withc = base == 'Suit' and collar_o is not None
        if withc and k > 0: join_copy(c, collar_o)
        nt = len(c.data.polygons); tg = tgt - (len(collar_o.data.polygons) if withc and k == 0 else 0)
        if tg < nt:
            d = c.modifiers.new('dec', 'DECIMATE'); d.ratio = tg / nt; d.use_collapse_triangulate = True
            bpy.context.view_layer.objects.active = c; c.modifiers.move(len(c.modifiers) - 1, 0)
            bpy.ops.object.modifier_apply(modifier='dec')
        if withc and k == 0: join_copy(c, collar_o)
        c.name = f'{base}_LOD{k}'; c.data.name = f'{base}_LOD{k}'
        print(c.name, len(c.data.polygons), flush=True)
    bpy.data.objects.remove(o)
if collar_o is not None: bpy.data.objects.remove(collar_o)
for o in bpy.data.objects:
    if o.type == 'MESH':
        for p in o.data.polygons: p.use_smooth = True
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLB', use_selection=True, export_skins=True, export_animations=False,
                          export_yup=True, export_image_format='AUTO')
print('wrote', OUT)
