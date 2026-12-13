// GameManagerReplay.cs — every race recorded, start to flag, and played back after it (Adi, Dec 13: "remove the record
// race feature, and record every race by default instead. Record the complete race, not just the last 60 seconds ...
// After the race, show an option to watch the complete race recording ... If I don't open or download it, the recording
// should be deleted automatically").
//  * Recording: RaceTape (poses, not pictures: 12 bytes a car 20 times a second, nothing drawn or read back, nothing
//    allocated while racing). Always on in a race; the post-race film's slow motion of the flag draws from it too.
//  * "Watch race" on the results page: the whole race from the TV cameras, behind the car, the cockpit or the halo, with
//    a seek bar, 10 s back / on, pause and 1x / 2x / 4x.
//  * Its download button, "Save video" (Android 10+): the whole race filmed once, at normal speed, from the camera
//    picked, into the gallery (RaceRecorder.cs); then back to the replay, to save it again from another camera.
//  * Deleted (its memory freed) as soon as the results page is left (TapeKeep).
using UnityEngine;

public partial class GameManager
{
    readonly RaceTape tape = new RaceTape();
    const int RecHz = RaceTape.Hz;
    float replayT, replaySpeed = 1f; bool replaying, replayPaused;
    const int RecSteps = 12; // 240 Hz physics steps a pose: poses exactly 1/20 s of race time apart
    int recStep;
    static readonly float[] ReplaySpeeds = { 1f, 2f, 4f };
    static readonly string[] ReplaySpeedNames = { "1x", "2x", "4x" };
    int replaySpeedIdx;

    // a new race: the blocks for its expected length (laps at ~50 m/s, a margin) are made now, before the start
    void ClearRecording()
    {
        recStep = 0;
        float expect = raceLaps > 0 && track != null ? (float)(raceLaps * track.length / 50.0) * 1.15f + 60f : 600f;
        tape.Begin(rivals.Count + 1, expect);
    }

    // inside the physics loop, after every 240 Hz step (GameManager.Update): a pose every RecSteps steps, the cars' state
    // at that exact moment of the race. (Poses taken once a frame landed 33-67 ms apart as the frame times wobbled
    // while the replay plays them 50 ms apart: the cars sped up and slowed down, the "lag" in the replay video, Adi Dec 13.)
    void RecordStep()
    {
        if (++recStep < RecSteps) return;
        recStep = 0;
        if (!tape.Room()) return;
        // the steering wheel's display for the cockpit replay: rpm, gear, battery, ERS (as SteeringWheel.Feed reads them)
        float rpm = car.cfg.redline > 0 ? (float)(car.rpm / car.cfg.redline) : 0f;
        float soc = double.IsNaN(car.ersEnergy) || car.cfg.ersCapacity <= 0 ? 1f : Mathf.Clamp01((float)(car.ersEnergy / car.cfg.ersCapacity));
        float kw = double.IsNaN(car.ersKw) ? 0f : (float)car.ersKw;
        int ers = kw > 5f ? 1 : kw < -5f ? (car.throttle > 0.5 ? 3 : 2) : 0;
        tape.Me((float)car.x, (float)car.y, (float)car.heading, (float)car.delta, visF, visR, gLon, gLat, car.brake > 0.05, rpm, car.reverse ? -1 : car.gear, soc, kw, ers);
        for (int i = 0; i < rivals.Count && i + 1 < tape.Cars; i++)
        {
            // a rival stepped at 120 Hz far from the player can be a step old: carried forward to the same moment (as drawn)
            var c = rivals[i].car; double b = RivalBehind(i), ch = System.Math.Cos(c.heading), sh = System.Math.Sin(c.heading);
            tape.Car(i + 1, (float)(c.x + (c.vx * ch - c.vy * sh) * b), (float)(c.y + (c.vx * sh + c.vy * ch) * b), (float)(c.heading + c.r * b), (float)c.delta, rivalSpin[i], c.brake > 0.05);
        }
        tape.Next();
    }

    bool CanReplay => !tape.Empty && !playground;

