// SoundLab: renders EngineAudio (the game's own synth, same source file) to WAV files so a change can be heard and
// measured without a phone. `dotnet run -c Release -- <outDir> [class 0|1|2|all] [view 0|1]`
using System.Reflection;
using FormulaSim;

public static class P
{
    const int Fs = 48000;
    static readonly BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static void Main(string[] a)
    {
        string dir = a.Length > 0 ? a[0] : "out"; Directory.CreateDirectory(dir);
        string cls = a.Length > 1 ? a[1] : "all"; string vws = a.Length > 2 ? a[2] : "0,1";
        foreach (int c in cls == "all" ? new[] { 0, 1, 2 } : new[] { int.Parse(cls) })
            foreach (var vs in vws.Split(',')) { int v = int.Parse(vs); Wav(Path.Combine(dir, $"class{c}_view{v}.wav"), Run(c, v)); }
    }

    // a full-throttle pull through the gears, a lift with downshifts, then a short idle: what a lap's straight + braking sounds like
    static float[] Run(int cc, int view)
    {
        var ea = new EngineAudio();
        var t = typeof(EngineAudio);
        t.GetMethod("Start", BF).Invoke(ea, null);
        var render = t.GetMethod("Render", BF);
        var cfg = CarConfig.ForClass(cc);
        double red = cfg.redline, idle = cfg.idleRpm;
        ea.carClass = cc; ea.view = view; ea.redline = (float)red; ea.feedSeq = 0;
        var outL = new List<float>();
        float rpm = (float)idle, thr = 0, speed = 0; int gear = 1;
        const int Blk = 480; var buf = new float[Blk * 2];
        double[] top = cfg.gearTopSpeeds;
        double T = 0; double total = 17;
        while (T < total)
        {
            // script: 0-1.5 s idle, 1.5-11 s full throttle upshifts, 11-14 s lift + downshifts, 14-17 s idle then blip
            if (T < 1.5) { thr = 0; rpm = (float)idle; speed = 0; }
            else if (T < 11)
            {
                thr = 1; double rate = (red - idle) / 1.5; rpm += (float)(rate * Blk / Fs * (gear == 1 ? 1.4 : 1.0) );
                if (rpm >= red * 0.975 && gear < top.Length) { gear++; ea.upSeq++; rpm = (float)(red * 0.975 * top[gear - 2] / top[gear - 1]); }
                speed = (float)(rpm / red * top[gear - 1] / 3.6);
                if (rpm > red) rpm = (float)red;
            }
            else if (T < 14)
            {
                thr = 0; rpm -= (float)(red * 0.12 * Blk / Fs); speed = (float)(rpm / red * top[gear - 1] / 3.6);
                if (rpm < red * 0.55 && gear > 2) { gear--; ea.downSeq++; rpm = (float)(rpm * top[gear] / top[gear - 1]); }
            }
            else { thr = T > 16 ? 0.6f : 0; rpm += ((float)idle + (thr > 0 ? 3000 : 0) - rpm) * 0.05f; speed *= 0.995f; }
            ea.rpm = rpm; ea.throttle = thr; ea.speed = speed;
            ea.boostIn = (float)Math.Clamp(thr * rpm / (red * 0.8), 0, 1);
            ea.feedSeq = 0; ea.shifting = false;
            Array.Clear(buf);
            render.Invoke(ea, new object[] { buf, 2, false });
            for (int i = 0; i < Blk; i++) outL.Add(buf[i * 2]);
            T += (double)Blk / Fs;
        }
        return outL.ToArray();
    }

    static void Wav(string path, float[] d)
    {
        using var w = new BinaryWriter(File.Create(path));
        int n = d.Length;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + n * 2); w.Write("WAVEfmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Fs); w.Write(Fs * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8.ToArray()); w.Write(n * 2);
        foreach (var f in d) w.Write((short)Math.Clamp(f * 32767f, -32767, 32767));
        Console.WriteLine($"{path}  peak {d.Max(Math.Abs):0.00} rms {Math.Sqrt(d.Average(x => x * x)):0.000}");
    }
}
