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
