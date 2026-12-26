// CareerScreens.cs — the career's chapter page in the Earth menu's look (Adi, Dec 22-25: career mode with chapters,
// events and a rival; "premium, visual, not text heavy"; restrained celebrations). One page: the chapter on the left
// (its circuit's outline, the rival, the stars won), its events as plates on the right (three marks each, gold when
// won; the rival race locked until enough are), and the bottom row of the family: back in its fixed place, a bar with
// the chosen event's targets (or the result just driven), the one coloured block (START / CONTINUE).
//  * The rules, the data and the saves are Career/CareerMode.cs (AI and race flow lane). This class only reads them.
//  * MenuUI owns the navigation: Draw() says what was tapped (Tap*). Nothing here knows MenuUI.
//  * No allocation per frame: every string is built in Open() / Read(), when the page opens or a result comes in.
using UnityEngine;

public sealed class CareerScreens
{
    public const int TapNone = 0, TapBack = 1, TapStart = 2, TapRetry = 3;
    static readonly Color Gold = new Color(0.85f, 0.69f, 0.33f);
    static readonly string[] ChapterNo = { "Chapter 1", "Chapter 2", "Chapter 3", "Chapter 4", "Chapter 5", "Chapter 6", "Chapter 7", "Chapter 8", "Chapter 9" };

    int ch, sel; bool result, goal; float resT0, goalT0;
    string[][] tgt;   // each event's targets with their unit, one star first (the goal view)
    string[] title, target, best, sub; int[] stars; bool[] open;
    string rivalLine = "", starsLine = "", needLine = "", resLine = "", resSub = "";
    int chStars, chMax, chNeed;

    public int Chapter => ch;
    public void ShotGoal(int e) { if (title != null && e >= 0 && e < title.Length) { sel = e; goal = true; goalT0 = Time.unscaledTime - 9f; } }   // DebugShots menu=career goal=n
    public int Selected => sel;

    // the page opens; withResult: an event has just ended (CareerMode.LastResult)
    public void Open(bool withResult)
    {
        var r = withResult ? CareerMode.LastResult : null;
        intro = false; goal = false;
        if (r != null) { ch = Mathf.Clamp(r.chapter, 0, CareerMode.Chapters.Length - 1); sel = r.ev; }
        else { ch = 0; for (int c = 0; c < CareerMode.Chapters.Length; c++) if (CareerMode.ChapterOpen(c)) ch = c; }
        Read();
        if (r == null)
        {   // the first event that still has stars to win (the rival race once it is open)
            sel = 0;
            for (int e = 0; e < stars.Length; e++) if (open[e] && stars[e] < (e == stars.Length - 1 ? 1 : 3)) { sel = e; break; }
        }
        sel = Mathf.Clamp(sel, 0, stars.Length - 1);
        result = r != null; resT0 = Time.unscaledTime;
        if (r != null)
        {
            var ev = CareerMode.Events(ch)[sel];
            resStars = r.why != null ? 0 : ev.IsRival ? (r.won ? 1 : 0) : r.stars;
            resLine = r.why != null ? r.why : ev.IsRival ? (r.won ? "Rival beaten" : "Not this time") : ev.kind == CareerKind.Launch || ev.kind == CareerKind.Corner ? r.value + " s" : r.value;
            resNote = r.why != null ? "" : r.chapterWon ? "Chapter won" : r.rivalOpened ? "The rival race is open" : r.newBest ? "New best" : r.best != null && !ev.IsRival ? "Best " + r.best : "";
            resSub = resStars >= (ev.IsRival ? 1 : 3) ? "Every star won here" : "Retry for more stars, or continue";
            MenuProfile.Load();
            earn[0] = "+" + r.xp + " XP"; earn[1] = MenuProfile.Level.ToString(); earn[2] = DriverRating.Grades[MenuProfile.DrGrade]; earn[3] = MenuProfile.Safety;
            earnFrac[1] = MenuProfile.XpFrac; earnFrac[2] = MenuProfile.DrFrac; earnFrac[3] = MenuProfile.SrFrac;
        }
    }

