"""render_cards.py - the card trees' pictures (EnvTex.Foliage's 16 cells), rendered from grown 3D trees in Blender.

    python Tools/Trees/render_cards.py <textures dir> <out dir> [card ...] [--px 1024] [--samples 96]

Needs Blender as a Python module (pip install bpy; tested with 5.3) and numpy. <textures dir> is prep_textures.py's
output. Writes <out>/<card>.png (RGBA, sRGB, the card's whole box: foot at the bottom centre, the box w x h of
Environment.EmitTree stretched to a square) for each card: spruce, broadleaf, pine, palm, oak, poplar, grove, grove2 and the second /
third shapes spruce2, spruce3, broadleaf2, broadleaf3, oak2, pine2, palm2, poplar2.
pack_cards.py then fits them into the atlas (Resources/Textures/treecards.bytes).

Each tree is grown by grow.py (our own generator) with photo leaf sprays on crossed quads, then path-traced (Cycles)
under a sky dome and a high sun from the viewer's side, orthographic, transparent background: the crown's own shade
(dark interior, lit outer leaves, light through the thin leaves) is in the picture; the game's bake lights the card
as a whole (sun side, foot) as before.
"""
import math, os, sys
import numpy as np
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import grow as G  # noqa: E402

args = [a for a in sys.argv[1:]]
PX, SAMPLES = 1024, 96
if "--px" in args: i = args.index("--px"); PX = int(args[i + 1]); del args[i:i + 2]
if "--samples" in args: i = args.index("--samples"); SAMPLES = int(args[i + 1]); del args[i:i + 2]
TEX, OUT = args[0], args[1]
ONLY = args[2:]
os.makedirs(OUT, exist_ok=True)

# card boxes (w, h in m) as Environment.EmitTree draws them; crown width share of the box
BOX = {"spruce": (7.2, 15.0), "broadleaf": (8.8, 10.0), "pine": (9.5, 9.6), "palm": (8.4, 9.4),
       "oak": (10.6, 9.2), "poplar": (4.4, 12.5), "grove": (24.0, 20.0), "grove2": (24.0, 20.0)}


# ------------------------------------------------------------------------------------------------ species
def spruce(seed, k=1.0, lv=0.14, ch=175):
    # Norway spruce (Picea abies), ~30 m class shrunk to the card: straight trunk, whorls of near-level branches
    # turning up at the tips, curtains of hanging twigs under them, a narrow ragged spire
    P = {"levels": [
        dict(length=15.0, radius=0.30, sections=18, segments=8, taper=0.97, gnarl=0.004, children=ch, whorl=5, start=0.04, end=0.99),
        dict(length=4.9 * k, radius=0.30, sections=8, segments=4, taper=0.9, gnarl=0.05, force=(0, 0, 1), force_k=0.0009,
             angle=97, angle_var=8, prof="cone", pow=1.1, len_var=lv, children=9, start=0.12, end=0.95),
        dict(length=1.1, radius=0.5, sections=3, segments=3, taper=0.9, gnarl=0.1, force=(0, 0, -1), force_k=0.005,
             angle=68, angle_var=18, len_var=0.35)],
        "leaves": dict(level=[1, 2], count=5, ref_len=1.5, size=0.56, size_var=0.25, start=0.15, angle=16, double=True, kind=0, aspect=0.85)}
    T = G.grow(P, seed)
    return T, {0: "spruce"}, "pine"


def broadleaf(seed, k=1.0, rxk=0.36, lobes=0.16):
    # round park tree (lime / maple): a leader to the top, limbs from a fifth of the height, a full round crown
    P = {"levels": [
        dict(length=8.6, radius=0.30, sections=10, segments=8, taper=0.85, gnarl=0.03, children=12, start=0.17, end=0.92),
        dict(length=4.6 * k, radius=0.55, sections=7, segments=5, taper=0.8, gnarl=0.12, force=(0, 0, 1), force_k=0.0015,
             angle=58, angle_var=14, prof="dome", len_var=0.2, children=8, start=0.15, end=1.0),
        dict(length=2.0 * k, radius=0.55, sections=5, segments=4, taper=0.8, gnarl=0.16, force=(0, 0, 1), force_k=0.002,
             angle=48, angle_var=16, len_var=0.25, children=5, start=0.25, end=1.0),
        dict(length=0.9, radius=0.55, sections=3, segments=3, taper=0.85, gnarl=0.2, angle=45, angle_var=15, len_var=0.3)],
        "leaves": dict(level=[2, 3], count=11, ref_len=0.9, size=0.62, size_var=0.25, start=0.1, angle=45, double=True, kind=0, tip=False)}
    T = G.grow(P, seed)
    lo, hi = G.bounds(T)
    envelope(T, seed, cz=0.58 * hi[2], rz=0.42 * hi[2], rx=rxk * hi[2], lobes=lobes)
    return T, {0: "lime"}, "oak"


