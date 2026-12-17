// Rewind.cs — REWIND (Adi, Dec 17): off the track, one tap puts the race back to about 3 seconds before the car left the
// track, however long it has been off. Another part of GameManager.
//  * Recording (RwRecord, once a frame after the physics): every RwStep s of race time a snapshot of where every car is:
//    the player's car (position, heading, speeds, yaw rate, steering, gear, his lap and track point, and whether he was
//    on the track then) and each rival's (track point, lateral, speed, lap and lap times, pit stops). RwSlots of them in
//    a ring (RwSlots x RwStep = 5 s). Fixed arrays made once a session: nothing allocated while racing; a frame without
//    a snapshot costs one compare, one with it ~22 struct writes (4 times a second).
//  * The pin (Adi, Dec 17: "if I have been off longer than that, a 3 s rewind still leaves me in the grass"): the
//    moment the player leaves the track (the first snapshot off it), the snapshot RwBack s before that is copied to a
//    pin (fixed arrays too) and kept however long he stays off; it goes after RwPinClear s back on the track.
//  * Rewind (RwRewind, the button): the pin if there is one, else the newest snapshot at least RwBack s old with the
//    player on the track (else at least RwMin s old); always on his current lap (the timing line is never crossed
//    backwards). The player's car is rebuilt
//    there like "Back on track" (Recover: damage, tyres, fuel, battery carry over) at its speed and yaw then; every rival
//    is put back where it was (AiDriver.Place, its lap and lap times), except a rival that has been in the pit lane
//    since (left where he is). The race clock is NOT turned back: every car loses the same time, every lap in progress
//    is that much longer, no lap time can come out short. The player's lap is invalid (as after "Back on track"), and
//    he is a ghost for a few seconds (PenaltyServe.cs). Never online, in the pit lane, on the formation lap or before
//    the lights go out.
//  * The recording (RaceTape) keeps running: the replay shows the jump.
using UnityEngine;
using FormulaSim;

public partial class GameManager
{
    const float RwStep = 0.25f, RwBack = 3.0f, RwMin = 1.0f, RwPinClear = 3.0f;
    const int RwSlots = 20;

    struct RwMe { public double t, x, y, h, vx, vy, r, delta, steerIn; public int gear, lap, idx; public bool ok; }
    struct RwRival { public int idx, lap, stops; public double lat, v, lapStart, lastLap, bestLap; public bool pit; }

    readonly RwMe[] rwMe = new RwMe[RwSlots];
    RwRival[] rwRiv = new RwRival[0];   // RwSlots x rivals, made when the field size changes (session start)
    int rwHead, rwCount; double rwNextT;
    RwMe rwPinMe; RwRival[] rwPinRiv = new RwRival[0]; bool rwPin; double rwOkSince; bool rwWasOk = true;

    // a new session (or a rewind): the ring empties
    void RwReset() { rwHead = 0; rwCount = 0; rwNextT = 0; rwPin = false; rwWasOk = true; }

    bool RwAllowed => !online && !playground && !replaying && track != null && form == null && pRun == null && raceTime > Countdown + 0.5;

    // once a frame, after the physics steps
    void RwRecord()
    {
        if (!RwAllowed || Paused || idx < 0) return;
        if (simTime < rwNextT) return;
        rwNextT = simTime + RwStep;
        int n = rivals.Count;
        if (rwRiv.Length != RwSlots * n) { rwRiv = new RwRival[RwSlots * n]; rwPinRiv = new RwRival[n]; rwCount = 0; rwHead = 0; rwPin = false; } // (once a session)
        int s = rwHead;
        rwMe[s] = new RwMe
        {
            t = simTime, x = car.x, y = car.y, h = car.heading, vx = car.vx, vy = car.vy, r = car.r, delta = car.delta, steerIn = car.steerIn,
            gear = car.gear, lap = pLap, idx = idx,
            ok = surface != 2 && offTime <= 0 && wrongTime <= 0 && hitT <= 0 && System.Math.Abs(car.r) < 1.2 && car.vx > 5,
        };
        for (int i = 0; i < n; i++)
        {
            var d = rivals[i];
            rwRiv[s * n + i] = new RwRival
            {
                idx = d.idx, lap = d.lap, stops = d.pitStops, lat = d.lateral, v = System.Math.Sqrt(d.car.vx * d.car.vx + d.car.vy * d.car.vy),
                lapStart = d.lapStart, lastLap = d.lastLap, bestLap = d.bestLap, pit = d.InPit || d.boxing,
            };
        }
        rwHead = (rwHead + 1) % RwSlots; if (rwCount < RwSlots) rwCount++;
        // the pin: taken as he leaves the track, kept while he is off, dropped once he is back on it for a while
        bool ok = rwMe[s].ok;
        if (!ok && rwWasOk && !rwPin) { int q = RwPick(); if (q >= 0) { rwPinMe = rwMe[q]; System.Array.Copy(rwRiv, q * n, rwPinRiv, 0, n); rwPin = true; } }
        if (ok && !rwWasOk) rwOkSince = simTime;
        if (ok && rwPin && simTime - rwOkSince >= RwPinClear) rwPin = false;
        rwWasOk = ok;
    }

