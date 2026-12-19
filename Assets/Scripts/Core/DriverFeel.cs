// DriverFeel.cs — the cues a driver gets from the car, taken from the physics state and nothing else:
//  * camera motion (cockpit, halo cam and chase): the head nods forward under braking and back under power,
//    is pushed and tilted to the outside by cornering force, shakes on kerbs / rough ground / when the floor hits
//    the road, buzzes finely at high speed, kicks a little on every gear change, and turns slightly into the corner.
//    The moment the brakes bite, the view lurches forward and eases back (the brake lunge, a setting; every view).
//    Everything force-driven runs through critically damped springs, so nothing snaps or oscillates.
//  * the driver's head as the outside cameras see it (DriverModel): nods, tilts and looks with the same forces
//  * the steering wheel in the cockpit, turned by the real front-wheel angle through a fixed steering ratio,
//    and the shift lights on it
//  * what the tyre / wind / plank sounds in EngineAudio need (slip angle against the angle of peak grip, locked
//    fronts, floor on the road, slipstream)
// It only reads the car; the physics is untouched. Nothing here allocates after start-up.
// GameManager calls Step + Cockpit from its camera block, Head where it poses the car's visuals and FeedAudio from its
// audio block.
using FormulaSim;
using UnityEngine;

public class DriverFeel
{
    // One knob for all camera motion: 0 = rigid camera, 1 = as tuned, 2 = double. A setting can write it later.
    public static float Intensity = 1f;
    // the front axle's slip against its peak (EngineAudio sets it; 1 = at the peak, 0 = off the road / locked / paused):
    // past the peak the scrubbing fronts judder the car (understeer), a light shake that grows with the slide
    public static float FrontSlide;
    const float RearSlideShake = 0.6f, SpinShake = 1f;                          // body judder level: rear axle sliding, car turned 7-35 deg across its path
    const float BodyJudderPitch = 0.18f, BodyJudderRoll = 0.3f;                 // deg at level 1
    const float FrontScrubShake = 0.35f, BodyAbsPitch = 0.06f;                  // understeer judder level; deg of nod pulse while the ABS works
    const float BodyCatchRoll = 1.2f, WCatch = 13f;                             // deg the body rocks over when a 6 m/s sideways slide grabs; its spring (rad/s)
    const float BodySpeedPitch = 0.05f, BodySpeedRoll = 0.07f;                  // deg at 324 km/h (cockpit / halo)
    public float bodyPitch, bodyRoll;                                           // deg: the car body's judder while it slides (0 otherwise)
    const float UndersteerShake = 0.35f;                                        // shake level at 1.5x the peak slip

    // ---- amplitudes (cockpit; the halo cam and the chase camera use a share of them, see Step) ----
    const float PitchPerG = 0.30f, PitchBrakeMax = 1.6f, PitchPowerMax = 0.6f; // deg per g: 5 g braking = 1.5 deg nose-down
    const float SurgePerG = 0.009f, SurgeFwdMax = 0.045f, SurgeBackMax = 0.015f; // m per g: head forward under braking
    const float SwayPerG = 0.004f, SwayMax = 0.02f;                             // m per g: head pushed to the outside
    const float RollPerG = 0.30f, RollMax = 1.5f;                               // deg per g: head tilted to the outside
    const float LookPerYaw = 4.6f, LookMax = 5f;                                // deg per rad/s of yaw rate: eyes into the corner
    const float ShakeY = 0.008f, ShakeX = 0.003f, ShakePitch = 0.22f, ShakeRoll = 0.15f; // at car.vib = 1 (m, m, deg, deg)
    const float BuzzY = 0.0005f, BuzzPitch = 0.015f, /* kept below ~1/3 px so distant objects don't shimmer */ BuzzFullSpeed = 90f;       // fine vibration at 324 km/h (m, deg); grows with speed squared
    const float ShiftKick = 9f, DownKick = 4f;                                  // deg/s given to the head on a gear change (about 0.17 / 0.08 deg nod)
    const float BottomShake = 0.5f;                                             // shake level while the floor is on the road
    // spring speeds (rad/s): about 3 Hz for the head, slower for the eyes, quick for the shake level
    const float WHead = 19f, WLook = 9f, WShake = 30f;

