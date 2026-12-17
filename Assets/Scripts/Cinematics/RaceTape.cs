// RaceTape.cs — the whole race as a recording (Adi, Dec 13: "record every race by default ... the complete race, not
// just the last 60 seconds"). Not a video: what CarModel.Apply needs to draw every car again (position, heading,
// steering, wheel turn, brake light; the player's car also its body lean and rear wheel), 20 times a second. The
// replay (GameManager: TV cameras, any point of the race, faster or slower) and the post-race film draw from it.
// What it costs:
//  * memory: 12 bytes a car a pose (position as floats, heading in 16 bits, steering, wheel turn + brake in a byte
//    each), the player's car 8 more (body lean, rear wheel, and for its steering wheel's display: rpm, gear, battery,
//    ERS): 22 cars = 5.4 KB a second, 19 MB for an hour (a 10-lap race ~6 MB); and every car's race progress (laps,
//    the running order's one measure, GameManager.LiveProg) 5 times a second for the saved video's HUD (ReplayHud.cs:
//    the tower's order and gaps, the lap): 4 bytes a car, +0.44 KB a second for 22 cars; and the sound the cars made
//    for the saved video's sound (Dec 17): the player's car as EngineAudio was fed (throttle, tyres, surfaces, shifts:
//    24 bytes), each rival's revs, gear and throttle (3 bytes): +1.7 KB a second for 22 cars (a 10-lap race ~1 MB);
//    and the player's tyres for the saved video's HUD (Adi, Dec 17: "show tyre wear and tyre temperature"): each tyre's
//    wear, the temperature the grip feels front and rear, the set and compound, 5 times a second (8 bytes: 40 B a second);
//  * frame time: 22 small writes 20 times a second (and the sound's ~90 bytes); nothing allocated while racing: the blocks (1024 poses = 51 s) are
//    made before the start for the race's expected length, one more only if the race runs past it;
//  * it is freed as soon as the results page is left (GameManager.TapeKeep), unless a video of it is waiting in
//    Downloads (the video owns it then and frees it when it is saved or cancelled).
using System.Collections.Generic;
using UnityEngine;

public sealed class RaceTape
{
    public const int Hz = 20, Block = 1024;
    public const int ProgEvery = 4, ProgBlock = Block / ProgEvery; // race progress: every 4th pose (5 Hz)
    const float MaxSeconds = 3f * 3600f;        // a longer session stops recording (and keeps what it has)
    const float Tau = Mathf.PI * 2f;

    // a decoded pose (what the replay draws with)
    public struct Pose { public float x, y, h, d, sf, sr, lon, lat; public bool brake; }
    // the player's car's steering-wheel display at that pose
    public struct Dash { public float rpm, soc, kw; public int gear, ers; }
    // the player's tyres at a moment: wear per tyre (0 new .. 1 gone; FL, FR, RL, RR), the temperature the grip feels per
    // axle (deg C; temps false: a car without tyre temperatures), the set (Weather tyre set) and the compound fitted
    public struct Tyres { public float w0, w1, w2, w3, tF, tR; public int set, compound; public bool temps; }
    // the player's car's sound at that pose: EngineAudio's inputs as the game fed them (GameManager's audio block,
    // EngineAudio.Feed / FeedTyres, DriverFeel.FeedAudio); the saved video's sound is made from these
    public struct Sound
    {
        public float thr, slide, slipF, slipR, gripF, gripR, lockFront, lonR, spinSpeed, lockRear, boost, vib, scrape, tow, pan;
        public float loadF, loadR, wheelspin, lockup, gravel, grass, kerb, sausage, asphF, asphR, skidF, absF;
        public bool onKerb, onAsphalt, shifting; public int surface;
    }

