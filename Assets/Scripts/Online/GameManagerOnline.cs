// GameManagerOnline.cs — a race in an online room, another part of GameManager (Docs/MULTIPLAYER.md, "Phase 3").
// The room's GO (MpRoomsNet.RaceGo) starts a normal race on the room's circuit, laps and car, with the other racers in
// place of the AI cars: rival k is the racer in grid slot k (k + 1 from the player's slot on), its car placed from the
// race stream every frame (MpRace.Pose: 0.2 s behind, smooth), never stepped by the physics or the AI (Physics/ is
// untouched: the player's car is the same car as offline). The lights go out at the room's time on every phone.
// While online: no pre-race film, formation lap, tyre card, safety car, pause or restart; the player's car goes out
// about 10 times a second; at the flag the time goes to the room, and after the results the room's page comes back.
// Hooks in GameManager.cs / GameManagerStart.cs / TyrePit.cs / GameManagerRaceControl.cs / GameManagerProgress.cs are
// one guarded line each ("online"). Nothing here allocates per frame.
using F2Online;
using FormulaSim;
using UnityEngine;
using static HudDraw;
using static HudPalette;

public partial class GameManager
{
    bool online;                         // this session is a room race
    MpRoomsNet mpNet;                    // the room (Mp.Rooms) while online
    MpRaceGo mpGo;                       // the race the room started
    bool mpGoPending;                    // GO came: start the session at the next frame
    int[] rivalNet = new int[0];         // rival k -> slot in the race stream (-1: an AI car)
    bool[] rivalGhost = new bool[0];     // rival k races as a ghost (no contact)
    bool mpGhostMe, mpAnyGhost, mpFinishSent, mpBackToRoom, mpLoadedSent;
    double mpAtSeen;                     // the lights time mpLightsLocal was worked out from (the room may move it: op 109)
    const float NetGhostLook = 0.6f;     // how see-through a ghost racer is (0 solid .. 1)
    double mpLightsLocal = double.NaN;   // lights out on MpRoomsNet.Now's clock
    MpCar mpOut;

    MpRoomsNet mpHooked;                 // the rooms object whose GO this listens to (made when a multiplayer screen opens)

    void OnlineGo()
    {
        var r = mpHooked;
        if (r == null || r.Go == null || r.Lobby == null) return;
        if (!r.Lobby.IAmViewer && r.Race.MySlot < 0) return;     // not on this race's grid (joined after the start)
        mpNet = r; mpGo = r.Go; mpGoPending = true; mpSpec = r.Lobby.IAmViewer;
    }

    // Update, first thing: a pending GO loads the circuit (the menu's loading page, then StartSession)
    void OnlineTick()
    {
        if (mpHooked == null && Mp.RoomsIfMade is MpRoomsNet made) { mpHooked = made; made.RaceGo += OnlineGo; }
        // the race is over for this phone and the results page has been left: the room's page
        if (online && mpBackToRoom && ui.Showing && ui.page != MenuUI.Page.Results && ui.page != MenuUI.Page.Loading) OnlineEnd();
        if (!mpGoPending) return;
        mpGoPending = false;
        if (mpGo == null || mpNet == null || mpNet.Go != mpGo) return;
        online = true;
        mapIdx = Mathf.Clamp(mpGo.Track, 0, MapNames.Length - 1);
        classIdx = Mathf.Clamp(mpGo.CarClass, 0, CarConfig.ClassNames.Length - 1);
        menuOpen = false; replaying = false;
        MpScreens.Hide();                                   // the room stays joined; its page comes back after the race
        ui.BeginLoading(false);
    }

    // StartSession: the room's laps, a quick race, no weekend or career rules
    void OnlinePrepareSession()
    {
        raceLaps = Mathf.Max(1, mpGo.Laps);
        sessionMode = MenuUI.ModeQuick; qualiSession = false; quali = null; raceField = null; gridSlotOverride = -1; pendingGrid = false;
        mpFinishSent = false; mpBackToRoom = false; mpLoadedSent = false;
        mpGhostMe = System.Array.IndexOf(mpGo.Ghosts, Mp.Account.PlayerId) >= 0;
    }

    // SetupRivals: one rival for every other racer on the room's grid (their names, the made-up teams' colours)
    int OnlineRivalCount() => Mathf.Clamp(mpGo.Grid.Length - (mpSpec ? 0 : 1), 0, StartGrid.Slots - 1);