def oak(seed):
    # spreading oak / plane: short trunk, a few heavy crooked limbs, a wide crown flatter at the bottom
    P = {"levels": [
        dict(length=4.2, radius=0.42, sections=8, segments=8, taper=0.6, gnarl=0.06, children=7, start=0.55, end=1.0),
        dict(length=5.2, radius=0.66, sections=8, segments=6, taper=0.8, gnarl=0.15, force=(0, 0, 1), force_k=0.0016,
             angle=62, angle_var=12, len_var=0.12, children=10, start=0.1, end=1.0),
        dict(length=2.4, radius=0.55, sections=5, segments=4, taper=0.8, gnarl=0.2, force=(0, 0, 1), force_k=0.002,
             angle=50, angle_var=18, len_var=0.25, children=7, start=0.15, end=1.0),
        dict(length=1.0, radius=0.55, sections=3, segments=3, taper=0.85, gnarl=0.22, angle=45, angle_var=15, len_var=0.3)],
        "leaves": dict(level=[2, 3], count=10, ref_len=1.0, size=0.68, size_var=0.25, start=0.1, angle=45, double=True, kind=0, tip=False)}
    T = G.grow(P, seed)
    lo, hi = G.bounds(T)
    envelope(T, seed, cz=0.57 * hi[2], rz=0.43 * hi[2], rx=0.78 * hi[2], lobes=0.15, flat_bottom=True)
    return T, {0: "oak"}, "oak"


def poplar(seed):
    # Lombardy poplar: a tall stem, many short branches turned steeply up, a narrow flame
    P = {"levels": [
        dict(length=12.0, radius=0.24, sections=16, segments=8, taper=0.92, gnarl=0.01, children=75, start=0.03, end=0.97),
        dict(length=2.4, radius=0.45, sections=6, segments=4, taper=0.85, gnarl=0.06, force=(0, 0, 1), force_k=0.007,
             angle=24, angle_var=8, prof="dome", len_var=0.25, children=5, start=0.2, end=1.0),
        dict(length=0.8, radius=0.5, sections=3, segments=3, taper=0.85, gnarl=0.12, force=(0, 0, 1), force_k=0.004,
             angle=32, angle_var=10, len_var=0.3)],
        "leaves": dict(level=[1, 2], count=7, ref_len=0.9, size=0.5, size_var=0.25, start=0.15, angle=25, double=True, kind=0, tip=True)}
    return G.grow(P, seed), {0: "lime"}, "oak"


def stone_pine(seed, lean=2.0, spread=1.0):
    # umbrella pine (Pinus pinea): a tall bare trunk forking near the top into a few limbs that carry a broad, dense,
    # flat-bottomed dome of needle tufts with a smooth outline (the crown is cut to that dome: no ragged arms)
    P = {"levels": [
        dict(length=6.8, radius=0.30, sections=10, segments=8, taper=0.55, gnarl=0.04, children=6, start=0.74, end=1.0),
        dict(length=4.2 * spread, radius=0.75, sections=7, segments=6, taper=0.7, gnarl=0.1, force=(0, 0, 1), force_k=0.001,
             angle=56, angle_var=8, len_var=0.12, children=7, start=0.3, end=1.0),
        dict(length=2.0, radius=0.6, sections=5, segments=4, taper=0.8, gnarl=0.15, force=(0, 0, 1), force_k=0.006,
             angle=55, angle_var=15, len_var=0.25, children=11, start=0.15, end=1.0),
        dict(length=0.75, radius=0.6, sections=3, segments=3, taper=0.85, gnarl=0.2, force=(0, 0, 1), force_k=0.008,
             angle=50, angle_var=20, len_var=0.3)],
        "leaves": dict(level=[2, 3], count=14, ref_len=0.7, size=0.8, size_var=0.2, start=0.35, angle=25, double=True, kind=0, tip=True)}
    T = G.grow(P, seed)
    lo, hi = G.bounds(T)
    z0 = 6.8 * 0.9
    reach = max(abs(lo[0]), abs(hi[0]), abs(lo[1]), abs(hi[1]))
    envelope(T, seed, cz=z0 + 0.3 * (hi[2] - z0), rz=0.62 * (hi[2] - z0), rx=0.86 * reach, lobes=0.05, flat_bottom=True,
             squash=(z0, 0.6))
    if lean: G.transform(T, M=G.rot_axis((0, 1, 0), math.radians(lean)))
    return T, {0: "tuft"}, "pine"


