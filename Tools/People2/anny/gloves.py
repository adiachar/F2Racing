# gloves.py — the driver's gloves (driver_new.py, ANNY), Adi: "I should not see any finger nails", and more detail close up.
# The source gloves (driver_anny.glb) are team red on the back with a black palm, and the black ran over the top of every
# fingertip: from the front a black cap on each finger read as painted nails. Here, in the glove tile of the atlas:
#  * nails: the black grip is kept only where the glove faces against the red cloth round it (the palm and the finger
#    pads); the fingertips' tops and ends and the finger sides take the red, so the colours meet in a clean line along
#    the finger sides like the outseam of a real racing glove (decided per vertex, smoothed, drawn back per texel);
#  * detail normals (the hero's _NrmTex layer, read only by People2Hero: no new texture, no cost): a raised welt with a
#    topstitch along that seam (fingers, thumb, the palm's edge), a silicone grip of small raised dots over the palm,
#    and their grooves darkened a little in the cavity channel.
# Decided on the glove's own surface (positions + normals, rasterised through its uvs), so it follows the seams
# across the uv islands. LOD 1-3 use the same tile: no nails at any distance.
import numpy as np, cv2
from scipy.spatial import cKDTree


def fix(A, gp, verbose=True):
    import driver_new as dn
    tx, ty, tw, th, *_ = A.tiles['gloves']
    uvt = A.map('gloves', gp.uv)[gp.I]
    v, cov = dn.raster_attr(A, uvt, np.concatenate([gp.P[gp.I], gp.N[gp.I]], axis=2).astype(np.float32))
    P = v[ty:ty + th, tx:tx + tw, :3].astype(np.float64); N = v[ty:ty + th, tx:tx + tw, 3:6].astype(np.float64)
    N /= np.linalg.norm(N, axis=2, keepdims=True) + 1e-9
    C = cov[ty:ty + th, tx:tx + tw]
    rgb = A.rgb[ty:ty + th, tx:tx + tw]
    tint, _ = dn.team_masks(rgb)
    lum = rgb.mean(-1)
    red = C & (tint > 0.5); dark = C & (tint < 0.3) & (lum < 0.3)
    if not red.any() or not dark.any(): return
    # ---- nails, per vertex (per texel the source's own ragged red / black edges made speckles): per hand the back's way
    # D (the red cloth's mean normal against the black's); a dark vertex facing against D is palm (the grip stays),
    # facing with it or across it (a fingertip's top, a finger's side, the thumb's back) it turns red; smoothed over 2 mm
    # and drawn back per texel, so the grip's edge is a clean line along the finger sides, the ragged source edge gone
    auv = A.map('gloves', gp.uv) * np.array([A.w, A.h]) - 0.5
    vrgb = cv2.remap(A.rgb, auv[:, 0].astype(np.float32).reshape(-1, 1), auv[:, 1].astype(np.float32).reshape(-1, 1), cv2.INTER_NEAREST).reshape(-1, 3)
    vt, _ = dn.team_masks(vrgb.reshape(-1, 1, 3)); vt = vt.reshape(-1); vl = vrgb.mean(-1)
    vred = vt > 0.5; vdark = (vt < 0.3) & (vl < 0.3)
    PV = gp.P.astype(np.float64); NV = gp.N.astype(np.float64); NV /= np.linalg.norm(NV, axis=1, keepdims=True) + 1e-9
    pal = np.zeros(len(PV))
    for side in (PV[:, 0] > 0, PV[:, 0] <= 0):   # (each hand: its back's way, from the red back against the black palm)
        if not (vred & side).any() or not (vdark & side).any(): continue
        D = NV[vred & side].mean(0) - NV[vdark & side].mean(0); D /= np.linalg.norm(D) + 1e-9
        k = vdark & side
        pal[k] = 1.0 - dn.smooth(NV[k] @ D, -0.40, -0.10)   # (facing the palm's way: grip; the tops, the sides: red)
    use = vred | vdark; tu = cKDTree(PV[use]); iu = np.nonzero(use)[0]; ps = pal.copy()
    for k in iu:
        j = iu[tu.query_ball_point(PV[k], 0.004)]
        w = np.exp(-(np.linalg.norm(PV[j] - PV[k], axis=1) / 0.002) ** 2); ps[k] = (pal[j] * w).sum() / w.sum()
    pr, _ = dn.raster_attr(A, uvt, ps[gp.I][..., None].astype(np.float32))
    m = np.clip((pr[ty:ty + th, tx:tx + tw, 0] - 0.35) / 0.3, 0, 1); m = m * m * (3 - 2 * m)   # (1 = grip)
    rmed = np.median(rgb[red], axis=0); dmed3 = np.median(rgb[dark], axis=0)
    rl = max(float(np.median(lum[red])), 0.02); dl = max(float(np.median(lum[dark])), 0.02)
    # (a texel keeps its own colour on its own side; across, it takes the other side's median with its own shading)
    sr = np.clip(lum / rl, 0.8, 1.2)[..., None]; sd = np.clip(lum / dl, 0.8, 1.2)[..., None]
    # (the source's anti-aliased mixes along its old edges too, or they stay as a dark outline of the old nail; not the
    #  cuff's crest)
    other = (lum > 0.35) & (tint < 0.5)
    to_red = C & ~other & ~(tint > 0.5); to_dark = C & ~other & ~dark
    m3 = m[..., None]
    wr = ((1 - m) * (m < 0.5) * to_red)[..., None]; wd = (m * (m >= 0.5) * to_dark)[..., None]
    out = rgb * (1 - wr) + rmed[None, None] * sd * wr
    out = out * (1 - wd) + dmed3[None, None] * sr * wd
    # (the texels round the uv islands keep the source's black background: at an island's edge the filtering mixed it
    #  in, an outline that showed once the black tips were red: the nearest covered colour runs on into them instead)
    rgb = bleed(out, C); A.rgb[ty:ty + th, tx:tx + tw] = rgb
    if verbose: print('  gloves: grip only on the palm side (no nails): %d texels -> grip, %d -> red' % (int((wd[..., 0] > 0.5).sum()), int((wr[..., 0] > 0.5).sum())))
    # ---- detail normals: signed distance (mm) to the red / grip seam, in 3D
    tint2, _ = dn.team_masks(rgb)
    red2 = C & (tint2 > 0.5); grip = C & (tint2 < 0.5) & (rgb.mean(-1) < 0.3)   # (not the cuff's crest: neither side)
    s = np.zeros((th, tw))
    if red2.any() and grip.any():
        tg, tr2 = cKDTree(P[grip]), cKDTree(P[red2])
        s[red2] = tg.query(P[red2])[0] * 1000.0; s[grip] = -tr2.query(P[grip])[0] * 1000.0
    s[~C | ~(red2 | grip)] = 50.0
    def g(x, c, w): return np.exp(-((x - c) / w) ** 2)
    welt = 0.6 * g(s, 0.0, 1.4)                               # (a rolled seam, ~3 mm wide)
    stitch = 0.35 * g(s, 2.6, 0.55) * (s > 0)                 # (the topstitch 2.6 mm in on the red)
    # the grip: raised dots on a hex grid in the tile's texels (~4.5 mm apart), only well inside the palm
    yy, xx = np.mgrid[0:th, 0:tw].astype(np.float64)
    texmm = texel_mm(P, C)
    pitch = 4.5 / texmm
    a = xx / pitch; b = yy / (pitch * 0.866)
    row = np.floor(b + 0.5); a2 = a - 0.5 * (row % 2)
    dx = (a2 - np.round(a2)) * pitch; dy = (b - row) * pitch * 0.866
    r = np.hypot(dx, dy) * texmm
    dots = 0.45 * np.clip(1 - (r / 1.1) ** 2, 0, 1) ** 0.5 * dn.smooth(-s, 4.0, 6.0)
    H = welt - stitch + dots
    H[~C] = 0
    # (tangent space, Unity: u right, v up = -row; heights in mm over the texel's size)
    k = 1.0 / texmm
    hx = cv2.Sobel(H.astype(np.float32), cv2.CV_32F, 1, 0, ksize=3) / 8.0 * k
    hy = cv2.Sobel(H.astype(np.float32), cv2.CV_32F, 0, 1, ksize=3) / 8.0 * k
    n = np.dstack([-hx, hy, np.ones_like(hx)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
    cavity = 1.0 - 0.35 * np.clip(stitch / 0.35, 0, 1) - 0.12 * np.clip(g(s, 0.0, 0.5), 0, 1)
    if A.nrm is None:
        A.nrm = np.zeros((A.h, A.w, 3), np.float32); A.nrm[...] = (0.5, 0.5, 1.0)
    out = np.dstack([n[..., 0] * 0.5 + 0.5, n[..., 1] * 0.5 + 0.5, cavity]).astype(np.float32)
    old = A.nrm[ty:ty + th, tx:tx + tw]
    old[C] = out[C]
    A.nrm[ty:ty + th, tx:tx + tw] = bleed(old, C)   # (the texels no face covers: so the mips do not pull flat normals in)
    if verbose: print('  gloves: seam welts + topstitch, palm grip dots (%.2f mm a texel)' % texmm)


def bleed(img, C):
    """img (h, w, k) with the texels outside C replaced by their nearest texel inside C"""
    if C.all() or not C.any(): return img
    idx = cv2.distanceTransformWithLabels((~C).astype(np.uint8), cv2.DIST_L2, 5, labelType=cv2.DIST_LABEL_PIXEL)[1]
    ys, xs = np.nonzero(C); lut = np.zeros(idx.max() + 1, int); lut[idx[C]] = np.arange(len(ys))
    j = lut[idx]; out = img.copy(); fill = img[ys[j], xs[j]]; out[~C] = fill[~C]
    return out


def texel_mm(P, C):
    """the tile's mean texel size on the glove (mm): neighbouring covered texels' 3D distance"""
    d = []
    for ax in (0, 1):
        a = P[:-1, :] if ax == 0 else P[:, :-1]; b = P[1:, :] if ax == 0 else P[:, 1:]
        m = (C[:-1, :] & C[1:, :]) if ax == 0 else (C[:, :-1] & C[:, 1:])
        dd = np.linalg.norm(a[m] - b[m], axis=1); d.append(dd[dd < 0.005])
    d = np.concatenate(d)
    return float(np.median(d)) * 1000.0 if len(d) else 0.7
