// RealWorldOpenLand.cs — the open land beyond the barriers: service roads and their props, park furniture, car parks, the outfield. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // ================================================================ the open land beyond the barriers
    // (round 5: the open stretches showed bare, flat lawns out to a bare horizon)
    //
    // Service roads: where the land 12-30 m behind the barrier is open (grass, park, farmland, gardens, wetland; no
    // woods, buildings, stands, landmarks or water) for 140 m or more, a 3.8 m worn-asphalt service road runs parallel
    // to the track 19 m behind the barrier, its ends curving away into the park. Along it every 230-420 m stands a
    // marshal / service hut with portable toilets, or parked service vehicles (van, car, fire tender, with an orange
    // light bar). Planned in Prepare, so their ground is flagged and the trees keep off; built with the map's roads and
    // buildings (same meshes and materials: no draw calls).
    struct SvcProp { public float x, z, ax, az, bx, bz, reach; public int kind, seed; }
    // open, unbuilt land of a kind a service road / hedge can cross
    static bool Open(float x, float z)
    {
        if (x < rx0 + 30f || x > rx1 - 30f || z < rz0 + 30f || z > rz1 - 30f) return false;
        int k = Texel(x, z); if (k < 0 || (lflag[k] & 2) != 0) return false;
        int kind = lid[k] == 0 ? 0 : D.aKind[lid[k] - 1];
        return kind == 0 || kind == 2 || kind == 3 || kind == 8 || kind == 10;
    }
    static bool OpenSpot(float x, float z, float r)
    {
        return Open(x, z) && !Trackside.Blocked(x, z, r) && PadDist(x, z) > r + 12f
               && !(Waterfront.HasWater && Waterfront.InWater(x, z)) && Environment.Free(x, z, r);
    }
    static void ServicePlan(Track t)
    {
        svcRuns.Clear(); svcProps.Clear();
        if (street || t.N < 200 || lid == null) return;
        float off = wallLat + 19f;
        int step = Mathf.Max(1, Mathf.RoundToInt(6f / (float)t.ds)), n = t.N / step, look = Mathf.Max(1, Mathf.RoundToInt(16f / (float)t.ds));
        int lstep = Mathf.Max(1, look / 4);
        var ok = new bool[n];
        for (int side = -1; side <= 1; side += 2)
        {
            for (int q = 0; q < n; q++)
            {
                int i = q * step; var p = t.pts[i];
                // the inside of a tight bend: the parallel line would fold over itself
                float kin = 0f;
                for (int w = -look; w <= look; w += lstep) kin = Mathf.Max(kin, (float)t.pts[((i + w) % t.N + t.N) % t.N].curv * side);
                bool good = kin * off < 0.5f;
                for (int l = 0; good && l < 4; l++)
                {
                    float lat = l == 0 ? off - SvcHalf - 3f : l == 1 ? off : l == 2 ? off + SvcHalf + 2f : off + 9f;
                    float x = (float)(p.x + p.nx * lat * side), z = (float)(p.y + p.ny * lat * side);
                    good = OpenSpot(x, z, 2.5f);
                    if (good && l == 0) good = TrackDist(x, z, lat) >= lat - 1.5f; // no other part of the lap nearer
                }
                ok[q] = good;
            }
            int first = -1; for (int q = 0; q < n; q++) if (!ok[q]) { first = q; break; }
            if (first < 0) continue; // (open all the way round: no road)
            var run = new List<int>();
            for (int c = 1; c <= n; c++)
            {
                int q = (first + c) % n;
                if (ok[q]) { run.Add(q * step); continue; }
                if (run.Count * step * t.ds >= 140.0) ServiceRun(t, run, side, off, step);
                run.Clear();
            }
        }
    }
    static void ServiceRun(Track t, List<int> run, int side, float off, int step)
    {
        Vector2 At(int i, float lat)
        {
            var p = t.pts[((i % t.N) + t.N) % t.N];
            return new Vector2((float)(p.x + p.nx * lat * side), (float)(p.y + p.ny * lat * side));
        }
        // ends: curving away into the park, as far as the land stays open
        var pts = new List<Vector2>(); var lead = new List<Vector2>();
        for (int j = 1; j <= 4; j++) { var a = At(run[0] - j * step, off + 3f * j * j); if (!OpenSpot(a.x, a.y, 2f)) break; lead.Add(a); }
        for (int j = lead.Count - 1; j >= 0; j--) pts.Add(lead[j]);
        foreach (int i in run) pts.Add(At(i, off));
        for (int j = 1; j <= 4; j++) { var a = At(run[run.Count - 1] + j * step, off + 3f * j * j); if (!OpenSpot(a.x, a.y, 2f)) break; pts.Add(a); }
        var arr = new float[pts.Count * 2];
        for (int k = 0; k < pts.Count; k++) { arr[k * 2] = pts[k].x; arr[k * 2 + 1] = pts[k].y; }
        svcRuns.Add(arr);
        for (int k = 0; k + 1 < pts.Count; k++) MarkSegment(pts[k].x, pts[k].y, pts[k + 1].x, pts[k + 1].y, SvcHalf + 2.5f, 1);
        // huts and parked vehicles on the outer side of the road
        float acc = 0f, next = 50f + 110f * Hash(run[0], side + 7);
        for (int k = 1; k < run.Count - 1; k++)
        {
            acc += (float)t.ds * step;
            if (acc < next) continue;
            int i = run[k]; var p = t.pts[i];
            int kind = Mathf.Min(3, (int)(Hash(i, 31) * 4f));
            float lat = off + SvcHalf + (kind == 3 ? 3.4f : 2.9f), reach = kind == 0 ? 5.2f : kind == 1 ? 5.6f : kind == 2 ? 5.2f : 4.2f;
            var c = At(i, lat); float ax = (float)p.tx, az = (float)p.ty;
            if (!OpenSpot(c.x, c.y, 2f) || !OpenSpot(c.x + ax * reach, c.y + az * reach, 1.5f) || !OpenSpot(c.x - ax * reach, c.y - az * reach, 1.5f)) continue;
            svcProps.Add(new SvcProp { x = c.x, z = c.y, ax = ax, az = az, bx = (float)p.nx * side, bz = (float)p.ny * side, reach = reach, kind = kind, seed = i });
            MarkSegment(c.x - ax * reach, c.y - az * reach, c.x + ax * reach, c.y + az * reach, 3.2f, 2);
            acc = 0f; next = 230f + 190f * Hash(i, 33);
        }
    }
    static void ParkFurniture()
    {
        LampCount = BenchCount = 0;
        int maxLamps = gfx >= 3 ? 24 : 14, maxBench = gfx >= 3 ? 14 : 8;
        foreach (var r in svcRuns)
        {
            int n = r.Length / 2; if (n < 3) continue;
            float acc = 0f, nextLamp = 14f + 20f * Hash(n, 71), nextBench = 40f + 60f * Hash(n, 73);
            for (int k = 1; k < n; k++)
            {
                float x0 = r[k * 2 - 2], z0 = r[k * 2 - 1], x1 = r[k * 2], z1 = r[k * 2 + 1];
                float dx = x1 - x0, dz = z1 - z0, len = Mathf.Sqrt(dx * dx + dz * dz); if (len < 0.01f) continue;
                dx /= len; dz /= len;
                float a0 = acc; acc += len;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool lamp = pass == 0; float at = lamp ? nextLamp : nextBench;
                    while (at <= acc)
                    {
                        float t = at - a0, cx = x0 + dx * t, cz = z0 + dz * t;
                        // the side away from the track
                        float ox = dz, oz = -dx;
                        if (TrackDist(cx + ox * 4f, cz + oz * 4f, 80f) < TrackDist(cx - ox * 4f, cz - oz * 4f, 80f)) { ox = -ox; oz = -oz; }
                        float lat = SvcHalf + (lamp ? 0.7f : 1.3f), x = cx + ox * lat, z = cz + oz * lat;
                        bool ok = !Trackside.Blocked(x, z, 1.2f) && !(Waterfront.HasWater && Waterfront.InWater(x, z));
                        foreach (var sp in svcProps) if (ok && (sp.x - x) * (sp.x - x) + (sp.z - z) * (sp.z - z) < (sp.reach + 4f) * (sp.reach + 4f)) ok = false;
                        if (ok)
                        {
                            float y = Mathf.Min(Ground(x, z), MeshY(x, z));
                            if (lamp && LampCount < maxLamps && ModelLib.AddProp("street_lamp_01", new Vector3(x, y, z), 6.2832f * Hash((int)x, (int)z), 4.6f)) LampCount++;
                            else if (!lamp && BenchCount < maxBench)
                            {
                                // bench front (model -z) towards the road; the bin 1.6 m along, level with the bench's end
                                if (ModelLib.AddProp("park_bench", new Vector3(x, y, z), Mathf.Atan2(ox, oz), 0.9f)) BenchCount++; // (real size: 1.75 m long, 0.9 m high)
                                float bx = x + dx * 1.6f, bz = z + dz * 1.6f;
                                ModelLib.AddProp("park_bin", new Vector3(bx, Mathf.Min(Ground(bx, bz), MeshY(bx, bz)), bz), Mathf.Atan2(ox, oz), 0.95f);
                            }
                        }
                        at += lamp ? 52f + 12f * Hash((int)(x * 3f), 5) : 115f + 40f * Hash((int)(z * 3f), 9);
                    }
                    if (lamp) nextLamp = at; else nextBench = at;
                }
            }
        }
    }

    static void ServiceMeshes()
    {
        var sx = new List<float>(); var sz = new List<float>(); var sd = new List<float>();
        foreach (var r in svcRuns)
        {
            sx.Clear(); sz.Clear(); sd.Clear(); float acc = 0f;
            for (int k = 0; k < r.Length / 2; k++)
            {
                float x = r[k * 2], z = r[k * 2 + 1];
                if (k > 0) acc += Mathf.Sqrt((x - sx[k - 1]) * (x - sx[k - 1]) + (z - sz[k - 1]) * (z - sz[k - 1]));
                sx.Add(x); sz.Add(z); sd.Add(acc);
            }
            if (sx.Count >= 2) Ribbon(sx, sz, sd, 0, sx.Count - 1, SvcHalf, 0.1f, 0.25f + 0.008f, 0.25f + 0.242f, 8f); // (minor-road asphalt)
        }
        foreach (var p in svcProps) ServiceProp(p);
        curTint = new Vector4(1f, 1f, 1f, 0f);
    }
    static void ServiceProp(SvcProp p)
    {
        var c = new Vector3(p.x, 0f, p.z); var A = new Vector3(p.ax, 0f, p.az); var Bv = new Vector3(p.bx, 0f, p.bz);
        float g = Mathf.Min(Ground(p.x, p.z), MeshY(p.x, p.z));
        for (int s = -1; s <= 1; s += 2) g = Mathf.Min(g, Mathf.Min(Ground(p.x + p.ax * p.reach * s, p.z + p.az * p.reach * s), MeshY(p.x + p.ax * p.reach * s, p.z + p.az * p.reach * s)));
        var mb = Buf(SBuild, Block(p.x, p.z), 900);
        int sd = p.seed; Vector4 paint = Paints[(int)(Hash(sd, 41) * Paints.Length) % Paints.Length];
        switch (p.kind)
        {
            case 0: // marshal hut and two portable toilets
                Hut(mb, c, A, Bv, g, sd);
                for (int q = 0; q < 2; q++)
                {
                    var tc = c + A * (3.15f + q * 1.3f);
                    Box(mb, tc, A, Bv, 0.6f, 0.6f, g, g + 2.25f, CPlaster, Grey1, new Vector4(0.06f, 0.20f, 0.62f, 0f));
                    Box(mb, tc, A, Bv, 0.63f, 0.63f, g + 2.25f, g + 2.36f, CPlaster, Grey1, new Vector4(0.95f, 0.95f, 0.93f, 0f));
                }
                break;
            case 1: // a van and a car
                Vehicle(mb, c - A * 2.75f, A, Bv, 5.2f, 2.0f, 2.35f, g, paint, true);
                Vehicle(mb, c + A * 2.95f, A, Bv, 4.4f, 1.8f, 1.5f, g, Paints[(int)(Hash(sd, 43) * Paints.Length) % Paints.Length], false);
                break;
            case 2: // hut and a van
                Hut(mb, c - A * 2.3f, A, Bv, g, sd);
                Vehicle(mb, c + A * 2.45f, A, Bv, 5.2f, 2.0f, 2.35f, g, paint, true);
                break;
            default: // fire tender: red, a white band, roller shutters along the sides (the band reads at distance)
                Vehicle(mb, c, A, Bv, 7.4f, 2.4f, 2.95f, g, new Vector4(0.72f, 0.04f, 0.03f, 0f), true);
                Box(mb, c - A * 0.5f, A, Bv, 3.0f, 1.23f, g + 1.25f, g + 1.42f, CPlaster, Grey1, new Vector4(1f, 1f, 0.97f, 0f));
                break;
        }
        // (a solid for the TV cameras, like the map's buildings)
        Trackside.AddSolid(new Vector3(p.x, 0f, p.z), A, p.reach, 1.6f, g - 1f, g + 3.4f, false);
    }
    // a white site cabin on a low plinth: a dark window band round it, a door at one end, a flat steel roof with an overhang
    static void Hut(MB b, Vector3 c, Vector3 A, Vector3 Bv, float g, int seed)
    {
        Box(b, c, A, Bv, 1.7f, 1.25f, g - 0.3f, g + 2.55f, CPlaster, Grey1, new Vector4(0.98f, 0.97f, 0.93f, 0f));
        Box(b, c - A * 0.35f, A, Bv, 1.05f, 1.28f, g + 1.2f, g + 1.95f, CPlaster, Grey1, GlassT);
        Box(b, c + A * 1.7f + Bv * 0.4f, A, Bv, 0.035f, 0.46f, g + 0.02f, g + 2.08f, CPlaster, Grey1, new Vector4(0.30f, 0.33f, 0.36f, 0f));
        Box(b, c, A, Bv, 1.95f, 1.5f, g + 2.55f, g + 2.74f, CMetal, Grey1, Hash(seed, 45) < 0.5f ? new Vector4(0.33f, 0.40f, 0.36f, 0f) : new Vector4(0.55f, 0.56f, 0.58f, 0f));
    }
    // a parked vehicle: four wheels, the body, glass (van: windscreen and cab windows; car: the glasshouse and a roof),
    // and an amber light bar on top
    static void Vehicle(MB b, Vector3 c, Vector3 A, Vector3 Bv, float len, float wid, float hgt, float g, Vector4 paint, bool van)
    {
        float hl = len * 0.5f, hw = wid * 0.5f, clear = van ? 0.38f : 0.28f, wr = van ? 0.37f : 0.32f, wx = hl - (van ? 0.95f : 0.82f);
        for (int s = -1; s <= 1; s += 2)
            for (int e = -1; e <= 1; e += 2)
                Box(b, c + A * (wx * s) + Bv * ((hw - 0.12f) * e), A, Bv, wr, 0.15f, g, g + wr * 2f, CPlaster, Grey1, TyreT);
        float roof;
        if (van)
        {
            Box(b, c, A, Bv, hl, hw, g + clear, g + hgt, CPlaster, Grey1, paint);
            Box(b, c + A * (hl - 0.36f), A, Bv, 0.38f, hw + 0.03f, g + hgt * 0.55f, g + hgt * 0.86f, CPlaster, Grey1, GlassT);
            roof = g + hgt;
        }
        else
        {
            float hb = clear + (hgt - clear) * 0.55f;
            Box(b, c, A, Bv, hl, hw, g + clear, g + hb, CPlaster, Grey1, paint);
            Box(b, c - A * (hl * 0.1f), A, Bv, hl * 0.5f, hw - 0.07f, g + hb, g + hgt - 0.07f, CPlaster, Grey1, GlassT);
            Box(b, c - A * (hl * 0.1f), A, Bv, hl * 0.46f, hw - 0.11f, g + hgt - 0.07f, g + hgt, CPlaster, Grey1, paint);
            roof = g + hgt;
        }
        Box(b, c + A * (van ? hl - 0.7f : 0f), A, Bv, 0.16f, hw * 0.62f, roof, roof + 0.13f, CPlaster, Grey1, AmberT);
    }
    struct PCar { public float x, z, d, ax, az; public byte flip; }
    // (paint: RealWorldAerial's Style.paintCars pass over the finished colour map, the same rows painted into it in every
    // car park to the fog; it keeps no list and leaves the 3D cars' pass exactly as it was)
    static void CarParks(Color32[] paintPx = null)
    {
        bool painted = paintPx != null; float reachC = painted ? 2600f : 700f; int budget = CarBudget;
        if (!painted) CarCount = 0;
        if (budget <= 0 && !painted || D == null) return;
        var cand = painted ? null : new List<PCar>();
        for (int p = 0; p < D.aN; p++)
        {
            int n = D.aCnt[p], o = D.aOff[p];
            if (n < 3 || D.aKind[p] != 7) continue;
            float area = Mathf.Abs(PolyArea(D.aX, D.aZ, o, n)); if (area < 300f || area > 1500000f) continue;
            float mnx = float.MaxValue, mnz = float.MaxValue, mxx = float.MinValue, mxz = float.MinValue, best = 0f, ux = 1f, uz = 0f;
            for (int k = 0; k < n; k++)
            {
                float x = D.aX[o + k], z = D.aZ[o + k];
                mnx = Mathf.Min(mnx, x); mxx = Mathf.Max(mxx, x); mnz = Mathf.Min(mnz, z); mxz = Mathf.Max(mxz, z);
                float ex = D.aX[o + (k + 1) % n] - x, ez = D.aZ[o + (k + 1) % n] - z, el = ex * ex + ez * ez;
                if (el > best) { best = el; float l = Mathf.Sqrt(el); ux = ex / l; uz = ez / l; }
            }
            if (mxx < rx0 || mnx > rx1 || mxz < rz0 || mnz > rz1) continue;
            float ccx = (mnx + mxx) * 0.5f, ccz = (mnz + mxz) * 0.5f;
            if (Dist(ccx, ccz) > reachC + 0.5f * Mathf.Max(mxx - mnx, mxz - mnz)) continue;
            // the area's own frame: u along its longest side, v across; rows of cars (length along v) every 2.6 m in u,
            // in pairs (v = 2.6 and 7.6 m) with a 6.4 m aisle: a 16.6 m period
            float vx = -uz, vz = ux, half = 0.5f * Mathf.Sqrt((mxx - mnx) * (mxx - mnx) + (mxz - mnz) * (mxz - mnz));
            float ph = Hash(p, 301) * 16.6f;
            for (float v = -half; v <= half; v += 16.6f)
                for (int row = 0; row < 2; row++)
                {
                    float vv = v + ph + (row == 0 ? 2.6f : 7.6f);
                    for (float u = -half; u <= half; u += 2.6f)
                    {
                        float x = ccx + ux * u + vx * vv, z = ccz + uz * u + vz * vv;
                        if (!CarSpot(x, z, p, ux, uz, vx, vz)) continue;
                        float d = Dist(x, z); if (d < 20f || d > reachC) continue;
                        // empty bays, in stretches (the huge lots fill less: a race-day overflow field is never full)
                        if (Noise(x / 45f, z / 45f, 17) * 0.6f + Hash((int)(x * 3.1f), (int)(z * 2.7f)) * 0.4f < (area > 200000f ? 0.5f : 0.32f)) continue;
                        if (painted) { PaintCar(paintPx, x, z, vx, vz); continue; } // (all of them: a 3D car stands over its own)
                        cand.Add(new PCar { x = x, z = z, d = d, ax = vx, az = vz, flip = (byte)row });
                    }
                }
        }
        if (painted || cand.Count == 0) return;
        cand.Sort((a, b) => a.d.CompareTo(b.d));
        var rnd = new System.Random(57);
        for (int q = 0; q < cand.Count && CarCount < budget; q++)
        {
            var c = cand[q];
            var A = new Vector3(c.ax, 0f, c.az) * (c.flip == 0 ? 1f : -1f); var Bv = new Vector3(-A.z, 0f, A.x);
            float r = (float)rnd.NextDouble(), acc = 0f; int pi = CarPaints.Length - 1;
            for (int k = 0; k < CarPaintW.Length; k++) { acc += CarPaintW[k]; if (r < acc) { pi = k; break; } }
            float kind = (float)rnd.NextDouble(); bool suv = kind < 0.3f, small = kind > 0.75f;
            float len = suv ? 4.6f : small ? 4.0f : 4.6f + 0.3f * (float)rnd.NextDouble(), wid = suv ? 1.9f : small ? 1.75f : 1.82f;
            float hgt = suv ? 1.68f : small ? 1.5f : 1.44f, hb = suv ? 1.02f : 0.86f;
            var pos = new Vector3(c.x, 0f, c.z) + A * (0.15f * ((float)rnd.NextDouble() - 0.5f)) + Bv * (0.2f * ((float)rnd.NextDouble() - 0.5f));
            float g = Mathf.Min(Ground(pos.x, pos.z), MeshY(pos.x, pos.z));
            var mb = Buf(SBuild, Block(pos.x, pos.z), 100);
            float hl = len * 0.5f, hw = wid * 0.5f; var paint = CarPaints[pi];
            if (c.d < 150f)
            {
                Box(mb, pos, A, Bv, hl - 0.35f, hw - 0.04f, g, g + 0.32f, CPlaster, Grey1, TyreT);         // wheels / under the sills
                Box(mb, pos, A, Bv, hl, hw, g + 0.32f, g + hb, CPlaster, Grey1, paint);                     // body
                Box(mb, pos - A * (hl * (small ? 0.12f : 0.06f)), A, Bv, hl * (suv ? 0.62f : 0.5f), hw - 0.08f, g + hb, g + hgt - 0.08f, CPlaster, Grey1, GlassT);
                Box(mb, pos - A * (hl * (small ? 0.12f : 0.06f)), A, Bv, hl * (suv ? 0.58f : 0.46f), hw - 0.12f, g + hgt - 0.08f, g + hgt, CPlaster, Grey1, paint);
            }
            else
            {
                Box(mb, pos, A, Bv, hl, hw, g, g + hb, CPlaster, Grey1, paint);
                Box(mb, pos - A * (hl * 0.06f), A, Bv, hl * 0.5f, hw - 0.1f, g + hb, g + hgt, CPlaster, Grey1, GlassT);
            }
            CarCount++;
        }
        curTint = new Vector4(1f, 1f, 1f, 0f);
    }
    // a parking bay: the car's footprint (centre and the four corners) inside area p, clear of roads and buildings
    static bool CarSpot(float x, float z, int p, float ux, float uz, float vx, float vz)
    {
        if (x < rx0 + 4f || x > rx1 - 4f || z < rz0 + 4f || z > rz1 - 4f) return false;
        for (int k = 0; k < 5; k++)
        {
            float su = k == 0 ? 0f : (k & 1) == 0 ? 1.1f : -1.1f, sv = k == 0 ? 0f : k < 3 ? 2.4f : -2.4f;
            int t = Texel(x + ux * su + vx * sv, z + uz * su + vz * sv);
            if (t < 0 || lid[t] != p + 1 || (lflag[t] & 3) != 0) return false;
        }
        if (PadDist(x, z) < 30f || Trackside.Blocked(x, z, 3f) || !Environment.Free(x, z, 2.5f)) return false;
        if (Waterfront.HasWater && Waterfront.InWater(x, z)) return false;
        return !Steep(x, z);
    }
    // steeper than ~7 deg (1 in 8): a "car park" on a hillside is an overflow field (grass), not tarmac (Greenwood's slopes)
    static bool Steep(float x, float z)
    {
        float sx = Ground(x + 4f, z) - Ground(x - 4f, z), sz = Ground(x, z + 4f) - Ground(x, z - 4f);
        return sx * sx + sz * sz > 1f;
    }
    struct OCand { public float x, z, d, ax, az; public byte k; } // k: 0 hedge (two bushes along ax, az), 1 copse tree, 2 bush, 3 hedgerow tree
    static bool RoadOrBuilt(float x, float z) { int k = Texel(x, z); return k >= 0 && (lflag[k] & 3) != 0; }
    static void Stamp(float x, float z, float r)
    {
        int i0 = Mathf.Max(0, (int)((x - r - rx0) / lcx)), i1 = Mathf.Min(lnx - 1, (int)((x + r - rx0) / lcx));
        int j0 = Mathf.Max(0, (int)((z - r - rz0) / lcz)), j1 = Mathf.Min(lnz - 1, (int)((z + r - rz0) / lcz));
        float r2 = r * r;
        for (int j = j0; j <= j1; j++)
        {
            float pz = rz0 + (j + 0.5f) * lcz - z;
            for (int i = i0; i <= i1; i++) { float qx = rx0 + (i + 0.5f) * lcx - x; if (qx * qx + pz * pz <= r2) lflag[j * lnx + i] |= 4; }
        }
    }
    static void Outfield()
    {
        OutfieldCount = 0;
        if (street) return;
        float reach = TreeReach, near = wallLat + 14f;
        var rnd = new System.Random(29); var cand = new List<OCand>();
        copseT = sty.copses > 0f && cLawn != null ? new List<CopseT>() : null; // (Style.copses: the lone bushes, RealWorldAerial.cs)
        for (int j = 1; j < gnz - 1; j++)
            for (int i = 1; i < gnx - 1; i++)
            {
                int cc = Mathf.Min(cnz - 1, j / CH) * cnx + Mathf.Min(cnx - 1, i / CH);
                if (cDist[cc] > reach) { i = (i / CH + 1) * CH - 1; continue; }
                float x = rx0 + (i + 0.5f) * B, z = rz0 + (j + 0.5f) * B;
                float d = Dist(x, z); if (d > reach || d < near) continue;
                int t0 = Texel(x, z); if (t0 < 0 || (lflag[t0] & 3) != 0) continue;
                int id0 = lid[t0], kind = id0 == 0 ? 0 : D.aKind[id0 - 1];
                if (!(kind == 0 || kind == 2 || kind == 3 || kind == 8 || kind == 10)) continue;
                float fade = d < 380f ? 1f : Mathf.Lerp(1f, 0.45f, (d - 380f) / Mathf.Max(1f, reach - 380f));
                // a boundary with the next polygon (east, north): a hedge along it
                for (int dir = 0; dir < 2; dir++)
                {
                    float x1 = dir == 0 ? x + B : x, z1 = dir == 0 ? z : z + B;
                    int t1 = Texel(x1, z1); if (t1 < 0 || lid[t1] == id0) continue;
                    int k1 = lid[t1] == 0 ? 0 : D.aKind[lid[t1] - 1];
                    if (k1 == 1 || k1 == 4 || k1 == 5 || k1 == 7 || k1 == 9 || k1 == 11 || (lflag[t1] & 2) != 0) continue; // woods, paving, water: no hedge
                    float ph = (kind == 2 || k1 == 2 ? 0.7f : kind == 3 || k1 == 3 ? 0.45f : 0.55f) * fade;
                    if (rnd.NextDouble() > ph) continue;
                    float hx = (x + x1) * 0.5f, hz = (z + z1) * 0.5f;
                    cand.Add(new OCand { x = hx, z = hz, d = d, ax = dir == 0 ? 0f : 1f, az = dir == 0 ? 1f : 0f, k = 0 });
                    if (rnd.NextDouble() < 0.18) cand.Add(new OCand { x = hx, z = hz, d = d + 1f, k = 3 });
                }
                if (kind == 2) continue; // (fields: hedges round them only)
                float cop = Noise(x / 115f, z / 115f, 61) * 0.75f + Noise(x / 37f, z / 37f, 63) * 0.25f;
                float pt = (cop - 0.63f) * 1.9f * fade, pb = (cop > 0.55f ? 0.18f : 0.025f) * fade;
                if (kind == 3) { pt *= 0.5f; pb *= 0.6f; }
                if (pt > 0f && d > near + 25f && rnd.NextDouble() < pt) cand.Add(new OCand { x = x + ((float)rnd.NextDouble() - 0.5f) * B, z = z + ((float)rnd.NextDouble() - 0.5f) * B, d = d, k = 1 });
                if (rnd.NextDouble() < pb) cand.Add(new OCand { x = x + ((float)rnd.NextDouble() - 0.5f) * B, z = z + ((float)rnd.NextDouble() - 0.5f) * B, d = d, k = 2 });
            }
        // bushes along the outer side of the service roads, here and there
        foreach (var r in svcRuns)
            for (int k = 1; k + 1 < r.Length / 2; k += 2)
            {
                if (rnd.NextDouble() > 0.3) continue;
                float x0 = r[k * 2 - 2], z0 = r[k * 2 - 1], x1 = r[k * 2 + 2], z1 = r[k * 2 + 3];
                float tx = x1 - x0, tz = z1 - z0, tl = Mathf.Sqrt(tx * tx + tz * tz); if (tl < 1f) continue;
                tx /= tl; tz /= tl;
                // (the outer side: away from the track)
                float ox = -tz, oz = tx, mx = r[k * 2], mz = r[k * 2 + 1];
                if (TrackDist(mx + ox * 6f, mz + oz * 6f, 80f) < TrackDist(mx - ox * 6f, mz - oz * 6f, 80f)) { ox = -ox; oz = -oz; }
                cand.Add(new OCand { x = mx + ox * (SvcHalf + 4.5f), z = mz + oz * (SvcHalf + 4.5f), d = Dist(mx, mz), ax = tx, az = tz, k = 0 });
            }
        cand.Sort((a, b) => a.d.CompareTo(b.d));
        int budget = OutfieldBudget, cards = gfx <= 1 ? 2 : 3;
        float ts = Mathf.Max(1f, env.treeSize);
        foreach (var c in cand)
        {
            if (OutfieldCount >= budget) break;
            // (Style.bushes < 1: lone bushes past 150 m are left out, but each one still takes its random numbers and its
            // place in the budget, so every other plant, the verge's baked shade and the meshes' blocks stay exactly as
            // before: only fewer triangles)
            bool drop = c.k == 2 && sty.bushes < 1f && c.d > 150f && Hash((int)(c.x * 3.7f), (int)(c.z * 2.9f) + 401) >= sty.bushes;
            int n = c.k == 0 ? 2 : 1;
            for (int q = 0; q < n; q++)
            {
                float x = c.x, z = c.z;
                if (c.k == 0) { float o = (q == 0 ? -0.25f : 0.25f) * B + ((float)rnd.NextDouble() - 0.5f) * 1.2f; x += c.ax * o; z += c.az * o; }
                float clr = c.k == 2 || c.k == 0 ? 1.5f : 3f;
                if (TrackDist(x, z, near + 10f) < near + 4f) continue;
                if (Trackside.Blocked(x, z, clr) || PadDist(x, z) < 8f || (Waterfront.HasWater && Waterfront.InWater(x, z))) continue;
                if (RoadOrBuilt(x, z) || RoadOrBuilt(x + clr, z) || RoadOrBuilt(x - clr, z) || RoadOrBuilt(x, z + clr) || RoadOrBuilt(x, z - clr)) continue;
                if (!Environment.Free(x, z, clr)) continue;
                float y = Mathf.Min(Ground(x, z), MeshY(x, z)) - 0.35f;
                var mb = drop ? (dropMB ?? (dropMB = new MB())) : Buf(STree, Block(x, z), 3 * Environment.CardVerts);
                bool tree = c.k == 1 || c.k == 3;
                float sz; Color lc;
                if (tree)
                {
                    sz = (0.5f + 0.5f * (float)rnd.NextDouble()) * ts * (c.k == 3 ? 0.9f : 1f);
                    bool second = rnd.NextDouble() < env.tree2Share;
                    lc = (second ? env.leaf2 : env.leaf).linear;
                    // the circuit's own trees (Sand Dunes's dune pines, Red Sun's umbrella pines), not always a park broadleaf
                    TreeKind otk = second && env.tree2 != TreeKind.None ? env.tree2 : env.tree;
                    if (otk == TreeKind.None || otk == TreeKind.Palm) otk = TreeKind.Broadleaf;
                    if (bake) BakeCrown(mb, new Vector3(x, y, z), otk, sz, lc); // (map mode: painted, no cards)
                    else Environment.EmitTree(mb.v, mb.n, mb.uv, mb.uv2, mb.col, mb.tri, new Vector3(x, y, z), otk, sz, lc, rnd, c.d > TwoCardsFrom ? 2 : cards);
                    Stamp(x, z, Mathf.Min(6f, 2.2f * sz));
                    if (!OldForest && c.d < 150f) TvCrown(x, y, z, BaseH(otk) * sz, HalfW(otk, sz)); // (copse trees: TV camera walls too)
                }
                else
                {
                    // hedges a little denser and darker than the lone bushes
                    sz = c.k == 0 ? 0.95f + 0.4f * (float)rnd.NextDouble() : 0.7f + 0.7f * (float)rnd.NextDouble();
                    lc = Color.Lerp(env.leaf, env.leaf2, (float)rnd.NextDouble()).linear * (c.k == 0 ? 0.85f : 1f);
                    int v0 = mb.v.Count;
                    Environment.EmitTree(mb.v, mb.n, mb.uv, mb.uv2, mb.col, mb.tri, new Vector3(x, y + 0.15f, z), TreeKind.Scrub, sz, lc, rnd, 2);
                    if (drop) { mb.v.Clear(); mb.n.Clear(); mb.uv.Clear(); mb.uv2.Clear(); mb.col.Clear(); mb.tri.Clear(); }
                    // (Style.copses, RealWorldAerial.cs: a lone bush is noted, to stand at a copse's rim; its stamp follows it)
                    else if (copseT != null && c.k == 2) copseT.Add(new CopseT { mb = mb, v0 = v0, v1 = mb.v.Count, x = x, y = y, z = z, d = c.d, crown = -1, tv = -1, stamp = 1.7f * sz, bush = true });
                    else Stamp(x, z, 1.7f * sz);
                }
                OutfieldCount++;
            }
        }
        if (copseT != null) Copses(wallLat + 3f);
        dropMB = null;
    }
}
