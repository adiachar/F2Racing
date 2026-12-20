// PlayerThrottle.cs — the player's throttle from the pedal to the physics: every game-side change to it in one place.
// Pure C# (no UnityEngine), so Tools/PhysicsCheck compiles this file too: `dotnet run -c Release -- tcoff` drives the
// player's car through Apply with every aid set and traction control Off, and fails if anything still cuts the power
// when the rears spin or slide (and if TC Low / High stop holding the car).
// The rule (Adi, Dec 4 and Dec 5: "TC is off but the game still controls the gas"): an aid that reacts to the car
// (wheelspin, a slip angle, a slide) is a traction aid. It goes below the TC Off return in Apply, so TC Off skips it
// whole. Pedal shaping (the Handling test's throttle curve) is not an aid and works at every TC level.
// Not here, on purpose (each is its own setting or not a driver aid): the braking assist lifts the throttle only while
// it brakes for a corner (GameManagerSettings.AssistBrake), the launch clutch just after lights out
// (GameManagerStart.cs), the pit lane limiter and the autopilots (formation lap, penalty serving, cool-down lap).
using System;
using FormulaSim;

public static class PlayerThrottle
{
    // pedal 0..1 -> the throttle the physics gets. hand: Handling test on; slideDeg: Test: slide control (0 = off);
    // curvePct: Test: throttle curve (0 = straight line); alphaR: the rear's slip angle now (rad; NaN = no car yet)
    public static float Apply(float pedal, TcMode tc, bool hand, float slideDeg, float curvePct, double alphaR)
    {
        float u = Curve(pedal, hand, curvePct);
        if (tc == TcMode.Off) return u; // traction control Off: no traction aid at all
        return SlideControl(u, hand, slideDeg, alphaR);
    }

    // Test: throttle curve: pedal^(1 + k), k 0..1 (input level, the physics is untouched)
    public static float Curve(float u, bool hand, float curvePct) =>
        hand && curvePct > 0.5f && u > 0f && u < 1f ? (float)Math.Pow(u, 1f + curvePct * 0.01f) : u;

    // Easy driving (GameManagerSettings.EasyDrive: TC, Steering and Braking assist all High, so TC is never Off here; Adi,
    // Dec 18: "the car should be fully under control, should not go or spin in the default mode"): full gas up to 1 deg
    // of rear slip angle, eased back to 15 % at 3.55 deg. PhysicsCheck 'easydrive' (a player who only holds the gas):
    // with it and the braking margin, no spin and no wheel off the road on 9 circuits with all 3 cars.
    public static float Easy(float u, double alphaR)
    {
        if (u <= 0f || double.IsNaN(alphaR)) return u;
        float k = (4f - (float)(Math.Abs(alphaR) * (180.0 / Math.PI))) / 3f;
        return u * (k < 0.15f ? 0.15f : k > 1f ? 1f : k);
    }

    // Easy driving: the gas the car gets, eased (Adi, Dec 19: "the gas thing is like laggy gas ... I want it to be smooth
    // gas"). The braking assist's lift and the slide easing above flicked the throttle up and down several times a second;
    // now it rises at most 2 per second (0 to full in 0.5 s) and falls at most 6 per second, so a slide is still caught.
    public static float EaseGas(float cur, float target, float dt) =>
        target > cur ? Math.Min(target, cur + 2f * dt) : Math.Max(target, cur - 6f * dt);

    // Easy driving: the gas eases off over the last 2 m/s before the braking assist's target speed (full 1 m/s under it,
    // none 1 m/s over), so the car settles at it instead of the gas snapping on and off as the assist lifts and lets go.
    public static float EasyLimit(double v, double vt)
    {
        double k = (vt - v) * 0.5 + 0.5;
        return k <= 0 ? 0f : k >= 1 ? 1f : (float)k;
    }

