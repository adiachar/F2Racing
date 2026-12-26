// GameManagerArrows.cs — the fourth steering style (Adi, Dec 18): two arrow buttons bottom left, hold LEFT to turn
// left and RIGHT to turn right. Settings > Controls > Steering: Drag / Tilt / Wheel / Arrows (save key "steerArrows").
//  * A finger that lands on an arrow owns the arrows until it lifts; it presses the arrow nearest to it, so a thumb
//    can roll from one arrow to the other without lifting. One thumb on each = no steering.
//  * Capped by speed (40 % of full input at 300 km/h). The input ramps like a thumb, not a switch: full in ~0.33 s at 90 % Steering sensitivity (lower = slower), back
//    to centre in ~0.12 s, and through centre first when the arrow changes. A tap gives a small correction. Then
//    the same AssistSteer as every style; the car's own steering rack (rate, return, speed lock) is unchanged.
//  * Customize HUD moves and resizes each arrow on its own (LayLeft, LayRight; HudEditor.cs).
//  * Drawing: only two white chevrons, no background (Adi, Dec 19), brighter while pressed; no textures made, nothing allocated.
using UnityEngine;
using static HudDraw;

public partial class GameManager
{
    bool arrowSteer;                         // Steering = Arrows (tilt and wheelSteer are false then)
    readonly int[] arrowFinger = { -1, -1 }; // up to two fingers on the arrows
    float arrowTarget, arrowVal;             // the arrows held now (-1, 0, +1) and the ramped input
    int shotArrow;                           // a screenshot draws this arrow pressed (-1 left, +1 right)

    // the arrows' boxes: bottom left, their bottom level with the pedals', clear of the dash (4:3 screens: smaller)
    Rect ArrowLeft => Lay(LayLeft, ArrowRect0(0));
    Rect ArrowRight => Lay(LayRight, ArrowRect0(1));
    Rect ArrowRect0(int i)
    {
        // in from the corner where a thumb rests, a little up, larger (Adi, Dec 19); 4:3 screens: smaller, still clear of the dash
        float x0 = hudL + S(34), room = Screen.width * 0.5f - S(DashW * 0.5f) - S(14) - x0, gap = S(16);
        float w = Mathf.Round(Mathf.Clamp((room - gap) * 0.5f, S(52), S(92)));
        float y = Screen.height - S(22 + PedalLift) - w;
        return new Rect(Mathf.Round(x0 + i * (w + gap)), Mathf.Round(y), w, w);
    }

    // ReadInput: a touch while Steering = Arrows; true if it is on the arrows (then nothing else reads it)
    bool ArrowTouch(int finger, Vector2 p, bool began, bool ended)
    {
        int slot = arrowFinger[0] == finger ? 0 : arrowFinger[1] == finger ? 1 : -1;
        Rect l = ArrowLeft, r = ArrowRight;
        if (slot < 0)
        {
            if (!began) return false;
            float pad = S(10);
            bool on = new Rect(l.x - pad, l.y - pad, l.width + 2 * pad, l.height + 2 * pad).Contains(p)
                   || new Rect(r.x - pad, r.y - pad, r.width + 2 * pad, r.height + 2 * pad).Contains(p);
            if (!on) return false;
            slot = arrowFinger[0] < 0 ? 0 : arrowFinger[1] < 0 ? 1 : -1;
            if (slot < 0) return true;
            arrowFinger[slot] = finger;
        }
        if (ended) { arrowFinger[slot] = -1; return true; }
        arrowTarget += (p - l.center).sqrMagnitude <= (p - r.center).sqrMagnitude ? -1f : 1f;
        return true;
    }
    // after the touches: the fingers that did not report this frame are gone (a dropped touch never sticks)
    void ArrowSeen(int seen) { if ((seen & 1) == 0) arrowFinger[0] = -1; if ((seen & 2) == 0) arrowFinger[1] = -1; }
    int ArrowSlot(int finger) => arrowFinger[0] == finger ? 1 : arrowFinger[1] == finger ? 2 : 0;

    float ArrowSteer(float dt)
    {
        float tgt = Mathf.Clamp(arrowTarget, -1f, 1f);
        // a held arrow can't hold a small angle like a thumb can: cap it by speed (the Quick curve, Car physics lane
        // Dec 18: ~54 % at 200 km/h, 40 % at 300), so arrows feel the same whatever "Steering at speed" is set to
        if (car != null && tgt != 0f) { float v = (float)System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy) / 30f; tgt /= 1f + 0.25f * v * v; }
        if (tgt == 0f || arrowVal * tgt < 0f) arrowVal = Mathf.MoveTowards(arrowVal, 0f, 8.5f * dt);
        else arrowVal = Mathf.MoveTowards(arrowVal, tgt, 3f * steerGain / 0.9f * dt);
        return arrowVal;
    }
    void ArrowRelease() { arrowFinger[0] = arrowFinger[1] = -1; arrowTarget = arrowVal = 0f; }

    void DrawSteerArrows()
    {
        bool lOn = shotArrow < 0 || (arrowTarget < 0f && arrowFinger[0] + arrowFinger[1] > -2);
        bool rOn = shotArrow > 0 || (arrowTarget > 0f && arrowFinger[0] + arrowFinger[1] > -2);
        DrawArrowBtn(ArrowLeft, UiKit.IconChevL, lOn);
        DrawArrowBtn(ArrowRight, UiKit.IconChevR, rOn);
    }
    void DrawArrowBtn(Rect r, int icon, bool on)
    {
        // only the white arrow, no background (Adi, Dec 19); a faint dark copy under it keeps it readable on a bright sky
        // or a white kerb; pressed: brighter and a touch larger. The whole box stays the touch area.
        float s = Mathf.Min(r.width, r.height) * (on ? 0.66f : 0.6f), o = Mathf.Max(1f, S(1f));
        var ir = new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s);
        UiKit.Icon(new Rect(ir.x + o, ir.y + o, s, s), icon, new Color(0f, 0f, 0f, on ? 0.35f : 0.22f));
        UiKit.Icon(ir, icon, on ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.55f));
    }
}