    struct Packed { public float x, y; public ushort h; public sbyte d; public byte sb; }   // sb: wheel turn (7 bits) + brake (bit 7)
    struct Extra { public sbyte lon, lat, gear, kw; public byte sr, rpm, soc, ers; }       // the player's car only
    // the player's sound (Sound, packed: shares x250, slips x80, loads x40, spin x4; sh: 4 wheel counts of 3 bits; fl: flags)
    struct Snd { public byte thr, slide, slipF, slipR, gripF, gripR, lockF, spin, lockR, boost, vib, scrape, tow, loadF, loadR, wsp, lku, asph, fl; public sbyte lonR, pan; public ushort sh; }
    struct RSnd { public ushort rpm; public byte gt; }                                       // a rival's revs, gear (4 bits) and throttle (4 bits)
    struct Tyr { public byte w0, w1, w2, w3, tF, tR, set, cmp; }                             // wear x250; temps deg C (255: none); set; compound
    sealed class Blk { public Packed[] p; public Extra[] e; public float[] g; public Snd[] s; public RSnd[] r; public Tyr[] t; } // g: race progress, cars x ProgBlock; s / r: sound; t: the player's tyres, ProgBlock

    readonly List<Blk> blocks = new List<Blk>();
    int cars, count;

    public int Cars => cars;
    public int Count => count;
    public float Seconds => count > 1 ? (count - 1) / (float)Hz : 0f;
    public bool Empty => count < 2;
    public int Owners;    // videos in Downloads saving this race (GameManagerVideo.cs): the game leaves it alone, the last of them frees it

    // a new race: cars = the player + the rivals; expectSeconds = how long it should run (its blocks are made now)
    public void Begin(int cars, float expectSeconds)
    {
        count = 0;
        if (cars != this.cars) blocks.Clear();
        this.cars = Mathf.Max(1, cars);
        int need = Mathf.CeilToInt(Mathf.Clamp(expectSeconds, 60f, MaxSeconds) * Hz / Block);
        while (blocks.Count < need) blocks.Add(NewBlock());
    }

    // the recording deleted: its memory goes back (the next race makes its blocks again)
    public void Release() { blocks.Clear(); blocks.TrimExcess(); count = 0; }

    Blk NewBlock() => new Blk { p = new Packed[cars * Block], e = new Extra[Block], g = new float[cars * ProgBlock], s = new Snd[Block], r = new RSnd[cars * Block], t = new Tyr[ProgBlock] };

    // ---------------------------------------------------------------- recording: Me (car 0), Car (1..), then Next
    // false: no room (past MaxSeconds); nothing is written then
    public bool Room()
    {
        if (count >= MaxSeconds * Hz) return false;
        int b = count / Block;
        while (b >= blocks.Count) blocks.Add(NewBlock()); // (only when a race runs past the length it was given)
        return true;
    }

    // rpm: share of the redline; gear -1 = reverse; soc: battery 0..1; kw: ERS power (+ deploy); ers: the display's mode
    public void Me(float x, float y, float h, float d, float sf, float sr, float lon, float lat, bool brake, float rpm, int gear, float soc, float kw, int ers)
    {
        var bk = blocks[count / Block]; int i = count % Block;
        bk.p[i] = Pack(x, y, h, d, sf, brake);
        bk.e[i] = new Extra
        {
            lon = SB(lon * 4f), lat = SB(lat * 4f), sr = (byte)((int)(Mathf.Repeat(sr, Tau) * (256f / Tau)) & 255),
            rpm = (byte)Mathf.Clamp(Mathf.RoundToInt(rpm * 200f), 0, 255), gear = (sbyte)Mathf.Clamp(gear, -1, 15),
            soc = (byte)Mathf.Clamp(Mathf.RoundToInt(soc * 250f), 0, 250), kw = SB(kw * 0.25f), ers = (byte)Mathf.Clamp(ers, 0, 3),
        };
    }

    public void Car(int car, float x, float y, float h, float d, float spin, bool brake)
    {
        if (car <= 0 || car >= cars) return;
        blocks[count / Block].p[car * Block + count % Block] = Pack(x, y, h, d, spin, brake);
    }

