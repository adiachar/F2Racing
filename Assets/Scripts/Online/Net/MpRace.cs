// MpRace.cs — the race stream of a room (Docs/MULTIPLAYER.md, "Phase 3"): this phone's car out about 10 times a second
// (op 9), every other racer's car in (op 105, one packet a room tick), and where each remote car is drawn now
// (interpolated 0.2 s behind the room's clock, extrapolated at most 0.3 s when packets are late, hidden after 3 s).
// Pure C#: the game (GameManagerOnline) reads cars from here; tests in Tools/NetCheck.
//
// Layout of one car, 20 bytes little-endian (the room's rooms.ts mirrors it): 0 slot (the room sets it: index in the
// race's grid), 1 lap, 2 flags (1 pit, 2 finished, 4 ghost, 8 reset: a jump is fine), 3 steer (int8, -127..127),
// 4 x, 8 y (float32, m), 12 progress (float32, laps + fraction of a lap), 16 heading (uint16, 0..2 pi),
// 18 speed (uint16, cm/s). Packet 105: 0 room tick (uint16), 2 count, 3 0, then the cars.
//
// Memory: fixed buffers made once per race; decoding a packet allocates nothing (the socket's text is the only
// allocation, about 10 a second). Sending builds one string a send.
using System;
using System.Text;

namespace F2Online
{
    public struct MpCar
    {
        public int Slot, Lap, Flags;
        public float Steer;            // -1..1
        public float X, Y, Progress, Heading, Speed;
        public const int Pit = 1, Finished = 2, Ghost = 4, Reset = 8;
    }

    public sealed class MpRace
    {
        public const int CarBytes = 20, MaxCars = 20, OpCar = 9, OpCars = 105;
        public const double TickSec = 0.1;          // the room's tick (rooms.ts ROOM_TICK = 10)
        public const double Delay = 0.2;            // drawn this far behind the newest room time
        public const double MaxAhead = 0.3;         // extrapolated at most this far past the newest packet
        public const double StaleSec = 3;           // no packet for this long: the car is hidden
        public const double SendEvery = 0.1;        // this phone's car, 10 a second
        const int Keep = 8;                         // packets kept a car (0.8 s)

        // one car's last packets, oldest first in a ring
        sealed class Track
        {
            public readonly MpCar[] Car = new MpCar[Keep];
            public readonly double[] At = new double[Keep];   // room time of each (seconds)
            public int Head, Count;
            public double LastRecv = -1e9;                    // this phone's clock when the newest came
        }

        readonly Track[] tracks = new Track[MaxCars];
        public int MySlot = -1;                     // this phone's slot (-1: a viewer)
        public int Slots;                           // racers on the grid
        double offset = double.NaN;                 // this phone's clock minus the room's time, smallest seen
        int lastTick = -1; long tickBase;           // the room tick (uint16) unwrapped
        public int Packets, BadPackets;

        public MpRace() { for (int i = 0; i < MaxCars; i++) tracks[i] = new Track(); }

        public void Begin(int slots, int mySlot)
        {
            Slots = Math.Min(slots, MaxCars); MySlot = mySlot;
            for (int i = 0; i < MaxCars; i++) { var t = tracks[i]; t.Head = 0; t.Count = 0; t.LastRecv = -1e9; }
            offset = double.NaN; lastTick = -1; tickBase = 0; Packets = 0; BadPackets = 0;
            sendAt = -1; sentAny = false;
        }

        // ---- in ----

