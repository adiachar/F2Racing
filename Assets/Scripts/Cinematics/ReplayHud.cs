// ReplayHud.cs — the race HUD on the replay's saved video (Adi, Dec 17: "add an option to include the HUD in the
// recording (HUD on or off)"; GameManagerReplay's Download card, HUD ON). The race HUD's own panels, fonts and colours
// (RaceHud.cs helpers), showing that moment of the race from what the recording holds (RaceTape.cs):
//  * the timing tower, top left: the running order (every car's race progress, recorded 5 times a second, the same
//    measure the live tower ranks by: GameManager.LiveProg), the gap to the leader (or the interval, as the player set
//    the tower), laps down; the lap tag; the player's own tower size setting (compact / full / just you);
//  * the position and lap card, top right;
//  * the dash, bottom middle: speed, gear, shift lights, and the battery with its mode (the player's recorded dash);
//    the tyres as the race HUD shows them (Adi, Dec 17: "also show tyre wear and tyre temperature"): the temperature
//    the grip feels per tyre in the dash's left end (blue cold, white right, red hot against the compound's window),
//    the tyre widget at its right end (a bar per wheel: tread left, red where it's worn; the compound letter; the COLD /
//    HOT chip above), all from the recording at that moment (RaceTape.ReadTyres, 5 times a second), so they change
//    in the video as they did in the race.
// No touch controls, buttons or map: a broadcast picture. Drawn only into the video's frames (VideoExport.HudBegin),
// never in a race; per frame it allocates nothing (cached texts, arrays made once).
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

public partial class GameManager
{
    readonly int[] rhOrd = new int[41], rhShow = new int[41], rhSeen = new int[41], rhRank = new int[41];
    readonly float[] rhProg = new float[41], rhRowY = new float[41], rhRowFx = new float[41];
    readonly HudHold[] rhGap = HudHold.Make(41);
    readonly HudSlot rhLapTag = new HudSlot(), rhLapFrac = new HudSlot();
    readonly HudHold[] rhTyre = HudHold.Make(4);
    int rhCue; // the replay's COLD / HOT chip (0 none, -1 cold, 1 hot; with the race HUD's hysteresis)
    // the dash's width with the tyre temperature column at its left end (as RaceHud.DrawWheel: Race HUD lane, Dec 17)
    const float RhDashW = 284f, RhTempW = 34f;

    void ReplayHudDraw()
    {
        if (tape.Empty || car == null) return;
        int n = Mathf.Min(Mathf.Min(tape.Cars, rivals.Count + 1), rhOrd.Length);
        float t = replayT;
        for (int e = 0; e < n; e++) { rhProg[e] = tape.ReadProg(e, t); rhOrd[e] = e; }
        for (int i = 1; i < n; i++) { int e = rhOrd[i], j = i - 1; while (j >= 0 && rhProg[rhOrd[j]] < rhProg[e]) { rhOrd[j + 1] = rhOrd[j]; j--; } rhOrd[j + 1] = e; }
        int myRank = 0; for (int r = 0; r < n; r++) if (rhOrd[r] == 0) { myRank = r; break; }
        int lap = raceLaps > 0 ? Mathf.Clamp(Mathf.FloorToInt(rhProg[0]), 1, raceLaps) : Mathf.Max(1, Mathf.FloorToInt(rhProg[0]));
        if (hudTower && n > 1) ReplayTower(n, myRank, lap, t);
        ReplayCard(n > 1 ? myRank + 1 : 0, n, lap);
        ReplayDashHud();
    }

