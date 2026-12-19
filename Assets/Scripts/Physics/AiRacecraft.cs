// AiRacecraft.cs — the rivals' race craft: what a driver decides about the cars around him. AiDriver.Think calls
// Racecraft once per think (60 Hz) in place of the old "pull out / keep a gap" rule. Decisions only: the car, its
// physics and the driving controller are untouched, and with nobody within reach the driver does exactly what he did
// before (same offset decay and clamp, no speed cap), so solo laps and the trainer are unchanged.
//
// What a driver does:
//  * sees every car from 60 m behind to 160 m ahead: gap along the track, side, closing speed, braking (its
//    deceleration), and predicts where it will be over the next 1-2 s (a rival's lane from his offset and the offset
//    he is moving to; the player's from his offset from the racing line, held);
//  * never runs into the back of a car in his lane: a safe-following speed (Gipps: he can stop behind the car ahead
//    even if it brakes as hard as it can, after his own reaction time; its deceleration now is read in) — the bolder
//    the driver, the shorter his reaction margin, so the aggressive ones sit right on the gearbox. Right behind the
//    player who has just passed him and pulls away (closer than safe, not braking), he eases back to it, a lift and a
//    touch of brake, not the hard braking for every small gap that dropped him far back (Adi Dec 9);
//  * the player and the fight (Adi, Dec 10): passed by the player (level or behind a moment ago, now clear ahead) he
//    wants it back for 20 s: on his gearbox in the tow at once and no waiting before the next move (between rivals: 8 s);
//    a player 14 % or more under the line's speed and not pulling away is driven round like a slow car (was 35 %: he
//    lifted on the line and the car behind slowed with him); the defensive move against the player is made more often
//    than not (0.6 + 0.4 x aggression; one move, no late block, as before). PhysicsCheck traffic slowpl / fightback;
//  * the run and out-braking (Adi, Dec 10: "overtake as real people, with various techniques"; not in the lap-1 crowd):
//    closing fast on a straight with more speed than is safe behind the car ahead, he pulls out and goes past with it
//    (a rival 25 km/h faster lifted 15 m behind and sat there to the braking point); a car that brakes for the corner
//    well before he would (8 m and more before his own braking point) is taken up the inside on his own braking. The
//    player close behind (half a second) and closing: the battery boost against his run. PhysicsCheck Dec 10 at 36 %:
//    fightback, back ahead of a player 3.5 / 7.5 / 12.5 % down on grip 18 -> 25, 28 -> 38, 38 -> 59 %, same contacts;
//    11 races: overtakes 195 -> 240, contacts 324 -> 332 (AI-caused on the player 62 -> 36); defend: 25 -> 18 % got by;
//  * in control (Adi, Dec 12: "rivals lose control when defending and go off the track"): off his own lane by 2 m and
//    more within 6 s of driving one off the line (a defence, a fight, room left for a car), or after his own late-braking
//    mistake, he drives the arc back to his aim point at the speed that arc allows and gives up the flat-out rules until
//    he is back (AiDriver.Think: offLane); the profile's speed is the line's, and from a missed apex it put him off the
//    road at the next bend. Alone the offset is 0: never, the solo driving is as before. Closing on the player he pulls
//    out on a straight into any corner, not only one of the lap's places to pass. PhysicsCheck Dec 12 at 36 %: defend at
//    1.00, the rival off the track 16 -> 1 times, resets 11 -> 0; 11 races: resets 45 -> 13, off the track 99 -> 40 s,
//    contacts with the player 237 -> 234; solo x21: resets 15 -> 3 (the mistakes), mean best laps within 0.06 %;
//  * holds the lane he takes (Adi, Dec 12: "after holding the inside line they lose control, go outside, then slow far too
//    much to come back"): the lane he is told to drive comes back to the line at most 1.2 m ahead of the car (wound back
//    faster than the car came across, the aim point asked for an arc the car could not make); the lane's speed is planned
//    from where the car is, and where it joins the line under braking it gets the line's sideways force only (PathCap);
//    over his profile's speed with a braking zone coming (the tow, the boost) he brakes earlier (AiDriver.Think: shed);
//    the arc back from 2 m off his lane is never driven under 75 % of his speed (it braked to 45 km/h). Behind the
//    player he sits closer (reaction margin x 0.5, 0.8 m less standing gap: "too scared to come near me"). PhysicsCheck
//    Dec 12 at 36 %: defend at 1.00: slowed for the arc back 91 -> 1 s, the rival 14 m further in 40 s; fightback: back
//    ahead of a player 6 / 10 % down on grip 22 -> 32, 33 -> 48 %, within 9 m of him 2.3 -> 5.2 s a run; 11 races:
//    resets 13 -> 1, contacts 464 -> 287, AI-caused on the player 51 -> 40, passes on the player 30 -> 36;
//  * the kerbs, the lead, half a car (Adi, Dec 12: "use every bit of the track, over the kerbs"; "bolder, hold the lead,
//    leave the gap when I am half a car or more alongside"): the racing line runs the car's centre 0.7 m further in over
//    an apex kerb (RacingLine.KerbIn; the unloaded wheels ride it; 0.8 m: one more qualifying lap off its simulated time), and the aim point may follow the line there (Room).
//    The exit kerb is left alone: no lap time in it (the loaded wheels on the less grippy kerb) and half as many contacts
//    again in the pack. The defensive move against the player: 0.85 + 0.15 x aggression (was 0.6 + 0.4); with no room for
//    both, the player counts as alongside from half a car of overlap (was: any overlap). PhysicsCheck Dec 12 at 36 %:
//    solo x21 mean best laps -0.26 %, resets 4 -> 1; 22 races: overtakes 438 -> 487, cars off the track 30 -> 25 s,
//    contacts 630 -> 693, passes on the player 68 -> 66. Left out, no more passes on the player for more contacts: a shorter wait before the
//    move on him, the dive on him into any corner;
//  * in reach (Adi, Dec 13: "a rival feels slower behind me than ahead of me, not confident"; the fastest rival started
//    11th and finished 11th in 55 test races): the safe-following speed no longer assumes the car ahead may brake to a
//    stop: he slows for the corner ahead, to no less than 0.8 x its slowest speed (the player: 0.6 x), and rolls on at
//    that while the follower still brakes (FollowK). Braking to stop behind a car that stops dead held every follower
//    0.7 s back through each braking zone, on part throttle down the next straight, never in reach of a move. Passed
//    by a car, he is on its gearbox at once (a rival too, 8 s), and with the next corner 1 to 5 s away he takes its
//    inside line at once and holds it to the braking (fbIn). PhysicsCheck Dec 13 at 36 %, 11 races of 8 laps: overtakes
//    264 -> 483, passes on the player 41 -> 50, AI-caused contacts on the player 79 -> 85, all contacts 358 -> 666 (the
//    rivals among themselves, side by side far more often); fightback: back ahead of the player 30 -> 37 %, the first
//    attack after 11.7 -> 8.2 s. No help for the car stuck in the pack, left out: the battery boost earlier in the tow,
//    a dive from further back, no defending between rivals;
//  * side by side, leaves a car's width (2.4 m centre to centre) to every car with overlap, all along his path: does
//    not turn in on it, does not squeeze it on the exit, does not cut back across a car he has just passed. The player's
//    lane ahead is the nearer of his lane now and his offset along the racing line (a player keeps his lane where the
//    line moves across: Adi Dec 8, a rival turned in on him half alongside). When there is no room for both on his path
//    in the next 1.2 s, the car that is behind backs out (tucks in behind), the one ahead holds his line; against the
//    player the rival only counts as ahead while the player's front wheels are behind its rear wheels (Adi, Dec 8:
//    with more overlap the corner is the player's too, and the rival backs out when there is no room for both);
//  * under VSC / safety car: no racing, the queue's plain gap keeping as before; a stopped car is still driven round;
//  * takes a different line when the racing line is occupied: a car in his way that is clearly slower is passed on
//    whichever side has room, even in a bend. Clearly slower: stopped or crawling, or 35 % under the line's speed there
//    and not pulling away (a player lifting or stopped on the line, Adi Dec 9: they queued behind him); the room only
//    counts where he will be while I go by (SlowLook), not where the line goes far ahead of him;
//  * builds an overtake where it can work: the lap's best places to pass are its biggest braking zones after a run
//    long enough for a tow (FitGrip: passQ). Held up, he sits on the gearbox, through the slow corners too (pressure),
//    flat out in the slipstream (AiDriver: the tow's lower drag takes him over his own profile) and carries that speed
//    when he pulls out (no lifting back to his profile). He pulls out late, from close behind with the closing speed
//    the tow built (out of the tow the drag takes it back within a second), to the inside of the coming corner; round
//    the outside only when the pass is done before the braking point. Or he dives: up the inside in the last second
//    before the braking zone of a place to pass, and brakes later than his everyday profile, nearer the car's limit
//    (DiveSpeed: diveK x his braking, at most 98 % of the tyres, his own trail braking into the apex), close enough
//    that it gets him alongside; no overlap by the end of the braking: back in behind. Half a car alongside (three
//    quarters in a dive), the corner is shared: he holds his line, and an AI attacked like that gives the room (one of
//    the two always yields). Energy: Overtake Mode is saved for the straight into one of the lap's best places to pass,
//    from the exit when he still has to close into the tow, else timed to last to the braking point; the battery boost
//    only for the move itself, with a reserve kept. Switches side once (switchback) or aborts when the side closes
//    before he can get alongside, then waits before another try (no weaving);
//  * defends: one move per straight, to cover the inside before the braking zone (not when the attacker is already
//    there: no late block), no weaving; then holds the inside through the braking and into the corner to the apex
//    (Adi Dec 8; the side-by-side rule still leaves room), and back to the line. (Dec 8, PhysicsCheck 88 races at 36 %:
//    a tighter line along the inside edge gave 3 % more passes into slow corners for 12 % more contacts, and more into
//    fast ones for more cars off the track: left out);
//  * the inside covered (a defensive move, or the car ahead sitting there): the outside line instead, alongside him under
//    braking (the corner shared) or, short of that, the cutback (Adi Dec 8);
//  * the cutback (switchback, Adi Dec 7): beaten to the inside of a corner (his move covered, a dive that never got
//    alongside, given way side by side, dived on, or the car ahead sitting on the inside), he takes the corner on his own
//    line, and as the exit eases, with the run on the car that took it (slow or wide out of it) and road to finish the
//    move (a straight, or the next corner turning the same way), goes for the inside of the exit, under him. Not in the
//    lap-1 crowd. A defender who covered the inside (or passed a car up it) reads it: when that car lines the cutback up
//    (an AI planning it on him, or the player closing on the inside), he keeps the exit tight before it has any overlap,
//    at the cost of exit speed (the tighter lane's own speed: PathCap); once a corner, as often as he would defend.
//    (Dec 7, PhysicsCheck traffic race, 88 races at 36 %: the same passes and contacts as before overall; a wider
//    following margin into the corner, for the run, cost 5 % of the passes and was left out.) With a cutback planned he
//    takes the outside line through the corner, a car's width out of the other car's wake (clean air), and brakes beside
//    him with the close margin of the pressure rule while their lanes only meet at the apex (Adi Dec 8)
//  * a lane off the racing line is driven at a speed for its own curvature (an inside line is tighter and slower), so
//    a car never carries racing-line speed onto a tighter path; off the line in a bend he does not run ahead of his
//    profile, and in dirty air (the tow behind a car) he takes a bend that much slower. The path stays within the
//    track: the aim point is clamped 1 m inside the edge, as before (no gaining time across the track limits).
// Own dice (craftRng), so the driving's random sequence (lap pace, mistakes) is as before. No allocation per think.
using System;
using System.Collections.Generic;