        // a packet 105 (bytes from the socket); now: this phone's clock
        public void Take(byte[] b, int len, double now)
        {
            if (len < 4 || (len - 4) % CarBytes != 0 || b[2] * CarBytes + 4 != len) { BadPackets++; return; }
            int tick = b[0] | (b[1] << 8);
            if (lastTick >= 0)
            {
                int d = tick - lastTick;
                if (d < -32768) tickBase += 65536; else if (d > 32768) tickBase -= 65536;
            }
            lastTick = tick;
            double at = (tickBase + tick) * TickSec;
            double off = now - at;
            // the smallest offset is the quickest packet; let it creep up slowly so a clock that drifts is followed
            if (double.IsNaN(offset) || off < offset) offset = off; else offset += 0.002;
            Packets++;
            for (int i = 0, o = 4; i < b[2]; i++, o += CarBytes)
            {
                int slot = b[o];
                if (slot >= MaxCars || slot == MySlot) continue;
                var t = tracks[slot];
                int newest = (t.Head + t.Count - 1) % Keep;
                if (t.Count > 0 && at <= t.At[newest]) continue;      // late or twice
                int w = t.Count < Keep ? (t.Head + t.Count) % Keep : t.Head;
                if (t.Count < Keep) t.Count++; else t.Head = (t.Head + 1) % Keep;
                Decode(b, o, ref t.Car[w]);
                t.At[w] = at; t.LastRecv = now;
            }
        }

        // where slot's car is drawn now (false: no car to draw: nothing yet, or nothing for StaleSec)
        public bool Pose(int slot, double now, out MpCar c)
        {
            c = default(MpCar);
            if (slot < 0 || slot >= MaxCars || double.IsNaN(offset)) return false;
            var t = tracks[slot];
            if (t.Count == 0 || now - t.LastRecv > StaleSec) return false;
            double rt = now - offset - Delay;                         // room time to draw
            int newest = (t.Head + t.Count - 1) % Keep;
            if (rt >= t.At[newest] || t.Count == 1)
            {
                c = t.Car[newest];
                double ahead = Math.Min(Math.Max(rt - t.At[newest], 0), MaxAhead);
                if ((c.Flags & MpCar.Finished) == 0 && ahead > 0)
                {
                    c.X += (float)(Math.Cos(c.Heading) * c.Speed * ahead);
                    c.Y += (float)(Math.Sin(c.Heading) * c.Speed * ahead);
                }
                return true;
            }
            int a = t.Head;
            if (rt <= t.At[a]) { c = t.Car[a]; return true; }
            for (int k = 1; k < t.Count; k++)
            {
                int bI = (t.Head + k) % Keep;
                if (rt > t.At[bI]) { a = bI; continue; }
                var p = t.Car[a]; var q = t.Car[bI];
                if ((q.Flags & MpCar.Reset) != 0) { c = rt - t.At[a] < t.At[bI] - rt ? p : q; return true; }
                float f = (float)((rt - t.At[a]) / (t.At[bI] - t.At[a]));
                c = q;
                c.X = p.X + (q.X - p.X) * f; c.Y = p.Y + (q.Y - p.Y) * f;
                c.Progress = p.Progress + (q.Progress - p.Progress) * f;
                c.Speed = p.Speed + (q.Speed - p.Speed) * f;
                c.Steer = p.Steer + (q.Steer - p.Steer) * f;
                c.Heading = AngleLerp(p.Heading, q.Heading, f);
                return true;
            }
            c = t.Car[newest];
            return true;
        }

        // the newest packet of slot (the timing tower: lap, progress, flags), false when none
        public bool Newest(int slot, out MpCar c)
        {
            c = default(MpCar);
            if (slot < 0 || slot >= MaxCars) return false;
            var t = tracks[slot];
            if (t.Count == 0) return false;
            c = t.Car[(t.Head + t.Count - 1) % Keep];
            return true;
        }

        static float AngleLerp(float a, float b, float f)
        {
            double d = b - a;
            while (d > Math.PI) d -= 2 * Math.PI;
            while (d < -Math.PI) d += 2 * Math.PI;
            return (float)(a + d * f);
        }

        // ---- out ----

        double sendAt;
        readonly byte[] one = new byte[CarBytes];
        public const float JumpFlag = 25;           // m from the last car sent: sent with flag Reset (Back to track, a stalled phone)
        float sentX, sentY; bool sentAny;

        // true when this phone's car is due to go out now (about 10 a second)
        public bool SendDue(double now)
        {
            if (MySlot < 0 || now < sendAt) return false;
            sendAt = sendAt < 0 || now - sendAt > SendEvery ? now + SendEvery : sendAt + SendEvery;
            return true;
        }

