// MenuPractice.cs — the Play flow's Practice mode (MenuPlay.cs): the circuit's lap records for the chosen car
// (LapRecords.cs) on the Mode panel's footer ("BEST 1:22.410"), the Circuit step ("Your best") and as a band under the
// Setup tiles: best lap (green: your personal best), its three sectors with the best of each sector under them
// (purple), the ideal lap, laps driven and the last five laps (deleted ones grey, struck through).
// Strings are built when the circuit, car or record changes, never per frame.
using FormulaSim;
using UnityEngine;

public sealed partial class MenuUI
{
    int menuCls;                                   // the car class the Play flow shows (DrawPlay)
    int prsMap = -1, prsCls = -1, prsLaps = -1; double prsBest = double.NaN; LapRecord prsRec;
    string prBestStr = "—", prBestFoot = "BEST —", prIdealStr, prLapsStr, prSince, prKick;
    readonly string[] prSecStr = new string[3], prTopStr = new string[3], prRecentStr = new string[LapRecord.Recent];
    static readonly string[] SecCap = { "S1", "S2", "S3" };

    void PracticeStrings(int map, int cls)
    {
        bool real = map >= 0 && map < Circuits.All.Length && map != playgroundIdx;
        if (map == prsMap && cls == prsCls && (prsRec == null || (prsRec.laps == prsLaps && prsRec.best.Equals(prsBest)))) return;
        prsMap = map; prsCls = cls;
        prsRec = real ? LapRecords.Get(LapRecords.Key(Circuits.All[map].id, cls)) : null;
        var r = prsRec;
        prsLaps = r != null ? r.laps : -1; prsBest = r != null ? r.best : double.NaN;
        prBestStr = r != null ? LapRecords.Fmt(r.best) : "—";
        prBestFoot = real ? "BEST " + prBestStr : "FREE DRIVING";
        prKick = "Best lap  ·  " + CarConfig.ClassNames[Mathf.Clamp(cls, 0, CarConfig.ClassNames.Length - 1)];
        for (int i = 0; i < 3; i++)
        {
            prSecStr[i] = r != null ? LapRecords.Fmt(r.bestSec[i]) : "—";
            prTopStr[i] = r != null && !double.IsNaN(r.topSec[i]) ? "best " + LapRecords.Fmt(r.topSec[i]) : "";
        }
        prIdealStr = r != null && !double.IsNaN(r.Ideal) ? "Ideal lap  " + LapRecords.Fmt(r.Ideal) : "Ideal lap  —";
        prLapsStr = r == null || r.laps == 0 ? "No laps yet" : r.laps + (r.laps == 1 ? " lap driven" : " laps driven");
        prSince = r != null && r.bestWhen > 0 ? "Set " + new System.DateTime(r.bestWhen).ToString("d MMM yyyy") : "Drive a clean lap to set it";
        for (int i = 0; i < LapRecord.Recent; i++) prRecentStr[i] = r != null && i < r.recentN ? LapRecords.Fmt(r.recent[i]) : null;
    }

    // the records band: [best lap] [S1 S2 S3] [last laps]
    void RecordsPanel(int map, int cls, Rect r, float e)
    {
        PracticeStrings(map, cls);
        r = UiKit.Rise(r, e, 8f);
        UiKit.PushAlpha(e);
        float top = r.y + U(8), w1 = r.width * 0.26f, w2 = r.width * 0.38f, w3 = r.width - w1 - w2, gap = U(16);
        UiKit.Rect(new Rect(r.x, r.y, r.width, Mathf.Max(2f, Mathf.Round(U(3f)))), UiKit.Green); // the practice colour over the band

        // best lap
        UiKit.Kicker(new Rect(r.x, top, w1, U(13)), prKick, 8.5f);
        UiKit.Text(new Rect(r.x, top + U(12), w1 - gap, U(24)), prBestStr, UiKit.HeavyItalic, UiKit.Fit(prBestStr, UiKit.HeavyItalic, 20f, w1 - gap, 12f), prsRec != null && !double.IsNaN(prsRec.best) ? UiKit.GoodInk : UiKit.InkMuted);
        UiKit.Text(new Rect(r.x, top + U(36), w1 - gap, U(14)), prSince, UiKit.Body, UiKit.Fit(prSince, UiKit.Body, 9.5f, w1 - gap, 7f), UiKit.InkSub);

        // sectors of the best lap, the best of each under them, the ideal lap
        float sx = r.x + w1, sw = (w2 - gap) / 3f;
        for (int i = 0; i < 3; i++)
        {
            float x = sx + i * sw;
            UiKit.Kicker(new Rect(x, top, sw, U(13)), SecCap[i], 8.5f);
            UiKit.Text(new Rect(x, top + U(12), sw - U(4), U(20)), prSecStr[i], UiKit.HeavyItalic, UiKit.Fit(prSecStr[i], UiKit.HeavyItalic, 14f, sw - U(4), 9f), UiKit.Ink);
            if (prTopStr[i].Length > 0) UiKit.Text(new Rect(x, top + U(31), sw - U(4), U(12)), prTopStr[i], UiKit.Medium, UiKit.Fit(prTopStr[i], UiKit.Medium, 9f, sw - U(4), 6.5f), UiKit.Violet);
        }
        UiKit.Text(new Rect(sx, top + U(41), w2 - gap, U(12)), prIdealStr, UiKit.Medium, UiKit.Fit(prIdealStr, UiKit.Medium, 9f, w2 - gap, 6.5f), UiKit.Ink);

        // the last laps, newest first
        float lx = r.x + w1 + w2;
        UiKit.Kicker(new Rect(lx, top, w3, U(13)), "Last laps", 8.5f);
        UiKit.Text(new Rect(lx, top, w3, U(13)), prLapsStr, UiKit.Body, UiKit.Fit(prLapsStr, UiKit.Body, 9f, w3 * 0.6f, 6.5f), UiKit.InkSub, TextAnchor.MiddleRight);
        float cw = w3 / LapRecord.Recent;
        for (int i = 0; i < LapRecord.Recent; i++)
        {
            string s = prRecentStr[i]; if (s == null) break;
            bool ok = prsRec.recentOk[i];
            UiKit.Text(new Rect(lx + i * cw, top + U(15), cw - U(4), U(20)), s, i == 0 ? UiKit.Heavy : UiKit.Medium, UiKit.Fit(s, UiKit.Medium, 11.5f, cw - U(4), 7f), ok ? UiKit.Ink : UiKit.InkMuted);
            if (!ok) UiKit.Rect(new Rect(lx + i * cw, top + U(25), Mathf.Min(cw - U(6), UiKit.Width(s, UiKit.Medium, UiKit.Fit(s, UiKit.Medium, 11.5f, cw - U(4), 7f))), Mathf.Max(1f, U(1f))), UiKit.InkMuted); // deleted lap: struck through
        }
        UiKit.PopAlpha();
    }
}
