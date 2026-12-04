# render_pack.py — a look at the hero driver as the game builds it (LOD 0 with the decal patches, the packed atlas),
# outside the game: Cycles, a white studio. Dump the meshes first:
#   cd Tools/People2 && F2_DUMP=/tmp/d.npz python3 -I build.py '' '' ../.. --only public
#   blender -b -P Tools/People2/anny/render_pack.py -- /tmp/d.npz Assets/Resources/People2/people2_atlas.png OUT_DIR [helm|bare] [more|team]
# F2_PAL=pal.json: the palette (24 x [r, g, b, gloss], linear, as People.DriverPalette writes _Pal) applied as
# People2Hero.shader does (atlas alpha: tint amount and accent share; the vertex's region and accent region)
import bpy, sys, math, numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]
D = np.load(a[0]); ATL = a[1]; OUT = a[2]; VAR = a[3] if len(a) > 3 else 'helm'
if VAR + '_P' not in D: VAR = 'helm'
bpy.ops.wm.read_factory_settings(use_empty=True)
P = D[VAR + '_P']; UV = D[VAR + '_UV']; I = D[VAR + '_I']
Pb = np.c_[-P[:, 0], -P[:, 2], P[:, 1]]; Nb = np.c_[-D[VAR + '_N'][:, 0], -D[VAR + '_N'][:, 2], D[VAR + '_N'][:, 1]]
me = bpy.data.meshes.new('drv'); me.from_pydata([tuple(p) for p in Pb], [], [tuple(int(x) for x in f[::-1]) for f in I]); me.update()
uvl = me.uv_layers.new(name='UV'); li = np.zeros(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', li)
uv = UV[li].copy(); uv[:, 1] = 1 - uv[:, 1]; uvl.data.foreach_set('uv', uv.ravel())
for p in me.polygons: p.use_smooth = True
me.normals_split_custom_set_from_vertices([tuple(n) for n in Nb])
o = bpy.data.objects.new('drv', me); bpy.context.collection.objects.link(o)
m = bpy.data.materials.new('m'); m.use_nodes = True; nt = m.node_tree; bs = nt.nodes['Principled BSDF']
t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(ATL); t.image.alpha_mode = 'CHANNEL_PACKED'; t.interpolation = 'Cubic'
nt.links.new(t.outputs['Color'], bs.inputs['Base Color']); bs.inputs['Roughness'].default_value = 0.8
import os, json
base_col = t.outputs['Color']
PAL = os.environ.get('F2_PAL')
if PAL and VAR + '_R' in D:
    pal = np.array(json.load(open(PAL)), np.float32); R_ = D[VAR + '_R'].astype(int); A_ = D[VAR + '_A'].astype(int)
    for nm_, arr in (('palR', pal[R_]), ('palA', pal[A_])):
        ca = me.color_attributes.new(nm_, 'FLOAT_COLOR', 'POINT'); ca.data.foreach_set('color', np.c_[arr[:, :3], arr[:, 3:4]].ravel())
    def vc(nm_):
        n_ = nt.nodes.new('ShaderNodeVertexColor'); n_.layer_name = nm_; return n_
    cR, cA = vc('palR'), vc('palA')
    def mth2(op, a_, b_=None, c_=None):
        n_ = nt.nodes.new('ShaderNodeMath'); n_.operation = op; n_.use_clamp = op in ('MULTIPLY_ADD',)
        for k_, v_ in enumerate((a_, b_, c_)):
            if v_ is None: continue
            if isinstance(v_, (int, float)): n_.inputs[k_].default_value = v_
            else: nt.links.new(v_, n_.inputs[k_])
        return n_.outputs[0]
    amt = mth2('MULTIPLY_ADD', t.outputs['Alpha'], 2.0, 0.0)
    share = mth2('MULTIPLY_ADD', t.outputs['Alpha'], 2.0, -1.0)
    m1 = nt.nodes.new('ShaderNodeMix'); m1.data_type = 'RGBA'; nt.links.new(share, m1.inputs['Factor']); nt.links.new(cR.outputs['Color'], m1.inputs[6]); nt.links.new(cA.outputs['Color'], m1.inputs[7])
    vm = nt.nodes.new('ShaderNodeVectorMath'); vm.operation = 'MULTIPLY'; nt.links.new(m1.outputs[2], vm.inputs[0]); nt.links.new(t.outputs['Color'], vm.inputs[1])
    v2 = nt.nodes.new('ShaderNodeVectorMath'); v2.operation = 'SCALE'; nt.links.new(vm.outputs[0], v2.inputs[0]); v2.inputs['Scale'].default_value = 2.0
    m2 = nt.nodes.new('ShaderNodeMix'); m2.data_type = 'RGBA'; nt.links.new(amt, m2.inputs['Factor']); nt.links.new(t.outputs['Color'], m2.inputs[6]); nt.links.new(v2.outputs[0], m2.inputs[7])
    base_col = m2.outputs[2]; nt.links.new(base_col, bs.inputs['Base Color'])
    rough = mth2('MULTIPLY_ADD', cR.outputs['Alpha'], -0.85, 0.97); nt.links.new(rough, bs.inputs['Roughness'])
    try:
        cw = mth2('MULTIPLY_ADD', cR.outputs['Alpha'], 1.4, -0.6); nt.links.new(cw, bs.inputs['Coat Weight'])   # (a lacquer coat on the helmet)
    except Exception: pass
# the pack's detail normal layer when it is there (as People2Hero.shader reads it: rg = tangent-space xy, b = cavity)
NRM = ATL.replace('_atlas.png', '_nrm.png')
if os.environ.get('F2_NRM', '1') == '1' and os.path.exists(NRM):
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(NRM); tn.image.colorspace_settings.name = 'Non-Color'
    sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(tn.outputs['Color'], sp.inputs['Color'])
    def mth(op, a_, b_=None):
        n_ = nt.nodes.new('ShaderNodeMath'); n_.operation = op
        for k_, v_ in enumerate((a_, b_)):
            if v_ is None: continue
            if isinstance(v_, (int, float)): n_.inputs[k_].default_value = v_
            else: nt.links.new(v_, n_.inputs[k_])
        return n_.outputs[0]
    x_ = mth('MULTIPLY_ADD', sp.outputs['Red'], 2.0); x_.node.inputs[2].default_value = -1.0
    y_ = mth('MULTIPLY_ADD', sp.outputs['Green'], 2.0); y_.node.inputs[2].default_value = -1.0
    zz = mth('SQRT', mth('MAXIMUM', mth('SUBTRACT', 1.0, mth('ADD', mth('MULTIPLY', x_, x_), mth('MULTIPLY', y_, y_))), 0.0))
    bz = mth('MULTIPLY_ADD', zz, 0.5); bz.node.inputs[2].default_value = 0.5
    cc = nt.nodes.new('ShaderNodeCombineColor'); nt.links.new(sp.outputs['Red'], cc.inputs[0]); nt.links.new(sp.outputs['Green'], cc.inputs[1]); nt.links.new(bz, cc.inputs[2])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = 'UV'; nt.links.new(cc.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], bs.inputs['Normal'])
    cav = mth('MULTIPLY_ADD', sp.outputs['Blue'], 0.6); cav.node.inputs[2].default_value = 0.4
    mx = nt.nodes.new('ShaderNodeMix'); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'; mx.inputs['Factor'].default_value = 1.0
    nt.links.new(base_col, mx.inputs[6]); nt.links.new(cav, mx.inputs[7]); nt.links.new(mx.outputs[2], bs.inputs['Base Color'])