def palm(seed):
    # Canary / date palm: a curved trunk ringed with leaf scars, a head of arching pinnate fronds, the old ones hanging
    rng = np.random.default_rng(seed)
    T = G.Tree()
    Hh = 6.6; nsec = 30; nseg = 10; pts = []
    for i in range(nsec + 1):
        t = i / nsec
        c = np.array([0.9 * t * t, 0.15 * t * t, Hh * t])
        r = 0.34 * (1 - 0.18 * t) * (1.0 + 0.06 * (i % 2))
        pts.append((c, r))
    for i, (c, r) in enumerate(pts):
        for j in range(nseg + 1):
            a = 2 * math.pi * j / nseg
            T.wv.append(c + np.array([math.cos(a) * r, math.sin(a) * r, 0]))
            T.wuv.append((j / nseg * 2, i * 0.5))
    for i in range(nsec):
        for j in range(nseg):
            a0 = i * (nseg + 1) + j; a1 = a0 + 1; b0 = a0 + nseg + 1; b1 = b0 + 1
            T.wf.append((a0, a1, b1)); T.wf.append((a0, b1, b0))
    top = pts[-1][0]
    nf = 34
    for f in range(nf):
        # golden-angle head; old fronds (low elevation) hang, young ones stand up
        az = f * 2.39996 + rng.uniform(-0.15, 0.15)
        el = math.radians(70 - 105 * (f / nf) ** 0.8 + rng.uniform(-8, 8))
        ln = rng.uniform(3.6, 4.6) * (0.75 if f < 5 else 1.0)
        d0 = np.array([math.cos(az) * math.cos(el), math.sin(az) * math.cos(el), math.sin(el)])
        side = np.cross(d0, (0, 0, 1)); side /= (np.linalg.norm(side) + 1e-9)
        sag = rng.uniform(0.35, 0.55) * (1.2 if el < 0 else 1.0)
        segs = 14; prev = None
        for s in range(segs + 1):
            t = s / segs
            p = top + d0 * ln * t + np.array([0, 0, -sag * ln * t * t])
            if prev is not None:
                w0 = 0.6 * math.sin(math.pi * min(1, (s - 1) / segs * 1.05 + 0.05)) + 0.12
                w1 = 0.6 * math.sin(math.pi * min(1, s / segs * 1.05 + 0.05)) + 0.12
                # V-fold: the two leaflet rows rise a little from the rachis
                for half in (-1, 1):
                    up = np.array([0, 0, 0.12])
                    q0 = prev[0]; q1 = p
                    e0 = q0 + side * half * w0 * 1.4 + up * w0
                    e1 = q1 + side * half * w1 * 1.4 + up * w1
                    u0, u1 = 0.5, 0.5 + 0.5 * half
                    if half < 0: T.leaves.append((q0, e0, e1, q1, ("uv", (0.5, prev[1]), (0.0, prev[1]), (0.0, t), (0.5, t))))
                    else: T.leaves.append((e0, q0, q1, e1, ("uv", (1.0, prev[1]), (0.5, prev[1]), (0.5, t), (1.0, t))))
            prev = (p, t)
    # dead frond bases / fruit under the head
    return T, {0: "frond"}, "palm"


def bush(seed, k=1.0):
    P = {"levels": [
        dict(length=0.7 * k, radius=0.1, sections=4, segments=5, taper=0.8, gnarl=0.1, children=14, start=0.0, end=1.0),
        dict(length=2.2 * k, radius=0.6, sections=5, segments=4, taper=0.8, gnarl=0.2, force=(0, 0, 1), force_k=0.002,
             angle=62, angle_var=20, len_var=0.3, children=6, start=0.1, end=1.0),
        dict(length=0.8 * k, radius=0.6, sections=3, segments=3, taper=0.85, gnarl=0.2, angle=45, angle_var=20, len_var=0.3)],
        "leaves": dict(level=[1, 2], count=6, ref_len=0.8, size=0.55, size_var=0.25, start=0.1, angle=45, double=True, kind=0, tip=True)}
    return G.grow(P, seed)