    // ---- brake lunge (Adi, Dec 5: "a sudden camera movement to the front when braking"). The head / camera springs above
    // follow the deceleration, so under braking the view eases forward and stays there; this adds the JOLT of the brakes
    // biting: each rise of the deceleration above what the brakes did a moment ago kicks a critically damped spring, so
    // the view lurches forward within ~0.15 s and eases back to the steady braking position by ~0.5 s, never swinging
    // past it. Only rises above the recent peak (an envelope that fades over ~0.5 s) kick, so the ABS / no-ABS lock
    // guard's pedal ripple, kerbs mid-braking and a second press while still slowing give nothing (PhysicsCheck lap
    // data, Monza: one clean lunge per braking zone). Size follows how hard the car stops: 1 = a full press at top speed
    // with the game's downforce (~3.6 g), about 0.5 into a slow corner, nothing for a lift or a gear change.
    public static bool SlideShakeOn = true;                                     // the shake while sliding / spinning (shot previews switch it for before / after)
    public static bool LungeOn = true;                                          // Settings > Camera > Braking jolt
    const float LungeTau = 0.03f, LungeEnvTau = 0.5f, LungeFullG = 3.6f, WLunge = 11f, LungeMax = 1.2f;
    // at lunge 1: the cockpit's eyes and the halo cam go forward (m), nod down (deg) and drop (m); the chase cameras nod
    // (deg) and move closer (GameManager). Dec 19 (Adi: "that realistic sudden camera movement to the front ... should be
    // there in halo and in cockpit view also"): the cockpit had 3 cm and the halo cam 1.2 cm, a nod alone that read as
    // the car's dive; now the head is thrown at the wheel and halo as the brakes bite (the cockpit, the halo bar and the
    // mirrors loom, as the car does in the chase view) and the halo cam dips with the chassis. DebugShots lunge= tries others.
    internal static float LungeSurge = 0.08f, LungeNod = 1.6f, LungeDrop = 0.012f, LungeHaloSurge = 0.06f, LungeHaloNod = 1.4f, LungeHaloDrop = 0.015f;
    const float LungeChaseNod = 0.6f, LungeFarNod = 0.45f;
    public const float LungeChaseIn = 0.5f, LungeFarIn = 0.75f;                 // m closer to the car at lunge 1
    public float lunge;                                                         // 0..LungeMax, already times Intensity
    float decelF, decelEnv;

    // ---- the driver's head (DriverModel), in every view (the cockpit view hides it): the neck is slower than the eye
    // spring above and the head is heavier, so it lags a little; a few degrees at 4-5 g
    const float HeadNodPerG = 1.3f, HeadNodBrakeMax = 6f, HeadNodPowerMax = 2.5f; // deg per g: forward under braking, back under power
    const float HeadTiltPerG = 1.5f, HeadTiltMax = 6f;                          // deg per g: pushed over to the outside of the corner
    const float HeadLookPerYaw = 9f, HeadLookMax = 8f;                         // deg per rad/s of yaw rate: looks into the corner
    const float WNeck = 10f;
    public float headPitch, headYaw, headRoll; // degrees for the head bone: nod down +, look right +, tilt left +
    Spring hNod, hTilt, hLook;

    // the real wheel: half a turn each way at full lock (360 degrees lock to lock)
    const float WheelLockDeg = 180f;

    // ---- result of Step, for the camera ----
    public Vector3 offset;          // metres, in the car's frame (x right, y up, z forward): add to the eye point
    public float pitch, yaw, roll;  // degrees: cam.transform.Rotate(pitch, yaw, roll, Space.Self) after aiming the camera