me.materials.append(m)
sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 48; sc.cycles.use_denoising = False
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (1, 1, 1, 1)
w.node_tree.nodes['Background'].inputs[1].default_value = 0.75
L = bpy.data.lights.new('k', 'SUN'); L.energy = 2.5; L.angle = 0.3; lo = bpy.data.objects.new('k', L); sc.collection.objects.link(lo); lo.rotation_euler = (0.7, 0.15, -0.5)
cam = bpy.data.cameras.new('c'); cam.clip_start = 0.01; co = bpy.data.objects.new('c', cam); sc.collection.objects.link(co); sc.camera = co
lo_, hi_ = Pb.min(0), Pb.max(0); Hh = hi_[2] - lo_[2]; cx = (lo_[0] + hi_[0]) / 2
def shot(name, eye, tgt, lens, rx=900, ry=1100):
    sc.render.resolution_x = rx; sc.render.resolution_y = ry; cam.lens = lens
    co.location = Vector(eye); d = Vector(tgt) - Vector(eye); co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = f'{OUT}/{name}.png'; bpy.ops.render.render(write_still=True)
z = lambda f: lo_[2] + f * Hh
MODE = a[4] if len(a) > 4 else ''
if MODE == 'collar':   # (the collar's red / white edge, close)
    for nm_, e_ in (('colF', (0, -0.55, 0.84)), ('colS', (0.55, 0, 0.84)), ('colB', (0, 0.55, 0.84)), ('colQ', (0.4, -0.4, 0.83))):
        shot(nm_, (cx + e_[0], e_[1], z(e_[2])), (cx, 0, z(0.82)), 85, 1000, 1000)
    sys.exit(0)