def merge(trees):
    T = G.Tree()
    for t in trees:
        o = len(T.wv)
        T.wv += t.wv; T.wuv += t.wuv; T.wf += [(a + o, b + o, c + o) for a, b, c in t.wf]
        T.leaves += t.leaves
        T.lshade = getattr(T, "lshade", []) + getattr(t, "lshade", [1.0] * len(t.leaves))
    return T


def envelope(T, seed, cz, rz, rx, lobes=0.14, flat_bottom=False, squash=None):
    """crown shaping: leaf sprays outside a lumpy ellipsoid (centre height cz, half height rz, radius rx) are cut, so the
    crown has the tree's outline (a round dome, a flat umbrella) instead of spikes of single twigs; squash = (z0, k):
    everything above z0 is pressed down towards it by k and widened by 1/sqrt(k) (umbrella pine)"""
    rng = np.random.default_rng(seed)
    if squash is not None:
        z0, k = squash; wk = 1.0 / math.sqrt(k)
        def sq(v):
            v = np.array(v, float)
            if v[2] > z0: v = np.array([v[0] * (1 + (wk - 1) * min(1, (v[2] - z0) / 2.0)), v[1] * (1 + (wk - 1) * min(1, (v[2] - z0) / 2.0)), z0 + (v[2] - z0) * k])
            return v
        T.wv = [sq(v) for v in T.wv]
        T.leaves = [tuple([sq(c) for c in q[:4]] + [q[4]]) for q in T.leaves]
    ph = rng.uniform(0, 6.28, 6); fr = rng.integers(2, 6, 6)

    def outside(c, margin=1.0):
        a = math.atan2(c[1], c[0]); el = math.atan2(c[2] - cz, math.hypot(c[0], c[1]))
        lump = 1 + lobes * (math.sin(fr[0] * a + ph[0]) * 0.5 + math.sin(fr[1] * a + ph[1] + 2 * el) * 0.3 + math.sin(fr[2] * el + ph[2]) * 0.2)
        dz = (c[2] - cz) / rz
        if flat_bottom and dz < 0: dz *= 1.6
        return math.sqrt((c[0] / rx) ** 2 + (c[1] / rx) ** 2 + dz * dz) > lump * margin
    keep, kept_sh = [], []
    sh = getattr(T, "lshade", None) or [1.0] * len(T.leaves)
    for q, f in zip(T.leaves, sh):
        if not outside((q[0] + q[1] + q[2] + q[3]) * 0.25): keep.append(q); kept_sh.append(f)
    T.leaves = keep; T.lshade = kept_sh
    # bare twigs beyond the cut crown go too (open tube ends inside the leaves: never seen)
    out = [outside(v, 0.97) and math.hypot(v[0], v[1]) > 0.6 for v in T.wv]
    T.wf = [f for f in T.wf if not (out[f[0]] or out[f[1]] or out[f[2]])]
    return T


def grove(seed, poplars):
    """a strip of forest edge, 24 m wide: tall crowns of mixed height behind, a middle row, dense bushes in front"""
    rng = np.random.default_rng(seed)
    parts = []
    for k in range(4):
        x = -9 + 6 * k + rng.uniform(-1.2, 1.2)
        if poplars and k in (1, 3):
            t = poplar(seed + 11 * k)[0]; s = rng.uniform(1.35, 1.5)
            G.transform(t, scale=(s * 0.9, s * 0.9, s), offset=(x, 3.0, 0))
        else:
            t = broadleaf(seed + 7 * k, 1.1)[0]; s = rng.uniform(1.25, 1.95)
            G.transform(t, M=G.rz(rng.uniform(0, 6.28)), scale=(s, s, s), offset=(x, 3.0, 0))
        parts.append((t, 0.80))
    for k in range(3):
        x = -6 + 6 * k + rng.uniform(-1.5, 1.5)
        t = broadleaf(seed + 31 * k, 0.9)[0]; s = rng.uniform(1.0, 1.25)
        G.transform(t, M=G.rz(rng.uniform(0, 6.28)), scale=(s, s, s), offset=(x, 0.0, 0)); parts.append((t, 0.92))
    for k in range(16):
        x = -11.8 + 1.6 * k + rng.uniform(-0.6, 0.6)
        t = bush(seed + 53 * k, rng.uniform(1.3, 2.2))
        G.transform(t, M=G.rz(rng.uniform(0, 6.28)), offset=(x, -2.0 + rng.uniform(-0.5, 0.5), 0)); parts.append((t, 1.0))
    for t, f in parts: t.lshade = [f] * len(t.leaves)
    T = merge([p[0] for p in parts])
    return T, {0: "lime"}, "oak"