namespace FormulaSim
{
    public partial class AiDriver
    {
        const int MaxSeen = 48, MaxBounds = 8, MaxPath = 96;
        const double Sep = 2.4;           // m, centre to centre beside another car (1.9 m wide cars, room for error)
        const double CarLen = 4.7;        // m, centre to centre nose to tail
        const double SoftT = 0.4;         // s: held by a car, back down to the safe speed over this long (AiDriver.Think)
        const double PlOverlap = 2.35;        // m, the player this far behind (centre to centre) or less: half a car alongside (Adi, Dec 12; was 3.5: his front wheels level with my rear wheels)
        const double DrsRun = 5.0;        // s: the longest straight-line run to get alongside with DRS (Racecraft, DrsPull)
        const double DiveGain = 0.45;     // share of the late-braking gain a dive really makes on the car ahead (Racecraft)
        const double DiveK0 = 1.10, DiveKA = 0.08;   // late-braking dive: braking share x (DiveK0 + DiveKA x aggression), at most 98 % of the tyres
        const double DiveApex = 1.25;                // ... down to this x the zone's slowest speed, then his own braking into the apex
        const double PassZoneQ = 0.6, OtZoneQ = 0.75; // places to pass: braking zones this good x the lap's best; Overtake Mode only into these
        // the cars seen this think (fixed arrays)
        readonly double[] sGap = new double[MaxSeen], sLat = new double[MaxSeen], sDOff = new double[MaxSeen], sDOffT = new double[MaxSeen], sV = new double[MaxSeen], sAx = new double[MaxSeen], sWing = new double[MaxSeen];
        readonly int[] sIdx = new int[MaxSeen]; readonly object[] sRef = new object[MaxSeen]; readonly bool[] sPl = new bool[MaxSeen];
        int seen;
        // cars beside (or about to be) that must be left room: index into the seen arrays and the side they are on (+1 left)
        readonly int[] bCar = new int[MaxBounds], bSide = new int[MaxBounds]; int bounds;
        readonly double[] wL = new double[2 * MaxPath], wR = new double[2 * MaxPath], sL = new double[2 * MaxPath], sR = new double[2 * MaxPath], qL = new double[2 * MaxPath], qR = new double[2 * MaxPath], pDev = new double[MaxPath], pX = new double[MaxPath], pY = new double[MaxPath], lX = new double[MaxPath], lY = new double[MaxPath];
        Random craftRng;
        int[] nextBrake, nextCorner; sbyte[] cornerSgn;
        double muLat = -1;                // lateral grip this driver uses at the cornering limit of his profile (FitGrip)
        int mode;                         // 0 free, 1 attacking atkRef on side atkSide, 2 defending (holding defOff)
        int atkSide, atkSwitch, lastSide; object atkRef; double atkT, heldT, defOff, atkCool = -99, lastSideT = -99; bool defDone;
        int defSide; double defT; bool defCorner;   // the defended corner: its inside (+1 left), since when; braking for it or in it now
        object passedBy, passedCar; double passedByT = -99, passedCarT = -99;
        double plLevelT = -99;            // when the player was last level with me or behind (within sight)
        const double FightBack = 8, FightBackPl = 20;   // s after being passed: straight back at him (a rival / the player)
        const double RunW = 1.5, RunT = 1.5;   // the run: closing this fast (m/s) with this long (s) to the braking point
        const double EarlyAx = -4, EarlyM = 8, EarlyDv = 1.0, EarlyGap = 10;   // out-braking: he brakes this hard (m/s^2) where my own speed is this much (m/s) over the safe one, from this close (m, plus a car length)
        const double DefPl = 0.85;        // the defensive move against the player: this often for the calmest driver, always for the boldest (Adi, Dec 12: "hold the lead"; was 0.6)
        const double SlowPl = 0.86;       // the player this far under the line's speed there (not pulling away) is driven round like a slow car (Adi, Dec 10: lifting on the line, the car behind slowed with him)
        // the cutback planned: on the car cbRef, for the corner whose braking zone ends at cbEnd (or cbEnd = where he was,
        // already in it), cutting under on its inside cbSide; atkCut: the attack now is one (a failed one keeps the straight's attack)
        object cbRef; int cbEnd = -1, cbSide; double cbT = -99; bool atkCut, atkFb; double atkBlockT;
        // its defence: the car exRef to keep out of the inside (exSide) of the exit of the corner he covered or passed it
        // into; exOn: the exit kept tight now (since exOnT); exDone: decided for this corner
        object exRef; int exSide; double exT = -99, exOnT = -99; bool exOn, exDone;
        object capRef;                    // this think: the car whose safe-following speed caps mine (null: none)
        // this think: the traffic speed cap only needs easing back to (0: the car ahead, or the one I back out behind, pulls
        // away and is not braking; AiDriver.Think lifts and brakes gently, SoftT), or more deceleration (m/s^2) on top;
        // -1: brake on the speed error as before (Adi Dec 9: right behind the player who had just passed it, a rival braked
        // hard for every small gap and fell far back)
        double capDec = -1;
        bool atkSlow;                     // the attack is round a car far slower than the road there (stopped, crawling)
        public int cutbacksPlanned, cutbacksMade, cutbackPasses, exitCovers;   // cutbacks planned / tried / passes made, exits covered (diagnostics)
        double pathCap = double.MaxValue, laneRate = 2.2;
        const double LaneLead = 1.2;      // m: the lane he is told to drive comes back towards the line at most this far ahead of the car (Racecraft)
        // behind a rival too, not only the player (Adi Dec 19, the Catalunya duel: 235 km/h in his tow against a plan of 242):
        // flat out in the tow, at least RivalChaseGap m off his gearbox (1.5 m as for the player: 34 % more contacts in the races)
        public static bool RivalChase = true; const double RivalChaseGap = 3.0;
        const double ChaseLead = 1.5, ChaseGap = 1.5, ChaseK = 0.5;   // behind the player on a straight (s to my next braking zone, m behind his tail, 1/s)
        const double PlTr = 0.5, PlS0 = 0.8;   // behind the player: his reaction margin x this, the standing gap less this (m)
        bool held;                        // this think: held below his own speed by a car in his lane
        bool prepPass;                    // this think: lining up a pass on the straight (closing up in the tow)
        // the braking zones of his own profile (FitGrip): for every point the end of the next one (the first point past
        // it), how good a place to pass it is (the speed it sheds, less when the run before it is short) and its corner's
        // inside (+1 left)
        int[] zoneEnd, zoneStart; float[] passQ; sbyte[] zoneSgn; double passQMax = 1;   // zoneStart: by zone end
        double diveK = 1;                 // a late-braking dive's braking share over his own (AiDriver constructor)
        bool diveOn; int diveEnd = -1;    // diving up the inside into the braking zone that ends at diveEnd
        bool ersAttack, ersPush;          // this think: Overtake Mode on the attack straight; the battery boost for the pass
        bool ersDefPl;                    // this think: the player is close behind and closing (he defends with the battery too)
        bool ersVsPlayer;                 // this think: the car he is attacking is the player (Adi: rivals use boost / OT on him)
        public int overtakesMade, defMoves, divesMade, attacksMade;   // completed passes, defensive moves, dives, attacks (diagnostics)
        const double TowReach = 45, TowOff = 2.5, TowLead = 3.0, TowCurv = 0.0015;   // into the tow: this close behind (m), him this far off the racing line at most (m)
        const double FollowK = 0.8, FollowKPl = 0.6;   // the car ahead is expected to keep at least this share of the coming corner's slowest speed (a rival / the player)
        public readonly int[] attackEnds = new int[6];   // how attacks ended: 0 past him, 1 door closed, 2 not gaining, 3 dive without overlap, 4 gave way, 5 lost sight
        public int CraftMode => mode;
        int dbgWhy; double dbgBrake, dbgGap, dbgZ;   // the test tools' read-out: why the last attack started, the braking point then; the attack gap and zone end now
        // for the test tools only (allocates): the race craft's state now
        public string CraftDebug => $"{(mistakeT > 0 ? $"MIS {mistakeT:F2} " : "")}mode {mode}{(mode == 1 ? $"[{dbgWhy} {dbgBrake:F0} g {dbgGap:F1} z {dbgZ:F0}]" : "")}{(diveOn ? " DIVE" : "")}{(atkCut && mode == 1 ? " CUT" : "")}{(cbRef != null ? " cb" : "")}{(exOn ? " EXIT" : "")} side {atkSide} held {heldT:F2} cap {(speedCap > 1e6 ? -1 : speedCap * 3.6):F0} path {(pathCap > 1e6 ? -1 : pathCap * 3.6):F0} off {offset:F2}/{offsetTarget:F2} seen {seen} bounds {bounds}{(ersAttack ? " OT" : "")}{(ersPush ? " PUSH" : "")}{(car.otArmed ? " arm" : "")}{(car.otOn ? " otOn" : "")}{(car.otActive ? " otA" : "")} otLeft {car.OtLeft / 1e6:F2}{(car.boostActive ? " bA" : "")} soc {car.ersEnergy / car.cfg.ersCapacity:F2}";

