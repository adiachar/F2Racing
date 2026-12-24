// UiKit.cs — the shared drawing kit of every screen, drawn with IMGUI. Two looks, one kit:
//  * SOFT DARK ("F · Soft dark": Option B's structure and shapes, quiet, with no big pure-white areas), the front end
//    (Home, Play steps, Driver, Settings and pause, career pages, Loading, Results, Qualifying results): a lifted black
//    page (#16171B), dark grey surfaces (#212328 tiles, cards, the nav pill), #34363C rules, off-white text (#E4E4E7;
//    #9D9DA4 / #8C8C93 secondary) and ONE accent: the team red #E10600 (or the player's team colour, MenuUI.SyncAccent),
//    used only for the primary button, the brand's slash, the number's bar and small "selected" marks. Shapes lean like
//    italics (parallelograms, skewX -12°; tall panels -8°): the primary button is a slanted accent block with white
//    ExtraBold Italic capitals and an arrow, secondary actions raised grey slanted blocks (#3A3C43), step tabs and tiles
//    dark grey slanted blocks, the chosen item raised grey (#3A3C43; a big panel #2E3036) with off-white text; the nav
//    is a dark pill with the page's item a raised grey pill. Typeface Archivo (SIL OFL 1.1,
//    Assets/Resources/Fonts/OFL-Archivo.txt): ExtraBold Italic for titles, buttons and big numbers, Regular / SemiBold /
//    ExtraBold for the rest. Only tiny indicators may be tinted (gains green, losses orange). Home has two thin livery
//    lines right of the 3D driver (the accent and mid grey) and a dark grey floor ellipse under him (MenuStripes.cs).
//  * GLASS, the in-race HUD and captions drawn over the 3D view (RaceHud.cs, TeamRadio.cs, PreRace.cs...): dark glass,
//    Titillium Web (OFL), kept as it was for readability over the moving picture. The race HUD uses none of the
//    front end's tokens below.
// Layout unit U(1) = 1/390 of the screen height (the mockups are drawn on a 1200 x 540 artboard: 1 px = 0.72 units).
//
// Use (front end):  var f = UiKit.PaperFrame();  UiKit.PaperPage();  int nav = UiKit.Masthead(f, UiKit.NavPlay);
//               UiKit.Text(r, "PARKSIDE", UiKit.HeavyItalic, 26f, UiKit.Fg);  if (UiKit.BlackButton(r, "Race")) ...
// Fonts can be null on a platform where a .ttf failed to import; every helper then falls back (Archivo -> Titillium ->
// the default font). Everything here is allocation-free per frame once warmed up: styles, caps strings and the few
// textures (slant edges, icons; made once) are cached. Fade groups with PushAlpha / PopAlpha (every helper multiplies
// GUI.color).
using System.Collections.Generic;
using UnityEngine;

public static class UiKit
{
    // ---------- units and safe area ----------
    // Screen.height is an engine call and the HUD asks for the scale ~1000 times a frame: GameManager refreshes it at the
    // start of Update and of OnGUI (Refresh); read directly while it has not run yet
    static float kScale;
    public static void Refresh() { kScale = Screen.height / 390f; }
    public static float K { get { if (kScale <= 0f) kScale = Screen.height / 390f; return kScale; } }
    public static float U(float v) => v * K;

    // the screen area not covered by notches / rounded corners, in GUI coordinates (y down)
    public static Rect Safe
    {
        get
        {
            var s = Screen.safeArea;
            return new Rect(s.x, Screen.height - s.yMax, s.width, s.height);
        }
    }

