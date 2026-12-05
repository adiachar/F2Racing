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
    # (Adi: "i can see finger nail detail in the fingers in that red part": the glove's mesh keeps the hand's nail plates,
    #  a flat facet with sharp edges on top of each fingertip; the tips' shape smoothed first, everything below on it)
    tz = tip_zone(gp, verbose)
    smooth_tips(gp, tz, verbose)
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
    # (Adi: "I don't want finger nails to be visible there": the fingertips' last ~14 mm red all round, the grip on a
    #  finger pad stops short of its tip, so no black shows round a tip's end from any side, even under the curled
    #  fingers)
    pal *= tz
    use = vred | vdark; tu = cKDTree(PV[use]); iu = np.nonzero(use)[0]; ps = pal.copy()
    for k in iu:
        j = iu[tu.query_ball_point(PV[k], 0.004)]
        w = np.exp(-(np.linalg.norm(PV[j] - PV[k], axis=1) / 0.002) ** 2); ps[k] = (pal[j] * w).sum() / w.sum()
    pr, _ = dn.raster_attr(A, uvt, ps[gp.I][..., None].astype(np.float32))
    m = np.clip((pr[ty:ty + th, tx:tx + tw, 0] - 0.35) / 0.3, 0, 1); m = m * m * (3 - 2 * m)   # (1 = grip)
    rmed = np.median(rgb[red], axis=0); dmed3 = np.median(rgb[dark], axis=0)
    rl = max(float(np.median(lum[red])), 0.02)
    # each covered texel takes one of four looks, none of the source's own mixes (its anti-aliased black-to-red edges, the
    # rims its bake darkened with the black background round every uv island, pink specks where a rim met the piping):
    # once the tips were red, each of those read as a thin grey or dark line on the red, and the bleed into the gutters
    # below (and the mips) drew it wider
    #  * the cuff's crest: its own colours
    #  * the white piping: only pieces big enough to be a stripe (with their own anti-aliased edge)
    #  * the red: the source's own red texel well inside an island (its shading, the seams painted on it), else the median
    #  * the grip: the source's own dark texel, else the median black with the texel's own shading
    other = (lum > 0.35) & (tint < 0.5)
    _, acc0 = dn.team_masks(rgb)
    wh = C & (tint > 0.5) & (acc0 > 0.5)
    n_, lab, st, _ = cv2.connectedComponentsWithStats(wh.astype(np.uint8), connectivity=8)
    pipe = np.isin(lab, 1 + np.nonzero(st[1:, 4] >= 40)[0])
    pipe = cv2.dilate(pipe.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool) & C & ~dark
    dC = cv2.distanceTransform(C.astype(np.uint8), cv2.DIST_L2, 5)
    rs = C & (m < 0.5) & ~other & ~pipe; gs = C & (m >= 0.5) & ~other
    keep_r = rs & red & (acc0 < 0.5) & (dC > 2.5) & (lum > 0.6 * rl)
    out = rgb.copy()
    out[rs & ~keep_r] = rmed
    sr = np.clip(lum / rl, 0.8, 1.2)[..., None]
    fill_d = np.broadcast_to(dmed3, rgb.shape) * sr
    out[gs & ~dark] = fill_d[gs & ~dark]
    wr = rs & ~(red & (acc0 < 0.5)); wd = gs & ~dark   # (for the log: texels that changed side)
    # (the texels round the uv islands keep the source's black background: at an island's edge the filtering mixed it
    #  in, an outline that showed once the black tips were red: the nearest covered colour runs on into them instead)
    rgb = bleed(out, C); A.rgb[ty:ty + th, tx:tx + tw] = rgb
    if verbose: print('  gloves: grip only on the palm side (no nails): %d texels -> grip, %d -> red, %d red texels evened, piping %d' % (int(wd.sum()), int(wr.sum()), int((rs & ~keep_r).sum()), int(pipe.sum())))
    # ---- detail normals: signed distance (mm) to the red / grip seam, in 3D
    tint2, _ = dn.team_masks(rgb)
    red2 = C & (tint2 > 0.5); grip = C & (tint2 < 0.5) & (rgb.mean(-1) < 0.3)   # (not the cuff's crest: neither side)
    s = np.zeros((th, tw))
    if red2.any() and grip.any():
        tg, tr2 = cKDTree(P[grip]), cKDTree(P[red2])
        s[red2] = tg.query(P[red2])[0] * 1000.0; s[grip] = -tr2.query(P[grip])[0] * 1000.0
    s[~C | ~(red2 | grip)] = 50.0
    # (the red's last ~1.5 mm before the grip a shade darker, the seam's own shadow)
    dk = red2 & (s < 1.6)
    if dk.any():
        rgb = rgb.copy(); rgb[dk] *= (0.8 + 0.2 * np.clip((s[dk] - 0.3) / 1.3, 0, 1))[:, None]
        rgb = bleed(rgb, C); A.rgb[ty:ty + th, tx:tx + tw] = rgb
    # (the black's first 3 texels at the red: tinted, a near-black team colour (driver_new tints them after its team
    #  masks, Atlas.finish lets their detail grey go that dark): the filtering then mixes the red with a tinted
    #  near-black; with the untinted black their half-tinted mix came out a pale grey line round the grip, the grey
    #  under a tinted texel being light)
    dR = cv2.distanceTransform((~red2).astype(np.uint8), cv2.DIST_L2, 5)
    band = grip & (dR <= 3.0)
    A.glove_band = band
    if getattr(A, 'detlo', None) is None: A.detlo = np.full((A.h, A.w), 0.35, np.float32)
    A.detlo[ty:ty + th, tx:tx + tw][band] = 0.004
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


