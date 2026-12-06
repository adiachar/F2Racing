// CommentaryRace.cs — the commentators during the race (Settings > Audio > Commentary: "Full race"; Adi, Dec 6: off by
// default), another part of Commentary (a partial class). It starts after the word on the player's start.
// Adi, Dec 6: the whole field, not only the player's car, and every call true. Each line is said only when the race
// shows it:
//  * the player: passes / is passed (named when it is one car close on the road: "Our driver is past Voss!"), takes or
//    loses the lead, contact with a car (a damage hit on both cars in the same moment, 10 m apart) or the barrier (a hit
//    with no car near), off the track (grass / gravel at speed), right behind the car ahead / a car right behind for a
//    while ("closing" only when the gap really shrank), the pit stop, the finish (win, podium, points, champion);
//  * the field: lead changes ("Hartwell takes the lead!"), a rival passing a rival at the front or near the player
//    ("Pascoe makes a move, and gets through!"), a close fight for a place in the top ten ("a real fight for third"),
//    contact for a rival there (a damage hit), a rival's pit stop, a rival's fastest lap of the race (faster than every
//    lap so far, the player's included), the winner;
//  * the race: halfway / five to go / the final lap, the safety car / VSC / green, rain; in a quiet spell (75 s) the
//    expert says something general that is true then (tyres in the first half; "the gaps are stable" only after 90 s
//    with no pass anywhere; strategy only with pit stops and laps to go).
//  * A pass must hold for 0.8 s (between rivals: two scans) before it is called (no calls for a side-by-side see-saw)
//    and only between cars close on the road (not a pit stop's shuffle, not a lapped car). One event per topic waits at
//    a time (the newest replaces it), the most important first, ~2.5 s of quiet after a line (the finish cuts in at
//    once), stale ones dropped. The expert answers some of the lead's calls.
// Cost: the scan (5 Hz) is one pass over ~21 rivals plus an insertion sort of 22 numbers; arrays made once per race;
// nothing allocates per frame.
using FormulaSim;
using UnityEngine;

public partial class Commentary
{
    // topics, most important first (the slot's index is its priority)
    const int TFinish = 0, TFlag = 1, TLead = 2, TPos = 3, TContact = 4, TOff = 5, TField = 6, TLap = 7, TPit = 8, TBattle = 9, TFill = 10, TN = 11;
    const float Quiet = 2.5f, FillQuiet = 75f, ReplyGap = 0.35f;
    readonly int[] evClip = new int[TN], evReply = new int[TN];
    readonly float[] evExpires = new float[TN], evNotBefore = new float[TN];
    readonly bool[] evExpert = new bool[TN];
    int replyClip = -1; float replyAt; bool replyExpert;

    bool raceOn, raceDone, winSaid, neutralPrev, pitPrev;
    int prevLap, prevSerial, prevWeather, prevHits, posNow, leaderConf, leaderRaw, fillUsed, fillMask, myRank;
    float scanT, battleT, offT, chaseT, pressT, leaderT = -1f, contactAt = -99f, offAt = -99f, chaseAt = -99f, pressAt = -99f;
    float fieldAt = -99f, passAt = -99f, battleAt = -99f;
    double mine, gapA = -1, gapB = -1, fastest = double.NaN, myLast = double.NaN;
    readonly double[] gapHist = new double[12]; int gapHi;   // the gap ahead, every 0.5 s (6 s back)
    // per rival (sized once per race)
    bool[] aheadRaw = new bool[0], aheadConf = new bool[0], near = new bool[0], rPit = new bool[0];
    float[] flipAt = new float[0], fightT = new float[0], fightAt = new float[0];
    double[] prog = new double[0], rLast = new double[0];
    int[] rHits = new int[0], order = new int[0], rank = new int[0], rankPrev = new int[0];
    int[] leadOf = new int[0], winOf = new int[0], byOf = new int[0], onOf = new int[0], passOf = new int[0], pitOf = new int[0], flOf = new int[0], hitOf = new int[0];
    int candA = -1, candB = -1;                               // a rival-on-rival pass seen once, confirmed on the next scan
    // variants (resolved once), the last one said of each set
    int[] vOv, vOvX, vLost, vLostX, vLeadYou, vHitX, vOff, vPress;
    int lOv = -1, lOvX = -1, lLost = -1, lLostX = -1, lLeadYou = -1, lHitX = -1, lOff = -1, lPress = -1;
    int cHitCar, cHitBig, cWallBig, cWallSmall, cLeadX, cLeadLost, cOffX, cBattleX, cChaseClose, cChaseNear, cHalf, cTogo5, cFinal, cFinalLead;
    int cPitIn, cPitOut, cSc, cVsc, cScIn, cGreen, cRain, cWin, cWinX, cP2, cP3, cPts, cOut, cChamp, cFillTyres, cFillStable, cFillCons, cFillStrat, cFillFocus;
    readonly int[] battleClip = new int[10];

