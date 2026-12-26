// CareerSession.cs — the career's hooks in the game loop (part of GameManager; the career itself: Season.cs, Career.cs,
// Story.cs, SeasonUI.cs) and the difficulty presets applied to the settings (CareerDifficulty.cs).
//  * PrepareSession (Qualifying.cs) -> CareerSession: the tier's car class (the player's own class comes back for the
//    next non-career session unless he changed it), the difficulty synced, the XP multiplier, and the round's progress
//    saved: qualifying started (no retries: no restart button / restart setting; leaving = no time), the race started
//    (restarts only where the difficulty allows them: Easy / Medium, or Custom with "Career restarts").
//  * CareerGrid: a race of a round starts from the saved grid (qualifying, or from the back without it).
//  * DamageNow: a career round always has damage (Visual on Easy / Medium, Full from Hard); otherwise the setting.
//  * Career mode's events (CareerMode.cs): CareerEventSession sets one up, CareerTaskWatch times a launch, a corner or clean
//    laps while such a task runs (a coroutine of that task only); a race is judged once, at its finish (RaceFinished).
//  * Difficulty: SyncDifficulty applies a preset when it changed (hub, contract page, menu, settings); Tweaked turns a
//    preset into Custom when one of its settings is changed by hand.
// Session-start only: nothing here runs per frame in a race (RestartOk / DamageNow are plain reads).
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    bool careerRestarts = true;           // the session running may be restarted (a career: set by CareerSession)
    int diffSeen = -1;                    // Difficulty.Version applied last

    // the restart button and the Restart setting are offered
    bool RestartOk => !online && (!InSeasonRound || careerRestarts); // a room race can't restart (GameManagerOnline.cs)
    // damage for this session: always on in a career round
    int DamageNow => InSeasonRound ? Difficulty.CareerDamage(damageMode) : damageMode;
    // settings rows that would restart or change a career round are locked during one
    string CareerLock() => InRace && InSeasonRound ? "Set by the career during a round." : null;

    // PrepareSession, after the session's mode and circuit are known
    void CareerSession()
    {
        SyncDifficulty();
        CareerDemo.Now.End(); CareerDemo.Now.next = -1;   // no pause of a task before this session is left standing (Paused)
        bool career = InSeasonRound || CareerMode.Now != null;
        if (career)
        {
            int tierCls = InSeasonRound ? Season.TierClass : CareerMode.Chapters[CareerMode.NowChapter].carClass;
            if (!PlayerPrefs.HasKey("classBeforeCareer")) PlayerPrefs.SetInt("classBeforeCareer", classIdx);
            PlayerPrefs.SetInt("careerClass", tierCls);
            classIdx = tierCls;
            TeamCard.CareerReached(tierCls);   // a class reached in the career is open in every mode (MenuTeams.cs)
        }
        else if (PlayerPrefs.HasKey("classBeforeCareer"))
        {
            // back to the player's own car, unless he picked another one since
            if (classIdx == PlayerPrefs.GetInt("careerClass", -1)) classIdx = Mathf.Clamp(PlayerPrefs.GetInt("classBeforeCareer", classIdx), 0, CarConfig.ClassNames.Length - 1);
            PlayerPrefs.DeleteKey("classBeforeCareer"); PlayerPrefs.DeleteKey("careerClass");
        }
        careerRestarts = true;
        if (!InSeasonRound || playground) return;
        if (qualiSession) { careerRestarts = false; Season.QualiStarted(); }
        else if (raceLaps > 0) { careerRestarts = Difficulty.RestartsAllowed; Season.RaceStarted(careerRestarts); }
    }

    // ---------------------------------------------------------------- career mode's events (rules and stars: CareerMode.cs)
    // PrepareSession, instead of the modes: the event's circuit, laps and field. Its rules are its own: dry (WxSession), slicks,
    // its class of car (CareerSession); the player's difficulty and assists stay
    void CareerEventSession()
    {
        var e = CareerMode.Now; var ch = CareerMode.Chapters[CareerMode.NowChapter];
        mapIdx = Circuits.IndexOf(ch.track); playground = false; sessionMode = MenuUI.ModeQuick;
        qualiSession = false; quali = null; pendingGrid = false; ui.quali = false;
        raceLaps = e.laps; ui.practice = e.laps == 0;
        tyreSet = 0;
        CareerSession();
        raceField = null; gridSlotOverride = -1;
        if (e.laps == 0) return;
        // the player starts last: behind the rival, or behind the whole field with his team-mate beside him (as a quick race)
        var f = new System.Collections.Generic.List<DriverProfile>();
        if (e.IsRival) f.Add(CareerRival(ch.rival));
        else if (e.rivals > 0) { f = QuickField(e.rivals, new System.Random()); playerSlot = f.Count; MateBesidePlayer(f, f.Count); }
        raceField = f; gridSlotOverride = f.Count;
    }
    static DriverProfile CareerRival(string name)
    {
        foreach (var d in DriverProfile.Grid) if (d.name == name) return d;
        return DriverProfile.Grid[0];   // (Tools/CareerCheck: every rival is in the grid)
    }

    // SessionLoadStep, once the session is up: what watches a task. It runs only while a task does, so no other session
    // carries a line of it. A restart (startSerial) starts the task again; leaving to the menus ends the watch
    void CareerTaskBegin()
    {
        if (CareerMode.Now.kind == CareerKind.Corner)
        {
            CornerCoach.Detect(track, line);
            int best = 0; double at = CareerMode.Now.at, bd = 1e9;
            for (int k = 0; k < CornerCoach.CornerCount; k++) { double d = System.Math.Abs(CornerCoach.Corners[k].apex * track.ds - at); if (d < bd) { bd = d; best = k; } }
            trainOn = true; trainLine = line; trainRuns = 0; coach.coachT = 0f;
            TrainPick(best);
        }
        // the count before he drives (the launch: its own lights), and the pauses that show what to do (CareerDemo.cs)
        var e = CareerMode.Now; var cd = CareerDemo.Now;
        cd.next = CareerGuided(e) ? 0 : -1; cd.serial = startSerial;
        if (cd.next == 0 && e.kind == CareerKind.Corner) CareerGuideCorner();
        if (e.kind != CareerKind.Launch) { cd.Begin(e, CareerDemo.Count); qHandOn = true; qCount = -1; }
        else { cd.Begin(e, CareerDemo.None); qHandOn = false; }
        StartCoroutine(CareerTaskWatch(e));
    }

    // ---------------------------------------------------------------- the count and the pauses (CareerDemo.cs)
    // The count's driver is on the qualifying hand-over's path (QualiInput) and a pause is the last term of Paused, behind
    // qHandOn, so a race step or frame has no line of this.

    // the pauses: the first two events of chapter 1 (Adi, Dec 26), until the event has a star
    static bool CareerGuided(CareerEvent e) =>
        CareerMode.NowChapter == 0 && CareerMode.NowEvent < 2 && (e.kind == CareerKind.Launch || e.kind == CareerKind.Corner)
        && CareerMode.Stars(CareerMode.NowChapter, CareerMode.NowEvent) == 0;

    // the corner's pauses: where the racing line begins to brake (a quarter second early), and which way it turns
    void CareerGuideCorner()
    {
        var d = CareerDemo.Now; int N = track.N, b = 0; double hi = 0;
        for (int k = 0; k <= trainApex; k++) { double v = line.speed[(trainStart + k) % N]; if (v >= hi - 0.3) { if (v > hi) hi = v; b = k; } }
        d.brakeRel = System.Math.Max(0, b - (int)(0.25 * hi / track.ds));
        var p = track.pts[(trainStart + trainEntryRel) % N]; var q = track.pts[(trainStart + trainApex) % N];
        d.Dir = p.tx * q.ty - p.ty * q.tx > 0 ? -1 : 1;
    }

    // what he has to do is being done now (read after ReadInput, from what it left: the fingers on the pedals, the steering)
    bool CareerGuideDone(int step)
    {
        if (shotRun) return Time.unscaledTime - CareerDemo.Now.HoldAt > 1f;   // a filmed test has no fingers
        if (step == CareerDemo.Brake) return brakeFinger >= 0 || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
        if (step == CareerDemo.Turn)
            return steerFinger >= 0 || wheelFinger >= 0 || arrowTarget != 0f || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow)
                || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D) || (tilt && Mathf.Abs(Input.acceleration.x) > 0.12f);
        return gasFinger >= 0 || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
    }

    // once a frame of a guided task: begins the next pause when its moment has come, ends it when he does it.
    // true while the game stands still
    bool CareerGuideFrame(CareerEvent e)
    {
        var d = CareerDemo.Now;
        if (d.serial != startSerial)   // he restarted: no pauses on a second start
        {
            if (d.Phase == CareerDemo.Hold) { d.End(); qHandOn = false; qCount = -1; }
            d.next = -1; return false;
        }
        if (d.Phase == CareerDemo.Hold)
        {
            if (menuOpen || ui.Showing || !CareerGuideDone(d.Step)) return true;
            d.End(); qHandOn = false; qCount = -1; d.next++;
            return false;
        }
        if (d.next < 0 || d.Phase != CareerDemo.None) return false;
        int step = 0;
        if (e.kind == CareerKind.Launch)
        {
            if (d.next == 0) { if (LitLights() >= 1) step = CareerDemo.Revs; }
            else if (d.next == 1) { if (raceTime >= Countdown) step = CareerDemo.Floor; }
            else d.next = -1;
        }
        else if (trainState == 1 && trainRuns == 0 && idx >= 0)
        {
            int N = track.N, rel = ((idx - trainStart) % N + N) % N; if (rel > N / 2) rel = 0;
            if (d.next == 0) { if (brakeAssist > 0) d.next = 1; else if (rel >= d.brakeRel) step = CareerDemo.Brake; }   // (the braking assist brakes for him)
            else if (d.next == 1) { if (rel >= trainEntryRel) step = CareerDemo.Turn; }
            else if (d.next == 2) { if (rel >= trainApex) step = CareerDemo.Gas; }
            else d.next = -1;
        }
        else if (trainRuns > 0) d.next = -1;   // the first run only
        if (step == 0) return false;
        d.HoldAt = Time.unscaledTime;
        if (CareerGuideDone(step) && !shotRun) { d.next++; return false; }   // he is doing it already
        d.Kind = e.kind; d.Step = step; d.Phase = CareerDemo.Hold; qHandOn = true; qCount = -1;
        return true;
    }

    void CareerDemoOff()
    {
        CareerDemoHandBack(); CareerDemo.Now.End(); CareerDemo.Now.next = -1; qHandOn = false; qCount = -1; steerReset = true;
        if (trainOn && trainState == 0) TrainPlace();
    }

    // a rival's driver in a car as the player's, on the racing line at point i: the car shown and stepped until GO.
    // Made once per task start (never in a race)
    void CareerDemoDrive(int i)
    {
        var d = CareerDemo.Now; int N = track.N; i = ((i % N) + N) % N;
        if (d.driver == null)
        {
            var rc = CarConfig.ForClass(classIdx); rc.fuel = false; ScaleAero(rc);
            rc.compound = Weather.PhysicsCompound(tyreSet); TyreRulesFor(rc, tyreSet);
            var tune = AiTuning.ForGame(Circuits.At(builtFor), classIdx, AeroPct);
            d.driver = new AiDriver(track, line, rc, new DriverProfile { name = "demo", pace = 1, consistency = 1, aggression = 0.5 }, tune, 1, 1);
            d.driver.car.windX = windX; d.driver.car.windY = windY;
            d.own = car;
        }
        double hw = track.width / 2 - 1.2, lat = System.Math.Max(-hw, System.Math.Min(hw, line.off[i])), v = line.speed[i] * CareerDemo.PlacePace;
        d.driver.Place(i, lat, v);
        car = d.driver.car; car.gear = NetGear(car, (float)v);
        acc = 0; SnapDrawn(); steerReset = true;
        idx = prevIdx = -1; lineIdx = -1; lineT = double.NaN; lapStart = null; cut = false; offTime = wrongTime = 0;
    }

    // GO, or the count given up: the player's own car again, where the driver's is and as fast
    void CareerDemoHandBack()
    {
        var d = CareerDemo.Now; var c = d.own; var a = car;
        if (c != null && d.driver != null && ReferenceEquals(a, d.driver.car))   // (not after a restart: that made a new car)
        {
            c.x = a.x; c.y = a.y; c.heading = a.heading; c.vx = a.vx; c.vy = a.vy; c.r = a.r; c.delta = a.delta; c.gear = a.gear; c.wR = double.NaN;
            car = c; steerReset = true;
        }
        d.own = null; d.driver = null;
    }

    // the point the driver needs `s` seconds from, to reach point `to`
    int CareerDemoBack(int to, double s)
    {
        int N = track.N, i = ((to % N) + N) % N;
        for (int k = 0; k < N && s > 0; k++) { i = (i + N - 1) % N; s -= track.ds / System.Math.Max(5.0, line.speed[i]); }
        return i;
    }

    // 3, 2, 1: the driver brings the car to where he takes over (the corner's start; 60 m before the line), then GO
    System.Collections.IEnumerator CareerDemoRun(CareerEvent e)
    {
        int N = track.N, serial = startSerial; double ds = track.ds;
        if (CareerDemo.Now.Phase != CareerDemo.Count) yield break;
        int go = e.kind == CareerKind.Corner ? trainStart : N - (int)(60 / ds);
        if (e.kind == CareerKind.Corner) trainState = 0;
        CareerDemoDrive(CareerDemoBack(go, CareerDemo.CountS));
        double c0 = simTime;
        while (true)
        {
            yield return null;
            if (CareerMode.Now != e || sessionLoad != null || ui.page == MenuUI.Page.Loading || track == null || serial != startSerial) { CareerDemoOff(); yield break; }
            if (ui.Showing || Paused) continue;
            double t = simTime - c0, left = System.Math.Max(0, CareerDemo.CountS - t);
            int n = Mathf.Clamp(Mathf.CeilToInt((float)left), 1, 3);
            CareerDemo.Now.Number = n; CareerDemo.Now.Frac = Mathf.Clamp01((float)(1 - (left - (n - 1)))); CareerDemo.Now.T = Mathf.Clamp01((float)(t / CareerDemo.CountS));
            if ((idx >= 0 && ((idx - go) % N + N) % N < N / 2) || t > CareerDemo.CountS + 1.5) break;
        }
        // GO: his car
        CareerDemoHandBack();
        qHandOn = false; steerReset = true; qCount = 0; CareerDemo.Now.Phase = CareerDemo.Go; CareerDemo.Now.T = 0;
        cut = false; lastValid = true;
        pLap = 0; lapNo = 1; lapStart = null; prevIdx = -1; lineIdx = -1; lineT = double.NaN;   // the approach's line crossings are no laps of his
        if (e.kind == CareerKind.Corner) { trainState = 1; trainT0 = simTime; trainMaxRel = 0; trainBad = false; }
        double g0 = simTime;
        while (simTime - g0 < CareerDemo.GoShow && CareerMode.Now == e && sessionLoad == null && serial == startSerial)
        {
            yield return null;
            CareerDemo.Now.T = Mathf.Clamp01((float)((simTime - g0) / CareerDemo.GoShow));
        }
        CareerDemo.Now.End(); qCount = -1;
    }

    const int CareerCornerRuns = 3, CareerCleanLaps = 3;   // the corner: the best of three runs; clean laps: three laps, the longest clean series

    System.Collections.IEnumerator CareerTaskWatch(CareerEvent e)
    {
        int serial = startSerial - 1, seen = 0, streak = 0; double res = double.NaN, perfect = 0, v0 = 0; string why = null;
        if (e.kind != CareerKind.Launch)
        {
            yield return new WaitForSeconds(0.9f);          // the loading page dissolves over the car (SessionFade): the first run starts when he sees it
            if (e.kind == CareerKind.Corner && CareerMode.Now == e && trainOn && !ui.Showing) TrainPlace();
        }
        if (CareerDemo.Now.Phase != CareerDemo.None)
        {
            if (CareerMode.Now != e || track == null || line == null) { CareerDemoOff(); yield break; }
            var demo = CareerDemoRun(e);                    // the demo and the count before he drives (CareerDemo.Now.cs)
            while (demo.MoveNext()) yield return demo.Current;
        }
        while (true)
        {
            yield return null;
            // left for the menus (his choice of Retry on the result page comes back here with a new start), or another session
            if (CareerMode.Now != e || sessionLoad != null || ui.page == MenuUI.Page.Loading) { if (CareerDemo.Now.Phase != CareerDemo.None) CareerDemoOff(); yield break; }
            if (ui.Showing || track == null) continue;
            if (CareerDemo.Now.next >= 0 && CareerGuideFrame(e)) continue;   // the game stands still: he is shown what to do (CareerDemo.cs)
            if (serial != startSerial)
            {
                serial = startSerial; streak = 0; res = double.NaN; why = null; v0 = 0;
                if (e.kind == CareerKind.Corner) { trainRuns = 0; trainTitle = "T" + (trainC + 1) + "  \u00b7  RUN 1"; }
                seen = e.kind == CareerKind.CleanLaps ? pLap : 0;
                if (e.kind == CareerKind.Launch) perfect = PerfectLaunch();
            }
            bool done = false; float hold = 1.2f;
            if (e.kind == CareerKind.Launch)
            {
                double v = car.vx * 3.6;
                if (v >= 100 && raceTime > Countdown)
                {
                    // the moment it reached 100, between this frame and the last
                    double dt = v > v0 ? Mathf.Min(Time.deltaTime, 0.1f) * (v - 100) / (v - v0) : 0;
                    done = true; res = jumped ? double.NaN : System.Math.Max(0, raceTime - Countdown - dt - perfect);
                    if (jumped) why = "Jump start";
                }
                v0 = v;
            }
            else if (e.kind == CareerKind.Corner)
            {
                if (trainState == 2 && trainRuns > seen)
                {
                    seen = trainRuns;
                    double t = simTime - trainT0;
                    if (!trainBad && trainHold > 2f && (double.IsNaN(res) || t < res)) res = t;   // (a lost run's card is up for less)
                    done = seen >= CareerCornerRuns || CareerMode.StarsFor(e, res) == 3; hold = 2.6f;
                    if (double.IsNaN(res)) why = "No clean run";
                }
            }
            else if (pLap != seen)
            {
                bool timed = pLap > seen && pLap > 1; seen = pLap;   // (the first crossing starts lap 1)
                if (timed)
                {
                    streak = lastValid ? streak + 1 : 0;
                    if (streak > 0) res = double.IsNaN(res) ? streak : System.Math.Max(res, streak); else if (double.IsNaN(res)) why = "No clean lap";
                    done = pLap > CareerCleanLaps;
                }
            }
            if (!done) continue;
            if (!double.IsNaN(res)) why = null;
            pgRace = null;                                  // a task moves no safety or driver rating (they need other cars)
            CareerMode.Finish(res, why); CareerXp();
            yield return new WaitForSeconds(hold);          // his result, seen on the track
            if (CareerMode.Now != e || serial != startSerial || ui.Showing) continue;
            ui.OpenCareerResult();
        }
    }

    // the XP of the stars won, on top of a race's own
    static void CareerXp() { if (CareerMode.Now != null && CareerMode.LastResult != null) MenuProfile.AddXp(CareerMode.LastResult.xp); }

    // lights out to 100 km/h of this car with the revs right, the pedal to the floor at once and full traction control
    double PerfectLaunch()
    {
        var c = PlayerConfig(); c.tc = TcMode.High;
        var p = new FormulaCar(c) { windX = windX, windY = windY, heading = car.heading, grade = car.grade };
        double t = 0;
        while (p.vx * 3.6 < 100 && t < 10) { p.Step(new CarInput(0, Clutch(t), 0), H); t += H; }
        return t;
    }

    // PrepareSession, a race of a career round (not from the qualifying results): the saved grid
    void CareerGrid()
    {
        var g = Season.Data.qualiGrid;
        if (g == null || g.Length < 2) { Season.GridFromBack(); g = Season.Data.qualiGrid; }
        raceField = new System.Collections.Generic.List<DriverProfile>(g.Length); gridSlotOverride = g.Length - 1;
        for (int i = 0; i < g.Length; i++)
        {
            if (g[i] == 0) gridSlotOverride = i;
            else if (g[i] > 0 && g[i] < Season.RosterCount) raceField.Add(Season.Profile(g[i]));
        }
    }

    // ---------------------------------------------------------------- difficulty presets
    void SyncDifficulty()
    {
        if (diffSeen != Difficulty.Version)
        {
            diffSeen = Difficulty.Version;
            int d = Difficulty.Current;
            if (d < Difficulty.Custom) ApplyPreset(d);
        }
        UpdateXpMult();
    }

    void ApplyPreset(int d)
    {
        if (!Difficulty.RivalOwn) diffIdx = Mathf.Clamp(Difficulty.Ai[d], 0, DiffNames.Length - 1); // (the player's own rival level stays)
        damageMode = Difficulty.Damage[d];
        lineMode = Difficulty.Line[d];
        brakeAssist = Difficulty.BrakeAssist[d]; steerAssist = Difficulty.SteerAssist[d];
        absOn = Difficulty.Abs[d]; tc = (TcMode)Difficulty.Tc[d];
        if (car != null) { car.cfg.tc = tc; car.cfg.abs = absOn; SetupChanged(); }
        if (lineGo != null) lineGo.SetActive(showLine && !playground);
    }

    // a setting of the presets changed by hand: the preset becomes Custom if it no longer matches
    void Tweaked()
    {
        int d = Difficulty.Current;
        if (d < Difficulty.Custom && !Difficulty.Matches(d, diffIdx, damageMode, lineMode, brakeAssist, steerAssist, absOn, (int)tc))
        {
            Difficulty.Set(Difficulty.Custom); diffSeen = Difficulty.Version;
        }
        UpdateXpMult();
    }

    void UpdateXpMult()
    {
        float x = Difficulty.XpMult(diffIdx, lineMode, brakeAssist, steerAssist, absOn, (int)tc);
        MenuProfile.XpMult = x; Difficulty.LastXp = x;
    }
}
