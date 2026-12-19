// MenuGuide.cs — the track guide (Adi, Dec 17: "track info animations ... every turn's details ... can be paused but
// should not feel like a video: a user can click one turn and check how much braking etc."). Opened from the Circuit step.
//
//   left:   the real circuit from above (GuideMap.cs: rendered from the race's own world, zoomable: pinch, drag, the
//           wheel, + and -) with the racing line over it in the colours of the race's line (green full throttle, amber
//           at the limit, red braking); without a map, the road drawn as vector shapes. A car runs the ideal
//           lap on it. Numbered turn markers: tap one and the map flies in to that turn, the car brakes at the board,
//           turns in, clips the apex and pauses on the exit; the board, apex and exit are marked on the road.
//   under:  play / pause, the speed (1x 2x 4x) and the lap strip (the same colours, with the turns' numbers): drag it to
//           scrub, tap a number to open that turn.
//   right:  the lap (length, ideal lap, top speed, full throttle, the heaviest stop) or the open turn: in / apex / out
//           speeds, where and how hard to brake, the gear, the g, the line, and a tip.
//   on the map: the car's speed, gear and pedals, live.
//
// Everything is worked out once when the guide opens (TrackGuide.cs, from the race's own racing line, so it fits any
// layout), on a worker thread where there are threads. Per frame: one mesh (rebuilt only while the zoom changes), a few
// dozen IMGUI quads and cached strings; no allocations.
using System.Threading;
using UnityEngine;
using FormulaSim;

