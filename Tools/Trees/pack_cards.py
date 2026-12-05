"""pack_cards.py - fits the rendered cards (render_cards.py) into the card trees' atlas, the game's file:

    python3 -I Tools/Trees/pack_cards.py <rendered dir> <old_means.txt> <out .bytes> [preview.png]

The atlas is EnvTex.Foliage's: 2048 x 2048, 4 x 4 cells of 512, slot of each card as EnvTex.SlotOf (texture rows
counted from the bottom: slots 0-3 the bottom row). The second / third shapes of a species (spruce2 ...) are matched
to the species' painted colour too. Each render (its card box w x h) is squashed to its square cell
with premultiplied filtering. Colour: the leaves' mean (texels with alpha >= 0.5 and g >= 1.2 r, linear, as
EnvTex computes CardLeaf) is matched per channel to the painted card's (old_means.txt: "<Card> r g b" lines), so every
circuit's tint (leaf colour / CardLeaf, clamped) gives the same tree colours as before; wood keeps its own colour
(only its brightness follows). Output: "F2TC" + uint32 length + JPEG (colour, q 92) + uint32 length + PNG (alpha),
the same layout as Models/atlas.bytes; EnvTex.LoadCards decodes it.
"""
import io, struct, sys
import numpy as np
from PIL import Image

SRC, MEANS, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
PREVIEW = sys.argv[4] if len(sys.argv) > 4 else None
AW, AH, CN = 2048, 2048, 512
CARDS = ["spruce", "broadleaf", "pine", "palm", "oak", "poplar", "grove", "grove2",                 # EnvTex.Card order
         "spruce2", "broadleaf2", "pine2", "palm2", "spruce3", "broadleaf3", "oak2", "poplar2"]
SLOT = [4, 5, 6, 7, 2, 3, 0, 1, 8, 9, 10, 11, 12, 13, 14, 15]                                     # EnvTex.SlotOf
NAMES = ["Spruce", "Broadleaf", "Pine", "Palm", "Oak", "Poplar", "Grove", "Grove2",                  # old_means.txt key
         "Spruce", "Broadleaf", "Pine", "Palm", "Spruce", "Broadleaf", "Oak", "Poplar"]

old = {}
for ln in open(MEANS):
    p = ln.split()
    if len(p) == 4: old[p[0]] = np.array([float(x) for x in p[1:]])


def to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def to_srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


atlas = np.zeros((AH, AW, 4))  # straight linear colour + alpha, row 0 = top of the image
for k, name in enumerate(CARDS):
    im = np.asarray(Image.open(f"{SRC}/{name}.png").convert("RGBA"), np.float64) / 255.0
    a = im[..., 3]; lin = to_lin(im[..., :3]) * a[..., None]  # premultiplied
    chans = [Image.fromarray(lin[..., c].astype(np.float32), "F").resize((CN, CN), Image.LANCZOS) for c in range(3)]
    al = np.clip(np.asarray(Image.fromarray(a.astype(np.float32), "F").resize((CN, CN), Image.LANCZOS)), 0, 1)
    pm = np.stack([np.asarray(c) for c in chans], -1)
    col = np.where(al[..., None] > 1e-3, pm / np.maximum(al[..., None], 1e-3), 0.0)
    col = np.clip(col, 0, 1)
    leaf = (al >= 0.5) & (col[..., 1] >= col[..., 0] * 1.2)
    mean = col[leaf].mean(0)
    tgt = old.get(NAMES[k], mean)
    kc = tgt / np.maximum(mean, 1e-5)                                   # per channel, for the leaves
    kl = (tgt @ [0.3, 0.59, 0.11]) / max(mean @ [0.3, 0.59, 0.11], 1e-5)  # brightness only, for the wood
    ratio = col[..., 1] / np.maximum(col[..., 0], 1e-4)
    wl = np.clip((ratio - 1.02) / 0.2, 0, 1)[..., None]                  # 0 wood .. 1 leaf
    kw = kl * np.array([0.6, 0.58, 0.5])  # wood: darker and warmer than the sky-lit render (limbs in a crown's shade)
    col = col * (wl * kc + (1 - wl) * kw)
    print(f"{name:9s} leaf mean {mean.round(4)} -> {tgt.round(4)}  k {kc.round(2)}  cover {(al >= 0.5).mean():.3f}")
    s = SLOT[k]; x0 = (s % 4) * CN; y0 = AH - (s // 4) * CN - CN
    atlas[y0:y0 + CN, x0:x0 + CN, :3] = col; atlas[y0:y0 + CN, x0:x0 + CN, 3] = al

rgb8 = (to_srgb(atlas[..., :3]) * 255 + 0.5).astype(np.uint8)
a8 = (np.clip(atlas[..., 3], 0, 1) * 255 + 0.5).astype(np.uint8)
jb = io.BytesIO(); Image.fromarray(rgb8, "RGB").save(jb, "JPEG", quality=92, subsampling=0, optimize=True)
pb = io.BytesIO(); Image.fromarray(a8, "L").save(pb, "PNG", optimize=True)
with open(OUT, "wb") as f:
    f.write(b"F2TC"); f.write(struct.pack("<I", jb.tell())); f.write(jb.getvalue()); f.write(struct.pack("<I", pb.tell())); f.write(pb.getvalue())
print("wrote", OUT, "jpeg", jb.tell(), "png", pb.tell())
if PREVIEW:
    bg = np.zeros((AH, AW, 3)); bg[:] = (190 / 255, 208 / 255, 232 / 255)
    al = atlas[..., 3:4]
    out = to_srgb(atlas[..., :3]) * al + bg * (1 - al)
    Image.fromarray((out * 255).astype(np.uint8)).resize((AW // 2, AH // 2), Image.LANCZOS).save(PREVIEW)
