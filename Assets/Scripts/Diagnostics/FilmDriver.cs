// FilmDriver.cs — the scripted driver of the trailer films (film=race, ShotRaceFilm.cs). Pure C# on the physics types,
// so Tools/FilmCheck runs the same driver headless. Never used in normal play.
using System;
using FormulaSim;

public static class FilmDriver
{
    public static double CounterK = 1.0;
    // the input for one physics step: pure pursuit on the racing line moved lat m sideways (+ = left), pedals to the
    // line's speed x pace. gas / brake >= 0 hold that pedal instead (film events). When the rear steps out the aim point
    // swings to the other side of the nose, so the steering counter-steers by itself; the yaw term calms it.
    public static CarInput Drive(Track track, RacingLine line, FormulaCar c, int i, double pace, double lat, double gas = -1, double brake = -1)
    {
        int N = track.N;
        double v = Math.Sqrt(c.vx * c.vx + c.vy * c.vy);
        double Ld = 8 + 0.30 * v; int ia = (i + Math.Max(1, (int)Math.Round(Ld / track.ds))) % N;
        double room = track.HalfWidth(ia) - 0.6;
        double off = Math.Max(-room, Math.Min(room, line.off[ia] + lat));
        var pa = track.pts[ia];
        double tx = pa.x + pa.nx * off - c.x, ty = pa.y + pa.ny * off - c.y;
        double ch = Math.Cos(c.heading), sh = Math.Sin(c.heading);
        double fx = ch * tx + sh * ty, fy = -sh * tx + ch * ty;
        double d2 = Math.Max(1.0, fx * fx + fy * fy);
        double delta = Math.Atan(c.cfg.wheelbase * 2 * fy / d2);
        double lockNow = c.lockAngle > 1e-4 ? c.lockAngle : c.cfg.maxLockDeg * Math.PI / 180;
        // counter-steer: the front wheels turned towards where the car is going (the slip angle), as a driver catches a slide
        double beta = Math.Atan2(c.vy, Math.Max(1.0, Math.Abs(c.vx)));
        double steer = Math.Max(-1, Math.Min(1, -(delta + CounterK * beta) / lockNow));
        // the line's speed over the next stretch (the slowest point within the braking distance at ~4 g)
        double cap = double.MaxValue, reach = 4 + v * v / (2 * 35);
        for (double d = 0; d <= reach; d += track.ds)
        {
            int k = (i + (int)(d / track.ds)) % N;
            double vk = line.speed[k] * pace, vAllowed = Math.Sqrt(vk * vk + 2 * 30 * d);
            if (vAllowed < cap) cap = vAllowed;
        }
        double err = cap - v;
        double thr = Math.Max(0, Math.Min(1, err * 1.5)), brk = Math.Max(0, Math.Min(1, -err * 0.5));
        if (brk > 0.02) thr = 0;
        // a sliding rear: lift (a driver catching a slide), more the further it has stepped out
        double slip = Math.Abs(Math.Atan2(c.vy, Math.Max(1.0, Math.Abs(c.vx)))) * 180 / Math.PI;
        if (slip > 4) thr *= Math.Max(0, 1 - (slip - 4) / 6);
        if (gas >= 0) { thr = gas; brk = 0; }
        if (brake >= 0) { brk = brake; thr = 0; }
        return new CarInput(steer, thr, brk);
    }
}
