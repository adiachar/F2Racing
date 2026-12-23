// TracksideMesh.cs — the mesh helpers of the trackside: quads, boxes, posts, walls, decals, flags, marshals, standing fans. Part of Trackside (partial class), moved out of Trackside.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class Trackside
{
    static void SetChunk(int i)
    {
        int c = i / chunkPts;
        A = atlasL.Get(c); C = crowdL.Get(c); F = fenceL.Get(c); G = grimeL.Get(c); Pm = postL.Get(i / postPts);
        S = fansL.Get(0); // the standing fans: one mesh for the whole lap (a few thousand triangles), so one draw call wherever
                          // the camera is, where chunks cost one each in view (the long views saw up to four)
    }

    // a vertical face from p0 to p1 cut into equal pieces of about pieceLen, each showing the whole region r: one precast
    // block, rail section or cladding panel per piece, so the detail keeps its real size on long faces
    static void Pieces(MB m, Vector3 p0, Vector3 p1, float y0, float y1, Vector3 n, Vector4 r, float pieceLen)
    {
        int k = Mathf.Max(1, Mathf.RoundToInt((p1 - p0).magnitude / pieceLen));
        for (int j = 0; j < k; j++) Wall(m, Vector3.Lerp(p0, p1, (float)j / k), Vector3.Lerp(p0, p1, (float)(j + 1) / k), y0, y1, n, r);
    }

    static Color VTint(float y, Vector3 n)
    {
        float ao = 1f;
        if (aoOn)
        {
            float ny = n.normalized.y;
            if (ny > -0.7f && ny < 0.7f) { float k = Mathf.Clamp01(y / AoH); ao = Mathf.Lerp(AoMin, 1f, k * (2f - k)); }
            else if (ny <= -0.7f) ao = 0.8f; // undersides (roofs, canopies)
        }
        return new Color(tint.r * ao, tint.g * ao, tint.b * ao, 1f);
    }

    // quad a-b-c-d in perimeter order (a = bottom-left as seen from the front); the face is wound to point along n.
    // r = UV rect (u0, v0, u1, v1): a gets (u0, v0), b (u1, v0), c (u1, v1), d (u0, v1)
    static void Quad(MB m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector4 r)
    {
        int k = m.v.Count;
        m.v.Add(a); m.v.Add(b); m.v.Add(c); m.v.Add(d);
        m.uv.Add(new Vector2(r.x, r.y)); m.uv.Add(new Vector2(r.z, r.y)); m.uv.Add(new Vector2(r.z, r.w)); m.uv.Add(new Vector2(r.x, r.w));
        m.col.Add(VTint(a.y, n)); m.col.Add(VTint(b.y, n)); m.col.Add(VTint(c.y, n)); m.col.Add(VTint(d.y, n));
        if (m == C) { m.u1.Add(seatTint); m.u1.Add(seatTint); m.u1.Add(seatTint); m.u1.Add(seatTint); }
        // Unity: RecalculateNormals gives Cross(b - a, c - a) for triangle (a, b, c)
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0)
        { m.tri.Add(k); m.tri.Add(k + 1); m.tri.Add(k + 2); m.tri.Add(k); m.tri.Add(k + 2); m.tri.Add(k + 3); }
        else
        { m.tri.Add(k); m.tri.Add(k + 2); m.tri.Add(k + 1); m.tri.Add(k); m.tri.Add(k + 3); m.tri.Add(k + 2); }
    }

    // a triangle a-b-c wound to face along n; r = UV rect: a gets (u0, v0), b (u1, v0), c (u0, v1)
    static void Tri(MB m, Vector3 a, Vector3 b, Vector3 c, Vector3 n, Vector4 r)
    {
        int k = m.v.Count;
        m.v.Add(a); m.v.Add(b); m.v.Add(c);
        m.uv.Add(new Vector2(r.x, r.y)); m.uv.Add(new Vector2(r.z, r.y)); m.uv.Add(new Vector2(r.x, r.w));
        m.col.Add(VTint(a.y, n)); m.col.Add(VTint(b.y, n)); m.col.Add(VTint(c.y, n));
        if (m == C) { m.u1.Add(seatTint); m.u1.Add(seatTint); m.u1.Add(seatTint); }
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0) { m.tri.Add(k); m.tri.Add(k + 1); m.tri.Add(k + 2); }
        else { m.tri.Add(k); m.tri.Add(k + 2); m.tri.Add(k + 1); }
    }
    // a flat disc of n sides facing nrm (a lamp's glass): a fan of n - 2 triangles, one swatch
    static void Disc(MB m, Vector3 c, Vector3 nrm, Vector3 right, float r, int n, Vector4 sw)
    {
        Vector3 upv = Vector3.Cross(nrm, right).normalized; if (upv.y < 0f) upv = -upv;
        Vector3 P0(int k) { float a = k * Mathf.PI * 2f / n; return c + right * (Mathf.Cos(a) * r) + upv * (Mathf.Sin(a) * r); }
        Vector3 v0 = P0(0);
        for (int k = 1; k + 1 < n; k++) Tri(m, v0, P0(k), P0(k + 1), nrm, sw);
    }
    // UV rect r on a vertical face from height y0 to y1 when r's v range stands for the heights 0..rh (m): v follows the
    // height, so a face carried below the ground (skirt < 0, hills) keeps its texture's real size above the ground and
    // only the buried part samples past the region's foot (BarrierArt lays the regions out so that is a dusty foot)
    static Vector4 VH(Vector4 r, float y0, float y1, float rh)
        => new Vector4(r.x, r.y + (r.w - r.y) * (y0 / rh), r.z, r.y + (r.w - r.y) * (y1 / rh));
    // end of a tyre-wall run, seen along the track: the end Tecpro module's side, or the tyre stack's tyres side-on
    static Vector4 EndFace(bool tec, bool red, float depth, float y0, float y1)
    {
        if (tec) return VH(TracksideArt.Sub(TracksideArt.TecFace(red, 0), 0f, Mathf.Min(1f, depth / 1.2f), 0f, 1f), y0, y1, BarrierArt.TecFaceH);
        return VH(TracksideArt.Sub(TracksideArt.TyreSide, 0f, Mathf.Min(1f, depth / BarrierArt.SideDepth), 0f, 1f), y0, y1, 1f);
    }

    // standing spectators: a crowd card from a to b (a at the viewer's left), base height y, h tall, leaning back a little
    // away from the viewer (D points from the viewer into the stand). Same crowd layer and texture as the seated rows.
    static void Standing(Vector3 a, Vector3 b, float y, float h, Vector3 D, int band, int seed)
    {
        Vector3 up = Vector3.up, back = D * (h * 0.12f);
        float len = (b - a).magnitude / (32f * 0.55f), u0 = Rand(seed, 61);
        Color ct = new Color(1f, 1f, 1f) * (0.9f + 0.2f * Rand(seed, 62));
        var keepT = tint; bool keepAo = aoOn;
        tint = ct; aoOn = false;
        Quad(C, a + up * y, b + up * y, b + back + up * (y + h), a + back + up * (y + h), -D + up * 0.2f,
             new Vector4(u0, band * 0.25f + 0.01f, u0 + len, band * 0.25f + 0.24f));
        tint = keepT; aoOn = keepAo;
    }

    // standing fans (the race-day fan zones): a cut-out card of people (TracksideArt.CrowdStanding, BakedCutout) from a to
    // b (a at the viewer's left), feet at height y, leaning back a little away from the viewer (D points from the viewer
    // into the crowd); band 0..2 picks one of the texture's three rows of people
    static void Fans(Vector3 a, Vector3 b, float y, Vector3 D, int band, int seed)
    {
        const float H = TracksideArt.FanRows / TracksideArt.FanPxM;
        Vector3 up = Vector3.up, back = D * 0.1f;
        float len = (b - a).magnitude * TracksideArt.FanPxM / TracksideArt.FanW, u0 = Rand(seed, 61);
        float v0 = band * TracksideArt.FanBand / (float)TracksideArt.FanH, v1 = v0 + TracksideArt.FanRows / (float)TracksideArt.FanH;
        var keepT = tint; bool keepAo = aoOn;
        float k = 0.92f + 0.14f * Rand(seed, 62); tint = new Color(k, k, k); aoOn = false;
        Quad(S, a + up * y, b + up * y, b + back + up * (y + H), a + back + up * (y + H), -D + up * 0.15f, new Vector4(u0, v0, u0 + len, v1));
        tint = keepT; aoOn = keepAo;
    }

    // a flag on a pole, two-sided; cols = 1 or 3 vertical stripes (swatch ids)
    static void Flag(Vector3 c, Vector3 T, Vector3 D, float y, float w, float h, int c0, int c1, int c2)
    {
        Vector3 up = Vector3.up;
        Box(A, c + up * (y + (h + 0.8f) * 0.5f), T, up, D, 0.04f, (h + 0.8f) * 0.5f, 0.04f, TracksideArt.Steel);
        int[] cs = { c0, c1, c2 };
        float sw = w / 3f;
        for (int k = 0; k < 3; k++)
        {
            Vector3 p = c + T * ((k - 1) * sw + w * 0.5f + 0.06f);
            Panel(A, p, -D, sw * 0.5f, y + 0.8f, y + 0.8f + h, TracksideArt.Sw(cs[k]));
            Panel(A, p + D * 0.01f, D, sw * 0.5f, y + 0.8f, y + 0.8f + h, TracksideArt.Sw(cs[k]));
        }
    }

    // a track marshal standing at ground point c beside a post, facing the track (-D), turned a little towards the
    // approaching cars (they come from -T): orange overalls, a white or orange cap, a face in one of three skin tones
    // (PaintWhite tinted through the vertex colour); flag = holds a rolled yellow flag on a short pole. Six boxes,
    // ~60 triangles in the atlas mesh (no draw call); Medium / High.
    static void Marshal(Vector3 c, Vector3 T, Vector3 D, int seed, bool flag)
    {
        Vector3 up = Vector3.up;
        float yaw = -0.15f - 0.45f * Rand(seed, 81);
        Vector3 f = (-D * Mathf.Cos(yaw) - T * Mathf.Sin(yaw)).normalized, s = Vector3.Cross(up, f).normalized;
        var keepT = tint;
        float k = 0.9f + 0.14f * Rand(seed, 82);
        tint = keepT * new Color(k, k, k);
        Box(A, c + up * 0.45f, s, up, f, 0.15f, 0.45f, 0.1f, TracksideArt.MarshalOrange);                 // legs
        Box(A, c + up * 1.16f, s, up, f, 0.2f, 0.27f, 0.12f, TracksideArt.MarshalOrange);                  // torso
        Box(A, c + s * 0.255f + up * 1.12f, s, up, f, 0.05f, 0.28f, 0.06f, TracksideArt.MarshalOrange);    // arms
        Box(A, c - s * 0.255f + up * 1.12f, s, up, f, 0.05f, 0.28f, 0.06f, TracksideArt.MarshalOrange);
        float sk = Rand(seed, 83);
        tint = keepT * (sk < 0.55f ? new Color(0.86f, 0.68f, 0.55f) : sk < 0.85f ? new Color(0.7f, 0.5f, 0.37f) : new Color(0.42f, 0.29f, 0.22f));
        Box(A, c + up * 1.55f, s, up, f, 0.09f, 0.11f, 0.1f, TracksideArt.PaintWhite);                    // head
        tint = keepT;
        Box(A, c + up * 1.68f + f * 0.03f, s, up, f, 0.1f, 0.03f, 0.12f, Rand(seed, 84) < 0.6f ? TracksideArt.PaintWhite : TracksideArt.MarshalOrange); // cap
        if (flag)
        {
            Vector3 h = c + s * 0.3f + f * 0.1f;
            Box(A, h + up * 1.1f, s, up, f, 0.012f, 0.6f, 0.012f, TracksideArt.PostDark);                   // pole
            Box(A, h + up * 1.42f, s, up, f, 0.035f, 0.24f, 0.035f, TracksideArt.PaintYellow);              // rolled flag
        }
    }

    // a vertical panel facing n (towards the viewer), centred on c at ground, from height y0 to y1, unmirrored texture
    static void Panel(MB m, Vector3 c, Vector3 n, float halfW, float y0, float y1, Vector4 r)
    {
        Vector3 right = Vector3.Cross(n, Vector3.up).normalized * halfW, up = Vector3.up;
        Quad(m, c - right + up * y0, c + right + up * y0, c + right + up * y1, c - right + up * y1, n, r);
    }

    // a vertical face from p0 to p1 (seen from n), y0..y1; tall faces get a row of vertices at the AO height
    static void Wall(MB m, Vector3 p0, Vector3 p1, float y0, float y1, Vector3 n, Vector4 r)
    {
        Vector3 up = Vector3.up;
        if (aoOn && y0 < AoH * 0.5f && y1 > AoH * 2f)
        {
            float f = (AoH - y0) / (y1 - y0);
            Quad(m, p0 + up * y0, p1 + up * y0, p1 + up * AoH, p0 + up * AoH, n, TracksideArt.Sub(r, 0, 1, 0, f));
            Quad(m, p0 + up * AoH, p1 + up * AoH, p1 + up * y1, p0 + up * y1, n, TracksideArt.Sub(r, 0, 1, f, 1));
        }
        else Quad(m, p0 + up * y0, p1 + up * y0, p1 + up * y1, p0 + up * y1, n, r);
    }

    // oriented box: centre c, unit axes ax, ay (up), az, half extents; bottom face optional; one swatch
    static void Box(MB m, Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, float ex, float ey, float ez, int sw, bool bottom = false)
    {
        var r = TracksideArt.Sw(sw);
        Face(m, c + ax * ex, ax, ay, az, ey, ez, r);
        Face(m, c - ax * ex, -ax, ay, az, ey, ez, r);
        Face(m, c + az * ez, az, ax, ay, ex, ey, r);
        Face(m, c - az * ez, -az, ax, ay, ex, ey, r);
        Face(m, c + ay * ey, ay, ax, az, ex, ez, r);
        if (bottom) Face(m, c - ay * ey, -ay, ax, az, ex, ez, r);
    }
    static void Face(MB m, Vector3 fc, Vector3 n, Vector3 u, Vector3 w, float eu, float ew, Vector4 r)
    {
        Quad(m, fc - u * eu - w * ew, fc + u * eu - w * ew, fc + u * eu + w * ew, fc - u * eu + w * ew, n, r);
    }
    // a steel member from a to b with a square section 2r: four sides, no ends (truss chords, webs, rails)
    static void Strut(MB m, Vector3 a, Vector3 b, float r, int sw)
    {
        Vector3 w = b - a; float L = w.magnitude; if (L < 1e-4f) return; w /= L;
        Vector3 u = Vector3.Cross(w, Vector3.up); if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(w, Vector3.right);
        u.Normalize(); Vector3 v = Vector3.Cross(u, w).normalized, c = (a + b) * 0.5f;
        var rr = TracksideArt.Sw(sw);
        Face(m, c + u * r, u, w, v, L * 0.5f, r, rr); Face(m, c - u * r, -u, w, v, L * 0.5f, r, rr);
        Face(m, c + v * r, v, w, u, L * 0.5f, r, rr); Face(m, c - v * r, -v, w, u, L * 0.5f, r, rr);
    }
    // a slim upright post: front and two sides only (the back faces the scenery), base at b
    static void Post(MB m, Vector3 b, Vector3 front, Vector3 along, float half, float y0, float y1, int sw)
    {
        var r = TracksideArt.Sw(sw); Vector3 f = front * half, s = along * half, up = Vector3.up;
        Quad(m, b + f - s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b + f - s + up * y1, front, r);
        Quad(m, b - f + s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b - f + s + up * y1, along, r);
        Quad(m, b - f - s + up * y0, b + f - s + up * y0, b + f - s + up * y1, b - f - s + up * y1, -along, r);
    }
    // slim: one quad across the post's diagonal instead of its three faces. The fence layer is drawn without culling
    // (BakedCutout), so it shows from both sides, as wide as the post seen from the track (0.1 m) and seen along it
    // from a car (0.1 m); it pays for the catch fence's curved top (Dec 13: the fence's triangles stay as they were)
    static void FencePost(Vector3 b, Vector3 front, Vector3 along, float half, float y0, float y1, bool slim = false)
    {
        Vector3 f = front * half, s = along * half, up = Vector3.up; var r = FenceSolid;
        if (slim) { Quad(F, b + f - s + up * y0, b - f + s + up * y0, b - f + s + up * y1, b + f - s + up * y1, (front + along).normalized, r); return; }
        Quad(F, b + f - s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b + f - s + up * y1, front, r);
        Quad(F, b - f + s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b - f + s + up * y1, along, r);
        Quad(F, b - f - s + up * y0, b + f - s + up * y0, b + f - s + up * y1, b - f - s + up * y1, -along, r);
    }
    static void AoPad(Vector3 c, Vector3 T, Vector3 D, float hl, float hd, float w)
    {
        if (!decalsOn) return;
        T.y = 0f; D.y = 0f; T.Normalize(); D.Normalize();
        for (int k = 0; k < 4; k++)
        {
            Vector3 n = k == 0 ? D : k == 1 ? -D : k == 2 ? T : -T, a = k < 2 ? T : D;
            float dist = k < 2 ? hd : hl, half = (k < 2 ? hl : hd) + w * 0.5f;
            Vector3 p0 = c + n * dist - a * half, p1 = c + n * dist + a * half;
            Decal(G, p0 + n * w, p0, p1 + n * w, p1, 0.05f, 0f, 1f, TracksideArt.GrimeCol(TracksideArt.GrimeShade));
        }
    }
    static void Decal(MB m, Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, float h, float va, float vb, Vector4 r)
    {
        // a0/b0 = the "u = 0" edge, a1/b1 = the "u = 1" edge; a = start, b = end
        Vector3 up = Vector3.up * h;
        Quad(m, a0 + up, a1 + up, b1 + up, b0 + up, Vector3.up, new Vector4(r.x, va, r.z, vb));
        // (Quad gives a (u0,va) a1 (u1,va) b1 (u1,vb) b0 (u0,vb))
    }
    static void FootShade(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, float va, float vb)
    {
        int n = 1;
        if (hillsOn) while (n < 8 && (Sag(a0, b0, n) > 0.015f || Sag(a1, b1, n) > 0.015f)) n *= 2;
        var r = TracksideArt.GrimeCol(TracksideArt.GrimeShade);
        for (int k = 0; k < n; k++)
        {
            float f0 = (float)k / n, f1 = (float)(k + 1) / n;
            Decal(G, Vector3.Lerp(a0, b0, f0), Vector3.Lerp(a1, b1, f0), Vector3.Lerp(a0, b0, f1), Vector3.Lerp(a1, b1, f1), hillsOn ? 0.07f : 0.05f,
                  Mathf.Lerp(va, vb, f0), Mathf.Lerp(va, vb, f1), r);
        }
    }
    // the ground's largest rise or dip off the straight line p-q cut into n pieces (at each piece's middle and quarters)
    static float Sag(Vector3 p, Vector3 q, int n)
    {
        float m = 0f;
        for (int k = 0; k < n; k++)
        {
            Vector3 s = Vector3.Lerp(p, q, (float)k / n), e = Vector3.Lerp(p, q, (float)(k + 1) / n);
            float hs = WorldBuilder.H(s.x, s.z), he = WorldBuilder.H(e.x, e.z);
            for (int j = 1; j <= 3; j++)
            {
                Vector3 c = Vector3.Lerp(s, e, j * 0.25f);
                m = Mathf.Max(m, Mathf.Abs(WorldBuilder.H(c.x, c.z) - Mathf.Lerp(hs, he, j * 0.25f)));
            }
        }
        return m;
    }
}
