// EnvironmentProps.cs — farms, the ground kept free, and the landmarks: where they stand and how they are built (towers, apartment blocks, bridges, yachts). Part of Environment (partial class), moved out of Environment.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static ProcNoise;

public static partial class Environment
{
    // Farmhouses and barns in the clearings of the wooded hills (Greenwood, Alpine Ring, Thunder Hills): white or stone walls under a
    // dark slate or red tile roof, on open land just outside the woods. Into the props mesh (no new draw call); they
    // claim their ground, so the trees keep off.
    static void Farms(Buf props, System.Random rnd)
    {
        var e = Cur; if (e.farms <= 0 || dist == null || RealWorld.Active) return;
        Color[] walls = { C(0.86f, 0.84f, 0.79f), C(0.62f, 0.58f, 0.52f), C(0.78f, 0.72f, 0.62f) };
        Color[] roofs = { C(0.22f, 0.23f, 0.26f), C(0.50f, 0.25f, 0.18f), C(0.30f, 0.29f, 0.29f) };
        int placed = 0, tries = 0;
        while (placed < e.farms && tries++ < e.farms * 400)
        {
            float x = fx0 + 120 + (float)rnd.NextDouble() * (fx1 - fx0 - 240), z = fz0 + 120 + (float)rnd.NextDouble() * (fz1 - fz0 - 240);
            float d = Clear(x, z);
            if (d < 110f || d > 480f) continue;
            // a clearing: open here, woods close by on at least two sides
            if (Canopy(x, z) > 0.05f) continue;
            int woods = 0;
            for (int q = 0; q < 6; q++) { float a = q * 1.0472f; if (Canopy(x + Mathf.Cos(a) * 55f, z + Mathf.Sin(a) * 55f) > 0.5f) woods++; }
            if (woods < 2 || Waterfront.InWater(x, z) || Taken(x, z, 40f) || Trackside.Blocked(x, z, 20f)) continue;
            float gx = Lift(x + 6, z) - Lift(x - 6, z), gz = Lift(x, z + 6) - Lift(x, z - 6);
            if (gx * gx + gz * gz > 9f) continue; // not on a steep bit (> ~15 %)
            Vector3 ax = new Vector3(gx, 0, gz); if (ax.sqrMagnitude < 1e-4f) ax = new Vector3(1, 0, 0.4f); ax = new Vector3(-ax.z, 0, ax.x).normalized;
            Vector3 az = new Vector3(-ax.z, 0, ax.x);
            // a house and a barn beside it (the barn longer, lower), each a box with a pitched roof
            for (int b = 0; b < 2; b++)
            {
                Vector3 c = new Vector3(x, 0, z) + (b == 0 ? Vector3.zero : az * 16f + ax * 6f);
                c.y = GroundY(c.x, c.z) - 0.6f;
                float ex = b == 0 ? 6f + (float)rnd.NextDouble() * 2f : 10f + (float)rnd.NextDouble() * 4f, ez = b == 0 ? 4.5f : 5.5f, h = b == 0 ? 6.4f : 5.2f;
                var wc = walls[rnd.Next(walls.Length)] * (0.9f + 0.1f * (float)rnd.NextDouble()); wc.a = 1f;
                var rc = roofs[(b + rnd.Next(roofs.Length)) % roofs.Length];
                Box(props, c + Vector3.up * ((h - 1.5f) * 0.5f), ax, Vector3.up, az, ex, (h + 1.5f) * 0.5f, ez, wc); // (a plinth 1.5 m into the slope)
                Gable(props, c + Vector3.up * h, ax, az, ex + 0.5f, ez + 0.6f, ez * 0.75f, rc, wc);
            }
            Claim(new Vector3(x, 0, z), 26f); placed++;
        }
    }
    // a pitched roof along ax over a (2 ex) x (2 ez) plan: two slopes and the two gable triangles (wall colour)
    static void Gable(Buf b, Vector3 c, Vector3 ax, Vector3 az, float ex, float ez, float h, Color roof, Color wall)
    {
        Vector3 x = ax * ex, z = az * ez, r = Vector3.up * h;
        Quad(b, c - x - z, c + x - z, c + x + r, c - x + r, -az + Vector3.up, roof);
        Quad(b, c - x + z, c + x + z, c + x + r, c - x + r, az + Vector3.up, roof);
        Vector3 xi = ax * (ex - 0.5f);
        Tri(b, c + xi - z, c + xi + z, c + xi + r, ax, wall);
        Tri(b, c - xi - z, c - xi + z, c - xi + r, -ax, wall);
    }

    // ground a landmark will stand on (known before the town rows are built, so they leave room)
    public static bool Reserved(float x, float z, float r)
    {
        for (int k = 0; k < marks.Count; k++) { float dx = x - marks[k].c.x, dz = z - marks[k].c.z, rr = marks[k].r + r; if (marks[k].r > 0 && dx * dx + dz * dz < rr * rr) return true; }
        return false;
    }
    // free of landmarks and the ground they claimed (RealWorld's trees keep out)
    public static bool Free(float x, float z, float r) => !Taken(x, z, r) && !Reserved(x, z, r);
    static bool Taken(float x, float z, float r)
    {
        for (int k = 0; k < spots.Count; k++) { var s = spots[k]; float dx = x - s.x, dz = z - s.z, rr = s.r + r; if (dx * dx + dz * dz < rr * rr) return true; }
        return false;
    }