    // critically damped spring, stepped exactly (stable at any frame time)
    struct Spring
    {
        public float x, v;
        public void Step(float target, float w, float dt)
        {
            float d = x - target, e = Mathf.Exp(-w * dt), t = (v + w * d) * dt;
            v = (v - w * t) * e; x = target + (d + t) * e;
        }
    }
    Spring sPitch, sRoll, sYaw, sSway, sSurge, sShake, sLunge, sSlide, sAbs, sCatch; float vyEnv;
    float ph1, ph2, ph3, ph4;
    int lastGear = -1;
    CarModel bound; ShiftLights leds;

    public void Reset()
    {
        sPitch = sRoll = sYaw = sSway = sSurge = sShake = sLunge = sSlide = sAbs = sCatch = new Spring(); vyEnv = 0f; bodyPitch = bodyRoll = 0f;
        hNod = hTilt = hLook = new Spring(); headPitch = headYaw = headRoll = 0;
        offset = Vector3.zero; pitch = yaw = roll = 0; lastGear = -1;
        lunge = decelF = decelEnv = 0;
    }

    // view: 0 = chase cameras (rotation only, smaller; chaseFar = the far one), 1 = cockpit (driver's head), 2 = halo cam
    // (fixed to the car: little head movement, most of the shake). gLon / gLat: the game's smoothed accelerations, m/s^2
    // (+ = speeding up, + = towards the left). dt = 0 (paused) leaves everything as it was.
    public void Step(FormulaCar car, float gLon, float gLat, float speed, float dt, int view, bool chaseFar = false)
    {
        if (dt <= 0) return;
        if (dt > 0.05f) dt = 0.05f;
        if (float.IsNaN(gLon) || float.IsNaN(gLat) || float.IsNaN(speed)) return;
        float lonG = gLon / 9.81f, latG = gLat / 9.81f;
        float head = view == 1 ? 1f : view == 2 ? 0.4f : 0f;      // how much of the driver's head movement this camera shows
        float rot = view == 1 ? 1f : view == 2 ? 0.4f : 0.6f;     // roll / look-into-corner share
        float shk = view == 1 ? 1f : view == 2 ? 0.7f : 0.45f;    // shake share

        // ---- forces -> head ----
        float moving = Mathf.Clamp01(speed / 8f);
        sPitch.Step(Mathf.Clamp(-lonG * PitchPerG, -PitchPowerMax, PitchBrakeMax) * head, WHead, dt);
        sSurge.Step(Mathf.Clamp(-lonG * SurgePerG, -SurgeBackMax, SurgeFwdMax) * head, WHead, dt);
        sSway.Step(Mathf.Clamp(latG * SwayPerG, -SwayMax, SwayMax) * head, WHead, dt);
        sRoll.Step(Mathf.Clamp(-latG * RollPerG, -RollMax, RollMax) * rot, WHead, dt);
        float yawRate = (float)car.r; if (float.IsNaN(yawRate)) yawRate = 0;
        sYaw.Step(Mathf.Clamp(-yawRate * LookPerYaw, -LookMax, LookMax) * rot * moving, WLook, dt);

        // ---- brake lunge: the brakes bite (see the constants) ----
        float ax = (float)car.ax;
        float decel = car.brake > 0.05 && !car.reverse && !float.IsNaN(ax) ? Mathf.Max(0f, -ax * (1f / 9.81f)) : 0f;
        decelF += (decel - decelF) * (1f - Mathf.Exp(-dt * (1f / LungeTau)));
        if (decelF > decelEnv) { sLunge.v += (decelF - decelEnv) * (WLunge * 2.7182818f / LungeFullG); decelEnv = decelF; } // peak ~1 for a sudden 3.6 g
        else decelEnv += (decelF - decelEnv) * (1f - Mathf.Exp(-dt * (1f / LungeEnvTau)));
        sLunge.Step(0f, WLunge, dt);

        // ---- gear change: the drive cuts for a moment and the head nods ----
        int gear = car.reverse ? -1 : car.gear;
        if (lastGear > 0 && gear > 0 && gear != lastGear)
            sPitch.v += (gear > lastGear ? ShiftKick * Mathf.Clamp01((float)car.throttle) : DownKick) * (view == 0 ? 0.4f : view == 2 ? 0.6f : 1f);
        lastGear = gear;

        // ---- shake: kerbs and rough ground (car.vib), the floor on the road, and a fine buzz that grows with speed ----
        float vib = (float)car.vib; if (float.IsNaN(vib)) vib = 0;
        float shakeT = Mathf.Max(vib * Mathf.Min(1, speed / 20f), car.bottoming && speed > 15 ? BottomShake : 0);
        shakeT = Mathf.Max(shakeT, UndersteerShake * Mathf.Clamp01((FrontSlide - 1.03f) / 0.47f));
        // a sliding / spinning car (Adi, Dec 10: "it's the car vibration, the camera stays static"): the car BODY judders
        // (GameManager turns model.body by bodyPitch / bodyRoll after CarModel.Apply), the camera takes nothing from it.
        // From slip the physics already has: the rear axle past its grip, or the body turned across its direction of
        // travel; scaled by speed so a parked spin stays calm. Not from locked wheels (Adi: no shake in a lock-up).
        float slideT = 0f;
        if (SlideShakeOn && speed > 6f)
        {
            float beta = Mathf.Abs(Mathf.Atan2((float)car.vy, Mathf.Abs((float)car.vx)));              // body slip angle (rad)
            slideT = Mathf.Max(RearSlideShake * Mathf.Clamp01(((float)car.useR - 1.002f) / 0.02f),
                               SpinShake * Mathf.Clamp01((beta - 0.12f) / 0.5f)) * Mathf.Clamp01((speed - 6f) / 20f);
        }
        // understeer: the scrubbing fronts give a lighter, finer judder (FrontSlide: the front slip against its peak)
        if (SlideShakeOn && speed > 6f) slideT = Mathf.Max(slideT, FrontScrubShake * Mathf.Clamp01((FrontSlide - 1.03f) / 0.47f) * Mathf.Clamp01((speed - 6f) / 20f));
        sSlide.Step(slideT, WShake, dt);
        // the catch (Adi, Dec 10): a car sliding sideways slows, then in the last tenth of a second the tyres grab and it
        // stops dead (the physics spikes to ~2 g there). The body rocks over once, towards where it was sliding, and settles.
        // vyEnv remembers how fast it was sliding sideways a moment ago (fades over ~0.4 s); the kick comes when that
        // sideways speed has just gone
        if (dt > 0f)
        {
            float vy = (float)car.vy, avy = Mathf.Abs(vy);
            if (avy > Mathf.Abs(vyEnv)) vyEnv = vy; else vyEnv *= Mathf.Exp(-dt / 0.4f);
            if (SlideShakeOn && avy < 0.4f && Mathf.Abs(vyEnv) > 1.5f)
            {
                sCatch.v += Mathf.Sign(vyEnv) * Mathf.Clamp01(Mathf.Abs(vyEnv) / 6f) * (WCatch * 2.7182818f); // peak 1 for a 6 m/s slide
                vyEnv = 0f;
            }
        }
        sCatch.Step(0f, WCatch, dt);
        // ABS working: the brakes release and bite ~13 times a second, felt as a fine nodding pulse (not a lock-up shake)
        sAbs.Step(SlideShakeOn && car.absActive && speed > 8f ? 1f : 0f, WShake, dt);
        sShake.Step(shakeT, WShake, dt);
        float shake = sShake.x * shk, buzz = Mathf.Clamp01(speed / BuzzFullSpeed); buzz *= buzz * shk;
        // smooth pseudo-noise: a few sines at unrelated rates (no tables, no Perlin lookups)
        ph1 += dt * 13.1f; if (ph1 > 1) ph1 -= 1; ph2 += dt * 21.7f; if (ph2 > 1) ph2 -= 1;
        ph3 += dt * 17.3f; if (ph3 > 1) ph3 -= 1; ph4 += dt * 26.3f; if (ph4 > 1) ph4 -= 1;
        const float Tau = 6.2831853f;
        float nA = Mathf.Sin(ph1 * Tau) * 0.6f + Mathf.Sin(ph2 * Tau) * 0.4f;
        float nB = Mathf.Sin(ph3 * Tau) * 0.7f + Mathf.Sin(ph2 * Tau + 1.7f) * 0.3f;
        float nC = Mathf.Sin(ph4 * Tau) * 0.6f + Mathf.Sin(ph3 * Tau + 0.9f) * 0.4f;

        // a small slide is a quick fine judder (rear tyres skipping sideways, mostly roll); a big slide / spin is heavier
        // and slower (the tyres hopping across the road), so the slow sine takes over as the level rises
        float lv = Mathf.Clamp01(sSlide.x), heavy = Mathf.Sin(ph1 * Tau);
        bodyRoll = sSlide.x * BodyJudderRoll * Mathf.Lerp(nC, heavy, lv * 0.6f);
        bodyPitch = sSlide.x * BodyJudderPitch * nB + sAbs.x * BodyAbsPitch * heavy;
        bodyRoll += sCatch.x * BodyCatchRoll;
        float bk = Mathf.Clamp(Intensity, 0f, 2f); bodyPitch *= bk; bodyRoll *= bk; // kept minimal (Adi); the Camera shake setting scales it, 0 = none
        // very high speed, cockpit and halo views (Adi, Dec 10): the car itself buzzes in front of the driver, from
        // ~215 km/h, full at 324 (the chase views keep a still car)
        if (view != 0)
        {
            float hs = Mathf.Clamp01((speed - 60f) / 30f); hs *= hs * Mathf.Clamp(Intensity, 0f, 2f);
            bodyPitch += hs * BodySpeedPitch * nA; bodyRoll += hs * BodySpeedRoll * nB;
        }
        float k = Mathf.Max(0, Intensity);
        lunge = LungeOn ? Mathf.Clamp(sLunge.x, 0f, LungeMax) * k : 0f;
        float lSurge = view == 1 ? LungeSurge : view == 2 ? LungeHaloSurge : 0f, lNod = view == 1 ? LungeNod : view == 2 ? LungeHaloNod : chaseFar ? LungeFarNod : LungeChaseNod;
        float lDrop = view == 1 ? LungeDrop : view == 2 ? LungeHaloDrop : 0f;
        // the chase cameras take no position offset: they follow the car through their own smoothing (and come closer
        // with the lunge: GameManager reads `lunge`)
        float pos = view == 0 ? 0 : k;
        offset = new Vector3((sSway.x + shake * ShakeX * nB) * pos, (shake * ShakeY * nA + buzz * BuzzY * nC) * pos - lunge * lDrop, sSurge.x * pos + lunge * lSurge);
        pitch = (sPitch.x + shake * ShakePitch * nB + buzz * BuzzPitch * nA) * k + lunge * lNod;
        roll = (sRoll.x + shake * ShakeRoll * nC) * k;
        yaw = sYaw.x * k;
    }

