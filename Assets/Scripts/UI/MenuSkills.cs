// MenuSkills.cs — DRIVING SCHOOL (Adi, Dec 19: "how to stop oversteer, how to stop understeering, how to gain ... this
// slipstream advantage ... everything related to race ... with the visuals ... less text heavy and more visual heavy";
// "also ... how to get a better start").
// Eight short lessons, each a looping top-down film drawn live from a few tables (no video files: nothing is added to
// the download, and nothing runs outside this page). The films follow how the game works:
//  * START: five red lights one a second, a random hold, lights out; launch control lets the clutch in, too much gas
//    with TC off spins the rears; rivals react 0.18-0.35 s late; moving before lights out = +5 s (GameManagerStart.cs)
//  * OVERSTEER / UNDERSTEER: the rear or the front past its grip (the tyre model); the cure the steering assist uses
//  * SLIPSTREAM: within 60 m behind and 2.5 m to the side, up to 30 % less drag (GameManager.UpdateTow, FormulaCar.towDrag)
//  * BRAKING, RACING LINE, KERBS (grass and gravel leave dirt on the tyres: less grip until it wears off), OVERTAKING
//    (Overtake / DRS armed within 1 s of the car ahead at the detection line: AiDriver, RaceHud)
// Each film: a road (SkillPath), the cars' places, inputs and tyre glows per frame (SkillFilm, made once when the
// lesson opens), callouts at set times. Drawn with GL triangles clipped to the stage, then the words with IMGUI.
// Nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeySkills = "skills";
    static readonly string[] SkillNames = { "THE START", "OVERSTEER", "UNDERSTEER", "SLIPSTREAM", "BRAKING", "RACING LINE", "KERBS", "OVERTAKING" };
    static readonly string[] SkillTips =
    {
        "Full gas at lights out spins the rears. Go with about 70% gas, then squeeze to full.",
        "Stab the gas and it spins. Squeeze it on; if the rear steps out, countersteer and lift.",
        "Too fast with the gas on runs wide. Brake earlier; if it pushes, ease off the gas.",
        "Pull out too early and the tow is gone. Stay behind, close in, pull out late.",
        "Brake at 50 and you go straight on. Brake at the 100 board, in a straight line.",
        "The middle of the road is slow. Wide, apex, wide.",
        "Grass has no grip and dirties the tyres. Use the kerb, not the grass.",
        "Over 1 s at the purple line: no OVERTAKE. Get under 1 s, tap it, take the inside.",
    };
    int skillSel = 0; float skillT0; SkillFilm skillFilm; int skillFilmFor = -1;
    static float skillRate = -1f; static int skillShot = -1;

    // ---- the page
    void DrawSkillsPage()
    {
        var f = Masthead(UiKit.NavNone, 58f);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        if (skillRate < 0f)
        {
            skillRate = 1f;
            var q = DebugShots.Query();
            if (q != null) { skillRate = Mathf.Max(0.05f, DebugShots.GetF(q, "skillrate", 1f)); skillShot = DebugShots.GetInt(q, "skill", -1); }
            if (skillShot >= 0) { skillSel = Mathf.Clamp(skillShot, 0, SkillNames.Length - 1); skillFilmFor = -1; }
        }
        if (skillFilmFor != skillSel) { skillFilm = SkillFilm.Make(skillSel); skillFilmFor = skillSel; skillT0 = Time.unscaledTime; }
        float e0 = UiKit.Enter(KeySkills, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);

        // heading
        float y = f.head - U(4);
        float tw0 = UiKit.Width("DRIVING SCHOOL", UiKit.HeavyItalic, 20f);
        UiKit.Text(new Rect(x0, y, tw0 + U(8), U(28)), "DRIVING SCHOOL", UiKit.HeavyItalic, 20f, UiKit.Fg);
        UiKit.Slant(new Rect(x0 + tw0 + U(6), y + U(5), U(6), U(17)), UiKit.Team);

        // the lessons on the left: names only
        float top = y + U(34), bot = f.foot - U(4);
        float lw = Mathf.Min(U(150), W * 0.22f), gap = Mathf.Max(2f, U(4));
        float rh = Mathf.Min(U(32), (bot - top - gap * (SkillNames.Length - 1)) / SkillNames.Length);
        for (int i = 0; i < SkillNames.Length; i++)
        {
            var r = new Rect(x0 + U(2) - i * U(1.2f), top + i * (rh + gap), lw, rh);
            bool on = i == skillSel;
            bool hit = UiKit.Press(r, true, out float pd);
            UiKit.Slant(r, on ? UiKit.Chosen : Color.Lerp(UiKit.Chip, UiKit.ChipHi, pd), UiKit.SkewPanel);
            float sk = UiKit.SlantW(rh, UiKit.SkewPanel);
            if (on) UiKit.Slant(new Rect(r.x + sk * 0.35f, r.y + U(5), U(4), rh - U(10)), UiKit.Team);
            float tx = r.x + sk + U(10), tw = r.width - sk * 2f - U(14);
            UiKit.Text(new Rect(tx, r.y, tw, rh), SkillNames[i], UiKit.HeavyItalic, UiKit.Fit(SkillNames[i], UiKit.HeavyItalic, 10.5f, tw, 7f), on ? UiKit.Fg : UiKit.InkSoft);
            if (hit && !on) skillSel = i;
        }

        // the stage on the right, the tip under it
        float sx = x0 + lw + U(12), sw = x1 - sx, tipH = U(24);
        var stage = new Rect(sx, top, sw, bot - top - tipH - U(4));
        if (UiKit.Press(stage, true, out _)) skillT0 = Time.unscaledTime;   // tap: from the start
        float t = (Time.unscaledTime - skillT0) * skillRate;
        if (skillFilm != null) skillFilm.Draw(stage, t % skillFilm.T, GUI.color.a);
        var tip = new Rect(sx + U(10), stage.yMax + U(4), sw - U(20), tipH);
        UiKit.Text(tip, SkillTips[skillSel], UiKit.Heavy, UiKit.Fit(SkillTips[skillSel], UiKit.Heavy, 10f, tip.width, 7f), UiKit.Fg, TextAnchor.MiddleLeft);
        UiKit.PopAlpha();

        if (UiKit.Link(new Rect(x0, f.actY - U(20), U(96), U(40)), "\u2039  Back", "Home")) Back();
    }

    internal void ShotSkills() { page = Page.Skills; }
    // Home's way in: a slim chip under Daily challenges (two draws: the low-end gate counts Home's draw calls)
    const string SkillsChipText = "DRIVING SCHOOL  \u203a";
    bool SkillsChip(Rect r)
    {
        bool hit = UiKit.Press(r, true, out float pd);
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, pd));
        float sk = UiKit.SlantW(r.height), lx = r.x + sk + U(12), lw = r.width - 2f * sk - U(24);
        UiKit.Text(new Rect(lx, r.y, lw, r.height), SkillsChipText, UiKit.HeavyItalic, UiKit.Fit(SkillsChipText, UiKit.HeavyItalic, 10f, lw, 7f), UiKit.InkSoft);
        return hit;
    }

    // ================================================================ the films
    // a road: straights and arcs, a point every half metre (x, y in metres; heading h in radians; lat + = left)
    sealed class SkillPath
    {
        public readonly float[] x, y, h; public readonly int n; public readonly float width; const float Step = 0.5f;
        public float Len => (n - 1) * Step;
        public SkillPath(float width, params float[] segs)   // pairs: length (m), turn (degrees, + = left)
        {
            this.width = width;
            float total = 0f; for (int i = 0; i < segs.Length; i += 2) total += segs[i];
            int cap = Mathf.CeilToInt(total / Step) + 2;
            x = new float[cap]; y = new float[cap]; h = new float[cap];
            float cx = 0f, cy = 0f, hh = 0f; int k = 0;
            for (int i = 0; i < segs.Length; i += 2)
            {
                int m = Mathf.Max(1, Mathf.RoundToInt(segs[i] / Step)); float dh = segs[i + 1] * Mathf.Deg2Rad / m;
                for (int j = 0; j < m && k < cap - 1; j++)
                {
                    hh += dh * 0.5f; cx += Mathf.Cos(hh) * Step; cy += Mathf.Sin(hh) * Step; hh += dh * 0.5f;
                    k++; x[k] = cx; y[k] = cy; h[k] = hh;
                }
            }
            n = k + 1;
        }
        public void At(float s, float lat, out float px, out float py, out float ph)
        {
            float bx, by;
            if (s <= 0f) { ph = h[0]; bx = x[0] + Mathf.Cos(ph) * s; by = y[0] + Mathf.Sin(ph) * s; }
            else if (s >= Len) { ph = h[n - 1]; float e = s - Len; bx = x[n - 1] + Mathf.Cos(ph) * e; by = y[n - 1] + Mathf.Sin(ph) * e; }
            else
            {
                float f = s / Step; int i = Mathf.Min((int)f, n - 2); float u = f - i;
                ph = Mathf.Lerp(h[i], h[i + 1], u); bx = Mathf.Lerp(x[i], x[i + 1], u); by = Mathf.Lerp(y[i], y[i + 1], u);
            }
            px = bx - Mathf.Sin(ph) * lat; py = by + Mathf.Cos(ph) * lat;
        }
    }

    struct SkillCall { public float t0, t1; public string text; public Color col; public int at; public float dy; }
    // at: 0 the player's car, 1 the other car, 2 the steering read-out, 3 gas, 4 brake, 5 the OVERTAKE button, 6 the top

    sealed class SkillFilm
    {
        public const int Hz = 30;
        public float T; int n;
        public SkillPath road;
        public float[] ax, ay, ah, steer, gas, brake, glowF, glowR, aux, kmh, latA, camH;   // the player (camH: where the camera looks, NaN = the car's heading)
        public float[] bx, by, bh, bBrake; public int rivals;                         // the other car (rivals > 0)
        public float[] gx, gy, gh;                                                     // a ghost (the racing line's middle-line car)
        public float[] rx, ry; public float rDelay;                                    // START: the other grid cars (x, y fixed) launch rDelay late
        public float viewCx, viewCy, viewW; public bool follow, followBoth; public float lookAhead = 0.12f;
        void Follow(float w, float ahead = 0.12f, bool both = false) { follow = true; viewW = w; lookAhead = ahead; followBoth = both; }
        public SkillCall[] calls = new SkillCall[0];
        public int kind;
        // the road's extras
        public float kerbIn0 = -1f, kerbIn1 = -1f, kerbOut0 = -1f, kerbOut1 = -1f, grass0 = -1f, grass1 = -1f, brakeZone0 = -1f, brakeZone1 = -1f, detect = -1f, gridAt = -1f;
        public bool inLeft = true, grassBoth;   // the inside of the turn is on the left (kerbs, grass); grass on both sides
        public float half;   // the MISTAKE before, the FIX after
        public float[] lineS; public float[] lineLat; public Color[] lineCol;   // RACING LINE: the line in its colours
        public float[] pinS; public float[] pinLat; public string[] pinText;    // pins on the road ("APEX")
        public float[] boardS; public string[] boardText;                       // braking boards

        static float Sm(float a, float b, float v) { if (b <= a) return v >= b ? 1f : 0f; float u = Mathf.Clamp01((v - a) / (b - a)); return u * u * (3f - 2f * u); }
        static float Bump(float t, float a, float b, float c, float d) => Sm(a, b, t) * (1f - Sm(c, d, t));

        void Alloc(float secs, bool two)
        {
            T = secs; n = Mathf.CeilToInt(secs * Hz) + 2;
            ax = new float[n]; ay = new float[n]; ah = new float[n]; steer = new float[n]; gas = new float[n]; brake = new float[n];
            glowF = new float[n]; glowR = new float[n]; aux = new float[n]; kmh = new float[n]; latA = new float[n]; camH = new float[n];
            for (int i = 0; i < n; i++) camH[i] = float.NaN;
            if (two) { bx = new float[n]; by = new float[n]; bh = new float[n]; bBrake = new float[n]; rivals = 1; }
        }
        // the player's place from s and lat per frame (heading along the road, plus the lateral move and a yaw)
        void PlaceA(int i, float s, float lat, float yaw, float prevS, float prevLat)
        {
            road.At(s, lat, out float px, out float py, out float ph);
            float ds = Mathf.Max(0.01f, s - prevS);
            ax[i] = px; ay[i] = py; ah[i] = ph + Mathf.Atan2(lat - prevLat, ds) + yaw; latA[i] = lat;
        }
        void PlaceB(int i, float s, float lat, float prevS, float prevLat)
        {
            road.At(s, lat, out float px, out float py, out float ph);
            bx[i] = px; by[i] = py; bh[i] = ph + Mathf.Atan2(lat - prevLat, Mathf.Max(0.01f, s - prevS));
        }
        void Fit(float pad)
        {
            float mnx = 1e9f, mny = 1e9f, mxx = -1e9f, mxy = -1e9f;
            for (int i = 0; i < road.n; i += 4) { mnx = Mathf.Min(mnx, road.x[i]); mxx = Mathf.Max(mxx, road.x[i]); mny = Mathf.Min(mny, road.y[i]); mxy = Mathf.Max(mxy, road.y[i]); }
            viewCx = (mnx + mxx) * 0.5f; viewCy = (mny + mxy) * 0.5f; viewW = Mathf.Max(mxx - mnx + pad, (mxy - mny + pad) / 0.40f);
        }
        SkillCall C(float t0, float t1, string s, Color c, int at, float dy = 0f) => new SkillCall { t0 = t0, t1 = t1, text = s, col = c, at = at, dy = dy };
        float[] sA;

        static readonly Color CGood = new Color(0.24f, 0.80f, 0.54f), CBad = new Color(1f, 0.33f, 0.25f), CAmber = new Color(1f, 0.66f, 0.12f), CCyan = new Color(0f, 0.82f, 1f), CPurple = new Color(0.66f, 0.33f, 0.97f), CWhite = Color.white;

        public static SkillFilm Make(int k)
        {
            var f = new SkillFilm { kind = k };
            switch (k)
            {
                case 0: f.MakeStart(); break;
                case 1: f.MakeOversteer(); break;
                case 2: f.MakeUndersteer(); break;
                case 3: f.MakeSlipstream(); break;
                case 4: f.MakeBraking(); break;
                case 5: f.MakeLine(); break;
                case 6: f.MakeKerbs(); break;
                default: f.MakeOvertake(); break;
            }
            for (int i = 0; i < f.n; i++) { f.kmh[i] = Mathf.Max(0f, f.kmh[i]); if (float.IsNaN(f.camH[i])) f.camH[i] = f.ah[i]; }
            return f;
        }

        static readonly float[] GridS = { 40f, 36f, 32f, 28f, 24f }, GridL = { 3f, -3f, 3f, -3f, 3f };
        // Every film is two halves (Adi, Dec 19: "it should show the mistake and how to avoid it"): 0 .. half the
        // MISTAKE, half .. T the FIX; each half starts the car again (a short dip to dark hides the cut).
        int iH;
        void Halves(float h1, float h2, bool two) { half = h1; Alloc(h1 + h2, two); iH = Mathf.RoundToInt(h1 * Hz); sA = new float[n]; }
        float TimeAtS(float s, bool fix) { int a = fix ? iH : 1, b = fix ? n : iH; for (int i = a; i < b; i++) if (sA[i] >= s) return i / (float)Hz; return b / (float)Hz; }

        // ---- THE START (Real difficulty: no traction control; Car physics lane, Dec 19: full gas at lights out spins the
        //      rears, the car stays straight but crawls away, ~27 m against ~33 m after 3 s; best: ~70-80 % gas, squeezed to
        //      full over about a second). Lights one a second (shown a little quicker), a hold, lights out.
        public float lightsOut, lightStep = 0.55f, lightFirst = 0.5f;
        void MakeStart()
        {
            road = new SkillPath(14f, 220f, 0f);
            const float H = 7.0f;
            Halves(H, 6.6f, false);
            gridAt = 40f; lightsOut = lightFirst + 4f * lightStep + 0.9f;   // (in each half's own time)
            // the grid: two staggered columns, 8 m apart; the player third (left column, second row)
            rx = new float[4]; ry = new float[4]; rDelay = 0.28f;
            var slotS = GridS; var slotL = GridL;
            int ri = 0;
            for (int s = 0; s < 5; s++) { if (s == 2) continue; road.At(slotS[s], slotL[s], out rx[ri], out ry[ri], out _); ri++; }
            for (int ph = 0; ph < 2; ph++)
            {
                bool fix = ph == 1; float off = fix ? H : 0f;
                float v = 0f, sp = slotS[2], prevS = sp - 0.01f, lat = slotL[2], lo = lightsOut + 0.05f;
                for (int i = fix ? iH : 0; i < (fix ? n : iH); i++)
                {
                    float t = i / (float)Hz - off, dt = 1f / Hz;
                    bool go = t >= lo;
                    // the mistake: the rears spin up and the car crawls until they hook up; the fix: it pulls cleanly
                    float a = fix ? 11f * Sm(lo, lo + 0.4f, t) : 4.4f * Sm(lo, lo + 0.6f, t) + 3.6f * Sm(lo + 1.6f, lo + 2.6f, t);
                    if (go) { v += a * dt; sp += v * dt; }
                    sA[i] = sp;
                    float shimmy = fix ? 0f : 0.022f * Mathf.Sin(t * 31f) * Bump(t, lo, lo + 0.25f, lo + 1.5f, lo + 2.3f);   // (it stays straight: a shiver)
                    PlaceA(i, sp, lat, shimmy, prevS, lat); prevS = sp - 0.01f;
                    gas[i] = !go ? (t <= lightFirst ? 0f : fix ? 0.72f : t > lightsOut - 1.3f ? 0.97f : 0.7f) : fix ? Mathf.Lerp(0.72f, 1f, Sm(lo, lo + 1.0f, t)) : 1f;   // (the held revs: the launch dots)
                    brake[i] = go ? 0f : 1f;
                    glowR[i] = fix ? 0.3f * Bump(t, lo, lo + 0.15f, lo + 0.35f, lo + 0.7f) : Bump(t, lo, lo + 0.12f, lo + 1.6f, lo + 2.5f);
                    kmh[i] = v * 3.6f;
                }
            }
            Follow(95f, 0.18f);
            calls = new[]
            {
                C(lightFirst, lightsOut - 1.3f, "HOLD BRAKE  \u00b7  REV UP", CWhite, 0, -1f),
                C(lightsOut - 1.2f, lightsOut, "REVS PAST THE GREEN DOTS", CBad, 7),
                C(lightsOut, lightsOut + 1.4f, "FULL GAS AT ONCE", CAmber, 3),
                C(lightsOut + 0.3f, lightsOut + 2.0f, "WHEELSPIN", CBad, 0, -1f),
                C(lightsOut + 2.1f, H, "SLOW START: PASSED", CBad, 0, -1f),
                C(H + lightFirst, H + lightsOut - 1.3f, "HOLD BRAKE  \u00b7  REV UP", CWhite, 0, -1f),
                C(H + lightsOut - 1.2f, H + lightsOut + 0.3f, "REVS IN THE GREEN DOTS", CGood, 7),
                C(H + lightsOut, H + lightsOut + 1.6f, "70% GAS, SQUEEZE TO FULL", CWhite, 3),
                C(H + lightsOut + 1.7f, T, "GOOD START", CGood, 0, -1f),
            };
        }

        // ---- OVERSTEER: a right-hander. Mistake: a stab of full gas on the way out, the rear steps out, it spins
        //      (Car physics lane: under 0.5 s). Fix: squeeze the gas; if it steps out, countersteer and lift at once.
        void MakeOversteer()
        {
            road = new SkillPath(12f, 28f, 0f, 47f, -90f, 40f, 0f); inLeft = false;
            grass0 = 18f; grass1 = 112f; grassBoth = true;
            const float H = 5.6f;
            Halves(H, 6.2f, false);
            {
                float v = 19f, s = 0f, prevS = -0.01f, px = 0f, py = 0f, dir = 0f; const float ts = 3.1f;
                for (int i = 0; i < iH; i++)
                {
                    float t = i / (float)Hz, u = t - ts;
                    if (t < ts) { s += v / Hz; PlaceA(i, s, 0f, 0f, prevS, 0f); prevS = s; px = ax[i]; py = ay[i]; dir = ah[i]; }
                    else
                    {
                        v = Mathf.Max(0f, v - (u < 0.9f ? 4f : 13f) / Hz);
                        dir += 0.12f / Hz * Mathf.Clamp01(v / 19f);   // (the slide carries it on, wide of the corner)
                        px += Mathf.Cos(dir) * v / Hz; py += Mathf.Sin(dir) * v / Hz;
                        ax[i] = px; ay[i] = py; ah[i] = dir - 3.5f * Sm(0.05f, 1.25f, u); camH[i] = dir;   // (~200 degrees round)
                    }
                    sA[i] = s;
                    float arc = Sm(26f, 30f, s) * (1f - Sm(72f, 78f, s));
                    steer[i] = t < ts ? 0.38f * arc : Mathf.Lerp(0.38f, -0.9f, Sm(0.35f, 0.6f, u)) * (1f - Sm(1.6f, 2.2f, u));
                    gas[i] = t < ts - 0.25f ? 0.55f : u < 0.8f ? 1f : 0f;
                    glowR[i] = t < ts ? 0f : 1f - Sm(1.2f, 1.9f, u);
                    kmh[i] = v * 3.6f * 1.8f;
                }
            }
            {
                float v = 19f, s = 0f, prevS = -0.01f, prevLat = 0f;
                for (int i = iH; i < n; i++)
                {
                    float t = i / (float)Hz - H; s += v / Hz;
                    float slide = 0.7f * Bump(t, 1.95f, 2.3f, 2.55f, 3.2f);
                    float lat = 0.8f * Bump(t, 2.0f, 2.5f, 2.8f, 3.6f);
                    PlaceA(i, s, lat, -0.45f * slide, prevS, prevLat); prevS = s; prevLat = lat; sA[i] = s;
                    float arc = Sm(26f, 30f, s) * (1f - Sm(72f, 78f, s));
                    steer[i] = Mathf.Lerp(0.38f * arc, -0.5f, Bump(t, 2.05f, 2.2f, 2.6f, 3.1f));
                    gas[i] = (0.35f + 0.65f * Sm(1.3f, 2.8f, t)) * (1f - 0.5f * Bump(t, 2.05f, 2.15f, 2.6f, 3.0f));
                    glowR[i] = slide;
                    kmh[i] = v * 3.6f * 1.8f;
                }
            }
            Follow(62f, 0.14f);
            calls = new[]
            {
                C(2.75f, 3.6f, "STAB OF GAS", CAmber, 3),
                C(3.2f, 4.3f, "REAR STEPS OUT", CBad, 0, -1f),
                C(4.3f, H, "SPUN", CBad, 0, -1f),
                C(H + 1.0f, H + 2.0f, "SQUEEZE THE GAS", CWhite, 3),
                C(H + 2.0f, H + 3.1f, "STEPS OUT: COUNTERSTEER", CWhite, 2),
                C(H + 2.05f, H + 3.2f, "LIFT A LITTLE", CWhite, 3),
                C(H + 3.4f, T, "CAUGHT IT", CGood, 0, -1f),
            };
        }

        // ---- UNDERSTEER: a left-hander. Mistake: too fast, the gas held, the front pushes wide, off the track.
        //      Fix (Car physics lane: lifting tightens the line, light braking more, holding the gas makes it worse):
        //      brake earlier; if it pushes, ease off the gas.
        void MakeUndersteer()
        {
            road = new SkillPath(12f, 28f, 0f, 47f, 90f, 40f, 0f); inLeft = true;
            grass0 = 18f; grass1 = 112f; grassBoth = true;
            const float H = 5.4f;
            Halves(H, 6.2f, false);
            {
                float s = 0f, prevS = -0.01f, prevLat = 0f, v = 24f;
                for (int i = 0; i < iH; i++)
                {
                    float t = i / (float)Hz;
                    float lat = -11.5f * Sm(1.3f, 3.4f, t);
                    bool grass = lat < -6.8f;
                    if (grass) v = Mathf.Max(6f, v - 9f / Hz);
                    s += v / Hz;
                    PlaceA(i, s, lat, 0.05f * Sm(1.3f, 1.8f, t), prevS, prevLat); prevS = s; prevLat = lat; sA[i] = s;
                    steer[i] = -Mathf.Lerp(0.38f * Sm(26f, 30f, s), 0.95f, Sm(1.2f, 1.6f, t));
                    gas[i] = grass ? 0.3f : 1f;
                    glowF[i] = Sm(1.2f, 1.6f, t);
                    aux[i] = grass ? 1f : 0f;   // (dust)
                    kmh[i] = v * 3.6f * 1.8f;
                }
            }
            {
                float s = 0f, prevS = -0.01f, prevLat = 0f;
                for (int i = iH; i < n; i++)
                {
                    float t = i / (float)Hz - H;
                    float v = 24f - 7f * Sm(0.5f, 1.1f, t) + 7f * Sm(3.4f, 4.4f, t);
                    s += v / Hz;
                    float lat = -1.5f * Bump(t, 1.6f, 2.1f, 2.3f, 2.9f);
                    PlaceA(i, s, lat, 0f, prevS, prevLat); prevS = s; prevLat = lat; sA[i] = s;
                    float arc = Sm(26f, 30f, s) * (1f - Sm(72f, 78f, s));
                    steer[i] = -0.42f * arc;
                    brake[i] = 0.7f * Bump(t, 0.45f, 0.6f, 1.0f, 1.25f);
                    gas[i] = Sm(1.2f, 1.5f, t) * (1f - 0.8f * Bump(t, 1.75f, 1.9f, 2.4f, 2.8f));
                    glowF[i] = 0.6f * Bump(t, 1.6f, 1.9f, 2.2f, 2.6f);
                    kmh[i] = v * 3.6f * 1.8f;
                }
            }
            Follow(62f, 0.14f);
            calls = new[]
            {
                C(0.4f, 1.4f, "TOO FAST, GAS ON", CAmber, 3),
                C(1.5f, 3.2f, "FRONT SLIDES WIDE", CBad, 0, -1f),
                C(3.2f, H, "OFF THE TRACK", CBad, 0, -1f),
                C(H + 0.3f, H + 1.4f, "BRAKE EARLIER", CWhite, 4),
                C(H + 1.6f, H + 2.9f, "PUSHES? EASE OFF THE GAS", CWhite, 3),
                C(H + 3.1f, T, "ON THE LINE", CGood, 0, -1f),
            };
        }

        // ---- SLIPSTREAM: a long straight, the camera with the player. Mistake: pulls out too early, the tow is gone,
        //      stuck behind. Fix: into the tow, closer, pull out late, past.
        void MakeSlipstream()
        {
            road = new SkillPath(12f, 520f, 0f);
            const float H = 6.0f;
            Halves(H, 7.0f, true);
            for (int ph = 0; ph < 2; ph++)
            {
                bool fix = ph == 1; float off = fix ? H : 0f;
                float sB = 46f, sP = 10f, prevA = 9.99f, prevB = 45.99f, prevLatA = -3.4f;
                for (int i = fix ? iH : 0; i < (fix ? n : iH); i++)
                {
                    float t = i / (float)Hz - off;
                    float rel = fix ? 11f * Sm(0.8f, 2.0f, t) * (1f - 0.35f * Sm(4.4f, 6.5f, t)) : 9f * Sm(0.8f, 1.6f, t) * (1f - Sm(1.9f, 3.0f, t));
                    sB += 22f / Hz; sP += (22f + rel) / Hz;
                    float lat = -3.4f * (1f - Sm(0.3f, 1.0f, t)) + 3.4f * (fix ? Sm(3.6f, 4.3f, t) : Sm(1.6f, 2.2f, t));
                    PlaceA(i, sP, lat, 0f, prevA, prevLatA); prevA = sP; prevLatA = lat; sA[i] = sP;
                    PlaceB(i, sB, 0f, prevB, 0f); prevB = sB;
                    float gapM = sB - sP - 5.6f;
                    aux[i] = gapM < 2f || gapM > 60f ? 0f : (1f - gapM / 60f) * Mathf.Max(0f, 1f - Mathf.Abs(lat) / 2.5f);
                    gas[i] = 1f;
                    kmh[i] = 288f + rel * 1.4f;
                }
            }
            Follow(92f, 0.16f);
            calls = new[]
            {
                C(0.9f, 1.7f, "IN THE TOW", CCyan, 0, -1f),
                C(1.75f, 3.2f, "PULLED OUT TOO EARLY", CBad, 0, -1f),
                C(3.4f, H, "NO TOW: STUCK BEHIND", CBad, 0, -1f),
                C(H + 1.1f, H + 3.5f, "IN THE TOW: LESS DRAG", CCyan, 0, -1f),
                C(H + 3.6f, H + 4.6f, "CLOSE IN, PULL OUT LATE", CWhite, 0, -1f),
                C(H + 5.2f, T, "PASSED", CGood, 0, -1f),
            };
        }

        // ---- BRAKING: a straight into a hairpin, boards 150 / 100 / 50. Mistake: brakes at the 50 board, too fast,
        //      straight on off the track. Fix: brakes at 100, hard and straight, eases off turning in, gas on the exit.
        void MakeBraking()
        {
            road = new SkillPath(13f, 70f, 0f, 38f, -180f, 50f, 0f); inLeft = false;
            grass0 = 40f; grass1 = 130f; grassBoth = true;
            const float BrakeAt = 36f, BrakeLate = 53f, TurnIn = 70f, Apex = 89f;
            // the fix: speed along the lap, then time it
            var vs = new float[400]; float ds = 0.5f;
            for (int j = 0; j < vs.Length; j++)
            {
                float s = j * ds, v;
                if (s < BrakeAt) v = 46f;
                else if (s < TurnIn) v = Mathf.Sqrt(Mathf.Max(169f, 46f * 46f - 2f * 28.6f * (s - BrakeAt)));
                else if (s < Apex) v = Mathf.Lerp(13f, 11f, (s - TurnIn) / (Apex - TurnIn));
                else v = Mathf.Min(46f, Mathf.Sqrt(121f + 2f * 9f * (s - Apex)));
                vs[j] = v;
            }
            float tt = 0f; float sEnd = 150f; int cnt = 0; float[] tAt = new float[vs.Length];
            for (int j = 1; j < vs.Length; j++) { tt += ds / Mathf.Max(1f, 0.5f * (vs[j] + vs[j - 1])); tAt[j] = tt; if (j * ds <= sEnd) cnt = j; }
            float runT = tAt[cnt];
            const float H = 4.8f;
            Halves(H, runT + 1.0f, false);
            // the mistake: flat out to the 50 board, brakes locked, still ~120 km/h at the turn: straight on
            {
                float v = 46f, s = 0f, prevS = -0.01f, px = 0f, py = 0f, dir = 0f; bool past = false;
                for (int i = 0; i < iH; i++)
                {
                    float t = i / (float)Hz;
                    if (!past)
                    {
                        if (s >= BrakeLate) v -= 28.6f / Hz;
                        s += v / Hz;
                        if (s >= TurnIn) { past = true; road.At(TurnIn, 0f, out px, out py, out dir); }
                        PlaceA(i, Mathf.Min(s, TurnIn), 0f, 0f, prevS, 0f); prevS = s;
                    }
                    if (past)
                    {
                        v = Mathf.Max(0f, v - 15f / Hz);
                        dir -= 0.35f / Hz * Mathf.Clamp01(v / 30f);   // (steering, but the fronts are locked: it barely turns)
                        px += Mathf.Cos(dir) * v / Hz; py += Mathf.Sin(dir) * v / Hz;
                        ax[i] = px; ay[i] = py; ah[i] = dir; camH[i] = dir;
                    }
                    sA[i] = s;
                    brake[i] = s < BrakeLate ? 0f : past && v < 1f ? 0f : 1f;
                    gas[i] = s < BrakeLate ? 1f : 0f;
                    steer[i] = past ? 0.75f : 0f;
                    glowF[i] = s >= BrakeLate && v > 1f ? 1f : 0f;   // (locked fronts)
                    road.At(TurnIn, 0f, out float tx, out float ty, out _);
                    aux[i] = past && (ax[i] - tx) > 8f && v > 0.5f ? 1f : 0f;   // (dust once it is off the road)
                    kmh[i] = v * 3.6f * 1.55f;
                }
            }
            {
                float prevS = -0.01f; int jj = 0;
                for (int i = iH; i < n; i++)
                {
                    float t = i / (float)Hz - H;
                    while (jj < cnt && tAt[jj + 1] < t) jj++;
                    float s = jj >= cnt ? sEnd : Mathf.Lerp(jj * ds, (jj + 1) * ds, (t - tAt[jj]) / Mathf.Max(1e-4f, tAt[jj + 1] - tAt[jj]));
                    PlaceA(i, s, 0f, 0f, prevS, 0f); prevS = s; sA[i] = s;
                    brake[i] = s < BrakeAt ? 0f : s < TurnIn ? 1f : 1f - Sm(TurnIn, 84f, s);
                    gas[i] = s < BrakeAt ? 1f : Sm(85f, 100f, s);
                    float arc = Sm(TurnIn - 2f, TurnIn + 2f, s) * (1f - Sm(106f, 110f, s));
                    steer[i] = 0.75f * arc;
                    kmh[i] = vs[Mathf.Clamp((int)(s / ds), 0, vs.Length - 1)] * 3.6f * 1.55f;   // (shown as a race car's: 255 -> 70 km/h)
                }
            }
            Follow(95f, 0.2f);
            brakeZone0 = BrakeAt; brakeZone1 = TurnIn;
            boardS = new[] { TurnIn - 51f, TurnIn - 34f, TurnIn - 17f }; boardText = new[] { "150", "100", "50" };
            float mb = TimeAtS(BrakeLate, false), mt = TimeAtS(TurnIn, false);
            float tb = TimeAtS(BrakeAt, true), ti = TimeAtS(TurnIn, true), te = TimeAtS(92f, true);
            calls = new[]
            {
                C(0.0f, mb, "FLAT OUT", CWhite, 0, -1f),
                C(mb, mt + 0.2f, "BRAKED AT 50: TOO LATE", CBad, 4),
                C(mt + 0.2f, H, "OFF THE TRACK", CBad, 0, -1f),
                C(H, tb, "FLAT OUT", CWhite, 0, -1f),
                C(tb, ti, "BRAKE AT 100  \u00b7  STRAIGHT", CGood, 4),
                C(ti, te, "EASE OFF AS YOU TURN", CWhite, 4),
                C(te, T, "GAS ON", CGood, 3),
            };
        }

        // ---- RACING LINE: Mistake: the middle of the road, a tight turn, slow. Fix: out, in, out, the line coloured
        //      brake / turn / gas; the middle-of-the-road car beside it as a ghost.
        void MakeLine()
        {
            road = new SkillPath(14f, 40f, 0f, 30f, -90f, 45f, 0f); inLeft = false;
            const float Brake0 = 18f, Arc0 = 40f, Arc1 = 70f;
            float LineLat(float s) => 5f - 10.4f * Sm(22f, 55f, s) + 10.4f * Sm(55f, 92f, s);
            float VLine(float s) => s < Brake0 ? 40f : s < Arc0 ? Mathf.Lerp(40f, 21f, (s - Brake0) / (Arc0 - Brake0)) : s < Arc1 ? 21f : Mathf.Min(40f, 21f + (s - Arc1) * 0.6f);
            float VMid(float s) => s < Brake0 - 4f ? 40f : s < Arc0 ? Mathf.Lerp(40f, 16.5f, (s - Brake0 + 4f) / (Arc0 - Brake0 + 4f)) : s < Arc1 ? 16.5f : Mathf.Min(40f, 16.5f + (s - Arc1) * 0.6f);
            const float H = 5.6f;
            Halves(H, 5.6f, false);
            gx = new float[n]; gy = new float[n]; gh = new float[n];
            {
                float s = 0f, p = -0.01f;
                for (int i = 0; i < iH; i++)
                {
                    s += VMid(s) / Hz;
                    PlaceA(i, s, 0f, 0f, p, 0f); p = s; sA[i] = s;
                    brake[i] = s >= Brake0 - 4f && s < Arc0 ? 1f - Sm(Arc0 - 4f, Arc0 + 2f, s) : 0f;
                    gas[i] = s < Brake0 - 4f ? 1f : Sm(64f, 72f, s);
                    steer[i] = 0.8f * Sm(Arc0 - 3f, Arc0 + 1f, s) * (1f - Sm(Arc1, Arc1 + 8f, s));
                    kmh[i] = VMid(s) * 3.6f * 1.6f;
                }
            }
            {
                float s1 = 0f, s2 = 0f, p1 = -0.01f, pl = LineLat(0f);
                for (int i = iH; i < n; i++)
                {
                    s1 += VLine(s1) / Hz; s2 += VMid(s2) / Hz;
                    float lat = LineLat(s1);
                    PlaceA(i, s1, lat, 0f, p1, pl); p1 = s1; pl = lat; sA[i] = s1;
                    road.At(s2, 0f, out gx[i], out gy[i], out gh[i]);
                    brake[i] = s1 >= Brake0 && s1 < Arc0 ? 1f - Sm(Arc0 - 6f, Arc0 + 4f, s1) : 0f;
                    gas[i] = s1 < Brake0 ? 1f : Sm(58f, 66f, s1);
                    steer[i] = 0.5f * Sm(Arc0 - 4f, Arc0 + 2f, s1) * (1f - Sm(Arc1, Arc1 + 14f, s1));
                    kmh[i] = VLine(s1) * 3.6f * 1.6f;
                }
            }
            Fit(10f);
            int m = 120; lineS = new float[m]; lineLat = new float[m]; lineCol = new Color[m];
            for (int j = 0; j < m; j++)
            {
                float s = j * 1.0f; lineS[j] = s; lineLat[j] = LineLat(s);
                lineCol[j] = s >= Brake0 && s < Arc0 ? CBad : s >= Arc0 && s < 58f ? CWhite : CGood;
            }
            pinS = new[] { 16f, 55f, 98f }; pinLat = new[] { LineLat(16f), LineLat(55f), LineLat(98f) }; pinText = new[] { "WIDE", "APEX", "WIDE" };
            calls = new[]
            {
                C(0.5f, 2.6f, "MIDDLE OF THE ROAD", CBad, 0, -1f),
                C(2.7f, H, "TIGHT TURN: SLOW", CBad, 0, -1f),
                C(H + 3.3f, T, "FASTER", CGood, 0, -1f),
                C(H + 3.3f, T, "MIDDLE OF THE ROAD: SLOWER", new Color(0.62f, 0.66f, 0.72f), 1, 1f),
            };
            rivals = 0;
        }

        // ---- KERBS: a left-hander with a kerb on the inside and grass past it. Mistake: over the kerb onto the grass
        //      (no grip, dirty tyres). Fix: on the kerb, not past it.
        void MakeKerbs()
        {
            road = new SkillPath(12f, 30f, 0f, 35f, 80f, 40f, 0f); inLeft = true;
            kerbIn0 = 26f; kerbIn1 = 70f; kerbOut0 = 62f; kerbOut1 = 86f; grass0 = 16f; grass1 = 84f;
            const float H = 3.5f;
            Halves(H, 3.5f, false);
            float s = 0f, prevS = -0.01f, prevLat = -4f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Hz;
                bool fix = t >= H; float tl = fix ? t - H : t;
                if (i == iH) { s = 0f; prevS = -0.01f; prevLat = -4f; }
                float apex = fix ? 5.4f : 9.6f;
                float v = 22f - (fix ? 0f : 7f * Bump(tl, 1.3f, 1.6f, 2.4f, 3.0f));
                s += v / Hz;
                float lat = -4f + (apex + 4f) * Sm(18f, 47f, s) - (apex + 4.6f) * Sm(47f, 80f, s);
                float wob = fix ? 0f : 0.10f * Mathf.Sin(tl * 22f) * Bump(tl, 1.3f, 1.5f, 2.2f, 2.7f);
                PlaceA(i, s, lat, wob, prevS, prevLat); prevS = s; prevLat = lat; sA[i] = s;
                steer[i] = -0.45f * Sm(28f, 33f, s) * (1f - Sm(62f, 70f, s));
                gas[i] = 1f - (fix ? 0f : 0.8f * Bump(tl, 1.3f, 1.45f, 2.2f, 2.6f));
                aux[i] = fix ? 0f : Bump(tl, 1.25f, 1.4f, 2.0f, 2.5f);   // on the grass: dust
                glowF[i] = aux[i]; glowR[i] = aux[i];
                kmh[i] = v * 3.6f * 1.6f;
            }
            Follow(66f, 0.14f);
            calls = new[] { C(1.3f, 2.4f, "GRASS: NO GRIP", CBad, 0, -1f), C(2.4f, H, "DIRTY TYRES", CBad, 0, -1f), C(H + 1.3f, T, "ON THE KERB: OK", CGood, 0, -1f) };
        }

        // ---- OVERTAKING: Mistake: over 1 s behind at the purple line, no OVERTAKE, stuck behind. Fix: under 1 s at
        //      the purple line, OVERTAKE, the inside, brake a little later, through.
        void MakeOvertake()
        {
            road = new SkillPath(12f, 125f, 0f, 30f, -90f, 30f, 0f); inLeft = false;
            detect = 30f;
            const float H = 6.0f;
            Halves(H, 6.2f, true);
            for (int ph = 0; ph < 2; ph++)
            {
                bool fix = ph == 1; float off = fix ? H : 0f;
                float sP = 12f, sB = fix ? 32f : 52f, vP = 30f, vB = 30f, pA = sP - 0.01f, pB = sB - 0.01f, plA = 0f, plB = 0f;
                for (int i = fix ? iH : 0; i < (fix ? n : iH); i++)
                {
                    float t = i / (float)Hz - off, dt = 1f / Hz;
                    bool armed = fix && sP >= detect; bool used = fix && t >= 1.0f;
                    float targP = sP < 108f ? (used ? 37f : 30f) : sP < 125f ? 15f : Mathf.Min(34f, 15f + (sP - 125f) * 0.5f);
                    float targB = sB < 98f ? 30f : sB < 125f ? 15f : Mathf.Min(34f, 15f + (sB - 125f) * 0.5f);
                    vP = Mathf.MoveTowards(vP, targP, (targP < vP ? 32f : 7f) * dt); vB = Mathf.MoveTowards(vB, targB, (targB < vB ? 26f : 7f) * dt);
                    sP += vP * dt; sB += vB * dt;
                    float la = fix ? -3.0f * Sm(1.3f, 2.3f, t) * (1f - Sm(4.8f, 5.8f, t)) : -1.6f * Bump(t, 1.4f, 2.0f, 2.6f, 3.2f);
                    float lb = fix ? 1.2f * Sm(1.8f, 2.6f, t) : 0f;
                    PlaceA(i, sP, la, 0f, pA, plA); pA = sP; plA = la; sA[i] = sP;
                    PlaceB(i, sB, lb, pB, plB); pB = sB; plB = lb;
                    aux[i] = !armed ? 0f : used ? 2f : 1f;
                    brake[i] = targP < vP - 0.5f ? 1f : 0f; bBrake[i] = targB < vB - 0.5f ? 1f : 0f;
                    gas[i] = brake[i] > 0f ? 0f : 1f;
                    steer[i] = 0.45f * Sm(123f, 127f, sP) * (1f - Sm(150f, 156f, sP));
                    kmh[i] = vP * 3.6f * 2.0f;
                }
            }
            Follow(90f, 0.12f, true);
            float tBrake = H; for (int i = iH; i < n; i++) if (brake[i] > 0f) { tBrake = i / (float)Hz; break; }
            calls = new[]
            {
                C(0.2f, 1.4f, "OVER 1 s AT THE PURPLE LINE", CBad, 0, -1f),
                C(1.0f, 2.8f, "NO OVERTAKE", CBad, 5),
                C(3.0f, H, "STUCK BEHIND", CBad, 0, -1f),
                C(H + 0.2f, H + 1.0f, "UNDER 1 s AT THE PURPLE LINE", CPurple, 0, -1f),
                C(H + 0.6f, H + 2.0f, "TAP OVERTAKE", CPurple, 5),
                C(H + 2.0f, tBrake, "TAKE THE INSIDE", CWhite, 0, 1f),
                C(tBrake, tBrake + 1.1f, "BRAKE A BIT LATER", CWhite, 4),
                C(tBrake + 1.2f, T, "PASSED", CGood, 0, -1f),
            };
        }

        // ============================================================ drawing
        Rect st; float sc, ox, oy;   // stage, px per metre, the view's centre on screen
        void W2S(float wx, float wy, out float sx, out float sy) { sx = ox + (wx - viewCx) * sc; sy = oy - (wy - viewCy) * sc; }
        const float CarK = 1.55f;   // the cars drawn bigger than life (they read at this zoom)

        static Material mat;
        static Material Mat()
        {
            if (mat == null)
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) return null;
                mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_Cull", 0); mat.SetInt("_ZWrite", 0); mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
            return mat;
        }
        static float ga = 1f; static int lin = -1;
        static void Col(Color c, float a = 1f)
        {
            if (lin < 0) lin = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0;
            var k = lin == 1 ? new Color(c.r, c.g, c.b).linear : c;   // (GL takes linear colours there: the page's hex values as drawn)
            GL.Color(new Color(k.r, k.g, k.b, c.a * a * ga));
        }
        static void Tri(float ax, float ay, float bx, float by, float cx, float cy) { GL.Vertex3(ax, ay, 0f); GL.Vertex3(bx, by, 0f); GL.Vertex3(cx, cy, 0f); }
        static void Quad(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy) { Tri(ax, ay, bx, by, cx, cy); Tri(ax, ay, cx, cy, dx, dy); }
        static void Box(float x0, float y0, float x1, float y1) => Quad(x0, y0, x1, y0, x1, y1, x0, y1);
        static void Disc(float cx, float cy, float r, int seg = 14)
        {
            float px = cx + r, py = cy;
            for (int i = 1; i <= seg; i++) { float a = i * 6.2831853f / seg; float nx = cx + Mathf.Cos(a) * r, ny = cy + Mathf.Sin(a) * r; Tri(cx, cy, px, py, nx, ny); px = nx; py = ny; }
        }
        static void Line(float x0, float y0, float x1, float y1, float w)
        {
            float dx = x1 - x0, dy = y1 - y0, l = Mathf.Sqrt(dx * dx + dy * dy); if (l < 1e-4f) return;
            float nx = -dy / l * w * 0.5f, ny = dx / l * w * 0.5f;
            Quad(x0 + nx, y0 + ny, x1 + nx, y1 + ny, x1 - nx, y1 - ny, x0 - nx, y0 - ny);
        }
        // a rectangle in the car's frame (forward f, left l, metres), turned by the heading
        void CarRect(float cx, float cy, float ch, float f0, float f1, float l0, float l1, float rot = 0f, float rf = 0f, float rl = 0f)
        {
            float c = Mathf.Cos(ch), s = Mathf.Sin(ch), k = sc * CarK;
            float cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            float P(float f, float l, bool wantX)
            {
                if (rot != 0f) { float df = f - rf, dl = l - rl; f = rf + df * cr - dl * sr; l = rl + df * sr + dl * cr; }
                float wx = f * c - l * s, wy = f * s + l * c;
                return wantX ? cx + wx * k : cy - wy * k;
            }
            Quad(P(f0, l0, true), P(f0, l0, false), P(f1, l0, true), P(f1, l0, false), P(f1, l1, true), P(f1, l1, false), P(f0, l1, true), P(f0, l1, false));
        }
        void Car(float wx, float wy, float h, float steerV, Color body, float glowF, float glowR, float brakeL, float alpha, bool purple)
        {
            W2S(wx, wy, out float cx, out float cy);
            float k = sc * CarK;
            if (glowR > 0.01f) { Col(new Color(1f, 0.25f, 0.15f), 0.45f * glowR * alpha); Disc(cx - Mathf.Cos(h) * 1.5f * k, cy + Mathf.Sin(h) * 1.5f * k, 1.6f * k); }
            if (glowF > 0.01f) { Col(new Color(1f, 0.25f, 0.15f), 0.45f * glowF * alpha); Disc(cx + Mathf.Cos(h) * 1.7f * k, cy - Mathf.Sin(h) * 1.7f * k, 1.5f * k); }
            if (purple) { Col(new Color(0.66f, 0.33f, 0.97f), 0.22f * alpha); Disc(cx, cy, 2.2f * k); }
            // shadow
            Col(Color.black, 0.35f * alpha); CarRect(cx + 1.5f, cy + 1.5f, h, -2.6f, 2.7f, -1.0f, 1.0f);
            // wheels (the fronts turned with the steering)
            Col(new Color(0.08f, 0.08f, 0.09f), alpha);
            float wa = -steerV * 0.45f;
            CarRect(cx, cy, h, 1.32f, 1.98f, 0.62f, 1.0f, wa, 1.65f, 0.81f); CarRect(cx, cy, h, 1.32f, 1.98f, -1.0f, -0.62f, wa, 1.65f, -0.81f);
            CarRect(cx, cy, h, -1.82f, -1.08f, 0.56f, 1.02f); CarRect(cx, cy, h, -1.82f, -1.08f, -1.02f, -0.56f);
            Col(body, alpha);
            CarRect(cx, cy, h, 2.32f, 2.62f, -0.95f, 0.95f);   // front wing
            CarRect(cx, cy, h, 1.1f, 2.4f, -0.2f, 0.2f);       // nose
            CarRect(cx, cy, h, -1.65f, 1.2f, -0.42f, 0.42f);   // tub
            CarRect(cx, cy, h, -1.15f, 0.45f, -0.78f, 0.78f);  // sidepods
            CarRect(cx, cy, h, -2.55f, -2.2f, -0.62f, 0.62f);  // rear wing
            Col(Color.white, 0.9f * alpha); CarRect(cx, cy, h, -0.05f, 0.35f, -0.17f, 0.17f);   // helmet
            if (brakeL > 0.01f) { Col(new Color(1f, 0.1f, 0.05f), brakeL * alpha); CarRect(cx, cy, h, -2.75f, -2.55f, -0.22f, 0.22f); }
        }

        void Sample(float[] a, float t, out float v) { float f = Mathf.Clamp(t * Hz, 0f, n - 1.001f); int i = (int)f; v = Mathf.Lerp(a[i], a[i + 1], f - i); }
        float SampleAngle(float[] a, float t) { float f = Mathf.Clamp(t * Hz, 0f, n - 1.001f); int i = (int)f; return Mathf.LerpAngle(a[i] * Mathf.Rad2Deg, a[i + 1] * Mathf.Rad2Deg, f - i) * Mathf.Deg2Rad; }

        static readonly Color Ground = new Color(0.105f, 0.11f, 0.125f), Tarmac = new Color(0.25f, 0.26f, 0.29f), EdgeW = new Color(0.86f, 0.87f, 0.9f), GrassC = new Color(0.16f, 0.30f, 0.17f);

        void Road()
        {
            float hw = road.width * 0.5f;
            // grass (KERBS)
            if (grass0 >= 0f)
            {
                Col(GrassC);
                for (int gsd = 0; gsd < (grassBoth ? 2 : 1); gsd++)
                for (float s = grass0; s < grass1; s += 1f)
                {
                    float sgn = (inLeft ? 1f : -1f) * (gsd == 0 ? 1f : -1f);
                    road.At(s, sgn * (hw + 1.2f), out float a0x, out float a0y, out _); road.At(s, sgn * (hw + 16f), out float a1x, out float a1y, out _);
                    road.At(s + 1.05f, sgn * (hw + 16f), out float b1x, out float b1y, out _); road.At(s + 1.05f, sgn * (hw + 1.2f), out float b0x, out float b0y, out _);
                    W2S(a0x, a0y, out a0x, out a0y); W2S(a1x, a1y, out a1x, out a1y); W2S(b1x, b1y, out b1x, out b1y); W2S(b0x, b0y, out b0x, out b0y);
                    Quad(a0x, a0y, a1x, a1y, b1x, b1y, b0x, b0y);
                }
            }
            float sFrom = -20f, sTo = road.Len + 60f;
            float stepS = road.Len > 300f ? 4f : 1f;
            for (int pass = 0; pass < 2; pass++)
            {
                float w0 = pass == 0 ? hw + 0.35f : hw, w1 = pass == 0 ? -hw - 0.35f : -hw;
                Col(pass == 0 ? EdgeW : Tarmac, pass == 0 ? 0.55f : 1f);
                for (float s = sFrom; s < sTo; s += stepS)
                {
                    road.At(s, w0, out float ax0, out float ay0, out _); road.At(s, w1, out float ax1, out float ay1, out _);
                    road.At(s + stepS + 0.05f, w1, out float bx1, out float by1, out _); road.At(s + stepS + 0.05f, w0, out float bx0, out float by0, out _);
                    W2S(ax0, ay0, out ax0, out ay0); W2S(ax1, ay1, out ax1, out ay1); W2S(bx1, by1, out bx1, out by1); W2S(bx0, by0, out bx0, out by0);
                    Quad(ax0, ay0, ax1, ay1, bx1, by1, bx0, by0);
                }
            }
            // lane dashes on the straights of the slipstream / start films (they show the speed)
            if (kind == 3 || kind == 0)
            {
                Col(EdgeW, 0.35f);
                float d0 = Mathf.Floor(sFrom / 10f) * 10f;
                for (float s = d0; s < sTo; s += 10f)
                {
                    road.At(s, 0f, out float a, out float b, out _); road.At(s + 4f, 0f, out float c, out float d, out _);
                    W2S(a, b, out a, out b); W2S(c, d, out c, out d); Line(a, b, c, d, Mathf.Max(1f, 0.25f * sc));
                }
            }
            // kerbs: red and white, 2 m blocks
            for (int side = 0; side < 2; side++)
            {
                float k0 = side == 0 ? kerbIn0 : kerbOut0, k1 = side == 0 ? kerbIn1 : kerbOut1; if (k0 < 0f) continue;
                float sgn = (side == 0) == inLeft ? 1f : -1f;
                int b = 0;
                for (float s = k0; s < k1; s += 2f, b++)
                {
                    Col(b % 2 == 0 ? new Color(0.88f, 0.1f, 0.08f) : EdgeW);
                    road.At(s, sgn * hw, out float a0x, out float a0y, out _); road.At(s, sgn * (hw + 1.2f), out float a1x, out float a1y, out _);
                    road.At(s + 2.02f, sgn * (hw + 1.2f), out float b1x, out float b1y, out _); road.At(s + 2.02f, sgn * hw, out float b0x, out float b0y, out _);
                    W2S(a0x, a0y, out a0x, out a0y); W2S(a1x, a1y, out a1x, out a1y); W2S(b1x, b1y, out b1x, out b1y); W2S(b0x, b0y, out b0x, out b0y);
                    Quad(a0x, a0y, a1x, a1y, b1x, b1y, b0x, b0y);
                }
            }
            // the braking zone
            if (brakeZone0 >= 0f)
            {
                for (float s = brakeZone0; s < brakeZone1; s += 1f)
                {
                    float u = (s - brakeZone0) / (brakeZone1 - brakeZone0);
                    Col(new Color(1f, 0.2f, 0.15f), 0.10f + 0.22f * u);
                    road.At(s, hw - 0.5f, out float a0x, out float a0y, out _); road.At(s, -hw + 0.5f, out float a1x, out float a1y, out _);
                    road.At(s + 1.02f, -hw + 0.5f, out float b1x, out float b1y, out _); road.At(s + 1.02f, hw - 0.5f, out float b0x, out float b0y, out _);
                    W2S(a0x, a0y, out a0x, out a0y); W2S(a1x, a1y, out a1x, out a1y); W2S(b1x, b1y, out b1x, out b1y); W2S(b0x, b0y, out b0x, out b0y);
                    Quad(a0x, a0y, a1x, a1y, b1x, b1y, b0x, b0y);
                }
            }
            // the start: grid slots; the detection line
            if (gridAt >= 0f)
            {
                Col(EdgeW, 0.7f);
                var gs = GridS; var gl = GridL;
                for (int i = 0; i < gs.Length; i++)
                {
                    road.At(gs[i] + 3.2f, gl[i] - 1.4f, out float a, out float b, out _); road.At(gs[i] + 3.2f, gl[i] + 1.4f, out float c, out float d, out _);
                    W2S(a, b, out a, out b); W2S(c, d, out c, out d); Line(a, b, c, d, Mathf.Max(1.5f, 0.3f * sc));
                }
            }
            if (detect >= 0f)
            {
                Col(new Color(0.66f, 0.33f, 0.97f), 0.9f);
                for (float l = -hw; l < hw; l += 1.6f)
                {
                    road.At(detect, l, out float a, out float b, out _); road.At(detect, Mathf.Min(hw, l + 0.9f), out float c, out float d, out _);
                    W2S(a, b, out a, out b); W2S(c, d, out c, out d); Line(a, b, c, d, Mathf.Max(2f, 0.6f * sc));
                }
            }
        }

        public void Draw(Rect stage, float t, float alpha)
        {
            var ev = Event.current; if (ev.type != EventType.Repaint) return;
            var m = Mat(); if (m == null) return;
            st = stage; ga = alpha;
            UiKit.Slant(stage, UiKit.Chip, UiKit.SkewPanel);
            float sk = UiKit.SlantW(stage.height, UiKit.SkewPanel);
            var clip = new Rect(stage.x + sk, stage.y + 2f, stage.width - 2f * sk, stage.height - 4f);
            if (follow)
            {
                Sample(ax, t, out float fx); Sample(ay, t, out float fy); float fh = SampleAngle(camH, t);
                if (followBoth && rivals > 0) { Sample(bx, t, out float qx); Sample(by, t, out float qy); fx = (fx + qx) * 0.5f; fy = (fy + qy) * 0.5f; }
                viewCx = fx + Mathf.Cos(fh) * viewW * lookAhead; viewCy = fy + Mathf.Sin(fh) * viewW * lookAhead * 0.4f;   // (the stage is wide: less look-ahead up and down)
            }
            sc = Mathf.Min(clip.width / viewW, clip.height / Mathf.Max(1f, viewW * 0.40f));
            ox = clip.center.x; oy = clip.center.y;
            // a short fade at the loop's ends
            float fade = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((T - t) / 0.3f);
            if (half > 0f) fade *= Mathf.Clamp01(Mathf.Abs(t - half) / 0.22f);   // (a dip to dark between the MISTAKE and the FIX)
            bool fixNow = t >= half; float tl = fixNow ? t - half : t;           // (each half's own time: the lights, the grid)
            m.SetPass(0);
            GL.PushMatrix();
            GL.Viewport(new Rect(clip.x, Screen.height - clip.yMax, clip.width, clip.height));
            GL.LoadPixelMatrix(clip.x, clip.xMax, clip.yMax, clip.y);
            GL.Begin(GL.TRIANGLES);
            Col(Ground); Box(clip.x, clip.y, clip.xMax, clip.yMax);
            Road();
            float A = fade;
            // the racing line in its colours, the ghost's dotted middle line
            if (lineS != null && fixNow)
            {
                for (int j = 0; j + 1 < lineS.Length; j++)
                {
                    road.At(lineS[j], lineLat[j], out float a, out float b, out _); road.At(lineS[j + 1], lineLat[j + 1], out float c, out float d, out _);
                    W2S(a, b, out a, out b); W2S(c, d, out c, out d);
                    Col(lineCol[j], 0.85f); Line(a, b, c, d, Mathf.Max(2f, 0.55f * sc));
                    if (j % 3 == 0) { road.At(lineS[j], 0f, out a, out b, out _); road.At(lineS[j] + 1f, 0f, out c, out d, out _); W2S(a, b, out a, out b); W2S(c, d, out c, out d); Col(EdgeW, 0.3f); Line(a, b, c, d, Mathf.Max(1.5f, 0.3f * sc)); }
                }
            }
            if (kind == 2) // UNDERSTEER: where the car should go, dotted
            {
                for (float s = 20f; s < 90f; s += 3f)
                {
                    road.At(s, 0f, out float a, out float b, out _); road.At(s + 1.5f, 0f, out float c, out float d, out _);
                    W2S(a, b, out a, out b); W2S(c, d, out c, out d); Col(EdgeW, 0.45f); Line(a, b, c, d, Mathf.Max(1.5f, 0.35f * sc));
                }
            }
            // the braking boards
            if (boardS != null)
            {
                for (int j = 0; j < boardS.Length; j++)
                {
                    road.At(boardS[j], -(road.width * 0.5f + 3.5f), out float a, out float b, out _); W2S(a, b, out a, out b);
                    float bs = Mathf.Max(8f, 2.4f * sc); Col(EdgeW); Box(a - bs * 1.45f, b - bs, a + bs * 1.45f, b + bs);
                }
            }
            // the slipstream's wake behind the other car: 60 m, 2.5 m either side, fading back; air lines flowing past
            if (kind == 3)
            {
                Sample(bx, t, out float wx); Sample(by, t, out float wy);
                for (int j = 0; j < 30; j++)
                {
                    float d0 = 2.8f + j * 2f, d1 = d0 + 2.05f, a = 0.30f * (1f - d0 / 62f);
                    float xa, ya, xb, yb, xc, yc, xd, yd;
                    W2S(wx - d0, wy + 2.5f, out xa, out ya); W2S(wx - d1, wy + 2.5f, out xb, out yb); W2S(wx - d1, wy - 2.5f, out xc, out yc); W2S(wx - d0, wy - 2.5f, out xd, out yd);
                    Col(new Color(0f, 0.82f, 1f), a * A); Quad(xa, ya, xb, yb, xc, yc, xd, yd);
                }
                for (int j = 0; j < 9; j++)
                {
                    float ph = ((t * 1.3f + j * 0.37f) % 1f), d = 3f + ph * 58f, l = ((j * 7) % 5 - 2) * 0.9f;
                    float xa, ya, xb, yb; W2S(wx - d, wy + l, out xa, out ya); W2S(wx - d - 5f, wy + l, out xb, out yb);
                    Col(new Color(0.75f, 0.95f, 1f), 0.5f * (1f - ph) * A); Line(xa, ya, xb, yb, Mathf.Max(1.5f, 0.2f * sc));
                }
            }
            // dust on the grass (KERBS), skid marks (OVERSTEER)
            if (kind == 6 || kind == 1 || kind == 0 || kind == 2 || kind == 4)
            {
                bool dust = kind == 6 || kind == 2 || kind == 4;
                int now = Mathf.Clamp((int)(t * Hz), 0, n - 1);
                for (int i = Mathf.Max(0, now - 24); i <= now; i++)
                {
                    float g = dust ? aux[i] : glowR[i]; if (g < 0.2f) continue;
                    if ((i >= iH) != fixNow) continue;   // (none carried over the cut)
                    float age = (now - i) / 24f;
                    float c = Mathf.Cos(ah[i]), s = Mathf.Sin(ah[i]);
                    for (int w = -1; w <= 1; w += 2)
                    {
                        float px = ax[i] - c * 1.45f * CarK - s * 0.8f * CarK * w, py = ay[i] - s * 1.45f * CarK + c * 0.8f * CarK * w;
                        W2S(px, py, out float sx, out float sy);
                        if (dust) { Col(new Color(0.55f, 0.45f, 0.30f), 0.45f * (1f - age) * g * A); Disc(sx, sy, (0.8f + 2.2f * age) * sc, 10); }
                        else { Col(Color.black, 0.55f * g * A); Disc(sx, sy, 0.35f * CarK * sc, 6); }
                    }
                }
            }
            // the grid's other cars (START): they go a little after the player
            if (rx != null)
            {
                for (int j = 0; j < rx.Length; j++)
                {
                    float tt = Mathf.Max(0f, tl - lightsOut - rDelay - j * 0.04f), dd = tt > 0f ? 0.5f * 9.5f * tt * tt : 0f;
                    Car(rx[j] + dd, ry[j], 0f, 0f, new Color(0.45f, 0.52f, 0.62f), 0f, 0f, tl < lightsOut ? 0.7f : 0f, A, false);
                }
            }
            if (gx != null && fixNow) { Sample(gx, t, out float px); Sample(gy, t, out float py); Car(px, py, SampleAngle(gh, t), 0f, new Color(0.55f, 0.58f, 0.64f), 0f, 0f, 0f, 0.55f * A, false); }
            if (rivals > 0)
            {
                Sample(bx, t, out float px); Sample(by, t, out float py); Sample(bBrake, t, out float bb);
                Car(px, py, SampleAngle(bh, t), 0f, new Color(0.45f, 0.52f, 0.62f), 0f, 0f, bb, A, false);
            }
            {
                Sample(ax, t, out float px); Sample(ay, t, out float py); Sample(steer, t, out float sv); Sample(glowF, t, out float gf); Sample(glowR, t, out float gr); Sample(brake, t, out float br); Sample(aux, t, out float au);
                Car(px, py, SampleAngle(ah, t), sv, UiKit.Team, gf, gr, br, A, kind == 7 && au > 1.5f);
            }
            if (fade < 0.999f) { Col(Ground, 1f - fade); Box(clip.x, clip.y, clip.xMax, clip.yMax); }
            GL.End();
            GL.Viewport(new Rect(0f, 0f, Screen.width, Screen.height));
            GL.PopMatrix();

            // ---- the words: the start lights, the inputs, the callouts, the pins
            float U1 = UiKit.U(1f);
            if (kind == 0) { StartLights(clip, tl); LaunchDots(clip, t, tl); }
            // the half's tag, top left: MISTAKE (red) / FIX (green); THE START is the Real difficulty's (no traction control)
            {
                float pa = Mathf.Clamp01(Mathf.Abs(t - half) / 0.22f) * ga;
                string ptx = fixNow ? PhaseFix : PhaseMistake; float pw = UiKit.Width(ptx, UiKit.HeavyItalic, 10f) + 22f * U1;
                float sk0 = UiKit.SlantW(stage.height, UiKit.SkewPanel);
                var pr = new Rect(clip.x + sk0 * 0.4f + 6f * U1, clip.y + 8f * U1, pw, 22f * U1);
                UiKit.Slant(pr, fixNow ? new Color(0.13f, 0.55f, 0.34f, pa) : new Color(0.80f, 0.20f, 0.15f, pa));
                UiKit.Text(pr, ptx, UiKit.HeavyItalic, 10f, new Color(1f, 1f, 1f, pa), TextAnchor.MiddleCenter);
                if (kind == 0)
                    UiKit.Text(new Rect(clip.center.x + 70f * U1, clip.y + 8f * U1, clip.xMax - clip.center.x - 80f * U1, 22f * U1), RealOnly, UiKit.Heavy,
                        UiKit.Fit(RealOnly, UiKit.Heavy, 7.4f, clip.xMax - clip.center.x - 80f * U1, 5.5f), new Color(1f, 0.66f, 0.12f, 0.95f * ga), TextAnchor.MiddleRight);
            }
            Hud(clip, t, A);
            if (pinS != null && fixNow)
                for (int j = 0; j < pinS.Length; j++)
                {
                    road.At(pinS[j], pinLat[j], out float a, out float b, out _); W2S(a, b, out a, out b);
                    Pill(a, b - 16f * U1, pinText[j], Color.white, 1f, 8.2f);
                }
            if (boardS != null)
                for (int j = 0; j < boardS.Length; j++)
                {
                    road.At(boardS[j], -(road.width * 0.5f + 3.5f), out float a, out float b, out _); W2S(a, b, out a, out b);
                    UiKit.Text(new Rect(a - 20f * U1, b - 10f * U1, 40f * U1, 20f * U1), boardText[j], UiKit.Heavy, 9f, new Color(0f, 0f, 0f, A), TextAnchor.MiddleCenter);
                }
            if (kind == 3) { Sample(bx, t, out float wx); Sample(by, t, out float wy); W2S(wx - 40f, wy - 4.2f, out float a, out float b); UiKit.Text(new Rect(a - 60f * U1, b - 8f * U1, 120f * U1, 16f * U1), "TOW ZONE  \u00b7  60 m", UiKit.Heavy, 7.6f, new Color(0.55f, 0.9f, 1f, 0.9f * A), TextAnchor.MiddleCenter); }
            for (int j = 0; j < calls.Length; j++)
            {
                var c = calls[j]; if (t < c.t0 || t > c.t1) continue;
                float a = Mathf.Clamp01((t - c.t0) / 0.15f) * Mathf.Clamp01((c.t1 - t) / 0.15f) * A;
                float px, py;
                if (c.at == 0 || c.at == 1)
                {
                    bool b = c.at == 1 && (rivals > 0 || gx != null);
                    float wx, wy;
                    if (b && rivals > 0) { Sample(bx, t, out wx); Sample(by, t, out wy); } else if (b) { Sample(gx, t, out wx); Sample(gy, t, out wy); } else { Sample(ax, t, out wx); Sample(ay, t, out wy); }
                    W2S(wx, wy, out px, out py); py += c.dy * 30f * U1;
                }
                else if (c.at == 6) { px = clip.center.x; py = clip.y + 44f * U1; }
                else if (c.at == 7) { px = clip.center.x; py = clip.y + 66f * U1; }   // (under the launch dots)
                else { HudAnchor(clip, c.at, out px, out py); if (c.at >= 2 && c.at <= 4) px += (UiKit.Width(c.text, UiKit.HeavyItalic, 9.5f) + 18f * U1) * 0.5f; }
                Pill(px, py, c.text, c.col, a, 9.5f);
            }
        }

        const string PhaseMistake = "MISTAKE", PhaseFix = "FIX", RealOnly = "REAL DIFFICULTY ONLY  \u00b7  EASY TO PRO HAVE TRACTION CONTROL";
        // a callout: the words in a dark pill, centred at (x, y), kept inside the stage
        void Pill(float x, float y, string s, Color c, float a, float size)
        {
            float U1 = UiKit.U(1f), w = UiKit.Width(s, UiKit.HeavyItalic, size) + 18f * U1, h = (size + 9f) * U1;
            x = Mathf.Clamp(x, st.x + UiKit.SlantW(st.height, UiKit.SkewPanel) + w * 0.5f, st.xMax - UiKit.SlantW(st.height, UiKit.SkewPanel) - w * 0.5f);
            y = Mathf.Clamp(y, st.y + h * 0.5f + 4f, st.yMax - h * 0.5f - 4f);
            var r = new Rect(x - w * 0.5f, y - h * 0.5f, w, h);
            UiKit.Rect(r, new Color(0.04f, 0.04f, 0.05f, 0.82f * a), 999f);
            UiKit.Text(r, s, UiKit.HeavyItalic, size, new Color(c.r, c.g, c.b, a), TextAnchor.MiddleCenter);
        }

        // the inputs bottom left: STEER (a bar, centre = straight), GAS, BRAKE; TOW (slipstream), OVERTAKE (overtaking)
        void HudAnchor(Rect clip, int at, out float x, out float y)
        {
            float U1 = UiKit.U(1f), bx0 = clip.x + 14f * U1, by1 = clip.yMax - 12f * U1;
            // (the words go right of the inputs panel, at the read-out's height; Pill keeps them left-aligned there)
            if (at == 2) { x = bx0 + 160f * U1; y = by1 - 12f * U1; }
            else if (at == 3) { x = bx0 + 160f * U1; y = by1 - 52f * U1; }
            else if (at == 4) { x = bx0 + 160f * U1; y = by1 - 32f * U1; }
            else { x = clip.xMax - 46f * U1; y = by1 - 30f * U1 - 26f * U1; }
        }
        void Hud(Rect clip, float t, float A)
        {
            float U1 = UiKit.U(1f), bx0 = clip.x + 14f * U1, by1 = clip.yMax - 12f * U1;
            Sample(steer, t, out float sv); Sample(gas, t, out float gv); Sample(brake, t, out float bv);
            var bg = new Color(0f, 0f, 0f, 0.55f * A);
            UiKit.Rect(new Rect(bx0 - 6f * U1, by1 - 70f * U1, 160f * U1, 76f * U1), bg, 8f);
            // steering
            var sr = new Rect(bx0, by1 - 16f * U1, 92f * U1, 8f * U1);
            UiKit.Rect(sr, new Color(1f, 1f, 1f, 0.15f * A), 4f);
            UiKit.Rect(new Rect(sr.center.x - 1f, sr.y - 2f * U1, 2f, sr.height + 4f * U1), new Color(1f, 1f, 1f, 0.4f * A));
            float mx = sr.center.x + Mathf.Clamp(sv, -1f, 1f) * sr.width * 0.5f;
            UiKit.Rect(new Rect(Mathf.Min(mx, sr.center.x), sr.y, Mathf.Abs(mx - sr.center.x), sr.height), new Color(1f, 1f, 1f, 0.85f * A), 4f);
            UiKit.Rect(new Rect(mx - 4f * U1, sr.y - 3f * U1, 8f * U1, sr.height + 6f * U1), new Color(1f, 1f, 1f, A), 3f);
            UiKit.Text(new Rect(bx0, by1 - 34f * U1, 92f * U1, 14f * U1), "STEER", UiKit.Heavy, 7f, new Color(1f, 1f, 1f, 0.6f * A), TextAnchor.MiddleCenter);
            // gas and brake
            Bar(new Rect(bx0 + 104f * U1, by1 - 58f * U1, 12f * U1, 48f * U1), gv, new Color(0.24f, 0.80f, 0.54f, A), "GAS", A);
            Bar(new Rect(bx0 + 126f * U1, by1 - 58f * U1, 12f * U1, 48f * U1), bv, new Color(1f, 0.28f, 0.2f, A), "BRK", A);
            // speed
            Sample(kmh, t, out float kv);
            UiKit.Text(new Rect(bx0, by1 - 66f * U1, 92f * U1, 26f * U1), KmhText(kv), UiKit.HeavyItalic, 15f, new Color(1f, 1f, 1f, A), TextAnchor.MiddleCenter);
            if (kind == 3)
            {
                Sample(aux, t, out float tw);
                var r = new Rect(clip.xMax - 112f * U1, by1 - 30f * U1, 98f * U1, 26f * U1);
                UiKit.Rect(r, bg, 6f);
                UiKit.Text(new Rect(r.x + 8f * U1, r.y, 30f * U1, r.height), "TOW", UiKit.Heavy, 7.5f, new Color(0f, 0.82f, 1f, A));
                var m = new Rect(r.x + 38f * U1, r.center.y - 4f * U1, r.width - 46f * U1, 8f * U1);
                UiKit.Rect(m, new Color(1f, 1f, 1f, 0.15f * A), 4f);
                UiKit.Rect(new Rect(m.x, m.y, Mathf.Max(m.height, m.width * tw), m.height), new Color(0f, 0.82f, 1f, A), 4f);
            }
            if (kind == 7)
            {
                Sample(aux, t, out float ot);
                float s = 34f * U1; var r = new Rect(clip.xMax - 46f * U1 - s * 0.5f, by1 - 30f * U1 - s * 0.5f, s, s);
                float pulse = ot > 0.5f && ot < 1.5f ? 0.5f + 0.5f * Mathf.Sin(t * 14f) : 0f;
                Color pc = new Color(0.66f, 0.33f, 0.97f, A);
                UiKit.Rect(r, ot < 0.5f ? new Color(0.3f, 0.3f, 0.33f, 0.8f * A) : ot > 1.5f ? pc : Color.Lerp(new Color(0.3f, 0.2f, 0.4f, A), pc, pulse), 999f);
                UiKit.Text(new Rect(r.x - 20f * U1, r.yMax + 2f * U1, r.width + 40f * U1, 12f * U1), "OVERTAKE", UiKit.Heavy, 6.8f, new Color(1f, 1f, 1f, 0.8f * A), TextAnchor.MiddleCenter);
            }
        }
        void Bar(Rect r, float v, Color c, string label, float A)
        {
            float U1 = UiKit.U(1f);
            UiKit.Rect(r, new Color(1f, 1f, 1f, 0.15f * A), 3f);
            float h = r.height * Mathf.Clamp01(v);
            if (h > 1f) UiKit.Rect(new Rect(r.x, r.yMax - h, r.width, h), c, 3f);
            UiKit.Text(new Rect(r.x - 8f * U1, r.yMax + 1f * U1, r.width + 16f * U1, 10f * U1), label, UiKit.Heavy, 6f, new Color(1f, 1f, 1f, 0.6f * A), TextAnchor.MiddleCenter);
        }
        // the five red lights, top middle
        void StartLights(Rect clip, float t)
        {
            float U1 = UiKit.U(1f), d = 16f * U1, gap = 6f * U1, w = 5f * d + 4f * gap, x = clip.center.x - w * 0.5f, y = clip.y + 10f * U1;
            UiKit.Rect(new Rect(x - 8f * U1, y - 5f * U1, w + 16f * U1, d + 10f * U1), new Color(0f, 0f, 0f, 0.7f), 6f);
            int lit = t >= lightsOut ? 0 : Mathf.Clamp(Mathf.FloorToInt((t - lightFirst) / lightStep) + 1, 0, 5);
            for (int i = 0; i < 5; i++)
                UiKit.Rect(new Rect(x + i * (d + gap), y, d, d), i < lit ? new Color(1f, 0.12f, 0.08f) : new Color(0.22f, 0.22f, 0.25f), 999f);
        }

        // the launch dots (RaceHud, Dec 19: from ~1 s before lights out the dash's 15 shift dots show the launch: the dim
        // green dots the best revs, ~72 % of the grid's top revs; the fill the held revs, green in the band, red over, white under)
        void LaunchDots(Rect clip, float t, float tl)
        {
            float a = Sm(lightsOut - 1.35f, lightsOut - 1.15f, tl) * (1f - Sm(lightsOut + 0.2f, lightsOut + 0.45f, tl)) * ga;
            if (a <= 0.01f) return;
            Sample(gas, t, out float revs);
            float U1 = UiKit.U(1f), d = 9f * U1, gap = 3.5f * U1, w = 15f * d + 14f * gap, x = clip.center.x - w * 0.5f, y = clip.y + 38f * U1;
            UiKit.Rect(new Rect(x - 6f * U1, y - 4f * U1, w + 12f * U1, d + 8f * U1), new Color(0f, 0f, 0f, 0.7f * a), 6f);
            for (int i = 0; i < 15; i++)
            {
                float u = (i + 0.5f) / 15f; bool band = u > 0.62f && u < 0.82f, lit = u <= revs;
                Color c = lit ? (band ? new Color(0.24f, 0.9f, 0.5f) : u >= 0.82f ? new Color(1f, 0.22f, 0.16f) : Color.white) : band ? new Color(0.12f, 0.36f, 0.22f) : new Color(0.22f, 0.22f, 0.25f);
                UiKit.Rect(new Rect(x + i * (d + gap), y, d, d), new Color(c.r, c.g, c.b, a), 999f);
            }
        }

        static string[] kmhTexts;
        static string KmhText(float v)
        {
            if (kmhTexts == null) { kmhTexts = new string[400]; for (int i = 0; i < kmhTexts.Length; i++) kmhTexts[i] = i + " km/h"; }
            return kmhTexts[Mathf.Clamp(Mathf.RoundToInt(v), 0, kmhTexts.Length - 1)];
        }
    }
}