    int[] Set(string a, string b, string c = null)
    {
        int n = 0; var t = new int[3];
        if (Clip(a) >= 0) t[n++] = Clip(a);
        if (Clip(b) >= 0) t[n++] = Clip(b);
        if (c != null && Clip(c) >= 0) t[n++] = Clip(c);
        System.Array.Resize(ref t, n); return t;
    }
    int Var(int[] set, ref int last)
    {
        if (set == null || set.Length == 0) return -1;
        int k = rng.Next(set.Length); if (set.Length > 1 && k == last) k = (k + 1) % set.Length;
        last = k; return set[k];
    }

    // once per race, after the start
    void RaceBegin()
    {
        if (vOv == null)
        {
            vOv = Set("ov_a", "ov_b", "ov_c"); vOvX = Set("ovx_a", "ovx_b", "ovx_c"); vLost = Set("lost_a", "lost_b"); vLostX = Set("lostx_a", "lostx_b");
            vLeadYou = Set("lead_you_a", "lead_you_b"); vHitX = Set("hitx_a", "hitx_b"); vOff = Set("off_a", "off_b"); vPress = Set("press_a", "press_b");
            cHitCar = Clip("hit_a"); cHitBig = Clip("hit_b"); cWallBig = Clip("wall_a"); cWallSmall = Clip("wall_b");
            cLeadX = Clip("leadx"); cLeadLost = Clip("lead_lost"); cOffX = Clip("offx"); cBattleX = Clip("battlex");
            cChaseNear = Clip("chase_a"); cChaseClose = Clip("chase_b"); cHalf = Clip("half"); cTogo5 = Clip("togo5");
            cFinal = Clip("final_a"); cFinalLead = Clip("final_lead"); cPitIn = Clip("pit_in"); cPitOut = Clip("pit_out");
            cSc = Clip("sc_out"); cVsc = Clip("vsc_out"); cScIn = Clip("sc_in"); cGreen = Clip("green"); cRain = Clip("rain");
            cWin = Clip("fin_win"); cWinX = Clip("fin_winx"); cP2 = Clip("fin_p2"); cP3 = Clip("fin_p3"); cPts = Clip("fin_pts"); cOut = Clip("fin_out"); cChamp = Clip("fin_champ");
            cFillTyres = Clip("fill_a"); cFillStable = Clip("fill_b"); cFillCons = Clip("fill_c"); cFillStrat = Clip("fill_d"); cFillFocus = Clip("fill_e");
            for (int p = 0; p < battleClip.Length; p++) battleClip[p] = Clip("battle_p" + (p + 1));
        }
        var rv = view.rivals; int n = rv != null ? rv.Count : 0;
        if (aheadRaw.Length != n)
        {
            aheadRaw = new bool[n]; aheadConf = new bool[n]; near = new bool[n]; rPit = new bool[n];
            flipAt = new float[n]; fightT = new float[n + 1]; fightAt = new float[n + 1];
            prog = new double[n]; rLast = new double[n]; rHits = new int[n]; order = new int[n + 1]; rank = new int[n]; rankPrev = new int[n];
            leadOf = new int[n]; winOf = new int[n]; byOf = new int[n]; onOf = new int[n]; passOf = new int[n]; pitOf = new int[n]; flOf = new int[n]; hitOf = new int[n];
        }
        for (int i = 0; i < n; i++)
        {
            string k = Key(rv[i].who.name);
            leadOf[i] = Clip("lead_" + k); winOf[i] = Clip("win_" + k); byOf[i] = Clip("by_" + k); onOf[i] = Clip("on_" + k);
            passOf[i] = Clip("pass_" + k); pitOf[i] = Clip("pit_" + k); flOf[i] = Clip("fl_" + k); hitOf[i] = Clip("hitr_" + k);
            rPit[i] = rv[i].InPit; rLast[i] = rv[i].lastLap; rHits[i] = rv[i].car.damage.hits; flipAt[i] = -1f;
        }
        for (int i = 0; i <= n; i++) { fightT[i] = 0f; fightAt[i] = -999f; }
        posNow = gm.CommentaryOrder(aheadRaw, near, prog, out mine, out leaderRaw, out gapA, out gapB);
        System.Array.Copy(aheadRaw, aheadConf, n);
        Sort(); System.Array.Copy(rank, rankPrev, n); candA = candB = -1;
        leaderConf = leaderRaw; leaderT = -1f;
        prevLap = view.lap; prevSerial = view.rc != null ? view.rc.serial : 0; prevWeather = Weather.Index;
        prevHits = view.car != null ? view.car.damage.hits : 0; pitPrev = view.inPit; neutralPrev = view.rc != null && view.rc.Neutral;
        for (int t = 0; t < TN; t++) evClip[t] = -1;
        for (int i = 0; i < gapHist.Length; i++) gapHist[i] = -1;
        gapHi = 0; raceDone = winSaid = false; fillUsed = 0; fillMask = 0;
        scanT = battleT = offT = chaseT = pressT = 0f; contactAt = offAt = chaseAt = pressAt = fieldAt = battleAt = -99f; passAt = clock;
        fastest = double.NaN; myLast = view.lastLap;
        raceOn = true;
    }

