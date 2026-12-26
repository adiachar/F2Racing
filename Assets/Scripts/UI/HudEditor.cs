// HudEditor.cs — Settings > Controls > Customize HUD (Adi, Dec 18): the player moves and resizes the race's touch
// controls (steering wheel or arrows, gas, brake, BOOST, OVERTAKE, LOOK BACK, the dash) on the paused race itself, and
// (Adi, Dec 19: "everything") the race card, the running order, the top buttons, the radar and the track map.
//  * The layout: per control an offset (UI units, so it fits any screen) and a size (60-160 %), saved in one string
//    (save key "hudLayout"), read once. Lay(c, r) moves / sizes a control's default box; the touch zones follow the
//    drawn boxes, so a moved pedal is pressed where it is drawn. The dash is moved and sized as a whole with GUI.matrix
//    (LayPush / LayPop): it has no touch zone. A default layout costs one compare per box.
//  * The editor (hudEdit): the race is paused, Update reads no touches (GameManager.cs), and the editor takes every
//    pointer event before the HUD draws (HudEditBegin), so no HUD button reacts. Drag a control to move it, its corner
//    dot (or the SIZE slider) to resize it. RESET: everything back; DONE (or Back): saved, back to Settings.
//  * Nothing here runs in a race unless the editor is open; nothing is allocated per frame.
using UnityEngine;
using static HudDraw;
using static HudPalette;

