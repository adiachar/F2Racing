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
// TC Off (Adi, Dec 6: "the car is trying to control the spin using steering", "I want the full control"): see RawSlides;
// in a slide both sides keep their lock and the countersteer side gets a fixed reserve, so the wheels stay where the
// thumb / tilt holds them ('hands' and 'catch' measure it). The Steering assist setting is off with TC Off as well.
// Pure C# (no UnityEngine) and no allocation: Tools/PhysicsCheck compiles this file ('steergrip', 'turnin' and 'hands' measure it).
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
    public static bool RawSlides = true;     // TC Off: no easing off in a slide (see Grip)
    public static double CsReserve = 2;      // TC Off: extra countersteer lock in a slide, x the peak-grip slip angle (see Grip)
    public static double YawDamp = 0.0075;
    const double DampV0 = 14;                  // m/s: no damping below (50 km/h), in full from twice that

    // How far the thumb has just turned in, one per player car (GameManager keeps it): the yaw damping acts while the
    // input grows (a turn-in, a catch) and fades out about half a second after the thumb stops, so a hit or a slide with
    // the thumb held gets the car's own, undamped response (Adi's real contact). null = damping always on.
    public sealed class Hands { public double slow = double.NaN, heldL = double.NaN, heldR = double.NaN, heldA, hold, cs, sPrev; public int side; }
    public static bool NoDampOff = false;    // TC Off: no turn-in yaw damping either (off: it is the hands easing on turn-in)
    public static double HeldRelease = 0.1;  // s
    public static double ThumbMoving = 0.5;  // input units per second: the thumb counts as moving (TC Off hold release)
    public static double HeldOver = 1.5;     // m/s^2 of sideways speed gained against the nose: the tail is stepping out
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
        bool raw = RawSlides && c.tc == TcMode.Off && h != null;
        if (raw)
        {
            // TC Off (Adi, Dec 6: "I want the full control if the traction control is off"): no help in a slide, the
            // wheels stay where the thumb / tilt holds them. Following the front axle's travel moved them by themselves:
            // the lock eased off as the tail stepped out (7 -> 2 deg with the thumb still), and a held countersteer grew
            // and shrank with the slide. So while the tail steps out (or the rears are past their peak) both sides keep the
            // angles they had just before, and the countersteer side gets a fixed reserve of CsReserve x the peak slip
            // angle on top (PhysicsCheck 'catch': as many catches as following the slide, 0 of 72 spun). The reserve is
            // only set while the thumb is not countersteering, so it never moves a wheel the thumb is holding. Once the car
            // settles the held angles are given back over HeldRelease, but only while the thumb moves (or is centred):
            // handing them back under a still thumb eased the wheel off by itself just as a slide ended (Rookie 100 km/h:
            // 4.6 -> 2.9 deg for 0.15 s; Adi: "pushing me straight after the small slide stops").
            if (double.IsNaN(h.heldL)) { h.heldL = left; h.heldR = right; h.heldA = aPk; h.sPrev = s; }
            bool sliding = car.useR > 1 || (vx * car.r - car.ay) * Math.Sign(car.r) > HeldOver;
            double moving = Math.Abs(s) < 0.02 || ThumbMoving <= 0 ? 1 : Math.Min(1, Math.Abs(s - h.sPrev) / (dt * ThumbMoving));
            h.sPrev = s;
            h.hold = sliding ? 1 : Math.Max(0, h.hold - moving * dt / HeldRelease);
            if (h.hold <= 0) { h.heldL = left; h.heldR = right; h.heldA = aPk; h.side = 0; h.cs = 0; }
            else
            {
                if (h.side == 0) h.side = car.r >= 0 ? 1 : -1;      // the side the car turns to, kept for this slide
                if (h.side > 0 ? s <= 0.02 : s >= -0.02) h.cs = 1;  // the thumb is not countersteering (+ s = right)
                double k = h.hold * h.hold * (3 - 2 * h.hold), resv = CsReserve * h.heldA * h.cs;
                left += (h.heldL + (h.side < 0 ? resv : 0) - left) * k;
                right += (h.heldR - (h.side > 0 ? resv : 0) - right) * k;
            }
        }
        double delta = s > 0 ? s * right : -s * left;
        if (YawDamp > 0 && vx > DampV0 && !(raw && (NoDampOff || (h.hold > 0 && car.useR > 1))))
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

    // Easy driving's thumb curve, before Grip (Adi, Dec 19: "in the easy mode the car is not turning, like the sensitivity
    // is very low"): the grip mapping spreads the whole thumb over the fronts' slip range, so a quarter thumb at 60 km/h
    // turned the car at 0.32 g against 0.83 g with the raw lock (half thumb 0.85 against 1.62 g). 1 - (1 - |s|)^2: a
    // quarter thumb is 44 %, half 75 %; full is still the fronts' peak grip, so no more overdriving (PhysicsCheck thumbg).
    public static double EasyCurve(double s)
    {
        double m = Math.Abs(s); if (m > 1) m = 1;
        double k = 1 - m; return Math.Sign(s) * (1 - k * k);
    }

    // Easy driving: how the steering assist's countersteer (cs, eased; + = against a slide to the left) joins the driver's
    // steering s. It may take away steering as before, but past straight ahead only for a real slide (Adi, Dec 22: "when I
    // turn right and leave the right arrow for just a second, it is making the car move to the opposite side"). A fast
    // corner alone gives 3-4 deg of slide, over the assist's 2.3 deg, so letting go left up to 25 % opposite input, and
    // EasyCurve doubles a small input: the car yawed the other way at up to 2x the turn's own rate (PhysicsCheck arrowlet).
    // beta: the slide angle (rad); r: the yaw rate; k: the assist's strength at this speed. A real slide = more than CsFrom,
    // or the car still turning into it faster than YawFrom with the wheel straight (a lift or the brakes: without that part
    // easydrive spun at Red Sun); as the yaw dies away the opposite input goes with it, so it never starts a turn back.
    public static double CsFrom = 0.09;                   // rad (5.2 deg); fields only so PhysicsCheck can try others
    public static double YawFrom = 0.20, YawGain = 2;     // rad/s; share per rad/s above it
    public static double EasyCounter(double s, double cs, double beta, double r, double k)
    {
        if (cs == 0) return s;
        double m = ((cs > 0 ? beta : -beta) - CsFrom) * 10; double y = ((cs > 0 ? -r : r) - YawFrom) * YawGain; if (y > m) m = y; m = (m < 0 ? 0 : m > 1 ? 1 : m) * k;
        double o;
        if (cs > 0) { o = s > 0 ? Math.Max(s - cs, -m) : s - Math.Min(cs, m); }
        else o = s < 0 ? Math.Min(s - cs, m) : s - Math.Max(cs, -m);
        return o < -1 ? -1 : o > 1 ? 1 : o;
    }

    // The arrow buttons' input, a step of dt from val towards target (0 = no arrow held). Turning in: turnIn per second.
    // Letting go: quick at first, then softer near the centre (Adi, Dec 26: "it feels like it is snapping back very fast ...
    // the turn speed is good"): full to centre in 0.21 s, half in 0.13 s; before, 0.12 and 0.06 s (8.5 per second).
    // Slower than this spins the car in easy driving: PhysicsCheck 'easydrive' ARROWS=1, 324 races of 12 players: 6 spun
    // (7 before), 26 with a steady 3 per second, more with a longer soft end. The other arrow pressed: through the centre
    // as fast as before.
    public static float ArrowRamp(float val, float target, float turnIn, float dt)
    {
        bool across = val * target < 0;
        if (target == 0 || across) { float back = (across ? 8.5f : 3 + 4 * Math.Abs(val)) * dt; return val > 0 ? Math.Max(0, val - back) : Math.Min(0, val + back); }
        return val < target ? Math.Min(target, val + turnIn * dt) : Math.Max(target, val - turnIn * dt);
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
