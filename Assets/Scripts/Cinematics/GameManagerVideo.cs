// GameManagerVideo.cs — a race's replay saved as a video, with its sound, as a download (Adi, Dec 13: "We can choose any
// camera angle to download video and download multiple time in different camera choices"; Dec 17: "a Download button
// that exports that replay as a video straight away ... an option to include the HUD", then "If the download is not
// instant, it should download in background and pause when I play another race (for better performance pause
// downloads). Also we need to have a section in menu for downloads and its status", "Also I want sound in it").
//  * The replay holds the cars' positions, not pictures: a video is drawn again frame by frame from them (the camera
//    picked, the race's own graphics, the HUD if chosen) and encoded by the phone's hardware (VideoExport.cs), one exact
//    1/30 s of the race per game frame (Time.captureDeltaTime: the cameras, spray and everything animated move in video
//    time however long a frame takes). Its sound is the game's own engine mix made again from what the race recorded
//    (RaceTape.Sound: the player's car as EngineAudio was fed, every rival's revs, gear and throttle), heard from the
//    video's camera, 1/30 s of it per frame (EngineAudio.RenderOffline), AAC beside the H.264 in one MP4 in the gallery.
//  * A video is a Downloads item (Core/Downloads.cs, the menu's Downloads page: MenuDownloads.cs). It saves:
//     - on the replay's saving screen, as fast as the phone draws (SAVE on the card opens it); or
//     - in the background on the menu pages whose 3D is the menu's own studio (the race camera is off there anyway):
//       the race camera draws into the video's pictures only, the menu runs at its 30 fps cap, the race's world stays as
//       the race left it. SAVE IN BACKGROUND on the saving screen, or leaving the replay, sends it there.
//    It pauses by itself in a race (nothing of it runs or is allocated while racing: the encoders wait, idle, with the
//    file open; its pictures are freed), on the results and loading pages, while the replay is watched and in a room's
//    race; it carries on where it stopped when it can again.
//  * Its race's scene (the circuit, its light and weather, the field and liveries) is the one the game has until the
//    next session replaces it. After that, the video waits for Resume on the Downloads page (Adi, Dec 17, his pick
//    "Tap Resume in Downloads"): Resume loads that race's scene again behind the loading page and the video carries on.
//  * The race's recording belongs to its video while the video is in Downloads (RaceTape.Owners: the game neither
//    records over it nor deletes it); the last video of it frees it when it is saved or cancelled.
//  * Nothing here runs in a race: one test a frame (Downloads.Tick) while a video waits, nothing when there is none.
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    // ---------------------------------------------------------------- a video in Downloads
    sealed class VideoJob : Downloads.Item
    {
        public GameManager gm;
        public RaceTape tape;
        public int cam;                  // 0 TV cameras, 1 chase, 2 cockpit, 3 halo
        public bool hud;                 // the race HUD on the video
        public int frames, frame;        // video frames in all; the next one to save
        public int phase;                // 0 not begun, ExpCalib, ExpRun, ExpFinish
        public bool opened;              // its file is open (VideoExport: one video's at a time)
        public int scene;                // the race scene it needs (sceneGen); another session replaced it: Resume loads it again
        // its race's scene, to load it again (VideoRestore)
        public int circuit, tod, weather, laps, cls; public float redline; // (cls, redline: the engine's voice)
        public DriverProfile[] field; public Livery[] livs; public Livery me;
        // the status line: built when the percentage or the time left change, never per frame
        public int pct = -1, left = -2; public float rate, rateT; public int rateN;
        public override bool Ready(out string why) => gm.VideoReady(this, out why);
        public override void Begin() => gm.VideoBegin(this);
        public override void Step() => gm.VideoStep(this);
        public override void Hold() => gm.VideoHold(this);
        public override void Abort() => gm.VideoAbort(this);
        public override bool CanHold => phase != ExpFinish;
        public override bool CanCancel => phase != ExpFinish;
        public override bool WantsTap => !Finished && phase != ExpFinish && gm.restoreJob != this && gm.VideoNeedsLoad(this);
        public override void Resumed() => gm.VideoResumed(this);
    }

    static readonly string[] VideoCamWords = { "TV cameras", "chase camera", "cockpit camera", "halo camera" };
    static readonly string[] VideoCamShort = { "TV cameras", "Chase cam", "Cockpit cam", "Halo cam" };
    const int ExpCalib = 1, ExpRun = 2, ExpFinish = 3;
    bool exporting;          // a video is drawing (on the saving screen or in the background): the replay's update and camera run for it
    bool expBg;              // ... in the background, under the menu pages
    bool expScreen;          // the saving screen is up over the replay
    VideoJob expJob;         // the video drawing now
    VideoJob screenJob;      // the video the saving screen shows
    VideoJob restoreJob;     // Resume tapped on a video whose race was replaced: its scene loads behind the loading page
    bool videoRestoring;     // (that load: SetupRivals takes the video's field, ClearRecording records nothing)
    DriverProfile[] videoField;
    int sceneGen;            // a new race scene (SetupRivals): the videos of the scene before wait for Resume
    bool expDrawn;           // the frame drawn this frame (camera, then OnGUI's HUD) is ready for the encoder
    RaceTape tapeLive;       // the game's own recording while a video's is in `tape`
    int expFpsWas, expLapsWas, expWeatherWas = -1, expGear;
    float expBackT; int expBackCam;
    Vector3 expCamPrev, expCamVel; bool expCamInit;
    FormulaCar expMe; FormulaCar[] expCars; // stand-ins for the sound: where each car was, its speed, revs, gear, throttle
    Texture2D shotExpPic;    // DebugShots exp=3: the last saved frame decoded back from its bytes

    // ---------------------------------------------------------------- the card: Download -> SAVE
    bool videoAsk; int videoAskFor = -1; string videoAskSub = "";

    // a video still to save (the Download button and the card say so; one file is made at a time)
    static VideoJob VideoPending()
    {
        for (int i = 0; i < Downloads.All.Count; i++) if (Downloads.All[i] is VideoJob v && !v.Finished) return v;
        return null;
    }

    // SAVE on the card: the replay's whole race from the camera picked, as a download; the saving screen opens unless
    // another video is still saving (this one waits in Downloads behind it)
    void VideoSave(bool screen = true)
    {
        videoAsk = false;
        if (!CanReplay || !VideoExport.Supported) return;
        bool queued = VideoPending() != null;
        var j = new VideoJob { gm = this, tape = tape, cam = Mathf.Clamp(replayCam, 0, VideoCamWords.Length - 1), hud = videoHud, scene = sceneGen, kind = "VIDEO" };
        j.frames = Mathf.FloorToInt(tape.Seconds * VideoExport.Fps) + 1;
        j.circuit = builtFor; j.tod = (int)TimeOfDay.Current; j.weather = Weather.Index; j.laps = raceLaps; j.cls = classIdx; j.redline = car != null ? (float)car.cfg.redline : 12000f;
        int n = Mathf.Min(rivals.Count, Mathf.Max(0, tape.Cars - 1));
        j.field = new DriverProfile[n]; j.livs = new Livery[n];
        for (int i = 0; i < n; i++) { j.field[i] = rivals[i].who; j.livs[i] = RivalLivery(rivals[i].who); }
        j.me = SessionLivery();
        string where = builtFor >= 0 && builtFor < MapNames.Length ? MapNames[builtFor] : "Race";
        j.title = UiKit.Upper(where) + "  \u00b7  RACE VIDEO";
        j.detail = VideoCamShort[j.cam] + "  \u00b7  HUD " + (j.hud ? "on" : "off") + "  \u00b7  sound  \u00b7  " + Clock((int)tape.Seconds);
        j.note = queued ? "Waiting for your other video" : "Starting";
        tape.Owners++; // (the game now leaves this recording alone)
        Downloads.Add(j);
        if (queued || !screen) { RaceRecorder.Notice(queued ? "Added to Downloads: it saves after your other video" : "Saving in Downloads"); return; }
        expScreen = true; screenJob = j;
        expBackT = replayT; expBackCam = replayCam;
    }

    // ---------------------------------------------------------------- when a video can draw
    bool VideoNeedsLoad(VideoJob j) => j.scene != sceneGen || world == null || builtFor != j.circuit;

    bool VideoReady(VideoJob j, out string why)
    {
        why = null;
        if (j.phase == ExpFinish) return true; // (only the file to finish: nothing drawn)
        if (restoreJob == j) { why = "Loading its circuit"; return false; }
        if (VideoNeedsLoad(j)) { why = "Paused  \u00b7  tap Resume to carry on"; return false; }
        if (!VideoExport.Supported) { why = "Video saving is not supported on this phone"; return false; }
        if (replaying) { if (expScreen && screenJob == j) return true; why = "Paused while you watch the replay"; return false; }
        if (online || ui == null || !ui.Showing || story != null) { why = "Paused while you race"; return false; }
        if (ui.page == MenuUI.Page.Loading) { why = "Paused while you race"; return false; }
        if (ui.page == MenuUI.Page.Results || ui.page == MenuUI.Page.QualiResult) { why = "Saves when you leave the results"; return false; }
        if (!MenuUI.ShowsStudio(ui.page)) { why = "Paused"; return false; }
        return true;
    }

    // ---------------------------------------------------------------- begin / each frame / hold / end
    // starts drawing (first time: opens the file), or carries on where it stopped
    void VideoBegin(VideoJob j)
    {
        if (!j.opened)
        {
            if (!VideoExport.Open(VideoCamShort[j.cam], audioEngine != null ? audioEngine.Rate : 0)) { VideoEnd(j, false, VideoExport.Error ?? "The video could not start on this phone"); return; }
            j.opened = true;
        }
        if (j.phase == ExpFinish) { expJob = j; return; } // (the file finishing on its own thread: only waited for)
        expJob = j; exporting = true; expBg = !(replaying && expScreen && screenJob == j);
        tapeLive = tape; tape = j.tape;
        expLapsWas = raceLaps; raceLaps = j.laps;
        expWeatherWas = Weather.Index;
        if (Weather.Index != j.weather) { Weather.Index = j.weather; Weather.PushGlobals(); Sky.SetWeather(Weather.Wetness); }
        replayCam = j.cam; replayPaused = false; replaySpeedIdx = 0; replaySpeed = 1f; replayCut = true; tvCur = -1; tvCarIdx = -1;
        replayT = j.frame / (float)VideoExport.Fps;
        if (expBg) { cam.enabled = true; UiKit.MenuRateLock = true; } // (the race camera is off under the menu's studio: on, into the video's pictures only; the menu at its 30 fps cap)
        else { expFpsWas = Application.targetFrameRate; Application.targetFrameRate = 120; VideoScreenCam(true); } // the saving screen: as fast as the screen lets it present
        Time.captureDeltaTime = 1f / VideoExport.Fps; // the game's clock moves one video frame a frame
        if (!VideoExport.Attach(cam)) { VideoEnd(j, false, "The video could not start on this phone"); return; }
        j.phase = VideoExport.Calibrating ? ExpCalib : ExpRun;
        expDrawn = false; expCamInit = false;
        if (VideoExport.Rate > 0 && audioEngine != null)
        {
            audioEngine.offline = true; // the live mix stays out: the game's thread mixes the video's sound
            int cars = Mathf.Max(0, tape.Cars - 1);
            if (expMe == null) expMe = new FormulaCar();
            if (expCars == null || expCars.Length < cars) { var a = new FormulaCar[cars]; for (int i = 0; i < cars; i++) a[i] = expCars != null && i < expCars.Length ? expCars[i] : new FormulaCar(); expCars = a; } // (once: kept for the next video)
            tape.ReadDash(0, out var dash0); expGear = dash0.gear;
        }
        j.rateN = 0; j.rateT = Time.realtimeSinceStartup; j.rate = 0f; j.pct = -1; // (the status line again: it said why it waited)
        VideoStatus(j);
        Debug.Log($"VideoExport: {(expBg ? "background" : "saving screen")} from frame {j.frame} / {j.frames}");
    }

    // once a frame while it draws (Downloads.Tick, before ReplayStep): the test picture read; then the frame drawn last
    // and its sound to the encoders and the replay one video frame on; after the last frame, the file finished
    void VideoStep(VideoJob j)
    {
        if (expJob != j) return;
        if (j.phase == ExpFinish)
        {
            int s = VideoExport.State();
            if (s != 0) VideoEnd(j, s > 0, s > 0 ? "Race video saved to Gallery" : "The video could not be saved");
            return;
        }
        if (!exporting) return;
        if (expBg && !cam.enabled) cam.enabled = true; // (a menu page's studio made just now switched it off)
        VideoExport.Pump();
        if (VideoExport.Failed) { VideoEnd(j, false, VideoExport.Error); return; }
        if (j.phase == ExpCalib)
        {
            if (!expDrawn) return; // (OnGUI draws the test picture's GUI box first)
            if (!VideoExport.Calibrate()) { VideoEnd(j, false, VideoExport.Error); return; }
            j.phase = ExpRun; expDrawn = false;
        }
        else if (j.phase == ExpRun)
        {
            if (!expDrawn) return;
            VideoExport.Submit(j.frame); // (waits for the GPU when 4 frames are already on their way)
            VideoSound(j);
            j.frame++; expDrawn = false; VideoRate(j);
            j.progress = Mathf.Min(0.99f, j.frame / (float)Mathf.Max(1, j.frames));
            VideoStatus(j);
            if (j.frame >= j.frames)
            {
                VideoExport.Flush();
                if (VideoExport.Failed) { VideoEnd(j, false, VideoExport.Error); return; }
                VideoExport.Finish(); j.phase = ExpFinish; VideoStatus(j);
                VideoExport.Detach(); VideoLetGo(); expJob = j; // (nothing more to draw: the game has its camera back while the file finishes)
                return;
            }
        }
        replayT = j.frame / (float)VideoExport.Fps;
    }

    // stops drawing for now: the pictures freed, the frames on their way handed to the encoder, the game's own camera,
    // clock, frame rate and recording back. The file stays open (the next Begin carries on).
    void VideoHold(VideoJob j)
    {
        if (expJob != j) return;
        if (exporting) { VideoExport.Detach(); VideoLetGo(); }
        expJob = null;
    }

    void VideoLetGo()
    {
        bool bg = expBg;
        exporting = false; expBg = false; expJob = null; expDrawn = false;
        Time.captureDeltaTime = 0f;
        if (bg) { cam.enabled = ui == null || !ui.StudioAlive; UiKit.MenuRateLock = false; }
        else { Application.targetFrameRate = expFpsWas > 0 ? expFpsWas : fpsLock; VideoScreenCam(false); }
        if (audioEngine != null) audioEngine.offline = false;
        if (tapeLive != null) { tape = tapeLive; tapeLive = null; }
        raceLaps = expLapsWas;
        if (expWeatherWas >= 0 && Weather.Index != expWeatherWas) { Weather.Index = expWeatherWas; Weather.PushGlobals(); Sky.SetWeather(Weather.Wetness); }
        expWeatherWas = -1;
        if (!bg && replaying) { replayT = Mathf.Clamp(expBackT, 0f, Mathf.Max(0f, tape.Seconds - 0.05f)); replayCam = expBackCam; replayPaused = true; replayCut = true; tvCur = -1; tvCarIdx = -1; }
    }

    // The saving screen: the race camera draws into the video only, so no camera would draw the screen and the GUI over
    // it lands at the picture's size, not the screen's (Dec 17 shots: the picture at 2/3 in a corner). This camera only
    // clears the screen (black, nothing drawn: RenderScale's upscale camera does the same), made once, on while it shows.
    Camera expClear;
    void VideoScreenCam(bool on)
    {
        if (on && expClear == null)
        {
            var go = new GameObject("F2VideoScreen"); go.hideFlags = HideFlags.HideInHierarchy;
            var c = go.AddComponent<Camera>();
            c.cullingMask = 0; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black;
            c.depth = 95f; c.orthographic = true; c.nearClipPlane = 0.01f; c.farClipPlane = 1f;
            c.allowMSAA = false; c.allowHDR = false; c.useOcclusionCulling = false; c.allowDynamicResolution = false;
            c.renderingPath = RenderingPath.Forward; c.depthTextureMode = DepthTextureMode.None;
            c.enabled = false; expClear = c;
        }
        if (expClear != null && expClear.enabled != on) expClear.enabled = on;
    }

    // Cancel (Downloads or the saving screen): the half-made file removed, the recording freed (Hold ran first if it drew)
    void VideoAbort(VideoJob j)
    {
        if (j.opened) { VideoExport.Cancel(); VideoExport.Close(); j.opened = false; }
        VideoFree(j);
        if (screenJob == j) { expScreen = false; screenJob = null; }
        if (restoreJob == j) restoreJob = null;
    }

    // saved or failed: the file closed, the recording freed, a note
    void VideoEnd(VideoJob j, bool saved, string note)
    {
        if (expJob == j) { if (exporting) { VideoExport.Detach(); VideoLetGo(); } expJob = null; }
        if (j.opened) { if (!saved && j.phase != ExpFinish) VideoExport.Cancel(); VideoExport.Close(); j.opened = false; }
        VideoFree(j);
        j.state = saved ? Downloads.State.Done : Downloads.State.Failed;
        if (saved) j.progress = 1f;
        j.note = saved ? "Saved to Gallery  \u00b7  Movies \u203a REAL GRID GP" : note ?? "The video could not be saved";
        Downloads.Changed();
        if (screenJob == j) { expScreen = false; screenJob = null; }
        if (note != null) RaceRecorder.Notice(note);
    }

    void VideoFree(VideoJob j)
    {
        if (j.tape == null) return;
        if (--j.tape.Owners <= 0) { j.tape.Owners = 0; if (j.tape != tape && j.tape != tapeLive) j.tape.Release(); } // (the game's own recording stays: TapeKeep frees it when its results are left)
        j.tape = null;
    }

    // frames saved a second (real time), smoothed: the time left
    static void VideoRate(VideoJob j)
    {
        j.rateN++;
        float now = Time.realtimeSinceStartup, span = now - j.rateT;
        if (span < 1f) return;
        float r = j.rateN / span;
        j.rate = j.rate <= 0f ? r : j.rate + (r - j.rate) * 0.35f;
        j.rateN = 0; j.rateT = now;
    }

    // the status line (Downloads page, saving screen): a new string only when the percentage or the seconds left change
    static void VideoStatus(VideoJob j)
    {
        bool fin = j.phase == ExpFinish;
        int pct = fin ? 99 : Mathf.Clamp(j.frame * 100 / Mathf.Max(1, j.frames), 0, 99);
        int left = fin ? -3 : j.rate <= 0f ? -1 : Mathf.CeilToInt((j.frames - j.frame) / j.rate);
        if (pct == j.pct && left == j.left) return;
        j.pct = pct; j.left = left;
        j.note = fin ? "Finishing the file" : left < 0 ? pct + "%  \u00b7  starting" : pct + "%  \u00b7  about " + Clock(left) + " left";
        Downloads.Changed();
    }

    // the game is about to load a race (StartSession, LoadMap): a video drawing stops first
    void VideoHoldForRace() { if (exporting) Downloads.HoldWorking("Paused while you race"); }
    // a new race scene (SetupRivals): the videos of the last one wait for Resume
    void VideoSceneEnds() { VideoHoldForRace(); sceneGen++; }

    // ---------------------------------------------------------------- the frame's sound (the game's mix, made again)
    // EngineAudio fed as the race fed it at this moment (RaceTape.Sound, the dash's revs and gear), the player's car and
    // the rivals heard from the video's camera, then 1/30 s of the mix rendered here and handed to the AAC encoder
    void VideoSound(VideoJob j)
    {
        var ae = audioEngine;
        if (ae == null || VideoExport.Rate <= 0 || tape.Empty) return;
        var buf = VideoExport.MixBuffer(j.frame, out int n);
        if (buf == null || n <= 0) return;
        float t = replayT, dtv = 1f / VideoExport.Fps;
        tape.ReadSound(t, out var s);
        tape.ReadDash(replayI0, out var dash);
        float red = j.redline;
        ae.redline = red; ae.rpm = Mathf.Clamp(dash.rpm, 0f, 1.2f) * red; ae.throttle = s.thr; ae.speed = replayV0;
        ae.slide = s.slide; ae.onAsphalt = s.onAsphalt; ae.onKerb = s.onKerb; ae.carClass = j.cls; ae.wet = Weather.Wetness;
        ae.ersKw = dash.kw; ae.surface = s.surface; ae.shifting = s.shifting; ae.wheelspin = s.wheelspin; ae.lockup = s.lockup;
        ae.slipF = s.slipF; ae.slipR = s.slipR; ae.gripF = s.gripF; ae.gripR = s.gripR; ae.lockFront = s.lockFront; ae.lonR = s.lonR;
        ae.spinSpeed = s.spinSpeed; ae.lockRear = s.lockRear; ae.boostIn = s.boost; ae.vib = s.vib; ae.scrape = s.scrape; ae.tow = s.tow;
        ae.tyrePan = s.pan; ae.loadF = s.loadF; ae.loadR = s.loadR; ae.asphF = s.asphF; ae.asphR = s.asphR; ae.skidF = s.skidF; ae.absF = s.absF;
        ae.shGravel = s.gravel; ae.shGrass = s.grass; ae.shKerb = s.kerb; ae.shSausage = s.sausage;
        if (dash.gear != expGear) { if (dash.gear > expGear) ae.upSeq++; else ae.downSeq++; expGear = dash.gear; }
        // the camera: where it stands, its axes and its velocity (as EngineAudio.Feed: pan and Doppler)
        var ct = cam.transform; Vector3 cp = ct.position;
        if (!expCamInit || replayCut) { expCamPrev = cp; expCamVel = Vector3.zero; expCamInit = true; }
        Vector3 raw = (cp - expCamPrev) / dtv;
        if (raw.sqrMagnitude > 150f * 150f || float.IsNaN(raw.x)) raw = Vector3.zero; // (a camera cut)
        expCamVel = Vector3.Lerp(expCamVel, raw, Mathf.Min(1f, dtv * 12f)); expCamPrev = cp;
        Vector3 right = ct.right; right.y = 0; Vector3 fwd = ct.forward; fwd.y = 0;
        if (right.sqrMagnitude < 1e-4f || fwd.sqrMagnitude < 1e-4f) { right = Vector3.right; fwd = Vector3.forward; }
        right.Normalize(); fwd.Normalize();
        int view = j.cam == 0 ? 2 : j.cam >= 2 ? 1 : 0; ae.view = view;
        if (view == 2 && model != null)
        {
            var mp = model.transform.position; expMe.x = mp.x; expMe.y = mp.z;
            expMe.heading = Mathf.Atan2(model.transform.forward.z, model.transform.forward.x); expMe.vx = replayV0; expMe.vy = 0;
            RivalAudio.Spatial(expMe, cp, right, fwd, expCamVel, 10f, out var sc);
            ae.pGain = Mathf.Max(0.04f, sc.gain); ae.pL = sc.l; ae.pR = sc.r; ae.pDopp = sc.dopp; ae.pTone = Mathf.Min(18000f, sc.tone * 1.6f);
            ae.pWhoosh = sc.whoosh; ae.pWhooshF = sc.whooshF;
        }
        else { ae.pGain = 1; ae.pL = 1; ae.pR = 1; ae.pDopp = 1; ae.pTone = 20000; ae.pWhoosh = 0; }
        // the rivals: where each was (between the two poses), its speed, revs, gear and throttle
        int cars = expCars != null ? Mathf.Min(expCars.Length, tape.Cars - 1) : 0;
        for (int i = 0; i < cars; i++)
        {
            var c = expCars[i];
            tape.Read(i + 1, replayI0, out var p); tape.Read(i + 1, replayI1, out var q);
            c.x = p.x + (q.x - p.x) * replayA; c.y = p.y + (q.y - p.y) * replayA; c.heading = p.h + Turn(p.h, q.h) * replayA;
            float dx = q.x - p.x, dy = q.y - p.y; c.vx = replayI1 > replayI0 ? Mathf.Sqrt(dx * dx + dy * dy) * RecHz : 0f; c.vy = 0;
            tape.ReadCarSound(i + 1, replayI0, out float rpm, out int gear, out float thr);
            c.rpm = rpm; c.gear = gear; c.throttle = thr;
        }
        ae.rivalsAudio.UpdateCars(expCars, cars, cp, right, fwd, expCamVel);
        ae.feedSeq++; // (fed: the engine does not fade as with no feed)
        ae.RenderOffline(buf, VideoExport.Channels, n);
        VideoExport.SubmitSound(j.frame, n);
    }

    // ---------------------------------------------------------------- the background frame's HUD (OnGUI, first)
    // Repaint, before the menu draws: the HUD into the video's picture (the race camera drew it this frame)
    void VideoBgGui()
    {
        if (!exporting || !expBg || expDrawn || expJob == null || Event.current.type != EventType.Repaint || !VideoExport.DrewNow) return;
        if (expJob.phase == ExpCalib) { expDrawn = VideoExport.CalibGui(); return; }
        if (expJob.phase != ExpRun) return;
        if (expJob.hud && VideoExport.HudOk) { HudInit(); HudLayout(); VideoExport.HudBegin(); ReplayHudDraw(); VideoExport.HudEnd(); }
        expDrawn = true;
    }

    // ---------------------------------------------------------------- the saving screen (over the replay)
    // The picture being saved fills the screen (with its HUD when chosen) and a card shows how far it is, with SAVE IN
    // BACKGROUND (back to the results; it carries on under the menus) and CANCEL. Only Repaint draws into the picture.
    void VideoScreenGui()
    {
        var e = Event.current; bool paint = e.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        var j = screenJob;
        if (j == null || j.Finished) { expScreen = false; screenJob = null; return; }
        bool drawing = exporting && expJob == j && !expBg;
        if (paint)
        {
            if (drawing && !expDrawn && VideoExport.DrewNow)
            {
                if (j.phase == ExpCalib) expDrawn = VideoExport.CalibGui();
                else if (j.phase == ExpRun) { if (j.hud && VideoExport.HudOk) { VideoExport.HudBegin(); ReplayHudDraw(); VideoExport.HudEnd(); } expDrawn = true; }
            }
            RenderTexture.active = null; // the screen (not the picture being saved)
            var pic = drawing ? VideoExport.Picture : null;
            if (pic != null) GUI.DrawTexture(new Rect(0f, 0f, sw, sh), pic, ScaleMode.StretchToFill, false);
            else UiKit.Rect(new Rect(0f, 0f, sw, sh), Color.black); // (the test picture is not shown)
        }
        bool finishing = j.phase == ExpFinish;
        float w = Mathf.Min(sw - S(40), S(340)), h = S(104);
        var r = new Rect(Mathf.Round((sw - w) * 0.5f), Mathf.Round(hudB - h), w, h);
        if (paint) { UiKit.Shadow(r, 12f, 10f, 0.4f); UiKit.Rect(r, new Color(0.075f, 0.08f, 0.095f, 0.94f), 12f); UiKit.Outline(r, new Color(1f, 1f, 1f, 0.1f), 12f, 0.7f); }
        float cx = r.x + S(16), cw = w - S(32);
        TF(new Rect(cx, r.y + S(8), cw, S(18)), "SAVING VIDEO", UiKit.Black, 9.5f, Color.white);
        TF(new Rect(cx, r.y + S(8), cw, S(18)), j.pct >= 0 ? VideoPctText(j.pct) : "", UiKit.Bold, 9.5f, HudCyan, TextAnchor.MiddleRight);
        var rail = new Rect(cx, r.y + S(30), cw, S(4));
        if (paint)
        {
            UiKit.Bar(rail, new Color(1f, 1f, 1f, 0.18f));
            UiKit.Bar(new Rect(rail.x, rail.y, Mathf.Max(rail.height, rail.width * j.progress), rail.height), HudAccent);
        }
        TF(new Rect(cx, r.y + S(38), cw, S(16)), j.note, UiKit.Semi, 7f, HudGrey);
        if (finishing) { if (e.isMouse || e.type == EventType.KeyDown) e.Use(); return; }
        float bh = S(30), by = r.yMax - bh - S(10), bw = (cw - S(10)) * 0.5f;
        if (PillBtn(new Rect(cx, by, bw, bh), "CANCEL", null, HudGrey)) { Downloads.Cancel(j); RaceRecorder.Notice("Video not saved"); return; }
        if (PillBtn(new Rect(cx + bw + S(10), by, bw, bh), "SAVE IN BACKGROUND", null, HudAccent, true)) { VideoScreenLeave(); StopReplay(); RaceRecorder.Notice("Saving in the background: see Downloads"); return; }
        if (e.isMouse || e.type == EventType.KeyDown) e.Use(); // (nothing behind takes a tap)
    }
    static readonly string[] pctTexts = new string[101];
    static string VideoPctText(int p) { p = Mathf.Clamp(p, 0, 100); return pctTexts[p] ?? (pctTexts[p] = p + "%"); }

    // the saving screen closes; its video carries on in the background (on the menu pages)
    void VideoScreenLeave()
    {
        var j = screenJob;
        expScreen = false; screenJob = null;
        if (j != null && exporting && expJob == j) Downloads.HoldWorking("Saves when you leave the results");
    }

    // the small download button on the replay: a glass disc with an arrow into a tray (a bar under it while a video saves)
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
            var v = VideoPending();
            if (v != null) { var bar = new Rect(r.x + s * 0.2f, r.yMax + S(3), r.width - s * 0.4f, S(2.5f)); UiKit.Bar(bar, new Color(1f, 1f, 1f, 0.25f)); UiKit.Bar(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * v.progress), bar.height), HudAccent); }
        }
        return c;
    }

    // "save the whole race from this camera?" over the paused replay, with the HUD choice
    void VideoAskCard()
    {
        bool paint = Event.current.type == EventType.Repaint;
        float sw = Screen.width, sh = Screen.height;
        if (paint) UiKit.Rect(new Rect(0, 0, sw, sh), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(sw - S(40), S(340)), h = S(172);
        var r = new Rect(Mathf.Round((sw - w) * 0.5f), Mathf.Round((sh - h) * 0.5f), w, h);
        if (paint) { UiKit.Shadow(r, 12f, 10f, 0.4f); UiKit.Rect(r, new Color(0.075f, 0.08f, 0.095f, 0.97f), 12f); UiKit.Outline(r, new Color(1f, 1f, 1f, 0.1f), 12f, 0.7f); } // solid: the race behind must not show through
        bool queued = VideoPending() != null;
        int key = replayCam + (queued ? 8 : 0);
        if (videoAskFor != key)
        {
            videoAskFor = key; // (built when the camera or the queue changes)
            videoAskSub = "The whole race (" + Clock((int)tape.Seconds) + ") from the " + VideoCamWords[replayCam] + ", with its sound, saved to your gallery. "
                + (queued ? "Another video is still saving: this one waits in Downloads and saves after it." : "Keep using the menus while it saves; a race pauses it.");
        }
        float x = r.x + S(16), iw = w - S(32);
        TF(new Rect(x, r.y + S(10), iw, S(22)), "DOWNLOAD VIDEO", UiKit.Black, 10f, Color.white);
        UiKit.Text(new Rect(x, r.y + S(34), iw, S(50)), videoAskSub, UiKit.Semi, 7.5f, HudGrey, TextAnchor.UpperLeft, true);
        // HUD: On / Off (the tower, lap and position, speed and gear on the video)
        float ry = r.y + S(90), sh2 = S(28), segW = S(64);
        TF(new Rect(x, ry, S(120), sh2), "HUD ON THE VIDEO", UiKit.Bold, 7.5f, Color.white);
        var on = new Rect(r.xMax - S(16) - 2f * segW - S(6), ry, segW, sh2); var off = new Rect(on.xMax + S(6), ry, segW, sh2);
        if (PillBtn(on, "ON", null, videoHud ? HudAccent : HudGrey, videoHud) && !videoHud) { videoHud = true; SaveSettings(); }
        if (PillBtn(off, "OFF", null, !videoHud ? HudAccent : HudGrey, !videoHud) && videoHud) { videoHud = false; SaveSettings(); }
        float bh = S(30), by = r.yMax - bh - S(12), bw = (iw - S(10)) * 0.5f;
        if (PillBtn(new Rect(x, by, bw, bh), "CANCEL", null, HudGrey)) { videoAsk = false; return; }
        if (PillBtn(new Rect(x + bw + S(10), by, bw, bh), queued ? "ADD TO DOWNLOADS" : "SAVE", null, HudAccent, true)) VideoSave();
    }

    // ---------------------------------------------------------------- Resume: the race's scene loaded again
    // Resume on the Downloads page. A video whose race was replaced by a later session: its circuit, light, weather, field
    // and liveries are loaded again behind the loading page (Adi's pick), unless another video is still in the middle
    // of its file (one file at a time: this one waits for it)
    void VideoResumed(VideoJob j)
    {
        if (j == null || j.Finished || !VideoNeedsLoad(j)) return;
        for (int i = 0; i < Downloads.All.Count; i++)
            if (Downloads.All[i] is VideoJob o && o != j && o.opened && !o.Finished) { j.note = "Waits for your other video"; Downloads.Changed(); return; }
        restoreJob = j; j.note = "Loading its circuit"; Downloads.Changed();
        VideoHoldForRace();
        ui.BeginVideoLoading(j.circuit);
    }

    // the loading page is up (GameManager.Update, in place of StartSession): the video's race scene, then back to Downloads
    void VideoRestore()
    {
        var j = restoreJob; restoreJob = null;
        ui.EndVideoLoading();
        ui.page = MenuUI.Page.Downloads;
        if (j == null || j.Finished || j.tape == null) return;
        videoRestoring = true;
        try
        {
            int mapWas = mapIdx, todWas = TimeOfDay.Index, wWas = Weather.Index, lapsWas = raceLaps;
            TimeOfDay.Set(j.tod, true); // (a different light: the built world goes; LoadMap builds it again)
            mapIdx = j.circuit; LoadMap(); mapIdx = mapWas;
            TimeOfDay.Index = todWas; // (the setting back; the world keeps the race's light)
            Weather.Index = j.weather; ApplyWeather(); Weather.Index = wWas; // (the scene in the race's weather; VideoBegin holds it while it draws)
            raceLaps = j.laps; videoField = j.field;
            SetupRivals();
            videoField = null; raceLaps = lapsWas;
            for (int k = 0; k < rivalModels.Count && k < j.livs.Length; k++) { if (rivalModels[k] != null) rivalModels[k].SetLivery(j.livs[k]); if (rivalFar[k] != null) rivalFar[k].SetLivery(j.livs[k]); }
            if (model != null) model.SetLivery(j.me);
            j.scene = sceneGen; j.note = "Waiting"; Downloads.Changed();
        }
        finally { videoRestoring = false; videoField = null; }
    }

    // ---------------------------------------------------------------- shot mode (DebugShots.cs: replay=t,... exp=)
    // replay=t: the replay paused t s into the (made-up) recording, from camera camIdx (0 TV, 1 chase, 2 cockpit, 3 halo).
    // exp: 1 the Download card up; 2 a video being saved from t (dry: everything but the encoder) on its saving screen;
    // 3 the same, then the last saved frame decoded back from its bytes (checks the packing, the orientation and the
    // HUD); 4 a video saving in the background, the Downloads page up; 5 the same on Home (the masthead's Downloads
    // button); 6 the background video's last frame decoded back; 7 as 5 on the Play page's Mode step (the big wordmark).
    // 8 the video's HUD drawn straight on the screen over the paused replay (headless shots cannot save frames).
    // hud: the HUD on the video (vhud=)
    internal void ShotReplay(float t, int camIdx, double s0, int exp, bool hud)
    {
        if (tape.Count < 2) ShotTape(s0, Mathf.Max(1500f, t + 60f)); // (a 25 min race on the clock)
        if (exp >= 4 && exp != 8) { ShotVideoBg(t, camIdx, exp, hud); return; }
        if (!replaying) StartReplay();
        shotVideoHud = exp == 8; // exp=8: the video's HUD drawn straight on the screen over the paused replay (ReplayGui)
        ShotVideoClear();
        replayCam = Mathf.Clamp(camIdx, 0, ReplayCamNames.Length - 1);
        ReplaySeek(t); replayPaused = true; replayCut = true; tvCur = -1; tvCarIdx = -1;
        videoAsk = exp == 1; videoAskFor = -1; videoHud = hud;
        if (shotExpPic != null) { Destroy(shotExpPic); shotExpPic = null; }
        ReplayStep(0);
        if (exp >= 2 && exp != 8) { VideoExport.Dry = true; VideoSave(); if (screenJob != null) { screenJob.frame = Mathf.Clamp(Mathf.RoundToInt(t * VideoExport.Fps), 0, screenJob.frames - 1); } }
    }
    // exp=4..7: a video from t saving in the background; the Downloads page (4, 6), Home (5) or the Mode step (7) up
    void ShotVideoBg(float t, int camIdx, int exp, bool hud)
    {
        if (replaying) { replaying = false; }
        ShotVideoClear();
        replayCam = Mathf.Clamp(camIdx, 0, ReplayCamNames.Length - 1); videoHud = hud;
        VideoExport.Dry = true;
        VideoSave(false);
        var j = VideoPending();
        if (j != null) j.frame = Mathf.Clamp(Mathf.RoundToInt(t * VideoExport.Fps), 0, j.frames - 1);
        if (exp == 7) ui.GoPlay(MenuUI.StepMode, 1); // (the Mode step: the big wordmark's masthead)
        else ui.page = exp == 5 ? MenuUI.Page.Start : MenuUI.Page.Downloads;
    }
    void ShotVideoClear()
    {
        expScreen = false; screenJob = null;
        for (int i = Downloads.All.Count - 1; i >= 0; i--) if (Downloads.All[i] is VideoJob v && !v.Finished) Downloads.Cancel(v);
        Downloads.ClearFinished();
    }
    // exp=3 / 6, just before the screenshot: the frames so far stop, the last one is shown decoded
    internal void ShotExportDecoded()
    {
        if (!exporting) return;
        bool bg = expBg;
        VideoExport.Flush();
        var pic = VideoExport.Decoded();
        Debug.Log($"VideoExport: {(bg ? "background" : "saving screen")} shot: {VideoExport.Sent} frames, sound level {VideoExport.SoundRms:0.000} rms");
        var j = expJob;
        if (j != null) Downloads.Cancel(j);
        expScreen = false; screenJob = null;
        if (bg) { ui.page = MenuUI.Page.None; if (!replaying) { replaying = true; replayPaused = true; } }
        shotExpPic = pic; // (ReplayGui draws it full screen)
    }
}
