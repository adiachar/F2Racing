# lite_qem.py (hero_lite.py): vertex-kept quadric edge collapse on a mesh with attribute seams (uv, normal, weight splits): works on SOURCE vertex
# ids, every kept vertex keeps its own uv, normal, weights. A position (welded vertex U, its copies u_i one per chart)
# collapses into a neighbouring position V: each copy u_i into the copy of V it shares an edge with in its own chart,
# so a seam vertex only ever slides along its seam and no face spans two charts. Positions where three or more seams
# meet, open edges and locked vertices stay. Garland-Heckbert quadrics over (x, y, z, u*s, v*s) per copy, plus a
# heavy plane constraint along every seam and open edge (keeps their lines).
import numpy as np, heapq

def face_quadrics(X, F):
    p0, p1, p2 = X[F[:, 0]], X[F[:, 1]], X[F[:, 2]]
    e1 = p1 - p0; e1 = e1 / np.maximum(np.linalg.norm(e1, axis=1, keepdims=True), 1e-12)
    e2 = p2 - p0; e2 = e2 - (e2 * e1).sum(1, keepdims=True) * e1; e2 = e2 / np.maximum(np.linalg.norm(e2, axis=1, keepdims=True), 1e-12)
    area = np.linalg.norm(np.cross((p1 - p0)[:, :3], (p2 - p0)[:, :3]), axis=1) / 2
    d = X.shape[1]
    A = np.eye(d)[None] - e1[:, :, None] * e1[:, None, :] - e2[:, :, None] * e2[:, None, :]
    pe1 = (p0 * e1).sum(1, keepdims=True); pe2 = (p0 * e2).sum(1, keepdims=True)
    b = pe1 * e1 + pe2 * e2 - p0
    c = (p0 * p0).sum(1) - pe1[:, 0] ** 2 - pe2[:, 0] ** 2
    return A * area[:, None, None], b * area[:, None], c * area