    System.Collections.Generic.List<DriverProfile> OnlineField(int count)
    {
        var field = new System.Collections.Generic.List<DriverProfile>(count);
        rivalNet = new int[count]; rivalGhost = new bool[count]; mpAnyGhost = false;
        int me = mpSpec ? count : mpNet.Race.MySlot;   // a viewer: every racer is a rival
        for (int k = 0; k < count; k++)
        {
            int slot = k < me ? k : k + 1;
            string pid = mpGo.Grid[slot];
            var look = DriverProfile.Grid[slot % DriverProfile.Grid.Length];
            field.Add(new DriverProfile { name = RacerName(pid), team = look.team, pace = 0.9, consistency = 0.9, aggression = 0.5, r = look.r, g = look.g, b = look.b });
            rivalNet[k] = slot;
            rivalGhost[k] = System.Array.IndexOf(mpGo.Ghosts, pid) >= 0;
            if (rivalGhost[k]) mpAnyGhost = true;
        }
        return field;
    }

    string RacerName(string pid)
    {
        var l = mpNet.Lobby;
        if (l != null) foreach (var s in l.Seats) if (s.PlayerId == pid) return s.Name;
        return "Driver";
    }

    // ChooseGridSlot: the room's grid
    int OnlineGridSlot() => mpSpec ? Mathf.Min(mpGo.Grid.Length, StartGrid.Slots - 1) : Mathf.Max(0, mpNet.Race.MySlot);

    // StartReset: the hold after the fifth light comes from the room's seed, so every phone has the same lights
    double OnlineCountdown() => GridWait + 4 + 0.2 + (mpGo.Seed % 2801) / 1000.0;

    bool RivalIsNet(int i) => online && i < rivalNet.Length && rivalNet[i] >= 0;

    // contact with rival i: never between two racers on other phones (each phone drives its own car); with the player
    // only when neither races as a ghost
    bool NetContact(int i, int j) => !(RivalIsNet(i) && (j < 0 ? (mpSpec || mpGhostMe || rivalGhost[i]) : RivalIsNet(j)));

    // Update, after the physics: the clock to the room's lights, the remote cars from the stream, this car out
    void OnlineFrame()
    {
        if (!online && mpSpec) { SpecLook(); return; }       // screenshots of the viewer's screen on a local race (ShotSpec)
        if (!online || mpNet == null) return;
        if (mpNet.Go != mpGo) { OnlineEnd(); return; }       // the room left the race (closed, or this player removed)
        double now = mpNet.Now;
        // before lights out the race clock follows the room's: raceTime 0 is Countdown before the lights
        if (double.IsNaN(mpLightsLocal) || mpGo.AtUnixMs != mpAtSeen) { mpAtSeen = mpGo.AtUnixMs; mpLightsLocal = mpNet.LocalTime(mpGo.AtUnixMs); }
        // the track is loaded and the car on the grid: tell the room once (the lights wait for every racer)
        if (!mpLoadedSent && !mpSpec && track != null) { mpLoadedSent = true; mpNet.Loaded(); }
        if (!double.IsNaN(mpLightsLocal) && raceTime < Countdown)
            raceTime = System.Math.Min(Countdown, System.Math.Max(0, now - (mpLightsLocal - Countdown)));
        var race = mpNet.Race;
        for (int i = 0; i < rivals.Count && i < rivalNet.Length; i++)
        {
            if (rivalNet[i] < 0 || !race.Pose(rivalNet[i], now, out MpCar c)) continue;
            var d = rivals[i]; var rc = d.car;
            rc.x = c.X; rc.y = c.Y; rc.heading = c.Heading; rc.vx = c.Speed; rc.vy = 0; rc.r = 0;
            rc.delta = c.Steer * 0.35; rc.brake = 0;
            rc.gear = NetGear(rc, c.Speed);
            var near = track.Nearest(rc.x, rc.y, d.idx);
            d.idx = near.idx; d.lateral = near.lateral;
            d.lap = c.Lap; d.progress = c.Progress;
        }
        // a ghost (the room's ghost option): drawn see-through, as it touches nobody (the same look as a penalty
        // rejoin, CarGhost.cs), from the grid on so the look's shaders are ready before the lights
        if (mpGhostMe || mpAnyGhost)
            for (int i = 0; i < rivals.Count && i < rivalNet.Length; i++)
                if (rivalNet[i] >= 0 && (mpGhostMe || rivalGhost[i]) && !(i < rvOn.Length && rvOn[i])) RvLook(i, NetGhostLook);
        if (mpSpec) { SpecFrame(); return; }
        // this phone's car
        if (raceTime < 0.5) return;
        mpOut.X = (float)car.x; mpOut.Y = (float)car.y; mpOut.Heading = (float)car.heading;
        mpOut.Speed = (float)System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        mpOut.Steer = (float)(car.delta / 0.35);
        mpOut.Lap = pLap; mpOut.Progress = (float)LiveProg(0);
        mpOut.Flags = (pRun != null ? MpCar.Pit : 0) | (mpGhostMe ? MpCar.Ghost : 0) | (mpFinishSent ? MpCar.Finished : 0);
        mpNet.SendCar(ref mpOut);
    }

