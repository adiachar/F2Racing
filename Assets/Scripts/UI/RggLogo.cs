// RggLogo.cs — the approved RGG logo (Adi, Dec 17: "this logo in every game start ... the logo and the text should take
// its time ... loading screens should use the loading animation ... all menus should use this design for the top left
// game names"). From the logo kit (/mnt/project-files/logo-new/rgg-logo-kit, 5_animation/logo_animation.json); every
// number below is in rgg_letters.png pixels (1024 wide), as the json gives them.
//
//   Intro(...)    the game start, at the speed of the cut Adi approved ("use the original logo intro speed", Dec 17): the
//                 red car and its two dashes cross in 0.9 s through the racing-line slot, drawing RGG as they pass, and
//                 brake into the spot after the last G; REAL, GRID, GP rise out from under their baseline; it holds a
//                 second longer than that cut; fade (4.2 s, a tap skips from 2 s).
//   Loading(...)  RGG only. once: the car and dashes launch away to the right (0.6 s; the circuit is built in one
//                 blocking step right after, so a loop would only freeze). Else the 1.7 s lap, for a screen that waits.
//   Symbol(...)   RGG + dashes alone, for the menus' top left (Adi, Dec 17: "only the RGG logo in menus").
//   Tick(...)     the animations' clock: real time, at most 1/30 s a frame, so a slow frame never makes them jump.
//
// Quality and cost: the PNGs ship as raw bytes (Resources/Ui/Rgg*.bytes) and are decoded once into RGBA32 with mipmaps,
// so they are exactly the kit's pixels (no texture compression on the logo's sharp edges) and stay sharp at any size.
// The letters and the name (~2 MB) live only while the intro or a loading screen is up (Release frees them); the
// symbol (0.4 MB) stays. Per frame: 3 textured quads, 3 slanted quads and one cover quad; no allocations.
using UnityEngine;

public static class RggLogo
{
    // ---- the kit's numbers (logo_animation.json)
    const float Unit = 28.6914f, LW = 1024f, LH = 349f, Lean = 0.212557f;
    const float SlotY = 97.64f, SlotH = 35.86f;
    static readonly float[] PieceX = { 1029.91f, 1180.54f, 1288.13f }, PieceW = { 122.39f, 79.35f, 43.49f };   // car, dash, dash (left to right)
    const float Park = 1288.13f + 43.49f;                 // the front (smallest) piece's right end, parked
    const float NameX = -46.29f, NameY = 416.03f, NameW = 982f, NameH = 151f, NameBase = 148.05f, NameCap = 146.05f;
    static readonly float[] WordX = { 0f, 372.76f, 767.41f, 982f };
    static readonly Vector2 CentreStack = new Vector2(488.85f, 283.04f), CentreRgg = new Vector2(512f, 174.15f);
    const float StackW = 1331.62f - NameX, StackH = NameY + NameH;   // the stacked lockup's box (dashes and name included)
    public static readonly Color Red = new Color32(0xFF, 0x3A, 0x1E, 0xFF), Bg = new Color32(0, 0, 0, 0xFF);   // (Adi, Dec 17: "plain pitch black background ... very cinematic"; the kit's charcoal was #16181D)

    // ---- timelines (s)
    public const float IntroSecs = 4.2f, IntroFade = 3.9f, IntroSkipFrom = 2.0f, LapSecs = 1.7f, LaunchSecs = 0.6f;

    // the animations' clock. t < 0: not started (the first call sets 0, so the frame that decodes the textures costs no
    // time). A test build's page may ask for a fixed 1/60 s a frame (?logostep=1: a film of it then has its true speed).
    static int stepAsked = -1;
    public static void Tick(ref float t, ref int frame)
    {
        if (Event.current == null || Event.current.type != EventType.Repaint || frame == Time.frameCount) return;
        frame = Time.frameCount;
        if (stepAsked < 0) { string u = Application.absoluteURL; stepAsked = u != null && u.IndexOf("logostep=1", System.StringComparison.Ordinal) >= 0 ? 1 : 0; }
        if (t < 0f) t = 0f; else t += stepAsked == 1 ? 1f / 60f : Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
    }
    public static bool Ready => Big();