SPECIES = {
    "spruce": lambda: spruce(5),
    "broadleaf": lambda: broadleaf(21),
    "pine": lambda: stone_pine(8),
    "palm": lambda: palm(3),
    "oak": lambda: oak(14),
    "poplar": lambda: poplar(9),
    "grove": lambda: grove(40, False),
    "grove2": lambda: grove(77, True),
    # second / third shapes of the common species (EnvTex.Card.Spruce2 ...): other seeds and a little other build, so
    # neighbouring trees (and the crossed cards of one tree) never repeat one silhouette
    "spruce2": lambda: spruce(17, k=0.9, lv=0.1, ch=190),    # younger: denser, slimmer
    "spruce3": lambda: spruce(29, k=1.08, lv=0.24, ch=150),  # older: ragged, gappy tiers
    "broadleaf2": lambda: broadleaf(33, k=1.08, rxk=0.40, lobes=0.2),
    "broadleaf3": lambda: broadleaf(47, k=0.95, rxk=0.33, lobes=0.13),
    "oak2": lambda: oak(31),
    "pine2": lambda: stone_pine(31, lean=-2.5, spread=1.1),
    "palm2": lambda: palm(11),
    "poplar2": lambda: poplar(23),
}
CROWN_W = {"spruce": 0.95, "broadleaf": 0.86, "pine": 0.94, "palm": 0.95, "oak": 0.94, "poplar": 0.56, "grove": 1.0, "grove2": 1.0}
BASE = {"spruce2": "spruce", "spruce3": "spruce", "broadleaf2": "broadleaf", "broadleaf3": "broadleaf", "oak2": "oak",
        "pine2": "pine", "palm2": "palm", "poplar2": "poplar"}
for _v, _b in BASE.items(): BOX[_v] = BOX[_b]; CROWN_W[_v] = CROWN_W[_b]


# ------------------------------------------------------------------------------------------------ blender scene
def img(name):
    p = os.path.join(TEX, name + ".png")
    im = bpy.data.images.load(p, check_existing=True)
    return im