    static Color Hex(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    public static Color A(Color c, float a) { c.a *= a; return c; }

    // ---------- SOFT DARK palette (front end) ----------
    // No big pure-white areas (Adi: white on black hurts the eyes): a lifted black page, dark grey surfaces, off-white
    // text. Contrast on the page: Fg 14:1, InkSub 6.6:1, InkMuted 5.6:1 (captions only), GoodInk 8.6:1, BadInk 6.9:1;
    // Fg on a Chosen block 9.8:1; white on Red 4.6:1 (the accent is only used for bold capitals and marks).
    public static readonly Color Paper = Hex(0x16171B);          // the page (also the 3D studio's clear colour)
    public static readonly Color Fg = Hex(0xE4E4E7);             // text and icons (never pure white for body text)
    public static readonly Color Ink = Hex(0x111111);            // dark ink: kept for race-side captions (PreRace); the menus use Fg
    public static readonly Color InkSub = Hex(0x9D9DA4);         // secondary text
    public static readonly Color InkMuted = Hex(0x8C8C93);       // captions, hints, credits
    public static readonly Color InkSoft = Hex(0xBDBDC4);        // secondary text on a card or a chosen block
    public static readonly Color PaperTrack = Hex(0x34363C);     // rules, meter tracks, quiet row dividers
    public static readonly Color RuleStrong = Hex(0x5A5C63);     // the rule under a table's heads; Home's grey livery line
    public static readonly Color Chip = Hex(0x212328);           // surfaces: tiles, the nav pill, step tabs, plates, cards
    public static readonly Color ChipHi = Hex(0x2A2C32);         // a surface while pressed
    public static readonly Color Chosen = Hex(0x3A3C43);         // the chosen item: nav / tab pills, step tab, chips, black blocks
    public static readonly Color ChosenHi = Hex(0x44464D);       // a chosen block while pressed
    public static readonly Color ChosenPanel = Hex(0x2E3036);    // a big chosen panel (mode, team cell)
    public static readonly Color PaperTint = Hex(0xFFFFFF, 0.06f); // pressed
    public static readonly Color PlayerTint = Hex(0x2A2C32);     // the player's row in a table (with a small accent mark)
    public static readonly Color Red = Hex(0xE10600);            // the brand red
    public static Color RedOnInk => Color.Lerp(Team, Color.white, 0.24f); // the accent, a touch lighter: kickers on a dark card
    public static Color Team = Red;                              // THE accent (MenuUI sets it: the player's team colour or red)
    public static readonly Color GoodInk = Hex(0x3CCB8A);        // tiny indicators only: gains (an up arrow, +n)
    public static readonly Color BadInk = Hex(0xFF7A45);         // tiny indicators only: losses, penalties
    public static readonly Color PaperShadow = Hex(0x000000, 0.18f);

    // safety grade S6 S5 S4 -> good, S3 -> text, S2 S1 -> bad (Progression.Grades order): text colours
    public static Color PaperGrade(int g) => g <= 2 ? GoodInk : g == 3 ? Fg : BadInk;

    // ---------- GLASS palette (in-race HUD and captions only; the front end does not use these) ----------
    public static readonly Color Base = new Color(0.071f, 0.078f, 0.094f, 1f);           // #121418 charcoal
    public static readonly Color Surface = new Color(0.098f, 0.106f, 0.125f, 0.92f);
    public static readonly Color SurfaceHi = new Color(0.135f, 0.145f, 0.168f, 0.95f);
    public static readonly Color PanelCol = new Color(0.086f, 0.094f, 0.112f, 0.90f);
    public static readonly Color PanelHi = SurfaceHi;
    public static readonly Color Line = new Color(1f, 1f, 1f, 0.08f);
    public static readonly Color TextCol = new Color(0.94f, 0.945f, 0.955f, 1f);
    public static readonly Color Sub = new Color(0.64f, 0.67f, 0.71f, 1f);
    public static readonly Color Faint = new Color(0.50f, 0.53f, 0.57f, 1f);
    public static readonly Color Accent = Red;                                             // #E10600 (same red in both looks)
    public static readonly Color AccentHi = new Color(1f, 0.20f, 0.12f, 1f);
    public static readonly Color Info = new Color(0f, 0.78f, 0.95f, 1f);
    public static readonly Color Good = new Color(0.20f, 0.78f, 0.42f, 1f);
    public static readonly Color Warn = new Color(0.98f, 0.74f, 0.16f, 1f);
    public static readonly Color Purple = new Color(0.66f, 0.33f, 0.97f, 1f);
    public static readonly Color Gold = new Color(1f, 0.80f, 0.32f, 1f);
    public static readonly Color Silver = new Color(0.80f, 0.83f, 0.88f, 1f);
    public static readonly Color Bronze = new Color(0.86f, 0.55f, 0.33f, 1f);

    // ---------- fonts ----------
    // Front end (Archivo): Body 400, Medium 600, Heavy 800, HeavyItalic 800 italic.
    // HUD (Titillium Web): Regular, Semi, Bold, Black, BoldItalic.
    static bool fontsLoaded;
    static Font regular, semi, bold, black, boldItalic;
    static Font body, medium, heavy, heavyItalic;
    static void LoadFonts()
    {
        if (fontsLoaded) return; fontsLoaded = true;
        regular = Resources.Load<Font>("Fonts/TitilliumWeb-Regular");
        semi = Resources.Load<Font>("Fonts/TitilliumWeb-SemiBold");
        bold = Resources.Load<Font>("Fonts/TitilliumWeb-Bold");
        black = Resources.Load<Font>("Fonts/TitilliumWeb-Black");
        boldItalic = Resources.Load<Font>("Fonts/TitilliumWeb-BoldItalic");
        body = Resources.Load<Font>("Fonts/Archivo-Regular");
        medium = Resources.Load<Font>("Fonts/Archivo-SemiBold");
        heavy = Resources.Load<Font>("Fonts/Archivo-ExtraBold");
        heavyItalic = Resources.Load<Font>("Fonts/Archivo-ExtraBoldItalic");
    }
    public static Font Regular { get { LoadFonts(); return regular; } }
    public static Font Semi { get { LoadFonts(); return semi ?? regular; } }
    public static Font Bold { get { LoadFonts(); return bold ?? semi ?? regular; } }
    public static Font Black { get { LoadFonts(); return black ?? bold ?? regular; } }
    public static Font BoldItalic { get { LoadFonts(); return boldItalic ?? bold ?? regular; } }
    public static Font Body { get { LoadFonts(); return body ?? Regular; } }
    public static Font Medium { get { LoadFonts(); return medium ?? body ?? Semi; } }
    public static Font Heavy { get { LoadFonts(); return heavy ?? medium ?? Black; } }
    public static Font HeavyItalic { get { LoadFonts(); return heavyItalic ?? heavy ?? BoldItalic; } }

    // ---------- text ----------
    static readonly Dictionary<long, GUIStyle> styles = new Dictionary<long, GUIStyle>();
    // a cached label style; size is in layout units
    public static GUIStyle Style(Font f, float size, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
    {
        int px = Mathf.Max(6, Mathf.RoundToInt(U(size)));
        long key = ((long)(f != null ? f.GetInstanceID() : 0) << 24) ^ ((long)px << 8) ^ ((long)anchor << 1) ^ (wrap ? 1 : 0);
        if (!styles.TryGetValue(key, out var st))
        {
            st = new GUIStyle(GUI.skin.label) { font = f, fontSize = px, alignment = anchor, wordWrap = wrap, clipping = TextClipping.Overflow, richText = false };
            st.padding = new RectOffset(0, 0, 0, 0); st.margin = new RectOffset(0, 0, 0, 0);
            st.normal.textColor = Color.white;
            styles[key] = st;
        }
        return st;
    }

    public static void Text(Rect r, string s, Font f, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
    {
        if (string.IsNullOrEmpty(s) || c.a <= 0.002f) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return; // a label draws nothing on other events (GUI.Label returns too)
        var st = Style(f, size, anchor, wrap);
        var old = GUI.color; GUI.color = c * old; GUI.Label(r, Content(s), st); GUI.color = old;
    }

    // One GUIContent per string object. Unity 6's GUI.Label(Rect, string, ...) goes through GUIContent.Temp, whose text
    // setter makes a new string (text + a zero-width space) on EVERY call: ~40 B per label per OnGUI pass, ~3 KB a frame
    // for the race HUD (Docs/PERF-INVESTIGATION.md). A GUIContent made once per string keeps that copy. The HUD's
    // strings come from tables (HudNum, HudSlot), so the same objects come back. Keyed by reference: a string must not
    // be changed in place after it was shown here (FrameLog's TextLine is drawn by BitText instead).
    sealed class RefEq : IEqualityComparer<string>
    {
        public bool Equals(string a, string b) => ReferenceEquals(a, b);
        public int GetHashCode(string s) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s);
    }
    static readonly Dictionary<string, GUIContent> contents = new Dictionary<string, GUIContent>(1024, new RefEq());
    public static GUIContent Content(string s)
    {
        if (!contents.TryGetValue(s, out var gcs))
        {
            if (contents.Count >= 3000) contents.Clear(); // menus that build a new string per frame (slider values) cycle it
            gcs = new GUIContent(s); contents[s] = gcs;
        }
        return gcs;
    }

    // text with a soft dark drop behind it, for text drawn straight over the 3D view (HUD)
    public static void TextShadow(Rect r, string s, Font f, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        float o = Mathf.Max(1f, U(0.8f));
        Text(new Rect(r.x + o, r.y + o, r.width, r.height), s, f, size, new Color(0, 0, 0, 0.55f * c.a), anchor);
        Text(r, s, f, size, c, anchor);
    }

    // wide-tracked capitals (IMGUI has no letter spacing, so pad with spaces: an Archivo space is ~0.19 em, the
    // mockups' 3 px tracking at 14 px); cached, so no garbage per frame
    static readonly Dictionary<string, string> capsCache = new Dictionary<string, string>();
    public static string Caps(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        if (capsCache.TryGetValue(s, out var c)) return c;
        var up = s.ToUpperInvariant(); var sb = new System.Text.StringBuilder(up.Length * 2);
        for (int i = 0; i < up.Length; i++) { sb.Append(up[i]); if (i < up.Length - 1 && up[i] != ' ') sb.Append(' '); }
        c = sb.ToString();
        if (capsCache.Count > 600) capsCache.Clear();
        capsCache[s] = c; return c;
    }
    // plain capitals, cached
    static readonly Dictionary<string, string> upperCache = new Dictionary<string, string>();
    public static string Upper(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        if (upperCache.TryGetValue(s, out var c)) return c;
        c = s.ToUpperInvariant();
        if (upperCache.Count > 600) upperCache.Clear();
        upperCache[s] = c; return c;
    }

    public static float Width(string s, Font f, float size) => string.IsNullOrEmpty(s) ? 0f : Style(f, size).CalcSize(Content(s)).x;
    // the height of s wrapped to width w
    public static float Height(string s, Font f, float size, float w) => Style(f, size, TextAnchor.UpperLeft, true).CalcHeight(string.IsNullOrEmpty(s) ? GUIContent.none : Content(s), w);
    // the largest size <= size (down to minSize) at which s fits in maxW
    public static float Fit(string s, Font f, float size, float maxW, float minSize)
    {
        float w = Width(s, f, size);
        if (w <= maxW || w <= 0) return size;
        return Mathf.Max(minSize, size * maxW / w * 0.98f);
    }
    // small tracked caps label in the glass look (HUD captions)
    public static void Eyebrow(Rect r, string s, Color c, float size = 9.5f, TextAnchor anchor = TextAnchor.MiddleLeft) => Text(r, Caps(s), Bold, size, c, anchor);

    // ---------- exact colours (the front end) ----------
    // IMGUI's DrawTexture(..., Color, ...) puts its colour on the vertices as it is, so in the project's linear colour
    // space the screen shows it lighter than written (ink #111 came out #4A, blue #2450FF pale); text is right. The
    // front end (MenuUI.Draw, SettingsUI.Draw) turns Exact on while it draws, so its blocks land on the screen as the
    // design's hex values; the race HUD and captions draw with it off and look exactly as before.
    public static bool Exact;
    static int linearSpace = -1;
    // the colour for a DrawTexture call: c x GUI.color, converted for the colour space when Exact
    public static Color TintOf(Color c)
    {
        Color k = c * GUI.color;
        if (!Exact) return k;
        if (linearSpace < 0) linearSpace = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0;
        return linearSpace == 1 ? k.linear : k;
    }

    // ---------- shapes ----------
    public static void Rect(Rect r, Color c, float radius = 0f)
    {
        if (c.a <= 0.001f || r.width <= 0 || r.height <= 0) return;
        float rad = Mathf.Min(U(radius), Mathf.Min(r.width, r.height) * 0.5f);
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, TintOf(c), 0f, rad);
    }

    public static void Outline(Rect r, Color c, float radius = 0f, float width = 1f)
    {
        if (c.a <= 0.001f) return;
        float rad = Mathf.Min(U(radius), Mathf.Min(r.width, r.height) * 0.5f);
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, TintOf(c), Mathf.Max(1f, U(width)), rad);
    }

    // a filled circle (centre, radius in layout units)
    public static void Dot(Vector2 c, float radius, Color col) { float r = U(radius); Rect(new Rect(c.x - r, c.y - r, 2 * r, 2 * r), col, 999f); }

    // soft shadow (glass look): a few widening, fading rounded rects
    public static void Shadow(Rect r, float radius = 12f, float spread = 8f, float alpha = 0.35f, float dropY = 3f)
    {
        const int N = 4;
        for (int i = N; i >= 1; i--)
        {
            float k = i / (float)N, g = U(spread) * k;
            var rr = new Rect(r.x - g, r.y - g + U(dropY), r.width + 2 * g, r.height + 2 * g);
            Rect(rr, new Color(0, 0, 0, alpha * (1f - k) * 0.6f + alpha * 0.08f), radius + spread * k);
        }
    }

    static readonly Dictionary<long, Texture2D> gradients = new Dictionary<long, Texture2D>();
    static long Key(Color a) => ((long)(a.r * 255) << 24) | ((long)(a.g * 255) << 16) | ((long)(a.b * 255) << 8) | (long)(a.a * 255);
    // a vertical (or horizontal: top = left) two-colour gradient, rounded (glass look). Pass FIXED colours (fade with
    // GUI.color / PushAlpha): every distinct pair makes one small cached texture.
    public static void Gradient(Rect r, Color top, Color bottom, float radius = 0f, bool horizontal = false)
    {
        if (r.width <= 0 || r.height <= 0) return;
        long key = (Key(top) * 1000003L) ^ Key(bottom) ^ (horizontal ? 1L << 62 : 0);
        if (!gradients.TryGetValue(key, out var t) || t == null)
        {
            if (gradients.Count > 160) { foreach (var g in gradients.Values) if (g != null) Object.Destroy(g); gradients.Clear(); } // a caller animating colours: stay bounded
            const int N = 32;
            t = horizontal ? new Texture2D(N, 1, TextureFormat.RGBA32, false) : new Texture2D(1, N, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.hideFlags = HideFlags.HideAndDontSave;
            for (int i = 0; i < N; i++)
            {
                var c = Color.Lerp(bottom, top, i / (float)(N - 1)); // texture row 0 is the bottom
                if (horizontal) t.SetPixel(N - 1 - i, 0, c); else t.SetPixel(0, i, c);
            }
            t.Apply(false, true); gradients[key] = t;
        }
        float rad = Mathf.Min(U(radius), Mathf.Min(r.width, r.height) * 0.5f);
        GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true, 0f, GUI.color, 0f, rad);
    }

    static readonly Color panelTop = new Color(0.112f, 0.120f, 0.140f, 0.92f);
    // the glass card (in-race captions): shadow, body, a faint top highlight and a hairline edge
    public static void Panel(Rect r, float radius = 12f, float alpha = 1f, bool shadow = true)
    {
        if (shadow) Shadow(r, radius, 10f, 0.32f * alpha);
        PushAlpha(alpha);
        Gradient(r, panelTop, PanelCol, radius);
        Rect(new Rect(r.x + U(radius) * 0.6f, r.y + U(0.6f), r.width - U(radius) * 1.2f, Mathf.Max(1f, U(0.7f))), new Color(1, 1, 1, 0.07f)); // top light
        Outline(r, Line, radius, 0.7f);
        PopAlpha();
    }