    // each frame: the recording is deleted once the results page is left for any other page (Menu, the next round, a
    // new session): it was not watched to keep or saved. One test a frame while there is nothing to delete.
    void TapeKeep()
    {
        if (tape.Count == 0 || replaying || videoWait || ui == null || !ui.Showing || ui.page == MenuUI.Page.Results) return;
        tape.Release();
    }

    void StartReplay()
    {
        if (!CanReplay) return;
        replaying = true; replayT = 0; replayPaused = false; replaySpeedIdx = 0; replaySpeed = 1f;
        tvCarIdx = -1; tvCur = -1;
        ui.page = MenuUI.Page.None;
        // the rivals' detailed / light model is chosen by distance in ReplayStep, as in the live race (all 21 detailed was the replay lag)
        ReplayStep(0);
    }

    void StopReplay()
    {
        if (videoSaving) { videoSaving = false; RaceRecorder.End(); } // the video so far is finished and saved
        videoAsk = false; videoWait = false;
        replaying = false; ui.page = MenuUI.Page.Results; // the frozen race is drawn again from the cars' own state
    }

    void ReplaySeek(float t)
    {
        float t2 = Mathf.Clamp(t, 0f, Mathf.Max(0f, tape.Seconds - 0.05f));
        if (Mathf.Abs(t2 - replayT) > 2f) { tvCur = -1; tvCarIdx = -1; replayCut = true; } // a jump: the cameras start again from where the car is now
        replayT = t2;
    }

    void ReplayStep(float dt)
    {
        float total = tape.Seconds;
        if (!replayPaused) replayT += dt * replaySpeed;
        if (replayT >= total) { if (videoSaving) VideoEnd(); else StopReplay(); return; } // a video: back to the replay; watching: back to the results
        float f = Mathf.Max(0f, replayT) * RecHz; int i0 = (int)f;
        float a = f - i0;
        int n = tape.Count;
        int im = Mathf.Max(0, i0 - 1), i1 = Mathf.Min(n - 1, i0 + 1), i2 = Mathf.Min(n - 1, i0 + 2); // neighbours for the smooth curve
        replayI0 = i0; replayI1 = i1; replayA = a;
        float wr = (float)car.cfg.wheelRadius;
        // position and heading on Catmull-Rom curves through the 20 Hz poses (a straight line between them made the car's
        // speed step at every pose: the old replay "lag"); the wheel spin follows the distance driven (a wheel turns
        // several radians per pose at speed, so the recorded angle alone can not be blended)
        float Show(CarModel m, int carIdx) // returns the car's speed there (m/s)
        {
            tape.Read(carIdx, im, out var o); tape.Read(carIdx, i0, out var p); tape.Read(carIdx, i1, out var q); tape.Read(carIdx, i2, out var nx);
            float a2 = a * a, a3 = a2 * a;
            float cx = 0.5f * (2f * p.x + (q.x - o.x) * a + (2f * o.x - 5f * p.x + 4f * q.x - nx.x) * a2 + (3f * p.x - o.x - 3f * q.x + nx.x) * a3);
            float cy = 0.5f * (2f * p.y + (q.y - o.y) * a + (2f * o.y - 5f * p.y + 4f * q.y - nx.y) * a2 + (3f * p.y - o.y - 3f * q.y + nx.y) * a3);
            float hp = p.h, hq = hp + Turn(p.h, q.h), ho = hp - Turn(o.h, p.h), hn = hq + Turn(q.h, nx.h); // unwrapped round p
            float ch = 0.5f * (2f * hp + (hq - ho) * a + (2f * ho - 5f * hp + 4f * hq - hn) * a2 + (3f * hp - ho - 3f * hq + hn) * a3);
            float dx = q.x - p.x, dy = q.y - p.y, turn = Mathf.Sqrt(dx * dx + dy * dy) / wr;
            float sf = p.sf + turn * a + Turn(0f, q.sf - p.sf - turn) * a;
            float sr = p.sr + turn * a + Turn(0f, q.sr - p.sr - turn) * a;
            m.Apply(cx, cy, ch, p.d + (q.d - p.d) * a, sf, sr, p.lon + (q.lon - p.lon) * a, p.lat + (q.lat - p.lat) * a);
            m.SetBrake(p.brake);
            return Mathf.Sqrt(dx * dx + dy * dy) * RecHz;
        }
        float v0 = Show(model, 0);
        // near cars (as the live race: the zoomed TV lens counts distance as shorter by the zoom) use the detailed model,
        // the others the light one
        float zoom = Mathf.Clamp(cam.fieldOfView / 62f, 0.05f, 1f); Vector3 cp = cam.transform.position;
        if (rivalV.Length != rivals.Count) rivalV = new float[rivals.Count]; // (once a race)
        for (int i = 0; i < rivals.Count && i + 1 < tape.Cars; i++)
        {
            tape.Read(i + 1, i0, out var pr);
            float ddx = pr.x - cp.x, ddz = pr.y - cp.z;
            bool near = (ddx * ddx + ddz * ddz) * zoom * zoom < (rivalNear[i] ? 60f * 60f : 52f * 52f) || rivalFar[i] == null;
            if (near != rivalNear[i]) { rivalNear[i] = near; rivalModels[i].gameObject.SetActive(near); if (rivalFar[i] != null) rivalFar[i].gameObject.SetActive(!near); }
            rivalV[i] = Show(near ? rivalModels[i] : rivalFar[i], i + 1);
        }
        // as the race looked (Adi, Dec 13: the replay and its video in the game's own graphics): the cars' sun in the
        // shade of trees where the replayed car is, and the rain's spray behind the cars
        var cpos = model.transform.position;
        CarSunFrame(-1, cpos.x, cpos.z, Time.deltaTime);
        if (weatherFx != null)
        {
            float k = replayPaused ? 0f : 1f;
            weatherFx.Begin(gfxLevel, v0 * k);
            weatherFx.Spray(model.transform, v0 * k);
            for (int i = 0; i < rivals.Count && i + 1 < tape.Cars; i++) if (rivalNear[i]) weatherFx.Spray(rivalModels[i].transform, rivalV[i] * k);
            weatherFx.End();
        }
    }
    float[] rivalV = new float[0];
    static float Turn(float from, float to) => Mathf.Atan2(Mathf.Sin(to - from), Mathf.Cos(to - from)); // the shortest turn, radians