    // The driver's head under the car's forces, for DriverModel (CarModel.PoseDriver). Runs in every view, replays and
    // the TV camera included; car = null (a replay: the car's state is not the one shown) eases the head back to centre.
    // gLon / gLat as in Step; dt = 0 (paused) holds it.
    public void Head(FormulaCar car, float gLon, float gLat, float dt)
    {
        if (dt <= 0) return;
        if (dt > 0.05f) dt = 0.05f;
        float lonG = 0, latG = 0, yawRate = 0;
        if (car != null && !float.IsNaN(gLon) && !float.IsNaN(gLat))
        {
            lonG = gLon / 9.81f; latG = gLat / 9.81f;
            yawRate = (float)car.r; if (float.IsNaN(yawRate)) yawRate = 0;
            float moving = Mathf.Clamp01((float)System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy) / 8f);
            yawRate *= moving;
        }
        hNod.Step(Mathf.Clamp(-lonG * HeadNodPerG, -HeadNodPowerMax, HeadNodBrakeMax), WNeck, dt);
        hTilt.Step(Mathf.Clamp(-latG * HeadTiltPerG, -HeadTiltMax, HeadTiltMax), WNeck, dt);
        hLook.Step(Mathf.Clamp(-yawRate * HeadLookPerYaw, -HeadLookMax, HeadLookMax), WNeck * 0.6f, dt);
        headPitch = hNod.x; headRoll = hTilt.x; headYaw = hLook.x;
    }

    // Steering wheel and shift lights of the player's car. The wheel shows the real front-wheel angle times a fixed
    // ratio (full lock = half a turn), so it always agrees with the front tyres seen over the nose, and at speed,
    // where the car uses only a few degrees of lock, the hands barely move, as in a real onboard.
    // delta: the front-wheel angle to show (rad); GameManager passes it drawn between the last two physics steps, like
    // the car itself; NaN = the car's latest step.
    public void Cockpit(CarModel model, FormulaCar car, float time, double delta = double.NaN)
    {
        if (model == null) return;
        if (model != bound)
        {
            bound = model; Reset();
            if (leds != null) leds.Dispose();
            leds = model.WheelRig != null ? null : ShiftLights.Attach(model.SteerWheel); // the built wheel lights its own LEDs (SteeringWheel.cs)
        }
        float lockDeg = Mathf.Max(1f, (float)car.cfg.maxLockDeg);
        float deg = (float)((double.IsNaN(delta) ? car.delta : delta) * 57.29578) * (WheelLockDeg / lockDeg);
        if (!float.IsNaN(deg)) model.SetSteerDeg(Mathf.Clamp(deg, -WheelLockDeg, WheelLockDeg));
        if (leds != null) leds.Set((float)car.rpm, (float)car.cfg.redline, time);
        if (model.WheelRig != null) model.WheelRig.Feed(car, time); // its display, shift LEDs and paddle flicks
    }

    // Grip, wind and floor cues for the sound. Slip angles are given as a share of the angle where the tyre
    // grips best (which grows with load, as in the physics), so 1 means "at the limit" on either axle.
    public static void FeedAudio(EngineAudio a, FormulaCar car, float speed)
    {
        var c = car.cfg;
        float peak0 = 1.7f / Mathf.Max(1f, (float)c.tireB);                  // rad at the static load (about 6.7 deg)
        float nF = Mathf.Max(1f, (float)(c.mass * 9.81 * c.frontWeight)), nR = Mathf.Max(1f, (float)(c.mass * 9.81 * (1 - c.frontWeight)));
        float grow = (float)c.slipGrowth;
        float pF = peak0 * Mathf.Pow(Mathf.Clamp((float)car.fzF / nF, 0.2f, 6f), grow), pR = peak0 * Mathf.Pow(Mathf.Clamp((float)car.fzR / nR, 0.2f, 6f), grow);
        bool moving = speed > 6;
        float sf = moving ? Mathf.Abs((float)car.alphaF) / pF : 0, sr = moving ? Mathf.Abs((float)car.alphaR) / pR : 0;
        a.slipF = float.IsNaN(sf) ? 0 : Mathf.Min(sf, 3f); a.slipR = float.IsNaN(sr) ? 0 : Mathf.Min(sr, 3f);
        // fronts: fully locked, or held on the edge of locking by the ABS (a lighter chirp)
        a.lockFront = car.brake > 0.05 ? (car.lockF ? 1f : car.absActive && car.brake > 0.2 ? 0.3f : 0f) : 0f;
        // floor on the road: the ride height has a 3 mm stop; the plank starts to touch a few mm above it
        float ride = double.IsNaN(car.rideF) || double.IsNaN(car.rideR) ? 1f : (float)System.Math.Min(car.rideF, car.rideR);
        a.scrape = car.bottoming ? 1f : Mathf.Clamp01((0.006f - ride) / 0.003f);
        a.tow = double.IsNaN(car.tow) ? 0f : (float)car.tow;
    }
}

