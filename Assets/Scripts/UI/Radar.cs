// Radar.cs — the HUD maps: the proximity radar (Adi, Dec 24, like Forza Horizon 6 / RaceRoom: in the middle of the screen
// over the back of your car, there only while a car is near) and the full-circuit map (no backdrop: the whole track as a
// light line with a thin dark outline, the pit lane faint, the start line red, the cars as dots: you red, the rivals blue,
// the leader ringed white). Setting "Map": Radar + full map (default; the full map top right under the race card) / Radar /
// Full map / Off.
// The radar:
//  * nothing at all (one distance per rival) until a rival is within RdShow m, bumper to bumper; it fades in as he closes
//    up. Not on the grid, before the start or on the formation lap
//  * a faint round glass; you a white car shape in the middle, nose up; every near rival a car shape at its real place and
//    angle relative to you (the same in-between moment the cars are drawn at: GameManager.Update), to scale
//  * a soft wedge from you towards each near rival: amber as he closes up, red once he is about to touch
// Drawn in OnGUI (Repaint only) with immediate GL triangles (RaceHud.cs: GlBegin / GlEnd); nothing is allocated per
// frame: no strings, no arrays, no objects. PlayerPrefs "hudMapMode2" (MapMode).
// The full map: the track is drawn once per circuit and screen size into a texture of the map's own pixel size (signed
// distances per segment, built in a few ms), then one DrawTexture plus ~20 GL discs per frame.
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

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
    const float RdRange = 16f;     // m from the player (the panel's centre) to its rim
    const float RdCarLen = 5.6f, RdCarWid = 2f; // m, a car
    const float RdShow = 10f, RdFull = 7f;      // m between the two cars' sides / bumpers: first seen, fully shown
    static Texture2D radarBg;
    float rdCx, rdCy, rdRim, rdGuiA;
    static readonly float[] rdX = new float[8], rdY = new float[8];
    static readonly Color RdBlue = new Color(0.16f, 0.52f, 1f, 1f), RdMe = new Color(0.93f, 0.12f, 0.14f, 1f), RdMeEdge = new Color(1f, 1f, 1f, 0.95f);
    // red and amber as linear values: GL colours are not converted (the game renders linear), HudRed came out pink
    static readonly Color RdHot = new Color(1f, 0.03f, 0.02f, 1f), RdNear = new Color(1f, 0.39f, 0.012f, 1f);
    static readonly Color RdOutline = new Color(0.02f, 0.025f, 0.035f, 0.8f);

    // the right-hand slot: square, right-aligned under the race card, ends above the gas pedal (the full map's place)
    Rect RightSlotRect()
    {
        float top = cardRect.yMax + S(6);
        float d = Mathf.Min(S(92), GasRect.y - S(6) - top);
        return new Rect(Mathf.Round(hudR - d), Mathf.Round(top), Mathf.Round(d), Mathf.Round(d));
    }
    // the radar: centred, between BACK ON TRACK and the dash (over the back of the car from behind)
    Rect RadarRect() => Lay(LayRadar, RadarRect0()); // moved / sized by the player's layout (HudEditor.cs)
    Rect RadarRect0()
    {
        float bottom = DashRect0.y - S(4), d = Mathf.Min(S(98), Mathf.Max(S(70), bottom - (Screen.height * 0.5f + S(33))));
        return new Rect(Mathf.Round(Screen.width * 0.5f - d * 0.5f), Mathf.Round(bottom - d), Mathf.Round(d), Mathf.Round(d));
    }

    // rival i as he is drawn this frame, from the player's seat: m to the right, m ahead, his heading against the player's.
    // Returns the clear distance between the two cars (m; 0 = touching), RdShow when he does not count
    float RdRival(int i, double al, float mx, float my, float fx, float fy, out float side, out float along, out double back)
    {
        var d = rivals[i]; var c = d.car; side = along = 0f; back = 0;
        if (d.InPit && pRun == null) return RdShow; // in the pit lane while the player is out on track: not beside him
        float qx = (float)c.x - mx, qy = (float)c.y - my;
        if (qx * qx + qy * qy > 1600f) return RdShow; // (40 m: most of the field ends here)
        back = (1 - al) * H - RivalBehind(i); double cch = System.Math.Cos(c.heading), csh = System.Math.Sin(c.heading);
        float dx = (float)(c.x - (c.vx * cch - c.vy * csh) * back) - mx, dy = (float)(c.y - (c.vx * csh + c.vy * cch) * back) - my;
        side = dx * fy - dy * fx; along = dx * fx + dy * fy;
        float gs = Mathf.Max(0f, Mathf.Abs(side) - RdCarWid), ga = Mathf.Max(0f, Mathf.Abs(along) - RdCarLen);
        return Mathf.Min(RdShow, Mathf.Sqrt(gs * gs + ga * ga));
    }

    void DrawRadar()
    {
        if (playground || track == null || car == null) return;
        if (Event.current.type != EventType.Repaint) return;
        if (!hudEdit && shotSide == 0f && (form != null || (GridStart && raceTime < Countdown))) return; // the grid is full of near cars: from the start on

        // the player's car where it is drawn this frame (GameManager.Update: between the last two physics steps)
        double al = acc / H, dh = System.Math.Atan2(System.Math.Sin(car.heading - ph), System.Math.Cos(car.heading - ph));
        float mx = (float)(px + (car.x - px) * al), my = (float)(py + (car.y - py) * al), mh = (float)(ph + dh * al);
        float fx = Mathf.Cos(mh), fy = Mathf.Sin(mh), near = RdShow;
        for (int i = 0; i < rivals.Count; i++) near = Mathf.Min(near, RdRival(i, al, mx, my, fx, fy, out _, out _, out _));
        float show = hudEdit ? 1f : Mathf.Clamp01((RdShow - near) / (RdShow - RdFull)); // Customize HUD shows it always
        if (show <= 0.01f) return;

        var r = RadarRect();
        RadarInit();
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * show); rdGuiA = GUI.color.a;
        GUI.DrawTexture(r, radarBg);
        GUI.color = oc;
        rdCx = r.center.x; rdCy = r.center.y; rdRim = r.width * 0.5f - S(1.5f);
        float k = rdRim / RdRange, hl = RdCarLen * 0.5f * k, hw = RdCarWid * 0.5f * k, e = Mathf.Max(1f, S(0.9f)); // px per metre
        if (!GlBegin(r)) return;
        for (int pass = 0; pass < 2; pass++) // the wedges, then the cars over them
            for (int i = 0; i < rivals.Count; i++)
            {
                float gap = RdRival(i, al, mx, my, fx, fy, out float side, out float along, out double back);
                if (gap >= RdShow) continue;
                float a = Mathf.Clamp01((RdShow - gap) / (RdShow - RdFull)), heat = 1f - Mathf.Clamp01((gap - 1f) / 5f); // 1 = within a metre
                Color hot = Color.Lerp(RdNear, RdHot, heat);
                if (pass == 0) { RdWedge(Mathf.Atan2(-along, side), hot, a * (0.45f + 0.45f * heat)); continue; }
                float sx = rdCx + side * k, sy = rdCy - along * k, dist = Mathf.Sqrt(side * side + along * along) * k;
                a *= Mathf.Clamp01((rdRim - dist) / (hl * 0.9f)); // gone before it reaches the rim
                if (a <= 0.01f) continue;
                float rel = (float)(rivals[i].car.heading - rivals[i].car.r * back) - mh, ux = -Mathf.Sin(rel), uy = -Mathf.Cos(rel);
                RdCar(sx, sy, ux, uy, hl + e, hw + e, RdOutline, a);
                RdCar(sx, sy, ux, uy, hl, hw, hot, a);
            }
        RdCar(rdCx, rdCy, 0f, -1f, hl + e, hw + e, RdOutline, 1f); // the player: white
        RdCar(rdCx, rdCy, 0f, -1f, hl, hw, RdMeEdge, 1f);
        GlEnd();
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
    static void RdPt(int i, float x, float y, float ux, float uy, float vx, float vy, float along, float side)
    {
        rdX[i] = x + ux * along + vx * side; rdY[i] = y + uy * along + vy * side;
    }
    // a soft wedge from the player to the rim, centred on angle ang (radians, screen: 0 = right, y down), strongest at the rim
    void RdWedge(float ang, Color c, float a)
    {
        const int K = 10; const float Span = 0.5f; // +-29 deg
        a *= rdGuiA; Color z = c; z.a = 0f;
        float x0 = 0f, y0 = 0f, w0 = 0f;
        for (int s = 0; s <= K; s++)
        {
            float t = (float)s / K, an = ang - Span + 2f * Span * t, x1 = rdCx + Mathf.Cos(an) * rdRim, y1 = rdCy + Mathf.Sin(an) * rdRim, w1 = Mathf.Sin(Mathf.PI * t);
            if (s > 0)
            {
                GL.Color(z); GL.Vertex3(rdCx, rdCy, 0f);
                c.a = a * w0; GL.Color(c); GL.Vertex3(x0, y0, 0f);
                c.a = a * w1; GL.Color(c); GL.Vertex3(x1, y1, 0f);
            }
            x0 = x1; y0 = y1; w0 = w1;
        }
    }

    // the panel, drawn once into a texture: a see-through dark glass, a hairline rim and a ring at half range
    static void RadarInit()
    {
        if (radarBg != null) return;
        const int D = 256; const float Px = D * 0.5f; // pixels per unit radius
        radarBg = new Texture2D(D, D, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var px = new Color32[D * D];
        for (int y = 0; y < D; y++) for (int x = 0; x < D; x++)
        {
            float u = (x + 0.5f) / Px - 1f, v = (y + 0.5f) / Px - 1f, r = Mathf.Sqrt(u * u + v * v);
            float inside = Mathf.Clamp01((1f - r) * Px + 0.5f);
            if (inside <= 0f) { px[y * D + x] = new Color32(0, 0, 0, 0); continue; }
            float line = Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(r - 0.5f) * Px / 1.2f) * 0.16f, Mathf.Clamp01(1f - Mathf.Abs(r - 0.98f) * Px / 1.6f) * 0.45f);
            const float glass = 0.6f; // (dark enough to read over a red or white car)
            float a = glass + line * (1f - glass); byte g = (byte)(255 * Mathf.Lerp(0.03f, 1f, line / a));
            px[y * D + x] = new Color32(g, g, g, (byte)(255 * a * inside));
        }
        radarBg.SetPixels32(px); radarBg.Apply(false);
    }

    // ---------------------------------------------------------------- full-circuit map
    static readonly Color FmLine = new Color(0.95f, 0.96f, 0.98f, 0.95f), FmOutline = new Color(0.02f, 0.025f, 0.035f, 0.78f), FmPit = new Color(0.80f, 0.83f, 0.88f, 0.6f);
    Texture2D fmTex; Track fmFor; PitLane fmLane; int fmW, fmH;
    float fmK, fmCx, fmCy;                 // px per metre at the built size, the world centre of the map
    float[] fmD;                           // scratch: distance per pixel (build only)

    // top right under the race card in both modes
    Rect FullMapRect(bool beside)
    {
        var rr = RightSlotRect();
        float w = S(96), h = Mathf.Max(S(60), rr.height);
        return Lay(LayMap, new Rect(Mathf.Round(hudR - w), rr.y, Mathf.Round(w), Mathf.Round(h))); // moved / sized by the player's layout (HudEditor.cs)
    }

    float towerBottom; // RaceHud.cs DrawTower: where the tower ended last frame (0: none); the editor's frame (HudEditor.cs)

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
