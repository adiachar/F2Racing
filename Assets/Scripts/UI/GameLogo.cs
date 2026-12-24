// GameLogo.cs — the game's logo (Adi, Dec 24: "use that marker thing as the logo itself ... first real appears, then
// grid, then GP ... don't use that RGG logo anywhere"): REAL / GRID stacked, GP on a slanted plate below, all on one
// 10 degree slant. From the logo kit (/mnt/project-files/logo-new/realgridgp-logo-kit-v2, 4_animation/logo_animation.json);
// every number below is in the kit's stacked frame (1024 x 738 px), as the json gives them.
//
//   Intro(...)    the game start: REAL rises, then GRID, then the plate drives in from the left and GP rises on it
//                 (done at 2.3 s, holds to 5.0 s, fades by 5.35 s; a tap skips from 3 s). Slow on purpose.
//   Stacked(...)  the logo standing still (the credits' top).
//   Loading(...)  the logo standing still with a light band running through the plate every 1.6 s.
//   Line(...)     the one-line logo (REAL GRID + GP plate) for the menus' top left.
//   Tick(...)     the animations' clock: real time, at most 1/30 s a frame, so a slow frame never makes them jump.
//
// Quality and cost: the PNGs ship as raw bytes (Resources/Ui/Logo*.bytes), white on transparent, decoded once into
// RGBA32 with mipmaps and tinted when drawn. The plate is a UiKit.Slant quad in the team colour (UiKit.Team, the
// buttons' accent). The three words (~2.4 MB) live only while the intro, the credits or a loading screen is up, the
// one-line logo (0.45 MB) only in the menus: Release frees them all before a session. Per frame: 3 textured quads and
// the plate (+ the band while loading, + the background in the intro); no allocations.
using UnityEngine;

public static class GameLogo
{
    // ---- the kit's numbers (logo_animation.json)
    const float FW = 1024f, FH = 738f, LeanTan = 0.176327f, LeanDeg = 10f;
    const float RealX = 90.36f, RealY = 0f, RealW = 934f, RealH = 190f, RealClip = 209.75f;
    const float GridX = 56.11f, GridY = 226.18f, GridW = 930f, GridH = 197f, GridClip = 439.17f;
    const float GpX = 224.01f, GpY = 499.99f, GpW = 502f, GpH = 197f;
    const float PlateX = 2f, PlateY = 461.36f, PlateW = 941.25f, PlateH = 273.82f, PlateBase = 892.97f;
    const float Rise = 251.62f, CentreX = 512f, CentreY = 368.59f;
    const float BandLen = 232.17f;
    public static readonly Color Ink = new Color32(0xEC, 0xEA, 0xE6, 0xFF), Bg = new Color32(0x14, 0x15, 0x17, 0xFF);

    // ---- timelines (s)
    public const float IntroSecs = 5.35f, IntroFade = 5.0f, IntroSkipFrom = 3.0f, LoopSecs = 1.6f;
    const float IntroHeight = 0.4667f;                       // the logo's height as a share of the screen's
    public const float LoadingHeight = 0.2707f;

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

    static Texture2D real, grid, gp, line;
    static Texture2D Load(string res)
    {
        var ta = Resources.Load<TextAsset>(res); if (ta == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = res, hideFlags = HideFlags.HideAndDontSave };
        if (!t.LoadImage(ta.bytes, true)) { Object.Destroy(t); t = null; }
        else { t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.anisoLevel = 1; }
        Resources.UnloadAsset(ta);
        return t;
    }
    static bool Big()
    {
        if (real == null) real = Load("Ui/LogoReal");
        if (grid == null) grid = Load("Ui/LogoGrid");
        if (gp == null) gp = Load("Ui/LogoGp");
        return real != null && grid != null && gp != null;
    }
    // every logo texture, freed before a session (the caller says when): nothing of the logo is in memory in a race
    public static void Release()
    {
        if (real != null) { Object.Destroy(real); real = null; }
        if (grid != null) { Object.Destroy(grid); grid = null; }
        if (gp != null) { Object.Destroy(gp); gp = null; }
        if (line != null) { Object.Destroy(line); line = null; }
    }

    static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    static float Seg(float t, float a, float b) => Clamp01((t - a) / (b - a));
    static float OutCubic(float u) { float v = 1f - u; return 1f - v * v * v; }
    static float OutQuart(float u) { float v = 1f - u; v *= v; return 1f - v * v; }
    static float InOut(float u) { if (u < 0.5f) return 4f * u * u * u; float v = -2f * u + 2f; return 1f - v * v * v * 0.5f; }

    static void Tex(Texture2D tex, float x, float y, float w, float h, Color c)
    {
        GUI.DrawTexture(new Rect(x, y, w, h), tex, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(c), 0f, 0f);
    }