    static int NetGear(FormulaCar c, float v)
    {
        var tops = c.cfg.gearTopSpeeds; double kmh = v * 3.6;
        for (int g = 0; g < tops.Length; g++) if (kmh < tops[g] * 0.92) return g + 1;
        return tops.Length;
    }

    // FinishRace: the time to the room (once)
    void OnlineFinish(double raceSeconds)
    {
        if (!online || mpFinishSent || mpNet == null) return;
        mpFinishSent = true; mpBackToRoom = true;
        mpNet.Finish(raceSeconds, false);
    }

    // the results page was closed (or the room ended the race): back to the room's page
    void OnlineEnd()
    {
        if (!online) return;
        if (mpSpec && model != null) model.gameObject.SetActive(true);
        if (mpSpec && mpCamSave >= 0) camMode = mpCamSave;
        if (mpGhostMe || mpAnyGhost) for (int i = 0; i < rivalNet.Length; i++) if (rivalNet[i] >= 0) RvLook(i, 0f);   // solid again
        online = false; mpSpec = false; mpTagFocus = -1; mpCamSave = -1; mpGo = null; rivalNet = new int[0]; rivalGhost = new bool[0]; mpAnyGhost = false; mpLightsLocal = double.NaN;
        if (mpNet != null && mpNet.Lobby != null) MpScreens.ShowRoom();
        mpNet = null;
    }

    // ---------------------------------------------------------------- watching (a viewer: no car of its own)
    // The viewer's own car waits hidden on the slot behind the last racer (never touched: no contact, no sound of
    // note); the camera follows the chosen racer: chase, far chase, the trackside TV cameras, or from above. The
    // timing tower lists every racer (tap one to follow it); the name tags centre on that car (tagFocus).
    bool mpSpec;                          // this session watches a room's race
    int specCar;                          // the rival followed (index in rivals)
    int specCam;                          // 0 chase, 1 far, 2 TV, 3 above
    // the race entry the HUD's name tags centre on (0 player, i + 1 rivals[i]; -1 player). The Race HUD lane's
    // GameManager.tagFocus reads it once both are on main (RaceHud: tagFocus = online ? mpTagFocus : tagFocus)
    internal int mpTagFocus = -1;
    int mpCamSave = -1;                   // the player's own view, back after watching
    static readonly string[] SpecCamNames = { "CHASE", "FAR", "TV", "ABOVE" };
    static readonly string[] PosText = MakePosText();
    static string[] MakePosText() { var a = new string[41]; for (int i = 0; i < a.Length; i++) a[i] = "P" + i; return a; }
    readonly int[] specOrder = new int[StartGrid.Slots];
    string[] specGap = new string[0]; float specGapT;
    Vector3 specCamPos; bool specCamSet;

    void SpecFrame()
    {
        car.x = gridX; car.y = gridY; car.vx = car.vy = car.r = 0;                 // held in its slot
        SpecLook();
        if (mpNet.Lobby != null && mpNet.Lobby.Phase == MpPhase.Results) OnlineEnd();   // the race is over: the room's results
    }

    void SpecLook()
    {
        if (model != null && model.gameObject.activeSelf) model.gameObject.SetActive(false);
        if (rivals.Count == 0) return;
        specCar = Mathf.Clamp(specCar, 0, rivals.Count - 1);
        mpTagFocus = specCar + 1;
        if (mpCamSave < 0) mpCamSave = camMode;
        camMode = specCam == 2 ? TvMode : specCam == 1 ? 1 : 0;
    }

    // screenshots (DebugShots spec=chase|far|tv|above, speccar=k): the viewer's screen over a local race
    internal void ShotSpec(int view, int carIdx) { mpSpec = true; specCam = Mathf.Clamp(view, 0, 3); specCar = Mathf.Max(0, carIdx); }

    // LateUpdate: the transform the camera follows (the followed racer's car when watching)
    Transform CamTarget()
    {
        if (!mpSpec || rivals.Count == 0 || rivalModels.Count != rivals.Count) return model.transform;
        int i = Mathf.Clamp(specCar, 0, rivals.Count - 1);
        return rivalNear[i] || rivalFar[i] == null ? rivalModels[i].transform : rivalFar[i].transform;
    }