        // safe deceleration a car can count on at speed v (m/s^2): about 1.5 g slow, 4.8 g at 290 km/h
        static double ACap(double v) => 9.81 * (1.5 + 3.3 * Math.Min(1, v * v / 6400));
        // ... that is the real car's (the Premier car at full downforce). A car with less grip or downforce (the game's 36 %
        // for every car, the Challenger and Rookie cars) stops that much shorter: x its mu (g + q clA / m) over the real
        // car's, q = rho / 2 v^2 (Dec 5: the race craft counted on the real car's braking at 36 %, and ran into the cars
        // ahead; 1 for the real car, so its traffic is as before)
        static readonly CarConfig RefCar = new CarConfig();
        double ACapMe(double v)
        {
            double q = 0.6125 * v * v; var c = car.cfg;
            return ACap(v) * GripNow() * (c.mu * (9.81 + q * c.clA / c.mass)) / (RefCar.mu * (9.81 + q * RefCar.clA / RefCar.mass));
        }
        // ... and x the grip his tyres have now (Dec 13, the wet: 3 x the dry's rear-end bumps in a pack): the game's wet
        // factor of the set fitted (wetGrip; the game's rain is not in cfg.mu) and the tyre temperature's share (colder in
        // the rain, FormulaCar's own formula on the colder axle)
        public double wetGrip = 1;
        double GripNow()
        {
            if (double.IsNaN(car.tyreTF)) return wetGrip;
            var cd = CompoundTable.Get(car.cfg.compound); double e = (Math.Min(car.tyreTF, car.tyreTR) - cd.opt) / cd.window;
            return wetGrip * (e >= 0 ? 1 : Math.Max(0.75, 1 - car.cfg.tyreLoss * e * e));
        }

        // DRS (Rookie / Challenger cars, AiDriver OvertakeRule.Drs): armed, against seen car c whose wing is shut, the extra
        // pull of my open wing out of the tow (m/s^2: the drag it saves at v over my mass); 0 otherwise
        double DrsPull(double v, int c)
        {
            var cf = car.cfg;
            if (c < 0 || !car.otArmed || cf.ersPower > 0 || sWing[c] > 0.5 || cf.cdAX >= cf.cdA) return 0;
            return 0.6125 * v * v * (cf.cdA - cf.cdAX) / cf.mass;
        }

        // a clearly faster rival (his pace rating YieldD and more over mine: another class of car and driver): no defensive
        // move and no fight back against him, it only costs both time (1 = race him as anyone, 0 = let him go)
        const double YieldD = 0.08;
        double PaceYield(object o) => o is AiDriver od && od.who.pace - who.pace >= YieldD ? 0 : 1;

        // the speed profile at point i (as Think's V)
        double SpeedAt(int i) => speedFull == null ? speed[i] : speed[i] + (speedFull[i] - speed[i]) * (double.IsNaN(car.fuel) ? 1 : Clamp(car.fuel / car.cfg.fuelStart, 0, 1));

        // the speed at point i of a late-braking dive: the braking zone at diveK x his own deceleration down to 1.25 x the
        // zone's slowest speed, then his own profile into the corner (so the turn-in and the trail braking are his usual
        // ones; only the straight-line part, where the tyres have the most to give, brakes later)
        // Before the zone (on the straight) it is the zone's braking curve carried back at its first deceleration, so a car
        // carried over its profile by the tow still brakes later than it would.
        double DiveSpeed(int i)
        {
            double vi = SpeedAt(i); if (zoneEnd[i] != diveEnd) return vi;   // only the braking zone of the dive
            int N = track.N, st = zoneStart[diveEnd], dSt = (st - i + N) % N, dEnd = (diveEnd - i + N) % N;
            if (dSt < dEnd && dSt > 0)
            {
                double v0 = SpeedAt(st), v1 = SpeedAt((st + 1) % N), a0 = Math.Max(0, (v0 * v0 - v1 * v1) / (2 * track.ds));
                vi = Math.Sqrt(v0 * v0 + 2 * a0 * dSt * track.ds);
            }
            double ve = SpeedAt(diveEnd), d2 = vi * vi - DiveApex * DiveApex * ve * ve;
            return d2 <= 0 ? vi : Math.Sqrt(vi * vi + (diveK - 1) * d2);
        }

        void SeeCar(int oIdx, double oLat, FormulaCar oc, double dOff, double dOffT, object who0, bool isPl, bool racing)
        {
            int N = track.N;
            int d = oIdx - idx; if (d > N / 2) d -= N; else if (d < -N / 2) d += N;
            double gap = d * track.ds;
            if (gap > 1.5 && gap < aheadGap) aheadGap = gap; else if (gap < -1.5 && -gap < behindGap) behindGap = -gap;
            if (!racing || gap < -60 || gap > 160 || seen >= MaxSeen) return;
            int k = seen++;
            sGap[k] = gap; sLat[k] = oLat; sDOff[k] = dOff; sDOffT[k] = dOffT; sIdx[k] = oIdx; sRef[k] = who0; sPl[k] = isPl;
            sV[k] = Math.Sqrt(oc.vx * oc.vx + oc.vy * oc.vy); sAx[k] = oc.ax; sWing[k] = oc.aeroX;
        }

        // predicted lateral (m from the centreline) of seen car c at track point j, tau s from now
        double LatOf(int c, int j, double tau)
        {
            double d = sDOff[c] + Clamp(sDOffT[c] - sDOff[c], -2.5 * tau, 2.5 * tau), hw = track.HalfWidth(j) - 0.9;
            return Clamp(line.off[j] + d, -hw, hw);
        }

        // the same as a bound for this car, seen car c on its side sgn (+1: he is on my left). The player is not an AI
        // driving a lane parallel to the racing line: he may keep his lane (his lateral now) where the line moves across,
        // so the nearer of the two to me (Adi, Dec 8: half alongside him, a rival turned in on him for the racing line)
        double LatNear(int c, int j, double tau, int sgn)
        {
            double L = LatOf(c, j, tau);
            if (!sPl[c]) return L;
            double hw = track.HalfWidth(j) - 0.9, h = Clamp(sLat[c], -hw, hw);
            return sgn > 0 ? Math.Min(L, h) : Math.Max(L, h);
        }

        // the room the cars beside leave at point j (tau s ahead): lo..hi for this car's centre (lo > hi: no room)
        void BoundsAt(int j, double tau, double room, out double lo, out double hi)
        {
            lo = -room; hi = room;
            for (int b = 0; b < bounds; b++)
            {
                double Lc = LatNear(bCar[b], j, tau, bSide[b]);
                if (bSide[b] > 0) hi = Math.Min(hi, Lc - Sep); else lo = Math.Max(lo, Lc + Sep);
            }
        }
        double ApplyBounds(int j, double L, double tau, double room)
        {
            BoundsAt(j, tau, room, out double lo, out double hi);
            if (lo > hi) return Clamp(0.5 * (lo + hi), -room, room);
            return Clamp(L, lo, hi);
        }

        // our planned offset from the line tau s from now
        double OffPlan(double tau) => offset + Clamp(offsetTarget - offset, -laneRate * tau, laneRate * tau);

        // Is there room for this car on side sgn (+1 left) of seen car c over the next `dist` m (2.6 m beside his
        // predicted lane, inside the track, no third car there)? Returns the least slack (m; < 0: no room).
        double SideRoom(int c, int sgn, double v, double dist)
        {
            int N = track.N, st = Math.Max(2, (int)Math.Round(8 / track.ds)), n = (int)(dist / (st * track.ds)) + 1;
            double slack = 1e9;
            for (int k = 0; k <= n; k++)
            {
                int j = (sIdx[c] + k * st) % N; double tau = k * st * track.ds / Math.Max(8, v);
                double room = Room(j), mine = LatOf(c, j, tau) + sgn * 2.6;
                slack = Math.Min(slack, room - sgn * mine);
            }
            // another car already in that lane, beside or just ahead
            for (int o = 0; o < seen; o++)
            {
                if (o == c || sGap[o] < -6 || sGap[o] > sGap[c] + 25) continue;
                double mine = sLat[c] + sgn * 2.6;
                if (Math.Abs(sLat[o] - mine) < 2.2 && (sLat[o] - sLat[c]) * sgn > 0.8) slack = Math.Min(slack, -1);
            }
            return slack;
        }

        // How far ahead of the car being attacked the lane must stay open: to the end of the straight (the braking
        // zone, where the line swings across to the outside) or the turn-in, whichever comes first; 40 m at least
        static double AttackLook(double g, double v, double brakeDist, double cornerDist)
        {
            double end = Math.Min(brakeDist + 40, cornerDist) - g;
            if (end > 1e8) end = Math.Max(200, v * 5) - g;
            return Clamp(end, Math.Min(40, Math.Max(10, cornerDist - g)), 600);
        }

        // Going round seen car c, far slower than the road (gap g, closing speed w): how far on from him the room beside him
        // must stay open, the road he covers until I am past him, closing at least at half the difference my own pace
        // here makes (a car held behind him at his speed pulls out and goes), 20 m at least
        double SlowLook(int c, double g, double v, double w)
        {
            double wP = Math.Max(Math.Max(w, 0.5 * (SpeedAt(idx) - sV[c])), 1);
            return Math.Max(20, sV[c] * (Math.Max(0, g) + CarLen + 2) / wP + CarLen + 8);
        }

        // Signed Menger curvature through three points
        static double Curv3(double ax, double ay, double bx, double by, double cx, double cy)
        {
            double abx = bx - ax, aby = by - ay, bcx = cx - bx, bcy = cy - by, cax = ax - cx, cay = ay - cy;
            double den = Math.Sqrt((abx * abx + aby * aby) * (bcx * bcx + bcy * bcy) * (cax * cax + cay * cay));
            return den < 1e-9 ? 0 : 2 * (abx * bcy - aby * bcx) / den;
        }

