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
    // Dec 18: "the car should be fully under control, should not go or spin in the default mode"): the gas eases off only
    // when the rears slide more than the fronts (15 % gas at 1.3 deg more). Until Dec 23 it went by the rears' slip alone,
    // and every cornering car has 2-4 deg, so every turn cut the gas (Adi: "with each of the turning, the accelerator is
    // dipping down, instead of keeping the same"). PhysicsCheck 'easydrive', 216 races of a player who weaves: gas cut in
    // turns 20 % of the time before, 2 % now; 0 spins before, 1 now.
    // letGo: no steering arrow is held (Adi, Dec 26: "when I leave it, the accelerator is dipping down after making that
    // turn"). The fronts' slip goes with the arrow at once and the rears' 2-5 deg a moment later, which read as a slide:
    // gas down to 15-40 % after every turn. Now the rears may have LetGoSlip then; 75-100 % (PhysicsCheck 'arrowlet').
    const double LetGoSlip = 5 * Math.PI / 180;
    public static float Easy(float u, double alphaR, double alphaF, bool letGo)
    {
        if (double.IsNaN(alphaR) || double.IsNaN(alphaF)) return u; // Math.Sign throws on NaN
        double over = (Math.Abs(alphaR) - Math.Max(letGo ? LetGoSlip : 0, alphaF * Math.Sign(alphaR))) * (180.0 / Math.PI);
        return u * (float)Math.Clamp(1 - over / 1.5, 0.15, 1);
    }

    // Easy driving: the gas the car gets, eased (Adi, Dec 19: "the gas thing is like laggy gas ... I want it to be smooth
    // gas"). The braking assist's lift and the slide easing above flicked the throttle up and down several times a second;
    // now it rises at most 2 per second (0 to full in 0.5 s) and falls at most 12 per second (6 before Dec 23), so a slide is still caught.
    public static float EaseGas(float cur, float target, float dt) =>
        target > cur ? Math.Min(target, cur + 2f * dt) : Math.Max(target, cur - 12f * dt);

    // Easy driving: the gas eases off over the last 2 m/s before the braking assist's target speed (full 1 m/s under it,
    // none 1 m/s over), so the car settles at it instead of the gas snapping on and off as the assist lifts and lets go.
    public static float EasyLimit(double v, double vt)
    {
        double k = (vt - v) * 0.5 + 0.5;
        return k <= 0 ? 0f : k >= 1 ? 1f : (float)k;
    }

    // Easy driving: the brake pedal, eased (Adi, Dec 19: the brakes smooth too, like the gas): it rises and falls at most
    // 3 per second (0 to full in 0.33 s; the normal pedal: up 8/s, down 12/s). PhysicsCheck easydrive: brake swings -45 %, same lap times, no spin.
    public static float EaseBrake(float cur, float target, float dt) =>
        target > cur ? Math.Min(target, cur + 3f * dt) : Math.Max(target, cur - 3f * dt);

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
