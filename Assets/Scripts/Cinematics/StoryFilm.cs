// StoryFilm.cs — the career story told with the game's own 3D instead of text cards (Adi: "show the story through
// visuals ... do the 3D story using the characters and assets in the game itself, not generating anything").
// Another part of GameManager (a partial class; the film itself is the nested StoryFilm class, like PreRace / PostRace).
//  * What plays: the career page (SeasonUI.FilmStep) hands over each run of story cards that have a scene (Story.cs:
//    StoryCard.scene) through StoryFilms.Request. One card = one beat (6.5-13 s) = one short real-time scene on the
//    circuit that is loaded behind the menu, with the card's own lines as big minimal captions (Paper-style kicker, a
//    heavy title, the body, a chapter's red round number), letterbox bars, a dip to black between beats. The goals
//    cards stay cards. A tap = the next beat; SKIP (top right) or back = the end of the film.
//    Setting: Settings > GAME "Story" (pref "storyMode"): Film (default) / Cards (the old cards) / Off (goals only).
//  * The scenes (every car and person is posed by script as a function of the beat's time: nothing is simulated,
//    the physics is not touched). Round 3 (Adi: realistic people and camera work, no "weird dancing", nobody passing
//    through anybody): each beat cuts between 2-3 shots (a wide, then over-the-shoulder / close coverage), the people are
//    acted by FilmActor.cs (a natural stand, calm IK gestures; never the Celebrate clip, which danced), the game's own
//    pit people are switched off in the cast's two garages (every other team's crew stays at work in its own, with the
//    race-start film's dressing: Adi, Dec 18), the walkers along the garage fronts too, everyone is kept a body apart and
//    out of the cars, and the camera is kept out of people.
//      SCrash       PROLOGUE, twenty years ago: rain and a cold dusk grade. Teo Varga's car in the player's team colours (Adi, Dec 12) and
//                   the violet-and-gold Tavrin car side by side into the circuit's showcase corner (the longest bend in the
//                   second half of the lap, as PreRace). Long lens from the outside of the entry; then slow motion (0.3x)
//                   from a low camera tracking alongside on the inside, wheel to wheel: the Tavrin car dives up the
//                   inside, contact (a flash, a jolt, carbon chips thrown off); then over the outside wall: Teo's car spins
//                   into the barrier, two marshals wave yellow flags, the Tavrin car drives away.
//      SAftermath   Teo's car stopped at the wall in the rain, Teo (the team's overalls, his white helmet) beside it,
//                   looking at it, then up the road after Raske; low and long from the road, then a crane up and away.
//      SHelmet      "Last winter": today, dry. The player alone at his car in the box, Teo's old helmet (white, the team colour on its crown)
//                   in both hands: wide from the lane, over his shoulder onto the helmet, his face as he looks up.
//      SRival       the Tavrin box: their car, two mechanics at the wheels, Viktor (Nico in the junior tiers) in Tavrin
//                   black, arms folded: wide over the car, then low on him; he turns from his car to the lens.
//      SPitLane     the player's car leaves its box for the first time, his team-mate's car leading down the fast lane:
//                   the crew's backs from the garage mouth, a low tracking shot beside it, then from behind as both drive off.
//      SBriefing    Lena (team principal: a woman engineer, headset, team shirt) briefs both drivers (the player and his
//                   team-mate, side by side), mechanics at the wheels: the three of them past the car's nose, between the
//                   two helmets onto her, the two of them from beside her (they nod, the team-mate glances at the player).
//      SMia         a message from Mia (10, at home: she is never on screen): he reads it on his phone by the car; over
//                   his shoulder on the lit screen; he looks up.
//      SMiaCheer    a podium / a win: the crew and Lena cheer and clap round him; then Mia's message on his phone.
//      SEstablish   a chapter: the team's box from a descending crane, then low on the car's nose; the two drivers talk
//                   by their car.
//      SRivalLeaves the Tavrin car pulls out of its box and drives off down the lane past a low camera.
//      SMemory      a memory of Teo: his car (the team's colours) alone through the showcase corner (cold grade): outside, onboard from
//                   the roll hoop, low on the inside.
//      SDebrief     Lena, arms folded, and the player, head down, his team-mate's hand on his shoulder: wide from the
//                   lane, then close on him.
//      SCelebrate   the season's end: the team cheers round him, his team-mate at his side; then low on him as he looks
//                   up at the sky, the team-mate's hand on his shoulder.
//      SMate        his team-mate (Adi: "show my team driver", "both of us work on winning the championship"; the second
//                   pack driver in the team suit, his own plain helmet) walks out of the garage to him; they shake hands,
//                   the team-mate's other hand on his shoulder, then both look at the car: wide from the lane, the
//                   handshake from the side, the two of them past the car's nose. Lena watches.
//    The garage scenes use the player's box (PitGarage.BayOrder: the box nearest the start line, as PitCrew) and the
//    Tavrin box (PitGarage.TeamBay team 0) of the loaded circuit; without a pit building the same layouts stand on the
//    main straight. The player's own car model is used (posed, its driver hidden while he is on foot); the other cars
//    are the full car too (Car: at most two, kept for the film), each with its own driver in its livery and helmet.
//  * Cost: runs only in the menu (the career page) or in shot mode; while it runs the game is paused as on any menu
//    page, the studio is released and the main camera draws the circuit, the rivals left from the last race are hidden.
//    Each beat builds only what it shows (<= 6 rigs, <= 2 extra cars, a shadow mesh, props, 16 debris chips in one mesh)
//    under the dip to black and destroys it at the next; the rain weather of the flashback is set and given back. Finish
//    gives everything back (rivals, the pit people, the car's look, weather, camera). No per-frame allocation (captions
//    built once, measured once per beat and screen size).
// Shot mode (DebugShots.cs): story=prologue|welcome|pre|end|<scene name> [round=N] [team=N] t=t1,t2,... freezes the film
// at each time (s from its start). Prologue (9 beats, rookie, the first midfield team): the team's box 0-8, Lena 8-17, the team-mate
// 17-27, crash 27-40 (slow motion +2.4-6.4, contact +3.7), aftermath 40-50, helmet 50-59, rival 59-68, pit lane 68-79,
// Mia 79- (a longer caption, or another team's longer names, makes a beat longer).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

// the setting and the hand-over between the career page (SeasonUI) and the film (GameManager.StoryFilm)
public static class StoryFilms
{
    public static int ShotTeam = -1; // shot builds: the career team for story shots (DebugShots team=N); -1 = the first midfield team
    // shot builds (DebugShots orbit=who:deg[:m]): the camera on one of the cast instead (0 the player, 1 the team-mate,
    // 2 the rival, 3 Teo), deg round him from his front (90 = his left side), m away, at chest height; -1 = the film's own
    public static int ShotOrbitWho = -1; public static float ShotOrbitYaw, ShotOrbitDist = 3f;
    // the team-mate, the rival and Teo on the driver model's full hero mesh too (shot builds, DebugShots shero=1, to compare);
    // off: near, its lighter copy (People.LiteMesh: the Home page's driver, its logos and folds, on 16k of its 39k tris)
    public static bool CastHero;
    public const int ModeFilm = 0, ModeCards = 1, ModeOff = 2;
    public static readonly string[] ModeNames = { "Film", "Cards", "Off" };
    static int mode = -1;
    public static int Mode
    {
        get { if (mode < 0) mode = Mathf.Clamp(PlayerPrefs.GetInt("storyMode", ModeFilm), 0, ModeNames.Length - 1); return mode; }
        set { mode = Mathf.Clamp(value, 0, ModeNames.Length - 1); PlayerPrefs.SetInt("storyMode", mode); }
    }

    internal static List<StoryCard> pending; // asked for, not started yet (GameManager picks it up in its next OnGUI)
    internal static bool running;            // playing
    static int result;                       // 1 played (or skipped), 2 could not play
    public static bool Busy => pending != null || running;

    // the cards [from, to) as one film: true = it will play (the game draws it from the next frame on)
    public static bool Request(List<StoryCard> cards, int from, int to)
    {
        if (Busy || cards == null || from < 0 || to > cards.Count || to <= from) return false;
        pending = cards.GetRange(from, to - from); result = 0;
        return true;
    }
    internal static void Done(bool played) { pending = null; running = false; result = played ? 1 : 2; }
    // the career page, once the film is over: true = played, false = it could not (show the cards instead)
    public static bool TakeResult() { bool ok = result == 1; result = 0; return ok; }

    // Story = Off: only the goals cards (the weekend's goals and the result) are left
    public static List<StoryCard> Filter(List<StoryCard> l)
    {
        if (l == null || Mode != ModeOff) return l;
        var o = new List<StoryCard>();
        for (int i = 0; i < l.Count; i++) if (l[i].kind == StoryCard.Goals) o.Add(l[i]);
        return o.Count > 0 ? o : null;
    }
}

public partial class GameManager
{
    StoryFilm story; string storyShotName; int storyShotRound = -1;

    // LateUpdate, first thing: true = the film placed the camera this frame
    bool StoryCamera()
    {
        if (story == null) return false;
        bool on;
        try { on = story.Frame(); }
        catch (System.Exception e) { Debug.LogWarning("StoryFilm: " + e.Message); on = false; }
        if (!on) StoryEnd();
        return on;
    }

    // OnGuiBody, before the menu: starts a film the career page asked for; true = the film drew the screen
    bool StoryGui()
    {
        if (story == null && StoryFilms.pending != null)
        {
            var l = StoryFilms.pending; StoryFilms.pending = null; StoryFilms.running = true;
            StoryBegin(l, false);
            if (story == null) StoryFilms.Done(false);
        }
        if (story == null) return false;
        try { story.Gui(); }
        catch (System.Exception e) { Debug.LogWarning("StoryFilm GUI: " + e.Message); }
        return true;
    }

    void StoryBegin(List<StoryCard> l, bool shot)
    {
        if (story != null) StoryEnd();
        if (track == null || model == null || cam == null || l == null || l.Count == 0) return;
        try
        {
            ui.ReleaseStudio(); // the menu's 3D off, the main camera on (the menu makes the studio again afterwards)
            cam.enabled = true;
            FilmCarNow(); // the full car for the film (GameManagerPerf)
            var f = new StoryFilm(this, l, shot);
            if (f.Valid) story = f; else f.Finish();
        }
        catch (System.Exception e) { Debug.LogWarning("StoryFilm: " + e.Message); story = null; }
    }

    void StoryEnd()
    {
        var s = story; story = null;
        if (s == null) return;
        bool page = !s.Shot; int seen = s.Shown;
        s.Finish();
        if (page) StoryFilms.Done(seen > 0);
    }

    // shot mode (DebugShots.cs audit=, PoseAudit.cs): the scene names and the shot film's length (s)
    internal static string[] StoryShotScenes => StoryFilm.SceneNames;
    internal float StoryShotLen => story != null ? story.Total : 0f;

    // shot mode (DebugShots.cs): the film `name` frozen at t s
    internal void ShotStory(string name, float t, int round)
    {
        if (story == null || storyShotName != name || storyShotRound != round)
        {
            StoryEnd();
            storyShotName = name; storyShotRound = round;
            List<StoryCard> l = null;
            try { l = StoryShotCards(name, round); } catch (System.Exception e) { Debug.LogWarning("StoryFilm shot: " + e.Message); }
            StoryBegin(l, true);
        }
        if (story != null) story.ShotT = t;
    }

    static List<StoryCard> StoryShotCards(string name, int round)
    {
        if (!Season.Active) Season.Load();
        if (StoryFilms.ShotTeam >= 0 && StoryFilms.ShotTeam < Season.Teams.Count && (!Season.Active || Season.Data.team != StoryFilms.ShotTeam)) Season.New(StoryFilms.ShotTeam); // (shot param team=N)
        if (!Season.Active)
        {
            int team = 0;
            for (int k = 0; k < Season.Teams.Count; k++) if (Season.Midfield(k)) { team = k; break; }
            Season.New(team);
        }
        if (round > 0) Season.Data.round = Mathf.Clamp(round - 1, 0, Season.Rounds - 1);
        switch (name)
        {
            case "prologue": return Story.Prologue();
            case "welcome": return Story.Welcome();
            case "pre": return Story.PreRound();
            case "end": return Story.SeasonEnd();
        }
        int sc = System.Array.IndexOf(StoryFilm.SceneNames, name);
        if (sc <= 0) return null;
        var c = new StoryCard { kind = StoryCard.Chapter, scene = sc, kicker = "Scene  ·  " + name, title = "A short line of the story, as big as a chapter title.", body = "The body under it comes in a moment later." };
        if (sc == StoryCard.SRival || sc == StoryCard.SRivalLeaves) { c.kind = StoryCard.Quote; c.who = Season.Viktor ? StoryCard.Viktor : StoryCard.Nico; c.kicker = "Viktor Raske  ·  seven-time champion"; c.title = "“Teo Varga. The bravest man I ever raced.”"; }
        else if (sc == StoryCard.SMia || sc == StoryCard.SMiaCheer) { c.kind = StoryCard.Message; c.who = StoryCard.Mia; c.kicker = "Message  ·  Mia Varga, 10"; c.title = "“YOU WERE ON THE BIG SCREEN!! Everyone at the café cheered.”"; c.body = null; }
        else if (sc == StoryCard.SBriefing || sc == StoryCard.SDebrief) { c.kind = StoryCard.Message; c.who = StoryCard.Boss; c.kicker = "Message  ·  Lena Brandt, team principal"; c.title = "“Clean race, clean car. The rest will come.”"; c.body = null; }
        else if (sc == StoryCard.SEstablish) c.figure = "02";
        else if (sc == StoryCard.SMate) { c.kind = StoryCard.Quote; c.who = StoryCard.Mate; c.kicker = "Your team-mate"; c.title = "“Two cars, one team. Let's win this championship together.”"; c.body = null; }
        return new List<StoryCard> { c };
    }

    // =====================================================================================================================
    sealed class StoryFilm
    {
        public static readonly string[] SceneNames = { "", "crash", "aftermath", "helmet", "rival", "pitlane", "briefing", "mia", "miacheer", "establish", "rivalleaves", "memory", "debrief", "celebrate", "mate" };
        // the shortest beat per scene (s); a long caption makes it longer (each scene cuts between 2-3 shots)
        static readonly float[] MinDur = { 6f, 12.5f, 7.5f, 9.5f, 8.5f, 9.5f, 9f, 8.5f, 8.5f, 7.5f, 7.5f, 8f, 8f, 8.5f, 9.5f };
        const float DipIn = 0.45f, DipOut = 0.35f, SkipFade = 0.3f, FigSz = 64f, BodySz = 11.5f;
        static bool Flashback(int sc) => sc == StoryCard.SCrash || sc == StoryCard.SAftermath || sc == StoryCard.SMemory;
        static bool Rain(int sc) => sc == StoryCard.SCrash || sc == StoryCard.SAftermath;
        static readonly Color TeoHelmet = new Color(0.93f, 0.93f, 0.95f);

        readonly GameManager g;
        readonly List<StoryCard> cards = new List<StoryCard>();
        readonly float[] t0, dur, bodyAt;
        readonly float total;
        public float Total => total;
        public readonly bool Shot; public float ShotT;
        public bool Valid => cards.Count > 0;
        float T, skipT; int beat = -1, shown; bool finished, skipAll;
        public int Shown => shown;

        // captions: measured once per beat and screen size
        int measKey = -1; float titleSz = 24f, titleH, bodyH, capW, figW;
        readonly string skipTxt = UiKit.Caps("Skip");

        // the stages: the player's box and the Tavrin box (x along the lane, z towards the garage), or the main straight
        Vector3 pC, pA, pG, rC, rA, rG; float pGd, rGd, pHW = 6f; int pBay = -1, rBay = -1;
        // the flashback corner and the two cars' lines through it (L: m from the centre line, + = the outside)
        double cS, sStart; float cSign, cHw, wallL, wallB, faceL, lOut, lApex, lTc, lA;
        const float V0 = 58f, Dec = 10f, VMin = 30f, TBr = 2.8f, TC = 4.0f, KSlide = 1.2f;
        readonly Livery team, raskeTeam, teo, marshal;
        // given back at the end
        readonly int savedWeather;
        CarModel modelFor; SkinnedMeshRenderer dmR; bool liveryChanged;
        readonly List<GameObject> quieted = new List<GameObject>(); // the game's own pit people, off for the film