    // the sound: the player's car (EngineAudio's inputs, read after its Feed), a rival's revs, gear and throttle
    public void MeSound(EngineAudio a)
    {
        if (a == null) return;
        int sh = Mathf.Clamp(Mathf.RoundToInt(a.shGravel * 4f), 0, 4) | Mathf.Clamp(Mathf.RoundToInt(a.shGrass * 4f), 0, 4) << 3
               | Mathf.Clamp(Mathf.RoundToInt(a.shKerb * 4f), 0, 4) << 6 | Mathf.Clamp(Mathf.RoundToInt(a.shSausage * 4f), 0, 4) << 9;
        int fl = (a.onKerb ? 1 : 0) | (a.onAsphalt ? 2 : 0) | (a.shifting ? 4 : 0) | (a.skidF > 0.5f ? 8 : 0) | (a.absF > 0.5f ? 16 : 0) | (Mathf.Clamp(a.surface, 0, 3) << 5);
        blocks[count / Block].s[count % Block] = new Snd
        {
            thr = U8(a.throttle * 250f), slide = U8(a.slide * 100f), slipF = U8(a.slipF * 80f), slipR = U8(a.slipR * 80f),
            gripF = U8(a.gripF * 80f), gripR = U8(a.gripR * 80f), lockF = U8(a.lockFront * 250f), spin = U8(a.spinSpeed * 4f),
            lockR = U8(a.lockRear * 250f), boost = a.boostIn < 0f ? (byte)255 : U8(a.boostIn * 250f), vib = U8(a.vib * 250f),
            scrape = U8(a.scrape * 250f), tow = U8(a.tow * 250f), loadF = U8(a.loadF * 40f), loadR = U8(a.loadR * 40f),
            wsp = U8(a.wheelspin * 250f), lku = U8(a.lockup * 250f), lonR = SB(a.lonR * 6f), pan = SB(a.tyrePan * 127f),
            asph = (byte)(Mathf.Clamp(Mathf.RoundToInt(a.asphF * 2f), 0, 2) | Mathf.Clamp(Mathf.RoundToInt(a.asphR * 2f), 0, 2) << 2),
            sh = (ushort)sh, fl = (byte)fl,
        };
    }
    public void CarSound(int car, float rpm, int gear, float throttle)
    {
        if (car <= 0 || car >= cars) return;
        blocks[count / Block].r[car * Block + count % Block] = new RSnd
        {
            rpm = (ushort)Mathf.Clamp(Mathf.RoundToInt(rpm * 0.25f), 0, 65535),
            gt = (byte)(Mathf.Clamp(gear, 0, 15) | Mathf.Clamp(Mathf.RoundToInt(throttle * 15f), 0, 15) << 4),
        };
    }
    static byte U8(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(float.IsNaN(v) ? 0f : v), 0, 255);

    // race progress (laps), on the poses ProgDue says (every ProgEvery-th): after Me / Car, before Next
    public bool ProgDue => count % ProgEvery == 0;
    public void Prog(int car, float laps)
    {
        if (car < 0 || car >= cars || count % ProgEvery != 0) return;
        blocks[count / Block].g[car * ProgBlock + (count % Block) / ProgEvery] = laps;
    }

    // the player's tyres, on the same poses as the race progress (ProgDue); tF / tR NaN: no tyre temperatures
    public void MeTyres(float w0, float w1, float w2, float w3, float tF, float tR, int set, int compound)
    {
        if (count % ProgEvery != 0) return;
        blocks[count / Block].t[(count % Block) / ProgEvery] = new Tyr
        {
            w0 = U8(w0 * 250f), w1 = U8(w1 * 250f), w2 = U8(w2 * 250f), w3 = U8(w3 * 250f),
            tF = float.IsNaN(tF) ? (byte)255 : (byte)Mathf.Clamp(Mathf.RoundToInt(tF), 0, 254),
            tR = float.IsNaN(tR) ? (byte)255 : (byte)Mathf.Clamp(Mathf.RoundToInt(tR), 0, 254),
            set = (byte)Mathf.Clamp(set, 0, 255), cmp = (byte)Mathf.Clamp(compound, 0, 255),
        };
    }

    public void Next() => count++;

