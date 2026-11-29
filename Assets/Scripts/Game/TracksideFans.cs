// TracksideFans.cs — 3D spectators behind the catch fences, built by code (no model files, no textures).
//
// Adi, 29 Nov: "instead of making the spectators 2D, let's make them 3D using the lightweight code". The cut-out cards
// (Trackside.SpectatorsSaw / Standing) are replaced by little people made the same way as the code-built driver
// (Tools/People2/driver_code.py on claude/driver-code): smooth lofted tubes of elliptical rings along a body chain
// (legs, torso, arms, neck + head), coloured per vertex by region (shoes, trousers or bare legs, shirt, skin, hair or a
// cap), every one different (height, build, clothes, pose, facing).
//
// Cost (load time only, nothing per frame on the CPU):
//  * two meshes per ~15-20 m block of fans, switched by the engine's LODGroup (screen height): near ~135 triangles a
//    person (out to ~45 m on High, ~32 m on Medium), far ~45 triangles (out to ~400 m, then culled);
//  * merged per block, one material for all of them: opaque, no texture read, no alpha test (the cards were alpha
//    tested after the opaque world, so the fans are cheaper per pixel than before);
//  * lit by the light bake like the world (sun, sky, shade of the trees and stands, contact shade at the feet), kept out
//    of the bake's shadow map (built under Trackside.Late);
//  * idle movement in the vertex shader (Baked.shader F2_FANS): a slow sway, breathing, raised arms pumping; uv2 =
//    (phase, height share, arm weight).
// Low graphics level: none (as before). Without the light bake (old phones) they are hidden, like the cards were.
using System.Collections.Generic;
using UnityEngine;

