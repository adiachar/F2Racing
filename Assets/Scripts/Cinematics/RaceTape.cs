// RaceTape.cs — the whole race as a recording (Adi, Dec 13: "record every race by default ... the complete race, not
// just the last 60 seconds"). Not a video: what CarModel.Apply needs to draw every car again (position, heading,
// steering, wheel turn, brake light; the player's car also its body lean and rear wheel), 20 times a second. The
// replay (GameManager: TV cameras, any point of the race, faster or slower) and the post-race film draw from it.
// What it costs:
//  * memory: 12 bytes a car a pose (position as floats, heading in 16 bits, steering, wheel turn + brake in a byte
//    each), the player's car 8 more (body lean, rear wheel, and for its steering wheel's display: rpm, gear, battery,
//    ERS): 22 cars = 5.4 KB a second, 19 MB for an hour (a 10-lap race ~6 MB); and every car's race progress (laps,
//    the running order's one measure, GameManager.LiveProg) 5 times a second for the saved video's HUD (ReplayHud.cs:
//    the tower's order and gaps, the lap): 4 bytes a car, +0.44 KB a second for 22 cars;
//  * frame time: 22 small writes 20 times a second; nothing allocated while racing: the blocks (1024 poses = 51 s) are
//    made before the start for the race's expected length, one more only if the race runs past it;
//  * it is freed as soon as the results page is left (GameManager.TapeKeep), unless a video of it is being saved.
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

    struct Packed { public float x, y; public ushort h; public sbyte d; public byte sb; }   // sb: wheel turn (7 bits) + brake (bit 7)
    struct Extra { public sbyte lon, lat, gear, kw; public byte sr, rpm, soc, ers; }       // the player's car only
    sealed class Blk { public Packed[] p; public Extra[] e; public float[] g; }                // g: race progress, cars x ProgBlock

    readonly List<Blk> blocks = new List<Blk>();
    int cars, count;

    public int Cars => cars;
    public int Count => count;
    public float Seconds => count > 1 ? (count - 1) / (float)Hz : 0f;
    public bool Empty => count < 2;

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

    Blk NewBlock() => new Blk { p = new Packed[cars * Block], e = new Extra[Block], g = new float[cars * ProgBlock] };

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

    // race progress (laps), on the poses ProgDue says (every ProgEvery-th): after Me / Car, before Next
    public bool ProgDue => count % ProgEvery == 0;
    public void Prog(int car, float laps)
    {
        if (car < 0 || car >= cars || count % ProgEvery != 0) return;
        blocks[count / Block].g[car * ProgBlock + (count % Block) / ProgEvery] = laps;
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

    public void ReadDash(int i, out Dash r)
    {
        i = Mathf.Clamp(i, 0, Mathf.Max(0, count - 1));
        var e = blocks[i / Block].e[i % Block];
        r = new Dash { rpm = e.rpm * (1f / 200f), gear = e.gear, soc = e.soc * (1f / 250f), kw = e.kw * 4f, ers = e.ers };
    }
}