    // the tower: as RaceHud.DrawTower lays it out (compact = the top of the field and the cars round you)
    void ReplayTower(int count, int myRank, int lap, float t)
    {
        float x = hudL, y = hudT, w = S(122), rh = S(15), hh = S(19);
        int n = 0;
        if (towerMin) rhShow[n++] = myRank;
        else
        {
            int cap = towerFull ? Mathf.Max(4, (int)((Screen.height - S(60) - y - hh) / rh)) : 5;
            if (count <= cap) for (int r = 0; r < count; r++) rhShow[n++] = r;
            else
            {
                int top = cap - 3, lo = Mathf.Clamp(myRank - 1, 0, count - 3);
                if (myRank < cap - 1) { lo = cap; top = cap; }
                for (int r = 0; r < top; r++) rhShow[n++] = r;
                for (int r = lo; r < lo + 3 && r < count && n < cap; r++) if (r >= top) rhShow[n++] = r;
            }
        }
        int breaks = 0; for (int k = 1; k < n; k++) if (rhShow[k - 1] != rhShow[k] - 1) breaks++;
        float rowsTop = y + hh + S(2), total = hh + S(4) + n * rh + breaks * S(5);
        Glass(new Rect(x, y, w, total), 8f);
        float tagW = S(62);
        RR(new Rect(x, y, tagW, hh), HudAccent, 8, 0, 0, 0);
        TF(new Rect(x, y, tagW, hh), rhLapTag.Lap(lap, raceLaps), UiKit.Bold, 8f, Color.white, TextAnchor.MiddleCenter);
        TF(new Rect(x + tagW + S(7), y, S(50), hh), towerInterval ? "INTERVAL" : "GAP", UiKit.Semi, 6.5f, HudGrey);
        UiKit.Rect(new Rect(x, y + hh, w, Mathf.Max(1f, S(0.5f))), Hair);
        // the gaps start once the leader has left the grid (before, the clock runs and nobody moves)
        int lead = rhOrd[0];
        bool moving = rhProg[lead] - tape.ReadProg(lead, 0f) > 0.003f;
        float dt = Time.deltaTime, ty = 0; int frame = Time.frameCount;
        for (int k = 0; k < n; k++)
        {
            int r = rhShow[k], e = rhOrd[r];
            if (k > 0 && rhShow[k - 1] != r - 1)
            {
                UiKit.Rect(new Rect(x + S(8), rowsTop + ty + S(2), w - S(16), Mathf.Max(1f, S(0.6f))), new Color(1f, 1f, 1f, 0.14f));
                ty += S(5);
            }
            // each row glides to its place; a gain / loss flashes it green / red (video time)
            float tyU = ty / S(1);
            if (frame - rhSeen[e] > 3) { rhRowY[e] = tyU; rhRowFx[e] = 0; }
            else
            {
                rhRowY[e] += (tyU - rhRowY[e]) * Mathf.Min(1f, dt * 12f);
                if (rhRank[e] != r) rhRowFx[e] = r < rhRank[e] ? 1f : -1f;
            }
            rhRank[e] = r; rhSeen[e] = frame;
            rhRowFx[e] = Mathf.MoveTowards(rhRowFx[e], 0f, dt * 0.45f);
            float ry = rowsTop + S(rhRowY[e]);
            bool me = e == 0;
            var row = new Rect(x + S(1), ry, w - S(2), rh);
            if (me) UiKit.Gradient(row, MeLeft, MeRight, 0f, true);
            float fx = rhRowFx[e];
            if (fx > 0.01f) UiKit.Rect(row, new Color(HudGreen.r, HudGreen.g, HudGreen.b, 0.38f * fx));
            else if (fx < -0.01f) UiKit.Rect(row, new Color(HudRed.r, HudRed.g, HudRed.b, -0.38f * fx));
            TF(new Rect(x, ry, S(18), rh), HudNum.Int(r + 1), UiKit.Bold, 8.5f, Color.white, TextAnchor.MiddleCenter);
            Color team = me ? new Color(1f, 0.25f, 0.2f) : new Color(rivals[e - 1].who.r, rivals[e - 1].who.g, rivals[e - 1].who.b);
            UiKit.Rect(new Rect(x + S(19), ry + S(3.5f), S(2.2f), rh - S(7)), team);
            TF(new Rect(x + S(25), ry, S(34), rh), me ? "YOU" : Code(rivals[e - 1].who), UiKit.Bold, 8.5f, Color.white);
            string gap = "";
            if (moving)
            {
                if (r == 0) gap = towerInterval ? "INTERVAL" : "LEADER";
                else
                {
                    int a = towerInterval ? rhOrd[r - 1] : lead;
                    float dp = rhProg[a] - rhProg[e];
                    gap = dp >= 1f ? HudNum.LapsDown((int)dp) : HudNum.Gap(Mathf.Max(0f, t - tape.TimeAt(a, rhProg[e], t)));
                }
            }
            gap = rhGap[e].Get(gap, 0.25f);
            if (r == 0) TF(new Rect(x + S(56), ry, S(58), rh), gap, UiKit.Semi, 6.2f, me ? Color.white : HudGrey, TextAnchor.MiddleRight);
            else TF(new Rect(x + S(56), ry, S(58), rh), gap, UiKit.Semi, 7.8f, Color.white, TextAnchor.MiddleRight);
            ty += rh;
        }
    }

