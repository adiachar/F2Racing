// CareerBrief.cs — what a career task asks, shown while the autopilot drives it first (Adi, Dec 26: "We need to show
// what is to be done before throwing into race ... most of the players does not read"; "the AI should take the control
// first before letting us control the car with the timer"). The driving and the phases are Career/CareerDemo.cs and
// CareerSession.cs (AI and race flow lane); this class only reads CareerDemo.Now and draws:
//  * Watch: the word WATCH where the count will stand, and one plate under it: the task as one short line, the number
//    the autopilot is making, the three-star target, how far the demo is, "Tap to drive".
//  * Count: the same plate as "Your turn" (the 3, 2, 1 itself is the qualifying count's, Qualifying.cs).
//  * Go: the plate fades away.
// Cost: nothing outside a career task's demo (one test of Phase). Inside it a handful of rects and texts; the race's own
// type faces only (Black, Semi), no texture, no allocation per frame (the target's text is built once per event; the
// live number comes from HudNum's cached tenths).
using UnityEngine;

public sealed class CareerBrief
{
    static readonly CareerBrief I = new CareerBrief();
    static readonly Color Gold = new Color(0.85f, 0.69f, 0.33f), Plate = new Color(0.07f, 0.075f, 0.085f, 0.86f), Yellow = new Color(0.98f, 0.80f, 0.08f);
    // the task as one line, by CareerKind (a race has no demo)
    static readonly string[] Do = { "GO WHEN THE LIGHTS GO OUT", "CARRY SPEED THROUGH THE CORNER", "KEEP ALL FOUR WHEELS INSIDE THE WHITE LINES", "", "" };
    static readonly string[] Live = { "s", "s", "", "", "" };

    CareerEvent ev; string target = "";

    public static void Draw() { if (CareerDemo.Now.Phase != CareerDemo.None) I.Paint(); }

    void Paint()
    {
        if (Event.current.type != EventType.Repaint) return;
        var d = CareerDemo.Now; int kind = (int)d.Kind;
        if (kind < 0 || kind >= Do.Length || Do[kind].Length == 0) return;
        if (!ReferenceEquals(ev, CareerMode.Now))
        {   // once per event: "3 stars  ·  0.20 s lost to a perfect start"
            ev = CareerMode.Now;
            target = ev != null && !double.IsNaN(d.Target) ? ev.Text(d.Target) + " " + ev.Unit : "";
        }
        bool watch = d.Phase == CareerDemo.Watch;
        float U1 = UiKit.U(1), W = Screen.width, H = Screen.height, cy = H * 0.27f;
        float a = d.Phase == CareerDemo.Go ? 1f - d.T : watch ? Mathf.Clamp01(d.T * 30f + 0.2f) : 1f;
        if (a <= 0.002f) return;
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * a);

        // the word, where the count will stand (a slow breath, so it reads as "not you yet")
        if (watch)
        {
            float br = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 2.4f);
            UiKit.Text(new Rect(0f, cy - 40f * U1, W, 60f * U1), "WATCH", UiKit.Black, 40f, UiKit.A(Yellow, br), TextAnchor.MiddleCenter);
        }

        // the plate under it
        float pw = Mathf.Min(380f * U1, W * 0.56f), ph = 46f * U1, px = (W - pw) * 0.5f, py = cy + 40f * U1;
        var r = new Rect(px, py, pw, ph);
        UiKit.Rect(r, Plate, 4f);
        float ix = px + 14f * U1, rw = 96f * U1, lw = pw - 28f * U1 - rw;
        UiKit.Text(new Rect(ix, py + 7f * U1, lw, 12f * U1), watch ? "The task" : "Your turn", UiKit.Semi, 8.6f, UiKit.A(Color.white, 0.62f));
        UiKit.Text(new Rect(ix, py + 19f * U1, lw, 20f * U1), Do[kind], UiKit.Black, UiKit.Fit(Do[kind], UiKit.Black, 12.5f, lw, 7.5f), Color.white);
        // right: the number being made (Watch), over three marks and the target they stand for
        float rx = r.xMax - 14f * U1 - rw;
        if (watch && !double.IsNaN(d.Value) && Live[kind].Length > 0)
        {
            string v = HudNum.Tenths(d.Value);
            float vw = UiKit.Width(v, UiKit.Black, 17f);
            UiKit.Text(new Rect(r.xMax - 14f * U1 - vw - 12f * U1, py + 4f * U1, vw + 2f * U1, 22f * U1), v, UiKit.Black, 17f, Color.white);
            UiKit.Text(new Rect(r.xMax - 14f * U1 - 9f * U1, py + 8f * U1, 10f * U1, 16f * U1), Live[kind], UiKit.Semi, 9f, UiKit.A(Color.white, 0.62f));
        }
        else for (int i = 0; i < 3; i++) UiKit.Slant(new Rect(r.xMax - 14f * U1 - 46f * U1 + i * 16f * U1, py + 11f * U1, 12f * U1, 6f * U1), Gold);
        UiKit.Text(new Rect(rx, py + 26f * U1, rw, 14f * U1), target, UiKit.Semi, UiKit.Fit(target, UiKit.Semi, 8.6f, rw, 6f), Gold, TextAnchor.MiddleRight);
        // how far the demo is
        if (watch) UiKit.Rect(new Rect(px, r.yMax - 2f * U1, pw * Mathf.Clamp01(d.T), 2f * U1), UiKit.Team);
        if (watch) UiKit.Text(new Rect(0f, r.yMax + 5f * U1, W, 14f * U1), "Tap to drive", UiKit.Semi, 9f, UiKit.A(Color.white, 0.7f), TextAnchor.MiddleCenter);
        GUI.color = oc;
    }
}
