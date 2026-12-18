// Commentary.cs — two TV commentators (Adi, Dec 6: two men), the lead (play-by-play) and the expert (colour). They
// introduce the race, every line true for this race (Adi, Dec 6): the time of day, the circuit (or the championship
// round), the mode and car class, the player's championship place, the circuit's character, the weather, pole and the
// front row, the player's grid slot and what to expect from it, the race length, the pit exit opening, the tyre call,
// the formation lap, the lights, lights out, who leads away and a word on the player's start. With "Full race" they
// then call the race, the whole field and not only the player (CommentaryRace.cs).
//  * Voices: Assets/Resources/Commentary/comm.bytes (the start) and race.bytes (in-race: loaded only with "Full race"),
//    and per circuit track_<id>.bytes (the circuit tour before the start, PreRace.cs: its history and a fact, loaded
//    for that circuit's start only, one at a time: the next circuit's overwrites it),
//    made offline by Tools/Voice/make_commentary.py (Kokoro neural TTS, lifted for energy and compressed like a
//    broadcast; 16 kHz IMA ADPCM). Decoded here, so it works the same on Android and WebGL. Each line is one whole
//    recorded sentence, names included (no stitched words): it always sounds natural.
//  * A start script, built once per start (GameManager.startSerial): ~10 lines in order, each tied to the start's phases
//    (the pre-race cinematic, the starting-tyres card, the formation lap, the grid, lights out): a line waits for its
//    phase (and, for the pit exit, for the moment the car is released) and is dropped once its phase has passed. "Lights
//    out" cuts in the moment the lights go out. A skipped cinematic lets the line playing finish; the rest follows over
//    the card. Race start Short / Off: fewer lines (the card is the time there is).
//  * One line at a time, never over the team radio (each waits for the other); while commentary owns the start the
//    radio leaves out its radio check and its "lights out" call. The engine is ducked a little while they talk
//    (EngineAudio.voiceDuck, its own factor: the radio's and the intro's engine volume stay theirs).
//  * Settings > Audio: "Commentary" (PlayerPrefs int "commentaryMode": 0 Race start (default), 1 Full race; Adi: in-race
//    commentary only when asked for) and "Commentary volume" (float "volCommentary", 0-100, 0 = off). Muted with the
//    game's sound; follows the master volume.
// Cost: the start pack (3.5 MB) loaded once, the race pack (~2.5 MB) the first time "Full race" is on, the circuit tour's
// (~0.1 MB) once per circuit (the last one's replaced, not added: the clip table never grows); per line a decode
// and an upload of a few hundred kB of samples (< 1 ms); per frame a handful of comparisons, the race scan 5 times a
// second (CommentaryRace.cs). Nothing allocates per frame.
// Attaches itself (no change to GameManager's update): it finds the GameManager and reads the start through
// GameManager.CommentaryRead (the partial at the end of this file), read only.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public partial class Commentary : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { if (FindFirstObjectByType<Commentary>() == null) new GameObject("Commentary").AddComponent<Commentary>(); }

    public const string PrefKey = "commentaryMode"; // (never on main as "commentary": that test key held 0 Off / 1 / 2)
    public const int ModeStart = 0, ModeFull = 1;
    public static readonly string[] ModeNames = { "Race start", "Full race" };
    static int mode = -1;
    public static int Mode
    {
        get { if (mode < 0) mode = Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, ModeStart), 0, ModeNames.Length - 1); return mode; }
        set { mode = Mathf.Clamp(value, 0, ModeNames.Length - 1); PlayerPrefs.SetInt(PrefKey, mode); }
    }
    // read the mode and volume again (settings from the online account: GameManager.ReloadAccountSettings)
    public static void Reload() { mode = -1; vol = -1f; }
    // the commentators' volume, 0-100 (0 = off; Adi, Dec 6): PlayerPrefs float "volCommentary"
    public const string VolKey = "volCommentary";
    static float vol = -1f;
    public static float Volume
    {
        get { if (vol < 0f) vol = Mathf.Clamp(PlayerPrefs.GetFloat(VolKey, 100f), 0f, 100f); return vol; }
        set { vol = Mathf.Clamp(value, 0f, 100f); PlayerPrefs.SetFloat(VolKey, vol); }
    }
    static Commentary inst;
    public static bool Talking => inst != null && (inst.playing || inst.replyClip >= 0); // TeamRadio waits (an answer due too)
    public static bool OwnsStart => inst != null && inst.enabled && inst.owns;   // TeamRadio: no radio check, no "lights out"

    // ---------------------------------------------------------------- the start, as GameManager shows it (read only)
    public const int PNone = 0, PIntro = 1, PCard = 2, PForm = 3, PGrid = 4, PRace = 5;
    public sealed class View
    {
        public bool paused, results, race, sound = true;
        public EngineAudio audio;
        public int serial, phase;                     // start count (GameManager.startSerial) / PIntro .. PRace
        public float introT, introRelease = -1f;      // the cinematic's clock / the moment the car leaves its pit box (-1 none)
        public bool introPits;                        // the cinematic starts in the pit box (Full, with a pit lane)
        public float tourEnd = -1f;                   // the circuit tour's end on the cinematic's clock (-1: none; PreRace.TourEnd)
        public bool tourOnly;                         // practice / qualifying: the circuit tour alone (PreRace.TourOnly), no start after it
        public double raceTime, countdown;
        public bool jumped;
        // the race (CommentaryRace.cs)
        public int lap, laps; public bool inPit, seasonRound, pitLane; public double lastLap = double.NaN;
        public FormulaCar car; public List<AiDriver> rivals; public RaceControl rc;
    }
    // what the script is built from (read once per start, GameManager.CommentaryBrief)
    public sealed class Brief
    {
        public int laps, slot, cars, weather, round = -1;    // round: a career round on its own circuit (-1 otherwise)
        public string circuit, pole, second;                 // circuit id (Circuits.All), pole sitter's name (null = the player), P2's (null = the player / none)
        public bool rival, viktor, full, tour;               // career nemesis in the field / Viktor (Premier) / Race start Full / the circuit tour plays
        public bool tourOnly;                                // practice / qualifying: the tour's lines alone (the greeting, where, the history)
        public int tod, mode, cls, champ;                    // TimeOfDay.Kind built / 0 quick 1 weekend 2 career / car class / career standing (0 = say nothing)
        public int layout;                                   // the circuit's road (CircuitDef.layout): the tour's fact is said only for the road it was written for
    }

    // ---------------------------------------------------------------- the pack (IMA ADPCM, see make_commentary.py)
    const int MaxLen = 16000 * 9, Chunk = 4000;
    int rate = 16000;
    readonly byte[][] pack = new byte[3][]; readonly int[] packStart = new int[3]; // 0 the start, 1 in-race, 2 the circuit tour
    readonly Dictionary<string, int> clipOf = new Dictionary<string, int>(320);
    readonly List<int> clipAt = new List<int>(320), clipLen = new List<int>(320), clipPack = new List<int>(320);
    bool racePack, tourPack; string tourCid; // tourCid: the circuit whose tour pack is loaded (or failed to load)
    static readonly int[] StepTab = {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
        130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060,
        1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484,
        7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767 };
    static readonly int[] IdxTab = { -1, -1, -1, -1, 2, 4, 6, 8 };
    float[] buf, chunk;
    AudioSource src; AudioClip clip;

    // a pack's clips added to the table (all packs share the rate); a name already there is overwritten (the circuit tour's
    // pack: the next circuit's clips replace the last one's, so only one is ever held)
    bool LoadPack(string res, int k)
    {
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null) return false;
        var b = ta.bytes; Resources.UnloadAsset(ta);
        if (b.Length < 12 || b[0] != 'C' || b[1] != 'M' || b[2] != 'T' || b[3] != '1') return false;
        int r = System.BitConverter.ToInt32(b, 4), count = System.BitConverter.ToInt32(b, 8), p = 12;
        if (r < 8000 || r > 48000 || (k > 0 && r != rate)) return false;
        rate = r;
        for (int i = 0; i < count; i++)
        {
            int nl = b[p++]; string name = System.Text.Encoding.ASCII.GetString(b, p, nl); p += nl;
            int len = System.BitConverter.ToInt32(b, p), at = System.BitConverter.ToInt32(b, p + 4); p += 8;
            if (clipOf.TryGetValue(name, out int ci)) { clipLen[ci] = len; clipAt[ci] = at; clipPack[ci] = k; continue; }
            clipOf[name] = clipAt.Count;
            clipLen.Add(len); clipAt.Add(at); clipPack.Add(k);
        }
        packStart[k] = p; pack[k] = b;
        if (buf == null) { buf = new float[MaxLen]; chunk = new float[Chunk]; }
        return true;
    }

    int Clip(string name) => name != null && clipOf.TryGetValue(name, out int c) ? c : -1;

    // one clip into buf from 0, the next 0.2 s zeroed (see Play); returns the sample count
    int Decode(int c)
    {
        var data = pack[clipPack[c]];
        int n = System.Math.Min(clipLen[c], MaxLen - rate / 5), off = packStart[clipPack[c]] + clipAt[c], pred = 0, ix = 0;
        for (int i = 0; i < n; i++)
        {
            int code = (data[off + (i >> 1)] >> ((i & 1) << 2)) & 15;
            int step = StepTab[ix], dq = step >> 3;
            if ((code & 4) != 0) dq += step;
            if ((code & 2) != 0) dq += step >> 1;
            if ((code & 1) != 0) dq += step >> 2;
            pred = (code & 8) != 0 ? pred - dq : pred + dq;
            if (pred > 32767) pred = 32767; else if (pred < -32768) pred = -32768;
            ix += IdxTab[code & 7]; if (ix < 0) ix = 0; else if (ix > 88) ix = 88;
            buf[i] = pred * (1f / 32768f);
        }
        System.Array.Clear(buf, n, rate / 5);
        return n;
    }

    // ---------------------------------------------------------------- the script
    // a line: its clip, the phases it may start in, from when (s into its phase; the cinematic's own clock in PIntro),
    // until when (s into its phase, then dropped), a line that must have been said (or dropped) first
    sealed class Line { public int clip = -1, min, max, after = -1; public float at, until = 1e9f, tourLen; public bool expert, done; } // tourLen > 0: a circuit tour line (s)
    readonly List<Line> script = new List<Line>(24);
    int goClip = -1, reactUp2, reactUp1, reactSame, reactDown, reactLead, reactJump;
    int[] leadsOf = new int[0]; // "Voss leads the way!" per rival

    Line Add(string name, int min, int max, bool expert, float at = 0f, int after = -1)
    {
        int c = Clip(name); if (c < 0) return null;
        var l = new Line { clip = c, min = min, max = max, expert = expert, at = at, after = after };
        script.Add(l); return l;
    }
    // a circuit tour line: in the cinematic only, and only while it can still be said over the aerial shots (Direct)
    Line AddTour(string name, bool expert, int after)
    {
        var l = Add(name, PIntro, PIntro, expert, 0f, after);
        if (l != null) l.tourLen = System.Math.Max(0.1f, clipLen[l.clip] / (float)rate);
        return l;
    }
    string Pick(string a, string b, string c) { int k = rng.Next(3); return k == 0 ? a : k == 1 ? b : c; }

    // once per start: the lines in priority order (the first one that may play now plays next)
    void Build(Brief s)
    {
        script.Clear(); finished = false; saidGo = false; reacted = false; raceOn = false;
        if (Mode == ModeFull && !racePack && !s.tourOnly) racePack = LoadPack("Commentary/race", 1); // (once, the first race with "Full race")
        string cid = s.circuit;
        // the circuit tour's pack: this circuit's, loaded once for it (a missing one: no tour lines, the old ones never play)
        if (s.tour && cid != null && cid != tourCid)
        {
            int mk = Clip("tour_layout"); if (mk >= 0) clipLen[mk] = -1; // (the last pack's marker never vouches for this one)
            tourCid = cid; tourPack = LoadPack("Commentary/track_" + cid, 2); if (!tourPack) pack[2] = null;
        }
        bool tour = s.tour && cid != null && cid == tourCid && tourPack;
        // the fact is about the road: said only if the pack was made for this layout (a new road: the history alone)
        int lay = Clip("tour_layout"); bool tourFact = tour && lay >= 0 && clipLen[lay] == s.layout;
        if (s.tourOnly) { BuildTourOnly(s, cid, tour, tourFact); return; }
        bool front = s.slot <= 2, mid = s.slot <= 9, wet = s.weather > 0;
        // phase moments first (they cut ahead of the introduction as their phase begins)
        var lights = Add(Pick("lights_a", "lights_b", "lights_a"), PGrid, PGrid, false, 0.25f); if (lights != null) lights.until = 1.3f;
        var formGo = Add("form_go", PForm, PForm, false, 0.3f);
        int fg = formGo != null ? script.Count - 1 : -1;
        Add(s.weather == 2 ? "form_x_wet" : rng.Next(2) == 0 ? "form_x_a" : "form_x_b", PForm, PForm, true, 6f, fg);
        var tyres = Add(wet ? "tyres_wet" : "tyres_dry", PCard, PCard, true, 0.4f);
        Add("pit_open", PIntro, PIntro, false, 0f); // (its time is set below: the release)
        // the introduction: the time of day, where, what kind of race
        int greetAt = script.Count;
        var gr = Add("greet_" + s.tod, PIntro, PCard, false, 0.4f);
        int gi = gr != null ? greetAt : -1;
        int openAt = script.Count;
        string open = s.round >= 0 ? "open_r" + s.round : cid != null && Clip("open_q_" + cid + "_a") >= 0 ? (rng.Next(2) == 0 ? "open_q_" + cid + "_a" : "open_q_" + cid + "_b") : (rng.Next(2) == 0 ? "open_any_a" : "open_any_b");
        var op = Add(open, PIntro, PCard, false, 0.5f, gi);
        int oi = op != null ? openAt : gi;
        if (tyres != null) tyres.after = oi;
        // over the circuit tour: the lead on the circuit's history, then the expert on what makes it hard (Adi, Dec 17)
        if (tour)
        {
            var th = AddTour("tour_hist", false, oi);
            if (tourFact) AddTour("tour_fact", true, th != null ? script.Count - 1 : oi);
        }
        Add((s.mode == 2 ? "mode_career_" : s.mode == 1 ? "mode_weekend_" : "mode_quick_") + s.cls, PIntro, PForm, false, 0f, oi);
        if (s.champ >= 1 && s.champ <= 3) Add("champ_p" + s.champ, PIntro, PForm, false, 0f, oi);
        if (s.full && cid != null && !tourFact) Add("circ_" + cid, PIntro, PForm, true, 0f, oi); // (the tour's fact says it)
        // the front row, then the player
        if (s.pole == null) Add("pole_you", PIntro, PForm, false, 0f, oi);
        else Add("pole_" + Key(s.pole), PIntro, PForm, false, 0f, oi);
        if (s.second != null) Add("row2_" + Key(s.second), PIntro, PForm, false, 0f, oi);
        if (s.pole != null) Add("grid_p" + (s.slot + 1), PIntro, PForm, false, 0f, oi);
        if (s.full) Add(front ? "exp_front" : mid ? "exp_mid" : s.laps >= 8 ? "exp_back_long" : "exp_back_short", PIntro, PForm, true, 0f, oi);
        if (s.full && s.rival && s.pole != null && Key(s.pole) != "raske") Add(s.viktor ? "nem_v" : "nem_n", PIntro, PForm, false, 0f, oi);
        Add("laps_" + s.laps, PIntro, PForm, false, 0f, oi);
        if (s.full) Add(s.weather == 0 ? "wx_dry" : s.weather == 1 ? "wx_damp" : "wx_wet", PIntro, PForm, true, 0f, oi);
        // lights out and the word on the start
        goClip = Clip(Pick("go_a", "go_b", "go_c"));
        if (leadsOf.Length != s.cars - 1) leadsOf = new int[System.Math.Max(0, s.cars - 1)];
        for (int i = 0; i < leadsOf.Length; i++) leadsOf[i] = Clip("leads_" + Key(gm.CommentaryName(i)));
        reactUp2 = Clip("st_up2"); reactUp1 = Clip("st_up1"); reactSame = Clip("st_same"); reactDown = Clip("st_down");
        reactLead = Clip("st_lead"); reactJump = Clip("st_jump");
        gridPos = s.slot + 1;
    }

    // practice / qualifying (Adi, Dec 18): over the circuit tour alone, the greeting (no "night race" line: there is no
    // race), where we are (no "race day" line), then the history and the expert on the road; nothing after the tour
    void BuildTourOnly(Brief s, string cid, bool tour, bool tourFact)
    {
        var gr = Add("greet_" + (s.tod == 3 ? 2 : s.tod), PIntro, PIntro, false, 0.4f);
        int gi = gr != null ? script.Count - 1 : -1;
        string open = s.round >= 0 ? "open_r" + s.round : cid != null && Clip("open_q_" + cid + "_a") >= 0 ? (rng.Next(2) == 0 ? "open_q_" + cid + "_a" : "open_q_" + cid + "_b") : null;
        var op = open != null ? Add(open, PIntro, PIntro, false, 0.5f, gi) : null;
        int oi = op != null ? script.Count - 1 : gi;
        if (tour)
        {
            var th = AddTour("tour_hist", false, oi);
            if (tourFact) AddTour("tour_fact", true, th != null ? script.Count - 1 : oi);
        }
        if (!tourFact && cid != null) Add("circ_" + cid, PIntro, PIntro, true, 0f, oi);
    }

    // "K. Arden" -> "arden", "C. Salazar-Rey" -> "salazarrey" (the pack's names; once per start)
    static string Key(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        int dot = name.LastIndexOf(". ", System.StringComparison.Ordinal);
        string sur = dot >= 0 ? name.Substring(dot + 2) : name;
        var sb = new System.Text.StringBuilder(sur.Length);
        foreach (char ch in sur) if (char.IsLetter(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    // ---------------------------------------------------------------- playing
    const float GapSame = 0.3f, GapSwap = 0.45f, DuckTo = 0.6f, FadeOut = 0.12f;
    const float TourSpill = 2.5f; // s a tour line's start may run past the tour (Full: the next shot is a drone shot too)
    bool playing, owns, finished, saidGo, reacted, fading, lastExpert; float playEnd, lastEnd = -100f, clock, fadeK = 1f;
    int pendingClip = -1, gridPos, playingClip = -1; bool pendingExpert;
    float baseVol = 0.95f;

    void Play(int c, bool expert)
    {
        if (c < 0) return;
        int n = Decode(c), upTo = System.Math.Min(MaxLen, n + rate / 5);
        for (int off = 0; off < upTo; off += Chunk)
        {
            int k = System.Math.Min(Chunk, MaxLen - off);
            System.Array.Copy(buf, off, chunk, 0, k);
            if (k < Chunk) System.Array.Clear(chunk, k, Chunk - k);
            clip.SetData(chunk, off);
        }
        src.clip = clip; src.time = 0f; src.volume = baseVol; src.Play();
        playing = true; fading = false; fadeK = 1f; lastExpert = expert; playingClip = c;
        playEnd = clock + n / (float)rate + 0.05f;
    }

    // a quick fade, then (optionally) the next line straight away
    void Cut(int next, bool expert) { if (!playing) { Play(next, expert); return; } fading = true; pendingClip = next; pendingExpert = expert; }

    void StopAll()
    {
        if (playing) src.Stop();
        playing = fading = false; pendingClip = -1; lastEnd = clock;
        script.Clear(); finished = true; raceOn = false; replyClip = -1;
    }

    // ---------------------------------------------------------------- engine ducking (EngineAudio.voiceDuck: commentary's own)
    float duckK = 1f;
    void Duck(bool on, float dt)
    {
        duckK = Mathf.MoveTowards(duckK, on ? DuckTo : 1f, dt * (on ? 3f : 1.2f));
        var ae = view.audio; if (ae != null) ae.voiceDuck = duckK;
    }

    // ---------------------------------------------------------------- setup
    GameManager gm; readonly View view = new View(); readonly Brief brief = new Brief(); float findT;
    System.Random rng = new System.Random(7);
    int builtSerial = -1, phaseNow = PNone; float phaseT; bool srcPaused, active;
    float introLastT, tourEndLast = -1f; // the cinematic's clock and the tour's end, last seen in it (OnPhase: played out or skipped)

    void Awake()
    {
        inst = this;
        if (!LoadPack("Commentary/comm", 0)) { Debug.LogWarning("Commentary: Resources/Commentary/comm.bytes missing"); enabled = false; return; }
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.loop = false; src.spatialBlend = 0f; src.dopplerLevel = 0f; src.priority = 0; src.bypassReverbZones = true;
        clip = AudioClip.Create("Commentary", MaxLen, 1, rate, false);
    }

    void OnDestroy() { if (inst == this) inst = null; }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (gm == null)
        {
            findT -= dt; if (findT > 0f) return;
            findT = 1f; gm = FindFirstObjectByType<GameManager>(); if (gm == null) return;
        }
        view.race = false; view.audio = null;
        gm.CommentaryRead(view);
        bool paused = view.paused && !view.results; // (the results page: the finish call plays on)
        if (paused != srcPaused) { srcPaused = paused; if (playing) { if (paused) src.Pause(); else src.UnPause(); } }
        if (paused) { Duck(false, dt); return; }
        clock += dt;

        var ae = view.audio;
        baseVol = (ae != null ? Mathf.Clamp01(ae.masterVol) : 1f) * 0.95f * Volume * 0.01f;
        bool mute = !view.sound || (ae != null && ae.muted);
        if (!view.race || Volume <= 0f || mute)
        {
            if (playing || script.Count > 0) StopAll();
            owns = false; active = false; builtSerial = -1; // back on: the next start (a start already running stays quiet)
            Duck(false, dt); return;
        }
        if (view.serial != builtSerial)
        {
            StopAll(); builtSerial = view.serial; phaseNow = PNone;
            // a start caught at its very beginning only (switched on mid-race: nothing)
            active = view.phase != PRace || view.raceTime < view.countdown + 0.5;
            if (active)
            {
                rng = new System.Random(System.Environment.TickCount);
                gm.CommentaryBrief(brief); Build(brief);
                var po = FindLine("pit_open"); if (po != null) { if (view.introPits && view.introRelease > 0f) po.at = view.introRelease + 0.2f; else po.done = true; }
            }
        }
        // the results page: only the finish call plays on (a retirement, or leaving mid-start: quiet at once)
        if (raceOn && !raceDone && view.lap > view.laps && Mode == ModeFull) Finish();
        if (view.results && !(raceOn && raceDone))
        {
            if (playing || script.Count > 0 || raceOn) StopAll();
            Duck(false, dt); return;
        }
        owns = active && !finished;
        if (view.phase == PIntro) { introLastT = view.introT; tourEndLast = view.tourEnd; }
        if (view.phase != phaseNow) { phaseNow = view.phase; phaseT = 0f; OnPhase(); } else phaseT += dt;
        if (active && !finished) Direct();
        else if (raceOn) Race(dt);
        else if (replyClip >= 0) Say(); // (Race start: the answer after who leads)
        Run(dt);
        Duck(playing, dt);
    }

    bool IsTourLine(int c) { if (c < 0) return false; for (int i = 0; i < script.Count; i++) if (script[i].clip == c) return script[i].tourLen > 0f; return false; }
    Line FindLine(string name) { int c = Clip(name); if (c < 0) return null; foreach (var l in script) if (l.clip == c) return l; return null; }

    void OnPhase()
    {
        // the grid (the clock running before the lights): a line still talking fades unless it is nearly done
        if (phaseNow == PGrid && playing && !fading && playEnd - clock > 0.8f) Cut(-1, false);
        // the cinematic skipped during the circuit tour: its story stops with the pictures (other lines finish, as before)
        // (the tour alone played to its end: its last line finishes over his car)
        bool tourDone = brief.tourOnly && introLastT >= tourEndLast - 0.5f;
        if (phaseNow > PIntro && playing && !fading && playEnd - clock > 0.8f && IsTourLine(playingClip) && !tourDone) Cut(-1, false);
    }

    // the next line, if one may play now
    void Direct()
    {
        if (brief.tourOnly && phaseNow > PIntro) { script.Clear(); finished = true; owns = false; return; } // the tour alone: over with its pictures
        if (phaseNow == PRace)
        {
            double since = view.raceTime - view.countdown;
            if (!saidGo)
            {
                saidGo = true; script.Clear();
                if (since < 0.8 && goClip >= 0) { Cut(goClip, false); return; }
            }
            if (!reacted && since >= 6.5)
            {
                if (playing || TeamRadio.Talking || clock < lastEnd + GapSame) { if (since > 14) EndStart(); return; }
                EndStart();
                int pos = gm.CommentaryPos(out int leader), c;
                if (view.jumped) c = reactJump;
                else if (gridPos == 1 && pos == 1) c = reactLead;
                else if (pos <= gridPos - 2) c = reactUp2;
                else if (pos == gridPos - 1) c = reactUp1;
                else if (pos > gridPos) c = reactDown;
                else c = reactSame;
                bool cx = c == reactSame || c == reactJump;
                // a rival leads: who, first; the player's start as the answer
                int lc = leader >= 0 && leader < leadsOf.Length ? leadsOf[leader] : -1;
                if (lc >= 0 && c >= 0) { Play(lc, false); replyClip = c; replyAt = -1f; replyExpert = cx; }
                else Play(c, cx);
            }
            return;
        }
        if (playing || pendingClip >= 0 || TeamRadio.Talking) return;
        float t = phaseNow == PIntro ? view.introT : phaseT;
        for (int i = 0; i < script.Count; i++)
        {
            var l = script[i];
            if (l.done) continue;
            if (phaseNow > l.max || (phaseNow >= l.min && t > l.until && phaseNow == l.max)) { l.done = true; continue; } // its moment has passed
            // a tour line: most of it must land on the aerial shots (the tour, and the drone shot after it): too late, dropped
            if (l.tourLen > 0f && phaseNow == PIntro && t > view.tourEnd + (brief.full && !brief.tourOnly ? TourSpill : 0f) - 0.6f * l.tourLen) { l.done = true; continue; }
            if (phaseNow < l.min || t < l.at) continue;
            if (l.after >= 0 && !script[l.after].done) continue;
            float gap = l.expert == lastExpert ? GapSame : GapSwap;
            if (clock < lastEnd + gap) return;
            l.done = true;
            Play(l.clip, l.expert);
            return;
        }
    }

    // the start is over: the race (Full race) or quiet
    void EndStart()
    {
        reacted = true; finished = true; owns = false;
        if (Mode == ModeFull && racePack) RaceBegin();
    }

    void Run(float dt)
    {
        if (!playing) return;
        if (fading)
        {
            fadeK -= dt / FadeOut;
            src.volume = baseVol * Mathf.Max(0f, fadeK);
            if (fadeK > 0f) return;
            src.Stop(); playing = fading = false; lastEnd = clock;
            int next = pendingClip; pendingClip = -1;
            if (next >= 0) Play(next, pendingExpert);
            return;
        }
        src.volume = baseVol;
        if (clock >= playEnd) { playing = false; lastEnd = clock; src.Stop(); }
    }
}

// Commentary's read-only view of the race start. Its own members, so they cannot clash with the rest of GameManager.
public partial class GameManager
{
    internal int startSerial; // StartReset counts the starts (Commentary: a new start = its script again)

    internal void CommentaryRead(Commentary.View v)
    {
        v.audio = audioEngine; v.sound = sound;
        v.paused = Paused || replaying;
        v.results = ui != null && ui.page == MenuUI.Page.Results;
        // a race start; practice / qualifying: the circuit tour alone of this start (PreRace.cs), its lines only
        bool raceStart = GridStart && !qualiSession, tourTalk = !raceStart && tourTalkSerial == startSerial;
        v.race = (raceStart || tourTalk) && car != null && rivals != null;
        v.tourOnly = tourTalk;
        if (!v.race) return;
        v.lap = pLap; v.laps = raceLaps; v.inPit = pRun != null; v.seasonRound = InSeasonRound; v.pitLane = PitLaneOn;
        v.lastLap = lastLap ?? double.NaN;
        v.car = car; v.rivals = rivals; v.rc = raceCtl;
        v.serial = startSerial;
        v.raceTime = raceTime; v.countdown = Countdown; v.jumped = jumped;
        v.phase = intro != null ? Commentary.PIntro : tourTalk ? Commentary.PForm : StartTyresHold ? Commentary.PCard : form != null ? Commentary.PForm
                : raceTime < Countdown ? Commentary.PGrid : Commentary.PRace;
        v.introT = intro != null ? intro.Now : 0f;
        v.introRelease = intro != null ? intro.ReleaseAt : -1f;
        v.introPits = intro != null && intro.Pits;
        v.tourEnd = intro != null ? intro.TourEnd : -1f;
    }

    // once per start: what the commentators talk about
    internal void CommentaryBrief(Commentary.Brief s)
    {
        s.laps = raceLaps; s.slot = playerSlot; s.cars = rivals.Count + 1; s.weather = Weather.Index;
        s.circuit = mapIdx >= 0 && mapIdx < Circuits.All.Length && Circuits.All[mapIdx].id != "test" ? Circuits.All[mapIdx].id : null;
        s.layout = s.circuit != null ? Circuits.All[mapIdx].layout : 0;
        s.pole = playerSlot == 0 || rivals.Count == 0 ? null : rivals[0].who.name;
        s.second = playerSlot == 1 ? null : rivals.Count > (playerSlot == 0 ? 0 : 1) ? rivals[playerSlot == 0 ? 0 : 1].who.name : null; // (rival k is in the k-th free slot)
        s.full = intro != null ? intro.Full : preRaceIdx == 0;
        s.tourOnly = !(GridStart && !qualiSession);
        s.tour = intro != null ? intro.TourEnd > 0f : preRaceIdx <= 1;
        s.tod = (int)TimeOfDay.Current; s.cls = Mathf.Clamp(classIdx, 0, 2);
        s.mode = InSeasonRound ? 2 : sessionMode == MenuUI.ModeWeekend ? 1 : 0;
        s.round = -1; s.rival = false; s.viktor = false; s.champ = 0;
        if (InSeasonRound && Season.Data != null)
        {
            int r = Season.Data.round;
            if (r >= 0 && r < Season.Rounds && Season.CircuitIndex(r) == mapIdx) s.round = r;
            if (r >= 1) s.champ = Season.Rank(0); // (after a round has been raced: the standing is real)
            s.viktor = Season.Viktor;
            for (int i = 0; i < rivals.Count; i++) { var n = rivals[i].who.name; if (n == Season.NicoName || n == Season.ViktorName) s.rival = true; }
        }
    }

    // the player's place and the leader (rival index, -1 the player)
    internal int CommentaryPos(out int leader)
    {
        leader = -1; if (track == null || rivals == null) return 1;
        double mine = LiveProg(0), best = mine; // the running order: LiveProg (GameManager.cs)
        for (int k = 0; k < rivals.Count; k++) { double p = LiveProg(k + 1); if (p > best) { best = p; leader = k; } }
        return Position();
    }
    internal string CommentaryName(int k) => rivals != null && k >= 0 && k < rivals.Count ? rivals[k].who.name : null;
}