public static class TracksideFans
{
    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Color> col = new List<Color>();
        public readonly List<Vector3> anim = new List<Vector3>();
        public readonly List<int> tri = new List<int>();
        public readonly List<int> start = new List<int>();   // first vertex of every person
        public readonly List<Vector3> foot = new List<Vector3>(); // their foot point (x, base y, z)
        public readonly List<int> tstart = new List<int>();  // first triangle index of every person
        public readonly List<int> idx = new List<int>();     // the track point they stand beside (Cull's lines of sight)
    }
    class Block { public readonly MB near = new MB(), far = new MB(); public int segs; }
    class FitInfo { public Mesh mesh; public int[] start, tstart, idx; public Vector3[] foot; public Color[] tint; public Renderer r; public FitInfo far; }

    static readonly List<Block> blocks = new List<Block>();
    static Block cur;
    static readonly List<FitInfo> fits = new List<FitInfo>();
    static readonly List<Renderer> rs = new List<Renderer>();
    static readonly List<LODGroup> groups = new List<LODGroup>();
    static Material mat;
    static bool high;
    public static int People, NearTris, FarTris;

    const int SegsPerBlock = 3;

    public static void Begin(bool isHigh)
    {
        blocks.Clear(); cur = null; fits.Clear(); rs.Clear(); groups.Clear(); mat = null; high = isHigh;
        People = NearTris = FarTris = 0;
    }

    static float Rnd(int i, int s) { float x = Mathf.Sin(i * 12.9898f + s * 78.233f) * 43758.5453f; return x - Mathf.Floor(x); }

    // ---------------------------------------------------------------- placement
    // fans along a stretch a..b behind the fence (D: out from the track, T: the direction of travel), feet at height y.
    // rows: 2 = a front row and a patchy row behind it. band 1 = an excited stretch (more of them cheering).
    public static void Segment(Vector3 a, Vector3 b, float y, Vector3 D, Vector3 T, int band, int seed, int idx, int rows = 2)
    {
        if (cur == null) { cur = new Block(); blocks.Add(cur); }
        Vector3 up = Vector3.up;
        D.y = 0f; D.Normalize(); T.y = 0f; T.Normalize();
        float len = (b - a).magnitude;
        for (int row = 0; row < rows; row++)
        {
            float gap = row == 0 ? 0.6f : 0.66f, fill = row == 0 ? 0.88f : 0.58f;
            int n = Mathf.Max(1, Mathf.FloorToInt(len / gap));
            for (int k = 0; k < n; k++)
            {
                int h = seed * 131 + row * 977 + k * 7;
                if (Rnd(h, 1) > fill) continue;
                float f = (k + 0.5f + (Rnd(h, 2) - 0.5f) * 0.5f) / n;
                Vector3 p = Vector3.Lerp(a, b, f) + D * (row * 0.62f + (Rnd(h, 3) - 0.5f) * 0.22f) + up * (y + row * 0.04f);
                // facing: the track, turned towards the cars coming up it (they come from -T), each a little different;
                // a few look the other way (after the cars that have gone by)
                float yaw = Rnd(h, 4) < 0.15f ? -0.5f - 0.3f * Rnd(h, 5) : 0.25f + 0.35f * Rnd(h, 5) + (Rnd(h, 6) - 0.5f) * 0.3f;
                Vector3 fw = (-D * Mathf.Cos(yaw) - T * Mathf.Sin(yaw)).normalized;
                Person(cur, p, fw, h, band, idx);
            }
        }
        if (++cur.segs >= SegsPerBlock) cur = null;
    }

    // a group of fans ends: the next one starts its own block
    public static void EndGroup() { cur = null; }

    // ---------------------------------------------------------------- the people
    // albedo (the trackside atlas' painted swatches are of the same order)
    static readonly Color[] Shirts =
    {
        new Color(0.80f, 0.80f, 0.78f), new Color(0.06f, 0.06f, 0.07f), new Color(0.62f, 0.06f, 0.05f), new Color(0.70f, 0.08f, 0.06f),
        new Color(0.06f, 0.09f, 0.22f), new Color(0.80f, 0.36f, 0.05f), new Color(0.85f, 0.70f, 0.10f), new Color(0.28f, 0.48f, 0.74f),
        new Color(0.08f, 0.32f, 0.15f), new Color(0.40f, 0.40f, 0.42f), new Color(0.72f, 0.40f, 0.50f), new Color(0.34f, 0.05f, 0.08f),
        new Color(0.62f, 0.06f, 0.05f), new Color(0.80f, 0.80f, 0.78f), new Color(0.10f, 0.20f, 0.45f), new Color(0.55f, 0.55f, 0.50f),
    };
    static readonly Color[] Trousers =
    {
        new Color(0.12f, 0.16f, 0.28f), new Color(0.07f, 0.09f, 0.15f), new Color(0.05f, 0.05f, 0.06f), new Color(0.44f, 0.39f, 0.29f),
        new Color(0.28f, 0.28f, 0.30f), new Color(0.15f, 0.20f, 0.33f), new Color(0.20f, 0.22f, 0.16f),
    };
    static readonly Color[] Shoes = { new Color(0.78f, 0.78f, 0.76f), new Color(0.05f, 0.05f, 0.05f), new Color(0.30f, 0.28f, 0.27f), new Color(0.25f, 0.16f, 0.10f) };
    static readonly Color[] Skins =
    {
        new Color(0.78f, 0.58f, 0.46f), new Color(0.70f, 0.50f, 0.38f), new Color(0.58f, 0.40f, 0.28f),
        new Color(0.42f, 0.28f, 0.18f), new Color(0.26f, 0.17f, 0.11f), new Color(0.82f, 0.64f, 0.52f),
    };
    static readonly Color[] Hairs =
    {
        new Color(0.04f, 0.035f, 0.03f), new Color(0.09f, 0.06f, 0.04f), new Color(0.20f, 0.13f, 0.07f),
        new Color(0.55f, 0.44f, 0.26f), new Color(0.48f, 0.47f, 0.45f), new Color(0.30f, 0.15f, 0.07f),
    };

    // the current person's frame: origin at the feet, R right, U up, F forward (towards the track), scale s
    static Vector3 pO, pR, pU, pF; static float pS, pPh;
    static Vector3 L(float x, float y, float z) { return pO + pR * (x * pS) + pU * (y * pS) + pF * (z * pS); }

    // arm poses: elbow and hand (x on the person's own side, so mirrored for the left arm), arm-pump weight
    // 0 down, 1 hands in front (pockets, crossed), 2 raised (cheering), 3 waving (out and up), 4 phone / camera up
    static void ArmPose(int pose, float sx, out Vector3 el, out Vector3 ha, out bool pump)
    {
        switch (pose)
        {
            case 1: el = new Vector3(sx + 0.03f, 1.14f, -0.02f); ha = new Vector3(0.10f, 0.98f, 0.12f); pump = false; break;
            case 2: el = new Vector3(sx + 0.10f, 1.66f, 0.05f); ha = new Vector3(sx + 0.06f, 1.94f, 0.09f); pump = true; break;
            case 3: el = new Vector3(sx + 0.22f, 1.52f, 0.04f); ha = new Vector3(sx + 0.26f, 1.83f, 0.06f); pump = true; break;
            case 4: el = new Vector3(sx + 0.02f, 1.18f, 0.16f); ha = new Vector3(0.05f, 1.44f, 0.32f); pump = false; break;
            default: el = new Vector3(sx + 0.035f, 1.14f, -0.01f); ha = new Vector3(sx + 0.025f, 0.86f, 0.02f); pump = false; break;
        }
    }

    static void Person(Block blk, Vector3 foot, Vector3 fw, int h, int band, int idx)
    {
        pO = foot; pU = Vector3.up; pF = fw; pR = Vector3.Cross(pU, pF).normalized;
        bool woman = Rnd(h, 10) < 0.4f;
        pS = (woman ? 0.93f : 1f) * (0.94f + 0.12f * Rnd(h, 11)); // ~1.62-1.90 m
        float w = 0.9f + 0.25f * Rnd(h, 12);                      // build
        pPh = Rnd(h, 13);
        Color shirt = Shirts[(int)(Rnd(h, 14) * Shirts.Length) % Shirts.Length] * (0.9f + 0.2f * Rnd(h, 15));
        Color trou = Trousers[(int)(Rnd(h, 16) * Trousers.Length) % Trousers.Length];
        Color shoe = Shoes[(int)(Rnd(h, 17) * Shoes.Length) % Shoes.Length];
        Color skin = Skins[(int)(Rnd(h, 18) * Skins.Length) % Skins.Length];
        Color hair = Hairs[(int)(Rnd(h, 19) * Hairs.Length) % Hairs.Length];
        bool shorts = Rnd(h, 20) < 0.28f, shortSleeves = Rnd(h, 21) < 0.55f, cap = Rnd(h, 22) < 0.3f, longHair = woman && Rnd(h, 23) < 0.6f;
        if (shorts && Rnd(h, 24) < 0.5f) trou = new Color(0.40f, 0.36f, 0.27f);
        Color capC = Shirts[(int)(Rnd(h, 25) * Shirts.Length) % Shirts.Length];
        Color top = cap ? capC : hair;
        // pose of each arm (more cheering on an excited stretch)
        float r = Rnd(h, 26), cheer = band == 1 ? 0.35f : 0.07f, wave = band == 1 ? 0.2f : 0.08f;
        int poseR, poseL;
        if (r < cheer) { poseR = 2; poseL = Rnd(h, 27) < 0.75f ? 2 : 0; }
        else if (r < cheer + wave) { poseR = 3; poseL = 0; }
        else if (r < cheer + wave + 0.12f) { poseR = 4; poseL = 1; }
        else if (r < cheer + wave + 0.32f) { poseR = 1; poseL = 1; }
        else { poseR = 0; poseL = 0; }
        if (Rnd(h, 28) < 0.5f) { int t = poseR; poseR = poseL; poseL = t; if (poseL == 4) { poseL = 1; poseR = 4; } }

        float hip = woman ? 0.18f : 0.165f, waist = woman ? 0.135f : 0.155f, chest = woman ? 0.17f : 0.19f, sh = woman ? 0.175f : 0.205f;
        float sx = sh * w - 0.03f;

        // ---------------- near: ~135 triangles
        var m = blk.near; m.start.Add(m.v.Count); m.foot.Add(foot); m.tstart.Add(m.tri.Count); m.idx.Add(idx);
        int t0 = m.tri.Count;
        for (int sd = -1; sd <= 1; sd += 2)
        {
            float lx = sd * 0.095f * w;
            Color low = shorts ? skin : trou;
            Tube(m, 4, Mathf.PI * 0.25f, pR,
                 new[] { L(lx, 0.05f, 0.05f), L(lx * 1.02f, 0.50f, 0.01f), L(lx, 0.88f, 0f) },
                 new[] { 0.055f, 0.058f, 0.088f * w }, new[] { 0.125f, 0.064f, 0.098f },
                 new[] { shoe, low, trou }, null, null, Vector3.zero, trou, -1f);
        }
        // torso: hips, waist, chest, shoulders, closed by a sloping cap to the neck
        Tube(m, 6, Mathf.PI / 6f, pR,
             new[] { L(0f, 0.84f, 0f), L(0f, 1.02f, 0.005f), L(0f, 1.28f, 0.01f), L(0f, 1.43f, -0.005f) },
             new[] { hip * w, waist * w, chest * w, sh * w }, new[] { 0.11f, 0.10f, woman ? 0.125f : 0.12f, 0.095f },
             new[] { shirt, shirt, shirt, shirt }, null, null, L(0f, 1.50f, -0.005f), shirt, 0f);
        // neck and head: skin in front, hair (or a cap) at the back and on top
        Tube(m, 5, Mathf.PI / 5f, pR,
             new[] { L(0f, 1.44f, 0f), L(0f, 1.565f, 0.012f), L(0f, 1.665f, 0.004f), L(0f, 1.755f, -0.004f) },
             new[] { 0.05f, 0.066f, 0.079f, 0.071f }, new[] { 0.052f, 0.078f, 0.094f, 0.085f },
             new[] { skin, skin, skin, top }, new[] { skin, longHair ? hair : skin, hair, top }, null, L(0f, 1.805f, -0.01f), top, 0f);
        // arms: shoulder, elbow, wrist, closed by the hand
        for (int sd = -1; sd <= 1; sd += 2)
        {
            Vector3 el, ha; bool pump; ArmPose(sd > 0 ? poseR : poseL, sx, out el, out ha, out pump);
            Vector3 shp = L(sd * sx, 1.40f, 0f), elp = L(sd * el.x, el.y, el.z), hap = L(sd * ha.x, ha.y, ha.z);
            Vector3 dir = (hap - elp).normalized;
            Color sleeve = shortSleeves ? Color.Lerp(shirt, skin, 0.65f) : shirt;
            Tube(m, 4, Mathf.PI * 0.25f, pF,
                 new[] { shp, elp, hap }, new[] { 0.052f * w, 0.041f, 0.032f }, new[] { 0.052f, 0.041f, 0.032f },
                 new[] { shirt, sleeve, shortSleeves ? skin : shirt }, null, pump ? new[] { 0f, 0.55f, 1f } : null, hap + dir * (0.095f * pS), skin, pump ? 1.1f : 0f);
        }
        NearTris += (m.tri.Count - t0) / 3;

        // ---------------- far: ~45 triangles, the same colours where they show
        var q = blk.far; q.start.Add(q.v.Count); q.foot.Add(foot); q.tstart.Add(q.tri.Count); q.idx.Add(idx);
        t0 = q.tri.Count;
        Color legs = shorts ? Color.Lerp(trou, skin, 0.5f) : trou;
        Tube(q, 4, Mathf.PI * 0.25f, pR,
             new[] { L(0f, 0.02f, 0.03f), L(0f, 0.84f, 0f), L(0f, 0.93f, 0.005f), L(0f, 1.42f, 0f), L(0f, 1.52f, 0f), L(0f, 1.67f, 0.005f) },
             new[] { 0.17f * w, 0.185f * w, 0.17f * w, sh * w * 1.04f, 0.055f, 0.08f }, new[] { 0.13f, 0.11f, 0.105f, 0.10f, 0.055f, 0.092f },
             new[] { legs, trou, shirt, shirt, skin, skin }, new[] { legs, trou, shirt, shirt, skin, hair }, null, L(0f, 1.80f, -0.01f), top, 0f);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            int pose = sd > 0 ? poseR : poseL; if (pose != 2 && pose != 3) continue; // raised arms only: the rest hide in the body
            Vector3 el, ha; bool pump; ArmPose(pose, sx, out el, out ha, out pump);
            Vector3 shp = L(sd * sx, 1.40f, 0f), hap = L(sd * ha.x, ha.y, ha.z);
            Tube(q, 3, 0f, pF, new[] { shp, L(sd * el.x, el.y, el.z) }, new[] { 0.05f, 0.04f }, new[] { 0.05f, 0.04f },
                 new[] { shirt, shortSleeves ? skin : shirt }, null, new[] { 0f, 0.55f }, hap, skin, 1.1f);
        }
        FarTris += (q.tri.Count - t0) / 3;
        People++;
    }

    // rings of C vertices round the chain c[] (ellipse radii ru along the hint direction, rw across it), colour per ring
    // (colB: the back half, for the head), arm-pump weight per ring; closed at the end by an apex vertex when capPump >= 0
    // (its own pump weight). Faces are wound outward (away from the chain).
    static void Tube(MB m, int C, float off, Vector3 hint, Vector3[] c, float[] ru, float[] rw, Color[] colF, Color[] colB, float[] pump,
                     Vector3 apex, Color apexCol, float capPump)
    {
        int n = c.Length, b0 = m.v.Count;
        for (int k = 0; k < n; k++)
        {
            Vector3 ax = (c[Mathf.Min(k + 1, n - 1)] - c[Mathf.Max(k - 1, 0)]).normalized;
            Vector3 u = hint - ax * Vector3.Dot(hint, ax);
            if (u.sqrMagnitude < 1e-6f) u = Vector3.Cross(ax, pR);
            u.Normalize();
            Vector3 wv = Vector3.Cross(ax, u).normalized;
            for (int j = 0; j < C; j++)
            {
                float th = off + 2f * Mathf.PI * j / C, ca = Mathf.Cos(th), sa = Mathf.Sin(th);
                Vector3 d = u * (ru[k] * ca) + wv * (rw[k] * sa);
                Vector3 p = c[k] + d * pS;
                bool back = colB != null && Vector3.Dot(d, pF) < -0.15f * Mathf.Max(ru[k], rw[k]);
                Add(m, p, back ? colB[k] : colF[k], pump != null ? pump[k] : 0f);
            }
        }
        for (int k = 0; k + 1 < n; k++)
        {
            Vector3 mid = (c[k] + c[k + 1]) * 0.5f;
            for (int j = 0; j < C; j++)
            {
                int a0 = b0 + k * C + j, a1 = b0 + k * C + (j + 1) % C, d0 = a0 + C, d1 = a1 + C;
                Tri(m, a0, d0, d1, mid); Tri(m, a0, d1, a1, mid);
            }
        }
        if (capPump >= 0f)
        {
            int ap = m.v.Count, last = b0 + (n - 1) * C;
            Add(m, apex, apexCol, capPump);
            Vector3 inner = c[n - 1] - (apex - c[n - 1]);
            for (int j = 0; j < C; j++) Tri(m, ap, last + j, last + (j + 1) % C, inner);
        }
    }

    static void Add(MB m, Vector3 p, Color col, float pump)
    {
        float h01 = Mathf.Clamp01(Vector3.Dot(p - pO, pU) / (1.8f * pS));
        m.v.Add(p); m.col.Add(col); m.anim.Add(new Vector3(pPh, h01, pump));
    }

    // a triangle facing away from 'centre' (Unity: RecalculateNormals gives Cross(b - a, c - a))
    static void Tri(MB m, int a, int b, int c, Vector3 centre)
    {
        Vector3 A = m.v[a], B = m.v[b], Cc = m.v[c];
        Vector3 nn = Vector3.Cross(B - A, Cc - A);
        if (nn.sqrMagnitude < 1e-12f) return;
        if (Vector3.Dot(nn, (A + B + Cc) / 3f - centre) >= 0f) { m.tri.Add(a); m.tri.Add(b); m.tri.Add(c); }
        else { m.tri.Add(a); m.tri.Add(c); m.tri.Add(b); }
    }

    // ---------------------------------------------------------------- meshes (Trackside.Build's emit step)
    public static void Emit(Transform parent)
    {
        if (blocks.Count == 0) return;
        mat = WorldBuilder.Mat(Color.white, null, 0.1f);
        mat.name = "Fans";
        var holder = new GameObject("Fans").transform; holder.SetParent(parent, false);
        int k = 0;
        foreach (var blk in blocks)
        {
            if (blk.near.tri.Count == 0) continue;
            var go = new GameObject("Fans_" + k++); go.transform.SetParent(holder, false);
            var r0 = Make(blk.near, "FansNear", go.transform);
            var r1 = Make(blk.far, "FansFar", go.transform);
            fits[fits.Count - 2].far = fits[fits.Count - 1];
            var lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.5f, new[] { r0 }), new LOD(0.01f, new[] { r1 }) });
            groups.Add(lg);
        }
        blocks.Clear(); cur = null;
        Debug.Log("Trackside fans 3D: " + People + " people in " + groups.Count + " blocks, " + NearTris + " near / " + FarTris + " far triangles");
    }

    static Renderer Make(MB b, string name, Transform parent)
    {
        var mesh = new Mesh { name = name };
        if (b.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(b.v);
        mesh.SetUVs(2, b.anim); // (channel 2: static batching may use channel 1 for lightmaps)
        mesh.SetTriangles(b.tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        rs.Add(r);
        fits.Add(new FitInfo { mesh = mesh, start = b.start.ToArray(), tstart = b.tstart.ToArray(), idx = b.idx.ToArray(), foot = b.foot.ToArray(), tint = b.col.ToArray(), r = r });
        return r;
    }

    // after Drape (every vertex raised by the height field under it): each person stands upright on the land under
    // its feet instead (one shift per person, so nobody leans on a bank). land(x, z) = the land's height, NaN unknown.
    public static void Fit(System.Func<float, float, float> land)
    {
        int moved = 0; float most = 0f;
        foreach (var f in fits)
        {
            var v = f.mesh.vertices;
            for (int p = 0; p < f.start.Length; p++)
            {
                int s = f.start[p], e = p + 1 < f.start.Length ? f.start[p + 1] : v.Length;
                var ft = f.foot[p];
                float gH = WorldBuilder.H(ft.x, ft.z), g = land != null ? land(ft.x, ft.z) : float.NaN;
                float ground = float.IsNaN(g) ? gH : Mathf.Clamp(Mathf.Max(g, gH) - 0.03f, gH - 2f, gH + 10f);
                for (int i = s; i < e; i++) v[i].y += ground - WorldBuilder.H(v[i].x, v[i].z);
                most = Mathf.Max(most, Mathf.Abs(ground - gH)); moved++;
            }
            f.mesh.vertices = v; f.mesh.RecalculateNormals(); f.mesh.RecalculateBounds();
        }
        if (moved > 0) Debug.Log("Trackside fans 3D: " + moved + " people stood on the land, largest lift " + most.ToString("0.0") + " m");
    }

    // Adi, 29 Nov: "if they are not visible, just remove them". After LightBake.AddOccluders (the roof map holds the
    // tallest thing in every cell: barriers, ad boards, hedges, tree crowns, stands; the fans and the see-through catch
    // fence are not in it), every person is tested from a car's eyes on the track beside and behind them (as the cars
    // come up to them) and a little past them: if no line from those eyes to their chest or head clears the roof map,
    // nobody racing can see them and they are taken out of both meshes before the bake (load time only).
    static readonly float[] ViewBack = { 0f, -25f, -50f, -90f, -140f, 30f };
    static readonly float[] ViewLat = { 0f, 0.5f, -0.5f }; // share of the half width towards the fans (+) / away (-)
    public static void Cull(FormulaSim.Track t)
    {
        if (!LightBake.Active || t == null || fits.Count == 0) return;
        int N = t.N; float ds = (float)t.ds; int kept = 0, gone = 0;
        foreach (var f in fits)
        {
            if (f.far == null) continue; // (the near mesh of each pair decides for both)
            int n = f.start.Length; var keep = new bool[n];
            for (int p = 0; p < n; p++)
            {
                keep[p] = Visible(t, N, ds, f.foot[p], f.idx[p]);
                if (!keep[p] && diag++ % 150 == 0) // (load-time diagnostics: a sample of the blocked lines)
                    Debug.Log("Trackside fans 3D: hidden at " + f.foot[p].ToString("0.0") + " H " + WorldBuilder.H(f.foot[p].x, f.foot[p].z).ToString("0.0") + ": last block " + lastBlock.x.ToString("0.0") + " m before them, top " + lastBlock.y.ToString("0.00") + ", line " + lastBlock.z.ToString("0.00") + ", eye " + lastBlock.w.ToString("0.00"));
                if (keep[p]) kept++; else gone++;
            }
            Strip(f, keep); Strip(f.far, keep);
        }
        Debug.Log("Trackside fans 3D: " + kept + " people seen from the track, " + gone + " hidden ones removed");
    }

    static bool Visible(FormulaSim.Track t, int N, float ds, Vector3 foot, int idx)
    {
        float ground = foot.y;
        for (int b = 0; b < ViewBack.Length; b++)
        {
            int i = ((idx + Mathf.RoundToInt(ViewBack[b] / ds)) % N + N) % N;
            var tp = t.pts[i];
            Vector3 c = new Vector3((float)tp.x, 0f, (float)tp.y);
            Vector3 side = new Vector3(foot.x - c.x, 0f, foot.z - c.z);
            float dist = side.magnitude; if (dist < 1f) continue;
            // across the track at this point, towards the fans' side
            Vector3 nrm = new Vector3(-(float)tp.ty, 0f, (float)tp.tx).normalized;
            if (Vector3.Dot(nrm, side) < 0f) nrm = -nrm;
            for (int l = 0; l < ViewLat.Length; l++)
            {
                Vector3 e = c + nrm * (ViewLat[l] * 5f);
                // the road's height there: the roof map's top (the road surface itself; on a real-world map the land
                // and road are not at the height field), unless something high is over the road (a gantry, a bridge)
                float hf = WorldBuilder.H(e.x, e.z), rt = LightBake.RoofAt(e.x, e.z);
                float road = rt > hf - 30f && rt < Mathf.Max(hf, ground) + 4f ? rt : hf;
                e.y = road + 1.2f; // between the cockpit (~0.9 m) and the chase camera (~1.8 m)
                if (Clear(e, foot + Vector3.up * 1.35f) || Clear(e, foot + Vector3.up * 1.65f)) return true;
            }
        }
        return false;
    }

    // does the line a -> b clear the roof map? (the first 3 m and the last 0.8 m are left out: the road at the eye, the
    // person's own cell)
    static Vector4 lastBlock; static int diag;
    static bool Clear(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a; float len = new Vector2(d.x, d.z).magnitude;
        if (len < 4f) return true;
        int n = Mathf.CeilToInt(len / 0.6f);
        for (int k = 0; k <= n; k++)
        {
            float s = k / (float)n, along = s * len;
            if (along < 3f || along > len - 0.8f) continue;
            Vector3 p = a + d * s;
            // blocked by something whose top is just above the line (barriers, ad boards, hedges, banks); a top well above
            // it is a thin thing the map can't tell from a wall (the catch fence's posts and masts: one cell each, seen
            // past) or a tree crown over open ground (the map fills crowns down to the ground): not counted
            float r = LightBake.RoofAt(p.x, p.z);
            if (r > p.y + 0.05f && r < p.y + 1.6f) { lastBlock = new Vector4(len - along, r, p.y, a.y); return false; }
        }
        return true;
    }

    // take the hidden people out of a mesh (their vertices and triangles are contiguous, in the same order)
    static void Strip(FitInfo f, bool[] keep)
    {
        var mesh = f.mesh; int n = f.start.Length;
        var v = mesh.vertices; var tri = mesh.triangles; var an = new List<Vector3>(); mesh.GetUVs(2, an);
        var nv = new List<Vector3>(v.Length); var na = new List<Vector3>(v.Length); var nt = new List<int>(tri.Length); var nc = new List<Color>(v.Length);
        var ns = new List<int>(); var nts = new List<int>(); var nf = new List<Vector3>(); var ni = new List<int>();
        for (int p = 0; p < n; p++)
        {
            if (!keep[p]) continue;
            int vs = f.start[p], ve = p + 1 < n ? f.start[p + 1] : v.Length, ts = f.tstart[p], te = p + 1 < n ? f.tstart[p + 1] : tri.Length;
            int shift = nv.Count - vs;
            ns.Add(nv.Count); nts.Add(nt.Count); nf.Add(f.foot[p]); ni.Add(f.idx[p]);
            for (int i = vs; i < ve; i++) { nv.Add(v[i]); na.Add(i < an.Count ? an[i] : Vector3.zero); nc.Add(f.tint[i]); }
            for (int i = ts; i < te; i++) nt.Add(tri[i] + shift);
        }
        mesh.Clear();
        if (nv.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(nv); mesh.SetUVs(2, na); mesh.SetTriangles(nt, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        f.start = ns.ToArray(); f.tstart = nts.ToArray(); f.foot = nf.ToArray(); f.idx = ni.ToArray(); f.tint = nc.ToArray();
        if (nt.Count == 0 && f.r != null) { f.r.enabled = false; rs.Remove(f.r); }
    }

    // after LightBake.Apply (the vertex colours are the light now): a floor under the light (people stand in the open:
    // under the trees and in the fences' shade the bake made them near black), times each vertex's own colour; the
    // vertex shader's idle movement on; the LOD distances from the final bounds
    public static void AfterBake()
    {
        bool baked = mat != null && mat.shader != null && mat.shader.name == "F2/Baked";
        if (baked)
        {
            mat.EnableKeyword("F2_FANS");
            foreach (var f in fits)
            {
                var c = f.mesh.colors;
                if (c == null || c.Length != f.tint.Length) continue;
                for (int i = 0; i < c.Length; i++)
                {
                    var l = c[i]; float mx = Mathf.Max(l.r, Mathf.Max(l.g, l.b));
                    if (mx < 0.3f) { float k = 0.3f / Mathf.Max(mx, 0.02f); l.r = Mathf.Lerp(0.3f, l.r * k, 0.5f); l.g = Mathf.Lerp(0.3f, l.g * k, 0.5f); l.b = Mathf.Lerp(0.3f, l.b * k, 0.5f); }
                    var t = f.tint[i];
                    c[i] = new Color(l.r * t.r, l.g * t.g, l.b * t.b, 1f);
                }
                f.mesh.colors = c;
            }
        }
        else foreach (var r in rs) if (r != null) r.enabled = false; // the plain shader would draw them white
        // switch distances (at the 62 degree chase view, tan(31) = 0.6): near people to ~45 m (Medium ~32 m), far to ~400 m
        float d0 = high ? 45f : 32f, d1 = high ? 400f : 300f;
        foreach (var lg in groups)
        {
            if (lg == null) continue;
            lg.RecalculateBounds();
            float sz = Mathf.Max(lg.size, 1f);
            float t0 = Mathf.Clamp(sz / (2f * d0 * 0.6f), 0.02f, 0.95f), t1 = Mathf.Clamp(sz / (2f * d1 * 0.6f), 0.002f, t0 * 0.9f);
            var lods = lg.GetLODs();
            if (lods.Length == 2) { lods[0].screenRelativeTransitionHeight = t0; lods[1].screenRelativeTransitionHeight = t1; lg.SetLODs(lods); }
        }
        // (load-time diagnostics: one line)
        if (groups.Count > 0 && groups[0] != null && fits.Count > 0)
        {
            var l0 = groups[0].GetLODs(); var v0 = fits[0].mesh.vertices; var c0 = fits[0].mesh.colors;
            Debug.Log("Trackside fans 3D: baked " + baked + " shader " + (mat != null && mat.shader != null ? mat.shader.name : "-") + ", first block size " + groups[0].size.ToString("0.0")
                      + " lod " + (l0.Length > 1 ? l0[0].screenRelativeTransitionHeight.ToString("0.000") + "/" + l0[1].screenRelativeTransitionHeight.ToString("0.000") : "?")
                      + ", v0 " + (v0.Length > 0 ? v0[0].ToString() : "-") + " col0 " + (c0.Length > 0 ? c0[0].ToString() : "-") + ", enabled " + (rs.Count > 0 && rs[0] != null && rs[0].enabled) + ", bounds " + (rs.Count > 0 && rs[0] != null ? rs[0].bounds.ToString() : "-"));
        }
        fits.Clear(); rs.Clear(); groups.Clear(); mat = null;
    }
}