    void Post(int topic, int c, bool expert, float life, int reply = -1, float delay = 0f)
    {
        if (c < 0) return;
        evClip[topic] = c; evExpert[topic] = expert; evReply[topic] = reply;
        evExpires[topic] = clock + delay + life; evNotBefore[topic] = clock + delay;
    }
    bool Chance(double p) => rng.NextDouble() < p;

    void Race(float dt)
    {
        if (Mode != ModeFull) { raceOn = false; return; } // (switched to Race start mid-race)
        if (!raceDone && view.lap > view.laps) Finish();
        if (raceDone) { Say(); return; }
        bool neutral = view.rc != null && view.rc.Neutral;
        if ((scanT -= dt) <= 0f)
        {
            scanT = 0.2f;
            posNow = gm.CommentaryOrder(aheadRaw, near, prog, out mine, out leaderRaw, out gapA, out gapB);
            Sort();
            Places(neutral);
            Leader();
            Contact();
            Field(neutral);
            // a rival takes the flag first
            if (!winSaid && leaderRaw >= 0 && view.rivals[leaderRaw].lap > view.laps) { winSaid = true; Post(TFinish, winOf[leaderRaw], false, 8f); }
            if ((battleT -= 0.2f) <= 0f) { battleT = 0.5f; Battles(neutral); }
        }
        // ---- off the track (the player)
        var ae = view.audio;
        offT = ae != null && !view.inPit && ae.surface >= 2 && ae.speed > 15f ? offT + dt : 0f;
        if (offT > 0.5f && clock - offAt > 25f) { offAt = clock; Post(TOff, Var(vOff, ref lOff), false, 5f, Chance(0.4) ? cOffX : -1); }
        // ---- laps
        if (view.lap != prevLap)
        {
            int lap = view.lap, laps = view.laps; prevLap = lap;
            if (lap == laps && laps > 1) Post(TLap, posNow == 1 ? cFinalLead : cFinal, false, 12f);
            else if (laps >= 10 && laps - lap + 1 == 5) Post(TLap, cTogo5, false, 12f);
            else if (laps >= 8 && lap == laps / 2 + 1 && Chance(0.6)) Post(TLap, cHalf, false, 12f);
        }
        // the player's laps count towards the fastest lap of the race (a rival's "fastest" is never slower than one)
        double ml = view.lastLap;
        if (!double.IsNaN(ml) && ml != myLast) { myLast = ml; if (ml > 0 && (double.IsNaN(fastest) || ml < fastest)) fastest = ml; }
        // ---- the player's pit stop
        if (view.inPit != pitPrev)
        {
            pitPrev = view.inPit;
            if (view.inPit) Post(TPit, cPitIn, false, 6f);
            else if (Chance(0.6)) Post(TPit, cPitOut, true, 6f, -1, 1.5f);
        }
        // ---- flags, weather
        var rc = view.rc;
        if (rc != null && rc.serial != prevSerial)
        {
            prevSerial = rc.serial;
            switch (rc.flag)
            {
                case Flag.Sc: Post(TFlag, cSc, false, 10f); break;
                case Flag.Vsc: Post(TFlag, cVsc, false, 10f); break;
                case Flag.ScIn: Post(TFlag, cScIn, false, 10f); break;
                case Flag.Green: if (neutralPrev) Post(TFlag, cGreen, false, 6f); break;
            }
            neutralPrev = rc.Neutral || rc.flag == Flag.Yellow && neutralPrev;
        }
        if (Weather.Index != prevWeather) { if (Weather.Index > prevWeather) Post(TFlag, cRain, false, 10f); prevWeather = Weather.Index; }
        // ---- a quiet spell: the expert, a line that is true now (each once a race, three at most)
        if (!playing && clock - lastEnd > FillQuiet && view.lap >= 2 && !neutral && fillUsed < 3 && evClip[TFill] < 0) Fill();
        Say();
    }

