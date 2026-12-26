// GameManagerCoach.cs — the corner coach's glue (CornerCoach.cs holds the maths): in Practice, when a valid lap ends and
// the best lap's recording exists, the two recordings are compared ONCE at the line and a small card under the banner lists
// the corners that cost (or gained) the most time: brake point, apex speed, exit speed. Nothing runs during the lap; while
// the card is up (9 s) it is a few cached-text draws. It reads the same GhostLap recordings as the ghost car (and the
// medals), so there is one data path. Settings: PlayerPrefs "coach" (1 = on, default).
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

public partial class GameManager
{
    const float CoachShow = 9f;
    float coachT; static float[] cxT, cxX, cxZ, crT, crX, crZ;      // copies of the two recordings' t / x / z (made once, ~150 KB)
    static int coachOn = -1;
    static bool CoachOn => (coachOn < 0 ? (coachOn = Prefs.GetInt("coach", 1)) : coachOn) == 1;

    // PracticeLapDone, before the finished lap replaces the best lap's recording: cur = this lap, reference = the best until now
    void CoachLap(GhostLap cur, GhostLap reference, double lap)
    {
        coachT = 0f;
        if (!CoachOn || cur == null || reference == null || reference.n < 8 || cur.n < 8 || line == null || track == null) return;
        if (cxT == null) { cxT = new float[GhostLap.Max]; cxX = new float[GhostLap.Max]; cxZ = new float[GhostLap.Max]; crT = new float[GhostLap.Max]; crX = new float[GhostLap.Max]; crZ = new float[GhostLap.Max]; }
        for (int i = 0; i < cur.n; i++) { cxT[i] = cur.t[i]; cxX[i] = cur.p[i].x; cxZ[i] = cur.p[i].z; }
        for (int i = 0; i < reference.n; i++) { crT[i] = reference.t[i]; crX[i] = reference.p[i].x; crZ[i] = reference.p[i].z; }
        try
        {
            if (CornerCoach.Analyse(track, line, cxT, cxX, cxZ, cur.n, lap, crT, crX, crZ, reference.n, reference.lapTime) && CornerCoach.title != null) coachT = CoachShow;
        }
        catch (System.Exception e) { Debug.LogWarning("CornerCoach: " + e.Message); coachT = 0f; }
    }

    void DrawCoachCard()
    {
        if (coachT <= 0f) return;
        if (!Paused && Event.current.type == EventType.Repaint) coachT -= Time.unscaledDeltaTime; // once per frame
        if (CornerCoach.title == null || CornerCoach.rowN == 0) return;
        float a = Mathf.Clamp01((CoachShow - coachT) / 0.25f) * Mathf.Clamp01(coachT / 0.4f);
        float pad = S(9), rh = S(26), w = S(236), h = S(21) + CornerCoach.rowN * rh + S(3);
        float x = Mathf.Round(Screen.width * 0.5f - w * 0.5f), y = hudT + S(78) - (1f - a) * S(6);
        var old = Fade(a);
        var r = new Rect(x, y, w, h);
        Glass(r, 10f);
        UiKit.Rect(new Rect(r.x, r.y + S(8), S(2.5f), r.height - S(16)), HudAccent, 1f);
        TF(new Rect(x + pad, y + S(3), w - 2 * pad, S(16)), CornerCoach.title, UiKit.Bold, 7.6f, Color.white);
        for (int i = 0; i < CornerCoach.rowN; i++)
        {
            float ry = y + S(21) + i * rh; bool gain = CornerCoach.rowGain[i];
            TF(new Rect(x + pad, ry, S(40), S(13)), CornerCoach.rowName[i], UiKit.Black, 9f, Color.white);
            TF(new Rect(x + pad, ry, w - 2 * pad, S(13)), CornerCoach.rowLoss[i], UiKit.Bold, 9f, gain ? HudGreen : HudAmber, TextAnchor.MiddleRight);
            TF(new Rect(x + pad, ry + S(12), w - 2 * pad, S(12)), CornerCoach.rowWhy[i], UiKit.Semi, 7.2f, HudGrey);
        }
        GUI.color = old;
    }
}
