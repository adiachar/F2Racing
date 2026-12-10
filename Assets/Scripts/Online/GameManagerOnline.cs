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

public partial class GameManager
{
    bool online;                         // this session is a room race
    MpRoomsNet mpNet;                    // the room (Mp.Rooms) while online
    MpRaceGo mpGo;                       // the race the room started
    bool mpGoPending;                    // GO came: start the session at the next frame
    int[] rivalNet = new int[0];         // rival k -> slot in the race stream (-1: an AI car)
    bool[] rivalGhost = new bool[0];     // rival k races as a ghost (no contact)
    bool mpGhostMe, mpFinishSent, mpBackToRoom;
    double mpLightsLocal = double.NaN;   // lights out on MpRoomsNet.Now's clock
    MpCar mpOut;

    MpRoomsNet mpHooked;                 // the rooms object whose GO this listens to (made when a multiplayer screen opens)

    void OnlineGo()
    {
        var r = mpHooked;
        if (r == null || r.Go == null || r.Lobby == null || r.Lobby.IAmViewer || r.Race.MySlot < 0) return;  // viewers: MpWatch (later)
        mpNet = r; mpGo = r.Go; mpGoPending = true;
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
        mpFinishSent = false; mpBackToRoom = false;
        mpGhostMe = System.Array.IndexOf(mpGo.Ghosts, Mp.Account.PlayerId) >= 0;
    }

    // SetupRivals: one rival for every other racer on the room's grid (their names, the made-up teams' colours)
    int OnlineRivalCount() => Mathf.Clamp(mpGo.Grid.Length - 1, 0, StartGrid.Slots - 1);

    System.Collections.Generic.List<DriverProfile> OnlineField(int count)
    {
        var field = new System.Collections.Generic.List<DriverProfile>(count);
        rivalNet = new int[count]; rivalGhost = new bool[count];
        int me = mpNet.Race.MySlot;
        for (int k = 0; k < count; k++)
        {
            int slot = k < me ? k : k + 1;
            string pid = mpGo.Grid[slot];
            var look = DriverProfile.Grid[slot % DriverProfile.Grid.Length];
            field.Add(new DriverProfile { name = RacerName(pid), team = look.team, pace = 0.9, consistency = 0.9, aggression = 0.5, r = look.r, g = look.g, b = look.b });
            rivalNet[k] = slot;
            rivalGhost[k] = System.Array.IndexOf(mpGo.Ghosts, pid) >= 0;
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
    int OnlineGridSlot() => Mathf.Max(0, mpNet.Race.MySlot);

    // StartReset: the hold after the fifth light comes from the room's seed, so every phone has the same lights
    double OnlineCountdown() => GridWait + 4 + 0.2 + (mpGo.Seed % 2801) / 1000.0;

    bool RivalIsNet(int i) => online && i < rivalNet.Length && rivalNet[i] >= 0;

    // contact with rival i: never between two racers on other phones (each phone drives its own car); with the player
    // only when neither races as a ghost
    bool NetContact(int i, int j) => !(RivalIsNet(i) && (j < 0 ? (mpGhostMe || rivalGhost[i]) : RivalIsNet(j)));

    // Update, after the physics: the clock to the room's lights, the remote cars from the stream, this car out
    void OnlineFrame()
    {
        if (!online || mpNet == null) return;
        if (mpNet.Go != mpGo) { OnlineEnd(); return; }       // the room left the race (closed, or this player removed)
        double now = mpNet.Now;
        // before lights out the race clock follows the room's: raceTime 0 is Countdown before the lights
        if (double.IsNaN(mpLightsLocal)) mpLightsLocal = mpNet.LocalTime(mpGo.AtUnixMs);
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
        // this phone's car
        if (raceTime < 0.5) return;
        mpOut.X = (float)car.x; mpOut.Y = (float)car.y; mpOut.Heading = (float)car.heading;
        mpOut.Speed = (float)System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy);
        mpOut.Steer = (float)(car.delta / 0.35);
        mpOut.Lap = pLap; mpOut.Progress = (float)(pLap + (double)System.Math.Max(idx, 0) / track.N - pitLoss / RefLap());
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
        online = false; mpGo = null; rivalNet = new int[0]; rivalGhost = new bool[0]; mpLightsLocal = double.NaN;
        if (mpNet != null && mpNet.Lobby != null) MpScreens.ShowRoom();
        mpNet = null;
    }
}