def leaf_material(texname):
    m = bpy.data.materials.new("leaf_" + texname); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; Lk = nt.links
    for n in list(N): N.remove(n)
    out = N.new("ShaderNodeOutputMaterial")
    tx = N.new("ShaderNodeTexImage"); tx.image = img(texname); tx.interpolation = "Linear"
    attr = N.new("ShaderNodeVertexColor"); attr.layer_name = "tint"
    mul = N.new("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"; mul.inputs["Factor"].default_value = 1.0
    Lk.new(tx.outputs["Color"], mul.inputs[6]); Lk.new(attr.outputs["Color"], mul.inputs[7])
    dif = N.new("ShaderNodeBsdfDiffuse"); tr = N.new("ShaderNodeBsdfTranslucent")
    Lk.new(mul.outputs[2], dif.inputs["Color"])
    gain = N.new("ShaderNodeMix"); gain.data_type = "RGBA"; gain.blend_type = "MULTIPLY"; gain.inputs["Factor"].default_value = 1.0
    gain.inputs[7].default_value = (0.75, 0.85, 0.45, 1)  # light through a leaf: yellower
    Lk.new(mul.outputs[2], gain.inputs[6]); Lk.new(gain.outputs[2], tr.inputs["Color"])
    mix = N.new("ShaderNodeMixShader"); mix.inputs["Fac"].default_value = 0.3
    Lk.new(dif.outputs[0], mix.inputs[1]); Lk.new(tr.outputs[0], mix.inputs[2])
    tp = N.new("ShaderNodeBsdfTransparent"); cut = N.new("ShaderNodeMixShader")
    Lk.new(tx.outputs["Alpha"], cut.inputs["Fac"]); Lk.new(tp.outputs[0], cut.inputs[1]); Lk.new(mix.outputs[0], cut.inputs[2])
    Lk.new(cut.outputs[0], out.inputs["Surface"])
    return m


def bark_material(texname):
    m = bpy.data.materials.new("bark_" + texname); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; Lk = nt.links
    for n in list(N): N.remove(n)
    out = N.new("ShaderNodeOutputMaterial")
    if texname == "palm":
        # palm trunk: grey-brown with dark leaf-scar rings (the uv's v runs up the trunk, 0.5 per ring)
        tc = N.new("ShaderNodeTexCoord"); sep = N.new("ShaderNodeSeparateXYZ")
        Lk.new(tc.outputs["UV"], sep.inputs[0])
        wave = N.new("ShaderNodeMath"); wave.operation = "SINE"
        mulv = N.new("ShaderNodeMath"); mulv.operation = "MULTIPLY"; mulv.inputs[1].default_value = 2 * math.pi * 2.0
        Lk.new(sep.outputs["Y"], mulv.inputs[0]); Lk.new(mulv.outputs[0], wave.inputs[0])
        ramp = N.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = (0.20, 0.17, 0.13, 1); ramp.color_ramp.elements[1].color = (0.36, 0.31, 0.24, 1)
        Lk.new(wave.outputs[0], ramp.inputs[0])
        noise = N.new("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 30
        mx = N.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs["Factor"].default_value = 0.8
        Lk.new(ramp.outputs[0], mx.inputs[6]); Lk.new(noise.outputs["Color"], mx.inputs[7])
        dif = N.new("ShaderNodeBsdfDiffuse"); Lk.new(mx.outputs[2], dif.inputs["Color"])
    else:
        tx = N.new("ShaderNodeTexImage"); tx.image = img("bark_" + texname)
        dif = N.new("ShaderNodeBsdfDiffuse"); Lk.new(tx.outputs["Color"], dif.inputs["Color"])
    Lk.new(dif.outputs[0], out.inputs["Surface"])
    return m


def build(T, leafmap, barkname, rng):
    objs = []
    if T.wv:
        me = bpy.data.meshes.new("wood")
        me.from_pydata([tuple(v) for v in T.wv], [], T.wf)
        uvl = me.uv_layers.new(name="UVMap")
        uvs = np.array(T.wuv, np.float32)
        loops = np.zeros(len(me.loops) * 1, np.int32); me.loops.foreach_get("vertex_index", loops)
        uvl.data.foreach_set("uv", uvs[loops].ravel())
        me.shade_smooth() if hasattr(me, "shade_smooth") else None
        ob = bpy.data.objects.new("wood", me); bpy.context.scene.collection.objects.link(ob)
        ob.data.materials.append(bark_material(barkname)); objs.append(ob)
    by = {}
    shades = getattr(T, "lshade", None) or [1.0] * len(T.leaves)
    for q, f in zip(T.leaves, shades):
        k = q[4] if not isinstance(q[4], tuple) else 0
        by.setdefault(k, []).append((q, f))
    for k, qs in by.items():
        verts, faces, uvs, cols = [], [], [], []
        for q, f in qs:
            o = len(verts); verts += [tuple(c) for c in q[:4]]; faces.append((o, o + 1, o + 2, o + 3))
            if isinstance(q[4], tuple): uvs += [q[4][1], q[4][2], q[4][3], q[4][4]]
            else: uvs += [(0, 0), (1, 0), (1, 1), (0, 1)]
            # per-leaf-spray shade and hue: some sprays lighter, some olive or blue-green (no flat single colour)
            sh = rng.uniform(0.78, 1.12) * f; hu = rng.uniform(-1, 1)
            c = (sh * (1 + 0.10 * hu), sh * (1 + 0.02 * hu), sh * (1 - 0.14 * hu), 1.0)
            cols += [c] * 4
        me = bpy.data.meshes.new("leaves%d" % k)
        me.from_pydata(verts, [], faces)
        uvl = me.uv_layers.new(name="UVMap")
        uvl.data.foreach_set("uv", np.array(uvs, np.float32).ravel())
        ca = me.color_attributes.new("tint", "FLOAT_COLOR", "CORNER")
        ca.data.foreach_set("color", np.array(cols, np.float32).ravel())
        ob = bpy.data.objects.new("leaves%d" % k, me); bpy.context.scene.collection.objects.link(ob)
        ob.data.materials.append(leaf_material(leafmap[k])); objs.append(ob)
    return objs


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"; sc.cycles.samples = SAMPLES; sc.cycles.use_denoising = False
    sc.cycles.use_adaptive_sampling = True; sc.cycles.adaptive_threshold = 0.02
    sc.cycles.max_bounces = 6; sc.cycles.diffuse_bounces = 3; sc.cycles.transparent_max_bounces = 96
    sc.cycles.transmission_bounces = 3
    sc.cycles.pixel_filter_type = "BLACKMAN_HARRIS"; sc.cycles.filter_width = 1.2
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"; sc.view_settings.look = "None"; sc.view_settings.exposure = 0.0
    sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGBA"; sc.render.image_settings.color_depth = "8"
    w = bpy.data.worlds.new("sky"); sc.world = w; w.use_nodes = True
    N = w.node_tree.nodes; Lk = w.node_tree.links
    for n in list(N): N.remove(n)
    out = N.new("ShaderNodeOutputWorld"); bg = N.new("ShaderNodeBackground"); bg.inputs["Strength"].default_value = 0.85
    tc = N.new("ShaderNodeTexCoord"); sep = N.new("ShaderNodeSeparateXYZ"); Lk.new(tc.outputs["Generated"], sep.inputs[0])
    mr = N.new("ShaderNodeMapRange"); mr.inputs["From Min"].default_value = -1; mr.inputs["From Max"].default_value = 1
    Lk.new(sep.outputs["Z"], mr.inputs["Value"])
    ramp = N.new("ShaderNodeValToRGB"); cr = ramp.color_ramp
    cr.elements[0].position = 0.35; cr.elements[0].color = (0.10, 0.09, 0.06, 1)  # ground bounce
    cr.elements[1].position = 1.0; cr.elements[1].color = (0.42, 0.52, 0.75, 1)   # zenith
    e = cr.elements.new(0.52); e.color = (0.62, 0.66, 0.70, 1)                   # horizon haze
    Lk.new(mr.outputs[0], ramp.inputs[0]); Lk.new(ramp.outputs[0], bg.inputs["Color"]); Lk.new(bg.outputs[0], out.inputs["Surface"])
    sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 3.2; sun.angle = math.radians(3); sun.color = (1.0, 0.96, 0.9)
    so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)
    L = Vector((-0.3, -0.55, 1.15)).normalized()  # towards the sun: above, a little left, on the viewer's side
    so.rotation_euler = L.to_track_quat("Z", "Y").to_euler()
    cam = bpy.data.cameras.new("cam"); cam.type = "ORTHO"
    co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); sc.camera = co
    co.rotation_euler = (math.pi / 2, 0, 0)
    return sc, co