public sealed partial class MenuUI
{
    const string KeyGuideS = "guide";
    const int KeyGuideView = 0x5A9D;
    TrackGuide guide; volatile TrackGuide guideReady; int guideMap = -1, guideCls = -1; volatile bool guideBusy;
    string guideName = "";
    // per turn (built once)
    string[] gTitle, gKind, gIn, gApex, gOut, gBrake, gBrakeSub, gGear, gLat, gLine, gTip, gNum;
    string gLapSub, gLapStr, gLenStr, gTopStr, gFullStr, gTurnsStr, gHeavyStr, gHeavySub;
    static string[] numStr;      // "0".."420" (the live speed without allocating)
    static readonly string[] GearStr = { "N", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
    static readonly float[] GSpeeds = { 1f, 2f, 4f };
    static readonly string[] GSpeedNames = { "1×", "2×", "4×" };
    bool gvSaid, gvOpen;
    TrackGuide gTurned;   // the guide whose points are in the map's turned view (GuideMap.Rot), once
    // a tall lap laid on its side to fill the panel, like its map: (x, y) -> (y, -x) for every point and normal
    static void TurnGuide(TrackGuide g)
    {
        void T(float[] a, float[] b) { if (a == null || b == null) return; for (int i = 0; i < a.Length; i++) { float u = b[i], v = -a[i]; a[i] = u; b[i] = v; } }
        T(g.x, g.y); T(g.cx, g.cy); T(g.nx, g.ny);
    }   // the narrator: the lap said for this guide; its pack open (closed when the page is left)
    void GuideVoiceIdle() { if (gvOpen) { gvOpen = false; gvSaid = false; GuideVoice.Close(); GuideMap.Close(); } }
    float gLapT; bool gPlaying = true; int gSpeed = 1, gSel = -1; float gStopAt = -1f;   // gStopAt: lap time the turn's run pauses at
    bool gScrub;

    // the view: world (track metres, north up) -> the map panel's pixels
    Vector2 gC, gC0, gC1; float gS = -1f, gS0, gS1; float gPanelW, gPanelH;
    // zoom and pan (pinch, drag, the wheel, the + and - chips): the whole-lap view is the limit out
    Vector2 gFitC, gDragFrom, gPinchM; float gFitS = 1f, gPinchD; bool gDragged, gPinch;
    const int KeyGuideZoomIn = 0x5A9E, KeyGuideZoomOut = 0x5A9F;
    Texture2D gStrip;
    static Material gMat;

    // ---------------------------------------------------------------- opening
    void OpenGuide(int map, Track loaded, int loadedFor)
    {
        if (map < 0 || map >= Circuits.All.Length || map == playgroundIdx) return;
        guideName = cards[map].upper;
        page = Page.Guide; navDir = 1; UiKit.Mark(KeyNav);
        gSel = -1; gStopAt = -1f; gPlaying = true; gLapT = 0f; gS = -1f;
        if (guide != null && guideMap == map && guideCls == menuCls) return;
        guide = null; guideReady = null; guideMap = map; guideCls = menuCls;
        var tr = loaded != null && loadedFor == map ? loaded : null;
        var def = Circuits.All[map]; int cls = menuCls;
        guideBusy = true;
#if UNITY_WEBGL && !UNITY_EDITOR
        GuideWork(def, tr, cls);   // (no threads on WebGL: a short pause)
#else
        ThreadPool.QueueUserWorkItem(_ => GuideWork(def, tr, cls));
#endif
    }
    void GuideWork(CircuitDef def, Track tr, int cls)
    {
        try
        {
            var t = tr ?? def.Build();
            var cfg = CarConfig.ForClass(cls); cfg.clA *= 0.36; cfg.clAX *= 0.36;   // Settings > Downforce: 36 % for every car
            var line = RacingLine.Compute(t, cfg);
            guideReady = TrackGuide.Build(t, line, cfg);
        }
        catch (System.Exception e) { Debug.LogWarning("Track guide: " + e.Message); }
        guideBusy = false;
    }

    // the turn's words, once
    void GuideStrings(TrackGuide g)
    {
        if (numStr == null) { numStr = new string[421]; for (int i = 0; i < numStr.Length; i++) numStr[i] = i.ToString(); }
        int n = g.turns.Length;
        gTitle = new string[n]; gKind = new string[n]; gIn = new string[n]; gApex = new string[n]; gOut = new string[n];
        gBrake = new string[n]; gBrakeSub = new string[n]; gGear = new string[n]; gLat = new string[n]; gLine = new string[n]; gTip = new string[n]; gNum = new string[n];
        string[] kinds = { "Hairpin", "Slow corner", "Medium corner", "Fast corner", "Kink" };
        string[] force = { "", "Lift", "Light", "Medium", "Heavy" };
        int heavy = -1; double drop = 0;
        for (int k = 0; k < n; k++)
        {
            var T = g.turns[k];
            gNum[k] = (k + 1).ToString();
            gTitle[k] = "TURN " + (k + 1);
            gKind[k] = (T.dir > 0 ? "Left" : "Right") + "  ·  " + (T.chicane ? "Chicane" : kinds[T.kind]) + "  ·  " + Mathf.RoundToInt((float)T.angle) + "°";
            gIn[k] = Mathf.RoundToInt((float)T.vIn).ToString(); gApex[k] = Mathf.RoundToInt((float)T.vApex).ToString(); gOut[k] = Mathf.RoundToInt((float)T.vOut).ToString();
            if (T.brake >= TrackGuide.BrakeLight)
            {
                gBrake[k] = T.board > 0 ? "At the " + T.board + " m board" : "Short dab";
                gBrakeSub[k] = force[T.brake] + "  ·  " + Mathf.RoundToInt((float)T.brakeLen) + " m  ·  " + T.decelG.ToString("0.0") + " g";
            }
            else if (T.brake == TrackGuide.BrakeLift) { gBrake[k] = "Lift, no brake"; gBrakeSub[k] = "Off the throttle for a moment"; }
            else { gBrake[k] = "Flat out"; gBrakeSub[k] = "No brake, no lift"; }
            gGear[k] = T.gear.ToString();
            gLat[k] = T.latG.ToString("0.0") + " g";
            string S(int s) => s > 0 ? "left" : s < 0 ? "right" : "middle";
            gLine[k] = "In from the " + S(T.sideIn) + ", apex " + S(T.sideApex) + ", out " + S(T.sideOut);
            gTip[k] = Tip(T);
            double dr = T.vIn - T.vApex; if (T.brake >= TrackGuide.BrakeLight && dr > drop) { drop = dr; heavy = k; }
        }
        float lap = (float)g.lapTime; int m = (int)(lap / 60f); float s0 = lap - m * 60f;
        gLapStr = m + ":" + s0.ToString("00.00");
        gLenStr = (g.length / 1000.0).ToString("0.000") + " km";
        gTopStr = Mathf.RoundToInt((float)g.topSpeed) + " km/h";
        gFullStr = Mathf.RoundToInt((float)g.fullPct) + " %";
        gTurnsStr = n.ToString();
        gLapSub = "Ideal lap  ·  " + gTurnsStr + " turns";
        gHeavyStr = heavy >= 0 ? "Turn " + (heavy + 1) : "—";
        gHeavySub = heavy >= 0 ? gIn[heavy] + " → " + gApex[heavy] + " km/h" : "";
    }

    // one line a coach would say about this turn: the most important thing first
    static string Tip(TrackGuide.Turn T)
    {
        if (T.chicane) return "Straight-line it: use the kerbs and carry speed through both parts, the exit of the second matters most.";
        if (T.kind == TrackGuide.KindHairpin) return "Brake hard in a straight line, release slowly as you turn in, late apex, and square the exit to get on power early.";
        if (T.straightAfter > 650) return "A long straight follows: give up a little entry speed for an early, clean throttle. The exit is worth more than the entry.";
        if (T.kind == TrackGuide.KindKink) return "Flat: a small, smooth steering input and keep the car settled.";
        if (T.brake == TrackGuide.BrakeLift) return "A short lift settles the nose: turn in on the lift, then straight back to full throttle.";
        if (T.kind == TrackGuide.KindFast) return "Trust the downforce: the faster you go the more grip you have. Be smooth, no sudden steering.";
        if (T.grade < -0.03) return "Braking downhill: the car is light, so brake a touch earlier and gently.";
        if (T.grade > 0.03) return "Braking uphill helps: you can brake later than it looks.";
        if (T.crest < -0.002) return "Over a crest at the apex the car goes light: wait for it to land before full throttle.";
        if (T.brake >= TrackGuide.BrakeHeavy) return "Hit the brake hard at the board, then trail off as you turn in to keep the front loaded.";
        return "Brake at the board, trail the brake to the apex and open the steering as you add throttle.";
    }

    // ---------------------------------------------------------------- the page
    void DrawGuidePage()
    {
        if (guideReady != null && guide != guideReady) { guide = guideReady; GuideStrings(guide); gS = -1f; BuildStrip(); gvSaid = false; }
        // the narrator (GuideVoice.cs): the lap once the guide is ready, a turn when it is opened
        if (guide != null && !gvSaid)
        {
            gvSaid = true; gvOpen = true;
            if (GuideMap.Open(Circuits.All[guideMap].id) && GuideMap.Rot != 0 && gTurned != guide) { TurnGuide(guide); gTurned = guide; gS = -1f; }
            if (GuideVoice.Open(Circuits.All[guideMap].id)) GuideVoice.PlayLap();
        }
        var f = Masthead(UiKit.NavPlay, 14f);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float e0 = UiKit.Enter(KeyGuideS, 0);
        UiKit.PushAlpha(e0);
        // ---- the heading: ‹ back, the kicker and the circuit's name
        float y = f.top - U(6);
        if (UiKit.Link(new Rect(x0, y, U(110), U(44)), "‹ Back", "Circuit", true, 11f)) { UiKit.PopAlpha(); GoPlay(StepCircuit, -1); return; }
        UiKit.Kicker(new Rect(x0 + U(110), y + U(2), U(260), U(14)), "Track guide", 8.6f);
        float nw = Mathf.Min(UiKit.Width(guideName, UiKit.HeavyItalic, 22f) + U(8), W * 0.6f);
        UiKit.Text(new Rect(x0 + U(108), y + U(12), nw, U(30)), guideName, UiKit.HeavyItalic, UiKit.Fit(guideName, UiKit.HeavyItalic, 22f, nw - U(8), 12f), UiKit.Fg);
        UiKit.Slant(new Rect(x0 + U(108) + nw - U(2), y + U(18), U(6), U(17)), UiKit.Team);
        // the voice on / off, top right (remembered)
        {
            bool off = GuideVoice.Muted; string vt = off ? "VOICE OFF" : "VOICE ON";
            float vw = UiKit.Width("VOICE OFF", UiKit.HeavyItalic, 9.5f) + U(40), vh = U(26);
            var vr = new Rect(x1 - vw, y + U(8), vw, vh);
            bool vtap = UiKit.Press(vr, true, out float vp);
            UiKit.Slant(vr, Color.Lerp(off ? UiKit.Chip : UiKit.Chosen, UiKit.ChosenHi, vp));
            float vsk = UiKit.SlantW(vh);
            UiKit.Rect(new Rect(vr.x + vsk * 0.5f + U(10), vr.center.y - U(3), U(6), U(6)), off ? UiKit.InkMuted : GuideGreen, 999f);
            UiKit.Text(new Rect(vr.x + vsk * 0.5f + U(22), vr.y, vw, vh), vt, UiKit.HeavyItalic, 9.5f, off ? UiKit.InkSub : UiKit.Fg);
            if (vtap) { GuideVoice.Muted = !off; if (!off) GuideVoice.Stop(); else if (guide != null) { if (gSel >= 0) GuideVoice.PlayTurn(gSel); else GuideVoice.PlayLap(); } }
        }

        float top = f.top + U(44), bottom = f.foot - U(6);
        float rw = Mathf.Clamp(W * 0.34f, U(200), U(300));
        var mapR = new Rect(x0, top, W - rw - U(14), bottom - top - U(46));
        var barR = new Rect(x0, mapR.yMax + U(10), mapR.width, U(36));
        var infoR = new Rect(x1 - rw, top, rw, bottom - top);
        if (guide == null)
        {
            UiKit.Slant(mapR, UiKit.Chip, UiKit.SkewPanel);
            UiKit.Text(mapR, guideBusy ? "Reading the circuit…" : "No guide for this circuit", UiKit.Medium, 12f, UiKit.InkSub, TextAnchor.MiddleCenter);
            UiKit.PopAlpha();
            UiKit.Busy(0.2f);
            return;
        }
        var g = guide;
        // ---- time
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f), lap = g.t[g.N];
        if (gPlaying && !gScrub)
        {
            gLapT += dt * (gSel >= 0 ? 0.7f : GSpeeds[gSpeed]);
            if (gStopAt >= 0f && gLapT >= gStopAt) { gLapT = gStopAt; gPlaying = false; gStopAt = -1f; }
            if (gLapT >= lap) gLapT -= lap;
            UiKit.Busy(0.2f);   // (the menu's 60 Hz while the car moves)
        }
        float fi = g.IndexAt(gLapT);

        MapRectCache = mapR;
        DrawGuideMap(mapR, g, fi);
        DrawGuideBar(barR, g, fi, lap);
        DrawGuideInfo(infoR, g);
        UiKit.PopAlpha();
    }