        // The race craft for this think. Returns false when nobody is within reach: the caller then drives as before.
        // Sets speedCap (cars ahead / backing out), pathCap (own lane's curvature), offsetTarget and laneRate.
        bool Racecraft(double dt, double v, bool straight, bool noPass, bool blueFlag, IList<AiDriver> others, FormulaCar player, int playerIdx, double playerLateral, double simTime)
        {
            int N = track.N; seen = 0; bounds = 0; pathCap = double.MaxValue; laneRate = 2.2; held = false; prepPass = false; ersAttack = ersPush = ersVsPlayer = ersDefPl = false; capRef = null;
            bool racing = pit == null;
            if (others != null) for (int i = 0; i < others.Count; i++) { var o = others[i]; if (o != this && o.idx >= 0) SeeCar(o.idx, o.lateral, o.car, o.offset, o.offsetTarget, o, false, racing && !o.InPit); }
            if (player != null && playerIdx >= 0)
            {
                double dp = playerLateral - line.off[playerIdx]; int s0 = seen; SeeCar(playerIdx, playerLateral, player, dp, dp, player, true, racing);
                // the player has just passed me (he was level or behind a moment ago, now clear ahead): I want it back
                // (Adi, Dec 10: a rival passed by the player fell back instead of fighting; between rivals: passedBy below)
                if (seen > s0 && racing)
                {
                    double pg = sGap[s0];
                    // the player close behind (half a second) and closing: the battery boost against his run (AiDriver.ErsButtons)
                    ersDefPl = pg < -CarLen * 0.5 && pg > -Math.Max(12, 0.5 * v) && sV[s0] - v > 0.5;
                    if (pg < 1.0) plLevelT = simTime;
                    else if (pg > CarLen + 1.0 && pg < 40 && simTime - plLevelT < 2.5) { passedBy = player; passedByT = simTime; plLevelT = -99; }
                }
            }
            if (seen == 0) { mode = 0; atkRef = null; heldT = 0; diveOn = false; cbRef = null; exOn = false; return false; }

            // ---- the road ahead: braking zone and the next corner (side of its inside) ----
            // (precomputed per track point by FitGrip: points to the next braking zone and the next bend, the bend's side)
            double brakeDist = 1e9, cornerDist = 1e9; int cornerSign = 0;
            {
                double scan = Math.Max(200, v * 5);
                double dC = nextCorner[idx] * track.ds, dB = nextBrake[idx] * track.ds;
                if (dC <= scan) { cornerDist = dC; cornerSign = cornerSgn[idx]; }
                if (dB <= Math.Min(scan, dC)) brakeDist = dB;
            }
            bool inCorner = Math.Abs(line.curv[idx]) > 0.006, inBend = Math.Abs(line.curv[idx]) > 0.004;
            if (inCorner) defDone = false;   // a new straight, a new defensive move
            int ip = (idx + (int)Math.Round(tune.preview * v / track.ds)) % N;
            double vFree = SpeedAt(ip) * lapPace;
            // the next braking zone of his own profile: where it ends (the apex side), whether it is one of the lap's best
            // places to pass (the biggest braking zones after a run long enough to build a tow), its inside; and the time
            // to the braking point
            int zE = zoneEnd[idx], zSide = zoneSgn[idx];
            double zDist = ((zE - idx + N) % N) * track.ds, tBrake = brakeDist < 1e8 ? brakeDist / Math.Max(10, v) : 1e9;
            bool passZone = PassZone(idx);
            // his own braking point for it (0 once braking), and the braking length left; braking later than he does
            // gains about that x (1 - 1 / diveK) (plus what he closes before it)
            int zSt = zoneStart[zE]; double zsDist = ((zSt - idx + N) % N) * track.ds;
            double ownBrake = zsDist < zDist ? zsDist : 0;
            double brakeLen = zDist - ownBrake;
            // the corner before the straight into a place to pass (braking for it or turning in): the exit set-up
            bool setupCorner = line.phase[idx] <= 0 && (line.phase[idx] < 0 ? passQ[zE] : passQ[idx]) >= 0.5 * passQMax;
            // (the late braking gains about DiveGain of that on the car ahead: he brakes late as well, and the inside lane
            // is tighter. Dec 5, PhysicsCheck DIVELOG at 36 %: dives from 14-25 m back gained ~10 m and 6 of 104 got
            // alongside; the rest ended half alongside on the inside at the turn-in, gave way there and rubbed wheels)
            double diveReach = CarLen * 0.6 + DiveGain * brakeLen * (1 - 1 / diveK);
            int atkC = -1;
            if (mode == 1) { for (int c = 0; c < seen; c++) if (sRef[c] == atkRef) atkC = c; if (atkC < 0 || ((noPass || blueFlag) && sV[atkC] > 8)) { mode = 0; atkRef = null; atkC = -1; attackEnds[5]++; } }
            if (mode != 1) diveOn = false;
            // a cutback plan lapses once its exit is behind (250 m past the apex, or braking for the next corner), or he is gone
            int cbC = -1;
            if (cbRef != null)
            {
                for (int c = 0; c < seen; c++) if (sRef[c] == cbRef) cbC = c;
                int past = (idx - cbEnd + N) % N;   // points past the end of its braking zone (over N / 2: still before it)
                bool exitOver = past < N / 2 && (past * track.ds > 350 || (past > 0 && line.phase[idx] < 0));
                if (cbC < 0 || simTime - cbT > 15 || exitOver || mode == 1 || noPass || blueFlag) { cbRef = null; cbC = -1; }
            }

            // in his tow on a straight, lining up a pass (up to a second before the braking point: no running into the
            // back of a car that brakes early)
            prepPass = heldT > 0.25 + 0.6 * (1 - who.aggression) && line.phase[idx] > 0 && !inBend && brakeDist > v * 1.0;
            // ---- every car: lane, overlap, safe following ----
            double tr = 0.10 + 0.15 * (1 - who.aggression);   // reaction margin: the bold sit closer
            int capCar = -1;
            for (int c = 0; c < seen; c++)
            {
                double gap = sGap[c], side = sLat[c] - lateral, vo = sV[c], w = v - vo;
                // beside, or about to be within 0.7 s: must be left a car's width all along the path
                double front = CarLen + 0.5 * Math.Max(0, w), back = -(CarLen + 0.5 * Math.Max(0, -w));
                if (sRef[c] == passedCar && simTime - passedCarT < 4) back = Math.Min(back, -(5.5 + 0.06 * v));  // just passed him: no cutting back across his nose
                // (overlapping already, a car squeezed closer than 1.5 m still has his side: room for him, not a turn into him)
                bool along = (Math.Abs(side) >= 1.5 || (Math.Abs(side) >= 0.6 && Math.Abs(gap) < CarLen)) && gap < front && gap > back;
                if (!along && Math.Abs(side) >= 1.5)
                    for (double tau = 0.35; tau <= 0.71 && !along; tau += 0.35) { double g2 = gap - w * tau; if (g2 < CarLen && g2 > -CarLen) along = true; }
                if (along && bounds < MaxBounds) { bCar[bounds] = c; bSide[bounds] = side > 0 ? 1 : -1; bounds++; }
                if (gap <= 0) continue;
                if (noPass)
                {
                    // neutralised (VSC / safety car): the queue's plain gap keeping, as before (string-stable, the race
                    // control closes the queue up; no racing)
                    if (gap <= 1.5 || Math.Abs(side) > 2.2) continue;
                    double safeQ = 6.5 + (0.16 - 0.07 * who.aggression) * v + Math.Max(0, w) * 0.6;
                    if (gap < safeQ) { double cq = vo - (safeQ - gap) * 0.6; if (cq < speedCap) { speedCap = cq; capCar = c; capDec = -1; } }
                    continue;
                }
                // ahead: in my lane when we meet (or now)? (diving up his inside: when he would be in it within 0.6 s; further
                // on the room beside him is the side-by-side rule's, below)
                double tauM = Clamp((gap - 5) / Math.Max(0.5, w), 0, diveOn && c == atkC ? 0.6 : 1.5);
                int jo = (sIdx[c] + (int)Math.Round(vo * tauM / track.ds)) % N;
                double roomJ = Room(jo), lme = Clamp(line.off[jo] + OffPlan(tauM), -roomJ, roomJ);
                bool inLane = Math.Abs(side) < 2.1 || Math.Abs(LatOf(c, jo, tauM) - lme) < 2.1;
                // pulling out to pass him: out of his lane before the nose reaches his gearbox (at the lane rate, with a
                // margin) and clear of him further on: no braking behind him for it
                if (inLane && mode == 1 && c == atkC && Math.Abs(LatOf(c, jo, tauM) - lme) >= 2.3 && (offsetTarget - offset) * atkSide > 0.3
                    && gap - CarLen - 1.0 > Math.Max(0, w) * (2.1 - Math.Abs(side)) / (atkCut && inBend ? 1.2 : 2.5)) inLane = false;   // (a cutback's lane change in the bend is the slow one)
                if (!inLane || (Math.Abs(side) >= 1.9 && gap < 6)) continue;
                // safe-following speed (Gipps): stop behind him even if he brakes as hard as he can, after my reaction
                // (a car braking harder than that already: assume he keeps it up)
                // (the player who has just passed me: on his gearbox at once, in his tow for the fight back)
                bool fbP = sPl[c] && sRef[c] == passedBy && simTime - passedByT < FightBackPl && !noPass && !blueFlag && (lap >= 2 || seen <= 2);
                bool fbR = !sPl[c] && sRef[c] == passedBy && simTime - passedByT < FightBack && !noPass && !blueFlag && (lap >= 2 || seen <= 2);   // a rival who has just passed me: on his gearbox too (Adi, Dec 13)
                double s0 = 5.3 + 0.02 * v, voE = vo, trC = fbP || fbR || heldT > 0.25 + (1 - who.aggression) ? tr * 0.7 : tr;
                if (sPl[c] && (lap >= 2 || seen <= 2) && !noPass && !blueFlag) { trC *= PlTr; s0 -= PlS0; }   // the player: closer on his gearbox (Adi Dec 12: "too scared to come near me")   // ready to pass: right on his gearbox
                // lining up a pass on a straight (no braking for 1 s): close right up in his tow to slingshot out of it
                if (prepPass && !noPass && !blueFlag) { trC = Math.Min(trC, 0.04 + 0.04 * (1 - who.aggression)); s0 = CarLen + 1.5; }
                // pressure: held up for a while, on his gearbox round the slow corners too (in the fast ones his dirty
                // air keeps him back anyway); not under braking (his everyday margin there: a queue braking into a
                // hairpin concertinas), and still a safe following speed. Not round the corner before the straight to
                // pass on: there his everyday margin, his own line and exit (the exit set-up: a run out of it into the
                // tow, rather than stuck behind him through it)
                else if (!noPass && !blueFlag && heldT > 0.5 + 1.0 * (1 - who.aggression) && line.phase[idx] == 0 && v < 50 && sAx[c] > -4 && !setupCorner)
                { trC = Math.Min(trC, 0.05 + 0.05 * (1 - who.aggression)); s0 = Math.Min(s0, CarLen + 1.5 + 0.01 * v); }
                // the car I mean to cut back on, beside my lane now (he took the inside) and only meeting my line at the apex:
                // braking on my own line beside him, close enough for the run on the exit (still a safe stop behind him)
                if (c == cbC && (Math.Abs(side) >= 2.1 || line.phase[idx] >= 0) && (lap >= 2 || seen <= 2))
                { trC = Math.Min(trC, 0.05 + 0.05 * (1 - who.aggression)); s0 = Math.Min(s0, CarLen + 1.5 + 0.01 * v); }
                double aL = Math.Max(ACapMe(vo), -sAx[c] * 1.05), aF = ACapMe(v), roomS = gap - s0 + voE * voE / (2 * aL);
                // he does not brake to a stop (Dec 13): he slows for the corner ahead, to no less than FollowK x its slowest
                // speed (or x his speed now), and rolls on at that while I still brake. Braking to a stop behind a car that
                // may stop dead kept a faster car 0.7 s back through every braking zone, never in reach of a move
                double fk = lap < 2 && seen > 2 ? 0 : sPl[c] ? FollowKPl : FollowK;
                if (fk > 0 && vo > 12 && sAx[c] > -1.2 * aL)
                {
                    double vT = fk * Math.Min(vo, SpeedAt(zoneEnd[sIdx[c]]));
                    if (vT < v) roomS += vT * vT / (2 * aF) - vT * vT / (2 * aL) + vT * Math.Max(0, trC + (v - vT) / aF - (vo - vT) / aL);
                }
                double vs = roomS <= 0 ? 0 : aF * (-trC + Math.Sqrt(trC * trC + 2 * roomS / aF));
                // Adi, Dec 13 ("I pass a rival and take the line in front of him: he slows down"; PhysicsCheck fightback,
                // CUTIN=7: in the 2 s after, the rival lifted in 36 % of the accelerating parts, capped at 230 km/h 8 m behind
                // a player doing 234). The player ahead in my lane on a straight, not braking, no braking zone for me within
                // ChaseLead s: his speed is safe at ChaseGap behind his gearbox, and a little more while further back, so I
                // stay flat out in his tow. He brakes, or a braking zone comes: the safe-following speed as before.
                bool chase = (sPl[c] || RivalChase) && (lap >= 2 || seen <= 2) && !noPass && !blueFlag && sAx[c] > -2 && gap > CarLen + 1.0 && brakeDist > v * ChaseLead;
                if (chase) vs = Math.Max(vs, vo + ChaseK * (gap - CarLen - (sPl[c] ? ChaseGap : RivalChaseGap)));
                if (vs < speedCap)
                {
                    chaseFlat = chase;
                    // the player just ahead, closer than safe but pulling away and not braking (he has just passed me):
                    // ease back, a lift and a touch of brake (AiDriver: SoftT), not the hard braking for a car I am running
                    // into. Only him and not in the lap-1 crowd (PhysicsCheck Dec 9: for every car, or when closing too,
                    // 20-50 % more contacts in the races)
                    speedCap = vs; capCar = c; capDec = sPl[c] && (lap >= 2 || seen <= 2) && w <= 0.5 && sAx[c] > -2 && gap > CarLen + 1.0 ? 0 : -1;
                }
            }
            // held up: the car in my lane keeps me below my own pace (or I am closing on him fast)
            if (capCar >= 0 && (speedCap < vFree - 0.5 || (sGap[capCar] < 30 && v - sV[capCar] > 0.5))) heldT += dt;
            else heldT = Math.Max(0, heldT - 0.5 * dt);
            capRef = capCar >= 0 ? sRef[capCar] : null;

            // ---- overtaking ----
            if (mode == 1)
            {
                atkT += dt; double g = sGap[atkC], w = v - sV[atkC];
                dbgGap = g; dbgZ = zDist;
                if (g < -(CarLen + 1.0))
                {
                    // past him: done. He will want it back.
                    overtakesMade++; attackEnds[0]++; passedCar = atkRef; passedCarT = simTime; if (atkCut) cutbackPasses++;
                    if (atkRef is AiDriver od) { od.passedBy = this; od.passedByT = simTime; }
                    // passed up the inside into a corner: he will try to cut back under on its exit (exit cover, below)
                    if (zSide != 0 && atkSide == zSide && (line.phase[idx] <= 0 || brakeDist < v)) { exRef = atkRef; exSide = zSide; exT = simTime; exDone = false; }
                    mode = 0; atkRef = null; heldT = 0; diveOn = false;
                }
                else
                {
                    // a late-braking dive: on his inside, into the braking zone, close enough that braking later than he
                    // does (at the car's limit: DiveSpeed) puts the nose alongside before the turn-in
                    if (diveOn && zE != diveEnd) diveOn = false;   // that braking zone is behind
                    bool inside = zSide != 0 && atkSide == zSide && (lateral - sLat[atkC]) * atkSide > 1.6;
                    if (diveOn && ownBrake > v * 1.5) diveOn = false;   // not his braking zone yet after all
                    if (!diveOn && inside && ownBrake < Math.Max(25, v * 0.45) && brakeLen > 30 && g < diveReach + Math.Max(0, w) * Math.Min(ownBrake / Math.Max(10, v), 1) && g > -CarLen)
                    { diveOn = true; diveEnd = zE; divesMade++; }
                    if (diveOn && g > CarLen * 0.9 && zDist < Math.Max(30, 0.4 * v))
                    {
                        // no overlap by the end of the braking: no dive up the inside, back in behind him
                        PlanCutback(atkRef, diveEnd, zSide, simTime);
                        diveOn = false; mode = 0; atkRef = null; heldT = 0.5 * heldT; atkCool = simTime + 2; attackEnds[3]++;
                    }
                    else
                    {
                        // the door: open as far as he goes until my nose is alongside him (at the closing speed now), not
                        // where his line swings across later on (by then I am beside him, and the side-by-side rule holds)
                        double look = AttackLook(g, v, brakeDist, cornerDist);
                        look = Math.Max(20, Math.Min(look, sV[atkC] * (Math.Max(0, g - CarLen * 0.5) / Math.Max(0.5, w) + 0.5)));
                        if (atkSlow) look = Math.Min(look, SlowLook(atkC, g, v, w));
                        double slack = SideRoom(atkC, atkSide, v, look);
                        // he moved across with me and sits in front of my new lane (his one defensive move): held behind him
                        // there for a quarter of a second, the other side at once (it is open now, and he may not move again)
                        if (capRef == atkRef && speedCap < v - 0.5 && !diveOn) atkBlockT += dt; else atkBlockT = 0;
                        bool blocked = atkBlockT > 0.25 && atkSwitch == 0 && brakeDist > v * 0.8;
                        if ((slack < -0.3 || blocked) && g > 2.0 && atkT > 0.4 && !diveOn)
                        {
                            // the door closed before I had half a car alongside: switch side once (switchback), else tuck in
                            if (atkSwitch == 0 && !inBend && !diveOn && SideRoom(atkC, -atkSide, v, look) > 0.2) { atkSide = -atkSide; atkSwitch = 1; atkT = 0; }
                            else
                            {
                                // the inside of the coming corner shut: a cutback on him there instead
                                if (zSide != 0 && atkSide == zSide && brakeDist < v * 2.0) PlanCutback(atkRef, zE, zSide, simTime);
                                mode = 0; atkRef = null; heldT = 0; atkCool = simTime + (atkCut ? 0.5 : 3); diveOn = false; attackEnds[1]++;
                            }
                        }
                        // not getting there (pulled out of the tow and not gaining): back in line for the next chance
                        else if (!diveOn && ((atkT > 2.5 && !atkFb && g > CarLen + 1 && w + DrsPull(v, atkC) * 1.5 < 0.2 && brakeDist > v * 1.6) || (atkT > 7 && g > 3))) { mode = 0; atkRef = null; heldT = 0.5 * heldT; atkCool = simTime + (atkCut ? 0.5 : 3); attackEnds[2]++; }
                    }
                }
            }
            // the car ahead sits on the inside of the coming corner (his line, a defensive move, the player there), and I
            // am racing him: no way up the inside, so a cutback on him
            if (mode == 0 && cbRef == null && !noPass && !blueFlag && zSide != 0 && brakeDist < v * 1.2 && heldT > 0.3)
                for (int c = 0; c < seen; c++)
                {
                    double g = sGap[c]; if (g < CarLen || g > Math.Max(20, 0.5 * v)) continue;
                    if ((sLat[c] - line.off[sIdx[c]]) * zSide > 1.5 && (sLat[c] - lateral) * zSide > 1.0) { PlanCutback(sRef[c], zE, zSide, simTime); cbC = c; break; }
                }
            // the cutback itself: past the apex, on the throttle, with the run on him (or right on him), for the inside of
            // the exit under him, when there is room there and road to finish it: a straight after the exit, or the next
            // corner turning the same way (the cutback then has its inside). Not in the lap-1 crowd.
            if (cbC >= 0 && cbRef != null && mode != 1 && !noPass && !blueFlag && ((idx - cbEnd + N) % N) < N / 2 && line.phase[idx] > 0
                && Math.Abs(line.curv[idx]) < 0.006 && (lap >= 2 || seen <= 2) && (brakeDist > Math.Max(80, v * 2.5) || zSide == cbSide))
            {
                // (once the exit eases: the inside lane in the tight part of the bend is the slower one)
                double g = sGap[cbC], w = v - sV[cbC], tRun = Math.Min(Math.Max(0.5, tBrake - 0.4), 2.0);
                bool run = (w > 0.5 && g - 1.5 < w * tRun) || (g < CarLen + 2.5 + 0.8 * Math.Max(0, w) && w > -0.3);
                if (g > -CarLen * 0.5 && g < 25 && run && SideRoom(cbC, cbSide, v, Math.Max(30, Math.Min(120, v * 2.0))) > 0.3)
                {
                    attacksMade++; cutbacksMade++; dbgWhy = 5; dbgBrake = brakeDist; mode = 1; atkRef = cbRef; atkSide = cbSide; atkSwitch = 1; atkT = 0; atkC = cbC;
                    lastSide = cbSide; lastSideT = simTime; atkCut = true; atkFb = false; cbRef = null; cbC = -1; atkSlow = false;
                }
            }
            if (mode != 1 && capCar >= 0 && ((!noPass && !blueFlag) || sV[capCar] < 8) && sGap[capCar] < 45)
            {
                int c = capCar; double g = sGap[c], vo = sV[c], w = v - vo;
                double need = 0.25 + 1.0 * (1 - who.aggression);
                bool fb = sRef[c] == passedBy && simTime - passedByT < (sPl[c] ? FightBackPl : FightBack) && PaceYield(sRef[c]) > 0.5;
                if (fb) need = 0;                                                          // fight back at once
                // stopped or crawling where cars are fast: around him. Also far slower than the road allows there (35 % under
                // the line's speed: a player lifting or stopped on the line, Adi Dec 9), not pulling away (not the start),
                // slow by himself (no car just ahead of him: not a queue), not in the lap-1 crowd (PhysicsCheck: a third
                // more contacts on lap 1 without these two)
                // (slowGo: the room round him is looked for only where he will be while I go by, SlowLook; a car pulling away
                // from the grid is "crawling" too, but the field launching round each other was lap-1 chaos: not him)
                double vLine = SpeedAt(sIdx[c]);
                bool slowHard = vo < 0.45 * vLine && vo < 20;
                bool slow = slowHard, slowGo = slowHard && sAx[c] < 2;
                if (!slow && !noPass && !blueFlag && (lap >= 2 || seen <= 2) && vo < (sPl[c] ? SlowPl : 0.65) * vLine && sAx[c] < 2)
                {
                    slow = slowGo = true;
                    for (int o = 0; o < seen && slow; o++)
                        if (o != c && sGap[o] > sGap[c] && sGap[o] - sGap[c] < 30 && Math.Abs(sLat[o] - sLat[c]) < 2.5) slow = slowGo = false;
                }
                // on a straight: out of his tow late, with the closing speed it built: when the nose gets alongside before
                // the braking point, or when the tow is about to put him on the gearbox. Only into a place to pass, unless
                // the pass is done before the braking point.
                // (out of the tow the drag takes the extra speed back within a second or so: from close behind only)
                double tRun = Math.Min(tBrake - 0.4, 1.2);
                bool canAlong = w > 0.3 && g - 1.5 < w * tRun;
                bool canDone = w > 0.3 && g + CarLen + 2 < w * Math.Min(tBrake - 0.3, 4.0);
                // DRS (Rookie / Challenger, armed, his wing shut): out of the tow the open wing keeps pulling (dDrs m/s^2),
                // so a run from further back to the braking point gets there; lifting in his tow instead shuts the wing
                double dDrs = DrsPull(v, c);
                if (dDrs > 0 && !canAlong)
                {
                    double tR = Math.Min(tBrake - 0.4, DrsRun);
                    canAlong = tR > 1 && w > -0.5 && g - 1.5 < Math.Max(0, w) * 0.5 * tR + 0.5 * dDrs * tR * tR;
                    canDone = canDone || (tR > 1 && w > -0.5 && g + CarLen + 2 < Math.Max(0, w) * 0.5 * tR + 0.5 * dDrs * tR * tR);
                }
                // on his gearbox: as close as the tow's close following lets him sit (s0 + its reaction margin x speed, below)
                // and held there by it, with speed in hand. (Dec 13: the fixed 2.5 m was closer than that following ever
                // gets at speed, so a car sat 5 m behind in the tow, on part throttle, down every straight and never moved)
                bool boxed = w > -0.5 && (g < CarLen + 2.5 + 0.8 * Math.Max(0, w)
                    || (g < CarLen + 3.5 + (0.04 + 0.04 * (1 - who.aggression)) * v + 0.8 * Math.Max(0, w) && speedCap < v + 1.0 && capCar == c));
                bool crowd = lap < 2 && seen > 2;   // the lap-1 crowd: none of the two moves below
                // the run (Dec 10): closing fast on a straight, with more speed than is safe behind him: out and past him with
                // it, in place of lifting to his speed in his tow (a rival 25 km/h faster on a long straight lifted 15 m behind
                // the car ahead and sat there to the braking point)
                bool run = !crowd && w > RunW && speedCap < v + 0.2 && g < 35 && brakeDist > v * RunT;
                bool onStraight = simTime > atkCool && line.phase[idx] > 0 && !inBend && brakeDist > Math.Max(40, v * 0.7) && g < (run ? 35 : 30)
                    && (canAlong || boxed || run) && (passZone || canDone || brakeDist > 1e8 || (sPl[c] && !crowd && w > 0.5));   // (the player, closing on him: into any corner, Adi Dec 12)
                // up the inside into the braking zone of a place to pass (or of any corner when right on him), close enough
                // for the late braking to get alongside
                // (still closing in his tow: stays in it until about to be on his gearbox or the last moment to change
                // lanes before the braking; the tow is worth more than an early look)
                bool diveTime = w > 1 ? brakeDist < v * 0.8 || g < CarLen + 3 + 0.6 * w : brakeDist < v * 1.3;
                bool dive = simTime > atkCool - 1 && !inBend && brakeDist < v * 1.3 && diveTime && cornerDist > 25 && w > -0.5 && zSide != 0
                    && ownBrake < v * 1.5 && brakeLen > 30 && (passZone || g < CarLen + 3) && g < diveReach + Math.Max(0, w) * Math.Min(tBrake, 1.0);
                // he has covered the inside of the coming corner (a defensive move, or sitting there): the outside line
                // instead, alongside him under braking, the corner shared, or a cutback under him on the exit (Adi Dec 8)
                // out-braking (Dec 10): he brakes for the corner before I would (my own speed there is higher than is safe behind
                // him, and he is on the brakes): up his inside on my own braking, in place of braking early behind him
                bool early = !crowd && simTime > atkCool - 1 && !inBend && zSide != 0 && cornerDist > 25 && brakeDist < v * 2.0 && brakeLen > 30
                    && sAx[c] < EarlyAx && ownBrake > g + EarlyM && speedCap < vFree - EarlyDv && g < CarLen + EarlyGap && w > -0.5;
                if (early) dive = true;
                // just passed by him, the next corner not too close and not far (1 to 5 s to its braking point): over to its
                // inside at once and held there to the braking, to go back up his inside (Adi, Dec 13); else on his gearbox
                bool fbIn = fb && !crowd && simTime > atkCool && !inBend && line.phase[idx] > 0 && zSide != 0 && brakeLen > 30
                    && brakeDist > v * 1.0 && brakeDist < v * 5.0 && g < 25 && w > -3;
                bool covered = zSide != 0 && brakeDist < 1e8 && g < CarLen + 4 + Math.Max(0, w) && (sRef[c] is AiDriver oc ? oc.mode == 2 : (sLat[c] - line.off[sIdx[c]]) * zSide > 1.5);
                if ((slow && (!inCorner || v < 25 || slowHard)) || (heldT >= need && !noPass && !blueFlag && (onStraight || dive || fbIn)))
                {
                    double look = AttackLook(g, v, brakeDist, cornerDist);   // from him to the turn-in: the room to get alongside
                    // round a slow car the room counts only where he will be while I go by (at my own pace, not his)
                    if (slowGo) look = Math.Min(look, SlowLook(c, g, v, w));
                    int ins = brakeDist < 1e8 ? zSide : cornerSign;           // the inside of the corner the move is for
                    double best = -1e9; int bs = 0;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        // round the outside only when the pass is done before the braking point (not into the bend)
                        if (!slow && ins != 0 && sgn != ins && !canDone && brakeDist < 1e8 && !covered) continue;
                        if (fbIn && !onStraight && !dive && sgn != zSide) continue;   // (the fight back's inside line only)
                        double sc = SideRoom(c, sgn, v, look);
                        if (sc < 0) continue;
                        sc = Math.Min(sc, 2) + (sgn == ins ? (dive ? 2.0 : 0.8) : 0) + (sgn == Math.Sign(lateral - sLat[c]) ? 0.4 : 0) + (sgn == lastSide && simTime - lastSideT < 8 ? 1.5 : 0);   // no weaving: the same side again
                        if (sc > best) { best = sc; bs = sgn; }
                    }
                    if (bs != 0) { attacksMade++; dbgWhy = slow ? 4 : onStraight ? (canAlong ? 1 : boxed ? 2 : 7) : early ? 6 : 3; dbgBrake = brakeDist; mode = 1; atkRef = sRef[c]; atkSide = bs; atkSwitch = 0; atkT = 0; atkC = c; lastSide = bs; lastSideT = simTime; atkCut = false; atkSlow = slowGo; atkFb = fbIn && !onStraight && !dive; }
                }
            }
            // energy for the attack: Overtake Mode from the exit onto the straight into a place to pass, within 1 s of
            // the car ahead (AiDriver.ErsButtons); the battery boost for the last seconds of it, close behind or alongside
            if (!noPass && !blueFlag)
            {
                int tc = mode == 1 ? atkC : capCar;
                if (tc >= 0 && sGap[tc] > -CarLen)
                {
                    double tg = sGap[tc] / Math.Max(10, v);
                    ersVsPlayer = sPl[tc] && tg < 1.2; // within 1.2 s of the player: he goes for it with everything
                    // from the exit when he still has to close into the tow (over 0.3 s back); in the tow already, timed so
                    // the allowance lasts to the braking point (about 120 kW over the car's own map)
                    // (the lap's allowance is kept for the straight into one of its best places to pass)
                    ersAttack = line.phase[idx] > 0 && (passQ[idx] >= OtZoneQ * passQMax || (mode == 1 && sGap[tc] < 15)) && tg < 1.0
                        && (tg > 0.3 || mode == 1 || tBrake < car.OtLeft / 120e3 + 1.0);
                    // the battery is the lap's energy too: only for the move itself (pulled out, within 20 m) or the last
                    // 2.5 s of the tow into a place to pass, with a reserve kept (AiDriver.ErsButtons: above 35 %)
                    ersPush = (mode == 1 && sGap[tc] < 20) || (prepPass && passZone && tBrake < 2.5 && tg < 0.3);
                }
            }