    // ---------------------------------------------------------------- the replay's screen: time, buttons, seek bar
    int replayGuiSec = -1, replayGuiTot = -1; string replayGuiTime = "";
    int seekId; bool seekHeld;

    void ReplayGui()
    {
        if (videoSaving) { VideoGui(); return; } // filming: a clean picture (a tap shows the way out for 3 s)
        var ev = Event.current;
        if (videoAsk && ev.type != EventType.Repaint && ev.type != EventType.Layout) { VideoAskCard(); if (ev.isMouse || ev.type == EventType.KeyDown) ev.Use(); return; } // the card over the replay takes the taps
        float total = tape.Seconds;
        // top left: REPLAY and the time; top right: the way out
        int sec = (int)replayT, tot = (int)total;
        if (sec != replayGuiSec || tot != replayGuiTot) { replayGuiSec = sec; replayGuiTot = tot; replayGuiTime = Clock(sec) + " / " + Clock(tot); } // (a new string once a second)
        var cap = new Rect(hudL, hudT, S(150), S(28));
        Panel(cap);
        bool dot = Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f;
        Disc(new Rect(cap.x + S(11), cap.center.y - S(3), S(6), S(6)), dot && !replayPaused ? HudAccent : new Color(0.4f, 0.05f, 0.03f));
        TF(new Rect(cap.x + S(23), cap.y, S(60), cap.height), "REPLAY", UiKit.Black, 9f, Color.white);
        TF(new Rect(cap.x, cap.y, cap.width - S(11), cap.height), replayGuiTime, UiKit.Semi, 8f, HudGrey, TextAnchor.MiddleRight);
        if (PillBtn(new Rect(hudR - S(112), hudT, S(112), S(28)), "END REPLAY", null, HudAccent)) { StopReplay(); return; }
        if (RaceRecorder.Supported && !videoWait && DownloadBtn(new Rect(hudR - S(112) - S(10) - S(28), hudT, S(28), S(28)))) { videoAsk = true; replayPaused = true; } // Save video (Android 10+)

        // bottom: -10 s, pause / play, +10 s, speed, then the seek bar across the rest
        float h = S(30), y = hudB - h, x = hudL;
        if (PillBtn(new Rect(x, y, S(52), h), "-10 s", null, HudGrey)) ReplaySeek(replayT - 10f);
        x += S(56);
        if (PillBtn(new Rect(x, y, S(64), h), replayPaused ? "PLAY" : "PAUSE", null, HudAccent, replayPaused)) replayPaused = !replayPaused;
        x += S(68);
        if (PillBtn(new Rect(x, y, S(52), h), "+10 s", null, HudGrey)) ReplaySeek(replayT + 10f);
        x += S(56);
        if (PillBtn(new Rect(x, y, S(44), h), ReplaySpeedNames[replaySpeedIdx], null, HudCyan))
        { replaySpeedIdx = (replaySpeedIdx + 1) % ReplaySpeeds.Length; replaySpeed = ReplaySpeeds[replaySpeedIdx]; }
        x += S(48);
        if (PillBtn(new Rect(x, y, S(76), h), ReplayCamNames[replayCam], null, HudCyan)) { replayCam = (replayCam + 1) % ReplayCamNames.Length; replayCut = true; tvCur = -1; tvCarIdx = -1; }
        x += S(84);
        var bar = new Rect(x, y, Mathf.Max(S(40), hudR - x), h);
        Panel(bar);
        var rail = new Rect(bar.x + S(14), bar.center.y - S(2), bar.width - S(28), S(4));
        float frac = total > 0f ? Mathf.Clamp01(replayT / total) : 0f;
        UiKit.Bar(rail, new Color(1f, 1f, 1f, 0.22f));
        UiKit.Bar(new Rect(rail.x, rail.y, Mathf.Max(rail.height, rail.width * frac), rail.height), HudAccent);
        float kx = rail.x + rail.width * frac, kr = seekHeld ? S(8) : S(6);
        Disc(new Rect(kx - kr, rail.center.y - kr, kr * 2f, kr * 2f), Color.white);
        // a finger on the bar seeks while it is held (the TV camera follows the jump)
        seekId = GUIUtility.GetControlID(FocusType.Passive, bar);
        var e = Event.current;
        switch (e.GetTypeForControl(seekId))
        {
            case EventType.MouseDown:
                if (bar.Contains(e.mousePosition)) { GUIUtility.hotControl = seekId; seekHeld = true; ReplaySeek(SeekAt(rail, e.mousePosition.x, total)); e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == seekId) { ReplaySeek(SeekAt(rail, e.mousePosition.x, total)); e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == seekId) { GUIUtility.hotControl = 0; seekHeld = false; e.Use(); }
                break;
        }
        if (videoAsk && ev.type == EventType.Repaint) VideoAskCard(); // drawn over the controls
    }
    static float SeekAt(Rect rail, float px, float total) => Mathf.Clamp01((px - rail.x) / Mathf.Max(1f, rail.width)) * total;
    static string Clock(int s) { int m = s / 60; s -= m * 60; return m + (s < 10 ? ":0" : ":") + s; }