// Shift lights across the top of the steering wheel: 15 LEDs (5 green, 5 red, 5 blue) that fill from 85 % of the
// rev limit and all flash blue at the shift point. One small mesh, one draw call; the colours are only written when
// the number of lit LEDs changes.
public class ShiftLights
{
    const int N = 15;
    const float From = 0.85f, Full = 0.965f, FlashAt = 0.972f, FlashHz = 12f; // shares of the rev limit (the gearbox shifts at 97.5 %)
    static readonly Color32 Off = new Color32(16, 16, 18, 255), Green = new Color32(40, 235, 70, 255), Red = new Color32(255, 45, 35, 255), Blue = new Color32(70, 120, 255, 255);
    static Material mat; static bool tried;
    Mesh mesh; readonly Color32[] cols = new Color32[N * 4]; int shown = -1;

    // wheel: the steering wheel part (its own frame: x right, y up, the driver looks at its -z side). null = no lights.
    public static ShiftLights Attach(Transform wheel)
    {
        if (wheel == null) return null;
        if (!tried) { tried = true; var sh = Resources.Load<Shader>("ShiftLed"); if (sh != null && sh.isSupported) mat = new Material(sh); }
        if (mat == null) return null;
        var s = new ShiftLights();
        var v = new Vector3[N * 4]; var idx = new int[N * 6];
        for (int i = 0; i < N; i++)
        {
            // a row 13 cm wide just under the wheel's top edge, a few mm proud of its face (the face curves away at the ends)
            float x = (i - (N - 1) * 0.5f) * 0.009f, y = 0.074f, z = -0.031f - 0.005f * Mathf.Clamp01((Mathf.Abs(x) - 0.045f) / 0.02f);
            const float hw = 0.0034f, hh = 0.0026f;
            v[i * 4] = new Vector3(x - hw, y - hh, z); v[i * 4 + 1] = new Vector3(x - hw, y + hh, z);
            v[i * 4 + 2] = new Vector3(x + hw, y + hh, z); v[i * 4 + 3] = new Vector3(x + hw, y - hh, z);
            idx[i * 6] = i * 4; idx[i * 6 + 1] = i * 4 + 1; idx[i * 6 + 2] = i * 4 + 2;
            idx[i * 6 + 3] = i * 4; idx[i * 6 + 4] = i * 4 + 2; idx[i * 6 + 5] = i * 4 + 3;
        }
        for (int i = 0; i < s.cols.Length; i++) s.cols[i] = Off;
        s.mesh = new Mesh { name = "ShiftLights" };
        s.mesh.MarkDynamic();
        s.mesh.vertices = v; s.mesh.colors32 = s.cols; s.mesh.triangles = idx; s.mesh.RecalculateBounds();
        var go = new GameObject("ShiftLights"); go.transform.SetParent(wheel, false);
        go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return s;
    }

    public void Dispose() { if (mesh != null) Object.Destroy(mesh); mesh = null; }

    public void Set(float rpm, float redline, float time)
    {
        if (mesh == null) return;
        float f = redline > 0 ? rpm / redline : 0;
        // state: 0..N LEDs lit, or the flash (N + 1 = all blue, N + 2 = all dark)
        int state = f >= FlashAt ? (((int)(time * FlashHz * 2) & 1) == 0 ? N + 1 : N + 2)
                  : Mathf.Clamp(Mathf.RoundToInt((f - From) / (Full - From) * N), 0, N);
        if (state == shown) return;
        shown = state;
        for (int i = 0; i < N; i++)
        {
            Color32 c = state == N + 1 ? Blue : state == N + 2 ? Off : i >= state ? Off : i < 5 ? Green : i < 10 ? Red : Blue;
            cols[i * 4] = c; cols[i * 4 + 1] = c; cols[i * 4 + 2] = c; cols[i * 4 + 3] = c;
        }
        mesh.colors32 = cols;
    }
}