            // ---- defending: one move per straight, to cover the inside before the braking zone ----
            // (the inside held to the apex, Adi Dec 8: over on the throttle past the braking, or at a bend the other way)
            if (mode == 2 && inCorner && Math.Sign(line.curv[idx]) != defSide) mode = 0;
            if (mode == 2 && (inBend || line.phase[idx] < 0)) defCorner = true;   // braking for it, or in it (a fast bend too)
            if (mode == 2 && ((defCorner && line.phase[idx] > 0) || simTime - defT > 8 || behindGap > 50 || noPass || blueFlag)) mode = 0;
            bool busy = capCar >= 0 && sGap[capCar] < 30 && heldT > 0.3;   // racing the car ahead: no looking back
            if (mode == 0 && !busy && !defDone && !noPass && !blueFlag && cornerSign != 0 && line.phase[idx] > 0 && !inCorner
                && brakeDist > v * 0.8 && brakeDist < v * 4.0)
            {
                int att = -1;
                for (int c = 0; c < seen; c++)
                {
                    double g = sGap[c];
                    if (g > -CarLen - 1.5 || g < -Math.Max(12, 0.5 * v)) continue;           // overlapping already: too late to move; far: no threat yet
                    if (!sPl[c] && sRef[c] is AiDriver od && od.progress > progress + 0.5) continue; // lapping me: let him by
                    if (sV[c] - v < 0.5 && g < -12) continue;                                 // not closing: no threat
                    if (att < 0 || g > sGap[att]) att = c;
                }
                if (att >= 0)
                {
                    defDone = true;   // decided for this straight, move or not
                    double room = Room(idx), cover = cornerSign * (room - 2.0);
                    bool committed = (sLat[att] - lateral) * cornerSign > 1.2;                // he is already on the inside: no late block
                    bool needMove = (lateral - cover) * cornerSign < -0.5;
                    // (against the player more often than not, Adi Dec 10: "defend like real people"; same one move, no late block)
                    if (!committed && needMove && craftRng.NextDouble() < (sPl[att] ? DefPl + (1 - DefPl) * who.aggression : 0.35 + 0.6 * who.aggression) * PaceYield(sRef[att]))
                    { mode = 2; defOff = cover - line.off[idx]; defSide = cornerSign; defT = simTime; defCorner = false; defMoves++; }
                    // covered or not, he is the one who may cut back under on the exit
                    exRef = sRef[att]; exSide = cornerSign; exT = simTime; exDone = false;
                }
            }