def fit(T, name):
    """scale the tree into its card box: height to 0.985 h, crown width to its share of w (centred on the trunk foot)"""
    w, h = BOX[name]
    lo, hi = G.bounds(T)
    H = hi[2] - max(0.0, lo[2])
    s = 0.985 * h / H
    # widest reach left / right of the trunk, seen from the camera (x), after the height scale
    half = max(abs(lo[0]), abs(hi[0])) * s
    sx = min(1.25, (CROWN_W[name] * w * 0.5) / max(half, 1e-3)) * s
    if name.startswith("grove"): sx = (0.5 * w * 0.98) / max(abs(lo[0]), abs(hi[0]))
    G.transform(T, scale=(sx, sx, s))
    return T


def render(name):
    sc, cam = setup_scene()
    T, leafmap, barkname = SPECIES[name]()
    T = fit(T, name)
    rng = np.random.default_rng(hash(name) & 0xffff)
    build(T, leafmap, barkname, rng)
    w, h = BOX[name]
    if h >= w: rx, ry = max(16, round(PX * w / h)), PX
    else: rx, ry = PX, max(16, round(PX * h / w))
    sc.render.resolution_x, sc.render.resolution_y = rx, ry; sc.render.resolution_percentage = 100
    cam.data.ortho_scale = max(w, h)
    cam.location = (0, -60, h / 2)
    cam.data.clip_start = 1; cam.data.clip_end = 200
    sc.render.filepath = os.path.join(OUT, name + ".png")
    nl = len(T.leaves); nw = len(T.wf)
    print("render", name, "leaf quads", nl, "wood tris", nw, "px", rx, ry, flush=True)
    bpy.ops.render.render(write_still=True)


for name in (ONLY or list(SPECIES)):
    render(name)