    void Fill()
    {
        int lap = view.lap, laps = view.laps;
        for (int tries = 0; tries < 8; tries++)
        {
            int k = rng.Next(5); if ((fillMask & (1 << k)) != 0) continue;
            int c = k == 0 ? (lap <= laps / 2 ? cFillTyres : -1)                                // the second half is still to come
                  : k == 1 ? (clock - passAt > 90f ? cFillStable : -1)                          // no pass anywhere for 90 s
                  : k == 2 ? cFillCons
                  : k == 3 ? (view.pitLane && laps >= 8 && laps - lap >= 3 ? cFillStrat : -1)    // pit stops, and laps for them
                  : cFillFocus;
            if (c < 0) continue;
            fillMask |= 1 << k; fillUsed++; Post(TFill, c, true, 10f); return;
        }
    }

    // the player's finish: at once, over anything (Update calls it before the results page can stop the race)
    void Finish()
    {
        raceDone = true; for (int t = 0; t < TN; t++) evClip[t] = -1; replyClip = -1;
        int pos = posNow = gm.CommentaryOrder(aheadRaw, near, prog, out mine, out _, out _, out _);
        bool champ = view.seasonRound && Season.Over && Season.Rank(0) == 1;
        int c = pos == 1 ? cWin : pos == 2 ? cP2 : pos == 3 ? cP3 : pos <= 10 ? cPts : cOut;
        replyClip = champ ? cChamp : pos == 1 ? cWinX : -1; replyAt = -1f; replyExpert = !champ;
        Cut(c, false);
    }

