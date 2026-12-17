// GameManagerReplay.cs — every race recorded, start to flag, and played back after it (Adi, Dec 13: "remove the record
// race feature, and record every race by default instead. Record the complete race, not just the last 60 seconds ...
// After the race, show an option to watch the complete race recording ... If I don't open or download it, the recording
// should be deleted automatically").
//  * Recording: RaceTape (poses, not pictures: 12 bytes a car 20 times a second, nothing drawn or read back, nothing
//    allocated while racing). Always on in a race; the post-race film's slow motion of the flag draws from it too.
//  * "Watch race" on the results page: the whole race from the TV cameras, behind the car, the cockpit or the halo, with
//    a seek bar, 10 s back / on, pause and 1x / 2x / 4x.
//  * Its download button (Android 10+): the whole race from the camera picked saved as a video into the gallery, the
//    HUD on it or not, drawn off-screen frame by frame as fast as the phone can, nothing filmed or watched (Dec 17;
//    VideoExport.cs, ReplayHud.cs); then back to the replay, to save it again from another camera.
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
        // every car's race progress, 5 times a second: the saved video's tower and lap (ReplayHud.cs)
        if (tape.ProgDue) for (int e = 0; e < rivals.Count + 1 && e < tape.Cars; e++) tape.Prog(e, (float)LiveProg(e));
        tape.Next();
    }

    bool CanReplay => !tape.Empty && !playground;

    // each frame: the recording is deleted once the results page is left for any other page (Menu, the next round, a
    // new session): it was not watched to keep or saved. One test a frame while there is nothing to delete.
    void TapeKeep()
    {
        if (tape.Count == 0 || replaying || exporting || ui == null || !ui.Showing || ui.page == MenuUI.Page.Results) return;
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
        if (exporting) ExportStop(false, null); // (a video being saved is dropped)
        videoAsk = false;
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
        if (!replayPaused && !exporting) replayT += dt * replaySpeed; // (a video being saved: ExportTick sets the time, frame by frame)
        if (replayT >= total && !exporting) { StopReplay(); return; } // the end: back to the results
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
        float v0 = Show(model, 0); replayV0 = v0;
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
    float replayV0; // the replayed car's speed (m/s): the saved video's HUD
    static float Turn(float from, float to) => Mathf.Atan2(Mathf.Sin(to - from), Mathf.Cos(to - from)); // the shortest turn, radians

    // ---------------------------------------------------------------- the replay's screen: time, buttons, seek bar
    int replayGuiSec = -1, replayGuiTot = -1; string replayGuiTime = "";
    int seekId; bool seekHeld;

    void ReplayGui()
    {
        if (exporting) { ExportGui(); return; } // saving a video: its picture and the progress card, nothing else
        if (shotExpPic != null) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), shotExpPic, ScaleMode.StretchToFill, false); return; } // (shots exp=3)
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
        if (VideoExport.Supported && DownloadBtn(new Rect(hudR - S(112) - S(10) - S(28), hudT, S(28), S(28)))) { videoAsk = true; replayPaused = true; } // Download (Android 10+)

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

    // ---------------------------------------------------------------- Download: the replay saved as a video (VideoExport.cs)
    // The download button on the Watch race screen (Adi, Dec 13: "a small download button near the video"; Dec 17: "exports
    // that replay as a video straight away, instead of having to play it back and record it again", the HUD on or off):
    // the whole race from the camera picked there, drawn off-screen one exact 1/30 s of the race per frame, as fast as
    // the phone draws (not in real time, nothing to watch: the screen shows the picture being saved and how far it is),
    // into the gallery. Then back to the replay where it was, paused: another camera, another download, as often as wanted.
    bool videoAsk; int videoAskFor = -1; string videoAskSub = "";
    static readonly string[] VideoCamWords = { "TV cameras", "chase camera", "cockpit camera", "halo camera" };
    bool exporting, expDrawn; int expPhase, expFrame, expFrame0, expFrames, expBackCam, expFpsWas, expPct = -1, expLeftSec = -2;
    float expBackT, expRate, expRateT; int expRateN; string expPctText = "", expLeftText = "";
    const int ExpCalib = 1, ExpRun = 2, ExpFinish = 3;
    Texture2D shotExpPic; // DebugShots exp=3: the last saved frame decoded back from its bytes

    // SAVE on the card (from: shots only, a start later in the race)
    void ExportStart(float from = 0f)
    {
        videoAsk = false;
        if (!CanReplay || exporting || !VideoExport.Supported) return;
        if (!VideoExport.Begin(cam, ReplayCamNames[replayCam]))
        {
            RaceRecorder.Notice(VideoExport.Error ?? "The video could not start on this phone");
            VideoExport.Release();
            return;
        }
        exporting = true; expPhase = ExpCalib; expDrawn = false;
        expBackT = replayT; expBackCam = replayCam;
        expFrames = Mathf.FloorToInt(tape.Seconds * VideoExport.Fps) + 1;
        expFrame0 = Mathf.Clamp(Mathf.RoundToInt(from * VideoExport.Fps), 0, Mathf.Max(0, expFrames - 1)); expFrame = expFrame0;
        expRate = 0f; expRateN = 0; expRateT = Time.realtimeSinceStartup; expPct = -1; expLeftSec = -2;
        replayPaused = false; replaySpeedIdx = 0; replaySpeed = 1f; replayCut = true; tvCur = -1; tvCarIdx = -1;
        replayT = expFrame / (float)VideoExport.Fps;
        Time.captureDeltaTime = 1f / VideoExport.Fps; // the game's clock moves one video frame a frame, however long it takes to draw
        expFpsWas = Application.targetFrameRate; Application.targetFrameRate = 120; // as fast as the screen lets it present
    }

    // each frame (GameManager.Update, before ReplayStep): the test picture is read; then the frame drawn last goes to the
    // encoder and the replay moves on exactly one video frame; after the last, the file is closed. Idle: one test.
    void ExportTick()
    {
        if (!exporting) return;
        if (!replaying) { ExportStop(false, null); return; }
        VideoExport.Pump();
        if (VideoExport.Failed) { ExportStop(false, VideoExport.Error); return; }
        if (expPhase == ExpCalib)
        {
            if (!expDrawn) return; // (OnGUI draws the test picture's GUI box first)
            if (!VideoExport.Calibrate()) { ExportStop(false, VideoExport.Error); return; }
            expPhase = ExpRun; expDrawn = false;
        }
        else if (expPhase == ExpRun)
        {
            if (!expDrawn) return;
            VideoExport.Submit(expFrame - expFrame0); // (waits for the GPU when 4 frames are already on their way)
            expFrame++; expDrawn = false; ExportRate();
            if (expFrame >= expFrames)
            {
                VideoExport.Flush();
                if (VideoExport.Failed) { ExportStop(false, VideoExport.Error); return; }
                VideoExport.Finish(); expPhase = ExpFinish;
                return;
            }
        }
        else if (expPhase == ExpFinish)
        {
            int s = VideoExport.State();
            if (s != 0) ExportStop(s > 0, s > 0 ? "Race video saved to Gallery" : "The video could not be saved");
            return;
        }
        replayT = expFrame / (float)VideoExport.Fps;
    }

    // frames saved a second (real time), smoothed: the card's "time left"
    void ExportRate()
    {
        expRateN++;
        float now = Time.realtimeSinceStartup, span = now - expRateT;
        if (span < 1f) return;
        float r = expRateN / span;
        expRate = expRate <= 0f ? r : expRate + (r - expRate) * 0.35f;
        expRateN = 0; expRateT = now;
    }

    // the end (saved, failed, or CANCEL): the camera draws to the screen again, the replay is back where it was, paused
    void ExportStop(bool saved, string note)
    {
        if (!exporting) return;
        exporting = false;
        if (!saved && expPhase != ExpFinish) VideoExport.Cancel(); // (the half-made file is removed)
        expPhase = 0;
        VideoExport.Release();
        Time.captureDeltaTime = 0f;
        Application.targetFrameRate = expFpsWas > 0 ? expFpsWas : fpsLock;
        replayT = Mathf.Clamp(expBackT, 0f, Mathf.Max(0f, tape.Seconds - 0.05f)); replayCam = expBackCam; replayPaused = true;
        replayCut = true; tvCur = -1; tvCarIdx = -1;
        if (note != null) RaceRecorder.Notice(note);
    }

    // while it saves: the picture being saved fills the screen (with its HUD when chosen) and a small card shows how far
    // it is, with CANCEL. Only Repaint draws into the video's picture: the HUD once a video frame.
    void ExportGui()
    {
        var e = Event.current; bool paint = e.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        if (paint)
        {
            if (expPhase == ExpCalib && !expDrawn) expDrawn = VideoExport.CalibGui();
            else if (expPhase == ExpRun && !expDrawn)
            {
                if (videoHud && VideoExport.HudOk) { VideoExport.HudBegin(); ReplayHudDraw(); VideoExport.HudEnd(); }
                expDrawn = true;
            }
            var pic = VideoExport.Picture;
            if (pic != null) GUI.DrawTexture(new Rect(0f, 0f, sw, sh), pic, ScaleMode.StretchToFill, false);
            else UiKit.Rect(new Rect(0f, 0f, sw, sh), Color.black); // (the test picture is not shown)
        }
        // the card: bottom middle
        bool finishing = expPhase == ExpFinish;
        float w = Mathf.Min(sw - S(40), S(330)), h = S(62);
        var r = new Rect(Mathf.Round((sw - w) * 0.5f), Mathf.Round(hudB - h), w, h);
        if (paint) { UiKit.Shadow(r, 12f, 10f, 0.4f); UiKit.Rect(r, new Color(0.075f, 0.08f, 0.095f, 0.94f), 12f); UiKit.Outline(r, new Color(1f, 1f, 1f, 0.1f), 12f, 0.7f); }
        float bw = S(86), bh = S(30), cx = r.x + S(16), cw = w - S(32) - bw - S(12);
        int done = Mathf.Max(0, expFrame - expFrame0), all = Mathf.Max(1, expFrames - expFrame0);
        int pct = finishing ? 100 : Mathf.Clamp(done * 100 / all, 0, 99);
        if (pct != expPct) { expPct = pct; expPctText = pct + "%"; }
        int left = finishing || expRate <= 0f ? -1 : Mathf.CeilToInt((all - done) / expRate);
        if (left != expLeftSec) { expLeftSec = left; expLeftText = finishing ? "Finishing the file" : left < 0 ? "Starting" : "About " + Clock(left) + " left · " + VideoCamWords[replayCam] + (videoHud && VideoExport.HudOk ? ", HUD on" : ""); } // (a new text once a second)
        TF(new Rect(cx, r.y + S(8), cw, S(18)), "SAVING VIDEO", UiKit.Black, 9.5f, Color.white);
        TF(new Rect(cx, r.y + S(8), cw, S(18)), expPctText, UiKit.Bold, 9.5f, HudCyan, TextAnchor.MiddleRight);
        var rail = new Rect(cx, r.y + S(30), cw, S(4));
        if (paint)
        {
            UiKit.Bar(rail, new Color(1f, 1f, 1f, 0.18f));
            UiKit.Bar(new Rect(rail.x, rail.y, Mathf.Max(rail.height, rail.width * pct * 0.01f), rail.height), HudAccent);
        }
        TF(new Rect(cx, r.y + S(38), cw, S(16)), expLeftText, UiKit.Semi, 7f, HudGrey);
        if (!finishing && PillBtn(new Rect(r.xMax - bw - S(14), r.center.y - bh * 0.5f, bw, bh), "CANCEL", null, HudGrey)) { ExportStop(false, "Video not saved"); return; }
        if (e.isMouse || e.type == EventType.KeyDown) e.Use(); // (nothing behind takes a tap)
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

    // "save the whole race from this camera?" over the paused replay, with the HUD choice
    void VideoAskCard()
    {
        bool paint = Event.current.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        if (paint) UiKit.Rect(new Rect(0, 0, sw, sh), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(sw - S(40), S(340)), h = S(166);
        var r = new Rect(Mathf.Round((sw - w) * 0.5f), Mathf.Round((sh - h) * 0.5f), w, h);
        if (paint) { UiKit.Shadow(r, 12f, 10f, 0.4f); UiKit.Rect(r, new Color(0.075f, 0.08f, 0.095f, 0.97f), 12f); UiKit.Outline(r, new Color(1f, 1f, 1f, 0.1f), 12f, 0.7f); } // solid: the race behind must not show through
        if (videoAskFor != replayCam) { videoAskFor = replayCam; videoAskSub = "The whole race (" + Clock((int)tape.Seconds) + ") from the " + VideoCamWords[replayCam] + ", saved to your gallery. It saves by itself: nothing to watch or record."; } // (built when the camera changes)
        float x = r.x + S(16), iw = w - S(32);
        TF(new Rect(x, r.y + S(10), iw, S(22)), "DOWNLOAD VIDEO", UiKit.Black, 10f, Color.white);
        UiKit.Text(new Rect(x, r.y + S(34), iw, S(44)), videoAskSub, UiKit.Semi, 7.5f, HudGrey, TextAnchor.UpperLeft, true);
        // HUD: On / Off (the tower, lap and position, speed and gear on the video)
        float ry = r.y + S(84), sh2 = S(28), segW = S(64);
        TF(new Rect(x, ry, S(120), sh2), "HUD ON THE VIDEO", UiKit.Bold, 7.5f, Color.white);
        var on = new Rect(r.xMax - S(16) - 2f * segW - S(6), ry, segW, sh2); var off = new Rect(on.xMax + S(6), ry, segW, sh2);
        if (PillBtn(on, "ON", null, videoHud ? HudAccent : HudGrey, videoHud) && !videoHud) { videoHud = true; SaveSettings(); }
        if (PillBtn(off, "OFF", null, !videoHud ? HudAccent : HudGrey, !videoHud) && videoHud) { videoHud = false; SaveSettings(); }
        float bh = S(30), by = r.yMax - bh - S(12), bw = (iw - S(10)) * 0.5f;
        if (PillBtn(new Rect(x, by, bw, bh), "CANCEL", null, HudGrey)) { videoAsk = false; return; }
        if (PillBtn(new Rect(x + bw + S(10), by, bw, bh), "SAVE", null, HudAccent, true)) ExportStart();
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
                tape.Prog(c, 1f + (float)(dist[c] / track.length)); // (race progress in laps: the order and gaps of the shots' train)
                hPrev[c] = h; vPrev[c] = v; dist[c] += v * dt;
            }
            tape.Next();
        }
    }

    // replay=t: the replay paused t s into the (made-up) recording, from camera camIdx (0 TV, 1 chase, 2 cockpit, 3 halo).
    // exp (DebugShots exp=): 1 the Download card up; 2 a video being saved from t (dry: everything but the encoder), the
    // progress card over its picture; 3 the same, then the last saved frame decoded back from its bytes (checks the
    // packing, the orientation and the HUD); hud: the HUD on the video (vhud=)
    internal void ShotReplay(float t, int camIdx, double s0, int exp, bool hud)
    {
        if (tape.Count < 2) ShotTape(s0, Mathf.Max(1500f, t + 60f)); // (a 25 min race on the clock)
        if (!replaying) StartReplay();
        if (exporting) ExportStop(false, null);
        replayCam = Mathf.Clamp(camIdx, 0, ReplayCamNames.Length - 1);
        ReplaySeek(t); replayPaused = true; replayCut = true; tvCur = -1; tvCarIdx = -1;
        videoAsk = exp == 1; videoHud = hud;
        if (shotExpPic != null) { Destroy(shotExpPic); shotExpPic = null; }
        ReplayStep(0);
        if (exp >= 2) { VideoExport.Dry = true; ExportStart(t); }
    }
    // exp=3, just before the screenshot: the frames so far stop, the last one is shown decoded
    internal void ShotExportDecoded()
    {
        if (!exporting) return;
        VideoExport.Flush();
        var pic = VideoExport.Decoded();
        ExportStop(false, null);
        shotExpPic = pic; // (ReplayGui draws it full screen)
    }

    // rec=1 on the results page (post= past the reveal): a recording to watch (the Watch race button)
    internal void ShotVideoPrep()
    {
        if (ui == null || ui.page != MenuUI.Page.Results) return;
        if (tape.Count < 2) ShotTape(0, 1500f);
    }
}
