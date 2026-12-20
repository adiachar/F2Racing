// QualiPace.cs — how fast a rival really laps, for the simulated qualifying times (Qualifying.cs). Pure C# (no Unity):
// the game and Tools/PhysicsCheck (`qualipace` check, run in CI) compile this same file, so the two can never drift.
//
// Why (Adi, Dec 10: "all purple sectors and still last on the grid"): a rival's qualifying lap used to be his speed
// profile's lap x 1.012. The profile is the AI's target; the car the AI drives is 1-6 % slower than it (Greenwood +5.8 %,
// Alpine Ring +6 %), so the timing sheet was faster than any rival could drive on track, and faster than the player.
// Now the profile lap is scaled by the real driven/profile ratio, measured once per qualifying session by driving
// one flying lap with the AI itself (the same AiDriver, car, tuning and difficulty as the race's rivals), at three pace
// levels; a driver's own ratio is taken between them by his pace.
// Cost: three flying laps of one car at load (~60-100k physics steps, no rendering), once per qualifying session.
using System;
using FormulaSim;

public static class QualiPace
{
    const double H = 1.0 / 240;
    // the pace levels measured (the grid's drivers range 0.48-1.00); a driver between two takes the ratio between them
    public static readonly double[] Paces = { 0.5, 0.75, 1.0 };

    // a driver's clean lap on this line, from his speed-profile lap: profileLap x the driven ratio at his pace
    // (ratios[i] measured at Paces[i])
    public static double Lap(double profileLap, double pace, double[] ratios)
    {
        int n = Paces.Length;
        if (pace <= Paces[0]) return profileLap * ratios[0];
        for (int i = 1; i < n; i++)
            if (pace <= Paces[i]) { double k = (pace - Paces[i - 1]) / (Paces[i] - Paces[i - 1]); return profileLap * (ratios[i - 1] + (ratios[i] - ratios[i - 1]) * k); }
        return profileLap * ratios[n - 1];
    }

    // every pace level's ratio into "ratios" (length Paces.Length)
    public static void Measure(Track track, RacingLine line, Func<CarConfig> makeCfg, AiTuning tune, double difficulty, double[] ratios, HeightField height = null)
    {
        for (int i = 0; i < Paces.Length; i++) ratios[i] = Ratio(track, line, makeCfg, tune, difficulty, Paces[i], height);
    }

    // the speed profile's lap for one driver (as AiDriver builds it); the line's own arrays are left as they were
    public static double ProfileLap(RacingLine line, CarConfig cfg, AiTuning tune, double difficulty, double pace)
    {
        double grip = tune.grip * difficulty * (0.86 + 0.14 * pace), brake = tune.brakeUse * difficulty * (0.84 + 0.16 * pace);
        var keepS = line.speed; var keepB = line.braking; var keepP = line.phase; var keepC = line.vCorner; double keepT = line.lapTime;
        var keepD = line.deploy; var keepE = line.soc;
        line.SpeedProfile(cfg, grip, brake);
        double t = line.lapTime;
        line.speed = keepS; line.braking = keepB; line.phase = keepP; line.vCorner = keepC; line.lapTime = keepT; line.deploy = keepD; line.soc = keepE;
        return t;
    }

    // driven / profile lap for a driver of this pace: one AI car alone, from a rolling start just before the line,
    // timed over its first full lap. makeCfg: a fresh car as the race's rivals get it. height may be null.
    // Returns 1.03 if the lap does not complete (never seen; a safe, plausible value).
    public static double Ratio(Track track, RacingLine line, Func<CarConfig> makeCfg, AiTuning tune, double difficulty, double pace, HeightField height = null)
    {
        double prof = ProfileLap(line, makeCfg(), tune, difficulty, pace);
        var who = new DriverProfile { name = "calib", pace = pace, consistency = 1, aggression = 0.5 };
        var d = new AiDriver(track, line, makeCfg(), who, tune, difficulty);
        int N = track.N, at = (N - 30) % N;
        d.Place(at, line.off[at]);
        double wall = Traffic.WallOffset(track), t = 0;
        int st = 0, lap0 = d.lap;
        while (d.lap < lap0 + 2 && t < prof * 3)
        {
            if (st % 4 == 0)
            {
                d.Think(4 * H, t, null, null, -1, 0);
                d.car.grade = height != null ? height.GradeAlong(d.car.x, d.car.y, d.car.heading, d.idx) : 0;
                if (d.idx >= 0) { Traffic.Wall(d.car, track.pts[d.idx], d.lateral, wall); WheelContact.Update(track, line, d.car, d.idx, d.lateral, 0.5); }
            }
            d.car.Step(d.LastInput, H);
            st++; t += H;
        }
        double lap = d.lastLap;
        if (double.IsNaN(lap) || lap <= 0 || prof <= 0) return 1.03;
        double r = lap / prof;
        return r < 0.97 ? 0.97 : r > 1.15 ? 1.15 : r;
    }
}