    // the player's places: a rival close on the road on the other side of the player for 0.8 s
    void Places(bool neutral)
    {
        int n = aheadRaw.Length, gained = 0, lost = 0, who = -1;
        bool silent = view.inPit || neutral;
        for (int i = 0; i < n; i++)
        {
            if (aheadRaw[i] == aheadConf[i]) { flipAt[i] = -1f; continue; }
            if (silent || !near[i]) { aheadConf[i] = aheadRaw[i]; flipAt[i] = -1f; continue; } // a pit stop's shuffle, a lapped car
            if (flipAt[i] < 0f) { flipAt[i] = clock; continue; }
            if (clock - flipAt[i] < 0.8f) continue;
            aheadConf[i] = aheadRaw[i]; flipAt[i] = -1f;
            if (aheadConf[i]) lost++; else gained++;
            who = i;
        }
        if (gained + lost > 0) passAt = clock;
        if (gained > 0 && lost == 0)
        {
            int c = gained == 1 && onOf[who] >= 0 && Chance(0.6) ? onOf[who] : Var(vOv, ref lOv);
            Post(TPos, c, false, 6f, Chance(0.5) ? Var(vOvX, ref lOvX) : -1);
        }
        else if (lost > 0 && gained == 0)
        {
            int c = lost == 1 && byOf[who] >= 0 && Chance(0.6) ? byOf[who] : Var(vLost, ref lLost);
            Post(TPos, c, false, 6f, Chance(0.4) ? Var(vLostX, ref lLostX) : -1);
        }
    }

    // the leader (-1 the player), held 1 s
    void Leader()
    {
        if (leaderRaw == leaderConf) { leaderT = -1f; return; }
        if (leaderT < 0f) { leaderT = clock; return; }
        if (clock - leaderT < 1f) return;
        int was = leaderConf; leaderConf = leaderRaw; leaderT = -1f;
        if (winSaid) return;
        if (leaderConf < 0) { Post(TLead, Var(vLeadYou, ref lLeadYou), false, 8f, Chance(0.4) ? cLeadX : -1); evClip[TPos] = -1; }
        else if (was < 0) { Post(TLead, leadOf[leaderConf] >= 0 ? leadOf[leaderConf] : cLeadLost, false, 8f); evClip[TPos] = -1; }
        else { Post(TLead, leadOf[leaderConf], false, 8f); evClip[TField] = -1; }
    }

    // damage hits: the player's (a car hit in the same moment within 10 m = contact with it; no car within 10 m = the
    // barrier; otherwise only a big hit, not said with what), a rival's at the front or near the player (a hit is a hit,
    // car or wall: "Contact for X")
    void Contact()
    {
        var rv = view.rivals; var car = view.car; int n = rHits.Length;
        if (car == null) return;
        bool me = car.damage.hits != prevHits; prevHits = car.damage.hits;
        int other = -1, rivalHit = -1; bool carNear = false;
        for (int i = 0; i < n; i++)
        {
            var rc = rv[i].car; double dx = rc.x - car.x, dy = rc.y - car.y; bool close = dx * dx + dy * dy < 100;
            carNear |= close;
            if (rc.damage.hits == rHits[i]) continue;
            rHits[i] = rc.damage.hits;
            if (me && close) other = i;
            else if (rc.damage.lastSize > 0.2 && (rivalHit < 0 || rank[i] < rank[rivalHit])) rivalHit = i;
        }
        if (me && clock - contactAt > 8f)
        {
            double size = car.damage.lastSize;
            int c = other >= 0 ? (size > 0.5 && Chance(0.5) ? cHitBig : cHitCar) : !carNear ? (size > 0.4 ? cWallBig : cWallSmall) : size > 0.5 ? cHitBig : -1;
            if (c >= 0) { contactAt = clock; Post(TContact, c, false, 5f, size > 0.25 && Chance(0.6) ? Var(vHitX, ref lHitX) : -1); }
        }
        if (rivalHit >= 0 && Notable(rivalHit) && clock - fieldAt > 8f) { fieldAt = clock; Post(TField, hitOf[rivalHit], false, 4f); }
    }