def tip_zone(gp, verbose=True, R=0.015, RT=0.040, soft=0.004):
    """per vertex: 0 on a fingertip's last R (the thumb's last RT; geodesic, m), 1 from R + soft on. The tips: on each
    hand (the welded mesh's connected pieces), the points farther from the cuff's opening (its open edge) than all the
    surface within 30 mm round them, geodesic: a finger's end, not a bump or a fold. The thumb: the tip farthest from
    the others. (Its pad turns sideways from the palm, so the palm's way put the grip on the thumb's top behind its
    tip, a patch that read as a nail from the front: its last 40 mm are red all round)"""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import dijkstra, connected_components
    PV = gp.P.astype(np.float64)
    key = np.round(PV / 1e-5).astype(np.int64)
    _, wid, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inv = inv.reshape(-1); PW = PV[wid]; nW = len(PW)
    t = inv[np.asarray(gp.I).reshape(-1, 3)]
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]); e = e[e[:, 0] != e[:, 1]]
    w = np.linalg.norm(PW[e[:, 0]] - PW[e[:, 1]], axis=1)
    G = coo_matrix((w, (e[:, 0], e[:, 1])), shape=(nW, nW)).tocsr(); G = G.maximum(G.T)
    es = np.sort(e, axis=1); u, c = np.unique(es, axis=0, return_counts=True); edge = np.unique(u[c == 1])
    nc, lab = connected_components(G, directed=False)
    tips = []
    for h in range(nc):
        sel = lab == h; src = np.intersect1d(edge, np.nonzero(sel)[0])
        if sel.sum() < 100 or not len(src): continue
        dw = dijkstra(G, indices=src, min_only=True)
        keep = [k for k in np.nonzero(sel & (dw > 0.4 * dw[sel].max()))[0]
                if dw[k] >= dw[np.isfinite(dijkstra(G, indices=int(k), limit=0.03))].max() - 1e-9]
        th_ = None
        if len(keep) >= 3:
            Q = PW[keep]; dd = np.linalg.norm(Q[:, None] - Q[None], axis=2); dd[np.arange(len(keep)), np.arange(len(keep))] = 9
            th_ = keep[int(np.argmax(dd.min(1)))]
        tips += [(k, RT if k == th_ else R) for k in keep]
        if verbose: print('  gloves: %d fingertips on a hand (%s mm from the cuff), their last %.0f mm red all round (the thumb\'s %.0f mm)' % (len(keep), ', '.join('%.0f' % (dw[k] * 1000) for k in keep), R * 1000, RT * 1000))
    z = np.ones(nW)
    for r in sorted(set(r for _, r in tips)):
        ix = np.array([k for k, r_ in tips if r_ == r])
        dt = dijkstra(G, indices=ix, min_only=True, limit=r + soft + 0.002)
        zr = np.clip((dt - r) / soft, 0, 1); zr[~np.isfinite(dt)] = 1.0; z = np.minimum(z, zr)
    return z[inv]


