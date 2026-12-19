// LaunchControl.cs — the player's race start (Adi, Dec 19: "if the gas is held too high, the revs become too high and the
// tyres slip; if the revs are too low we will be slow; if we keep the revs at the proper level we get a better launch").
// Pure C# (no UnityEngine): Tools/PhysicsCheck 'launchctl' drives the same code.
// The revs held on the grid before lights out (0 = idle, 1 = the grid's top: 90 % of the redline) set the clutch drop:
//  * in the band: the clean launch (the car's own launch map and traction control, as before)
//  * over it: the clutch bites too hard and the rears spin: for a short time traction control lets go (the physics'
//    own wheelspin, smoke and all) and the throttle stays at least at the held revs; the higher, the longer
//  * under it: the engine bogs down: the throttle is held under the revs it had and recovers over about a second
// Traction control and easy driving make the band wider and the penalties shorter (gentler, never gone).
// Input level only: the physics (FormulaCar, its TC and launch map) is untouched; the game sets cfg.tc back itself.
using System;
using FormulaSim;

public static class LaunchControl
{
    public const float Mid = 0.72f;                          // the band's middle (revs share; ~70 % of the grid's revs)

    // the band's half width: TC Off 0.07, Low 0.09, High 0.11, easy driving 0.16
    public static float Half(TcMode tc, bool easy) => easy ? 0.16f : tc == TcMode.Off ? 0.07f : tc == TcMode.Low ? 0.09f : 0.11f;

    public struct State
    {
        public float revs;      // held at lights out (0..1)
        public float spinT;     // s of wheelspin (TC let go) from lights out; 0 = none
        public float bog;       // throttle cap at lights out (1 = none)
        public float bogRate;   // its recovery per s
        public int verdict;     // -1 bogged, 0 clean, 1 wheelspin
    }

    // at lights out
    public static State Begin(float revs, TcMode tc, bool easy)
    {
        var s = new State { revs = revs, bog = 1f, bogRate = 1f };
        float h = Half(tc, easy), lo = Mid - h, hi = Mid + h;
        if (revs > hi)
        {
            float k = Math.Min(1f, (revs - hi) / 0.12f);
            float maxT = easy ? 0.6f : tc == TcMode.Off ? 1.5f : tc == TcMode.Low ? 1.2f : 1.0f;
            s.spinT = maxT * (0.4f + 0.6f * k); s.verdict = 1;
        }
        else if (revs < lo)
        {
            float k = Math.Max(0f, revs / lo);                   // 0 = idle
            s.bog = 0.35f + 0.5f * k; s.bogRate = easy ? 1.6f : tc == TcMode.High ? 1.2f : 1f; s.verdict = -1;
        }
        return s;
    }

    // t s after lights out, the pedal now -> the throttle for the physics (before the launch clutch); tcOff: let TC go now
    public static float Throttle(in State s, float t, float pedal, out bool tcOff)
    {
        tcOff = t < s.spinT;
        if (tcOff) return Math.Max(pedal, s.revs);
        if (s.bog < 1f) { float cap = s.bog + s.bogRate * Math.Max(0f, t - 0.35f); if (cap < 1f && pedal > cap) return cap; }
        return pedal;
    }

    // how long the launch can still change the throttle (s after lights out)
    public static float Length(in State s) => Math.Max(s.spinT, s.bog < 1f ? 0.35f + (1f - s.bog) / s.bogRate : 0f);
}
