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
        if (cls == "steady") { Wav(Path.Combine(dir, "steady.wav"), Steady()); return; }
        if (cls == "tyres") { Wav(Path.Combine(dir, "tyres_rear_slide.wav"), Tyres(0)); Wav(Path.Combine(dir, "tyres_kerb.wav"), Tyres(1)); Wav(Path.Combine(dir, "tyres_spin.wav"), Tyres(2)); Wav(Path.Combine(dir, "tyres_front_slide.wav"), Tyres(3)); return; }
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
        ea.carClass = cc; ea.view = view; ea.redline = (float)red;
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
            ea.feedSeq++; ea.shifting = false;
            Array.Clear(buf);
            render.Invoke(ea, new object[] { buf, 2, false });
            for (int i = 0; i < Blk; i++) outL.Add(buf[i * 2]);
            T += (double)Blk / Fs;
        }
        return outL.ToArray();
    }

    // tyre scenarios at 45 m/s, 6 s each, engine on 8000 rpm / half throttle (Rookie): 0 rear slip 0.7 -> 1.6 of the peak, 1 kerb, 2 wheelspin
    static float[] Tyres(int kind)
    {
        var ea = new EngineAudio(); var t = typeof(EngineAudio);
        t.GetMethod("Start", BF).Invoke(ea, null); var render = t.GetMethod("Render", BF);
        ea.carClass = 2; ea.view = 1; ea.redline = 8500; ea.engineVol = float.Parse(Environment.GetEnvironmentVariable("ENGVOL") ?? "0"); var o = new List<float>(); var buf = new float[960];
        for (int b = 0; b < 600; b++)
        {
            float u = b / 600f;
            ea.rpm = 7500; ea.throttle = 0.5f; ea.speed = 45; ea.feedSeq++;
            ea.asphF = ea.asphR = 1; ea.loadF = ea.loadR = 1.5f; ea.boostIn = 0;
            if (kind == 3) { ea.gripF = 0.7f + 0.9f * u; ea.gripR = 0.7f; }
            if (kind == 0) { ea.gripR = 0.7f + 0.9f * u; ea.gripF = 0.7f; }
            if (kind == 1) { ea.shKerb = u < 0.5f ? 0.5f : 0; ea.vib = 0.6f; ea.gripR = ea.gripF = 0.5f; }
            if (kind == 2) { ea.lonR = 0.6f + 3f * u; ea.spinSpeed = 8 * u; ea.gripR = 0.8f; ea.gripF = 0.5f; ea.throttle = 1; }
            Array.Clear(buf); render.Invoke(ea, new object[] { buf, 2, false });
            for (int i = 0; i < 480; i++) o.Add(buf[i * 2]);
        }
        return o.ToArray();
    }

    static float Env(string k, float d) => float.TryParse(Environment.GetEnvironmentVariable(k), out var v) ? v : d;
    // 4 s at fixed revs / throttle / speed; env CLS RPM THR SPD VIEW ENG FX TYRE (volumes 0..1)
    static float[] Steady()
    {
        var ea = new EngineAudio(); var t = typeof(EngineAudio);
        t.GetMethod("Start", BF).Invoke(ea, null); var render = t.GetMethod("Render", BF);
        int cc = (int)Env("CLS", 2); var cfg = CarConfig.ForClass(cc);
        ea.carClass = cc; ea.view = (int)Env("VIEW", 1); ea.redline = (float)cfg.redline;
        ea.engineVol = Env("ENG", 1); ea.fxVol = Env("FX", 1); ea.tyreVol = Env("TYRE", 1);
        var o = new List<float>(); var buf = new float[960];
        for (int b = 0; b < 400; b++)
        {
            ea.rpm = Env("RPM", 7000); ea.throttle = Env("THR", 1); ea.speed = Env("SPD", 45); ea.feedSeq++;
            ea.asphF = ea.asphR = 1; ea.boostIn = cc == 2 ? 0 : ea.throttle;
            Array.Clear(buf); render.Invoke(ea, new object[] { buf, 2, false });
            for (int i = 0; i < 480; i++) o.Add(buf[i * 2]);
        }
        return o.ToArray();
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
