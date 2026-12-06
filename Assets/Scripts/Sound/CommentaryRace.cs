// CommentaryRace.cs — the commentators during the race (Settings > Audio > Commentary: "Full race"; Adi, Dec 6: off by
// default), another part of Commentary (a partial class). It starts after the word on the player's start.
//  * Events, from a scan 5 times a second (GameManager.CommentaryOrder: one loop over the field): the player passes a car
//    or is passed (named when it is one car: "Our driver is past Voss!", "Rowe is through on our driver!"), the lead
//    changes ("Hartwell takes the lead!", "Our driver takes the lead!"), a rival wins, contact (a new damage hit), off the
//    track (grass / gravel at speed), a car on the player's gearbox or tail for a while, halfway / five to go / the final
//    lap, the player's pit stop, the safety car / VSC / green, rain, and the player's finish (win, podium, points,
//    champion). In a quiet spell (75 s) the expert says something general.
//  * A pass must hold for 0.8 s before it is called (no calls for a side-by-side see-saw) and is only called between
//    cars close on the road (not a pit stop's shuffle, not a lapped car). One event per topic waits at a time (the
//    newest replaces it), the most important first, ~2.5 s of quiet after a line (the finish cuts in at once), stale
//    ones dropped. The expert answers some of the lead's calls.
// Cost: the scan is one pass over ~21 rivals 5 times a second, the battle check twice a second; arrays made once per
// race; nothing allocates per frame.
using FormulaSim;
using UnityEngine;

public partial class Commentary
{
    // topics, most important first (the slot's index is its priority)
    const int TFinish = 0, TFlag = 1, TLead = 2, TPos = 3, TContact = 4, TOff = 5, TLap = 6, TPit = 7, TBattle = 8, TFill = 9, TN = 10;
    const float Quiet = 2.5f, FillQuiet = 75f, ReplyGap = 0.35f;
    readonly int[] evClip = new int[TN], evReply = new int[TN];
    readonly float[] evExpires = new float[TN], evNotBefore = new float[TN];
    readonly bool[] evExpert = new bool[TN];
    int replyClip = -1; float replyAt;

    bool raceOn, raceDone, winSaid, neutralPrev;
    int prevLap, prevSerial, prevWeather, prevHits, posNow, leaderConf, leaderRaw, fillUsed;
    float scanT, battleT, offT, chaseT, pressT, leaderT = -1f, contactAt = -99f, offAt = -99f, chaseAt = -99f, pressAt = -99f;
    bool pitPrev;
    bool[] aheadRaw = new bool[0], aheadConf = new bool[0], near = new bool[0]; float[] flipAt = new float[0];
    int[] leadOf = new int[0], winOf = new int[0], byOf = new int[0], onOf = new int[0];
    // variants (resolved once), the last one said of each set
    int[] vOv, vOvX, vLost, vLostX, vLeadYou, vHit, vHitX, vOff, vChase, vPress, vFill;
    int lOv = -1, lOvX = -1, lLost = -1, lLostX = -1, lLeadYou = -1, lHit = -1, lHitX = -1, lOff = -1, lChase = -1, lPress = -1;
    int cLeadX, cLeadLost, cOffX, cBattleX, cHalf, cTogo5, cFinal, cFinalLead, cPitIn, cPitOut, cSc, cVsc, cScIn, cGreen, cRain;
    int cWin, cWinX, cP2, cP3, cPts, cOut, cChamp;
    int fillMask;

