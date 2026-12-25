// DebugShots.cs — automatic in-game screenshots for the WebGL build (Tools/Shots/shoot.py drives it headless).
// Off unless the page URL has ?shot=1, and the URL is only read in a WebGL player build, so Android (and the editor)
// never enter it. Example:
//   index.html?shot=1&track=Parkside&cars=6&quality=High&cam=chase,cockpit,tv&s=300,850,1450&w=1280&h=720&tod=afternoon
// Parameters (all optional except shot=1):
//   track    circuit name or id (Circuits.All, e.g. Parkside, Greenwood)          default Parkside
//   cars     rivals placed around the player (0-21)                       default 6
//   quality  Low | Medium | High | Ultra | Auto                                 default High
//   pit      1 = the player's real car standing in its pit box, the pit crew mid-stop on it (pits=service time in s, default 1.0)
//   cam      list of chase | far | cockpit | halo | tv (one shot per s per cam)   default chase
//   s        list of lap distances in metres                              default the Parkside spots (see README)
//   w, h     canvas size in CSS pixels (device pixel ratio forced to 1)   default 1280 x 720
//   tod      morning | afternoon | evening | night                        default afternoon
//   weather  dry | damp | wet                                             default dry
//   class    F1 | F2 | F3                                                 default F1
//   kmh      player speed shown (wheels / spray only: physics is frozen)  default 0
//   haloback halo cam "helmet in view" setting, 0-100                        default the saved setting
//   halocockpit  "Halo in cockpit": 0 = Hide (the centre post), 1 = Show (not saved)  default the saved setting
//   hud      1 = draw the race HUD                                        default 0 (clean frames)
//   map      both | radar | full | off: the Map setting for this run (radar + full map, ...; not saved; needs hud=1)  default the saved setting
//   twear    0..1: the player's tyre wear in every shot (front; rear x0.85), for the HUD's tyre widget   default as it is
//   ttemp    C: the player's tyre temperature in every shot (rear +6 C)                                default as it is
//   lookback 1 = LOOK BACK held in every shot (rear view; GameManagerLookBack.cs)   default 0
//   tyrepick 1 = the starting-tyres card of a race start over every shot (TyrePit.cs; drawn without hud=1)  default 0
//   tilt     1 = tilt-steering HUD layout (brake left, OVERTAKE / BOOST / LOOK BACK beside it)  default 0 (touch)
//   line     0 | 1 | 2: the racing line off / braking only / full (RacingLineView.cs; colours for kmh=)    default 0
//   side     m: rival 0 level with the player, this far left of the racing line (negative = right): radar warning
//   print    0 = the tyre sidewall print off (the solid compound ring)   default 1
//   micro    0 = the car close-up detail off (CarMicro.cs: tyre tread grain, paint peel)   default 1
//   ultralook 1 = the Ultra-only look extras on (UltraLook.cs: bloom, live car reflections)   default 0
//   tyres    0..4: the player's tyre set (0-2 slicks, 3 intermediate, 4 wet) in any weather   default the weather's best
//   lockf    1 = the player's front tyres locked: the front wheels stand still at any kmh= (GameManager visF)   default 0
//   susp     0..1: the player's front suspension bent this much (the bent-wheel look: toe and camber, CarModel.ShowDamage)   default 0
//   flap     0..1: every car's rear-wing flap this far open (CarModelFlap.cs)   default: from the physics (closed in shots)
//   drs      0 | 1 | 2: the player's DRS off / armed / open (Rookie, Challenger: the HUD's DRS box; RaceHud.DrsTick)   default as it is
//   ghost    m: the practice ghost car (GameManagerPractice.cs) this far ahead of the player on the racing line
//   mode     practice: with menu=setup, the Practice mode's setup (lap records band)
//   pen      s: the player serving a live penalty of this many seconds in every shot (ghost look; banner needs hud=1;
//            PenaltyServe.cs). peng = 0.55..1 pins the ghost's blink value (default: the live blink)
//   session  race | practice | quali (default race); with intro=: practice and qualifying play the circuit tour alone
//   intro    list of times (s) into the race start (Race start: Full): the cinematic (PreRace.cs), frozen at each
//            time for one frame (replaces s; cam = the view it hands over to). With a pit lane and the driver model
//            (Parkside): flyover 0-5.0, garage walk 5.0-10.6, cockpit edge 10.6-12.5, onboard / ignition 12.5-16.3, release
//            from the box 16.3-19.6, pit exit 19.6-22.6, the grid 22.6-25.0. Past the cinematic (25.0) the formation
//            lap (GameManagerFormation.cs), the cars posed along it: +0-3.2 TV as the field pulls away, +3.2-6.8 high
//            behind the player, +6.8-30 the player's camera mid-lap (its banner / hint / skip need hud=1), +30-36 back
//            to the grid (TV), +36 every car in its slot.
//            e.g. intro=1.5,4,6.5,9.5,11.5,14,17,21,24,26.5,30,40,57,62. Captions are drawn (hud does not apply to them)
//   post     list of times (s) from the chequered flag of a made-up finish (PostRace.cs), frozen at each time (replaces
//            s; Full: slow motion 0-3.6, cool-down lap 3.6-22 (heli, tracking, onboard wave, TV; classification from 4.6),
//            podium 22-34.6 (crane, handover 25.2, lift 26.4, confetti 27, champagne 29.2, high wide 32.6), then the progress
//            reveal (34.6 + its time, done ~5.4 s in: driver rating 2.1-3.5, safety 3.3-4.6) and from 30 s into the
//            reveal the results table)
//   dr       driver rating points before the post= finish (DriverRating.cs), e.g. 9600 + pos=1 = a C -> B grade up
//   drvname / drvnum  the profile's name and number before the shots (MenuProfile; the suit's words, SuitName.cs)
//   menu     home | driver | setup (more=1, mode=practice) | settings (tab=N) | mode | circuit (mode=quick|weekend|
//            (mp: a multiplayer screen on test rooms, mpscreen=hub|signin|name|rooms|host|lobby|results|players|friends|card|invite; Online/UI)
//            (downloads: the Downloads page with rows=N made-up items, default 4)
//            champ|practice) | loading (mode=..., quali=1) | season (sub=hub|full|pick|card|goals, tab=N, card=N) | quali:
//            a menu page instead of race frames (one shot, then done; season / quali show a made-up career / session)
//   story    prologue | welcome | pre | end | <scene>: the career story film (StoryFilm.cs) instead of race frames, frozen
//            at each t= time. Scenes (one beat each): crash aftermath helmet rival pitlane briefing mia miacheer establish
//            rivalleaves memory debrief celebrate. Prologue (rookie): crash 0-12.5 (slow motion 2.4-6.4, contact 3.7,
//            wall 6.4-), aftermath 12.5-19, helmet 19-26, rival 26-33, pit lane 33-41. round=N (1-10): the round for pre
//   t        list of times (s) into the story film (story=)                default 1
//   replay   list of times (s) into the race replay (GameManagerReplay.cs) of a made-up recording (every car along the
//            racing line from s), paused, from each cam= (tv | chase | cockpit | halo); hud=1 shows its controls
//   rec      1: race videos as on a phone: Settings > Camera > Record races; with post= past the reveal, a recording to
//            watch (Watch race). 2 + the "video saved" note; 3 the race HUD hidden as Record races films it (Recorded
//            HUD: Hide); 4 the REC badge
//   exp      with replay=: the replay's Download (VideoExport.cs), without a phone's encoder: 1 its card; 2 a video being
//            saved from t (its picture and the progress card); 3 the same, then its last frame decoded back from the
//            saved bytes (checks the YUV packing, the orientation and the HUD); 4 a video saving in the background, the
//            Downloads page up; 5 the same on Home (the masthead's Downloads button); 6 the background video's last
//            frame decoded back; 7 as 5 on the Mode step (GameManagerVideo.cs). vhud=0: the video without its HUD;
//            8 the video's HUD (ReplayHud.cs) drawn straight on the screen over the paused replay (no saving)
//   pos      the player's finishing place for post= (default 1; > 3: a short podium seen from a TV angle)
//   postmode full | short (default full; short: slow motion 0-3.6, podium 3.6-16.2 / 3.6-10 out of the top 3)
//   fly / at / fov / three / overview / yaw: cinematic still cameras (ShotCine.cs)
//   autofill 0 = build the circuit without the generated scenery fill (Resources/MapEdits/Auto, Tools/Scenery) for A/B
//   film     brake: a braking film for camera previews (the Braking jolt setting): the player's car from s (the first s)
//            at kmh (default the racing line's speed there) along the racing line, full throttle until brakeat (s, default
//            0.5), then the brake pressed in as the game's pedal does; frame by frame at fps (default 30) for filmdur s
//            (default 2.2). The physics stays frozen (a separate FormulaCar gives the speed and the forces) and the camera
//            springs step once per frame. Every cam twice: cam=<name>_old (Braking jolt off), then <name>_new (on);
//            chase | far | cockpit | halo. Use cars=0 (the rivals are not moved).
//   film     slide: the same for the slide / spin camera shake: a free car on the start pose goes power-oversteer (steering in at
//            0.3 s, throttle lifted at 1.3 s); every cam twice: _old (no slide shake), _new (shake on). filmdur 3, kmh 140 suit.
//   film     race: a race moment filmed frame by frame for the store trailer (ShotRaceFilm.cs: pace, plat, ev, tcoff, rv,
//            kcam), fps (default 30) for filmdur s (default 4) after preroll s (default 1, not filmed), one film per cam
//   treecards 0 = the procedural (painted) tree cards instead of the rendered ones (Resources/Textures/treecards.bytes) for A/B
//   trim     0 = tree cards drawn as their full rectangles instead of the trimmed outlines (EnvTex.Outline) for A/B
//   forest   0 = the real-map woods as before the natural stands (RealWorld.OldForest: one fence of equal trees) for A/B
//   lab      PerfLab switches tapped once the circuit is up, comma list (A/B with a GPU timer; use stats=1, which holds
//            them every frame): 0 trees, 1 fences, 2 grade, 4 particles, 5 rivals, 7 shadows, 8 world, 9 sky, 10 MSAA 4->2
//   foliagelod  150 = the tree cards' cheap pixel (Low's: one read, a plain cut, no sway) on any level, for A/B
//   settle   seconds to wait after each placement (real time)             default 1.0 (first shot + warm)
//   warm     extra seconds before the first shot (shaders, textures)      default 3
//   ack      1 = after SHOT_READY wait until the page sets window.__shotAck = i (the harness does this after its
//            screenshot); otherwise move on after `hold` seconds          default 0
//   hold     seconds each READY frame stays when ack=0                    default 1.5
// Progress is published through document.title (Assets/Plugins/WebGL/Shots.jslib) and the console:
//   SHOT_BOOT, SHOT_LOADING, SHOT_READY <i> <count> s=<m> cam=<name>, SHOT_DONE <count>, SHOT_ERROR <message>
// How it works: GameManager.Start calls ShotsBoot before the first circuit build, so the chosen circuit, time of
// day, weather, class and graphics level are set up front; the session starts as a quick race with `cars` rivals.
// The simulation is frozen for the whole run (shotFreeze is part of Paused): each spot places the player on the
// racing line at distance s, heading along the line, and spreads the rivals ahead and behind it; the camera and
// rendering keep running.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    bool shotFreeze;          // shot mode: no physics steps (part of Paused)
    int shotCars = -1; float shotDmg, shotSusp; bool shotLockF;        // shot mode: number of rivals (overrides the menu's count), -1 = normal play
    float shotLat = float.NaN;               // shot mode, lat=: the player's car this far from the centreline (m, + = left), not on the racing line
    int shotDrs = -1;                        // shot mode, drs=: the player's DRS 0 off / 1 armed / 2 open, -1 = as it is
    bool shotHud;             // shot mode: draw the HUD
    bool ShotsHideHud => shotFreeze && !shotHud;
    static readonly string[] ShotCamNames = { "chase", "far", "cockpit", "halo", "tv" }; // camMode 0-4

    // GameManager.Start, after the settings are loaded and before the first circuit is built
    void ShotsBoot()
    {
        var q = DebugShots.Query();
        if (q == null || DebugShots.Get(q, "shot", "0") != "1") return;
        var shots = gameObject.AddComponent<DebugShots>();
        shots.Init(this, q);
        string tr = LegacyIds.New(DebugShots.Get(q, "track", "Parkside").ToLowerInvariant());   // (an old id still works: LegacyIds)
        int map = -1;
        for (int i = 0; i < Circuits.All.Length; i++)
            if (Circuits.All[i].name.ToLowerInvariant() == tr || (Circuits.All[i].id ?? "").ToLowerInvariant() == tr) map = i;
        if (map < 0) { shots.Fail("unknown track " + tr); map = System.Array.FindIndex(Circuits.All, c => c.id == "parkside"); if (map < 0) map = 0; }
        mapIdx = map; playground = false;
        shotCars = Mathf.Clamp(DebugShots.GetInt(q, "cars", 6), 0, StartGrid.Slots - 1);
        DebugShots.Bake = DebugShots.Get(q, "bake", "0") == "1";
        if (DebugShots.Bake) shotCars = 0;
        // carteam=0..N: the player's car in that rival team's livery (Livery.Teams), for livery sheets (shot builds only)
        int carTeam = DebugShots.GetInt(q, "carteam", -1);
        if (carTeam >= 0) { Livery.Player[0] = Livery.Teams[Mathf.Clamp(carTeam, 0, Livery.Teams.Length - 1)]; liveryIdx = 0; }
        shotHud = DebugShots.Get(q, "hud", "0") == "1";
        shotIntro = DebugShots.Get(q, "intro", "") != "" || DebugShots.Get(q, "introbake", "") != ""; // intro=t1,t2,...: frames of the pre-race intro (PreRace.cs)
        shotTyres = DebugShots.Get(q, "tyrepick", "0") == "1"; // the starting-tyres card (TyrePit.cs)
        string ql = DebugShots.Get(q, "quality", "High").ToLowerInvariant();
        int g = System.Array.FindIndex(GfxNames, n => n.ToLowerInvariant() == ql); gfxIdx = g >= 0 ? g : 3;
        // the world is built by Start's LoadMap right after this, before any SetGraphics: WorldBuilder.LiveGfx then reads
        // the pref, so it must hold the shot level (in memory; StartSession's Save writes the same value anyway)
        Prefs.SetInt("gfx", gfxIdx);
        // menu=mp: the first-launch sign-in (MenuWelcome, mpIntro) would open over the asked screen
        if (DebugShots.Get(q, "menu", "") == "mp") Prefs.SetInt("mpIntro", 1);
        string cl = DebugShots.Get(q, "class", "F1").ToUpperInvariant();
        classIdx = cl == "F3" ? 2 : cl == "F2" ? 1 : 0;
        int lv = DebugShots.GetInt(q, "livery", -1); // livery=0..5: the player's own livery, so the shots show a non-default suit (PlayerSuit.cs)
        if (lv >= 0 && lv < Livery.Player.Length) { liveryIdx = lv; Livery.PlayerIndex = lv; }
        // helmet=-1 auto, 0 classic, 1..4 a design, 100+t team t's (PlayerHelmet.cs); hshell / hmain / hdetail = swatch 0..11 for a design;
        // hvisor=-1 the helmet's own visor, 0..8 a mirror visor
        int hl = DebugShots.GetInt(q, "helmet", -99); if (hl != -99) PlayerHelmet.SetChoice(hl);
        int hv = DebugShots.GetInt(q, "hvisor", -99); if (hv != -99) PlayerHelmet.SetVisor(hv);
        int hs = DebugShots.GetInt(q, "hshell", -1), hm = DebugShots.GetInt(q, "hmain", -1), hd = DebugShots.GetInt(q, "hdetail", -1);
        if (hs >= 0) PlayerHelmet.SetSwatch(0, hs); if (hm >= 0) PlayerHelmet.SetSwatch(1, hm); if (hd >= 0) PlayerHelmet.SetSwatch(2, hd);
        // gloves / boots = -1 match the suit, 0..11 a swatch (PlayerKit.cs)
        int kg = DebugShots.GetInt(q, "gloves", -99); if (kg != -99) PlayerKit.SetGloves(kg);
        int kb = DebugShots.GetInt(q, "boots", -99); if (kb != -99) PlayerKit.SetBoots(kb);
        string tod = DebugShots.Get(q, "tod", "afternoon").ToLowerInvariant();
        int t = System.Array.FindIndex(TimeOfDay.Names, n => n.ToLowerInvariant() == tod); TimeOfDay.Index = t >= 0 ? t : TimeOfDay.Default;
        string wx = DebugShots.Get(q, "weather", "dry").ToLowerInvariant();
        int w = System.Array.FindIndex(Weather.ChoiceNames, n => n.ToLowerInvariant() == wx); Weather.Choose(w >= 0 ? w : 0);
        // a changing track's moment (WeatherLive.cs): wl=0..2 the water on the track, rain=0..1 what falls
        WeatherLive.Fast = Mathf.Max(1f, DebugShots.GetF(q, "wxfast", 1f)); WeatherLive.Force = DebugShots.GetInt(q, "wxforce", 0);
        float wl = DebugShots.GetF(q, "wl", -1f); if (wl >= 0f) { Weather.Choice = 0; Weather.SetLive(wl, WeatherLive.KindAt(wl, 0), DebugShots.GetF(q, "rain", 0f)); }
        Weather.PushGlobals();
        tyreSet = carSet = Weather.BestSet();
        int shotSet = DebugShots.GetInt(q, "tyres", -1); if (shotSet >= 0 && shotSet < Weather.Sets) tyreSet = carSet = shotSet; // tyres=0..4: the player's set (3 inter, 4 wet: grooved tread)
        camMode = ShotCam(shots.cams.Count > 0 ? shots.cams[0] : "chase");
        tilt = false; lineMode = Mathf.Clamp(Mathf.RoundToInt(DebugShots.GetF(q, "line", 0f)), 0, 2); // line=1 braking only, 2 full: the racing line in the shots (default off: clean frames)
        ui.mode = MenuUI.ModeQuick; ui.quali = false;
        string ses = DebugShots.Get(q, "session", "race").ToLowerInvariant(); shotSession = ses == "practice" ? 1 : ses == "quali" ? 2 : 0; // session=practice | quali: that session (with intro=: its circuit tour, PreRace.cs)
        int shotLaps = DebugShots.GetInt(q, "laps", -1); if (shotLaps > 0) { int li = System.Array.IndexOf(MenuUI.LapCounts, shotLaps); if (li >= 0) ui.lapsIdx = li; } // laps=1/3/5/10: the race's length (film=race; WeatherLive needs more than 3)
        shotFreeze = true;
        ShotsHudParams(q); // map=, lookback=, tilt=, side= (GameManagerLookBack.cs)
        ShotsCineParams(q); // fly=, at=, fov=, three=, overview=, yaw= (ShotCine.cs)
        shotLat = DebugShots.GetF(q, "lat", float.NaN); // lat=<m>: the player's car off the racing line (kerb / road close-ups)
        shotDmg = Mathf.Clamp01(DebugShots.GetF(q, "dmg", 0f)); // dmg=: every rival's front-left wing damaged this much (CarLod: split pieces cull with LOD0)
        shotLockF = DebugShots.GetF(q, "lockf", 0f) > 0.5f; // lockf=1: the player's front tyres locked (the front wheels stand still; with kmh=)
        shotSusp = Mathf.Clamp01(DebugShots.GetF(q, "susp", 0f)); // susp=: the player's front suspension bent this much (bent-wheel look: CarModel.ShowDamage)
        shotGhost = Mathf.Max(0f, DebugShots.GetF(q, "ghost", 0f)); // ghost=: the practice ghost this many m ahead (GameManagerPractice.cs)
        UltraLook.Force = DebugShots.GetF(q, "ultralook", 0f) > 0.5f; // ultralook=1: the Ultra look extras (bloom, live reflections) on at any level
        if (DebugShots.GetF(q, "print", 1f) < 0.5f) Shader.SetGlobalFloat("_F2PrintK", 0f); // print=0: the solid compound ring (CarMicro.cs), for before / after shots
        if (DebugShots.GetF(q, "micro", 1f) < 0.5f) Shader.SetGlobalFloat("_F2MicroK", 0f); // micro=0: the car close-up detail (CarMicro.cs) off, for before / after shots
        WorldBuilder.ShotTrapEnd = DebugShots.GetF(q, "trapend", WorldBuilder.TrapEndK); // trapend=0..1: how far the gravel traps' end rows take the lawn's colour (0: cut straight across, as before; A/B shots)
        WorldBuilder.ShotEdgeGrass = DebugShots.GetF(q, "edgeg", 1f); // edgeg=: the grass growing over the run-off strip's edge, brighter / darker (tuning shots)
        WorldBuilder.ShotStripGrass = DebugShots.GetF(q, "stripg", WorldBuilder.ShotStripGrass); WorldBuilder.ShotStripGrassKerb = DebugShots.GetF(q, "stripgk", WorldBuilder.ShotStripGrassKerb); // stripg= m: grass drawn in over the turf strip along the straights (0: turf all round; A/B shots)
        WorldBuilder.ShotRoad = (int)DebugShots.GetF(q, "road", -1f); // road=0/1: the rough, lighter road off / on (WorldBuilder.RoadLook)
        WorldBuilder.ShotApron = (int)DebugShots.GetF(q, "apron", -1f); // apron=0..3: the painted aprons' scheme on any circuit (0 green / blue paint, 1 red / yellow, 2 blue / yellow, 3 red / white)
        WorldBuilder.ShotEdgeOff = (int)DebugShots.GetF(q, "edget", 0f);   // edget= bits: 1 no dry lawn edge, 2 no turf panels, 4 no verge tint on the strip, 8 no tone drift (A/B, far-row counts)
        WorldBuilder.ShotDryPale = DebugShots.GetF(q, "drymode", 1f) < 0.5f; // drymode=0: the lawn's dry edge paler (brightening tint) instead of only yellower
        EnvTex.LeafSat = DebugShots.GetF(q, "leafsat", EnvTex.LeafSat); EnvTex.LeafVal = DebugShots.GetF(q, "leafval", EnvTex.LeafVal); EnvTex.LeafCon = DebugShots.GetF(q, "leafcon", EnvTex.LeafCon); EnvTex.ForestDark = DebugShots.GetF(q, "forestdark", EnvTex.ForestDark); { float[] trc = DebugShots.Floats(DebugShots.Get(q, "trans", "")); if (trc.Length >= 4) Environment.TransCol = new Vector4(trc[0], trc[1], trc[2], trc[3]); } Environment.TransRim = DebugShots.GetF(q, "transrim", Environment.TransRim); FarSkyline.FarWood = DebugShots.GetF(q, "farwood", FarSkyline.FarWood); FarSkyline.Canopy = DebugShots.GetF(q, "canopy", FarSkyline.Canopy); // the leaf grade (EnvTex.LeafGrade; 1,1,0 = before)
        EnvTex.ShotNat = DebugShots.GetF(q, "gnat", EnvTex.ShotNat); EnvTex.ShotR = DebugShots.GetF(q, "gr", EnvTex.ShotR); EnvTex.ShotB = DebugShots.GetF(q, "gb", EnvTex.ShotB); // the lawn's colour: share of the natural grass ratio, its red and blue per green (tuning shots)
        CarModel.ShotFlap = DebugShots.GetF(q, "flap", -1f); // flap=0..1: every car's rear wing that far open (CarModelFlap.cs; physics frozen in shots)
        if (q.ContainsKey("flapt") || q.ContainsKey("flapm") || q.ContainsKey("flaplift") || q.ContainsKey("flapmlift")) // flapt= / flapm= (deg), flaplift= / flapmlift= (cm): how far the top / middle flap opens (CarModelFlap.cs)
        {
            CarModel.OpenTop = Mathf.Clamp(DebugShots.GetF(q, "flapt", CarModel.OpenTop * Mathf.Rad2Deg), 0f, 90f) * Mathf.Deg2Rad;
            CarModel.OpenMid = Mathf.Clamp(DebugShots.GetF(q, "flapm", CarModel.OpenMid * Mathf.Rad2Deg), 0f, 90f) * Mathf.Deg2Rad;
            CarModel.OpenLift = Mathf.Clamp(DebugShots.GetF(q, "flaplift", CarModel.OpenLift * 100f), 0f, 10f) * 0.01f;
            CarModel.OpenMidLift = Mathf.Clamp(DebugShots.GetF(q, "flapmlift", CarModel.OpenMidLift * 100f), 0f, 10f) * 0.01f;
            CarModel.SetFlapOpen();
        }
        shotDrs = Mathf.RoundToInt(DebugShots.GetF(q, "drs", -1f)); // drs=0|1|2: the player's DRS off / armed / open (RaceHud.DrsTick)
        shotPen = Mathf.Max(0f, DebugShots.GetF(q, "pen", 0f)); shotPenG = Mathf.Min(1f, DebugShots.GetF(q, "peng", -1f)); // pen=, peng= (PenaltyServe.cs)
    }

    // menu=mode | circuit | loading | season | quali (DebugShots below): the menu page to screenshot (MenuUI / SeasonUI shot hooks)
    internal void ShotMenuPage(string page, Dictionary<string, string> q)
    {
        string md = DebugShots.Get(q, "mode", "quick").ToLowerInvariant();
        int m = md == "weekend" ? MenuUI.ModeWeekend : md == "champ" || md == "championship" ? MenuUI.ModeChampionship : md == "practice" ? MenuUI.ModePractice : MenuUI.ModeQuick;
        switch (page)
        {
            case "mode": ui.ShotPlay(MenuUI.StepMode, m); break;
            case "circuit": ui.ShotPlay(MenuUI.StepCircuit, m); break;
            case "skills": ui.ShotSkills(); break;
            case "challenges": ui.ShotChallenges(); break;   // the Challenges page (MenuChallenges.cs)
            case "downloads": ui.ShotDownloads(DebugShots.GetInt(q, "rows", 4)); break;   // the Downloads page with made-up items (MenuDownloads.cs)
            case "career": ui.ShotCareer(); break;           // the career's chapter page (CareerScreens.cs; careerstars= sets the stars)
            case "card": ui.ShotCard(); break;               // the Driver card page (MenuCard.cs)
            case "unlock": ui.ShotUnlock(DebugShots.GetInt(q, "ut", 2600) / 1000f, DebugShots.GetInt(q, "urow", 0)); break;   // the badge unlock (MenuUnlock.cs; ut in ms)
            case "guide": ui.ShotGuide(DebugShots.GetInt(q, "map", 0), DebugShots.Get(q, "ginset", "0") == "1"); break;   // the track guide (MenuGuide.cs)   // the driving school (skill=0..7, skillrate=: MenuSkills.cs)
            case "loading": ui.ShotLoading(m, DebugShots.Get(q, "quali", "0") == "1"); break;
            case "season": ui.season.Shot(DebugShots.Get(q, "sub", "hub").ToLowerInvariant(), DebugShots.GetInt(q, "card", 0), DebugShots.GetInt(q, "tab", 0)); break;
            case "quali":
            {
                var qs = new Qualifying(480, MapNames[mapIdx], 7);
                qs.AddPlayer(MenuProfile.Name, "Player", UiKit.Red);
                for (int i = 0; i < 11 && i < DriverProfile.Grid.Length; i++) qs.AddRival(DriverProfile.Grid[i], 81.6 + i * 0.21);
                qs.Finish(); qs.SetPlayerBest(82.35);
                ui.mode = MenuUI.ModeWeekend; ui.season.ShowQuali(qs); ui.page = MenuUI.Page.QualiResult;
                break;
            }
        }
    }

    internal static int ShotCam(string name) { int i = System.Array.IndexOf(ShotCamNames, name); return i >= 0 ? i : 0; }

    int shotSession;                                                                    // session=: 0 a race, 1 practice, 2 qualifying
    internal void ShotsStartSession()
    {
        var q = DebugShots.Query(); string ce = DebugShots.Get(q, "career", "");   // career=launch|corner|clean|sprint|rival: an event of career chapter 1 (careerstars=: the save before it)
        if (ce.Length > 0)
        {
            string cs = DebugShots.Get(q, "careerstars", ""); if (cs.Length > 0) { Prefs.SetString("careerStars", cs); CareerMode.Load(); }
            int ev = System.Array.FindIndex(CareerMode.Events(0), e => e.id == ce);
            if (!CareerMode.Start(0, ev)) Debug.LogWarning("[Shots] career event locked or unknown: " + ce);
        }
        ui.BeginLoading(shotSession == 1, shotSession == 2);   // a quick race: grid, rivals (session=: practice / qualifying)
    }
    // every screenshot run builds its world in Start, as before (its session then needs no build; menu shots are taken
    // after that session starts, so they never showed the start menu's own state); normal play builds it at session start
    // (bootworld=0: the world built at session start, as in play, for measuring that load; unload=0: no unload after it)
    bool ShotsWorldAtBoot { get { var q = DebugShots.Query(); return q != null && DebugShots.Get(q, "shot", "0") == "1" && DebugShots.Get(q, "bootworld", "1") == "1"; } }
    bool ShotsNoUnload { get { var q = DebugShots.Query(); return q != null && DebugShots.Get(q, "shot", "0") == "1" && DebugShots.Get(q, "unload", "1") == "0"; } }
    internal bool ShotsSessionReady => ui != null && !ui.Showing && world != null && track != null && line != null && car != null;
    internal string ShotsTrackInfo => track == null ? "" : $"{MapNames[mapIdx]} length {track.length:0} m, {rivals.Count} rivals";

    // put the player on the racing line at lap distance s (heading along the line), the rivals around it
    internal void ShotIntroOff() { shotIntro = false; PreRaceAbort(); } // (introbake=)

    internal void ShotPlace(double s, int camIdx, double kmh)
    {
        PitShotClear(); // no pit stop carried over from the last shot (PitCrew.cs)
        int N = track.N;
        int i = ((int)System.Math.Round(s / track.ds) % N + N) % N;
        int a = (i + N - 1) % N, b = (i + 1) % N;
        double hw = track.width / 2 - 1.2;
        var p = track.pts[i];
        double lat = float.IsNaN(shotLat) ? System.Math.Max(-hw, System.Math.Min(hw, line.off[i])) : System.Math.Max(-track.width / 2 - 1.0, System.Math.Min(track.width / 2 + 1.0, shotLat));
        car.x = p.x + p.nx * lat; car.y = p.y + p.ny * lat;
        car.heading = System.Math.Atan2(line.y[b] - line.y[a], line.x[b] - line.x[a]);
        car.vx = kmh / 3.6; car.vy = 0; car.r = 0;
        px = car.x; py = car.y; ph = car.heading; pd = car.delta; psi = car.steerIn; acc = 0; // no in-between drawing
        idx = prevIdx = -1; offTime = wrongTime = 0;
        // rivals: a loose train ahead (seen from chase / cockpit), a few behind (seen from the TV cameras)
        for (int k = 0; k < rivals.Count; k++)
        {
            ShotRivalSlot(k, out double ahead, out double dl);
            int j = ((i + (int)System.Math.Round(ahead / track.ds)) % N + N) % N;
            double rl = System.Math.Max(-hw, System.Math.Min(hw, line.off[j] + dl));
            rivals[k].Place(j, rl, kmh / 3.6);
            rivals[k].car.gridHold = false;
            if (shotDmg > 0f) rivals[k].car.damage.wingFL = shotDmg;
        }
        if (shotSusp > 0f) { car.damage.SetSusp(0, shotSusp); car.damage.SetSusp(1, shotSusp); }
        if (shotDrs >= 0) { car.otArmed = shotDrs >= 1; car.aeroX = shotDrs >= 2 ? 1 : 0; } // drs= (the HUD's DRS box)
        ShotsAlongside(i, hw); // side=<m>: rival 0 alongside (GameManagerLookBack.cs)
        ShotsThreeWide(i, hw); // three=1 (ShotCine.cs)
        camMode = camIdx;
        tvWasOn = true; camVel = Vector3.zero; tvCur = -1; tvCarIdx = -1; // chase: snap, no swoop; TV: fresh camera pick
        if (cam != null && camIdx != TvMode) cam.fieldOfView = camIdx == 2 ? fovCockpit : camIdx == 3 ? fovCockpit + 11 + 0.06f * haloBackPct : fovChase;
    }

    // ---------------------------------------------------------------- film=brake (camera previews, see the header)
    internal float shotFeelDt;   // shot mode: the camera springs' step (s) for the next LateUpdate; 0 = they hold (the game is frozen)
    FormulaCar filmCar; double filmS, filmBrake, filmGas; float filmT;
    bool filmSlide; double slX, slY, slH; // film=slide: a free car (power oversteer, then a lift) from the start pose on a flat plane

    internal void ShotFilmBegin(double s0, int camIdx, double kmh, bool jolt, bool slide = false)
    {
        filmSlide = slide;
        int i = ((int)System.Math.Round(s0 / track.ds) % track.N + track.N) % track.N;
        if (kmh <= 0) kmh = line.speed[i] * 3.6;
        ShotPlace(s0, camIdx, kmh);
        brakeJolt = jolt; DriverFeel.LungeOn = jolt;
        feel.Reset(); gLon = gLat = 0; shotFeelDt = 0;
        filmCar = new FormulaCar(car.cfg.Clone()) { vx = kmh / 3.6 };
        for (int k = 0; k < 240; k++) filmCar.Step(new CarInput(0, 1, 0), H); // a second flat out: settled forces, the right gear
        filmCar.vx = kmh / 3.6;
        filmS = s0; filmBrake = 0; filmGas = 1; filmT = 0;
        gLon = (float)filmCar.axLong;
        slX = car.x; slY = car.y; slH = car.heading; filmCar.x = filmCar.y = filmCar.heading = 0;
        ShotFilmPose();
    }

    // one film frame of dt s: the pedals move as the game's do (brake in at 8/s, throttle off at 10/s), the car follows the
    // racing line at the film car's speed; the next LateUpdate steps the camera springs by dt
    internal void ShotFilmStep(float dt, float brakeAt)
    {
        filmT += dt;
        bool brk = filmT > brakeAt;
        filmBrake = brk ? System.Math.Min(1, filmBrake + 8 * dt) : 0;
        filmGas = brk ? System.Math.Max(0, filmGas - 10 * dt) : 1;
        if (filmSlide)
        {
            // flat out, then steering in at 0.3 s: the rear lets go; the throttle is lifted at 1.3 s and the car straightens up
            double st = filmT > 0.3 ? 0.5 : 0, th = filmT < 1.3 ? 1 : 0;
            int ns = Mathf.Max(1, Mathf.RoundToInt(dt * 240f));
            for (int k = 0; k < ns; k++) filmCar.Step(new CarInput(st, th, 0), H);
            gLon += ((float)filmCar.axLong - gLon) * Mathf.Min(1, dt * 6); gLat += ((float)filmCar.ay - gLat) * Mathf.Min(1, dt * 6);
            float ws = (float)(filmCar.vx / car.cfg.wheelRadius);
            visF = Mathf.Repeat(visF + Mathf.Clamp(ws * dt, -0.5f, 0.5f), Mathf.PI * 2); visR = visF;
            ShotFilmPose(); shotFeelDt = dt; return;
        }
        int n = Mathf.Max(1, Mathf.RoundToInt(dt * 240f));
        for (int k = 0; k < n; k++) { double v0 = filmCar.vx; filmCar.Step(new CarInput(0, filmGas, filmBrake), H); filmS += 0.5 * (v0 + filmCar.vx) * H; }
        gLon += ((float)filmCar.axLong - gLon) * Mathf.Min(1, dt * 6); gLat = 0; // the game's own smoothing (Update)
        float w = (float)(filmCar.vx / car.cfg.wheelRadius);
        visF = Mathf.Repeat(visF + Mathf.Clamp(w * dt, -0.5f, 0.5f), Mathf.PI * 2); visR = visF;
        ShotFilmPose();
        shotFeelDt = dt;
    }

    // the player's car on the racing line at filmS, between its points (snapped to a point it would judder)
    void ShotFilmPose()
    {
        if (filmSlide)
        {
            double cs = System.Math.Cos(slH), sn = System.Math.Sin(slH);
            car.x = slX + filmCar.x * cs - filmCar.y * sn; car.y = slY + filmCar.x * sn + filmCar.y * cs; car.heading = slH + filmCar.heading;
            car.vx = filmCar.vx; car.vy = filmCar.vy; car.r = filmCar.r; car.useF = filmCar.useF; car.useR = filmCar.useR; car.lockF = filmCar.lockF; car.lockR = filmCar.lockR;
            car.vib = 0; car.bottoming = false; car.ax = filmCar.ax; car.ay = filmCar.ay; car.axLong = filmCar.axLong; car.brake = filmCar.brake; car.throttle = filmCar.throttle;
            car.gear = filmCar.gear; car.rpm = filmCar.rpm; car.delta = filmCar.delta; car.steerIn = filmCar.steerIn;
            px = car.x; py = car.y; ph = car.heading; pd = car.delta; psi = car.steerIn; acc = 0;
            return;
        }
        int N = track.N; double u = filmS / track.ds; int i = (int)System.Math.Floor(u); double f = u - i;
        i = (i % N + N) % N; int j = (i + 1) % N, a = (i + N - 1) % N, b = (j + 1) % N;
        double h0 = System.Math.Atan2(line.y[j] - line.y[a], line.x[j] - line.x[a]), h1 = System.Math.Atan2(line.y[b] - line.y[i], line.x[b] - line.x[i]);
        double dh = System.Math.Atan2(System.Math.Sin(h1 - h0), System.Math.Cos(h1 - h0));
        car.x = line.x[i] + (line.x[j] - line.x[i]) * f; car.y = line.y[i] + (line.y[j] - line.y[i]) * f; car.heading = h0 + dh * f;
        car.vx = filmCar.vx; car.vy = 0; car.r = 0;
        car.ax = filmCar.ax; car.axLong = filmCar.axLong; car.brake = filmCar.brake; car.throttle = filmCar.throttle; car.gear = filmCar.gear; car.rpm = filmCar.rpm;
        px = car.x; py = car.y; ph = car.heading; pd = car.delta; psi = car.steerIn; acc = 0;
    }

    // rival k: metres ahead of the player along the lap (negative = behind) and sideways offset from the racing line
    static readonly double[,] ShotSlots = { { 18, 2.6 }, { 34, -0.6 }, { -14, -2.4 }, { 55, 1.8 }, { 78, -1.6 }, { -32, 1.2 }, { 105, 2.2 }, { 135, -2.0 }, { 170, 0.6 }, { -55, -1.8 } };
    static void ShotRivalSlot(int k, out double ahead, out double lat)
    {
        if (k < ShotSlots.GetLength(0)) { ahead = ShotSlots[k, 0]; lat = ShotSlots[k, 1]; return; }
        int m = k - ShotSlots.GetLength(0);
        ahead = 210 + 40 * m; lat = m % 2 == 0 ? 1.5 : -1.5;
    }
}

