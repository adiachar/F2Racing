// PreRace.cs — the cinematic before a race start, built around the player's driver (F1 25 / GT7 style), another part
// of GameManager (a partial class; the cinematic itself is the nested PreRace class). Any tap skips it.
// Setting "Race start" (Settings > GAME, saved as "preRace", same values as the old "Race intro" On / Short / Off):
//   Full (default): the pit lane, the run down the grid and the formation lap (GameManagerFormation.cs), then the lights
//   Short: engine start in the cockpit and the grid, then the lights          Off: straight to the lights
// The circuit tour first (Adi, Dec 17: "aerial and cinematic shots of the whole racetrack" in every mode, the
// commentators telling the circuit's story over them, skippable), Full and Short (Off: none):
//  T1. the whole lap from high above, looking down steeply (64 -> 58 degrees: no horizon, so never the world's edge),
//      turning slowly and pushing in; the lap draws itself on in the brand red (one mesh, one draw call: TourLine),
//      then fades. The circuit's name. (Short: this shot only.)
//  T2. a helicopter run along the start straight towards turn one, from its outside
//  T3. the showcase corner from the air (FlyCorner, below), with the circuit's year (opened / first race) and nickname
//  T4. a fast low drone run through the last few hundred metres of the lap (quicker on the straights, slower in the
//      bends, banking into them), ending behind the grid, where the next shot picks up.
//  The commentators' history and fact lines for the circuit play over it (Commentary.cs: TourEnd; Tools/Voice).
// Full, on a circuit with a pit lane (Adi's shot list, Dec 8):
//  1. two drone shots (wide, eased drift): high over the showcase corner (the longest sustained bend in the second half
//     of the lap), then down over the start straight onto the pit lane: every car stands in its team's pit box on the
//     working lane, OUTSIDE the garages (PitLayout: a team's two cars side by side, nose down the lane, the first in grid
//     order on the lane side; a lone car in the middle of its box; the player's car on the garage side of his box).
//     Their physics stays held on the grid: they are drawn there only (RivalBox, GameManager's draw).
//  2. three rival drivers getting ready (Adi: "random ... any team driver", "not the only driver here"): three of the
//     lane-side cars, picked at random every race, each with one moment of ~2.6 s (helmets on, no faces): talking with
//     his race engineer beside his car (a two-shot from the fast lane's side: FilmActor talk / nod, BodyClear), leaning on his
//     car with both hands on the halo and his head bowed (the climb clip held where the hands are on the halo), climbing
//     in (the climb clip, from his car's front quarter). His car is shown by a stand-in with its own driver model
//     switched off (the merged rival car has its driver baked into the body): the player's full car (MakePlayerCar)
//     in his livery, built once for the film; the rival's own models are hidden while it stands in.
//  3. the player's driver (People.cs rig, the menu driver's look) walks out of the garage to his car (wide from the fast
//     lane, then from inside the garage over his shoulder), stands at the cockpit edge, puts his helmet on, climbs in
//     (People "DClimbR" / "DClimbL", Tools/Anim/climb.py) and a dip to black, his eyes: the visor comes down, ignition,
//     the engine catches with two blips.
//  4. the pit lane opens: the field pulls out one by one from the front (downstream box first, the lane-side car of a
//     box before the garage-side one, DRel apart): each swings out onto the fast lane (a smootherstep over 8 m + 2.6 m
//     per m across, ~4 m/s2 to the 80 km/h limiter) and on down the lane; wide from over the fast lane past the first
//     box, back up the row. Then behind his car as it pulls out after the car in front. Every pose is a function of the
//     field's clock (no physics); Tools/PitOut checked it clear of every car and tyre stack (>= 0.17 m).
//  5. a dip to black: every car in its grid slot; the camera runs down the grid from the front row to his car, every
//     driver's full name over his car (left and right as it passes), and settles on his car. Then the starting-tyres
//     card (TyrePit.cs), the formation lap (skippable) and the lights.
//  Without a pit lane (or a box layout that does not fit): the drones, the driver walks up to his car on the grid, the
//  cockpit, the run down the grid, the formation lap.
// While it runs the race clock is held at 0 (GameManagerStart: StartInput / StartAfterStep / PreRaceRevs), so every car
// stays held on its brakes in its slot and the lights wait. The HUD is replaced by F1-TV lower-third captions, a "TAP TO
// SKIP" hint and thin letterbox bars. The view mode (camMode) is set per shot (TV for the outside shots: rival detail by
// zoom, no car cull, the sound heard from the camera; cockpit for the onboard: the full car model) and given back at the end.
// Cost: the player's driver rig, two rigs for the rival moments, one stand-in car and the contact shadows, created in
// PreRaceBegin and destroyed in Finish (played out, skipped, a restart or an error); nothing of it runs in the race.
// Nothing allocates per frame (captions and name tags are built once).
// Shot mode (DebugShots.cs): ?intro=t1,t2,... freezes the cinematic at those times (s), one frame each (the rival
// moments always pick the same drivers there); times past its end show the formation lap (GameManagerFormation.cs).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    // ---------------------------------------------------------------- setting, state, hooks
    static readonly string[] PreRaceNames = { "Full", "Short", "Off" };
    int preRaceIdx;                         // 0 full (garage + formation lap), 1 short (cockpit + grid), 2 off ("preRace")
    bool shotIntro; float shotIntroT = -1f; // shot mode: intro=... given / the time it is frozen at (-1 = not yet)
    PreRace intro; float introPostFade;     // the running intro (null = none); black fading out after a skip

    bool PreRaceHold => intro != null;                              // race clock held, cars on their brakes (GameManagerStart)
    float PreRaceThrottle => intro != null ? intro.Throttle : 0f;  // the engine-start blips (grid revs)
    bool PreRaceCarPosed => intro != null && intro.Posed;           // the car is in its pit box / the pit lane: no physics step (GameManager.Update)
    // GameManager.Update, the rivals' draw: rival i drawn in its team's pit box, or on its way out of it, while the player's
    // car is in the pits (its physics stays on the grid: a pose for the picture only); roll: m it has driven (wheels),
    // steer: its front wheels' angle (rad)
    bool PreRaceRivalBox(int i, out double x, out double y, out double h, out float roll, out float steer)
    {
        if (intro != null) return intro.RivalBox(i, out x, out y, out h, out roll, out steer);
        x = y = h = 0; roll = steer = 0f; return false;
    }

    // StartSession, after the car is reset: the intro, if this is a race start and the setting wants it; practice and
    // qualifying (no grid start, not the playground): the circuit tour alone, the game held under it (Adi, Dec 18: "aerial
    // cinematic shots should be there for all type of races")
    void PreRaceBegin()
    {
        PreRaceAbort();
        bool race = GridStart && !qualiSession;
        if ((!race && playground) || car == null || model == null || cam == null || track == null || track.N < 8) return;
        if (shotFreeze && !shotIntro) return; // screenshot mode: only when asked for (intro=...)
        // the garages' film crews, built here before the race (no race frame bakes them): the film uses them, and in the race the
        // other teams' front crews stand out while he drives the pit lane (PitGarage.PitView), the intro on or off
        if (race && PitLaneOn) PitGarage.FilmPrepare();
        int mode = shotIntro ? 0 : preRaceIdx;
        if (mode >= 2) return;
        bool fullAfter = race && mode == 0; // (a race in Full: the starting tyres, then the formation lap)
        try
        {
            if (race) FilmCarNow(); // the full car for the film (on Low / Medium the light car's holes showed up close: Adi, Dec 12)
            var p = new PreRace(this, mode == 0, !race);
            if (p.Valid) { intro = p; if (!race) tourTalkSerial = startSerial; }
            else { p.Finish(); if (fullAfter) FormAfterTyres(); }
        }
        catch (System.Exception e) { Debug.LogWarning("PreRace: " + e.Message); PreRaceAbort(); if (fullAfter) FormAfterTyres(); }
    }
    int tourTalkSerial = -1;                                         // the start whose tour alone the commentators talk over (Commentary.cs)
    bool PreTourFreeze => intro != null && intro.TourOnly;          // the tour alone: the game held (GameManager.Update: no time passes)

    // StartReset (any new start): a running intro is dropped at once
    void PreRaceAbort() { var p = intro; intro = null; if (p != null) p.Finish(); }

    // GameManager.LateUpdate, first thing: true = the intro placed the camera this frame
    bool PreRaceCamera()
    {
        if (intro == null) { if (introPostFade > 0f) introPostFade -= Mathf.Min(Time.unscaledDeltaTime, 0.05f); return false; }
        try { return intro != null && intro.Frame(); }
        catch (System.Exception e) { Debug.LogWarning("PreRace: " + e.Message); PreRaceAbort(); return false; }
    }

    // GameManager.OnGUI, before the HUD: true = the intro drew the screen (no HUD). After a skip: the picture comes
    // back out of black under the HUD.
    bool PreRaceGui()
    {
        if (intro == null)
        {
            if (introPostFade > 0f && Event.current.type == EventType.Repaint)
                UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, Mathf.Clamp01(introPostFade / PreRace.SkipFade)));
            return false;
        }
        try { intro.Gui(); } catch (System.Exception e) { Debug.LogWarning("PreRace GUI: " + e.Message); }
        return true;
    }

    // shot mode: freeze the intro at t seconds (DebugShots.cs); a time before the formation lap after one: the
    // cinematic again from the start (the car back in its pit box)
    internal float ShotIntroLen => intro != null ? intro.Total : 0f; // (audit=: PoseAudit.cs)
    internal void ShotIntro(float t)
    {
        shotIntroT = Mathf.Max(0f, t);
        if (form != null && formShotBase >= 0f && shotIntroT < formShotBase) { FormAbort(true); PreRaceBegin(); }
        else if (intro != null && intro.BackToBox(shotIntroT)) PreRaceBegin(); // (an earlier time than the cut to the grid)
    }

    // ---------------------------------------------------------------- the intro
    sealed class PreRace
    {
        public const float SkipFade = 0.3f;
        enum K { FlyCorner, FlyGrid, FlyPits, Garage, GridWalk, Edge, Cockpit, GridTv, Climb, Vig, Walk2, LaneOut, PlayerOut, GridRun, TourMap, TourStraight, TourLow }
        sealed class Cap { public string eyebrow, title, sub, block; public float from; public Color edge; } // edge: the title bar's colour edge (alpha 0: the accent)
        struct Shot { public K k; public float t0, dur; public Cap cap; public int arg; }

        // timings (s)
        const float DFlyCorner = 2.4f, DFlyGrid = 2.6f, DGarage = 2.2f, DGridWalk = 2.8f, DEdge = 4.4f, DCockpit = 3.8f;
        const float DFlyPits = 3.0f, DVig = 2.6f, DBoxWalk = 3.2f, DWalk2 = 2.0f, DLaneOut = 5.0f, DPlayerOut = 4.6f; // (full, with a pit lane)
        const float DTourMap = 6.2f, DTourStraight = 4.4f, DTourCorner = 4.2f, DTourLow = 4.8f; // the circuit tour
        const float WalkV = 1.38f;          // m/s, the garage walk at most
        const float TvMain = 2.4f, Handover = 1.6f;
        const float Ign = 1.1f;             // ignition, from the start of the onboard shot
        const float DipHalf = 0.28f;        // the dip to black between the cockpit edge (or the climb in) and the onboard
        const float ClimbHold = 0.25f;      // the climb's last pose (seated, hands on the wheel) held into the dip
        const float WalkLead = 0.6f;        // he is already walking as the grid-walk shot opens
        const float WalkTime = DGridWalk + WalkLead - 0.45f; // ... and stops at the cockpit just before its end
        // the field in its pit boxes (PitLayout): q = m from the box's centre line towards the garage, of the car's origin;
        // along = the origin's place along the box from its middle (the car's body centred in the box lines). Two cars of
        // a team stand 0.76 m apart, the garage-side one 0.19 m clear of the tyre sets at the garage front (PitGarage.Lane)
        const double QLaneCar = -1.12, QGarageCar = 1.5, QLone = 0.25, BoxAlong = -0.45;
        // the pull-out: a car every DRel s from the front, AccOut (m/s2) to the limiter; the swing onto the fast lane takes
        // SwingK0 + SwingK1 m per m across (a smootherstep: radius >= 15 m). Tools/PitOut/pitout.py checks the clearances
        const float DRel = 1.1f, AccOut = 4f, LaneLead = 0.6f; // (LaneLead: the first car moves this long into the lane shot)
        const double SwingK0 = 8, SwingK1 = 2.6;
        // the run down the grid: m/s, the ease at each end, the hold on the front row before it moves, the settle on his car (s)
        const float RunV = 12f, RunEase = 0.8f, RunLead = 0.9f, RunSettle = 2.2f;
        static readonly Color HelmetCol = new Color(1f, 0.82f, 0.18f); // the player's helmet (CarModel.PlayerHelmet)
        static readonly int DashId = Shader.PropertyToID("_Dash"), LedId = Shader.PropertyToID("_Led");

        readonly GameManager g;
        readonly List<Shot> shots = new List<Shot>();
        readonly int userCam; readonly bool crane, full;
        readonly bool tourOnly;             // practice / qualifying (no grid start): the circuit tour alone, the game held under it (Adi, Dec 18)
        float T, total, skipT; bool skipping, finished, cranked, buzzed, ledsCleared;
        float ignAt = -1f, walkStart, walkTime, edgeEnd = -1f, dipAt = -1f; // dipAt: the cut into the onboard (a dip to black)
        public bool Valid => shots.Count > 0;
        // the pit lane (full, with a pit lane): every car in its box, then on its way out, until the cut to the grid
        readonly bool pits; readonly int bay; readonly PitLane lane;
        bool posed;                         // the player's car on its pit path (no physics) until the cut to the grid
        readonly int nr;                    // rivals; car k = rival k, car nr = the player's
        double[] oU, oQ, oSw; float[] oRel; // car k: its origin's lane distance and q in its box, its swing length, its release (field clock)
        double uFront, qFront, uBack;       // the box that leaves first (the furthest down the lane): its cars' u, its centre's q; the last box's u
        float laneT0 = -1f, playerT0 = -1f, rcPlayer0, cutAt = -1f, moveAt = -1f; // the field clock's shots; the cut to the grid; the lane opens
        public bool Posed => posed;
        public bool BackToBox(float t) => pits && !posed && cutAt > 0f && t < cutAt; // shot mode: the car has left its box already
        public float Total => total;
        public float TourEnd => tourEnd;    // the circuit tour's end on the cinematic's clock (-1: no tour); Commentary.cs
        // the commentary (Commentary.cs): the cinematic's clock, the moment the pit lane opens (-1: none), its kind
        public float Now => T;
        public float ReleaseAt => moveAt;
        public bool Pits => pits;
        public bool Full => full;
        public bool TourOnly => tourOnly;
        // rival i in its box or on its way out (GameManager.Update, before this frame's Frame: at the time it will show)
        public bool RivalBox(int i, out double x, out double y, out double h, out float roll, out float steer)
        {
            x = y = h = 0; roll = steer = 0f;
            if (!posed || finished || oU == null || i < 0 || i >= nr) return false;
            float t = g.shotIntro ? T : T + Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            OutPose(i, RClock(t), g.rivals[i].car.cfg.wheelbase, out x, out y, out h, out _, out _, out double st, out double d);
            roll = (float)d; steer = (float)st;
            return true;
        }

        // the field
        readonly double playerS, playerLat, cornerS; readonly float cornerSign;
        Vector3 outer;                               // the player's car: its side away from the field (flat); in the pit box: the garage side
        readonly Color suit, trimCol; readonly string tapTxt;
        // the garage
        readonly bool bayOk; readonly Vector3 bc, bg, bf; readonly float gd;
        // the driver's rig (the menu driver's look and stance, MenuStudio.cs)
        GameObject root; People.Rig rig; People.Blobs blob;
        readonly People.PoseBuf pa = new People.PoseBuf(), pb = new People.PoseBuf();
        Vector3 rigPos; bool rigShown; int calfR = -1;
        int climbR = -1, climbL = -1; float climbT0 = -1f; // his climb into the car (People "DClimbR" / "DClimbL"; -1: none)
        int leanR = -1, leanL = -1; // a rival's lean on his halo (People "DLeanR" / "DLeanL"; -1: the climb's first grip)
        // the helmet he carries and puts on (null: the helmet is part of the rig from the start)
        Transform helm; MeshRenderer helmMr; Quaternion helmFrameInv; Vector3 helmCentre; bool helmWorn, carried; Vector3 lastCarryC; BodyClear clear;
        const float HelmR = 0.145f, GripUp = 0.10f, GripFwd = 0.06f, PutOnLen = 1.35f;
        // things changed on the car (given back at the end)
        readonly List<SkinnedMeshRenderer> hiddenDrivers = new List<SkinnedMeshRenderer>();
        readonly List<SteeringWheel> darkWheels = new List<SteeringWheel>(); readonly List<Texture> darkTex = new List<Texture>();
        CarModel dmFor; SkinnedMeshRenderer dmR;
        // the rival moments (Vig shots): which rival, what he does (talk with his engineer, lean on his car, climb in)
        const int VTalk = 0, VLean = 1, VClimb = 2;
        int nVig; readonly int[] vigRival = new int[3], vigKind = new int[3]; readonly Cap[] vigCap = new Cap[3];
        int vigOn = -1;                              // the moment set up now (-1 none)
        FilmActor vD, vE; People.Blobs vBlob;        // the rival driver (helmet on), his race engineer (headset)
        // his own crew, lined up at the garage front (PitGarage's film spots): they watch him walk out to his car
        FilmActor[] own; People.Blobs ownBlob; Vector3[] ownAt; float[] ownFold; bool ownShown;
        CarModel vCar;    // the stand-in car (the player's light car, its driver switched off)
        Vector3 vO, vF, vS; float vSide;             // the stand-in car: ground point, forward, the side he stands on (towards the fast lane); +1 = its right
        // the run down the grid (GridRun): the car in each slot (-1 the player), the name tags (built once)
        int[] slotCar; string[] tagName, tagPos; Color[] tagCol; float[] tagW, tagPW; float tagWFor = -1f;
        float runTravel; double runS0, runS1;
        // the circuit tour (TourBuild): the lap from above (look point at the start / end, distance, yaw, pitch), the far
        // plane it needs, the lap's line; the straight run; the low run's distance along the lap per time step
        float tourEnd = -1f, farWas = -1f; int maskWas; bool farSet;
        Vector3 mapMidA, mapMidB; float mapDA, mapDB, mapYaw, mapFarA, mapFarB, mapNearA, mapNearB;
        GameObject mapGo; Mesh mapMesh; Material mapMat; MeshRenderer mapMr; Color32[] mapCol; int mapM; float mapShown = -1f;
        double strA, strB, strLook; float strSide;
        float[] lowS; double lowBase;
        string tourLabel, tourYear, tourNick;

        public PreRace(GameManager owner, bool fullMode, bool tourOnlyMode = false)
        {
            bool shortMode = !fullMode; full = fullMode; tourOnly = tourOnlyMode;
            g = owner; userCam = g.camMode == TvMode ? TvMode : Mathf.Clamp(g.camMode, 0, 3); crane = !full && (userCam == 0 || userCam == 1); // (full: the formation lap's own shots follow)
            var tk = g.track;
            int slot = g.playerSlot, cars = g.rivals.Count + 1;
            nr = g.rivals.Count;
            playerS = StartGrid.SlotS(tk, slot); playerLat = StartGrid.SlotLat(tk, slot);
            TrackAt(playerS, out _, out Vector3 slotN, out _);
            outer = slotN * (playerLat >= 0 ? 1f : -1f);
            cornerS = ShowcaseCorner(tk, out cornerSign);

            // the player: livery (as SessionStarted gives the car), suit colours, names
            bool season = g.InSeasonRound;
            Livery liv = PlayerSuit.Current; // (PlayerSuit.ForSession has just set it for this session: the team's in a career round)
            suit = liv.primary; trimCol = Trim(liv);
            MenuProfile.Load();
            string driver = MenuProfile.Name, num = MenuProfile.NumStr;
            string team = season && Season.Data.team >= 0 && Season.Data.team < Season.Teams.Count ? Season.Teams[Season.Data.team] : liv.name;
            tapTxt = UiKit.Caps("Tap to skip");

            // the team's garage (the player's pit box)
            try
            {
                var pc = g.pitCrew;
                if (pc != null && Trackside.Bays.Count > 0)
                {
                    int b = pc.PlayerBay; bay = b;
                    if (b >= 0 && b < Trackside.Bays.Count)
                    {
                        var pbay = Trackside.Bays[b];
                        bc = pbay.centre; bg = Flat(pbay.side); bf = Flat(pbay.fwd); gd = pbay.garageDist;
                        bayOk = pbay.side.sqrMagnitude > 0.25f && gd > 1f && gd < 40f;
                    }
                }
            }
            catch (System.Exception) { bayOk = false; }
            // full: every car starts in its team's pit box when the circuit has a pit lane and the boxes take the field
            // (else on the grid, as before)
            lane = Lane;
            pits = !tourOnly && full && bayOk && g.PitLaneOn && g.pitCrew != null && lane != null && bay >= 0 && bay < lane.bayU.Length;
            int[] bayOf = null; bool[] laneCar = null;
            if (pits)
            {
                try { pits = PitLayout(out bayOf, out laneCar); }
                catch (System.Exception e) { Debug.LogWarning("PreRace: no pit layout (" + e.Message + ")"); pits = false; }
                if (pits)
                {
                    posed = true; PoseOwn();
                    outer = Flat(bg - bf * Vector3.Dot(bg, bf)); // the driver comes from the garage side
                }
            }

            // captions (built once: nothing is formatted per frame)
            float km = (float)(tk.length / 1000.0);
            int round = season ? Mathf.Clamp(Season.Data.round, 0, Season.GpNames.Length - 1) : 0;
            string session = season ? "Round " + (round + 1) + "  ·  " + Season.GpNames[round]
                           : g.sessionMode == MenuUI.ModeWeekend ? "Race weekend" : "Quick race";
            string circuit = g.mapIdx >= 0 && g.mapIdx < MapNames.Length ? MapNames[g.mapIdx] : "Circuit";
            string lenLaps = km.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " km  ·  " + g.raceLaps + " laps";
            if (tourOnly)
            {
                session = (g.qualiSession ? "Qualifying" : "Practice") + (season ? "  ·  Round " + (round + 1) : "");
                lenLaps = km.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " km"
                        + (g.quali != null ? "  ·  " + Mathf.RoundToInt((float)(g.quali.length / 60.0)) + " min" : "");
            }
            string pole = slot == 0 || g.rivals.Count == 0 ? driver : FullName(g.rivals[0].who.name);
            string poleTeam = slot == 0 || g.rivals.Count == 0 ? team : g.rivals[0].who.team;
            string gridP = "P" + (slot + 1);
            var capCircuit = new Cap { eyebrow = session, title = circuit, sub = lenLaps };
            var capPole = new Cap { eyebrow = "Starting grid", title = "Pole  ·  " + pole, sub = poleTeam };
            var capDriver = new Cap { eyebrow = "Driver", title = driver, sub = team + "  ·  Grid " + gridP, block = "#" + num };
            var capGrid = new Cap { eyebrow = "On the grid", title = "Starts " + gridP + " of " + cars, sub = Weather.TyreName(g.carSet) + " tyres  ·  " + Weather.Names[Mathf.Clamp(Weather.Index, 0, Weather.Names.Length - 1)] };
            bool tour = false;
            try { tour = TourBuild(); } catch (System.Exception e) { Debug.LogWarning("PreRace: no circuit tour (" + e.Message + ")"); TourDestroy(); tour = false; }
            if (tour) capCircuit.from = 1.1f; // (as the lap starts to draw)
            var capHist = tour && tourYear != null ? new Cap { eyebrow = "History", title = tourLabel + "  ·  " + tourYear, sub = tourNick, from = 0.5f } : null;
            var capStart = new Cap { eyebrow = session, title = shortMode && !tour ? circuit : "Race start", sub = shortMode ? lenLaps : g.raceLaps + " laps  ·  " + (km * g.raceLaps).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " km" };
            var capPit = new Cap { eyebrow = "Pit lane open", title = "Reconnaissance lap", sub = "Pit limiter  ·  80 km/h" };

            // the driver himself (the People models; none = no shots on foot)
            bool rigOk = false;
            if (!shortMode && !tourOnly)
            {
                try
                {
                    if (People.Ready)
                    {
                        root = new GameObject("PreRace");
                        var hm = People.DriverBody >= 0 ? People.DriverHelmet(0) : null;
                        rig = new People.Rig(root.transform, People.DriverBody >= 0 ? People.DriverBody : 0, hm != null ? People.GBare : People.GHelmet, "PlayerDriver"); // (People2's race-suited driver when there is one)
                        rig.SetLod(0);
                        if (hm != null)
                        {
                            var hg = new GameObject("PlayerHelmet"); hg.transform.SetParent(rig.go.transform, false); hg.layer = rig.go.layer;
                            hg.AddComponent<MeshFilter>().sharedMesh = hm;
                            helmMr = hg.AddComponent<MeshRenderer>(); helmMr.sharedMaterial = People.MatOf(People.DriverBody);
                            helmMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; helmMr.receiveShadows = false;
                            helmMr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; helmMr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                            helm = hg.transform; helmCentre = hm.bounds.center; helmWorn = false;
                            var body = People.bodies[People.DriverBody];
                            helmFrameInv = Quaternion.Inverse(Quaternion.LookRotation(body.headFwd, body.headUp));
                        }
                        // The current helmet-on body has no separate helmet prop. It still needs arm clearance.
                        var smr0 = rig.go.GetComponent<SkinnedMeshRenderer>();
                        if (smr0 != null && smr0.sharedMesh != null && smr0.sharedMesh.isReadable) clear = new BodyClear(rig, smr0.sharedMesh);
                        Dress(rig, liv, helmMr);
                        for (int j = 0; j < People.NJ; j++) if (People.Parent[j] == People.JThighR) { calfR = j; break; }
                        blob = new People.Blobs(root.transform, 1, "PlayerDriverShadow");
                        rig.Show(false); blob.Show(false); rigShown = false;
                        rigOk = true;
                        climbR = People.Clip("DClimbR"); climbL = People.Clip("DClimbL");
                        leanR = People.Clip("DLeanR"); leanL = People.Clip("DLeanL");
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("PreRace: no driver rig (" + e.Message + ")"); DestroyRig(); rigOk = false; }
            }
            // the pit lane full (Adi, Dec 12): every garage's film dressing and crews (PitGarage.Film), his own crew
            // the tour alone: every garage's crews at work too, seen from the air (Adi, Dec 18: "it feels like there is no people")
            if (pits || (tourOnly && tour)) { PitGarage.FilmPrepare(); PitGarage.Film = true; PitGarage.FilmOwnBay = -1; }
            if (pits)
            {
                if (rigOk) { try { CrewBuild(liv); } catch (System.Exception e) { Debug.LogWarning("PreRace: no crew (" + e.Message + ")"); CrewDestroy(); } }
            }
            // three rivals getting ready (pits): their stand-in car and two rigs
            if (pits && rigOk)
            {
                try { VigBuild(bayOf, laneCar, slot); }
                catch (System.Exception e) { Debug.LogWarning("PreRace: no rival moments (" + e.Message + ")"); VigDestroy(); nVig = 0; }
            }
            if (full && !tourOnly) BuildTags(slot, driver);

            // the running order: the circuit tour (Full: four shots, Short: the lap from above), then the start itself
            if (tour)
            {
                Add(K.TourMap, DTourMap, capCircuit);
                if (full) { Add(K.TourStraight, DTourStraight, null); Add(K.FlyCorner, DTourCorner, capHist); Add(K.TourLow, DTourLow, null); }
                tourEnd = total;
            }
            if (tourOnly) { } // (no start: the tour fades into his car where it stands)
            else if (pits)
            {
                if (!tour) Add(K.FlyCorner, DFlyCorner, capCircuit);
                Add(K.FlyPits, DFlyPits, capPole);
                for (int v = 0; v < nVig; v++) Add(K.Vig, DVig, vigCap[v], v);
                if (rigOk) { Add(K.Garage, DBoxWalk, capDriver); Add(K.Walk2, DWalk2, null); Add(K.Edge, DEdge, null); AddClimb(); }
                else capDriver.from = 0.9f;
                Add(K.Cockpit, DCockpit, rigOk ? null : capDriver);
                Add(K.LaneOut, DLaneOut, capPit); Add(K.PlayerOut, DPlayerOut, null);
                AddGridRun(capGrid);
            }
            else
            {
                if (!shortMode)
                {
                    if (!tour) Add(K.FlyCorner, DFlyCorner, capCircuit);
                    Add(K.FlyGrid, DFlyGrid, capPole);
                    if (rigOk && bayOk) Add(K.Garage, DGarage, capDriver);
                    if (rigOk) { Add(K.GridWalk, DGridWalk, bayOk ? null : capDriver); Add(K.Edge, DEdge, null); AddClimb(); }
                }
                if (shortMode || !rigOk) capDriver.from = 0.9f; // over the onboard: after the visor is down
                Add(K.Cockpit, DCockpit, shortMode || !rigOk ? capDriver : null);
                if (full) AddGridRun(capGrid);
                else Add(K.GridTv, TvMain + (crane ? Handover : 0f), capStart);
            }
            walkTime = WalkTime;
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i];
                if (s.k == K.Cockpit) { ignAt = s.t0 + Ign; if (i > 0 && (shots[i - 1].k == K.Edge || shots[i - 1].k == K.Climb)) dipAt = s.t0; }
                if (s.k == K.Edge) edgeEnd = s.t0 + s.dur;
                if (s.k == K.Climb) climbT0 = s.t0;
                if (s.k == K.GridWalk && !pits) walkStart = s.t0 - WalkLead;
                if (s.k == K.Garage && pits) { walkStart = s.t0 - 0.3f; walkTime = DBoxWalk + DWalk2 + 0.3f - 0.45f; }
                if (s.k == K.LaneOut) { laneT0 = s.t0; moveAt = s.t0 + LaneLead; }
                if (s.k == K.PlayerOut) playerT0 = s.t0;
                if (s.k == K.GridRun && pits) cutAt = s.t0;
            }
            // the cut behind his car: as the car in front of him pulls away, or (his box among the first) where the lane
            // shot left the field
            if (pits && laneT0 >= 0f && playerT0 >= 0f) rcPlayer0 = Mathf.Max(oRel[nr] - DRel + 0.2f, playerT0 - laneT0 - LaneLead);
        }

        // ---------------------------------------------------------------- the pit boxes and the way out
        // every car in its team's box: the player on the garage side of his (he walks out to it), his team-mate on the lane
        // side; elsewhere the team's first in grid order on the lane side, a lone car in the middle of its box. false: the
        // boxes do not take this field (a rival without a box, three in one, a box too near the lane's ends)
        bool PitLayout(out int[] bayOf, out bool[] laneCar)
        {
            int nb = System.Math.Min(lane.bayU.Length, Trackside.Bays.Count);
            bayOf = new int[nr + 1]; laneCar = new bool[nr + 1];
            if (bay < 0 || bay >= nb) return false;
            var cnt = new int[nb]; var first = new int[nb];
            for (int b = 0; b < nb; b++) first[b] = -1;
            bayOf[nr] = bay; cnt[bay] = 1;
            for (int i = 0; i < nr; i++)
            {
                int b = g.rivals[i].pitBay;
                if (b < 0 || b >= nb || ++cnt[b] > 2) return false;
                bayOf[i] = b; if (first[b] < 0) first[b] = i;
            }
            oU = new double[nr + 1]; oQ = new double[nr + 1]; oSw = new double[nr + 1]; oRel = new float[nr + 1];
            uFront = double.MinValue; uBack = double.MaxValue;
            for (int k = 0; k <= nr; k++)
            {
                int b = bayOf[k]; var pbay = Trackside.Bays[b];
                if (pbay.garageDist < 2.9f || pbay.garageDist > 40f || lane.bayU[b] < lane.sEntry + 20 || lane.bayU[b] > lane.sExit - 40) return false;
                bool lone = cnt[b] == 1, ln = !lone && (b == bay ? k != nr : first[b] == k);
                laneCar[k] = lone || ln;
                double qb = lane.side * lane.bayLat[b];
                oU[k] = lane.bayU[b] + BoxAlong; oQ[k] = qb + (lone ? QLone : ln ? QLaneCar : QGarageCar);
                oSw[k] = SwingK0 + SwingK1 * System.Math.Abs(lane.side * lane.BaseLat(oU[k]) - oQ[k]);
                if (oU[k] > uFront) { uFront = oU[k]; qFront = qb; }
                if (oU[k] < uBack) uBack = oU[k];
            }
            // the release order: the box furthest down the lane first, its lane-side car before the garage-side one
            var ord = new int[nr + 1]; for (int k = 0; k <= nr; k++) ord[k] = k;
            var lc = laneCar; var ou = oU;
            System.Array.Sort(ord, (p, q) => { int c = ou[q].CompareTo(ou[p]); return c != 0 ? c : lc[q].CompareTo(lc[p]); });
            for (int r = 0; r <= nr; r++) oRel[ord[r]] = r * DRel;
            return true;
        }
        // the field's clock (s since the first car pulled out; < 0: all in their boxes) at film time t
        float RClock(float t)
        {
            if (laneT0 < 0f || t < laneT0) return -1f;
            if (playerT0 < 0f || t < playerT0) return t - laneT0 - LaneLead;
            return rcPlayer0 + (t - playerT0);
        }
        // car k's path d m after it pulled away: out of its box onto the fast lane, then the lane's own line to the track
        void PathAt(int k, double d, out double x, out double y)
        {
            double u = oU[k] + d, qf = lane.side * lane.BaseLat(u), w = d <= 0 ? 0 : d >= oSw[k] ? 1 : SmootherStep(d / oSw[k]);
            lane.Pos(u, lane.side * (oQ[k] + (qf - oQ[k]) * w), out x, out y);
        }
        static double SmootherStep(double x) => x * x * x * (x * (6 * x - 15) + 10);
        // car k at field clock rc: its pose (world x, y, heading), speed, acceleration, front wheels' angle, m driven
        void OutPose(int k, float rc, double wheelbase, out double x, out double y, out double h, out double v, out double a, out double steer, out double d)
        {
            double t = rc - oRel[k], vL = PitLane.Limiter, t1 = vL / AccOut;
            if (t <= 0) { d = 0; v = 0; a = 0; }
            else if (t < t1) { d = 0.5 * AccOut * t * t; v = AccOut * t; a = AccOut; }
            else { d = 0.5 * AccOut * t1 * t1 + vL * (t - t1); v = vL; a = 0; }
            PathAt(k, d, out x, out y);
            PathAt(k, d - 1, out double x0, out double y0); PathAt(k, d + 1, out double x1, out double y1);
            h = System.Math.Atan2(y1 - y0, x1 - x0);
            double h0 = System.Math.Atan2(y - y0, x - x0), h1 = System.Math.Atan2(y1 - y, x1 - x);
            steer = System.Math.Atan(wheelbase * System.Math.Atan2(System.Math.Sin(h1 - h0), System.Math.Cos(h1 - h0))); // (1 m apart: the curvature)
        }
        // the player's car on its path (a function of T: shot mode freezes it like the rest), drawn there at once
        void PoseOwn()
        {
            var c = g.car;
            OutPose(nr, RClock(T), c.cfg.wheelbase, out double x, out double y, out double h, out double v, out double a, out double st, out _);
            c.x = x; c.y = y; c.heading = h; c.vx = v; c.vy = 0; c.delta = st;
            c.r = v * System.Math.Tan(st) / c.cfg.wheelbase; c.axLong = a; c.ax = a; c.ay = v * c.r;
            c.throttle = a > 0.3 ? 0.45 : v > 1 ? 0.15 : 0; c.brake = v > 0.3 ? 0 : 1;
            if (v > 0.5)
            {
                c.wR = v / c.cfg.wheelRadius;
                var tops = c.cfg.gearTopSpeeds; int gr = 1;
                if (tops != null && tops.Length > 0)
                {
                    while (gr < tops.Length && v * 3.6 > tops[gr - 1] * 0.8) gr++;
                    c.rpm = System.Math.Max(c.cfg.idleRpm, c.cfg.redline * v * 3.6 / System.Math.Max(1, tops[gr - 1]));
                }
                c.gear = gr;
            }
            g.SnapDrawn();
        }

        void Add(K k, float d, Cap c, int arg = 0) { shots.Add(new Shot { k = k, t0 = total, dur = d, cap = c, arg = arg }); total += d; }
        void AddClimb() { if (climbR >= 0 && climbL >= 0) Add(K.Climb, People.Length(climbR) + ClimbHold, null); } // (an older anim pack: the dip from the edge)
        // the run down the grid: from just ahead of the front row to just ahead of his car, then it settles on his car
        void AddGridRun(Cap cap)
        {
            runS0 = StartGrid.SlotS(g.track, 0) + 9.0; runS1 = playerS + 7.0;
            double D = System.Math.Max(0.0, runS0 - runS1);
            runTravel = (float)(D / RunV) + RunEase;
            cap.from = RunLead + runTravel - 0.3f;
            Add(K.GridRun, RunLead + runTravel + RunSettle, cap);
        }
        int ShotAt(float t) { int si = 0; for (int i = 0; i < shots.Count; i++) if (t >= shots[i].t0) si = i; return si; }

        // ---------------------------------------------------------------- per frame (LateUpdate)
        // false = it has just finished (the game's own camera takes this frame)
        public bool Frame()
        {
            if (finished) return false;
            if (g.model == null || g.cam == null || g.car == null) { g.PreRaceAbort(); return false; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // the first frames (and a car build) can be long: never jump a shot
            if (g.shotIntro)
            {
                float st = g.shotIntroT < 0f ? 0f : g.shotIntroT;
                if (full && !tourOnly && st >= total) { g.formShotBase = total; End(); return false; } // shot mode: past the cinematic = the formation lap
                T = Mathf.Clamp(st, 0f, total - 0.02f); // shot mode: frozen
            }
            else
            {
                T += dt;
                if (!skipping && T > 0.35f && SkipPressed()) { skipping = true; skipT = 0f; }
                if (tourOnly && !skipping && T >= total - SkipFade) { skipping = true; skipT = 0f; } // the tour alone: it dips into his car as a skip does
                if (skipping) { skipT += dt; if (skipT >= SkipFade) { g.introPostFade = SkipFade; End(); return false; } }
                if (T >= total) { End(); return false; }
            }
            var s = shots[ShotAt(T)]; float lt = T - s.t0, u = Mathf.Clamp01(lt / s.dur);

            // view mode for this shot: TV outside (rival detail by zoom, no car cull, sound from the camera), cockpit
            // onboard (switched under the dip to black: the full car may be built that frame)
            bool handover = s.k == K.GridTv && crane && lt >= TvMain;
            int want = handover ? userCam : TvMode;
            if (s.k == K.Cockpit || (dipAt > 0f && T >= dipAt - DipHalf * 0.5f && T < dipAt)) want = 2;
            g.camMode = want;

            // the pit lane: the player's car in its box / on its way out; under the dip: to the grid. The garage fronts
            // stay clear the whole time (the idle crews and the walkers off them: PitGarage.PitOutClear)
            if (posed)
            {
                if (cutAt > 0f && T >= cutAt) ToGrid();
                else { PoseOwn(); PitGarage.PitOutClear = true; PitGarage.Film = true; }
            }
            VigFrame(s.k == K.Vig ? s.arg : -1, lt);

            // the driver is in his car from the onboard shot on; before that he is on foot
            bool inCar = tourOnly || s.k == K.Cockpit || s.k == K.GridTv || s.k == K.LaneOut || s.k == K.PlayerOut || s.k == K.GridRun;
            CarBits(s.k == K.Cockpit, inCar);
            Engine();
            Rig(s.k);
            CrewFrame(s.k, inCar);

            Vector3 pos; Quaternion rot; float fov, near = ChaseNear;
            switch (s.k)
            {
                case K.FlyCorner: FlyCorner(u, out pos, out rot, out fov); near = 1f; break;
                case K.TourMap: TourMap(u, out pos, out rot, out fov, out near); break;
                case K.TourStraight: TourStraight(u, out pos, out rot, out fov); near = 1f; break;
                case K.TourLow: TourLow(u, out pos, out rot, out fov); near = 0.5f; break;
                case K.FlyGrid: FlyGrid(u, out pos, out rot, out fov); near = 0.7f; break;
                case K.FlyPits: FlyPits(u, out pos, out rot, out fov); near = 0.7f; break;
                case K.Vig: VigCam(u, out pos, out rot, out fov); near = 0.3f; break;
                case K.Garage: if (pits) BoxWide(u, out pos, out rot, out fov); else Garage(u, out pos, out rot, out fov); break;
                case K.Walk2: Walk2(u, out pos, out rot, out fov); near = 0.3f; break;
                case K.LaneOut: LaneOut(u, out pos, out rot, out fov); near = 0.5f; break;
                case K.PlayerOut: PlayerOut(u, out pos, out rot, out fov); near = 0.5f; break;
                case K.GridRun: GridRun(lt, out pos, out rot, out fov); near = 0.4f; break;
                case K.GridWalk: GridWalk(u, out pos, out rot, out fov); break;
                case K.Edge: Edge(out pos, out rot, out fov); near = 0.3f; break;
                case K.Climb: ClimbCam(u, out pos, out rot, out fov); near = 0.3f; break;
                case K.Cockpit: Onboard(lt, out pos, out rot, out fov); break;
                default:
                    if (handover) Crane((lt - TvMain) / Handover, out pos, out rot, out fov);
                    else GridTv(Mathf.Clamp01(lt / TvMain), out pos, out rot, out fov);
                    break;
            }
            g.cam.transform.SetPositionAndRotation(pos, rot);
            g.cam.fieldOfView = fov;
            g.cam.nearClipPlane = s.k == K.Cockpit ? g.CockpitNear() : near;
            // the lap from above: the far plane past the whole view, put back the moment the shot ends (only this shot
            // touches it: a graphics step meanwhile keeps its own). The cars and people are a few pixels from up there:
            // their layer is left out of this shot (on a low-end phone ~100 draw calls and ~190k triangles, 21 cars)
            if (s.k == K.TourMap && farWas > 0f)
            {
                if (!farSet) { farWas = g.cam.farClipPlane; maskWas = g.cam.cullingMask; g.cam.cullingMask = maskWas & ~(1 << LightBake.CarLayer); farSet = true; }
                g.cam.farClipPlane = Mathf.Lerp(mapFarA, mapFarB, u);
            }
            else if (farSet) { g.cam.farClipPlane = farWas; g.cam.cullingMask = maskWas; farSet = false; }
            TourLine(s.k == K.TourMap ? lt : -1f, s.dur);
            g.camVel = Vector3.zero;
            g.FpsWindowReset(2f); // the flyover draws the whole circuit: Auto never steps the frame rate or graphics down for it
            return true;
        }

        // under the dip after the field pulls out: the reconnaissance lap is cut, every car stands in its grid slot
        void ToGrid()
        {
            PitGarage.PitOutClear = false; PitGarage.Film = false;
            posed = false;
            g.ParkOnGrid();
            TrackAt(playerS, out _, out Vector3 slotN, out _);
            outer = slotN * (playerLat >= 0 ? 1f : -1f);
        }

        // ---------------------------------------------------------------- his own crew at the garage front
        // six of his team's crew (the pit crew pack's bodies, crew helmets, the team's overalls) on PitGarage's front
        // spots, three either side of the way out: standing at ease (some with their arms folded), their heads following
        // him as he walks out between them (the two he passes closest give him a nod), then on him at his car; as his car
        // pulls away three of them clap him out. FilmActor poses (no clip dancing); built once, ticked only in the pits.
        void CrewBuild(Livery liv)
        {
            if (root == null || !PitGarage.FilmFrontSpot(bay, 0, out _, out _)) return;
            int n = PitGarage.FilmFrontCount;
            own = new FilmActor[n]; ownAt = new Vector3[n]; ownFold = new float[n];
            for (int i = 0; i < n; i++)
            {
                PitGarage.FilmFrontSpot(bay, i, out Vector3 p, out Vector3 fw);
                p.y = GroundAt(p, p.y);
                int seed = 1003 + i * 37, pit = People.CrewBody(People.OMechanic, seed), body = pit >= 0 ? pit : People.CrewBodyOf(seed, 0.2f);
                var r = new People.Rig(root.transform, body, pit >= 0 ? People.GHelmet : People.GCap, "OwnCrew" + i) { scale = People.HeightOf(seed, body) };
                if (pit >= 0) r.DressCrew(liv, seed); else r.Dress(People.OMechanic, liv, seed);
                Vector3 f = Flat(fw) + bf * (Vector3.Dot(bc - p, bf) * 0.06f); // (turned in a little, towards the way out)
                ownAt[i] = p; ownFold[i] = PitGarage.FilmFrontFold(i);
                own[i] = new FilmActor(r, false) { pos = p, yaw = Yaw(Flat(f)), phase = i * 1.37f, speed = 0.88f + 0.04f * i, fold = ownFold[i], lodK = 0.8f };
                r.Show(false);
            }
            ownBlob = new People.Blobs(root.transform, n, "OwnCrewShadows"); ownBlob.Show(false);
            PitGarage.FilmOwnBay = bay; // (the garage's own baked front crew is off: these stand there)
        }
        void CrewDestroy()
        {
            if (ownBlob != null) { ownBlob.Destroy(); ownBlob = null; }
            if (own != null) for (int i = 0; i < own.Length; i++) if (own[i] != null) own[i].rig.Destroy();
            own = null; ownShown = false;
            PitGarage.FilmOwnBay = -1;
        }
        void CrewFrame(K k, bool inCar)
        {
            if (own == null) return;
            Vector3 camP = g.cam.transform.position, up = Vector3.up;
            bool on = posed && (ownAt[0] - camP).sqrMagnitude < 90f * 90f;
            if (on != ownShown) { ownShown = on; for (int i = 0; i < own.Length; i++) own[i].rig.Show(on); ownBlob.Show(on); }
            if (!on) return;
            bool walking = rigShown && rig != null;
            Vector3 carP = g.model.transform.position + up * 0.8f, headP = walking ? rig.b[People.JHead].position : carP;
            float pass = walking ? 1f - Smooth((T - walkStart - (walkTime - 0.7f)) / 0.4f) : 0f; // (while he is still walking)
            float outT = k == K.PlayerOut ? T - StartOf(K.PlayerOut) : -1f;
            ownBlob.Begin();
            for (int i = 0; i < own.Length; i++)
            {
                var a = own[i];
                a.look = walking ? headP : carP; a.lookW = walking ? 0.8f : inCar ? 0.75f : 0f;
                // the two on the inside nod to him as he comes by
                float d = walking ? Flat(rigPos - ownAt[i]).magnitude : 9f;
                a.nod = (i == 0 || i == 3) ? 0.7f * pass * Smooth((2.4f - d) / 1.0f) : 0f;
                float clap = outT >= 0f && (i & 1) == 0 ? Smooth((outT - 0.25f - 0.12f * i) / 0.4f) : 0f;
                a.clap = clap; a.fold = ownFold[i] * (1f - clap);
                a.Tick(T, camP);
                ownBlob.Set(i, ownAt[i], a.rig.tr.forward, 0.45f * a.rig.scale, 0.8f, 0.7f);
            }
            ownBlob.Flush();
        }

        // ---------------------------------------------------------------- three rivals getting ready
        // (Adi, Dec 8: "random ... any team driver", "a sense that I'm not the only driver here"; helmets on, no faces;
        // "hands don't cross or go through": FilmActor's BodyClear, the climb clip's own checked grips, PoseAudit)
        void VigBuild(int[] bayOf, bool[] laneCar, int slot)
        {
            if (climbR < 0 || climbL < 0 || People.DriverBody < 0 || root == null) return;
            var cand = new List<int>();
            for (int i = 0; i < nr; i++) if (bayOf[i] != bay && laneCar[i]) cand.Add(i); // (a lane-side or lone car: he stands in the free lane)
            if (cand.Count == 0) return;
            var rng = g.shotIntro ? new System.Random(20261208) : new System.Random(); // (shot mode: the same three every time)
            int[] kinds = { VTalk, VLean, VClimb };
            for (int i = 2; i > 0; i--) { int j = rng.Next(i + 1); int t = kinds[i]; kinds[i] = kinds[j]; kinds[j] = t; }
            int n = Mathf.Min(3, cand.Count);
            for (int v = 0; v < n; v++) { int j = rng.Next(cand.Count); vigRival[v] = cand[j]; cand.RemoveAt(j); vigKind[v] = kinds[v]; }
            // the stand-in car: the player's full car with its driver model switched off (a rival car's driver is baked
            // into its body); not the reflection probe's target (CarEnvTarget: that stays the player's car). The full car,
            // not the light one (Adi, Dec 12: up close the light car showed holes in its body, a patchy halo, and its open
            // halo pillar cut through the climbing driver; the climb clip is fitted to the full car). Built once for the film.
            var envT = CarEnv.Target;
            vCar = g.MakePlayerCar(true);
            if (vCar == null) return;
            var et = vCar.GetComponent<CarEnvTarget>(); if (et != null) Object.DestroyImmediate(et);
            CarEnv.Target = envT;
            var dm = vCar.GetComponentInChildren<DriverModel>(true); if (dm != null)
            {
                // All seated arms and helmet LODs belong to this root. Only the actor should be visible.
                dm.gameObject.SetActive(false);
            }
            else if (vCar.helmet != null) vCar.helmet.gameObject.SetActive(false);
            vCar.gameObject.SetActive(false);
            vD = new FilmActor(new People.Rig(root.transform, People.DriverBody, People.GHelmet, "RivalDriver"), true);
            int eb = People.EngineerBodyOf(7, 0f);
            vE = new FilmActor(new People.Rig(root.transform, eb, People.GHeadset, "RivalEngineer") { scale = People.HeightOf(7, eb) }, true);
            vE.phase = 1.3f; vD.phase = 0.4f;
            vD.rig.Show(false); vE.rig.Show(false);
            vBlob = new People.Blobs(root.transform, 2, "RivalShadows"); vBlob.Show(false);
            for (int v = 0; v < n; v++)
            {
                int k = vigRival[v], sl = k < slot ? k : k + 1; var who = g.rivals[k].who;
                vigCap[v] = new Cap { eyebrow = who.team, title = FullName(who.name), sub = "Starts P" + (sl + 1), from = 0.3f, edge = new Color(who.r, who.g, who.b, 1f) };
            }
            nVig = n;
        }
        void VigDestroy()
        {
            VigOff();
            if (vBlob != null) { vBlob.Destroy(); vBlob = null; }
            if (vD != null) { vD.rig.Destroy(); vD = null; }
            if (vE != null) { vE.rig.Destroy(); vE = null; }
            if (vCar != null) { Object.Destroy(vCar.gameObject); vCar = null; }
        }
        // a rival's own car models hidden while the stand-in shows his (LateUpdate: after GameManager's draw loop, which
        // switches near / far on by itself), or back as that loop left them
        void HideRival(int i, bool hide)
        {
            if (i < 0 || i >= g.rivalModels.Count) return;
            var m = g.rivalModels[i]; var f = i < g.rivalFar.Count ? g.rivalFar[i] : null;
            if (hide)
            {
                if (m != null && m.gameObject.activeSelf) m.gameObject.SetActive(false);
                if (f != null && f.gameObject.activeSelf) f.gameObject.SetActive(false);
                return;
            }
            bool near = f == null || (i < g.rivalNear.Count && g.rivalNear[i]);
            if (m != null) m.gameObject.SetActive(near);
            if (f != null) f.gameObject.SetActive(!near);
        }
        void VigOff()
        {
            if (vigOn < 0) return;
            HideRival(vigRival[vigOn], false);
            vigOn = -1;
            if (vCar != null) vCar.gameObject.SetActive(false);
            if (vD != null) vD.rig.Show(false);
            if (vE != null) vE.rig.Show(false);
            if (vBlob != null) vBlob.Show(false);
        }
        // moment vi set up at its cut: the stand-in car in his livery on his box, him and (talking) his engineer dressed
        void VigOn(int vi)
        {
            vigOn = vi; int i = vigRival[vi]; var who = g.rivals[i].who;
            var liv = g.RivalLivery(who); // (the player's team-mate: the player's livery, GameManagerMate.cs)
            vCar.SetLivery(liv); vCar.SetStripe(Weather.Stripe(g.rivals[i].tyreSet));
            vCar.gameObject.SetActive(true);
            OutPose(i, -1f, g.rivals[i].car.cfg.wheelbase, out double x, out double y, out double h, out _, out _, out _, out _);
            vCar.Apply(x, y, h, 0, 0, 0, 0, 0);
            var tr = vCar.transform; vO = tr.position; vF = Flat(tr.forward);
            int b = g.rivals[i].pitBay;
            vS = b >= 0 && b < Trackside.Bays.Count ? -Flat(Trackside.Bays[b].side) : Vector3.Cross(Vector3.up, vF);
            vS = Flat(vS - vF * Vector3.Dot(vS, vF));
            var bt = vCar.body != null ? vCar.body : tr;
            vSide = Vector3.Dot(vS, bt.right) >= 0f ? 1f : -1f;
            vD.rig.DressDriver(liv, liv.secondary); vD.rig.Show(true); // (the helmet as on his car: shell in the second colour, the crown in the first)
            // The same engineer also sees his driver into the car.
            vE.rig.Dress(People.OEngineer, liv, 31 + i); vE.rig.Show(vigKind[vi] != VLean);
            vBlob.Show(true);
        }
        void VigFrame(int vi, float lt)
        {
            if (vi != vigOn) { VigOff(); if (vi >= 0 && vCar != null && vD != null) VigOn(vi); }
            if (vigOn < 0) return;
            HideRival(vigRival[vigOn], true);
            int kind = vigKind[vigOn];
            Vector3 camP = g.cam.transform.position, up = Vector3.up;
            vBlob.Begin();
            if (kind == VTalk)
            {
                // beside his car, with his race engineer: the engineer talks, he listens and nods; then he answers
                Vector3 dp = vO + vF * 0.15f + vS * 1.55f, ep = vO + vF * 1.05f + vS * 2.35f;
                dp.y = GroundAt(dp, vO.y); ep.y = GroundAt(ep, vO.y);
                Vector3 de = Flat(ep - dp);
                vD.pos = dp; vD.yaw = Yaw(de); vE.pos = ep; vE.yaw = Yaw(-de);
                float a = Smooth((lt - 1.25f) / 0.35f); // (his turn to speak)
                vE.talk = Smooth(lt / 0.3f) * (1f - a) + 0.15f * a; vE.nod = 0.6f * a * Smooth((lt - 1.6f) / 0.3f);
                vD.talk = 0.75f * a; vD.nod = 0.7f * Smooth((lt - 0.35f) / 0.3f) * (1f - a);
                vD.look = ep + up * (1.6f * vE.rig.scale); vD.lookW = 0.85f;
                vE.look = dp + up * 1.62f; vE.lookW = 0.85f;
                vD.Tick(lt + 3.1f, camP); vE.Tick(lt, camP);
                vBlob.Set(0, new Vector3(dp.x, dp.y, dp.z), vD.rig.tr.forward, 0.45f, 0.8f, 0.7f);
                vBlob.Set(1, new Vector3(ep.x, ep.y, ep.z), vE.rig.tr.forward, 0.45f * vE.rig.scale, 0.8f, 0.7f);
            }
            else
            {
                // in his car's frame (Tools/Anim/climb.py): leaning, the lean clip (his hands come to rest on top of the halo,
                // palms on it, fingers over it, elbows bent: Adi, Dec 19, the climb's first grip hung his hands straight down
                // over the tube "like he has some problem with his hand"), the head bowed over the seat (eyes closed, a quiet
                // moment), lifted a little at the end; climbing, the climb clip from the leg over the halo to sliding in
                var rg = vD.rig; var bt = vCar.body != null ? vCar.body : vCar.transform;
                bool leanClip = kind == VLean && leanR >= 0 && leanL >= 0;
                int clip = leanClip ? (vSide > 0f ? leanR : leanL) : vSide > 0f ? climbR : climbL;
                float ct = kind != VLean ? Mathf.Min(1.0f + lt, People.Length(clip))
                         : leanClip ? Mathf.Min(0.3f + lt * 0.8f, People.Length(clip)) : Mathf.Min(0.3f + lt * 0.7f, 0.65f);
                People.Sample(clip, ct, pa);
                rg.tr.SetPositionAndRotation(bt.position, bt.rotation); rg.tr.localScale = Vector3.one * rg.scale;
                rg.Apply(pa);
                if (kind == VLean)
                {
                    float bow = Smooth((lt - 0.55f) / 0.8f) * (1f - 0.4f * Smooth((lt - 2.0f) / 0.5f));
                    var b = rg.b; Vector3 pr = Flat(b[People.JUpR].position - b[People.JUpL].position);
                    Turn(b[People.JSpine3], 0.8f * Mathf.Sin(lt * 1.5f), pr); // (breathing)
                    rg.LookAt(bt.position + bt.rotation * new Vector3(0f, 0.32f, 0.45f), bow); // (down onto the seat)
                }
                rg.SetLodAt(Vector3.Distance(camP, rg.Pelvis) * 0.6f);
                Vector3 gp = rg.Pelvis; float ground = GroundAt(gp, vO.y); gp.y = ground;
                float blobA = kind == VLean ? 1f : 1f - Smooth((ct - 0.75f) / 0.35f);
                vBlob.Set(0, gp, Flat(vO - gp), 0.45f, 0.8f, 0.72f * blobA);
                if (kind == VClimb)
                {
                    // Stay clear of both the driver and front wheel, on the open lane side.
                    Vector3 stand = vO - vF * 1.12f + vS * 1.94f;
                    stand.y = GroundAt(stand, vO.y);
                    vE.pos = stand; vE.yaw = Yaw(Flat(vO - stand));
                    vE.look = rg.b[People.JHead].position; vE.lookW = 0.8f;
                    vE.talk = 0f; vE.nod = Smooth((lt - 0.4f) / 0.32f) * (1f - Smooth((lt - 0.8f) / 0.45f));
                    vE.Tick(lt, camP);
                    vBlob.Set(1, stand, vE.rig.tr.forward, 0.45f, 0.78f, 0.68f);
                }
                else vBlob.Set(1, gp, Vector3.forward, 0.01f, 0.01f, 0f);
            }
            vBlob.Flush();
        }
        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        // the camera on a rival moment: over the engineer's shoulder onto him / across the cockpit from the car's other
        // side onto his bowed head / high from the front quarter onto the cockpit as he climbs in
        void VigCam(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u); Vector3 up = Vector3.up;
            int kind = vigOn >= 0 ? vigKind[vigOn] : VTalk;
            if (vigOn < 0) { pos = vO + up * 2f; rot = Quaternion.identity; fov = 40f; return; }
            if (kind == VTalk)
            {
                Vector3 de = Flat(vE.pos - vD.pos), perp = Vector3.Cross(up, de);
                if (Vector3.Dot(perp, vS) < 0f) perp = -perp;
                perp.Normalize();
                // a two-shot from the fast lane's side, a little round to the engineer's side so the driver is seen from
                // his front quarter, both from the waist up, his car behind them (over the engineer's shoulder the
                // engineer's head and headset filled the frame, far too close for that model: Adi, Dec 12)
                Vector3 dn = de.normalized, mid = (vD.pos + vE.pos) * 0.5f;
                pos = mid + dn * 0.75f + perp * (2.75f - 0.3f * e); pos.y = GroundAt(pos, vO.y) + 1.5f;
                Vector3 subj = mid + up * 1.42f;
                fov = Fit(Mathf.Lerp(31f, 29f, e));
                rot = Aim(pos, subj, fov, 0f, 0.06f) * Shake(0.22f, 0.7f, 41.3f);
            }
            else if (kind == VLean)
            {
                pos = vO - vS * (1.55f - 0.1f * e) + vF * (1.25f - 0.2f * e); pos.y = GroundAt(pos, vO.y) + 1.75f; // (across the cockpit: his bowed head, his hands on the halo)
                Vector3 subj = vD.rig.b[People.JHead].position - up * 0.18f;
                fov = Fit(Mathf.Lerp(31f, 27f, e));
                rot = Aim(pos, subj, fov, 0f, 0.1f) * Shake(0.18f, 0.6f, 43.7f);
            }
            else
            {
                pos = vO + vF * (2.85f - 0.35f * e) - vS * 1.35f; pos.y = GroundAt(pos, vO.y) + 2.1f - 0.15f * e;
                Vector3 subj = Vector3.Lerp(vO + up * 1.0f, vD.rig.b[People.JHead].position - up * 0.21f, 0.68f);
                fov = Fit(Mathf.Lerp(33f, 29f, e));
                rot = Aim(pos, subj, fov, 0f, 0f) * Shake(0.22f, 0.7f, 47.9f);
            }
        }

        static bool SkipPressed()
        {
            for (int i = 0, n = Input.touchCount; i < n; i++) if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape);
        }

        // ---------------------------------------------------------------- the car: helmet, halo, the driver in it, the wheel's display
        void CarBits(bool cockpit, bool inCar)
        {
            var m = g.model;
            if (dmFor != m)
            {
                dmFor = m; dmR = null;
                var dm = m.GetComponentInChildren<DriverModel>(true);
                if (dm != null) dmR = dm.GetComponent<SkinnedMeshRenderer>();
            }
            // (with a DriverModel the helmet is its head's stand-in; the code-built car's plain helmet goes with him)
            if (m.helmet != null) m.helmet.gameObject.SetActive(!cockpit && (inCar || dmR != null));
            m.HaloPost(!(cockpit && !g.haloInCockpit)); // "Halo in cockpit: Hide": the centre post only (CarModel.HaloPost)
            if (m.cockpitFloor) m.cockpitFloor.SetActive(cockpit);
            if (dmR != null && dmR.enabled != inCar)
            {
                dmR.enabled = inCar; // the driver is out of his car while he walks to it
                if (!inCar && !hiddenDrivers.Contains(dmR)) hiddenDrivers.Add(dmR);
            }
            m.PoseDriver(g.feel); // hands on the wheel (the head hidden in the onboard: helmet stand-in off)

            // the wheel: dark until ignition, then an LED sweep, then live (DriverFeel.Cockpit -> SteeringWheel.Feed)
            var w = m.WheelRig;
            if (w == null || w.Mat == null) return;
            int k = darkWheels.IndexOf(w);
            if (ignAt < 0f || T < ignAt)
            {
                if (k < 0) { darkWheels.Add(w); darkTex.Add(w.Mat.GetTexture(DashId)); w.Mat.SetTexture(DashId, Texture2D.blackTexture); }
                w.Mat.SetVector(LedId, Vector4.zero);
                ledsCleared = false;
                return;
            }
            if (k >= 0) { w.Mat.SetTexture(DashId, darkTex[k]); darkWheels.RemoveAt(k); darkTex.RemoveAt(k); }
            float su = (T - ignAt) / 0.75f;
            if (su < 1f) { w.Mat.SetVector(LedId, new Vector4(Mathf.Round(15f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(su))), 0f, 0f, 0f)); ledsCleared = false; return; }
            if (!ledsCleared) { w.Mat.SetVector(LedId, Vector4.zero); ledsCleared = true; } // (the wheel's own LED state: off at idle)
            if (cockpit) g.feel.Cockpit(m, g.car, Time.time); // the display live, shift lights
        }

        // engine: silent until ignition (every car: the grid waits with engines off), the starter brings the revs up,
        // it catches; then two blips (Throttle -> the grid revs of GameManagerStart -> EngineAudio)
        void Engine()
        {
            var ae = g.audioEngine;
            float k = tourOnly ? (skipping ? Mathf.Clamp01(skipT / SkipFade) : 0f) // the tour alone: his engine (idling) comes in with his car
                    : ignAt < 0f ? 1f : Mathf.Clamp01((T - ignAt - 0.12f) / 0.25f);
            if (ae != null) ae.engineVol = g.volEngine * 0.01f * k;
            if (g.shotIntro || ignAt < 0f) return;
            if (!cranked && T >= ignAt + 0.12f) { cranked = true; g.gridRpm = g.car.cfg.idleRpm * 0.45; } // turning over on the starter
            if (!buzzed && T >= ignAt + 0.35f) { buzzed = true; Haptics.Pulse(70, 150); }                 // it fires
        }
        public float Throttle
        {
            get
            {
                if (ignAt < 0f || finished) return 0f;
                float x = T - ignAt;
                return 0.8f * Bump(x - 0.6f, 0.17f) + 0.55f * Bump(x - 1.15f, 0.13f);
            }
        }
        static float Bump(float x, float w) => x <= 0f || x >= w ? 0f : Mathf.Sin(x / w * Mathf.PI);

        // ---------------------------------------------------------------- the driver on foot
        // the menu driver's race suit (MenuStudio.Dress): livery colours, a contrasting trim, dark boots, yellow helmet
        static float Lum(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
        static Color Trim(Livery l)
        {
            Color prim = l.primary, sec = l.secondary, dark = new Color(0.05f, 0.05f, 0.06f);
            return Mathf.Abs(Lum(sec) - Lum(prim)) < 0.12f ? (Lum(prim) > 0.5f ? dark : new Color(0.9f, 0.9f, 0.91f)) : sec;
        }
        static void Dress(People.Rig r, Livery l, MeshRenderer helmet)
        {
            var pal = new Vector4[People.NReg];
            People.DriverPalette(pal, l, HelmetCol); // (as MenuStudio: team suit, trim on the accent, yellow helmet)
            People.HeroHelmet(pal); // (the hero's red helmet with the white band, as the menu and the in-car driver)
            r.stance = People.DriverStance; // (feet at hip width, as the story's drivers: Adi, Dec 12 "let him stand straight")
            var smr = r.go.GetComponent<SkinnedMeshRenderer>();
            if (smr == null) return;
            var mpb = new MaterialPropertyBlock();
            mpb.SetVectorArray("_Pal", pal);
            smr.SetPropertyBlock(mpb);
            if (helmet != null) helmet.SetPropertyBlock(mpb);
        }

        void Rig(K k)
        {
            if (rig == null) return;
            bool on = k == K.Garage || k == K.GridWalk || k == K.Walk2 || k == K.Edge || k == K.Climb;
            if (on != rigShown) { rigShown = on; rig.Show(on); if (blob != null) blob.Show(on); }
            if (!on) return;
            float ground, blobA = 1f;
            if (k == K.Garage && !pits)
            {
                // out of the garage into the box, at a steady walk
                Vector3 a = bc + bg * (gd + 2.3f), b = bc + bg * (gd - 2.2f);
                float len = Vector3.Distance(a, b), v = 1.4f, d = Mathf.Min(len, v * (T - StartOf(K.Garage) + 0.4f));
                Vector3 pos = a + (b - a) * (d / Mathf.Max(len, 0.01f));
                ground = GroundAt(pos, bc.y); pos.y = ground;
                Vector3 dir = b - a;
                People.Sample(People.WalkClip, d / Stride(v) * People.Length(People.WalkClip), pa);
                rig.Place(pos, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg); rig.Apply(pa);
                rig.LookAt(pos + Flat(dir) * 4f + Vector3.up * 1.5f, 0.4f);
                Carry(false, T);
                rigPos = pos;
            }
            else if (k == K.Climb)
            {
                // into his car (Tools/Anim/climb.py): hands on the halo, up on the sidepod, over into the seat, down onto
                // the seat's back edge, legs into the footwell under the wheel, down into the seat, hands to the wheel. The
                // clip is in the car's own frame (metres along its body's axes, from the road), so the rig stands at the
                // body's origin, turned with it; he climbs in on the side he walked up on (where the edge shot left him)
                var bt = g.model.body != null ? g.model.body : g.model.transform;
                float ct = T - climbT0;
                People.Sample(Vector3.Dot(outer, bt.right) >= 0f ? climbR : climbL, ct, pa);
                rig.tr.SetPositionAndRotation(bt.position, bt.rotation); rig.tr.localScale = Vector3.one * rig.scale;
                rig.Apply(pa);
                if (helm != null && !helmWorn) { helmWorn = true; rig.SetGear(People.GHelmet); helm.gameObject.SetActive(false); } // (on since the edge)
                ground = GroundAt(rig.Pelvis, bt.position.y);
                rigPos = rig.Pelvis; rigPos.y = ground;
                blobA = 1f - Smooth((ct - 0.75f) / 0.35f); // (his feet leave the ground: the car's shadow is his)
            }
            else
            {
                // along his car to the cockpit (from behind it): he slows, stops, turns to the car and stands as the
                // menu driver does, looking straight ahead (no hand to the visor: Adi, Dec 7; no hand to the tub either:
                // Adi, Dec 12, the hand reaching down by the car read as him fiddling with something)
                // (in the pit box: straight out of the back of the garage to the car's side, at most WalkV)
                CarFrame(out Vector3 c, out Vector3 f, out float along);
                float wt = walkTime;
                Vector3 b = c + f * (along + 0.05f) + outer * 1.2f;
                Vector3 a = pits ? b + outer * Mathf.Min(gd - Vector3.Dot(b - bc, bg) + 5.2f, WalkV * (wt - 0.4f)) : c + f * (along - 4.6f) + outer * 1.95f; // (pits: from 5.2 m inside the garage)
                float rt = T - walkStart, len = Vector3.Distance(a, b), v0 = len / (wt - 0.4f), d;
                if (rt < wt - 0.8f) d = v0 * Mathf.Max(0f, rt);
                else if (rt < wt) { float tau = rt - (wt - 0.8f); d = v0 * (wt - 0.8f) + v0 * (tau - 0.625f * tau * tau); }
                else d = len;
                d = Mathf.Min(d, len);
                Vector3 pos = a + (b - a) * (d / Mathf.Max(len, 0.01f));
                ground = GroundAt(pos, c.y); pos.y = ground;
                Vector3 dir = b - a, face = -outer;
                float walkYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, faceYaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                float stop = Smooth((rt - (wt - 0.54f)) / 0.69f);
                rig.Place(pos, Mathf.LerpAngle(walkYaw, faceYaw, Smooth((rt - (wt - 0.45f)) / 0.83f)));
                People.Sample(People.WalkClip, d / Stride(v0) * People.Length(People.WalkClip), pa);
                // standing at his car: the plain upright idle (the story's people's), not the menu's wide, forward-leaning
                // stance (Adi, Dec 12: "let him stand straight, not like he is about to hit someone")
                // (held on its mean pose, 2.25 s: played, the clip rocks the shoulders about every 1.3 s, which read as
                // breathing with the shoulders, Adi Dec 19; Stance breathes with the chest)
                People.Sample(People.Idle, Mathf.Repeat(2.25f, Mathf.Max(0.2f, People.Length(People.Idle))), pb);
                People.Blend(pa, pb, stop, pa);
                rig.Apply(pa);
                Stance(T, stop);
                var tr = rig.tr; Vector3 right = tr.right, fwd = tr.forward, up = tr.up;
                // Follow the actual lead leg, preserving the clip's planted feet as the driver slows.
                if (stop < 1f && !People.Mocap)
                {
                    float lead = calfR >= 0 ? Vector3.Dot(rig.b[People.JCalfL].position - rig.b[calfR].position, fwd) * 3f : 0f;
                    float sway = Mathf.Clamp(lead, -1f, 1f) * (1f - stop);
                    Turn(rig.b[People.JSpine2], 3.5f * sway, up);
                    Turn(rig.b[People.JNeck], -2.5f * sway, up);
                    Turn(rig.b[People.JSpine3], 2f * (1f - stop), right);
                }
                bool noseLeft = Vector3.Dot(Vector3.Cross(Vector3.up, face), f) < 0f;
                Vector3 head = rig.b[People.JHead].position;
                rig.LookAt(head + Flat(dir) * 4f, 0.35f * (1f - stop));
                // a glance and a small nod to the crew he passes at the garage front (the inside man on his right)
                if (own != null && pits)
                {
                    Vector3 to = ownAt[3] - pos; float ahead = Vector3.Dot(to, dir.normalized);
                    float gl = Smooth((3.2f - to.magnitude) / 1.4f) * Smooth((ahead + 0.25f) / 0.6f) * (1f - stop);
                    if (gl > 0.001f)
                    {
                        rig.LookAt(own[3].HeadPos, 0.55f * gl);
                        Turn(rig.b[People.JHead], 5f * gl * Mathf.Max(0f, Mathf.Sin((rt) * 7f)), tr.right); // (the nod)
                    }
                }
                // Settle level, lift the gaze with the neck and head, then return to level.
                if (stop > 0f)
                {
                    float sky = SkyW();
                    rig.LookAt(head + fwd * 1.8f + up * (0.38f * sky), stop);
                    Turn(rig.b[People.JClavL], -2f * sky, fwd);
                    Turn(rig.b[People.JClavR], 2f * sky, fwd);
                }
                // the helmet: carried in the outer hand, then on (lifted out in front, over the head and down)
                if (helm != null)
                {
                    float pu0 = edgeEnd > 0f ? edgeEnd - 1.75f : 1e9f, u = (T - pu0) / PutOnLen;
                    if (u <= 0f) { Carry(!noseLeft, T); if (clear != null) clear.Solve(-fwd - right * 0.6f, -fwd + right * 0.6f); PlaceCarried(!noseLeft); }
                    else PutOn(!noseLeft, u, T - pu0 - PutOnLen);
                    if (clear != null && u > 1f) { clear.SetProp(false, Vector3.zero, 0f, false); clear.Solve(-fwd - right * 0.6f, -fwd + right * 0.6f); }
                }
                else if (stop > 0.001f)
                {
                    // Breathe, touch the suit patch and lower the hand before reaching for the car.
                    float beat = T - (edgeEnd - DEdge);
                    float hand = Smooth((beat - 0.24f) / 0.82f) * (1f - Smooth((beat - 2.12f) / 0.86f));
                    // Clear the resting pose first. The general solver pushes a glove sideways
                    // through the ribs when asked to solve a deliberate cross-body reach.
                    if (clear != null) clear.Solve(-fwd - right * 0.6f, -fwd + right * 0.6f);
                    if (hand > 0.001f)
                    {
                        var shoulder = rig.b[People.JUpR];
                        var elbow = rig.b[People.JLoR];
                        var wrist = rig.b[People.JHandR];
                        Vector3 start = shoulder.position, e0 = elbow.position, w0 = wrist.position;
                        Vector3 side = Vector3.Dot(start - rig.Pelvis, right) > 0f ? right : -right;
                        // Keep the elbow on the shoulder side and approach the chest from the front.
                        Vector3 chest = rig.b[People.JSpine3].position;
                        Vector3 goal = chest + (fwd * 0.208f + side * 0.135f - up * 0.104f) * rig.scale;
                        Vector3 path = Vector3.Lerp(w0, goal, hand) + fwd * (0.46f * hand * (1f - hand) * rig.scale);
                        Vector3 pole = side * 0.75f - up - fwd * (1f - hand);
                        People.TwoBone(start, path, (e0 - start).magnitude, (w0 - e0).magnitude,
                            pole, out Vector3 mid, out Vector3 end);
                        float blend = Smooth(hand / 0.36f);
                        Quaternion lift = Quaternion.FromToRotation(e0 - start, mid - start);
                        shoulder.rotation = Quaternion.Slerp(Quaternion.identity, lift, blend) * shoulder.rotation;
                        Quaternion curl = Quaternion.FromToRotation(wrist.position - elbow.position, end - mid);
                        elbow.rotation = Quaternion.Slerp(Quaternion.identity, curl, blend) * elbow.rotation;
                    }
                }
                rigPos = pos;
            }
            if (blob != null)
            {
                blob.Begin();
                Vector3 gp = rig.Pelvis; gp.y = ground;
                blob.Set(0, gp, rig.tr.forward, 0.45f * rig.scale, 0.8f, 0.72f * blobA);
                blob.Flush();
            }
        }

        // the helmet hanging from one hand at his side (crown down, visor forward, the fingers round the chin bar), kept
        // clear of his thigh; the arm is put on it (as MenuStudio's pose 5)
        void Carry(bool left, float t)
        {
            if (helm == null) return;
            if (helmWorn) { helmWorn = false; rig.SetGear(People.GBare); helm.gameObject.SetActive(true); }
            var b = rig.b; var tr = rig.tr; Vector3 fwd = tr.forward, up = tr.up, side = left ? -tr.right : tr.right;
            Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
            float arm = (la.position - ua.position).magnitude + (hd.position - la.position).magnitude + 0.075f * rig.scale;
            Vector3 c = ua.position - up * (arm * 0.96f + GripUp) + side * 0.03f + fwd * (Vector3.Dot(rig.Pelvis - ua.position, fwd) + 0.04f + 0.01f * Mathf.Sin(t * 5.5f));
            if (clear != null) { clear.SetProp(false, c, HelmR, left); c = clear.ClearProp(c, HelmR); }
            rig.Arm(left, c + up * GripUp + fwd * GripFwd, 1f, -fwd + side * 0.4f);
            hd.localRotation = People.bodies[People.DriverBody].q[left ? People.JHandL : People.JHandR]; // a straight wrist
            PlaceCarried(left);
        }
        void PlaceCarried(bool left)
        {
            var tr = rig.tr; Vector3 fwd = tr.forward, up = tr.up, side = left ? -tr.right : tr.right;
            Vector3 c = rig.Palm(left) - up * GripUp - fwd * GripFwd;
            for (int i = 0; i < 2 && clear != null; i++) // (the arm may fall short of the cleared point: clear again, hand back on it)
            {
                Vector3 c2 = clear.ClearProp(c, HelmR);
                if ((c2 - c).sqrMagnitude < 1e-6f) break;
                rig.Arm(left, c2 + up * GripUp + fwd * GripFwd, 1f, -fwd + side * 0.4f);
                c = rig.Palm(left) - up * GripUp - fwd * GripFwd;
            }
            Vector3 hUp = (-up + side * 0.25f).normalized, hFwd = (fwd - hUp * Vector3.Dot(fwd, hUp)).normalized;
            Quaternion rot = Quaternion.LookRotation(hFwd, hUp) * helmFrameInv;
            helm.SetPositionAndRotation(c - rot * helmCentre, rot); // (carried upside down, his hand in its opening: not audited)
            if (clear != null) clear.SetProp(true, c, HelmR, left);
            lastCarryC = c - rig.Pelvis; carried = true; // (relative to him: where the put-on starts from)
        }
        // putting it on (u 0..1 over PutOnLen, then `after` s since): out in front of his chest with both hands, up over
        // his head (well in front of his face), down onto his head; then the rig's helmet gear and the hands back down
        void PutOn(bool left, float u, float after)
        {
            var b = rig.b; var tr = rig.tr; Vector3 fwd = tr.forward, up = tr.up, right = tr.right, side = left ? -right : right;
            var H = b[People.JHead];
            Quaternion worn = H.rotation; Vector3 wornC = H.TransformPoint(helmCentre);
            if (u >= 1f)
            {
                if (!helmWorn) { helmWorn = true; rig.SetGear(People.GHelmet); helm.gameObject.SetActive(false); }
                float back = 1f - Smooth(after / 0.45f); // the hands come down off the helmet, to his sides
                Hang(true, 1f, after, right, fwd, up); Hang(false, 1f, after, right, fwd, up);
                if (back > 0.001f)
                {
                    rig.Arm(true, wornC - right * (HelmR + 0.01f) - up * 0.03f, back, -right * 0.8f - up * 0.3f + fwd * 0.2f);
                    rig.Arm(false, wornC + right * (HelmR + 0.01f) - up * 0.03f, back, right * 0.8f - up * 0.3f + fwd * 0.2f);
                }
                return;
            }
            // the carried position this frame (where it was), then the path
            Vector3 sh = b[left ? People.JUpL : People.JUpR].position, mid = (b[People.JUpL].position + b[People.JUpR].position) * 0.5f;
            var carryRot = Quaternion.LookRotation((fwd - (-up + side * 0.25f).normalized * Vector3.Dot(fwd, (-up + side * 0.25f).normalized)).normalized, (-up + side * 0.25f).normalized) * helmFrameInv;
            Vector3 c0 = carried ? rig.Pelvis + lastCarryC : sh - up * (0.62f * rig.scale + GripUp) + side * 0.06f + fwd * 0.03f;
            Vector3 pFront = mid + fwd * 0.55f + up * 0.12f, pTop = H.position + up * 0.36f + fwd * 0.10f; // (well clear of his face)
            Vector3 c; Quaternion rot;
            float s1 = Smooth(u / 0.35f), s2 = Smooth((u - 0.35f) / 0.3f), s3 = Smooth((u - 0.65f) / 0.35f);
            c = Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(c0, pFront, s1), pTop, s2), wornC, s3);
            rot = Quaternion.Slerp(Quaternion.Slerp(carryRot, worn, s1 * 0.6f), worn, Mathf.Max(s2, s3));
            if (clear != null) { clear.SetProp(false, c, HelmR, left); if (u < 0.65f) c = clear.ClearProp(c, HelmR); }
            helm.SetPositionAndRotation(c - rot * helmCentre, rot);
            if (People.Rig.AuditOn) PoseAudit.Held(rig, c, HelmR * rig.scale); // (shot builds only: the pose audit)
            // the hands on the shell's sides (the other hand joins as it comes up)
            float two = Smooth((u - 0.08f) / 0.25f);
            Vector3 hs = right * (HelmR + 0.012f), lift = -up * 0.02f;
            rig.Arm(left, Vector3.Lerp(c + up * GripUp + fwd * GripFwd, c + (left ? -hs : hs) + lift, s1), 1f, side * 0.9f - up * 0.4f);
            rig.Arm(!left, c + (left ? hs : -hs) + lift, two, -side * 0.9f - up * 0.4f);
        }

        // the menu driver's standing posture and idle motion (MenuStudio.Animate), weight w (0 while walking): chest a
        // touch forward, shoulders dropped, a normal stance, breathing, weight from foot to foot, arms hanging relaxed.
        // Over the mocap idle (People.Mocap) only a little of it: that clip already stands, breathes and shifts naturally.
        void Stance(float t, float w)
        {
            if (w <= 0.001f) return;
            float wa = w; if (People.Mocap) w *= 0.3f;
            var tr = rig.tr; Vector3 right = tr.right, fwd = tr.forward, up = tr.up;
            var b = rig.b;
            rig.Upright(wa);
            Turn(b[People.JClavL], 3f * w, fwd); Turn(b[People.JClavR], -3f * w, fwd);
            Turn(b[People.JThighL], 1.6f * w, fwd); Turn(b[People.JCalfL], -1.6f * w, fwd);
            Turn(b[People.JThighR], -1.6f * w, fwd); if (calfR >= 0) Turn(b[calfR], 1.6f * w, fwd);
            // the shoulders brought forward over the chest (their joints sit behind the spine line: the hands hung behind
            // the body, Adi Dec 19), then breathing with the chest, not the shoulders (Adi, Dec 19): the upper back
            // extends as he breathes in (~1.7 s in, ~2.5 s out), the neck keeps the head level
            for (int k = 0; k < 2; k++)
            {
                Transform cl = b[k == 0 ? People.JClavL : People.JClavR], ua = b[k == 0 ? People.JUpL : People.JUpR];
                Vector3 v = ua.position - cl.position;
                cl.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(v, v + fwd * (0.06f * rig.scale) - up * (0.006f * rig.scale)), wa) * cl.rotation;
            }
            // the chest a touch forward, as the Home page driver (FilmActor.ChestLean; Adi, Dec 19: the hands looked behind the
            // shoulders), and the breathing about that stance, never holding the chest out
            Turn(b[People.JSpine2], FilmActor.ChestLean * 0.5f * wa, right); Turn(b[People.JSpine3], FilmActor.ChestLean * 0.5f * wa, right);
            Turn(b[People.JNeck], -FilmActor.ChestLean * wa, right);
            float ph = Mathf.Repeat(t / 4.2f, 1f), br = ((ph < 0.4f ? Smooth(ph / 0.4f) : 1f - Smooth((ph - 0.4f) / 0.6f)) - 0.5f) * wa;
            Turn(b[People.JSpine1], -0.5f * br, right); Turn(b[People.JSpine2], -1.1f * br, right); Turn(b[People.JSpine3], -1.3f * br, right);
            Turn(b[People.JNeck], 2.4f * br, right);
            Hang(true, People.Mocap ? 0.65f * wa : w, t, right, fwd, up); Hang(false, People.Mocap ? 0.65f * wa : w, t, right, fwd, up);
        }
        static void Turn(Transform b, float deg, Vector3 axis) { b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
        void Hang(bool left, float w, float t, Vector3 right, Vector3 fwd, Vector3 up)
        {
            var b = rig.b;
            Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
            float l1 = (la.position - ua.position).magnitude, l2 = (hd.position - la.position).magnitude;
            float side = left ? -1f : 1f, sway = Mathf.Sin(t * 0.9f + (left ? 0f : 1.7f)) * 0.01f;
            // (the hand forward of his hips, not of the shoulder joint, which sits behind the spine line: the Home page
            // driver's numbers, MenuStudio.Side / FilmActor.Hang)
            var palm = ua.position - up * ((l1 + l2 + 0.075f * rig.scale) * FilmActor.HangDrop) + right * (side * FilmActor.HangOut * rig.scale)
                     + fwd * (Vector3.Dot(rig.Pelvis - ua.position, fwd) + FilmActor.HangFwd * rig.scale + sway);
            rig.Arm(left, palm, w, -fwd + right * (side * 0.3f));
        }
        static float Stride(float v) => People.WalkPlanted ? People.WalkStride : 1.66f * Mathf.Max(0.3f, v) / 1.25f; // m per walk cycle at speed v (as PeoplePits; mocap: its own stride, feet planted)
        static float GroundAt(Vector3 p, float fallback) => WorldBuilder.Height != null ? WorldBuilder.H(p.x, p.z) : fallback;
        float StartOf(K k) { for (int i = 0; i < shots.Count; i++) if (shots[i].k == k) return shots[i].t0; return 0f; }

        // ---------------------------------------------------------------- the circuit tour (Adi, Dec 17)
        // Worked out once, when the cinematic is made: where the camera stands over the lap, the lap's line, the straight
        // and the low run. Nothing here allocates per frame (the line's colours are rewritten into one array).
        const float MapPitchA = 64f, MapPitchB = 58f, MapYawSwing = 12f, MapFov = 40f;
        bool TourBuild()
        {
            var tk = g.track; int n = tk.N;
            if (n < 64 || g.cam == null) return false;
            farWas = g.cam.farClipPlane;
            CircuitLore(g.mapIdx >= 0 && g.mapIdx < Circuits.All.Length ? Circuits.All[g.mapIdx].id : null, out tourLabel, out tourYear, out tourNick);

            // the lap every ~10 m, on the ground: its box, its long axis
            int step = Mathf.Max(1, (int)(10.0 / tk.ds)), m = Mathf.Max(8, n / step);
            var pts = new Vector3[m];
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, ySum = 0f, cx = 0f, cz = 0f;
            for (int k = 0; k < m; k++)
            {
                var p = tk.pts[k * step]; float x = (float)p.x, z = (float)p.y;
                var w = new Vector3(x, 0f, z); w.y = GroundAt(w, 0f); pts[k] = w;
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z); ySum += w.y; cx += x; cz += z;
            }
            cx /= m; cz /= m;
            float sxx = 0f, szz = 0f, sxz = 0f;
            for (int k = 0; k < m; k++) { float dx = pts[k].x - cx, dz = pts[k].z - cz; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; }
            float axis = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz); // the long axis (radians from +x)
            // the camera looks across the long axis (the lap fills the wide frame), from the side with the sun at its back
            float yawA = Mathf.Atan2(-Mathf.Sin(axis), Mathf.Cos(axis)) * Mathf.Rad2Deg; // forward (sin yaw, cos yaw) _|_ the axis
            var sun = RenderSettings.sun;
            if (sun != null)
            {
                Vector3 sf = Flat(sun.transform.forward), fa = Quaternion.Euler(0f, yawA, 0f) * Vector3.forward;
                if (Vector3.Dot(fa, sf) < 0f) yawA += 180f;
            }
            mapYaw = yawA;
            var mid = new Vector3((x0 + x1) * 0.5f, ySum / m, (z0 + z1) * 0.5f);
            float aspect = Mathf.Max(0.5f, g.cam.aspect), tanV = Mathf.Tan(Fit(MapFov) * 0.5f * Mathf.Deg2Rad), tanH = tanV * aspect;
            mapMidA = mid; mapDA = MapFit(pts, Quaternion.Euler(MapPitchA, mapYaw - MapYawSwing * 0.5f, 0f), tanV, tanH, ref mapMidA) * 1.03f;
            mapMidB = mid; mapDB = MapFit(pts, Quaternion.Euler(MapPitchB, mapYaw + MapYawSwing * 0.5f, 0f), tanV, tanH, ref mapMidB) * 0.95f;
            if (!(mapDA > 50f) || !(mapDB > 50f) || mapDA > 40000f) return false;
            // near and far: the ground is all well below the camera; the far plane past the furthest corner of the view
            // (the sky's cloud sphere sits at 0.9 of it and must stay behind the land: Sky.cs)
            MapPlanes(mapDA, MapPitchA, tanV, out mapNearA, out mapFarA);
            MapPlanes(mapDB, MapPitchB, tanV, out mapNearB, out mapFarB);
            BuildLine(pts, 0.5f * (mapDA + mapDB) * tanV);

            // the straight: towards turn one (the first bend past the line), from its outside
            double L = tk.length, t1 = 600.0;
            for (double sd = 40.0; sd < System.Math.Min(1500.0, L * 0.4); sd += 5.0) if (System.Math.Abs(CurvAt(sd)) > 1.0 / 320.0) { t1 = sd; break; }
            strLook = t1 + 35.0; strB = t1 - 300.0; strA = t1 - 520.0;
            strSide = CurvAt(t1 + 30.0) >= 0.0 ? -1f : 1f; // (+ = a left bend: the camera to its right)

            // the low run: back from just behind the grid, a racing drone's pace (fast on the straights, slower in bends);
            // the tour alone: up to 30 m behind his car where it stands (practice, qualifying)
            double sEnd = tourOnly ? CarS(tk) - 30.0 : StartGrid.SlotS(tk, nr) - 45.0, sd2 = sEnd; float tt = 0f;
            const int LowN = 48; lowS = new float[LowN + 1]; var acc = new List<Vector2>(256) { new Vector2(0f, 0f) };
            while (tt < DTourLow && acc.Count < 4000) { double v = DroneV(sd2); sd2 -= 2.0; tt += (float)(2.0 / v); acc.Add(new Vector2(tt, (float)(sEnd - sd2))); }
            // (time from the end backwards -> distance before the end) as an even table over the shot
            lowBase = sEnd; float total0 = tt;
            for (int k = 0; k <= LowN; k++)
            {
                float back = (1f - k / (float)LowN) * total0; // time still to fly at step k
                int j = 1; while (j < acc.Count - 1 && acc[j].x < back) j++;
                var a = acc[j - 1]; var b = acc[j]; float f = b.x > a.x ? Mathf.Clamp01((back - a.x) / (b.x - a.x)) : 0f;
                lowS[k] = -Mathf.Lerp(a.y, b.y, f); // metres relative to the end (<= 0)
            }
            return true;
        }

        // the player's car: its distance along the lap (the nearest centre-line point; once, when the tour is built)
        double CarS(Track tk)
        {
            double cx = g.car.x, cy = g.car.y, best = double.MaxValue; int bi = 0;
            for (int i = 0; i < tk.N; i++) { double dx = tk.pts[i].x - cx, dy = tk.pts[i].y - cy, d = dx * dx + dy * dy; if (d < best) { best = d; bi = i; } }
            return bi * tk.ds;
        }

        // how far back the camera stands at this orientation for every point of the lap to be in frame, and the look point
        // moved so the lap sits a little above the middle (the caption is in the lower third); a few passes
        static float MapFit(Vector3[] pts, Quaternion rot, float tanV, float tanH, ref Vector3 mid)
        {
            Vector3 r = rot * Vector3.right, u = rot * Vector3.up, f = rot * Vector3.forward;
            const float MX = 0.84f, MY = 0.70f, Lift = 0.06f;
            float D = 0f;
            for (int it = 0; it < 4; it++)
            {
                D = 0f;
                for (int k = 0; k < pts.Length; k++)
                {
                    Vector3 q = pts[k] - mid; float x = Vector3.Dot(q, r), y = Vector3.Dot(q, u), z = Vector3.Dot(q, f);
                    D = Mathf.Max(D, Mathf.Max(Mathf.Abs(x) / (tanH * MX) - z, Mathf.Abs(y) / (tanV * MY) - z));
                }
                float sx0 = float.MaxValue, sx1 = float.MinValue, sy0 = float.MaxValue, sy1 = float.MinValue;
                for (int k = 0; k < pts.Length; k++)
                {
                    Vector3 q = pts[k] - mid; float w = Mathf.Max(1f, D + Vector3.Dot(q, f));
                    float sx = Vector3.Dot(q, r) / w, sy = Vector3.Dot(q, u) / w;
                    sx0 = Mathf.Min(sx0, sx); sx1 = Mathf.Max(sx1, sx); sy0 = Mathf.Min(sy0, sy); sy1 = Mathf.Max(sy1, sy);
                }
                mid += r * ((sx0 + sx1) * 0.5f * D) + u * (((sy0 + sy1) * 0.5f - Lift * tanV) * D);
            }
            return D;
        }
        static void MapPlanes(float D, float pitch, float tanV, out float near, out float far)
        {
            float alt = D * Mathf.Sin(pitch * Mathf.Deg2Rad), top = Mathf.Max(12f, pitch - Mathf.Atan(tanV) * Mathf.Rad2Deg);
            near = Mathf.Max(1f, alt * 0.45f);
            far = alt / Mathf.Sin(top * Mathf.Deg2Rad) * 1.5f / 0.9f + 400f;
        }
        // the track's curvature (1/m, + = left) averaged over 50 m round s
        double CurvAt(double s)
        {
            var t = g.track; int w = Mathf.Max(1, (int)(25.0 / t.ds)), i0 = (int)System.Math.Floor(s / t.ds); double c = 0;
            for (int k = -w; k <= w; k++) c += t.pts[(((i0 + k) % t.N) + t.N) % t.N].curv;
            return c / (2 * w + 1);
        }
        // the low drone's speed (m/s) at s: by the bend's radius (from the curvature ahead and behind), 34 to 82
        double DroneV(double s)
        {
            double c = System.Math.Max(System.Math.Abs(CurvAt(s)), System.Math.Max(System.Math.Abs(CurvAt(s + 40)), System.Math.Abs(CurvAt(s - 25))));
            double v = 5.2 * System.Math.Sqrt(1.0 / System.Math.Max(c, 1e-5));
            return System.Math.Max(34.0, System.Math.Min(82.0, v));
        }

        // T1. the lap from above, turning slowly (yaw), tilting up a little and pushing in
        void TourMap(float u, out Vector3 pos, out Quaternion rot, out float fov, out float near)
        {
            float e = u * (2f - u) * 0.35f + u * 0.65f; // (a slow drift that settles a little, no start from rest: it opens moving)
            var q = Quaternion.Euler(Mathf.Lerp(MapPitchA, MapPitchB, e), mapYaw - MapYawSwing * 0.5f + MapYawSwing * e, 0f);
            Vector3 mid = Vector3.Lerp(mapMidA, mapMidB, e);
            float D = Mathf.Lerp(mapDA, mapDB, e);
            pos = mid - (q * Vector3.forward) * D;
            rot = q * Shake(0.06f, 0.12f, 3.7f);
            fov = Fit(MapFov); near = Mathf.Lerp(mapNearA, mapNearB, e);
        }
        // T2. a helicopter run along the start straight towards turn one, from its outside, lower as it goes
        void TourStraight(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = u * 0.82f + Smooth(u) * 0.18f; // (moving from the first frame; a touch of ease at the end)
            Vector3 a = TrackAt(strA + (strB - strA) * e, out _, out Vector3 n, out _);
            pos = a + n * (strSide * 32f) + Vector3.up * (40f - 10f * e);
            pos = Above(pos, 18f);
            Vector3 look = TrackAt(strLook, out _, out _, out _) + Vector3.up * 2f;
            fov = Fit(Mathf.Lerp(50f, 42f, e));
            rot = Aim(pos, look, fov, 0f, 0.1f) * Shake(0.14f, 0.35f, 11.3f);
        }
        // T4. the low drone run onto the grid straight: 12 m over the road, looking 55 m ahead, banking into bends
        void TourLow(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float f = Mathf.Clamp01(u) * (lowS.Length - 1); int k = Mathf.Min(lowS.Length - 2, (int)f);
            double s = lowBase + Mathf.Lerp(lowS[k], lowS[k + 1], f - k);
            Vector3 a = TrackAt(s, out _, out _, out _), ahead = TrackAt(s + 55.0, out _, out _, out _);
            pos = Above(a + Vector3.up * 12f, 9f);
            float bank = Mathf.Clamp((float)(CurvAt(s + 20.0) * 1100.0), -14f, 14f); // (+ = a left bend: lean left)
            fov = Fit(60f);
            rot = Aim(pos, ahead + Vector3.up * 2.5f, fov, 0f, 0.05f) * Quaternion.AngleAxis(bank, Vector3.forward) * Shake(0.2f, 1.1f, 17.9f);
        }

        // ---- the lap's line over the circuit from above (T1): a soft red ribbon (a halo, then a white-hot core over it, in one
        // mesh: one draw call, drawn over everything), 6 vertices per point, ~3-4 px wide. It draws itself on from the start
        // line round the lap (a bright head), then fades before the cut. Built once; only its colours change while it shows.
        const float LineOn = 0.5f, LineDraw = 3.0f, LineFade = 0.7f;
        void BuildLine(Vector3[] pts, float halfH)
        {
            int m = pts.Length; mapM = m;
            float pxPerM = Screen.height / (2f * halfH); // (halfH: the half height of the view at the lap's distance, m)
            float core = Mathf.Max(2f, 1.7f / pxPerM * Mathf.Max(1f, Screen.height / 720f)), halo = core * 3.6f;
            var v = new Vector3[(m + 1) * 6]; var tri = new int[m * 24];
            for (int k = 0; k <= m; k++)
            {
                Vector3 p = pts[k % m], prev = pts[(k - 1 + m) % m], next = pts[(k + 1) % m];
                Vector3 side = Vector3.Cross(Vector3.up, Flat(next - prev)); p.y += 2f;
                int b = k * 6;
                v[b] = p - side * halo; v[b + 1] = p; v[b + 2] = p + side * halo;
                v[b + 3] = p - side * core; v[b + 4] = p; v[b + 5] = p + side * core;
            }
            int t = 0;
            for (int pass = 0; pass < 2; pass++) // the halo strip first, the core over it
                for (int k = 0; k < m; k++)
                    for (int h = 0; h < 2; h++)
                    {
                        int a0 = k * 6 + pass * 3 + h, a1 = a0 + 1, b0 = a0 + 6, b1 = a1 + 6;
                        tri[t++] = a0; tri[t++] = b0; tri[t++] = a1; tri[t++] = a1; tri[t++] = b0; tri[t++] = b1;
                    }
            mapCol = new Color32[v.Length];
            mapMesh = new Mesh { name = "TourLine" };
            if (v.Length > 65000) mapMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mapMesh.vertices = v; mapMesh.colors32 = mapCol; mapMesh.triangles = tri;
            mapMesh.bounds = new Bounds(mapMidA, new Vector3(1e5f, 1e4f, 1e5f));
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null || !sh.isSupported) sh = Shader.Find("Sprites/Default");
            mapMat = new Material(sh) { name = "TourLine", renderQueue = 3500 };
            if (mapMat.HasProperty("_SrcBlend")) mapMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mapMat.HasProperty("_DstBlend")) mapMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mapMat.HasProperty("_Cull")) mapMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            if (mapMat.HasProperty("_ZWrite")) mapMat.SetInt("_ZWrite", 0);
            if (mapMat.HasProperty("_ZTest")) mapMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            mapGo = new GameObject("TourLine"); mapGo.AddComponent<LiveMesh>(); // (its colours change: kept readable)
            mapGo.AddComponent<MeshFilter>().sharedMesh = mapMesh;
            mapMr = mapGo.AddComponent<MeshRenderer>(); mapMr.sharedMaterial = mapMat;
            mapMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mapMr.receiveShadows = false;
            mapMr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mapMr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mapMr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; mapMr.allowOcclusionWhenDynamic = false;
            mapMr.enabled = false;
        }
        // per frame: lt = time into the lap-from-above shot (-1: another shot, the line hidden); dur = that shot's length
        void TourLine(float lt, float dur)
        {
            if (mapMr == null) return;
            bool on = lt >= 0f;
            if (mapMr.enabled != on) mapMr.enabled = on;
            if (!on) { mapShown = -1f; return; }
            float drawn = Smooth((lt - LineOn) / LineDraw), fade = 1f - Smooth((lt - (dur - LineFade - 0.15f)) / LineFade);
            float key = drawn * 3f + fade; // (unchanged: nothing to rewrite)
            if (Mathf.Abs(key - mapShown) < 1e-4f) return;
            mapShown = key;
            Color red = UiKit.Red; int m = mapM; float head = drawn * m;
            byte rr = (byte)(red.r * 255f), rg = (byte)(red.g * 255f), rb = (byte)(red.b * 255f);
            for (int k = 0; k <= m; k++)
            {
                float a = Mathf.Clamp01(head - k + 1f) * fade;                               // (the soft front edge)
                float glow = drawn < 1f ? Mathf.Exp(-Mathf.Max(0f, head - k) * 0.08f) : 0f;  // the bright head while it draws
                byte ah = (byte)(255f * a * Mathf.Min(1f, 0.38f + 0.5f * glow)), ac = (byte)(255f * a);
                float wc = 0.45f + 0.5f * glow; // the core's centre: from red towards white
                byte cr = (byte)Mathf.Lerp(rr, 255f, wc), cg = (byte)Mathf.Lerp(rg, 245f, wc), cb = (byte)Mathf.Lerp(rb, 235f, wc);
                int b = k * 6;
                mapCol[b] = new Color32(rr, rg, rb, 0); mapCol[b + 1] = new Color32(rr, rg, rb, ah); mapCol[b + 2] = new Color32(rr, rg, rb, 0);
                mapCol[b + 3] = new Color32(rr, rg, rb, 0); mapCol[b + 4] = new Color32(cr, cg, cb, ac); mapCol[b + 5] = new Color32(rr, rg, rb, 0);
            }
            mapMesh.colors32 = mapCol;
        }
        void TourDestroy()
        {
            if (mapGo != null) Object.Destroy(mapGo);
            if (mapMesh != null) Object.Destroy(mapMesh);
            if (mapMat != null) Object.Destroy(mapMat);
            mapGo = null; mapMesh = null; mapMat = null; mapMr = null;
            if (farSet && g.cam != null) { g.cam.farClipPlane = farWas; g.cam.cullingMask = maskWas; }
            farSet = false;
        }

        // the circuit's year (its first race / its opening) and its nickname: the caption over T3, in the game's own history
        // (Adi, Dec 17: "game's own history + true facts"; about the place, so it holds for any layout there). The
        // commentators tell the rest: keep in step with Tools/Voice/commentary_lines.py TRACK_TOUR.
        static void CircuitLore(string id, out string label, out string year, out string nick)
        {
            label = "Opened"; year = null; nick = null;
            switch (id)
            {
                case "monaco": label = "First race"; year = "1929"; nick = "The jewel of the season"; break;
                case "spa": label = "First race"; year = "1922"; nick = "Born on the forest roads"; break;
                case "monza": year = "1922"; nick = "The temple of speed"; break;
                case "silverstone": label = "First race"; year = "1948"; nick = "Where the championship began"; break;
                case "suzuka": year = "1962"; nick = "Born as a test track"; break;
                case "austin": year = "2012"; nick = "Racing under the Texas sun"; break;
                case "budapest": year = "1986"; nick = "Built in eight months"; break;
                case "catalunya": year = "1991"; nick = "Every team's testing ground"; break;
                case "spielberg": label = "First race"; year = "1969"; nick = "High in the Styrian mountains"; break;
                case "zandvoort": label = "First race"; year = "1948"; nick = "Racing by the North Sea"; break;
            }
        }

        // ---------------------------------------------------------------- the shots
        // 1a. high over the showcase corner, drifting along it and down (the circuit, its run-off, the straight after it)
        void FlyCorner(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            Vector3 a = TrackAt(cornerS, out Vector3 tg, out Vector3 n, out _);
            Vector3 o = -n * cornerSign; // the outside of the bend
            pos = a + o * (135f - 20f * e) + tg * (-75f + 50f * e); pos.y = a.y + 78f - 14f * e;
            pos = Above(pos, 25f);
            fov = Fit(64f);
            rot = Aim(pos, a + tg * 35f, fov, 0f, 0.06f) * Shake(0.22f, 0.3f, 1.7f);
        }
        // 1b. down over the back of the field onto the player's car, the drone easing to a stop behind it
        void FlyGrid(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            Vector3 a = TrackAt(playerS - 46.0, out _, out Vector3 na, out _) + na * (float)(playerLat * 0.2) + Vector3.up * 26f;
            Vector3 b = TrackAt(playerS - 14.0, out _, out Vector3 nb, out _) + nb * (float)(playerLat * 0.6) + Vector3.up * 8f;
            pos = Above(Vector3.Lerp(a, b, e), 3f);
            fov = Fit(Mathf.Lerp(58f, 48f, e));
            rot = Aim(pos, g.model.transform.position + Vector3.up * 0.45f, fov, 0f, -0.15f) * Shake(0.18f, 0.4f, 7.3f);
        }
        // 2a. the garage: long lens from the fast lane, he walks out of the team's garage towards us
        void Garage(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            Vector3 bf = Vector3.Cross(Vector3.up, bg); // along the lane
            pos = bc - bg * 3.4f + bf * (2.4f - 0.5f * e); pos.y = GroundAt(pos, bc.y) + 0.95f;
            Vector3 subj = rigPos + Vector3.up * 1.25f;
            Vector3 right = Vector3.Cross(Vector3.up, subj - pos).normalized;
            fov = Fit(25f);
            rot = Aim(pos, subj, fov, -0.28f * Sgn(Vector3.Dot(-bg, right)), 0.06f) * Shake(0.35f, 0.9f, 10.9f);
        }
        // (pits) 1b. down over the start straight onto the pit lane: the drone eases to a stop off the pit wall, looking
        //    along the row of boxes (every car in its box, outside the garages)
        void FlyPits(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u); Vector3 up = Vector3.up;
            double um = 0.5 * (uFront + uBack), qm = qFront + 0.2;
            lane.Pos(um, lane.side * qm, out double mx, out double my);
            lane.Pos(um + 1, lane.side * qm, out double fx, out double fy); lane.Pos(um, lane.side * (qm + 1), out double gx, out double gy);
            Vector3 m = new Vector3((float)mx, 0f, (float)my); m.y = GroundAt(m, g.model.transform.position.y);
            Vector3 f = Flat(new Vector3((float)(fx - mx), 0f, (float)(fy - my))), o = Flat(new Vector3((float)(gx - mx), 0f, (float)(gy - my)));
            Vector3 a = m - o * 64f - f * 85f + up * 42f, b = m - o * 13f - f * 25f + up * 13f;
            pos = Above(Vector3.Lerp(a, b, e), 3f);
            fov = Fit(Mathf.Lerp(56f, 48f, e));
            rot = Aim(pos, m + o * 0.5f + up * 0.6f, fov, 0f, 0f) * Shake(0.18f, 0.4f, 5.9f);
        }
        // (pits) 3a. the team's box: wide and high from the fast lane over his car, he walks out of the back of the garage
        //    towards it (a slow push in)
        void BoxWide(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            CarFrame(out Vector3 c, out Vector3 f, out float along);
            pos = c - outer * (6.4f - 0.6f * e) + f * (along + 2.6f - 0.5f * e); pos.y = GroundAt(pos, c.y) + 2.5f - 0.3f * e;
            Vector3 subj = Vector3.Lerp(rigPos + Vector3.up * 1.2f, c + Vector3.up * 0.6f, 0.25f);
            Vector3 right = Vector3.Cross(Vector3.up, subj - pos).normalized;
            fov = Fit(Mathf.Lerp(36f, 31f, e));
            rot = Aim(pos, subj, fov, 0.12f * Sgn(Vector3.Dot(f, right)), 0.04f) * Shake(0.25f, 0.7f, 9.7f);
        }
        // (pits) 3b. from inside the garage, behind him and to one side at head height, as he walks out to his car
        void Walk2(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            CarFrame(out Vector3 c, out Vector3 f, out float along);
            pos = c + f * (along + 0.95f) + outer * (5.6f - 0.7f * e); pos.y = GroundAt(pos, c.y) + 1.62f;
            Vector3 subj = Vector3.Lerp(rigPos + Vector3.up * 1.35f, c + f * along + Vector3.up * 0.6f, 0.4f);
            fov = Fit(Mathf.Lerp(46f, 42f, e));
            rot = Aim(pos, subj, fov, 0f, 0.05f) * Shake(0.3f, 0.8f, 19.1f);
        }
        // (pits) 4a. the pit lane opens: from over the fast lane past the first box, back up the row; the field pulls out
        //    one by one from the front and comes down the lane towards (and under) the camera
        void LaneOut(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            double uc = System.Math.Min(uFront + 27 - 2.0 * e, lane.sExit - 5);
            double qc = lane.side * lane.BaseLat(uc) - 1.3; // (over the fast lane, its pit-wall half)
            lane.Pos(uc, lane.side * qc, out double x, out double y);
            pos = new Vector3((float)x, 0f, (float)y); float gy = GroundAt(pos, g.model.transform.position.y); pos.y = gy + 4.6f;
            lane.Pos(uFront - 14, lane.side * (qFront - 1.5), out double ax, out double ay);
            Vector3 subj = new Vector3((float)ax, gy + 0.7f, (float)ay);
            fov = Fit(36f);
            rot = Aim(pos, subj, fov, 0f, 0f) * Shake(0.08f, 0.45f, 21.7f);
        }
        // (pits) 4b. behind his car as it pulls out after the car in front: on his own path 8.5 m back, 3 m up
        void PlayerOut(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            OutPose(nr, RClock(T), g.car.cfg.wheelbase, out _, out _, out _, out _, out _, out _, out double d);
            PathAt(nr, d - 8.5, out double x, out double y);
            var tr = g.model.transform;
            pos = new Vector3((float)x, 0f, (float)y); pos.y = GroundAt(pos, tr.position.y) + 3.0f;
            Vector3 subj = tr.position + Flat(tr.forward) * 5f + Vector3.up * 0.4f;
            fov = Fit(44f);
            rot = Aim(pos, subj, fov, 0f, 0.05f) * Shake(0.15f, 0.6f, 27.1f);
        }
        // 5. down the grid: from just ahead of the front row, between the two columns above head height, the camera runs
        //    back to his car (every driver's name over his car as it passes: Tags) and settles on it from its front quarter
        void GridRun(float lt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float tv = lt - RunLead;
            double sc = runS0 - RunDist(tv);
            float settle = Smooth((tv - runTravel + 0.6f) / 1.4f);
            Vector3 p = TrackAt(sc, out _, out Vector3 n, out _);
            pos = p + n * (float)(playerLat * 0.5 * settle) + Vector3.up * (1.7f - 0.45f * settle);
            Vector3 look = TrackAt(sc - 18.0, out _, out _, out _) + Vector3.up * 0.4f;
            Vector3 subj = Vector3.Lerp(look, g.model.transform.position + Vector3.up * 0.55f, settle);
            fov = Fit(Mathf.Lerp(52f, 36f, settle));
            rot = Aim(pos, subj, fov, 0f, 0f) * Shake(0.1f, 0.5f, 33.1f);
        }
        // m the grid run has gone t s after it starts: eased in, RunV, eased out (runTravel s in all)
        double RunDist(float t)
        {
            double D = runS0 - runS1; if (D <= 0 || t <= 0f) return 0;
            float T1 = runTravel, ta = Mathf.Min(RunEase, T1 * 0.5f);
            if (t >= T1) return D;
            double v = D / (T1 - ta);
            if (t < ta) return 0.5 * v / ta * t * t;
            if (t < T1 - ta) return 0.5 * v * ta + v * (t - ta);
            double r = T1 - t; return D - 0.5 * v / ta * r * r;
        }
        // 2b. on the grid: low at the front quarter, his car's nose in the foreground, he walks up to the cockpit
        void GridWalk(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            CarFrame(out Vector3 c, out Vector3 f, out float along);
            pos = c + f * (along + 4.6f - 0.4f * e) + outer * 2.9f; pos.y = Mathf.Max(c.y, GroundAt(pos, c.y)) + 0.55f;
            Vector3 cockpit = c + f * along + Vector3.up * 0.8f;
            Vector3 subj = Vector3.Lerp(rigPos + Vector3.up * 1.15f, cockpit, 0.2f);
            Vector3 right = Vector3.Cross(Vector3.up, -f);
            fov = Fit(30f);
            rot = Aim(pos, subj, fov, 0.25f * Sgn(Vector3.Dot(outer, right)), 0.05f) * Shake(0.3f, 0.85f, 13.3f);
        }
        // 3a. Lock the shot once at the cockpit edge, independently of the driver's pose.
        bool edgeLocked;
        Vector3 edgePosition;
        Quaternion edgeRotation;
        float edgeFov;
        float SkyW() => edgeEnd > 0f ? Smooth((T - (edgeEnd - 3.65f)) / 0.90f) * (1f - Smooth((T - (edgeEnd - 2.58f)) / 0.78f)) : 0f;
        void Edge(out Vector3 pos, out Quaternion rot, out float fov)
        {
            if (!edgeLocked)
            {
                CarFrame(out Vector3 c, out Vector3 f, out float along);
                edgePosition = c + f * (along + 0.8f) - outer * 1.45f;
                edgePosition.y = rigPos.y + 1.55f;
                edgeFov = Fit(27f);
                edgeRotation = Aim(edgePosition, rigPos + Vector3.up * 1.39f, edgeFov, 0f, 0f);
                edgeLocked = true;
            }
            pos = edgePosition; rot = edgeRotation; fov = edgeFov;
        }
        // 3b. climbing in: from the car's other side, ahead of the cockpit and high (the halo, his hands on it and the
        // seat in view; his legs on the far sidepod behind the car's flank), a slow push in
        void ClimbCam(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            var bt = g.model.body != null ? g.model.body : g.model.transform;
            float s = Vector3.Dot(outer, bt.right) >= 0f ? 1f : -1f;
            Quaternion q = bt.rotation; Vector3 o = bt.position;
            pos = Above(o + q * new Vector3(-1.6f * s, 2.3f - 0.2f * e, 1.6f - 0.2f * e), 0.5f);
            Vector3 subj = o + q * new Vector3(0.35f * s, 0.9f, 0.35f);
            fov = Fit(Mathf.Lerp(48f, 44f, e));
            rot = Aim(pos, subj, fov, 0f, 0f) * Shake(0.25f, 0.7f, 23.1f);
        }
        // 3c. his eyes: looking down at the wheel, visor down (Gui), ignition, then up to the road
        void Onboard(float lt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            var tr = g.model.transform;
            float sy = g.seatUpCm * 0.01f, sz = g.seatFwdCm * 0.01f;
            pos = tr.TransformPoint(new Vector3(0f, 0.76f + sy, 0.30f + sz));
            Vector3 ahead = tr.TransformPoint(new Vector3(0f, 0.76f + sy, 30f));
            Vector3 wheel = g.model.SteerWheel != null ? g.model.SteerWheel.position + tr.up * 0.03f : tr.TransformPoint(new Vector3(0f, 0.62f, 0.8f));
            Quaternion down = Quaternion.LookRotation(wheel - pos, tr.up), fwd = Quaternion.LookRotation(ahead - pos, Vector3.up);
            float k = Smooth((lt - 1.9f) / 1.3f);
            float ign = ignAt < 0f ? 0f : Mathf.Clamp01((T - ignAt - 0.3f) / 0.2f) * (1f - 0.6f * Mathf.Clamp01((T - ignAt - 0.6f) / 1.5f));
            float vib = ign * 0.07f * (Mathf.PerlinNoise(T * 31f, 3.3f) - 0.5f);
            rot = Quaternion.Slerp(down, fwd, k) * Shake(0.12f, 1.1f, 21.1f) * Quaternion.Euler(vib * 10f, vib * 6f, vib * 4f);
            fov = g.fovCockpit;
        }
        // 4. low TV shot down the grid: the track edge 9 m ahead of the player on his side, long lens back at his car
        //    with the field behind it, a slow creep inwards and zoom in
        void GridTv(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float e = Smooth(u);
            Vector3 p = TrackAt(playerS + 9.5, out _, out Vector3 n, out int i);
            float hw = (float)g.track.HalfWidth(i), side = playerLat >= 0 ? 1f : -1f;
            float lat = Mathf.Min(Mathf.Max(hw - 0.9f - 0.5f * e, (float)StartGrid.Lateral + 1.3f), hw - 0.2f);
            pos = p + n * (side * lat) + Vector3.up * (0.62f - 0.04f * e);
            Vector3 subj = g.model.transform.position + Vector3.up * 0.5f;
            Vector3 right = Vector3.Cross(Vector3.up, subj - pos).normalized;
            fov = Fit(Mathf.Lerp(25f, 21.5f, e));
            rot = Aim(pos, subj, fov, 0.22f * Sgn(Vector3.Dot(outer, right)), -0.1f) * Shake(0.07f, 0.5f, 25.7f);
        }
        // 4b. (chase views) the hand-over: up and over the car into the chase camera's exact pose
        void Crane(float u, out Vector3 pos, out Quaternion rot, out float fov)
        {
            u = Mathf.Clamp01(u); float e = UiKit.EaseInOut(u);
            GridTv(1f, out Vector3 p0, out Quaternion r0, out float f0);
            ChasePose(out Vector3 p3, out Quaternion r3, out float f3);
            Vector3 cf = Flat(g.model.transform.forward);
            Vector3 p1 = p0 + Vector3.up * 5f + (p3 - p0) * 0.15f, p2 = p3 - cf * 9f + Vector3.up * 4f;
            float w = 1f - e;
            pos = w * w * w * p0 + 3f * w * w * e * p1 + 3f * w * e * e * p2 + e * e * e * p3;
            Quaternion onCar = Quaternion.LookRotation(g.model.transform.position + Vector3.up * 0.6f - pos, Vector3.up);
            rot = Quaternion.Slerp(Quaternion.Slerp(r0, onCar, Smooth(u / 0.35f)), r3, Smooth((u - 0.55f) / 0.45f));
            fov = Mathf.Lerp(f0, f3, Smooth(u));
        }
        // GameManager.LateUpdate's (rigid) chase / far chase pose with the car at rest
        void ChasePose(out Vector3 pos, out Quaternion rot, out float fov)
        {
            var tr = g.model.transform;
            float back = userCam == 0 ? 6.2f : 10f, up = userCam == 0 ? 2f : 3.4f;
            Vector3 b = tr.position, upV = tr.up, fw = tr.forward;
            pos = b + upV * up - fw * back;
            rot = Quaternion.LookRotation(b + upV * 0.7f + fw * 6f - pos, Vector3.up);
            fov = Fit(g.fovChase);
        }

        // ---------------------------------------------------------------- camera helpers
        // look at subject so that it sits at (nx, ny) on the screen (-1..1, + = right / up): rule of thirds = +-0.33
        Quaternion Aim(Vector3 pos, Vector3 subject, float fov, float nx, float ny)
        {
            Vector3 d = subject - pos; if (d.sqrMagnitude < 1e-6f) d = Vector3.forward;
            float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), th = tv * Mathf.Max(0.5f, g.cam.aspect);
            float yaw = Mathf.Atan(th * -nx) * Mathf.Rad2Deg, pitchUp = Mathf.Atan(tv * -ny) * Mathf.Rad2Deg;
            return Quaternion.LookRotation(d, Vector3.up) * Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitchUp, Vector3.right);
        }
        // handheld / drone float: smooth noise (degrees, Hz)
        Quaternion Shake(float amp, float hz, float seed)
        {
            float t = T * hz;
            float p = (Mathf.PerlinNoise(t, seed) - 0.5f) * 2f * amp;
            float y = (Mathf.PerlinNoise(seed + 13.1f, t * 0.9f) - 0.5f) * 2.4f * amp;
            float r = (Mathf.PerlinNoise(t * 0.7f, seed + 31.7f) - 0.5f) * 1.2f * amp;
            return Quaternion.Euler(p, y, r);
        }
        // a field of view framed for 16:9 keeps its side-to-side view on wider phones (as the chase camera does)
        float Fit(float fov)
        {
            float a = Mathf.Max(0.5f, g.cam.aspect);
            return a > 16f / 9f ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (16f / 9f) / a) : fov;
        }
        static Vector3 Above(Vector3 p, float clear) { if (WorldBuilder.Height != null) p.y = Mathf.Max(p.y, WorldBuilder.H(p.x, p.z) + clear); return p; }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward; }
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float Sgn(float v) => v >= 0f ? 1f : -1f;

        // the player's car: ground point, flat forward, and how far ahead of it the cockpit (eye point) is (m)
        void CarFrame(out Vector3 c, out Vector3 f, out float along)
        {
            var tr = g.model.transform;
            c = tr.position; f = Flat(tr.forward);
            along = Vector3.Dot(tr.TransformPoint(new Vector3(0f, 0.76f, 0.30f)) - c, f);
        }

        // a point of the centreline at lap distance s (any s; it wraps), its direction and the track normal (flat, unit)
        Vector3 TrackAt(double s, out Vector3 tangent, out Vector3 normal, out int idx)
        {
            var t = g.track; double fi = s / t.ds;
            int i0 = (int)System.Math.Floor(fi); float a = (float)(fi - i0);
            i0 = ((i0 % t.N) + t.N) % t.N; int i1 = (i0 + 1) % t.N;
            var p = t.pts[i0]; var q = t.pts[i1];
            float x = (float)(p.x + (q.x - p.x) * a), z = (float)(p.y + (q.y - p.y) * a);
            tangent = Flat(new Vector3((float)(p.tx + (q.tx - p.tx) * a), 0f, (float)(p.ty + (q.ty - p.ty) * a)));
            normal = Flat(new Vector3((float)(p.nx + (q.nx - p.nx) * a), 0f, (float)(p.ny + (q.ny - p.ny) * a)));
            idx = a < 0.5f ? i0 : i1;
            return new Vector3(x, WorldBuilder.H(x, z), z);
        }

        // the corner to open on: the strongest sustained bend (curvature averaged over +-50 m, so chicanes cancel out)
        // in the second half of the lap, the later the better (it leads onto the straight and the grid)
        static double ShowcaseCorner(Track t, out float sign)
        {
            int n = t.N, w = Mathf.Max(1, (int)(50.0 / t.ds)), step = Mathf.Max(1, (int)(4.0 / t.ds));
            double best = -1, bestS = t.length * 0.85; sign = 1f;
            for (int i = n / 2; i < (int)(n * 0.97); i += step)
            {
                double c = 0; int cnt = 0;
                for (int k = -w; k <= w; k += step) { c += t.pts[((i + k) % n + n) % n].curv; cnt++; }
                c /= System.Math.Max(1, cnt);
                double score = System.Math.Abs(c) * (0.6 + (double)i / n);
                if (score > best) { best = score; bestS = i * t.ds; sign = c >= 0 ? 1f : -1f; }
            }
            return bestS;
        }

        // ---------------------------------------------------------------- the run down the grid: every driver's full name
        // (Adi, Dec 8: "the full name tag of the car on the right side and the car on the left side ... till our car").
        // The grid's drivers are listed by initial (AiDriver.DriverProfile.Grid, Season); their first names, made up here
        static readonly string[] FullNames = {
            "K. Arden", "Kai Arden", "M. Voss", "Marcel Voss", "L. Hartwell", "Liam Hartwell", "N. Lindqvist", "Nils Lindqvist",
            "G. Rowe", "Gideon Rowe", "O. Pascoe", "Owen Pascoe", "I. Haddad", "Idris Haddad", "C. Salazar-Rey", "Cristian Salazar-Rey",
            "A. Albrecht", "Anton Albrecht", "F. Alvaro", "Facundo Alvaro", "P. Garnier", "Paul Garnier", "N. Holz", "Niklas Holz",
            "E. Okafor", "Emeka Okafor", "Y. Tanaka", "Yuto Tanaka", "O. Bergman", "Oskar Bergman", "G. Bastos", "Gabriel Bastos",
            "F. Colombo", "Fabio Colombo", "A. Lindahl", "Axel Lindahl", "S. Paredes", "Santiago Paredes", "V. Bergstrom", "Viggo Bergstrom",
            "L. Strand", "Lukas Strand", "N. Raske", "Nico Raske", "V. Raske", "Viktor Raske", "J. Varenne", "Julien Varenne" }; // (Varenne: the quick race's team-mate, GameManagerMate.cs)
        static string FullName(string n)
        {
            for (int i = 0; i + 1 < FullNames.Length; i += 2) if (FullNames[i] == n) return FullNames[i + 1];
            return n ?? "";
        }
        const float TagSz = 9.5f;
        // a tag shows the driver's name only, 16 characters at most: "First Last"; longer: "F. Last"; still longer: cut
        static string TagName(string n)
        {
            n = (n ?? "").Trim();
            if (n.Length <= 16) return n;
            int sp = n.IndexOf(' ');
            if (sp > 0) { string s2 = n.Substring(0, 1) + ". " + n.Substring(sp + 1); if (s2.Length <= 16) return s2; n = s2; }
            return n.Substring(0, 16).TrimEnd();
        }
        void BuildTags(int slot, string driver)
        {
            int ns = nr + 1; slotCar = new int[ns]; tagName = new string[ns]; tagPos = new string[ns]; tagCol = new Color[ns];
            tagW = new float[ns]; tagPW = new float[ns];
            for (int k = 0; k < nr; k++)
            {
                int sl = k < slot ? k : k + 1; if (sl >= ns) continue;
                var who = g.rivals[k].who;
                slotCar[sl] = k; tagName[sl] = TagName(FullName(who.name)).ToUpperInvariant(); tagCol[sl] = new Color(who.r, who.g, who.b);
            }
            if (slot >= 0 && slot < ns) { slotCar[slot] = -1; tagName[slot] = TagName(driver).ToUpperInvariant(); tagCol[slot] = suit; }
            for (int sl = 0; sl < ns; sl++) { tagPos[sl] = (sl + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); if (tagName[sl] == null) tagName[sl] = ""; }
        }
        // the name tags just over the cars ahead of the run's camera (the nearest rows: 3.5 to 26 m ahead), the nearest drawn
        // last: the grid position on the team colour, the full name on a dark plate; his own underlined in the accent
        void Tags(float lb)
        {
            if (tagName == null) return;
            float k1 = UiKit.U(1f);
            if (tagWFor != k1)
            {
                tagWFor = k1; // (measured once per screen size)
                for (int i = 0; i < tagName.Length; i++)
                {
                    tagW[i] = UiKit.Width(tagName[i], UiKit.Black, TagSz) + UiKit.U(14f);
                    tagPW[i] = Mathf.Max(UiKit.U(18f), UiKit.Width(tagPos[i], UiKit.Black, TagSz) + UiKit.U(10f));
                }
            }
            var cam = g.cam; Vector3 cp = cam.transform.position, cf = Flat(cam.transform.forward);
            float H = Screen.height, h = UiKit.U(19f);
            for (int sl = tagName.Length - 1; sl >= 0; sl--)
            {
                int k = slotCar[sl]; Vector3 p;
                if (k < 0) p = g.model.transform.position;
                else { if (k >= g.rivals.Count) continue; var c = g.rivals[k].car; p = new Vector3((float)c.x, 0f, (float)c.y); p.y = GroundAt(p, cp.y - 1.5f); }
                float ahead = Vector3.Dot(p - cp, cf);
                float a = Mathf.Clamp01((ahead - 3.5f) / 2.5f) * Mathf.Clamp01((26f - ahead) / 7f);
                if (a <= 0.01f) continue;
                // viewport x screen, not WorldToScreenPoint: on the phone the race camera draws into RenderScale's smaller target, and
                // its pixels are not the screen's (the tags slid left / down, off their cars)
                Vector3 sp = cam.WorldToViewportPoint(p + Vector3.up * 1.02f); sp.x *= Screen.width; sp.y *= H; // (the top of the halo)
                if (sp.z < 0.5f) continue;
                float pw = tagPW[sl], nw = tagW[sl], x = sp.x - (pw + nw) * 0.5f, y = H - sp.y - h - UiKit.U(4f);
                if (y < lb + UiKit.U(2f) || y > H - lb - h) continue;
                Color tc = tagCol[sl];
                UiKit.PushAlpha(a);
                UiKit.Rect(new Rect(x, y, pw, h), tc);
                UiKit.Text(new Rect(x, y, pw, h), tagPos[sl], UiKit.Black, TagSz, Lum(tc) > 0.6f ? UiKit.Ink : Color.white, TextAnchor.MiddleCenter);
                UiKit.Rect(new Rect(x + pw, y, nw, h), new Color(0.035f, 0.04f, 0.055f, 0.86f));
                UiKit.Text(new Rect(x + pw + UiKit.U(7f), y, nw - UiKit.U(7f), h), tagName[sl], UiKit.Black, TagSz, Color.white);
                if (k < 0) UiKit.Rect(new Rect(x, y + h, pw + nw, UiKit.U(1.8f)), UiKit.AccentHi);
                UiKit.PopAlpha();
            }
        }

        // ---------------------------------------------------------------- overlay (OnGUI, instead of the HUD)
        public void Gui()
        {
            if (finished || Event.current.type != EventType.Repaint) return;
            var s = shots[ShotAt(T)]; float lt = T - s.t0;
            float W = Screen.width, H = Screen.height;

            // the visor coming down (onboard): a tinted pane slides from the top, its lip catching the light
            if (s.k == K.Cockpit)
            {
                float c = UiKit.EaseInOut((lt - 0.2f) / 0.6f), tint = 0.3f * (1f - Mathf.Clamp01((lt - 2.4f) / 1.0f));
                if (c > 0f && tint > 0.004f)
                {
                    var col = new Color(0.03f, 0.04f, 0.075f, tint);
                    float edge = H * c;
                    UiKit.Rect(new Rect(0, 0, W, edge), col);
                    if (c < 0.999f)
                    {
                        UiKit.Gradient(new Rect(0, edge, W, UiKit.U(30)), col, new Color(col.r, col.g, col.b, 0f));
                        UiKit.Rect(new Rect(0, edge - UiKit.U(1.6f), W, UiKit.U(1.6f)), new Color(1f, 1f, 1f, 0.16f));
                    }
                }
            }

            // letterbox bars (they open up during the hand-over)
            float bars = 1f;
            if (s.k == K.GridTv && crane) bars = 1f - Smooth((lt - TvMain) / (Handover * 0.8f));
            if (skipping) bars *= 1f - skipT / SkipFade;
            float lb = UiKit.U(18f) * bars;
            if (s.k == K.GridRun) Tags(lb); // (the drivers' names, under the bars)
            if (lb > 0.5f) { UiKit.Rect(new Rect(0, 0, W, lb), Color.black); UiKit.Rect(new Rect(0, H - lb, W, lb), Color.black); }

            // the caption of this shot (lower third)
            if (s.cap != null)
            {
                float end = s.k == K.GridTv ? TvMain : s.dur;
                Caption(s.cap, lt - s.cap.from, end - s.cap.from, lb);
            }

            // tap to skip
            if (T > 0.6f && !skipping && !g.shotIntro)
            {
                float a = Mathf.Clamp01((T - 0.6f) / 0.5f) * (s.k == K.GridTv && crane ? 1f - Mathf.Clamp01((lt - TvMain) / 0.5f) : 1f);
                if (a > 0.01f)
                {
                    var safe = UiKit.Safe;
                    float tw = UiKit.Width(tapTxt, UiKit.Semi, 7.2f), w = tw + UiKit.U(34), h = UiKit.U(22);
                    var r = new Rect(safe.xMax - UiKit.U(16) - w, safe.yMax - UiKit.U(12) - h - lb, w, h);
                    UiKit.PushAlpha(a);
                    UiKit.Rect(r, new Color(0f, 0f, 0f, 0.42f), 11f);
                    UiKit.Outline(r, new Color(1f, 1f, 1f, 0.14f), 11f, 0.7f);
                    UiKit.Text(new Rect(r.x + UiKit.U(11), r.y, tw, h), tapTxt, UiKit.Semi, 7.2f, new Color(1f, 1f, 1f, 0.85f));
                    UiKit.Icon(new Rect(r.xMax - UiKit.U(19), r.center.y - UiKit.U(5), UiKit.U(10), UiKit.U(10)), UiKit.IconNext, new Color(1f, 1f, 1f, 0.85f));
                    UiKit.PopAlpha();
                }
            }

            // black: in from the loading screen, the dip into the cockpit, a skip
            float black = 1f - Mathf.Clamp01(T / 0.6f);
            if (dipAt > 0f) black = Mathf.Max(black, 1f - Mathf.Abs(T - dipAt) / DipHalf);
            if (cutAt > 0f) black = Mathf.Max(black, 1f - Mathf.Abs(T - cutAt) / DipHalf);
            if (skipping) black = Mathf.Max(black, skipT / SkipFade);
            if (black > 0.004f) UiKit.Rect(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, Mathf.Clamp01(black)));
        }

        // F1-TV lower third, bottom left: a small red-ticked eyebrow, then the title bar (dark, team-colour edge) over the
        // sub bar; the driver card has his number on a team-colour block in front. Wipes in from the left.
        void Caption(Cap c, float lt, float dur, float lb)
        {
            if (dur < 1.2f) return;
            float wipe = UiKit.EaseOut((lt - 0.25f) / 0.45f), fade = Mathf.Clamp01((dur - 0.12f - lt) / 0.3f);
            if (wipe <= 0.01f || fade <= 0.01f) return;
            var safe = UiKit.Safe;
            string title = UiKit.Upper(c.title), sub = UiKit.Upper(c.sub), eye = UiKit.Caps(c.eyebrow);
            const float TitleSz = 12.5f, SubSz = 7.6f, EyeSz = 6.6f, NumSz = 15f;
            float pad = UiKit.U(10), h1 = UiKit.U(27), h2 = UiKit.U(17), eh = UiKit.U(13), gap = UiKit.U(3);
            bool card = c.block != null;
            float box = card ? Mathf.Max(h1 + h2, UiKit.Width(c.block, UiKit.Black, NumSz) + UiKit.U(14)) : 0f;
            float w = Mathf.Max(UiKit.Width(title, UiKit.Black, TitleSz), UiKit.Width(sub, UiKit.Semi, SubSz)) + 2f * pad + UiKit.U(4);
            w = Mathf.Max(w, UiKit.Width(eye, UiKit.Bold, EyeSz) + UiKit.U(8) - box);
            float full = box + w, hAll = eh + gap + h1 + h2;
            float x = safe.x + UiKit.U(18), y = safe.yMax - lb - UiKit.U(16) - hAll;
            Color team = card ? suit : c.edge.a > 0f ? c.edge : UiKit.Accent;
            UiKit.PushAlpha(fade);
            GUI.BeginGroup(new Rect(x, y, full * wipe + 1f, hAll + UiKit.U(4)));
            UiKit.Rect(new Rect(0, UiKit.U(2), UiKit.U(3), eh - UiKit.U(4)), UiKit.AccentHi);
            UiKit.TextShadow(new Rect(UiKit.U(7), 0, full, eh), eye, UiKit.Bold, EyeSz, new Color(1f, 1f, 1f, 0.92f));
            float y1 = eh + gap;
            if (card)
            {
                var br = new Rect(0, y1, box, h1 + h2);
                UiKit.Rect(br, team);
                UiKit.Gradient(br, new Color(1f, 1f, 1f, 0.10f), new Color(0f, 0f, 0f, 0.18f));
                UiKit.Rect(new Rect(0, y1 + h1 + h2 - UiKit.U(3), box, UiKit.U(3)), trimCol);
                UiKit.Text(br, c.block, UiKit.Black, NumSz, Lum(team) > 0.6f ? UiKit.Ink : Color.white, TextAnchor.MiddleCenter);
            }
            UiKit.Rect(new Rect(box, y1, w, h1), new Color(0.035f, 0.04f, 0.055f, 0.9f));
            UiKit.Rect(new Rect(box, y1, UiKit.U(3), h1 + h2), card ? new Color(1f, 1f, 1f, 0.85f) : team);
            UiKit.Text(new Rect(box + pad, y1, w - pad, h1), title, UiKit.Black, TitleSz, Color.white);
            UiKit.Rect(new Rect(box, y1 + h1, w, h2), new Color(0.13f, 0.14f, 0.17f, 0.88f));
            UiKit.Text(new Rect(box + pad, y1 + h1, w - pad, h2), sub, UiKit.Semi, SubSz, new Color(0.86f, 0.88f, 0.92f, 1f));
            GUI.EndGroup();
            UiKit.PopAlpha();
        }

        // ---------------------------------------------------------------- the end: everything back as it was
        // (full: the formation lap follows, GameManagerFormation.cs)
        void End() { bool f = full && !tourOnly; var gm = g; gm.PreRaceAbort(); if (f) gm.FormAfterTyres(); } // the starting tyres, then the formation lap

        // played out, skipped, dropped by a new start or an error: all restore the same things (GameManager.PreRaceAbort)
        public void Finish()
        {
            if (finished) return;
            finished = true;
            try
            {
                // still in the pit box / lane (a skip, a restart): the car to its grid slot; the rival moments put away
                if (posed) { posed = false; g.ParkOnGrid(); }
                PitGarage.PitOutClear = false; PitGarage.Film = false; PitGarage.FilmOwnBay = -1;
                VigDestroy();
                TourDestroy();
                for (int i = 0; i < hiddenDrivers.Count; i++) if (hiddenDrivers[i] != null) hiddenDrivers[i].enabled = true;
                hiddenDrivers.Clear();
                for (int i = 0; i < darkWheels.Count; i++) if (darkWheels[i] != null && darkWheels[i].Mat != null) darkWheels[i].Mat.SetTexture(DashId, darkTex[i]);
                darkWheels.Clear(); darkTex.Clear();
                if (g.model != null && g.model.WheelRig != null && g.model.WheelRig.Mat != null) g.model.WheelRig.Mat.SetVector(LedId, Vector4.zero);
                g.camMode = userCam;
                g.tvWasOn = true; g.camVel = Vector3.zero; g.tvCur = -1; g.tvCarIdx = -1; // the game's camera: a clean start, no swoop
                if (g.cam != null)
                {
                    if (userCam == 2) g.cam.fieldOfView = g.fovCockpit;
                    else if (userCam == 3) g.cam.fieldOfView = g.fovCockpit + 11f + 0.06f * g.haloBackPct;
                    else if (userCam != TvMode) g.cam.fieldOfView = Fit(g.fovChase);
                }
                g.ApplyAudio(); // the engine volume
                g.gridThr = 0;
                g.FpsWindowReset(2f); g.fpsAvg = g.FpsTarget; // the flyover's frame rate is not held against the race
                g.ClearRecording(); // the replay starts at the start, not with the cars standing on the grid
            }
            catch (System.Exception e) { Debug.LogWarning("PreRace finish: " + e.Message); }
            DestroyRig();
        }

        void DestroyRig()
        {
            VigDestroy(); CrewDestroy();
            if (blob != null) { blob.Destroy(); blob = null; }
            if (rig != null) { rig.Destroy(); rig = null; }
            if (root != null) { Object.Destroy(root); root = null; }
        }
    }
}
