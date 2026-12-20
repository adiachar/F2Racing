// Trackside.cs — procedural Grand Prix dressing, built from the circuit data like the rest of the world:
//   * barriers at the physics wall line (Traffic.WallOffset): street = concrete walls with a painted top strip,
//     parkland = double Armco on posts; segments are long on straights and short in bends, dropped where the offset
//     curve would fold back or come close to another leg
//   * debris fence (street, on top of the walls) and catch fence (parkland, behind tyre walls, stands and the pit wall):
//     one alpha-tested chain-link mesh, made after the light bake's shadow map so it casts no solid baked shadow
//   * tyre walls with a striped conveyor-belt front at corner run-offs
//   * pit complex on the start straight: pit wall, pit lane, garages with an upper floor, canopy and pit-wall stands
//   * start gantry with two rows of five lamps
//   * grandstands on the main straight and at the big braking corners: stepped rows, crowd (coloured-noise texture,
//     per-section vertex-colour variety), end walls, back wall and cantilever roofs with advertising fascias
//   * marshal posts, advertising boards (invented names only), a paddock of motorhomes (High)
//   * circuit furniture: TV camera towers at the corners, big screens by the stands, a recovery crane behind the
//     barrier at the slow corners, floodlight masts; lock-up marks into the braking zones and dirt over the exit kerbs
//   * vertex-colour ambient occlusion at the base of everything, dirt/scuffs and tyre marks at likely impact points
// Everything opaque shares ONE atlas material (TracksideArt): the colour lives in the texture, the light and the
// AO/dirt tint in the vertex colours (BakeTint). The rest is crowd, fence and ground decals: four materials in all.
// Meshes are cut into ~250 m chunks along the lap so the camera only draws the nearby ones.
// Graphics levels (WorldBuilder.Gfx): Low = no fences or decals, single Armco beam, fewer stands, posts and boards.
// Physics (x, y) maps to Unity (x, height, y); left normal (nx, ny) -> Unity (nx, 0, ny).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static class Trackside
{
    // ---------------------------------------------------------------- mesh accumulator
    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> col = new List<Color>();
        public readonly List<int> tri = new List<int>();
        public readonly List<Vector4> u1 = new List<Vector4>(); // crowd layer only: the seat block's colour (Baked F2_CROWD)
    }
    class Layer
    {
        public readonly Dictionary<int, MB> parts = new Dictionary<int, MB>();
        public MB Get(int chunk)
        {
            MB m;
            if (!parts.TryGetValue(chunk, out m)) { m = new MB(); parts[chunk] = m; }
            return m;
        }
    }

    // build state (load time only)
    static Layer atlasL, crowdL, fenceL, grimeL, postL, fansL;
    static MB A, C, F, G, Pm, S;    // the current chunk of each layer (P: thin posts, in short chunks culled by distance; S: the fan
                                    // zones' standing crowd, cut out, in chunks four times as long: few cards, one draw each)
    static int chunkPts = 125, postPts = 20;
    static Color tint = Color.white;
    static Vector4 seatTint = new Vector4(0.36f, 0.37f, 0.40f, 1f); // crowd quads: colour of the empty seats (F2_CROWD)
    static Material crowdMat;
    static readonly int[] BoldAds = { 1, 6, 4, 0, 15, 12, 3, 8, 13, 2 };
    static readonly int[] WhiteAds = { 4, 13, 8 }, DarkAds = { 5, 9 }; // the sign gantries: white boxes with red / navy names; dark end plates
    // Per-circuit stand layouts (gap list item 18): where the real grandstands are, in priority order (the graphics
    // level takes the first 1 / 3 / 5, as the generic layout did). Each entry: { s (m along the lap, from the circuit's
    // corner data), side (2 = the outside of the sharpest bend within 60 m of s, +1 left, -1 right), m before the apex
    // (or before s for a fixed side; negative = after), half length (m) }. Circuits not listed keep the generic layout
    // (the sharpest braking corners). MainRows: rows of the main-straight stands where they are much bigger than usual.
    static readonly Dictionary<string, float[][]> StandLayout = new Dictionary<string, float[][]>
    {
        // (Spa, Suzuka and Spielberg listed their real grandstands here; their roads are the game's own since Dec 17, so
        // every circuit takes the generic layout until stands are placed for the new roads)
    };
    static readonly Dictionary<string, int> MainRows = new Dictionary<string, int> { ["suzuka"] = 17 };
    static bool aoOn = true;
    // Armco W-beam profile (Medium / High): heights up the 0.31 m beam and depth behind its front plane (m)
    static readonly float[] WY = { 0f, 0.075f, 0.155f, 0.235f, 0.31f }, WDep = { 0.035f, 0f, 0.075f, 0f, 0.035f };
    const float AoH = 1.4f, AoMin = 0.58f;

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
    // a three-sided strut (6 triangles, Strut has 8): for curved ribbons seen from all sides, where the facets don't read
    static void Strut3(MB m, Vector3 a, Vector3 b, float r, int sw)
    {
        Vector3 w = b - a; if (w.sqrMagnitude < 1e-8f) return; w.Normalize();
        Vector3 u = Vector3.Cross(w, Vector3.up); if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(w, Vector3.right);
        u.Normalize(); Vector3 v = Vector3.Cross(u, w).normalized;
        var rr = TracksideArt.Sw(sw);
        for (int k = 0; k < 3; k++)
        {
            float a0 = k * 2.0944f, a1 = a0 + 2.0944f, am = a0 + 1.0472f;
            Vector3 o0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r, o1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r;
            Quad(m, a + o0, a + o1, b + o1, b + o0, u * Mathf.Cos(am) + v * Mathf.Sin(am), rr);
        }
    }
    // a slim upright post: front and two sides only (the back faces the scenery), base at b
    static void Post(MB m, Vector3 b, Vector3 front, Vector3 along, float half, float y0, float y1, int sw)
    {
        var r = TracksideArt.Sw(sw); Vector3 f = front * half, s = along * half, up = Vector3.up;
        Quad(m, b + f - s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b + f - s + up * y1, front, r);
        Quad(m, b - f + s + up * y0, b + f + s + up * y0, b + f + s + up * y1, b - f + s + up * y1, along, r);
        Quad(m, b - f - s + up * y0, b + f - s + up * y0, b + f - s + up * y1, b - f - s + up * y1, -along, r);
    }
    // a catch-fence post in the fence layer (F): the fence texture's opaque cable rows (v 0..2/64 of each 1 m tile), so it
    // shares the fence's material, visibility and distance veil
    static readonly Vector4 FenceSolid = new Vector4(0f, 0.006f, 0.03f, 0.025f);
    // the catch fence's curved top: an arc through 75 degrees, its mid point at 40 (sin, 1 - cos, radians)
    static readonly float FenceArcS1 = Mathf.Sin(40f * Mathf.Deg2Rad), FenceArcS2 = Mathf.Sin(75f * Mathf.Deg2Rad),
        FenceArcC1 = 1f - Mathf.Cos(40f * Mathf.Deg2Rad), FenceArcC2 = 1f - Mathf.Cos(75f * Mathf.Deg2Rad),
        FenceArcT1 = 40f * Mathf.Deg2Rad, FenceArcT2 = 75f * Mathf.Deg2Rad;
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
    // flat ground decal strip piece (y = h) between lateral lines; r = grime column, v along
    // contact shadow on the ground round a box footprint (centre c, half lengths hl along T and hd along D): four strips
    // of the grime layer's shade column, darkest at the wall, gone w metres out. Medium / High (the decal layer is
    // hidden on Low); the bake's own contact AO only exists at the ground mesh's vertices, metres apart.
    static bool decalsOn;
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
    // the soft dark band on the ground along a barrier's foot (the grime layer's shade column, darkest against the
    // barrier: a1 / b1 = the edge at its face, a0 / b0 = the open edge). Real barriers always show it; without it they
    // look pasted onto the run-off. It used to be left out on hilly circuits (most of them): a strip laid straight
    // between its ends, up to 15 m apart, cut into the draped ground where it sags. Now, on hills, it is cut into 2, 4
    // or 8 pieces until the ground stays within 1.5 cm of every piece's straight line (load time; most segments need
    // 1 or 2), and it sits 7 cm up (the run-off and verge strips are flat across, so they can lie a few cm off the
    // smooth height field). Medium / High (the decal layer is hidden on Low).
    static bool hillsOn;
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

    // ---------------------------------------------------------------- spatial grid over centreline samples
    class Grid
    {
        readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        readonly Track t;
        public readonly float cell;
        public Grid(Track track, float cellSize)
        {
            t = track; cell = cellSize;
            for (int i = 0; i < t.N; i++)
            {
                long key = Key(Mathf.FloorToInt((float)t.pts[i].x / cell), Mathf.FloorToInt((float)t.pts[i].y / cell));
                List<int> list;
                if (!cells.TryGetValue(key, out list)) { list = new List<int>(); cells[key] = list; }
                list.Add(i);
            }
        }
        static long Key(int cx, int cy) { return ((long)cx << 32) ^ (long)(uint)cy; }
        // distance (Unity x/z plane) to the nearest centreline sample; the cell size if none is that close
        public float MinDist(Vector3 p)
        {
            if (WorldBuilder.UnderBridge(p.x, p.z)) return 0f; // under or on a bridge deck: on the track (the bridge has parapets)
            int cx = Mathf.FloorToInt(p.x / cell), cy = Mathf.FloorToInt(p.z / cell);
            float best = cell * cell;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<int> list;
                    if (!cells.TryGetValue(Key(cx + dx, cy + dy), out list)) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        var q = t.pts[list[k]];
                        float ex = (float)q.x - p.x, ez = (float)q.y - p.z, d = ex * ex + ez * ez;
                        if (d < best) best = d;
                    }
                }
            return Mathf.Sqrt(best);
        }
    }

    // ---------------------------------------------------------------- footprints (Scenery.Town and the trees keep out)
    struct Foot { public Vector2 c, t; public float hl, hd; }
    static readonly List<Foot> feet = new List<Foot>();
    public static bool Blocked(float x, float z, float r)
    {
        for (int k = 0; k < feet.Count; k++)
        {
            var f = feet[k]; float dx = x - f.c.x, dz = z - f.c.y;
            float a = Mathf.Abs(dx * f.t.x + dz * f.t.y), b = Mathf.Abs(-dx * f.t.y + dz * f.t.x);
            if (a < f.hl + r && b < f.hd + r) return true;
        }
        return false;
    }
    // top > 0: the footprint is also a solid that high (m above the ground), see Solids
    static void AddFoot(Vector3 c, Vector3 along, float hl, float hd, float top = 0f)
    {
        var a = new Vector2(along.x, along.z).normalized;
        feet.Add(new Foot { c = new Vector2(c.x, c.z), t = a, hl = hl, hd = hd });
        if (top > 0f) AddSolid(c, along, hl, hd, -1f, top, true);
    }

    // ---------------------------------------------------------------- solids (what a TV camera must not stand in or look through)
    // Oriented boxes round everything that stands beside the track: stands, the pit building, screens, towers, cranes,
    // masts, banners, bridges (here), map buildings and stands (RealWorld). rel = y0 / y1 are above the local ground
    // (Trackside builds at y 0 and is draped later); else absolute. GameManager.BuildTvCams tests its candidate camera
    // positions and their lines of sight to the road against them (and against the model trees' crowns).
    public struct Solid { public float cx, cz, tx, tz, hl, hd, y0, y1; public bool rel; }
    public static readonly List<Solid> Solids = new List<Solid>();
    // TV camera platforms on the scaffold towers (outside of the corners): where a real broadcast camera stands. pos is
    // the lens (y above the local ground, like rel solids), look = the way it faces (back up the road, horizontal);
    // GameManager.BuildTvCams can put its cameras here (they clear the fences and the tower itself)
    public struct TvMount { public Vector3 pos, look; public int idx; }
    public static readonly List<TvMount> TvMounts = new List<TvMount>();
    public static void AddSolid(Vector3 c, Vector3 along, float hl, float hd, float y0, float y1, bool rel)
    {
        var a = new Vector2(along.x, along.z); if (a.sqrMagnitude < 1e-8f) a = Vector2.right; a.Normalize();
        Solids.Add(new Solid { cx = c.x, cz = c.z, tx = a.x, tz = a.y, hl = hl, hd = hd, y0 = y0, y1 = y1, rel = rel });
    }
    // does the segment a-b pass through s (absolute heights) grown by pad on every side? (slab test in the box's frame;
    // a == b tests a point)
    public static bool Hits(in Solid s, Vector3 a, Vector3 b, float pad)
    {
        float ax = a.x - s.cx, az = a.z - s.cz, bx = b.x - s.cx, bz = b.z - s.cz;
        float au = ax * s.tx + az * s.tz, av = -ax * s.tz + az * s.tx, bu = bx * s.tx + bz * s.tz, bv = -bx * s.tz + bz * s.tx;
        float t0 = 0f, t1 = 1f;
        return Slab(au, bu, -s.hl - pad, s.hl + pad, ref t0, ref t1) && Slab(av, bv, -s.hd - pad, s.hd + pad, ref t0, ref t1)
            && Slab(a.y, b.y, s.y0 - pad, s.y1 + pad, ref t0, ref t1);
    }
    static bool Slab(float a, float b, float lo, float hi, ref float t0, ref float t1)
    {
        float d = b - a;
        if (Mathf.Abs(d) < 1e-6f) return a >= lo && a <= hi;
        float u0 = (lo - a) / d, u1 = (hi - a) / d;
        if (u0 > u1) { float tmp = u0; u0 = u1; u1 = tmp; }
        if (u0 > t0) t0 = u0;
        if (u1 < t1) t1 = u1;
        return t0 <= t1;
    }

    // objects that must not go into the light bake's shadow map (see-through fence, ground decals): WorldBuilder parents
    // this holder to the world only after LightBake.AddOccluders
    public static GameObject Late;
    // tall things standing at the barrier line (gantry posts, bridge columns, towers, masts, screens); the TV cameras
    // now test against Solids instead (their volumes, and the lines of sight)
    public static readonly List<Vector3> Tall = new List<Vector3>();
    // pit boxes (one per garage bay): where a car stops in the working lane. Used by PitCrew.cs. Rebuilt with the circuit.
    public struct PitBay { public Vector3 centre, fwd, side; public float garageDist; public int idx; } // side = towards the garage; garageDist = from centre to the garage front
    public static readonly List<PitBay> Bays = new List<PitBay>();
    // the pit lane cars drive (PitLane.cs): entry ramp, fast lane along the garages, exit ramp; null = no pit building
    public static PitLane Lane;
    static Material fenceMat, fansMat;
    static Material glassMat;
    static readonly List<Renderer> fenceRs = new List<Renderer>(), optional = new List<Renderer>(), postRs = new List<Renderer>(), fansRs = new List<Renderer>();

    static Vector3 P(TrackPoint p, float h = 0f) { return new Vector3((float)p.x, h, (float)p.y); }
    static Vector3 Tan(TrackPoint p) { return new Vector3((float)p.tx, 0f, (float)p.ty).normalized; }
    static Vector3 Nrm(TrackPoint p) { return new Vector3((float)p.nx, 0f, (float)p.ny).normalized; }
    static float Rand(int i, int s) { float x = Mathf.Sin(i * 12.9898f + s * 78.233f) * 43758.5453f; return x - Mathf.Floor(x); }

    // ================================================================ pit lane roads
    // does the pit entry / exit road cross a barrier at offset o (from the centreline) at track point i?
    static bool PitGap(Track t, int i, float o)
    {
        if (Lane == null) return false;
        double u = PitLane.RelS(t, i);
        if (!Lane.OnRamp(u)) return false;
        double L = System.Math.Abs(Lane.BaseLat(u));
        return L - PitLane.RoadIn < o + 0.7 && L + PitLane.RoadOut > o - 0.2;
    }
    // entry and exit roads: pit asphalt from the track's own edge (no grass strip between: the road leaves and joins the
    // track as one surface; PitRoad.Edges, the same shape the tyres drive on) out to the fast lane along the ramps, its
    // mouth widening out of the track over PitRoad.Taper m before the entry / narrowing back after the exit; a white line
    // on the inner edge once it has left the track; footprints keep the scenery off them. Laid just above the turf strip
    // behind the kerb (0.035) and the kerbs. quads false: the footprints only (the shaded pit road, PitSurface: the same
    // footprints, so the trees and scenery round the pits stay exactly where they were)
    static void PitRoads(Track t, PitLane lane, float edge, bool quads = true)
    {
        float step = 3f, hR = 0.05f, hL = 0.06f;
        for (int part = 0; part < 2; part++)
        {
            double u0 = part == 0 ? lane.sEntry - PitRoad.Taper : lane.sB, u1 = part == 0 ? lane.sA : lane.sExit + PitRoad.Taper;
            int n = Mathf.Max(1, Mathf.CeilToInt((float)(u1 - u0) / step));
            for (int k = 0; k < n; k++)
            {
                double ua = u0 + (u1 - u0) * k / n, ub = u0 + (u1 - u0) * (k + 1) / n;
                bool okA = PitRoad.Edges(lane, ua, out double dia, out double doa), okB = PitRoad.Edges(lane, ub, out double dib, out double dob);
                if (!okA && !okB) continue;
                float ia = (float)dia, ib = (float)dib, oa = Mathf.Max((float)doa, ia), ob = Mathf.Max((float)dob, ib);
                if (!okA) { ia = ib; oa = ib; } if (!okB) { ib = ia; ob = ia; }
                int a = lane.TrackIdx(ua), b = lane.TrackIdx(ub);
                SetChunk(a);
                var pa = t.pts[a]; var pb = t.pts[b];
                Vector3 ca = P(pa), cb = P(pb), Da = Nrm(pa) * lane.side, Db = Nrm(pb) * lane.side, up = Vector3.up;
                // positions along the track inside the point spacing (the ramps are sampled finer than the track)
                ca += Tan(pa) * (float)(ua - PitLane.RelS(t, a)); cb += Tan(pb) * (float)(ub - PitLane.RelS(t, b));
                if (quads)
                {
                    Quad(A, ca + Da * ia + up * hR, cb + Db * ib + up * hR, cb + Db * ob + up * hR, ca + Da * oa + up * hR, up, TracksideArt.Sw(TracksideArt.PitAsphalt));
                    float ha = (float)t.HalfWidth(a), hb = (float)t.HalfWidth(b);
                    if (ia > ha + 0.25f && ib > hb + 0.25f)
                        Quad(A, ca + Da * ia + up * hL, cb + Db * ib + up * hL, cb + Db * (ib + 0.15f) + up * hL, ca + Da * (ia + 0.15f) + up * hL, up, TracksideArt.Sw(TracksideArt.LineWhite));
                }
                if (k % 4 == 0) AddFoot((ca + cb) * 0.5f + (Da + Db) * 0.25f * (ia + oa), Tan(pa), step * 2f + 1f, (oa - ia) * 0.5f + 0.5f);
            }
        }
    }

    // ================================================================ the pit road, shaded like the track
    // (Adi: "the pit stop should have proper lines on the edges, feel like a road itself instead of a separate thing";
    // "the grass below the pit stop is visible above the pit stop".) The pit lane and its entry / exit roads as one mesh
    // on RoadPit.shader (Road.cginc's pit variant, the material a copy of the track's: the same asphalt tone, grain,
    // dust, repair patches, rubber, sun sheen and sharp shadow mask; white lines along both edges and the lane's
    // divider) instead of a flat, dark atlas swatch. Rows every ~2 m along, columns ~2 m apart across, laid 4-5 cm above
    // the ground and draped like the track, so it follows the hills as the road does (the old 8 x 12 m lane quads and
    // one-quad-wide ramps cut through curved slopes, and the verge, one 15 m span across the lane, rose through them);
    // WorldBuilder.BuildVerge leaves the grass out under it (PitVis). Off the track the ramps carry a 15 cm skirt along
    // their edges (no gap against the grass, seen low across). Only where Road.shader draws the track
    // (WorldBuilder.RoadShaded); otherwise the atlas quads, as before. ~2-3k vertices, one draw while the pits are in view.
    public static MeshRenderer PitRoadR;           // the pit road (null: none, or the atlas quads); WorldBuilder puts it on RoadPit.shader after the bake
    public static float PitLaneIn, PitLaneOut;      // the lane's edges (m from the centreline, on Lane.side)
    sealed class PitMB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>(), uv3 = new List<Vector2>();
        public readonly List<Vector4> uv4 = new List<Vector4>();
        public readonly List<int> tri = new List<int>();
    }
    static PitMB pitMB;
    const float PitLaneH = 0.04f, PitRampH = 0.05f, PitSkirt = 0.15f, PitRow = 2f;

    // the pit road's visible edges at track distance u (m from the centreline, unsigned, on Lane.side): the lane (inside
    // sA..sB: laneIn..laneOut) or a ramp (PitRoad.Edges, the road the tyres drive; once it has left the track its inner
    // edge reaches 0.25 m further in, so its white line runs into the lane's). line: the inner edge's white line 0..1
    // (0 while the road still lies on the track, whose own edge line is there). false: no pit road at u.
    public static bool PitVis(double u, out float vin, out float vout, out float line)
    {
        vin = vout = line = 0f;
        var lane = Lane; if (lane == null) return false;
        if (u > lane.sA && u < lane.sB) { vin = PitLaneIn; vout = PitLaneOut; line = 1f; return true; }
        return RampVis(lane, u, out vin, out vout, out line);
    }
    static bool RampVis(PitLane lane, double u, out float vin, out float vout, out float line)
    {
        bool ok = PitRoad.Edges(lane, u, out double di, out double dOut);
        float hw = (float)lane.track.HalfWidth(lane.TrackIdx(u));
        line = Mathf.Clamp01(((float)di - hw - 0.25f) / 1.5f);
        // (Adi, Dec 13: the pit entry line leads the car into the lane and is the track's edge line before it.) While the
        // road still lies on the track its inner edge reaches 0.55 m further in, so the road's inner white line (always
        // drawn on the ramps, Road.cginc) lies exactly on the track's edge line (0.15..0.40 m in from the track's edge)
        // and carries it on across the mouth; as the road leaves the track that line peels off with the road's inner
        // edge into the lane's, and the track's own edge line comes out from under the road and runs on straight.
        vin = (float)di - 0.25f * line - 0.55f * (1f - line); vout = Mathf.Max((float)dOut, vin);
        return ok;
    }

    static void PitSurface(Track t, PitLane lane)
    {
        var m = new PitMB(); pitMB = m;
        double u0 = lane.sEntry - PitRoad.Taper, u1 = lane.sExit + PitRoad.Taper;
        PitPart(m, t, lane, u0, lane.sA, false, u0);
        PitPart(m, t, lane, lane.sA, lane.sB, true, u0);
        PitPart(m, t, lane, lane.sB, u1, false, u0);
        PitRoads(t, lane, 0f, false); // footprints along the ramps, as before (the lane is under the pit building's)
    }
    // one stretch of the pit road (cut where it crosses the line: the lap distance in uv0 starts again at 0 there)
    static void PitPart(PitMB m, Track t, PitLane lane, double ua, double ub, bool onLane, double uBase)
    {
        if (ub - ua < 0.5) return;
        if (ua < 0 && ub > 0) { PitStrip(m, t, lane, ua, 0, onLane, uBase); PitStrip(m, t, lane, 0, ub, onLane, uBase); }
        else PitStrip(m, t, lane, ua, ub, onLane, uBase);
    }
    // rows every ~2 m from ua to ub. A row: the lane, 6 columns across laneIn..laneOut; a ramp, 3 columns across its
    // width plus a skirt down each edge (own vertices: the normals break at the edge, as the kerbs' faces do).
    // uv0 = the track's coordinates (signed lateral, metres along the lap), uv4 = the road's own (lateral from its
    // centre, metres along it, half width, line flags: the inner line 0..1, + 2 on the lane), uv2 = (driving line
    // offset, rubber), uv3 = edge dirt (Road.cginc, ROAD_PIT)
    static void PitStrip(PitMB m, Track t, PitLane lane, double ua, double ub, bool onLane, double uBase)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt((float)(ub - ua) / PitRow));
        int C = onLane ? 6 : 3, K = C + 5; // [skirt in, edge in, columns 0..C, edge out, skirt out]
        float L = (float)(t.N * t.ds), h = onLane ? PitLaneH : PitRampH;
        bool neg = ub <= 0; // the stretch before the line: lap distance = u + L
        int start = m.v.Count, sd = lane.side;
        for (int k = 0; k <= n; k++)
        {
            double u = ua + (ub - ua) * k / n;
            float vin, vout, line;
            if (onLane) { vin = PitLaneIn; vout = PitLaneOut; line = 1f; }
            else RampVis(lane, u, out vin, out vout, out line);
            float pc = (vin + vout) * 0.5f, hwv = Mathf.Max((vout - vin) * 0.5f, 0.001f);
            float drive = onLane ? PitLaneIn + 3.25f : (float)System.Math.Abs(lane.BaseLat(u));
            var rubber = new Vector2(Mathf.Clamp(drive - pc, -hwv, hwv), 0.3f);
            float along = neg ? Mathf.Min((float)u + L, L - 0.01f) : (float)u;
            float pAlong = (float)(u - uBase) + 40f, flags = onLane ? 3f : line;
            float skIn = onLane ? 0f : PitSkirt * line, skOut = onLane ? 0f : PitSkirt;
            for (int c = 0; c < K; c++)
            {
                int cc = Mathf.Clamp(c - 2, 0, C);
                float lat = vin + (vout - vin) * cc / C;
                float y = c == 0 ? h - skIn : c == K - 1 ? h - skOut : h;
                float pl = c == 0 ? -hwv - 0.1f : c == K - 1 ? hwv + 0.1f : lat - pc;
                lane.Pos(u, sd * lat, out double x, out double z);
                m.v.Add(new Vector3((float)x, y, (float)z));
                m.uv.Add(new Vector2(sd * lat, along));
                m.uv4.Add(new Vector4(pl, pAlong, hwv, flags));
                m.uv2.Add(rubber);
                m.uv3.Add(new Vector2(0.15f, 0.15f));
            }
            if (k == 0) continue;
            var pp = t.pts[lane.TrackIdx(u)];
            Vector3 Dn = Nrm(pp) * sd;
            int r0 = start + (k - 1) * K, r1 = start + k * K;
            for (int c = 0; c + 1 < K; c++)
            {
                if (c == 1 || c == K - 3) continue; // (an edge and its copy: same place, no face between)
                if (onLane && (c == 0 || c == K - 2)) continue; // (the lane's edges are under the pit wall and the garages: no skirt)
                Vector3 want = c == 0 ? -Dn : c == K - 2 ? Dn : Vector3.up;
                PitQuad(m, r0 + c, r0 + c + 1, r1 + c + 1, r1 + c, want);
            }
        }
    }
    static void PitQuad(PitMB m, int a, int b, int c, int d, Vector3 want)
    {
        Vector3 pa = m.v[a], pb = m.v[b], pc = m.v[c], pd = m.v[d];
        Vector3 nrm = Vector3.Cross(pb - pa, pc - pa) + Vector3.Cross(pc - pa, pd - pa);
        if (Vector3.Dot(nrm, want) >= 0f) { m.tri.Add(a); m.tri.Add(b); m.tri.Add(c); m.tri.Add(a); m.tri.Add(c); m.tri.Add(d); }
        else { m.tri.Add(a); m.tri.Add(c); m.tri.Add(b); m.tri.Add(a); m.tri.Add(d); m.tri.Add(c); }
    }

    // ================================================================ build
    public static void Build(Track t, Transform root, bool street)
    {
        Bays.Clear(); Lane = null; PitRoadR = null; pitMB = null; PitLaneIn = PitLaneOut = 0f; feet.Clear(); Tall.Clear(); Solids.Clear(); TvMounts.Clear(); fenceRs.Clear(); fansRs.Clear(); optional.Clear(); postRs.Clear(); fenceMat = null; fansMat = null; Late = null;
        if (t == null || t.N < 8 || root == null) return;
        { var tod = TimeOfDay.For(street); Shader.SetGlobalFloat("_F2Night", tod == TimeOfDay.Kind.Night ? 1f : tod == TimeOfDay.Kind.Evening ? 0.45f : 0f); } // lit windows (Baked)
        int N = t.N; float ds = (float)t.ds;
        float hw = (float)t.width * 0.5f, kerb = WorldBuilder.Kerb;
        float minClear = hw + kerb + 0.5f;
        int gfx = WorldBuilder.Gfx; bool low = gfx <= 1, high = gfx >= 3, ultra = gfx >= 4;
        bool forest = t.def != null && t.def.forest > 0.6;
        bool hills = WorldBuilder.Height != null; hillsOn = hills;
        float skirt = hills ? -1.0f : 0f; // on hills walls reach a little below the street so no gap shows on slopes
        var cutSh = Resources.Load<Shader>("BakedCutout");
        bool fences = !low && WorldBuilder.BakeReady && cutSh != null && cutSh.isSupported;
        bool decals = !low && Resources.Load<Material>("Shadow") != null; decalsOn = decals;
        var grid = new Grid(t, 25f); var big = new Grid(t, 60f);
        atlasL = new Layer(); crowdL = new Layer(); fenceL = new Layer(); grimeL = new Layer(); postL = new Layer(); fansL = new Layer();
        chunkPts = Mathf.Max(20, Mathf.RoundToInt(250f / ds)); postPts = Mathf.Max(8, Mathf.RoundToInt(40f / ds));
        tint = Color.white; aoOn = true;
        SetChunk(0);
        System.Func<int, int> W = k => ((k % N) + N) % N;

        // ---------------------------------------------------------------- barrier line = the physics wall
        float wallLat = (float)Traffic.WallOffset(t) + 0.05f;
        var curvAbs = new float[N];
        for (int i = 0; i < N; i++) curvAbs[i] = Mathf.Abs((float)t.pts[i].curv);
        float Off(int i, int sg)
        {
            float o = wallLat, kIn = 0f;
            // inside of a bend: keep well inside the radius so the offset curve cannot fold back
            for (int j = -4; j <= 4; j++) kIn = Mathf.Max(kIn, sg * (float)t.pts[W(i + j)].curv);
            if (kIn > 1e-5f) o = Mathf.Min(o, 0.8f / kIn);
            return o;
        }
        // is p clear of every part of the circuit by at least "need" (capped by the coarse grid's reach)?
        // the ad gantries' columns: kept out of the shared footprints (Blocked: the trees, the scenery and the map's
        // buildings would rearrange round them, and the rest of the world must stay as it is); only what Trackside
        // builds after them (boards, fan zones) keeps off them, here
        var gantryLegs = new List<Vector3>();
        bool Free(Vector3 p, float need)
        {
            for (int q = 0; q < gantryLegs.Count; q++) if ((gantryLegs[q] - p).sqrMagnitude < 9f) return false;
            if (Waterfront.InWater(p.x, p.z) || WorldBuilder.Pad.Contains(new Vector2(p.x, p.z)) || Blocked(p.x, p.z, 0.3f)) return false;
            return big.MinDist(p) >= Mathf.Min(need, big.cell - 1f);
        }

        // ---------------------------------------------------------------- corners (curvature peaks), outside side
        var corners = new List<int>();
        {
            int win = Mathf.Max(4, Mathf.RoundToInt(40f / ds));
            for (int i = 0; i < N; i++)
            {
                float k = curvAbs[i];
                if (k < 1f / 250f) continue;
                bool peak = true;
                for (int j = -win; j <= win && peak; j++)
                {
                    if (j == 0) continue;
                    float kj = curvAbs[W(i + j)];
                    if (kj > k || (kj == k && j < 0)) peak = false;
                }
                if (peak) corners.Add(i);
            }
            corners.Sort((a, b) => curvAbs[b].CompareTo(curvAbs[a]));
        }
        int Outside(int apex) => t.pts[apex].curv > 0 ? -1 : 1; // left-hand bend: the outside is on the right
        int Gap(int a, int b) { int d = Mathf.Abs(a - b); return Mathf.Min(d, N - d); }

        // per side flags along the lap: 0 = left (+1), 1 = right (-1)
        var dirt = new float[2, N]; var fenceZ = new bool[2, N]; var tyreZ = new bool[2, N]; var tecZ = new bool[2, N];
        int SI(int sg) => sg > 0 ? 0 : 1;
        // likely impacts: on the outside, a little after the apex of the faster-than-hairpin corners
        var impacts = new List<int>();
        {
            int maxImp = low ? 6 : 14, after = Mathf.RoundToInt(30f / ds), spread = Mathf.RoundToInt(16f / ds);
            foreach (int apex in corners)
            {
                if (impacts.Count >= maxImp) break;
                bool near = false; foreach (int u in impacts) if (Gap(u, apex) < Mathf.RoundToInt(120f / ds)) near = true;
                if (near) continue;
                impacts.Add(apex);
                int e = apex + after, s = SI(Outside(apex));
                for (int j = -spread; j <= spread; j++) dirt[s, W(e + j)] = Mathf.Max(dirt[s, W(e + j)], 1f - Mathf.Abs(j) / (float)(spread + 1));
            }
        }

        // ---------------------------------------------------------------- tyre walls: outside of the slow corners
        var tyreCorners = new List<int>();
        {
            int maxC = low ? 4 : high ? 12 : 8;
            float kMin = street ? 1f / 45f : 1f / 110f;
            int before = Mathf.RoundToInt((street ? 12f : 15f) / ds), after = Mathf.RoundToInt((street ? 14f : 45f) / ds);
            foreach (int apex in corners)
            {
                if (tyreCorners.Count >= maxC || curvAbs[apex] < kMin) break;
                bool near = false; foreach (int u in tyreCorners) if (Gap(u, apex) < Mathf.RoundToInt(60f / ds)) near = true;
                if (near) continue;
                tyreCorners.Add(apex);
                int s = SI(Outside(apex));
                // the chicanes (parkland, radius under ~45 m): Tecpro-style foam blocks instead of the belted tyre wall
                bool tec = !street && curvAbs[apex] >= 1f / 45f;
                for (int j = -before; j <= after; j++) { tyreZ[s, W(apex + j)] = true; tecZ[s, W(apex + j)] = tec; if (!street) fenceZ[s, W(apex + j)] = true; }
            }
        }

        // ---------------------------------------------------------------- pit straight: extent and side
        int pitSide = 0, pitA = 0, pitB = -1; // pit run from track index offset pitA to pitB (relative to 0), on pitSide
        bool monza = t.def != null && t.def.id == "monza";
        float laneW = 12f, garD = 15f, garH = monza ? 10.5f : 9f, bay = 8f; // (Monza: the taller pit building with the hospitality floor)
        {
            float kS = street ? 1f / 300f : 1f / 800f;
            int fwd = 0, back = 0, lim = Mathf.RoundToInt(350f / ds);
            while (fwd < lim && curvAbs[W(fwd)] < kS) fwd++;
            while (back < lim && curvAbs[W(-back)] < kS) back++;
            float s0 = -Mathf.Max(30f, back * ds * 0.85f), s1 = Mathf.Max(30f, fwd * ds * 0.85f);
            if (s1 - s0 > 280f) { float c0 = (s0 + s1) * 0.5f; s0 = Mathf.Max(s0, c0 - 140f); s1 = s0 + 280f; }
            int nb = Mathf.Max(1, Mathf.FloorToInt((s1 - s0) / bay));
            // circuit centre: the pits usually sit on the inside
            var bb = t.Bounds(); var mid = new Vector3((float)(bb.minX + bb.maxX) * 0.5f, 0, (float)(bb.minY + bb.maxY) * 0.5f);
            int bestLen = 0, bestSide = 0, bestA = 0;
            // the real pit side where the circuit data gives it (CircuitDef.pitSide); the other side only if that one has no room
            int want = t.def != null ? t.def.pitSide : 0;
            for (int pass = 0; pass < 2 && bestLen < 4; pass++)
            for (int sg = -1; sg <= 1; sg += 2)
            {
                if (want != 0 && (pass == 0) != (sg == want)) continue;
                int run = 0, runA = 0;
                for (int b = 0; b <= nb; b++)
                {
                    bool ok = b < nb;
                    if (ok)
                    {
                        float sc = s0 + (b + 0.5f) * bay; int i = W(Mathf.RoundToInt(sc / ds)); var p = t.pts[i];
                        Vector3 D = Nrm(p) * sg, T = Tan(p), c = P(p);
                        float back2 = wallLat + 0.5f + laneW + garD;
                        for (int q = 0; q < 6 && ok; q++)
                        {
                            float lat = q < 3 ? wallLat + 1f : back2, al = (q % 3 - 1) * bay * 0.5f;
                            ok = Free(c + D * lat + T * al, lat - 1.5f) && !Waterfront.InTunnel((c + D * lat).x, (c + D * lat).z);
                        }
                    }
                    if (ok) { if (run == 0) runA = b; run++; }
                    else
                    {
                        // prefer the inside of the circuit on a tie
                        var p0 = t.pts[0]; bool inside = Vector3.Dot(Nrm(p0) * sg, mid - P(p0)) > 0;
                        if (run > bestLen || (run == bestLen && run > 0 && inside)) { bestLen = run; bestSide = sg; bestA = runA; }
                        run = 0;
                    }
                }
            }
            if (bestLen >= 4)
            {
                pitSide = bestSide;
                pitA = Mathf.RoundToInt((s0 + bestA * bay) / ds);
                pitB = Mathf.RoundToInt((s0 + (bestA + bestLen) * bay) / ds);
            }
        }
        bool InPit(int i, int sg)
        {
            if (sg != pitSide || pitB < pitA) return false;
            int rel = i > N / 2 ? i - N : i;
            return rel >= pitA && rel <= pitB;
        }
        if (pitB >= pitA) for (int k = pitA; k <= pitB; k++) fenceZ[SI(pitSide), W(k)] = true;
        // catch fences (parkland): Monza has them along nearly the whole lap (straights, Curva Grande, Lesmo, Ascari,
        // Parabolica); elsewhere along the straights
        if (!street && !low)
        {
            int kw = Mathf.Max(2, Mathf.RoundToInt(30f / ds));
            for (int i = 0; i < N; i++)
            {
                float kk = 0f; for (int j = -kw; j <= kw; j += 2) kk = Mathf.Max(kk, curvAbs[W(i + j)]);
                if (monza || kk < 1f / 600f) { fenceZ[0, i] = true; fenceZ[1, i] = true; }
            }
        }

        // ---------------------------------------------------------------- pit complex
        if (pitB >= pitA)
        {
            int sg = pitSide;
            float laneIn = wallLat + 0.5f, laneOut = laneIn + laneW, backL = laneOut + garD;
            // the pit road on the track's own shader (PitSurface) where the track has it; the atlas floor otherwise
            var pitSh = WorldBuilder.RoadShaded ? Resources.Load<Shader>("RoadPit") : null;
            bool pitShaded = pitSh != null && pitSh.isSupported;
            int bays = Mathf.Max(1, Mathf.RoundToInt((pitB - pitA) * ds / bay));
            for (int b = 0; b < bays; b++)
            {
                float sa = pitA * ds + b * bay, sb = sa + bay;
                int ia = W(Mathf.RoundToInt(sa / ds)), ib = W(Mathf.RoundToInt(sb / ds));
                SetChunk(ia);
                var pa = t.pts[ia]; var pb = t.pts[ib];
                Vector3 ca = P(pa), cb = P(pb), Da = Nrm(pa) * sg, Db = Nrm(pb) * sg, T = Tan(pa), D = (Da + Db).normalized;
                Vector3 up = Vector3.up;
                // pit lane floor and the dividing line between the fast lane and the working lane (the shaded pit road
                // draws both itself, and the edge lines; the markings below sit above either: 5.6-6.5 cm)
                if (!pitShaded)
                {
                    Quad(A, ca + Da * laneIn + up * 0.03f, cb + Db * laneIn + up * 0.03f, cb + Db * laneOut + up * 0.03f, ca + Da * laneOut + up * 0.03f, up, TracksideArt.Sw(TracksideArt.PitAsphalt));
                    float lineL = laneIn + 6.5f;
                    Quad(A, ca + Da * lineL + up * 0.04f, cb + Db * lineL + up * 0.04f, cb + Db * (lineL + 0.15f) + up * 0.04f, ca + Da * (lineL + 0.15f) + up * 0.04f, up, TracksideArt.Sw(TracksideArt.LineWhite));
                }
                // the pit box: a white rectangle on the working lane where the car stops (centre 8.6 m out from the wall lane edge)
                {
                    float boxLat = laneIn + 8.6f; Vector3 mid = (ca + cb) * 0.5f + D * boxLat;
                    float lw = 0.1f, hf = 3.0f, hs = 1.45f;
                    void Strip(float g0, float g1, float h0, float h1) { Vector3 bq = mid + up * 0.056f; Quad(A, bq + T * g0 + D * h0, bq + T * g1 + D * h0, bq + T * g1 + D * h1, bq + T * g0 + D * h1, up, TracksideArt.Sw(TracksideArt.LineWhite)); }
                    Strip(-hf, hf, -hs, -hs + lw); Strip(-hf, hf, hs - lw, hs); Strip(-hf, -hf + lw, -hs, hs); Strip(hf - lw, hf, -hs, hs);
                    Strip(-0.05f, 0.05f, -hs - 0.5f, -hs); // nose mark: where the front axle stops
                    Bays.Add(new PitBay { centre = new Vector3(mid.x, 0, mid.z), fwd = T, side = D, garageDist = laneOut - boxLat, idx = ia });
                }
                // pit-lane markings: a white line along the wall side of the fast lane; the speed-limit lines across the lane
                // at both ends of the pits, "SPEED LIMIT 80" painted (elongated, for the driver) before the entry line
                if (!pitShaded) Quad(A, ca + Da * (laneIn + 0.25f) + up * 0.04f, cb + Db * (laneIn + 0.25f) + up * 0.04f, cb + Db * (laneIn + 0.37f) + up * 0.04f, ca + Da * (laneIn + 0.37f) + up * 0.04f, up, TracksideArt.Sw(TracksideArt.LineWhite));
                if (b == 0 || b == bays - 1)
                {
                    Vector3 e0 = b == 0 ? ca : cb, eD = b == 0 ? Da : Db, eT = T * (b == 0 ? 1f : -1f);
                    Quad(A, e0 + eD * laneIn + up * 0.058f, e0 + eD * laneIn + eT * 0.35f + up * 0.058f, e0 + eD * laneOut + eT * 0.35f + up * 0.058f, e0 + eD * laneOut + up * 0.058f, up, TracksideArt.Sw(TracksideArt.LineWhite));
                    if (b == 0 && !low)
                    {
                        Vector3 R = Vector3.Cross(up, T).normalized, lc = ca + Da * (laneIn + 3.25f) - T * 2.2f + up * 0.065f;
                        Quad(A, lc - R * 3.1f - T * 1.3f, lc + R * 3.1f - T * 1.3f, lc + R * 3.1f + T * 1.3f, lc - R * 3.1f + T * 1.3f, up, TracksideArt.PitText);
                    }
                }
                // garage front: door below, glass above, parapet with an advertiser on top
                Vector3 fa = ca + Da * laneOut, fb = cb + Db * laneOut, ba = ca + Da * backL, bk = cb + Db * backL;
                Vector3 fwdFace = -D;
                bool aFirst = Vector3.Dot(Vector3.Cross(fwdFace, up), fb - fa) > 0; // a on the viewer's left?
                Vector3 L0 = aFirst ? fa : fb, R0 = aFirst ? fb : fa;
                if (skirt < 0f) Wall(A, L0, R0, skirt, 0.04f, fwdFace, TracksideArt.Sw(TracksideArt.BuildGrey)); // open front: the garage inside is PitGarage.cs
                // above the garages: a lintel, a glass curtain wall, a balcony slab cantilevered over the lane with a glass
                // balustrade, the hospitality floor set back behind it, and a deep roof slab on slim columns whose fascia
                // carries the circuit's name and a few advertisers (not a billboard on every bay)
                float roofY = garH + 1.6f, y1 = 4.5f, fascia = 0.9f, y2 = y1 + (roofY - fascia - y1) * 0.5f;
                const float setB = 1.4f, balc = 1.1f, eave = 1.7f;
                Vector3 oB = -D * balc, oS = D * setB, oE = -D * eave;
                Wall(A, L0, R0, y1, y1 + 0.5f, fwdFace, TracksideArt.Sw(TracksideArt.BuildWhite));
                aoOn = false;
                Wall(A, L0, R0, y1 + 0.5f, y2, fwdFace, TracksideArt.GlassWall);
                Wall(A, L0 + oS, R0 + oS, y2 + 0.3f, roofY - fascia, fwdFace, TracksideArt.GlassWall);
                Pieces(A, L0 + oB, R0 + oB, y2 + 0.3f, y2 + 1.35f, fwdFace, TracksideArt.Balustrade, 2f);
                aoOn = true;
                Wall(A, L0 + oB, R0 + oB, y2, y2 + 0.3f, fwdFace, TracksideArt.Sw(TracksideArt.BuildWhite));
                Quad(A, fa + oB + up * y2, fb + oB + up * y2, fb + up * y2, fa + up * y2, -up, TracksideArt.Sw(TracksideArt.RoofUnder));
                Quad(A, fa + oB + up * (y2 + 0.3f), fb + oB + up * (y2 + 0.3f), fb + oS + up * (y2 + 0.3f), fa + oS + up * (y2 + 0.3f), up, TracksideArt.Sw(TracksideArt.Concrete));
                // white fin between the bays (first floor) and the slim roof column on the balcony edge
                Box(A, fa - D * 0.16f + up * ((y1 + y2) * 0.5f), T, up, D, 0.16f, (y2 - y1) * 0.5f, 0.16f, TracksideArt.BuildWhite);
                Box(A, fa - D * (balc - 0.12f) + up * ((y2 + 0.3f + roofY - fascia) * 0.5f), T, up, D, 0.08f, (roofY - fascia - y2 - 0.3f) * 0.5f, 0.08f, TracksideArt.Steel);
                // roof slab: fascia, soffit
                aoOn = false;
                Wall(A, L0 + oE, R0 + oE, roofY - fascia, roofY, fwdFace,
                     monza && b % 6 == 3 ? TracksideArt.NameSign : b % 6 == 0 ? TracksideArt.Ad(b / 6 * 5 + 2) : TracksideArt.Sw(TracksideArt.RoofWhite));
                aoOn = true;
                // soffit: cool-grey composite panels (three per bay) with two downlights, not one flat brown slab
                tint = new Color(0.84f, 0.87f, 0.92f);
                for (int q = 0; q < 3; q++)
                {
                    Vector3 sa0 = Vector3.Lerp(fa, fb, q / 3f), sb0 = Vector3.Lerp(fa, fb, (q + 1) / 3f), yS = up * (roofY - fascia);
                    Quad(A, sa0 + oE + yS, sb0 + oE + yS, sb0 + oS + yS, sa0 + oS + yS, -up, TracksideArt.PanelWall);
                }
                tint = Color.white;
                if (!low)
                {
                    aoOn = false;
                    for (int q = 0; q < 2; q++)
                    {
                        Vector3 lc = Vector3.Lerp(fa, fb, 0.25f + 0.5f * q) - D * 0.2f + up * (roofY - fascia - 0.02f);
                        Quad(A, lc - T * 0.3f - D * 0.12f, lc + T * 0.3f - D * 0.12f, lc + T * 0.3f + D * 0.12f, lc - T * 0.3f + D * 0.12f, -up, TracksideArt.Sw(TracksideArt.PaintWhite));
                    }
                    aoOn = true;
                }
                // guests on the balcony
                if (!low && Rand(b, 91) < 0.45f)
                    Standing(L0 + oB * 0.45f + (R0 - L0) * 0.08f, R0 + oB * 0.45f - (R0 - L0) * 0.08f, y2 + 0.3f, 1.7f, D, Rand(b, 92) < 0.5f ? 0 : 1, 9100 + b);
                // back, roof
                tint = new Color(0.94f, 0.96f, 1f);
                Pieces(A, ba, bk, skirt, garH + 1.6f, D, TracksideArt.Cladding, 4f);
                tint = Color.white;
                Quad(A, fa + oE + up * roofY, fb + oE + up * roofY, bk + up * roofY, ba + up * roofY, up, TracksideArt.Sw(TracksideArt.RoofUnder));
                // roof-top: a glazed penthouse at both ends (race control, the stair heads), louvred plant in between
                if (b == 0 || b == bays - 1 || b % 5 == 2)
                {
                    bool pent = b == 0 || b == bays - 1;
                    Vector3 rc = (fa + fb + ba + bk) * 0.25f + D * (pent ? -1.5f : 2f);
                    bool rcT = b == 0 && !low; // race control: two glazed storeys, a sign to the track
                    float ph = rcT ? 3.0f : pent ? 1.7f : 0.9f, pl = pent ? bay * 0.5f - 0.5f : 2.2f, pd = pent ? 3.6f : 1.6f;
                    Box(A, rc + up * (roofY + ph), T, up, D, pl, ph, pd, pent ? TracksideArt.BuildWhite : TracksideArt.BuildGrey);
                    aoOn = false;
                    if (rcT)
                    {
                        // glazed on the three sides that see the track, a slab line between the floors, the sign over them
                        for (int f2 = 0; f2 < 2; f2++)
                        {
                            float g0 = roofY + 0.5f + f2 * 2.9f, g1 = g0 + 2.1f;
                            Panel(A, rc - D * (pd + 0.02f), -D, pl - 0.25f, g0, g1, TracksideArt.GlassWall);
                            Panel(A, rc + T * (pl + 0.02f), T, pd - 0.3f, g0, g1, TracksideArt.GlassWall);
                            Panel(A, rc - T * (pl + 0.02f), -T, pd - 0.3f, g0, g1, TracksideArt.GlassWall);
                        }
                        Panel(A, rc - D * (pd + 0.04f), -D, pl - 0.25f, roofY + 2f * ph - 0.5f, roofY + 2f * ph - 0.05f, TracksideArt.RaceControl);
                    }
                    else if (pent) Panel(A, rc - D * (pd + 0.02f), -D, pl - 0.3f, roofY + 0.9f, roofY + 2.9f, TracksideArt.GlassWall);
                    else Panel(A, rc - D * (pd + 0.02f), -D, pl - 0.15f, roofY + 0.15f, roofY + 1.65f, TracksideArt.Louvre);
                    aoOn = true;
                    if (pent) Box(A, rc + up * (roofY + 2f * ph + 0.12f), T, up, D, pl + 0.5f, 0.12f, pd + 0.6f, TracksideArt.RoofWhite, true);
                    if (rcT) AddSolid(rc, T, pl + 0.6f, pd + 0.6f, roofY, roofY + 2f * ph + 2f, true);
                    if (rcT) { Box(A, rc + up * (roofY + 2f * ph + 1.0f), T, up, D, 0.05f, 0.9f, 0.05f, TracksideArt.Steel); Box(A, rc + T * (pl - 0.6f) + up * (roofY + 2f * ph + 0.6f), T, up, D, 0.6f, 0.5f, 0.6f, TracksideArt.BuildGrey); }
                }
                // ends of the building
                if (b == 0) Pieces(A, fa, ba, skirt, garH + 1.6f, -T, TracksideArt.PanelWall, 4f);
                if (b == bays - 1) Pieces(A, fb, bk, skirt, garH + 1.6f, T, TracksideArt.PanelWall, 4f);
                // canopy over the working lane, and a garage divider pillar
                if (!low)
                {
                    float cy = 4.6f, cIn = laneOut - 3.5f;
                    Vector3 ia3 = ca + Da * cIn, ib3 = cb + Db * cIn;
                    Quad(A, ia3 + up * (cy + 0.3f), ib3 + up * (cy + 0.3f), fb + up * (cy + 0.3f), fa + up * (cy + 0.3f), up, TracksideArt.Sw(TracksideArt.RoofWhite));
                    Quad(A, ia3 + up * cy, ib3 + up * cy, fb + up * cy, fa + up * cy, -up, TracksideArt.Sw(TracksideArt.RoofUnder));
                    Wall(A, ia3, ib3, cy, cy + 0.3f, -D, TracksideArt.Sw(TracksideArt.RoofWhite));
                    Box(A, fa - D * 0.2f + up * 2.3f, T, up, D, 0.2f, 2.3f, 0.2f, TracksideArt.BuildWhite);
                }
                // (the team pit-wall stands are PitGarage.cs)
                AddFoot((ca + cb) * 0.5f + D * ((laneIn + backL) * 0.5f), T, bay * 0.5f + 0.5f, (backL - laneIn) * 0.5f + 0.5f);
                AddSolid((ca + cb) * 0.5f + D * ((laneOut + backL) * 0.5f), T, bay * 0.5f + 0.3f, (backL - laneOut) * 0.5f + 1.5f, -1f, garH + 5.5f, true); // the building
                AddSolid((ca + cb) * 0.5f + D * (laneOut - 1.75f), T, bay * 0.5f + 0.3f, 1.9f, 4.3f, 5.1f, true); // canopy over the working lane
            }
            // pit-wall gantry before the line: a steel portal on the pit wall carrying the timing screens, one to the
            // pit lane and one to the track (lap count / order), with an advertiser along the beam
            if (!low)
            {
                int ig = W(Mathf.RoundToInt(-40f / ds));
                if (InPit(ig, sg))
                {
                    SetChunk(ig);
                    var p = t.pts[ig]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    Vector3 c = P(p) + D * (Off(ig, sg) + 0.25f);
                    const float hlG = 4.2f, yb = 5.4f;
                    for (int e = -1; e <= 1; e += 2)
                    {
                        Box(A, c + T * (e * hlG) + up * ((1.15f + yb) * 0.5f), T, up, D, 0.13f, (yb - 1.15f) * 0.5f, 0.13f, TracksideArt.GantryDark);
                        Box(A, c + T * (e * hlG) + up * 1.2f, T, up, D, 0.25f, 0.05f, 0.25f, TracksideArt.Steel);
                    }
                    Box(A, c + up * (yb + 0.25f), T, up, D, hlG + 0.3f, 0.25f, 0.2f, TracksideArt.GantryDark, true);
                    Box(A, c + up * 4.3f, T, up, D, hlG - 0.9f, 0.95f, 0.16f, TracksideArt.GantryDark, true);
                    aoOn = false;
                    Panel(A, c - D * 0.18f, -D, hlG - 1.05f, 3.5f, 5.1f, TracksideArt.Screen);
                    Panel(A, c + D * 0.18f, D, hlG - 1.05f, 3.5f, 5.1f, TracksideArt.Screen);
                    Panel(A, c - D * 0.21f, -D, hlG + 0.3f, yb + 0.02f, yb + 0.48f, TracksideArt.Ad(5));
                    Panel(A, c + D * 0.21f, D, hlG + 0.3f, yb + 0.02f, yb + 0.48f, TracksideArt.Ad(12));
                    aoOn = true;
                    AddSolid(c, T, hlG + 0.6f, 0.6f, 1f, yb + 0.6f, true); Tall.Add(c);
                }
            }
            // Monza: the podium cantilevered from the pit building's roof out over the pit lane, the pit wall and part of
            // the track, just past the line: slab with an advertiser fascia and glass balustrade, the three steps, a light roof
            if (monza && !low)
            {
                int ip = W(Mathf.RoundToInt(28f / ds));
                if (InPit(ip, sg))
                {
                    SetChunk(ip);
                    var p = t.pts[ip]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up, c = P(p);
                    float y = garH + 2.4f, latIn = hw - 3.5f, latOut = laneOut + 3f, hlP = 9f, hd = (latOut - latIn) * 0.5f;
                    Vector3 mid = c + D * ((latIn + latOut) * 0.5f), front = c + D * latIn;
                    Box(A, mid + up * y, T, up, D, hlP, 0.45f, hd, TracksideArt.BuildWhite, true);
                    for (int s2 = -1; s2 <= 1; s2 += 2) Box(A, mid + T * (s2 * (hlP - 1.2f)) + up * (y - 0.9f), T, up, D, 0.3f, 0.45f, hd, TracksideArt.Steel, true);
                    Panel(A, front - D * 0.02f, -D, hlP, y - 0.45f, y + 0.45f, TracksideArt.Ad(7));
                    Panel(A, front + D * 0.15f, -D, hlP, y + 0.45f, y + 1.5f, TracksideArt.Sw(TracksideArt.GlassDark));
                    float[] stepH = { 0.9f, 0.6f, 0.45f }, stepAt = { 0f, -1.9f, 1.9f };
                    for (int q = 0; q < 3; q++)
                        Box(A, front + D * 3.5f + T * stepAt[q] + up * (y + 0.45f + stepH[q] * 0.5f), T, up, D, 0.9f, stepH[q] * 0.5f, 0.8f, TracksideArt.PaintWhite);
                    Box(A, mid + up * (y + 4.6f), T, up, D, hlP + 0.5f, 0.15f, hd + 0.5f, TracksideArt.RoofWhite, true);
                    // the slab seen from below (the chase and cockpit cameras pass right under it): cool-grey composite
                    // panels in a ~3 m grid, four steel beams across, rows of downlights; a dark shadow gap and a white
                    // trim round the advertiser fascia, sponsor boards on both ends
                    {
                        float yu = y - 0.47f;
                        int nu = Mathf.Max(1, Mathf.RoundToInt(2f * hlP / 3f)), nv = Mathf.Max(1, Mathf.RoundToInt(2f * hd / 3f));
                        tint = new Color(0.82f, 0.85f, 0.90f);
                        for (int iu = 0; iu < nu; iu++)
                            for (int iv = 0; iv < nv; iv++)
                            {
                                Vector3 q0 = mid + T * (-hlP + 2f * hlP * iu / nu) + D * (-hd + 2f * hd * iv / nv) + up * yu;
                                Vector3 du = T * (2f * hlP / nu), dv = D * (2f * hd / nv);
                                Quad(A, q0, q0 + du, q0 + du + dv, q0 + dv, -up, TracksideArt.PanelWall);
                            }
                        tint = Color.white;
                        for (int k = 0; k < 4; k++)
                            Box(A, mid + T * (-hlP + 2f * hlP * (k + 0.5f) / 4f) + up * (yu - 0.25f), T, up, D, 0.16f, 0.25f, hd - 0.15f, TracksideArt.Steel, true);
                        aoOn = false;
                        for (int k = 0; k < 4; k++)
                            for (int r = 0; r < Mathf.Max(1, Mathf.RoundToInt(2f * hd / 2.6f)); r++)
                            {
                                float al = -hlP + 2f * hlP * (k + 0.5f) / 4f + hlP / 4f, ac = -hd + 1.3f + 2.6f * r;
                                if (al > hlP - 0.6f || ac > hd - 0.5f) continue;
                                Vector3 lc = mid + T * al + D * ac + up * (yu - 0.01f);
                                Quad(A, lc - T * 0.22f - D * 0.22f, lc + T * 0.22f - D * 0.22f, lc + T * 0.22f + D * 0.22f, lc - T * 0.22f + D * 0.22f, -up, TracksideArt.Sw(TracksideArt.PaintWhite));
                            }
                        Panel(A, front - D * 0.03f, -D, hlP + 0.02f, y - 0.62f, y - 0.46f, TracksideArt.Sw(TracksideArt.GantryDark));
                        Panel(A, front - D * 0.035f, -D, hlP + 0.02f, y + 0.41f, y + 0.5f, TracksideArt.Sw(TracksideArt.PaintWhite));
                        Panel(A, mid + T * (hlP + 0.03f), T, hd - 0.2f, y - 0.42f, y + 0.42f, TracksideArt.Ad(3));
                        Panel(A, mid - T * (hlP + 0.03f), -T, hd - 0.2f, y - 0.42f, y + 0.42f, TracksideArt.Ad(10));
                        aoOn = true;
                    }
                    AddSolid(mid, T, hlP + 0.6f, hd + 0.6f, y - 1f, y + 4.9f, true);
                    // spectators on the podium slab behind the balustrade, and along the pit-building roof terrace
                    Standing(front + D * 0.7f - T * (hlP - 0.5f), front + D * 0.7f + T * (hlP - 0.5f), y + 0.45f, 1.7f, D, 1, 4242);
                    Standing(front + D * 1.9f - T * (hlP - 1.5f), front + D * 1.9f + T * (hlP - 1.5f), y + 0.45f, 1.7f, D, 0, 4243);
                    for (int s2 = -1; s2 <= 1; s2 += 2) for (int s3 = -1; s3 <= 1; s3 += 2)
                        Box(A, mid + T * (s2 * hlP) + D * (s3 * hd) + up * (y + 2.5f), T, up, D, 0.1f, 2.05f, 0.1f, TracksideArt.Steel);
                }
            }
            // pit-building roof terrace: guests standing along the front edge of the roof above the garages
            if (!low && pitB >= pitA && sg == pitSide)
            {
                float step = 9f;
                int nT = Mathf.FloorToInt((pitB - pitA) * ds / step);
                for (int k = 0; k < nT; k++)
                {
                    float sc = pitA * ds + (k + 0.5f) * step;
                    if (monza && Mathf.Abs(sc - 28f) < 13f) continue;
                    if (Rand(k, 71) < 0.25f) continue;
                    int i = W(Mathf.RoundToInt(sc / ds)); var p = t.pts[i];
                    Vector3 T = Tan(p), D = Nrm(p) * sg, c = P(p) + D * (laneOut + 1.6f);
                    SetChunk(i);
                    Standing(c - T * (step * 0.45f), c + T * (step * 0.45f), garH + 1.6f, 1.7f, D, Rand(k, 72) < 0.5f ? 0 : 1, 7000 + k);
                }
            }
            // the pit lane path (PitLane.cs): the fast lane's centre, every box by its track distance and offset
            if (Bays.Count > 0)
            {
                var pitBu = new List<double>(); var pitBl = new List<double>();
                foreach (var pitBay in Bays)
                {
                    var pitNear = t.Nearest(pitBay.centre.x, pitBay.centre.z); var pitTp = t.pts[pitNear.idx];
                    pitBu.Add(PitLane.RelS(t, pitNear.idx) + (pitBay.centre.x - pitTp.x) * pitTp.tx + (pitBay.centre.z - pitTp.y) * pitTp.ty); pitBl.Add(pitNear.lateral);
                }
                Lane = new PitLane(t, sg, pitA * ds, pitB * ds, laneIn + 3.25, pitBu, pitBl);
                PitLaneIn = laneIn; PitLaneOut = laneOut;
                if (pitShaded) PitSurface(t, Lane); else PitRoads(t, Lane, hw + kerb + 0.3f);
                PitGarage.Build(N, root, gfx); // garage interiors, gantries, pit-wall stands (outside the world root; see PitGarage.cs)
            }
            // paddock motorhomes behind the garages (High, parkland)
            if (high && !street)
            {
                int[] stripe = { TracksideArt.StripeRed, TracksideArt.StripeTeal, TracksideArt.StripeYellow, TracksideArt.StripeBlue };
                float step = 17f;
                int n = Mathf.FloorToInt((pitB - pitA) * ds / step);
                for (int r = 0; r < 2; r++)
                    for (int k = 0; k < n; k++)
                    {
                        float sc = pitA * ds + (k + 0.5f) * step; int i = W(Mathf.RoundToInt(sc / ds)); var p = t.pts[i];
                        Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                        float lat = backL + 8f + r * 9f;
                        Vector3 c = P(p) + D * lat;
                        if (!Free(c, lat - 3f) || !Free(c + T * 7f, lat - 3f) || !Free(c - T * 7f, lat - 3f)) continue;
                        SetChunk(i);
                        Box(A, c + up * 1.9f, T, up, D, 6.5f, 1.9f, 1.3f, TracksideArt.BuildWhite);
                        Box(A, c + up * 1.2f, T, up, D, 6.52f, 0.25f, 1.32f, stripe[(k + r) % stripe.Length]);
                        AddFoot(c, T, 7f, 1.6f, 3.9f); AoPad(c, T, D, 6.5f, 1.3f, 1.2f);
                    }
            }
        }

        // ---------------------------------------------------------------- grandstands
        const float RowD = 0.85f, RowH = 0.45f;
        // seat-block colours (team colours): the atlas swatch for the tread and the same colour for the empty seats in the
        // crowd texture (uv1, linear, relative to the texture's light grey seats: ~0.56 linear)
        int[] teamSeat = { TracksideArt.SeatRed, TracksideArt.SeatBlue, TracksideArt.PaintYellow, TracksideArt.SeatGreen,
                           TracksideArt.MarshalOrange, TracksideArt.StripeTeal, TracksideArt.SeatGrey, TracksideArt.PaintWhite };
        Color32[] teamSrgb = { new Color32(170, 34, 38, 255), new Color32(34, 68, 148, 255), new Color32(228, 186, 30, 255), new Color32(30, 120, 64, 255),
                               new Color32(238, 118, 22, 255), new Color32(20, 140, 140, 255), new Color32(138, 138, 143, 255), new Color32(236, 236, 230, 255) };
        var teamSeatC = new Color[teamSeat.Length];
        for (int k = 0; k < teamSeat.Length; k++) { Color lc = ((Color)teamSrgb[k]).linear; teamSeatC[k] = new Color(Mathf.Min(1.6f, lc.r / 0.56f), Mathf.Min(1.6f, lc.g / 0.56f), Mathf.Min(1.6f, lc.b / 0.56f), 1f); }
        Color[] crowdTints = { new Color(1f, 1f, 1f), new Color(1.08f, 0.94f, 0.82f), new Color(0.9f, 0.96f, 1.08f), new Color(1.05f, 1.02f, 0.84f), new Color(0.86f, 0.86f, 0.88f) };
        Color[] standClad = { new Color(0.50f, 0.58f, 0.74f), new Color(0.72f, 0.73f, 0.76f), new Color(0.46f, 0.62f, 0.52f), new Color(0.78f, 0.56f, 0.48f) };
        int standNo = 0, screenNo = 0; bool endScreens = true; // (false: stands in a row, no screen between them)
        // a big screen on two lattice legs behind the barrier at track point qi, side qs, "behind" m beyond the barrier
        // line and "along" m down the track, facing the track
        bool BigScreen(int qi, int qs, float behind, float along)
        {
            int qk = W(qi + Mathf.RoundToInt(along / ds));
            if (InPit(qk, qs) || curvAbs[qk] > 1f / 60f) return false;
            var qp = t.pts[qk];
            Vector3 qT = Tan(qp), qD = Nrm(qp) * qs, qu = Vector3.up;
            float lat = Off(qk, qs) + behind;
            Vector3 qc = P(qp) + qD * lat;
            if (!Free(qc, lat - 1.5f) || !Free(qc + qT * 4.5f, lat - 1.5f) || !Free(qc - qT * 4.5f, lat - 1.5f)) return false;
            SetChunk(qk);
            const float y0 = 3.4f, y1 = 8.2f, hwS = 4.6f;
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 leg = qc + qT * (e * 3.2f) + qD * 0.45f;
                Pieces(A, leg - qT * 0.35f - qD * 0.31f, leg + qT * 0.35f - qD * 0.31f, skirt, y0, -qD, TracksideArt.ScaffoldR, 2f);
                Box(A, leg + qu * (y0 * 0.5f + skirt * 0.5f), qT, qu, qD, 0.35f, y0 * 0.5f - skirt * 0.5f, 0.3f, TracksideArt.Scaffold);
            }
            Box(A, qc + qD * 0.35f + qu * ((y0 + y1) * 0.5f), qT, qu, qD, hwS, (y1 - y0) * 0.5f, 0.35f, TracksideArt.GantryDark, true);
            aoOn = false;
            Panel(A, qc - qD * 0.02f, -qD, hwS - 0.15f, y0 + 0.15f, y1 - 0.15f, TracksideArt.Screen);
            aoOn = true;
            Panel(A, qc - qD * 0.03f, -qD, hwS, y1, y1 + 0.9f, TracksideArt.Ad(BoldAds[screenNo % BoldAds.Length]));
            screenNo++;
            AddFoot(qc + qD * 0.4f, qT, hwS + 0.5f, 1.2f, y1 + 1.0f); Tall.Add(qc);
            return true;
        }
        bool Stand(int i, int sg, float halfL, int rows, bool roof)
        {
            var p = t.pts[i];
            Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
            float baseH = street ? 2.4f : 1.4f, depth = rows * RowD;
            float front0 = Off(i, sg) + (street ? 1.8f : 4.5f);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                float front = front0 + attempt * 5f;
                Vector3 O = P(p) + D * front;
                bool ok = true;
                for (int q = 0; q <= 6 && ok; q++)
                {
                    float al = -halfL - 1f + q * (2f * halfL + 2f) / 6f;
                    ok = Free(O + T * al, front - 2f) && Free(O + T * al + D * (depth + 1f), front + depth - 2f);
                }
                if (!ok) continue;
                SetChunk(i);
                int id = standNo++;
                float topY = baseH + (rows - 1) * RowH;
                float backTop = roof ? topY + 4.4f : topY + 1.1f;
                // each stand has its own cladding colour (tint over the ribbed steel): blue, grey, green, terracotta
                Color cladC = street ? new Color(0.4f, 0.41f, 0.44f) : standClad[id % standClad.Length];
                // front: a low poured-concrete wall, the advertisers' band on top of it
                int panels = Mathf.Max(1, Mathf.RoundToInt(halfL * 2f / 8f));
                float pw = halfL * 2f / panels;
                for (int k = 0; k < panels; k++)
                {
                    Vector3 c = O + T * (-halfL + (k + 0.5f) * pw);
                    tint = new Color(0.86f, 0.86f, 0.86f);
                    Panel(A, c, -D, pw * 0.5f, skirt, baseH - 0.9f, TracksideArt.ConcreteWall);
                    tint = Color.white;
                    Panel(A, c, -D, pw * 0.5f, baseH - 0.9f, baseH, TracksideArt.Ad(id * 3 + k));
                }
                // steel columns and a beam along the front of the stand
                for (int k = 0; k <= panels; k++)
                    Box(A, O + T * (-halfL + k * pw) - D * 0.12f + up * (baseH * 0.5f + skirt * 0.5f), T, up, D, 0.1f, baseH * 0.5f - skirt * 0.5f, 0.1f, TracksideArt.GantryDark);
                Box(A, O - D * 0.12f + up * (baseH + 0.05f), T, up, D, halfL, 0.08f, 0.12f, TracksideArt.GantryDark);
                // rows: riser, concrete tread, then per section (between two stair aisles) the seats and the crowd on them
                int secs = Mathf.Max(1, Mathf.RoundToInt(halfL * 2f / 9f));
                float sl = halfL * 2f / secs; const float aisle = 0.55f;
                // seat blocks in team colours: one colour per section, the upper tier another (Monza: mostly red)
                int split = rows >= 9 ? rows / 2 + 1 : rows;
                int Blk(int s, int tier)
                {
                    int hb = id * 131 + s * 7 + tier * 3;
                    if (monza && Rand(hb, 41) < 0.42f) return 0;
                    return (int)(Rand(hb, 42) * teamSeat.Length) % teamSeat.Length;
                }
                for (int r = 0; r < rows; r++)
                {
                    float y = baseH + r * RowH, d0 = r * RowD, d1 = d0 + RowD;
                    // ambient occlusion under the roof: the further back (and the lower the sky seen past the roof's
                    // edge), the darker the rows, the seats and the people on them
                    float fr0 = rows > 1 ? (float)r / (rows - 1) : 0f, rowAo = roof ? Mathf.Lerp(0.92f, 0.5f, fr0 * fr0 * (3f - 2f * fr0)) : 1f;
                    Color rowT = new Color(rowAo, rowAo, rowAo * 1.03f);
                    tint = rowT;
                    Vector3 l0 = O - T * halfL + D * d0, r0 = O + T * halfL + D * d0, l1 = O - T * halfL + D * d1, r1 = O + T * halfL + D * d1;
                    if (r > 0) Quad(A, l0 + up * (y - RowH), r0 + up * (y - RowH), r0 + up * y, l0 + up * y, -D, TracksideArt.Sw(TracksideArt.ConcreteDark));
                    Quad(A, l0 + up * y, r0 + up * y, r1 + up * y, l1 + up * y, up, TracksideArt.Sw(TracksideArt.Concrete)); // the aisles' steps show between the seat blocks
                    // stair aisles: a yellow nosing on every step, and a handrail down the middle (Medium / High)
                    if (!low)
                        for (int s = 0; s <= secs; s++)
                        {
                            float xa = -halfL + s * sl;
                            if (s == 0 || s == secs) continue;
                            Vector3 nc = O + T * xa + D * (d0 + 0.03f) + up * (y + 0.008f);
                            Quad(A, nc - T * 0.45f, nc + T * 0.45f, nc + T * 0.45f + D * 0.06f, nc - T * 0.45f + D * 0.06f, up, TracksideArt.Sw(TracksideArt.PaintYellow));
                            if (r == 0) Strut(A, O + T * xa + up * (baseH + 0.95f), O + T * xa + D * (depth - 0.4f) + up * (baseH + (rows - 1) * RowH + 0.95f), 0.025f, TracksideArt.Steel);
                            if ((r & 3) == 1) Box(A, O + T * xa + D * (d0 + 0.4f) + up * (y + 0.48f), T, up, D, 0.025f, 0.48f, 0.025f, TracksideArt.Steel);
                        }
                    for (int s = 0; s < secs; s++)
                    {
                        float x0 = -halfL + s * sl + aisle, x1 = -halfL + (s + 1) * sl - aisle, wSec = x1 - x0;
                        // team-coloured seat blocks
                        Vector3 ta = O + T * x0 + D * d0, tb = O + T * x1 + D * d0;
                        int blk = Blk(s, r < split ? 0 : 1);
                        Quad(A, ta + up * (y + 0.012f), tb + up * (y + 0.012f), tb + D * RowD + up * (y + 0.012f), ta + D * RowD + up * (y + 0.012f), up, TracksideArt.Sw(teamSeat[blk]));
                        int h = id * 997 + r * 31 + s;
                        int band = Rand(h, 1) < 0.78f ? (Rand(h, 2) < (monza ? 0.35f : 0.5f) ? 0 : 1) : (Rand(h, 3) < 0.7f ? 2 : 3);
                        float u0 = Rand(h, 4), len = wSec / (32f * 0.55f);
                        Color ct = crowdTints[(int)(Rand(h, 5) * crowdTints.Length) % crowdTints.Length] * (0.9f + 0.2f * Rand(h, 6)) * rowAo;
                        var tc = teamSeatC[blk]; seatTint = new Vector4(tc.r, tc.g, tc.b, 1f);
                        tint = ct; aoOn = false;
                        Vector3 sa = ta + D * 0.2f, sb = tb + D * 0.2f;
                        Vector3 back = D * 0.3f;
                        Quad(C, sa + up * y, sb + up * y, sb + back + up * (y + 1.0f), sa + back + up * (y + 1.0f), -D + up * 0.3f,
                             new Vector4(u0, band * 0.25f + 0.01f, u0 + len, band * 0.25f + 0.24f));
                        seatTint = new Vector4(0.36f, 0.37f, 0.40f, 1f);
                        tint = rowT; aoOn = true;
                        // fans standing at the front rail
                        if (r == 0 && Rand(h, 7) < 0.45f)
                            Standing(O + T * (x0 + wSec * 0.1f) - D * 0.15f, O + T * (x1 - wSec * 0.1f) - D * 0.15f, baseH, 1.5f, D, Rand(h, 8) < 0.5f ? 0 : 1, h);
                    }
                    tint = Color.white;
                    // stepped infill under the rows at both ends, in the stand's cladding
                    for (int e = -1; e <= 1; e += 2)
                    {
                        Vector3 en = T * e, ea = O + T * (e * halfL) + D * d0, eb = O + T * (e * halfL) + D * d1;
                        tint = cladC;
                        Wall(A, ea, eb, skirt, y, en, TracksideArt.Sub(TracksideArt.Cladding, 0f, 0.25f, 0f, 1f));
                        tint = Color.white;
                    }
                }
                // vomitories: concrete "dog houses" on the rake at every other aisle, their dark mouths facing the track
                if (rows >= 9)
                    for (int s = 1; s < secs; s += 2)
                    {
                        int vr = rows / 2 - 1;
                        Vector3 vc = O + T * (-halfL + s * sl) + D * (vr * RowD + 1.0f);
                        float vy = baseH + vr * RowH;
                        Box(A, vc + up * (vy + 1.15f), T, up, D, 1.45f, 1.15f, 1.0f, TracksideArt.Concrete);
                        aoOn = false;
                        Panel(A, vc - D * 1.02f, -D, 1.45f, vy, vy + 2.3f, TracksideArt.Vomitory);
                        aoOn = true;
                    }
                // ends: a white raker beam along the rake and a glazed wind screen above it (seen from both sides)
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector3 en = T * e, ef = O + T * (e * (halfL + 0.03f)), eb = ef + D * depth;
                    float yf = baseH - 0.1f, yb = topY + RowH - 0.1f;
                    Quad(A, ef + up * (yf - 0.32f), eb + up * (yb - 0.32f), eb + up * yb, ef + up * yf, en, TracksideArt.Sw(TracksideArt.GantryWhite));
                    int gp = Mathf.Max(1, Mathf.RoundToInt(depth / 2.2f));
                    aoOn = false;
                    for (int k = 0; k < gp; k++)
                    {
                        float f0 = (float)k / gp, f1 = (float)(k + 1) / gp;
                        Vector3 g0 = Vector3.Lerp(ef, eb, f0) + up * Mathf.Lerp(yf, yb, f0), g1 = Vector3.Lerp(ef, eb, f1) + up * Mathf.Lerp(yf, yb, f1);
                        Quad(A, g0, g1, g1 + up * 1.5f, g0 + up * 1.5f, en, TracksideArt.Balustrade);
                        Quad(A, g0 - en * 0.03f, g1 - en * 0.03f, g1 - en * 0.03f + up * 1.5f, g0 - en * 0.03f + up * 1.5f, -en, TracksideArt.Balustrade);
                    }
                    aoOn = true;
                }
                // standing row along the top rail, and a few big flags
                {
                    int topSecs = Mathf.Max(1, Mathf.RoundToInt(halfL * 2f / 8f));
                    float tl = halfL * 2f / topSecs;
                    for (int s = 0; s < topSecs; s++)
                        if (Rand(id * 53 + s, 9) < 0.8f)
                            Standing(O + T * (-halfL + s * tl) + D * (depth - 0.5f), O + T * (-halfL + (s + 1) * tl) + D * (depth - 0.5f), topY, 1.7f, D, Rand(id * 53 + s, 10) < 0.6f ? 1 : 0, id * 53 + s);
                    int nFlags = Mathf.Max(2, Mathf.RoundToInt(halfL / 6f));
                    for (int k = 0; k < nFlags; k++)
                    {
                        int fr = 1 + (int)(Rand(id * 17 + k, 11) * (rows - 2));
                        float fx = -halfL + (k + 0.3f + 0.4f * Rand(id * 17 + k, 12)) * (2f * halfL / nFlags);
                        Vector3 fc = O + T * fx + D * (fr * RowD + 0.5f);
                        float fy = baseH + fr * RowH + 0.9f;
                        float rr = Rand(id * 17 + k, 13);
                        if (monza && rr < 0.5f) Flag(fc, T, D, fy, 2.4f, 1.5f, TracksideArt.SeatGreen, TracksideArt.PaintWhite, TracksideArt.StripeRed);
                        else if (rr < 0.45f) Flag(fc, T, D, fy, 2.4f, 1.5f, TracksideArt.StripeRed, TracksideArt.StripeRed, TracksideArt.StripeRed);
                        else if (rr < 0.7f) Flag(fc, T, D, fy, 2.4f, 1.5f, TracksideArt.StripeBlue, TracksideArt.StripeYellow, TracksideArt.StripeRed);
                        else Flag(fc, T, D, fy, 2.4f, 1.5f, TracksideArt.StripeYellow, TracksideArt.StripeYellow, TracksideArt.StripeYellow);
                    }
                }
                // back wall: coloured cladding outside; inside, above the top row, a strip of cladding and (roofed stands)
                // the glazed fronts of the boxes under the roof
                Vector3 bl = O - T * halfL + D * depth, br = O + T * halfL + D * depth;
                tint = cladC;
                Pieces(A, br, bl, skirt, backTop, D, TracksideArt.Cladding, 4f);
                tint = Color.white;
                if (roof)
                {
                    Pieces(A, bl, br, topY, topY + 1.1f, -D, TracksideArt.Sub(TracksideArt.Cladding, 0f, 1f, 0.5f, 1f), 4f);
                    aoOn = false;
                    Pieces(A, bl, br, topY + 1.1f, backTop - 0.3f, -D, TracksideArt.Glass, 3f);
                    aoOn = true;
                }
                else Pieces(A, bl, br, topY, backTop, -D, TracksideArt.Sub(TracksideArt.Cladding, 0f, 1f, 0.5f, 1f), 4f);
                if (roof)
                {
                    // steel cantilever roof rising towards the track: grey standing-seam sheets on top, the underside in shade
                    // with purlins under it, a lattice girder along the front edge (an advertiser on every third bay, the
                    // stand's name on a banner in the middle), a lattice truss on every column, floodlights
                    float ry = backTop, rFront = -1.6f, rise = 1.1f, ov = 0.8f;
                    Vector3 fl = O - T * (halfL + ov) + D * rFront + up * (ry + rise), fr = O + T * (halfL + ov) + D * rFront + up * (ry + rise);
                    Vector3 bl2 = bl - T * ov + D * 0.5f + up * ry, br2 = br + T * ov + D * 0.5f + up * ry;
                    int fp = Mathf.Max(1, Mathf.RoundToInt((halfL * 2f + 2f * ov) / 6f));
                    tint = new Color(0.62f, 0.65f, 0.70f);
                    for (int k = 0; k < fp; k++)
                    {
                        float f0 = (float)k / fp, f1 = (float)(k + 1) / fp;
                        Quad(A, Vector3.Lerp(fl, fr, f0), Vector3.Lerp(fl, fr, f1), Vector3.Lerp(bl2, br2, f1), Vector3.Lerp(bl2, br2, f0), up, TracksideArt.RoofSeam);
                    }
                    // underside: in the roof's own shade (darker towards the back wall), purlins across
                    aoOn = false;
                    {
                        const int nu = 3;
                        for (int k = 0; k < nu; k++)
                        {
                            float g0 = (float)k / nu, g1 = (float)(k + 1) / nu, sh = Mathf.Lerp(0.62f, 0.4f, (g0 + g1) * 0.5f);
                            tint = new Color(sh, sh * 1.02f, sh * 1.08f);
                            Vector3 p0 = Vector3.Lerp(fl, bl2, g0) - up * 0.22f, p1 = Vector3.Lerp(fr, br2, g0) - up * 0.22f;
                            Vector3 p2 = Vector3.Lerp(fr, br2, g1) - up * 0.22f, p3 = Vector3.Lerp(fl, bl2, g1) - up * 0.22f;
                            Quad(A, p0, p1, p2, p3, -up, TracksideArt.Sw(TracksideArt.RoofWhite));
                        }
                        tint = new Color(0.55f, 0.57f, 0.6f);
                        if (!low)
                            for (int k = 1; k <= 4; k++)
                            {
                                float g = k / 5f;
                                Strut(A, Vector3.Lerp(fl, bl2, g) - up * 0.34f, Vector3.Lerp(fr, br2, g) - up * 0.34f, 0.1f, TracksideArt.Steel);
                            }
                    }
                    tint = Color.white;
                    Vector3 rightF = Vector3.Cross(-D, up).normalized; // the viewer's right, looking at the front edge from the track
                    bool flF = Vector3.Dot(fr - fl, rightF) > 0f; Vector3 eL = flF ? fl : fr, eR = flF ? fr : fl;
                    for (int k = 0; k < fp; k++)
                    {
                        Vector3 g0 = Vector3.Lerp(eL, eR, (float)k / fp), g1 = Vector3.Lerp(eL, eR, (float)(k + 1) / fp);
                        Quad(A, g0 - up * 0.95f, g1 - up * 0.95f, g1 + up * 0.05f, g0 + up * 0.05f, -D, k % 3 == 1 ? TracksideArt.Ad(id + k * 5 + 1) : TracksideArt.Truss);
                    }
                    // the girder's chords with real depth (they catch the sun along the front edge)
                    Strut(A, fl - D * 0.05f + up * 0.02f, fr - D * 0.05f + up * 0.02f, 0.09f, TracksideArt.GantryDark);
                    Strut(A, fl - D * 0.05f - up * 0.92f, fr - D * 0.05f - up * 0.92f, 0.09f, TracksideArt.GantryDark);
                    // the stand's name on a banner hung under the girder in the middle (Monza: every main stand)
                    {
                        float bw = Mathf.Min(8f, halfL - 2f);
                        Vector3 bc = (eL + eR) * 0.5f - D * 0.12f;
                        Quad(A, bc - rightF * bw - up * 1.9f, bc + rightF * bw - up * 1.9f, bc + rightF * bw - up * 0.98f, bc - rightF * bw - up * 0.98f, -D, TracksideArt.StandBanner(id));
                        Quad(A, bc - rightF * bw - up * 1.9f + D * 0.02f, bc + rightF * bw - up * 1.9f + D * 0.02f, bc + rightF * bw - up * 0.98f + D * 0.02f, bc - rightF * bw - up * 0.98f + D * 0.02f, D, TracksideArt.Sw(TracksideArt.GantryDark));
                    }
                    for (int e = -1; e <= 1; e += 2)
                    {
                        Vector3 f2 = e < 0 ? fl : fr, b2 = e < 0 ? bl2 : br2;
                        Quad(A, f2 - up * 0.95f, b2 - up * 0.5f, b2 + up * 0.05f, f2 + up * 0.05f, T * e, TracksideArt.Sw(TracksideArt.Steel));
                    }
                    aoOn = true;
                    // eaves beam along the back columns
                    Strut(A, bl + D * 0.25f + up * (ry - 0.45f), br + D * 0.25f + up * (ry - 0.45f), 0.2f, TracksideArt.GantryDark);
                    int cols = Mathf.Max(2, Mathf.RoundToInt(halfL / 4f) + 1);
                    for (int k = 0; k < cols; k++)
                    {
                        float f = (float)k / (cols - 1);
                        Vector3 cb = bl + T * (2f * halfL * f) + D * 0.25f;
                        // a broad-flange steel column on a base plate, cap plate on top
                        Box(A, cb + up * (ry * 0.5f), T, up, D, 0.16f, ry * 0.5f, 0.28f, TracksideArt.Steel);
                        Box(A, cb + up * (ry * 0.5f), T, up, D, 0.26f, ry * 0.5f - 0.05f, 0.04f, TracksideArt.GantryDark);
                        Box(A, cb + up * 0.06f, T, up, D, 0.42f, 0.06f, 0.42f, TracksideArt.ConcreteDark);
                        // lattice cantilever truss: deep at the column, slim at the roof's edge; chords and webs with thickness
                        Vector3 bt = cb + up * (ry - 0.22f), ft = O + T * (-halfL + 2f * halfL * f) + D * (rFront + 0.3f) + up * (ry + rise - 0.24f);
                        Vector3 bb = bt - up * 1.25f, fb = ft - up * 0.3f;
                        if (low)
                        {
                            Vector3 hwB = T * 0.13f;
                            Quad(A, bb + hwB, fb + hwB, ft + hwB, bt + hwB, T, TracksideArt.Sw(TracksideArt.Steel));
                            Quad(A, bb - hwB, fb - hwB, ft - hwB, bt - hwB, -T, TracksideArt.Sw(TracksideArt.Steel));
                        }
                        else
                        {
                            Strut(A, bt, ft, 0.12f, TracksideArt.Steel);
                            Strut(A, bb, fb, 0.11f, TracksideArt.Steel);
                            const int webs = 4;
                            for (int q = 0; q < webs; q++)
                            {
                                float w0 = (float)q / webs, w1 = (float)(q + 1) / webs;
                                Vector3 lo0 = Vector3.Lerp(bb, fb, w0), hi1 = Vector3.Lerp(bt, ft, w1), lo1 = Vector3.Lerp(bb, fb, w1);
                                Strut(A, lo0, hi1, 0.05f, TracksideArt.GantryDark);
                                if (q + 1 < webs) Strut(A, lo1, hi1, 0.045f, TracksideArt.GantryDark);
                            }
                        }
                        // a floodlight bar under the front edge
                        aoOn = false;
                        Box(A, ft - up * 0.5f + D * 0.4f, T, up, D, 0.7f, 0.1f, 0.14f, TracksideArt.GantryDark, true);
                        Panel(A, ft - up * 0.5f + D * 0.25f, -D, 0.6f, -0.07f, 0.07f, TracksideArt.Sw(TracksideArt.LampYellow));
                        aoOn = true;
                    }
                    // flags along the back edge of the roof
                    int rf = Mathf.Max(2, Mathf.RoundToInt(halfL / 8f));
                    for (int k = 0; k < rf; k++)
                    {
                        Vector3 fc = bl + T * ((k + 0.5f) * 2f * halfL / rf) + D * 0.3f;
                        // (the green-white-red tricolour at Monza only; elsewhere plain red banners between the blue-yellow ones)
                        if (monza) Flag(fc, T, D, ry, 2.7f, 1.7f, TracksideArt.SeatGreen, TracksideArt.PaintWhite, TracksideArt.StripeRed);
                        else if ((k & 1) == 0) Flag(fc, T, D, ry, 2.7f, 1.7f, TracksideArt.StripeRed, TracksideArt.StripeRed, TracksideArt.StripeRed);
                        else Flag(fc, T, D, ry, 2.7f, 1.7f, TracksideArt.StripeBlue, TracksideArt.StripeYellow, TracksideArt.StripeBlue);
                    }
                }
                // a big screen for this stand: across the track if there is room, else just past the stand's far end
                if (!low && !BigScreen(i, -sg, 4f, 0f) && endScreens) BigScreen(i, sg, front + 2.5f - Off(i, sg), halfL + 9f);
                // a catch fence and a few metres of it either side, in front of the stand (parkland)
                if (!street)
                {
                    int span = Mathf.RoundToInt((halfL + 10f) / ds), s = SI(sg);
                    for (int j = -span; j <= span; j++) fenceZ[s, W(i + j)] = true;
                }
                AddFoot(O + D * (depth * 0.5f), T, halfL + 1f, depth * 0.5f + 1.5f, backTop + 3f);
                AoPad(O + D * (depth * 0.5f), T, D, halfL, depth * 0.5f, 1.8f);
                return true;
            }
            return false;
        }
        {
            // main straight: facing the pits (opposite side), centred on the line
            int ms = pitSide == 0 ? -1 : -pitSide;
            int mainN = low ? 1 : high ? 3 : 2;
            float mhl = street ? 18f : 24f;
            string cid = t.def != null && t.def.id != null ? t.def.id : "";
            int mrows = low ? 9 : 13, bigRows;
            if (!low && MainRows.TryGetValue(cid, out bigRows)) mrows = bigRows; // (Suzuka: the huge main-straight stands)
            float[] at = { 0f, -(2f * mhl + 6f), 2f * mhl + 6f };
            endScreens = false;
            for (int k = 0; k < mainN; k++)
            {
                int i = W(Mathf.RoundToInt((at[k] - 30f) / ds));
                if (!Stand(i, ms, mhl, mrows, true) && k == 0) Stand(i, -ms, mhl, mrows, true);
            }
            endScreens = true;
            if (!low) BigScreen(W(Mathf.RoundToInt((at[mainN > 2 ? 2 : 0] - 30f) / ds)), ms, 6f, mhl + 11f); // one screen past the last main stand
            // big corners: braking corners score by tightness and how long the run into them is
            int cornerN = low ? 1 : ultra ? 6 : high ? 5 : 3;
            var scored = new List<KeyValuePair<float, int>>();
            foreach (int apex in corners)
            {
                if (curvAbs[apex] < 1f / 160f) continue;
                int run = 0; while (run < N / 4 && curvAbs[W(apex - Mathf.RoundToInt(60f / ds) - run)] < 1f / 500f) run++;
                scored.Add(new KeyValuePair<float, int>(curvAbs[apex] * 100f * (1f + run * ds / 250f), apex));
            }
            scored.Sort((a, b) => b.Key.CompareTo(a.Key));
            var used = new List<int>();
            int placed = 0;
            float[][] layout;
            if (!street && StandLayout.TryGetValue(cid, out layout))
            {
                // this circuit's own layout: the real stands' corners, nothing else (scored stays for no one)
                scored.Clear();
                int pw = Mathf.Max(2, Mathf.RoundToInt(60f / ds));
                foreach (var st in layout)
                {
                    if (placed >= cornerN) break;
                    int si = W(Mathf.RoundToInt(st[0] / ds)), apex = si, side;
                    if (st[1] > 1.5f)
                    {
                        for (int j = -pw; j <= pw; j++) if (curvAbs[W(si + j)] > curvAbs[apex]) apex = W(si + j);
                        side = Outside(apex);
                    }
                    else side = st[1] > 0f ? 1 : -1;
                    bool nearU = false; foreach (int u in used) if (Gap(u, apex) < Mathf.RoundToInt(200f / ds)) nearU = true;
                    if (nearU) continue;
                    int at3 = W(apex - Mathf.RoundToInt(st[2] / ds));
                    // (a stand that does not fit, e.g. a building in the way, is moved out up to 10 m by Stand itself)
                    if (Stand(at3, side, st[3], low ? 7 : 10, !low)) { used.Add(apex); placed++; }
                }
            }
            foreach (var kv in scored)
            {
                if (placed >= cornerN) break;
                int apex = kv.Value;
                if (Gap(apex, 0) < Mathf.RoundToInt(180f / ds)) continue;
                bool near = false; foreach (int u in used) if (Gap(u, apex) < Mathf.RoundToInt(250f / ds)) near = true;
                if (near) continue;
                int at2 = W(apex - Mathf.RoundToInt(15f / ds));
                bool roof = !low;
                if (Stand(at2, Outside(apex), street ? 14f : 20f, low ? 7 : 10, roof)) { used.Add(apex); placed++; }
            }
        }

        // ---------------------------------------------------------------- marshal posts
        {
            float spacing = low ? 600f : ultra ? 200f : high ? 260f : 360f;
            int n = Mathf.FloorToInt((float)t.length / spacing), sideT = 0;
            for (int k = 0; k < n; k++)
            {
                int i = W(Mathf.RoundToInt((k * spacing + spacing * 0.6f) / ds));
                for (int tries = 0; tries < 2; tries++)
                {
                    int sg = ((sideT + tries) & 1) == 0 ? 1 : -1;
                    if (InPit(i, sg)) continue;
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float lat = Off(i, sg) + (street ? 1.4f : 1.8f) + 0.8f;
                    Vector3 c = P(p) + D * lat;
                    if (!Free(c, lat - 1.2f) || !Free(c + T * 1.2f, lat - 1.2f) || !Free(c - T * 1.2f, lat - 1.2f)) continue;
                    SetChunk(i);
                    Box(A, c + up * 1.15f, T, up, D, 0.8f, 1.15f, 0.8f, TracksideArt.PaintWhite);
                    Box(A, c + up * 1.95f, T, up, D, 0.82f, 0.2f, 0.82f, TracksideArt.MarshalOrange);
                    Panel(A, c - D * 0.82f, -D, 0.6f, 1.2f, 1.7f, TracksideArt.Sw(TracksideArt.GlassDark));
                    Box(A, c + up * 2.4f, T, up, D, 1.05f, 0.08f, 1.05f, TracksideArt.RoofUnder, true);
                    // light panel on a pole, facing the approaching cars
                    Vector3 pole = c - D * 1.1f - T * 0.9f;
                    Post(A, pole, -D, T, 0.05f, skirt, 3.2f, TracksideArt.PostDark);
                    Box(A, pole + up * 3.2f, T, up, D, 0.35f, 0.35f, 0.05f, TracksideArt.GantryDark, true);
                    Panel(A, pole + up * 3.2f - T * 0.06f, -T, 0.25f, -0.25f, 0.25f, TracksideArt.Sw(TracksideArt.LampYellow));
                    // the marshals' kit, visible at speed: a yellow and a green flag draped over the parapet (both faces,
                    // hanging a little proud at the foot), a fire extinguisher and a bin of oil absorbent by the door
                    if (!low)
                    {
                        Vector3 f0 = c - D * 0.84f, f1 = c - D * 0.9f;
                        int[] fl = { TracksideArt.PaintYellow, TracksideArt.SeatGreen };
                        for (int q = 0; q < 2; q++)
                        {
                            float ta = q == 0 ? -0.72f : 0.18f, tb = ta + 0.52f + 0.06f * Rand(k, 71 + q);
                            float yb = 0.48f + 0.12f * Rand(k, 73 + q);
                            Quad(A, f1 + T * ta + up * yb, f1 + T * tb + up * yb, f0 + T * tb + up * 1.16f, f0 + T * ta + up * 1.16f, -D, TracksideArt.Sw(fl[q]));
                            Quad(A, f1 + T * ta + up * yb + D * 0.01f, f1 + T * tb + up * yb + D * 0.01f, f0 + T * tb + up * 1.16f + D * 0.01f, f0 + T * ta + up * 1.16f + D * 0.01f, D, TracksideArt.Sw(fl[q]));
                        }
                        Box(A, c - D * 1.0f + T * 1.05f + up * 0.3f, T, up, D, 0.085f, 0.3f, 0.085f, TracksideArt.StripeRed);
                        Box(A, c - D * 1.0f + T * 1.05f + up * 0.64f, T, up, D, 0.04f, 0.04f, 0.04f, TracksideArt.TyreBlack);
                        Box(A, c - D * 0.98f - T * 1.12f + up * 0.32f, T, up, D, 0.26f, 0.32f, 0.22f, TracksideArt.PaintWhite);
                        Box(A, c - D * 0.98f - T * 1.12f + up * 0.67f, T, up, D, 0.28f, 0.03f, 0.24f, TracksideArt.StripeBlue);
                        // the marshals themselves, beside the cabin and behind the barrier: one with the flag ready, a
                        // second at most posts (real posts are never empty on race day)
                        for (int q = 0; q < 2; q++)
                        {
                            if (q == 1 && Rand(k, 86) < 0.3f) continue;
                            Vector3 mc = c - D * (0.2f + 0.35f * Rand(k, 87 + q)) + T * (q == 0 ? 1.6f : -1.7f);
                            if (!Free(mc, lat - 1.6f)) continue;
                            Marshal(mc, T, D, k * 7 + q + (sg > 0 ? 0 : 3), q == 0);
                        }
                    }
                    AddFoot(c, T, 1.3f, 1.3f, 3.6f); AoPad(c, T, D, 1.05f, 1.05f, 0.9f);
                    sideT++;
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- braking boards (300 / 200 / 100 m)
        // The countdown boards before every big stop, as at every real circuit: white panels with black numbers and a red
        // header on two posts just behind the barrier (out of the cars' way), on the outside of the corner, facing the cars.
        // A stop qualifies when the corner is tight (radius under ~140 m) and the run into it is near-straight for 280 m+.
        // All in the atlas mesh: no draw calls, a few dozen triangles per corner.
        {
            int maxStops = low ? 4 : high ? 10 : 7, stops = 0;
            var stopAt = new List<int>();
            foreach (int apex in corners)
            {
                if (stops >= maxStops) break;
                if (curvAbs[apex] < 1f / 140f) continue;
                // turn-in: walk back from the apex to where the bend starts
                int entry = apex, guard = 0;
                while (guard++ < Mathf.RoundToInt(250f / ds) && curvAbs[W(entry - 1)] > 1f / 600f) entry--;
                // the run into it must be near-straight long enough to brake from high speed
                int run = 0, need = Mathf.RoundToInt(280f / ds);
                while (run < need && curvAbs[W(entry - 1 - run)] < 1f / 450f) run++;
                if (run < need) continue;
                bool near = false; foreach (int u in stopAt) if (Gap(u, entry) < Mathf.RoundToInt(400f / ds)) near = true;
                if (near) continue;
                int sg = Outside(apex);
                bool placedAny = false;
                for (int b = 0; b < 3; b++)
                {
                    int i = W(entry - Mathf.RoundToInt((300f - b * 100f) / ds));
                    int side = sg;
                    if (InPit(i, side)) side = -side;
                    if (InPit(i, side)) continue;
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * side, up = Vector3.up;
                    // in the run-off 1.3 m in front of the barrier, as at a real circuit (the ad hoardings on the
                    // barrier hid them from behind it); where the run-off is too narrow (streets), up behind the barrier
                    // on taller legs so they clear the hoardings
                    float wl = Off(i, side);
                    bool front = wl - 1.3f > minClear + 2.5f;
                    float lat = front ? wl - 1.3f : wl + 0.7f; Vector3 c = P(p) + D * lat;
                    if (!front && !Free(c, lat - 0.5f)) continue;
                    SetChunk(i);
                    const float bHw = 0.6f;
                    float bY0 = front ? 0.45f : 2.45f, bY1 = bY0 + 1.6f;
                    aoOn = false;
                    Panel(A, c, -T, bHw, bY0, bY1, TracksideArt.BrakeBoard(b));                       // face: towards the cars
                    Panel(A, c + T * 0.03f, T, bHw, bY0, bY1, TracksideArt.Sw(TracksideArt.PostDark)); // back
                    aoOn = true;
                    for (int q = -1; q <= 1; q += 2)
                        Post(A, c + D * (q * bHw * 0.7f) + T * 0.06f, -T, D, 0.035f, skirt, bY0 + 0.05f, TracksideArt.Steel);
                    AddSolid(c, T, 0.2f, bHw + 0.1f, -1f, bY1 + 0.1f, true);
                    placedAny = true;
                }
                if (!placedAny) continue;
                stopAt.Add(entry); stops++;
            }
        }

        // ---------------------------------------------------------------- circuit furniture behind the barriers
        // What a real circuit is cluttered with, all in the atlas mesh (no draw calls): TV camera towers on the outside of
        // the corners (scaffold wrapped in mesh, a platform with a banner, the camera), a recovery crane parked behind the
        // barrier at the slow corners, and tall floodlight masts along the lap.
        if (!low)
        {
            var camAt = new List<int>();
            int maxCam = ultra ? 12 : high ? 9 : 6, camNo = 0;
            foreach (int apex in corners)
            {
                if (camAt.Count >= maxCam) break;
                if (curvAbs[apex] < 1f / 220f) continue;
                bool near = false; foreach (int u in camAt) if (Gap(u, apex) < Mathf.RoundToInt(170f / ds)) near = true;
                if (near) continue;
                int sg = Outside(apex), i = W(apex + Mathf.RoundToInt(28f / ds));
                if (InPit(i, sg)) continue;
                var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                float lat = Off(i, sg) + 3.4f; Vector3 c = P(p) + D * lat;
                if (!Free(c, lat - 1.6f) || !Free(c + T * 1.6f, lat - 1.6f) || !Free(c - T * 1.6f, lat - 1.6f)) continue;
                camAt.Add(apex);
                SetChunk(i);
                const float th = 5.2f, hf = 1.0f;
                Vector3[] nn = { -D, D, T, -T };
                for (int f = 0; f < 4; f++)
                {
                    Vector3 n = nn[f], sd = Vector3.Cross(n, up).normalized * hf, fc = c + n * hf;
                    Wall(A, fc - sd, fc + sd, skirt, th * 0.5f, n, TracksideArt.ScaffoldR);
                    Wall(A, fc - sd, fc + sd, th * 0.5f, th, n, TracksideArt.ScaffoldR);
                }
                Box(A, c + up * (th + 0.06f), T, up, D, hf + 0.4f, 0.06f, hf + 0.4f, TracksideArt.Steel, true);
                for (int f = 0; f < 4; f++)
                {
                    Vector3 n = nn[f], sd = Vector3.Cross(n, up).normalized;
                    Box(A, c + n * (hf + 0.38f) + up * (th + 1.1f), sd, up, n, hf + 0.4f, 0.03f, 0.03f, TracksideArt.PostDark, true);
                    Post(A, c + n * (hf + 0.38f) + sd * (hf + 0.38f), n, sd, 0.03f, th, th + 1.1f, TracksideArt.PostDark);
                }
                aoOn = false;
                Panel(A, c - D * (hf + 0.42f), -D, hf + 0.4f, th + 0.12f, th + 1.0f, TracksideArt.Ad(BoldAds[camNo % BoldAds.Length]));
                aoOn = true;
                // the camera on its pedestal, pointed back up the road at the cars coming out of the corner
                Box(A, c - D * 0.5f + up * (th + 0.75f), T, up, D, 0.06f, 0.65f, 0.06f, TracksideArt.PostDark);
                Box(A, c - D * 0.5f - T * 0.2f + up * (th + 1.55f), T, up, D, 0.5f, 0.17f, 0.15f, TracksideArt.GantryDark, true);
                Box(A, c - D * 0.5f - T * 0.78f + up * (th + 1.55f), T, up, D, 0.1f, 0.12f, 0.12f, TracksideArt.GlassDark, true);
                AddFoot(c, T, hf + 1f, hf + 1f, th + 2.2f); Tall.Add(c); AoPad(c, T, D, hf, hf, 1.0f);
                // the lens: in front of the tower's solid (+1.5 m pad of the TV cameras' inside test), 1 m over the platform rail
                TvMounts.Add(new TvMount { pos = c - D * (hf + 2.7f) + up * (th + 2.3f), look = -T, idx = i });
                camNo++;
            }
            // recovery cranes: yellow carrier, cab, outriggers, the boom raised over the barrier
            int cranes = 0, maxCr = high ? 4 : 2;
            foreach (int apex in tyreCorners)
            {
                if (cranes >= maxCr) break;
                int sg = Outside(apex), i = W(apex - Mathf.RoundToInt(22f / ds));
                if (InPit(i, sg)) continue;
                var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                float lat = Off(i, sg) + 5.2f; Vector3 c = P(p) + D * lat;
                bool ok = true;
                for (int q = -1; q <= 1 && ok; q++) ok = Free(c + T * (q * 4f), lat - 2f);
                if (!ok) continue;
                SetChunk(i);
                Box(A, c + up * 1.25f, T, up, D, 3.6f, 0.55f, 1.2f, TracksideArt.PaintYellow, true);
                Box(A, c + T * 2.5f + up * 2.45f, T, up, D, 0.9f, 0.65f, 1.15f, TracksideArt.PaintYellow);
                aoOn = false;
                Panel(A, c + T * 2.5f - D * 1.17f, -D, 0.7f, 2.1f, 2.95f, TracksideArt.Sw(TracksideArt.GlassDark));
                Panel(A, c - T * 1.2f - D * 1.22f, -D, 1.6f, 0.8f, 1.7f, TracksideArt.Hazard);
                aoOn = true;
                for (int q = -1; q <= 1; q++)
                    Box(A, c + T * (q * 2.4f) + up * 0.5f, T, up, D, 0.5f, 0.5f, 1.25f, TracksideArt.TyreBlack);
                // boom: from the turntable up and out over the barrier, two telescoped sections
                Vector3 bx = (-D * 0.72f + up * 0.69f).normalized, by = Vector3.Cross(T, bx).normalized;
                if (by.y < 0f) by = -by;
                Vector3 foot = c - T * 1.0f + up * 2.0f;
                Box(A, foot + bx * 3.2f, bx, by, T, 3.2f, 0.28f, 0.28f, TracksideArt.PaintYellow, true);
                Box(A, foot + bx * 8.4f, bx, by, T, 2.2f, 0.2f, 0.2f, TracksideArt.PaintYellow, true);
                Vector3 tip = foot + bx * 10.6f;
                Box(A, tip - up * 1.6f, T, up, D, 0.02f, 1.6f, 0.02f, TracksideArt.PostDark);
                Box(A, tip - up * 3.35f, T, up, D, 0.12f, 0.16f, 0.12f, TracksideArt.LampRed, true);
                AddFoot(c, T, 4.2f, 1.8f, 3.2f); Tall.Add(c); AoPad(c, T, D, 3.6f, 1.2f, 1.3f);
                AddSolid(c - D * 4.2f, T, 0.7f, 4.6f, 2f, 9.8f, true); // the boom, out over the barrier
                cranes++;
            }
            // floodlight masts: a tall pole with a rack of lamps, about every 450 m, alternating sides, behind the fence
            int masts = Mathf.FloorToInt((float)t.length / 450f);
            for (int k = 0; k < masts; k++)
            {
                int i = W(Mathf.RoundToInt((k * 450f + 190f) / ds)), sg = (k & 1) == 0 ? -1 : 1;
                if (InPit(i, sg)) sg = -sg;
                if (InPit(i, sg)) continue;
                var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                float lat = Off(i, sg) + 6.5f; Vector3 c = P(p) + D * lat;
                if (!Free(c, lat - 1f)) continue;
                SetChunk(i);
                const float mh = 19f;
                Box(A, c + up * (mh * 0.5f + skirt * 0.5f), T, up, D, 0.16f, mh * 0.5f - skirt * 0.5f, 0.16f, TracksideArt.Steel);
                Box(A, c - D * 0.25f + up * (mh + 0.6f), T, up, D, 1.5f, 0.75f, 0.12f, TracksideArt.GantryDark, true);
                aoOn = false;
                for (int q = 0; q < 6; q++)
                    Panel(A, c - D * 0.38f + T * ((q % 3 - 1) * 0.95f), -D, 0.36f, mh + (q < 3 ? 0.05f : 0.75f), mh + (q < 3 ? 0.55f : 1.25f), TracksideArt.Sw(TracksideArt.PaintWhite));
                aoOn = true;
                AddFoot(c, T, 0.8f, 0.8f, mh + 1.6f); Tall.Add(c);
            }
            // (Adi, Dec 19, his picks from the trackside ideas board) a lap position tower: a tall dark mast past the end of
            // the pits on the far side of the straight, the running order as a column of lit rows, a clock and an advertiser
            // on top; ~80 triangles in the atlas mesh (no draw call)
            if (pitB >= pitA)
            {
                int sg = -pitSide;
                for (int tryK = 0; tryK < 8; tryK++)
                {
                    int i = W(pitB + Mathf.RoundToInt((20f - tryK * 18f) / ds));
                    if (curvAbs[i] > 1f / 400f || InPit(i, sg)) continue;
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float lat = Off(i, sg) + 4.5f; Vector3 c = P(p) + D * lat;
                    if (!Free(c, lat - 1.5f) || !Free(c + T * 1.5f, lat - 1.5f) || !Free(c - T * 1.5f, lat - 1.5f)) continue;
                    SetChunk(W(pitB)); // (in the last pit chunk, drawn from the whole straight anyway: no extra draw call)
                    const float mh = 17f;
                    Box(A, c + up * 0.4f, T, up, D, 1.3f, 0.4f - skirt * 0.5f, 0.9f, TracksideArt.Concrete);
                    Box(A, c + up * (mh * 0.5f + 0.4f), T, up, D, 0.85f, mh * 0.5f, 0.45f, TracksideArt.GantryDark);
                    aoOn = false;
                    Vector3 f = c - D * 0.47f;
                    for (int r = 0; r < 10; r++)
                    {
                        float y0 = 2.6f + r * 1.0f, y1 = y0 + 0.62f;
                        Panel(A, f - T * 0.48f, -D, 0.18f, y0, y1, TracksideArt.Sw(TracksideArt.PaintWhite));
                        Panel(A, f + T * 0.22f, -D, 0.38f, y0, y1, TracksideArt.Sw(r == 0 ? TracksideArt.LampYellow : TracksideArt.PaintWhite));
                    }
                    Panel(A, f, -D, 0.7f, 13.2f, 14.1f, TracksideArt.Sw(TracksideArt.LampRed)); // the clock
                    Panel(A, f, -D, 0.85f, 14.6f, mh + 0.3f, TracksideArt.Ad(BoldAds[3]));
                    Panel(A, c + D * 0.47f, D, 0.85f, 14.6f, mh + 0.3f, TracksideArt.Ad(BoldAds[3]));
                    aoOn = true;
                    AddFoot(c, T, 1.4f, 1.0f, mh + 0.5f); Tall.Add(c);
                    Debug.Log("[Trackside] lap tower at " + Mathf.RoundToInt((i > N / 2 ? i - N : i) * ds) + (sg > 0 ? "+" : "-"));
                    break;
                }
            }
            // (Adi, Dec 19) a race control tower at the start of the pits, behind the pit lane: a white shaft with three
            // window bands, the glass control room on top under a flat roof, a steel stair up one side; ~110 triangles
            if (pitB >= pitA)
            {
                int sg = pitSide;
                for (int tryK = 0; tryK < 8; tryK++)
                {
                    int i = W(pitA - Mathf.RoundToInt((14f + tryK * 12f) / ds));
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float lat = wallLat + 0.5f + laneW + 6f; Vector3 c = P(p) + D * lat;
                    bool ok = true;
                    for (int q = -1; q <= 1 && ok; q++) ok = Free(c + T * (q * 3f), lat - 4f) && Free(c + T * (q * 3f) + D * 3f, lat - 1f);
                    if (!ok) continue;
                    SetChunk(W(pitA)); // (in the first pit chunk: no extra draw call)
                    const float sh = 16f, ctw = 2.4f;
                    Box(A, c + up * (sh * 0.5f + skirt * 0.5f), T, up, D, ctw, sh * 0.5f - skirt * 0.5f, ctw, TracksideArt.BuildWhite);
                    aoOn = false;
                    Vector3[] nn = { -D, D, T, -T };
                    for (int fq = 0; fq < 4; fq++)
                        for (int fl = 0; fl < 3; fl++)
                            Panel(A, c + nn[fq] * (ctw + 0.02f), nn[fq], ctw - 0.5f, 4.2f + fl * 4f, 5.9f + fl * 4f, TracksideArt.Sw(TracksideArt.GlassDark));
                    aoOn = true;
                    Box(A, c + up * (sh + 0.15f), T, up, D, ctw + 0.9f, 0.15f, ctw + 0.9f, TracksideArt.Concrete, true);
                    Box(A, c + up * (sh + 1.9f), T, up, D, ctw + 0.7f, 1.6f, ctw + 0.7f, TracksideArt.GlassDark);
                    Box(A, c + up * (sh + 3.75f), T, up, D, ctw + 1.1f, 0.25f, ctw + 1.1f, TracksideArt.RoofWhite, true);
                    aoOn = false;
                    Panel(A, c - D * (ctw + 1.12f), -D, ctw + 1.0f, sh + 3.5f, sh + 4.0f, TracksideArt.Ad(BoldAds[5]));
                    aoOn = true;
                    // the stair: three flights up the +T side, landings at 5.3 / 10.6 m
                    Vector3 sx = c + T * (ctw + 0.7f);
                    for (int fl = 0; fl < 3; fl++)
                    {
                        float ya = fl * 5.33f, yb = ya + 5.33f, da = (fl & 1) == 0 ? -1.8f : 1.8f;
                        Strut(A, sx + D * da + up * ya, sx - D * da + up * yb, 0.35f, TracksideArt.Steel);
                    }
                    Post(A, sx - D * 1.8f, T, D, 0.08f, skirt, sh, TracksideArt.Steel);
                    Post(A, sx + D * 1.8f, T, D, 0.08f, skirt, sh, TracksideArt.Steel);
                    AddFoot(c + T * 0.6f, T, ctw + 1.6f, ctw + 1.1f, sh + 4f); Tall.Add(c);
                    Debug.Log("[Trackside] control tower at " + Mathf.RoundToInt((i > N / 2 ? i - N : i) * ds) + (sg > 0 ? "+" : "-"));
                    break;
                }
            }
            // (Adi, Dec 19) one landmark sculpture per circuit: two white ribbons looping up from the grass outside the first
            // slow corner after the start, a car shape at the top of each loop (in the spirit of the festival sculptures,
            // our own design); ~150 triangles
            if (corners.Count > 0)
            {
                foreach (int apex in corners)
                {
                    if (curvAbs[apex] < 1f / 200f) continue;
                    int sg = Outside(apex);
                    if (InPit(apex, sg)) continue;
                    var p = t.pts[apex]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float lat = Off(apex, sg) + 32f; Vector3 c = P(p) + D * lat;
                    bool ok = true;
                    for (int q = -2; q <= 2 && ok; q++) ok = Free(c + T * (q * 6f), lat - 8f);
                    // (Adi, Dec 20: at Greenwood a grandstand hid it) nothing big between the track and the sculpture
                    for (int q = -3; q <= 3 && ok; q++)
                        for (int l = 1; l <= 4 && ok; l++) ok = Free(P(p) + D * (Off(apex, sg) + l * 6f) + T * (q * 8f), 2f);
                    if (!ok) continue;
                    SetChunk(apex);
                    Box(A, c + up * 0.3f, T, up, D, 9f, 0.3f - skirt * 0.5f, 3f, TracksideArt.Concrete);
                    for (int lp = 0; lp < 2; lp++)
                    {
                        float H = lp == 0 ? 22f : 16f, R = lp == 0 ? 7f : 5f, off = lp == 0 ? -2.5f : 3.5f;
                        Vector3 prev = c + T * (off - R) + up * 0.6f;
                        const int nseg = 9; // (Dec 20) 9 three-sided segments: about half the triangles, the same loop from the track
                        for (int k = 1; k <= nseg; k++)
                        {
                            float a = Mathf.PI * k / nseg, x = -Mathf.Cos(a) * R, y = Mathf.Sin(a) * H * (k <= nseg / 2 ? 1f : 0.55f + 0.45f * Mathf.Sin(a)); // the far leg comes down short: the ribbon flicks up
                            Vector3 cur = c + T * (off + x) + D * (lp * 1.2f - 0.6f) + up * (0.6f + y);
                            Strut3(A, prev, cur, 0.36f, TracksideArt.GantryWhite);
                            prev = cur;
                        }
                        // the car at the top: a low wedge and four wheels as one dark block
                        Vector3 top = prev + up * 0.5f;
                        Box(A, top, T, up, D, 2.3f, 0.32f, 0.8f, lp == 0 ? TracksideArt.PaintRed : TracksideArt.PaintBlue, true);
                        Box(A, top - up * 0.35f, T, up, D, 1.9f, 0.18f, 0.95f, TracksideArt.TyreBlack, true);
                    }
                    AddFoot(c, T, 9f, 3f, 23f); Tall.Add(c);
                    Debug.Log("[Trackside] sculpture at " + Mathf.RoundToInt(apex * ds) + (sg > 0 ? "+" : "-")); // (load time; screenshot spots)
                    break;
                }
            }
            // feather banners along the start straight where there is neither a stand nor the pits: a 6.5 m pole with a
            // tall narrow flag in the advertisers' colours every 22 m, behind the fence (the straight looked bare there)
            int[] feather = { TracksideArt.StripeRed, TracksideArt.PaintYellow, TracksideArt.PaintWhite, TracksideArt.StripeBlue, TracksideArt.SeatGreen, TracksideArt.MarshalOrange };
            for (int sg = -1; sg <= 1; sg += 2)
                for (int k = -14; k <= 20; k++)
                {
                    int i = W(Mathf.RoundToInt(k * 22f / ds));
                    if (InPit(i, sg) || curvAbs[i] > 1f / 400f) continue;
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float lat = Off(i, sg) + 2.2f; Vector3 c = P(p) + D * lat;
                    if (!Free(c, lat - 0.8f)) continue;
                    SetChunk(i);
                    Post(Pm, c, -D, T, 0.04f, skirt, 6.5f, TracksideArt.PostDark);
                    int fcol = feather[(((k + 14) / 3) + (sg > 0 ? 2 : 0)) % feather.Length]; // runs of three in one colour
                    aoOn = false;
                    Panel(A, c + T * 0.45f, -D, 0.4f, 2.2f, 6.4f, TracksideArt.Sw(fcol));
                    Panel(A, c + T * 0.45f + D * 0.01f, D, 0.4f, 2.2f, 6.4f, TracksideArt.Sw(fcol));
                    aoOn = true;
                    AddSolid(c + T * 0.45f, T, 0.55f, 0.3f, -1f, 6.6f, true);
                }
        }

        // ---------------------------------------------------------------- barriers (+ fences, + base shadow decals)
        {
            int step = Mathf.Max(1, Mathf.RoundToInt((street ? 3f : 4f) / ds));
            float maxLen = street ? 6f : low ? 22f : 15f, maxTurn = Mathf.Cos(3.5f * Mathf.Deg2Rad);
            // posts: a real guardrail stands on a post every 2 m; Low / Medium / High keep one every 12 / 8 m (only the
            // feet under the lower rail show from the track), Ultra has them all
            float postGap = ultra ? 2f : low ? 12f : 8f;
            float[] Beams = low ? new[] { 0.45f, 0.80f } : new[] { 0.40f, 0.71f, 0.76f, 1.07f };
            // tunnel bore (Monaco, Waterfront.BuildTunnel: covered from tunnelFrom to tunnelTo): no debris fence inside it.
            // The fence stands 0.25 m behind the barrier line and leans 0.55 m in at the top, so inside the bore its top
            // came through the tunnel walls as diagonal strips of chain-link. A 2 m margin keeps the leaning top clear of
            // the portals too; the walls themselves stay.
            bool hasBore = t.def != null && t.def.tunnelTo > t.def.tunnelFrom;
            double boreFrom = hasBore ? t.def.tunnelFrom - 2.0 : 0.0, boreTo = hasBore ? t.def.tunnelTo + 2.0 : 0.0;
            bool InBore(int bi) { if (!hasBore) return false; double bs = t.pts[((bi % N) + N) % N].s; return bs >= boreFrom && bs <= boreTo; }
            var samples = new List<int>();
            for (int i = 0; i < N; i += step) samples.Add(i);
            if (N - samples[samples.Count - 1] < Mathf.Max(1, step / 2)) samples.RemoveAt(samples.Count - 1);
            samples.Add(N);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                int s = SI(sg);
                bool run = false; int aI = 0, lastI = 0, segNo = 0, runI = 0;
                Vector3 aIn = Vector3.zero, aDir = Vector3.zero, lastIn = Vector3.zero, lastDir = Vector3.zero, runIn = Vector3.zero, runDir = Vector3.zero;
                var ends = new List<Vector4>(); var endDir = new List<Vector4>(); // run ends: (x, y, z, index), (away dir, +1 end / -1 start)
                float fenceU = 0f, postCarry = 0f;
                int Sig(int i) { i %= N; return (InPit(i, sg) ? 1 : 0) | (fences && fenceZ[s, i] ? 2 : 0) | (dirt[s, i] > 0.3f ? 4 : 0); }
                bool IsWall(int i) => street || InPit(i % N, sg);
                // one galvanised rail section from qa to qb (qd / qe: away from the track there), the beam from yb to yt;
                // facing: towards the track; uf: how much of the 4 m texture section it spans (1 = a whole section);
                // far: also its flat stand-in in the atlas layer (false: the caller lays one for the whole segment)
                void RailPiece(Vector3 qa, Vector3 qb, Vector3 qd, Vector3 qe, float yb, float yt, Vector3 facing, float uf, bool far = true)
                {
                    Vector3 up = Vector3.up;
                    if (low)
                    {
                        float ym = (yb + yt) * 0.5f;
                        Vector3 ra = qa + qd * 0.05f, rb = qb + qe * 0.05f; // recessed middle
                        Quad(A, qa + up * yb, qb + up * yb, rb + up * ym, ra + up * ym, facing - up * 0.5f, TracksideArt.Sub(TracksideArt.Armco, 0f, uf, 0f, 0.5f));
                        Quad(A, ra + up * ym, rb + up * ym, qb + up * yt, qa + up * yt, facing + up * 0.5f, TracksideArt.Sub(TracksideArt.Armco, 0f, uf, 0.5f, 1f));
                        return;
                    }
                    // Medium / High: the real W profile (two ridges, the valley between them, rolled edges; 31 cm
                    // tall, 7.5 cm deep) in the near-only post layer (hidden beyond ~85 m, TracksideLod), and a
                    // flat face at the valley's depth in the atlas layer that stands for it far away
                    if (far) Quad(A, qa + qd * WDep[2] + up * yb, qb + qe * WDep[2] + up * yb, qb + qe * WDep[2] + up * yt, qa + qd * WDep[2] + up * yt, facing, TracksideArt.Sub(TracksideArt.Armco, 0f, uf, 0f, 1f));
                    float hk = (yt - yb) / 0.31f;
                    for (int e = 0; e < 4; e++)
                    {
                        float y0 = yb + WY[e] * hk, y1 = yb + WY[e + 1] * hk, d0 = WDep[e] - 0.004f, d1 = WDep[e + 1] - 0.004f;
                        Vector3 fn = facing + up * ((WDep[e + 1] - WDep[e]) / Mathf.Max(0.01f, y1 - y0));
                        Quad(Pm, qa + qd * d0 + up * y0, qb + qe * d0 + up * y0, qb + qe * d1 + up * y1, qa + qd * d1 + up * y1, fn,
                             TracksideArt.Sub(TracksideArt.Armco, 0f, uf, e * 0.25f, (e + 1) * 0.25f));
                    }
                }
                // the end of an Armco run (dir -1 at its start, +1 at its end): a real guardrail does not stop in a paper-thin
                // edge, its last rail turns away from the track (the flared terminal) over 1.6 m to an end post. Not where
                // that would reach another leg of the circuit, the pit road, water or anything built there.
                Vector3 EndTip(Vector3 a, Vector3 da, int i, int dir) => a + Tan(t.pts[i % N]) * (dir * 1.6f) + da * 0.5f;
                void ArmcoEnd(Vector3 a, Vector3 da, int i, int dir)
                {
                    i %= N; if (IsWall(i)) return;
                    Vector3 e = EndTip(a, da, i, dir);
                    if (grid.MinDist(e) < minClear || Blocked(e.x, e.z, 0.3f) || Waterfront.InWater(e.x, e.z) || WorldBuilder.Pad.Contains(new Vector2(e.x, e.z))) return;
                    if (sg == pitSide) for (int k = 1; k <= Mathf.CeilToInt(2f / ds); k++) if (PitGap(t, W(i + dir * k), Off(W(i + dir * k), sg))) return;
                    SetChunk(i);
                    // the face looks back towards the track (the side the run's own rails face)
                    Vector3 al = (e - a).normalized, fc = Vector3.Cross(al, Vector3.up).normalized;
                    if (Vector3.Dot(fc, da) > 0f) fc = -fc;
                    Vector3 de = -fc; // away from the track at the far end (at a: the run's own da, so the rails meet)
                    float[] beams = Beams;
                    for (int k = 0; k + 1 < beams.Length; k += 2)
                    {
                        if (dir < 0) RailPiece(e, a, de, da, beams[k], beams[k + 1], fc, 0.4f);
                        else RailPiece(a, e, da, de, beams[k], beams[k + 1], fc, 0.4f);
                    }
                    if (!low) Quad(A, a + da * 0.12f + Vector3.up * beams[0], e + de * 0.12f + Vector3.up * beams[0], e + de * 0.12f + Vector3.up * beams[beams.Length - 1], a + da * 0.12f + Vector3.up * beams[beams.Length - 1], -fc, TracksideArt.Sw(TracksideArt.Steel));
                    Post(Pm, e + de * 0.2f - al * 0.12f, fc, al, 0.07f, skirt, beams[beams.Length - 1] + 0.04f, TracksideArt.PostDark);
                }
                void Seg(int i0, Vector3 a, Vector3 da, int i1, Vector3 b, Vector3 db)
                {
                    SetChunk(i0 % N);
                    int i = i0 % N;
                    Vector3 up = Vector3.up, mid = (da + db).normalized, len3 = b - a;
                    float len = len3.magnitude;
                    bool dirty = dirt[s, i] > 0.3f, fz = fences && (street || fenceZ[s, i]) && !InBore(i0) && !InBore(i1) && !InBore((i0 + i1) / 2);
                    float topY;
                    if (IsWall(i))
                    {
                        // concrete wall, painted strip along the top
                        float h = InPit(i, sg) ? 1.15f : 1.0f, th = 0.5f, hp = h - 0.28f;
                        int paint = InPit(i, sg) ? TracksideArt.PaintWhite : ((segNo & 1) == 0 ? TracksideArt.PaintRed : TracksideArt.PaintWhite);
                        Vector3 a1 = a + da * th, b1 = b + db * th;
                        // precast blocks of ~4 m (end joints, tie holes, streaks; two kinds mixed), scuffed at impacts
                        if (dirty) tint = new Color(0.86f, 0.83f, 0.8f);
                        int nb = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
                        for (int q = 0; q < nb; q++)
                        {
                            Vector3 qa = Vector3.Lerp(a, b, (float)q / nb), qb = Vector3.Lerp(a, b, (float)(q + 1) / nb);
                            var rb2 = dirty ? TracksideArt.Scuff : Rand(segNo * 7 + q, 9) < 0.5f ? TracksideArt.ConcreteBlock : TracksideArt.ConcreteBlock2;
                            if (skirt < 0f) Quad(A, qa + up * skirt, qb + up * skirt, qb, qa, -mid, TracksideArt.Sub(rb2, 0f, 1f, 0f, 0.02f));
                            Quad(A, qa, qb, qb + up * hp, qa + up * hp, -mid, rb2);
                        }
                        tint = Color.white;
                        // painted strip with a 4 cm chamfer on the top edge (catches the light: a crisp line along the wall)
                        const float ch = 0.04f;
                        Vector3 a2 = a + da * ch, b2 = b + db * ch;
                        Quad(A, a + up * hp, b + up * hp, b + up * (h - ch), a + up * (h - ch), -mid, TracksideArt.Sw(paint));
                        Quad(A, a + up * (h - ch), b + up * (h - ch), b2 + up * h, a2 + up * h, (up - mid).normalized, TracksideArt.Sw(paint));
                        Quad(A, a2 + up * h, b2 + up * h, b1 + up * h, a1 + up * h, up, TracksideArt.Sw(paint));
                        Quad(A, a1 + up * skirt, b1 + up * skirt, b1 + up * h, a1 + up * h, mid, TracksideArt.Sw(TracksideArt.Concrete));
                        topY = h;
                        if (decals)
                        {
                            float va = fenceU / 4f, vb = (fenceU + len) / 4f;
                            FootShade(a - da * 0.9f, a, b - db * 0.9f, b, va, vb);
                            if (dirty && street) Decal(G, a - da * 1.4f, a - da * 0.1f, b - db * 1.4f, b - db * 0.1f, 0.055f, 0f, 1f, TracksideArt.GrimeCol(TracksideArt.GrimeSmear));
                        }
                    }
                    else
                    {
                        // Armco: W-profile beams (two faces each, so the ridge catches the light) on posts behind
                        float[] beams = Beams;
                        // galvanised rail sections of ~4 m (zinc mottling, splice bolts, grime low down)
                        var rs = TracksideArt.Sw(TracksideArt.Steel);
                        int nr = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
                        // Medium up, where no catch fence carries boards: sponsor banners tied over the rails, as on the
                        // guardrails of a real circuit (runs of three segments, every third run). A banner hides the rails'
                        // fronts, so those are not built there, and a bannered stretch costs fewer triangles than a bare
                        // one, near and far (see the banner below).
                        bool banner = !low && !fz && (segNo / 3 + s) % 3 == 1 && !InPit(i, sg);
                        for (int k = 0; k + 1 < beams.Length && !banner; k += 2)
                        {
                            float yb = beams[k], yt = beams[k + 1];
                            if (dirty && k == 0) tint = new Color(0.72f, 0.69f, 0.64f);
                            for (int q = 0; q < nr; q++)
                            {
                                float f0 = (float)q / nr, f1 = (float)(q + 1) / nr;
                                RailPiece(Vector3.Lerp(a, b, f0), Vector3.Lerp(a, b, f1), Vector3.Lerp(da, db, f0), Vector3.Lerp(da, db, f1), yb, yt, -mid, 1f, low);
                            }
                            // Medium / High: the far stand-in (only seen beyond ~85 m, where the near W strips are hidden)
                            // is one quad for the whole segment, not one per 4 m section: it samples one column of the
                            // rail texture (the ridges' light and shade, no splice), which is all a rail 3-6 px tall
                            // shows there. Same face, 1 quad instead of up to 4 per beam.
                            if (!low)
                                Quad(A, a + da * WDep[2] + up * yb, b + db * WDep[2] + up * yb, b + db * WDep[2] + up * yt, a + da * WDep[2] + up * yt, -mid,
                                     TracksideArt.Sub(TracksideArt.Armco, 0.3f, 0.3f, 0f, 1f));
                            tint = Color.white;
                        }
                        if (!low) Quad(A, a + da * 0.12f + up * beams[0], b + db * 0.12f + up * beams[0], b + db * 0.12f + up * beams[beams.Length - 1], a + da * 0.12f + up * beams[beams.Length - 1], mid, rs);
                        // posts, evenly spaced across segments
                        float d = postCarry;
                        while (d < len)
                        {
                            Vector3 pc = Vector3.Lerp(a, b, d / Mathf.Max(len, 1e-3f)) + Vector3.Lerp(da, db, d / Mathf.Max(len, 1e-3f)) * 0.2f;
                            Post(Pm, pc, -mid, len3 / Mathf.Max(len, 1e-3f), 0.07f, skirt, beams[beams.Length - 1] + 0.04f, TracksideArt.PostDark);
                            d += postGap;
                        }
                        postCarry = d - len;
                        topY = beams[beams.Length - 1];
                        // the banner: one 4:1 name every ~2.8 m, 1.5 cm in front of the ridges, over both beams (atlas mesh,
                        // no draw call); the rails' back plate and the posts stay
                        if (banner)
                        {
                            float yb0 = beams[0] - 0.02f, yt0 = beams[beams.Length - 1] + 0.02f;
                            int nbn = Mathf.Max(1, Mathf.RoundToInt(len / ((yt0 - yb0) * 4f)));
                            Vector3 ba = a - da * 0.015f, bb = b - db * 0.015f;
                            if (Vector3.Dot(Vector3.Cross(up, mid), len3) < 0f) { var sw3 = ba; ba = bb; bb = sw3; } // names read left to right from the track
                            int adB = BoldAds[(segNo / 3 * 3 + s * 5) % BoldAds.Length]; // one advertiser a run
                            aoOn = false;
                            // the names in the near-only post layer (hidden beyond ~85 m with the posts, TracksideLod, where a
                            // 0.7 m name is ~5 px tall); behind them, one quad for the whole segment in the banner's ground
                            // colour (a texel by its right edge) stands in for them far away: far, 2 triangles a segment
                            // instead of the rails' 4; near, ~2 a name instead of the W profile's ~64 a segment
                            for (int q = 0; q < nbn; q++)
                            {
                                Vector3 qa = Vector3.Lerp(ba, bb, (float)q / nbn), qb = Vector3.Lerp(ba, bb, (float)(q + 1) / nbn);
                                Quad(Pm, qa + up * yb0, qb + up * yb0, qb + up * yt0, qa + up * yt0, -mid, TracksideArt.Ad(adB));
                            }
                            Vector3 fa0 = a - da * 0.008f, fb0 = b - db * 0.008f;
                            Quad(A, fa0 + up * yb0, fb0 + up * yb0, fb0 + up * yt0, fa0 + up * yt0, -mid, TracksideArt.Sub(TracksideArt.Ad(adB), 0.985f, 0.985f, 0.5f, 0.5f));
                            aoOn = true;
                        }
                        if (decals) FootShade(a - da * 0.9f, a + da * 0.15f, b - db * 0.9f, b + db * 0.15f, fenceU / 4f, (fenceU + len) / 4f);
                    }
                    // debris / catch fence above the barrier (parkland: 3.7 m dark-green mesh), advertising boards in front of it
                    if (fz)
                    {
                        bool tall = !street;
                        // (Adi, Dec 13: the curved catch fences of real circuits.) The mesh rises straight, then bends over
                        // the track in a smooth arc (radius 1.5 m, street 1.2 m, through 75 degrees: 1.1 m / 0.9 m over,
                        // the top at the old height), two quads instead of the old one straight lean; the stay at each 4 m
                        // segment's start follows it (two pieces). Same triangles as before: the post is one diagonal quad (FencePost slim).
                        float back = IsWall(i) ? 0.25f : 0.3f, y0 = topY - 0.05f, arcR = tall ? 1.5f : 1.2f;
                        float y2 = topY + (tall ? 3.7f : 3.3f), y1 = y2 - arcR * FenceArcS2, yM = y1 + arcR * FenceArcS1;
                        Vector3 fa = a + da * back, fb = b + db * back, lean = -mid * (arcR * FenceArcC2), leanM = -mid * (arcR * FenceArcC1);
                        float vM = y1 + arcR * FenceArcT1, v2 = y1 + arcR * FenceArcT2; // (texture v: metres along the mesh)
                        Vector4 r1 = new Vector4(fenceU, y0, fenceU + len, y1), r2 = new Vector4(fenceU, y1, fenceU + len, vM), r3 = new Vector4(fenceU, vM, fenceU + len, v2);
                        aoOn = false;
                        Quad(F, fa + up * y0, fb + up * y0, fb + up * y1, fa + up * y1, -mid, r1);
                        Quad(F, fa + up * y1, fb + up * y1, fb + leanM + up * yM, fa + leanM + up * yM, -mid, r2);
                        Quad(F, fa + leanM + up * yM, fb + leanM + up * yM, fb + lean + up * y2, fa + lean + up * y2, -mid, r3);
                        if (!low && (segNo / 3 + s) % 4 != 3 && !InPit(i, sg))
                        {
                            // 1 m boards in runs of three segments, bold colours (yellow / red / white / blue)
                            int nbp = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
                            Vector3 ba = a + da * (back - 0.06f), bb = b + db * (back - 0.06f);
                            // the board's left end must be at the viewer's left (seen from the track), or its name reads mirrored:
                            // true along the left-hand fence, the other way round along the right-hand one
                            if (Vector3.Dot(Vector3.Cross(up, mid), len3) < 0f) { var sw3 = ba; ba = bb; bb = sw3; }
                            for (int q = 0; q < nbp; q++)
                            {
                                Vector3 qa = Vector3.Lerp(ba, bb, (float)q / nbp), qb = Vector3.Lerp(ba, bb, (float)(q + 1) / nbp);
                                Quad(A, qa + up * (topY - 0.15f), qb + up * (topY - 0.15f), qb + up * (topY + 0.85f), qa + up * (topY + 0.85f), -mid,
                                     TracksideArt.Ad(BoldAds[(segNo * 2 + q + s * 3) % BoldAds.Length]));
                            }
                        }
                        aoOn = true;
                        // the mesh is a solid for the TV cameras (GameManager.BuildTvCams): a camera must not film through it
                        AddSolid((fa + fb) * 0.5f + lean * 0.5f, len3, len * 0.5f, 0.4f, y0, y2 + 0.05f, true);
                        // the fence's posts and its top stay go in the fence layer itself (the solid cable rows of its texture,
                        // FenceSolid), so whatever hides the fence (Low, also when Auto steps down mid-race; no cutout shader)
                        // hides them too: no orphan comb of posts along the Armco. Far away they thin to the fence's veil.
                        FencePost(fa + da * 0.06f, -mid, len3 / Mathf.Max(len, 1e-3f), 0.05f, topY - 0.3f, y1, true);
                        float fGap = ultra ? 2.5f : 5f; // (Ultra: the real ~2.5-3 m between catch-fence posts)
                        if (tall && !low)
                            for (float d = fGap; d < len - fGap * 0.4f; d += fGap)
                                FencePost(Vector3.Lerp(fa, fb, d / len) + da * 0.06f, -mid, len3 / Mathf.Max(len, 1e-3f), 0.05f, topY - 0.3f, y1);
                        // the stay: the post bent over along the arc (a 0.1 m ribbon in two pieces)
                        Vector3 sa = fa + da * 0.06f, sm = fa + leanM, sN = Vector3.Cross(mid, up);
                        Quad(F, sa + up * y1, sa + up * (y1 + 0.1f), sm + up * (yM + 0.05f), sm + up * (yM - 0.05f), sN, FenceSolid);
                        Quad(F, sm + up * (yM - 0.05f), sm + up * (yM + 0.05f), fa + lean + up * (y2 + 0.05f), fa + lean + up * (y2 - 0.05f), sN, FenceSolid);
                    }
                    fenceU += len;
                    segNo++;
                }
                void Cap(Vector3 a, Vector3 da, int i)
                {
                    if (!IsWall(i % N)) return;
                    SetChunk(i % N);
                    Vector3 along = Vector3.Cross(da, Vector3.up), b = a + da * 0.5f;
                    Quad(A, a + Vector3.up * skirt, b + Vector3.up * skirt, b + Vector3.up * 1.0f, a + Vector3.up * 1.0f, along, TracksideArt.Sw(TracksideArt.Concrete));
                    Quad(A, a + Vector3.up * skirt, b + Vector3.up * skirt, b + Vector3.up * 1.0f, a + Vector3.up * 1.0f, -along, TracksideArt.Sw(TracksideArt.Concrete));
                }
                for (int si = 0; si < samples.Count; si++)
                {
                    int i = samples[si] % N;
                    var p = t.pts[i];
                    float o = Off(i, sg);
                    Vector3 dir = Nrm(p) * sg, inner = P(p) + dir * o;
                    bool ok = o >= minClear && grid.MinDist(inner) >= minClear;
                    if (ok && run && Vector3.Dot(inner - lastIn, Tan(p)) < 0.1f * step * ds) ok = false; // no fold-back in hairpins
                    if (ok && sg == pitSide && PitGap(t, i, o)) ok = false; // the pit entry / exit road crosses the barrier line here
                    if (!ok)
                    {
                        if (run)
                        {
                            if (lastI != aI)
                            {
                                Seg(aI, aIn, aDir, lastI, lastIn, lastDir);
                                ends.Add(new Vector4(runIn.x, runIn.y, runIn.z, runI)); endDir.Add(new Vector4(runDir.x, runDir.y, runDir.z, -1f));
                                ends.Add(new Vector4(lastIn.x, lastIn.y, lastIn.z, lastI)); endDir.Add(new Vector4(lastDir.x, lastDir.y, lastDir.z, 1f));
                            }
                            Cap(lastIn, lastDir, lastI);
                        }
                        run = false; continue;
                    }
                    if (!run)
                    {
                        run = true; aI = lastI = runI = samples[si]; aIn = lastIn = runIn = inner; aDir = lastDir = runDir = dir; Cap(inner, dir, i);
                        continue;
                    }
                    bool split = (inner - aIn).magnitude > maxLen || Vector3.Dot(aDir, dir) < maxTurn || Sig(samples[si]) != Sig(aI);
                    if (split && lastI != aI) { Seg(aI, aIn, aDir, lastI, lastIn, lastDir); aI = lastI; aIn = lastIn; aDir = lastDir; }
                    lastI = samples[si]; lastIn = inner; lastDir = dir;
                }
                if (run && lastI != aI)
                {
                    Seg(aI, aIn, aDir, lastI, lastIn, lastDir); Cap(lastIn, lastDir, lastI);
                    ends.Add(new Vector4(runIn.x, runIn.y, runIn.z, runI)); endDir.Add(new Vector4(runDir.x, runDir.y, runDir.z, -1f));
                    ends.Add(new Vector4(lastIn.x, lastIn.y, lastIn.z, lastI)); endDir.Add(new Vector4(lastDir.x, lastDir.y, lastDir.z, 1f));
                }
                // Armco terminals at the run ends. A run that reaches the start line and the one that left it are one
                // barrier (no ends there; one that goes all the way round has none at all). Where two ends are close
                // (a short gap on the inside of a chicane, where the offset line folds) the turned-away rails would cross:
                // those keep plain ends.
                bool to0 = false, from0 = false;
                for (int q = 0; q < ends.Count; q++) { if (ends[q].w == N && endDir[q].w > 0f) to0 = true; if (ends[q].w == 0 && endDir[q].w < 0f) from0 = true; }
                for (int q = 0; q < ends.Count; q++)
                {
                    int ei = (int)ends[q].w, ed = (int)endDir[q].w;
                    if (to0 && from0 && ((ei == N && ed > 0) || (ei == 0 && ed < 0))) continue;
                    Vector3 ea = new Vector3(ends[q].x, ends[q].y, ends[q].z), eda = new Vector3(endDir[q].x, endDir[q].y, endDir[q].z);
                    Vector3 tip = EndTip(ea, eda, ei, ed);
                    bool crowded = false;
                    for (int r = 0; r < ends.Count && !crowded; r++)
                    {
                        if (r == q || (int)ends[r].w == ei) continue;
                        Vector3 ob = new Vector3(ends[r].x, ends[r].y, ends[r].z);
                        if ((ob - tip).sqrMagnitude < 25f || (ob - ea).sqrMagnitude < 36f) crowded = true;
                    }
                    if (!crowded) ArmcoEnd(ea, eda, ei, ed);
                }
            }
        }

        // ---------------------------------------------------------------- tyre walls with a conveyor-belt front
        {
            float depthT = street ? 0.65f : 1.25f, hT = 1.0f;
            int beltB = forest ? TracksideArt.BeltBlue : TracksideArt.BeltRed;
            for (int sg = -1; sg <= 1; sg += 2)
            {
                int s = SI(sg), piece = 0, tecNo = 0;
                bool prevBelt = false; // the piece before this one (same run) was a belt: a Tecpro module next to it closes its end
                bool have = false; Vector3 pf = Vector3.zero, pb = Vector3.zero, pd = Vector3.zero; int pI = 0;
                for (int i = 0; i <= N; i++)
                {
                    int k = i % N;
                    var p = t.pts[k];
                    Vector3 D = Nrm(p) * sg;
                    float o = Off(k, sg);
                    Vector3 back = P(p) + D * (o - 0.03f), front = P(p) + D * (o - depthT);
                    bool ok = tyreZ[s, k] && i < N && o - depthT >= minClear && grid.MinDist(front) >= minClear && !InPit(k, sg);
                    if (ok && have && Vector3.Dot(front - pf, Tan(p)) < 0.1f * ds) ok = false;
                    Vector3 up = Vector3.up;
                    if (ok && have && (front - pf).magnitude < 2.4f && i % Mathf.Max(1, Mathf.RoundToInt(2f / ds)) != 0) continue;
                    if (ok && have && tecZ[s, pI])
                    {
                        // Tecpro-style blocks (chicanes): ~1.2 m foam-filled modules, alternately blue and red, bevelled
                        // vertical and top edges, butted together (a dark crease in the V between them); scuffed at impacts. The face, strap,
                        // moulding, sun fade, dust and tyre rubber are in the module's texture (BarrierArt: clean and
                        // rubbed variants, some mirrored), so the face is one quad (was 3-5) and the corner facets are
                        // triangles (were quads with a repeated corner): ~30 % fewer triangles than before.
                        SetChunk(pI);
                        float len = (front - pf).magnitude;
                        int nbk = Mathf.Max(1, Mathf.RoundToInt(len / 1.2f));
                        float bv = 0.08f, yT = hT - bv, fh = BarrierArt.TecFaceH;
                        Color tecBase = dirt[s, pI] > 0.3f ? new Color(0.82f, 0.8f, 0.78f) : Color.white;
                        for (int q = 0; q < nbk; q++)
                        {
                            // weathered, not showroom-new: each module a little lighter / darker and warmer than its
                            // neighbours; the tyre-rubbed variant on some of them (more where cars hit: dirt > 0.3)
                            int tq = tecNo;
                            float wk = 0.88f + 0.14f * Rand(tq + pI * 13, 301), warm = 0.04f * Rand(tq + pI * 13, 302);
                            Color modT = tecBase * new Color(wk, wk * (1f - warm * 0.4f), wk * (1f - warm), 1f);
                            int vr = Rand(tq + pI * 13, 303) < (dirt[s, pI] > 0.3f ? 0.55f : 0.22f) ? 1 : 0;
                            tint = modT;
                            float f0 = (float)q / nbk, f1 = (float)(q + 1) / nbk;
                            Vector3 a0 = Vector3.Lerp(pf, front, f0), b0 = Vector3.Lerp(pf, front, f1);
                            Vector3 ka = Vector3.Lerp(pb, back, f0), kb = Vector3.Lerp(pb, back, f1);
                            // nb: away from the track (the module's faces); n0 / n1 at its two ends, shared with the
                            // neighbours, so the modules meet without a crack
                            Vector3 nb = Vector3.Lerp(pd, D, (f0 + f1) * 0.5f).normalized, n0 = Vector3.Lerp(pd, D, f0).normalized, n1 = Vector3.Lerp(pd, D, f1).normalized, al = b0 - a0;
                            float bl = al.magnitude; if (bl < 0.3f) continue; al /= bl;
                            bool red = ((tecNo++) & 1) != 0;
                            Vector4 rf = TracksideArt.TecFace(red, vr), rt = TracksideArt.TecTop(red, vr);
                            if (Rand(tq + pI * 13, 304) < 0.5f) { rf = new Vector4(rf.z, rf.y, rf.x, rf.w); rt = new Vector4(rt.z, rt.y, rt.x, rt.w); }
                            float ub = Mathf.Clamp(bv / bl, 0.02f, 0.2f);
                            // modules butt together: the two bevels make the V-groove between them (its dark crease is in
                            // the texture, BarrierArt), so the 4 cm gap with a shaded end face behind it is gone (2 fewer
                            // triangles a module)
                            Vector3 fa = a0 + al * bv, fb = b0 - al * bv, sa = a0 + n0 * bv, sb = b0 + n1 * bv;
                            Vector4 rTop = TracksideArt.Sub(rf, ub, 1f - ub, (fh - 0.04f) / fh, 1f);
                            Quad(A, fa + up * skirt, fb + up * skirt, fb + up * yT, fa + up * yT, -nb, VH(TracksideArt.Sub(rf, ub, 1f - ub, 0f, 1f), skirt, yT, fh));
                            Quad(A, sa + up * skirt, fa + up * skirt, fa + up * yT, sa + up * yT, (-nb - al).normalized, VH(TracksideArt.Sub(rf, 0f, ub, 0f, 1f), skirt, yT, fh));
                            Quad(A, fb + up * skirt, sb + up * skirt, sb + up * yT, fb + up * yT, (-nb + al).normalized, VH(TracksideArt.Sub(rf, 1f - ub, 1f, 0f, 1f), skirt, yT, fh));
                            Quad(A, fa + up * yT, fb + up * yT, sb + up * hT, sa + up * hT, (up - nb).normalized, rTop);
                            Tri(A, sa + up * yT, fa + up * yT, sa + up * hT, (up - nb - al).normalized, TracksideArt.Sub(rf, 0f, ub, (fh - 0.04f) / fh, 1f)); // corner facets
                            Tri(A, fb + up * yT, sb + up * yT, sb + up * hT, (up - nb + al).normalized, TracksideArt.Sub(rf, 1f - ub, 1f, (fh - 0.04f) / fh, 1f));
                            Quad(A, sa + up * hT, sb + up * hT, kb + up * hT, ka + up * hT, up, TracksideArt.Sub(rt, 0f, 1f, 0f, Mathf.Min(1f, (depthT - bv) / BarrierArt.TopDepth)));
                            // next to a belt piece (flat face, no end of its own) the module's end is closed, as before
                            if (q == 0 && prevBelt) Quad(A, a0 + up * skirt, ka + up * skirt, ka + up * hT, a0 + up * hT, -al, TracksideArt.Sw(TracksideArt.TyreBlack));
                            if (q == nbk - 1 && !tecZ[s, k]) Quad(A, b0 + up * skirt, kb + up * skirt, kb + up * hT, b0 + up * hT, al, TracksideArt.Sw(TracksideArt.TyreBlack));
                        }
                        prevBelt = false;
                        tint = Color.white;
                        if (decals) FootShade(pf - pd * 0.8f, pf, front - D * 0.8f, front, 0, len / 4f);
                        piece++;
                    }
                    else if (ok && have)
                    {
                        SetChunk(pI);
                        float len = (front - pf).magnitude;
                        // belt pieces (BarrierArt: tyre columns pressing through, bolt rows, seam, rubber smears, dust);
                        // alternately red and white, every other pair mirrored so the same marks do not repeat every 4.8 m;
                        // the blue belt (forest circuits) is the white one tinted. v follows the height (the part on the
                        // skirt below the ground samples past the foot, see BarrierArt).
                        tint = dirt[s, pI] > 0.3f ? new Color(0.8f, 0.78f, 0.75f) : Color.white;
                        bool colour = (piece & 1) == 0;
                        if (colour && beltB == TracksideArt.BeltBlue) tint *= new Color(0.15f, 0.32f, 0.72f);
                        Vector4 rb = colour && beltB != TracksideArt.BeltBlue ? TracksideArt.BeltRedR : TracksideArt.BeltWhiteR;
                        if ((piece & 2) != 0) rb = new Vector4(rb.z, rb.y, rb.x, rb.w);
                        Quad(A, pf + up * skirt, front + up * skirt, front + up * hT, pf + up * hT, -(pd + D), VH(rb, skirt, hT, hT));
                        prevBelt = true;
                        tint = dirt[s, pI] > 0.3f ? new Color(0.8f, 0.78f, 0.75f) : Color.white; // (tops: no blue)
                        Quad(A, pf + up * hT, front + up * hT, back + up * hT, pb + up * hT, up, TracksideArt.Sub(TracksideArt.TyreTops, 0, Mathf.Min(1f, len / BarrierArt.TopLen), 0, depthT / BarrierArt.TopDepth));
                        tint = Color.white;
                        if (decals) FootShade(pf - pd * 0.8f, pf, front - D * 0.8f, front, 0, len / 4f);
                        piece++;
                    }
                    // the run's two ends: the first / last Tecpro module's side, or the tyre stack seen from the side
                    if (ok && !have) { prevBelt = false; SetChunk(k); Quad(A, front + up * skirt, back + up * skirt, back + up * hT, front + up * hT, -Tan(p), EndFace(tecZ[s, k], false, depthT, skirt, hT)); }
                    if (!ok && have) { SetChunk(pI); Quad(A, pf + up * skirt, pb + up * skirt, pb + up * hT, pf + up * hT, Tan(t.pts[pI]), EndFace(tecZ[s, pI], true, depthT, skirt, hT)); }
                    have = ok;
                    if (ok) { pf = front; pb = back; pd = D; pI = k; }
                }
            }
        }

        // ---------------------------------------------------------------- start/finish gantry at track point 0
        // As at a real Grand Prix start: a steel truss across the track on two columns (concrete bases, knee braces),
        // the title advertiser on a fascia above it, and under it the start signal facing the grid: five black light
        // units side by side, each four hooded round lamps in a column (the two lower rows red: the start lights, the
        // two upper rows green: the formation lap's). Here the lamps are unlit glass; the lit red ones and their glow
        // are TracksideArt.SetStartLights' overlay (same layout: TracksideArt.StartLamp), shown from the first red light
        // to lights out only. A repeater panel (5 x 2 red lamps) on the left column, low enough to be seen under the
        // halo from the front rows. All in the atlas mesh of the first chunk: no draw call of its own.
        {
            SetChunk(0);
            var p = t.pts[0];
            Vector3 c = P(p), T = Tan(p), Nn = Nrm(p), up = Vector3.up;
            float po = Mathf.Min(wallLat - 0.4f, street ? hw + kerb + 0.6f : hw + kerb + 2.5f);
            TracksideArt.GantryPo = po;
            const float postH = 7.3f, ty0 = 6.45f, ty1 = 7.25f, tz = 0.35f; // the truss: bottom and top chords, half depth
            for (int sg = -1; sg <= 1; sg += 2)
            {
                Vector3 pc = c + Nn * (po * sg);
                Box(A, pc + up * (postH * 0.5f + skirt * 0.5f), Nn, up, T, 0.22f, postH * 0.5f - skirt * 0.5f, 0.22f, TracksideArt.GantryWhite);
                Box(A, pc + up * (0.4f + skirt * 0.5f), Nn, up, T, 0.4f, 0.4f - skirt * 0.5f, 0.4f, TracksideArt.Concrete);
                Strut(A, pc - Nn * (0.15f * sg) + up * 5.1f, pc - Nn * (1.5f * sg) + up * ty0, 0.07f, TracksideArt.Steel);
                Tall.Add(pc);
                AddSolid(pc, T, 0.5f, 0.5f, -1f, postH + 0.3f, true);
            }
            // the truss: four chords, and on both faces flat web bars (uprights and diagonals), seen from either side
            var steel = TracksideArt.Sw(TracksideArt.Steel);
            void Bar(Vector3 a0, Vector3 b0, Vector3 n, float half)
            {
                Vector3 sd = Vector3.Cross(n, (b0 - a0).normalized).normalized * half;
                Quad(A, a0 - sd, a0 + sd, b0 + sd, b0 - sd, n, steel); Quad(A, a0 - sd, a0 + sd, b0 + sd, b0 - sd, -n, steel);
            }
            for (int f = -1; f <= 1; f += 2)
            {
                Vector3 fo = T * (tz * f);
                Strut(A, c - Nn * po + fo + up * ty0, c + Nn * po + fo + up * ty0, 0.06f, TracksideArt.Steel);
                Strut(A, c - Nn * po + fo + up * ty1, c + Nn * po + fo + up * ty1, 0.06f, TracksideArt.Steel);
                int bays = Mathf.Max(4, Mathf.RoundToInt(2f * po / (low ? 2.6f : 1.7f)));
                for (int k = 0; k <= bays; k++)
                {
                    Vector3 x0 = c + Nn * (-po + 2f * po * k / bays) + fo;
                    Bar(x0 + up * ty0, x0 + up * ty1, T * f, 0.04f);
                    if (k == bays) break;
                    Vector3 x1 = c + Nn * (-po + 2f * po * (k + 1) / bays) + fo;
                    if ((k & 1) == 0) Bar(x0 + up * ty0, x1 + up * ty1, T * f, 0.035f); else Bar(x0 + up * ty1, x1 + up * ty0, T * f, 0.035f);
                }
            }
            // the fascia above the truss: the title advertiser on both faces, side by side at its real proportions (4 : 1)
            {
                float hb = po * 0.62f, fy = ty1 + 0.06f;
                Box(A, c + up * (fy + 0.5f), Nn, up, T, hb, 0.5f, 0.06f, TracksideArt.GantryWhite, true);
                int n = Mathf.Clamp(Mathf.FloorToInt(2f * hb / 3.8f), 1, 3);
                for (int k = 0; k < n; k++)
                {
                    float off = (k - (n - 1) * 0.5f) * (2f * hb / n);
                    Panel(A, c - T * 0.07f + Nn * off, -T, 1.8f, fy + 0.05f, fy + 0.95f, TracksideArt.Ad(1));
                    Panel(A, c + T * 0.07f + Nn * off, T, 1.8f, fy + 0.05f, fy + 0.95f, TracksideArt.Ad(4));
                }
            }
            AddSolid(c - T * 0.2f, Nn, po + 0.4f, 0.75f, TracksideArt.SlY - 1f, ty1 + 1.2f, true); // truss, fascia and light units
            // the light units on a rail under the truss's front chord
            {
                const float dx = TracksideArt.SlDx, dy = TracksideArt.SlDy, lr = TracksideArt.SlR;
                float uh = 2f * dy + 0.05f;
                Vector3 hang = c - T * TracksideArt.SlBack;
                Box(A, hang + up * (TracksideArt.SlY + uh + 0.07f), Nn, up, T, 2f * dx + 0.33f, 0.07f, 0.06f, TracksideArt.GantryDark, true);
                var dark = TracksideArt.Sw(TracksideArt.GantryDark);
                aoOn = false;
                for (int col = 0; col < 5; col++)
                {
                    Box(A, hang + Nn * ((2 - col) * dx) + up * TracksideArt.SlY, Nn, up, T, 0.27f, uh, TracksideArt.SlDepth, TracksideArt.GantryDark, true);
                    for (int row = 0; row < 4; row++)
                    {
                        Vector3 lc = TracksideArt.StartLamp(c, T, Nn, col, row) - T * 0.012f;
                        Disc(A, lc, -T, Nn, lr, 10, TracksideArt.Sw(row < 2 ? TracksideArt.LampGreenOff : TracksideArt.LampRedOff));
                        // the hood: an arc over the lamp, 15 cm out, both faces (seen from below on the grid and from the stands)
                        const int hs = 4; float hr = lr + 0.035f;
                        for (int q = 0; q < hs; q++)
                        {
                            float a0 = Mathf.Deg2Rad * (-15f + 210f * q / hs), a1 = Mathf.Deg2Rad * (-15f + 210f * (q + 1) / hs);
                            Vector3 d0 = Nn * Mathf.Cos(a0) + up * Mathf.Sin(a0), d1 = Nn * Mathf.Cos(a1) + up * Mathf.Sin(a1), nq = (d0 + d1).normalized;
                            Vector3 h0 = lc + d0 * hr, h1 = lc + d1 * hr;
                            Quad(A, h0, h1, h1 - T * 0.15f, h0 - T * 0.15f, nq, dark); Quad(A, h0, h1, h1 - T * 0.15f, h0 - T * 0.15f, -nq, dark);
                        }
                    }
                }
                // the repeater on the left column
                Vector3 rc = c + Nn * (po - 0.22f - TracksideArt.SrHalfW) - T * TracksideArt.SrBack + up * TracksideArt.SrY;
                Box(A, rc, Nn, up, T, TracksideArt.SrHalfW, 0.27f, TracksideArt.SrDepth, TracksideArt.GantryDark, true);
                Box(A, rc + up * 0.29f - T * 0.1f, Nn, up, T, TracksideArt.SrHalfW + 0.02f, 0.02f, 0.16f, TracksideArt.GantryDark, true); // its brow
                for (int col = 0; col < 5; col++)
                    for (int row = 0; row < 2; row++)
                        Disc(A, TracksideArt.RepeaterLamp(c, T, Nn, col, row) - T * 0.012f, -T, Nn, TracksideArt.SrR, 8, TracksideArt.Sw(TracksideArt.LampRedOff));
                aoOn = true;
            }
        }

        // ---------------------------------------------------------------- banner bridges over the straights
        var overAt = new List<int> { 0 }; // what already spans the track: the start gantry, then the bridges (the ad gantries keep their distance)
        if (!low)
        {
            float[] want2 = monza ? new[] { 1567f, 3567f } :   // (Parkside, Dec 18: the shorter lap)
            new[] { (float)t.length * 0.3f, (float)t.length * 0.65f };
            int bn = 0;
            foreach (float sw2 in want2)
            {
                int i0 = W(Mathf.RoundToInt(sw2 / ds)), found = -1;
                for (int tr = 0; tr < 12 && found < 0; tr++)
                {
                    int i = W(i0 + tr * Mathf.RoundToInt(25f / ds)); bool ok = true;
                    for (int j = -14; j <= 14 && ok; j += 2)
                    {
                        int k = W(i + Mathf.RoundToInt(j * 3f / ds));
                        ok = curvAbs[k] < 1f / 700f && !InPit(k, 1) && !InPit(k, -1);
                    }
                    if (ok && Gap(i, 0) > Mathf.RoundToInt(150f / ds)) found = i;
                }
                if (found < 0) continue;
                SetChunk(found);
                var p = t.pts[found];
                Vector3 c = P(p), T = Tan(p), Nn = Nrm(p), up = Vector3.up;
                float po = Mathf.Min(Off(found, 1), Off(found, -1)) + 0.9f;
                Vector3 cL = c + Nn * po, cR = c - Nn * po;
                if (!Free(cL, 0f) || !Free(cR, 0f)) continue;
                if (monza && bn == 1)
                {
                    // (Adi, Dec 19: one tunnel, one circuit) the second bridge is a road over the track instead: a 14 m
                    // concrete deck on solid abutments, so the cars run through a short underpass; a parapet along the
                    // road on top, the circuit's welcome fascia on both faces. Fewer triangles than the banner bridge
                    const float ty = 5.4f, tl = 7f;
                    for (int sg = -1; sg <= 1; sg += 2)
                        Box(A, c + Nn * ((po + 0.5f) * sg) + up * (ty * 0.5f + skirt * 0.5f), Nn, up, T, 0.5f, ty * 0.5f - skirt * 0.5f, tl, TracksideArt.Concrete);
                    Box(A, c + up * (ty + 0.55f), Nn, up, T, po + 3f, 0.55f, tl, TracksideArt.ConcreteDark, true);
                    for (int sd = -1; sd <= 1; sd += 2)
                        Box(A, c + T * (sd * (tl - 0.15f)) + up * (ty + 1.6f), Nn, up, T, po + 3f, 0.5f, 0.15f, TracksideArt.Concrete);
                    aoOn = false;
                    for (int fc = -1; fc <= 1; fc += 2)
                        for (int h2 = 0; h2 < 2; h2++)
                            Panel(A, c + T * (fc * (tl + 0.02f)) + Nn * ((h2 - 0.5f) * (po + 2f)), T * fc, (po + 2f) * 0.5f, ty + 0.1f, ty + 1.0f, TracksideArt.Ad(BoldAds[(h2 + (fc > 0 ? 7 : 2)) % BoldAds.Length]));
                    aoOn = true;
                    bn++; overAt.Add(found);
                    AddFoot(cL, T, tl, 1f, ty + 2.1f); AddFoot(cR, T, tl, 1f, ty + 2.1f); Tall.Add(cL); Tall.Add(cR);
                    AddSolid(c, Nn, po + 3f, tl, ty, ty + 2.1f, true);
                    Debug.Log("[Trackside] underpass at " + Mathf.RoundToInt(found * ds));
                    continue;
                }
                const float deckY = 6.0f;
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    Vector3 pc = c + Nn * (po * sg);
                    Box(A, pc + up * ((deckY + 0.6f) * 0.5f + skirt * 0.5f), Nn, up, T, 0.45f, (deckY + 0.6f) * 0.5f - skirt * 0.5f, 0.45f, TracksideArt.GantryWhite);
                    Box(A, pc - T * 0.0f + up * 3.0f, Nn, up, T, 0.5f, 0.15f, 0.9f, TracksideArt.GantryDark); // base brace
                }
                // deck, parapets, steel underside
                Box(A, c + up * deckY, Nn, up, T, po + 0.6f, 0.25f, 1.1f, TracksideArt.Steel, true);
                Box(A, c + up * (deckY - 0.3f), Nn, up, T, po + 0.6f, 0.08f, 1.1f, TracksideArt.GantryDark, true);
                for (int sd = -1; sd <= 1; sd += 2)
                    Box(A, c + T * (sd * 1.05f) + up * (deckY + 0.7f), Nn, up, T, po + 0.6f, 0.45f, 0.05f, TracksideArt.GantryWhite);
                // banner above the parapet, both faces: two advertisers side by side
                int ab = bn * 5;
                for (int fc = -1; fc <= 1; fc += 2)
                    for (int h2 = 0; h2 < 2; h2++)
                    {
                        float off = (h2 - 0.5f) * (po + 0.6f);
                        aoOn = false;
                        Panel(A, c + T * (fc * 1.12f) + Nn * off, T * fc, (po + 0.6f) * 0.5f, deckY + 0.3f, deckY + 3.0f, TracksideArt.Ad(BoldAds[(ab + h2 + (fc > 0 ? 3 : 0)) % BoldAds.Length]));
                        aoOn = true;
                    }
                bn++; overAt.Add(found);
                AddFoot(cL, T, 1f, 1f, deckY + 0.6f); AddFoot(cR, T, 1f, 1f, deckY + 0.6f); Tall.Add(cL); Tall.Add(cR);
                AddSolid(c, Nn, po + 0.7f, 1.3f, deckY - 0.5f, deckY + 3.1f, true); // deck and banners across the track (a long lens looked straight into one)
            }
        }

        // ---------------------------------------------------------------- advertising gantries over the track
        // What the start gantry is, at more places round the lap, as at a real circuit: sponsors' gantries across the
        // straights and the gentle bends, about one overhead structure every 650 m of lap where the layout allows
        // (2 to 6 of them; farthest-first, so they spread out, 380 m or more from the start gantry, the bridges and each
        // other). Two white columns BEHIND the barriers (0.9 m outside each side's own wall line, so there is nothing new
        // to hit and nothing for the physics), and across them one of four kinds in turn: a Gran Turismo-style sign box
        // (dark square end panels, steel lattice legs) with one sponsor repeated or with mixed colourful sponsors, a
        // steel truss with a row of boards, or a girder wrapped in banners. Invented advertisers, both faces.
        // Cost: all in the atlas mesh (no draw call), kept lean: ~120 triangles a sign box, ~150 a truss, ~50 a girder. (Not in the near-only post layer: tall parts there grow its chunks' bounds and SectorVisibility
        // then shows more of them.) The straights' advertising boards give their caps, ends and feet to the near-only
        // layer (below), which takes more triangles out of the far views than the gantries put in.
        // Built on the straight line between the two feet (Drape lifts every vertex by the ground under it: G takes
        // that out again), so a gantry is straight whatever the verge does under it.
        int gantries = 0;
        if (!low)
        {
            bool hasBoreG = t.def != null && t.def.tunnelTo > t.def.tunnelFrom; // (Monaco's tunnel, and 40 m either side of it)
            double boreFromG = hasBoreG ? t.def.tunnelFrom - 40.0 : 0.0, boreToG = hasBoreG ? t.def.tunnelTo + 40.0 : 0.0;
            int halfRun = Mathf.RoundToInt(36f / ds), runStep = Mathf.Max(1, halfRun / 6), candStep = Mathf.Max(1, Mathf.RoundToInt(20f / ds));
            int pitPad = Mathf.RoundToInt(150f / ds);
            bool NearPits(int i) { if (pitB < pitA) return false; int rel = i > N / 2 ? i - N : i; return rel >= pitA - pitPad && rel <= pitB + pitPad; }
            bool Site(int i)
            {
                for (int j = -halfRun; j <= halfRun; j += runStep)
                {
                    int k = W(i + j);
                    if (curvAbs[k] > 1f / 450f || NearPits(k)) return false;
                }
                var p = t.pts[i];
                if (hasBoreG && p.s > boreFromG && p.s < boreToG) return false;
                Vector3 c = P(p), Nn = Nrm(p);
                float poL = Off(i, 1) + 0.9f, poR = Off(i, -1) + 0.9f;
                Vector3 cL = c + Nn * poL, cR = c - Nn * poR;
                if (!Free(cL, 0f) || !Free(cR, 0f) || Blocked(cL.x, cL.z, 1.2f) || Blocked(cR.x, cR.z, 1.2f)) return false;
                if (grid.MinDist(cL) < poL - 1.5f || grid.MinDist(cR) < poR - 1.5f) return false;              // another leg of the circuit there
                if (RealWorld.MapClash(cL.x, cL.z, 1.5f) || RealWorld.MapClash(cR.x, cR.z, 1.5f)) return false;   // a mapped building, road, water
                if (Waterfront.InTunnel(c.x, c.z) || WorldBuilder.UnderBridge(c.x, c.z) || WorldBuilder.UnderBridge(cL.x, cL.z) || WorldBuilder.UnderBridge(cR.x, cR.z)) return false;
                // the ground: the two feet about level, and nothing between them rising towards the beam
                float hL = WorldBuilder.H(cL.x, cL.z), hR = WorldBuilder.H(cR.x, cR.z);
                if (Mathf.Abs(hL - hR) > 1.5f) return false;
                for (float x = -poR; x <= poL; x += 2f)
                {
                    Vector3 q = c + Nn * x;
                    if (WorldBuilder.H(q.x, q.z) - Mathf.Lerp(hR, hL, (x + poR) / (poL + poR)) > 0.6f) return false;
                }
                return true;
            }
            var cand = new List<int>();
            for (int i = 0; i < N; i += candStep) if (Site(i)) cand.Add(i);
            int wantG = Mathf.Clamp(Mathf.RoundToInt((float)t.length / 650f) - overAt.Count, 2, 6), minGap = Mathf.RoundToInt(380f / ds);
            var picks = new List<int>();
            while (picks.Count < wantG)
            {
                int best = -1, bestGap = minGap - 1;
                foreach (int i in cand)
                {
                    int g = N;
                    foreach (int o in overAt) g = Mathf.Min(g, Gap(i, o));
                    if (g > bestGap) { bestGap = g; best = i; }
                }
                if (best < 0) break;
                picks.Add(best); overAt.Add(best);
            }
            picks.Sort();
            for (int n = 0; n < picks.Count; n++)
            {
                int i = picks[n];
                SetChunk(i);
                var p = t.pts[i];
                Vector3 c = P(p), T = Tan(p), Nn = Nrm(p), up = Vector3.up;
                float poL = Off(i, 1) + 0.9f, poR = Off(i, -1) + 0.9f, spanW = poL + poR;
                Vector3 cL = c + Nn * poL, cR = c - Nn * poR;
                float hL = WorldBuilder.H(cL.x, cL.z), hR = WorldBuilder.H(cR.x, cR.z);
                // a point of the gantry: x m left of the centreline, z m along the track, y m above the line between the feet
                Vector3 G(float x, float z, float y)
                {
                    Vector3 q = c + Nn * x + T * z;
                    return q + up * (y + Mathf.Lerp(hR, hL, (x + poR) / spanW) - WorldBuilder.H(q.x, q.z));
                }
                // a face across the track from xa (the viewer's left) to xb, y0..y1, at z; n = the side it is seen from
                void Across(MB m, float xa, float xb, float z, float y0, float y1, Vector3 n, Vector4 r) => Quad(m, G(xa, z, y0), G(xb, z, y0), G(xb, z, y1), G(xa, z, y1), n, r);
                // four kinds round the lap, so no two gantries in a row look alike (Adi, Dec 12): 0 the GT-style white sign
                // box (one sponsor repeated), 1 the steel truss with a row of boards, 2 the GT-style box with mixed,
                // colourful sponsors, 3 the girder wrapped in banners (street circuits: no truss, the mixed box instead)
                int kind = n % 4; if (street && kind == 1) kind = 2;
                bool truss = kind == 1, mixed = kind == 2;
                var steel = TracksideArt.Sw(TracksideArt.Steel);
                int ad0 = n * 3 + 2;
                if (kind == 0 || kind == 2)
                {
                    // Gran Turismo-style sign gantry (Adi's reference, Dec 12): a deep white sign box across the road with
                    // one sponsor's name repeated big, a dark square end panel with a sponsor's plate over each leg, and
                    // steel lattice legs (two posts across the line, flat web bars facing the traffic). ~120 triangles.
                    const float sy0 = 6.0f, sy1 = 8.6f, sz = 0.55f;          // the sign box: bottom, top, half depth
                    const float py0 = 5.6f, py1 = 9.0f, phw = 1.6f, pz = 0.7f; // the end panels: bottom, top, half width, half depth
                    int brand = WhiteAds[n % WhiteAds.Length], plate = DarkAds[n % DarkAds.Length];
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        Vector3 pc = sg > 0 ? cL : cR; float px = sg > 0 ? poL : -poR;
                        // the leg: two posts 0.9 m apart across the line, webs between them on both faces (zig-zag)
                        float xa = px - 0.45f, xb = px + 0.45f; const float wz = 0.12f;
                        for (int q = 0; q < 2; q++)
                        {
                            float xq = q == 0 ? xa : xb;
                            Strut(A, G(xq, 0f, -skirt), G(xq, 0f, py0), 0.09f, TracksideArt.Steel);
                        }
                        const int webs = 4; float wh = (py0 - 0.4f) / webs;
                        for (int k = 0; k < webs; k++)
                        {
                            float y0 = 0.4f + k * wh, y1 = y0 + wh, x0 = (k & 1) == 0 ? xa : xb, x1 = (k & 1) == 0 ? xb : xa;
                            for (int f = -1; f <= 1; f += 2)
                            {
                                float zw = wz * f; Vector3 fn = T * f;
                                Quad(A, G(x0, zw, y0 - 0.05f), G(x1, zw, y1 - 0.05f), G(x1, zw, y1 + 0.05f), G(x0, zw, y0 + 0.05f), fn, steel);
                            }
                        }
                        // the end panel: a dark box over the leg, a sponsor's plate on the face to each side
                        Box(A, G(px, 0f, (py0 + py1) * 0.5f), Nn, up, T, phw, (py1 - py0) * 0.5f, pz, TracksideArt.GantryDark, true);
                        aoOn = false;
                        float ph = phw * 2f / 4f * 0.9f, pm = py0 + (py1 - py0) * 0.42f; // the plate (4 : 1) a little below the middle
                        Across(A, px + phw * 0.9f, px - phw * 0.9f, -pz - 0.02f, pm - ph * 0.5f, pm + ph * 0.5f, -T, TracksideArt.Ad(plate));
                        Across(A, px - phw * 0.9f, px + phw * 0.9f, pz + 0.02f, pm - ph * 0.5f, pm + ph * 0.5f, T, TracksideArt.Ad(plate));
                        aoOn = true;
                        gantryLegs.Add(pc); AddSolid(pc, T, 0.9f, 0.5f, -1f, py1 + 0.3f, true); Tall.Add(pc);
                    }
                    {
                        // the sign box between the panels: the brand repeated (4 : 1 tiles, stretched to fill), both faces
                        float xl = poL - phw, xr = -poR + phw, w = xl - xr;
                        int nb = Mathf.Max(1, Mathf.RoundToInt(w / ((sy1 - sy0) * 4f))); float bw = w / nb;
                        aoOn = false;
                        for (int k = 0; k < nb; k++)
                        {
                            float xa = xl - k * bw, xb = xa - bw;
                            Across(A, xa, xb, -sz, sy0, sy1, -T, TracksideArt.Ad(mixed ? BoldAds[(ad0 + k) % BoldAds.Length] : brand));
                            Across(A, xb, xa, sz, sy0, sy1, T, TracksideArt.Ad(mixed ? BoldAds[(ad0 + 4 + k) % BoldAds.Length] : brand));
                        }
                        Quad(A, G(xl, -sz, sy1), G(xr, -sz, sy1), G(xr, sz, sy1), G(xl, sz, sy1), up, TracksideArt.Sw(TracksideArt.GantryWhite));
                        Quad(A, G(xl, sz, sy0), G(xr, sz, sy0), G(xr, -sz, sy0), G(xl, -sz, sy0), -up, TracksideArt.Sw(TracksideArt.GantryWhite));
                        aoOn = true;
                        AddSolid(c + Nn * ((poL - poR) * 0.5f), Nn, spanW * 0.5f + 0.4f, 0.8f, sy0 - 0.6f, py1 + 0.3f, true);
                    }
                }
                else
                {
                    float topY = truss ? 7.3f : 7.9f;
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        Vector3 pc = sg > 0 ? cL : cR; float px = sg > 0 ? poL : -poR;
                        Box(A, pc + up * (topY * 0.5f + skirt * 0.5f), Nn, up, T, 0.22f, topY * 0.5f - skirt * 0.5f, 0.22f, TracksideArt.GantryWhite);
                        // knee brace: a flat bar, both faces
                        Vector3 k0 = G(px - 0.2f * sg, 0f, 4.9f), k1 = G(px - 1.6f * sg, 0f, truss ? 6.45f : 6.3f), kw = up * 0.07f;
                        Quad(A, k0 - kw, k1 - kw, k1 + kw, k0 + kw, T, TracksideArt.Sw(TracksideArt.Steel)); Quad(A, k0 - kw, k1 - kw, k1 + kw, k0 + kw, -T, TracksideArt.Sw(TracksideArt.Steel));
                        gantryLegs.Add(pc); AddSolid(pc, T, 0.5f, 0.5f, -1f, topY + 0.3f, true); Tall.Add(pc);
                    }
                    if (truss)
                    {
                        const float ty0 = 6.45f, ty1 = 7.25f, tz = 0.35f;
                        for (int f = -1; f <= 1; f += 2)
                        {
                            // the four chords (12 cm square): the outer faces, and the lower ones' undersides
                            float zo = (tz + 0.06f) * f, zi = (tz - 0.06f) * f; Vector3 fn = T * f;
                            for (int q = 0; q < 2; q++)
                            {
                                float yc = q == 0 ? ty0 : ty1, ya0 = yc - 0.06f, ya1 = yc + 0.06f;
                                Quad(A, G(-poR, zo, ya0), G(poL, zo, ya0), G(poL, zo, ya1), G(-poR, zo, ya1), fn, steel);
                                if (q == 0) Quad(A, G(-poR, zi, ya0), G(poL, zi, ya0), G(poL, zo, ya0), G(-poR, zo, ya0), -up, steel);
                            }
                            // webs (uprights and diagonals): flat bars on the two outer faces, each seen from its own side
                            int bays = Mathf.Max(5, Mathf.RoundToInt(spanW / 3.2f)); float zw = (tz + 0.065f) * f;
                            for (int k = 0; k <= bays; k++)
                            {
                                float x0 = -poR + spanW * k / bays, x1 = -poR + spanW * (k + 1) / bays;
                                Quad(A, G(x0 - 0.04f, zw, ty0), G(x0 + 0.04f, zw, ty0), G(x0 + 0.04f, zw, ty1), G(x0 - 0.04f, zw, ty1), fn, steel);
                                if (k == bays) break;
                                float ya = (k & 1) == 0 ? ty0 : ty1, yb = (k & 1) == 0 ? ty1 : ty0;
                                Quad(A, G(x0, zw, ya - 0.04f), G(x1, zw, yb - 0.04f), G(x1, zw, yb + 0.04f), G(x0, zw, ya + 0.04f), fn, steel);
                            }
                        }
                        // the sponsors' boards above the truss, side by side at their real proportions (4 : 1), both faces
                        const float by0 = 7.33f, by1 = 8.58f, bw = (by1 - by0) * 4f, bz = 0.06f;
                        int nb = Mathf.Max(1, Mathf.FloorToInt((spanW - 1.5f) / bw)); float xm = (poL - poR) * 0.5f, hbw = nb * bw * 0.5f;
                        aoOn = false;
                        for (int k = 0; k < nb; k++)
                        {
                            float xa = xm + hbw - k * bw, xb = xa - bw; // (seen by the cars coming: their left is +Nn)
                            Across(A, xa, xb, -bz, by0, by1, -T, TracksideArt.Ad(BoldAds[(ad0 + k / 2) % BoldAds.Length]));
                            Across(A, xb, xa, bz, by0, by1, T, TracksideArt.Ad(BoldAds[(ad0 + 4 + k / 2) % BoldAds.Length]));
                        }
                        aoOn = true;
                        AddSolid(c + Nn * xm, Nn, spanW * 0.5f + 0.4f, 0.8f, ty0 - 0.6f, by1 + 0.3f, true);
                    }
                    else
                    {
                        // the girder: 1.6 m deep, wrapped in banners on both faces (4 : 1 each, stretched to fill the span)
                        const float gy0 = 6.3f, gy1 = 7.9f, gz = 0.4f;
                        int nb = Mathf.Max(1, Mathf.RoundToInt((spanW - 0.44f) / ((gy1 - gy0) * 4f))); float xl = poL - 0.22f, bw = (spanW - 0.44f) / nb;
                        aoOn = false;
                        for (int k = 0; k < nb; k++)
                        {
                            float xa = xl - k * bw, xb = xa - bw;
                            Across(A, xa, xb, -gz, gy0, gy1, -T, TracksideArt.Ad(BoldAds[(ad0 + k / 2) % BoldAds.Length]));
                            Across(A, xb, xa, gz, gy0, gy1, T, TracksideArt.Ad(BoldAds[(ad0 + 4 + k / 2) % BoldAds.Length]));
                        }
                        Quad(A, G(xl, -gz, gy1), G(-poR + 0.22f, -gz, gy1), G(-poR + 0.22f, gz, gy1), G(xl, gz, gy1), up, steel);
                        Quad(A, G(xl, gz, gy0), G(-poR + 0.22f, gz, gy0), G(-poR + 0.22f, -gz, gy0), G(xl, -gz, gy0), -up, TracksideArt.Sw(TracksideArt.GantryDark));
                        aoOn = true;
                        AddSolid(c + Nn * ((poL - poR) * 0.5f), Nn, spanW * 0.5f + 0.4f, 0.8f, gy0 - 0.6f, gy1 + 0.3f, true);
                    }
                }
                gantries++;
            }
            var gl = new System.Text.StringBuilder("[Trackside] ad gantries ").Append(gantries).Append('/').Append(wantG).Append(" from ").Append(cand.Count).Append(" places:");
            foreach (int i in picks) gl.Append(' ').Append(Mathf.RoundToInt((float)t.pts[i].s));
            Debug.Log(gl.ToString());
        }

        // ---------------------------------------------------------------- advertising boards on the straights
        {
            int adCount = 0, adNo = 0, sideToggle = 0;
            int maxBoards = low ? 40 : 90; const int perBlock = 4;
            int startSkip = Mathf.CeilToInt(130f / ds);
            int blockStep = Mathf.Max(perBlock * 3 + 1, Mathf.RoundToInt(120f / ds));
            int bStep = Mathf.Max(2, Mathf.RoundToInt(6f / ds));
            for (int i = 0; i < N && adCount < maxBoards; i += blockStep)
            {
                if (i < startSkip || i > N - startSkip) continue;
                float kMax = 0f;
                for (int j = -15; j <= 15 + perBlock * bStep; j++) kMax = Mathf.Max(kMax, curvAbs[W(i + j)]);
                if (kMax > 1f / 600f) continue;
                int sg = (sideToggle++ & 1) == 0 ? 1 : -1;
                for (int b = 0; b < perBlock && adCount < maxBoards; b++)
                {
                    int k = W(i + b * bStep);
                    if (InPit(k, sg)) continue;
                    var p = t.pts[k];
                    Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float behind = street ? 0.9f : 0.7f, h = street ? 2.0f : 1.35f;
                    Vector3 c = P(p) + D * (Off(k, sg) + behind);
                    if (grid.MinDist(c) < minClear || Blocked(c.x, c.z, 2.9f) || Waterfront.InWater(c.x, c.z)) continue;
                    bool atLeg = false; for (int q = 0; q < gantryLegs.Count; q++) if ((gantryLegs[q] - c).sqrMagnitude < 3.6f * 3.6f) atLeg = true;
                    if (atLeg) continue; // (a gantry's column stands there)
                    SetChunk(k);
                    Panel(A, c, -D, 2.8f, 0.25f, h, TracksideArt.Ad(adNo++));
                    Panel(A, c + D * 0.06f, D, 2.8f, skirt, h, TracksideArt.Sw(TracksideArt.ConcreteDark));
                    // a 6 cm thick board: top cap and ends, so it reads as a solid panel, not a sheet. They and the two
                    // feet (6 cm and 10 cm wide: under a pixel beyond ~85 m) go in the near-only post layer where this
                    // stretch has one (the Armco's posts; a street circuit's walls have none: the atlas mesh there):
                    // 18 of a board's 22 triangles are then drawn only close by.
                    MB Bn = !street && Pm.v.Count > 0 ? Pm : A;
                    Vector3 rt = Vector3.Cross(-D, up).normalized * 2.8f, th6 = D * 0.06f;
                    Quad(Bn, c - rt + up * h, c + rt + up * h, c + rt + th6 + up * h, c - rt + th6 + up * h, up, TracksideArt.Sw(TracksideArt.Steel));
                    Quad(Bn, c + rt + up * 0.25f, c + rt + th6 + up * 0.25f, c + rt + th6 + up * h, c + rt + up * h, rt, TracksideArt.Sw(TracksideArt.PostDark));
                    Quad(Bn, c - rt + th6 + up * 0.25f, c - rt + up * 0.25f, c - rt + up * h, c - rt + th6 + up * h, -rt, TracksideArt.Sw(TracksideArt.PostDark));
                    Post(Bn, c + D * 0.03f - T * 2.6f, -D, T, 0.05f, skirt, 0.25f, TracksideArt.PostDark);
                    Post(Bn, c + D * 0.03f + T * 2.6f, -D, T, 0.05f, skirt, 0.25f, TracksideArt.PostDark);
                    adCount++;
                }
            }
        }

        // ---------------------------------------------------------------- race-day fan zones (general admission)
        // Race day at a real circuit: away from the grandstands people stand two or three deep behind the catch fence on
        // the outside of the corners and along the straights, on a temporary terrace (a 0.5 m step per row, a coloured
        // scrim along the front: from a car's height the boards hide people standing on the ground), a few waving flags,
        // their banners tied to the fence, and
        // behind them the fan zone: pop-up gazebos, a row of portable toilets, a food truck. Laid out after the circuit's
        // own furniture (stands, towers, cranes, masts and boards keep their spots), only where the catch fence stands,
        // inside the circuit's own flat ground (RealWorld ramps into the real terrain beyond it) and off whatever the real
        // map builds there later (RealWorld.MapClash: buildings, water, paddock paving, roads). The crowd is cut-out cards in
        // one mesh for the lap (TracksideArt.CrowdStanding, one draw call); terraces, flags, banners, gazebos, toilets and
        // trucks are faces in the atlas mesh (no draw call); footprints keep the trees and the map's service roads out. Medium: up to 12 zones,
        // two rows, toilets and a food truck; High: 18, three rows, gazebos too; Ultra: 24. Low: none.
        if (!low && !street && fences)
        {
            int maxZ = ultra ? 24 : high ? 18 : 12, rowsZ = high ? 3 : 2, segN = Mathf.Max(1, Mathf.RoundToInt(6f / ds)), zoneNo = 0;
            const float RowBack = 3.3f, RowStep = 1.05f, StepH0 = 0.5f, StepH = 0.5f; // rows behind the barrier line; the terrace's steps
            float flatOut = Mathf.Min(wallLat + 16f, hw + Mathf.Max(Environment.Cur.flatTo - 2f, 12f)) + 8f; // (RealWorld.Prepare's c0)
            var zAt = new List<int>(); var zFeet = new List<Vector4>(); var zSg = new List<int>(); var segJ = new List<int>(); var segR = new List<int>(); int rFence = 0, rFlat = 0, rFree = 0, rMap = 0, rSmall = 0;
            // candidates: the outside of the corners (sharpest first: the best views), then the fenced straights every
            // 220 m, sides alternating
            var cI = new List<int>(); var cS = new List<int>(); var cLo = new List<int>(); var cHi = new List<int>();
            foreach (int apex in corners)
            {
                if (curvAbs[apex] < 1f / 450f) continue;
                cI.Add(apex); cS.Add(Outside(apex)); cLo.Add(-Mathf.RoundToInt(60f / ds)); cHi.Add(Mathf.RoundToInt(120f / ds));
            }
            int stStep = Mathf.Max(1, Mathf.RoundToInt(220f / ds)), stHalf = Mathf.RoundToInt(60f / ds);
            for (int i = stStep / 2, k = 0; i < N; i += stStep, k++)
            {
                float kk = 0f; for (int j = -stHalf; j <= stHalf; j += 2) kk = Mathf.Max(kk, curvAbs[W(i + j)]);
                if (kk > 1f / 600f) continue;
                cI.Add(i); cS.Add((k & 1) == 0 ? 1 : -1); cLo.Add(-stHalf); cHi.Add(stHalf);
            }
            // fan colours: flags in three vertical stripes, banners in two or three horizontal ones
            int[][] flagCols = {
                new[] { TracksideArt.StripeRed, TracksideArt.PaintWhite, TracksideArt.SeatGreen }, new[] { TracksideArt.StripeBlue, TracksideArt.PaintWhite, TracksideArt.StripeRed },
                new[] { TracksideArt.TyreBlack, TracksideArt.PaintYellow, TracksideArt.StripeRed }, new[] { TracksideArt.StripeRed, TracksideArt.PaintWhite, TracksideArt.StripeRed },
                new[] { TracksideArt.SeatGreen, TracksideArt.PaintWhite, TracksideArt.MarshalOrange }, new[] { TracksideArt.StripeBlue, TracksideArt.PaintYellow, TracksideArt.StripeBlue },
                new[] { TracksideArt.MarshalOrange, TracksideArt.MarshalOrange, TracksideArt.MarshalOrange }, new[] { TracksideArt.PaintWhite, TracksideArt.StripeRed, TracksideArt.PaintWhite } };
            Color[] tentCols = { Color.white, Color.white, new Color(0.95f, 0.25f, 0.22f), new Color(0.3f, 0.5f, 0.95f), new Color(0.98f, 0.85f, 0.3f), new Color(0.35f, 0.75f, 0.45f) };
            int[] looCols = { TracksideArt.StripeBlue, TracksideArt.BannerGreen, TracksideArt.PaintBlue, TracksideArt.SeatGrey };
            // a spot for a fan-zone unit: centre lateral lat, half lengths hl (along) / hd (across), clear of everything
            bool Spot(Vector3 c, Vector3 T, float lat, float hl, float hd)
            {
                if (lat + hd > flatOut - 1f) return false;
                for (int q = 0; q < 4; q++)
                {
                    Vector3 corner = c + T * ((q & 1) == 0 ? -hl : hl) + Vector3.Cross(Vector3.up, T).normalized * ((q & 2) == 0 ? -hd : hd);
                    if (!Free(corner, lat - hd - 2f) || RealWorld.MapClash(corner.x, corner.z, 1f)) return false;
                }
                return Free(c, lat - 2f) && !RealWorld.MapClash(c.x, c.z, Mathf.Max(hl, hd));
            }
            for (int ci = 0; ci < cI.Count && zAt.Count < maxZ; ci++)
            {
                int apex = cI[ci], sg = cS[ci], s = SI(sg), cards = 0, firstJ = int.MaxValue, lastJ = int.MinValue;
                bool near = false; foreach (int u in zAt) if (Gap(u, apex) < Mathf.RoundToInt(170f / ds)) near = true;
                if (near) continue;
                zFeet.Clear(); segJ.Clear(); segR.Clear();
                int rowsHere = rowsZ > 2 && Rand(apex, 121) < 0.4f ? 2 : rowsZ; // the third row only where the crowd is thick
                // first pass: the rows each 6 m segment takes (the terrace's steps need their neighbours' counts)
                for (int j = cLo[ci]; j + segN <= cHi[ci]; j += segN)
                {
                    int i0 = W(apex + j), i1 = W(apex + j + segN);
                    if (!fenceZ[s, i0] || !fenceZ[s, i1] || InPit(i0, sg) || InPit(i1, sg)) { rFence++; continue; }
                    if (Rand(i0, 120) < 0.1f) continue; // people stand in clusters: a gap now and then
                    var p0 = t.pts[i0]; var p1 = t.pts[i1];
                    Vector3 D0 = Nrm(p0) * sg, D1 = Nrm(p1) * sg;
                    // room behind the terrace: never in front of a stand or a building (it would block their view)
                    Vector3 bk = (P(p0) + D0 * Off(i0, sg) + P(p1) + D1 * Off(i1, sg)) * 0.5f + (D0 + D1).normalized * (RowBack + rowsHere * RowStep + 3f);
                    if (Blocked(bk.x, bk.z, 3f)) { rFree++; continue; }
                    int placed = 0;
                    for (int row = 0; row < rowsHere; row++)
                    {
                        float back = RowBack + row * RowStep;
                        float o0 = Off(i0, sg) + back, o1 = Off(i1, sg) + back;
                        Vector3 a = P(p0) + D0 * o0, b = P(p1) + D1 * o1, mid = (a + b) * 0.5f;
                        float len = (b - a).magnitude;
                        bool okFlat = Mathf.Max(o0, o1) + RowStep * 0.5f < flatOut - 1f;
                        bool okFree = okFlat && Free(a, o0 - 2f) && Free(b, o1 - 2f) && Free(mid, (o0 + o1) * 0.5f - 2f) && !Blocked(a.x, a.z, 1.5f) && !Blocked(b.x, b.z, 1.5f);
                        bool okMap = okFree && !RealWorld.MapClash(mid.x, mid.z, 1.5f);
                        if (!(len >= 2f && len <= 3f * segN * ds && okMap)) { if (row == 0) { if (!okFlat) rFlat++; else if (!okFree) rFree++; else if (!okMap) rMap++; } break; }
                        placed++;
                    }
                    if (placed == 0) continue;
                    segJ.Add(j); segR.Add(placed); cards += placed;
                    firstJ = Mathf.Min(firstJ, j); lastJ = Mathf.Max(lastJ, j + segN);
                }
                if (cards < 6) { rSmall++; continue; } // a few people on their own: leave the spot empty
                // second pass: the terrace (a step per row, so every row sees over the boards and the heads in front),
                // the people on it, flags held up in the crowd, banners tied to the fence
                int scrim = Rand(apex, 133) < 0.5f ? TracksideArt.BannerGreen : TracksideArt.BannerBlue;
                for (int k = 0; k < segJ.Count; k++)
                {
                    int j = segJ[k], n = segR[k], i0 = W(apex + j), i1 = W(apex + j + segN);
                    int nL = k > 0 && segJ[k - 1] == j - segN ? segR[k - 1] : 0, nR = k + 1 < segJ.Count && segJ[k + 1] == j + segN ? segR[k + 1] : 0;
                    var p0 = t.pts[i0]; var p1 = t.pts[i1];
                    Vector3 D0 = Nrm(p0) * sg, D1 = Nrm(p1) * sg, Dm = (D0 + D1).normalized, T0 = Tan(p0), up = Vector3.up;
                    Vector3 g0 = P(p0) + D0 * Off(i0, sg), g1 = P(p1) + D1 * Off(i1, sg); // the barrier line at both ends
                    SetChunk(i0);
                    for (int row = 0; row < n; row++)
                    {
                        float back = RowBack + row * RowStep, h = StepH0 + row * StepH, hp = row == 0 ? -0.15f : h - StepH;
                        float fr = back - RowStep * 0.5f, re = back + RowStep * 0.5f;
                        Vector3 lf = g0 + D0 * fr, rf = g1 + D1 * fr, le = g0 + D0 * re, rr = g1 + D1 * re;
                        // the deck, the riser in front of it (the bottom one a coloured scrim), the ends where the
                        // neighbour has no step this high, the back behind the top step
                        Quad(A, lf + up * h, rf + up * h, rr + up * h, le + up * h, up, TracksideArt.Sw(TracksideArt.Concrete));
                        Quad(A, lf + up * hp, rf + up * hp, rf + up * h, lf + up * h, -Dm, TracksideArt.Sw(row == 0 ? scrim : TracksideArt.RoofUnder));
                        if (row >= nL) Quad(A, le - up * 0.15f, lf - up * 0.15f, lf + up * h, le + up * h, (lf - rf).normalized, TracksideArt.Sw(TracksideArt.Scaffold));
                        if (row >= nR) Quad(A, rf - up * 0.15f, rr - up * 0.15f, rr + up * h, rf + up * h, (rf - lf).normalized, TracksideArt.Sw(TracksideArt.Scaffold));
                        if (row == n - 1) Quad(A, rr - up * 0.15f, le - up * 0.15f, le + up * h, rr + up * h, Dm, TracksideArt.Sw(TracksideArt.Scaffold));
                        Vector3 a = g0 + D0 * back, b = g1 + D1 * back, mid = (a + b) * 0.5f;
                        Fans(a, b, h - 0.02f, Dm, (int)(Rand(i0, 95 + row) * 3f) % 3, 8800 + i0 * 3 + row);
                        zFeet.Add(new Vector4(mid.x, mid.z, b.x - a.x, b.z - a.z));
                    }
                    // a flag held up in the front row now and then (on a pole above the heads)
                    if (Rand(i0, 122) < 0.3f)
                    {
                        var fc = flagCols[(int)(Rand(i0, 123) * flagCols.Length) % flagCols.Length];
                        Vector3 fp = g0 + D0 * (RowBack + 0.3f) + T0 * (segN * ds * Rand(i0, 124));
                        Flag(fp, T0, D0, StepH0 + 0.95f, 1.15f, 0.72f, fc[0], fc[1], fc[2]);
                    }
                    // a fans' banner tied to the catch fence, facing the track (behind the fence's mesh)
                    if (Rand(i0, 125) < 0.2f)
                    {
                        var fc = flagCols[(int)(Rand(i0, 126) * flagCols.Length) % flagCols.Length];
                        float w = 2.4f + 1.4f * Rand(i0, 127), o = Off(i0, sg) + 0.42f;
                        Vector3 bc = P(p0) + D0 * o + T0 * (segN * ds * 0.5f);
                        float y0 = 1.25f, hb = 0.9f, bh = hb / 3f;
                        aoOn = false;
                        for (int q = 0; q < 3; q++) Panel(A, bc, -D0, w * 0.5f, y0 + q * bh, y0 + (q + 1) * bh, TracksideArt.Sw(fc[2 - q]));
                        aoOn = true;
                    }
                }
                // footprints only now (Free above must not see this zone's own rows); the terrace and its people are
                // solids for the TV cameras
                for (int q = 0; q < zFeet.Count; q++)
                {
                    var fp = zFeet[q]; var dir = new Vector3(fp.z, 0f, fp.w);
                    AddFoot(new Vector3(fp.x, 0f, fp.y), dir, dir.magnitude * 0.5f, RowStep * 0.5f + 0.1f, StepH0 + StepH * 2f + 1.7f);
                }
                zAt.Add(apex); zSg.Add(sg);
                // the fan zone behind the crowd: one or two units along the stretch the crowd covers
                float rowsBack = RowBack + rowsZ * RowStep + 0.5f;
                int units = 0, zn = zoneNo++;
                for (int u = 0; u < 6 && units < (high ? 3 : 2); u++)
                {
                    int kind = (zn + u) % 3; // 0 toilets, 1 food truck, 2 gazebos (High) or, every other zone, a campers' pitch
                    if (kind == 2 && !high) continue;
                    if (kind == 2 && (zn & 1) == 1) kind = 3; // (Adi, Dec 19: campers and tents; fewer triangles than the gazebos)
                    int span = lastJ - firstJ; if (span < 4) break;
                    int i = W(apex + firstJ + Mathf.RoundToInt(span * (0.15f + 0.7f * Rand(zn * 7 + u, 130))));
                    var p = t.pts[i]; Vector3 T = Tan(p), D = Nrm(p) * sg, up = Vector3.up;
                    float hl = kind == 0 ? 3.4f : kind == 1 ? 3.2f : kind == 2 ? 4.0f : 5.2f, hd = kind == 0 ? 0.8f : kind == 1 ? 1.4f : kind == 2 ? 1.8f : 2.4f;
                    float lat = Off(i, sg) + rowsBack + 1.5f + hd + 1.5f * Rand(zn * 7 + u, 131);
                    Vector3 c = P(p) + D * lat;
                    if (!Spot(c, T, lat, hl + 0.6f, hd + 0.6f)) continue;
                    SetChunk(i);
                    if (kind == 0)
                    {
                        // portable toilets: a row of 5 (doors to the track), plastic bodies with a white roof
                        int lc = looCols[(int)(Rand(zn, 132) * looCols.Length) % looCols.Length];
                        for (int q = 0; q < 5; q++)
                        {
                            Vector3 lp = c + T * ((q - 2) * 1.28f);
                            Box(A, lp + up * 1.1f, T, up, D, 0.58f, 1.1f, 0.62f, lc);
                            Box(A, lp + up * 2.25f, T, up, D, 0.62f, 0.05f, 0.66f, TracksideArt.PaintWhite);
                            aoOn = false; Panel(A, lp - D * 0.63f + up * 0f, -D, 0.42f, 1.75f, 1.9f, TracksideArt.Sw(TracksideArt.PaintWhite)); aoOn = true; // vent
                        }
                        AddFoot(c, T, hl, hd, 2.4f); AoPad(c, T, D, 3.2f, 0.62f, 0.8f);
                    }
                    else if (kind == 1)
                    {
                        // food truck: white box body on four wheels, its serving hatch and a striped awning facing the
                        // crowd (the track side), a sign board on the roof
                        Box(A, c + up * 1.65f, T, up, D, 2.5f, 1.05f, 1.12f, TracksideArt.BuildWhite);
                        Box(A, c + T * 2.95f + up * 1.2f, T, up, D, 0.5f, 0.75f, 1.05f, TracksideArt.BuildWhite);
                        for (int q = 0; q < 4; q++)
                            Box(A, c + T * ((q & 1) == 0 ? -1.7f : 2.6f) + D * ((q & 2) == 0 ? -0.95f : 0.95f) + up * 0.36f, T, up, D, 0.36f, 0.36f, 0.14f, TracksideArt.TyreBlack);
                        aoOn = false;
                        Panel(A, c - D * 1.13f - T * 0.4f, -D, 1.6f, 1.2f, 2.15f, TracksideArt.Sw(TracksideArt.GlassDark));
                        Vector3 aw0 = c - D * 1.13f + up * 2.4f, aw1 = c - D * 2.1f + up * 2.05f;
                        for (int q = 0; q < 6; q++)
                        {
                            float u0 = -2.0f + q * (3.2f / 6f), u1 = u0 + 3.2f / 6f;
                            int sw = (q & 1) == 0 ? TracksideArt.StripeRed : TracksideArt.PaintWhite;
                            Quad(A, aw1 + T * u0, aw1 + T * u1, aw0 + T * u1, aw0 + T * u0, (-D + up * 1.2f).normalized, TracksideArt.Sw(sw));
                            Quad(A, aw0 + T * u0 + up * -0.01f, aw0 + T * u1 + up * -0.01f, aw1 + T * u1 + up * -0.01f, aw1 + T * u0 + up * -0.01f, (D - up * 1.2f).normalized, TracksideArt.Sw(sw));
                        }
                        Panel(A, c - D * 0.3f + up * 2.7f, -D, 1.5f, 0f, 0.55f, TracksideArt.Ad((zn * 3 + 5) % TracksideArt.AdCount));
                        Panel(A, c - D * 0.28f + up * 2.7f, D, 1.5f, 0f, 0.55f, TracksideArt.Sw(TracksideArt.ConcreteDark));
                        aoOn = true;
                        AddFoot(c, T, hl, hd, 3.3f); AoPad(c, T, D, 2.6f, 1.12f, 1f);
                    }
                    else if (kind == 3)
                    {
                        // (Adi, Dec 19: campers and tents on the banks) a caravan side-on to the track, a window band and a
                        // door, and three dome tents beside it in camping colours; ~40 triangles, fewer than the toilets
                        Vector3 cv = c - T * 2.0f;
                        Box(A, cv + up * 1.35f, T, up, D, 2.3f, 0.95f, 1.05f, TracksideArt.BuildWhite);
                        Box(A, cv + up * 0.3f, T, up, D, 0.25f, 0.3f, 1.1f, TracksideArt.TyreBlack);
                        aoOn = false;
                        Panel(A, cv - D * 1.07f, -D, 1.8f, 1.55f, 1.95f, TracksideArt.Sw(TracksideArt.GlassDark));
                        Panel(A, cv - D * 1.07f + T * 1.5f, -D, 0.35f, 0.5f, 1.45f, TracksideArt.Sw(TracksideArt.ConcreteDark));
                        aoOn = true;
                        for (int g = 0; g < 3; g++)
                        {
                            Vector3 tc = c + T * (1.4f + g * 1.7f) + D * (Rand(zn * 3 + g, 134) - 0.5f) * 1.6f;
                            float e = 0.8f + 0.3f * Rand(zn * 3 + g, 135), th = 1.0f + 0.25f * Rand(zn * 3 + g, 136);
                            var keepT = tint; tint = tentCols[(int)(Rand(zn * 3 + g, 137) * tentCols.Length) % tentCols.Length];
                            Vector3 top = tc + up * th;
                            for (int q = 0; q < 4; q++)
                            {
                                Vector3 n4 = q == 0 ? -D : q == 1 ? T : q == 2 ? D : -T, r4 = Vector3.Cross(up, n4).normalized;
                                Tri(A, tc + n4 * e - r4 * e - up * 0.1f, tc + n4 * e + r4 * e - up * 0.1f, top, (n4 + up).normalized, TracksideArt.Sw(TracksideArt.RoofWhite));
                            }
                            tint = keepT;
                        }
                        AddFoot(c, T, hl, hd, 2.4f); AoPad(c - T * 2f, T, D, 2.3f, 1.05f, 0.8f);
                    }
                    else
                    {
                        // two pop-up gazebos side by side: four legs, a valance, a pyramid roof (team colours or white)
                        for (int g = 0; g < 2; g++)
                        {
                            Vector3 gc = c + T * (g == 0 ? -1.85f : 1.85f); const float e = 1.5f, eave = 2.15f, peak = 2.85f;
                            var keepT = tint; tint = tentCols[(int)(Rand(zn * 5 + g, 133) * tentCols.Length) % tentCols.Length];
                            for (int q = 0; q < 4; q++)
                                Post(A, gc + T * ((q & 1) == 0 ? -e : e) + D * ((q & 2) == 0 ? -e : e), -D, T, 0.03f, 0f, eave, TracksideArt.Steel);
                            Vector3 top = gc + up * peak;
                            for (int q = 0; q < 4; q++)
                            {
                                Vector3 n4 = q == 0 ? -D : q == 1 ? T : q == 2 ? D : -T, r4 = Vector3.Cross(up, n4).normalized;
                                Vector3 ea = gc + n4 * e - r4 * e + up * eave, eb = gc + n4 * e + r4 * e + up * eave;
                                Tri(A, ea, eb, top, (n4 + up * 1.8f).normalized, TracksideArt.Sw(TracksideArt.RoofWhite));
                                Tri(A, eb, ea, top - up * 0.02f, (-n4 - up * 1.8f).normalized, TracksideArt.Sw(TracksideArt.RoofWhite));
                                Quad(A, ea - up * 0.24f, eb - up * 0.24f, eb, ea, n4, TracksideArt.Sw(TracksideArt.RoofWhite));
                            }
                            tint = keepT;
                        }
                        AddFoot(c, T, hl, hd, 2.9f); AoPad(c, T, D, 3.4f, 1.5f, 0.7f);
                    }
                    units++;
                }
            }
            // (load time only) where the zones went, in metres along the lap: for the screenshot spots
            var zl = new System.Text.StringBuilder("[Trackside] fan zones ").Append(zAt.Count).Append('/').Append(cI.Count)
                .Append(" (segments off: fence ").Append(rFence).Append(", flat ").Append(rFlat).Append(", free ").Append(rFree)
                .Append(", map ").Append(rMap).Append("; small zones ").Append(rSmall).Append("):");
            for (int u = 0; u < zAt.Count; u++) zl.Append(' ').Append(Mathf.RoundToInt(zAt[u] * ds)).Append(zSg[u] > 0 ? '+' : '-');
            Debug.Log(zl.ToString());
        }

        // ---------------------------------------------------------------- tyre marks and dirt at likely impacts
        if (decals)
        {
            foreach (int apex in impacts)
            {
                int sg = Outside(apex), s = SI(sg);
                int e = apex + Mathf.RoundToInt(30f / ds);
                float lat0 = hw + kerb + 0.15f;
                float lat1 = street ? Mathf.Min(wallLat - 0.5f, hw + 3.1f) : hw + kerb + 1.85f;
                if (lat1 <= lat0 + 0.3f) continue;
                int len = Mathf.RoundToInt(28f / ds), st = Mathf.Max(1, Mathf.RoundToInt(2f / ds));
                for (int m = 0; m < 2; m++)
                {
                    int i0 = e - len / 2 + m * Mathf.RoundToInt(5f / ds);
                    float endLat = Mathf.Lerp(lat0 + 0.4f, lat1, 0.7f + 0.3f * m);
                    for (int j = 0; j + st <= len; j += st)
                    {
                        int ia = W(i0 + j), ib = W(i0 + j + st);
                        float fa = Mathf.SmoothStep(0, 1, Mathf.Clamp01(j / (len * 0.6f))), fb = Mathf.SmoothStep(0, 1, Mathf.Clamp01((j + st) / (len * 0.6f)));
                        float la = Mathf.Lerp(lat0, endLat, fa), lb = Mathf.Lerp(lat0, endLat, fb);
                        var pa = t.pts[ia]; var pb = t.pts[ib];
                        Vector3 Da = Nrm(pa) * sg, Db = Nrm(pb) * sg, ca = P(pa), cb = P(pb);
                        if (grid.MinDist(ca + Da * la) < hw + kerb) continue;
                        SetChunk(ia);
                        Decal(G, ca + Da * (la - 0.16f), ca + Da * (la + 0.16f), cb + Db * (lb - 0.16f), cb + Db * (lb + 0.16f), 0.06f,
                              j * ds / 4f, (j + st) * ds / 4f, TracksideArt.GrimeCol(TracksideArt.GrimeTyre));
                    }
                }
            }
            // braking zones: a pair of black lock-up marks on the asphalt running wide of the line towards the outside of
            // the corner, and dirt thrown over the kerb on the exit; at the slow corners only, a few of them
            {
                var done = new List<int>(); int maxLk = high ? 6 : 4;
                foreach (int apex in corners)
                {
                    if (done.Count >= maxLk || curvAbs[apex] < 1f / 130f) break;
                    bool near = false; foreach (int u in done) if (Gap(u, apex) < Mathf.RoundToInt(150f / ds)) near = true;
                    if (near) continue;
                    done.Add(apex);
                    int sg = Outside(apex), st = Mathf.Max(1, Mathf.RoundToInt(3f / ds));
                    int lenL = Mathf.RoundToInt((14f + 12f * Rand(apex, 81)) / ds), i0 = apex - Mathf.RoundToInt(26f / ds) - lenL; // short: a real flat-spot mark, not a painted lane line
                    float latA = hw * (0.15f + 0.3f * Rand(apex, 82)), latB = hw - 0.9f;
                    for (int m = 0; m < 2; m++)
                        for (int j = 0; j + st <= lenL; j += st)
                        {
                            int ia = W(i0 + j), ib = W(i0 + j + st);
                            float fa = (float)j / lenL, fb = (float)(j + st) / lenL;
                            float la = Mathf.Lerp(latA, latB, fa * fa) - m * 1.55f, lb = Mathf.Lerp(latA, latB, fb * fb) - m * 1.55f;
                            // thin at both ends (the wheel locks, then the driver releases): reads as a fading skid
                            float wa = 0.015f + 0.075f * Mathf.Sin(fa * Mathf.PI), wb = 0.015f + 0.075f * Mathf.Sin(fb * Mathf.PI);
                            if (Rand(apex * 7 + j + m * 131, 83) < 0.12f) continue; // a few gaps where the tyre unloaded
                            var pa = t.pts[ia]; var pb = t.pts[ib];
                            Vector3 Da = Nrm(pa) * sg, Db = Nrm(pb) * sg, ca = P(pa), cb = P(pb);
                            SetChunk(ia);
                            Decal(G, ca + Da * (la - wa), ca + Da * (la + wa), cb + Db * (lb - wb), cb + Db * (lb + wb), 0.05f,
                                  j * ds / 4f, (j + st) * ds / 4f, TracksideArt.GrimeCol(TracksideArt.GrimeTyre));
                        }
                    // dirt over the exit kerb (outside), where cars drop a wheel
                    int e0 = apex + Mathf.RoundToInt(8f / ds), lenD = Mathf.RoundToInt(34f / ds);
                    for (int j = 0; j + st <= lenD; j += st)
                    {
                        int ia = W(e0 + j), ib = W(e0 + j + st);
                        var pa = t.pts[ia]; var pb = t.pts[ib];
                        if (InPit(ia, sg) || InPit(ib, sg)) continue;
                        Vector3 Da = Nrm(pa) * sg, Db = Nrm(pb) * sg;
                        float l0 = hw + kerb * 0.3f, l1 = hw + kerb + 1.3f;
                        if (grid.MinDist(P(pa) + Da * l1) < hw + kerb) continue;
                        SetChunk(ia);
                        Decal(G, P(pa) + Da * l0, P(pa) + Da * l1, P(pb) + Db * l0, P(pb) + Db * l1, 0.058f, j * ds / 6f, (j + st) * ds / 6f, TracksideArt.GrimeCol(TracksideArt.GrimeDirt));
                    }
                }
            }
            // gravel dragged back onto the astroturf where a trap ends (parkland)
            if (!street && t.runL != null)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    var run = sg > 0 ? t.runL : t.runR;
                    for (int i = 0; i < N; i++)
                    {
                        if (run[i] != SurfaceType.Gravel || run[W(i + 1)] == SurfaceType.Gravel) continue;
                        int len = Mathf.RoundToInt(10f / ds);
                        var pa = t.pts[W(i - len)]; var pb = t.pts[W(i + 2)];
                        float l0 = hw + kerb + 0.3f, l1 = hw + kerb + 1.9f;
                        Vector3 Da = Nrm(pa) * sg, Db = Nrm(pb) * sg;
                        SetChunk(i);
                        Decal(G, P(pa) + Da * l0, P(pa) + Da * l1, P(pb) + Db * l0, P(pb) + Db * l1, 0.055f, 0, 2.5f, TracksideArt.GrimeCol(TracksideArt.GrimeDirt));
                    }
                }
            // worn grass where the astroturf meets the lawn: wheels dropped off the turf, the mowers' turn and the rain
            // run-off leave a ragged band of bare soil along its outer edge; patchy along the lap (a slow noise), wider
            // on the outside of the corner exits and at likely impacts (dirt[])
            if (!street && t.def != null && t.def.style == CircuitStyle.Parkland)
            {
                int st = Mathf.Max(1, Mathf.RoundToInt(3f / ds));
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    int s = SI(sg);
                    float Wear(int i) => Mathf.PerlinNoise(i * ds * 0.045f, s * 7.3f + 0.5f);
                    for (int i = 0; i < N; i += st)
                    {
                        int ib = W(i + st);
                        if (InPit(i, sg) || InPit(ib, sg)) continue;
                        float nA = Wear(i), nB = Wear(i + st), dA = dirt[s, i], dB = dirt[s, ib];
                        if (nA < 0.34f && nB < 0.34f && dA < 0.2f && dB < 0.2f) continue;
                        float wA = 0.1f + 1.4f * Mathf.Clamp01(nA - 0.34f) + 0.9f * dA, wB = 0.1f + 1.4f * Mathf.Clamp01(nB - 0.34f) + 0.9f * dB;
                        var pa = t.pts[i]; var pb = t.pts[ib];
                        float ea = hw + (sg > 0 ? t.kerbL[i] : t.kerbR[i]) + 2f, eb = hw + (sg > 0 ? t.kerbL[ib] : t.kerbR[ib]) + 2f;
                        Vector3 Da = Nrm(pa) * sg, Db = Nrm(pb) * sg;
                        if (grid.MinDist(P(pa) + Da * (ea + wA)) < ea || Off(i, sg) < ea + 0.8f) continue; // another leg close by / no verge
                        SetChunk(i);
                        Decal(G, P(pa) + Da * (ea - 0.3f * wA), P(pa) + Da * (ea + 0.7f * wA), P(pb) + Db * (eb - 0.3f * wB), P(pb) + Db * (eb + 0.7f * wB), 0.045f,
                              i * ds / 5f, (i + st) * ds / 5f, TracksideArt.GrimeCol(TracksideArt.GrimeDirt));
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Monza: asphalt run-offs with a painted edge
        // the real run-offs at the Rettifilo, the Roggia, Ascari and outside the Parabolica, between the astroturf and the
        // barrier where the layout has grass (the gravel traps stay); in the atlas mesh, so no extra draw call. (Visual:
        // the tyres still read the layout's surface there.) Drawn like asphalt, all load time:
        //  * the atlas's run-off aggregate tile (TracksideArt.RunOff, one tile per 4 m x ~2 m cell, seamless), a neutral
        //    road grey, with a slow tone drift from the world position (shared corners: no seams);
        //  * columns of ~2 m across, so the vertex-baked light resolves the shade of trees and stands across a 10-20 m
        //    run-off instead of one gradient between its four corners;
        //  * a ragged outer edge (+-0.25 m, a slow noise) and a soft dirt decal over it (the grime layer), so it no longer
        //    ends in a ruler-straight line against the grass.
        if (monza && t.runL != null)
        {
            float[,] zones = { { 947, 1187, 0 }, { 2767, 3117, 0 }, { 3967, 4347, 1 } }; // m along the lap, side (0 both, 1 left) (Parkside, Dec 18: the shorter lap)
            int st = Mathf.Max(1, Mathf.RoundToInt(4f / ds));
            float Tone(Vector3 q) => 0.93f + 0.1f * Mathf.PerlinNoise(q.x * 0.055f + 31.7f, q.z * 0.055f + 7.9f);
            for (int zn = 0; zn < zones.GetLength(0); zn++)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    if (zones[zn, 2] != 0f && sg != (int)zones[zn, 2]) continue;
                    var run = sg > 0 ? t.runL : t.runR;
                    int i0 = Mathf.RoundToInt(zones[zn, 0] / ds), i1 = Mathf.RoundToInt(zones[zn, 1] / ds);
                    bool have = false; Vector3 pOut = Vector3.zero, pD = Vector3.zero, pC = Vector3.zero; float pA = 0f, pO = 0f, pRag = 0f;
                    for (int i = i0; i <= i1; i += st)
                    {
                        int k = W(i); var p = t.pts[k]; Vector3 D = Nrm(p) * sg, c = P(p), up = Vector3.up;
                        float a = hw + (sg > 0 ? t.kerbL[k] : t.kerbR[k]) + 2f, o = Off(k, sg) - 1.2f;
                        Vector3 qo = c + D * o;
                        bool ok = run[k] != SurfaceType.Gravel && o - a > 1.5f && !InPit(k, sg) && grid.MinDist(qo) >= o - 0.6f && !Waterfront.InWater(qo.x, qo.z);
                        if (ok && have && Vector3.Dot(qo - pOut, Tan(p)) < 0.3f * st * ds) ok = false; // folds back inside a bend
                        // the ragged outer edge (asphalt only; the painted line keeps to the straight edge 0.35 m inside it)
                        float rag = 0.25f * (Mathf.PerlinNoise(i * ds * 0.11f, zn * 3.1f + sg * 1.7f) * 2f - 1f);
                        if (ok && have)
                        {
                            SetChunk(k);
                            Vector3 y1 = up * 0.032f, y2 = up * 0.038f;
                            float wA = pO - pA, wB = o - a; int nc = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(wA, wB) / 2f));
                            for (int cI = 0; cI < nc; cI++)
                            {
                                float f0 = cI / (float)nc, f1 = (cI + 1) / (float)nc;
                                // the last column carries the ragged edge
                                float lA0 = pA + wA * f0, lA1 = cI == nc - 1 ? pO + pRag : pA + wA * f1;
                                float lB0 = a + wB * f0, lB1 = cI == nc - 1 ? o + rag : a + wB * f1;
                                Vector3 a0 = pC + pD * lA0 + y1, a1 = pC + pD * lA1 + y1, b0 = c + D * lB0 + y1, b1 = c + D * lB1 + y1;
                                int v0 = A.col.Count;
                                Quad(A, a0, a1, b1, b0, up, TracksideArt.RunOff);
                                A.col[v0] *= Tone(a0); A.col[v0 + 1] *= Tone(a1); A.col[v0 + 2] *= Tone(b1); A.col[v0 + 3] *= Tone(b0);
                            }
                            Quad(A, pOut - pD * 0.35f + y2, qo - D * 0.35f + y2, qo - D * 0.05f + y2, pOut - pD * 0.05f + y2, up, TracksideArt.Sw(TracksideArt.LineWhite));
                            // soft edge into the grass: worn soil over the boundary (u = 0 on the asphalt, 1 in the grass)
                            if (decals)
                                Decal(G, pC + pD * (pO + pRag - 0.55f), pC + pD * (pO + pRag + 0.75f), c + D * (o + rag - 0.55f), c + D * (o + rag + 0.75f), 0.045f,
                                      (i - st) * ds / 5f, i * ds / 5f, TracksideArt.GrimeCol(TracksideArt.GrimeDirt));
                            // advertisers' names painted on the run-off, every ~44 m where it is 5 m+ wide, as at the real
                            // circuit: 12 m x 3 m, reading from the track (bottom towards the road), faded paint
                            if (o - a > 5.2f && ((i - i0) / st) % 11 == 5)
                            {
                                int k2 = W(k + Mathf.RoundToInt(12f / ds)); var p2 = t.pts[k2];
                                Vector3 D2 = Nrm(p2) * sg, c2 = P(p2);
                                float a2 = hw + (sg > 0 ? t.kerbL[k2] : t.kerbR[k2]) + 2f, o2 = Off(k2, sg) - 1.2f;
                                if (o2 - a2 > 5.2f && run[k2] != SurfaceType.Gravel)
                                {
                                    Vector3 ya = up * 0.035f;
                                    float n0 = a + 1.2f, n1 = a2 + 1.2f;
                                    Vector3 sNear = c + D * n0 + ya, sFar = c + D * (n0 + 3f) + ya, eNear = c2 + D2 * n1 + ya, eFar = c2 + D2 * (n1 + 3f) + ya;
                                    var adR = TracksideArt.Ad(BoldAds[(zn * 3 + (i - i0) / (st * 11) + (sg > 0 ? 0 : 5)) % BoldAds.Length]);
                                    int v0 = A.col.Count;
                                    if (sg > 0) Quad(A, sNear, eNear, eFar, sFar, up, adR); // left side: reads along the lap
                                    else Quad(A, eNear, sNear, sFar, eFar, up, adR);        // right side: reads against it
                                    for (int qq = 0; qq < 4; qq++) A.col[v0 + qq] *= 0.72f;   // paint on asphalt, sun-faded
                                }
                            }
                        }
                        have = ok;
                        if (ok) { pOut = qo; pD = D; pC = c; pA = a; pO = o; pRag = rag; }
                    }
                }
        }

        // ---------------------------------------------------------------- real run-offs (Runoffs.cs: Texas, Austria)
        // each mapped zone of paved run-off, from the 2 m strip behind the kerb out to 1.2 m before the barrier line, in
        // the atlas mesh (no extra draw call), all at load time. Across the run-off, columns of ~2 m or less (the vertex-
        // baked light resolves shade across it): a white line along the strip, then (Stripes / Stars) bands of blue,
        // white, red, white as solid paint swatches, and the rest the run-off aggregate tile, light grey (Plain, the
        // painted kinds) or dark (Dark: newer tarmac, sponsor names painted on it where it is wide), or (RedWhite) red
        // and white paint blocks, one 4 m step each. Gravel zones are WorldBuilder's gravel traps. Stars: big five-
        // pointed stars painted over the bands every ~26 m. The outer edge tapers in over the zone's first and last
        // 14 m and is ragged (+-0.25 m) with a soft dirt decal into the grass, as at Monza. Same surface as the tyres
        // feel (runL / runR = Runoffs' zones, Track.SurfaceAt).
        var realRuns = t.def != null && t.runL != null ? Runoffs.Of(t.def.id) : null;
        if (realRuns != null)
        {
            int st = Mathf.Max(1, Mathf.RoundToInt(4f / ds));
            float Tone(Vector3 q) => 0.93f + 0.1f * Mathf.PerlinNoise(q.x * 0.055f + 31.7f, q.z * 0.055f + 7.9f);
            // lateral bands from the strip's outer edge (m): white line, grey gap, blue, white, red, white
            float[] bandAt = { 0f, 0.18f, 0.4f, 1.9f, 2.2f, 3.7f, 4.0f };
            Vector4[] bandSw = { TracksideArt.Sw(TracksideArt.LineWhite), TracksideArt.RunOff, TracksideArt.Sw(TracksideArt.PaintBlue),
                                 TracksideArt.Sw(TracksideArt.PaintWhite), TracksideArt.Sw(TracksideArt.PaintRed), TracksideArt.Sw(TracksideArt.PaintWhite) };
            var cuts = new List<float>(12); var cutSw = new List<Vector4>(12);
            for (int zn = 0; zn < realRuns.Length; zn++)
            {
                var z = realRuns[zn]; int sg = z.side;
                if (z.surface != SurfaceType.RunoffAsphalt) continue; // (gravel: WorldBuilder's gravel traps)
                var run = sg > 0 ? t.runL : t.runR;
                bool painted = z.paint == RunoffPaint.Stripes || z.paint == RunoffPaint.Stars, dark = z.paint == RunoffPaint.Dark;
                bool redWhite = z.paint == RunoffPaint.RedWhite; // (blocks ~4 m long across the whole run-off, red / white in turn)
                float shade = dark ? 0.74f : 1.17f; // dark new tarmac / the light grey of the older run-offs
                int i0 = Mathf.RoundToInt((float)z.s0 / ds), i1 = Mathf.RoundToInt((float)z.s1 / ds);
                float zLen = (i1 - i0) * ds;
                bool have = false; Vector3 pOut = Vector3.zero, pD = Vector3.zero, pC = Vector3.zero; float pA = 0f, pO = 0f, pRag = 0f;
                for (int i = i0; i <= i1; i += st)
                {
                    int k = W(i); var p = t.pts[k]; Vector3 D = Nrm(p) * sg, c = P(p), up = Vector3.up;
                    float a = hw + (sg > 0 ? t.kerbL[k] : t.kerbR[k]) + 2f, o = Off(k, sg) - 1.2f;
                    // taper in and out over 14 m at the zone's ends (no square-cut slab)
                    float e = Mathf.Min((i - i0) * ds, (i1 - i) * ds) / 14f, tp = e >= 1f ? 1f : e * e * (3f - 2f * e);
                    o = a + (o - a) * Mathf.Max(tp, 0.12f);
                    Vector3 qo = c + D * o;
                    bool ok = run[k] == z.surface && o - a > 0.5f && !InPit(k, sg) && grid.MinDist(qo) >= o - 0.6f && !Waterfront.InWater(qo.x, qo.z);
                    if (ok && have && Vector3.Dot(qo - pOut, Tan(p)) < 0.3f * st * ds) ok = false; // folds back inside a bend
                    float rag = 0.25f * tp * (Mathf.PerlinNoise(i * ds * 0.11f, zn * 3.1f + sg * 1.7f) * 2f - 1f);
                    if (ok && have)
                    {
                        SetChunk(k);
                        Vector3 y1 = up * 0.032f;
                        float wA = pO - pA, wB = o - a, wMin = Mathf.Min(wA, wB);
                        // the column edges (fractions of the width would bend the bands; they keep their metres from the
                        // strip, and stop where the narrower end runs out)
                        cuts.Clear(); cutSw.Clear();
                        for (int b = 0; b < bandSw.Length && (painted || b < 2); b++)
                        {
                            if (bandAt[b + 1] > wMin - 0.3f) break; // (a band only where it fits whole, 0.3 m to spare)
                            cuts.Add(bandAt[b]); cutSw.Add(bandSw[b]);
                        }
                        float from = bandAt[cuts.Count];
                        int nRest = Mathf.Max(1, Mathf.CeilToInt((Mathf.Max(wA, wB) - from) / 2f));
                        int nc = cuts.Count + nRest;
                        for (int cI = 0; cI < nc; cI++)
                        {
                            float lA0, lA1, lB0, lB1; Vector4 sw;
                            if (cI < cuts.Count)
                            {
                                lA0 = pA + cuts[cI]; lB0 = a + cuts[cI];
                                float nx = cI + 1 < cuts.Count ? cuts[cI + 1] : from;
                                lA1 = pA + nx; lB1 = a + nx; sw = cutSw[cI];
                            }
                            else
                            {   // the rest: grey tarmac columns, the last one carries the ragged edge
                                int r = cI - cuts.Count; float f0 = r / (float)nRest, f1 = (r + 1) / (float)nRest;
                                lA0 = pA + from + (wA - from) * f0; lA1 = cI == nc - 1 ? pO + pRag : pA + from + (wA - from) * f1;
                                lB0 = a + from + (wB - from) * f0; lB1 = cI == nc - 1 ? o + rag : a + from + (wB - from) * f1;
                                sw = redWhite ? TracksideArt.Sw(((i - i0) / st) % 2 == 0 ? TracksideArt.PaintRed : TracksideArt.PaintWhite) : TracksideArt.RunOff;
                            }
                            Vector3 a0 = pC + pD * lA0 + y1, a1 = pC + pD * lA1 + y1, b0 = c + D * lB0 + y1, b1 = c + D * lB1 + y1;
                            int v0 = A.col.Count;
                            Quad(A, a0, a1, b1, b0, up, sw);
                            bool tar = sw == TracksideArt.RunOff;
                            float sh = tar ? shade : sw == TracksideArt.Sw(TracksideArt.PaintWhite) ? 0.84f : 0.9f; // (paint: a little sun-faded)
                            A.col[v0] *= sh * Tone(a0); A.col[v0 + 1] *= sh * Tone(a1); A.col[v0 + 2] *= sh * Tone(b1); A.col[v0 + 3] *= sh * Tone(b0);
                        }
                        if (decals)
                            Decal(G, pC + pD * (pO + pRag - 0.55f), pC + pD * (pO + pRag + 0.75f), c + D * (o + rag - 0.55f), c + D * (o + rag + 0.75f), 0.045f,
                                  (i - st) * ds / 5f, i * ds / 5f, TracksideArt.GrimeCol(TracksideArt.GrimeDirt));
                        // stars painted over the bands, every ~26 m where the run-off is 3.6 m+ wide
                        int every = Mathf.Max(1, Mathf.RoundToInt(26f / (st * ds)));
                        if (z.paint == RunoffPaint.Stars && ((i - i0) / st) % every == every / 2 && wMin > 3.6f)
                        {
                            float rad = Mathf.Min(2.4f, (wMin - 0.4f) * 0.5f), mid = a + 0.4f + (wB - 0.4f) * 0.5f;
                            Vector3 sc = c + D * mid + up * 0.04f, T = Tan(p);
                            int cnt = (i - i0) / (st * every);
                            var ssw = TracksideArt.Sw(cnt % 3 == 1 ? TracksideArt.PaintRed : cnt % 3 == 2 ? TracksideArt.PaintBlue : TracksideArt.PaintWhite);
                            float rot = (zn * 1.7f + cnt * 2.3f) % 6.2832f;
                            Vector3 prev = Vector3.zero;
                            for (int pt = 0; pt <= 10; pt++)
                            {
                                float ang = rot + pt * Mathf.PI / 5f, rr = (pt & 1) == 0 ? rad : rad * 0.4f;
                                Vector3 q = sc + T * (Mathf.Cos(ang) * rr) + D * (Mathf.Sin(ang) * rr);
                                if (pt > 0)
                                {
                                    int v0 = A.col.Count;
                                    Tri(A, sc, prev, q, up, ssw);
                                    for (int qq = 0; qq < 3; qq++) A.col[v0 + qq] *= 0.9f;
                                }
                                prev = q;
                            }
                        }
                        // sponsor names on the dark run-offs, every ~44 m where it is 5 m+ wide: 12 m x 3 m, reading
                        // from the track, faded paint (as at Monza)
                        if (dark && o - a > 5.2f && ((i - i0) / st) % 11 == 5)
                        {
                            int k2 = W(k + Mathf.RoundToInt(12f / ds)); var p2 = t.pts[k2];
                            Vector3 D2 = Nrm(p2) * sg, c2 = P(p2);
                            float a2 = hw + (sg > 0 ? t.kerbL[k2] : t.kerbR[k2]) + 2f, o2 = Off(k2, sg) - 1.2f;
                            if (o2 - a2 > 5.2f && run[k2] == z.surface && (i1 - i) * ds > 26f)
                            {
                                Vector3 ya = up * 0.035f;
                                float n0 = a + 1.2f, n1 = a2 + 1.2f;
                                Vector3 sNear = c + D * n0 + ya, sFar = c + D * (n0 + 3f) + ya, eNear = c2 + D2 * n1 + ya, eFar = c2 + D2 * (n1 + 3f) + ya;
                                var adR = TracksideArt.Ad(BoldAds[(zn * 3 + (i - i0) / (st * 11) + (sg > 0 ? 0 : 5)) % BoldAds.Length]);
                                int v0 = A.col.Count;
                                if (sg > 0) Quad(A, sNear, eNear, eFar, sFar, up, adR);
                                else Quad(A, eNear, sNear, sFar, eFar, up, adR);
                                for (int qq = 0; qq < 4; qq++) A.col[v0 + qq] *= 0.72f;
                            }
                        }
                    }
                    have = ok;
                    if (ok) { pOut = qo; pD = D; pC = c; pA = a; pO = o; pRag = rag; }
                }
            }
        }

        // ---------------------------------------------------------------- emit one mesh per material per chunk
        var parent = new GameObject("Trackside").transform;
        parent.SetParent(root, false);
        Late = new GameObject("TracksideLate");
        var atlasMat = WorldBuilder.Mat(Color.white, TracksideArt.Atlas(t.def == null || t.def.id == "monza"), 0.1f); glassMat = atlasMat;
        crowdMat = WorldBuilder.Mat(Color.white, TracksideArt.Crowd(), 0.1f);
        Emit(parent, "Trackside", atlasL, atlasMat, null);
        Emit(parent, "Crowd", crowdL, crowdMat, null);
        Emit(parent, "Posts", postL, atlasMat, postRs); // thin posts: hidden beyond ~85 m (TracksideLod)
        if (pitMB != null && pitMB.tri.Count > 0)
        {
            // the pit road: baked like the track on a plain material first; WorldBuilder hands it to RoadPit.shader after
            // the bake and RoadShadow splits its light as the road's (both read uv0, the track's coordinates)
            var mesh = new Mesh { name = "Trackside_PitRoad" };
            mesh.SetVertices(pitMB.v); mesh.SetUVs(0, pitMB.uv); mesh.SetUVs(2, pitMB.uv2); mesh.SetUVs(3, pitMB.uv3); mesh.SetUVs(4, pitMB.uv4);
            mesh.SetTriangles(pitMB.tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("PitRoad");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = WorldBuilder.Mat(new Color(0.42f, 0.42f, 0.43f), null, 0.15f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            PitRoadR = r;
        }
        pitMB = null;
        if (fences)
        {
            fenceMat = WorldBuilder.Mat(Color.white, TracksideArt.Fence(), 0.1f);
            Emit(Late.transform, "Fence", fenceL, fenceMat, fenceRs);
            optional.AddRange(fenceRs);
        }
        if (fences && fansL.parts.Count > 0)
        {
            // the fan zones' standing crowd: cut out like the fences (BakedCutout after the bake, no veil), not in the
            // bake's shadow map, hidden with the optional layers (Low)
            fansMat = WorldBuilder.Mat(Color.white, TracksideArt.CrowdStanding(), 0.1f);
            Emit(Late.transform, "Fans", fansL, fansMat, fansRs);
            optional.AddRange(fansRs);
        }
        if (decals)
        {
            var gm = new Material(Resources.Load<Material>("Shadow")) { mainTexture = TracksideArt.Grime() };
            Emit(Late.transform, "Grime", grimeL, gm, optional);
        }
        atlasL = crowdL = fenceL = grimeL = postL = fansL = null; A = C = F = G = Pm = S = null;
    }

    static void Emit(Transform parent, string name, Layer layer, Material mat, List<Renderer> collect)
    {
        foreach (var kv in layer.parts)
        {
            var mb = kv.Value;
            if (mb.tri.Count == 0) continue;
            var mesh = new Mesh { name = "Trackside_" + name + "_" + kv.Key };
            if (mb.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(mb.v);
            mesh.SetUVs(0, mb.uv);
            if (mb.u1.Count == mb.v.Count) mesh.SetUVs(1, mb.u1);
            mesh.SetTriangles(mb.tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name + "_" + kv.Key);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            BakeTint.Add(mesh, mb.col.ToArray());
            if (collect != null) collect.Add(r);
        }
    }

    // after LightBake.Apply: fences get the alpha-tested baked shader; the optional layers follow the graphics level
    public static void AfterBake(GameObject root)
    {
        if (fenceMat != null)
        {
            var sh = Resources.Load<Shader>("BakedCutout");
            if (LightBake.Active && sh != null && sh.isSupported)
            {
                fenceMat.shader = sh;
                fenceMat.SetFloat("_Cutoff", 0.5f);
                fenceMat.SetFloat("_Veil", 1f); fenceMat.SetFloat("_Mean", 0.28f); // (0.45 read as a grey wall far away; real chain-link covers ~15-30 %) // far away the mesh thins to a veil (MSAA coverage) instead of a solid sheet
                fenceMat.renderQueue = 2450;
            }
            else
            {
                // an opaque grey sheet would be worse than no fence
                foreach (var r in fenceRs) if (r != null) { r.enabled = false; optional.Remove(r); }
            }
        }
        if (fansMat != null)
        {
            var sh = Resources.Load<Shader>("BakedCutout");
            if (LightBake.Active && sh != null && sh.isSupported)
            {
                fansMat.shader = sh;
                fansMat.SetFloat("_Cutoff", 0.5f); fansMat.SetFloat("_Veil", 0f);
                fansMat.renderQueue = 2450;
            }
            else foreach (var r in fansRs) if (r != null) { r.enabled = false; optional.Remove(r); } // (opaque cards would be walls)
        }
        // the crowd on the baked shader: seat-block colours and the people's shimmer (Baked.shader F2_CROWD)
        if (crowdMat != null && crowdMat.shader != null && crowdMat.shader.name == "F2/Baked") crowdMat.EnableKeyword("F2_CROWD");
        crowdMat = null;
        // glass reflections (Baked.shader F2_GLASS) once the atlas material is on the baked shader; TracksideLod switches them
        TracksideLod.Glass = glassMat != null && glassMat.shader != null && glassMat.shader.name == "F2/Baked" && WorldBuilder.Gfx >= 2 ? glassMat : null;
        if ((optional.Count > 0 || postRs.Count > 0) && root != null) TracksideLod.Attach(root, optional.ToArray(), postRs.ToArray());
        glassMat = null; fenceMat = null; fansMat = null; fenceRs.Clear(); fansRs.Clear(); optional.Clear(); postRs.Clear();
    }
}