public class DebugShots : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void ShotsTitle(string s);
    [DllImport("__Internal")] static extern void ShotsCanvas(int w, int h);
    [DllImport("__Internal")] static extern int ShotsAck();
#else
    static void ShotsTitle(string s) { }
    static void ShotsCanvas(int w, int h) { }
    static int ShotsAck() => -1;
#endif

    // bake=1 (shot builds only; the phone never has a page URL): the still is a map picture for the track guide (Menus
    // lane, Dec 17), not a frame of play. Every LOD at full detail at any distance, the land, its colour map and its baked
    // light finer, budgets with no distance cut, no cars (ShotsBoot, ShotCine, RealWorld, LightBake). Load time and
    // memory only, and only in that shot.
    public static bool Bake;
    GameManager gm;
    Dictionary<string, string> q;
    internal readonly List<string> cams = new List<string>();
    readonly List<double> spots = new List<double>();
    readonly List<double> introTimes = new List<double>(); // intro=...: pre-race intro frames instead of spots x cams
    readonly List<double> postTimes = new List<double>();  // post=...: post-race film frames (PostRace.cs)
    readonly List<double> replayTimes = new List<double>(); // replay=...: the race replay's frames (GameManagerReplay.cs)
    readonly List<double> storyTimes = new List<double>(); // t=...: story film frames (story=, StoryFilm.cs)
    string error;

    // the page URL's query (WebGL player only; null everywhere else, so shot mode cannot start)
    internal static Dictionary<string, string> Query()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        string url = Application.absoluteURL;
        if (string.IsNullOrEmpty(url)) return null;
        int h = url.IndexOf('#'); if (h >= 0) url = url.Substring(0, h);
        int at = url.IndexOf('?'); if (at < 0) return null;
        var d = new Dictionary<string, string>();
        foreach (var part in url.Substring(at + 1).Split('&'))
        {
            if (part.Length == 0) continue;
            int e = part.IndexOf('=');
            string k = e < 0 ? part : part.Substring(0, e), v = e < 0 ? "1" : part.Substring(e + 1);
            try { k = System.Uri.UnescapeDataString(k.Replace('+', ' ')); v = System.Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { }
            d[k.Trim().ToLowerInvariant()] = v.Trim();
        }
        return d;
#else
        return null;
#endif
    }
    internal static string Get(Dictionary<string, string> q, string k, string def) => q != null && q.TryGetValue(k, out var v) && v.Length > 0 ? v : def;
    internal static int GetInt(Dictionary<string, string> q, string k, int def) => int.TryParse(Get(q, k, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;
    internal static float GetF(Dictionary<string, string> q, string k, float def) => float.TryParse(Get(q, k, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : def;
    static readonly char[] ListSep = { ',', '|', ';', ' ' };
    // k=r,g,b[,w]: a Vector4 (w defaults to 1; missing / short: identity)
    static Vector4 Vec4(Dictionary<string, string> q, string k)
    {
        float[] f = Floats(Get(q, k, ""));
        return f.Length >= 3 ? new Vector4(f[0], f[1], f[2], f.Length >= 4 ? f[3] : 1f) : Vector4.one;
    }
    public static float[] Floats(string s)
    {
        var parts = s.Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries); var r = new List<float>(parts.Length);
        foreach (var p in parts) if (float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) r.Add(v);
        return r.ToArray();
    }

    internal void Init(GameManager owner, Dictionary<string, string> query)
    {
        gm = owner; q = query;
        foreach (var c in Get(q, "cam", "chase").ToLowerInvariant().Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries)) cams.Add(c == "tv" || c == "far" || c == "cockpit" || c == "halo" ? c : "chase");
        if (cams.Count == 0) cams.Add("chase");
        string spec = Get(q, "spec", "").ToLowerInvariant();   // the multiplayer viewer's screen (GameManagerOnline.cs)
        if (spec.Length > 0) gm.ShotSpec(spec == "far" ? 1 : spec == "tv" ? 2 : spec == "above" ? 3 : 0, int.TryParse(Get(q, "speccar", "0"), out int sc) ? sc : 0);
        foreach (var s in Get(q, "s", "300,850,1450,2500,3920,5150").Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) spots.Add(v);
        if (spots.Count == 0) spots.Add(300);
        foreach (var s in Get(q, "intro", "").Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) introTimes.Add(v);
        foreach (var s in Get(q, "post", "").Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) postTimes.Add(v);
        foreach (var s in Get(q, "replay", "").Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) replayTimes.Add(v);
        foreach (var st in Get(q, "t", "1").Split(ListSep, System.StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(st, NumberStyles.Float, CultureInfo.InvariantCulture, out double sv)) storyTimes.Add(sv);
        People.Rig.AuditOn = GetF(q, "audit", 0f) > 0f; // audit=STEP: the pose audit (PoseAudit.cs), every rig registered
        Title("SHOT_BOOT");
        PerfStats.FromQuery(q); // stats=1: render stats overlay + a PERF_STATS console line per shot (PerfStats.cs)
        ModelInstancing.FromQuery(q); // inst=0: model trees merged as before (A/B against the GPU-instanced ones)
        if (Get(q, "photo", "1") == "0") { EnvTex.NoPhotos = true; Sky.NoPhotoSky = true; } // photo=0: procedural textures + sky (A/B)
        if (Get(q, "blob", "1") == "0") CarModel.HideBlob = true; // blob=0: no contact (sky) shade under the cars (A/B)
        if (Get(q, "psh", "1") == "0") CarModel.PlanarShadows = false; // psh=0: no projected sun shadow (A/B)
        // light and grade trials (Grade.cs, Sky.cs, CarSunShadow.cs): tone=a,b,c,d,e gexp= gcon= ggam= roll=a,b,c,d amb= pitfill= skydir= soft= crown=
        float[] tv = Floats(Get(q, "tone", ""));
        if (tv.Length >= 5) { Grade.ToneA = new Vector4(tv[0], tv[1], tv[2], tv[3]); Grade.ToneE = tv[4]; }
        Grade.ToneExposure = GetF(q, "gexp", Grade.ToneExposure); Grade.ContrastK = GetF(q, "gcon", Grade.ContrastK); Grade.GammaAdd = GetF(q, "ggam", Grade.GammaAdd);
        Grade.SatK = GetF(q, "gsat", Grade.SatK); // the day's look trials: gsat= colour x; lsky=grey,exposure,band,bandheight; lair=haze,density,fogstart,fogend (Sky.LookSky / LookAir); cardl=sun,sky,wrap,warmth (LightBake.CardLight)
        { float[] ls = Floats(Get(q, "lsky", "")); if (ls.Length >= 4) Sky.LookSky = new Vector4(ls[0], ls[1], ls[2], ls[3]); float[] la = Floats(Get(q, "lair", "")); if (la.Length >= 4) Sky.LookAir = new Vector4(la[0], la[1], la[2], la[3]); }
        float[] rv = Floats(Get(q, "roll", ""));
        if (rv.Length >= 4) Grade.PaintRoll = new Vector4(rv[0], rv[1], rv[2], rv[3]);
        Grade.FogKeepOn = Get(q, "fogkeep", "1") != "0";
        LightBake.CrownK = GetF(q, "crown", LightBake.CrownK); { float[] cl = Floats(Get(q, "cardl", "")); if (cl.Length >= 3) LightBake.CardLight = new Vector4(cl[0], cl[1], cl[2], cl.Length >= 4 ? cl[3] : 0f); } LightBake.CrownOwn = Get(q, "crownown", "1") != "0"; LightBake.CardEven = GetF(q, "cardeven", LightBake.CardEven);
        Sky.SoftDay = Get(q, "softday", "1") != "0"; // softday=0: the afternoon's sky, haze and colour as before Dec 15
        if (Get(q, "look", "1") == "0") { Sky.SoftDay = false; LightBake.CrownOwn = false; LightBake.CardLight = new Vector4(1f, 1f, 0f, 0f); LightBake.CardEven = 0f; } // look=0: all of the Dec 15 look pass off (A/B)
        LandShadowPrint.On = Get(q, "landshp", "1") != "0"; // (0: the land's tree / building shadows from the vertex bake, as before)
        float[] lt = Floats(Get(q, "landtrace", "")); // (x,z: log every printed shadow shape that can reach that world point)
        LandShadowPrint.Trace = lt.Length >= 2; if (lt.Length >= 2) { LandShadowPrint.TraceX = lt[0]; LandShadowPrint.TraceZ = lt[1]; }
        Sky.AmbK = GetF(q, "amb", 0.8f); RoadShadow.ShotPitFill(GetF(q, "pitfill", 1.8f)); Sky.SkyDir = GetF(q, "skydir", Sky.SkyDir); CarSunShadow.SoftK = GetF(q, "soft", CarSunShadow.SoftK);
        Sky.CarFill = GetF(q, "carfill", Sky.CarFill); Grade.ShoulderFit = Get(q, "shoulder", "1") != "0"; // car-only sky fill; the curve's top fitted to the contrast (A/B)
        Sky.TuneSun = Vec4(q, "tsun"); Sky.TuneSky = Vec4(q, "tsky"); Sky.TuneAmb = Vec4(q, "tamb"); Sky.TuneGrade = Vec4(q, "tgrade"); Sky.TuneFog = GetF(q, "tfog", -1f); // morning / evening light trials (Sky.Tune*)
        UltraShadow.ShotOff = Get(q, "selfsh", "1") == "0"; // selfsh=0: the cars' own shadows off on High / Ultra (A/B)
        UltraShadow.DappleOff = Get(q, "dapple", "1") == "0"; // dapple=0: trees' / stands' shadows on the cars off, the whole car dims at once (A/B)
        Shader.SetGlobalFloat("_F2SheenOff", Get(q, "sheen", "1") == "0" ? 1f : 0f); Shader.SetGlobalFloat("_F2SheenTune", GetF(q, "sheenk", 1f) - 1f); // sheen=0: the road's into-the-sun sheen off; sheenk=: its strength (A/B, tuning)
        if (Get(q, "autofill", "1") == "0") MapEdits.AutoOff = true; // autofill=0: without the generated scenery fill (MapEdits/Auto, A/B)
        if (Get(q, "treecards", "1") == "0") EnvTex.NoTreeCards = true; // treecards=0: the painted tree cards, not the rendered ones (A/B)
        if (Get(q, "trim", "1") == "0") EnvTex.NoTrim = true; // trim=0: tree cards as full rectangles, not their trimmed outlines (A/B)
        { int sl; if (int.TryParse(Get(q, "lights", "-1"), out sl)) TracksideArt.ShotLights = sl; } // lights=N: N start light columns lit in the shot
        if (Get(q, "forest", "1") == "0") RealWorld.OldForest = true; if (Get(q, "hills", "1") == "0") RealWorld.NoHillTrees = true; RealWorld.ShotFar(Get(q, "farcopse", "1") != "0", Get(q, "farseen", "1") != "0", GetF(q, "farcap", 1f)); Sky.ShotFilmAir(GetF(q, "filmair", -1f)); // story films' near air (A/B: filmair=0) // far tree lines: copses in the open fields; only strips the lap sees (A/B) // forest=0: the real-map woods as before the natural stands; hills=0: no trees on a street circuit's far hills (A/B)
        Trackside.ShotPicksOff(Get(q, "picks", "1") == "0" ? 31 : GetInt(q, "pickoff", 0)); // picks=0: no lap tower, control tower, sculpture, campers or underpass; pickoff=bits: some of them (A/B)
        if (Get(q, "fullcar", "0") == "1") GameManager.ShotFullCarHigh = true; // fullcar=1: High draws the full player car in the chase / far / TV views too, as before (A/B)
        if (Get(q, "ckeep", "1") == "0") CarModel.CockpitKeepOff = true; // ckeep=0: the cockpit view draws the whole plane-trimmed body, as before car_cockpit_keep (A/B)
        ShotsCanvas(Mathf.Clamp(GetInt(q, "w", 1280), 64, 8192), Mathf.Clamp(GetInt(q, "h", 720), 64, 8192));
    }
    internal void Fail(string msg) { error = msg; Debug.LogWarning("[Shots] " + msg); }

    static void Title(string s) { Debug.Log("[Shots] " + s); ShotsTitle(s); }

    IEnumerator Start()
    {
        yield return null; // GameManager.Start has finished (camera, car, first circuit build)
        if (error != null) { Title("SHOT_ERROR " + error); yield break; }
        Title("SHOT_LOADING");
        gm.ShotsStartSession();
        float t0 = Time.realtimeSinceStartup;
        while (!gm.ShotsSessionReady)
        {
            if (Time.realtimeSinceStartup - t0 > 600f) { Title("SHOT_ERROR session did not start"); yield break; }
            yield return null;
        }
        // the loading page's dissolve (SessionFade) runs on drawn frames (21 at 1/30 s): at SwiftShader's 1-3 fps it could
        // still cover the first shot, adding ~23 draws and the logo's 2.6 MB (the low-end gate's s=300 flipped 205 / 228,
        // Dec 22). Shots never want the cover: drop it now. The game is unchanged (shot mode only).
        SessionFade.Cancel();
        Debug.Log("[Shots] session: " + gm.ShotsTrackInfo + ", screen " + Screen.width + "x" + Screen.height);
        string lab = Get(q, "lab", ""); // PerfLab switches (A/B), see the header
        if (lab.Length > 0) foreach (var part in lab.Split(',')) if (int.TryParse(part, out int li) && li >= 0 && li <= 12) PerfLab.Toggle(li);
        int flod = GetInt(q, "foliagelod", 0); if (flod > 0 && WorldBuilder.FoliageShader != null) WorldBuilder.FoliageShader.maximumLOD = flod;
        float settle = Mathf.Max(0f, GetF(q, "settle", 1f)), warm = Mathf.Max(0f, GetF(q, "warm", 3f)), hold = Mathf.Max(0f, GetF(q, "hold", 1.5f));
        float ackTimeout = Mathf.Max(1f, GetF(q, "acktimeout", 300f)), kmh = Mathf.Max(0f, GetF(q, "kmh", 0f));
        gm.haloBackPct = Mathf.Clamp(GetF(q, "haloback", gm.haloBackPct), 0f, 100f); // halo cam "helmet in view" (0-100)
        gm.haloInCockpit = GetInt(q, "halocockpit", gm.haloInCockpit ? 1 : 0) != 0; // "Halo in cockpit" (not saved)
        bool ack = Get(q, "ack", "0") == "1";
        int drSet = GetInt(q, "dr", -1); if (drSet >= 0) MenuProfile.SetDr(drSet); // driver rating before the shots (DriverRating.cs)
        string drvName = Get(q, "drvname", ""); if (drvName.Length > 0) MenuProfile.SetName(drvName); // the profile's name / number (the suit's words: SuitName.cs)
        int drvNum = GetInt(q, "drvnum", 0); if (drvNum > 0) MenuProfile.SetNum(drvNum);
        RaceRecorder.ShotMode = GetInt(q, "rec", 0); // 1: race videos as on a phone (Settings > Camera > Record races; with post= past the reveal a recording to watch), 2 + the "video saved" note, 3 the HUD hidden as Record races films it, 4 the REC badge (RaceRecorder.cs)
        int shotExp = GetInt(q, "exp", 0); bool shotVhud = GetInt(q, "vhud", 1) != 0; // replay=: 1 the Download card, 2 a video being saved (dry), 3 its last frame decoded back, 4 / 5 saving in the background (Downloads page / Home), 6 its last frame decoded back; vhud: its HUD (GameManagerVideo.cs)
        if (shotExp > 0) { VideoExport.Dry = true; VideoExport.ShotW = GetInt(q, "vw", 0); } // (the Download button and saving without a phone's encoder; vw: the video's width)
        string menuPage = Get(q, "menu", "").ToLowerInvariant();
        if (menuPage == "helmet") { MenuUI.ShotHelmetFlag = true; menuPage = "driver"; }
        if (menuPage == "badges") { MenuUI.ShotBadgesFlag = true; menuPage = "driver"; } // (the Badges page, MenuBadges.cs)
        if (menuPage == "welcome" || menuPage == "custom") { MenuUI.ShotFirst = menuPage == "welcome" ? 1 : 2; MenuUI.ShotCustCat = GetInt(q, "custcat", 0); menuPage = "home"; } // first-launch pages (MenuWelcome / MenuCustomize) // (the Helmet page: PlayerHelmet.cs)
        if (menuPage == "home" || menuPage == "driver" || menuPage == "setup" || menuPage == "settings" || menuPage == "mode" || menuPage == "circuit"
            || menuPage == "loading" || menuPage == "season" || menuPage == "quali" || menuPage == "mp" || menuPage == "skills" || menuPage == "guide" || menuPage == "unlock" || menuPage == "challenges" || menuPage == "card" || menuPage == "career" || menuPage == "downloads")
        {
            if (menuPage == "mp") { gm.ShotMenu(false); MpScreens.Shot(Get(q, "mpscreen", "hub")); } // multiplayer screens on test rooms (Online/UI)
            else if (menuPage == "setup") { gm.ShotSetup(GetInt(q, "more", 0) == 1); if (Get(q, "mode", "") == "practice") gm.ShotPracticeSetup(); }
            else if (menuPage == "settings") { if (GetInt(q, "inmenu", 0) == 1) gm.ShotMenu(false); SettingsUI.ShotPage = GetInt(q, "page", 0) == 1; gm.ShotSettings(GetInt(q, "tab", 0)); } // inmenu=1: Settings opened from the start menu (rows hidden in a race show)
            else if (menuPage == "home" || menuPage == "driver") gm.ShotMenu(menuPage == "driver");
            else gm.ShotMenuPage(menuPage, q);
            float ts = Time.realtimeSinceStartup; int f0 = Time.frameCount;
            while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < settle + warm) yield return null;
            PerfStats.ShotLog("s=0 cam=menu-" + menuPage); // stats=1: the menu page's frame time, draws and memory (UI checks on a low-end profile)
            Title("SHOT_READY 0 1 s=0 cam=" + menuPage);
            float tr = Time.realtimeSinceStartup;
            if (ack) { while (ShotsAck() < 0 && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
            else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
            Title("SHOT_DONE 1");
            yield break;
        }
        if (GetF(q, "audit", 0f) > 0f)
        {
            // pose audit (PoseAudit.cs): each film stepped every `audit` s, its people checked; no screenshots, the
            // cameras off while stepping (auditcam=1 keeps them). story=all | name+name..., post=0 [pos=], intro=0
            float step = Mathf.Max(0.02f, GetF(q, "audit", 0.1f)); bool camOff = Get(q, "auditcam", "0") != "1";
            int aRound = GetInt(q, "round", 0); StoryFilms.ShotTeam = GetInt(q, "team", -1);
            var films = new List<string>(); var offCams = new List<Camera>();
            string aStory = Get(q, "story", "").ToLowerInvariant();
            if (aStory == "all") { var sn = GameManager.StoryShotScenes; for (int k = 1; k < sn.Length; k++) films.Add(sn[k]); films.Add("prologue"); films.Add("welcome"); films.Add("pre"); films.Add("end"); }
            else foreach (var f in aStory.Split('+')) if (f.Length > 0) films.Add(f);
            if (postTimes.Count > 0) films.Add("#post");
            if (introTimes.Count > 0) films.Add("#intro");
            int aPos = Mathf.Max(1, GetInt(q, "pos", 1)); bool aFull = Get(q, "postmode", "full").ToLowerInvariant() != "short";
            for (int fi = 0; fi < films.Count; fi++)
            {
                string f = films[fi]; string tag = f == "#post" ? "post" + aPos : f == "#intro" ? "intro" : f;
                Title("SHOT_AUDIT " + tag);
                if (f == "#post") gm.ShotPost(0f, aPos, aFull); else if (f == "#intro") gm.ShotIntro(0f); else gm.ShotStory(f, 0f, aRound);
                float a0 = Time.realtimeSinceStartup; int af0 = Time.frameCount;
                while (Time.frameCount - af0 < 8 || Time.realtimeSinceStartup - a0 < settle + warm) yield return null;
                float len = f == "#post" ? gm.ShotPostLen : f == "#intro" ? gm.ShotIntroLen + GetF(q, "auditplus", 30f) : gm.StoryShotLen; // (intro: on into the pit-out)
                Debug.Log("AUDIT_FILM " + tag + " len=" + len.ToString("0.00", CultureInfo.InvariantCulture));
                for (float t = 0f; t <= len + 1e-3f; t += step)
                {
                    if (f == "#post") gm.ShotPost(t, aPos, aFull); else if (f == "#intro") gm.ShotIntro(t); else gm.ShotStory(f, t, aRound);
                    yield return null; yield return null;
                    PoseAudit.Check(tag, t);
                    if (camOff) foreach (var c in Camera.allCameras) { c.enabled = false; if (!offCams.Contains(c)) offCams.Add(c); }
                }
                foreach (var c in offCams) if (c != null) c.enabled = true;
                offCams.Clear();
            }
            Debug.Log("AUDIT_DONE hits=" + PoseAudit.Hits);
            Title("SHOT_DONE 0");
            yield break;
        }
        string storyName = Get(q, "story", "").ToLowerInvariant();
        if (storyName.Length > 0 && storyTimes.Count > 0)
        {
            // the career story film (StoryFilm.cs), frozen at each time
            int storyRound = GetInt(q, "round", 0); StoryFilms.ShotTeam = GetInt(q, "team", -1);
            for (int k = 0; k < storyTimes.Count; k++)
            {
                gm.ShotStory(storyName, (float)storyTimes[k], storyRound);
                float stWait = settle + (k == 0 ? warm : 0f), stT0 = Time.realtimeSinceStartup;
                int stF0 = Time.frameCount;
                while (Time.frameCount - stF0 < 8 || Time.realtimeSinceStartup - stT0 < stWait) yield return null;
                string stS = storyTimes[k].ToString("0.0##", CultureInfo.InvariantCulture);
                PerfStats.ShotLog($"story={storyName} t={stS}");
                Title($"SHOT_READY {k} {storyTimes.Count} s={stS} cam=story");
                float stR = Time.realtimeSinceStartup;
                if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - stR < ackTimeout) yield return null; }
                else { while (Time.realtimeSinceStartup - stR < hold) yield return null; }
            }
            Title("SHOT_DONE " + storyTimes.Count);
            yield break;
        }
        if (postTimes.Count > 0)
        {
            // the post-race film of a made-up finish (PostRace.cs), frozen at each time
            int pos = Mathf.Max(1, GetInt(q, "pos", 1)); bool full = Get(q, "postmode", "full").ToLowerInvariant() != "short";
            for (int k = 0; k < postTimes.Count; k++)
            {
                gm.ShotPost((float)postTimes[k], pos, full);
                if (RaceRecorder.ShotMode > 0) gm.ShotVideoPrep(); // rec=1: a recording to watch (GameManagerReplay.cs)
                float wait = settle + (k == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                string sl = postTimes[k].ToString("0.0##", CultureInfo.InvariantCulture);
                PerfStats.ShotLog($"post={sl}");
                Title($"SHOT_READY {k} {postTimes.Count} s={sl} cam=post");
                float tr = Time.realtimeSinceStartup;
                if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
            }
            Title("SHOT_DONE " + postTimes.Count);
            yield break;
        }
        if (replayTimes.Count > 0)
        {
            // the race replay (GameManagerReplay.cs) of a made-up recording, paused at each time, from each cam
            // (tv | chase | cockpit | halo); hud=1 shows its buttons and seek bar
            int total = replayTimes.Count * cams.Count, k = 0;
            for (int ri = 0; ri < replayTimes.Count; ri++)
                foreach (string cam in cams)
                {
                    int rc = cam == "tv" ? 0 : cam == "cockpit" ? 2 : cam == "halo" ? 3 : 1;
                    gm.ShotReplay((float)replayTimes[ri], rc, spots[0], shotExp, shotVhud);
                    float wait = settle + (k == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                    int f0 = Time.frameCount;
                    while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                    if (shotExp == 3 || shotExp == 6) { gm.ShotExportDecoded(); yield return null; yield return null; }
                    string sl = replayTimes[ri].ToString("0.0##", CultureInfo.InvariantCulture);
                    Title($"SHOT_READY {k} {total} s={sl} cam=replay_{cam}");
                    float tr = Time.realtimeSinceStartup;
                    if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                    else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
                    k++;
                }
            Title("SHOT_DONE " + total);
            yield break;
        }
        if (introTimes.Count > 0)
        {
            // the pre-race intro (PreRace.cs), frozen at each time; the car stays in its grid slot
            for (int k = 0; k < introTimes.Count; k++)
            {
                gm.ShotIntro((float)introTimes[k]);
                float wait = settle + (k == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                string sl = introTimes[k].ToString("0.0##", CultureInfo.InvariantCulture);
                PerfStats.ShotLog($"intro={sl}");
                Title($"SHOT_READY {k} {introTimes.Count} s={sl} cam=intro");
                float tr = Time.realtimeSinceStartup;
                if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
            }
            Title("SHOT_DONE " + introTimes.Count);
            yield break;
        }
        if (Get(q, "film", "") == "career")
        {
            // film=career: the event of career= is driven to its result (at most filmdur game seconds), which is logged; then
            // the screen it leaves. again=1: started again once from there
            float fps = Mathf.Clamp(GetF(q, "fps", 12f), 10f, 60f); int left = Mathf.RoundToInt(GetF(q, "filmdur", 60f) * fps), again = GetInt(q, "again", 0);
            for (int run = 0; run <= again; run++)
            {
                if (run > 0) gm.CareerFilmAgain();
                gm.CareerFilmBegin(q);
                Debug.Log("[Career] start: " + gm.CareerFilmState);
                Time.captureFramerate = Mathf.RoundToInt(fps);
                CareerResult before = run > 0 ? CareerMode.LastResult : null; int step = 0;
                while (step < left && (CareerMode.LastResult == null || CareerMode.LastResult == before)) { if (++step % Mathf.RoundToInt(fps * 5f) == 0) Debug.Log("[Career] " + gm.CareerFilmState); yield return null; }
                var r = CareerMode.LastResult;
                Debug.Log(r == null || r == before ? "[Career] no result" : "[Career] result: " + r.value + ", stars " + r.stars + " (before " + r.starsBefore + "), best " + r.best + ", xp " + r.xp + ", new best " + r.newBest + ", won " + r.won + ", rival opened " + r.rivalOpened + ", why " + r.why);
                for (int k = 0; k < 4 * fps; k++) yield return null;   // the result held on the track, then its page
                Debug.Log("[Career] after: " + gm.CareerFilmState + ", save " + Prefs.GetString("careerStars", ""));
            }
            Time.captureFramerate = 0;
            Title("SHOT_READY 0 1 s=0 cam=career");
            float ta = Time.realtimeSinceStartup; while (ShotsAck() < 0 && Time.realtimeSinceStartup - ta < 60f) yield return null;
            Title("SHOT_DONE 1");
            yield break;
        }
        if (Get(q, "film", "") == "race")
        {
            // film=race (ShotRaceFilm.cs): the race runs, one 1/fps step per filmed frame. Between frames the clock is
            // stopped (Time.timeScale 0), so a slow machine still films smooth motion; the step is made at the end of a
            // frame, so a whole frame (Update, cameras, drawing) sees exactly one 1/fps step
            float fps = Mathf.Clamp(GetF(q, "fps", 30f), 5f, 60f), dur = Mathf.Clamp(GetF(q, "filmdur", 4f), 0.2f, 20f);
            int frames = Mathf.RoundToInt(dur * fps), total = frames * cams.Count, k = 0;
            foreach (string cam in cams)
            {
                gm.RaceFilmBegin(q, spots[0], GameManager.ShotCam(cam), kmh);
                float wait = settle + (k == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                Time.captureFramerate = Mathf.RoundToInt(fps); Time.timeScale = 0f; gm.shotRun = true;
                yield return null; yield return null;
                int pre = Mathf.RoundToInt(Mathf.Clamp(GetF(q, "preroll", 1f), 0f, 10f) * fps); // preroll= s run unfilmed first (gears, AI, camera settle)
                for (int f = -pre; f < frames; f++)
                {
                    yield return new WaitForEndOfFrame(); Time.timeScale = 1f;  // the next frame: one 1/fps step
                    yield return new WaitForEndOfFrame(); Time.timeScale = 0f;  // drawn; stopped again from the next frame
                    if (f < 0) continue;
                    yield return null;
                    string fs = ((f + 1) / fps).ToString("0.000", CultureInfo.InvariantCulture);
                    Title($"SHOT_READY {k} {total} s={fs} cam={cam}");
                    float tr = Time.realtimeSinceStartup;
                    if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                    else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
                    k++;
                }
                gm.shotRun = false; Time.timeScale = 1f; Time.captureFramerate = 0;
            }
            Title("SHOT_DONE " + k);
            yield break;
        }
        if (Get(q, "film", "") == "brake" || Get(q, "film", "") == "slide")
        {
            // film=brake (see the header): each cam with the Braking jolt off, then on
            float fps = Mathf.Clamp(GetF(q, "fps", 30f), 5f, 60f), dur = Mathf.Clamp(GetF(q, "filmdur", 2.2f), 0.2f, 10f), brakeAt = GetF(q, "brakeat", 0.5f);
            int filmCams = 0; foreach (string c in cams) if (c != "tv") filmCams++;
            int frames = Mathf.RoundToInt(dur * fps), total = frames * filmCams * 2, k = 0;
            for (int vi = 0; vi < 2; vi++)
                foreach (string cam in cams)
                {
                    if (cam == "tv") continue;
                    bool slideFilm = Get(q, "film", "") == "slide"; DriverFeel.SlideShakeOn = !slideFilm || vi == 1;
                    gm.ShotFilmBegin(spots[0], GameManager.ShotCam(cam), kmh, slideFilm || vi == 1, slideFilm);
                    float wait = settle + (k == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                    int f0 = Time.frameCount;
                    while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                    for (int f = 0; f < frames; f++)
                    {
                        gm.ShotFilmStep(1f / fps, brakeAt);
                        yield return null; // that frame's LateUpdate stepped the camera springs once
                        gm.shotFeelDt = 0f;
                        int f1 = Time.frameCount;
                        while (Time.frameCount - f1 < 2) yield return null; // the car and camera drawn at the new pose
                        string fs = ((f + 1) / fps).ToString("0.000", CultureInfo.InvariantCulture);
                        Title($"SHOT_READY {k} {total} s={fs} cam={cam}_{(vi == 1 ? "new" : "old")}");
                        float tr = Time.realtimeSinceStartup;
                        if (ack) { while (ShotsAck() < k && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                        else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
                        k++;
                    }
                }
            Title("SHOT_DONE " + k);
            yield break;
        }
        float introBake = GetF(q, "introbake", -1f);
        if (introBake >= 0f)
        {
            // introbake=t: the car's reflection cubes baked again while the pre-race film stands at t s (as a race start does),
            // then the film dropped and the spots shot as usual; bakeair=0: as before Dec 26 (the red lap line and the thin air baked in)
            gm.ShotIntro(introBake);
            for (int f = 0; f < 8; f++) yield return null;
            if (Get(q, "bakeair", "1") == "0") { Sky.ShotBakeAirOff(); var tl = GameObject.Find("TourLine"); if (tl != null) tl.layer = 0; }
            CarEnv.Rebake();
            while (CarEnv.Baking) yield return null;
            gm.ShotIntroOff();
        }
        int count = spots.Count * cams.Count, n = 0;
        foreach (double s in spots)
            foreach (string cam in cams)
            {
                gm.ShotPlace(s, GameManager.ShotCam(cam), kmh);
                if (Get(q, "pit", "0") == "1") gm.ShotPit(GetF(q, "pits", 1.0f)); // pit=1: the player's car in its pit box, the crew frozen on it at service time pits (s; 0 = car stopped, 2.4 = release)
                // a few frames for the camera snap, the rival LODs, shadows and any texture / shader upload,
                // and some real time (SwiftShader draws only a few frames a second)
                float wait = settle + (n == 0 ? warm : 0f), ts = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                while (Time.frameCount - f0 < 8 || Time.realtimeSinceStartup - ts < wait) yield return null;
                PerfStats.ShotLog($"s={s.ToString("0", CultureInfo.InvariantCulture)} cam={cam}");
                Title($"SHOT_READY {n} {count} s={s.ToString("0", CultureInfo.InvariantCulture)} cam={cam}");
                float tr = Time.realtimeSinceStartup;
                if (ack) { while (ShotsAck() < n && Time.realtimeSinceStartup - tr < ackTimeout) yield return null; }
                else { while (Time.realtimeSinceStartup - tr < hold) yield return null; }
                n++;
            }
        Title("SHOT_DONE " + count);
    }
}