    // Easy driving: the brake pedal, eased (Adi, Dec 19: the brakes smooth too, like the gas): it rises and falls at most
    // 3 per second (0 to full in 0.33 s; the normal pedal: up 8/s, down 12/s). Braking for a rival ahead keeps the quick
    // rise (GameManager.ReadInput). PhysicsCheck easydrive: brake swings -45 %, same lap times, no spin.
    public static float EaseBrake(float cur, float target, float dt) =>
        target > cur ? Math.Min(target, cur + 3f * dt) : Math.Max(target, cur - 3f * dt);

    // Easy driving's braking for a rival ahead in the player's lane (GameManagerSettings.AssistTraffic): gap = track
    // distance to him (m, centre to centre), vRel = how fast the player closes (m/s). Old = before Dec 20: it stopped the
    // closing 13 m behind and lifted from ~20 m, so the car held a fixed gap and never got into the slipstream (Adi, Dec
    // 20: "it is maintaining a fixed pace behind the rival car"). New: full gas into his slipstream; the gas
    // goes only when the deceleration needed to stop closing ~4.5 m behind his gearbox (TG 10 m centre to centre, plus
    // 0.4 s of closing) passes what a lift gives (his drag, ~1 g at 230 km/h: TD v^2), and the brakes come in from there
    // to full at +10 m/s^2; within 4 m of that point, a lift. Closer than 24 m and he brakes: matched at once (TK). TG..TD
    // are fields only so PhysicsCheck 'tow' can try others (the game never changes them). 'tow' (30/60/120 fps): closing
    // at 12.5 m 1-2 -> 8-13.5 km/h at 230 km/h; his full stop from 230 km/h: closest 6.2 m (contact < 5.5 m).
    public static double TG = 10, TR = 0.4, T0 = 2, T1 = 12, TL = 4, TB = 14, TK = 9, TD = 0.0015;
    // decel: how hard he is braking now (m/s^2, + = slowing): close behind, his brake lights are the cue (a driver brakes
    // as the car ahead does, before the gap closes), so a sudden stop from 230 km/h is matched at once.
    public static float TrafficBrake(double gap, double vRel, double v, bool old, double decel = 0)
    {
        if (old)
        {
            if (vRel <= 0.5) return 0f;
            double room0 = gap - 5 - (v > 14 ? 8 : 5);
            double need0 = room0 > 0.5 ? vRel * vRel / (2 * room0) : 30;
            return (float)Math.Min(1, need0 / 25.0);
        }
        double b = 0;
        if (vRel > 0.5)
        {
            double room = gap - TG - vRel * TR;
            // a lift alone slows the car by its drag, about 1 g at 230 km/h (v^2): only a need past that takes the gas away
            double t0 = TD * v * v; if (t0 < T0) t0 = T0;
            b = room > 0.3 ? (vRel * vRel / (2 * room) - t0) * (1 / (T1 - T0)) : 1;
            if (room < TL && b < 0.06) b = 0.06;   // close behind and still closing: lift (no more gas), the tow carries the car
        }
        if (decel > 3 && gap < TG + TB) { double m = decel * (1 / TK); if (m > b) b = m; }
        return b <= 0 ? 0f : b >= 1 ? 1f : (float)b;
    }

    // Test: slide control (Handling test, input level): past (target - 3 deg) of rear slip angle the throttle is eased
    // back, down to 15 % at target + 4 deg, so a throttle slide holds at an angle set by the pedal (PhysicsCheck
    // 'drift'). It cuts power when the rear slides, so it is a traction aid: TC Off never gets here (Adi, Dec 4:
    // "traction control still works when it is off", Apex Challenger).
    static float SlideControl(float u, bool hand, float slideDeg, double alphaR)
    {
        if (!hand || slideDeg < 0.5f || u <= 0f || double.IsNaN(alphaR)) return u;
        float aR = (float)(Math.Abs(alphaR) * (180.0 / Math.PI));
        float k = (slideDeg + 4f - aR) / 7f;
        return u * (k < 0.15f ? 0.15f : k > 1f ? 1f : k);
    }
}