    // ---------------------------------------------------------------- the replay's cameras
    static readonly string[] ReplayCamNames = { "TV", "CHASE", "COCKPIT", "HALO" };
    int replayCam;                  // 0 the TV cameras, 1 behind the car, 2 the driver's eyes, 3 above the driver's head (the live views' framing)
    int replayI0, replayI1; float replayA; bool replayCut = true; Vector3 replayChaseDir;

    // LateUpdate while the replay plays
    void ReplayCamera(Transform tr)
    {
        if (replayCam == 0 || tr == null)
        {
            TvCamera(tr, Time.deltaTime);
            CockpitBits(false); // seen from outside: helmet and halo shown, cockpit floor hidden, as in chase
            cam.nearClipPlane = ChaseNear; replayCut = false;
            return;
        }
        float aspect = Mathf.Max(0.5f, cam.aspect), fov;
        if (replayCam == 1)
        {
            // as the live chase view: tied to the car, only the direction it looks from is smoothed (~0.11 s)
            Vector3 fwd = tr.forward;
            if (replayCut || replayChaseDir.sqrMagnitude < 0.5f) replayChaseDir = fwd;
            float k = 1f - Mathf.Exp(-Time.deltaTime * Mathf.Max(1f, replaySpeed) / 0.11f);
            replayChaseDir = Vector3.Slerp(replayChaseDir, fwd, k).normalized;
            Vector3 up = tr.up, b = tr.position;
            cam.transform.position = b + up * 2f - replayChaseDir * 6.2f;
            cam.transform.LookAt(b + up * 0.7f + replayChaseDir * 6f);
            fov = fovChase;
            if (aspect > 16f / 9f) fov = 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (16f / 9f) / aspect);
            cam.fieldOfView = fov;
            CockpitBits(false); cam.nearClipPlane = ChaseNear;
        }
        else
        {
            // the driver's eyes or the halo cam, as the live views (seat and "helmet in view" settings), without the head's motion
            bool halo = replayCam == 3;
            float seatY = seatUpCm * 0.01f, seatZ = seatFwdCm * 0.01f, hb = haloBackPct * 0.01f;
            Vector3 eye = halo ? new Vector3(0, 1.02f + 0.18f * hb, 0.12f - 0.14f * hb) : new Vector3(0, 0.76f + seatY, 0.30f + seatZ);
            float lookY = halo ? eye.y - 30f * Mathf.Tan((0.9f + 14.1f * hb) * Mathf.Deg2Rad) : 0.76f + seatY;
            cam.transform.position = tr.TransformPoint(eye);
            cam.transform.LookAt(tr.TransformPoint(new Vector3(0, lookY, 30)), tr.up);
            cam.fieldOfView = halo ? fovCockpit + 11 + 6f * hb : fovCockpit;
            CockpitBits(!halo);
            cam.nearClipPlane = halo ? HaloNear : CockpitNear();
            ReplayDash();
        }
        replayCut = false;
    }

    // the steering wheel in the cockpit / halo replay: turned as recorded, its display showing that moment
    void ReplayDash()
    {
        if (model == null || car == null || tape.Empty) return;
        tape.Read(0, replayI0, out var p); tape.Read(0, replayI1, out var q);
        float d = p.d + (q.d - p.d) * replayA;
        float lockDeg = Mathf.Max(1f, (float)car.cfg.maxLockDeg);
        model.SetSteerDeg(Mathf.Clamp(d * Mathf.Rad2Deg * (180f / lockDeg), -180f, 180f)); // (DriverFeel.Cockpit's ratio: 180 deg at full lock)
        if (model.WheelRig == null) return;
        tape.ReadDash(replayI0, out var dash);
        float dx = q.x - p.x, dy = q.y - p.y, speed = replayI1 > replayI0 ? Mathf.Sqrt(dx * dx + dy * dy) * RecHz : 0f;
        model.WheelRig.Feed(dash.rpm, dash.gear, speed, dash.soc, dash.ers, dash.kw, Time.time);
    }

    // ---------------------------------------------------------------- "Save video": the replay filmed once (RaceRecorder.cs)
    // The download button on the Watch race screen (Adi, Dec 13: "a small download button near the video"): the whole race
    // from the camera picked there, filmed once from the start at normal speed (it takes as long as the race), then back
    // to the replay where it was, paused: another camera, another download, as often as wanted.
    bool videoAsk, videoWait, videoSaving; int videoCam, videoBackCam, videoAskFor = -1; float videoTapT = -100f, videoBackT;
    string videoAskSub = "";
    static readonly string[] VideoCamWords = { "TV cameras", "chase camera", "cockpit camera", "halo camera" };

    // each frame: Android's OK, then the film from the start with the file open; Android stopping it (the status bar
    // chip, the screen locked) ends it, what was filmed is kept. Idle: one test.
    void VideoTick()
    {
        if (!videoWait && !videoSaving) return;
        if (!replaying) { videoWait = false; if (videoSaving) { videoSaving = false; RaceRecorder.End(); } return; }
        if (videoWait)
        {
            int s = RaceRecorder.ArmState();
            if (s == 0) return;
            videoWait = false;
            if (s < 0) return; // refused or not possible (RaceRecorder's note says so); the replay stays paused where it was
            videoBackT = replayT; videoBackCam = replayCam;
            replayT = 0; replayPaused = false; replaySpeedIdx = 0; replaySpeed = 1f;
            replayCam = videoCam; replayCut = true; tvCur = -1; tvCarIdx = -1;
            videoSaving = RaceRecorder.Begin();
            if (!videoSaving) VideoBack();
            return;
        }
        if (!RaceRecorder.Recording) { videoSaving = false; VideoBack(); } // Android stopped it: what was filmed is kept
    }

    void StartVideo()
    {
        videoAsk = false;
        if (!CanReplay || !RaceRecorder.Supported) return;
        videoCam = replayCam; replayPaused = true;
        RaceRecorder.Arm(true); videoWait = true;
    }

    // the film ends (the race's end, or STOP VIDEO): the file goes to the gallery, the replay returns where it was
    void VideoEnd() { if (videoSaving) { videoSaving = false; RaceRecorder.End(); } VideoBack(); }
    void VideoBack()
    {
        replayT = Mathf.Clamp(videoBackT, 0f, Mathf.Max(0f, tape.Seconds - 0.05f)); replayCam = videoBackCam; replayPaused = true;
        replayCut = true; tvCur = -1; tvCarIdx = -1;
    }

    // filming: nothing on screen; a tap shows STOP VIDEO for 3 s (the file keeps what was filmed)
    void VideoGui()
    {
        var e = Event.current; float now = Time.unscaledTime;
        bool show = now - videoTapT < 3f;
        var stop = new Rect(Screen.width * 0.5f - S(70), hudT, S(140), S(30));
        if (show && PillBtn(stop, "STOP VIDEO", null, HudAccent, true)) { VideoEnd(); return; }
        if (e.type == EventType.MouseDown) videoTapT = now;
    }

    // the small download button: a glass disc with an arrow into a tray
    bool DownloadBtn(Rect r)
    {
        bool c = PillBtn(r, null, null, HudCyan);
        if (Event.current.type == EventType.Repaint)
        {
            float s = r.height, cx = r.center.x, t = Mathf.Max(1.5f, s * 0.075f);
            var col = new Color(1f, 1f, 1f, 0.95f);
            UiKit.Rect(new Rect(cx - t * 0.5f, r.y + s * 0.24f, t, s * 0.36f), col, 99f);                      // the stem
            UiKit.Icon(new Rect(cx - s * 0.2f, r.y + s * 0.36f, s * 0.4f, s * 0.36f), UiKit.IconDown, col);  // the head
            UiKit.Rect(new Rect(cx - s * 0.21f, r.y + s * 0.72f, s * 0.42f, t), col, 99f);                      // the tray
        }
        return c;
    }

    // "save the whole race from this camera?" over the paused replay
    void VideoAskCard()
    {
        bool paint = Event.current.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        if (paint) UiKit.Rect(new Rect(0, 0, sw, sh), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(sw - S(40), S(330)), h = S(128);
        var r = new Rect(Mathf.Round((sw - w) * 0.5f), Mathf.Round((sh - h) * 0.5f), w, h);
        if (paint) { UiKit.Shadow(r, 12f, 10f, 0.4f); UiKit.Rect(r, new Color(0.075f, 0.08f, 0.095f, 0.97f), 12f); UiKit.Outline(r, new Color(1f, 1f, 1f, 0.1f), 12f, 0.7f); } // solid: the race behind must not show through
        if (videoAskFor != replayCam) { videoAskFor = replayCam; videoAskSub = "The whole race from the " + VideoCamWords[replayCam] + ", into your gallery. It plays once from the start, as long as the race (" + Clock((int)tape.Seconds) + ")."; } // (built when the camera changes)
        TF(new Rect(r.x + S(16), r.y + S(10), w - S(32), S(22)), "SAVE VIDEO", UiKit.Black, 10f, Color.white);
        UiKit.Text(new Rect(r.x + S(16), r.y + S(34), w - S(32), S(44)), videoAskSub, UiKit.Semi, 7.5f, HudGrey, TextAnchor.UpperLeft, true);
        float bh = S(30), by = r.yMax - bh - S(12), bw = (w - S(32) - S(10)) * 0.5f;
        if (PillBtn(new Rect(r.x + S(16), by, bw, bh), "CANCEL", null, HudGrey)) { videoAsk = false; return; }
        if (PillBtn(new Rect(r.x + S(16) + bw + S(10), by, bw, bh), "SAVE", null, HudAccent, true)) StartVideo();
    }

    // ---------------------------------------------------------------- shot mode (DebugShots.cs: replay=t,..., rec=1|2)
    // a made-up recording for previews: every car along the racing line at 85 % of its speed, the player from lap
    // distance s0, the rivals in the shots' loose train around it; secs long. Shot mode only (it allocates)
    internal void ShotTape(double s0, float secs)
    {
        if (track == null || line == null || car == null) return;
        int cars = rivals.Count + 1, N = line.N, n = (int)(secs * RecHz);
        tape.Begin(cars, secs);
        var dist = new double[cars]; var lat = new double[cars]; var hPrev = new float[cars]; var vPrev = new double[cars]; var spin = new float[cars];
        dist[0] = s0;
        for (int k = 0; k < rivals.Count; k++) { ShotRivalSlot(k, out double ahead, out double dl); dist[k + 1] = s0 + ahead; lat[k + 1] = dl; }
        double dt = 1.0 / RecHz, hw = track.width / 2 - 1.2;
        float wr = (float)car.cfg.wheelRadius;
        for (int i = 0; i < n && tape.Room(); i++)
        {
            for (int c = 0; c < cars; c++)
            {
                int j = ((int)System.Math.Floor(dist[c] / track.ds) % N + N) % N, a = (j + N - 1) % N, b = (j + 1) % N;
                double v = 0.85 * line.speed[j], off = System.Math.Max(-hw, System.Math.Min(hw, line.off[j] + lat[c]));
                var p = track.pts[j];
                float x = (float)(p.x + p.nx * off), y = (float)(p.y + p.ny * off);
                float h = (float)System.Math.Atan2(line.y[b] - line.y[a], line.x[b] - line.x[a]);
                float turn = i > 0 ? Turn(hPrev[c], h) : 0f, d = Mathf.Atan(3.6f * turn / Mathf.Max(0.1f, (float)(v * dt)));
                bool brake = i > 0 && v < vPrev[c] - 0.05;
                spin[c] = Mathf.Repeat(spin[c] + (float)(v * dt) / wr, 2f * Mathf.PI);
                if (c == 0)
                {
                    int gear = Mathf.Clamp(1 + (int)(v / 11.0), 1, 8);
                    float rpm = 0.55f + 0.4f * Mathf.Repeat((float)(v / 11.0), 1f);
                    tape.Me(x, y, h, d, spin[c], spin[c], brake ? -30f : 3f, Mathf.Clamp(turn * (float)(v * RecHz), -40f, 40f), brake, rpm, gear, 0.7f, brake ? -60f : 80f, brake ? 2 : 1);
                }
                else tape.Car(c, x, y, h, d, spin[c], brake);
                hPrev[c] = h; vPrev[c] = v; dist[c] += v * dt;
            }
            tape.Next();
        }
    }

    // replay=t: the replay paused t s into the (made-up) recording, from camera camIdx (0 TV, 1 chase, 2 cockpit, 3 halo);
    // ask: the Save video card up (rec=2)
    internal void ShotReplay(float t, int camIdx, double s0, bool ask)
    {
        if (tape.Count < 2) ShotTape(s0, Mathf.Max(1500f, t + 60f)); // (a 25 min race on the clock)
        if (!replaying) StartReplay();
        replayCam = Mathf.Clamp(camIdx, 0, ReplayCamNames.Length - 1);
        ReplaySeek(t); replayPaused = true; replayCut = true; tvCur = -1; tvCarIdx = -1;
        videoAsk = ask;
        ReplayStep(0);
    }

    // rec=1 on the results page (post= past the reveal): a recording to watch (the Watch race button)
    internal void ShotVideoPrep()
    {
        if (ui == null || ui.page != MenuUI.Page.Results) return;
        if (tape.Count < 2) ShotTape(0, 1500f);
    }
}
