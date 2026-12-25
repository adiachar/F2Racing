// ShotRaceFilm.cs — film=race: short race moments filmed frame by frame for the store trailer (WebGL screenshot harness
// only, Tools/Shots/film.py; never in normal play: everything here is off unless DebugShots started a film=race run).
// The real game runs: the player's car and every rival use the normal physics and the rivals their normal AI. Only the
// player's pedals and steering come from a script (an autopilot on the racing line plus timed events), and the clock
// moves exactly 1/fps per filmed frame (DebugShots: Time.captureFramerate, Time.timeScale 0 between frames), so a slow
// machine still films smooth motion. Params (with shot=1&film=race):
//   s       lap distance (m) the player starts at                     kmh   start speed of every placed car (default the line's)
//   pace    the player's speed as a share of the racing line's (default 0.97: a car the rivals can catch)
//   plat    the player's line this far left of the racing line (m, - = right; e.g. hold the inside)
//   ev      timed player events, comma list of t0:t1:kind:value (s from the film start):
//           p = pace x value (1.12 = too fast into a corner: understeer), g = throttle held at value (power oversteer;
//           the steering keeps chasing the line, so it counter-steers), l = line offset +value m (run wide / cut in),
//           b = brake held at value (a lock-up / late brake), r = the Back to track button pressed once at t0,
//           v = rival number value put back on the track at t0 (its rejoin ghost, PenaltyServe.cs)
//   flags   0 = the session without race control (Settings > Flags & safety car Off, as qualifying has none)
//   Smoke test (Tools/Shots/shoot.py --strict fails on any exception in the console): CLAUDE.md, "Before every push"
//   tcoff   1 = the player's traction control off (slides on throttle)
//   ck      counter-steer gain of the scripted driver (default 0.6; 0.4 = a visible slide, caught). Tune a shot first
//           headless: Tools/FilmCheck (dotnet run -c Release -- parkside 1900 7 0.97 0 "4.0:4.6:g:1", env CK / TCOFF)
//   rv      rivals placed by hand, ';' list of ahead:lat[:dkmh[:pace]] (m ahead of the player, negative = behind;
//           lat = m left of the racing line; dkmh = their start speed minus ours; pace = their AI raw pace 0..1)
//   kcam    s,lat,h: a fixed trackside camera at lap distance s, lat m left of the centreline, h m above the ground; it
//           follows the nearest car and shakes as cars pass (fov= sets its lens)
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public partial class GameManager
{
    internal bool shotRun;                 // film=race: the race runs (Paused ignores shotFreeze), stepped frame by frame
    double filmPace = 0.97, filmLat, filmClock0;
    readonly List<double[]> filmEv = new List<double[]>(); // t0, t1, kind (0 p, 1 g, 2 l, 3 b), value
    bool filmKcam; Vector3 filmKcamPos; Vector3 filmKcamLook; bool filmKcamInit;

    internal void RaceFilmBegin(Dictionary<string, string> q, double s0, int camIdx, double kmh)
    {
        int N = track.N, i = ((int)System.Math.Round(s0 / track.ds) % N + N) % N;
        if (kmh <= 0) kmh = line.speed[i] * 3.6;
        if (!qHandOn) ShotPlace(s0, camIdx, kmh); // session=quali: qualifying's own flying start places the car (Qualifying.cs)
        filmPace = DebugShots.GetF(q, "pace", 0.97f);
        filmLat = DebugShots.GetF(q, "plat", 0f);
        if (DebugShots.Get(q, "tcoff", "0") == "1") car.cfg.tc = TcMode.Off;
        if (DebugShots.Get(q, "flags", "1") == "0") { raceCtl = null; for (int k = 0; k < rivals.Count; k++) rivals[k].rc = null; }
        FilmDriver.CounterK = DebugShots.GetF(q, "ck", 0.6f); // ck: how quickly the driver catches a slide (0.4 = a visible slide)
        FilmEvents(q);
        // the player on its own film line (plat), then the hand-placed rivals around it
        double hw = track.width / 2 - 1.0;
        if (filmLat != 0)
        {
            var pp = track.pts[i]; double l0 = System.Math.Max(-hw, System.Math.Min(hw, line.off[i] + filmLat));
            car.x = pp.x + pp.nx * l0; car.y = pp.y + pp.ny * l0; px = car.x; py = car.y;
        }
        var rv = DebugShots.Get(q, "rv", "").Split(';');
        for (int k = 0; k < rv.Length && k < rivals.Count; k++)
        {
            var p = rv[k].Split(':'); if (p.Length < 2) continue;
            double ahead = Num(p[0]), lat = Num(p[1]), dk = p.Length > 2 ? Num(p[2]) : 0;
            int j = ((i + (int)System.Math.Round(ahead / track.ds)) % N + N) % N;
            double rl = System.Math.Max(-hw, System.Math.Min(hw, line.off[j] + lat));
            rivals[k].Place(j, rl, System.Math.Max(5, (kmh + dk) / 3.6));
            rivals[k].car.gridHold = false;
            if (p.Length > 3) rivals[k].who.pace = Mathf.Clamp01((float)Num(p[3]));
        }
        // every car in the gear for its speed (Place / ShotPlace leave 1st: at 280 km/h the engine braking spins the car)
        car.cfg.autoShift = true; FilmGear(car);
        for (int k = 0; k < rivals.Count; k++) FilmGear(rivals[k].car);
        if (!qHandOn) raceTime = Countdown + 30; // past the lights and the launch: everyone races (session=quali: qualifying's countdown runs from 0)
        filmClock0 = simTime;
        filmKcam = false; filmKcamInit = false;
        var kc = DebugShots.Get(q, "kcam", "").Split(',');
        if (kc.Length == 3)
        {
            int ki = (((int)System.Math.Round(Num(kc[0]) / track.ds)) % N + N) % N;
            var kp = track.pts[ki]; double kl = Num(kc[1]);
            float x = (float)(kp.x + kp.nx * kl), z = (float)(kp.y + kp.ny * kl);
            filmKcamPos = new Vector3(x, WorldBuilder.H(x, z) + (float)Num(kc[2]), z);
            filmKcam = true;
        }
        feel.Reset(); gLon = gLat = 0; shotFeelDt = 0;
    }

    void FilmEvents(Dictionary<string, string> q)
    {
        filmEv.Clear();
        foreach (var e in DebugShots.Get(q, "ev", "").Split(','))
        {
            var p = e.Split(':'); if (p.Length != 4) continue;
            int kind = p[2] == "p" ? 0 : p[2] == "g" ? 1 : p[2] == "l" ? 2 : p[2] == "b" ? 3 : p[2] == "r" ? 4 : p[2] == "v" ? 6 : -1;
            if (kind < 0) continue;
            filmEv.Add(new[] { Num(p[0]), Num(p[1]), kind, Num(p[3]) });
        }
    }

    // film=career: the career event of career= driven by the scripted driver from its own start (nothing is placed by hand),
    // to its result. lap=n: a race starts on lap n
    internal void CareerFilmBegin(Dictionary<string, string> q)
    {
        filmPace = DebugShots.GetF(q, "pace", 0.97f); filmLat = 0; FilmEvents(q); filmClock0 = simTime; filmKcam = false;
        int lap = DebugShots.GetInt(q, "lap", 0); if (lap > 0 && raceLaps > 0) pLap = lap;
        shotRun = true;
    }
    internal void CareerFilmAgain() { ResetCar(); ui.page = MenuUI.Page.None; }   // (as Race again on the result page)
    internal string CareerFilmState => "race " + raceTime.ToString("0.00") + " s, lap " + pLap + ", " + (car.vx * 3.6).ToString("0") + " km/h, class " + classIdx + ", rivals " + rivals.Count + ", slot " + playerSlot + ", tyre " + carSet + ", weather " + Weather.Index + ", page " + ui.page;

    static void FilmGear(FormulaCar c)
    {
        double kmh = c.vx * 3.6; var top = c.cfg.gearTopSpeeds; int g = 1;
        while (g < top.Length && top[g - 1] < kmh * 1.08) g++;
        c.gear = g;
    }

    static double Num(string s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;

    // every physics step (GameManager.Update, innermost of the input wrappers): the scripted driver while a film runs
    CarInput FilmInput(CarInput input)
    {
        if (!shotRun || track == null || line == null) return input;
        double t = simTime - filmClock0, pace = filmPace, lat = filmLat, gas = -1, brake = -1;
        for (int k = 0; k < filmEv.Count; k++)
        {
            var e = filmEv[k];
            if ((int)e[2] == 4) { if (t >= e[0]) { e[2] = 5; Recover(); } continue; }   // r: Back to track, once
            if ((int)e[2] == 6) { if (t >= e[0]) { e[2] = 5; RvRejoin((int)e[3]); } continue; }   // v: a rival's rejoin ghost
            if ((int)e[2] == 5 || t < e[0] || t >= e[1]) continue;
            switch ((int)e[2]) { case 0: pace *= e[3]; break; case 1: gas = e[3]; break; case 2: lat += e[3]; break; default: brake = e[3]; break; }
        }
        int i = idx >= 0 ? idx : track.Nearest(car.x, car.y).idx;
        return FilmDriver.Drive(track, line, car, i, pace, lat, gas, brake); // FilmDriver.cs (Tools/FilmCheck runs it headless)
    }

    // ShotCamera (ShotCine.cs), first: the fixed trackside camera of kcam=, aimed at the nearest car, shaking as it passes
    bool FilmKerbCamera()
    {
        if (!filmKcam || cam == null) return false;
        Vector3 best = Vector3.zero; float bd = float.MaxValue;
        Near(car.x, car.y, ref best, ref bd);
        for (int k = 0; k < rivals.Count; k++) Near(rivals[k].car.x, rivals[k].car.y, ref best, ref bd);
        float dt = Time.deltaTime;
        if (!filmKcamInit) { filmKcamLook = best; filmKcamInit = true; }
        else filmKcamLook = Vector3.Lerp(filmKcamLook, best, 1f - Mathf.Exp(-dt * 9f)); // a camera operator's lag
        float d = Mathf.Sqrt(bd), amp = Mathf.Clamp01(6f / Mathf.Max(1f, d)) * 0.06f; // the closer the car, the harder the shake
        float tt = (float)(simTime - filmClock0) * 23f;
        var shake = new Vector3(Mathf.PerlinNoise(tt, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, tt) - 0.5f, 0f) * amp;
        cam.transform.position = filmKcamPos + shake;
        cam.transform.rotation = Quaternion.LookRotation(filmKcamLook - filmKcamPos, Vector3.up);
        cam.nearClipPlane = 0.05f; cam.fieldOfView = shotFov;
        return true;
    }

    void Near(double x, double y, ref Vector3 best, ref float bd)
    {
        float fx = (float)x, fz = (float)y;
        var p = new Vector3(fx, WorldBuilder.H(fx, fz) + 0.5f, fz);
        float d = (p - filmKcamPos).sqrMagnitude;
        // the nearest car, coming or just past: the lens swings round as it goes by
        if (d < bd) { bd = d; best = p; }
    }
}