def decimate(P, UV, F, Wid, locked, target, uvs=0.5, flip=0.3, seam_w=8.0, max_cost=None, needle=0.05):
    n = len(P); X = np.c_[P, UV * uvs]
    A, b, c = face_quadrics(X, F)
    QA = np.zeros((n, 5, 5)); Qb = np.zeros((n, 5)); Qc = np.zeros(n)
    Qa = np.zeros(n); ar = np.linalg.norm(np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]]), axis=1) / 2
    for k in range(3):
        np.add.at(QA, F[:, k], A); np.add.at(Qb, F[:, k], b); np.add.at(Qc, F[:, k], c); np.add.at(Qa, F[:, k], ar)
    F = F.copy(); alive = np.ones(len(F), bool)
    vf = [set() for _ in range(n)]
    for f in range(len(F)):
        for k in range(3): vf[F[f, k]].add(f)
    cop = {}
    for v in np.unique(F): cop.setdefault(int(Wid[v]), []).append(int(v))
    # welded edges and their faces: a seam edge has faces whose corners at its ends are different copies
    ef = {}
    for f in range(len(F)):
        for k in range(3):
            a_, b_ = int(F[f, k]), int(F[f, (k + 1) % 3]); wa, wb = int(Wid[a_]), int(Wid[b_])
            ef.setdefault((min(wa, wb), max(wa, wb)), []).append(f)
    seam_e = set(); open_e = set()
    for e, fs in ef.items():
        if len(fs) == 1: open_e.add(e); continue
        cs = [tuple(sorted(int(x) for x in F[f] if int(Wid[x]) in e)) for f in fs]
        if len(set(cs)) > 1: seam_e.add(e)
    # seam / open-edge plane constraints (perpendicular to the face, through the edge), into the copies' quadrics
    for e in seam_e | open_e:
        for f in ef[e]:
            a_, b_ = [int(x) for x in F[f] if int(Wid[x]) in e][:2]
            o = [int(x) for x in F[f] if int(Wid[x]) not in e][0]
            ed = P[b_] - P[a_]; L = np.linalg.norm(ed)
            if L < 1e-9: continue
            fn = np.cross(ed, P[o] - P[a_]); nn = np.cross(ed, fn); nl = np.linalg.norm(nn)
            if nl < 1e-12: continue
            nn /= nl; w = seam_w * L * L
            n5 = np.r_[nn, 0, 0]; d0 = -nn @ P[a_]
            for x in (a_, b_):
                QA[x] += w * np.outer(n5, n5); Qb[x] += w * d0 * n5; Qc[x] += w * d0 * d0
    se_count = {}
    for (wa, wb) in seam_e: se_count[wa] = se_count.get(wa, 0) + 1; se_count[wb] = se_count.get(wb, 0) + 1
    nW = int(Wid.max()) + 1
    lockW = np.zeros(nW, bool)
    import collections; lw_why = collections.Counter()
    for w, cs in cop.items():
        if any(locked[x] for x in cs): lockW[w] = True; lw_why['locked'] += 1
        if len(cs) > 1 and se_count.get(w, 0) != 2: lockW[w] = True; lw_why['seam_end_%d' % min(se_count.get(w, 0), 5)] += 1   # (a seam end or junction)
        if len(cs) > 2: lockW[w] = True; lw_why['copies>2'] += 1
    for (wa, wb) in open_e: lockW[wa] = lockW[wb] = True; lw_why['open'] += 2
    print('   lockW why:', dict(lw_why))
    deadW = np.zeros(nW, bool)
    import collections; why = collections.Counter()
    why['lockW'] = int(sum(lockW[w] for w in cop)); why['welded'] = len(cop)
    why['seamW'] = sum(1 for w, cs in cop.items() if len(cs) > 1)
    def wnbrs(W):
        return {int(Wid[x]) for u in cop[W] for f in vf[u] for x in F[f]} - {W}
    def plan(U, V):
        if len(cop[U]) > 1 and (min(U, V), max(U, V)) not in seam_e: return None
        mp = {}
        for u in cop[U]:
            cand = {int(x) for f in vf[u] for x in F[f] if int(Wid[x]) == V}
            if len(cand) != 1: return None
            mp[u] = cand.pop()
        return mp
    def cost(mp):   # (the mean squared distance, m^2: the quadric over the area it covers)
        s = 0.0; a = 1e-12
        for u, v in mp.items():
            x = X[v]; s += float(x @ (QA[u] + QA[v]) @ x + 2 * (Qb[u] + Qb[v]) @ x + Qc[u] + Qc[v]); a += Qa[u] + Qa[v]
        return max(0.0, s) / a
    bad = {}
    def best(U):
        bc, bv, bm = None, -1, None
        for V in wnbrs(U):
            if V in bad.get(U, ()): continue
            mp = plan(U, V)
            if mp is None: continue
            cc = cost(mp)
            if bc is None or cc < bc: bc, bv, bm = cc, V, mp
        return bc, bv
    heap = []; ver = np.zeros(nW, int)
    for U in cop:
        if lockW[U]: continue
        cc, V = best(U)
        if V >= 0: heapq.heappush(heap, (cc, U, V, 0))
    nf = len(F)
    while heap and nf > target:
        cc, U, V, vv = heapq.heappop(heap)
        if max_cost is not None and cc > max_cost: why['stop_cost'] += 1; break
        if deadW[U] or vv != ver[U] or deadW[V]: continue
        mp = plan(U, V)
        def retry():
            bad.setdefault(U, set()).add(V); ver[U] += 1; c3, V3 = best(U)
            if V3 >= 0: heapq.heappush(heap, (c3, U, V3, ver[U]))
        if mp is None: why['plan'] += 1; retry(); continue
        # link condition (welded)
        fU = {f for u in cop[U] for f in vf[u]}; fV = {f for v in cop[V] for f in vf[v]}
        shared = fU & fV
        nu = {int(Wid[x]) for f in fU for x in F[f]} - {U}; nv_ = {int(Wid[x]) for f in fV for x in F[f]} - {V}
        opp = {int(Wid[x]) for f in shared for x in F[f]} - {U, V}
        if (nu & nv_) != opp or len(shared) != 2: why['link'] += 1; retry(); continue
        ok = True
        for f in fU - shared:
            q0 = P[F[f]]; n0 = np.cross(q0[1] - q0[0], q0[2] - q0[0])
            q = np.array([P[mp[int(x)]] if int(x) in mp else P[x] for x in F[f]]); n1 = np.cross(q[1] - q[0], q[2] - q[0])
            l0, l1 = np.linalg.norm(n0), np.linalg.norm(n1)
            if l1 < 1e-10 or (n0 @ n1) < flip * l0 * l1: ok = False; why['flip'] += 1; break
            e = max(np.linalg.norm(q[1] - q[0]), np.linalg.norm(q[2] - q[1]), np.linalg.norm(q[0] - q[2]))
            if l1 / (e * e) < needle: ok = False; why['needle'] += 1; break
        if not ok: retry(); continue
        for f in shared:
            alive[f] = False
            for x in F[f]: vf[int(x)].discard(f)
            nf -= 1
        for u, v in mp.items():
            for f in list(vf[u]):
                F[f][F[f] == u] = v; vf[v].add(f)
            vf[u] = set(); QA[v] += QA[u]; Qb[v] += Qb[u]; Qc[v] += Qc[u]; Qa[v] += Qa[u]
        deadW[U] = True; del cop[U]
        for W in list(bad): bad[W].discard(U)
        bad.pop(V, None)
        for W in wnbrs(V) | {V}:
            if lockW[W] or deadW[W]: continue
            ver[W] += 1; cc2, V2 = best(W)
            if V2 >= 0: heapq.heappush(heap, (cc2, W, V2, ver[W]))
    why['nobest'] = int(sum(1 for w in cop if not lockW[w] and not deadW[w]))
    print('   qem:', dict(why))
    return F[alive]