    static Packed Pack(float x, float y, float h, float d, float spin, bool brake)
    {
        int s = (int)(Mathf.Repeat(spin, Tau) * (128f / Tau)) & 127;
        return new Packed
        {
            x = x, y = y,
            h = (ushort)(Mathf.RoundToInt(Mathf.Repeat(h, Tau) * (65536f / Tau)) & 0xFFFF),
            d = SB(d * 200f),
            sb = (byte)(s | (brake ? 128 : 0)),
        };
    }
    static sbyte SB(float v) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(v), -127, 127);

    // ---------------------------------------------------------------- playback
    public void Read(int car, int i, out Pose r)
    {
        i = Mathf.Clamp(i, 0, Mathf.Max(0, count - 1));
        var bk = blocks[i / Block]; int k = i % Block;
        var p = bk.p[car * Block + k];
        float sf = (p.sb & 127) * (Tau / 128f);
        r = new Pose { x = p.x, y = p.y, h = p.h * (Tau / 65536f), d = p.d * (1f / 200f), sf = sf, sr = sf, brake = (p.sb & 128) != 0 };
        if (car == 0) { var e = bk.e[k]; r.sr = e.sr * (Tau / 256f); r.lon = e.lon * 0.25f; r.lat = e.lat * 0.25f; }
    }
    // a car's race progress t seconds into the recording (between the 5 Hz samples: a straight line)
    public float ReadProg(int car, float t)
    {
        int n = ProgCount; if (n == 0 || car < 0 || car >= cars) return 0f;
        float f = Mathf.Max(0f, t) * Hz / ProgEvery; int j = (int)f;
        if (j >= n - 1) return G(car, n - 1);
        return Mathf.LerpUnclamped(G(car, j), G(car, j + 1), f - j);
    }
    // when (seconds into the recording, not after tMax) the car first reached this progress: the tower's gap to the leader
    public float TimeAt(int car, float laps, float tMax)
    {
        int n = Mathf.Min(ProgCount, (int)(Mathf.Max(0f, tMax) * Hz / ProgEvery) + 1);
        if (n < 2 || car < 0 || car >= cars) return 0f;
        if (G(car, 0) >= laps) return 0f;
        int lo = 0, hi = n - 1;
        if (G(car, hi) < laps) return tMax;
        while (hi - lo > 1) { int m = (lo + hi) >> 1; if (G(car, m) < laps) lo = m; else hi = m; } // (progress only grows: the first sample past it)
        float a = G(car, lo), b = G(car, hi), k = b > a ? (laps - a) / (b - a) : 0f;
        return (lo + Mathf.Clamp01(k)) * ProgEvery / (float)Hz;
    }
    int ProgCount => (count + ProgEvery - 1) / ProgEvery;
    float G(int car, int j) { int i = j * ProgEvery; return blocks[i / Block].g[car * ProgBlock + (i % Block) / ProgEvery]; }

    // the player's sound t seconds in, between two poses (a straight line; flags from the nearer pose)
    public void ReadSound(float t, out Sound r)
    {
        float f = Mathf.Max(0f, t) * Hz; int i0 = Mathf.Clamp((int)f, 0, Mathf.Max(0, count - 1)), i1 = Mathf.Min(i0 + 1, Mathf.Max(0, count - 1));
        float a = Mathf.Clamp01(f - i0);
        var p = blocks[i0 / Block].s[i0 % Block]; var q = blocks[i1 / Block].s[i1 % Block];
        float L(byte x, byte y, float k) => (x + (y - x) * a) * k;
        float Ls(sbyte x, sbyte y, float k) => (x + (y - x) * a) * k;
        var n = a < 0.5f ? p : q;
        r = new Sound
        {
            thr = L(p.thr, q.thr, 1f / 250f), slide = L(p.slide, q.slide, 0.01f), slipF = L(p.slipF, q.slipF, 1f / 80f), slipR = L(p.slipR, q.slipR, 1f / 80f),
            gripF = L(p.gripF, q.gripF, 1f / 80f), gripR = L(p.gripR, q.gripR, 1f / 80f), lockFront = L(p.lockF, q.lockF, 1f / 250f),
            lonR = Ls(p.lonR, q.lonR, 1f / 6f), spinSpeed = L(p.spin, q.spin, 0.25f), lockRear = L(p.lockR, q.lockR, 1f / 250f),
            boost = n.boost == 255 ? -1f : (p.boost == 255 || q.boost == 255 ? n.boost : p.boost + (q.boost - p.boost) * a) * (1f / 250f),
            vib = L(p.vib, q.vib, 1f / 250f), scrape = L(p.scrape, q.scrape, 1f / 250f), tow = L(p.tow, q.tow, 1f / 250f),
            pan = Ls(p.pan, q.pan, 1f / 127f), loadF = L(p.loadF, q.loadF, 1f / 40f), loadR = L(p.loadR, q.loadR, 1f / 40f),
            wheelspin = L(p.wsp, q.wsp, 1f / 250f), lockup = L(p.lku, q.lku, 1f / 250f),
            gravel = (n.sh & 7) * 0.25f, grass = (n.sh >> 3 & 7) * 0.25f, kerb = (n.sh >> 6 & 7) * 0.25f, sausage = (n.sh >> 9 & 7) * 0.25f,
            asphF = (n.asph & 3) * 0.5f, asphR = (n.asph >> 2 & 3) * 0.5f, skidF = (n.fl & 8) != 0 ? 1f : 0f, absF = (n.fl & 16) != 0 ? 1f : 0f,
            onKerb = (n.fl & 1) != 0, onAsphalt = (n.fl & 2) != 0, shifting = (n.fl & 4) != 0, surface = n.fl >> 5 & 3,
        };
    }
    // a rival's revs, gear and throttle at a pose
    public void ReadCarSound(int car, int i, out float rpm, out int gear, out float throttle)
    {
        i = Mathf.Clamp(i, 0, Mathf.Max(0, count - 1));
        if (car <= 0 || car >= cars) { rpm = 4000f; gear = 1; throttle = 0f; return; }
        var s = blocks[i / Block].r[car * Block + i % Block];
        rpm = s.rpm * 4f; gear = s.gt & 15; throttle = (s.gt >> 4) * (1f / 15f);
    }

    // the player's tyres t seconds in (between the 5 Hz samples: a straight line; the set from the nearer one)
    public void ReadTyres(float t, out Tyres r)
    {
        int n = ProgCount; if (n == 0) { r = new Tyres { set = 0 }; return; }
        float f = Mathf.Max(0f, t) * Hz / ProgEvery; int j = Mathf.Min((int)f, n - 1), k = Mathf.Min(j + 1, n - 1);
        float a = k > j ? Mathf.Clamp01(f - j) : 0f;
        var p = Ty(j); var q = Ty(k); var near = a < 0.5f ? p : q;
        if (p.set != q.set) { p = near; q = near; a = 0f; } // (a pit stop between them: no blend from the old set to the new)
        bool temps = p.tF != 255 && q.tF != 255;
        r = new Tyres
        {
            w0 = (p.w0 + (q.w0 - p.w0) * a) * (1f / 250f), w1 = (p.w1 + (q.w1 - p.w1) * a) * (1f / 250f),
            w2 = (p.w2 + (q.w2 - p.w2) * a) * (1f / 250f), w3 = (p.w3 + (q.w3 - p.w3) * a) * (1f / 250f),
            tF = temps ? p.tF + (q.tF - p.tF) * a : float.NaN, tR = temps ? p.tR + (q.tR - p.tR) * a : float.NaN,
            set = near.set, compound = near.cmp, temps = temps,
        };
    }
    Tyr Ty(int j) { int i = j * ProgEvery; return blocks[i / Block].t[(i % Block) / ProgEvery]; }

    public void ReadDash(int i, out Dash r)
    {
        i = Mathf.Clamp(i, 0, Mathf.Max(0, count - 1));
        var e = blocks[i / Block].e[i % Block];
        r = new Dash { rpm = e.rpm * (1f / 200f), gear = e.gear, soc = e.soc * (1f / 250f), kw = e.kw * 4f, ers = e.ers };
    }
}