public partial class GameManager
{
    const int LayWheel = 0, LayGas = 1, LayBrake = 2, LayBoost = 3, LayOvertake = 4, LayLook = 5, LayDash = 6, LayLeft = 7, LayRight = 8,
              LayCard = 9, LayTower = 10, LayButtons = 11, LayRadarOld = 12, LayMap = 13, LayRadar = 14, LayN = 15; // LayRadarOld: the side radar's saved place (until Dec 24), not used
    static readonly string[] LayName = { "STEERING WHEEL", "GAS", "BRAKE", "BOOST", "OVERTAKE", "LOOK BACK", "DASH", "LEFT", "RIGHT", "RACE CARD", "RUNNING ORDER", "BUTTONS", "", "TRACK MAP", "RADAR" };
    static readonly string[] LaySizeName = { "SIZE · STEERING WHEEL", "SIZE · GAS", "SIZE · BRAKE", "SIZE · BOOST", "SIZE · OVERTAKE", "SIZE · LOOK BACK", "SIZE · DASH", "SIZE · LEFT ARROW", "SIZE · RIGHT ARROW",
        "SIZE · RACE CARD", "SIZE · RUNNING ORDER", "SIZE · BUTTONS", "", "SIZE · TRACK MAP", "SIZE · RADAR" };
    static readonly string[] LayPct = new string[161];
    static string LayPctS(float s) { int v = Mathf.Clamp(Mathf.RoundToInt(s * 100f), 0, 160); return LayPct[v] ??= v + "%"; }
    const float LayMin = 0.6f, LayMax = 1.6f;
    readonly float[] layX = new float[LayN], layY = new float[LayN], layS = { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
    bool layLoaded, layDefault = true;

    void LayLoad()
    {
        layLoaded = true;
        string s = PlayerPrefs.GetString("hudLayout", "");
        if (s.Length == 0) return;
        var p = s.Split(',');
        for (int c = 0; c < LayN && 3 * c + 2 < p.Length; c++)
        {
            float.TryParse(p[3 * c], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out layX[c]);
            float.TryParse(p[3 * c + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out layY[c]);
            if (!float.TryParse(p[3 * c + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out layS[c])) layS[c] = 1f;
            layS[c] = Mathf.Clamp(layS[c], LayMin, LayMax);
        }
        LayCheck();
    }
    void LayCheck()
    {
        layDefault = true;
        for (int c = 0; c < LayN; c++) if (layX[c] != 0f || layY[c] != 0f || layS[c] != 1f) layDefault = false;
    }
    void LaySave()
    {
        LayCheck();
        var sb = new System.Text.StringBuilder();
        for (int c = 0; c < LayN; c++)
        {
            if (c > 0) sb.Append(',');
            sb.Append(layX[c].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
              .Append(layY[c].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
              .Append(layS[c].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }
        PlayerPrefs.SetString("hudLayout", sb.ToString()); PlayerPrefs.Save();
    }

    // a control's box after the player's layout; kept on screen
    Rect Lay(int c, Rect r)
    {
        if (!layLoaded) LayLoad();
        if (layDefault) return r;
        float s = layS[c], w = r.width * s, h = r.height * s;
        float cx = r.center.x + S(layX[c]), cy = r.center.y + S(layY[c]);
        cx = Mathf.Clamp(cx, w * 0.5f, Screen.width - w * 0.5f); cy = Mathf.Clamp(cy, h * 0.5f, Screen.height - h * 0.5f);
        return new Rect(Mathf.Round(cx - w * 0.5f), Mathf.Round(cy - h * 0.5f), Mathf.Round(w), Mathf.Round(h));
    }
    // a whole group (the dash) moved and sized with GUI.matrix
    Matrix4x4 layMatrix; bool layPushed;
    void LayPush(int c, Rect r0)
    {
        if (!layLoaded) LayLoad();
        layPushed = !layDefault && (layX[c] != 0f || layY[c] != 0f || layS[c] != 1f);
        if (!layPushed) return;
        layMatrix = GUI.matrix;
        var r = Lay(c, r0);
        Vector2 d = r.center - r0.center; float s = r.width / Mathf.Max(1f, r0.width);
        GUI.matrix = Matrix4x4.TRS(new Vector3(d.x + r0.center.x * (1f - s), d.y + r0.center.y * (1f - s), 0f), Quaternion.identity, new Vector3(s, s, 1f)) * layMatrix;
    }
    void LayPop() { if (layPushed) { GUI.matrix = layMatrix; layPushed = false; } }
    // a group's real box (a) moved / sized as its anchor box (r0) is by LayPush: the editor's frame round it
    Rect LayBox(int c, Rect r0, Rect a)
    {
        var r = Lay(c, r0); float s = r.width / Mathf.Max(1f, r0.width);
        return new Rect(r.center.x + (a.x - r0.center.x) * s, r.center.y + (a.y - r0.center.y) * s, a.width * s, a.height * s);
    }
    // the groups' anchor boxes (their default places; LayPush scales round their centres)
    Rect TowerBox0 => new Rect(hudL, hudT, S(TowerW), S(103));
    Rect ButtonsBox0 { get { float w = S(3 * 30 + 2 * 7 + 58 + 7); return new Rect(btnRight - w, hudT + S(1), w, S(30)); } }

    // ---------------------------------------------------------------- the editor
    bool hudEdit;
    int heSel = LayWheel, heMode;            // heMode: 0 none, 1 move, 2 resize, 3 size slider
    Vector2 heStart, heC0; float heX0, heY0, heS0, heD0;

    // Settings > Customize HUD
    void HudEditOpen() { if (!layLoaded) LayLoad(); hudEdit = true; menuOpen = false; heMode = 0; heSel = wheelSteer ? LayWheel : arrowSteer ? LayLeft : LayGas; heBarY = -1f; }
    void HudEditDone() { LaySave(); hudEdit = false; heMode = 0; menuOpen = true; }

    bool LayShown(int c) => c == LayRadarOld ? false : c == LayWheel ? wheelSteer && !tilt : c == LayLeft || c == LayRight ? arrowSteer && !tilt :
        c == LayTower ? towerBottom > 0f : c == LayRadar ? MapMode == MapBoth || MapMode == MapRadar : c == LayMap ? MapMode == MapBoth || MapMode == MapFull : c == LayBoost || c == LayOvertake ? ErsButtonsShownEdit : c == LayLook ? LookBackShown : true;
    bool ErsButtonsShownEdit => car != null && car.cfg.ersPower > 0 && form == null;
    Rect LayRect(int c)
    {
        switch (c)
        {
            case LayWheel: return WheelRect;
            case LayGas: return GasDraw;
            case LayBrake: return BrakeDraw;
            case LayBoost: return BoostRect;
            case LayOvertake: return OvertakeRect;
            case LayLook: return LookBackRect;
            case LayLeft: return ArrowLeft;
            case LayRight: return ArrowRight;
            case LayCard: return Lay(LayCard, cardRect);
            case LayTower: return LayBox(LayTower, TowerBox0, new Rect(hudL, hudT, S(TowerW), Mathf.Max(S(20), towerBottom - hudT)));
            case LayButtons: return Lay(LayButtons, ButtonsBox0);
            case LayRadar: return RadarRect();
            case LayMap: return FullMapRect(MapMode == MapBoth);
            default: return Lay(LayDash, DashRect0);
        }
    }
    static readonly int[] LayPick = { LayLook, LayBoost, LayOvertake, LayLeft, LayRight, LayBrake, LayGas, LayWheel, LayRadar, LayMap, LayButtons, LayCard, LayDash, LayTower }; // small ones first

    // the bar: top centre, or lower down where it covers no part of the HUD (the top buttons and the race card sit
    // under the top centre on most phones); placed when the editor opens and on RESET, then it stays put
    float heBarY = -1f;
    Rect HeBarAt(float y) { var sa = UiKit.Safe; float w = Mathf.Min(S(560), sa.width - S(16)); return new Rect(Mathf.Round(sa.center.x - w * 0.5f), Mathf.Round(y), Mathf.Round(w), S(46)); }
    Rect HeBar { get { if (heBarY < 0f) HeBarPlace(); return HeBarAt(heBarY); } }
    void HeBarPlace()
    {
        var sa = UiKit.Safe; float best = float.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            float y = i == 0 ? sa.y + S(6) : sa.y + sa.height * (0.18f + 0.08f * i);
            var b = HeBarAt(y); float over = 0f;
            for (int c = 0; c < LayN; c++)
            {
                if (!LayShown(c)) continue;
                var r = LayRect(c); float ox = Mathf.Min(b.xMax, r.xMax) - Mathf.Max(b.x, r.x), oy = Mathf.Min(b.yMax, r.yMax) - Mathf.Max(b.y, r.y);
                if (ox > 0f && oy > 0f) over += ox * oy;
            }
            if (over < best - 1f) { best = over; heBarY = y; }
            if (over <= 0f) break;
        }
    }
    Rect HeDone { get { var b = HeBar; return new Rect(b.xMax - S(8) - S(62), b.y + S(9), S(62), S(28)); } }
    Rect HeReset { get { var d = HeDone; return new Rect(d.x - S(6) - S(62), d.y, S(62), d.height); } }
    Rect HeSlider { get { var b = HeBar; float x0 = b.x + S(196), x1 = HeReset.x - S(14); return new Rect(x0, b.y + S(25), Mathf.Max(S(40), x1 - x0), S(10)); } }
    Rect HeHandle(Rect r) => new Rect(r.xMax - S(7), r.yMax - S(7), S(14), S(14));

    // before the HUD draws: the race dimmed, the pointer events taken
    void HudEditBegin()
    {
        var e = Event.current;
        if (e.type == EventType.Repaint) { UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.38f), 0f); return; }
        if (e.type != EventType.MouseDown && e.type != EventType.MouseDrag && e.type != EventType.MouseUp) return;
        Vector2 p = e.mousePosition;
        if (e.type == EventType.MouseDown)
        {
            heMode = 0;
            if (HeDone.Contains(p)) { HudEditDone(); e.Use(); return; }
            if (HeReset.Contains(p)) { for (int c = 0; c < LayN; c++) { layX[c] = layY[c] = 0f; layS[c] = 1f; } LaySave(); heBarY = -1f; e.Use(); return; }
            var sl = HeSlider; sl.yMin -= S(10); sl.yMax += S(10);
            if (sl.Contains(p)) { heMode = 3; HeSlide(p); e.Use(); return; }
            if (HeBar.Contains(p)) { e.Use(); return; }
            for (int k = 0; k < LayPick.Length && heMode == 0; k++)
            {
                int c = LayPick[k]; if (!LayShown(c)) continue;
                var r = LayRect(c); var hd = HeHandle(r); hd.xMin -= S(6); hd.yMin -= S(6); hd.xMax += S(6); hd.yMax += S(6);
                if (hd.Contains(p)) { heSel = c; heMode = 2; heC0 = r.center; heS0 = layS[c]; heD0 = Mathf.Max(S(10), (p - heC0).magnitude); }
                else if (r.Contains(p)) { heSel = c; heMode = 1; heStart = p; heX0 = layX[c]; heY0 = layY[c]; }
            }
            if (heMode == 1 || heMode == 2) layDefault = false;
            e.Use(); return;
        }
        if (e.type == EventType.MouseDrag)
        {
            if (heMode == 1) { float k = 1f / Mathf.Max(0.01f, UiKit.K); layX[heSel] = heX0 + (p.x - heStart.x) * k; layY[heSel] = heY0 + (p.y - heStart.y) * k; }
            else if (heMode == 2) layS[heSel] = Mathf.Clamp(heS0 * (p - heC0).magnitude / heD0, LayMin, LayMax);
            else if (heMode == 3) HeSlide(p);
            e.Use(); return;
        }
        if (heMode != 0) { LayCheck(); heMode = 0; }
        e.Use();
    }
    void HeSlide(Vector2 p)
    {
        var sl = HeSlider; float t = Mathf.Clamp01((p.x - sl.x) / Mathf.Max(1f, sl.width));
        layS[heSel] = Mathf.Lerp(LayMin, LayMax, t); layDefault = false;
    }

    // after the HUD: the frames, their names and corner dots, the bar
    void HudEditDraw()
    {
        if (Event.current.type != EventType.Repaint) return;
        Color cy = HudCyan, wh = new Color(1f, 1f, 1f, 0.85f);
        for (int c = 0; c < LayN; c++)
        {
            if (!LayShown(c)) continue;
            var r = LayRect(c); bool sel = c == heSel; Color col = sel ? cy : wh;
            UiKit.Rect(r, sel ? new Color(cy.r, cy.g, cy.b, 0.14f) : new Color(1f, 1f, 1f, 0.06f), 6f);
            UiKit.Outline(r, col, 6f, sel ? 1.4f : 1f);
            float tw = UiKit.Width(LayName[c], UiKit.Bold, 6.4f) + S(14);
            var lr = new Rect(Mathf.Round(r.center.x - tw * 0.5f), r.y + S(4), tw, S(13));
            UiKit.Rect(lr, new Color(0f, 0f, 0f, 0.7f), 999f);
            TF(lr, LayName[c], UiKit.Bold, 6.4f, col, TextAnchor.MiddleCenter);
            Disc(HeHandle(r), col);
        }
        var b = HeBar;
        UiKit.Rect(b, new Color(0.05f, 0.055f, 0.07f, 0.94f), 999f);
        TF(new Rect(b.x + S(16), b.y + S(7), S(180), S(16)), "CUSTOMIZE HUD", UiKit.Bold, 9.5f, Color.white);
        TF(new Rect(b.x + S(16), b.y + S(24), S(180), S(14)), "Drag to move · corner dot to resize", UiKit.Semi, 6.2f, new Color(1f, 1f, 1f, 0.6f));
        var sl = HeSlider;
        TF(new Rect(sl.x, b.y + S(8), sl.width, S(12)), LaySizeName[heSel], UiKit.Semi, 6f, new Color(1f, 1f, 1f, 0.6f));
        TF(new Rect(sl.x, b.y + S(8), sl.width, S(12)), LayPctS(layS[heSel]), UiKit.Bold, 6.6f, Color.white, TextAnchor.MiddleRight);
        float t = (layS[heSel] - LayMin) / (LayMax - LayMin);
        var track = new Rect(sl.x, sl.center.y - S(2), sl.width, S(4));
        UiKit.Rect(track, new Color(1f, 1f, 1f, 0.18f), 999f);
        UiKit.Rect(new Rect(track.x, track.y, Mathf.Max(S(4), track.width * t), track.height), cy, 999f);
        Disc(new Rect(track.x + track.width * t - S(6), sl.center.y - S(6), S(12), S(12)), Color.white);
        var rs = HeReset; UiKit.Rect(rs, new Color(0.24f, 0.25f, 0.28f, 1f), 999f); TF(rs, "RESET", UiKit.Bold, 7.4f, Color.white, TextAnchor.MiddleCenter);
        var dn = HeDone; UiKit.Rect(dn, new Color(0.88f, 0.04f, 0.1f, 1f), 999f); TF(dn, "DONE", UiKit.Bold, 7.4f, Color.white, TextAnchor.MiddleCenter);
    }
}
