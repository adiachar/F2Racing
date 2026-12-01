// LapRecords.cs — the player's lap records per circuit and car class (Practice, GameManagerPractice.cs), kept between
// sessions: best lap with its three sectors, the best of each sector (the ideal lap), the last laps, laps driven,
// and the best lap's ghost (GhostLap: sparse pose samples). Two small files per circuit + class under
// persistentDataPath/laps: "<key>.rec" (written once a lap, ~0.2 KB) and "<key>.ghost" (only on a new record,
// ~3 KB per 10 s of lap at 10 samples a second). Nothing here runs per frame.
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class LapRecord
{
    public const int Recent = 5;
    public double best = double.NaN;                              // best valid lap (s)
    public readonly double[] bestSec = { double.NaN, double.NaN, double.NaN };  // the best lap's sectors
    public readonly double[] topSec = { double.NaN, double.NaN, double.NaN };   // the best of each sector (ideal lap)
    public readonly double[] recent = new double[Recent];          // newest first
    public readonly bool[] recentOk = new bool[Recent];
    public int recentN, laps;
    public long bestWhen;                                          // DateTime ticks of the best lap
    public double Ideal => double.IsNaN(topSec[0]) || double.IsNaN(topSec[1]) || double.IsNaN(topSec[2]) ? double.NaN : topSec[0] + topSec[1] + topSec[2];
}

// one lap as pose samples: t (s into the lap), position, rotation (the car model's root)
public sealed class GhostLap
{
    public const int Max = 6000;                                   // 10 min at 10 Hz
    public readonly float[] t = new float[Max];
    public readonly Vector3[] p = new Vector3[Max];
    public readonly Quaternion[] q = new Quaternion[Max];
    public int n; public double lapTime = double.NaN;
    public void Clear() { n = 0; lapTime = double.NaN; }
    public bool Add(float time, Vector3 pos, Quaternion rot)
    {
        if (n >= Max) return false;
        t[n] = time; p[n] = pos; q[n] = rot; n++;
        return true;
    }
    public float Length => n > 0 ? t[n - 1] : 0f;

    // the pose at time s (Catmull-Rom on position, slerp on rotation); cur: the caller's cursor (moves forward)
    public bool Sample(float s, ref int cur, out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (n < 2 || s < 0f || s > t[n - 1]) return false;
        if (cur < 0 || cur >= n - 1 || t[cur] > s) cur = 0;
        while (cur < n - 2 && t[cur + 1] <= s) cur++;
        int i = cur; float t0 = t[i], t1 = t[i + 1], dt = Mathf.Max(1e-4f, t1 - t0), u = Mathf.Clamp01((s - t0) / dt);
        Vector3 p0 = p[i], p1 = p[i + 1];
        // tangents from the neighbours, scaled to this segment's duration (uneven frame times give uneven gaps)
        Vector3 m0 = i > 0 ? (p1 - p[i - 1]) * (dt / Mathf.Max(1e-4f, t1 - t[i - 1])) : p1 - p0;
        Vector3 m1 = i + 2 < n ? (p[i + 2] - p0) * (dt / Mathf.Max(1e-4f, t[i + 2] - t0)) : p1 - p0;
        float u2 = u * u, u3 = u2 * u;
        pos = (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * m0 + (-2f * u3 + 3f * u2) * p1 + (u3 - u2) * m1;
        rot = Quaternion.Slerp(q[i], q[i + 1], u);
        return true;
    }

    public void CopyFrom(GhostLap o)
    {
        n = o.n; lapTime = o.lapTime;
        System.Array.Copy(o.t, t, n); System.Array.Copy(o.p, p, n); System.Array.Copy(o.q, q, n);
    }
}

public static class LapRecords
{
    const int RecVer = 1, GhostVer = 1;
    static readonly Dictionary<string, LapRecord> cache = new Dictionary<string, LapRecord>();

    public static string Key(string circuitId, int carClass) => circuitId + "_" + carClass;
    static string Dir => Path.Combine(Application.persistentDataPath, "laps");