if MODE == 'shoulder':   # (the shoulder tops: the yoke's edge, from above and the side)
    for nm_, e_, t_ in (('shT', (0.25, -0.25, 1.0), (0.12, 0, 0.83)), ('shS', (0.8, -0.1, 0.86), (0.1, 0, 0.82)), ('shB', (0.35, 0.5, 0.95), (0.1, 0, 0.82)), ('shU', (0.12, -0.05, 1.25), (0.12, 0, 0.8))):
        shot(nm_, (cx + e_[0], e_[1], z(e_[2])), (cx + t_[0], t_[1], z(t_[2])), 50, 1000, 1000)
    sys.exit(0)
if MODE == 'wide':   # (the helmet on the driver, head to waist, eight sides)
    import math
    for k_ in range(8):
        a_ = math.radians(k_ * 45)
        shot(f'wide{k_}', (cx + 2.2 * math.sin(a_), -2.2 * math.cos(a_), z(0.80)), (cx, 0, z(0.76)), 70, 900, 1000)
    sys.exit(0)
if MODE == 'fit':   # (how the helmet sits on the neck: head height, four sides and from below the chin)
    for nm_, e_ in (('fitF', (0, -1.0, 0.86)), ('fitS', (1.0, 0, 0.86)), ('fitB', (0, 1.0, 0.86)), ('fitQ', (0.62, -0.7, 0.80)), ('fitL', (-0.7, -0.62, 0.78))):
        shot(nm_, (cx + e_[0], e_[1], z(e_[2])), (cx, 0, z(0.86)), 85, 800, 800)
    sys.exit(0)
shot('front', (cx, -4.2, z(0.55)), (cx, 0, z(0.5)), 50, 1000, 1100)
shot('back', (cx, 4.2, z(0.55)), (cx, 0, z(0.5)), 50, 1000, 1100)
if MODE == 'team':   # (one team: the full figure front and back, the helmet close)
    shot('helmet', (cx + 0.55, -0.75, z(0.93)), (cx, 0, z(0.92)), 85, 900, 800)
    shot('helmetb', (cx - 0.6, 0.7, z(0.95)), (cx, 0, z(0.92)), 85, 900, 800)
    sys.exit(0)
shot('chest', (cx, -1.25, z(0.72)), (cx, 0, z(0.68)), 50, 1100, 900)
shot('backc', (cx, 1.25, z(0.72)), (cx, 0, z(0.68)), 50, 1100, 900)
shot('boots', (cx, -1.3, z(0.12)), (cx, 0, z(0.1)), 50, 1100, 700)
shot('neck', (cx, -0.9, z(0.84)), (cx, 0, z(0.82)), 50, 1000, 800)
shot('hand', (cx + 0.78, -0.55, z(0.79)), (cx + 0.78, 0, z(0.79)), 50, 900, 700)
shot('arm', (cx - 1.1, -0.9, z(0.62)), (cx - 0.3, 0, z(0.58)), 50, 1000, 900)
if MODE == 'more':
    shot('bootside', (cx + 0.9, -0.25, z(0.09)), (cx + 0.12, 0, z(0.07)), 85, 1000, 700)
    shot('handtop', (cx + 0.78, -0.25, z(0.79) + 0.6), (cx + 0.78, 0, z(0.79)), 50, 900, 700)