    // a rival worth a call: in the top six, or within two places of the player
    bool Notable(int i) => rank[i] <= 5 || System.Math.Abs(rank[i] - myRank) <= 2;

    // the field: rival pit stops, a rival's fastest lap, rival-on-rival passes
    void Field(bool neutral)
    {
        var rv = view.rivals; int n = rPit.Length;
        for (int i = 0; i < n; i++)
        {
            var d = rv[i];
            // the pit lane
            if (d.InPit != rPit[i])
            {
                rPit[i] = d.InPit;
                if (d.InPit && Notable(i) && clock - fieldAt > 6f) { fieldAt = clock; Post(TField, pitOf[i], false, 5f); }
            }
            // a lap done: the fastest of the race so far? (from its fourth lap: never the standing start)
            double ll = d.lastLap;
            if (!double.IsNaN(ll) && ll != rLast[i])
            {
                rLast[i] = ll;
                if (ll > 0 && (double.IsNaN(fastest) || ll < fastest))
                {
                    bool call = !double.IsNaN(fastest) && d.lap >= 4 && !neutral && clock - fieldAt > 6f;
                    fastest = ll;
                    if (call) { fieldAt = clock; Post(TField, flOf[i], false, 6f); }
                }
            }
        }
        // a rival passes a rival: two places swapped, close on the road, seen on two scans in a row
        if (candA >= 0 && rank[candA] < rank[candB] && !rv[candA].InPit && !rv[candB].InPit)
        {
            passAt = clock;
            if (rank[candA] > 0 && !neutral && Notable(candA) && clock - fieldAt > 5f) { fieldAt = clock; Post(TField, passOf[candA], false, 4f); }
        }
        candA = candB = -1;
        for (int i = 0; i < n; i++)
        {
            if (rank[i] != rankPrev[i] - 1 || rv[i].InPit) continue;
            int j = rank[i] + 1 < order.Length ? order[rank[i] + 1] : -1;  // the car now just behind it
            if (j < 0 || rankPrev[j] != rank[i] || rv[j].InPit || System.Math.Abs(prog[i] - prog[j]) > 0.05) continue;
            if (candA < 0 || rank[i] < rank[candA]) { candA = i; candB = j; }
        }
        System.Array.Copy(rank, rankPrev, n);
    }

    // the order: order[k] = rival index in place k (-1 the player), rank[i] = rival i's place (0 = leading)
    void Sort()
    {
        int n = prog.Length, m = 0;
        order[m++] = -1;
        for (int i = 0; i < n; i++)
        {
            double p = prog[i]; int k = m++;
            while (k > 0 && (order[k - 1] < 0 ? mine : prog[order[k - 1]]) < p) { order[k] = order[k - 1]; k--; }
            order[k] = i;
        }
        for (int k = 0; k < m; k++) { int i = order[k]; if (i >= 0) rank[i] = k; else myRank = k; }
    }