    int[] Set(string a, string b, string c = null, string d = null, string e = null)
    {
        int n = 0; var t = new int[5];
        foreach (var nm in new[] { a, b, c, d, e }) { int k = Clip(nm); if (k >= 0) t[n++] = k; }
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
            vLeadYou = Set("lead_you_a", "lead_you_b"); vHit = Set("hit_a", "hit_b"); vHitX = Set("hitx_a", "hitx_b"); vOff = Set("off_a", "off_b");
            vChase = Set("chase_a", "chase_b"); vPress = Set("press_a", "press_b"); vFill = Set("fill_a", "fill_b", "fill_c", "fill_d", "fill_e");
            cLeadX = Clip("leadx"); cLeadLost = Clip("lead_lost"); cOffX = Clip("offx"); cBattleX = Clip("battlex"); cHalf = Clip("half"); cTogo5 = Clip("togo5");
            cFinal = Clip("final_a"); cFinalLead = Clip("final_lead"); cPitIn = Clip("pit_in"); cPitOut = Clip("pit_out");
            cSc = Clip("sc_out"); cVsc = Clip("vsc_out"); cScIn = Clip("sc_in"); cGreen = Clip("green"); cRain = Clip("rain");
            cWin = Clip("fin_win"); cWinX = Clip("fin_winx"); cP2 = Clip("fin_p2"); cP3 = Clip("fin_p3"); cPts = Clip("fin_pts"); cOut = Clip("fin_out"); cChamp = Clip("fin_champ");
        }
        var rv = view.rivals; int n = rv != null ? rv.Count : 0;
        if (aheadRaw.Length != n)
        {
            aheadRaw = new bool[n]; aheadConf = new bool[n]; near = new bool[n]; flipAt = new float[n];
            leadOf = new int[n]; winOf = new int[n]; byOf = new int[n]; onOf = new int[n];
        }
        for (int i = 0; i < n; i++)
        {
            string k = Key(rv[i].who.name);
            leadOf[i] = Clip("lead_" + k); winOf[i] = Clip("win_" + k); byOf[i] = Clip("by_" + k); onOf[i] = Clip("on_" + k);
        }
        posNow = gm.CommentaryOrder(aheadRaw, near, out leaderRaw, out _, out _);
        System.Array.Copy(aheadRaw, aheadConf, n);
        for (int i = 0; i < n; i++) flipAt[i] = -1f;
        leaderConf = leaderRaw; leaderT = -1f;
        prevLap = view.lap; prevSerial = view.rc != null ? view.rc.serial : 0; prevWeather = Weather.Index;
        prevHits = view.car != null ? view.car.damage.hits : 0; pitPrev = view.inPit; neutralPrev = view.rc != null && view.rc.Neutral;
        for (int t = 0; t < TN; t++) evClip[t] = -1;
        replyClip = -1; raceDone = winSaid = false; fillUsed = 0; fillMask = 0;
        scanT = battleT = offT = chaseT = pressT = 0f; contactAt = offAt = chaseAt = pressAt = -99f;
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
        // ---- the scan: places, the lead, the winner
        if ((scanT -= dt) <= 0f)
        {
            scanT = 0.2f;
            posNow = gm.CommentaryOrder(aheadRaw, near, out leaderRaw, out double gapA, out double gapB);
            Places();
            Leader();
            // a rival takes the flag first
            if (!winSaid && leaderRaw >= 0 && view.rivals[leaderRaw].lap > view.laps)
            {
                winSaid = true; Post(TFinish, winOf[leaderRaw], false, 8f);
            }
            // battles, twice a second
            if ((battleT -= 0.2f) <= 0f)
            {
                battleT = 0.5f;
                bool racing = !neutral && !view.inPit && view.lap >= 2;
                chaseT = racing && gapA > 0 && gapA < 25 ? chaseT + 0.5f : 0f;
                pressT = racing && gapB > 0 && gapB < 18 ? pressT + 0.5f : 0f;
                if (chaseT >= 6f && clock - chaseAt > 60f) { chaseAt = clock; chaseT = 0f; Post(TBattle, Var(vChase, ref lChase), false, 8f, Chance(0.4) ? cBattleX : -1); }
                else if (pressT >= 8f && clock - pressAt > 60f) { pressAt = clock; pressT = 0f; Post(TBattle, Var(vPress, ref lPress), false, 8f, Chance(0.3) ? cBattleX : -1); }
            }
        }
        // ---- contact (a new hit), off the track
        var car = view.car;
        if (car != null && car.damage.hits != prevHits)
        {
            prevHits = car.damage.hits;
            if (clock - contactAt > 8f) { contactAt = clock; Post(TContact, Var(vHit, ref lHit), false, 5f, Chance(0.6) ? Var(vHitX, ref lHitX) : -1); }
        }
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
        // ---- a quiet spell: the expert (each line once a race, three at most)
        if (!playing && clock - lastEnd > FillQuiet && view.lap >= 2 && !neutral && fillUsed < 3 && vFill.Length > 0 && evClip[TFill] < 0)
        {
            int k = rng.Next(vFill.Length);
            for (int j = 0; j < vFill.Length && (fillMask & (1 << k)) != 0; j++) k = (k + 1) % vFill.Length;
            if ((fillMask & (1 << k)) == 0) { fillMask |= 1 << k; fillUsed++; Post(TFill, vFill[k], true, 10f); }
        }
        Say();
    }

    // the player's finish: at once, over anything (Update calls it before the results page can stop the race)
    void Finish()
    {
        raceDone = true; for (int t = 0; t < TN; t++) evClip[t] = -1; replyClip = -1;
        int pos = posNow = gm.CommentaryOrder(aheadRaw, near, out _, out _, out _);
        bool champ = view.seasonRound && Season.Over && Season.Rank(0) == 1;
        int c = pos == 1 ? cWin : pos == 2 ? cP2 : pos == 3 ? cP3 : pos <= 10 ? cPts : cOut;
        replyClip = champ ? cChamp : pos == 1 ? cWinX : -1; replyAt = -1f; replyExpert = !champ;
        Cut(c, false);
    }

    // the player's places: a rival close on the road on the other side of the player for 0.8 s
    void Places()
    {
        int n = aheadRaw.Length, gained = 0, lost = 0, who = -1;
        bool silent = view.inPit || (view.rc != null && view.rc.Neutral);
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
        else Post(TLead, leadOf[leaderConf], false, 8f);
    }

    bool replyExpert;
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
    // ahead[k]: rival k ahead of the player; near[k]: rival k within ~8 % of a lap on the road and not in the pits;
    // leader: the rival in front (-1 the player); gapA / gapB: metres to the nearest car ahead / behind (-1 none)
    internal int CommentaryOrder(bool[] ahead, bool[] near, out int leader, out double gapA, out double gapB)
    {
        leader = -1; gapA = gapB = -1;
        if (track == null || rivals == null) return 1;
        double rl = RefLap(), mine = pLap + (idx < 0 ? 0 : (double)idx / track.N) - pitLoss / rl, best = mine, len = track.length;
        int pos = 1, n = System.Math.Min(rivals.Count, ahead.Length);
        for (int k = 0; k < n; k++)
        {
            var d = rivals[k];
            double p = d.progress - RivalPen(k) / rl, m = (p - mine) * len;
            bool a = p > mine; ahead[k] = a; if (a) pos++;
            near[k] = !d.InPit && System.Math.Abs(p - mine) < 0.08;
            if (p > best) { best = p; leader = k; }
            if (d.InPit) continue;
            if (a) { if (gapA < 0 || m < gapA) gapA = m; }
            else if (gapB < 0 || -m < gapB) gapB = -m;
        }
        return pos;
    }
}
