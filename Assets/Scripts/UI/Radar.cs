// Radar.cs — the HUD maps: the proximity radar (Gran Turismo style; on the left above the steering controls, its glass
// see-through: Adi, Dec 18) and the full-circuit map (no backdrop: the whole track as a light line with a thin dark outline, the
// pit lane faint, the start line red, the cars as dots: you red, the rivals blue, the leader ringed white). Setting
// "Map": Radar + full map (default; the full map top right under the race card) / Radar / Full map / Off.
// The radar:
//  * a round, translucent panel (one cached texture: dark glass, a hairline rim, faint centre lines); the player's car
//    in the middle (a little below the centre: ~22 m ahead and ~14 m behind are in view), nose up, turned with the car
//  * every rival within range as a small rounded car shape at its real place and angle relative to the player (the same
//    in-between moment the cars are drawn at: GameManager.Update), white; amber as it closes up alongside, red once it
//    overlaps the player's car (within a car length, side by side). Cars fade out before they reach the rim
//  * the road edges round the car (the track map's 4 m points, GameManager.cs BuildMiniMap) and the pit lane, faintly
//  * side-warning arcs on the rim, left / right, while a car is alongside (amber -> red as it overlaps)
// Drawn in OnGUI (Repaint only) with immediate GL triangles (RaceHud.cs: GlBegin / GlEnd); nothing is allocated per
// frame: no strings, no arrays, no objects. PlayerPrefs "hudMapMode2" (MapMode).
// The full map: the track is drawn once per circuit and screen size into a texture of the map's own pixel size (signed
// distances per segment, built in a few ms), then one DrawTexture plus ~20 GL discs per frame.
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    // ---------------------------------------------------------------- the "Map" setting
    // 0 Radar + full map (default), 1 Radar, 2 Full map, 3 Off. Without a saved "hudMapMode2" the older settings decide:
    // "hudMapMode" (0 Radar -> Radar + full map, 1 the old local track map -> Full map, 2 Off -> Off), then the oldest
    // "hudMap" toggle (a map switched off stays off).
    internal const int MapBoth = 0, MapRadar = 1, MapFull = 2, MapOff = 3;
    internal static readonly string[] MapModeNames = { "Radar + full map", "Radar", "Full map", "Off" };
    const string MapModeKey = "hudMapMode2";
    int mapModeCache = -1;
    internal int MapMode
    {
        get
        {
            if (mapModeCache < 0)
            {
                if (PlayerPrefs.HasKey(MapModeKey)) mapModeCache = Mathf.Clamp(PlayerPrefs.GetInt(MapModeKey, MapBoth), 0, MapOff);
                else if (PlayerPrefs.HasKey("hudMapMode")) { int o = PlayerPrefs.GetInt("hudMapMode", 0); mapModeCache = o == 1 ? MapFull : o == 2 ? MapOff : MapBoth; }
                else mapModeCache = PlayerPrefs.GetInt("hudMap", 1) == 1 ? MapBoth : MapOff;
            }
            return mapModeCache;
        }
        set { mapModeCache = Mathf.Clamp(value, 0, MapOff); PlayerPrefs.SetInt(MapModeKey, mapModeCache); }
    }

    // OnGUI (GameManager.cs), after the race HUD
    void DrawMapHud()
    {
        int m = MapMode;
        if (m == MapBoth || m == MapRadar) DrawRadar();
        if (m == MapBoth || m == MapFull) DrawFullMap(m == MapBoth);
    }

    // ---------------------------------------------------------------- radar
    const float RdRange = 18f;     // m from the panel's centre to its rim (GT-like zoom: a car alongside sits clearly beside you)
    const float RdLead = 0.2f;     // the player sits this share of the radius below the centre (22 m ahead, 14 m behind)
    const float RdCarLen = 5.6f;   // m, a car length (alongside = less than this apart along the car)
    static Texture2D radarBg;
    float rdCx, rdCy, rdRim, rdFade, rdGuiA;
    static readonly float[] rdX = new float[8], rdY = new float[8];
    static readonly Color RdBlue = new Color(0.16f, 0.52f, 1f, 1f), RdBlueHot = new Color(0.45f, 0.78f, 1f, 1f);
    static readonly Color RdWhite = new Color(0.94f, 0.95f, 0.97f, 0.95f), RdEdge = new Color(0.9f, 0.92f, 0.96f, 0.8f), RdPit = new Color(0.86f, 0.89f, 0.94f, 0.22f);
    static readonly Color RdOutline = new Color(0.02f, 0.025f, 0.035f, 0.8f), RdMe = new Color(0.93f, 0.12f, 0.14f, 1f), RdMeEdge = new Color(1f, 1f, 1f, 0.95f);

    // the right-hand slot: square, right-aligned under the race card, ends above the gas pedal (the full map's place)
    Rect RightSlotRect()
    {
        float top = cardRect.yMax + S(6);
        float d = Mathf.Min(S(92), GasRect.y - S(6) - top);
        return new Rect(Mathf.Round(hudR - d), Mathf.Round(top), Mathf.Round(d), Mathf.Round(d));
    }
    // the radar (Adi, Dec 18: "on the left side, but slightly above"): left edge, its bottom above the steering
    // controls (arrows / wheel; tilt: the brake), under the race tower (an expanded tower pushes it down, smaller)
    Rect RadarRect() => Lay(LayRadar, RadarRect0()); // moved / sized by the player's layout (HudEditor.cs)
    Rect RadarRect0()
    {
        float bottom = tilt ? BrakeRect.y - S(10) : arrowSteer ? Mathf.Min(ArrowLeft.y, ArrowRight.y) - S(10) : Screen.height - S(16 + PedalLift + 78 + 12);
        float top = Mathf.Max(hudT + S(118), towerBottom + S(8));
        float d = Mathf.Min(S(92), bottom - top);
        return new Rect(Mathf.Round(hudL + S(4)), Mathf.Round(bottom - d), Mathf.Round(d), Mathf.Round(d));
    }
    float towerBottom; // RaceHud.cs DrawTower: where the tower ended last frame (0: none)

    void DrawRadar()
    {
        if (playground || track == null || car == null) return;
        if (Event.current.type != EventType.Repaint) return;
        if (mmFor != track || mmX == null) BuildMiniMap();
        if (mmLane != Trackside.Lane) BuildMmPit();
        var r = RadarRect();
        if (r.width < S(40)) return;
        RadarInit();
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * 0.22f); // see-through (Adi, Dec 18): the road lines and the cars stand out
        GUI.DrawTexture(r, radarBg);
        GUI.color = oc;

        float R = r.width * 0.5f;
        rdCx = r.center.x; rdCy = r.center.y; rdRim = R - S(1.5f); rdFade = rdRim * 0.24f; rdGuiA = GUI.color.a;
        float k = rdRim / RdRange, ox = rdCx, oy = rdCy + RdLead * rdRim; // px per metre; the player's spot

        // the player's car where it is drawn this frame (GameManager.Update: between the last two physics steps)
        double al = acc / H, dh = System.Math.Atan2(System.Math.Sin(car.heading - ph), System.Math.Cos(car.heading - ph));
        float mx = (float)(px + (car.x - px) * al), my = (float)(py + (car.y - py) * al), mh = (float)(ph + dh * al);
        float fx = Mathf.Cos(mh), fy = Mathf.Sin(mh);
        // world offset (dx, dy) -> panel: right of the car = +X, ahead = -Y
        //   X = ox + (dx fy - dy fx) k,  Y = oy - (dx fx + dy fy) k
        float lim = RdRange * (1f + RdLead) + 14f, lim2 = lim * lim;
        if (!GlBegin(r)) return;

        // road edges and the pit lane
        float w = Mathf.Max(1f, S(0.9f));
        for (int i = 0; i < mmN; i++)
        {
            int j = i + 1 == mmN ? 0 : i + 1;
            float ix = mmX[i] - mx, iy = mmY[i] - my; if (ix * ix + iy * iy > lim2) continue;
            float jx = mmX[j] - mx, jy = mmY[j] - my; if (jx * jx + jy * jy > lim2) continue;
            for (int s = -1; s <= 1; s += 2)
            {
                float hi = mmHw[i] * s, hj = mmHw[j] * s;
                float ax = ix + mmNx[i] * hi, ay = iy + mmNy[i] * hi, bx = jx + mmNx[j] * hj, by = jy + mmNy[j] * hj;
                RdSeg(ox + (ax * fy - ay * fx) * k, oy - (ax * fx + ay * fy) * k, ox + (bx * fy - by * fx) * k, oy - (bx * fx + by * fy) * k, w, RdEdge);
            }
        }
        for (int i = 0; pRun != null && i + 1 < mmPitN; i++) // the pit lane only while he is in it (Adi: cleaner)
        {
            float ax = mmPitX[i] - mx, ay = mmPitY[i] - my; if (ax * ax + ay * ay > lim2) continue;
            float bx = mmPitX[i + 1] - mx, by = mmPitY[i + 1] - my; if (bx * bx + by * by > lim2) continue;
            RdSeg(ox + (ax * fy - ay * fx) * k, oy - (ax * fx + ay * fy) * k, ox + (bx * fy - by * fx) * k, oy - (bx * fx + by * fy) * k, w, RdPit);
        }

        // rivals: at the same in-between moment as their models (GameManager.Update), a little larger than to scale
        // arrows (Adi, Nov 24): red = you, blue = the others; sharp-edged, a little larger than to scale
        float hl = Mathf.Max(S(4.6f), 2.6f * k), hw = Mathf.Max(S(2.4f), 1.15f * k); // to scale across: a car 3 m beside you sits clear of your arrow
        float leftHeat = 0f, rightHeat = 0f;
        for (int i = 0; i < rivals.Count; i++)
        {
            var d = rivals[i];
            if (d.InPit && pRun == null) continue; // in the pit lane while the player is out on track: not beside him
            var c = d.car;
            double back = (1 - al) * H - RivalBehind(i), cch = System.Math.Cos(c.heading), csh = System.Math.Sin(c.heading);
            float dx = (float)(c.x - (c.vx * cch - c.vy * csh) * back) - mx, dy = (float)(c.y - (c.vx * csh + c.vy * cch) * back) - my;
            if (dx * dx + dy * dy > lim2) continue;
            float side = dx * fy - dy * fx, along = dx * fx + dy * fy;
            // alongside: 1 while the cars overlap (less than a car length apart along the car), down to 0 four metres further
            float lat = Mathf.Abs(side), lon = Mathf.Abs(along);
            float heat = lat < 5.5f ? 1f - Mathf.Clamp01((lon - RdCarLen) / 4f) : 0f;
            if (heat > 0f && lat < 4.5f) { if (side > 0f) rightHeat = Mathf.Max(rightHeat, heat); else leftHeat = Mathf.Max(leftHeat, heat); }
            float sx = ox + side * k, sy = oy - along * k;
            float ex = sx - rdCx, ey = sy - rdCy;
            float a = Mathf.Clamp01((rdRim - (Mathf.Sqrt(ex * ex + ey * ey) + hl)) / rdFade); // gone before it reaches the rim
            if (a <= 0.01f) continue;
            float rel = (float)(c.heading - c.r * back) - mh; // its heading against the player's
            float ux = -Mathf.Sin(rel), uy = -Mathf.Cos(rel);
            Color col = Color.Lerp(RdBlue, RdBlueHot, heat); // alongside: a brighter blue (the rim arcs warn too)
            RdArrow(sx, sy, ux, uy, hl + S(1.1f), hw + S(1.1f), RdOutline, a);
            RdArrow(sx, sy, ux, uy, hl, hw, col, a);
        }

        // the player: a red arrow with a white edge, nose up
        RdArrow(ox, oy, 0f, -1f, hl + S(1.3f), hw + S(1.3f), RdMeEdge, 1f);
        RdArrow(ox, oy, 0f, -1f, hl, hw, RdMe, 1f);

        // side warnings on the rim (centred level with the player)
        float lvl = Mathf.Asin(RdLead);
        if (rightHeat > 0.01f) RdArc(lvl, rightHeat);
        if (leftHeat > 0.01f) RdArc(Mathf.PI - lvl, leftHeat);
        GlEnd();
    }

    // alpha: 1 inside, down to 0 at the rim
    float RdFadeAt(float x, float y)
    {
        float dx = x - rdCx, dy = y - rdCy;
        return Mathf.Clamp01((rdRim - Mathf.Sqrt(dx * dx + dy * dy)) / rdFade);
    }
    // a line w pixels wide, cut at the rim, fading towards it (one colour per end)
    void RdSeg(float ax, float ay, float bx, float by, float w, Color c)
    {
        float rr = rdRim * rdRim;
        float ux = ax - rdCx, uy = ay - rdCy, vx = bx - rdCx, vy = by - rdCy;
        bool ia = ux * ux + uy * uy < rr, ib = vx * vx + vy * vy < rr;
        if (!ia && !ib) return;
        if (ia != ib)
        {
            if (!ia) // make a the end inside
            {
                float t0 = ax; ax = bx; bx = t0; t0 = ay; ay = by; by = t0;
                t0 = ux; ux = vx; vx = t0; t0 = uy; uy = vy; vy = t0;
            }
            float ddx = vx - ux, ddy = vy - uy, qa = ddx * ddx + ddy * ddy, qb = 2f * (ux * ddx + uy * ddy), qc = ux * ux + uy * uy - rr;
            if (qa < 1e-6f) return;
            float t = (-qb + Mathf.Sqrt(Mathf.Max(0f, qb * qb - 4f * qa * qc))) / (2f * qa);
            bx = ax + (bx - ax) * t; by = ay + (by - ay) * t;
        }
        float dx = bx - ax, dy = by - ay, l = Mathf.Sqrt(dx * dx + dy * dy);
        if (l < 1e-3f) return;
        float nx = -dy / l * w * 0.5f, ny = dx / l * w * 0.5f;
        Color ca = c, cb = c; ca.a *= RdFadeAt(ax, ay) * rdGuiA; cb.a *= RdFadeAt(bx, by) * rdGuiA;
        if (ca.a <= 0.002f && cb.a <= 0.002f) return;
        GL.Color(ca); GL.Vertex3(ax + nx, ay + ny, 0f); GL.Color(cb); GL.Vertex3(bx + nx, by + ny, 0f); GL.Vertex3(bx - nx, by - ny, 0f);
        GL.Color(ca); GL.Vertex3(ax + nx, ay + ny, 0f); GL.Color(cb); GL.Vertex3(bx - nx, by - ny, 0f); GL.Color(ca); GL.Vertex3(ax - nx, ay - ny, 0f);
    }
    // a car: a rounded shape, narrower at the nose. (x, y) its centre, (ux, uy) the unit direction its nose points on
    // screen, hl / hw half length / width in pixels
    void RdCar(float x, float y, float ux, float uy, float hl, float hw, Color c, float a)
    {
        float vx = -uy, vy = ux; // to the car's right on screen
        float cf = hl * 0.38f, cr = hw * 0.45f, nose = hw * 0.48f;
        RdPt(0, x, y, ux, uy, vx, vy, hl, -nose); RdPt(1, x, y, ux, uy, vx, vy, hl, nose);
        RdPt(2, x, y, ux, uy, vx, vy, hl - cf, hw); RdPt(3, x, y, ux, uy, vx, vy, -hl + cr, hw);
        RdPt(4, x, y, ux, uy, vx, vy, -hl, hw - cr); RdPt(5, x, y, ux, uy, vx, vy, -hl, -hw + cr);
        RdPt(6, x, y, ux, uy, vx, vy, -hl + cr, -hw); RdPt(7, x, y, ux, uy, vx, vy, hl - cf, -hw);
        c.a *= a * rdGuiA;
        GL.Color(c);
        for (int i = 1; i + 1 < 8; i++) { GL.Vertex3(rdX[0], rdY[0], 0f); GL.Vertex3(rdX[i], rdY[i], 0f); GL.Vertex3(rdX[i + 1], rdY[i + 1], 0f); }
    }
    // an arrow head: the tip at +hl, the rear corners at (-hl, +-hw), a notch in the back at -0.35 hl. Two triangles,
    // hard edges (no soft fringe)
    void RdArrow(float x, float y, float ux, float uy, float hl, float hw, Color c, float a)
    {
        float vx = -uy, vy = ux;
        RdPt(0, x, y, ux, uy, vx, vy, hl, 0f); RdPt(1, x, y, ux, uy, vx, vy, -hl, hw);
        RdPt(2, x, y, ux, uy, vx, vy, -0.35f * hl, 0f); RdPt(3, x, y, ux, uy, vx, vy, -hl, -hw);
        c.a *= a * rdGuiA;
        GL.Color(c);
        GL.Vertex3(rdX[0], rdY[0], 0f); GL.Vertex3(rdX[1], rdY[1], 0f); GL.Vertex3(rdX[2], rdY[2], 0f);
        GL.Vertex3(rdX[0], rdY[0], 0f); GL.Vertex3(rdX[2], rdY[2], 0f); GL.Vertex3(rdX[3], rdY[3], 0f);
    }
    static void RdPt(int i, float x, float y, float ux, float uy, float vx, float vy, float along, float side)
    {
        rdX[i] = x + ux * along + vx * side; rdY[i] = y + uy * along + vy * side;
    }
    // a warning arc on the rim centred at angle ang (radians, screen: 0 = right, y down), soft ends and a glow inwards
    void RdArc(float ang, float heat)
    {
        Color c = Color.Lerp(HudAmber, HudRed, heat);
        float aMain = (0.4f + 0.55f * heat) * rdGuiA, aGlow = 0.28f * heat * rdGuiA;
        float r1 = rdRim + S(0.6f), r0 = rdRim - S(2.6f), rg = r0 - S(5f);
        const int K = 14; const float Span = 0.62f; // +-35 deg
        for (int s = 0; s < K; s++)
        {
            float t0 = (float)s / K, t1 = (float)(s + 1) / K;
            float a0 = ang - Span + 2f * Span * t0, a1 = ang - Span + 2f * Span * t1;
            float w0 = Mathf.Sin(Mathf.PI * t0), w1 = Mathf.Sin(Mathf.PI * t1);
            float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0), c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
            Color m0 = c, m1 = c, g0 = c, g1 = c, z = c; m0.a = aMain * w0; m1.a = aMain * w1; g0.a = aGlow * w0; g1.a = aGlow * w1; z.a = 0f;
            // the band
            GL.Color(m0); GL.Vertex3(rdCx + c0 * r0, rdCy + s0 * r0, 0f); GL.Vertex3(rdCx + c0 * r1, rdCy + s0 * r1, 0f); GL.Color(m1); GL.Vertex3(rdCx + c1 * r1, rdCy + s1 * r1, 0f);
            GL.Color(m0); GL.Vertex3(rdCx + c0 * r0, rdCy + s0 * r0, 0f); GL.Color(m1); GL.Vertex3(rdCx + c1 * r1, rdCy + s1 * r1, 0f); GL.Vertex3(rdCx + c1 * r0, rdCy + s1 * r0, 0f);
            // the glow, fading inwards
            GL.Color(z); GL.Vertex3(rdCx + c0 * rg, rdCy + s0 * rg, 0f); GL.Color(g0); GL.Vertex3(rdCx + c0 * r0, rdCy + s0 * r0, 0f); GL.Color(g1); GL.Vertex3(rdCx + c1 * r0, rdCy + s1 * r0, 0f);
            GL.Color(z); GL.Vertex3(rdCx + c0 * rg, rdCy + s0 * rg, 0f); GL.Color(g1); GL.Vertex3(rdCx + c1 * r0, rdCy + s1 * r0, 0f); GL.Color(z); GL.Vertex3(rdCx + c1 * rg, rdCy + s1 * rg, 0f);
        }
    }

    // the panel, drawn once into a texture: dark glass (a little darker towards the rim), a hairline rim, a faint ring at
    // half range and faint lines through the player's place (straight ahead, and level with the car)
    static void RadarInit()
    {
        if (radarBg != null) return;
        const int D = 256; const float Px = D * 0.5f; // pixels per unit radius
        radarBg = new Texture2D(D, D, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var px = new Color32[D * D];
        float lvl = -RdLead * 0.97f; // the player's level (v up), the rim being ~0.97 of the panel's radius
        for (int y = 0; y < D; y++) for (int x = 0; x < D; x++)
        {
            float u = (x + 0.5f) / Px - 1f, v = (y + 0.5f) / Px - 1f, r = Mathf.Sqrt(u * u + v * v);
            float inside = Mathf.Clamp01((1f - r) * Px + 0.5f);
            if (inside <= 0f) { px[y * D + x] = new Color32(0, 0, 0, 0); continue; }
            float baseA = 0.80f + 0.12f * r * r; // darker glass: reads over bright scenery
            float inner = Mathf.Clamp01((0.95f - r) * 5f);
            float line = 0f;
            line = Mathf.Max(line, Mathf.Clamp01(1f - Mathf.Abs(u) * Px / 0.9f) * 0.10f * inner);          // straight ahead / behind
            line = Mathf.Max(line, Mathf.Clamp01(1f - Mathf.Abs(v - lvl) * Px / 0.9f) * 0.08f * inner);    // level with the car
            line = Mathf.Max(line, Mathf.Clamp01(1f - Mathf.Abs(r - 0.5f) * Px / 0.9f) * 0.07f);           // half range
            line = Mathf.Max(line, Mathf.Clamp01(1f - Mathf.Abs(r - 0.982f) * Px / 1.1f) * 0.30f);         // rim
            float a = baseA + line * (1f - baseA), wht = line / Mathf.Max(a, 1e-4f);
            float g = Mathf.Lerp(0.025f, 1f, wht);
            px[y * D + x] = new Color32((byte)(255 * Mathf.Lerp(0.02f, 1f, wht)), (byte)(255 * g), (byte)(255 * Mathf.Lerp(0.035f, 1f, wht)), (byte)(255 * Mathf.Clamp01(a * inside)));
        }
        radarBg.SetPixels32(px); radarBg.Apply(false);
    }

    // ---------------------------------------------------------------- full-circuit map
    static readonly Color FmLine = new Color(0.95f, 0.96f, 0.98f, 0.95f), FmOutline = new Color(0.02f, 0.025f, 0.035f, 0.78f), FmPit = new Color(0.80f, 0.83f, 0.88f, 0.6f);
    Texture2D fmTex; Track fmFor; PitLane fmLane; int fmW, fmH;
    float fmK, fmCx, fmCy;                 // px per metre at the built size, the world centre of the map
    float[] fmD;                           // scratch: distance per pixel (build only)

    // top right under the race card in both modes (the radar is on the left)
    Rect FullMapRect(bool beside)
    {
        var rr = RightSlotRect(); // the radar moved left (Dec 18): the full map keeps the right-hand slot in every mode
        float w = S(96), h = Mathf.Max(S(60), rr.height);
        return Lay(LayMap, new Rect(Mathf.Round(hudR - w), rr.y, Mathf.Round(w), Mathf.Round(h))); // moved / sized by the player's layout (HudEditor.cs)
    }

    void DrawFullMap(bool beside)
    {
        if (playground || track == null || car == null) return;
        if (Event.current.type != EventType.Repaint) return;
        if (mmFor != track || mmX == null) BuildMiniMap();
        if (mmLane != Trackside.Lane) BuildMmPit();
        var r = FullMapRect(beside);
        if (r.width < S(30)) return;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        // Customize HUD, while the map is being resized: the old picture stretched (no rebuild per drag step)
        if (hudEdit && heMode >= 2 && heSel == LayMap && fmTex != null && fmFor == track && (fmW != w || fmH != h)) { GUI.DrawTexture(r, fmTex); return; }
        if (fmTex == null || fmFor != track || fmLane != mmLane || fmW != w || fmH != h) BuildFullMap(w, h);
        if (fmTex == null) return;
        GUI.DrawTexture(new Rect(r.x, r.y, w, h), fmTex);

        // the cars: world -> screen (north up, as the texture)
        float ox = r.x + w * 0.5f, oy = r.y + h * 0.5f, k = fmK;
        if (!GlBegin(new Rect(r.x - S(6), r.y - S(6), w + S(12), h + S(12)))) return;
        float rd = Mathf.Max(1.6f, S(2.1f)), edge = Mathf.Max(0.8f, S(0.7f));
        int leader = ordN > 0 ? ord[0] - 1 : -1; // ord: 0 = you, i + 1 = rival i (HudTick)
        for (int i = 0; i < rivals.Count; i++)
        {
            var c = rivals[i].car;
            float sx = ox + ((float)c.x - fmCx) * k, sy = oy - ((float)c.y - fmCy) * k;
            if (i == leader) { GlColor(Color.white); GlDisc(sx, sy, rd + edge + S(0.9f)); }
            GlColor(FmOutline); GlDisc(sx, sy, rd + edge);
            GlColor(RdBlue); GlDisc(sx, sy, rd);
        }
        {
            float sx = ox + ((float)car.x - fmCx) * k, sy = oy - ((float)car.y - fmCy) * k, rm = rd * 1.3f;
            GlColor(RdMeEdge); GlDisc(sx, sy, rm + edge + S(0.3f));
            GlColor(RdMe); GlDisc(sx, sy, rm);
        }
        GlEnd();
    }

    // the track into a w x h texture: dark outline, pit lane, light line, red start line (anti-aliased distances)
    void BuildFullMap(int w, int h)
    {
        fmFor = track; fmLane = mmLane; fmW = w; fmH = h;
        if (mmN < 2) return;
        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
        for (int i = 0; i < mmN; i++) { x0 = Mathf.Min(x0, mmX[i]); x1 = Mathf.Max(x1, mmX[i]); y0 = Mathf.Min(y0, mmY[i]); y1 = Mathf.Max(y1, mmY[i]); }
        for (int i = 0; i < mmPitN; i++) { x0 = Mathf.Min(x0, mmPitX[i]); x1 = Mathf.Max(x1, mmPitX[i]); y0 = Mathf.Min(y0, mmPitY[i]); y1 = Mathf.Max(y1, mmPitY[i]); }
        float core = Mathf.Max(0.9f, S(0.8f)), outl = core + Mathf.Max(1.1f, S(1.0f)), pad = outl + Mathf.Max(3f, S(3.2f)); // half widths (px)
        fmK = Mathf.Min((w - 2 * pad) / Mathf.Max(1f, x1 - x0), (h - 2 * pad) / Mathf.Max(1f, y1 - y0));
        fmCx = (x0 + x1) * 0.5f; fmCy = (y0 + y1) * 0.5f;
        int n = w * h;
        fmD = new float[n * 3];
        for (int i = 0; i < n * 3; i++) fmD[i] = 1e9f;
        // 0: the track, 1: the pit lane, 2: the start line (a short cross bar)
        for (int i = 0; i < mmN; i++) { int j = i + 1 == mmN ? 0 : i + 1; FmSeg(0, mmX[i], mmY[i], mmX[j], mmY[j], outl + 1.5f); }
        for (int i = 0; i + 1 < mmPitN; i++) FmSeg(1, mmPitX[i], mmPitY[i], mmPitX[i + 1], mmPitY[i + 1], outl + 1.5f);
        float bar = (outl + Mathf.Max(1.5f, S(1.6f))) / fmK;
        FmSeg(2, mmX[0] - mmNx[0] * bar, mmY[0] - mmNy[0] * bar, mmX[0] + mmNx[0] * bar, mmY[0] + mmNy[0] * bar, outl + 1.5f);
        var px = new Color32[n];
        float pitCore = core * 0.7f;
        for (int i = 0; i < n; i++)
        {
            float dT = fmD[i], dP = fmD[n + i], dS = fmD[2 * n + i];
            float oT = Mathf.Clamp01(outl + 0.5f - dT), oP = Mathf.Clamp01(outl - 0.4f + 0.5f - dP), oS = Mathf.Clamp01(outl + 0.5f - dS);
            float cT = Mathf.Clamp01(core + 0.5f - dT), cP = Mathf.Clamp01(pitCore + 0.5f - dP), cS = Mathf.Clamp01(core + 0.5f - dS);
            float a = 0f, cr = 0f, cg = 0f, cb = 0f;
            FmOver(ref a, ref cr, ref cg, ref cb, FmOutline, Mathf.Max(oT, Mathf.Max(oP * 0.8f, oS)));
            FmOver(ref a, ref cr, ref cg, ref cb, FmPit, cP);
            FmOver(ref a, ref cr, ref cg, ref cb, FmLine, cT);
            FmOver(ref a, ref cr, ref cg, ref cb, HudAccent, cS);
            px[i] = a <= 0.001f ? new Color32(0, 0, 0, 0) : new Color32((byte)(255 * Mathf.Clamp01(cr / a)), (byte)(255 * Mathf.Clamp01(cg / a)), (byte)(255 * Mathf.Clamp01(cb / a)), (byte)(255 * Mathf.Clamp01(a)));
        }
        if (fmTex == null || fmTex.width != w || fmTex.height != h)
        {
            if (fmTex != null) Destroy(fmTex);
            fmTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        }
        fmTex.SetPixels32(px); fmTex.Apply(false);
        fmD = null; // (the scratch is only needed while building)
    }
    // source-over in premultiplied colour (a = coverage x the colour's alpha)
    static void FmOver(ref float a, ref float r, ref float g, ref float b, Color c, float cov)
    {
        float sa = c.a * cov; if (sa <= 0f) return;
        r = c.r * sa + r * (1f - sa); g = c.g * sa + g * (1f - sa); b = c.b * sa + b * (1f - sa); a = sa + a * (1f - sa);
    }
    // one world segment into distance layer L (texture pixels, row 0 at the bottom: north up), within reach px of it
    void FmSeg(int L, float ax, float ay, float bx, float by, float reach)
    {
        int w = fmW, h = fmH, off = L * w * h;
        float k = fmK, hx = w * 0.5f, hy = h * 0.5f;
        float pax = (ax - fmCx) * k + hx, pay = (ay - fmCy) * k + hy, pbx = (bx - fmCx) * k + hx, pby = (by - fmCy) * k + hy;
        int xa = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pax, pbx) - reach)), xb = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(pax, pbx) + reach));
        int ya = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pay, pby) - reach)), yb = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(pay, pby) + reach));
        float ex = pbx - pax, ey = pby - pay, ll = ex * ex + ey * ey;
        for (int y = ya; y <= yb; y++)
        {
            float py = y + 0.5f;
            for (int x = xa; x <= xb; x++)
            {
                float qx = x + 0.5f - pax, qy = py - pay;
                float t = ll > 1e-6f ? Mathf.Clamp01((qx * ex + qy * ey) / ll) : 0f;
                float dx = qx - ex * t, dy = qy - ey * t, d = Mathf.Sqrt(dx * dx + dy * dy);
                int o = off + y * w + x;
                if (d < fmD[o]) fmD[o] = d;
            }
        }
    }
}