            // ---- defending the cutback: on the exit of the corner he covered (or passed that car into), the exit kept
            // tight while that car closes behind on the inside, before it has any overlap (no late block); once a corner,
            // as often as he would make a defensive move ----
            if (exOn && (mode != 0 || line.phase[idx] < 0 || (!inBend && simTime - exOnT > 2.0) || simTime - exOnT > 5 || noPass || blueFlag)) exOn = false;
            if (exRef != null && !exOn && simTime - exT > 10) exRef = null;
            if (mode == 0 && exRef != null && !exOn && !exDone && !noPass && !blueFlag && !busy && line.phase[idx] > 0 && inBend && lap >= 2)
                for (int c = 0; c < seen; c++)
                {
                    if (sRef[c] != exRef) continue;
                    double g = sGap[c];
                    if (g > -(CarLen + 2.0) || g < -Math.Max(20, 0.6 * v)) break;                  // near overlapping already, or far
                    if (sV[c] - v < 0.3 || (sLat[c] - lateral) * exSide < -1.2) break;             // not closing, or out on the other side
                    // he reads it: an AI lining up the cutback on me, or the player closing on the inside side
                    if (sRef[c] is AiDriver oa ? oa.cbRef != this : (sLat[c] - lateral) * exSide < 0.5) break;
                    exDone = true;
                    if (craftRng.NextDouble() < 0.35 + 0.6 * who.aggression) { exOn = true; exOnT = simTime; exitCovers++; }
                    break;
                }