    void Read()
    {
        var evs = CareerMode.Events(ch); int n = evs.Length;
        if (title == null || title.Length != n) { title = new string[n]; target = new string[n]; best = new string[n]; sub = new string[n]; tgt = new string[n][]; stars = new int[n]; open = new bool[n]; }
        for (int e = 0; e < n; e++)
        {
            title[e] = evs[e].Title.ToUpperInvariant();
            stars[e] = CareerMode.Stars(ch, e); open[e] = CareerMode.Open(ch, e);
            var t = CareerMode.Targets(ch, e);
            target[e] = t.Length == 0 ? "Beat " + CareerMode.Chapters[ch].rival : string.Join("   ", t) + "   " + evs[e].Unit;
            bool secs = evs[e].kind == CareerKind.Launch || evs[e].kind == CareerKind.Corner;
            tgt[e] = t; if (secs) for (int i = 0; i < t.Length; i++) t[i] += " s";
            string b = CareerMode.Best(ch, e);
            best[e] = b != null ? "Best " + b : "";
            sub[e] = b != null ? target[e] + "      Best " + b : target[e];
        }
        var c = CareerMode.Chapters[ch];
        chStars = CareerMode.ChapterStars(ch); chMax = c.MaxStars; chNeed = c.StarsForRival;
        rivalLine = "Rival  \u00b7  " + c.rival;
        starsLine = chStars + " / " + chMax;
        needLine = CareerMode.Won(ch) ? "Chapter won" : chStars >= chNeed ? "The rival race is open" : (chNeed - chStars) + " more to race " + c.rival;
    }