def smooth_tips(gp, tz, verbose=True, it=24):
    """the fingertips' shape (gp.P, gp.N in place) smoothed where tz < 1 (fully at 0): Taubin smoothing over the welded
    mesh (no shrinking), the normals there from the smoothed faces; the vertices split along the uv seams move as one"""
    P = gp.P.astype(np.float64)
    key = np.round(P / 1e-5).astype(np.int64)
    _, wid, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inv = inv.reshape(-1); PW = P[wid].copy(); nW = len(PW)
    w = np.ones(nW); np.minimum.at(w, inv, tz); w = 1.0 - w   # (1 on a tip)
    if not (w > 0).any(): return
    t = inv[np.asarray(gp.I).reshape(-1, 3)]
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]); e = e[e[:, 0] != e[:, 1]]
    e = np.unique(np.sort(e, axis=1), axis=0); e = np.concatenate([e, e[:, ::-1]])
    deg = np.bincount(e[:, 0], minlength=nW).astype(np.float64)
    P0 = PW.copy()
    for _ in range(it):
        for lam in (0.5, -0.53):
            avg = np.zeros_like(PW); np.add.at(avg, e[:, 0], PW[e[:, 1]])
            L = avg / np.maximum(deg, 1)[:, None] - PW
            PW += lam * w[:, None] * L
    fn = np.cross(PW[t[:, 1]] - PW[t[:, 0]], PW[t[:, 2]] - PW[t[:, 0]])
    vn = np.zeros_like(PW)
    for k in range(3): np.add.at(vn, t[:, k], fn)
    vn /= np.linalg.norm(vn, axis=1, keepdims=True) + 1e-12
    N = gp.N.astype(np.float64); N /= np.linalg.norm(N, axis=1, keepdims=True) + 1e-12
    wv = w[inv][:, None]
    N = N * (1 - wv) + vn[inv] * wv; N /= np.linalg.norm(N, axis=1, keepdims=True) + 1e-12
    gp.P = PW[inv].astype(gp.P.dtype); gp.N = N.astype(gp.N.dtype)
    if verbose:
        mv = np.linalg.norm(PW - P0, axis=1)[w > 0]
        print('  gloves: fingertips smoothed (no nail plates): %d points, moved %.1f mm on average, %.1f at most' % (int((w > 0).sum()), mv.mean() * 1000, mv.max() * 1000))


def bleed(img, C, dist=False):
    """img (h, w, k) with the texels outside C replaced by their nearest texel inside C (and, with dist, that distance)"""
    if C.all() or not C.any(): return (img, np.zeros(C.shape)) if dist else img
    d, idx = cv2.distanceTransformWithLabels((~C).astype(np.uint8), cv2.DIST_L2, 5, labelType=cv2.DIST_LABEL_PIXEL)
    ys, xs = np.nonzero(C); lut = np.zeros(idx.max() + 1, int); lut[idx[C]] = np.arange(len(ys))
    j = lut[idx]; out = img.copy(); fill = img[ys[j], xs[j]]; out[~C] = fill[~C]
    return (out, d) if dist else out


def texel_mm(P, C):
    """the tile's mean texel size on the glove (mm): neighbouring covered texels' 3D distance"""
    d = []
    for ax in (0, 1):
        a = P[:-1, :] if ax == 0 else P[:, :-1]; b = P[1:, :] if ax == 0 else P[:, 1:]
        m = (C[:-1, :] & C[1:, :]) if ax == 0 else (C[:, :-1] & C[:, 1:])
        dd = np.linalg.norm(a[m] - b[m], axis=1); d.append(dd[dd < 0.005])
    d = np.concatenate(d)
    return float(np.median(d)) * 1000.0 if len(d) else 0.7