    static Texture2D letters, name, symbol;
    static Texture2D Load(string res)
    {
        var ta = Resources.Load<TextAsset>(res); if (ta == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = res, hideFlags = HideFlags.HideAndDontSave };
        if (!t.LoadImage(ta.bytes, true)) { Object.Destroy(t); t = null; }
        else { t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.anisoLevel = 1; }
        Resources.UnloadAsset(ta);
        return t;
    }
    static bool Big() { if (letters == null) letters = Load("Ui/RggLetters"); if (name == null) name = Load("Ui/RggName"); return letters != null; }
    // the intro's and the loading screens' textures, freed once neither is up (the caller says when)
    public static void Release()
    {
        if (letters != null) { Object.Destroy(letters); letters = null; }
        if (name != null) { Object.Destroy(name); name = null; }
    }

    static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    static float Seg(float t, float a, float b) => Clamp01((t - a) / (b - a));
    static float OutQuad(float u) => 1f - (1f - u) * (1f - u);
    static float OutCubic(float u) { float v = 1f - u; return 1f - v * v * v; }
    static float InCubic(float u) => u * u * u;

    // a piece's alpha by how far inside the screen it is (fades over 5 units at either edge); x in letters px
    static float EdgeAlpha(float x0, float x1, float vl, float vr) => Clamp01((x1 - (vl - 2f * Unit)) / (5f * Unit)) * Clamp01(((vr + Unit) - x0) / (5f * Unit));

    // the three pieces: f(t) = the front piece's right end (letters px); piece k (0 = front) follows dl s later and stretches
    // back to where it was st s earlier. o, k: letters px -> screen (x = o.x + px * k)
    static void Pieces(float t, int mode, Vector2 o, float k, float vl, float vr, float alpha)
    {
        float dl = mode == 0 ? 0.050f : 0.045f, st = mode == 0 ? 0.040f : 0.030f;
        for (int q = 0; q < 3; q++)
        {
            int i = 2 - q;                                            // q = 0: the front (rightmost) piece
            float back = Park - (PieceX[i] + PieceW[i]);
            float r = F(t - q * dl, mode, vl, vr) - back, rb = F(t - q * dl - st, mode, vl, vr) - back;
            float x1 = r, x0 = Mathf.Min(r, rb) - PieceW[i];
            float a = EdgeAlpha(x0, x1, vl, vr) * alpha;
            if (a < 0.002f) continue;
            UiKit.Slant(new Rect(o.x + x0 * k, o.y + SlotY * k, (x1 - x0) * k, SlotH * k), new Color(Red.r, Red.g, Red.b, a));
        }
    }
    // mode 0: the intro; 1: the loading lap; 2: the loading launch (once)
    static float F(float t, int mode, float vl, float vr)
    {
        float start = vl - 6f * Unit;
        if (t < 0f) t = 0f;
        if (mode == 0) return Mathf.Lerp(start, Park, OutQuad(Seg(t, 0.12f, 1.02f)));
        if (mode == 2) return Mathf.Lerp(Park, vr + 40f * Unit, InCubic(Seg(t, 0.08f, LaunchSecs)));
        float u = t % LapSecs;
        if (u < 0.85f) return u < 0.25f ? Park : Mathf.Lerp(Park, vr + 40f * Unit, InCubic(Seg(u, 0.25f, 0.85f)));
        return Mathf.Lerp(start, Park, OutCubic(Seg(u, 0.92f, 1.62f)));
    }