    // LateUpdate: the view from above (true: done)
    bool SpecTopCamera(Transform tr)
    {
        if (!mpSpec || specCam != 3 || rivals.Count == 0) { specCamSet = false; return false; }
        float v = (float)rivals[Mathf.Clamp(specCar, 0, rivals.Count - 1)].car.vx;
        var want = tr.position + Vector3.up * (34f + v * 0.25f) - tr.forward * 12f;
        if (!specCamSet) { specCamPos = want; specCamSet = true; }
        specCamPos = Vector3.Lerp(specCamPos, want, 1f - Mathf.Exp(-Time.deltaTime / 0.25f));
        cam.transform.position = specCamPos;
        cam.transform.LookAt(tr.position + tr.forward * 6f);
        cam.fieldOfView = 50f; cam.nearClipPlane = ChaseNear;
        CockpitBits(false);
        return true;
    }

    // OnGUI instead of the driver's HUD: the timing tower, the views, leave (true: drawn)
    bool SpecGui()
    {
        if (!mpSpec) return false;
        HudInit(); HudLayout();
        int n = rivals.Count;
        for (int i = 0; i < n; i++) specOrder[i] = i;
        for (int i = 1; i < n; i++)                                               // by distance covered (a few cars: insertion sort)
        {
            int k = specOrder[i], j = i - 1;
            while (j >= 0 && rivals[specOrder[j]].progress < rivals[k].progress) { specOrder[j + 1] = specOrder[j]; j--; }
            specOrder[j + 1] = k;
        }
        if (specGap.Length != n) specGap = new string[n];
        if (Time.unscaledTime > specGapT)                                         // gaps, twice a second
        {
            specGapT = Time.unscaledTime + 0.5f;
            double lead = n > 0 ? rivals[specOrder[0]].progress : 0, lap = RefLap();
            for (int p = 0; p < n; p++)
            {
                int i = specOrder[p];
                double g = (lead - rivals[i].progress) * lap;
                specGap[i] = p == 0 ? "LAP " + Mathf.Clamp(rivals[i].lap, 1, raceLaps) + "/" + raceLaps
                    : g >= lap ? "+" + (int)((lead - rivals[i].progress)) + " LAP" : "+" + g.ToString("0.0");
            }
        }
        // the tower
        float rowH = S(19), w = S(170), x = hudL, y = hudT;
        Panel(new Rect(x, y, w, rowH * n + S(8)));
        for (int p = 0; p < n; p++)
        {
            int i = specOrder[p];
            var r = new Rect(x + S(4), y + S(4) + p * rowH, w - S(8), rowH);
            bool on = i == specCar;
            if (on) GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true, 0, new Color(1f, 1f, 1f, 0.14f), 0, S(5));
            var who = rivals[i].who;
            TF(new Rect(r.x + S(4), r.y, S(22), r.height), PosText[Mathf.Min(p + 1, 40)], UiKit.Black, 8f, Color.white);
            GUI.DrawTexture(new Rect(r.x + S(27), r.y + S(5), S(3), r.height - S(10)), white, ScaleMode.StretchToFill, true, 0, new Color(who.r, who.g, who.b), 0, 0);
            TF(new Rect(r.x + S(34), r.y, S(80), r.height), who.name, UiKit.Semi, 8f, on ? Color.white : new Color(0.85f, 0.88f, 0.92f));
            TF(new Rect(r.x, r.y, r.width - S(4), r.height), specGap[i] ?? "", UiKit.Semi, 7.5f, HudGrey, TextAnchor.MiddleRight);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { specCar = i; specCamSet = false; tvCur = -1; }
        }
        // the views and leave
        float bw = S(64), bh = S(28), bx = hudR - 4 * (bw + S(6)) + S(6), by = hudB - bh;
        for (int k = 0; k < 4; k++)
            if (PillBtn(new Rect(bx + k * (bw + S(6)), by, bw, bh), SpecCamNames[k], null, HudAccent, specCam == k)) { specCam = k; specCamSet = false; tvCur = -1; }
        if (PillBtn(new Rect(hudR - S(92), hudT, S(92), bh), "LEAVE", null, HudAccent))
        {
            var net = mpNet;
            OnlineEnd();
            if (net != null) { net.Leave(); MpScreens.OpenBrowser(); }
        }
        TF(new Rect(hudR - S(240), hudT, S(140), bh), "WATCHING", UiKit.Black, 9f, HudAccent, TextAnchor.MiddleRight);
        return true;
    }
}