    // a thin bar with round ends (a team-colour stripe...)
    public static void Bar(Rect r, Color c) => Rect(r, c, Mathf.Min(r.width, r.height) * 0.5f / Mathf.Max(0.0001f, U(1)));

    // ---------- alpha groups and entry motion ----------
    static readonly Stack<Color> colStack = new Stack<Color>();
    public static void PushAlpha(float a) { var c = GUI.color; colStack.Push(c); c.a *= Mathf.Clamp01(a); GUI.color = c; }
    public static void PopAlpha() { if (colStack.Count > 0) GUI.color = colStack.Pop(); }
    // r moved down by dy layout units while t < 1 (pair with PushAlpha(t) for a fade-up)
    public static Rect Rise(Rect r, float t, float dy = 10f) { r.y += U(dy) * (1f - t); return r; }
    // r moved sideways while t < 1
    public static Rect Slide(Rect r, float t, float dx = 14f) { r.x += U(dx) * (1f - t); return r; }

    // ---------- animation ----------
    public static float EaseOut(float t) { t = Mathf.Clamp01(t); float u = 1f - t; return 1f - u * u * u; }
    public static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f; }

    // a value that eases toward a target, kept per id (hover / press / selection highlights)
    static readonly Dictionary<int, float> anim = new Dictionary<int, float>();
    public static float Anim(int id, float target, float speed = 12f)
    {
        anim.TryGetValue(id, out float v);
        if (Event.current == null || Event.current.type == EventType.Repaint)
            v = Mathf.MoveTowards(v, target, Time.unscaledDeltaTime * speed * Mathf.Max(0.15f, Mathf.Abs(target - v)) * 2f + Time.unscaledDeltaTime * 0.5f);
        anim[id] = v; return v;
    }
    // like Anim, but starts AT the target the first time (sliding highlights that must not fly in from 0),
    // and moves with an exponential ease (frame-rate independent)
    static readonly Dictionary<int, float> smooth = new Dictionary<int, float>();
    public static float Smooth(int key, float target, float speed = 14f)
    {
        if (!smooth.TryGetValue(key, out float v)) v = target;
        else if (Event.current == null || Event.current.type == EventType.Repaint)
        {
            v = Mathf.Lerp(v, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
            if (Mathf.Abs(v - target) < 0.0005f) v = target; else Busy(0.12f);
        }
        smooth[key] = v; return v;
    }
    // seconds since Mark(key) was last called (a value change, a tab switch...); large if never
    static readonly Dictionary<int, float> marks = new Dictionary<int, float>();
    public static void Mark(int key) { marks[key] = Time.unscaledTime; Busy(0.7f); }
    // Menu frame rate: 30 when nothing moves (cool phone), 60 while an animation runs (a page or value change, an entry
    // animation, a smoothed value on its way) or a finger is on a control, so every motion is smooth and idle is cheap.
    static float busyUntil;
    public static void Busy(float seconds) { float t = Time.unscaledTime + seconds; if (t > busyUntil) busyUntil = t; }
    public static int MenuRate() => MenuRateLock ? MenuStudio.MenuFps : (Time.unscaledTime < busyUntil || GUIUtility.hotControl != 0) ? MenuStudio.MenuFpsBusy : MenuStudio.MenuFps;
    public static bool MenuRateLock; // a race video saving under the menus (GameManagerVideo.cs): 30 fps, one video frame each
    public static float Since(int key) => marks.TryGetValue(key, out float t) ? Time.unscaledTime - t : 999f;

    // time since a screen was opened, for entry animations: call Opened(key) every frame the screen shows
    static readonly Dictionary<string, float> opened = new Dictionary<string, float>();
    static readonly Dictionary<string, int> openedFrame = new Dictionary<string, int>();
    public static float Opened(string key)
    {
        int f = Time.frameCount;
        if (!openedFrame.TryGetValue(key, out int last) || f - last > 2) opened[key] = Time.unscaledTime;
        openedFrame[key] = f;
        float age = Time.unscaledTime - opened[key];
        if (age < 1f) Busy(0.1f);
        return age;
    }
    // entry animation for the n-th element on a screen: 0..1 over ~0.35 s, staggered
    // minimal motion (Adi, Dec 6): no stagger, a short 0.12 s fade-in, and callers' small slides become invisible
    public static float Enter(string screen, int n, float stagger = 0.04f, float dur = 0.35f) => Mathf.Clamp01(Opened(screen) / 0.12f);

    // ---------- touch ----------
    // The press logic of every control here: a press inside r makes it the hot control, it fires on release inside
    // (so a thumb can slide off to cancel), press = 0..1 eased feedback.
    public static bool Press(Rect r, bool enabled, out float press)
    {
        int id = GUIUtility.GetControlID(FocusType.Passive, r);
        var e = Event.current; bool clicked = false;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (enabled && e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) e.Use();
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id)
                {
                    GUIUtility.hotControl = 0;
                    if (enabled && r.Contains(e.mousePosition)) clicked = true;
                    e.Use();
                }
                break;
        }
        bool down = GUIUtility.hotControl == id && r.Contains(e.mousePosition);
        press = Anim(id, down ? 1f : 0f, 40f); // a quick tone change, no more
        return clicked;
    }

    public static Rect Scale(Rect r, float k)
    {
        float w = r.width * k, h = r.height * k;
        return new Rect(r.center.x - w * 0.5f, r.center.y - h * 0.5f, w, h);
    }


    // ---------- icons ----------
    // 0-3 are drawn from rects (no textures; the HUD and captions use them). 4+ are white line icons (24-unit grid,
    // 2-unit stroke, round caps: arrow, trophy, flag, stopwatch, bolt, check, chevrons, plus, minus) rasterised ONCE
    // into a small texture each (128 px, mipmapped, anti-aliased) the first time they are drawn, then tinted.
    // ---------- glyphs and thumbnails (Settings): two baked atlases in Resources/Ui (Tools/UiIcons/build_atlas.py), loaded once ----------
    // UiIcons.png: 8x8 cells of white icons (Phosphor MIT, Lucide ISC; credits in the in-game licence text), order = GlyphNames.
    // UiThumbs.png: 4x4 cells of 2:1 game shots (graphics level, 3D resolution). Both are tinted / drawn with one call, no per-frame work.
    public static readonly string[] GlyphNames = { "gfx", "tire", "grab", "brake", "line", "chase", "far", "cockpit", "tv", "halo", "tilt", "drag", "sound", "shadow",
        "monitor", "steer", "sliders", "gauge", "camera", "eye", "flag", "vibrate", "trophy", "map", "timer", "headset", "carside", "user", "warn", "palette",
        "restart", "exit", "film", "ruler", "back", "check", "cross", "speed", "bolt", "mic",
        "sens", "curve", "maxlock", "center", "swap", "deadzone", "angle", "pulse", "smooth", "pedal", "chart", "wind", "scales", "merge", "engine", "lockc", "unlock", "up", "down", "vert",
        "compass", "corners", "aperture", "jolt",
        // UiIcons2.png (4x4 cells, glyphs 64..): the driver's kit (Tools/UiIcons/build_atlas2.py; Phosphor MIT, Material Symbols Apache 2.0)
        "suit", "helmet", "visor", "glove", "boot" };
    static Texture2D glyphTex, glyph2Tex, thumbTex;
    public static int GlyphIndex(string name) { for (int i = 0; i < GlyphNames.Length; i++) if (GlyphNames[i] == name) return i; return -1; }
    public static void Glyph(Rect r, int idx, Color c)
    {
        if (idx < 0 || c.a <= 0.002f) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (idx >= 64)
        {
            if (glyph2Tex == null) { glyph2Tex = Resources.Load<Texture2D>("Ui/UiIcons2"); if (glyph2Tex == null) return; }
            int j = idx - 64; var oc2 = GUI.color; GUI.color = TintOf(c);
            GUI.DrawTextureWithTexCoords(r, glyph2Tex, new Rect((j % 4) * 0.25f, 1f - (j / 4 + 1) * 0.25f, 0.25f, 0.25f));
            GUI.color = oc2; return;
        }
        if (glyphTex == null) { glyphTex = Resources.Load<Texture2D>("Ui/UiIcons"); if (glyphTex == null) return; }
        var oc = GUI.color; GUI.color = TintOf(c);
        GUI.DrawTextureWithTexCoords(r, glyphTex, new Rect((idx % 8) * 0.125f, 1f - (idx / 8 + 1) * 0.125f, 0.125f, 0.125f));
        GUI.color = oc;
    }
    // a country flag from UiFlags.png (512x512, cells of 64x64, the flag 64x48 at the top; cell = MenuProfile.Countries index)
    static Texture2D flagTex;
    public static void Flag(Rect r, int idx)
    {
        if (idx <= 0 || idx >= 64) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (flagTex == null) { flagTex = Resources.Load<Texture2D>("Ui/UiFlags"); if (flagTex == null) return; }
        GUI.DrawTextureWithTexCoords(r, flagTex, new Rect((idx % 8) * 0.125f, 1f - (idx / 8) * 0.125f - 0.09375f, 0.125f, 0.09375f));
    }
    // ---------- photos (Adi, Dec 14: the canvas v2 page designs): game renders on the tiles, UiPhotos.png (2048 x 1024,
    // Tools/UiIcons/build_photos.py). Each cell has the panels' 8 degree lean and its fade baked into the alpha, so a photo is
    // ONE textured quad drawn at the cell's own aspect (a uniform scale keeps the baked lean equal to the tile's).
    public const int PhotoQuick = 0, PhotoWeekend = 1, PhotoChamp = 2, PhotoPractice = 3, PhotoNext = 4, PhotoWeekly = 5, PhotoCamera = 6;
    static readonly int[] PhotoPx = { 0, 0, 493, 380, 494, 0, 493, 380, 988, 0, 493, 380, 1482, 0, 493, 380, 0, 384, 760, 390, 764, 384, 1000, 260, 0, 778, 600, 244 };
    static Texture2D photoTex;
    public static void Photo(Rect r, int cell, float alpha = 1f)
    {
        if (cell < 0 || alpha <= 0.002f) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (photoTex == null) { photoTex = Resources.Load<Texture2D>("Ui/UiPhotos"); if (photoTex == null) return; }
        int i = cell * 4;
        var oc = GUI.color; var c = oc; c.a *= alpha; GUI.color = c;
        GUI.DrawTextureWithTexCoords(r, photoTex, new Rect(PhotoPx[i] / 2048f, 1f - (PhotoPx[i + 1] + PhotoPx[i + 3]) / 1024f, PhotoPx[i + 2] / 2048f, PhotoPx[i + 3] / 1024f));
        GUI.color = oc;
    }
    // a photo that fades out downwards, across the top of a SkewPanel tile r; returns its height (the lean and the width match the tile)
    public static float PhotoTop(Rect r, int cell, float alpha = 1f)
    {
        int i = cell * 4; float k = Mathf.Tan(SkewPanel * Mathf.Deg2Rad), w0 = PhotoPx[i + 2], h0 = PhotoPx[i + 3];
        float wi = r.width - SlantW(r.height, SkewPanel), ph = wi * h0 / (w0 - h0 * k);
        Photo(new Rect(r.x + SlantW(r.height, SkewPanel) - ph * k, r.y, wi + ph * k, ph), cell, alpha);
        return ph;
    }
    // a photo that fades out to the left, against the right end of a SkewPanel tile r, as tall as the tile
    public static void PhotoRight(Rect r, int cell, float alpha = 1f)
    {
        int i = cell * 4; float pw = r.height * PhotoPx[i + 2] / PhotoPx[i + 3];
        pw = Mathf.Min(pw, r.width);
        Photo(new Rect(r.xMax - pw, r.y, pw, r.height), cell, alpha);
    }
    public static void Thumb(Rect r, int idx, float alpha = 1f)
    {
        if (idx < 0) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (thumbTex == null) { thumbTex = Resources.Load<Texture2D>("Ui/UiThumbs"); if (thumbTex == null) return; }
        var oc = GUI.color; var c = oc; c.a *= alpha; GUI.color = c;
        GUI.DrawTextureWithTexCoords(r, thumbTex, new Rect((idx % 4) * 0.25f, 1f - (idx / 4 + 1) * 0.25f, 0.25f, 0.25f));
        GUI.color = oc;
    }

    public const int IconSettings = 0, IconClose = 1, IconBack = 2, IconNext = 3;
    public const int IconArrow = 4, IconTrophy = 5, IconFlag = 6, IconStopwatch = 7, IconBolt = 8, IconCheck = 9,
                     IconChevL = 10, IconChevR = 11, IconPlus = 12, IconMinus = 13, IconUp = 14, IconDown = 15, IconCount = 16;
    public static void Icon(Rect r, int icon, Color c)
    {
        if (icon >= IconArrow)
        {
            if (c.a <= 0.002f) return;
            var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
            var tex = IconTex(icon); if (tex == null) return;
            float sz = Mathf.Min(r.width, r.height);
            GUI.DrawTexture(new Rect(r.center.x - sz * 0.5f, r.center.y - sz * 0.5f, sz, sz), tex, ScaleMode.StretchToFill, true, 0f, TintOf(c), 0f, 0f);
            return;
        }
        float s = Mathf.Min(r.width, r.height), cx = r.center.x, cy = r.center.y, t = Mathf.Max(1.5f, s * 0.085f);
        switch (icon)
        {
            case IconSettings: // three slider lines with knobs at different places
                for (int i = 0; i < 3; i++)
                {
                    float y = cy + (i - 1) * s * 0.28f, w = s * 0.78f, x0 = cx - w * 0.5f;
                    Rect(new Rect(x0, y - t * 0.5f, w, t), A(c, 0.85f), 99f);
                    float k = i == 0 ? 0.30f : i == 1 ? 0.70f : 0.45f, kr = s * 0.11f;
                    var kc = new Rect(x0 + w * k - kr, y - kr, 2 * kr, 2 * kr);
                    Rect(kc, c, 99f);
                }
                break;
            case IconClose:
            {
                var m = GUI.matrix; var pv = new Vector2(cx, cy); float w = s * 0.62f;
                GUIUtility.RotateAroundPivot(45f, pv); Rect(new Rect(cx - w * 0.5f, cy - t * 0.5f, w, t), c, 99f); Rect(new Rect(cx - t * 0.5f, cy - w * 0.5f, t, w), c, 99f);
                GUI.matrix = m;
                break;
            }
            case IconBack:
            case IconNext:
            {
                // a chevron: an L of two bars with its corner at the tip, turned 45° (clockwise on screen)
                var m = GUI.matrix; float w = s * 0.42f, dir = icon == IconBack ? -1f : 1f, h = t * 0.5f;
                var pv = new Vector2(cx + dir * w * 0.35f, cy);
                GUIUtility.RotateAroundPivot(45f, pv);
                if (icon == IconNext) { Rect(new Rect(pv.x - w, pv.y - h, w + h, t), c, 99f); Rect(new Rect(pv.x - h, pv.y - h, t, w + h), c, 99f); } // arms left + down -> ">"
                else { Rect(new Rect(pv.x - h, pv.y - h, w + h, t), c, 99f); Rect(new Rect(pv.x - h, pv.y - w, t, w + h), c, 99f); }       // arms right + up -> "<"
                GUI.matrix = m;
                break;
            }
        }
    }

    static Texture2D[] iconTex;
    static Texture2D IconTex(int icon)
    {
        if (icon < IconArrow || icon >= IconCount) return null;
        if (iconTex == null) iconTex = new Texture2D[IconCount];
        if (iconTex[icon] == null) iconTex[icon] = BuildIcon(icon);
        return iconTex[icon];
    }

    // the icon's strokes as polylines on the 24-unit grid (y down)
    static List<Vector2[]> IconPaths(int icon)
    {
        var l = new List<Vector2[]>();
        switch (icon)
        {
            case IconArrow: l.Add(P(5, 12, 19, 12)); l.Add(P(13, 6, 19, 12, 13, 18)); break;
            case IconTrophy:
            {
                var cup = new List<Vector2> { new Vector2(8, 4), new Vector2(16, 4), new Vector2(16, 9) };
                Arc(cup, 12f, 9f, 4f, 0f, 180f, 14); cup.Add(new Vector2(8, 4)); l.Add(cup.ToArray());
                var hl = new List<Vector2> { new Vector2(8, 6), new Vector2(5, 6) }; Arc(hl, 7.83f, 7.0f, 3f, 199.5f, 86.7f, 10); l.Add(hl.ToArray());
                var hr = new List<Vector2> { new Vector2(16, 6), new Vector2(19, 6) }; Arc(hr, 16.17f, 7.0f, 3f, -19.5f, 93.3f, 10); l.Add(hr.ToArray());
                l.Add(P(12, 13, 12, 17)); l.Add(P(8, 20, 16, 20));
                break;
            }
            case IconFlag: l.Add(P(5, 21, 5, 4)); l.Add(P(5, 4, 12, 4, 12, 8, 19, 8, 19, 16, 12, 16, 12, 12, 5, 12)); break;
            case IconStopwatch:
            {
                var c = new List<Vector2>(); Arc(c, 12f, 13f, 8f, 0f, 360f, 40); l.Add(c.ToArray());
                l.Add(P(12, 9, 12, 13, 14, 15)); l.Add(P(10, 2, 14, 2)); l.Add(P(12, 2, 12, 5));
                break;
            }
            case IconBolt: l.Add(P(13, 2, 4, 14, 11, 14, 10, 22, 19, 10, 12, 10, 13, 2)); break;
            case IconCheck: l.Add(P(5, 12.5f, 10, 17.5f, 19, 7)); break;
            case IconChevL: l.Add(P(15, 5, 8, 12, 15, 19)); break;
            case IconChevR: l.Add(P(9, 5, 16, 12, 9, 19)); break;
            case IconPlus: l.Add(P(12, 5, 12, 19)); l.Add(P(5, 12, 19, 12)); break;
            case IconMinus: l.Add(P(5, 12, 19, 12)); break;
            case IconUp: l.Add(P(5, 16, 12, 8, 19, 16)); break;
            case IconDown: l.Add(P(5, 8, 12, 16, 19, 8)); break;
        }
        return l;
    }
    static Vector2[] P(params float[] v) { var a = new Vector2[v.Length / 2]; for (int i = 0; i < a.Length; i++) a[i] = new Vector2(v[2 * i], v[2 * i + 1]); return a; }
    // points on a circle (y-down degrees: 0 = right, 90 = down) from a0 to a1, n steps
    static void Arc(List<Vector2> l, float cx, float cy, float r, float a0, float a1, int n)
    {
        for (int i = 1; i <= n; i++) { float a = Mathf.Lerp(a0, a1, i / (float)n) * Mathf.Deg2Rad; l.Add(new Vector2(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a))); }
    }
    static Texture2D BuildIcon(int icon)
    {
        const int N = 128; float k = N / 24f, half = 1.05f * k;
        var cov = new float[N * N];
        foreach (var pl in IconPaths(icon))
            for (int s = 0; s + 1 < pl.Length; s++)
            {
                // texture rows go up: y = N - svgY * k
                float ax = pl[s].x * k, ay = N - pl[s].y * k, bx = pl[s + 1].x * k, by = N - pl[s + 1].y * k;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, bx) - half - 2)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(ax, bx) + half + 2));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, by) - half - 2)), y1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(ay, by) + half + 2));
                float dx = bx - ax, dy = by - ay, ll = dx * dx + dy * dy;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f - ax, py = y + 0.5f - ay;
                        float t = ll > 1e-6f ? Mathf.Clamp01((px * dx + py * dy) / ll) : 0f;
                        float ex = px - dx * t, ey = py - dy * t, d = Mathf.Sqrt(ex * ex + ey * ey);
                        float c = Mathf.Clamp01(half + 0.5f - d);
                        int i = y * N + x; if (c > cov[i]) cov[i] = c;
                    }
            }
        var px32 = new Color32[N * N];
        for (int i = 0; i < px32.Length; i++) px32[i] = new Color32(255, 255, 255, (byte)(cov[i] * 255f));
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "UiIcon" + icon };
        tex.SetPixels32(px32); tex.Apply(true, true);
        return tex;
    }

    // =====================================================================================================================
    // LIVERY POP (Option B): the front end's page, masthead and controls
    // =====================================================================================================================

    // ---------- slanted shapes ----------
    // A parallelogram is drawn as three textured quads: the left end (a corner-to-corner edge texture), a plain body and
    // the right end (the same edge, the other side filled). The slant comes from the end quads' aspect (width = height x
    // tan(skew)), so one pair of 64 x 256 edge textures (made once) serves every angle and size; IMGUI's own DrawTexture
    // keeps GUI.matrix (slides, presses), groups (Settings' list) and GUI.color fades working. Text stays unskewed.
    public const float Skew = 12f, SkewPanel = 8f;   // buttons / tabs / tags; tall panels
    static Texture2D slantL, slantR;
    static void SlantTex()
    {
        if (slantL != null && slantR != null) return;
        const int W = 64, H = 256, SS = 4;
        var l = new Color32[W * H]; var r = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int inside = 0; // sub-samples right of / below the diagonal from the bottom-left corner to the top-right one
                for (int sy = 0; sy < SS; sy++)
                    for (int sx = 0; sx < SS; sx++)
                    {
                        float u = (x + (sx + 0.5f) / SS) / W, v = (y + (sy + 0.5f) / SS) / H;
                        if (v < u) inside++;
                    }
                byte a = (byte)Mathf.RoundToInt(inside * 255f / (SS * SS));
                l[y * W + x] = new Color32(255, 255, 255, a); r[y * W + x] = new Color32(255, 255, 255, (byte)(255 - a));
            }
        slantL = MakeTex(W, H, l, "UiSlantL"); slantR = MakeTex(W, H, r, "UiSlantR");
    }
    static Texture2D MakeTex(int w, int h, Color32[] px, string name)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = name };
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }
    // the sideways offset of a slanted edge over a height h (pixels)
    public static float SlantW(float h, float skew = Skew) => h * Mathf.Tan(skew * Mathf.Deg2Rad);

    // a filled parallelogram inside r (top edge shifted right: the italic lean). left / right = false: that end straight
    public static void Slant(Rect r, Color c, float skew = Skew, bool left = true, bool right = true)
    {
        if (c.a <= 0.001f || r.width <= 0 || r.height <= 0) return;
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        SlantTex();
        Color col = TintOf(c);
        float s = Mathf.Min(SlantW(r.height, skew), r.width * ((left && right) ? 0.5f : 1f));
        float xa = left ? Mathf.Round(r.x + s) : r.x, xb = right ? Mathf.Round(r.xMax - s) : r.xMax;
        // the body first, reaching 1 px under each end: IMGUI softens every quad's edges, so ends that only touched it
        // showed a light seam whenever the page sat at a fractional pixel (slides, presses)
        float ba = left ? xa - 1f : xa, bb = right ? xb + 1f : xb;
        if (bb > ba) GUI.DrawTexture(new Rect(ba, r.y, bb - ba, r.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, col, 0f, 0f);
        if (left) GUI.DrawTexture(new Rect(r.x, r.y, xa - r.x, r.height), slantL, ScaleMode.StretchToFill, true, 0f, col, 0f, 0f);
        if (right) GUI.DrawTexture(new Rect(xb, r.y, r.xMax - xb, r.height), slantR, ScaleMode.StretchToFill, true, 0f, col, 0f, 0f);
    }
    // r grown (t > 0) or shrunk (t < 0) by t pixels square to every edge, keeping the slant
    public static Rect SlantGrow(Rect r, float t, float skew = Skew)
    {
        float k = Mathf.Tan(skew * Mathf.Deg2Rad), dx = t * k + t / Mathf.Cos(skew * Mathf.Deg2Rad);
        return new Rect(r.x - dx, r.y - t, r.width + 2f * dx, r.height + 2f * t);
    }
    // a parallelogram with an outline of `thick` pixels (line colour, then the fill inside)
    public static void SlantFrame(Rect r, Color line, Color fill, float thick, float skew = Skew)
    {
        Slant(r, line, skew);
        Slant(SlantGrow(r, -thick, skew), fill, skew);
    }
    // the "selected" ring: an ink outline `thick` wide, `gap` outside the shape (the page shows through the gap)
    public static void SlantRing(Rect r, Color line, float gap, float thick, float skew = Skew)
    {
        Slant(SlantGrow(r, gap + thick, skew), line, skew);
        Slant(SlantGrow(r, gap, skew), Paper, skew);
    }

    // ---------- colours by meaning ----------
    // a block's text colour: the page colour on a light block, white on the accent (a saturated block), else Fg
    public static Color OnColor(Color bg)
    {
        if (bg.r * 0.299f + bg.g * 0.587f + bg.b * 0.114f > 0.62f) return Paper;
        float mx = bg.maxColorComponent, mn = Mathf.Min(bg.r, Mathf.Min(bg.g, bg.b));
        return mx > 0.2f && (mx - mn) > 0.45f * mx ? Color.white : Fg;
    }
    // pressed: a dark block a touch lighter, a coloured one a touch darker
    public static Color PressedOf(Color bg) => bg.r * 0.299f + bg.g * 0.587f + bg.b * 0.114f < 0.3f && bg.maxColorComponent - Mathf.Min(bg.r, Mathf.Min(bg.g, bg.b)) < 0.1f
        ? Color.Lerp(bg, Color.white, 0.07f) : new Color(bg.r * 0.84f, bg.g * 0.84f, bg.b * 0.84f, bg.a);
    // an accent in the hue of c that white capitals read on (contrast >= 3:1) and that shows on the dark page. A colour
    // too light is darkened and one too dark lifted, keeping its hue (Adi, Dec 12: "only some teams change the line and
    // the button colour": yellow, cyan, lime and mint fell back to the brand red; now every team has its own accent).
    // Black, grey or white has no hue: false (AccentOr: the brand red; AccentFor: the livery's next colour).
    public static bool AccentFit(Color c, out Color a)
    {
        a = Red;
        float mx = c.maxColorComponent, mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
        if (mx <= 0.2f || (mx - mn) <= 0.45f * mx) return false;
        var l = c.linear; float lum = 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
        float k = lum > AccentLumMax ? AccentLumMax / lum : lum < AccentLumMin ? AccentLumMin / Mathf.Max(lum, 0.0005f) : 1f;
        if (k != 1f) c = new Color(Mathf.Min(1f, l.r * k), Mathf.Min(1f, l.g * k), Mathf.Min(1f, l.b * k)).gamma;
        a = new Color(c.r, c.g, c.b, 1f);
        return true;
    }
    const float AccentLumMin = 0.045f, AccentLumMax = 0.30f;
    public static Color AccentOr(Color c) => AccentFit(c, out Color a) ? a : Red;
    // a livery's accent: its body colour, else the first of its other two colours that has a hue (a black or white car)
    public static Color AccentFor(Livery l) => AccentFit(l.primary, out Color a) || AccentFit(l.secondary, out a) || AccentFit(l.accent, out a) ? a : Red;

    // ---------- the page ----------
    // The page grid: x0 / x1 = the margins inside the safe area; head = where the masthead ends; foot = the top of the
    // action row (footH units above the safe bottom); top = where content starts; actY = the action row's centre line.
    public struct Frame { public float x0, x1, w, head, foot, top, bottom, actY; public Rect safe; }
    public const float Margin = 26f;
    public static Frame PaperFrame(float footH = 82f)
    {
        var s = Safe; var f = new Frame();
        f.safe = s; f.x0 = s.x + U(Margin); f.x1 = s.xMax - U(Margin); f.w = f.x1 - f.x0;
        f.head = s.y + U(56); f.foot = s.yMax - U(footH); f.top = f.head + U(14); f.bottom = s.yMax;
        f.actY = f.foot + (f.bottom - f.foot) * 0.5f + U(3);
        return f;
    }

    // the whole screen in white (opacity < 1 lets a paused race show through a little)
    public static void PaperPage(float opacity = 1f) => Rect(new Rect(0, 0, Screen.width, Screen.height), A(Paper, opacity));

    // a 1 px-class rule (U(0.7) rounded, at least one pixel), ink by default
    public static float HairPx => Mathf.Max(1f, Mathf.Round(U(0.7f)));
    public static void Hair(float x0, float x1, float y) => Hair(x0, x1, y, RuleStrong);
    public static void Hair(float x0, float x1, float y, Color c) => Rect(new Rect(x0, Mathf.Round(y), x1 - x0, HairPx), c);
    public static void VHair(float x, float y0, float y1, Color c) => Rect(new Rect(Mathf.Round(x), y0, HairPx, y1 - y0), c);

    // a tracked-caps caption (ExtraBold, grey: "DRIVER RATING", "NEXT · QUICK RACE")
    public static void Kicker(Rect r, string s, float size = 10.5f, TextAnchor anchor = TextAnchor.MiddleLeft) => Text(r, Caps(s), Heavy, size * 0.92f, InkSub, anchor);
    public static void Kicker(Rect r, string s, Color c, float size = 10.5f, TextAnchor anchor = TextAnchor.MiddleLeft) => Text(r, Caps(s), Heavy, size * 0.92f, c, anchor);

    // ---------- the masthead: "REAL/GRID GP" (tap = Home) and the nav as a dark pill, the page's item a raised grey pill
    public const int NavNone = -1, NavPlay = 0, NavChallenges = 1, NavDriver = 2, NavSettings = 3, NavHome = 4, NavDownloads = 5;
    // (Adi, Dec 17: "we don't need that play button ... we already have the race button ... instead of that we'll put that
    // download button") the pill holds Challenges, Driver, Settings; the Downloads button sits left of it, always. A tab's
    // index in the pill is its Nav number - 1.
    static readonly string[] NavNames = { "CHALLENGES", "DRIVER", "SETTINGS" };
    const string BrandA = "REAL", BrandSlash = "/", BrandB = "GRID GP";
    const float BrandSize = 13f, NavSize = 9.5f;
    // Set by a page that is not MenuUI's (Settings) when its nav is tapped; MenuUI.Draw takes it (then sets it back to NavNone).
    public static int NavRequest = NavNone;
    const int KeyNavPill = 0x4E41;

    // Draws the masthead and returns the item tapped (NavPlay / NavDriver / NavSettings / NavHome) or NavNone.
    // active: the nav item of this page (NavNone: none lit). nav = false: the brand only (session screens, a paused
    // race), with an optional caption on the right instead (a grey pill).
    // BrandLogo: set by a page just before its Masthead call (the Mode step) for the big wordmark in place of the small one;
    // read and cleared here, so no other page gets it
    public static bool BrandLogo;
    // set by a page shown over a race (Settings while paused) just before its Masthead call: the text brand, no texture
    public static bool BrandPlain;
    const float LogoH = 22f;   // the one-line logo's height (its plate), layout units
    // the masthead's REAL / GRID GP width at size sz (the multiplayer hub keeps clear of it)
    public static float BrandWidth(float sz = BrandSize) => Mathf.Max(GameLogo.LineWidth(U(LogoH)), Width(BrandA, HeavyItalic, sz) + Width(BrandSlash, HeavyItalic, sz) + Width(BrandB, HeavyItalic, sz) + U(4));
    public static int Masthead(Frame f, int active, bool nav = true, string caption = null)
    {
        int hit = NavNone; float y = f.safe.y, cy = y + U(28);
        BrandLogo = false;   // (kept for its callers: every page now has the same logo)
        // (Adi, Dec 19: "we'll have it like option B for menu top left") the old text brand again: REAL / GRID GP in
        // HeavyItalic, the slash in the team colour; smaller only if the nav pill (and the Downloads button) leave less room
        float room = (nav ? f.x1 - PillTabsWidth(NavNames, NavSize) - U(18) - (DownloadsShown(active == NavDownloads) ? U(42) : 0f) : f.x1 - U(140)) - f.x0;
        float bs = BrandSize, bw = BrandWidth(bs), pm = 0f;
        if (bw > room && room > U(20)) { bs = BrandSize * room / bw; bw = BrandWidth(bs); }
        // (Adi, Dec 24: "add that real grid GP, the horizontal one, to the top left side ... the size should be lesser
        // ... slightly closer") the one-line logo, REAL GRID and GP on its plate in the team colour (GameLogo.Line). A
        // paused race (plain) and a missing texture keep the text brand: nothing of the logo is loaded in a race.
        bool plain = BrandPlain; BrandPlain = false;
        float lh = U(LogoH), lw = GameLogo.LineWidth(lh);
        if (!plain && lw > room && room > U(20)) { lh *= room / lw; lw = GameLogo.LineWidth(lh); }
        if (!plain) bw = lw;
        if (nav && Press(new Rect(f.x0 - U(8), y + U(4), bw + U(16), U(46)), true, out pm)) hit = NavHome;
        Color bc = Color.Lerp(Fg, Red, pm);
        if (plain || !GameLogo.Line(f.x0, cy - U(3) - lh * 0.5f, lh, Color.Lerp(GameLogo.Ink, Red, pm)))
        {
            float wa = Width(BrandA, HeavyItalic, bs), ws = Width(BrandSlash, HeavyItalic, bs), wb = Width(BrandB, HeavyItalic, bs);
            var br = new Rect(f.x0, cy - U(11), wa + U(2), U(22));
            Text(br, BrandA, HeavyItalic, bs, bc);
            br.x += wa + U(1); br.width = ws + U(2); Text(br, BrandSlash, HeavyItalic, bs, Team);
            br.x += ws + U(1); br.width = wb + U(2); Text(br, BrandB, HeavyItalic, bs, bc);
        }
        if (nav)
        {
            int t = PillTabsTap(new Rect(f.x1, cy - U(15), 0f, U(30)), NavNames, active >= NavChallenges && active <= NavSettings ? active - 1 : -1, NavSize, true, true, KeyNavPill);
            if (t >= 0) hit = t + 1;
            DownloadsNav(f.x1, cy, active == NavDownloads, ref hit);
            // a reward waiting in Challenges: a small red dot on its tab (the tab positions were just laid out above)
            if (Challenges.HasReward && active != NavChallenges) Rect(new Rect(pillX[NavChallenges - 1] + pillW[NavChallenges - 1] - U(13), cy - U(10), U(6), U(6)), Red, 999f);
        }
        else if (caption != null) MastCaption(f, cy, bw, caption);
        return hit;
    }

    // the grey caption pill at the right of a nav-less masthead (both wordmark sizes); bw = the wordmark's width
    static void MastCaption(Frame f, float cy, float bw, string caption)
    {
        string cs = Caps(caption); float cw = f.x1 - f.x0 - bw - U(30);
        float sz = Fit(cs, Heavy, 8.5f, cw - U(24), 6.5f), tw = Width(cs, Heavy, sz) + U(24);
        var pr = new Rect(f.x1 - tw, cy - U(13), tw, U(26));
        Rect(pr, Chip, 999f);
        Text(pr, cs, Heavy, sz, InkSub, TextAnchor.MiddleCenter);
    }

    // ---- the Downloads button, left of the nav, while the Downloads list has anything (Core/Downloads.cs, MenuDownloads.cs):
    // an arrow into a tray; a bar under it while one saves, a count while some wait, a green dot for one finished that
    // the page has not shown yet. Nothing is drawn (one test) while the list is empty.
    static readonly string[] BadgeNums = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "9+" };
    static bool DownloadsShown(bool on) => true;   // (Adi, Dec 17: always there, in the Play tab's place)
    // the Downloads button's left edge and the logo's right edge
    public static float DownloadsLeft(Frame f) => f.x1 - PillTabsWidth(NavNames, NavSize) - U(8) - U(30);
    static void DownloadsNav(float x1, float cy, bool on, ref int hit)
    {
        if (!DownloadsShown(on)) return;
        float s = U(30), x = x1 - PillTabsWidth(NavNames, NavSize) - U(8) - s;
        var r = new Rect(Mathf.Round(x), Mathf.Round(cy - s * 0.5f), s, s);
        if (Press(new Rect(r.x - U(6), r.y - U(7), r.width + U(12), r.height + U(14)), true, out float p)) hit = NavDownloads;
        if (Event.current.type != EventType.Repaint) return;
        Rect(r, on ? Chosen : p > 0.01f ? ChipHi : Chip, 999f);
        float t = Mathf.Max(1.5f, Mathf.Round(s * 0.07f)), cx = r.center.x;
        Rect(new Rect(cx - t * 0.5f, r.y + s * 0.25f, t, s * 0.32f), Fg, 99f);                  // the stem
        Icon(new Rect(cx - s * 0.18f, r.y + s * 0.37f, s * 0.36f, s * 0.32f), IconDown, Fg);   // the head
        Rect(new Rect(cx - s * 0.19f, r.y + s * 0.70f, s * 0.38f, t), Fg, 99f);                  // the tray
        var w = Downloads.Working;
        if (w != null && w.state == Downloads.State.Running)
        {
            var bar = new Rect(r.x + U(4), r.yMax + U(3), r.width - U(8), Mathf.Max(2f, Mathf.Round(U(2.5f))));
            Rect(bar, PaperTrack, 99f);
            Rect(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * Mathf.Clamp01(w.progress)), bar.height), Team, 99f);
        }
        int pend = Downloads.Pending;
        if (pend > 0)
        {
            string n = BadgeNums[Mathf.Min(pend, 10)]; float bw = Mathf.Max(U(15), Width(n, Heavy, 7.5f) + U(8)), bh = U(15);
            var b = new Rect(r.xMax - bw * 0.6f, r.y - U(4), bw, bh);
            Rect(b, Team, 999f);
            Text(b, n, Heavy, 7.5f, OnColor(Team), TextAnchor.MiddleCenter);
        }
        else if (Downloads.Unseen > 0) Rect(new Rect(r.xMax - U(9), r.y + U(1), U(8), U(8)), GoodInk, 999f);
    }

    // ---- a row of items in a dark grey pill, the chosen one a raised grey pill (that slides to a new choice); returns the item
    // tapped (alwaysReport: also the chosen one, for the nav), or sel. r: x is the left edge (rightAlign: the right edge),
    // height = the pill's; width ignored (the pill is as wide as its items). key: a stable number per control.
    public static float PillTabsWidth(string[] names, float size)
    {
        float w = U(8);
        for (int i = 0; i < names.Length; i++) w += Width(Upper(names[i]), Heavy, size) + U(26);
        return w;
    }
    static readonly float[] pillX = new float[16], pillW = new float[16];
    public static int PillTabs(Rect r, string[] names, int sel, float size, bool enabled, bool rightAlign, int key)
    {
        int t = PillTabsTap(r, names, sel, size, enabled, rightAlign, key);
        return t >= 0 && t != sel ? t : sel;
    }
    // as PillTabs, but returns the item tapped (the chosen one too) or -1
    public static int PillTabsTap(Rect r, string[] names, int sel, float size, bool enabled, bool rightAlign, int key)
    {
        int n = Mathf.Min(names.Length, pillX.Length);
        float pad = U(4), ih = r.height - 2f * pad, w = PillTabsWidth(names, size);
        float x0 = rightAlign ? r.x - w : r.x, x = x0 + pad;
        for (int i = 0; i < n; i++) { pillW[i] = Width(Upper(names[i]), Heavy, size) + U(26); pillX[i] = x; x += pillW[i]; }
        Rect(new Rect(x0, r.y, w, r.height), Chip, 999f);
        // the black pill: slides to a new choice
        float hs = -10f;
        if (sel >= 0 && sel < n)
        {
            hs = Mathf.Clamp(Smooth(key, sel, 16f), 0f, n - 1);
            int a = Mathf.Clamp(Mathf.FloorToInt(hs), 0, n - 1), b = Mathf.Min(n - 1, a + 1); float k = hs - a;
            Rect(new Rect(Mathf.Lerp(pillX[a], pillX[b], k), r.y + pad, Mathf.Lerp(pillW[a], pillW[b], k), ih), Chosen, 999f);
        }
        int tap = -1;
        float tpad = Mathf.Max(0f, (U(44) - r.height) * 0.5f);
        for (int i = 0; i < n; i++)
        {
            string nm = Upper(names[i]);
            var ir = new Rect(pillX[i], r.y + pad, pillW[i], ih);
            if (Press(new Rect(pillX[i], r.y - tpad, pillW[i], r.height + 2f * tpad), enabled, out float p)) tap = i;
            if (p > 0.01f && i != sel) Rect(ir, A(ChipHi, p), 999f);
            float on = Mathf.Clamp01(1f - Mathf.Abs(hs - i));
            Text(ir, nm, Heavy, size, Color.Lerp(InkSub, Fg, Mathf.Max(p, on)), TextAnchor.MiddleCenter);
        }
        return tap;
    }

    // ---- the rating badges (Resources/Ui/UiBadges.png, 6x3 cells; Tools/UiIcons/build_badges.py): one shield family for the
    // driver rating (cells 0-5: E D C B A A+), the safety rating (6-11: S1 .. S6) and the ranked tiers (12-17). r is the
    // square the badge is drawn in; pips 1..3 = the step inside a grade (lit pips), -1 none (drawn when the badge is big enough)
    public const int BadgeDr = 0, BadgeSr = 6, BadgeRank = 12;
    static Texture2D badgeTex;
    public static void Badge(Rect r, int cell, int pips = -1)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (badgeTex == null) { badgeTex = Resources.Load<Texture2D>("Ui/UiBadges"); if (badgeTex == null) return; }
        GUI.DrawTextureWithTexCoords(r, badgeTex, new Rect((cell % 6) / 6f, 1f - (cell / 6 + 1) / 3f, 1f / 6f, 1f / 3f));
        if (pips < 1 || r.height < U(26)) return;
        float pw = r.width * 0.085f, ph = r.height * 0.034f, gap = r.width * 0.035f, tot = 3f * pw + 2f * gap;
        float x = r.center.x + r.width * 0.02f - tot * 0.5f, y = r.y + r.height * 0.805f;
        for (int i = 0; i < 3; i++) Slant(new Rect(x + i * (pw + gap), y, pw, ph), i < pips ? Fg : A(Fg, 0.22f));
    }

    // ---- idle motion (Adi, Dec 17: the Home should not feel static; the driver already moves): slow, small and staggered by a
    // phase so neighbours never move together. A sin per call, no allocations, no textures of its own.
    public const float PopPeriod = 7f;
    // -1..1, one cycle per period seconds
    public static float Wave(float period, float phase) => Mathf.Sin((Time.unscaledTime / period + phase) * 6.2831853f);
    // 0 most of the time; once per PopPeriod a quick 0 -> 1 -> 0 bump (0.55 s)
    public static float PopAmount(float phase)
    {
        float t = Time.unscaledTime / PopPeriod + phase; t -= Mathf.Floor(t);
        const float len = 0.55f / PopPeriod;
        if (t >= len + 0.1f / PopPeriod) return 0f;
        Busy(0.15f);   // (the menu's 60 Hz for the pop: smooth, and only for that half second)
        return t < len ? Mathf.Sin(t / len * Mathf.PI) : 0f;
    }
    // r grown about its centre by the pop (up to +6%)
    public static Rect Pop(Rect r, float phase)
    {
        float k = 0.06f * PopAmount(phase); if (k <= 0f) return r;
        float dx = r.width * k * 0.5f, dy = r.height * k * 0.5f;
        return new Rect(r.x - dx, r.y - dy, r.width + 2f * dx, r.height + 2f * dy);
    }
    // a soft glow behind an emblem that breathes (period ~4.6 s) and brightens a little with the pop
    public static void IdleGlow(Rect r, float phase, Color tint, float alpha)
    {
        float a = alpha * (0.75f + 0.25f * Wave(4.6f, phase) + 0.6f * PopAmount(phase));
        float g = Mathf.Max(r.width, r.height) * 1.7f;
        Rays(new Rect(r.center.x - g * 0.5f, r.center.y - g * 0.5f, g, g), tint, a, true);
    }
    // a rating badge with the idle look: the glow behind it and the pop
    public static void BadgeIdle(Rect r, int cell, int pips, float phase)
    {
        IdleGlow(r, phase, Fg, 0.10f);
        Badge(Pop(r, phase), cell, pips);
    }
    // a faint light that sweeps across a slanted card every period seconds (three soft bands, the card's own lean, so it never
    // leaves the card); x0..x1: the card's left and right edges at the top
    public static void Sheen(Rect card, float period, float phase, float alpha)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        float t = Time.unscaledTime / period + phase; t -= Mathf.Floor(t);
        const float run = 0.22f;   // the sweep takes this share of the period; the card rests the rest of the time
        if (t >= run) return;
        Busy(0.15f);   // (60 Hz while the light crosses: a smooth sweep)
        float u = t / run, bw = U(56), x = card.x + (card.width - bw) * u;
        float a = alpha * Mathf.Sin(u * Mathf.PI) * (1f / 6f);
        // six nested bands, narrower towards the middle: stacked they make a soft ramp with no hard edge
        for (int i = 0; i < 6; i++) { float k = 1f - i / 6f, w = bw * k; Slant(new Rect(x + (bw - w) * 0.5f, card.y, w, card.height), A(Color.white, a)); }
    }

    // ---- the "premium" treatment under a hero (Adi, Dec 13: the ranked rank-up picture): 12 degree light rays fading out round
    // it and a soft glow, both from one texture (Resources/Ui/UiRays.png, Tools/UiIcons/build_rays.py), tinted by the caller
    static Texture2D raysTex;
    public static void Rays(Rect r, Color tint, float alpha, bool glowOnly = false)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (raysTex == null) { raysTex = Resources.Load<Texture2D>("Ui/UiRays"); if (raysTex == null) return; }
        var oc = GUI.color; tint.a = alpha * oc.a;
        GUI.color = tint;
        GUI.DrawTextureWithTexCoords(r, raysTex, new Rect(0.5f, 0f, 0.5f, 1f));                 // the glow
        if (!glowOnly) GUI.DrawTextureWithTexCoords(r, raysTex, new Rect(0f, 0f, 0.5f, 1f));    // the rays
        GUI.color = oc;
    }

    // ---- the primary button: a red parallelogram, white ExtraBold Italic capitals and an arrow
    public static float BlackButtonWidth(string label, float size = 16f) => Width(Upper(label), HeavyItalic, size) + U(size * 0.95f) + U(10) + U(60) + SlantW(U(50)) * 2f;
    public static bool BlackButton(Rect r, string label, float size = 16f, bool enabled = true) => SlantButton(r, label, Team, true, size, enabled);
    // a slanted button in any colour (label colour from the block), with or without the arrow
    public static bool SlantButton(Rect r, string label, Color bg, bool arrow, float size = 16f, bool enabled = true)
    {
        bool clicked = Press(r, enabled, out float p);
        PushAlpha(enabled ? 1f : 0.3f);
        Color fg = OnColor(bg);
        Slant(r, Color.Lerp(bg, PressedOf(bg), p));
        string s = Upper(label);
        float sk = SlantW(r.height), aw = arrow ? Mathf.Round(U(size * 0.95f)) : 0f, gap = arrow ? U(10) : 0f;
        float ts = Fit(s, HeavyItalic, size, r.width - 2f * sk - U(28) - aw - gap, size * 0.6f);
        float tw = Width(s, HeavyItalic, ts), x = r.center.x - (tw + gap + aw) * 0.5f;
        Text(new Rect(x, r.y, tw + U(4), r.height), s, HeavyItalic, ts, fg);
        if (arrow) Icon(new Rect(x + tw + gap, r.center.y - aw * 0.5f, aw, aw), IconArrow, fg);
        PopAlpha();
        return clicked;
    }

    // ---- a secondary action: a raised grey parallelogram, the title in italic capitals, an optional grey sub-line
    // ("PRACTICE / Free practice"). armed (tap again to confirm): red.
    public static float InkButtonWidth(string title, string sub, float size = 12f) =>
        Mathf.Max(Width(Upper(title), HeavyItalic, size), sub != null ? Width(sub, Body, size * 0.78f) : 0f) + U(22) + SlantW(U(44)) * 2f;
    public static bool InkButton(Rect r, string title, string sub, float size = 12f, bool enabled = true, bool armed = false)
    {
        bool clicked = Press(r, enabled, out float p);
        PushAlpha(enabled ? 1f : 0.3f);
        Color bg = armed ? Team : Chosen;
        Slant(r, Color.Lerp(bg, PressedOf(bg), p));
        float sk = SlantW(r.height), tx = r.x + sk + U(10), tw = r.width - 2f * sk - U(16);
        string t = Upper(title);
        float th = U(size * 1.25f), sh = sub != null ? U(size * 0.95f) : 0f, y0 = r.center.y - (th + sh) * 0.5f;
        Text(new Rect(tx, y0, tw + U(6), th), t, HeavyItalic, Fit(t, HeavyItalic, size, tw, size * 0.7f), Fg);
        if (sub != null) Text(new Rect(tx - SlantW(sh) * 0.6f, y0 + th, tw + U(6), sh), sub, Body, Fit(sub, Body, size * 0.78f, tw, size * 0.6f), InkSoft);
        PopAlpha();
        return clicked;
    }

    // ---- a mode tile (Home): a slanted colour block, a white line icon, the title and a sub-line
    public static float TileWidth(string title, string sub, float h)
    {
        float tw = Mathf.Max(Width(Upper(title), HeavyItalic, 10.8f), sub != null ? Width(sub, Body, 8.7f) : 0f);
        return SlantW(h) * 2f + U(12) + U(17) + U(9) + tw + U(14);
    }
    // a dark grey slanted tile: a line icon, the title in italic capitals, a grey sub-line
    public static bool Tile(Rect r, int icon, string title, string sub, bool enabled = true)
    {
        bool clicked = Press(r, enabled, out float p);
        PushAlpha(enabled ? 1f : 0.35f);
        Slant(r, Color.Lerp(Chip, ChipHi, p));
        float sk = SlantW(r.height), x = r.x + sk + U(10), isz = U(17);
        string t = Upper(title);
        // narrow screens (4:3, 16:10): the icon makes way when the name would not fit even at its smallest size
        bool icon1 = Width(t, HeavyItalic, 7.5f) <= r.xMax - sk - U(8) - (x + isz + U(9));
        if (icon1) { Icon(new Rect(x, r.center.y - isz * 0.5f, isz, isz), icon, Fg); x += isz + U(9); }
        float tw = r.xMax - sk - U(8) - x;
        float th = U(14), sh = sub != null ? U(12) : 0f, y0 = r.center.y - (th + sh) * 0.5f;
        Text(new Rect(x, y0, tw + U(4), th), t, HeavyItalic, Fit(t, HeavyItalic, 10.8f, tw, 7.5f), Fg);
        if (sub != null) Text(new Rect(x - SlantW(sh) * 0.5f, y0 + th, tw + U(4), sh), sub, Body, Fit(sub, Body, 8.7f, tw, 6.5f), InkSub);
        PopAlpha();
        return clicked;
    }

    // ---- a slanted block with an icon (−, +, ‹, ›): the whole rect is the touch target
    public static bool BlockButton(Rect r, int icon, Color bg, bool enabled = true, float iconK = 0.5f)
    {
        bool clicked = Press(r, enabled, out float p);
        PushAlpha(enabled ? 1f : 0.25f);
        Slant(r, Color.Lerp(bg, PressedOf(bg), p));
        float s = Mathf.Min(r.width, r.height) * iconK;
        Icon(new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s), icon, OnColor(bg));
        PopAlpha();
        return clicked;
    }

    // ---- a text link (Back / Menu): ExtraBold Italic capitals with an optional grey sub-line ("‹ BACK / Home").
    // The rect is the touch target (>= 44 high); the text block is centred in it vertically. Red while pressed;
    // armed (tap again to confirm): a red underline under the title.
    public static float LinkWidth(string title, string sub, float size = 13f) => Mathf.Max(Width(Upper(title), HeavyItalic, size), sub != null ? Width(sub, Body, size * 0.85f) : 0f);
    public static bool Link(Rect r, string title, string sub, bool enabled = true, float size = 13f, TextAnchor align = TextAnchor.MiddleLeft, bool armed = false)
    {
        bool clicked = Press(r, enabled, out float p);
        PushAlpha(enabled ? 1f : 0.35f);
        Color tc = Color.Lerp(Fg, Red, p);
        string t = Upper(title);
        float th = U(size * 1.3f), sh = sub != null ? U(size * 1.1f) : 0f, y0 = r.center.y - (th + sh) * 0.5f;
        Text(new Rect(r.x, y0, r.width, th), t, HeavyItalic, size, tc, align);
        if (sub != null) Text(new Rect(r.x, y0 + th, r.width, sh), sub, Body, size * 0.85f, armed ? Fg : InkSub, align);
        if (armed)
        {
            float tw = Width(t, HeavyItalic, size), ux = align == TextAnchor.MiddleRight ? r.xMax - tw : r.x;
            Rect(new Rect(ux, y0 + th - U(1), tw, Mathf.Max(2f, Mathf.Round(U(2f)))), Red);
        }
        PopAlpha();
        return clicked;
    }

    // ---- a text glyph button ("−", "+", "‹", "›"): the whole rect is the touch target; red while pressed
    public static bool Glyph(Rect r, string glyph, float size = 20f, bool enabled = true)
    {
        bool clicked = Press(r, enabled, out float p);
        Text(r, glyph, Heavy, size, enabled ? Color.Lerp(Fg, Red, p) : A(Fg, 0.22f), TextAnchor.MiddleCenter);
        return clicked;
    }
    public const string Minus = "−", Plus = "+", Prev = "‹", Next = "›";

    // ---- "‹ value ›" picker: raised grey slanted ‹ › blocks at the ends of a dark slanted plate; returns the new index
    public static int Stepper(Rect r, string value, int index, int count, bool wrap = true, float size = 14f)
    {
        float bw = Mathf.Min(U(44), r.width * 0.3f);
        var lb = new Rect(r.x, r.y, bw, r.height); var rb = new Rect(r.xMax - bw, r.y, bw, r.height);
        Slant(new Rect(r.x + bw * 0.5f, r.y, r.width - bw, r.height), Chip);
        if (BlockButton(lb, IconChevL, Chosen, wrap || index > 0, 0.46f)) index = wrap ? (index - 1 + count) % count : Mathf.Max(0, index - 1);
        if (BlockButton(rb, IconChevR, Chosen, wrap || index < count - 1, 0.46f)) index = wrap ? (index + 1) % count : Mathf.Min(count - 1, index + 1);
        var mid = new Rect(r.x + bw, r.y, r.width - 2 * bw, r.height);
        Text(mid, value, HeavyItalic, Fit(value, HeavyItalic, size, mid.width - U(8), size * 0.65f), Fg, TextAnchor.MiddleCenter);
        return index;
    }

    // ---- tabs: the black pill segmented control (left-aligned at r.x); returns the new choice
    public static int Tabs(Rect r, string[] names, int sel, float size = 12.5f, bool enabled = true) =>
        PillTabs(new Rect(r.x, r.y, 0f, Mathf.Max(r.height, U(28))), names, sel, size * 0.82f, enabled, false, 0x7AB0000 ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(names));

    // ---- data: a tracked caption over a value (no box); returns the width used
    public static float DatumWidth(string caption, string value, float valueSize = 15f) => Mathf.Max(Width(Caps(caption), Heavy, 8.3f), Width(value, HeavyItalic, valueSize));
    public static void Datum(Rect r, string caption, string value, Color valueCol, float valueSize = 15f, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        Kicker(new Rect(r.x, r.y, r.width, U(13)), caption, 9f, anchor);
        Text(new Rect(r.x, r.y + U(13), r.width, Mathf.Max(U(valueSize * 1.3f), r.height - U(13))), value, HeavyItalic, valueSize, valueCol, anchor);
    }

    // ---- a small slanted tag ("+18 PTS", "LEVEL UP", "SELECTED"): bg block, fg text
    public static float StampWidth(string text, float size = 9f) => Width(text, Heavy, size) + U(14);
    public static void Stamp(Rect r, string text, Color bg, Color fg, float size = 9f)
    {
        Slant(r, bg);
        Text(r, text, Heavy, size, fg, TextAnchor.MiddleCenter);
    }

    // ---- a change as a quiet tag: a grey slanted tag, a tiny arrow (green up / orange down; none when unchanged) and the
    // value in ink ("+12", "–3", "±0"). Returns its width.
    public static float DeltaWidth(string text, float size = 9f) => Width(text, Heavy, size) + U(16) + U(size);
    public static void Delta(Rect r, string text, int sign, float size = 9f)
    {
        Slant(r, Chip);
        float aw = sign != 0 ? U(size) : 0f, tw = Width(text, Heavy, size), x = r.center.x - (tw + aw + (sign != 0 ? U(3) : 0f)) * 0.5f;
        if (sign != 0) Icon(new Rect(x, r.center.y - aw * 0.5f, aw, aw), sign > 0 ? IconUp : IconDown, sign > 0 ? GoodInk : BadInk);
        Text(new Rect(x + aw + (sign != 0 ? U(3) : 0f), r.y, tw + U(4), r.height), text, Heavy, size, Fg);
    }

    // ---- a meter: a track with a fill (Fg by default)
    public static void Meter(Rect r, float frac) => Meter(r, frac, Fg);
    public static void Meter(Rect r, float frac, Color fill)
    {
        Rect(r, PaperTrack);
        if (frac > 0.001f) Rect(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * Mathf.Clamp01(frac)), r.height), fill);
    }

    // ---- a table row: a quiet divider under it; the player's row grey with a small slanted accent mark just left of it
    public static void PaperRow(Rect r, bool player)
    {
        if (player)
        {
            Rect(r, PlayerTint);
            float mw = Mathf.Max(3f, Mathf.Round(U(4f))) + SlantW(r.height);
            Slant(new Rect(r.x - mw - U(2), r.y, mw, r.height), Team);
        }
        Hair(r.x, r.xMax, r.yMax - HairPx, PaperTrack);
    }

    // ---- the giant italic number (driver number, finishing position): ExtraBold Italic
    public static void BigNumber(Rect r, string s, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft) => Text(r, s, HeavyItalic, size, c, anchor);
    // the giant number in ink with Option B's red slanted bar after it (bottom-aligned with the figure); returns its right edge
    public static float BigNumberBar(Rect r, string s, float size, Color numCol, Color barCol, float barK = 1f)
    {
        Text(r, s, HeavyItalic, size, numCol);
        float w = Width(s, HeavyItalic, size), h = U(size * 0.74f), bw = Mathf.Round(U(size * 0.1f * barK));
        float by = r.center.y + U(size * 0.38f) - h;
        var bar = new Rect(r.x + w + U(size * 0.08f), by, bw + SlantW(h, 14f), h);
        Slant(bar, barCol, 14f);
        return bar.xMax;
    }
}