        // the car as the 20 bytes the room takes
        public byte[] Encode(ref MpCar c)
        {
            var b = one;
            // a car put back on the track (or a phone that stalled) jumps: the room takes a jump only with flag Reset
            float jx = c.X - sentX, jy = c.Y - sentY;
            int flags = c.Flags | (sentAny && jx * jx + jy * jy > JumpFlag * JumpFlag ? MpCar.Reset : 0);
            sentX = c.X; sentY = c.Y; sentAny = true;
            b[0] = (byte)Math.Max(MySlot, 0); b[1] = (byte)Math.Min(Math.Max(c.Lap, 0), 255); b[2] = (byte)flags;
            b[3] = (byte)(sbyte)Math.Round(Clamp(c.Steer, -1, 1) * 127);
            PutF(b, 4, c.X); PutF(b, 8, c.Y); PutF(b, 12, c.Progress);
            double h = c.Heading % (2 * Math.PI); if (h < 0) h += 2 * Math.PI;
            PutU16(b, 16, (int)Math.Round(h / (2 * Math.PI) * 65535));
            PutU16(b, 18, (int)Math.Round(Clamp(c.Speed, 0, 655) * 100));
            return b;
        }

        public static void Decode(byte[] b, int o, ref MpCar c)
        {
            c.Slot = b[o]; c.Lap = b[o + 1]; c.Flags = b[o + 2];
            c.Steer = (sbyte)b[o + 3] / 127f;
            c.X = GetF(b, o + 4); c.Y = GetF(b, o + 8); c.Progress = GetF(b, o + 12);
            c.Heading = (float)((b[o + 16] | (b[o + 17] << 8)) / 65535.0 * 2 * Math.PI);
            c.Speed = (b[o + 18] | (b[o + 19] << 8)) / 100f;
        }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
        static void PutU16(byte[] b, int o, int v) { v = v < 0 ? 0 : v > 65535 ? 65535 : v; b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        static void PutF(byte[] b, int o, float v)
        {
            int i = BitConverter.SingleToInt32Bits(v);
            b[o] = (byte)i; b[o + 1] = (byte)(i >> 8); b[o + 2] = (byte)(i >> 16); b[o + 3] = (byte)(i >> 24);
        }
        static float GetF(byte[] b, int o)
        {
            int i = b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
            return BitConverter.Int32BitsToSingle(i);
        }

        // ---- base64 without allocating (the socket's JSON carries the bytes as base64) ----

        static readonly sbyte[] B64 = MakeB64();
        static sbyte[] MakeB64()
        {
            var t = new sbyte[128];
            for (int i = 0; i < 128; i++) t[i] = -1;
            const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
            for (int i = 0; i < 64; i++) t[a[i]] = (sbyte)i;
            return t;
        }

        // decodes s[from, from + n) into into; the byte count, -1 when it isn't base64 or does not fit
        public static int FromBase64(string s, int from, int n, byte[] into)
        {
            int bits = 0, acc = 0, len = 0;
            for (int i = from; i < from + n; i++)
            {
                char ch = s[i];
                if (ch == '=') break;
                if (ch >= 128 || B64[ch] < 0) return -1;
                acc = (acc << 6) | (B64[ch] & 63); bits += 6;
                if (bits >= 8) { bits -= 8; if (len >= into.Length) return -1; into[len++] = (byte)(acc >> bits); acc &= (1 << bits) - 1; }
            }
            return len;
        }

        // the base64 of bytes[0, n) into sb (no new string until the caller sends)
        public static void ToBase64(byte[] bytes, int n, StringBuilder sb)
        {
            const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
            int i = 0;
            for (; i + 2 < n; i += 3)
            {
                int v = (bytes[i] << 16) | (bytes[i + 1] << 8) | bytes[i + 2];
                sb.Append(a[v >> 18]).Append(a[(v >> 12) & 63]).Append(a[(v >> 6) & 63]).Append(a[v & 63]);
            }
            if (i < n)
            {
                int v = bytes[i] << 16; if (i + 1 < n) v |= bytes[i + 1] << 8;
                sb.Append(a[v >> 18]).Append(a[(v >> 12) & 63]);
                sb.Append(i + 1 < n ? a[(v >> 6) & 63] : '=').Append('=');
            }
        }
    }
}