    // ---- the game start: the stacked lockup centred on its text in r (the screen), t s in
    public static void Intro(Rect r, float t)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        UiKit.Rect(r, Bg);
        if (!Big()) return;
        // (Adi, Dec 18: slightly smaller, ~80 %; Dec 19: ~30 % smaller again) and, while it holds, a slow push-in
        float k = Mathf.Min(r.width * 0.36f / StackW, r.height * 0.27f / StackH) * (1f + 0.035f * OutQuad(Seg(t, 1.0f, IntroSecs)));
        var o = new Vector2(r.center.x - CentreStack.x * k, r.center.y - CentreStack.y * k);
        float vl = (r.x - o.x) / k, vr = (r.xMax - o.x) / k;
        float alpha = 1f - Seg(t, IntroFade, IntroSecs);
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        // RGG, drawn by the car: shown left of a 12 degree edge 1.5 units behind its nose, the rest covered by the background
        float edge = F(t, 0, vl, vr) - 1.5f * Unit;
        if (edge > 0f)
        {
            GUI.DrawTexture(new Rect(o.x, o.y, LW * k, LH * k), letters, ScaleMode.StretchToFill, true);
            if (edge < LW + LH * Lean)
            {
                float ex = o.x + edge * k - LH * Lean * k;   // the cover's bottom-left: its left edge leans like the letters
                UiKit.Slant(new Rect(ex, o.y - 2f, o.x + LW * k + 4f - ex + LH * Lean * k, LH * k + 4f), Bg, 12f, true, false);
            }
        }
        Trail(t, o, k, vl, vr);
        Pieces(t, 0, o, k, vl, vr, 1f);
        // REAL, GRID, GP rise from under their baseline, one after another
        if (name != null && t > 0.8f)
        {
            float nx = o.x + NameX * k, ny = o.y + NameY * k, clipY = o.y + (NameY + NameBase) * k + 0.15f * Unit * k;
            GUI.BeginClip(new Rect(0f, 0f, r.xMax + 1f, clipY));
            for (int w = 0; w < 3; w++)
            {
                float u = OutCubic(Seg(t, 0.80f + 0.09f * w, 1.20f + 0.09f * w)); if (u <= 0f) continue;
                float x0 = WordX[w], x1 = WordX[w + 1], dy = (1f - u) * 1.25f * NameCap * k;
                GUI.DrawTextureWithTexCoords(new Rect(nx + x0 * k, ny + dy, (x1 - x0) * k, NameH * k), name, new Rect(x0 / NameW, 0f, (x1 - x0) / NameW, 1f), true);
            }
            GUI.EndClip();
            // (Dec 19) a thin red line under the name, growing from the middle out
            float lu = OutCubic(Seg(t, 1.35f, 1.85f));
            if (lu > 0f)
            {
                float cx = nx + NameW * k * 0.5f, half = NameW * k * 0.5f * lu;
                UiKit.Rect(new Rect(cx - half, clipY + 0.55f * Unit * k, half * 2f, Mathf.Max(1.5f, 0.12f * Unit * k)), new Color(Red.r, Red.g, Red.b, alpha));
            }
        }
        GUI.color = oc;
        // (Dec 19) one shine across the whole logo, RGG and then the name, once everything has landed
        if (t > ShineFrom && t < ShineTo && name != null && ShineMat() != null)
        {
            float u = Seg(t, ShineFrom, ShineTo - 0.05f);
            float x0 = o.x + NameX * k, x1 = o.x + (Park + 2f * Unit) * k, hgt = StackH * k, slant = 0.35f, wid = x1 - x0;
            // the band's centre along x - y * slant (GUI px), from left of the logo to past its right
            float c0 = x0 - (o.y + hgt) * slant - 0.25f * wid, c1 = x1 - o.y * slant + 0.25f * wid;
            shineMat.SetVector(BandId, new Vector4(Mathf.Lerp(c0, c1, u), 0.12f * wid, slant, 0.75f * alpha));
            var lr = new Rect(o.x, o.y, LW * k, LH * k); shineMat.SetVector(RectId, new Vector4(lr.x, lr.y, lr.width, lr.height));
            Graphics.DrawTexture(lr, letters, shineMat);
            var nr = new Rect(o.x + NameX * k, o.y + NameY * k, NameW * k, NameH * k); shineMat.SetVector(RectId, new Vector4(nr.x, nr.y, nr.width, nr.height));
            Graphics.DrawTexture(nr, name, shineMat);
        }
    }
    const float ShineFrom = 1.5f, ShineTo = 2.6f;
    static Material shineMat; static int shineTried; static readonly int BandId = Shader.PropertyToID("_Band"), RectId = Shader.PropertyToID("_Rect");
    static Material ShineMat()
    {
        if (shineMat == null && shineTried == 0)
        {
            shineTried = 1;
            var sh = Resources.Load<Shader>("Ui/RggShine");
            if (sh != null && sh.isSupported) shineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        }
        return shineMat;
    }
    // (Dec 19) a red light trail behind the car while it draws RGG: a few slanted strips, fading back
    static void Trail(float t, Vector2 o, float k, float vl, float vr)
    {
        int i = 2; float back = Park - (PieceX[i] + PieceW[i]);
        float r = F(t, 0, vl, vr) - back - PieceW[i] * 0.4f, tail = F(t - 0.22f, 0, vl, vr) - back - PieceW[i];
        float sp = Clamp01((r - tail) / (8f * Unit));
        if (sp < 0.02f) return;
        const int N = 6; float w = (r - tail) / N;
        for (int q = 0; q < N; q++)
        {
            float a = 0.45f * sp * (q + 1f) / N * EdgeAlpha(tail + q * w, tail + (q + 1) * w, vl, vr);
            if (a < 0.003f) continue;
            UiKit.Slant(new Rect(o.x + (tail + q * w) * k, o.y + (SlotY + SlotH * 0.2f) * k, w * k + 1f, SlotH * 0.6f * k), new Color(Red.r, Red.g, Red.b, a));
        }
    }

    // ---- the credits' top: the stacked lockup (RGG, the dashes parked, REAL GRID GP), its text centred on cx, h px tall
    public static float StackedWidth(float h) => StackW * h / StackH;
    public static void Stacked(float cx, float top, float h, float alpha)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!Big() || name == null) return;
        float k = h / StackH;
        var o = new Vector2(cx - CentreStack.x * k, top - 0f);
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        GUI.DrawTexture(new Rect(o.x, o.y, LW * k, LH * k), letters, ScaleMode.StretchToFill, true);
        GUI.DrawTexture(new Rect(o.x + NameX * k, o.y + NameY * k, NameW * k, NameH * k), name, ScaleMode.StretchToFill, true);
        GUI.color = oc;
        for (int i = 0; i < 3; i++) UiKit.Slant(new Rect(o.x + PieceX[i] * k, o.y + SlotY * k, PieceW[i] * k, SlotH * k), new Color(Red.r, Red.g, Red.b, oc.a * alpha));
    }

    // ---- loading screens: RGG only (no name), the letters centred at c, h px tall; the car launches (once) or laps
    public static void Loading(Vector2 c, float h, float t, Rect screen, bool once)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!Big()) return;
        float k = h / LH;
        var o = new Vector2(c.x - CentreRgg.x * k, c.y - CentreRgg.y * k);
        GUI.DrawTexture(new Rect(o.x, o.y, LW * k, LH * k), letters, ScaleMode.StretchToFill, true);
        Pieces(t, once ? 2 : 1, o, k, (screen.x - o.x) / k, (screen.xMax - o.x) / k, 1f);
    }

    // ---- the menus' top left: RGG + dashes alone (the kit's 1_symbol, 512 px), h px tall
    const float SymU0 = 2f / 512f, SymU1 = 510f / 512f, SymV0 = 2f / 136f, SymV1 = 134f / 136f, SymAspect = 508f / 132f;
    public static float SymbolWidth(float h) => h * SymAspect;
    public static void Symbol(Rect r, float alpha = 1f)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (symbol == null) { symbol = Load("Ui/RggSymbol"); if (symbol == null) return; }
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        GUI.DrawTextureWithTexCoords(r, symbol, new Rect(SymU0, 1f - SymV1, SymU1 - SymU0, SymV1 - SymV0), true);
        GUI.color = oc;
    }
}
