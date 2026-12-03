# render_pack.py — a look at the hero driver as the game builds it (LOD 0 with the decal patches, the packed atlas),
# outside the game: Cycles, a white studio. Dump the meshes first:
#   cd Tools/People2 && F2_DUMP=/tmp/d.npz python3 -I build.py '' '' ../.. --only public
#   blender -b -P Tools/People2/anny/render_pack.py -- /tmp/d.npz Assets/Resources/People2/people2_atlas.png OUT_DIR [bare|helm]
import bpy, sys, math, numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]
D = np.load(a[0]); ATL = a[1]; OUT = a[2]; VAR = a[3] if len(a) > 3 else 'bare'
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
# the pack's detail normal layer when it is there (as People2Hero.shader reads it: rg = tangent-space xy, b = cavity)
import os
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
    nt.links.new(t.outputs['Color'], mx.inputs[6]); nt.links.new(cav, mx.inputs[7]); nt.links.new(mx.outputs[2], bs.inputs['Base Color'])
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
shot('front', (cx, -4.2, z(0.55)), (cx, 0, z(0.5)), 50, 1000, 1100)
shot('back', (cx, 4.2, z(0.55)), (cx, 0, z(0.5)), 50, 1000, 1100)
shot('chest', (cx, -1.25, z(0.72)), (cx, 0, z(0.68)), 50, 1100, 900)
shot('backc', (cx, 1.25, z(0.72)), (cx, 0, z(0.68)), 50, 1100, 900)
shot('boots', (cx, -1.3, z(0.12)), (cx, 0, z(0.1)), 50, 1100, 700)
shot('neck', (cx, -0.9, z(0.84)), (cx, 0, z(0.82)), 50, 1000, 800)
shot('hand', (cx + 0.78, -0.55, z(0.79)), (cx + 0.78, 0, z(0.79)), 50, 900, 700)
shot('arm', (cx - 1.1, -0.9, z(0.62)), (cx - 0.3, 0, z(0.58)), 50, 1000, 900)
if len(a) > 4 and a[4] == 'more':
    shot('bootside', (cx + 0.9, -0.25, z(0.09)), (cx + 0.12, 0, z(0.07)), 85, 1000, 700)
    shot('handtop', (cx + 0.78, -0.25, z(0.79) + 0.6), (cx + 0.78, 0, z(0.79)), 50, 900, 700)