    // ---- the view: fit the whole lap, or one turn
    void ViewFor(TrackGuide g, int turn, Rect r, out Vector2 c, out float s)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        int a = 0, n = g.N;
        if (turn >= 0)
        {
            var T = g.turns[turn];
            a = T.brakeAt >= 0 ? T.brakeAt : T.entry;
            a = (a - (int)(40 / (g.length / g.N)) + g.N) % g.N;
            int b = TrackGuide.Dist(T.apex, T.exit, g.N) >= TrackGuide.Dist(T.apex, T.powerAt, g.N) ? T.exit : T.powerAt;
            n = TrackGuide.Dist(a, b, g.N) + (int)(50 / (g.length / g.N));
        }
        for (int q = 0; q <= n; q++)
        {
            int i = (a + q) % g.N; float hw = g.halfW[i];
            float px = g.cx[i], py = g.cy[i];
            if (px - hw < minX) minX = px - hw; if (px + hw > maxX) maxX = px + hw;
            if (py - hw < minY) minY = py - hw; if (py + hw > maxY) maxY = py + hw;
        }
        float m = turn >= 0 ? 0.22f : 0.09f;
        float w = Mathf.Max(1f, maxX - minX), h = Mathf.Max(1f, maxY - minY);
        s = Mathf.Min(r.width * (1f - 2f * m) / w, r.height * (1f - 2f * m) / h);
        if (turn >= 0) s = Mathf.Min(s, Mathf.Min(r.height / 140f, PhotoMaxS()));   // (never closer than 140 m across the panel, nor than the picture is sharp)
        c = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        if (GuideMap.Ready && !guideShotInset)
        {
            // the picture always covers the panel, edge to edge: never so far out that its faded rim shows, the view inside it
            float clear = GuideMap.Side * 0.46f;   // (half the square, less the 4 % fade at each edge: GuideMap.Draw)
            s = Mathf.Max(s, Mathf.Max(r.width, r.height) * 0.5f / clear);
            float vx = r.width * 0.5f / s, vy = r.height * 0.5f / s;
            c.x = Mathf.Clamp(c.x, GuideMap.CentreU - clear + vx, GuideMap.CentreU + clear - vx);
            c.y = Mathf.Clamp(c.y, GuideMap.CentreV - clear + vy, GuideMap.CentreV + clear - vy);
        }
    }
    void FlyTo(TrackGuide g, int turn, Rect r)
    {
        ViewFor(g, turn, r, out gC1, out gS1);
        gC0 = gC; gS0 = gS; UiKit.Mark(KeyGuideView);
    }
    // ---- zoom and pan
    // in: ~60 m across the panel; over the picture, no closer than ~2.5 screen px per texel (Dec 18: one 2048 px picture)
    float GuideMaxS(Rect r) => Mathf.Min(r.height / 60f, PhotoMaxS());
    static float PhotoMaxS() => GuideMap.Ready ? 2048f * 2.5f / GuideMap.Side : float.MaxValue;
    static bool guideShotInset;
    // DebugShots menu=guide map=N [ginset=1: the old inset picture, the "before"]
    internal void ShotGuide(int map, bool inset) { guideShotInset = inset; OpenGuide(Mathf.Clamp(map, 0, Circuits.All.Length - 1), null, -1); }
    void GuideClampView(Rect r, ref Vector2 c, ref float s)
    {
        s = Mathf.Clamp(s, gFitS, Mathf.Max(gFitS, GuideMaxS(r)));
        if (GuideMap.Ready)
        {
            // the panel never shows past the map: its square covers the whole-lap view, the view stays inside it
            float hs = GuideMap.Side * (guideShotInset ? 0.5f : 0.46f), vx = r.width * 0.5f / s, vy = r.height * 0.5f / s;
            c.x = vx >= hs ? GuideMap.CentreU : Mathf.Clamp(c.x, GuideMap.CentreU - hs + vx, GuideMap.CentreU + hs - vx);
            c.y = vy >= hs ? GuideMap.CentreV : Mathf.Clamp(c.y, GuideMap.CentreV - hs + vy, GuideMap.CentreV + hs - vy);
            return;
        }
        float hx = r.width * 0.5f / gFitS, hy = r.height * 0.5f / gFitS;
        c.x = Mathf.Clamp(c.x, gFitC.x - hx, gFitC.x + hx); c.y = Mathf.Clamp(c.y, gFitC.y - hy, gFitC.y + hy);
    }
    // the view now, held (a gesture takes over from any flight)
    void GuideSetView(Rect r, Vector2 c, float s)
    {
        GuideClampView(r, ref c, ref s);
        gC = gC0 = gC1 = c; gS = gS0 = gS1 = s; UiKit.Busy(0.3f);
    }
    // zoom by k keeping the world point under screen point a under screen point b
    void GuideZoomAt(Rect r, Vector2 a, Vector2 b, float k)
    {
        float s1 = gS * k; var c = gC; GuideClampView(r, ref c, ref s1);
        float wx = gC.x + (a.x - r.center.x) / gS, wy = gC.y - (a.y - r.center.y) / gS;
        GuideSetView(r, new Vector2(wx - (b.x - r.center.x) / s1, wy + (b.y - r.center.y) / s1), s1);
    }
    void GuideZoomChips(TrackGuide g, Rect r)
    {
        float z = U(30), sk = UiKit.SlantW(r.height, UiKit.SkewPanel);
        var plus = new Rect(r.xMax - sk * 0.5f - z - U(10), r.yMax - z - U(10), z, z);
        var minus = new Rect(plus.x - z - U(6), plus.y, z, z);
        bool tp = UiKit.Press(plus, gS < GuideMaxS(r) * 0.99f, out float pp), tm = UiKit.Press(minus, gS > gFitS * 1.01f, out float pm);
        UiKit.Slant(plus, Color.Lerp(UiKit.A(UiKit.Paper, 0.86f), UiKit.ChosenHi, pp));
        UiKit.Slant(minus, Color.Lerp(UiKit.A(UiKit.Paper, 0.86f), UiKit.ChosenHi, pm));
        // (the signs as bars: crisp at any size)
        float bl = U(11), bt = U(2.2f);
        Color cp = gS < GuideMaxS(r) * 0.99f ? UiKit.Fg : UiKit.InkMuted, cm = gS > gFitS * 1.01f ? UiKit.Fg : UiKit.InkMuted;
        UiKit.Rect(new Rect(plus.center.x - bl * 0.5f, plus.center.y - bt * 0.5f, bl, bt), cp);
        UiKit.Rect(new Rect(plus.center.x - bt * 0.5f, plus.center.y - bl * 0.5f, bt, bl), cp);
        UiKit.Rect(new Rect(minus.center.x - bl * 0.5f, minus.center.y - bt * 0.5f, bl, bt), cm);
        if (tp || tm)
        {
            // a smooth flight to the new zoom, about the panel's centre
            float s1 = gS * (tp ? 1.8f : 1f / 1.8f); var c1 = gC; GuideClampView(r, ref c1, ref s1);
            if (tm && s1 <= gFitS * 1.05f) { s1 = gFitS; c1 = gFitC; }
            gC0 = gC; gS0 = gS; gC1 = c1; gS1 = s1; UiKit.Mark(KeyGuideView);
        }
    }
    void GuideMapInput(TrackGuide g, Rect r)
    {
        var e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive, r);
        // two fingers: pinch to zoom, about their midpoint, and move with it (read once a frame)
        if (e.type == EventType.Layout)
        {
            if (Input.touchCount >= 2)
            {
                Vector2 a = Input.GetTouch(0).position, b = Input.GetTouch(1).position;
                a.y = Screen.height - a.y; b.y = Screen.height - b.y;
                float d = Vector2.Distance(a, b); var m = (a + b) * 0.5f;
                if (!gPinch) { if (r.Contains(m)) { gPinch = true; gDragged = true; gPinchD = d; gPinchM = m; } }
                else { GuideZoomAt(r, gPinchM, m, d / Mathf.Max(1f, gPinchD)); gPinchD = d; gPinchM = m; }
            }
            else gPinch = false;
        }
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; gDragFrom = e.mousePosition; gDragged = false; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id)
                {
                    if (!gDragged && (e.mousePosition - gDragFrom).sqrMagnitude > U(7) * U(7)) gDragged = true;
                    if (gDragged && !gPinch) GuideSetView(r, new Vector2(gC.x - e.delta.x / gS, gC.y + e.delta.y / gS), gS);
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id)
                {
                    GUIUtility.hotControl = 0;
                    if (!gDragged && gSel >= 0 && r.Contains(e.mousePosition)) SelectTurn(g, -1, r);
                    e.Use();
                }
                break;
            case EventType.ScrollWheel:
                if (r.Contains(e.mousePosition)) { GuideZoomAt(r, e.mousePosition, e.mousePosition, Mathf.Exp(-e.delta.y * 0.08f)); e.Use(); }
                break;
        }
    }

    void SelectTurn(TrackGuide g, int k, Rect mapR)
    {
        gSel = k;
        if (k < 0) { GuideVoice.Stop(); FlyTo(g, -1, mapR); gPlaying = true; gStopAt = -1f; return; }
        GuideVoice.PlayTurn(k);
        var T = g.turns[k];
        int a = T.brakeAt >= 0 ? T.brakeAt : T.entry;
        float ta = g.t[a] - 1.2f, lap = g.t[g.N]; if (ta < 0f) ta += lap;
        int b = TrackGuide.Dist(T.apex, T.exit, g.N) >= TrackGuide.Dist(T.apex, T.powerAt, g.N) ? T.exit : T.powerAt;
        float tb = g.t[b] + 0.8f; if (tb < ta) tb += lap;
        gLapT = ta; gStopAt = tb; gPlaying = true;
        FlyTo(g, k, mapR);
    }

    void DrawGuideMap(Rect r, TrackGuide g, float fi)
    {
        // with the picture: a straight frame the picture fills edge to edge (Adi, Dec 19: no grey corners at the sides)
        bool square = GuideMap.Ready && !guideShotInset;
        if (square) { UiKit.Rect(new Rect(r.x - U(2), r.y - U(2), r.width + U(4), r.height + U(4)), UiKit.PaperTrack); UiKit.Rect(r, UiKit.Chip); }
        else
        {
            UiKit.Slant(UiKit.SlantGrow(r, U(2f), UiKit.SkewPanel), UiKit.PaperTrack, UiKit.SkewPanel);
            UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        }
        // the view (animated between the lap and a turn: position eased, scale eased in log space)
        if (gS < 0f || Mathf.Abs(gPanelW - r.width) > 1f || Mathf.Abs(gPanelH - r.height) > 1f)
        {
            ViewFor(g, gSel, r, out gC, out gS); gC1 = gC; gS1 = gS; gC0 = gC; gS0 = gS; gPanelW = r.width; gPanelH = r.height;
            ViewFor(g, -1, r, out gFitC, out gFitS);
        }
        float vt = UiKit.EaseOut(UiKit.Since(KeyGuideView) / 0.65f);
        if (vt < 1f) { gC = Vector2.Lerp(gC0, gC1, vt); gS = Mathf.Exp(Mathf.Lerp(Mathf.Log(gS0), Mathf.Log(gS1), vt)); UiKit.Busy(0.1f); }
        else { gC = gC1; gS = gS1; }
        Vector2 P(float wx, float wy) => new Vector2(r.center.x + (wx - gC.x) * gS, r.center.y - (wy - gC.y) * gS);

        // the roads, clipped to the panel (GL triangles, a point every few pixels)
        if (Event.current.type == EventType.Repaint)
        {
            // the picture fills the whole panel (Adi, Dec 19: "fit it within the frame without ... that gap"); the slant's
            // corners are painted over after (SlantMask). guideShotInset: the old inset clip, for a before / after shot
            float inset = guideShotInset ? UiKit.SlantW(r.height, UiKit.SkewPanel) * 0.5f : 0f, iy = guideShotInset ? U(2) : 0f;
            var clip = new Rect(r.x + inset, r.y + iy, r.width - 2f * inset, r.height - 2f * iy);
            // the real circuit from above (GuideMap.cs), the line over it; without a map, the drawn roads
            bool photo = GuideMap.Ready;
            if (photo)
            {
                var oc = GUI.color;
                GuideMap.Draw(clip, r.center.x, r.center.y, gC.x, gC.y, gS);
                GUI.color = oc;
                UiKit.Rect(clip, UiKit.A(Color.black, 0.16f));   // (a touch darker, so the line and the numbers read)
            }
            DrawRoads(g, clip, r, photo);
            if (photo && !square) SlantMask(r);
        }
        bool In(Vector2 p, float pad) => p.x > r.x + pad && p.x < r.xMax - pad && p.y > r.y + pad && p.y < r.yMax - pad;

        // the open turn: its board, apex and exit on the road
        if (gSel >= 0)
        {
            var T = g.turns[gSel];
            float u = UiKit.EaseOut((UiKit.Since(KeyGuideView) - 0.35f) / 0.4f);
            UiKit.PushAlpha(u);
            // the open turn's own marker is a no-go area for the tags
            {
                int ia = T.apex; float mo = g.halfW[ia] + U(16) / gS, mz = U(19);
                var mp = P(g.cx[ia] - g.nx[ia] * T.dir * mo, g.cy[ia] - g.ny[ia] * T.dir * mo);
                tagUsed[0] = new Rect(mp.x - mz * 0.5f, mp.y - mz * 0.5f, mz, mz); tagCount = 1;
            }
            if (T.brakeAt >= 0) MapTag(P(g.x[T.brakeAt], g.y[T.brakeAt]), T.board > 0 ? numStr[T.board] : "BRAKE", UiKit.Red, -T.dir, g, T.brakeAt, r);
            MapTag(P(g.x[T.apex], g.y[T.apex]), "APEX", UiKit.Fg, T.dir, g, T.apex, r);
            MapTag(P(g.x[T.powerAt], g.y[T.powerAt]), "POWER", GuideGreen, -T.dir, g, T.powerAt, r);
            UiKit.PopAlpha();
        }

        // the start line: a short white bar across the road
        {
            var p = P(g.cx[0], g.cy[0]);
            if (In(p, U(4))) UiKit.Rect(new Rect(p.x - U(1.5f), p.y - U(6), U(3), U(12)), UiKit.Fg);
        }

        // the turn markers (outside each turn), a tap opens the turn
        int cur = g.turnAt[Mathf.Clamp((int)fi, 0, g.N - 1)];
        float ms = U(19);
        for (int k = 0; k < g.turns.Length; k++)
        {
            var T = g.turns[k]; int i = T.apex;
            float off = g.halfW[i] + U(16) / gS;
            var p = P(g.cx[i] - g.nx[i] * T.dir * off, g.cy[i] - g.ny[i] * T.dir * off);
            if (!In(p, ms * 0.5f)) continue;
            var mr = new Rect(p.x - ms * 0.5f, p.y - ms * 0.5f, ms, ms);
            bool tap = UiKit.Press(new Rect(p.x - U(16), p.y - U(16), U(32), U(32)), true, out float pr);
            bool on = k == gSel, live = k == cur;
            if (live && !on) UiKit.IdleGlow(mr, 0f, UiKit.Fg, 0.25f);
            UiKit.Rect(mr, on ? UiKit.Red : live ? UiKit.Fg : Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, pr), 999f);
            UiKit.Text(mr, gNum[k], UiKit.Heavy, 8.6f, on ? UiKit.Fg : live ? UiKit.Paper : UiKit.Fg, TextAnchor.MiddleCenter);
            if (tap) SelectTurn(g, k == gSel ? -1 : k, r);
        }

        // the car: a white dot with a red ring and a soft glow
        {
            int i = Mathf.Clamp((int)fi, 0, g.N - 1), j = (i + 1) % g.N; float t = fi - (int)fi;
            var p = P(Mathf.Lerp(g.x[i], g.x[j], t), Mathf.Lerp(g.y[i], g.y[j], t));
            if (In(p, 0f))
            {
                float d = U(11);
                UiKit.Rays(new Rect(p.x - d * 1.6f, p.y - d * 1.6f, d * 3.2f, d * 3.2f), g.phase[i] < 0 ? UiKit.Red : UiKit.Fg, 0.55f, true);
                UiKit.Rect(new Rect(p.x - d * 0.5f, p.y - d * 0.5f, d, d), UiKit.Red, 999f);
                UiKit.Rect(new Rect(p.x - d * 0.3f, p.y - d * 0.3f, d * 0.6f, d * 0.6f), UiKit.Fg, 999f);
            }
        }

        // zoom: + and - bottom right; pinch, drag and the wheel anywhere on the map; a tap (no drag) on the open map
        // (not on a marker): back to the whole lap
        GuideZoomChips(g, r);
        GuideMapInput(g, r);

        // the live readout, top left: speed, gear, the pedals
        {
            int i = Mathf.Clamp((int)fi, 0, g.N - 1);
            float sk = UiKit.SlantW(r.height, UiKit.SkewPanel);
            var lr = new Rect(r.x + sk + U(6), r.y + U(10), U(124), U(46));
            UiKit.Slant(lr, UiKit.A(UiKit.Paper, 0.82f));
            float lsk = UiKit.SlantW(lr.height), ll = lsk / lr.height, mid = lr.y + lr.height * 0.5f;
            float up = (mid - (lr.y + U(17))) * ll, dn = (mid - (lr.y + U(34))) * ll;   // (the rows lean with the plate)
            int v = Mathf.Clamp(Mathf.RoundToInt(g.v[i]), 0, numStr.Length - 1);
            UiKit.Text(new Rect(lr.x + lsk * 0.5f + U(8) + up, lr.y + U(3), U(56), U(28)), numStr[v], UiKit.HeavyItalic, 19f, UiKit.Fg);
            UiKit.Text(new Rect(lr.x + lsk * 0.5f + U(8) + dn, lr.y + U(27), U(56), U(14)), "KM/H", UiKit.Heavy, 7.4f, UiKit.InkSub);
            float gx = lr.x + lsk * 0.5f + U(60);
            UiKit.Text(new Rect(gx + up, lr.y + U(3), U(24), U(28)), GearStr[Mathf.Clamp(g.gearAt[i], 0, 9)], UiKit.HeavyItalic, 19f, UiKit.Fg, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(gx + dn, lr.y + U(27), U(24), U(14)), "GEAR", UiKit.Heavy, 7.4f, UiKit.InkSub, TextAnchor.MiddleCenter);
            // the pedals: two upright bars, throttle green, brake red
            float bx = gx + U(28), bh = U(30), by = lr.y + U(8);
            Pedal(new Rect(bx, by, U(5), bh), g.thr[i], GuideGreen);
            Pedal(new Rect(bx + U(9), by, U(5), bh), g.brk[i], UiKit.Red);
        }
    }
    static void Pedal(Rect r, float v, Color c)
    {
        UiKit.Rect(r, UiKit.PaperTrack);
        float h = r.height * Mathf.Clamp01(v);
        if (h > 0.5f) UiKit.Rect(new Rect(r.x, r.yMax - h, r.width, h), c);
    }
    // a small tag beside the road at a point (side +1: the left of the direction of travel)
    readonly Rect[] tagUsed = new Rect[4]; int tagCount;
    void MapTag(Vector2 at, string text, Color col, int side, TrackGuide g, int i, Rect r)
    {
        float tw = UiKit.Width(text, UiKit.Heavy, 7.6f) + U(10), th = U(15);
        // try its own side, then the other, then each a step further out: the first spot that
        // stays in the panel and clear of the marker and the tags already placed
        Rect tr = default; bool found = false;
        for (int c = 0; c < 4 && !found; c++)
        {
            float off = c < 2 ? U(20) : U(36); int sd = (c & 1) == 0 ? side : -side;
            var p = new Vector2(at.x + g.nx[i] * sd * off, at.y - g.ny[i] * sd * off);
            tr = new Rect(p.x - tw * 0.5f, p.y - th * 0.5f, tw, th);
            if (!r.Contains(tr.min) || !r.Contains(tr.max)) continue;
            found = true;
            for (int k = 0; k < tagCount; k++) if (tagUsed[k].Overlaps(tr)) { found = false; break; }
        }
        if (!found) return;
        if (tagCount < tagUsed.Length) tagUsed[tagCount++] = tr;
        UiKit.Rect(new Rect(at.x - U(3), at.y - U(3), U(6), U(6)), col, 999f);
        UiKit.Rect(tr, col, U(2));
        UiKit.Text(tr, text, UiKit.Heavy, 7.6f, UiKit.OnColor(col), TextAnchor.MiddleCenter);
    }

    static readonly Color GuideGreen = new Color(0.22f, 0.80f, 0.49f, 1f), GuideAmber = new Color(0.96f, 0.70f, 0.22f, 1f);
    static Color PhaseCol(sbyte ph) => ph > 0 ? GuideGreen : ph < 0 ? UiKit.Red : GuideAmber;

    // ---- the lap strip: play / pause, the speed, the lap in the line's colours with the turns' numbers
    void DrawGuideBar(Rect r, TrackGuide g, float fi, float lap)
    {
        var pb = new Rect(r.x, r.y, U(52), r.height);
        bool pp = UiKit.Press(pb, true, out float pr);
        UiKit.Slant(pb, Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), pr));
        float ic = U(13);
        if (gPlaying) { UiKit.Slant(new Rect(pb.center.x - U(6), pb.center.y - ic * 0.5f, U(4.5f), ic), UiKit.Fg); UiKit.Slant(new Rect(pb.center.x + U(1.5f), pb.center.y - ic * 0.5f, U(4.5f), ic), UiKit.Fg); }
        else UiKit.Icon(new Rect(pb.center.x - ic * 0.6f, pb.center.y - ic * 0.6f, ic * 1.2f, ic * 1.2f), UiKit.IconChevR, UiKit.Fg);
        if (pp)
        {
            gPlaying = !gPlaying;
            if (gPlaying && gSel >= 0 && gStopAt < 0f) SelectTurn(g, gSel, MapRectCache);   // (a paused turn: run it again)
        }
        var sb = new Rect(pb.xMax + U(6), r.y, U(46), r.height);
        if (UiKit.Press(sb, gSel < 0, out float sp)) gSpeed = (gSpeed + 1) % GSpeeds.Length;
        UiKit.Slant(sb, Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, sp));
        UiKit.Text(sb, gSel >= 0 ? "0.7×" : GSpeedNames[gSpeed], UiKit.HeavyItalic, 10.5f, gSel >= 0 ? UiKit.InkSub : UiKit.Fg, TextAnchor.MiddleCenter);

        // the strip
        var st = new Rect(sb.xMax + U(14), r.y + U(19), r.xMax - sb.xMax - U(18), U(7));
        if (gStrip != null) GUI.DrawTexture(st, gStrip, ScaleMode.StretchToFill, true);
        // the open turn's stretch, a pale band
        if (gSel >= 0)
        {
            var T = g.turns[gSel]; int a = T.brakeAt >= 0 ? T.brakeAt : T.entry; int b = T.powerAt;
            float xa = st.x + st.width * a / g.N, xb = st.x + st.width * b / g.N;
            if (xb > xa) UiKit.Rect(new Rect(xa, st.y - U(3), xb - xa, st.height + U(6)), UiKit.A(UiKit.Fg, 0.18f), U(2));
        }
        // the turns' numbers above it (a tap opens the turn); every other one when they crowd
        float minGap = U(15), lastX = -999f;
        float selX = gSel >= 0 ? st.x + st.width * g.turns[gSel].apex / g.N : -999f;
        for (int k = 0; k < g.turns.Length; k++)
        {
            float x = st.x + st.width * g.turns[k].apex / g.N;
            bool on = k == gSel;
            if (!on && (x - lastX < minGap || Mathf.Abs(x - selX) < minGap)) continue;
            lastX = x;
            var nr = new Rect(x - U(8), r.y - U(2), U(16), U(16));
            bool t = UiKit.Press(new Rect(x - U(11), r.y - U(6), U(22), U(24)), true, out float tp);
            UiKit.Text(nr, gNum[k], UiKit.Heavy, 8.2f, on ? UiKit.Red : Color.Lerp(UiKit.InkSub, UiKit.Fg, tp), TextAnchor.MiddleCenter);
            UiKit.Rect(new Rect(x - 0.5f, st.y - U(3), 1f, U(3)), UiKit.InkMuted);
            if (t) SelectTurn(g, on ? -1 : k, MapRectCache);
        }
        // the car on the strip, and scrubbing
        float cx = st.x + st.width * fi / g.N;
        UiKit.Rect(new Rect(cx - U(1.5f), st.y - U(5), U(3), st.height + U(10)), UiKit.Fg);
        int id = GUIUtility.GetControlID(FocusType.Passive);
        var e = Event.current; var hit = new Rect(st.x, st.y - U(8), st.width, st.height + U(18));
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && hit.Contains(e.mousePosition)) { GUIUtility.hotControl = id; gScrub = true; ScrubTo(g, st, e.mousePosition.x); e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) { ScrubTo(g, st, e.mousePosition.x); e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; gScrub = false; e.Use(); }
                break;
        }
        // the lap time under the strip: where the car is / the lap
        UiKit.Text(new Rect(st.x, st.yMax + U(2), st.width, U(12)), gLapStr, UiKit.Heavy, 7.6f, UiKit.InkMuted, TextAnchor.MiddleRight);
    }
    Rect MapRectCache;
    void ScrubTo(TrackGuide g, Rect st, float x)
    {
        float u = Mathf.Clamp01((x - st.x) / st.width);
        gLapT = g.TimeAt(u * (g.N - 1)); gStopAt = -1f;
        if (gSel >= 0) { gSel = -1; FlyTo(g, -1, MapRectCache); }
    }

    // ---- the right column: the lap, or the open turn
    void DrawGuideInfo(Rect r, TrackGuide g)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        // (Adi, Dec 18) the text leans with the panel: every line starts the same distance in from the slanted edge, so
        // a line further down sits further left, like the box
        float sk = UiKit.SlantW(r.height, UiKit.SkewPanel), lean = sk / r.height, pad = U(14);
        float x = r.x + sk + pad, w = r.xMax - pad - x, y = r.y + U(12), top = r.y;
        float X(float yy) => x - (yy - top) * lean;
        if (gSel < 0)
        {
            UiKit.Kicker(new Rect(X(y + U(6)), y, w, U(13)), "The lap", 8.4f);
            UiKit.Text(new Rect(X(y + U(28)) - U(1), y + U(12), w, U(32)), gLapStr, UiKit.HeavyItalic, 24f, UiKit.Fg);
            UiKit.Text(new Rect(X(y + U(49)), y + U(42), w, U(14)), gLapSub, UiKit.Medium, 9f, UiKit.InkSub);
            float oy = y + U(64), oh = U(27);
            InfoRow(X(oy + oh * 0.4f), oy, w, oh, "Length", gLenStr, null, lean); oy += oh;
            InfoRow(X(oy + oh * 0.4f), oy, w, oh, "Top speed", gTopStr, null, lean); oy += oh;
            InfoRow(X(oy + oh * 0.4f), oy, w, oh, "Full throttle", gFullStr, null, lean); oy += oh;
            InfoRow(X(oy + oh * 0.4f), oy, w, oh + U(8), "Biggest stop", gHeavyStr, gHeavySub, lean); oy += oh + U(14);
            // the legend
            float lx = X(oy + U(7));
            lx = Legend(lx, oy, "Power", GuideGreen); lx = Legend(lx, oy, "Limit", GuideAmber); Legend(lx, oy, "Brake", UiKit.Red);
            UiKit.Text(new Rect(X(oy + U(30)), oy + U(18), w, U(28)), "Tap a turn number to see how to drive it.", UiKit.Medium, 9f, UiKit.InkSub, TextAnchor.UpperLeft, true);
            return;
        }
        int k = gSel; var T = g.turns[k];
        // the title and the prev / next turn
        UiKit.Kicker(new Rect(X(y + U(6)), y, w, U(13)), gKind[k], 8.0f);
        UiKit.Text(new Rect(X(y + U(26)) - U(1), y + U(11), w, U(30)), gTitle[k], UiKit.HeavyItalic, 22f, UiKit.Fg);
        float bs = U(28), bx = X(y + U(26)) + w;
        if (UiKit.BlockButton(new Rect(bx - 2f * bs - U(4), y + U(12), bs, bs), UiKit.IconChevL, UiKit.Chosen, true, 0.5f)) SelectTurn(g, (k - 1 + g.turns.Length) % g.turns.Length, MapRectCache);
        if (UiKit.BlockButton(new Rect(bx - bs, y + U(12), bs, bs), UiKit.IconChevR, UiKit.Chosen, true, 0.5f)) SelectTurn(g, (k + 1) % g.turns.Length, MapRectCache);
        // in / apex / out
        float sy = y + U(48), cw = w / 3f, sx = X(sy + U(20));
        Speed(new Rect(sx, sy, cw, U(40)), "In", gIn[k], UiKit.Fg);
        Speed(new Rect(sx + cw, sy, cw, U(40)), "Apex", gApex[k], GuideAmber);
        Speed(new Rect(sx + 2f * cw, sy, cw, U(40)), "Out", gOut[k], GuideGreen);
        float ry = sy + U(46), rh = U(27);
        { float hx = X(ry - U(3)); UiKit.Hair(hx, hx + w, ry - U(3), UiKit.PaperTrack); }
        InfoRow(X(ry + rh * 0.4f), ry, w, rh + U(8), "Brake", gBrake[k], gBrakeSub[k], lean); ry += rh + U(10);
        InfoRow(X(ry + rh * 0.4f), ry, w, rh, "Gear at apex", gGear[k], null, lean); ry += rh;
        InfoRow(X(ry + rh * 0.4f), ry, w, rh, "Cornering", gLat[k], null, lean); ry += rh;
        UiKit.Text(new Rect(X(ry + U(9)), ry + U(2), w, U(14)), gLine[k], UiKit.Heavy, UiKit.Fit(gLine[k], UiKit.Heavy, 8.6f, w, 6.5f), UiKit.Fg);
        float ty = ry + U(20);
        UiKit.Text(new Rect(X(ty + U(14)), ty, w, r.yMax - ty - U(8)), gTip[k], UiKit.Medium, 9f, UiKit.InkSoft, TextAnchor.UpperLeft, true);
    }
    // a caption and its value on one row; x is the row's left at its text line (lean: the panel's slant, x per y px),
    // the second line and the rule under it follow the slant
    void InfoRow(float x, float y, float w, float h, string cap, string val, string sub, float lean)
    {
        UiKit.Kicker(new Rect(x, y, w * 0.45f, U(20)), cap, 8.2f);
        float vs = UiKit.Fit(val, UiKit.HeavyItalic, 12.5f, w * 0.6f, 8f);
        UiKit.Text(new Rect(x, y, w, U(20)), val, UiKit.HeavyItalic, vs, UiKit.Fg, TextAnchor.MiddleRight);
        if (sub != null) UiKit.Text(new Rect(x - U(13) * lean, y + U(16), w, U(13)), sub, UiKit.Medium, UiKit.Fit(sub, UiKit.Medium, 8.4f, w * 0.7f, 6.5f), UiKit.InkSub, TextAnchor.MiddleRight);
        float hx = x - (h - U(4) - U(10)) * lean;
        UiKit.Hair(hx, hx + w, y + h - U(4), UiKit.PaperTrack);
    }
    static void Speed(Rect r, string cap, string val, Color col)
    {
        UiKit.Kicker(new Rect(r.x, r.y, r.width, U(12)), cap, 7.8f);
        UiKit.Text(new Rect(r.x - U(1), r.y + U(11), r.width, U(24)), val, UiKit.HeavyItalic, 18f, col);
        UiKit.Text(new Rect(r.x, r.y + U(31), r.width, U(10)), "KM/H", UiKit.Heavy, 6.6f, UiKit.InkMuted);
    }
    static float Legend(float x, float y, string s, Color c)
    {
        UiKit.Rect(new Rect(x, y + U(5), U(14), U(4)), c, U(2));
        float tw = UiKit.Width(s, UiKit.Heavy, 8.2f);
        UiKit.Text(new Rect(x + U(18), y, tw + U(4), U(14)), s, UiKit.Heavy, 8.2f, UiKit.InkSoft);
        return x + U(18) + tw + U(14);
    }

    // ---------------------------------------------------------------- the roads
    // four strips along the lap (the road, its two edges, the racing line in the line's colours), as GL triangles in GUI
    // pixels like the race HUD's map: a point only every 2.5 px on screen (the whole lap is a few hundred quads, a turn
    // close up the same), each quad clipped to the panel on the CPU. Widths in pixels at this scale, so the road never
    // thins to nothing on the whole lap and the line keeps its weight when zoomed in. Nothing allocated.
    static readonly float[] qAx = new float[12], qAy = new float[12], qBx = new float[12], qBy = new float[12];
    float qX0, qY0, qX1, qY1;
    // the map is drawn in a rectangle; the panel is a parallelogram: the two corners outside it painted back as the
    // page, with the panel's edge line along the slant
    void SlantMask(Rect r)
    {
        var mat = GuideMat(); if (mat == null) return;
        float sk = UiKit.SlantW(r.height, UiKit.SkewPanel), d = U(2), ga = GUI.color.a;
        mat.SetPass(0);
        GL.PushMatrix(); GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        GL.Begin(GL.TRIANGLES);
        var pg = UiKit.Paper; GL.Color(new Color(pg.r, pg.g, pg.b, ga));
        Tri(r.x - d, r.y, r.x + sk - d, r.y, r.x - d, r.yMax);
        Tri(r.xMax + d, r.y, r.xMax + d, r.yMax, r.xMax - sk + d, r.yMax);
        var ln = UiKit.PaperTrack; GL.Color(new Color(ln.r, ln.g, ln.b, ga));
        Tri(r.x + sk - d, r.y, r.x + sk, r.y, r.x, r.yMax); Tri(r.x + sk - d, r.y, r.x, r.yMax, r.x - d, r.yMax);
        Tri(r.xMax, r.y, r.xMax + d, r.y, r.xMax - sk + d, r.yMax); Tri(r.xMax, r.y, r.xMax - sk + d, r.yMax, r.xMax - sk, r.yMax);
        GL.End(); GL.PopMatrix();
    }
    static void Tri(float ax, float ay, float bx, float by, float cx, float cy) { GL.Vertex3(ax, ay, 0f); GL.Vertex3(bx, by, 0f); GL.Vertex3(cx, cy, 0f); }

    static readonly int[] StripsDrawn = { 0, 1, 2, 3 }, StripsPhoto = { 4, 3 };
    void DrawRoads(TrackGuide g, Rect clip, Rect r, bool photo)
    {
        var mat = GuideMat(); if (mat == null) return;
        qX0 = clip.xMin; qY0 = clip.yMin; qX1 = clip.xMax; qY1 = clip.yMax;
        float s = gS, px = 1f / Mathf.Max(1e-4f, s), ox = r.center.x - gC.x * s, oy = r.center.y + gC.y * s;
        float lineHalf = Mathf.Max(0.9f, (photo ? 1.7f : 1.5f) * px), edgeW = Mathf.Max(0.3f, 1.1f * px), ga = GUI.color.a;
        Color road = UiKit.Chosen, edge = new Color(0.40f, 0.41f, 0.45f, 1f);
        mat.SetPass(0);
        GL.PushMatrix(); GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        GL.Begin(GL.TRIANGLES);
        int N = g.N;
        var strips = photo ? StripsPhoto : StripsDrawn;
        for (int si = 0; si < strips.Length; si++)
        {
            int strip = strips[si];
            if (strip == 4) GL.Color(new Color(0f, 0f, 0f, 0.5f * ga));   // (the line's dark outline on the photo)
            if (strip == 0) GL.Color(new Color(road.r, road.g, road.b, ga));
            else if (strip == 1) GL.Color(new Color(edge.r, edge.g, edge.b, ga));
            sbyte lastPh = 99;
            float lx = -1e9f, ly = -1e9f, pax = 0f, pay = 0f, pbx = 0f, pby = 0f; bool have = false;
            for (int i = 0; i <= N; i++)
            {
                int k = i == N ? 0 : i;
                float bx = strip >= 3 ? g.x[k] : g.cx[k], by = strip >= 3 ? g.y[k] : g.cy[k];
                float sx = ox + bx * s, sy = oy - by * s;
                if (have && i < N && (sx - lx) * (sx - lx) + (sy - ly) * (sy - ly) < 6.25f) continue;
                float hw = Mathf.Max(g.halfW[k], 4f * px), a0, a1;
                if (strip == 0) { a0 = hw; a1 = -hw; } else if (strip == 1) { a0 = hw; a1 = hw - edgeW; } else if (strip == 2) { a0 = -(hw - edgeW); a1 = -hw; } else if (strip == 3) { a0 = lineHalf; a1 = -lineHalf; } else { a0 = lineHalf + 1.4f * px; a1 = -(lineHalf + 1.4f * px); }
                float nx = g.nx[k] * s, ny = -g.ny[k] * s;
                float ax = sx + nx * a0, ay = sy + ny * a0, cx = sx + nx * a1, cy = sy + ny * a1;
                if (have)
                {
                    if (strip == 3) { sbyte ph = g.phase[k]; if (ph != lastPh) { lastPh = ph; var c = PhaseCol(ph); c.a = ga; GL.Color(c); } }
                    RoadQuad(pax, pay, pbx, pby, cx, cy, ax, ay);
                }
                pax = ax; pay = ay; pbx = cx; pby = cy; lx = sx; ly = sy; have = true;
            }
        }
        GL.End(); GL.PopMatrix();
    }
    void RoadQuad(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
    {
        // all four on the outer side of one edge: nothing to draw
        if ((ax < qX0 && bx < qX0 && cx < qX0 && dx < qX0) || (ax > qX1 && bx > qX1 && cx > qX1 && dx > qX1) ||
            (ay < qY0 && by < qY0 && cy < qY0 && dy < qY0) || (ay > qY1 && by > qY1 && cy > qY1 && dy > qY1)) return;
        qAx[0] = ax; qAy[0] = ay; qAx[1] = bx; qAy[1] = by; qAx[2] = cx; qAy[2] = cy; qAx[3] = dx; qAy[3] = dy;
        int n = 4;
        bool inside = ax >= qX0 && bx >= qX0 && cx >= qX0 && dx >= qX0 && ax <= qX1 && bx <= qX1 && cx <= qX1 && dx <= qX1 &&
                      ay >= qY0 && by >= qY0 && cy >= qY0 && dy >= qY0 && ay <= qY1 && by <= qY1 && cy <= qY1 && dy <= qY1;
        float[] X = qAx, Y = qAy;
        if (!inside)
        {
            n = Clip(qAx, qAy, n, qBx, qBy, 0, qX0); if (n < 3) return;
            n = Clip(qBx, qBy, n, qAx, qAy, 1, qX1); if (n < 3) return;
            n = Clip(qAx, qAy, n, qBx, qBy, 2, qY0); if (n < 3) return;
            n = Clip(qBx, qBy, n, qAx, qAy, 3, qY1); if (n < 3) return;
        }
        for (int i = 1; i + 1 < n; i++) { GL.Vertex3(X[0], Y[0], 0f); GL.Vertex3(X[i], Y[i], 0f); GL.Vertex3(X[i + 1], Y[i + 1], 0f); }
    }
    // one clip edge (Sutherland-Hodgman): side 0 x >= v, 1 x <= v, 2 y >= v, 3 y <= v
    static int Clip(float[] ix, float[] iy, int n, float[] ox, float[] oy, int side, float v)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            int j = i + 1 == n ? 0 : i + 1;
            float ax = ix[i], ay = iy[i], bx = ix[j], by = iy[j];
            float da = side == 0 ? ax - v : side == 1 ? v - ax : side == 2 ? ay - v : v - ay;
            float db = side == 0 ? bx - v : side == 1 ? v - bx : side == 2 ? by - v : v - by;
            if (da >= 0f && m < ox.Length) { ox[m] = ax; oy[m] = ay; m++; }
            if ((da >= 0f) != (db >= 0f) && m < ox.Length) { float k = da / (da - db); ox[m] = ax + (bx - ax) * k; oy[m] = ay + (by - ay) * k; m++; }
        }
        return m;
    }
    static Material GuideMat()
    {
        if (gMat == null)
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null || !sh.isSupported) sh = Shader.Find("Sprites/Default");
            if (sh == null) return null;
            gMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            if (gMat.HasProperty("_SrcBlend")) gMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (gMat.HasProperty("_DstBlend")) gMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (gMat.HasProperty("_Cull")) gMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            if (gMat.HasProperty("_ZWrite")) gMat.SetInt("_ZWrite", 0);
            if (gMat.HasProperty("_ZTest")) gMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        }
        return gMat;
    }
    // the lap strip's colours: one texel per few metres
    void BuildStrip()
    {
        var g = guide; int w = Mathf.Min(1024, g.N);
        if (gStrip == null || gStrip.width != w) { if (gStrip != null) Object.Destroy(gStrip); gStrip = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave }; }
        var px = new Color32[w];
        for (int i = 0; i < w; i++) px[i] = PhaseCol(g.phase[Mathf.Min(g.N - 1, i * g.N / w)]);
        gStrip.SetPixels32(px); gStrip.Apply(false);
    }
}