    // Where each landmark stands: found before the terrain is made, so the woods can leave a clearing for it.
    static void PlaceMarks(Track t)
    {
        var e = Cur; var bb = t.Bounds(); var rnd = new System.Random(23);
        if (e.marks == null) return;
        foreach (var m in e.marks)
            {
                // the real buildings stand there already (RealWorld.cs)
                if (RealWorld.HasBuildings && (m.kind == MarkKind.Casino || m.kind == MarkKind.Hotel || m.kind == MarkKind.Blocks)) continue;
                // where: the track point at s, then out to the chosen side
                int i = ((Mathf.RoundToInt(m.s / (float)t.ds) % t.N) + t.N) % t.N; var p = t.pts[i];
                Vector3 T = new Vector3((float)p.tx, 0, (float)p.ty).normalized, Nl = new Vector3((float)p.nx, 0, (float)p.ny).normalized;
                Vector3 c0 = new Vector3((float)p.x, 0, (float)p.y);
                int sg = m.side;
                if (sg == 2 || sg == -2)
                {
                    // inside / outside of the bend: from the mean curvature around the point
                    double k = 0; int win = Mathf.Max(2, Mathf.RoundToInt(40f / (float)t.ds));
                    for (int j = -win; j <= win; j++) k += t.pts[((i + j) % t.N + t.N) % t.N].curv;
                    int inside = k > 0 ? 1 : -1; // left-hand bend: the inside is on the left
                    sg = sg == 2 ? inside : -inside;
                }
                else if (sg == 0)
                {
                    // the side the pit buildings stand on (the inside of the circuit if there are none)
                    float probe = (float)t.width * 0.5f + (float)(t.def != null ? t.def.barrier : 9.3) + 16f;
                    Vector3 a = c0 + Nl * probe, b2 = c0 - Nl * probe;
                    if (Trackside.Blocked(a.x, a.z, 4f)) sg = 1;
                    else if (Trackside.Blocked(b2.x, b2.z, 4f)) sg = -1;
                    else sg = Vector3.Dot(Nl, new Vector3((float)(bb.minX + bb.maxX) * 0.5f, 0, (float)(bb.minY + bb.maxY) * 0.5f) - c0) > 0 ? 1 : -1;
                }
                Vector3 D = Nl * (sg == 9 || sg == 8 ? 1 : sg), c = c0 + D * m.off;
                if (sg == 8)
                {
                    D = Dir(m.s); T = new Vector3(D.z, 0, -D.x);
                    float half = (float)System.Math.Max(bb.maxX - bb.minX, bb.maxY - bb.minY) * 0.5f;
                    c = new Vector3((float)(bb.minX + bb.maxX) * 0.5f, 0, (float)(bb.minY + bb.maxY) * 0.5f) + D * (half * 0.75f + m.off);
                }
                if (sg == 9)
                {
                    // middle of the infield: the point furthest from the road near the circuit's centre of mass
                    double sx = 0, sy = 0; for (int j = 0; j < t.N; j++) { sx += t.pts[j].x; sy += t.pts[j].y; }
                    c = new Vector3((float)(sx / t.N), 0, (float)(sy / t.N)); float best = -1; var bc = c;
                    for (int q = 0; q < 200; q++)
                    {
                        var cand = c + new Vector3((float)(rnd.NextDouble() - 0.5) * 360f, 0, (float)(rnd.NextDouble() - 0.5) * 360f);
                        float cl = Mathf.Min(Clear(cand.x, cand.z), 90f) - (cand - c).magnitude * 0.08f;
                        if (cl > best) { best = cl; bc = cand; }
                    }
                    c = bc; var np = t.pts[t.Nearest(c.x, c.z).idx]; T = new Vector3((float)np.tx, 0, (float)np.ty).normalized; D = new Vector3(-T.z, 0, T.x);
                }
                else if (sg != 8 && m.kind != MarkKind.Bridge && m.kind != MarkKind.Blocks)
                {
                    // never on another leg of the track or on a stand: step further out until the ground is free
                    float need = m.kind == MarkKind.Wing ? 16f : m.kind == MarkKind.Casino || m.kind == MarkKind.Hotel ? 20f : 26f;
                    Vector3 cs = c;
                    for (int q = 0; q < 8 && (Clear(c.x, c.z) < need || Waterfront.InWater(c.x, c.z)); q++) c += D * 8f;
                    // still on the track (Adi, Dec 22: Red Hill's tower stood on the main straight after the lap was
                    // shortened, its spot now on another leg): the nearest free ground round the first spot, so it moves
                    // only just off the track (rings 4 m apart out to 120 m, 24 directions; nearest first)
                    if (Clear(c.x, c.z) < need || Waterfront.InWater(c.x, c.z))
                    {
                        bool got = false;
                        for (float rr = 4f; rr <= 120f && !got; rr += 4f)
                            for (int a = 0; a < 24 && !got; a++)
                            {
                                float an = a * (Mathf.PI * 2f / 24f);
                                var q2 = cs + new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)) * rr;
                                if (Clear(q2.x, q2.z) >= need && !Waterfront.InWater(q2.x, q2.z)) { c = q2; got = true; }
                            }
                    }
                }
                float rad = m.kind == MarkKind.Wheel ? 30 : m.kind == MarkKind.Casino ? 34 : m.kind == MarkKind.Hotel ? 26 : m.kind == MarkKind.Blocks ? 150 : m.kind == MarkKind.Wing ? 0 : 16;
                marks.Add(new Placed { m = m, c = c, T = T, D = D, i = i, sg = sg, r = rad });
            }
    }

    // ================================================================ landmarks, apartment blocks, yachts
    // "EnvProps": flat-coloured parts (one white material, colour in the vertex tint).
    // "EnvBlocks": walls with the town's window texture (the town rows' own material, so they batch together).
    public static void Props(Track t, Transform root, Transform late = null)
    {
        var e = Cur; var props = new Buf(); var blocks = new Buf();
        var bb = t.Bounds(); var rnd = new System.Random(19);
        bool low = WorldBuilder.Gfx <= 1;
        Color[] wallCols = e.walls ?? new[] { C(0.93f, 0.86f, 0.72f), C(0.90f, 0.74f, 0.62f), C(0.96f, 0.93f, 0.88f), C(0.86f, 0.80f, 0.66f) };

        foreach (var pm in marks)
            {
                var m = pm.m; Vector3 c = pm.c, T = pm.T, D = pm.D; int i = pm.i, sg = pm.sg;
                float gy = GroundY(c.x, c.z); c.y = gy;
                float tall = 20;
                switch (m.kind)
                {
                    case MarkKind.Tower: tall = Tower(props, c, T, D, m.size); Claim(c, 16); break;
                    case MarkKind.Wheel: tall = Wheel(props, c, T, D, m.size); Claim(c, 30); break;
                    case MarkKind.Wing: tall = Wing(props, t, i, sg, m.off, m.size); break;
                    case MarkKind.Sculpture: tall = Sculpture(props, c, T, D, m.size); Claim(c, 14); break;
                    case MarkKind.Casino: tall = Casino(props, blocks, c, T, D, m.size); Claim(c, 34); break;
                    case MarkKind.Hotel: tall = Hotel(props, blocks, c, T, D, m.size); Claim(c, 26); break;
                    case MarkKind.Bridge: tall = Bridge(props, t, i); break;
                    case MarkKind.Blocks:
                        {
                            // a small town: a dozen slabs and towers
                            int n = low ? 7 : 12; tall = 0;
                            for (int q = 0; q < n; q++)
                            {
                                var bc = c + T * ((q % 4 - 1.5f) * 62f + (float)rnd.NextDouble() * 20f) + D * ((q / 4) * 70f + (float)rnd.NextDouble() * 24f);
                                if (Waterfront.InWater(bc.x, bc.z) || Clear(bc.x, bc.z) < 60f && dist != null && bc.x > fx0 && bc.x < fx1 && bc.z > fz0 && bc.z < fz1) continue;
                                float h = (5 + rnd.Next(9)) * 3.2f; tall = Mathf.Max(tall, h);
                                Block(props, blocks, bc, T, D, 14 + (float)rnd.NextDouble() * 16f, 8 + (float)rnd.NextDouble() * 4f, h,
                                      wallCols[2] * (0.9f + 0.1f * (float)rnd.NextDouble()), C(0.55f, 0.55f, 0.56f));
                                Claim(bc, 22);
                            }
                            break;
                        }
                }
                Landmarks.Add(new Vector4(c.x, gy, c.z, tall));
            }

        // apartment blocks climbing the slope behind the town rows (Marina)
        if (e.blocks > 0 && dist != null && !RealWorld.HasBuildings)
        {
            int want = low ? e.blocks * 3 / 5 : e.blocks, placed = 0, tries = 0;
            while (placed < want && tries++ < want * 60)
            {
                float x = fx0 + 60 + (float)rnd.NextDouble() * (fx1 - fx0 - 120), z = fz0 + 60 + (float)rnd.NextDouble() * (fz1 - fz0 - 120);
                float d = Clear(x, z);
                if (d < e.flatTo + 16 || d > 370 || Waterfront.InWater(x, z) || Taken(x, z, 21f) || Trackside.Blocked(x, z, 16f)) continue;
                float w = 9 + (float)rnd.NextDouble() * 6f, dp = 7 + (float)rnd.NextDouble() * 3f; // half sizes
                // face the slope: the long side lies along the contour
                float gx = Lift(x + 6, z) - Lift(x - 6, z), gz = Lift(x, z + 6) - Lift(x, z - 6);
                Vector3 up = new Vector3(gx, 0, gz); if (up.sqrMagnitude < 1e-4f) up = new Vector3(1, 0, 0.3f); up = up.normalized;
                Vector3 along = new Vector3(-up.z, 0, up.x);
                if (Waterfront.InWater(x + along.x * w, z + along.z * w) || Waterfront.InWater(x - along.x * w, z - along.z * w)) continue;
                // the towers get taller up the hill, as in the real town
                int floors = e.floorsMin + 2 + rnd.Next(Mathf.Max(1, e.floorsMax - e.floorsMin)) + (rnd.NextDouble() < 0.14 ? 8 + rnd.Next(8) : 0);
                var col = wallCols[rnd.Next(wallCols.Length)] * (0.92f + 0.1f * (float)rnd.NextDouble()); col.a = 1;
                bool tile = rnd.NextDouble() < 0.3 && floors < 12;
                var c = new Vector3(x, GroundY(x, z), z);
                Block(props, blocks, c, along, up, w, dp, floors * 3.2f, col, tile ? C(0.62f, 0.34f, 0.25f) : C(0.60f, 0.59f, 0.57f));
                Claim(c, Mathf.Max(w, dp)); placed++;
            }
        }

        // yachts moored stern-to along the quay
        if (e.yachts && Waterfront.HasWater && t.def != null)
        {
            float step = low ? 34f : 20f, last = -1e9f; int rows = low ? 1 : 2;
            for (int i = 0; i < t.N; i++)
            {
                var p = t.pts[i];
                if (p.s < t.def.waterFrom || p.s > t.def.waterTo || p.s - last < step) continue;
                Vector3 c0 = new Vector3((float)p.x, 0, (float)p.y), Nl = new Vector3((float)p.nx, 0, (float)p.ny).normalized, T = new Vector3((float)p.tx, 0, (float)p.ty).normalized;
                Vector3 D = Waterfront.InWater(c0.x + Nl.x * 30, c0.z + Nl.z * 30) ? Nl : -Nl;
                bool any = false;
                for (int r = 0; r < rows; r++)
                {
                    float len = 9 + Hash(i, r, 3) * 13f, beam = len * 0.24f, at = 24 + r * 44 + len;
                    var c = c0 + D * at + T * ((Hash(i, r, 4) - 0.5f) * 6f);
                    bool wet = true;
                    for (int q = 0; q < 4 && wet; q++) { var k = c + D * ((q < 2 ? 1 : -1) * (len + 6)) + T * ((q % 2 == 0 ? 1 : -1) * (beam + 5)); wet = Waterfront.InWater(k.x, k.z) && !Waterfront.InTunnel(k.x, k.z); }
                    if (!wet || Hash(i, r, 5) < 0.15f) continue;
                    Yacht(props, c + Vector3.up * 1.0f, D, T, len, beam, Hash(i, r, 6));
                    any = true;
                }
                if (any) last = (float)p.s;
            }
        }

        AutoFill(props, blocks, wallCols); // the auto fill's models and buildings, Adi's buildings (MapEdits)
        Farms(props, rnd);
        Emit("EnvProps", props, WorldBuilder.Mat(WorldBuilder.BakeReady ? Color.white : C(0.85f, 0.84f, 0.80f), null, 0.1f), root);
        if (blocks.tri.Count > 0)
        {
            var mat = Scenery.TownMat != null && WorldBuilder.BakeReady ? Scenery.TownMat
                    : WorldBuilder.Mat(WorldBuilder.BakeReady ? Color.white : wallCols[0], Scenery.WindowTex(), 0.25f);
            // kept out of the light bake's shadow map (tall towers on the slope would make every shadow ray run its
            // full length and slow the track load), but lit by the bake like everything else
            Emit("EnvBlocks", blocks, mat, late != null ? late : root);
        }
    }
    static void Claim(Vector3 c, float r) { spots.Add(new Spot { x = c.x, z = c.z, r = r }); }

    // The auto fill (MapEdits.Auto, written by Tools/Scenery) and Adi's simple buildings (MapEdits.Cur.buildings):
    //  * auto models: checked against the trackside buildings, the water, steep ground, remove areas and claimed ground,
    //    and given their base height (the lowest ground under the footprint + y); Landmarks.Build draws the rest;
    //  * buildings, on a circuit without real map data (with it, MapEdits.Apply adds them to the map's buildings):
    //    roof 0 + kind 3 / 7 = a plain shed, other roof 0 = a block with the town's windows (EnvBlocks), roof > 0 =
    //    walls under a pitched roof (EnvProps, no new draw call); auto ones checked as the models.
    // Everything claims its ground, so the farms and trees placed after keep off it.
    static void AutoFill(Buf props, Buf blocks, Color[] wallCols)
    {
        var hand = MapEdits.Cur; var au = MapEdits.Auto; float lo;
        if (au != null)
            for (int i = 0; i < au.models.Count; i++)
            {
                var e = au.models[i]; e.skip = true;
                var m = global::Landmarks.Get(e.name); if (m == null) continue;
                float sc = e.scale > 0.01f ? e.scale : 1f, a = e.yaw * Mathf.Deg2Rad;
                Vector3 ax = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a)), az = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); // Euler(0, yaw, 0) * right / forward
                float hx = m.size.x * 0.5f * sc, hz = m.size.z * 0.5f * sc;
                Vector3 c = new Vector3(e.x, 0, e.z) + ax * (m.min.x * sc + hx) + az * (m.min.z * sc + hz); // footprint centre
                if (!SpotOk(c, ax, hx, hz, m.size.y * sc, true, out lo)) continue;
                e.skip = false; e.baseY = lo + e.y;
                Claim(c, Mathf.Max(hx, hz));
            }
        if (RealWorld.Active) return;
        int nh = hand != null ? hand.buildings.Count : 0, n = nh + (au != null ? au.buildings.Count : 0);
        Color[] roofs = { C(0.22f, 0.23f, 0.26f), C(0.50f, 0.25f, 0.18f), C(0.30f, 0.29f, 0.29f), C(0.58f, 0.57f, 0.55f) };
        for (int i = 0; i < n; i++)
        {
            bool auto = i >= nh; var b = auto ? au.buildings[i - nh] : hand.buildings[i];
            float w = Mathf.Max(1f, b.w), d = Mathf.Max(1f, b.d), h = Mathf.Max(2.5f, b.h), a = b.yaw * Mathf.Deg2Rad;
            Vector3 ax = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a)), az = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            if (w < d) { var sw = ax; ax = az; az = -sw; float tw = w; w = d; d = tw; } // the long side along ax (the ridge)
            float ex = w * 0.5f, ez = d * 0.5f; var c = new Vector3(b.x, 0, b.z);
            if (!SpotOk(c, ax, ex, ez, h, auto, out lo)) continue;
            c.y = lo;
            int hs = Mathf.Abs(Mathf.RoundToInt(b.x * 7f + b.z * 13f));
            Color wc = b.colour.a > 0.01f ? b.colour : wallCols[hs % wallCols.Length]; wc.a = 1f;
            if (b.roof == 0 && (b.kind == 3 || b.kind == 7))
            {
                Box(props, c + Vector3.up * ((h - 1.5f) * 0.5f), ax, Vector3.up, az, ex, (h + 1.5f) * 0.5f, ez, wc); // (a plinth 1.5 m into the ground)
                Box(props, c + Vector3.up * (h + 0.15f), ax, Vector3.up, az, ex + 0.25f, 0.15f, ez + 0.25f, roofs[3]); // roof edge
            }
            else if (b.roof == 0) Block(props, blocks, c, ax, az, ex, ez, h, wc, roofs[3]);
            else
            {
                float wall = h * 0.7f;
                Box(props, c + Vector3.up * ((wall - 1.5f) * 0.5f), ax, Vector3.up, az, ex, (wall + 1.5f) * 0.5f, ez, wc);
                Gable(props, c + Vector3.up * wall, ax, az, ex + 0.5f, ez + 0.6f, h - wall, roofs[hs % 3], wc);
            }
            Claim(c, Mathf.Max(ex, ez));
        }
    }
    // the ground under a footprint (centre c, half sizes ex along ax, ez across): lo = its lowest point; with check, also
    // whether it is free (remove areas, water, trackside buildings, claimed ground) and not too steep for its height
    static bool SpotOk(Vector3 c, Vector3 ax, float ex, float ez, float h, bool check, out float lo)
    {
        Vector3 az = new Vector3(-ax.z, 0, ax.x);
        lo = float.MaxValue; float hi = float.MinValue;
        for (int q = 0; q < 5; q++)
        {
            Vector3 p = q == 4 ? c : c + ax * (q % 2 == 0 ? ex : -ex) + az * (q < 2 ? ez : -ez);
            float g = GroundY(p.x, p.z); lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g);
        }
        if (!check) return true;
        float r = (ex + ez) * 0.5f;
        if (MapEdits.Removed(c.x, c.z) || Waterfront.InWater(c.x, c.z) || Trackside.Blocked(c.x, c.z, r) || !Free(c.x, c.z, r * 0.8f)) return false;
        return hi - lo <= Mathf.Max(2.5f, 0.3f * h);
    }

    // a block of flats: windowed walls (reaching down into the slope) and a flat or tiled roof
    static void Block(Buf props, Buf walls, Vector3 c, Vector3 ax, Vector3 az, float ex, float ez, float h, Color col, Color roof)
    {
        Vector3 x = ax * ex, z = az * ez, up = Vector3.up * h, dn = Vector3.down * 14f;
        Vector3[] k = { c - x - z, c + x - z, c + x + z, c - x + z };
        // the ground under the lowest corner, so no wall floats above the slope
        Color foot = col * 0.72f; foot.a = 1;
        for (int q = 0; q < 4; q++)
        {
            Vector3 a0 = k[q], a1 = k[(q + 1) % 4];
            float uu = Mathf.Max(1, Mathf.Round((a1 - a0).magnitude / 3.1f)), vv = Mathf.Round(h / 3.2f);
            Quad(walls, a0 + dn, a1 + dn, a1 + up, a0 + up, (a0 + a1) * 0.5f - c, foot, col, uu, vv + 4);
            // roof edge: a pale cornice 0.3 m proud with a shaded underside (uv 0 of the facade is plain plaster)
            Vector3 o = ((a0 + a1) * 0.5f - c); o.y = 0; o = o.normalized * 0.3f; var ed = (a1 - a0).normalized * 0.3f;
            var cc = Color.Lerp(col, Color.white, 0.45f); cc.a = 1;
            Vector3 c0 = a0 - ed + up + Vector3.down * 0.45f, c1 = a1 + ed + up + Vector3.down * 0.45f, k0 = a0 - ed + up + Vector3.up * 0.2f, k1 = a1 + ed + up + Vector3.up * 0.2f;
            Quad(walls, c0 + o, c1 + o, k1 + o, k0 + o, o, cc);
            Quad(walls, c0, c1, c1 + o, c0 + o, Vector3.down, cc);
            Quad(walls, k0, k1, k1 + o, k0 + o, Vector3.up, cc);
        }
        Quad(props, k[0] + up, k[1] + up, k[2] + up, k[3] + up, Vector3.up, roof);
    }

    // observation tower: twin lift shafts, a deck near the top, and a sweeping ribbon canopy down one side
    static float Tower(Buf b, Vector3 c, Vector3 T, Vector3 D, float size)
    {
        float h = 76f * size; Vector3 up = Vector3.up;
        Color white = C(0.90f, 0.90f, 0.88f), steel = C(0.62f, 0.64f, 0.67f), red = C(0.78f, 0.13f, 0.11f), glass = C(0.25f, 0.33f, 0.40f);
        Box(b, c + T * 2.4f + up * (h * 0.5f), T, up, D, 1.3f, h * 0.5f, 1.3f, white);
        Box(b, c - T * 2.4f + up * (h * 0.5f), T, up, D, 1.3f, h * 0.5f, 1.3f, white);
        // stair landings between the shafts
        for (int k = 1; k < 12; k++) Box(b, c + up * (h * k / 12f), T, up, D, 1.4f, 0.12f, 1.2f, steel, true);
        // the deck: a glazed box with a wide floor and roof
        Box(b, c + up * (h - 7.2f), T, up, D, 7.5f, 0.3f, 6f, white, true);
        Box(b, c + up * (h - 5.3f), T, up, D, 6.2f, 1.6f, 4.8f, glass);
        Box(b, c + up * (h - 3.4f), T, up, D, 7.8f, 0.3f, 6.3f, white, true);
        // the ribbon: a fan of red strips from the roof, arching out and down behind the tower
        const int N = 9;
        for (int s = -2; s <= 2; s++)
        {
            Vector3 prevA = Vector3.zero, prevB = Vector3.zero;
            for (int k = 0; k <= N; k++)
            {
                float u = (float)k / N, out2 = 5f + 26f * u * u, y = h - 2.6f - (h - 6f) * u * u * (0.55f + 0.45f * u), wdt = 0.35f + 0.5f * u;
                Vector3 mid2 = c - D * out2 + T * (s * (1.3f + 2.6f * u)) + up * y;
                Vector3 a = mid2 + T * wdt, a2 = mid2 - T * wdt;
                if (k > 0) Quad2(b, prevA, prevB, a2, a, red);
                prevA = a; prevB = a2;
            }
        }
        return h;
    }

    // big wheel: two rims on spokes, gondolas, A-frame legs
    static float Wheel(Buf b, Vector3 c, Vector3 T, Vector3 D, float size)
    {
        float r = 25f * size, hub = r + 4.5f; Vector3 up = Vector3.up, o = c + up * hub;
        Color white = C(0.90f, 0.90f, 0.90f), steel = C(0.70f, 0.72f, 0.75f);
        Color[] cab = { C(0.85f, 0.20f, 0.18f), C(0.95f, 0.78f, 0.16f), C(0.18f, 0.45f, 0.80f), C(0.20f, 0.62f, 0.35f), C(0.92f, 0.50f, 0.14f), C(0.93f, 0.93f, 0.90f) };
        const int N = 24;
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 off = D * (s * 1.5f);
            for (int k = 0; k < N; k++)
            {
                float a0 = k * Mathf.PI * 2 / N, a1 = (k + 1) * Mathf.PI * 2 / N;
                Vector3 d0 = T * Mathf.Cos(a0) + up * Mathf.Sin(a0), d1 = T * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                Quad2(b, o + off + d0 * (r - 0.9f), o + off + d1 * (r - 0.9f), o + off + d1 * r, o + off + d0 * r, white);
                if (k % 2 == 0)
                {
                    // spoke
                    Vector3 w = T * -Mathf.Sin(a0) + up * Mathf.Cos(a0);
                    Quad2(b, o + off - w * 0.25f, o + off + w * 0.25f, o + off + d0 * (r - 0.9f) + w * 0.25f, o + off + d0 * (r - 0.9f) - w * 0.25f, steel);
                }
            }
        }
        for (int k = 0; k < N; k += 2)
        {
            float a0 = (k + 0.5f) * Mathf.PI * 2 / N;
            Box(b, o + (T * Mathf.Cos(a0) + up * Mathf.Sin(a0)) * r - up * 1.6f, T, up, D, 1.3f, 1.2f, 1.3f, cab[(k / 2) % cab.Length], true);
        }
        Box(b, o, T, up, D, 1.4f, 1.4f, 2.6f, steel, true);
        // legs: two leaning posts each side
        for (int s = -1; s <= 1; s += 2)
            for (int q = -1; q <= 1; q += 2)
            {
                Vector3 foot = c + D * (s * 3.4f) + T * (q * hub * 0.42f), head = o + D * (s * 2.3f), ax = (head - foot).normalized;
                Vector3 sd = Vector3.Cross(ax, D).normalized;
                Box(b, (foot + head) * 0.5f - up * 0.5f, sd, ax, D, 0.55f, (head - foot).magnitude * 0.5f + 0.6f, 0.55f, white);
            }
        // a low station building under it
        Box(b, c + up * 2f, T, up, D, 9f, 2f, 5f, C(0.86f, 0.84f, 0.78f));
        return hub + r;
    }

    // long pit and paddock building with a folded, pointed roof (follows the pit straight)
    static float Wing(Buf b, Track t, int i0, int sg, float off, float size)
    {
        float L = 300f * size, depth = 24f, wallH = 13f; int n = Mathf.Max(6, Mathf.RoundToInt(L / 20f));
        Color white = C(0.90f, 0.91f, 0.92f), glass = C(0.20f, 0.28f, 0.36f), alu = C(0.74f, 0.77f, 0.80f), dark = C(0.30f, 0.32f, 0.35f);
        float tall = 0; Vector3 pf = Vector3.zero, pb = Vector3.zero, pr = Vector3.zero; float prevH = 0;
        Vector3 up = Vector3.up, first = Vector3.zero, D0 = Vector3.zero;
        for (int k = 0; k <= n; k++)
        {
            float s = -L * 0.5f + L * k / n; int i = ((i0 + Mathf.RoundToInt(s / (float)t.ds)) % t.N + t.N) % t.N; var p = t.pts[i];
            Vector3 c = new Vector3((float)p.x, 0, (float)p.y), D = new Vector3((float)p.nx, 0, (float)p.ny).normalized * sg;
            Vector3 f = c + D * (off - depth * 0.5f), bk = c + D * (off + depth * 0.5f);
            float gy = WorldBuilder.H(f.x, f.z); f.y = gy; bk.y = gy;
            // the roof's ridge rises and falls in folds, and sweeps up to a point at the far end
            float fold = (k % 2 == 0 ? 6.5f : 2.5f) + 9f * Mathf.Pow((float)k / n, 3f), rh = wallH + fold;
            Vector3 ridge = c + D * (off - depth * 0.1f) + up * (gy + rh);
            if (k == 0) { first = f; D0 = D; }
            if (k > 0)
            {
                // front: glass band between white bands; back wall; folded roof with a deep front overhang
                Quad(b, pf, f, f + up * 3.5f, pf + up * 3.5f, -D, white);
                Quad(b, pf + up * 3.5f, f + up * 3.5f, f + up * 10.5f, pf + up * 10.5f, -D, glass);
                Quad(b, pf + up * 10.5f, f + up * 10.5f, f + up * wallH, pf + up * wallH, -D, white);
                Quad(b, pb, bk, bk + up * wallH, pb + up * wallH, D, white);
                Vector3 e0 = pf - D * 5f + up * (wallH + 0.8f), e1 = f - D * 5f + up * (wallH + 0.8f);
                Quad(b, e0, e1, ridge, pr, up - D, alu);
                Quad(b, pb + up * wallH, bk + up * wallH, ridge, pr, up + D, alu);
                Quad(b, e0, e1, f + up * wallH, pf + up * wallH, -up, dark); // underside of the overhang
            }
            tall = Mathf.Max(tall, rh); pf = f; pb = bk; pr = ridge; prevH = rh;
            if (k % 3 == 0) Claim((f + bk) * 0.5f, 24);
        }
        // end walls
        Quad(b, first, first + D0 * depth, first + D0 * depth + up * wallH, first + up * wallH, -(pf - first), white);
        Quad(b, pf, pb, pb + up * wallH, pf + up * wallH, pf - first, white);
        Tri(b, pf + up * wallH, pb + up * wallH, pr, pf - first, glass);
        return tall;
    }

    // big abstract steel sculpture: an arch with a faceted form leaping off its crown
    static float Sculpture(Buf b, Vector3 c, Vector3 T, Vector3 D, float size)
    {
        float r = 9f * size; Vector3 up = Vector3.up;
        Color rust = C(0.46f, 0.27f, 0.17f), steel = C(0.55f, 0.56f, 0.58f);
        const int N = 10;
        for (int k = 0; k < N; k++)
        {
            float a0 = Mathf.PI * k / N, a1 = Mathf.PI * (k + 1) / N, am = (a0 + a1) * 0.5f;
            Vector3 d = T * Mathf.Cos(am) + up * Mathf.Sin(am), w = T * -Mathf.Sin(am) + up * Mathf.Cos(am);
            Box(b, c + d * r, d, w, D, 0.7f, r * Mathf.PI / N * 0.52f, 1.1f, rust, true);
        }
        // the form on top: two long faceted wedges, like something in mid-leap
        Vector3 o = c + up * (r + 0.6f);
        Vector3 nose = o + T * (r * 1.25f) + up * (r * 0.55f), tail = o - T * (r * 1.0f) + up * (r * 0.25f), back = o + up * (r * 0.75f), belly = o - up * 0.2f;
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 sd = D * (s * 1.5f);
            Tri(b, nose, back, belly + sd, sd + up, steel); Tri(b, back, tail, belly + sd, sd + up, steel);
            Tri(b, nose, belly, belly + sd, sd - up, steel); Tri(b, belly, tail, belly + sd, sd - up, steel);
        }
        Tri(b, nose + up * 0.2f, nose - T * 2.5f + D * 1.2f + up * (r * 0.4f), nose - T * 2.2f + D * 0.3f, D, rust);
        Tri(b, nose + up * 0.2f, nose - T * 2.5f - D * 1.2f + up * (r * 0.4f), nose - T * 2.2f - D * 0.3f, -D, rust);
        Box(b, c + up * 0.4f, T, up, D, r + 3f, 0.4f, 4f, C(0.62f, 0.62f, 0.60f));
        return r * 1.9f;
    }

    // Belle Epoque casino: a cream palace, two corner towers and a central dome with green copper roofs
    static float Casino(Buf props, Buf walls, Vector3 c, Vector3 T, Vector3 D, float size)
    {
        Color cream = C(0.95f, 0.90f, 0.78f), copper = C(0.36f, 0.56f, 0.50f), slate = C(0.42f, 0.44f, 0.47f), stone = C(0.84f, 0.80f, 0.70f);
        float ex = 30f * size, ez = 15f * size, h = 16f; Vector3 up = Vector3.up;
        Block(props, walls, c, T, D, ex, ez, h, cream, slate);
        // central pavilion with a dome, towards the square (the track side)
        Vector3 f = c - D * (ez * 0.55f);
        Block(props, walls, f, T, D, 9f, 9f, h + 5f, cream, copper);
        Pyramid(props, f + up * (h + 5f), T, D, 9f, 9f, 8f, copper);
        Box(props, f + up * (h + 14f), T, up, D, 0.9f, 1.6f, 0.9f, stone);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 tw = c + T * (s * (ex - 5f)) - D * (ez - 4f);
            Block(props, walls, tw, T, D, 4.5f, 4.5f, h + 9f, cream, copper);
            Pyramid(props, tw + up * (h + 9f), T, D, 4.5f, 4.5f, 7f, copper);
        }
        // entrance canopy and steps
        Box(props, c - D * (ez + 8.5f) + up * 4.6f, T, up, D, 8f, 0.25f, 3.2f, C(0.90f, 0.90f, 0.86f), true);
        Box(props, c - D * (ez + 8.5f) + up * 0.3f, T, up, D, 11f, 0.3f, 3.6f, stone);
        return h + 16f;
    }

    // grand hotel: a tall cream block with a grey mansard roof and corner turret
    static float Hotel(Buf props, Buf walls, Vector3 c, Vector3 T, Vector3 D, float size)
    {
        Color cream = C(0.96f, 0.93f, 0.85f), slate = C(0.40f, 0.43f, 0.48f);
        float ex = 24f * size, ez = 11f * size, h = 25.6f; Vector3 up = Vector3.up;
        Block(props, walls, c, T, D, ex, ez, h, cream, slate);
        // mansard: a truncated roof
        Vector3 x = T * ex, z = D * ez, x2 = T * (ex - 3f), z2 = D * (ez - 3f), a = c + up * h, t2 = c + up * (h + 4.5f);
        Quad(props, a - x - z, a + x - z, t2 + x2 - z2, t2 - x2 - z2, -D + up, slate); Quad(props, a + x + z, a - x + z, t2 - x2 + z2, t2 + x2 + z2, D + up, slate);
        Quad(props, a + x - z, a + x + z, t2 + x2 + z2, t2 + x2 - z2, T + up, slate); Quad(props, a - x + z, a - x - z, t2 - x2 - z2, t2 - x2 + z2, -T + up, slate);
        Quad(props, t2 - x2 - z2, t2 + x2 - z2, t2 + x2 + z2, t2 - x2 + z2, up, slate);
        Vector3 tw = c + T * (ex - 3f) - D * (ez - 3f);
        Block(props, walls, tw, T, D, 3.6f, 3.6f, h + 5f, cream, slate);
        Pyramid(props, tw + up * (h + 5f), T, D, 3.6f, 3.6f, 6f, slate);
        return h + 11f;
    }

    // the old banked oval crossing over the track: a tilted concrete deck on two piers, with earth ramps either side
    static float Bridge(Buf b, Track t, int i)
    {
        var p = t.pts[i]; Vector3 up = Vector3.up;
        Vector3 c = new Vector3((float)p.x, WorldBuilder.H(p.x, p.y), (float)p.y), T = new Vector3((float)p.tx, 0, (float)p.ty).normalized, D = new Vector3((float)p.nx, 0, (float)p.ny).normalized;
        float half = (float)t.width * 0.5f + (float)(t.def != null ? t.def.barrier : 9.3) + 3.5f, wide = 7f, clear = 6.2f;
        Color conc = C(0.62f, 0.61f, 0.58f), dark = C(0.44f, 0.44f, 0.43f), moss = C(0.40f, 0.45f, 0.33f);
        // deck: tilted across its width like the banking it carries
        Vector3 tilt = (T + up * 0.35f).normalized, nrm = Vector3.Cross(D, tilt).normalized; if (nrm.y < 0) nrm = -nrm;
        Vector3 dc = c + up * (clear + 2.2f);
        Box(b, dc, D, nrm, tilt, half + 3f, 0.6f, wide, conc, true);
        Box(b, dc + nrm * 1.1f + tilt * wide, D, nrm, tilt, half + 3f, 0.55f, 0.2f, dark); // crash rail along the top edge
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 pc = c + D * (s * (half + 1.2f));
            Box(b, pc + up * (clear * 0.5f + 0.6f), D, up, T, 1.2f, clear * 0.5f + 1.2f, wide * 0.8f, dark);
            // the banking carries on beyond the track as a grassed-over concrete ramp
            Vector3 a0 = pc + D * (s * 1.2f), a1 = a0 + D * (s * 46f);
            Vector3 lo0 = a0 - T * wide + up * (clear - 0.2f), hi0 = a0 + T * wide + up * (clear + 4.6f), lo1 = a1 - T * wide + up * 0.3f, hi1 = a1 + T * wide + up * 2.6f;
            Quad(b, lo0, hi0, hi1, lo1, up, conc, moss);
            Quad(b, a0 - T * wide, a1 - T * wide, lo1, lo0, -T, dark); Quad(b, a0 + T * wide, a1 + T * wide, hi1, hi0, T, dark);
            Claim((a0 + a1) * 0.5f, 26);
        }
        return clear + 6f;
    }

    // motor yacht: hull, two decks, dark glass band
    static void Yacht(Buf b, Vector3 c, Vector3 F, Vector3 S, float len, float beam, float seed)
    {
        Vector3 up = Vector3.up;
        // (from above a marina was rows of identical white blocks: real ones mix navy, charcoal and silver hulls, warm teak
        // decks and grey sun-deck tops; colours only, the same triangles)
        Color hull = seed > 0.86f ? C(0.14f, 0.18f, 0.28f) : seed > 0.78f ? C(0.24f, 0.25f, 0.27f) : seed > 0.7f ? C(0.66f, 0.68f, 0.70f) : C(0.94f, 0.94f, 0.93f);
        Color white = C(0.95f, 0.95f, 0.94f), glass = C(0.13f, 0.17f, 0.22f), teak = C(0.60f, 0.44f, 0.30f);
        Color lid = (seed * 7.3f) % 1f < 0.5f ? C(0.80f, 0.81f, 0.82f) : white;
        float hh = 0.9f + len * 0.05f;
        // hull with a pointed bow (towards open water)
        Vector3 s0 = c - F * len, bow = c + F * len, m = c + F * (len * 0.45f);
        Vector3 x = S * beam, top = up * (hh * 2);
        Quad(b, s0 - x, m - x, m - x + top, s0 - x + top, -S, hull); Quad(b, s0 + x, m + x, m + x + top, s0 + x + top, S, hull);
        Quad(b, s0 - x, s0 + x, s0 + x + top, s0 - x + top, -F, hull);
        Quad(b, m - x, bow, bow + top * 1.15f, m - x + top, -S + F, hull); Quad(b, m + x, bow, bow + top * 1.15f, m + x + top, S + F, hull);
        Quad(b, s0 - x + top, s0 + x + top, m + x + top, m - x + top, up, teak); // deck
        Tri(b, m - x + top, m + x + top, bow + top * 1.15f, up, white);
        Box(b, c - F * (len * 0.1f) + up * (hh * 2 + 0.8f), F, up, S, len * 0.45f, 0.8f, beam * 0.78f, glass);
        Box(b, c - F * (len * 0.1f) + up * (hh * 2 + 1.75f), F, up, S, len * 0.5f, 0.15f, beam * 0.85f, lid, true);
        if (len > 13) Box(b, c - F * (len * 0.15f) + up * (hh * 2 + 2.7f), F, up, S, len * 0.25f, 0.8f, beam * 0.6f, (seed * 13.1f) % 1f < 0.4f ? teak : white);
    }
}