    // ---- the game start: the logo's centre on the centre of r (the screen), t s in
    public static void Intro(Rect r, float t)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        UiKit.Rect(r, Bg);
        if (!Big()) return;
        float k = Mathf.Min(r.height * IntroHeight / FH, r.width * 0.62f / FW);
        float ox = r.center.x - CentreX * k, oy = r.center.y - CentreY * k;
        float alpha = 1f - Seg(t, IntroFade, IntroSecs);
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        // REAL, then GRID: each rises out of the gap under it, sliding along the slant (lower = further left)
        float u = OutCubic(Seg(t, 0.35f, 1.05f));
        if (u > 0f)
        {
            float d = (1f - u) * Rise;
            GUI.BeginClip(new Rect(0f, 0f, r.xMax + 1f, oy + RealClip * k));
            Tex(real, ox + (RealX - d * LeanTan) * k, oy + (RealY + d) * k, RealW * k, RealH * k, Ink);
            GUI.EndClip();
        }
        u = OutCubic(Seg(t, 0.75f, 1.45f));
        if (u > 0f)
        {
            float d = (1f - u) * Rise;
            GUI.BeginClip(new Rect(0f, 0f, r.xMax + 1f, oy + GridClip * k));
            Tex(grid, ox + (GridX - d * LeanTan) * k, oy + (GridY + d) * k, GridW * k, GridH * k, Ink);
            GUI.EndClip();
        }
        // the plate drives in from the left screen edge: its front edge leads, its back edge follows 0.085 s later
        if (t > 1.2f)
        {
            float off = (r.x - ox) / k - PlateW - 8f;                // the plate's left when it is fully off the screen
            float front = Mathf.Lerp(off + PlateW, PlateX + PlateW, OutQuart(Seg(t, 1.2f, 1.95f)));
            float back = Mathf.Lerp(off, PlateX, OutQuart(Seg(t, 1.285f, 2.035f)));
            UiKit.Slant(new Rect(ox + back * k, oy + PlateY * k, (front - back) * k, PlateH * k), UiKit.Team, LeanDeg);
        }
        // GP rises on the plate
        u = OutCubic(Seg(t, 1.8f, 2.3f));
        if (u > 0f)
        {
            float d = (1f - u) * PlateH, top = oy + PlateY * k;
            GUI.BeginClip(new Rect(0f, top, r.xMax + 1f, PlateH * k));
            Tex(gp, ox + (GpX - d * LeanTan) * k, oy + (GpY + d) * k - top, GpW * k, GpH * k, Color.white);
            GUI.EndClip();
        }
        GUI.color = oc;
    }

    // ---- the logo standing still, centred on cx, h px tall (the whole frame: REAL's top to the plate's bottom)
    public static float StackedWidth(float h) => FW * h / FH;
    public static void Stacked(float cx, float top, float h, float alpha) => Still(cx, top, h, alpha, -1f);
    static void Still(float cx, float top, float h, float alpha, float band)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!Big()) return;
        float k = h / FH, ox = cx - CentreX * k, oy = top;
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        Tex(real, ox + RealX * k, oy + RealY * k, RealW * k, RealH * k, Ink);
        Tex(grid, ox + GridX * k, oy + GridY * k, GridW * k, GridH * k, Ink);
        UiKit.Slant(new Rect(ox + PlateX * k, oy + PlateY * k, PlateW * k, PlateH * k), UiKit.Team, LeanDeg);
        if (band >= 0f)
        {
            // a light band through the plate, under the letters: x values at the plate's bottom edge, kept inside it
            float span = PlateBase + BandLen;
            float front = Mathf.Min(PlateX + PlateBase, PlateX + span * InOut(Seg(band, 0f, 0.78f)));
            float back = Mathf.Max(PlateX, PlateX - BandLen + span * InOut(Seg(band, 0.10f, 0.88f)));
            if (front - back > 1f) UiKit.Slant(new Rect(ox + back * k, oy + PlateY * k, (front - back + PlateW - PlateBase) * k, PlateH * k), Color.Lerp(UiKit.Team, Color.white, 0.30f), LeanDeg);   // (opaque: a see-through slant shows its own seams)
        }
        Tex(gp, ox + GpX * k, oy + GpY * k, GpW * k, GpH * k, Color.white);
        GUI.color = oc;
    }

    // ---- loading screens: the same logo, centred at c, h px tall, standing still; the band loops every 1.6 s
    public static void Loading(Vector2 c, float h, float t)
    {
        float u = t <= 0f ? 0f : (t % LoopSecs) / LoopSecs;
        Still(c.x, c.y - h * 0.5f, h, Clamp01(t / 0.25f), u);
    }

    // ---- the menus' top left: REAL GRID and GP on its plate in one line (the kit's 2_one_line, 88 px tall), h px tall.
    // One texture, two draws: the plate (kept white at the texture's right end, tinted the team colour), then the words
    // over it (REAL GRID in the logo's soft white, GP in white, as stored). tint: white, or the press colour.
    const float LW = 768f, LH = 88f, TW = 970f, LPlateX = 566f, LPlateW = 202f;
    public static float LineWidth(float h) => h * LW / LH;
    public static bool Line(float x, float y, float h, Color tint)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return line != null;
        if (line == null) { line = Load("Ui/LogoLine"); if (line == null) return false; }
        float k = h / LH; var oc = GUI.color;
        GUI.color = UiKit.TintOf(UiKit.Team);
        GUI.DrawTextureWithTexCoords(new Rect(x + LPlateX * k, y, LPlateW * k, h), line, new Rect(LW / TW, 0f, LPlateW / TW, 1f), true);
        GUI.color = new Color(oc.r * tint.r, oc.g * tint.g, oc.b * tint.b, oc.a * tint.a);
        GUI.DrawTextureWithTexCoords(new Rect(x, y, LW * k, h), line, new Rect(0f, 0f, LW / TW, 1f), true);
        GUI.color = oc;
        return true;
    }
}
