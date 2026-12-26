// PitRoad.cs — the player drives the pit entry and exit roads himself (Adi: "let me enter more inside the pit lane
// before the speed limiter", "give the control just after the pit limiter at the exit", "if I enter the pit lane road
// it should be box, not throw me out").
//
//  * One shape for the picture and the tyres: PitRoad.Edges gives the pit road's inner / outer edge (m from the
//    centreline, pit side) at track distance u. At the track it starts right at the track's edge (no grass strip
//    between, Trackside.PitRoads draws the asphalt from it) and widens out of the track over Taper m before the
//    entry / narrows back over Taper m after the exit, so the road leaves and joins the track as one surface.
//  * Entry: a car on the pit side past the track edge inside the entry road is on the pit road. That is a stop: BOX
//    is armed for him if it was not (the auto tyre pick). The player keeps the wheel and the pedals until the limiter
//    line is close; then the pit lane (PitRun, PitLane.cs) takes over and brakes to 80 km/h by the line, at most
//    LimBrake m/s^2 (~3.3 g). Back on the track before the barrier starts: no stop (BOX as he had it).
//  * BOX armed and staying on the track: no autopilot any more; a banner says where the entry is, and BOX stays
//    armed for the next lap if he misses it.
//  * Exit: the pit lane hands the car back at the exit limiter line (PitLane.limB) at 80 km/h; he drives the exit road
//    back onto the track himself.
//  * On the pit road the barriers are the road's own (pit wall, the outer edge) where the road is beyond the track's
//    wall line, the track's where the road crosses it; every tyre on the road is on clean asphalt (Track.SurfaceAt
//    knows only the circuit). Same Traffic.Wall as the track (contact, damage). Physics untouched.
//  * Cost: nothing per frame; per physics step a range test, and a few multiplies while near the pit roads.
using FormulaSim;
using UnityEngine;
using static HudPalette;

public static class PitRoad
{
    public const double Taper = 30;      // m: the road's mouth widens from nothing over this before the entry / after the exit
    public const double LimBrake = 32;   // m/s^2: the limiter's braking into the line when it takes over (~3.3 g)

    // the road's edges at track distance u (unsigned, from the centreline, on lane.side); false = no road here
    public static bool Edges(PitLane lane, double u, out double inner, out double outer)
    {
        inner = outer = 0;
        bool entry = u >= lane.sEntry - Taper && u <= lane.sA, exit = u >= lane.sB && u <= lane.sExit + Taper;
        if (!entry && !exit) return false;
        var t = lane.track;
        double hw = t.HalfWidth(lane.TrackIdx(u));
        double L = System.Math.Abs(lane.BaseLat(u));
        inner = System.Math.Max(L - PitLane.RoadIn, hw);
        outer = L + PitLane.RoadOut;
        double k = u < lane.sEntry ? (u - (lane.sEntry - Taper)) / Taper : u > lane.sExit ? (lane.sExit + Taper - u) / Taper : 1;
        if (k < 1)
        {
            outer = hw + (outer - hw) * PitLane.Smooth(k);
            outer = System.Math.Min(outer, Traffic.WallOffset(t) - 0.3); // (the mouth stays inside the track's wall line)
        }
        return outer > inner + 0.05;
    }
    // does a barrier stand between the track and the road at u? On the ramps: once the road is wholly beyond the
    // track's wall line (Trackside.PitGap leaves the barrier out where the road crosses it); along the garages: the pit wall
    public static bool Barrier(PitLane lane, double u)
    {
        if (u <= lane.sEntry || u >= lane.sExit) return false;
        if (!lane.OnRamp(u)) return true;
        double o = Traffic.WallOffset(lane.track) + 0.05;
        return System.Math.Abs(lane.BaseLat(u)) - PitLane.RoadIn >= o + 0.7;
    }
}

public partial class GameManager
{
    bool pitRoad;        // the player is on the pit entry / exit road (driving himself)
    int pitRoadPart;     // 0 entry, 1 exit
    bool pitRoadAuto;    // BOX was armed by driving onto the entry road (dropped again if he goes back on track)
    bool pitHintSaid, pitMissSaid;

    bool PitStopAllowed => PitLaneOn && pLap >= 1 && pLap < raceLaps && raceTime >= Countdown && form == null && post == null;

    // the player's track distance from the line, between track points
    double PlayerU()
    {
        var p = track.pts[idx];
        return PitLane.RelS(track, idx) + (car.x - p.x) * p.tx + (car.y - p.y) * p.ty;
    }