    // top right: the position, big, and the lap
    void ReplayCard(int pos, int of, int lap)
    {
        float cw = S(150), ch = S(36);
        var c = new Rect(Mathf.Round(hudR - cw), hudT, cw, ch);
        float pad = S(9), x = c.x + pad, iw = c.width - 2 * pad, y = c.y;
        Glass(c, 10f);
        if (pos > 0)
        {
            TF(new Rect(x, y + S(3), S(70), S(28)), HudNum.Pos(pos), UiKit.Black, 21f, Color.white);
            TF(new Rect(x + PosWidth(pos) + S(1), y + S(8), S(30), S(22)), HudNum.Of(of), UiKit.Semi, 9.5f, HudFaint);
        }
        TF(new Rect(x, y + S(5), iw, S(9)), "LAP", UiKit.Semi, 6f, HudFaint, TextAnchor.MiddleRight);
        TF(new Rect(x, y + S(12), iw, S(18)), rhLapFrac.Frac(lap, raceLaps > 0 ? raceLaps : 0), UiKit.Bold, 12f, Color.white, TextAnchor.MiddleRight);
    }

    // bottom middle: the tyre temperatures, shift lights, speed, gear, battery, the tyre widget (as RaceHud.DrawWheel draws
    // them, from the recorded dash and tyres)
    void ReplayDashHud()
    {
        tape.ReadDash(replayI0, out var d);
        tape.ReadTyres(replayT, out var ty);
        bool temps = ty.temps;
        float dw = S(temps ? RhDashW : RhDashW - RhTempW), dh = S(52);
        var dash = new Rect(Mathf.Round(Screen.width * 0.5f - dw * 0.5f), Mathf.Round(hudB - dh), dw, dh);
        float dx = dash.x + (temps ? S(RhTempW) : 0f), dy = dash.y;   // dx: the left edge of speed, gear, battery and tyres
        float chipY = dy - S(17), chipH = S(13);
        Glass(dash, 12f);
        float frac = (d.rpm - 0.62f) / 0.36f;
        int lit = Mathf.Clamp(Mathf.CeilToInt(frac * 15f), 0, 15);
        bool limiter = d.rpm > 0.985f && d.gear >= 0;
        bool blinkOn = Mathf.Repeat(Time.time * 10f, 1f) > 0.5f;
        float sx0 = dx + S(12), sg = S(2.2f), segW = (S(180) - 14 * sg) / 15f, segH = S(3.6f);
        BakeShiftStrip();
        {
            float total = S(180), stride = segW + sg, sy = dy + S(5);
            if (limiter) StripDraw(new Rect(sx0, sy, total, segH), stripWhite, 0f, 1f, blinkOn ? HudBlue : DimSeg);
            else
            {
                float cut = lit >= 15 ? total : lit <= 0 ? 0f : lit * stride - sg * 0.5f, f = cut / total;
                if (lit > 0) StripDraw(new Rect(sx0, sy, cut, segH), stripCol, 0f, f, Color.white);
                if (lit < 15) StripDraw(new Rect(sx0 + cut, sy, total - cut, segH), stripWhite, f, 1f, DimSeg);
            }
        }
        // speed (left)
        TF(new Rect(dx + S(8), dy + S(11), S(66), S(27)), HudNum.Int(Mathf.RoundToInt(replayV0 * (unitsIdx == 1 ? 2.23694f : 3.6f))), UiKit.Black, 23f, Color.white, TextAnchor.MiddleRight);
        TF(new Rect(dx + S(8), dy + S(37), S(66), S(9)), unitsIdx == 1 ? "MPH" : "KM/H", UiKit.Semi, 5.8f, HudFaint, TextAnchor.MiddleRight);
        // gear (middle)
        var gb = new Rect(dx + S(80), dy + S(12), S(42), S(36));
        UiKit.Rect(gb, new Color(0f, 0f, 0f, 0.36f), 8f);
        UiKit.Outline(gb, limiter ? new Color(HudBlue.r, HudBlue.g, HudBlue.b, 0.8f) : new Color(1f, 1f, 1f, 0.07f), 8f, 0.7f);
        TF(new Rect(gb.x, gb.y - S(1.5f), gb.width, gb.height), d.gear < 0 ? "R" : d.gear == 0 ? "N" : HudNum.Int(d.gear), UiKit.Black, 29f, limiter ? new Color(0.5f, 0.62f, 1f) : Color.white, TextAnchor.MiddleCenter);
        // battery (right of the gear), in a car that has one
        if (car.cfg.ersPower > 0)
        {
            float bx = dx + S(130), bw = S(62);
            string mode; Color mc;
            if (d.ers == 1) { mode = "DEPLOY"; mc = HudBlue; }
            else if (d.ers == 3) { mode = "SUPERCLIP"; mc = HudAmber; }
            else if (d.ers == 2) { mode = "HARVEST"; mc = HudGreen; }
            else { mode = ""; mc = HudGrey; }
            TF(new Rect(bx, dy + S(12), bw, S(9)), "ERS", UiKit.Semi, 5.8f, HudFaint);
            TF(new Rect(bx, dy + S(12), bw, S(9)), HudNum.Pct(Mathf.RoundToInt(d.soc * 100f)), UiKit.Bold, 7.2f, Color.white, TextAnchor.MiddleRight);
            var bar = new Rect(bx, dy + S(23), bw, S(5));
            UiKit.Rect(bar, DimSeg, 2.5f);
            Color fill = d.soc < 0.15f ? HudRed : mode.Length == 0 ? new Color(0.82f, 0.86f, 0.92f) : mc;
            if (d.soc > 0.005f) UiKit.Rect(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bw * d.soc), bar.height), fill, 2.5f);
            if (mode.Length > 0)
            {
                TF(new Rect(bx, dy + S(31), bw, S(9)), mode, UiKit.Bold, 6.2f, mc);
                TF(new Rect(bx, dy + S(31), bw, S(9)), HudNum.Kw(Mathf.RoundToInt(Mathf.Abs(d.kw))), UiKit.Semi, 5.8f, HudGrey, TextAnchor.MiddleRight);
            }
        }
        // the tyres: the widget at the right end, the temperatures in the left end
        var cd = CompoundTable.Get((Compound)Mathf.Clamp(ty.compound, 0, CompoundTable.Defs.Length - 1));
        ReplayTyreWidget(new Rect(dx + S(197), dy + S(3), S(48), dh - S(6)), chipY, chipH, temps ? dash.x + S(6 + RhTempW * 0.5f - 3f) : dx + S(221), ty, cd);
        if (temps)
        {
            float tw = S(13), th = S(18.5f), tx0 = dash.x + S(7), tg = S(2.5f);
            for (int wh = 0; wh < 4; wh++)
            {
                bool front = wh < 2, left = (wh & 1) == 0;
                float t = front ? ty.tF : ty.tR;
                var br = new Rect(left ? tx0 : tx0 + tw + tg, front ? dy + S(6) : dy + S(6) + th + tg, tw, th);
                UiKit.Rect(br, TyreHeatCol((t - cd.opt) / cd.window), 3f);
                TF(br, rhTyre[wh].Get(HudNum.Int(Mathf.RoundToInt(t)), 0.5f), UiKit.Bold, 5.8f, new Color(0.04f, 0.04f, 0.05f), TextAnchor.MiddleCenter);
            }
        }
    }

    // the tyre widget from the recording (as TyrePit.DrawTyreWidget draws it live): the car top-down, a bar beside each
    // wheel (white = tread left, red from the top = worn; it blinks past the cliff), the compound letter above and below,
    // the COLD / HOT chip when the temperature costs grip (as FormulaCar: tyreLoss x e^2 on the worse axle)
    void ReplayTyreWidget(Rect r, float chipY, float chipH, float cueX, in RaceTape.Tyres ty, CompoundDef cd)
    {
        if (tyreCarTex == null) tyreCarTex = MakeTyreCar();
        int set = Mathf.Clamp(ty.set, 0, SetLetter.Length - 1);
        Color sc = SetCol[set];
        float cx = r.center.x;
        TF(new Rect(cx - S(10), r.y - S(0.5f), S(20), S(8)), SetLetter[set], UiKit.Black, 6.6f, sc, TextAnchor.MiddleCenter);
        TF(new Rect(cx - S(10), r.yMax - S(7.5f), S(20), S(8)), SetLetter[set], UiKit.Black, 6.6f, sc, TextAnchor.MiddleCenter);
        float carW = S(15), carH = r.height - S(17), carY = r.y + S(8.5f);
        Tex(new Rect(cx - carW * 0.5f, carY, carW, carH), tyreCarTex, TwCar);
        float bw = S(3.4f), bh = carH * 0.42f, gap = S(2.2f);
        bool blink = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.5f; // (video time)
        for (int wh = 0; wh < 4; wh++)
        {
            bool front = wh < 2, left = (wh & 1) == 0;
            float wy = carY + carH * (front ? 0.22f : 0.78f);
            var br = new Rect(left ? cx - carW * 0.5f - gap - bw : cx + carW * 0.5f + gap, wy - bh * 0.5f, bw, bh);
            UiKit.Rect(new Rect(br.x - S(0.6f), br.y - S(0.6f), br.width + S(1.2f), br.height + S(1.2f)), TwTrack, 1.6f);
            float wear = wh == 0 ? ty.w0 : wh == 1 ? ty.w1 : wh == 2 ? ty.w2 : ty.w3;
            float tread = ty.temps ? Mathf.Clamp01(1f - wear) : 1f;
            Color tc = TwTread;
            if (tread < 1f - (float)TyreStrategy.CliffWear && blink) tc.a *= 0.35f;
            if (tread < 0.995f) UiKit.Rect(new Rect(br.x, br.y, bw, Mathf.Max(S(1f), bh * (1f - tread))), TwWorn, 1.2f);
            if (tread > 0.01f) UiKit.Rect(new Rect(br.x, br.yMax - bh * tread, bw, Mathf.Max(S(1f), bh * tread)), tc, 1.2f);
            UiKit.Outline(br, TwEdge, 1.2f, 0.5f);
        }
        if (!ty.temps) { rhCue = 0; return; }
        double eF = (ty.tF - cd.opt) / cd.window, eR = (ty.tR - cd.opt) / cd.window, k = car.cfg.tyreLoss;
        double lossF = k * eF * eF, lossR = k * eR * eR, loss = System.Math.Max(lossF, lossR), e = lossF >= lossR ? eF : eR;
        if (loss > 0.022) rhCue = e < 0 ? -1 : 1; else if (loss < 0.012) rhCue = 0;
        if (rhCue != 0) Chip(new Rect(cueX - S(16), chipY, S(32), chipH), rhCue < 0 ? "COLD" : "HOT", rhCue < 0 ? TwCold : TwHot, Color.white);
    }
}