    public static LapRecord Get(string key)
    {
        if (cache.TryGetValue(key, out var r)) return r;
        r = new LapRecord();
        try
        {
            string f = Path.Combine(Dir, key + ".rec");
            if (File.Exists(f))
                using (var br = new BinaryReader(File.OpenRead(f)))
                {
                    if (br.ReadInt32() == RecVer)
                    {
                        r.best = br.ReadDouble();
                        for (int i = 0; i < 3; i++) r.bestSec[i] = br.ReadDouble();
                        for (int i = 0; i < 3; i++) r.topSec[i] = br.ReadDouble();
                        r.laps = br.ReadInt32(); r.bestWhen = br.ReadInt64();
                        r.recentN = Mathf.Clamp(br.ReadInt32(), 0, LapRecord.Recent);
                        for (int i = 0; i < r.recentN; i++) { r.recent[i] = br.ReadDouble(); r.recentOk[i] = br.ReadBoolean(); }
                    }
                }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords: " + e.Message); r = new LapRecord(); }
        cache[key] = r;
        return r;
    }

    public static void Save(string key, LapRecord r)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            using (var bw = new BinaryWriter(File.Create(Path.Combine(Dir, key + ".rec"))))
            {
                bw.Write(RecVer); bw.Write(r.best);
                for (int i = 0; i < 3; i++) bw.Write(r.bestSec[i]);
                for (int i = 0; i < 3; i++) bw.Write(r.topSec[i]);
                bw.Write(r.laps); bw.Write(r.bestWhen); bw.Write(r.recentN);
                for (int i = 0; i < r.recentN; i++) { bw.Write(r.recent[i]); bw.Write(r.recentOk[i]); }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords: " + e.Message); }
    }

    // a finished lap: into the recent list; a valid one may set sector bests and the record. Returns true on a new record.
    public static bool AddLap(LapRecord r, double lap, bool valid, double s1, double s2, double s3)
    {
        for (int i = LapRecord.Recent - 1; i > 0; i--) { r.recent[i] = r.recent[i - 1]; r.recentOk[i] = r.recentOk[i - 1]; }
        r.recent[0] = lap; r.recentOk[0] = valid; r.recentN = Mathf.Min(LapRecord.Recent, r.recentN + 1); r.laps++;
        if (!valid) return false;
        double[] s = { s1, s2, s3 };
        for (int i = 0; i < 3; i++) if (s[i] > 0 && (double.IsNaN(r.topSec[i]) || s[i] < r.topSec[i])) r.topSec[i] = s[i];
        if (!double.IsNaN(r.best) && lap >= r.best) return false;
        r.best = lap; r.bestWhen = System.DateTime.Now.Ticks;
        for (int i = 0; i < 3; i++) r.bestSec[i] = s[i];
        return true;
    }

    public static bool LoadGhost(string key, GhostLap g)
    {
        g.Clear();
        try
        {
            string f = Path.Combine(Dir, key + ".ghost");
            if (!File.Exists(f)) return false;
            using (var br = new BinaryReader(File.OpenRead(f)))
            {
                if (br.ReadInt32() != GhostVer) return false;
                double lt = br.ReadDouble(); int n = br.ReadInt32();
                if (n < 2 || n > GhostLap.Max) return false;
                for (int i = 0; i < n; i++)
                    g.Add(br.ReadSingle(), new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()), new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()));
                g.lapTime = lt;
            }
            return true;
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords ghost: " + e.Message); g.Clear(); return false; }
    }

    public static void SaveGhost(string key, GhostLap g)
    {
        if (g.n < 2) return;
        try
        {
            Directory.CreateDirectory(Dir);
            using (var bw = new BinaryWriter(File.Create(Path.Combine(Dir, key + ".ghost"))))
            {
                bw.Write(GhostVer); bw.Write(g.lapTime); bw.Write(g.n);
                for (int i = 0; i < g.n; i++)
                {
                    bw.Write(g.t[i]); var p = g.p[i]; bw.Write(p.x); bw.Write(p.y); bw.Write(p.z);
                    var q = g.q[i]; bw.Write(q.x); bw.Write(q.y); bw.Write(q.z); bw.Write(q.w);
                }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords ghost: " + e.Message); }
    }

    // "1:23.456", "—" for none (menu text, built when the page changes, not per frame)
    public static string Fmt(double t)
    {
        if (double.IsNaN(t) || t <= 0) return "—";
        int m = (int)(t / 60); double s = t - m * 60;
        return m > 0 ? m + ":" + s.ToString("00.000") : s.ToString("0.000");
    }
}