    // the snapshot to go back to (-1: none)
    int RwPick()
    {
        int best = -1, fallback = -1;
        for (int k = 1; k <= rwCount; k++)
        {
            int s = ((rwHead - k) % RwSlots + RwSlots) % RwSlots;
            var m = rwMe[s]; double age = simTime - m.t;
            if (m.lap != pLap || m.idx < 0) break;   // never back over the timing line
            if (!m.ok) continue;
            if (age >= RwBack) { best = s; break; }
            if (age >= RwMin && fallback < 0) fallback = s;
        }
        return best >= 0 ? best : fallback;
    }

    bool RwPinOk => rwPin && rwPinMe.lap == pLap && rwPinRiv.Length == rivals.Count;
    bool RwReady => RwAllowed && rwCount > 0 && (RwPinOk || RwPick() >= 0);

    void RwRewind()
    {
        if (!RwAllowed) return;
        bool usePin = RwPinOk; int s = usePin ? -1 : RwPick();
        if (!usePin && s < 0) { Flash("Can't rewind here"); return; }
        var m = usePin ? rwPinMe : rwMe[s];
        // the player's car: rebuilt where it was (what "Back on track" carries over, carries over)
        var o = car;
        car = new FormulaCar(o.cfg) { x = m.x, y = m.y, heading = m.h, vx = m.vx, vy = m.vy, r = m.r, delta = m.delta, steerIn = m.steerIn, gear = m.gear };
        CarryOver(o);
        idx = prevIdx = m.idx; steerReset = true; pitRoad = false; pitRoadAuto = false;
        // the rivals
        int n = rivals.Count;
        if (rwRiv.Length == RwSlots * n)
            for (int i = 0; i < n; i++)
            {
                var d = rivals[i]; var w = usePin ? rwPinRiv[i] : rwRiv[s * n + i];
                if (RivalIsNet(i) || d.InPit || d.boxing || w.pit || w.stops != d.pitStops || w.idx < 0) continue;
                d.Place(w.idx, w.lat, w.v);
                d.lap = w.lap; d.progress = d.lap + (double)w.idx / track.N - d.pitLoss / d.RefLap;
                d.lapStart = w.lapStart; d.lastLap = w.lastLap; d.bestLap = w.bestLap;
                if (i < rivalLod.Length) rivalLod[i].Reset();
            }
        Debug.Log("[Rewind] back " + (simTime - m.t).ToString("F2") + " s"); // (on a tap only)
        offTime = wrongTime = 0; hitT = 0; cut = true; Flash("Rewind");
        psRejoin = RejoinGhostS; // a ghost for a few seconds, as after "Back on track" (PenaltyServe.cs)
        // the snapshots after this one are gone: a second tap goes further back (after the pin: the ring starts again)
        rwPin = false; rwWasOk = true;
        if (usePin) { rwCount = 0; rwHead = 0; rwNextT = 0; return; }
        rwHead = (s + 1) % RwSlots; int kept = 0;
        for (int k = 1; k <= rwCount; k++) { if (((rwHead - k) % RwSlots + RwSlots) % RwSlots == s) { kept = rwCount - k + 1; break; } }
        rwCount = kept; rwNextT = simTime + RwStep;
    }
}