    // fights: the player's (right behind the car ahead / a car right behind) and the field's (two rivals within 20 m for a
    // place in the top ten for 8 s)
    void Battles(bool neutral)
    {
        bool racing = !neutral && !view.inPit && view.lap >= 2;
        gapHist[gapHi] = gapA; gapHi = (gapHi + 1) % gapHist.Length;
        double was = gapHist[gapHi]; // 6 s ago
        chaseT = racing && gapA > 0 && gapA < 25 ? chaseT + 0.5f : 0f;
        pressT = racing && gapB > 0 && gapB < 18 ? pressT + 0.5f : 0f;
        if (chaseT >= 6f && clock - chaseAt > 60f)
        {
            chaseAt = clock; chaseT = 0f;
            Post(TBattle, was > 0 && was - gapA > 15 ? cChaseClose : cChaseNear, false, 8f, Chance(0.4) ? cBattleX : -1); // ("closing" only if it shrank)
        }
        else if (pressT >= 8f && clock - pressAt > 60f) { pressAt = clock; pressT = 0f; Post(TBattle, Var(vPress, ref lPress), false, 8f, Chance(0.3) ? cBattleX : -1); }
        // the field
        bool field = !neutral && view.lap >= 2;
        int m = order.Length, best = -1; double len = gm.CommentaryTrackLength;
        for (int k = 0; k + 1 < m && k < battleClip.Length; k++)
        {
            int a = order[k], b = order[k + 1];
            bool on = field && a >= 0 && b >= 0 && !view.rivals[a].InPit && !view.rivals[b].InPit && (prog[a] - prog[b]) * len < 20;
            fightT[k] = on ? fightT[k] + 0.5f : 0f;
            if (fightT[k] >= 8f && clock - fightAt[k] > 120f && best < 0) best = k;
        }
        if (best >= 0 && clock - battleAt > 45f && evClip[TBattle] < 0)
        {
            battleAt = clock; fightAt[best] = clock; fightT[best] = 0f;
            Post(TBattle, battleClip[best], false, 6f, Chance(0.3) ? cBattleX : -1);
        }
    }

    // the next line: an answer first, then the most important event once the quiet is over
    void Say()
    {
        if (playing || TeamRadio.Talking) return;
        if (replyClip >= 0)
        {
            if (replyAt < 0f) replyAt = clock + ReplyGap;
            if (clock < replyAt) return;
            int r = replyClip; replyClip = -1; Play(r, replyExpert); return;
        }
        if (!raceOn) return;
        int best = -1;
        for (int t = 0; t < TN; t++)
        {
            if (evClip[t] < 0) continue;
            if (clock > evExpires[t]) { evClip[t] = -1; continue; }
            if (clock < evNotBefore[t]) continue;
            if (best < 0) best = t;
        }
        if (best < 0) return;
        if (clock < lastEnd + (best <= TFlag ? 0.5f : Quiet)) return;
        int c = evClip[best]; evClip[best] = -1;
        Play(c, evExpert[best]);
        if (evReply[best] >= 0) { replyClip = evReply[best]; replyAt = -1f; replyExpert = !evExpert[best]; }
    }
}

// the order as the commentators see it, one pass over the field (Commentary, 5 times a second)
public partial class GameManager
{
    // ahead[k]: rival k ahead of the player; near[k]: rival k within 8 % of a lap on the road and not in the pits;
    // prog[k]: its race progress (laps, less its time penalties), mine: the player's; leader: the rival in front (-1 the
    // player); gapA / gapB: metres to the nearest car ahead / behind on the road (-1 none)
    internal int CommentaryOrder(bool[] ahead, bool[] near, double[] prog, out double mine, out int leader, out double gapA, out double gapB)
    {
        leader = -1; gapA = gapB = -1; mine = 0;
        if (track == null || rivals == null) return 1;
        double rl = RefLap(), len = track.length;
        mine = pLap + (idx < 0 ? 0 : (double)idx / track.N) - pitLoss / rl;
        double best = mine;
        int pos = 1, n = System.Math.Min(rivals.Count, ahead.Length);
        for (int k = 0; k < n; k++)
        {
            var d = rivals[k];
            double p = d.progress - RivalPen(k) / rl, m = (p - mine) * len;
            prog[k] = p;
            bool a = p > mine; ahead[k] = a; if (a) pos++;
            near[k] = !d.InPit && System.Math.Abs(p - mine) < 0.08;
            if (p > best) { best = p; leader = k; }
            if (d.InPit) continue;
            if (a) { if (gapA < 0 || m < gapA) gapA = m; }
            else if (gapB < 0 || -m < gapB) gapB = -m;
        }
        return pos;
    }
    internal double CommentaryTrackLength => track != null ? track.length : 0;
}