    // (physics step, after car.Step) the pit-road state, then the barriers: the road's own or the track's
    bool PitRoadWall()
    {
        var lane = Lane;
        if (lane == null || !PitLaneOn || idx < 0) { pitRoad = false; return Traffic.Wall(car, track.pts[idx], playerLat, wallAt); }
        double u = PlayerU(), latS = playerLat * lane.side;
        bool road = PitRoad.Edges(lane, u, out double ri, out double ro);
        if (!road && u > lane.sA && u < lane.sB) // (along the garages: the fast lane, e.g. rolling back out of the lane)
        { double L = System.Math.Abs(lane.BaseLat(u)); ri = L - PitLane.RoadIn; ro = L + PitLane.RoadOut; road = pitRoad; }
        double hw = track.HalfWidth(idx);
        PitRoadHints(lane, u);
        if (!road) { if (pitRoad && pitRoadAuto) { boxArmed = false; pitRoadAuto = false; } pitRoad = false; }
        else
        {
            bool entry = u <= lane.sA, barrier = PitRoad.Barrier(lane, u);
            if (!pitRoad && entry && !barrier && PitStopAllowed && u < lane.limA && latS > System.Math.Min(hw + 1.0, wallAt - 1.0) && latS <= ro + 0.3)
            {
                pitRoad = true; pitRoadPart = 0;
                if (!boxArmed) { boxArmed = true; pitRoadAuto = true; Flash("Boxing: " + Weather.TyreName(NextSet)); }
            }
            else if (pitRoad && !barrier && latS < hw - 0.5)
            {   // back on the track before the barrier: no stop after all (only if he had not asked for one)
                pitRoad = false;
                if (pitRoadAuto) { boxArmed = false; pitRoadAuto = false; Flash("Box cancelled"); }
            }
            else if (pitRoad && barrier && latS < ri - 2.5) pitRoad = false; // (a teleport onto the track)
            if (pitRoad && barrier)
            {   // the road between its walls: the pit wall on the track side, the outer edge
                double c = (ri + ro) * 0.5, half = (ro - ri) * 0.5 + 0.2;
                return Traffic.Wall(car, track.pts[idx], playerLat - lane.side * c, half, false);
            }
            if (pitRoad)
            {   // the road crosses the track's wall line: the far wall of the track, the road's outer edge (or the wall line)
                double hi = System.Math.Max(wallAt, ro + 0.2), c = (hi - wallAt) * 0.5;
                return Traffic.Wall(car, track.pts[idx], playerLat - lane.side * c, (hi + wallAt) * 0.5, false);
            }
        }
        return Traffic.Wall(car, track.pts[idx], playerLat, wallAt);
    }

    // banners near the entry while BOX is armed: where the entry is; missed it
    void PitRoadHints(PitLane lane, double u)
    {
        if (!boxArmed || pitRoad) { if (!boxArmed) pitHintSaid = pitMissSaid = false; return; }
        if (!pitHintSaid && u > lane.sEntry - 300 && u < lane.sEntry - 60)
        {
            pitHintSaid = true; pitMissSaid = false;
            Banner("PIT ENTRY", lane.side > 0 ? "KEEP LEFT  ·  STEER IN" : "KEEP RIGHT  ·  STEER IN", HudYellow);
        }
        else if (pitHintSaid && !pitMissSaid && u > lane.sEntry + 45 && u < lane.sEntry + 150)
        {
            pitMissSaid = true; pitHintSaid = false;
            Flash("Missed the pit entry: box next lap");
        }
    }

    // (physics step, after the walls) on the entry road near the limiter line: the pit lane takes over
    void PitRoadTakeOver()
    {
        if (!pitRoad || pitRoadPart != 0 || pRun != null || idx < 0) return;
        var lane = Lane;
        if (!PitStopAllowed) { pitRoad = false; return; }
        double u = PlayerU(), v = System.Math.Sqrt(car.vx * car.vx + car.vy * car.vy), vL = PitLane.Limiter;
        double need = v > vL ? (v * v - vL * vL) / (2 * PitRoad.LimBrake) : 0;
        if (lane.limA - u > System.Math.Max(need + 3, 8)) return;
        boxArmed = false; pitRoad = false; pitRoadAuto = false;
        pRun = new PitRun(lane, pitCrew != null ? pitCrew.PlayerBay : -1, playerPitKey, u, v, playerLat,
                          car.damage.WingsDamaged ? AiDriver.WingChange : 0);
        PitHudEnter();
    }

    // (physics step, in the lane) past the exit limiter line: the player drives again, on the exit road
    bool PitRoadHandBack(PitRun r)
    {
        if (r.phase != 2 || r.u < r.lane.limB + 2) return false;
        r.Cancel(); r.HandBack(car);
        pitRoad = true; pitRoadPart = 1; pitRoadAuto = false;
        return true;
    }

    // (SetSurface, after WheelContact) every tyre on the pit road is on clean asphalt
    void PitRoadSurface()
    {
        var lane = Lane;
        if (lane == null || idx < 0 || !PitLaneOn) return;
        double u = PlayerU();
        if (!(u > lane.sEntry - PitRoad.Taper - 6 && u < lane.sA + 6) && !(u > lane.sB - 6 && u < lane.sExit + PitRoad.Taper + 6)) return;
        var c = car.cfg; var p = track.pts[idx];
        double bw = c.wheelbase * c.frontWeight, aw = c.wheelbase - bw;
        double ch = System.Math.Cos(car.heading), sh = System.Math.Sin(car.heading);
        var def = SurfaceTable.Get(SurfaceType.Asphalt);
        for (int w = 0; w < 4; w++)
        {
            double along = w < 2 ? aw : -bw, side = (w % 2 == 0 ? 1 : -1) * c.track / 2;
            double dx = ch * along - sh * side, dy = sh * along + ch * side;
            double wl = (playerLat + dx * p.nx + dy * p.ny) * lane.side, wu = u + dx * p.tx + dy * p.ty;
            if (!PitRoad.Edges(lane, wu, out double ri, out double ro) || wl < ri - 0.05 || wl > ro + 0.05) continue;
            if (car.wType[w] == SurfaceType.Asphalt || car.wType[w] == SurfaceType.Paint) continue; // the track itself
            car.SetWheelSurface(w, SurfaceType.Asphalt, def.mu * (0.975 + 0.025 * rubber), def.roll, def.bump);
        }
    }
}
