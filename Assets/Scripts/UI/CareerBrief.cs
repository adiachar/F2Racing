// CareerBrief.cs — the hint of a career task's pause (Adi, Dec 26: "right before some action, we'll show how to do it,
// like an UI animation ... the game pauses and the UI tells what to do next. When he really does that, the animation
// goes and the user takes the control"; only the first two events of chapter 1). The pauses themselves are
// Career/CareerDemo.cs and CareerSession.cs (AI and race flow lane); this class only reads CareerDemo.Now and draws:
// the screen a little darker, the real control marked where it is on the screen (the pedal with a level that moves as
// the finger should, or a bar sweeping to the corner's side), and two or three words. It fades when the pause ends.
// Cost: nothing outside such a pause (one test of Phase). Inside it a handful of rects and two texts; the race's own
// type faces only (Black, Semi), no texture, no allocation. The game stands still in a pause: the clock is unscaled.
using UnityEngine;

public sealed class CareerBrief
{
    static readonly CareerBrief I = new CareerBrief();
    static readonly Color Yellow = new Color(0.98f, 0.80f, 0.08f);
    // by CareerDemo's Step (1 .. 5): what to do, and how
    static readonly string[] Do = { "", "HOLD THE GAS HALF WAY", "FULL GAS NOW", "BRAKE NOW", "TURN IN", "BACK ON THE GAS" };
    static readonly string[] How = { "", "Keep the revs in the band until the lights go out", "The lights are out", "Press the brake pedal", "Steer into the corner", "Raise it little by little" };
    const float FadeOut = 0.3f;

    int step, dir; float t0, endAt = -9f; bool on; Rect gasR, brakeR;

    // a hint is up or leaving: the HUD asks this before it works out the pedals' rects for Draw (two plain reads a HUD pass)
    public static bool On => I.on || CareerDemo.Now.Phase == CareerDemo.Hold;

    // gas, brake: the pedals as the HUD draws them this frame (pixels)
    public static void Draw(Rect gas, Rect brake)
    {
        var d = CareerDemo.Now;
        if (d.Phase == CareerDemo.Hold) { I.step = d.Step; I.dir = d.Dir; I.t0 = d.HoldAt; I.on = true; I.gasR = gas; I.brakeR = brake; I.Paint(1f); }
        else if (I.on)
        {   // the pause has just ended: the hint leaves on its own clock
            if (I.endAt < I.t0) I.endAt = Time.unscaledTime;
            float a = 1f - (Time.unscaledTime - I.endAt) / FadeOut;
            if (a <= 0f) { I.on = false; I.endAt = -9f; return; }
            I.Paint(a);
        }
    }

    void Paint(float fade)
    {
        if (Event.current.type != EventType.Repaint || step < 1 || step >= Do.Length) return;
        float now = Time.unscaledTime, t = Mathf.Max(0f, now - t0), U1 = UiKit.U(1), W = Screen.width, H = Screen.height;
        float a = fade * Mathf.Clamp01(t / 0.25f);
        var oc = GUI.color; GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * a);
        UiKit.Rect(new Rect(0f, 0f, W, H), new Color(0f, 0f, 0f, 0.42f));

        // the words, above the middle
        float cy = H * 0.30f;
        string word = Do[step];
        if (step == CareerDemo.Turn) word = dir < 0 ? "TURN LEFT" : "TURN RIGHT";
        UiKit.Text(new Rect(0f, cy - 24f * U1, W, 40f * U1), word, UiKit.Black, UiKit.Fit(word, UiKit.Black, 30f, W * 0.7f, 16f), Color.white, TextAnchor.MiddleCenter);
        UiKit.Text(new Rect(0f, cy + 16f * U1, W, 16f * U1), How[step], UiKit.Semi, 10f, new Color(1f, 1f, 1f, 0.72f), TextAnchor.MiddleCenter);

        if (step == CareerDemo.Turn)
        {   // a bar under the words: a point sweeping from the middle to the corner's side, again and again
            float bw = 150f * U1, bx = W * 0.5f, by = cy + 52f * U1, k = UiKit.EaseInOut((t % 1.5f) / 1.1f), s = dir < 0 ? -1f : 1f;
            UiKit.Rect(new Rect(bx - bw, by - 1.5f * U1, bw * 2f, 3f * U1), new Color(1f, 1f, 1f, 0.22f), 2f);
            float x = bx + s * bw * k;
            UiKit.Rect(new Rect(Mathf.Min(bx, x), by - 1.5f * U1, Mathf.Abs(x - bx), 3f * U1), Yellow, 2f);
            UiKit.Dot(new Vector2(x, by), 9f, Yellow); UiKit.Dot(new Vector2(x, by), 4f, Color.white);
        }
        else
        {   // the pedal: a frame that breathes, and a level moving as the finger should
            var r = step == CareerDemo.Brake ? brakeR : gasR;
            float lvl = step == CareerDemo.Revs ? 0.5f * UiKit.EaseOut(t / 0.9f)                // half way, and held
                : step == CareerDemo.Gas ? UiKit.EaseInOut((t % 2.2f) / 1.7f)                   // slowly to the top
                : UiKit.EaseOut((t % 1.1f) / 0.35f);                                            // down at once (full gas, the brake)
            float g = (4f + 2.5f * Mathf.Sin(now * 4.2f)) * U1;
            UiKit.Outline(new Rect(r.x - g, r.y - g, r.width + g * 2f, r.height + g * 2f), Yellow, 8f, 2f);
            float h = r.height * lvl;
            UiKit.Rect(new Rect(r.x, r.yMax - h, r.width, h), new Color(Yellow.r, Yellow.g, Yellow.b, 0.42f), 6f);
            var at = new Vector2(r.center.x, r.yMax - h);
            UiKit.Dot(at, 11f, new Color(1f, 1f, 1f, 0.9f)); UiKit.Dot(at, 6f, Yellow);
        }
        GUI.color = oc;
    }
}