            // ---- lateral: where to be ----
            if (mode == 1 && sGap[atkC] < -CarLen * 0.6)
            {
                // clearly ahead of him (his nose behind my sidepod): my own line again (the side-by-side rule below
                // keeps a car's width to him while he is alongside); level, I keep my side of him
                offsetTarget *= Math.Max(0, 1 - dt * 1.2);
                WindowClamp(v);
            }
            else if (mode == 1)
            {
                double dO = sDOff[atkC] + Clamp(sDOffT[atkC] - sDOff[atkC], -1.0, 1.0);
                offsetTarget = dO + atkSide * 2.6; laneRate = inBend ? 1.2 : 3.0;   // no sudden moves in a bend
                WindowClamp(v, 1.0, 35, 4.5);
            }
            else if (mode == 2) { offsetTarget = defOff; laneRate = inBend ? 1.2 : 3.0; WindowClamp(v, 1.0, 35, 4.5); }
            else if (cbC >= 0 && cbRef != null && (lap >= 2 || seen <= 2) && sGap[cbC] > CarLen * 0.5 && sGap[cbC] < 30
                && (((idx - cbEnd + N) % N) >= N / 2 || line.phase[idx] <= 0 || inBend))
            {
                // a cutback planned: the outside line through the corner, a car's width out of his wake (clean air: the
                // bend at full grip, on the wider arc), ready to cut under him on the exit (Adi Dec 8)
                double want = sLat[cbC] - cbSide * 2.6 - line.off[idx];
                offsetTarget = want * cbSide < 0 ? want : offsetTarget * Math.Max(0, 1 - dt * 0.8);
                laneRate = inBend ? 1.2 : 2.2; WindowClamp(v, 1.0, 35, 4.5);
            }
            else if (exOn)
            {
                // the cutback covered: the exit held this far inside his line as it runs out to the edge (the room the line
                // leaves bounds it, so not before it has moved out from the apex)
                offsetTarget = exSide * Math.Max(offsetTarget * exSide, 1.8); laneRate = 1.2; WindowClamp(v, 1.0, 35, 4.5);
            }
            else
            {
                // into the tow (Adi, Dec 13): on a straight, the nearest car ahead within reach of its slipstream and on or
                // only slightly off the racing line (up to TowOff m): right behind him, where the tow is strongest, to set
                // up the pass, rather than beside his wake on my own line. Well off the line he keeps his lane to himself:
                // my own line (and past him on it)
                int tw = -1; double tg = TowReach;
                if (line.phase[idx] > 0 && !inBend && brakeDist > v * TowLead && (lap >= 2 || seen <= 2) && !noPass && !blueFlag)
                    for (int c = 0; c < seen; c++) if (sGap[c] > CarLen && sGap[c] < tg) { tg = sGap[c]; tw = c; }
                if (tw >= 0 && !sPl[tw]) tw = -1;   // (the player only: between rivals it changed nothing but cost the faster one his runs, 22 races)
                if (tw >= 0 && Math.Abs(sDOff[tw]) <= TowOff && Math.Abs(sDOffT[tw] - sDOff[tw]) < 0.5 && Math.Abs(line.curv[sIdx[tw]]) < TowCurv
                    && Math.Abs(line.curv[(idx + (int)(v * 1.5 / track.ds)) % N]) < TowCurv && Math.Abs(line.curv[(idx + (int)(v * 2.5 / track.ds)) % N]) < TowCurv) { offsetTarget = sDOff[tw]; WindowClamp(v, 1.0, 35, 4.5); }
                else
                {
                    // free: back to the line as before (the bounds below keep the room for the cars beside)
                    offsetTarget *= Math.Max(0, 1 - dt * 0.8);
                    WindowClamp(v);
                }
            }
            {
                double roomN = Room(idx);
                offsetTarget = Clamp(offsetTarget, -roomN - line.off[idx], roomN - line.off[idx]);
            }
            if (bounds > 0)
            {
                // the room the cars beside leave, at the aim point; and who backs out when there is none on my path
                double Ld = tune.look0 + tune.lookV * v; int ia = (idx + Math.Max(1, (int)Math.Round(Ld / track.ds))) % N;
                double tA = Ld / Math.Max(5, v), roomA = Room(ia);
                BoundsAt(ia, tA, roomA, out double lo, out double hi);
                if (lo <= hi)
                {
                    double t0 = offsetTarget;
                    offsetTarget = Clamp(line.off[ia] + offsetTarget, lo, hi) - line.off[ia];
                    if (Math.Abs(offsetTarget - t0) > 0.05) laneRate = 4.0;
                }
                int st = Math.Max(2, (int)Math.Round(6 / track.ds)), n = (int)(Math.Max(25, v * 1.2) / (st * track.ds)) + 1;
                for (int b = 0; b < bounds; b++)
                {
                    int c = bCar[b]; double vo = sV[c], w = v - vo;
                    for (int k = 0; k <= n; k++)
                    {
                        int j = (idx + k * st) % N; double tau = k * st * track.ds / Math.Max(8, v), room = Room(j);
                        double Lc = LatNear(c, j, tau, bSide[b]);
                        bool fits = bSide[b] > 0 ? Lc - Sep >= -room : Lc + Sep <= room;
                        if (fits) continue;
                        // no room for both: the one behind gives way. The player only counts as behind with less than half
                        // a car alongside: with that much overlap the corner is his too (Adi, Dec 8 and Dec 12)
                        double gP = sGap[c] - w * tau;    // + = he is ahead
                        bool iLead = sPl[c] ? gP < -PlOverlap : gP < -0.5 || (gP <= 0.5 && sRef[c] is AiDriver od && string.CompareOrdinal(who.name, od.who.name) < 0);
                        // an attack with half a car alongside (three quarters diving up the inside: my nose past his rear
                        // wheels) keeps its line, and an AI attacked like that gives the room (one of the two always yields)
                        double ovA = CarLen * (diveOn ? 0.75 : 0.5);
                        if (mode == 1 && sRef[c] == atkRef && gP < ovA && sGap[c] < ovA) iLead = true;
                        else if (sRef[c] is AiDriver oa && oa.mode == 1 && oa.atkRef == this)
                        {
                            double ovB = CarLen * (oa.diveOn ? 0.75 : 0.5);
                            if (gP > -ovB && sGap[c] > -ovB) iLead = false;
                        }
                        if (!iLead)
                        {
                            // backing out: up to 6 m/s under his speed, braking hard (the door: he has his side, Adi Dec 8).
                            // The player clearly ahead by then (passing me), only what drops me in behind him in time: the gap
                            // still missing over the time to that point, eased back to when he pulls away (Adi Dec 9; not
                            // between rivals, nor in the lap-1 crowd)
                            double dv = Clamp(1.0 + 0.6 * (gP + 6), 1, 6), dec = -1;
                            if (sPl[c] && (lap >= 2 || seen <= 2) && gP > 0.5 && tau > 0.2)
                            {
                                double miss = Math.Max(0, CarLen + 0.8 - gP);
                                dv = Clamp(Math.Min(dv, miss / tau), 1, 6);
                                if (w <= 0.5 && sAx[c] > -2) dec = 0;   // he pulls away: easing back is enough
                            }
                            double cy = Math.Max(0, vo - dv);
                            if (cy < speedCap) { speedCap = cy; capDec = dec; }
                            // giving him the inside of this corner: a cutback on him out of it
                            int cin = line.phase[idx] < 0 ? zSide : inBend ? Math.Sign(line.curv[idx]) : 0;
                            if (cin != 0 && bSide[b] == cin && cbRef != sRef[c] && !noPass && !blueFlag) PlanCutback(sRef[c], line.phase[idx] < 0 ? zE : idx, cin, simTime);
                            if (mode == 1 && sRef[c] == atkRef && gP > 0) { mode = 0; atkRef = null; heldT = 0; atkCool = simTime + (atkCut ? 0.5 : 3); diveOn = false; attackEnds[4]++; }
                        }
                        break;
                    }
                }
            }
            if (mode != 0 || bounds > 0 || capCar >= 0) laneRate = Math.Max(laneRate, 2.2);
            offset += Clamp(offsetTarget - offset, -laneRate * dt, laneRate * dt);
            // the lane he is told to drive never runs away from the car (Dec 12): wound back towards the line faster than the
            // car comes across, the aim point asked for an arc the car could not make (it slid, then braked far too much)
            { double dn = lateral - line.off[idx], sg = dn < 0 ? -1 : 1; if (offset * sg < dn * sg - LaneLead) offset = dn - sg * LaneLead; }

            // ---- the speed my own lane allows: an off-line path through a bend is tighter or wider than the line ----
            PathCap(v);
            return true;
        }

        // a cutback on car who0, for the corner whose braking zone ends at zEnd (the point he is at when already in it),
        // under him on its inside side
        void PlanCutback(object who0, int zEnd, int side, double simTime)
        {
            if (who0 == null || side == 0) return;
            cbRef = who0; cbEnd = zEnd; cbSide = side; cbT = simTime; cutbacksPlanned++;
        }

        // the old clamp: the offset may only use the room the line leaves over the next 1.5 s (40 m at least)
        // (window: s of road ahead; the attack and defence lanes use a shorter one, so an inside lane is held to the
        // turn-in and then wound back, and only a car beside keeps the two cars apart through the bend: BoundsAt)
        void WindowClamp(double v, double window = 1.5, double min = 40, double max = 3.2)
        {
            int N = track.N;
            double roomA = track.width / 2 - 1.0, maxL = max, maxR = max;
            int nA = (int)Math.Round(Math.Max(min, v * window) / track.ds);
            for (int k = 0; k <= nA; k += 2) { int j = (idx + k) % N; if (track.halfW != null) roomA = track.halfW[j] - 1.0; maxL = Math.Min(maxL, roomA - line.off[j]); maxR = Math.Min(maxR, roomA + line.off[j]); }
            offsetTarget = Clamp(offsetTarget, -Math.Max(0, maxR), Math.Max(0, maxL));
        }

