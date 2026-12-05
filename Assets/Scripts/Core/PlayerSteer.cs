// PlayerSteer.cs — Settings > Steering at speed > "Match grip": the player's steering, from the thumb (or the tilt) to
// the physics, scaled so that a FULL input puts the front tyres at their peak grip, at any speed (Adi, Dec 5: steering
// that matches grip, the first item of the car physics roadmap).
//
// Why: the front wheels turn up to 22 deg at every speed ("Off"), but the front tyres grip best at a slip angle of only
// ~6-9 deg (more with load), and at speed the car itself needs a degree or two on top. So at 250 km/h about the first
// 40 % of the thumb's travel turned the car and the rest only scrubbed the fronts (understeer) — a twitchy, narrow
// window on a touch screen. The old "Quick / Normal / Calm" curves cut the lock by speed alone, blind to downforce,
// fuel, tyre load and how the car is moving.
//
// How: each physics step, from the car's own state (only the yaw damping's turn-in level is kept, in the caller's Hands):
//   * thetaF = the direction the front axle is travelling, against the car's heading (body slip + yaw rate x CG-front);
//   * alphaPk = the front tyres' peak-grip slip angle at their load now (the same magic-formula shape as the physics:
//     CarConfig tireB / tireC / tireE / slipGrowth, load = fzF against the static front load);
//   * full right = the wheels at thetaF - alphaPk, full left = thetaF + alphaPk: the front tyres exactly at their peak
//     either way. Each side keeps at least half of alphaPk on its own side of straight ahead (a big slide never turns
//     "left" into wheels pointing right). In between, the wheel angle follows the input in a straight line.
//   * Countersteering is part of it for free: in a slide the front axle travels towards the outside, thetaF grows that
//     way, and full opposite input points the fronts along the slide plus alphaPk — the best catch the tyres can give.
//   * Below 3 m/s the plain full lock (pit box, parking, the grid), blended in by 6 m/s; reverse is untouched.
// The physics gets the result as its share of the full lock, so the car must run speedSens 0 (full lock at every speed;
// GameManager sets it with this mode). Only the input changes: FormulaCar is untouched, the AI never comes here, and the
// car's own steering rack speed (Steering speed / Return to centre) still acts after this.
// Yaw damping (Dec 6, car physics lane item 5): see YawDamp below; the wheels ease off while the car over-rotates.
// Pure C# (no UnityEngine) and no allocation: Tools/PhysicsCheck compiles this file ('steergrip' and 'turnin' measure it).
using System;
using FormulaSim;

public static class PlayerSteer
{
    public const double Margin = 1.0;          // full input = Margin x the peak-grip slip angle (PhysicsCheck 'steergrip')
    const double VRaw = 3, VGrip = 6;          // m/s: plain lock below VRaw, the grip mapping in full from VGrip
    const double G = 9.81;
    // Yaw damping, rad of wheel per m/s^2 at full input (PhysicsCheck 'turnin' sets it for its A/B; the game never does).
    // A fixed wheel damps the car's yaw by itself: as the nose swings in, the fronts lose slip angle and so force. Holding
    // the fronts at a share s of their peak slip (above) cancels s of that, so at 150-300 km/h a quick turn-in swung the
    // car to 1.2-2.9x the yaw rate it could hold, then it wobbled (Apex Premier, 30-100 % thumb in 0.1 s). This gives
    // it back, scaled by s like the loss: overshoot 0-28 % (Challenger / Rookie 0-40 %), steady grip unchanged; 0.012
    // starts to oscillate at 250-300 km/h on full input.
    public static double YawDamp = 0.0075;
    const double DampV0 = 14;                  // m/s: no damping below (50 km/h), in full from twice that

    // How far the thumb has just turned in, one per player car (GameManager keeps it): the yaw damping acts while the
    // input grows (a turn-in, a catch) and fades out about half a second after the thumb stops, so a hit or a slide with
    // the thumb held gets the car's own, undamped response (Adi's real contact). null = damping always on.
    public sealed class Hands { public double slow = double.NaN; }
    const double TurnTau = 0.5, TurnSpan = 0.05;  // s: how fast the "held" level follows the thumb; input above it for full damping

    // s: the driver's steering, -1..1 (+ = right, as CarInput); h, dt: the hands and the physics step. Returns the
    // steering for FormulaCar.Step.
    public static double Grip(FormulaCar car, double s, Hands h = null, double dt = 1.0 / 240)
    {
        if (car == null || double.IsNaN(s)) return s;
        double turn = 1;
        if (h != null)
        {
            double mag = Math.Abs(s);
            if (double.IsNaN(h.slow)) h.slow = mag;
            turn = (mag - h.slow) / TurnSpan; turn = turn < 0 ? 0 : turn > 1 ? 1 : turn;
            h.slow += (mag - h.slow) * Math.Min(1, dt / TurnTau);
        }
        var c = car.cfg;
        double vx = car.vx;
        if (car.reverse || vx < VRaw || c.maxLockDeg <= 0) return s;
        double fullLock = c.maxLockDeg * Math.PI / 180;
        double a = c.wheelbase * (1 - c.frontWeight);                              // CG to front axle (m)
        double thetaF = Math.Atan2(car.vy + a * car.r, Math.Max(Math.Abs(vx), 4));  // as FormulaCar's front slip angle, without the wheel angle
        double lr = car.fzF / (c.mass * G * c.frontWeight);                         // front load against the static load
        if (!(lr > 0.3)) lr = lr > 0 ? 0.3 : 1; else if (lr > 6) lr = 6;
        double aPk = Margin * PeakBa(c) / (c.tireB * Math.Pow(lr, -c.slipGrowth));
        double left = Math.Max(thetaF + aPk, 0.5 * aPk), right = Math.Min(thetaF - aPk, -0.5 * aPk); // wheel angles, + = left
        double delta = s > 0 ? s * right : -s * left;
        if (YawDamp > 0 && vx > DampV0)
        {
            // yaw damping (Dec 6): vx r - ay = how fast the car is gaining sideways speed against its nose (the tail
            // stepping out, or the nose swinging in faster than the tyres can carry the car round); the wheels ease off
            // by that much, as a driver's hands do while turning in (eased in from 50 to 100 km/h; none with the thumb
            // off: a straight wheel damps by itself)
            double w = Math.Min(1, (vx - DampV0) / DampV0);
            delta -= w * w * (3 - 2 * w) * turn * Math.Min(1, Math.Abs(s)) * YawDamp * (vx * car.r - car.ay);
        }
        double outS = -delta / fullLock;                                            // FormulaCar: delta = -steerIn x lock
        if (outS > 1) outS = 1; else if (outS < -1) outS = -1;
        if (vx < VGrip) { double w = (vx - VRaw) / (VGrip - VRaw); w = w * w * (3 - 2 * w); outS = s + (outS - s) * w; }
        return outS;
    }

    // where the magic formula peaks (B x alpha), for this tyre shape; the same search as FormulaCar.PeakBa, cached
    static double keyC = double.NaN, keyE = double.NaN, peak = 1;
    public static double PeakBa(CarConfig c)
    {
        if (c.tireC != keyC || c.tireE != keyE)
        {
            double best = 0, at = 1;
            for (double x = 0.05; x < 6; x += 0.002)
            {
                double f = Math.Sin(c.tireC * Math.Atan(x - c.tireE * (x - Math.Atan(x))));
                if (f > best) { best = f; at = x; }
            }
            keyC = c.tireC; keyE = c.tireE; peak = at;
        }
        return peak;
    }
}