    static float In(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    // the stars of an event (one for the rival race): gold when won, each after its turn (show: seconds x 2 into the reveal)
    void Stars(float x, float y, float sz, int won, int of, float show)
    {
        var t = StarTex();
        for (int i = 0; i < of; i++)
        {
            bool on = i < won && show > i;
            float k = on ? 1f + 0.5f * (1f - UiKit.EaseOut(show - i)) : 1f, s = sz * k;   // a won star settles from a little larger
            GUI.DrawTexture(new Rect(x + i * sz * 1.25f + (sz - s) * 0.5f, y + (sz - s) * 0.5f, s, s), t, ScaleMode.StretchToFill, true, 0f,
                UiKit.TintOf(on ? Gold : UiKit.A(Color.white, 0.22f)), 0f, 0f);
        }
    }

    // a five-point star, drawn once into a small texture (96 x 96, 36 KB; Release gives it back)
    Texture2D star;
    Texture2D StarTex()
    {
        if (star != null) return star;
        const int N = 96; var px = new Color32[N * N];
        var vx = new float[10]; var vy = new float[10];
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.PI * (0.5f + i * 0.2f), rad = (i & 1) == 0 ? 0.49f : 0.205f;
            vx[i] = (0.5f + Mathf.Cos(a) * rad) * N; vy[i] = (0.47f + Mathf.Sin(a) * rad) * N;
        }
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                    {
                        float qx = x + (sx + 0.5f) / 3f, qy = y + (sy + 0.5f) / 3f; bool inside = false;
                        for (int i = 0, j = 9; i < 10; j = i++)
                            if ((vy[i] > qy) != (vy[j] > qy) && qx < (vx[j] - vx[i]) * (qy - vy[i]) / (vy[j] - vy[i]) + vx[i]) inside = !inside;
                        if (inside) hit++;
                    }
                px[y * N + x] = new Color32(255, 255, 255, (byte)(hit * 255 / 9));
            }
        star = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        star.SetPixels32(px); star.Apply(false, true);
        return star;
    }

    // the chapter's pictures (Ui/CareerChN.jpg, Tools/UiIcons/build_career.py): cell = the event; a chapter without a sheet
    // (or an event past its cells) keeps the plain plate. One draw either way.
    const float SheetW = 2048f, SheetH = 1024f; const int CellAir = 5;
    static readonly float[] Cells = { 0, 0, 512, 300, 512, 0, 512, 300, 0, 300, 512, 300, 512, 300, 512, 300, 0, 600, 1024, 296, 1024, 0, 1024, 352 };
    static readonly string[] Sheet = { "Ui/CareerCh1" };
    Texture2D photos; int photosFor = -1;
    void Pic(Rect r, int cell, float bright)
    {
        if (photosFor != ch) { Release(); photosFor = ch; if (ch < Sheet.Length) photos = Resources.Load<Texture2D>(Sheet[ch]); }
        int i = cell * 4;
        if (photos == null || i + 3 >= Cells.Length || r.height < 1f) { EarthHome.Plate(r, false); return; }
        float x = Cells[i], y = Cells[i + 1], w = Cells[i + 2], h = Cells[i + 3], ar = r.width / r.height;
        if (ar > w / h) { float nh = w / ar; y += (h - nh) * (cell == CellAir ? 0.5f : 0.7f); h = nh; } else { float nw = h * ar; x += (w - nw) * 0.5f; w = nw; }
        var oc = GUI.color; GUI.color = new Color(oc.r * bright, oc.g * bright, oc.b * bright, oc.a);
        GUI.DrawTextureWithTexCoords(r, photos, new Rect(x / SheetW, 1f - (y + h) / SheetH, w / SheetW, h / SheetH));
        GUI.color = oc;
    }

    // the pictures and the star, back to the system (MenuUI.ReleaseStudio: before a session loads; the page loads them again)
    public void Release()
    {
        if (photos != null) Resources.UnloadAsset(photos);
        if (star != null) Object.Destroy(star);
        if (air != null) Resources.UnloadAsset(air);
        photos = null; star = null; air = null; photosFor = -1; leaveT0 = -9f;
    }

    // ---- the way in (Adi, Dec 23-26): the Earth turns to the chapter's circuit and the view falls to it into cloud
    // (EarthHome.Dive, drawn by the caller); out of the cloud comes the circuit from the air (the game's own aerial view,
    // Ui/CareerChNAir: loaded inside the cloud, given back when the page stands), its name, and then the picture settles
    // into the chapter's box as the page opens. Once per chapter in a run of the game; a tap skips it.
    static readonly string[] AirSheet = { "Ui/CareerCh1Air" };
    const float AirHold = 0.3f, AirClear = 1.3f, AirStay = 3.4f, AirLeave = 1.0f;
    static readonly Color Cloud = new Color(0.93f, 0.95f, 0.97f);
    Texture2D air; bool intro; float introT0, leaveT0 = -9f; int introSeen = -1;
    public bool Intro => intro;
    public float IntroTime => Time.unscaledTime - introT0;
    public void BeginIntro() { intro = introSeen != ch; introT0 = Time.unscaledTime; leaveT0 = -9f; }

    // a picture filling r (cropped to its shape, never stretched), zoom > 1: closer
    const float AirAspect = 2048f / 722f;   // the aerial picture's real shape (build_career.py stores it 2048 x 1024)
    static void Cover(Rect r, Texture2D t, float zoom, float alpha)
    {
        float ar = r.width / Mathf.Max(1f, r.height), ta = AirAspect, uw = 1f, uh = 1f;
        if (ar > ta) uh = ta / ar; else uw = ar / ta;
        uw /= zoom; uh /= zoom;
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * alpha);
        GUI.DrawTextureWithTexCoords(r, t, new Rect(0.5f - uw * 0.5f, 0.5f - uh * 0.5f, uw, uh));
        GUI.color = oc;
    }

    // cloud: EarthHome.Dive's answer this frame. False when the way in is over (the caller opens the page).
    public bool DrawIntro(UiKit.Frame f, float cloud, string name)
    {
        var ev = Event.current;
        float t = IntroTime, tc = EarthHome.DiveTurn + EarthHome.DiveFall, ta = t - tc - AirHold;   // ta: seconds since the cloud began to clear
        if (ev.type == EventType.MouseDown) { ev.Use(); intro = false; introSeen = ch; if (air != null) { Resources.UnloadAsset(air); air = null; } return false; }
        UiKit.Busy(0.1f);
        if (ev.type != EventType.Repaint) return true;
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, w = f.x1 - f.x0 - 28f * U1;
        var full = new Rect(0f, 0f, Screen.width, Screen.height);
        if (cloud < 1f)
        {   // the Earth is on screen: the chapter and its circuit as big type, leaving as the fall begins
            float e = UiKit.EaseOut((t - 0.15f) / 0.95f) * (1f - Mathf.Clamp01((t - EarthHome.DiveTurn) / 0.5f)), lw = w * 0.46f, y = f.safe.y + 86f * U1;
            UiKit.PushAlpha(e);
            UiKit.Text(new Rect(x0, y, lw, 16f * U1), ChapterNo[Mathf.Min(ch, ChapterNo.Length - 1)], UiKit.Semi, 11.5f, UiKit.InkSub);
            UiKit.Text(new Rect(x0 - 2f * U1, y + 20f * U1, lw + 4f * U1, 58f * U1), name, UiKit.HeavyItalic, UiKit.Fit(name, UiKit.HeavyItalic, 46f, lw, 24f), UiKit.Fg);
            UiKit.Text(new Rect(x0, y + 82f * U1, lw, 16f * U1), rivalLine, UiKit.Body, 10.5f, UiKit.InkSoft);
            UiKit.PopAlpha();
            if (cloud > 0f) UiKit.Rect(full, UiKit.A(Cloud, cloud));
            return true;
        }
        if (air == null && ch < AirSheet.Length) air = Resources.Load<Texture2D>(AirSheet[ch]);
        if (air == null || ta > AirStay)
        {   // (no picture for this chapter: straight to the page out of the cloud)
            intro = false; introSeen = ch; leaveT0 = Time.unscaledTime;
            UiKit.Rect(full, air != null ? UiKit.A(Cloud, 0f) : Cloud);
            if (air != null) Cover(full, air, 1f, 1f);
            return false;
        }
        Cover(full, air, 1.14f - 0.14f * UiKit.EaseOut(Mathf.Max(0f, ta) / AirStay), 1f);
        float ec = 1f - UiKit.EaseInOut(ta / AirClear);
        if (ec > 0.002f) UiKit.Rect(full, UiKit.A(Cloud, ec));
        float en = UiKit.EaseOut((ta - 0.9f) / 1.0f);
        if (en > 0.002f)
        {
            UiKit.PushAlpha(en);
            float by = Screen.height - 40f * U1;
            UiKit.Rect(new Rect(0f, by - 92f * U1, Screen.width, 132f * U1), UiKit.A(Color.black, 0.34f));
            UiKit.Text(new Rect(x0, by - 78f * U1, w, 16f * U1), ChapterNo[Mathf.Min(ch, ChapterNo.Length - 1)], UiKit.Semi, 11.5f, UiKit.InkSoft);
            UiKit.Text(UiKit.Rise(new Rect(x0 - 2f * U1, by - 60f * U1, w, 52f * U1), en, 10f), name, UiKit.HeavyItalic, UiKit.Fit(name, UiKit.HeavyItalic, 42f, w * 0.7f, 22f), UiKit.Fg);
            UiKit.Text(new Rect(x0, by - 8f * U1, w, 16f * U1), rivalLine, UiKit.Body, 10.5f, UiKit.InkSoft);
            UiKit.PopAlpha();
        }
        return true;
    }

    // the aerial picture settling from the whole screen into the chapter's box (over the page, as it opens)
    void DrawLeave(Rect strip)
    {
        float t = (Time.unscaledTime - leaveT0) / AirLeave;
        if (t >= 1f || air == null)
        {
            if (air != null) { Resources.UnloadAsset(air); air = null; }
            return;
        }
        UiKit.Busy(0.1f);
        if (Event.current.type != EventType.Repaint) return;
        float k = UiKit.EaseInOut(t);
        var r = new Rect(Mathf.Lerp(0f, strip.x, k), Mathf.Lerp(0f, strip.y, k), Mathf.Lerp(Screen.width, strip.width, k), Mathf.Lerp(Screen.height, strip.height, k));
        Cover(r, air, 1f, 1f - Mathf.Clamp01((t - 0.8f) / 0.2f));
    }

    // the goal of the chosen event, shown after its card is tapped (Adi, Dec 26: "it should show the goal of the event in a
    // very simple ways ... Then he clicks continue"): over the event's picture one plain line of what to do, what is
    // counted, and what each star asks. Few words; the numbers are the picture.
    static readonly string[] GoalDo = { "GO THE MOMENT THE LIGHTS GO OUT", "TAKE THE CORNER AS FAST AS YOU CAN", "STAY ON THE TRACK, LAP AFTER LAP", "FINISH AS HIGH AS YOU CAN", "FINISH AHEAD OF YOUR RIVAL" };
    static readonly string[] GoalCount = { "Time lost at the start", "Time through the corner", "Clean laps in a row", "Your place at the flag", "" };
    void DrawGoal(Rect r, bool paint)
    {
        float t = Time.unscaledTime - goalT0;
        if (t < 2.4f) UiKit.Busy(0.1f);
        if (!paint) return;
        float U1 = UiKit.U(1), e0 = UiKit.EaseOut(t / 0.8f);
        int kind = Mathf.Clamp((int)CareerMode.Events(ch)[sel].kind, 0, GoalDo.Length - 1);
        UiKit.PushAlpha(e0);
        Pic(r, sel, 0.42f);
        float px = r.x + 18f * U1, pw = r.width - 36f * U1;
        UiKit.Text(new Rect(px, r.y + 12f * U1, pw, 18f * U1), title[sel], UiKit.HeavyItalic, 12.5f, UiKit.InkSoft);
        float e1 = UiKit.EaseOut((t - 0.15f) / 0.9f);
        UiKit.PushAlpha(e1);
        UiKit.Text(UiKit.Rise(new Rect(px - 1f * U1, r.y + 38f * U1, pw, 34f * U1), e1, 10f), GoalDo[kind], UiKit.HeavyItalic, UiKit.Fit(GoalDo[kind], UiKit.HeavyItalic, 24f, pw, 12f), UiKit.Fg);
        string cnt = GoalCount[kind].Length > 0 ? GoalCount[kind] : target[sel];
        UiKit.Text(new Rect(px, r.y + 74f * U1, pw, 16f * U1), cnt, UiKit.Body, 10.5f, UiKit.InkSoft);
        UiKit.PopAlpha();
        // what each star asks: one, two, three
        var tg = tgt[sel]; int n = tg.Length; float cw = pw / 3f, yy = r.yMax - 60f * U1, ss = 13f * U1;
        if (n == 0)
        {
            float e2 = UiKit.EaseOut((t - 0.6f) / 0.8f);
            UiKit.PushAlpha(e2);
            Stars(px, yy + 22f * U1, ss * 1.5f, 1, 1, 9f);
            UiKit.PopAlpha();
        }
        for (int i = 0; i < n && i < 3; i++)
        {
            float e2 = UiKit.EaseOut((t - 0.6f - 0.22f * i) / 0.8f);
            UiKit.PushAlpha(e2);
            float cx = px + i * cw, ry = UiKit.Rise(new Rect(0f, yy, 0f, 0f), e2, 8f).y;
            Stars(cx, ry, ss, i + 1, i + 1, 9f);
            UiKit.Text(new Rect(cx - 1f * U1, ry + 17f * U1, cw - 8f * U1, 26f * U1), tg[i], UiKit.HeavyItalic, 19f, UiKit.Fg);
            UiKit.PopAlpha();
        }
        UiKit.PopAlpha();
    }

    // the result of the event just driven, over its picture: the stars one after another, the number, then what it earned
    // (XP, level, driver rating, safety rating). Calm: each part fades up in its turn, nothing shakes or bursts.
    void DrawResult(Rect r, float since, bool paint)
    {
        if (!paint) return;
        float U1 = UiKit.U(1), t = Time.unscaledTime - resT0, e0 = UiKit.EaseOut(t / 0.9f);
        UiKit.PushAlpha(e0);
        Pic(r, sel, 0.46f);
        float px = r.x + 16f * U1, pw = r.width - 32f * U1;
        UiKit.Text(new Rect(px, r.y + 10f * U1, pw, 18f * U1), title[sel], UiKit.HeavyItalic, 12.5f, UiKit.InkSoft);
        // the stars: one every 0.55 s
        int of = sel == title.Length - 1 ? 1 : 3; float ss = 30f * U1, sw = ss * (1f + 1.25f * (of - 1));
        Stars(r.center.x - sw * 0.5f, r.y + 34f * U1, ss, resStars, of, (t - 0.7f) / 0.55f);
        // the number, and under it (never over it) what it means
        float e1 = UiKit.EaseOut((t - 0.7f - 0.55f * resStars) / 0.8f);
        UiKit.PushAlpha(e1);
        UiKit.Text(UiKit.Rise(new Rect(px, r.y + 70f * U1, pw, 36f * U1), e1, 8f), resLine, UiKit.HeavyItalic, UiKit.Fit(resLine, UiKit.HeavyItalic, 28f, pw, 14f), UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.Text(UiKit.Rise(new Rect(px, r.y + 104f * U1, pw, 16f * U1), e1, 8f), resNote, UiKit.Semi, 10f, Gold, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        // what it earned: four columns along the bottom
        float cw = pw / 4f, yy = r.yMax - 50f * U1;
        for (int i = 0; i < 4; i++)
        {
            float e2 = UiKit.EaseOut((t - 1.5f - 0.55f * resStars - 0.14f * i) / 0.8f);
            UiKit.PushAlpha(e2);
            float cx = px + i * cw, mw = cw - 14f * U1;
            UiKit.Text(new Rect(cx, UiKit.Rise(new Rect(0, yy, 0, 0), e2, 8f).y, mw, 12f * U1), EarnCap[i], UiKit.Semi, 8.6f, UiKit.InkSub);
            UiKit.Text(new Rect(cx, yy + 12f * U1, mw, 20f * U1), earn[i], UiKit.HeavyItalic, 15f, i == 0 ? Gold : UiKit.Fg);
            if (i > 0) UiKit.Meter(new Rect(cx, yy + 36f * U1, mw, Mathf.Max(2f, Mathf.Round(3f * U1))), earnFrac[i] * UiKit.EaseOut((t - 1.9f - 0.55f * resStars) / 1.2f), i == 1 ? Gold : UiKit.Fg);
            UiKit.PopAlpha();
        }
        UiKit.PopAlpha();
    }
    static readonly string[] EarnCap = { "Earned", "Level", "Driver rating", "Safety rating" };
    readonly string[] earn = { "", "", "", "" };
    readonly float[] earnFrac = new float[4];
    int resStars; string resNote = "";

    // name: the circuit's name in capitals; thumb: its outline (null until it is made)
    public int Draw(UiKit.Frame f, float since, string name)
    {
        if (title == null) Open(false);
        int tap = TapNone;
        bool paint = Event.current.type == EventType.Repaint;
        if (since < 2.6f || (result && Time.unscaledTime - resT0 < 2.6f)) UiKit.Busy(0.1f);
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, x1 = f.x1 - 14f * U1, W = x1 - x0, top = f.safe.y;
        float bh = 52f * U1, by = f.bottom - 38f * U1 - bh, sq = 44f * U1, gap = 8f * U1, mw = Mathf.Min(170f * U1, W * 0.24f);
        float cy0 = top + 70f * U1, cy1 = by - 10f * U1;

        // ---- left: the chapter
        float lw = Mathf.Min(250f * U1, W * 0.31f);
        float e0 = In(since, 0);
        UiKit.PushAlpha(e0);
        var box = UiKit.Rise(new Rect(x0, cy0, lw, cy1 - cy0), e0, 14f);
        float stripH = Mathf.Min(86f * U1, (cy1 - cy0) * 0.40f);
        if (paint)
        {
            EarthHome.Plate(box);
            float px = box.x + 14f * U1, pw = lw - 28f * U1, ty = box.y + stripH;
            Pic(new Rect(box.x, box.y, lw, stripH), CellAir, 1f);
            UiKit.Text(new Rect(px, ty + 8f * U1, pw, 16f * U1), ChapterNo[Mathf.Min(ch, ChapterNo.Length - 1)], UiKit.Semi, 10.5f, UiKit.InkSub);
            UiKit.Text(new Rect(px - 1f * U1, ty + 23f * U1, pw, 32f * U1), name, UiKit.HeavyItalic, UiKit.Fit(name, UiKit.HeavyItalic, 24f, pw, 13f), UiKit.Fg);
            UiKit.Text(new Rect(px, ty + 54f * U1, pw, 14f * U1), rivalLine, UiKit.Body, 9.6f, UiKit.InkSoft);
            // the stars won, and how many open the rival race
            float sy = box.yMax - 44f * U1;
            float sw = UiKit.Width(starsLine, UiKit.HeavyItalic, 18f);
            UiKit.Text(new Rect(px, sy, sw + 6f * U1, 22f * U1), starsLine, UiKit.HeavyItalic, 18f, Gold);
            UiKit.Text(new Rect(px + sw + 10f * U1, sy + 3f * U1, pw - sw - 10f * U1, 18f * U1), needLine, UiKit.Body, UiKit.Fit(needLine, UiKit.Body, 9.2f, pw - sw - 10f * U1, 7f), UiKit.InkSub);
            UiKit.Meter(new Rect(px, sy + 27f * U1, pw, Mathf.Max(2f, Mathf.Round(4f * U1))), chMax > 0 ? chStars / (float)chMax * UiKit.EaseOut((since - 0.6f) / 0.9f) : 0f, Gold);
        }
        UiKit.PopAlpha();

        // ---- right: the result just driven, or the events as pictures (three to a row; the rival race ends the last row)
        float rx = x0 + lw + gap, RW = x1 - rx;
        int n = title.Length, tasks = n - 1, last = tasks % 3, rows = tasks / 3 + 1;
        float eh = (cy1 - cy0 - gap * (rows - 1)) / rows, ew = (RW - gap * 2f) / 3f;
        if (result) DrawResult(new Rect(rx, cy0, RW, cy1 - cy0), since, paint);
        else if (goal) DrawGoal(new Rect(rx, cy0, RW, cy1 - cy0), paint);
        else for (int e = 0; e < n; e++)
        {
            bool rival = e == n - 1;
            float ee = In(since, 1 + e);
            UiKit.PushAlpha(ee);
            float cx = rx + (rival ? last : e % 3) * (ew + gap), cyy = cy0 + (rival ? rows - 1 : e / 3) * (eh + gap);
            var r = UiKit.Rise(new Rect(cx, cyy, rival ? x1 - cx : ew, eh), ee, 14f);
            bool hit = UiKit.Press(r, open[e], out float p);
            if (paint)
            {
                Pic(r, e, open[e] ? 1f : 0.42f);
                if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.06f * p));
                float px = r.x + 11f * U1, pw = r.width - 22f * U1, ss = 11f * U1;
                UiKit.Text(new Rect(px, r.yMax - 41f * U1, pw, 18f * U1), title[e], UiKit.HeavyItalic, UiKit.Fit(title[e], UiKit.HeavyItalic, 12.5f, pw, 8.5f), open[e] ? UiKit.Fg : UiKit.InkSub);
                if (open[e]) Stars(px, r.yMax - 22f * U1, ss, stars[e], rival ? 1 : 3, 9f);
                else UiKit.Text(new Rect(px, r.yMax - 24f * U1, pw, 14f * U1), needLine, UiKit.Body, UiKit.Fit(needLine, UiKit.Body, 9.2f, pw, 6.5f), UiKit.InkSub);
                if (e == sel) UiKit.Rect(new Rect(r.x, r.yMax - 2.5f * U1, r.width, 2.5f * U1), UiKit.Team);
            }
            UiKit.PopAlpha();
            if (hit && open[e]) { sel = e; goal = true; goalT0 = Time.unscaledTime; }   // (Adi, Dec 26: a tap on the card shows the event's goal; Continue starts it)
        }

        // ---- bottom: back in its fixed place, the chosen event (or the result just driven), the one coloured block
        float eb = In(since, 6);
        UiKit.PushAlpha(eb);
        if (EarthHome.Square(new Rect(x0, by + (bh - sq) * 0.5f, sq, sq), UiKit.IconBack)) { if (goal) goal = false; else tap = TapBack; }
        float rw = result ? sq + gap : 0f;
        var bar = UiKit.Rise(new Rect(x0 + sq + gap, by, W - sq - gap - mw - gap - rw, bh), eb, 16f);
        if (paint)
        {
            EarthHome.Plate(bar);
            float px = bar.x + 14f * U1, pw = bar.width - 28f * U1;
            string a = title[sel], b = result ? resSub : sub[sel];
            UiKit.Text(new Rect(px, bar.center.y - 15f * U1, pw, 16f * U1), a, UiKit.HeavyItalic, UiKit.Fit(a, UiKit.HeavyItalic, 12.5f, pw, 9f), UiKit.Fg);
            UiKit.Text(new Rect(px, bar.center.y + 1f * U1, pw, 13f * U1), b, UiKit.Body, UiKit.Fit(b, UiKit.Body, 9.4f, pw, 7f), UiKit.InkSub);
        }
        if (result && EarthHome.Square(new Rect(bar.xMax + gap, by + (bh - sq) * 0.5f, sq, sq), UiKit.IconArrow)) tap = TapRetry;
        if (EarthHome.Block(UiKit.Rise(new Rect(x1 - mw, by, mw, bh), eb, 16f), result || goal ? "CONTINUE" : "START"))
        {
            if (result) { result = false; Read(); }
            else if (goal) { if (open[sel]) tap = TapStart; }
            else if (open[sel]) { goal = true; goalT0 = Time.unscaledTime; }
        }
        UiKit.PopAlpha();
        if (leaveT0 > 0f && Time.unscaledTime - leaveT0 < AirLeave + 0.5f) DrawLeave(new Rect(x0, cy0, lw, stripH));
        return tap;
    }
}