        // the grip this driver's own speed profile uses where it is at the cornering limit (median over those points):
        // v^2 k = mu (g + q v^2), q = downforce per mass and v^2
        void FitGrip()
        {
            double q = 0.5 * 1.225 * car.cfg.clA / car.cfg.mass; int N = track.N, n = 0;
            var r = new double[N];   // once per driver (constructor)
            for (int j = 0; j < N; j++)
            {
                if (line.phase[j] != 0 || Math.Abs(line.curv[j]) < 0.008) continue;
                double V = SpeedAt(j); r[n++] = V * V * Math.Abs(line.curv[j]) / (9.81 + q * V * V);
            }
            if (n == 0) muLat = 1.5; else { Array.Sort(r, 0, n); muLat = 0.97 * r[n / 2]; }
            // the road ahead of every point: points to the next braking zone and to the next bend (and its side)
            nextBrake = new int[N]; nextCorner = new int[N]; cornerSgn = new sbyte[N];
            int nb = 1 << 20, nc = 1 << 20; sbyte sc = 0;
            for (int k = 2 * N - 1; k >= 0; k--)
            {
                int j = k % N; nb++; nc++;
                if (line.phase[j] < 0) nb = 0;
                if (Math.Abs(line.curv[j]) > 0.008) { nc = 0; sc = (sbyte)(line.curv[j] > 0 ? 1 : -1); }
                if (k < N) { nextBrake[j] = nb; nextCorner[j] = nc; cornerSgn[j] = sc; }
            }
            // the braking zones of his own profile (as Think's brakingZone): zoneEnd = the first point past the next one;
            // passQ = the speed it sheds (m/s), scaled down when the run before it is under 300 m (no tow to build);
            // zoneSgn = the inside of its corner (the next bend from where the braking starts)
            zoneEnd = new int[N]; zoneStart = new int[N]; passQ = new float[N]; zoneSgn = new sbyte[N];
            var brk = new bool[N]; var qz = new float[N]; var zs = new sbyte[N];
            for (int j = 0; j < N; j++) brk[j] = SpeedAt((j + 1) % N) < SpeedAt(j) - 0.05;
            for (int e = 0; e < N; e++)
            {
                // a lift of under 4 m/s (a kink) is not a braking zone: the zone that counts is the one after it
                int jb = (e - 1 + N) % N; if (!brk[jb] || brk[e]) continue;
                int st = jb, m0 = 0; while (m0++ < N && brk[(st - 1 + N) % N]) st = (st - 1 + N) % N;
                if (SpeedAt(st) - SpeedAt(e) < 4) for (int j = st; ; j = (j + 1) % N) { brk[j] = false; if (j == jb) break; }
            }
            passQMax = 1;
            for (int e = 0; e < N; e++)
            {
                int jb = (e - 1 + N) % N; if (!brk[jb] || brk[e]) continue;   // e: the first point past a braking run
                int st = jb, m0 = 0; while (m0++ < N && brk[(st - 1 + N) % N]) st = (st - 1 + N) % N;
                int rr = (st - 1 + N) % N, nr = 0; while (nr < N && !brk[rr]) { rr = (rr - 1 + N) % N; nr++; }
                double drop = SpeedAt(st) - SpeedAt(e);
                qz[e] = (float)(drop * Clamp(nr * track.ds / 300, 0.25, 1)); zs[e] = cornerSgn[st]; zoneStart[e] = st;
                passQMax = Math.Max(passQMax, qz[e]);
            }
            int ze = -1;
            for (int k = 2 * N - 1; k >= 0; k--)
            {
                int j = k % N, j1 = (j + 1) % N;
                if (brk[j] && !brk[j1]) ze = j1;
                if (k < N) { zoneEnd[j] = ze < 0 ? j : ze; passQ[j] = ze < 0 ? 0 : qz[ze]; zoneSgn[j] = ze < 0 ? (sbyte)0 : zs[ze]; }
            }
        }

        // the next braking zone (from point i) is one of the best places on the lap to pass
        bool PassZone(int i) => passQ[i] >= PassZoneQ * passQMax;

        void PathCap(double v)
        {
            // (Dec 12: from where the car IS, not only where it is told to be. A defender's lane is wound back to the line
            // before the apex, but the car joins the line there from the inside, at an angle the line never has: the join is
            // a tighter bit of corner than the line's, and at the line's speed he slid wide of the apex)
            double devNow = lateral - line.off[idx];
            if (bounds == 0 && Math.Abs(offset) < 0.3 && Math.Abs(offsetTarget) < 0.3 && Math.Abs(devNow) < 0.5) return;   // on the line: nothing to do
            int N = track.N, st = Math.Max(2, (int)Math.Round(5 / track.ds));
            double D = Math.Max(80, v * 1.6 + v * v / (2 * 0.7 * ACapMe(v)));
            int K = Math.Min(MaxPath - 1, (int)(D / (st * track.ds)) + 4);
            double dev = 0;
            // the offset as it will evolve: towards the target, at the lane rate, wound back by the same window clamp
            // as the driver applies at each place (so a lane is not assumed to be held into a bend it will leave)
            double win = mode == 0 ? Math.Max(40, v * 1.5) : Math.Max(35, v * 1.0), cap = mode == 0 ? 3.2 : 4.5;
            int W = Math.Min(MaxPath - 1, (int)(win / (st * track.ds)) + 1), KW = Math.Min(2 * MaxPath - 1, K + W);
            for (int k = 0; k <= KW; k++)
            {
                int j = (idx + k * st) % N; double room = Room(j);
                wL[k] = room - line.off[j]; wR[k] = room + line.off[j];
            }
            // window minima wL[k..k+W] in one backward pass (block suffix / prefix minima, van Herk), in place of an O(K W) loop
            for (int k = KW; k >= 0; k--)
            {
                bool blockEnd = k == KW || (k + 1) % (W + 1) == 0;
                sL[k] = blockEnd ? wL[k] : Math.Min(wL[k], sL[k + 1]); sR[k] = blockEnd ? wR[k] : Math.Min(wR[k], sR[k + 1]);
            }
            for (int k = 0; k <= KW; k++)
            {
                bool blockStart = k % (W + 1) == 0;
                qL[k] = blockStart ? wL[k] : Math.Min(wL[k], qL[k - 1]); qR[k] = blockStart ? wR[k] : Math.Min(wR[k], qR[k - 1]);
            }
            double o = devNow, dTau = st * track.ds / Math.Max(8, v);
            for (int k = 0; k <= K; k++)
            {
                int j = (idx + k * st) % N; double tau = k * dTau, room = Room(j);
                int e = Math.Min(KW, k + W);   // min over [k, e]: the suffix of k's block and the prefix of e's block
                double mL = Math.Min(cap, Math.Min(sL[k], qL[e])), mR = Math.Min(cap, Math.Min(sR[k], qR[e]));
                double tgt = Clamp(offsetTarget, -Math.Max(0, mR), Math.Max(0, mL));
                if (k > 0) o += Clamp(tgt - o, -laneRate * dTau, laneRate * dTau);
                double L = Clamp(line.off[j] + o, -room, room);
                if (bounds > 0) L = ApplyBounds(j, L, tau, room);
                pDev[k] = L - line.off[j]; dev = Math.Max(dev, Math.Abs(pDev[k]));
            }
            if (dev < 0.3) return;
            // the car does not drive the kinks of a clamped lane (pure pursuit rounds them): smooth it over ~20 m
            for (int pass = 0; pass < 2; pass++)
            {
                double prev = pDev[0];
                for (int k = 1; k < K; k++) { double cur = pDev[k]; pDev[k] = 0.25 * prev + 0.5 * cur + 0.25 * pDev[k + 1]; prev = cur; }
            }
            for (int k = 0; k <= K; k++)
            {
                int j = (idx + k * st) % N; var p = track.pts[j]; double L = line.off[j] + pDev[k];
                pX[k] = p.x + p.nx * L; pY[k] = p.y + p.ny * L; lX[k] = p.x + p.nx * line.off[j]; lY[k] = p.y + p.ny * line.off[j];
            }
            int ipc = (idx + (int)Math.Round(tune.preview * v / track.ds)) % N;
            double vHere = (diveOn ? DiveSpeed(ipc) : SpeedAt(ipc)) * lapPace;   // a dive: against its later braking
            double q = 0.5 * 1.225 * car.cfg.clA / car.cfg.mass;
            for (int k = 3; k <= K - 3; k++)
            {
                if (Math.Abs(pDev[k]) < 0.3 && Math.Abs(pDev[k - 3]) < 0.3 && Math.Abs(pDev[k + 3]) < 0.3) continue;   // on the line here (and not just joining or leaving it): its own profile holds
                double kp = Math.Abs(Curv3(pX[k - 3], pY[k - 3], pX[k], pY[k], pX[k + 3], pY[k + 3]));
                double kl = Math.Abs(Curv3(lX[k - 3], lY[k - 3], lX[k], lY[k], lX[k + 3], lY[k + 3]));
                if (kp <= kl * 1.03 || kp < 0.002) continue;
                // the speed the lane's own curvature allows: v^2 k = mu (g + q v^2), with the grip this driver uses on the line
                double den = kp - muLat * q;
                double vAllow = den <= 1e-6 ? 1e9 : Math.Sqrt(muLat * 9.81 / den);
                int j = (idx + k * st) % N; double Vj = diveOn ? DiveSpeed(j) : SpeedAt(j);
                // braking into the corner and turning, the profile already uses the tyres up: a tighter lane there gets the
                // line's own sideways force, so its speed is the profile's x sqrt(line's curvature / lane's). (The plain
                // cornering limit above never binds under braking, so a lane joining the line at the turn-in was driven at the
                // line's speed: Dec 12. Not for the attacker's lane: 11 races, half the passes on the player with it)
                if (kl >= 0.0015 && line.phase[j] < 0 && mode != 1) vAllow = Math.Min(vAllow, Vj * Math.Sqrt(kl / kp));
                if (vAllow >= Vj) continue;
                // brake for it as the profile brakes for its own speed there (same deceleration, so the same distance
                // lost: v^2 = V^2 - (Vj^2 - vAllow^2)), never above what a gentle 0.7 g-share stop would allow
                double vNow = Math.Max(Math.Sqrt(Math.Max(0, vHere * vHere - (Vj * Vj - vAllow * vAllow))), Math.Sqrt(vAllow * vAllow + 2 * 0.7 * ACapMe(vAllow) * k * st * track.ds));
                if (vNow < pathCap) pathCap = vNow;
            }
        }
    }
}