        // the beat's things
        GameObject root; People.Blobs blobs;
        readonly List<FilmActor> actors = new List<FilmActor>(8);
        readonly List<CarModel> cars = new List<CarModel>(3);
        FilmActor drv, lena, riv, teoA, m1, m2, m3, mar1, mar2, mate;
        CarModel carT, carA, carM;
        bool useModel, driverIn;
        Vector3 camPos;
        // shared by the film: the flag, phone and helmet props and their materials, the crash's debris
        Mesh flagMesh, phoneMesh; Material poleMat, yellowMat, phoneMat, debrisMat; MaterialPropertyBlock helmetMpb;
        readonly Vector4[] helmetPal = new Vector4[People.NReg];
        Texture2D scrim; // the soft dark ground behind the captions (made once per film)
        Debris debris;

        public StoryFilm(GameManager owner, List<StoryCard> list, bool shot)
        {
            g = owner; Shot = shot;
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].scene > 0 && list[i].scene < StoryCard.SCount) cards.Add(list[i]);
            int n = cards.Count;
            t0 = new float[n]; dur = new float[n]; bodyAt = new float[n];
            for (int i = 0; i < n; i++)
            {
                var c = cards[i]; int sc = c.scene;
                int tw = Words(c.title), bw = Words(c.body);
                float d = Mathf.Clamp(2.4f + 0.3f * (tw + bw), MinDur[sc], 14f);
                t0[i] = total; dur[i] = d; total += d;
                float ba = sc == StoryCard.SCrash ? 6.6f : sc == StoryCard.SAftermath ? 2.4f : 1.2f + 0.28f * tw;
                bodyAt[i] = Mathf.Min(ba, d - 2.6f);
            }
            savedWeather = Weather.Index;
            bool season = Season.Active && Season.Data != null && Season.Data.team >= 0 && Season.Data.team < Season.Teams.Count;
            team = PlayerSuit.Current; // (the team he joined, or his own livery: PlayerSuit)
            // Teo raced for the player's team (Adi, Dec 12: the flashback is about the same team and its car): its colours
            teo = team;
            // the Raskes' team (Livery.Teams[0], Tavrin): its own livery (another team's if the player drives for Tavrin, so
            // the two cars of the crash never look alike)
            raskeTeam = Livery.Teams[0].name == team.name && Livery.Teams.Length > 1 ? Livery.Teams[1] : Livery.Teams[0];
            marshal = new Livery("Marshal", new Color(1f, 0.42f, 0.05f), new Color(0.95f, 0.95f, 0.95f), new Color(0.1f, 0.1f, 0.1f));
            // the pit crew pack (People2/people4: the mechanics in team overalls and crew helmets) loads on first use: here,
            // before the first frame, so no beat hitches on it
            People.PrepareCrew();
            Stages();
            Corner();
            QuietPits(true);
        }

        static int Words(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int w = 1; for (int i = 0; i < s.Length; i++) if (s[i] == ' ') w++;
            return w;
        }

        // ---------------------------------------------------------------- the stages
        void Stages()
        {
            var tk = g.track;
            var bays = Trackside.Bays;
            if (bays.Count > 0)
            {
                var order = PitGarage.BayOrder(tk.N);
                pBay = order[0]; rBay = PitGarage.TeamBay(order, 0); // the player's box, Tavrin's (team 0)
                Bay(bays[pBay], out pC, out pA, out pG, out pGd);
                Bay(bays[rBay], out rC, out rA, out rG, out rGd);
                // the box's half width, as PitGarage builds it (half the way to the next bay): its pillars stand there
                int o = pBay + 1 < bays.Count ? pBay + 1 : pBay - 1;
                pHW = (o >= 0 && o != pBay ? Mathf.Clamp(0.5f * Vector3.Distance(bays[pBay].centre, bays[o].centre), 3f, 6f) : 4f) - 0.08f;
                return;
            }
            // no pit building: on the main straight past the line, the people at its edge
            Straight(40.0, out pC, out pA, out pG, out pGd);
            Straight(110.0, out rC, out rA, out rG, out rGd);
        }
        static void Bay(Trackside.PitBay b, out Vector3 c, out Vector3 a, out Vector3 gz, out float gd)
        {
            gz = PrFlat(b.side);
            a = PrFlat(b.fwd - gz * Vector3.Dot(b.fwd, gz));
            c = b.centre; c.y = WorldBuilder.H(c.x, c.z);
            gd = Mathf.Clamp(b.garageDist, 2.5f, 12f);
        }
        void Straight(double s, out Vector3 c, out Vector3 a, out Vector3 gz, out float gd)
        {
            Vector3 p = TrackAt(s, out a, out Vector3 n, out int i);
            float hw = (float)g.track.HalfWidth(i);
            gz = n; c = p + n * Mathf.Max(0f, hw - 3.2f); c.y = WorldBuilder.H(c.x, c.z);
            gd = 3.2f;
        }
        // a point of a stage: x m along the lane, z m towards the garage, h m over the ground
        Vector3 SP(bool rv, float x, float z, float h = 0f)
        {
            Vector3 p = (rv ? rC : pC) + (rv ? rA : pA) * x + (rv ? rG : pG) * z;
            p.y = WorldBuilder.H(p.x, p.z) + h;
            return p;
        }
        Vector3 P(float x, float z, float h = 0f) => SP(false, x, z, h);
        Vector3 R(float x, float z, float h = 0f) => SP(true, x, z, h);
        // where people stand in front of the garage: between the car's flank (~1 m) and the garage front
        float PZ(float want) => Mathf.Clamp(want, 1.35f, Mathf.Max(1.35f, pGd - 0.35f));
        // and inside the box's width, clear of its pillars (Adi: nobody stands half in the next garage)
        float PX(float want) => Mathf.Clamp(want, -(pHW - 0.62f), pHW - 0.62f);
        float RZ(float want) => Mathf.Clamp(want, 1.35f, Mathf.Max(1.35f, rGd - 0.35f));

        // The game's own pit people while the film runs: the animated ones of PeoplePits (desk engineers, walkers along the
        // garage fronts) and the baked idle crew and staff of the two boxes the cast plays in (the player's, Tavrin's) are
        // switched off and back on at the end, so nobody walks through anybody (Adi). Every other team's crew stays at work
        // in its garage, with the race-start film's dressing (Adi, Dec 18: "other teams' pit people also visible ... it
        // feels like there is no people and it feels boring"). Found once by name.
        void QuietPits(bool quiet)
        {
            if (!quiet)
            {
                for (int i = 0; i < quieted.Count; i++) if (quieted[i] != null) quieted[i].SetActive(true);
                quieted.Clear();
                PitGarage.Film = false; PitGarage.FilmQuietA = PitGarage.FilmQuietB = -1;
                return;
            }
            // the other garages as busy as in the race-start film: their film dressing (more equipment, five at work inside,
            // six at the garage front), none in the cast's two boxes (PitGarage.FilmQuietA / B)
            if (pBay >= 0) { PitGarage.FilmPrepare(); PitGarage.FilmQuietA = pBay; PitGarage.FilmQuietB = rBay; PitGarage.Film = true; }
            var pg = GameObject.Find("PitGarages"); if (pg == null) return;
            var t = pg.transform;
            string pc = "PitIdleCrew_" + pBay, ps = "PitIdleStaff_" + pBay, rc = "PitIdleCrew_" + rBay, rs = "PitIdleStaff_" + rBay;
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i).gameObject; string n = c.name;
                bool off = n == "PitPeople" || n == pc || n == ps || n == rc || n == rs;
                if (off && c.activeSelf) { c.SetActive(false); quieted.Add(c); }
            }
        }

        // ---------------------------------------------------------------- the flashback corner
        void Corner()
        {
            var tk = g.track;
            cS = ShowcaseCorner(tk, out cSign);
            TrackAt(cS, out _, out _, out int ci);
            cHw = (float)tk.HalfWidth(ci);
            wallB = Mathf.Clamp((float)g.wallAt - 1.2f, cHw + 1.2f, cHw + 9f);   // (the marshals' line, a little inside the wall)
            wallL = wallB;
            lOut = 0.55f * cHw; lApex = -0.6f * cHw;
            lTc = LT(TC); lA = lTc - 1.95f;
            sStart = cS - 12.0 - S(TC);
            // Teo's car stops against the barrier, not through it (Adi: "the car is half inside the barrier", then "it hits the wall behind
            // the barrier instead of the barrier itself"). The barrier a car meets is the front of the tyre wall (Trackside.cs: depth 1.25 m,
            // 0.65 m on a street circuit, in front of the physics wall line), not the wall line; the car's centre used to stop 1.2 m short
            // of the wall line, but spun round it reaches ~2.7 m towards it. faceL = the barrier's front face (m from the centreline);
            // the slide stops where the car's nose / tail / wheel just touches it, and never goes into it on the way (PoseCrashCar)
            var tk0 = g.track; bool street = tk0.def != null ? tk0.def.style == CircuitStyle.Street : tk0.width < 10.0;
            faceL = (float)g.wallAt + 0.05f - (street ? 0.65f : 1.25f);   // (Trackside: the wall line is wallAt + 0.05, the tyre wall's front face that less its depth)
            for (int i = 0; i < 3; i++) wallL = Mathf.Clamp(faceL - CrashRestReach() - 0.1f, cHw + 0.5f, cHw + 9f);
        }
        // the car's nose, tail and half width from its centre (m), as CarModel draws it
        const float CarNose = 3.0f, CarTail = 2.6f, CarHalfW = 1.0f;
        // how far a car heading f (spun by yaw) at lap distance s reaches from its centre towards the outside barrier
        float Reach(Vector3 f, float yaw, double s)
        {
            double h = System.Math.Atan2(f.z, f.x) + yaw;
            Vector3 fw = new Vector3((float)System.Math.Cos(h), 0f, (float)System.Math.Sin(h)), o = Outside(s);
            float ff = Vector3.Dot(fw, o), rr = fw.z * o.x - fw.x * o.z;   // along the car and across it, towards the barrier
            return Mathf.Max(CarNose * ff, -CarTail * ff) + CarHalfW * Mathf.Abs(rr);
        }
        // the stopped crash car's (Teo's) reach, at the heading it rests in
        float CrashRestReach()
        {
            const float tau = TC + 8f, td = TC + 1.6f;   // (stopped; the slide's heading freezes at td, as PoseCrashCar)
            CrashAt(false, tau, out double s, out _, out float sy);
            CrashAt(false, td, out double s1, out float L1, out _);
            CrashAt(false, td + 0.04f, out double s2, out float L2, out _);
            TrackAt(s, out Vector3 tg, out _, out _);
            return Reach(Flat(Lane(s2, L2) - Lane(s1, L1), tg), sy * cSign, s);
        }
        static float S(float tau) => tau < TBr ? V0 * tau - 0.5f * Dec * tau * tau : V0 * TBr - 0.5f * Dec * TBr * TBr + VMin * (tau - TBr);
        float LT(float tau) => lOut - (lOut - lApex) * PrSmooth((tau - 3.0f) / 1.4f);
        // where a car is at scene time tau: lap distance, offset (+ = outside) and its spin (rad, + = the way the bend turns)
        void CrashAt(bool arg, float tau, out double s, out float L, out float spinYaw)
        {
            spinYaw = 0f;
            if (tau <= TC)
            {
                double sT = sStart + S(tau);
                if (!arg) { s = sT; L = LT(tau); return; }
                float k = PrSmooth(tau / TC);
                s = sT - (9f * (1f - k) - 1.0f * k);              // from behind Teo to a metre ahead of him at the contact
                L = Mathf.Lerp(lOut, lA, PrSmooth((tau - 0.8f) / 2.4f)); // out of his slipstream, up the inside
                return;
            }
            float u = tau - TC; double sTc = sStart + S(TC);
            if (!arg)
            {
                s = sTc + VMin * KSlide * (1f - Mathf.Exp(-u / KSlide));
                L = lTc + (wallL - lTc) * PrSmooth(u / 2.1f);
                spinYaw = 2.35f * UiKit.EaseOut(u / 1.9f) + 0.12f * Mathf.Exp(-u * 6f) * Mathf.Sin(u * 40f);
            }
            else
            {
                s = sTc + 1.0 + VMin * u + 2.0 * u * u;
                L = lA + 0.55f * PrSmooth(u / 0.5f) + (lOut * 0.8f - lA - 0.55f) * PrSmooth((u - 0.7f) / 2.6f);
                spinYaw = -0.10f * Mathf.Exp(-u * 3f) * Mathf.Sin(u * 18f);
            }
        }
        // Teo's lap alone (the memory): the same line, no contact, back out to the exit
        void MemoryAt(float tau, out double s, out float L)
        {
            s = sStart + S(tau) + (tau > 4.2f ? 4.0 * (tau - 4.2f) * (tau - 4.2f) : 0.0);
            L = tau < 4.4f ? LT(tau) : lApex + (lOut - lApex) * PrSmooth((tau - 4.4f) / 1.8f);
        }
        Vector3 Lane(double s, float L)
        {
            Vector3 p = TrackAt(s, out _, out Vector3 n, out _);
            p -= n * (cSign * L); p.y = WorldBuilder.H(p.x, p.z);
            return p;
        }
        Vector3 Outside(double s) { TrackAt(s, out _, out Vector3 n, out _); return -n * cSign; }
        // a car on its path: the direction of travel from the path (a step ahead), then its spin
        static void PoseCar(CarModel c, Vector3 p, Vector3 ahead, Vector3 fallback, float yaw, double s, bool brake)
        {
            if (c == null) return;
            Vector3 d = ahead - p; d.y = 0f;
            Vector3 f = d.sqrMagnitude > 1e-6f ? d.normalized : fallback;
            double h = System.Math.Atan2(f.z, f.x) + yaw;
            float spin = (float)(s / 0.33);
            c.Apply(p.x, p.z, h, 0, spin, spin, 0, 0);
            c.SetBrake(brake);
        }
        void PoseCrashCar(CarModel c, bool arg, float tau)
        {
            if (c == null) return;
            CrashAt(arg, tau, out double s, out float L, out float sy);
            float td = arg ? tau : Mathf.Min(tau, TC + 1.6f); // the slide's heading freezes as it stops (the body keeps the spin)
            CrashAt(arg, td, out double s1, out float L1, out _);
            CrashAt(arg, td + 0.04f, out double s2, out float L2, out _);
            TrackAt(s, out Vector3 tg, out _, out _);
            Vector3 f = Flat(Lane(s2, L2) - Lane(s1, L1), tg);
            if (!arg) L = Mathf.Min(L, faceL - Reach(f, sy * cSign, s) - 0.1f);   // never into the barrier, on the way or at rest
            Vector3 p = Lane(s, L);
            PoseCar(c, p, p + f, tg, sy * cSign, s, tau > 2.2f && tau < TC + 0.3f);
        }
        static Vector3 Flat(Vector3 d, Vector3 fallback) { d.y = 0f; return d.sqrMagnitude > 1e-6f ? d.normalized : fallback; }

        // ---------------------------------------------------------------- per frame (LateUpdate); false = it is over
        public bool Frame()
        {
            if (finished) return false;
            if (g.cam == null || g.track == null || g.model == null) return false;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (Shot) T = Mathf.Clamp(ShotT, 0f, total - 0.01f);
            else
            {
                T += dt;
                if (Input.GetKeyDown(KeyCode.Escape)) skipAll = true; // Android back
                if (skipAll) { skipT += dt; if (skipT >= SkipFade) return false; }
                if (T >= total) return false;
            }
            int b = BeatAt(T);
            if (b != beat) BuildBeat(b);
            float lt = T - t0[b], d = dur[b], u = Mathf.Clamp01(lt / d);
            HideOthers();
            switch (cards[b].scene)
            {
                case StoryCard.SCrash: Crash(lt); break;
                case StoryCard.SAftermath: Aftermath(lt, u); break;
                case StoryCard.SHelmet: Helmet(lt, u); break;
                case StoryCard.SRival: RivalGarage(lt, u); break;
                case StoryCard.SPitLane: PitLane(lt, u); break;
                case StoryCard.SBriefing: Briefing(lt, u); break;
                case StoryCard.SMia: Message(lt, u); break;
                case StoryCard.SMiaCheer: Cheer(lt, u); break;
                case StoryCard.SEstablish: Establish(lt, u); break;
                case StoryCard.SRivalLeaves: RivalLeaves(lt, u); break;
                case StoryCard.SMemory: Memory(lt); break;
                case StoryCard.SDebrief: Debrief(lt, u); break;
                case StoryCard.SMate: MateScene(lt, u); break;
                default: Celebrate(lt, u); break;
            }
            Animate(lt);
            // the flashback's rain dims the cars' sun to a third: lift it so the two cars read (GameManager.Update sets
            // it again from scratch every frame, so this lasts this frame only)
            if (Flashback(cards[b].scene) && LightBake.Active && LightBake.CarSun != null)
                LightBake.CarSun.intensity = Mathf.Max(LightBake.CarSun.intensity, 1.25f * Sky.CarSunShare * 1.9f);
            g.camVel = Vector3.zero;
            g.FpsWindowReset(2f); // the whole circuit may be in view: Auto never steps the frame rate down for it
            return true;
        }
        int BeatAt(float t) { int k = 0; for (int i = 0; i < cards.Count; i++) if (t >= t0[i]) k = i; return k; }
        // a tap: the rest of this beat is cut (its dip to black, then the next one)
        void Next() { if (beat < 0) return; float end = t0[beat] + dur[beat] - DipOut; if (T < end) T = end; }

        // the cars of the last race and (when the scene does not use it) the player's car are hidden; the rivals are
        // shown again by GameManager.Update's own level-of-detail switch only on a change, so they are hidden every frame
        void HideOthers()
        {
            var rm = g.rivalModels; var rf = g.rivalFar;
            for (int i = 0; i < rm.Count; i++) if (rm[i] != null && rm[i].gameObject.activeSelf) rm[i].gameObject.SetActive(false);
            for (int i = 0; i < rf.Count; i++) if (rf[i] != null && rf[i].gameObject.activeSelf) rf[i].gameObject.SetActive(false);
            var m = g.model;
            if (m != modelFor) Adopt(m);
            if (m.gameObject.activeSelf != useModel) m.gameObject.SetActive(useModel);
            if (useModel)
            {
                if (dmR != null && dmR.enabled != driverIn) dmR.enabled = driverIn;
                if (m.helmet != null && m.helmet.gameObject.activeSelf != (driverIn || dmR != null)) m.helmet.gameObject.SetActive(driverIn || dmR != null); // (as PreRace)
            }
        }
        // the player's car: its driver (hidden while he is on foot) and the team's livery for the film
        void Adopt(CarModel m)
        {
            if (modelFor != null && modelFor != m) GiveBackModel();
            modelFor = m; dmR = null;
            var dm = m.GetComponentInChildren<DriverModel>(true);
            if (dm != null) dmR = dm.GetComponent<SkinnedMeshRenderer>();
            m.SetLivery(team); liveryChanged = true;
        }
        void GiveBackModel()
        {
            var m = modelFor; if (m == null) return;
            if (dmR != null) dmR.enabled = true;
            if (m.helmet != null) m.helmet.gameObject.SetActive(true);
            if (!m.gameObject.activeSelf && (m == g.model)) m.gameObject.SetActive(true);
            if (liveryChanged) m.SetLivery(PlayerSuit.Current); // (the car goes back in the suit's livery: PlayerSuit)
            liveryChanged = false; dmR = null; modelFor = null;
        }
        // the player's car standing at p facing f (in its box), or rolling (spin: wheel angle, rad)
        void PoseModel(Vector3 p, Vector3 f, float spin)
        {
            var m = g.model; if (m == null) return;
            m.Apply(p.x, p.z, System.Math.Atan2(f.z, f.x), 0, spin, spin, 0, 0);
            m.SetBrake(false);
        }

        // ---------------------------------------------------------------- building a beat (under its dip to black)
        // The cast: the player = the pack driver (Anny: his own face, the bare head; Teo's old helmet in his hands); Teo,
        // twenty years ago = a Rocketbox engineer in the crew helmet (an old driver's helmet) and navy overalls; Raske /
        // Nico = a Rocketbox engineer in Tavrin colours; Lena = a woman engineer with a headset; mechanics = engineers in
        // team kit; marshals = the Rocketbox marshals. Mia is never on screen: she is ten and at home (Story.cs: the café,
        // school); her messages arrive on the player's phone.
        void BuildBeat(int b)
        {
            ClearBeat();
            beat = b; shown = Mathf.Max(shown, b + 1); measKey = -1;
            var c = cards[b]; int sc = c.scene;
            SetRain(Rain(sc));
            root = new GameObject("StoryFilm");
            useModel = false; driverIn = false;
            switch (sc)
            {
                case StoryCard.SCrash:
                case StoryCard.SAftermath:
                    carT = Car(teo, TeoHelmet, sc == StoryCard.SCrash); // (after the crash Teo stands beside it: the seat is empty)
                    if (sc == StoryCard.SCrash) { carA = Car(raskeTeam, RivalHelmet, true); debris = new Debris(root.transform, DebrisMat(), 16, 7); }
                    else { teoA = Teo(); }
                    mar1 = Marshal(311); mar2 = Marshal(733);
                    if (mar2 != null) mar2.phase = 0.45f;
                    break;
                case StoryCard.SMemory:
                    carT = Car(teo, TeoHelmet, true);
                    break;
                case StoryCard.SHelmet:
                    useModel = true;
                    drv = Player(); if (drv != null) { drv.speed = 0.8f; HelmetProp(drv); }
                    break;
                case StoryCard.SRival:
                {
                    carA = Car(raskeTeam, RivalHelmet, false); // (parked in its box, Viktor beside it)
                    riv = Rival(c.who == StoryCard.Nico);
                    m1 = Crew(501, raskeTeam); if (m1 != null) Kneel(m1);
                    m2 = Crew(502, raskeTeam); if (m2 != null) { Kneel(m2); m2.phase = 1.1f; }
                    break;
                }
                case StoryCard.SRivalLeaves:
                    carA = Car(raskeTeam, RivalHelmet, true);
                    m1 = Crew(511, raskeTeam);
                    m2 = Engineer(512, raskeTeam, false);
                    break;
                case StoryCard.SPitLane:
                    useModel = true; driverIn = true;
                    carM = Car(team, MateHelmet(team), true); // (the team-mate's car: both cars go out)
                    m1 = Crew(611, team); m2 = Crew(612, team); m3 = Crew(613, team);
                    lena = Lena();
                    break;
                case StoryCard.SBriefing:
                case StoryCard.SDebrief:
                case StoryCard.SEstablish:
                    useModel = true;
                    m1 = Crew(601, team); if (m1 != null) Kneel(m1);
                    m2 = Crew(602, team); if (m2 != null) { Kneel(m2); m2.phase = 1.3f; }
                    if (sc == StoryCard.SEstablish) { m3 = Engineer(603, team, false); if (m3 != null) m3.fold = 1f; drv = Player(); mate = Mate(); break; }
                    lena = Lena(); drv = Player(); mate = Mate();
                    break;
                case StoryCard.SMate:
                    useModel = true;
                    m1 = Crew(621, team); if (m1 != null) Kneel(m1);
                    lena = Lena(); if (lena != null) lena.fold = 1f;
                    drv = Player(); mate = Mate();
                    break;
                case StoryCard.SMia:
                    useModel = true;
                    drv = Player(); if (drv != null) PhoneProp(drv);
                    break;
                case StoryCard.SMiaCheer:
                case StoryCard.SCelebrate:
                    useModel = true;
                    drv = Player(); if (drv != null && sc == StoryCard.SMiaCheer) PhoneProp(drv);
                    lena = Lena(); mate = Mate();
                    m1 = Crew(701, team); m2 = Crew(702, team); m3 = Crew(703, team);
                    break;
            }
            if (actors.Count > 0) blobs = new People.Blobs(root.transform, actors.Count, "StoryShadows");
        }

        void ClearBeat()
        {
            for (int i = 0; i < cars.Count; i++) if (cars[i] != null) cars[i].gameObject.SetActive(false); // (back to the pool)
            cars.Clear(); carT = carA = carM = null;
            if (blobs != null) { blobs.Destroy(); blobs = null; }
            if (debris != null) { debris.Destroy(); debris = null; }
            actors.Clear(); drv = lena = riv = teoA = m1 = m2 = m3 = mar1 = mar2 = mate = null;
            if (root != null) { Object.Destroy(root); root = null; } // the rigs and props under it
        }

        // the flashback's rain: Weather set for the beat (sky, fog, the road's wetness, the camera's rain) and given back
        void SetRain(bool on)
        {
            int want = on ? 2 : savedWeather;
            if (Weather.Index == want) return;
            Weather.Index = want; Weather.PushGlobals(); Sky.SetWeather(Weather.Wetness);
        }

        // ---------------------------------------------------------------- the cast
        // a car of the film: the full car, the same model as the player's (Adi, Dec 12: the light rival copy showed holes in
        // its body and a patchy halo up close), with its own driver (DriverModel) in the livery and his own helmet, or an
        // empty seat. At most two besides the player's, built on first use and kept for the film (hidden between beats, so
        // no beat loads the car again), destroyed at its end; never the reflection probe's target (that stays the player's car)
        readonly List<CarModel> pool = new List<CarModel>(2);
        static readonly Color RivalHelmet = new Color(0.95f, 0.78f, 0.12f);
        CarModel Car(Livery l, Color helmet, bool seated)
        {
            CarModel c = null;
            for (int i = 0; i < pool.Count && c == null; i++) if (pool[i] != null && !cars.Contains(pool[i])) c = pool[i];
            if (c == null)
            {
                var envT = CarEnv.Target;
                c = CarModel.CreateFromAsset("Car/car");
                if (c == null) return null;
                var et = c.GetComponent<CarEnvTarget>(); if (et != null) Object.DestroyImmediate(et);
                CarEnv.Target = envT;
                pool.Add(c);
            }
            c.gameObject.SetActive(true);
            c.SetLivery(l);
            var dm = c.GetComponentInChildren<DriverModel>(true); // (at a beat's start only)
            if (dm != null)
            {
                dm.OwnHelmet(l, helmet);
                var smr = dm.GetComponent<SkinnedMeshRenderer>(); if (smr != null) smr.enabled = seated;
            }
            if (c.helmet != null) c.helmet.gameObject.SetActive(seated);
            c.SetBrake(false);
            cars.Add(c);
            return c;
        }
        FilmActor Person(int body, int gear, string name, float scale, bool solve)
        {
            if (!People.Ready || root == null) return null;
            var r = new People.Rig(root.transform, body, gear, name) { scale = scale };
            var a = new FilmActor(r, solve);
            actors.Add(a);
            return a;
        }
        // the player on foot: the pack driver, his own face (bare head), the team's suit
        FilmActor Player()
        {
            int body = People.DriverBody >= 0 ? People.DriverBody : People.CrewBodyOf(1, 0f, true);
            var a = Person(body, People.GBare, "StoryPlayer", 1f, true);
            if (a != null) { a.rig.DressHero(team); a.lodK = 0.5f; a.radius = 0.32f; } // (the helmet he picked: PlayerHelmet.cs)
            return a;
        }
        // the team-mate (Adi: "show my team driver in the story"): the Home page's driver model (Adi, Dec 19: every story
        // driver the proper model from the home page, not another one; it was the second pack driver, driver_02) in the
        // same team suit, his own plain helmet (a light shell, the team colour on top) so he never reads as the player
        FilmActor Mate()
        {
            int body = People.DriverBody >= 0 ? People.DriverBody : People.CrewBodyOf(2, 0f, true);
            var a = Person(body, People.GBare, "StoryMate", 1f, true);
            if (a != null) { a.rig.DressDriver(team, MateHelmet(team)); a.lodK = 0.5f; a.radius = 0.32f; a.phase = 1.9f; a.speed = 0.92f; a.noHero = !StoryFilms.CastHero; }
            return a;
        }
        static float Lum(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
        static Color MateHelmet(Livery l) => Lum(l.secondary) > 0.45f ? l.secondary : Lum(l.accent) > 0.45f ? l.accent : new Color(0.92f, 0.92f, 0.93f);
        // Teo twenty years ago: the game's race driver in the team's colours, his white helmet on, visor down
        FilmActor Teo()
        {
            if (People.DriverBody >= 0)
            {
                var d = Person(People.DriverBody, People.GHelmet, "StoryTeo", 1f, true);
                if (d != null) { d.rig.DressDriver(teo, TeoHelmet); d.lodK = 0.6f; d.radius = 0.32f; d.noHero = !StoryFilms.CastHero; } // (near: the hero mesh's lighter copy, as the team-mate and the rival)
                return d;
            }
            int body = People.CrewBodyOf(4207, 0f, true);
            var a = Person(body, People.GHelmet, "StoryTeo", People.HeightOf(4207, body), true);
            if (a != null) { a.rig.Dress(People.OCrew, teo, 4207); a.lodK = 0.6f; }
            return a;
        }
        // Raske (Nico in the junior tiers): a driver, the Home page's driver model (Adi, Dec 19: not another model; he was
        // an engineer body with a headset) in Tavrin's suit and his helmet, arms folded; the old body only without the pack
        FilmActor Rival(bool nico)
        {
            if (People.DriverBody >= 0)
            {
                var d = Person(People.DriverBody, People.GBare, "StoryRival", 1f, true);
                if (d != null) { d.rig.DressDriver(raskeTeam, RivalHelmet); d.fold = 1f; d.lodK = 0.5f; d.radius = 0.32f; d.noHero = !StoryFilms.CastHero; }
                return d;
            }
            int seed = nico ? 9113 : 9001;
            int body = People.EngineerBodyOf(seed, 0f);
            var a = Person(body, People.GBare, "StoryRival", nico ? 1.0f : People.HeightOf(seed, body), true);
            if (a != null) { a.rig.Dress(People.OEngineer, raskeTeam, seed); a.fold = 1f; a.lodK = 0.5f; }
            return a;
        }
        // a mechanic: the pit crew pack (Crew1-3, built from the driver model: team overalls, gloves, boots, a full-face crew
        // helmet in the livery; Adi: the story's pit workers in the team's theme), else the old crew body
        FilmActor Crew(int seed, Livery l)
        {
            int pit = People.CrewBody(People.OMechanic, seed);
            if (pit >= 0)
            {
                var m = Person(pit, People.GHelmet, "StoryCrew", People.HeightOf(seed, pit), false);
                if (m != null) { m.rig.DressCrew(l, seed); m.phase = (seed % 7) * 0.37f; }
                return m;
            }
            int body = People.CrewBodyOf(seed, 0.2f, true);
            var a = Person(body, People.GCap, "StoryCrew", People.HeightOf(seed, body), false);
            if (a != null) { a.rig.Dress(People.OMechanic, l, seed); a.phase = (seed % 7) * 0.37f; }
            return a;
        }
        FilmActor Engineer(int seed, Livery l, bool female, int gear = People.GHeadset)
        {
            int body = People.EngineerBodyOf(seed, female ? 1f : 0f);
            var a = Person(body, gear, "StoryEngineer", People.HeightOf(seed, body), false);
            if (a != null) { a.rig.Dress(People.OEngineer, l, seed); a.phase = (seed % 5) * 0.41f; }
            return a;
        }
        // Lena Brandt: a woman engineer with her own headset, the team's shirt. Her own body in the pack ("Lena": Eng3 with the
        // head and headset at full detail: the race LODs cut it to 1200 triangles, a lumpy nose and a shredded headset band);
        // without it (an older pack) Eng3 as before
        FilmActor Lena()
        {
            FilmActor a;
            if (People.LenaBody >= 0)
            {
                a = Person(People.LenaBody, People.GHeadset, "StoryEngineer", People.HeightOf(4242, People.LenaBody), false);
                if (a != null) { a.rig.Dress(People.OEngineer, team, 4242); a.phase = (4242 % 5) * 0.41f; }
            }
            else a = Engineer(4242, team, true);
            if (a != null) { a.lodK = 0.5f; a.radius = 0.3f; }
            return a;
        }
        FilmActor Marshal(int seed)
        {
            int body = People.MarshalBodyOf(seed);
            var a = Person(body, People.GCap, "StoryMarshal", People.HeightOf(seed, body), false);
            if (a != null) { a.rig.Dress(People.OMarshal, marshal, seed); a.phase = (seed % 3) * 0.5f; a.prop = Flag(); a.propKind = FilmActor.PropFlag; }
            return a;
        }
        static void Kneel(FilmActor a) { a.kneel = 1f; a.fixedPos = true; a.radius = 0.25f; }

        // ---------------------------------------------------------------- props
        // a small yellow flag on a pole in the right hand (marshals)
        Transform Flag()
        {
            if (flagMesh == null) flagMesh = FlagMesh();
            if (poleMat == null) poleMat = WorldBuilder.Mat(new Color(0.12f, 0.12f, 0.13f), null, 0.3f);
            if (yellowMat == null) yellowMat = WorldBuilder.Mat(new Color(1f, 0.84f, 0.05f));
            var go = new GameObject("StoryFlag"); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = flagMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { poleMat, yellowMat };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go.transform;
        }
        // pole along +z out of the fist, the cloth beside its top; every face both ways (any side may face the camera)
        static Mesh FlagMesh()
        {
            var v = new List<Vector3>(); var t0l = new List<int>(); var t1l = new List<int>();
            float r = 0.011f;
            Face(v, t0l, new Vector3(-r, -r, -0.08f), new Vector3(2f * r, 0f, 0f), new Vector3(0f, 0f, 1.0f));
            Face(v, t0l, new Vector3(-r, r, -0.08f), new Vector3(2f * r, 0f, 0f), new Vector3(0f, 0f, 1.0f));
            Face(v, t0l, new Vector3(-r, -r, -0.08f), new Vector3(0f, 2f * r, 0f), new Vector3(0f, 0f, 1.0f));
            Face(v, t0l, new Vector3(r, -r, -0.08f), new Vector3(0f, 2f * r, 0f), new Vector3(0f, 0f, 1.0f));
            Face(v, t1l, new Vector3(r, 0f, 0.48f), new Vector3(0.58f, 0f, 0f), new Vector3(0f, 0f, 0.42f));
            var m = new Mesh { name = "StoryFlag" };
            m.SetVertices(v); m.subMeshCount = 2; m.SetTriangles(t0l, 0); m.SetTriangles(t1l, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
        static void Face(List<Vector3> v, List<int> t, Vector3 o, Vector3 a, Vector3 b)
        {
            for (int side = 0; side < 2; side++)
            {
                int k = v.Count;
                v.Add(o); v.Add(o + a); v.Add(o + a + b); v.Add(o + b);
                if (side == 0) { t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3); }
                else { t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k); t.Add(k + 3); t.Add(k + 2); }
            }
        }
        // a phone: a dark slab with a lit screen (self-lit: the ShiftLed shader, vertex colours), 7 x 15 cm, screen on +z
        void PhoneProp(FilmActor a)
        {
            if (phoneMesh == null) phoneMesh = PhoneMesh();
            if (phoneMat == null) { var sh = Resources.Load<Shader>("ShiftLed"); if (sh != null && sh.isSupported) phoneMat = new Material(sh) { name = "StoryPhone" }; }
            if (phoneMat == null) return;
            var go = new GameObject("StoryPhone"); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = phoneMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = phoneMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            a.prop = go.transform; a.propKind = FilmActor.PropPhone;
            go.SetActive(false);
        }
        static Mesh PhoneMesh()
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
            const float w = 0.036f, h = 0.076f, d = 0.0045f;
            var body = new Color32(18, 18, 20, 255);
            // the slab: 6 faces
            Box(v, c, t, new Vector3(-w, -h, -d), new Vector3(w, h, d), body);
            // the screen: a little in from the edges, just over the front; light at the top, the message bubbles as bands
            float sw = w - 0.003f, sh = h - 0.004f, z = d + 0.0004f;
            Quad(v, c, t, new Vector3(-sw, -sh, z), new Vector3(sw, -sh, z), new Vector3(sw, sh, z), new Vector3(-sw, sh, z), new Color32(205, 222, 240, 255), new Color32(235, 242, 250, 255));
            float z2 = z + 0.0003f;
            Quad(v, c, t, new Vector3(-sw + 0.004f, 0.020f, z2), new Vector3(sw - 0.012f, 0.020f, z2), new Vector3(sw - 0.012f, 0.040f, z2), new Vector3(-sw + 0.004f, 0.040f, z2), new Color32(250, 250, 252, 255), new Color32(250, 250, 252, 255));
            Quad(v, c, t, new Vector3(-sw + 0.004f, -0.006f, z2), new Vector3(sw - 0.020f, -0.006f, z2), new Vector3(sw - 0.020f, 0.012f, z2), new Vector3(-sw + 0.004f, 0.012f, z2), new Color32(250, 250, 252, 255), new Color32(250, 250, 252, 255));
            Quad(v, c, t, new Vector3(-sw + 0.016f, -0.040f, z2), new Vector3(sw - 0.004f, -0.040f, z2), new Vector3(sw - 0.004f, -0.022f, z2), new Vector3(-sw + 0.016f, -0.022f, z2), new Color32(70, 140, 255, 255), new Color32(80, 150, 255, 255));
            var m = new Mesh { name = "StoryPhone" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }
        static void Quad(List<Vector3> v, List<Color32> c, List<int> t, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Color32 lo, Color32 hi)
        {
            int k = v.Count;
            v.Add(a); v.Add(b); v.Add(cc); v.Add(d); c.Add(lo); c.Add(lo); c.Add(hi); c.Add(hi);
            t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k); t.Add(k + 3); t.Add(k + 2);
        }
        static void Box(List<Vector3> v, List<Color32> c, List<int> t, Vector3 lo, Vector3 hi, Color32 col)
        {
            Quad(v, c, t, new Vector3(lo.x, lo.y, hi.z), new Vector3(hi.x, lo.y, hi.z), new Vector3(hi.x, hi.y, hi.z), new Vector3(lo.x, hi.y, hi.z), col, col); // front
            Quad(v, c, t, new Vector3(hi.x, lo.y, lo.z), new Vector3(lo.x, lo.y, lo.z), new Vector3(lo.x, hi.y, lo.z), new Vector3(hi.x, hi.y, lo.z), col, col); // back
            Quad(v, c, t, new Vector3(lo.x, lo.y, lo.z), new Vector3(lo.x, lo.y, hi.z), new Vector3(lo.x, hi.y, hi.z), new Vector3(lo.x, hi.y, lo.z), col, col); // left
            Quad(v, c, t, new Vector3(hi.x, lo.y, hi.z), new Vector3(hi.x, lo.y, lo.z), new Vector3(hi.x, hi.y, lo.z), new Vector3(hi.x, hi.y, hi.z), col, col); // right
            Quad(v, c, t, new Vector3(lo.x, hi.y, hi.z), new Vector3(hi.x, hi.y, hi.z), new Vector3(hi.x, hi.y, lo.z), new Vector3(lo.x, hi.y, lo.z), col, col); // top
            Quad(v, c, t, new Vector3(lo.x, lo.y, lo.z), new Vector3(hi.x, lo.y, lo.z), new Vector3(hi.x, lo.y, hi.z), new Vector3(lo.x, lo.y, hi.z), col, col); // bottom
        }
        // Teo's old helmet (white, the team colour on its crown) in the player's hands: the pack driver's own helmet mesh in Teo's colours
        void HelmetProp(FilmActor a)
        {
            Mesh hm = HelmetAlone();
            if (hm == null) return;
            var go = new GameObject("StoryHelmet"); go.transform.SetParent(root.transform, false);
            go.layer = LightBake.CarLayer; // lit like the people
            go.AddComponent<MeshFilter>().sharedMesh = hm;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = People.MatOf(People.DriverBody);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (helmetMpb == null) helmetMpb = new MaterialPropertyBlock();
            People.DriverPalette(helmetPal, teo, TeoHelmet);
            helmetMpb.SetVectorArray("_Pal", helmetPal); mr.SetPropertyBlock(helmetMpb);
            var body = People.bodies[People.DriverBody];
            a.helmetFrameInv = Quaternion.Inverse(Quaternion.LookRotation(body.headFwd, body.headUp));
            a.helmetCentre = hm.bounds.center;
            a.helmetHalfW = HalfWidth(hm, body.headFwd, body.headUp);
            a.prop = go.transform; a.propKind = FilmActor.PropHelmet; a.helmet = 1f;
        }
        // the helmet's half width across its sides (its head frame's right axis, from its centre), measured once per mesh
        static Mesh halfWOf; static float halfW;
        static float HalfWidth(Mesh hm, Vector3 headFwd, Vector3 headUp)
        {
            if (hm == halfWOf) return halfW;
            Vector3 r = Vector3.Cross(headUp, headFwd); if (r.sqrMagnitude < 1e-8f) return 0.13f;
            r.Normalize();
            var v = hm.vertices; Vector3 c = hm.bounds.center; float m = 0f;
            for (int i = 0; i < v.Length; i++) { float d = Mathf.Abs(Vector3.Dot(v[i] - c, r)); if (d > m) m = d; }
            halfWOf = hm; halfW = m > 0.05f && m < 0.25f ? m : 0.13f;
            return halfW;
        }
        // the pack driver's helmet alone: its own mesh row when the pack ships one (DriverHelmet), else the helmet, crown and
        // visor triangles cut once from the worn-helmet hero mesh, in the Head joint's space (the pack is helmet-on only)
        static Mesh helmetCut;
        static Mesh HelmetAlone()
        {
            if (People.DriverBody < 0) return null;
            Mesh hm = People.DriverHelmet(0);
            if (hm != null) return hm;
            var b = People.bodies[People.DriverBody];
            var src = b.mesh[0, 0];
            if (src == null || !src.isReadable) return null;
            if (helmetCut != null && helmetCut.name == "StoryHelmet" + src.GetInstanceID()) return helmetCut;
            var col = src.colors32; var v = src.vertices; var n = src.normals; var uv = src.uv; var tri = src.GetTriangles(0);
            if (col == null || col.Length != v.Length) return null;
            var map = new int[v.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1;
            var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nc = new List<Color32>(); var nt = new List<int>();
            var bind = b.bind[People.JHead];
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                bool keep = true;
                for (int k = 0; k < 3 && keep; k++) { int r = col[tri[t + k]].r; keep = r == People.RHelmet || r == People.RHelmetTop || r == People.RVisor; }
                if (!keep) continue;
                for (int k = 0; k < 3; k++)
                {
                    int i = tri[t + k];
                    if (map[i] < 0)
                    {
                        map[i] = nv.Count; nv.Add(bind.MultiplyPoint3x4(v[i]));
                        nn.Add(i < n.Length ? bind.MultiplyVector(n[i]).normalized : Vector3.up);
                        nu.Add(i < uv.Length ? uv[i] : Vector2.zero); nc.Add(col[i]);
                    }
                    nt.Add(map[i]);
                }
            }
            if (nt.Count == 0) return null;
            var m = new Mesh { name = "StoryHelmet" + src.GetInstanceID(), hideFlags = HideFlags.DontUnloadUnusedAsset };
            m.SetVertices(nv); m.SetNormals(nn); m.SetUVs(0, nu); m.SetColors(nc); m.SetTriangles(nt, 0); m.RecalculateBounds();
            if (helmetCut != null) UnityEngine.Object.Destroy(helmetCut);
            helmetCut = m;
            return m;
        }
        Material DebrisMat()
        {
            if (debrisMat == null) debrisMat = WorldBuilder.Mat(new Color(0.05f, 0.05f, 0.055f), null, 0.25f);
            return debrisMat;
        }

        // ---------------------------------------------------------------- placing and animating the cast
        static void Put(FilmActor a, Vector3 p, float yaw) { if (a == null) return; a.pos = p; a.yaw = yaw; }
        static void Look(FilmActor a, Vector3 at, float w) { if (a == null) return; a.look = at; a.lookW = w; }
        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        static Vector3 Head(FilmActor a, Vector3 fallback) => a != null ? a.pos + Vector3.up * (1.66f * a.rig.scale) : fallback;
        static Vector3 Fwd(FilmActor a) => a != null ? Quaternion.Euler(0f, a.yaw, 0f) * Vector3.forward : Vector3.forward;
        static Vector3 Right(FilmActor a) => a != null ? Quaternion.Euler(0f, a.yaw, 0f) * Vector3.right : Vector3.right;
        // a walk from a to b, starting at time t0 at v m/s: where he is, the way he faces (deg) and the walk weight (1 while he
        // walks, easing to 0 as he stops); walkDist drives the clip, so the feet stay planted (FilmActor)
        static void WalkTo(FilmActor f, Vector3 a, Vector3 b, float t, float t0, float v, float endYaw)
        {
            if (f == null) return;
            Vector3 d = b - a; d.y = 0f; float len = d.magnitude, T = len / Mathf.Max(0.1f, v);
            float k = Mathf.Clamp01((t - t0) / Mathf.Max(0.01f, T));
            // eased: the speed ramps up over the first 15% and down over the last 15% (the distance is its integral)
            const float A = 0.15f, N = 1f / (2f * A * (1f - A));
            float e = k < A ? k * k * N : k > 1f - A ? 1f - (1f - k) * (1f - k) * N : (k - 0.5f * A) / (1f - A);
            e = Mathf.Clamp01(e);
            Vector3 p = a + d * e; p.y = WorldBuilder.H(p.x, p.z);
            f.pos = p; f.walkDist = len * e;
            f.walk = len > 0.05f ? Mathf.Clamp01(Mathf.Min((t - t0) / 0.25f, (1f - k) / 0.12f)) : 0f;
            float wy = Yaw(d), turn = Ramp(k, 0.8f, 0.2f);
            f.yaw = Mathf.LerpAngle(wy, endYaw, turn);
        }
        // a weight that rises from 0 to 1 over `len` s from time `at`
        static float Ramp(float t, float at, float len) => PrSmooth((t - at) / Mathf.Max(0.01f, len));

        // everyone keeps a body's width from everyone else and out of the cars' footprints (Adi: nobody passes through
        // anybody): a standing person is pushed apart from another and out of a car's box; kneeling mechanics stay where
        // they are put (at a wheel). Two passes over <= 8 people, no allocation.
        void Space()
        {
            int n = actors.Count;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        var a = actors[i]; var b = actors[j];
                        if (a.fixedPos && b.fixedPos) continue;
                        Vector3 d = b.pos - a.pos; d.y = 0f;
                        float min = a.radius * a.rig.scale + b.radius * b.rig.scale + 0.12f, m2 = d.sqrMagnitude;
                        if (m2 >= min * min) continue;
                        float m = Mathf.Sqrt(m2); Vector3 dir = m > 1e-4f ? d / m : Right(a);
                        float push = min - m;
                        if (a.fixedPos) b.pos += dir * push;
                        else if (b.fixedPos) a.pos -= dir * push;
                        else { a.pos -= dir * (push * 0.5f); b.pos += dir * (push * 0.5f); }
                    }
                for (int i = 0; i < n; i++)
                {
                    var a = actors[i]; if (a.fixedPos) continue;
                    if (useModel && g.model != null && g.model.gameObject.activeSelf) KeepOut(a, g.model.transform);
                    for (int k = 0; k < cars.Count; k++) if (cars[k] != null) KeepOut(a, cars[k].transform);
                }
            }
            for (int i = 0; i < n; i++) { var a = actors[i]; a.pos.y = WorldBuilder.H(a.pos.x, a.pos.z); }
        }
        // out of a car's footprint (5.7 x 2.0 m around its body) plus his own radius, to the nearer side
        static void KeepOut(FilmActor a, Transform car)
        {
            Vector3 f = car.forward; f.y = 0f; if (f.sqrMagnitude < 1e-6f) return; f.Normalize();
            Vector3 s = new Vector3(f.z, 0f, -f.x), d = a.pos - car.position; d.y = 0f;
            float r = a.radius * a.rig.scale, x = Vector3.Dot(d, f), y = Vector3.Dot(d, s);
            float hx = 2.85f + r, hy = 1.0f + r;
            if (Mathf.Abs(x) >= hx || Mathf.Abs(y) >= hy) return;
            float ox = hx - Mathf.Abs(x), oy = hy - Mathf.Abs(y);
            if (oy <= ox) a.pos += s * ((y >= 0f ? 1f : -1f) * oy);
            else a.pos += f * ((x >= 0f ? 1f : -1f) * ox);
        }

        // every person: spaced, posed (FilmActor), contact shadow
        void Animate(float lt)
        {
            if (actors.Count == 0) return;
            Space();
            if (blobs != null) blobs.Begin();
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                a.Tick(lt, camPos);
                if (blobs != null) blobs.Set(i, a.pos, a.rig.tr.forward, 0.38f * a.rig.scale, 0.8f, a.shadow);
            }
            if (blobs != null) blobs.Flush();
        }

        // ---------------------------------------------------------------- camera
        void Cam(Vector3 pos, Vector3 subject, float fov, float nx, float ny, Quaternion shake, float near = 0.25f)
        {
            var c = g.cam;
            if (StoryFilms.ShotOrbitWho >= 0)
            {
                var oa = StoryFilms.ShotOrbitWho == 0 ? drv : StoryFilms.ShotOrbitWho == 1 ? mate : StoryFilms.ShotOrbitWho == 2 ? riv : teoA;
                if (oa != null)
                {
                    Vector3 o = oa.pos + Vector3.up * (1.0f * oa.rig.scale);
                    pos = o + Quaternion.Euler(0f, StoryFilms.ShotOrbitYaw, 0f) * Fwd(oa) * StoryFilms.ShotOrbitDist;
                    subject = o; fov = 34f; nx = ny = 0f; shake = Quaternion.identity; near = 0.1f;
                    camPos = pos; c.transform.SetPositionAndRotation(pos, Aim(pos, subject, fov, nx, ny)); c.fieldOfView = fov; c.nearClipPlane = near;
                    return;
                }
            }
            fov = Fit(fov);
            // never inside a person: out of each one's body (a 0.42 m column) along the ground
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i]; float r = 0.42f * a.rig.scale;
                if (pos.y > a.pos.y + 1.95f * a.rig.scale) continue;
                Vector3 d = pos - a.pos; d.y = 0f; float m = d.magnitude;
                if (m < r) pos += (m > 1e-4f ? d / m : -Fwd(a)) * (r - m);
            }
            camPos = pos;
            c.transform.SetPositionAndRotation(pos, Aim(pos, subject, fov, nx, ny) * shake);
            c.fieldOfView = fov; c.nearClipPlane = near;
        }
        // look at subject so that it sits at (nx, ny) on the screen (-1..1, + = right / up), as PreRace
        Quaternion Aim(Vector3 pos, Vector3 subject, float fov, float nx, float ny)
        {
            Vector3 d = subject - pos; if (d.sqrMagnitude < 1e-6f) d = Vector3.forward;
            float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), th = tv * Mathf.Max(0.5f, g.cam.aspect);
            float yaw = Mathf.Atan(th * -nx) * Mathf.Rad2Deg, pitchUp = Mathf.Atan(tv * -ny) * Mathf.Rad2Deg;
            return Quaternion.LookRotation(d, Vector3.up) * Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitchUp, Vector3.right);
        }
        // a field of view framed for 16:9 keeps its side-to-side view on wider phones (as PreRace / the chase camera)
        float Fit(float fov)
        {
            float a = Mathf.Max(0.5f, g.cam.aspect);
            return a > 16f / 9f ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (16f / 9f) / a) : fov;
        }
        // a long lens that keeps a subject `half` m tall-ish in frame at any distance
        static float Lens(float dist, float half, float lo, float hi) => Mathf.Clamp(2f * Mathf.Atan(half / Mathf.Max(1f, dist)) * Mathf.Rad2Deg, lo, hi);
        Quaternion Hand(float amp, float hz, float seed, float t) => PrShake(amp, hz, seed, t);

        // ---------------------------------------------------------------- the scenes
        // The shots follow film grammar: an establishing wide, then closer coverage (over the shoulder, a close-up), cut on
        // the beat's clock; eye-level or a little low, long lenses for faces (24-34 deg), slow pushes and a light handheld
        // drift; the cameras stand on the open pit lane side or at the garage mouth (never in the racks or the walls).

        // the crash: scene time runs at 1x, then 0.3x through the contact, then 1x again
        static float CrashTau(float lt) => lt < 2.4f ? 1.2f + lt : lt < 6.4f ? 3.6f + (lt - 2.4f) * 0.3f : 4.8f + (lt - 6.4f);
        public const float CrashContactLt = 2.4f + (TC - 3.6f) / 0.3f; // (3.73 s into the beat)

        void Crash(float lt)
        {
            float tau = CrashTau(lt);
            PoseCrashCar(carT, false, tau); PoseCrashCar(carA, true, tau);
            Marshals(tau);
            Vector3 pT = carT != null ? carT.transform.position : Lane(sStart + S(tau), 0f);
            Vector3 pAr = carA != null ? carA.transform.position : pT;
            Vector3 mid = (pT + pAr) * 0.5f + Vector3.up * 0.55f;
            if (debris != null)
            {
                if (!debris.Armed && tau >= TC)
                {
                    TrackAt(sStart + S(TC), out Vector3 tg, out _, out _);
                    CrashAt(false, TC, out double sc, out float Lc, out _); CrashAt(true, TC, out double sa, out float La, out _);
                    Vector3 at = (Lane(sc, Lc) + Lane(sa, La)) * 0.5f + Vector3.up * 0.35f;
                    debris.Arm(at, tg * (VMin * 0.85f), Outside(sc), WorldBuilder.H(at.x, at.z));
                }
                debris.Pose(tau - TC);
            }
            if (lt < 2.4f)
            {
                // the entry, long lens from the outside at the apex, back up the road at the two cars coming side by side
                Vector3 p = Lane(cS + 5.0, cHw + 2.6f) + Vector3.up * 1.25f;
                float dist = Vector3.Distance(p, mid);
                Cam(p, mid, Lens(dist, 6f, 5f, 40f), 0f, -0.05f, Hand(0.12f, 0.6f, 3.1f, lt), 1f);
            }
            else if (lt < 6.4f)
            {
                // slow motion: a low camera tracking alongside on the inside of the bend, both cars whole in frame, the contact
                TrackAt(sStart + S(tau), out Vector3 tg, out _, out _);
                Vector3 inside = -Outside(sStart + S(tau));
                Vector3 p = PrAbove(mid + inside * (8.6f + cHw * 0.1f) + tg * 3.6f + Vector3.up * 0.45f, 0.9f);
                float jolt = tau > TC ? 1.4f * Mathf.Exp(-(tau - TC) * 8f) : 0f;
                Vector3 subj = Vector3.Lerp(mid, pT + Vector3.up * 0.45f, 0.35f);
                Cam(p, subj, 39f, 0.05f, -0.08f, Hand(0.14f + jolt, 2.0f, 7.7f, lt), 0.4f);
            }
            else
            {
                // from the inside of the track, up the road and a little high: the car in the barrier, the marshals over
                // the wall, the other car driving away (the camera stays on the track side: never through the catch fence)
                double sStop = sStart + S(TC) + VMin * KSlide;
                float e = PrSmooth((lt - 6.4f) / 6f);
                Vector3 p = PrAbove(Lane(sStop - 15.0, -(cHw - 1.2f)) + Vector3.up * 3.0f, 2.5f);
                Cam(p, pT + Vector3.up * 0.5f, Mathf.Lerp(34f, 25f, e), 0.12f, 0f, Hand(0.15f, 0.4f, 11.3f, lt), 1f);
            }
        }
        // the marshals behind the outside wall past the stopping point: flags up once the car is off
        void Marshals(float tau)
        {
            if (mar1 == null && mar2 == null) return;
            double sStop = sStart + S(TC) + VMin * KSlide;
            Vector3 o = Outside(sStop);
            float wave = PrSmooth((tau - TC - 1.0f) / 0.6f);
            Vector3 a = Lane(sStop + 15.0, wallB + 2.6f), b = Lane(sStop - 9.0, wallB + 2.4f);
            Put(mar1, a, Yaw(-o) - 20f); Put(mar2, b, Yaw(-o) + 15f);
            if (mar1 != null) mar1.flag = wave;
            if (mar2 != null) mar2.flag = wave;
            Vector3 car = carT != null ? carT.transform.position : a;
            Look(mar1, car, 0.6f); Look(mar2, car, 0.6f);
        }

        void Aftermath(float lt, float u)
        {
            const float tau = TC + 8f; // stopped
            PoseCrashCar(carT, false, tau);
            Marshals(tau);
            if (mar1 != null) mar1.flag = 1f;
            if (mar2 != null) mar2.flag = 1f;
            double sStop = sStart + S(TC) + VMin * KSlide;
            Vector3 car = carT != null ? carT.transform.position : Lane(sStop, wallL);
            TrackAt(sStop, out Vector3 tg, out _, out _);
            Vector3 o = Outside(sStop);
            Vector3 tp = car - o * 2.3f + tg * 1.6f; tp.y = WorldBuilder.H(tp.x, tp.z);
            Put(teoA, tp, Yaw(car - tp) - 10f);
            // head down at his car; then he looks up the road, after the car that put him there
            float away = Ramp(u, 0.5f, 0.12f);
            Vector3 down = car + Vector3.up * 0.2f, after = Lane(sStop + 80.0, 0f) + Vector3.up * 1.2f;
            Look(teoA, Vector3.Lerp(down, after, away), 0.85f);
            Vector3 head = Head(teoA, car + Vector3.up * 1.6f);
            if (u < 0.55f)
            {
                // on the road, low and long: Teo and his car against the wall in the rain
                float e = PrSmooth(u / 0.55f);
                Vector3 p = PrAbove(car - o * (8.5f - 1.0f * e) - tg * 4.5f + Vector3.up * 1.25f, 1.0f);
                Cam(p, Vector3.Lerp(head - Vector3.up * 0.3f, car + Vector3.up * 0.4f, 0.35f), 34f, -0.18f, 0.05f, Hand(0.16f, 0.4f, 5.3f, lt), 0.5f);
            }
            else
            {
                // the camera cranes up and away: a small figure by a broken car, the corner, the rain
                float e = PrSmooth((u - 0.55f) / 0.45f);
                Vector3 p0 = car - o * 7f + tg * 6f + Vector3.up * 2.2f, p1 = car - o * 24f + tg * 18f + Vector3.up * 16f;
                Vector3 p = PrAbove(Vector3.Lerp(p0, p1, e), 1.2f);
                Cam(p, Vector3.Lerp(head, car + Vector3.up * 0.5f, 0.4f + 0.3f * e), Mathf.Lerp(34f, 44f, e), 0f, 0f, Hand(0.18f, 0.35f, 5.9f, lt), 0.5f);
            }
        }

        void Memory(float lt)
        {
            float tau = 1.2f + lt * 0.85f;
            MemoryAt(tau, out double s, out float L);
            MemoryAt(tau + 0.04f, out double s2, out float L2);
            Vector3 p = Lane(s, L);
            TrackAt(s, out Vector3 tg, out _, out _);
            PoseCar(carT, p, Lane(s2, L2), tg, 0f, s, tau > 2.2f && tau < 3.6f);
            Vector3 subj = p + Vector3.up * 0.55f;
            if (lt < 2.8f)
            {
                Vector3 cp = Lane(cS + 5.0, cHw + 2.6f) + Vector3.up * 1.25f;
                Cam(cp, subj, Lens(Vector3.Distance(cp, subj), 5f, 5f, 40f), 0f, -0.05f, Hand(0.12f, 0.6f, 2.3f, lt), 1f);
            }
            else if (lt < 5.4f && carT != null)
            {
                // onboard, over his shoulder from the roll hoop: his helmet, the nose, the corner coming
                var ct = carT.transform; Vector3 f = Flat(ct.forward, tg);
                Vector3 cp = ct.position + Vector3.up * 1.22f - f * 0.95f;
                Cam(cp, ct.position + f * 22f + Vector3.up * 0.2f, 58f, 0f, 0f, Hand(0.25f, 3.5f, 4.7f, lt), 0.08f);
            }
            else
            {
                Vector3 cp = Lane(cS + 2.0, -(cHw + 1.6f)) + Vector3.up * 0.65f;
                Cam(cp, subj, Lens(Vector3.Distance(cp, subj), 3.5f, 16f, 55f), 0f, -0.08f, Hand(0.15f, 1.5f, 9.1f, lt), 0.4f);
            }
        }

        // the player's car in its box, nose along the lane
        Vector3 BoxCar() { Vector3 p = P(0f, 0f); PoseModel(p, pA, 0f); return p; }
        // the mechanics kneeling at the garage-side wheels of the player's car (a front and a rear one)
        void Mechanics()
        {
            Put(m1, P(1.75f, 1.32f), Yaw(-pG));
            Put(m2, P(-1.85f, 1.32f), Yaw(-pG));
        }

        // LAST WINTER. Alone in the garage with Teo's old helmet in his hands: wide, then the helmet, then his face
        void Helmet(float lt, float u)
        {
            BoxCar();
            Vector3 at = P(PX(0.5f), PZ(2.3f));
            Put(drv, at, Yaw(-pG) + 18f);
            Vector3 fw = Fwd(drv), rt = Right(drv), head = Head(drv, at + Vector3.up * 1.66f);
            // he looks at the helmet; at the end he lifts his head and looks out to the lane
            float up = Ramp(u, 0.82f, 0.14f);
            Look(drv, at + fw * 6f + Vector3.up * 1.6f, up);
            Vector3 hc = at + fw * 0.38f + Vector3.up * 1.0f; // (the helmet, about)
            if (u < 0.4f)
            {
                // from the lane over the car's flank: him, the helmet, the empty garage behind
                float e = PrSmooth(u / 0.4f);
                Vector3 p = P(-0.8f + 0.4f * e, -3.5f + 0.3f * e, 1.85f);
                Cam(p, head - Vector3.up * 0.45f, 27f, -0.2f, 0.1f, Hand(0.14f, 0.45f, 4.4f, lt));
            }
            else if (u < 0.72f)
            {
                // over his right shoulder (wide of it, so the line of sight clears it), down onto the helmet in his hands
                float e = PrSmooth((u - 0.4f) / 0.32f);
                if (drv != null && drv.prop != null && drv.prop.gameObject.activeSelf) hc = drv.prop.position + drv.prop.rotation * drv.helmetCentre;
                Vector3 p = head + rt * 0.86f - fw * (0.5f - 0.08f * e) + Vector3.up * 0.42f;
                Cam(p, hc, 34f - 3f * e, 0.1f, 0f, Hand(0.12f, 0.5f, 6.6f, lt), 0.1f);
            }
            else
            {
                // his face, a little below his eyes, from the front right (wide of the helmet in his hands, so it sits low
                // in the frame, not across it): he looks up
                float e = PrSmooth((u - 0.72f) / 0.28f);
                Vector3 p = head + fw * (1.6f - 0.15f * e) + rt * 0.85f - Vector3.up * 0.05f;
                Cam(p, head - Vector3.up * 0.1f, 25f, 0.18f, 0.08f, Hand(0.12f, 0.5f, 7.1f, lt), 0.15f);
            }
        }

        // the rival at his team's box: wide over the car, then low on him; he looks into the lens
        void RivalGarage(float lt, float u)
        {
            Vector3 car = R(0f, 0f);
            PoseCar(carA, car, car + rA, rA, 0f, 0.0, false);
            Vector3 at = R(-3.8f, RZ(1.7f));
            Put(riv, at, Yaw(-rG) + 12f);
            Put(m1, R(1.75f, -1.32f), Yaw(rG));
            Put(m2, R(1.75f, 1.32f), Yaw(-rG));
            Vector3 head = Head(riv, at + Vector3.up * 1.66f);
            Vector3 fw = Fwd(riv), rt = Right(riv);
            if (u < 0.42f)
            {
                float e = PrSmooth(u / 0.42f);
                Vector3 p = R(1.8f - 1.4f * e, -7.6f, 2.1f);
                Cam(p, R(-1.8f, 0.7f, 0.9f), 40f, 0f, 0.02f, Hand(0.12f, 0.4f, 8.8f, lt));
                Look(riv, car + Vector3.up * 0.6f, 0.6f);
            }
            else
            {
                // low, a little to his left: a slow push-in; he turns from his car to the lens
                float e = PrSmooth((u - 0.42f) / 0.58f);
                Vector3 p = at + fw * (2.7f - 0.6f * e) - rt * 0.45f + Vector3.up * 1.05f;
                Cam(p, head - Vector3.up * 0.12f, Mathf.Lerp(30f, 25f, e), -0.12f, 0.1f, Hand(0.1f, 0.4f, 9.4f, lt));
                Look(riv, Vector3.Lerp(car + Vector3.up * 0.6f, camPos, Ramp(u, 0.58f, 0.12f)), 0.8f);
            }
        }

        // a car pulling out of a box and away down the lane: x along it (m), z (out to the fast lane at -3.2 m)
        static void PullOut(float lt, float start, float acc, float vmax, out float x, out float z, out float x2, out float z2)
        {
            float mv = Mathf.Max(0f, lt - start), ta = vmax / acc;
            x = mv < ta ? 0.5f * acc * mv * mv : 0.5f * acc * ta * ta + vmax * (mv - ta);
            z = -3.2f * PrSmooth(x / 9f);
            x2 = x + 0.6f; z2 = -3.2f * PrSmooth(x2 / 9f);
        }

        void RivalLeaves(float lt, float u)
        {
            PullOut(lt, 0.8f, 5f, 16f, out float x, out float z, out float x2, out float z2);
            Vector3 p = R(x, z), ahead = R(x2, z2);
            PoseCar(carA, p, ahead, rA, 0f, x, false);
            Put(m1, R(0.5f, RZ(1.6f)), Yaw(-rG));
            Put(m2, R(-1.6f, RZ(1.9f)), Yaw(-rG) + 20f);
            if (m2 != null) m2.fold = 1f;
            Look(m1, p + Vector3.up * 0.6f, 0.7f); Look(m2, p + Vector3.up * 0.6f, 0.7f);
            // low in the fast lane ahead: it comes at us, passes, and the lens follows it away
            Vector3 cp = R(24f, -4.7f, 0.75f), subj = p + Vector3.up * 0.5f;
            Cam(cp, subj, Lens(Vector3.Distance(cp, subj), 3.8f, 10f, 46f), 0f, -0.05f, Hand(0.12f, 0.6f, 12.4f, lt));
        }

        // the prologue's last beat: the player's car leaves its box for the first time; the crew watch it go
        void PitLane(float lt, float u)
        {
            PullOut(lt, 1.4f, 2f, 12f, out float x, out float z, out float x2, out float z2);
            Vector3 car = P(x, z);
            PoseModel(car, Flat(P(x2, z2) - car, pA), x / 0.33f);
            // the team-mate's car already rolling in the fast lane: it passes the box just as the player's car starts to
            // move, and leads him down the lane at the same speed (Adi: both of us, together)
            if (carM != null) { float xm = -12f + 10.5f * lt; Vector3 pm = P(xm, -3.2f); PoseCar(carM, pm, pm + pA, pA, 0f, xm, false); }
            float cz = PZ(Mathf.Min(2.3f, pGd - 1.0f));
            // the crew in a loose line across the garage mouth (inside the box's width), Lena among them
            Put(m1, P(PX(-0.5f), cz), Yaw(-pG) - 8f); Put(m2, P(PX(0.55f), PZ(cz + 0.25f)), Yaw(-pG));
            Put(lena, P(PX(1.6f), PZ(cz + 0.3f)), Yaw(-pG) - 6f); Put(m3, P(PX(2.65f), cz), Yaw(-pG) + 6f);
            Vector3 carUp = car + Vector3.up * 0.6f;
            Look(m1, carUp, 0.75f); Look(m2, carUp, 0.75f); Look(m3, carUp, 0.75f); Look(lena, carUp, 0.7f);
            if (m2 != null) m2.clap = Ramp(lt, 1.6f, 0.4f) * (1f - Ramp(lt, 4.5f, 0.5f));
            if (lt < 3.6f)
            {
                // from inside the garage behind the crew: their backs, the car in the box going
                Vector3 p = P(1.0f, cz + 2.4f, 1.75f);
                Cam(p, P(Mathf.Min(x, 6f) + 0.8f, Mathf.Min(0f, z) * 0.6f, 0.75f), 46f, 0f, 0.0f, Hand(0.16f, 0.5f, 13.9f, lt));
            }
            else if (lt < 7.2f)
            {
                // low beside it from the garage side, tracking at walking pace: the whole car, the pit wall beyond
                Vector3 p = PrAbove(car + pG * 4.5f - pA * 0.8f + Vector3.up * 0.6f, 0.45f);
                Cam(p, car + pA * 0.6f + Vector3.up * 0.5f, 36f, 0f, -0.05f, Hand(0.12f, 1.4f, 14.3f, lt), 0.2f);
            }
            else
            {
                // from behind, over the fast lane: it follows its team-mate's car towards the exit (high enough for both)
                PullOut(7.2f, 1.4f, 2f, 12f, out float xc, out _, out _, out _);
                Vector3 p = P(xc - 12f, -4.0f, carM != null ? 1.9f : 0.7f), subj = car + Vector3.up * 0.5f + pA * (carM != null ? 6f : 0f);
                Cam(p, subj, Lens(Vector3.Distance(p, subj), 2.6f, 12f, 40f), 0f, -0.05f, Hand(0.12f, 0.6f, 14.7f, lt));
            }
        }

        // The team-mate (Adi: "show my team driver ... both of us work on winning the championship"): the player stands at his
        // car; his team-mate walks out of the garage to him, they shake hands (the team-mate's other hand on his shoulder),
        // then both look at the car while the team-mate talks. Lena watches from the garage mouth, arms folded; a mechanic works
        // at a rear wheel. Shots: wide from the lane over the car's tail (the walk), the handshake from the side at chest
        // height (both helmets in frame), then the two of them past the car's nose.
        void MateScene(float lt, float u)
        {
            Vector3 car = BoxCar();
            // face to face, closer than people stand to talk (a handshake): their personal space made smaller for it
            Vector3 dp = P(PX(0.3f), PZ(1.75f)), mp = P(PX(0.3f), PZ(2.47f));
            if (drv != null) drv.radius = 0.27f;
            if (mate != null) mate.radius = 0.27f;
            Vector3 lp = P(PX(-2.4f), PZ(2.7f));
            Put(lena, lp, Yaw(PrFlat(dp - lp) - pG * 0.3f));
            // he stands along his car looking at its nose, then turns (a quarter turn) to his team-mate as he comes
            float turn = Ramp(lt, 1.5f, 1.0f);
            Put(drv, dp, Mathf.LerpAngle(Yaw(pA), Yaw(mp - dp), turn));
            // the team-mate walks out of the garage (from 2.6 m inside its front) to him, at an easy walking pace
            Vector3 from = P(PX(-0.5f), pGd + 2.1f);
            WalkTo(mate, from, mp, lt, 0.2f, 1.25f, Yaw(dp - mp));
            // the side the right hands meet on (the team-mate's right): the handshake is filmed from there, the mechanic
            // works at the wheel on the other side
            Vector3 handSide = Right(mate); handSide = Vector3.Dot(handSide, pA) >= 0f ? pA : -pA;
            Put(m1, P(Vector3.Dot(handSide, pA) >= 0f ? -1.85f : 1.75f, 1.32f), Yaw(-pG));
            Vector3 dh = Head(drv, dp + Vector3.up * 1.66f), mh = Head(mate, mp + Vector3.up * 1.66f);
            Vector3 cockpit = car + Vector3.up * 0.75f, nose = car + pA * 2.0f + Vector3.up * 0.45f;
            // the handshake: both right hands come up together, three pumps, then the team-mate's other hand on his shoulder
            float sh = Ramp(lt, 3.0f, 0.45f) * (1f - Ramp(lt, 5.0f, 0.45f));
            Vector3 meet = (dp + mp) * 0.5f + Vector3.up * 1.0f;
            if (drv != null) { drv.shake = sh; drv.shakeAt = meet; }
            // (a warm one: his left hand comes over the clasped hands; a hand on the shoulder face to face is past arm's reach)
            float pat = Ramp(lt, 3.45f, 0.4f) * (1f - Ramp(lt, 4.75f, 0.4f));
            if (mate != null) { mate.shake = sh; mate.shakeAt = meet; mate.pat = pat; mate.patAt = meet + Vector3.up * 0.088f; mate.patHand = -1; }
            // after it: both look at the car, the team-mate talks, the player nods
            float atCar = Ramp(lt, 5.4f, 0.6f);
            Look(drv, Vector3.Lerp(Vector3.Lerp(nose, mh, Ramp(lt, 1.3f, 0.6f)), cockpit, atCar * 0.8f), 0.85f);
            Look(mate, Vector3.Lerp(dh, cockpit, atCar * 0.6f), 0.85f);
            Look(lena, Vector3.Lerp(dh, mh, 0.5f), 0.7f);
            if (mate != null) mate.talk = 0.6f * Ramp(lt, 5.6f, 0.4f);
            if (drv != null) drv.nod = Ramp(lt, 6.4f, 0.3f) * (1f - Ramp(lt, 7.3f, 0.3f));
            Vector3 mid = (dh + mh) * 0.5f;
            if (lt < 3.0f)
            {
                // wide from the lane over the car's tail: the garage, Lena, the team-mate walking out to him
                float e = PrSmooth(lt / 3.0f);
                Vector3 p = P(-4.6f + 0.5f * e, -2.9f + 0.3f * e, 1.6f);
                Cam(p, Vector3.Lerp(P(0f, 2.6f, 1.2f), mid - Vector3.up * 0.35f, e), 34f - 3f * e, 0f, 0.04f, Hand(0.14f, 0.45f, 24.1f, lt));
            }
            else if (lt < 5.6f)
            {
                // the handshake from the side, at chest height: the hands in the middle, both helmets in the frame
                float e = PrSmooth((lt - 3.0f) / 2.6f);
                Vector3 p = meet + handSide * (2.45f - 0.2f * e) + Vector3.up * 0.3f;
                Cam(p, meet + Vector3.up * 0.2f, 44f, 0f, 0.18f, Hand(0.1f, 0.5f, 24.7f, lt), 0.12f);
            }
            else
            {
                // past the car's nose: the two of them, the team-mate's hand on his shoulder, the car in the foreground
                float e = PrSmooth((lt - 5.6f) / Mathf.Max(1f, u > 0f ? lt / u - 5.6f : 4f));
                Vector3 p = P(4.5f - 0.4f * e, -2.3f + 0.2f * e, 1.45f);
                Cam(p, mid - Vector3.up * 0.3f, 31f - 2f * e, 0f, 0.05f, Hand(0.12f, 0.45f, 25.3f, lt));
            }
        }

        // two people talking between the car and the garage, inside the box (clear of its pillars): Lena (lp) and the
        // player (dp), facing each other, a little over a metre apart
        void Pair(out Vector3 lp, out Vector3 dp)
        {
            lp = P(PX(-0.15f), PZ(2.6f)); dp = P(PX(0.95f), PZ(2.05f));
            Put(lena, lp, Yaw(dp - lp)); Put(drv, dp, Yaw(lp - dp));
        }

        // Lena briefs both drivers (Adi: the team-mate in the story): the two of them side by side facing her, the player
        // nearer the car. Lena talks with her hands, the drivers listen and nod, the team-mate glances at the player.
        // Shots: the three of them from past the car's nose; between the two drivers' helmets onto Lena (the helmets small
        // at the frame's edges: the old over-the-shoulder had his helmet fill a third of the frame); the two of them from
        // beside her (she stays out of the frame: no head blurred at its edge)
        void Trio(out Vector3 lp, out Vector3 dp, out Vector3 mp)
        {
            dp = P(PX(0.85f), PZ(1.9f)); mp = P(PX(0.85f), PZ(2.9f)); lp = P(PX(-0.55f), PZ(2.4f));
            Put(lena, lp, Yaw((dp + mp) * 0.5f - lp)); Put(drv, dp, Yaw(lp - dp)); Put(mate, mp, Yaw(lp - mp));
        }
        void Briefing(float lt, float u)
        {
            BoxCar();
            Mechanics();
            if (mate == null) { Briefing2(lt, u); return; }
            Trio(out Vector3 lp, out Vector3 dp, out Vector3 mp);
            Vector3 lh = Head(lena, lp + Vector3.up * 1.62f), dh = Head(drv, dp + Vector3.up * 1.66f), mh = Head(mate, mp + Vector3.up * 1.66f);
            // Lena talks to one and then the other; the team-mate looks over to the player once, near the end
            float side = Ramp(lt, 2.2f, 0.6f) * (1f - Ramp(lt, 5.4f, 0.6f));
            Look(lena, Vector3.Lerp(Vector3.Lerp(dh, mh, 0.5f), mh, side), 0.85f);
            Look(drv, lh, 0.85f);
            float glance = Ramp(u, 0.78f, 0.06f) * (1f - Ramp(u, 0.92f, 0.05f));
            Look(mate, Vector3.Lerp(lh, dh, glance), 0.85f);
            if (lena != null) lena.talk = 1f;
            if (drv != null) drv.nod = u > 0.66f ? Ramp(u, 0.70f, 0.05f) * (1f - Ramp(u, 0.82f, 0.05f)) : 0f;
            if (mate != null) mate.nod = Ramp(u, 0.42f, 0.05f) * (1f - Ramp(u, 0.52f, 0.05f));
            Vector3 mid2 = (dh + mh) * 0.5f, toL = PrFlat(lh - mid2);
            if (u < 0.34f)
            {
                // the three of them from the lane, diagonally past the car's nose (the two drivers apart, not one behind the
                // other), the car low in the frame, a slow push
                float e = PrSmooth(u / 0.34f);
                Vector3 mid = (lh + dh + mh) * (1f / 3f);
                Vector3 p = mid - pG * (4.3f - 0.4f * e) + pA * (3.4f - 0.3f * e); p.y = mid.y + 0.05f;
                Cam(p, mid - Vector3.up * 0.3f, 32f, 0f, 0.04f, Hand(0.14f, 0.5f, 15.5f, lt));
            }
            else if (u < 0.67f)
            {
                // from behind the two drivers, between their helmets and over them: Lena talking to both
                float e = PrSmooth((u - 0.34f) / 0.33f);
                Vector3 p = mid2 - toL * (1.6f - 0.15f * e) + Vector3.up * 0.3f;
                Cam(p, lh - Vector3.up * 0.12f, 29f, 0f, 0.12f, Hand(0.12f, 0.5f, 16.1f, lt), 0.12f);
            }
            else
            {
                // the two drivers from beside Lena (her lane-side shoulder just out of the frame), a slow push
                float e = PrSmooth((u - 0.67f) / 0.33f);
                Vector3 p = lh + toL * (0.35f + 0.1f * e) - pG * 0.75f - Vector3.up * 0.05f + pA * 0.15f;
                Cam(p, mid2 - Vector3.up * 0.18f, 31f - 2f * e, 0f, 0.08f, Hand(0.12f, 0.5f, 16.7f, lt), 0.12f);
            }
        }
        // Lena and the player alone (no second driver: no pack): as before
        void Briefing2(float lt, float u)
        {
            Pair(out Vector3 lp, out Vector3 dp);
            Vector3 lh = Head(lena, lp + Vector3.up * 1.62f), dh = Head(drv, dp + Vector3.up * 1.66f);
            Look(lena, dh, 0.85f); Look(drv, lh, 0.85f);
            if (lena != null) lena.talk = 1f;
            if (drv != null) drv.nod = u > 0.66f ? Ramp(u, 0.74f, 0.05f) * (1f - Ramp(u, 0.86f, 0.05f)) : 0f;
            Vector3 toL = PrFlat(lp - dp);
            if (u < 0.34f)
            {
                float e = PrSmooth(u / 0.34f);
                Vector3 mid = (lh + dh) * 0.5f;
                Vector3 p = mid + pA * (3.7f - 0.5f * e) - pG * 2.7f; p.y = mid.y - 0.12f;
                Cam(p, mid - Vector3.up * 0.2f, 31f, 0f, 0.06f, Hand(0.14f, 0.5f, 15.5f, lt));
            }
            else if (u < 0.67f)
            {
                Vector3 p = dh - toL * 1.3f - pG * 0.75f + Vector3.up * 0.1f;
                Cam(p, lh - Vector3.up * 0.04f, 28f, 0.25f, 0.06f, Hand(0.14f, 0.6f, 16.1f, lt), 0.12f);
            }
            else
            {
                Vector3 p = lh + toL * 0.4f - pG * 0.8f + Vector3.up * 0.02f;
                Cam(p, dh - Vector3.up * 0.04f, 30f, 0f, 0.06f, Hand(0.14f, 0.6f, 16.7f, lt), 0.12f);
            }
        }

        // a bad day: Lena, arms folded, and the player, head down; wide from the lane over the car, then close on him
        void Debrief(float lt, float u)
        {
            BoxCar();
            Mechanics();
            Pair(out Vector3 lp, out Vector3 dp);
            Vector3 lh = Head(lena, lp + Vector3.up * 1.62f), dh = Head(drv, dp + Vector3.up * 1.66f);
            if (lena != null) lena.fold = 1f;
            Look(lena, dh, 0.8f);
            Look(drv, Vector3.Lerp(dp, lp, 0.4f) + Vector3.up * 0.15f, 0.9f); // head down
            // the team-mate beside him (on the car's nose side, a step back), a hand on his shoulder: we go again together
            if (mate != null)
            {
                // (close beside him, half turned to him: a hand reaches his shoulder with the elbow bent, not a stiff arm)
                Vector3 mp = P(PX(1.45f), PZ(2.3f));
                Put(mate, mp, Yaw(PrFlat(lp - mp) + PrFlat(dp - mp)));
                mate.radius = 0.25f; if (drv != null) drv.radius = 0.25f;
                mate.pat = Ramp(lt, 1.4f, 0.7f); mate.patOn = drv;
                Look(mate, dh - Vector3.up * 0.1f, 0.8f);
            }
            Vector3 mid = (lh + dh) * 0.5f;
            if (u < 0.5f)
            {
                // wide from past the nose: the two of them, the car, the silent garage
                float e = PrSmooth(u / 0.5f);
                Vector3 p = mid + pA * (4.8f - 0.6f * e) - pG * (3.4f - 0.4f * e); p.y = mid.y - 0.05f;
                Cam(p, mid - Vector3.up * 0.35f, Mathf.Lerp(33f, 29f, e), 0.1f, 0.08f, Hand(0.14f, 0.4f, 17.3f, lt));
            }
            else
            {
                // close on his face, from the front and the lane side of it (Lena is in front of him), below his eyes:
                // he looks down
                float e = PrSmooth((u - 0.5f) / 0.5f);
                Vector3 fw = Fwd(drv), rt = Right(drv);
                Vector3 side = Vector3.Dot(rt, pG) < 0f ? rt : -rt; // (his side towards the lane)
                Vector3 p = dh + fw * (1.25f - 0.15f * e) + side * 0.85f - Vector3.up * 0.28f;
                Cam(p, dh - Vector3.up * 0.06f, 26f, 0f, 0.06f, Hand(0.12f, 0.4f, 17.9f, lt), 0.15f);
                Look(drv, dh + fw * 2f - Vector3.up * 1.2f + side * 0.2f, 0.9f);
            }
        }

        // a message from Mia: alone by his car he reads his phone; then over his shoulder on the screen; then he looks up
        void Message(float lt, float u)
        {
            BoxCar();
            Vector3 at = P(PX(-0.9f), PZ(2.2f));
            Put(drv, at, Yaw(-pG) - 15f);
            Vector3 fw = Fwd(drv), rt = Right(drv), head = Head(drv, at + Vector3.up * 1.66f);
            if (drv != null) { drv.phone = 1f - 0.55f * Ramp(u, 0.8f, 0.12f); }
            Look(drv, at + fw * 5f + Vector3.up * 1.7f, Ramp(u, 0.8f, 0.12f));
            if (u < 0.36f)
            {
                // past the car's tail, three-quarters on him: alone by his car, the phone lights his face
                float e = PrSmooth(u / 0.36f);
                Vector3 p = P(-4.3f + 0.4f * e, -0.5f + 0.1f * e, 1.5f);
                Cam(p, head - Vector3.up * 0.38f, 30f, -0.12f, 0.08f, Hand(0.14f, 0.5f, 18.2f, lt));
            }
            else if (u < 0.74f) PhoneShot(drv, head, fw, rt, lt, 18.8f);
            else
            {
                float e = PrSmooth((u - 0.74f) / 0.26f);
                Vector3 p = head + fw * (1.7f - 0.2f * e) + rt * 0.5f - Vector3.up * 0.14f;
                Cam(p, head - Vector3.up * 0.08f, 25f, 0.15f, 0.08f, Hand(0.12f, 0.5f, 19.3f, lt), 0.15f);
            }
        }

        // a podium / a win: the crew and Lena cheer and clap round him at the box; then his phone: Mia's message
        void Cheer(float lt, float u)
        {
            BoxCar();
            Group(lt);
            float ph = Ramp(u, 0.48f, 0.08f);
            if (drv != null) { drv.cheer = 1f - ph; drv.phone = ph; }
            if (mate != null && drv != null)
            {
                // his team-mate stops cheering, a hand on his shoulder, and reads the message with him
                mate.cheer *= 1f - ph; mate.pat = Ramp(u, 0.5f, 0.08f);
                Vector3 phn = drv.prop != null && drv.prop.gameObject.activeSelf ? drv.prop.position : drv.pos + Vector3.up * 1.2f + Fwd(drv) * 0.3f;
                Look(mate, Vector3.Lerp(Head(drv, drv.pos + Vector3.up * 1.66f), phn, ph), 0.8f);
            }
            Vector3 dp = drv != null ? drv.pos : P(GX, PZ(1.9f));
            Vector3 head = Head(drv, dp + Vector3.up * 1.66f), fw = Fwd(drv), rt = Right(drv);
            if (u < 0.5f) GroupWide(u / 0.5f, lt, 19.4f);
            else PhoneShot(drv, head, fw, rt, lt, 20.6f);
        }
        // in front of him and a little below his eyes: his face bent over the phone in his hands, the light of its screen
        // (a point of view or an over-the-shoulder insert loses a phone held at the chest behind thumbs and shoulders)
        void PhoneShot(FilmActor a, Vector3 head, Vector3 fw, Vector3 rt, float lt, float seed)
        {
            Vector3 hj = a != null ? a.rig.b[People.JHead].position : head;
            Vector3 ph = a != null && a.prop != null && a.prop.gameObject.activeSelf ? a.prop.position : hj - Vector3.up * 0.48f + fw * 0.32f;
            Vector3 p = hj + fw * 1.15f + rt * 0.35f - Vector3.up * 0.5f;
            Cam(p, Vector3.Lerp(hj, ph, 0.45f), 30f, 0f, 0.05f, Hand(0.1f, 0.5f, seed, lt), 0.1f);
        }
        // the group from past the car's nose: the car in the foreground, the team cheering round him behind it
        void GroupWide(float u, float lt, float seed)
        {
            float e = PrSmooth(u);
            Vector3 p = P(5.6f - 0.5f * e, -2.6f + 0.4f * e, 1.4f);
            Cam(p, P(0.3f, PZ(2.4f), 1.15f), 38f, 0f, 0.05f, Hand(0.2f, 0.5f, seed, lt));
        }
        // the celebrating group at the player's box, behind the car (as a team poses), inside the box's width: him in the
        // middle, Lena, three of the crew, spaced a body apart
        const float GX = 0.5f;
        void Group(float lt)
        {
            Vector3 dp = P(PX(GX), PZ(2.1f));
            Put(drv, dp, Yaw(-pG));
            Put(lena, P(PX(GX + 1.7f), PZ(2.45f)), Yaw(-pG) - 20f);
            Put(m1, P(PX(GX - 2.05f), PZ(2.65f)), Yaw(-pG) + 12f);
            Put(m2, P(PX(GX - 3.2f), PZ(2.2f)), Yaw(-pG) + 22f);
            Put(m3, P(PX(GX + 1.0f), PZ(3.0f)), Yaw(-pG) - 6f);
            Vector3 dh = Head(drv, dp + Vector3.up * 1.66f);
            Look(lena, dh, 0.6f); Look(m1, dh, 0.5f); Look(m2, dh, 0.5f); Look(m3, dh, 0.4f);
            // the team-mate at his side, half a step back, turned to him: he cheers with him, the fist on his far side only
            // (both fists up beside each other's heads would cross: Adi, "things cross each other")
            Vector3 mp = P(PX(GX - 0.78f), PZ(2.3f));
            Put(mate, mp, Yaw(-pG + PrFlat(dp - mp) * 0.6f)); // (to the lane, half turned to him, close at his side)
            Look(mate, dh, 0.7f);
            if (mate != null)
            {
                mate.cheer = Ramp(lt, 0.35f, 0.4f); mate.radius = 0.25f; mate.patOn = drv;
                mate.cheerSide = Vector3.Dot(dp - mp, Right(mate)) > 0f ? -1 : 1;
            }
            if (drv != null) drv.radius = 0.25f;
            if (lena != null) lena.clap = Ramp(lt, 0.3f, 0.4f);
            if (m1 != null) m1.cheer = Ramp(lt, 0.2f, 0.4f);
            if (m2 != null) m2.clap = Ramp(lt, 0.5f, 0.4f);
            if (m3 != null) m3.clap = Ramp(lt, 0.7f, 0.4f);   // (two cheer, three clap: a group, not a chorus line)
        }

        // a chapter: the team's box from a descending crane, then low on the car's nose
        void Establish(float lt, float u)
        {
            Vector3 car = BoxCar();
            Mechanics();
            Put(m3, P(PX(-3.0f), PZ(1.9f)), Yaw(-pG) + 25f);
            Look(m3, car + Vector3.up * 0.6f, 0.6f);
            // the two drivers between their car and the garage, talking about it: the team-mate points the way through it
            // with his hand, the player nods, both look at the car now and then (Adi: the team-mate in the story)
            Vector3 dp = P(PX(-0.85f), PZ(2.05f)), mp = P(PX(0.2f), PZ(2.45f));
            Put(drv, dp, Yaw(PrFlat(mp - dp) - pG * 0.55f)); Put(mate, mp, Yaw(PrFlat(dp - mp) - pG * 0.55f)); // (each half turned to the other, open to the lane)
            Vector3 dh = Head(drv, dp + Vector3.up * 1.66f), mh = Head(mate, mp + Vector3.up * 1.66f), cockpit = car + Vector3.up * 0.7f;
            float atCar = Ramp(lt, 2.6f, 0.5f) * (1f - Ramp(lt, 4.6f, 0.5f));
            Look(drv, Vector3.Lerp(mh, cockpit, atCar), 0.8f); Look(mate, Vector3.Lerp(dh, cockpit, atCar * 0.7f), 0.8f);
            if (mate != null) mate.talk = 0.7f * (1f - 0.6f * atCar);
            if (drv != null) drv.nod = Ramp(lt, 5.2f, 0.3f) * (1f - Ramp(lt, 6.1f, 0.3f));
            if (u < 0.56f)
            {
                float e = PrSmooth(u / 0.56f);
                Vector3 p = PrAbove(Vector3.Lerp(P(-16f, -11f, 12f), P(-6.5f, -4.6f, 2.4f), e), 1.5f);
                Cam(p, P(0f, 0.8f, 0.5f), Mathf.Lerp(46f, 36f, e), 0f, 0f, Hand(0.16f, 0.35f, 21.8f, lt));
            }
            else
            {
                float e = PrSmooth((u - 0.56f) / 0.44f);
                Vector3 p = P(5.2f - 0.6f * e, -2.1f - 0.3f * e, 0.38f);
                Cam(p, P(-0.6f, 0.4f, 0.5f), 36f, 0f, 0.1f, Hand(0.1f, 0.4f, 22.3f, lt), 0.15f);
            }
        }

        // the season's end: the team cheers round him; then low on him as he looks up at the sky and says Teo's name
        void Celebrate(float lt, float u)
        {
            BoxCar();
            Group(lt);
            float sky = Ramp(u, 0.52f, 0.12f);
            if (drv != null) { drv.cheer = 1f - sky; drv.lookUp = sky; }
            if (mate != null) { mate.cheer *= 1f - sky; mate.pat = Ramp(u, 0.56f, 0.12f); }
            Vector3 dp = drv != null ? drv.pos : P(GX, PZ(2.1f));
            Vector3 dh = Head(drv, dp + Vector3.up * 1.66f), fw = Fwd(drv), rt = Right(drv);
            if (u < 0.5f)
            {
                // a low arc past the car's nose round the group (the car never between the lens and him)
                float e = PrSmooth(u / 0.5f), ang = Mathf.Lerp(30f, 58f, e) * Mathf.Deg2Rad;
                Vector3 p = dp + pA * (5.2f * Mathf.Cos(ang)) - pG * (5.2f * Mathf.Sin(ang)) + Vector3.up * 1.05f;
                p.y = Mathf.Max(p.y, WorldBuilder.H(p.x, p.z) + 0.6f);
                Cam(p, dh - Vector3.up * 0.4f, 40f, 0f, 0.1f, Hand(0.2f, 0.5f, 22.9f, lt));
            }
            else
            {
                // low at his side, between him and the car: he looks up, past the lens, at the sky
                float e = PrSmooth((u - 0.5f) / 0.5f);
                Vector3 side = Vector3.Dot(rt, pA) > 0f ? rt : -rt; // (towards the car's nose: the open side)
                Vector3 hj = drv != null ? drv.rig.b[People.JHead].position : dh;
                Vector3 p = hj + side * (1.35f - 0.1f * e) + fw * 0.65f - Vector3.up * 0.55f;
                Cam(p, hj + Vector3.up * 0.04f, 31f, 0f, 0.02f, Hand(0.12f, 0.4f, 23.4f, lt), 0.15f);
            }
        }

        // ---------------------------------------------------------------- the crash's debris
        // A handful of carbon chips thrown from the contact: one small mesh (a tetrahedron each), placed every frame from
        // a closed-form path (a throw, one bounce, a slide), so a frozen shot-mode frame is the same as the played one.
        sealed class Debris
        {
            readonly GameObject go; readonly Mesh mesh; readonly int n;
            readonly Vector3[] v, local, vel, axis; readonly float[] spin;
            Vector3 at; float ground; public bool Armed;
            public Debris(Transform parent, Material m, int count, int seed)
            {
                n = count;
                go = new GameObject("StoryDebris"); go.transform.SetParent(parent, false);
                v = new Vector3[n * 4]; local = new Vector3[n * 4]; vel = new Vector3[n]; axis = new Vector3[n]; spin = new float[n];
                var tri = new int[n * 12]; var nrm = new Vector3[n * 4];
                var rnd = new System.Random(seed);
                for (int i = 0; i < n; i++)
                {
                    float sz = 0.04f + 0.10f * (float)rnd.NextDouble();
                    for (int k = 0; k < 4; k++)
                    {
                        var d = new Vector3((float)rnd.NextDouble() - 0.5f, ((float)rnd.NextDouble() - 0.5f) * 0.35f, (float)rnd.NextDouble() - 0.5f);
                        local[i * 4 + k] = d * (2f * sz); nrm[i * 4 + k] = Vector3.up;
                    }
                    int b = i * 4, t = i * 12;
                    tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2; tri[t + 3] = b; tri[t + 4] = b + 2; tri[t + 5] = b + 1;
                    tri[t + 6] = b; tri[t + 7] = b + 3; tri[t + 8] = b + 1; tri[t + 9] = b + 1; tri[t + 10] = b + 3; tri[t + 11] = b + 2;
                    vel[i] = new Vector3((float)rnd.NextDouble() * 2f - 1f, 0.3f + (float)rnd.NextDouble(), (float)rnd.NextDouble() * 2f - 1f);
                    axis[i] = new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f).normalized;
                    spin[i] = 400f + 900f * (float)rnd.NextDouble();
                }
                mesh = new Mesh { name = "StoryDebris" };
                mesh.vertices = v; mesh.normals = nrm; mesh.triangles = tri;
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 400f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                go.SetActive(false);
            }
            // where they fly from, the cars' velocity (m/s), the outside of the bend, the road's height there
            public void Arm(Vector3 from, Vector3 carVel, Vector3 outside, float groundY)
            {
                at = from; ground = groundY + 0.015f; Armed = true;
                Vector3 f = carVel.sqrMagnitude > 1e-4f ? carVel.normalized : Vector3.forward;
                for (int i = 0; i < n; i++)
                {
                    var r = vel[i];
                    vel[i] = carVel * (0.55f + 0.3f * r.y) + outside * (3.5f * r.x + 2f) + f * (2.5f * r.z) + Vector3.up * (2.2f + 3.2f * r.y);
                }
            }
            // t s after the contact (scene time: the slow motion slows them too)
            public void Pose(float t)
            {
                bool on = Armed && t >= 0f;
                if (go.activeSelf != on) go.SetActive(on);
                if (!on) return;
                const float gy = 9.81f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 v0 = vel[i];
                    float h0 = at.y - ground, tl = (v0.y + Mathf.Sqrt(v0.y * v0.y + 2f * gy * Mathf.Max(0f, h0))) / gy; // lands
                    Vector3 p; float ang;
                    if (t < tl) { p = at + v0 * t + Vector3.down * (0.5f * gy * t * t); ang = spin[i] * t; }
                    else
                    {
                        Vector3 pl = at + v0 * tl; pl.y = ground;
                        float u = t - tl, k = (1f - Mathf.Exp(-u * 3.5f)) / 3.5f;
                        p = pl + new Vector3(v0.x, 0f, v0.z) * (0.45f * k); p.y = ground;
                        ang = spin[i] * (tl + 0.3f * k);
                    }
                    var q = Quaternion.AngleAxis(ang, axis[i]);
                    for (int k2 = 0; k2 < 4; k2++) v[i * 4 + k2] = p + q * local[i * 4 + k2];
                }
                mesh.vertices = v;
            }
            public void Destroy() { if (mesh != null) Object.Destroy(mesh); if (go != null) Object.Destroy(go); }
        }
        // ---------------------------------------------------------------- overlay (OnGUI, instead of the menu)
        public void Gui()
        {
            if (finished) return;
            var ev = Event.current;
            int b = Mathf.Clamp(beat, 0, cards.Count - 1);
            float lt = beat < 0 ? 0f : T - t0[b], d = dur[b];
            float W = Screen.width, H = Screen.height, lb = UiKit.U(24f);
            var safe = UiKit.Safe;
            float sw = UiKit.Width(skipTxt, UiKit.Bold, 7.2f) + UiKit.U(30), sh = UiKit.U(20);
            var skipR = new Rect(safe.xMax - UiKit.U(14) - sw, Mathf.Max(safe.y, 0f) + UiKit.U(2), sw, sh);
            if (!Shot && ev.type == EventType.MouseDown)
            {
                if (skipR.Contains(ev.mousePosition)) skipAll = true;
                else if (lt > 0.6f) Next();
                ev.Use();
                return;
            }
            if (ev.type != EventType.Repaint) return;
            if (beat < 0) { UiKit.Rect(new Rect(0, 0, W, H), Color.black); return; }
            var c = cards[b]; int sc = c.scene;

            // the film look: a vignette on every shot (a cold dusk tint and a deeper vignette for the flashbacks)
            {
                bool fb = Flashback(sc);
                // a cool haze that lifts the darks (the rain deck is dark enough)
                if (fb) UiKit.Rect(new Rect(0, 0, W, H), new Color(0.46f, 0.53f, 0.66f, 0.13f));
                float vw = W * (fb ? 0.16f : 0.12f), vh = H * (fb ? 0.2f : 0.16f);
                var dark = fb ? new Color(0.01f, 0.02f, 0.05f, 0.4f) : new Color(0.02f, 0.02f, 0.02f, 0.26f);
                var clear = new Color(dark.r, dark.g, dark.b, 0f);
                UiKit.Gradient(new Rect(0, 0, W, vh), dark, clear);
                UiKit.Gradient(new Rect(0, H - vh, W, vh), clear, dark);
                UiKit.Gradient(new Rect(0, 0, vw, H), dark, clear, 0f, true);
                UiKit.Gradient(new Rect(W - vw, 0, vw, H), clear, dark, 0f, true);
            }
            // the contact: a white flash
            if (sc == StoryCard.SCrash && lt > CrashContactLt)
            {
                float fl = 0.5f * Mathf.Exp(-(lt - CrashContactLt) * 9f);
                if (fl > 0.004f) UiKit.Rect(new Rect(0, 0, W, H), new Color(1f, 1f, 1f, fl));
            }

            Captions(b, lt, d, lb);

            // letterbox bars, the film's progress on the top one, SKIP
            UiKit.Rect(new Rect(0, 0, W, lb), Color.black); UiKit.Rect(new Rect(0, H - lb, W, lb), Color.black);
            UiKit.Rect(new Rect(0, lb - UiKit.U(1.2f), W * Mathf.Clamp01(T / total), UiKit.U(1.2f)), UiKit.A(UiKit.Red, 0.8f));
            if (!Shot && T > 0.4f)
            {
                UiKit.Rect(skipR, new Color(0f, 0f, 0f, 0.42f), 10f);
                UiKit.Outline(skipR, new Color(1f, 1f, 1f, 0.2f), 10f, 0.7f);
                UiKit.Text(new Rect(skipR.x + UiKit.U(10), skipR.y, sw, sh), skipTxt, UiKit.Bold, 7.2f, new Color(1f, 1f, 1f, 0.88f));
                UiKit.Icon(new Rect(skipR.xMax - UiKit.U(17), skipR.center.y - UiKit.U(4.5f), UiKit.U(9), UiKit.U(9)), UiKit.IconNext, new Color(1f, 1f, 1f, 0.88f));
            }

            // black: into each beat, out of it, a skip
            float black = Mathf.Max(1f - lt / DipIn, 1f - (d - lt) / DipOut);
            if (Shot) black = Mathf.Min(black, 1f - lt / DipIn); // (frozen frames: no dip at the end)
            if (skipAll) black = Mathf.Max(black, skipT / SkipFade);
            if (black > 0.004f) UiKit.Rect(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, Mathf.Clamp01(black)));
        }

        // black, alpha 0.72 at the bottom left, falling smoothly to 0 at the right edge and the top (64 x 32, once)
        static Texture2D Scrim()
        {
            const int w = 64, h = 32;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "StoryScrim", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f), v = y / (h - 1f); // v = 0 at the bottom row (drawn at the bottom)
                    float ax = 1f - u * u * (3f - 2f * u), ay = 1f - v * v * (3f - 2f * v);
                    px[y * w + x] = new Color32(0, 0, 0, (byte)(255f * 0.72f * Mathf.Sqrt(ax) * ay));
                }
            t.SetPixels32(px); t.Apply(false, true);
            return t;
        }

        Font TitleFont(StoryCard c) => c.kind == StoryCard.Quote || c.kind == StoryCard.Message || (c.title != null && c.title.StartsWith("“", System.StringComparison.Ordinal)) ? UiKit.HeavyItalic : UiKit.Heavy;

        void Measure(int b)
        {
            int key = b * 1000003 + Screen.height * 7 + Screen.width;
            if (key == measKey) return;
            measKey = key;
            var c = cards[b]; var safe = UiKit.Safe;
            figW = c.figure != null ? UiKit.Width(c.figure, UiKit.HeavyItalic, FigSz) + UiKit.U(14) : 0f;
            capW = Mathf.Min(safe.width * 0.58f, UiKit.U(560));
            Font tf = TitleFont(c);
            titleSz = 24f;
            while (titleSz > 15f && UiKit.Height(c.title, tf, titleSz, capW) > UiKit.U(84)) titleSz -= 1.5f;
            titleH = UiKit.Height(c.title, tf, titleSz, capW);
            bodyH = c.body != null ? UiKit.Height(c.body, UiKit.Body, BodySz, capW) : 0f;
        }

        // bottom left over a soft dark ground: the kicker (red on a chapter), the title, then the body
        void Captions(int b, float lt, float d, float lb)
        {
            var c = cards[b];
            if (string.IsNullOrEmpty(c.title)) return;
            Measure(b);
            float H = Screen.height, W = Screen.width;
            var safe = UiKit.Safe;
            float fade = Mathf.Clamp01((d - lt - 0.2f) / 0.45f);
            float aK = Mathf.Clamp01((lt - 0.45f) / 0.5f) * fade, aT = UiKit.EaseOut((lt - 0.65f) / 0.6f) * fade;
            float aB = c.body != null ? UiKit.EaseOut((lt - bodyAt[b]) / 0.6f) * fade : 0f;
            float aG = Mathf.Max(aK, aT);
            if (aG <= 0.003f) return;
            float x = safe.x + UiKit.U(30), bottom = H - lb - UiKit.U(18);
            float yB = bottom - bodyH, yT = (c.body != null ? yB - UiKit.U(8) : bottom) - titleH, yK = yT - UiKit.U(18);
            // the soft dark ground under the text block (bottom left, fading out to the right and upwards)
            if (scrim == null) scrim = Scrim();
            if (scrim != null)
            {
                float sx1 = Mathf.Max(W * 0.5f, x + figW + capW + UiKit.U(90)), sy0 = Mathf.Max(0f, yK - UiKit.U(70));
                var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, aG * old.a);
                GUI.DrawTexture(new Rect(0, sy0, sx1, H - sy0), scrim, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }
            if (c.figure != null)
            {
                UiKit.PushAlpha(aT);
                float fh = UiKit.U(FigSz * 1.05f);
                UiKit.BigNumber(UiKit.Rise(new Rect(x - UiKit.U(4), bottom - fh, figW + UiKit.U(8), fh), aT, 12f), c.figure, FigSz, UiKit.Red);
                UiKit.PopAlpha();
                x += figW;
            }
            bool chapter = c.kind == StoryCard.Chapter;
            if (!string.IsNullOrEmpty(c.kicker))
            {
                UiKit.PushAlpha(aK);
                UiKit.Kicker(new Rect(x, yK, capW, UiKit.U(14)), c.kicker, chapter ? UiKit.AccentHi : new Color(1f, 1f, 1f, 0.78f), UiKit.Fit(UiKit.Caps(c.kicker), UiKit.Body, 9.5f, capW, 7f));
                UiKit.PopAlpha();
            }
            Font tf = TitleFont(c);
            UiKit.PushAlpha(aT);
            var tr = UiKit.Rise(new Rect(x, yT, capW, titleH + UiKit.U(4)), aT, 10f);
            float o = Mathf.Max(1f, UiKit.U(0.9f));
            UiKit.Text(new Rect(tr.x + o, tr.y + o, tr.width, tr.height), c.title, tf, titleSz, new Color(0f, 0f, 0f, 0.5f), TextAnchor.UpperLeft, true);
            UiKit.Text(tr, c.title, tf, titleSz, Color.white, TextAnchor.UpperLeft, true);
            UiKit.PopAlpha();
            if (aB > 0.003f)
            {
                UiKit.PushAlpha(aB);
                UiKit.Text(new Rect(x + o, yB + o, capW, bodyH + UiKit.U(4)), c.body, UiKit.Body, BodySz, new Color(0f, 0f, 0f, 0.45f), TextAnchor.UpperLeft, true);
                UiKit.Text(new Rect(x, yB, capW, bodyH + UiKit.U(4)), c.body, UiKit.Body, BodySz, new Color(1f, 1f, 1f, 0.86f), TextAnchor.UpperLeft, true);
                UiKit.PopAlpha();
            }
        }

        // ---------------------------------------------------------------- the end: everything back as it was
        public void Finish()
        {
            if (finished) return;
            finished = true;
            try
            {
                ClearBeat();
                for (int i = 0; i < pool.Count; i++) if (pool[i] != null) Object.Destroy(pool[i].gameObject);
                pool.Clear();
                var rm = g.rivalModels; var rf = g.rivalFar; var rn = g.rivalNear;
                for (int i = 0; i < rm.Count; i++)
                {
                    bool near = i < rn.Count ? rn[i] : true;
                    if (rm[i] != null) rm[i].gameObject.SetActive(near);
                    if (i < rf.Count && rf[i] != null) rf[i].gameObject.SetActive(!near);
                }
                GiveBackModel();
                QuietPits(false);
                if (g.model != null && !g.model.gameObject.activeSelf) g.model.gameObject.SetActive(true);
                if (Weather.Index != savedWeather) { Weather.Index = savedWeather; Weather.PushGlobals(); Sky.SetWeather(Weather.Wetness); }
                if (g.cam != null) { g.cam.nearClipPlane = ChaseNear; g.cam.fieldOfView = Fit(g.fovChase); }
                g.tvWasOn = true; g.camVel = Vector3.zero; g.tvCur = -1; g.tvCarIdx = -1; // the game's camera: a clean start
                g.FpsWindowReset(2f);
            }
            catch (System.Exception e) { Debug.LogWarning("StoryFilm finish: " + e.Message); }
            if (flagMesh != null) Object.Destroy(flagMesh);
            if (phoneMesh != null) Object.Destroy(phoneMesh);
            if (poleMat != null) Object.Destroy(poleMat);
            if (yellowMat != null) Object.Destroy(yellowMat);
            if (phoneMat != null) Object.Destroy(phoneMat);
            if (debrisMat != null) Object.Destroy(debrisMat);
            if (scrim != null) Object.Destroy(scrim);
            scrim = null;
            flagMesh = phoneMesh = null; poleMat = yellowMat = phoneMat = debrisMat = null;
        }

        // ---------------------------------------------------------------- track helpers (as PreRace)
        // a point of the centreline at lap distance s (any s; it wraps), its direction and the track normal (flat, unit)
        Vector3 TrackAt(double s, out Vector3 tangent, out Vector3 normal, out int idx)
        {
            var t = g.track; double fi = s / t.ds;
            int i0 = (int)System.Math.Floor(fi); float a = (float)(fi - i0);
            i0 = ((i0 % t.N) + t.N) % t.N; int i1 = (i0 + 1) % t.N;
            var p = t.pts[i0]; var q = t.pts[i1];
            float x = (float)(p.x + (q.x - p.x) * a), z = (float)(p.y + (q.y - p.y) * a);
            tangent = PrFlat(new Vector3((float)(p.tx + (q.tx - p.tx) * a), 0f, (float)(p.ty + (q.ty - p.ty) * a)));
            normal = PrFlat(new Vector3((float)(p.nx + (q.nx - p.nx) * a), 0f, (float)(p.ny + (q.ny - p.ny) * a)));
            idx = a < 0.5f ? i0 : i1;
            return new Vector3(x, WorldBuilder.H(x, z), z);
        }
        // the strongest sustained bend in the second half of the lap, the later the better (as PreRace.ShowcaseCorner)
        static double ShowcaseCorner(Track t, out float sign)
        {
            int n = t.N, w = Mathf.Max(1, (int)(50.0 / t.ds)), step = Mathf.Max(1, (int)(4.0 / t.ds));
            double best = -1, bestS = t.length * 0.85; sign = 1f;
            for (int i = n / 2; i < (int)(n * 0.97); i += step)
            {
                double cv = 0; int cnt = 0;
                for (int k = -w; k <= w; k += step) { cv += t.pts[((i + k) % n + n) % n].curv; cnt++; }
                cv /= System.Math.Max(1, cnt);
                double score = System.Math.Abs(cv) * (0.6 + (double)i / n);
                if (score > best) { best = score; bestS = i * t.ds; sign = cv >= 0 ? 1f : -1f; }
            }
            return bestS;
        }
    }
}
