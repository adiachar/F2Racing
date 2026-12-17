// VideoExport.cs — the replay saved as a video file without filming the screen (Adi, Dec 17: "a Download button that
// exports that replay as a video straight away, instead of having to play it back and record it again", with the HUD
// on or off, "in background", "I want sound in it"). GameManagerReplay.cs (VideoJob) runs the replay one exact 1/30 s of
// the race per game frame (Time.captureDeltaTime, so the cameras, the spray and everything animated move in video
// time) and this file turns each frame into video:
//  1. the race camera draws into an off-screen picture at the size the game draws its 3D at (the player's graphics
//     level, MSAA, lighting: the race's own look), copied to a plain one the HUD can be drawn on (ReplayHud.cs);
//  2. VideoYuv.shader packs it into the encoder's YUV 4:2:0 layout (NV12, 1.5 bytes a pixel) on the GPU;
//  3. the bytes are read back without stalling (AsyncGPUReadback, up to 4 frames in flight; a plain read where the
//     phone has none) and handed to the phone's hardware H.264 encoder (RaceExport.java);
//  4. the frame's sound (1/30 s of the game's own engine mix, made again from the race's recording: GameManagerReplay)
//     goes in as 16-bit PCM to an AAC encoder; both into one MP4 in the gallery.
// A video can stop between two frames and carry on later (a race in between: Detach frees the pictures, the encoders
// stay open and idle; Attach brings the pictures back). Which way up the read-back rows and the HUD land differs
// between graphics APIs: the first frame the game saves is a test picture that settles it (Calibrate, once a run).
// Nothing of this exists in a race: the pictures are made when a video works and freed when it stops.
using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public static class VideoExport
{
    public const int Fps = 30;
    const int InFlight = 4;
    public const int Channels = 2;

    public static bool Dry;                  // DebugShots exp=: everything but the encoder (previews on WebGL)
    public static int ShotW;                 // DebugShots vw=: the video's width (dry only; tests a picture not the screen's size)
    public static int W, H;                  // the video's size
    public static int Rate;                  // the sound's sample rate (0: no sound)
    public static bool HudOk;                // the HUD can be drawn into the picture on this phone (Calibrate)
    public static bool Calibrated;           // the test picture has been read on this run of the game
    public static bool Failed;
    public static string Error;
    public static int Sent;                  // frames handed to the encoder
    public static bool IsOpen => open;
    public static bool Attached => frame != null;
    public static Texture Picture => calibrating ? null : frame; // what is being saved (the screen shows it while it saves)
    public static double SoundRms;           // dry runs: the sound's level so far (shots log it: the mix is not silent)
    static double soundSum; static long soundN;

    static Camera cam;
    static RenderTexture scene, frame, yuv;
    static Material mat;
    static Texture2D cpu, pattern;
    static NativeArray<byte> px;             // one frame's NV12 bytes; the encoder reads them in place (a Java direct buffer over this memory)
    static NativeArray<short> pcm;           // one frame's sound, 16-bit interleaved; read in place too
    static float[] mix;                      // the mix for a frame (EngineAudio.RenderOffline writes it)
    static bool open, calibrating, calibShown, outFlip, inFlip, guiFlip, async;
    static readonly AsyncGPUReadbackRequest[] reqs = new AsyncGPUReadbackRequest[InFlight];
    static readonly int[] reqIdx = new int[InFlight];
    static int qHead, qCount;
    static Matrix4x4 guiWas; static RenderTexture rtWas;
    static readonly int VidId = Shader.PropertyToID("_F2Vid"), FlipId = Shader.PropertyToID("_F2VidFlip");

    static int supported = -1; // (asked of the phone once: the replay's screen and Downloads test it every frame; no JNI, no garbage after)
    public static bool Supported { get { if (Dry) return true; if (supported < 0) supported = JSupported() ? 1 : 0; return supported == 1; } }
    public static bool Ready => qCount < InFlight;   // room for another frame without waiting
    public static bool Calibrating => calibrating;

    // ---------------------------------------------------------------- a video: open / attach / detach / close
    // A new file at the size the game draws its 3D at (a smaller one if the phone's encoder refuses the first), with
    // sound at sampleRate (0: none). false: not possible on this phone (Error says why).
    public static bool Open(string camName, int sampleRate)
    {
        Close();
        Failed = false; Error = null; Sent = 0; qHead = 0; qCount = 0; soundSum = 0; soundN = 0; SoundRms = 0;
        var sh = Resources.Load<Shader>("Camera/VideoYuv");
        if (sh == null || !sh.isSupported) return Fail("Video saving is not supported on this phone");
        // the size the game draws its 3D at (what the player sees, before the upscale to the screen), 1280-1920 wide
        int sw = Mathf.Max(Screen.width, Screen.height), shh = Mathf.Min(Screen.width, Screen.height);
        float dyn = Mathf.Clamp(ScalableBufferManager.widthScaleFactor, 0.3f, 1f), w3 = sw * dyn;
        if (RenderScale.NativeW > 0 && RenderScale.HudNative) w3 = Mathf.Min(sw, RenderScale.NativeW * RenderScale.Scale * RenderScale.Extra * dyn);
        int lw = Dry && ShotW >= 256 ? ShotW : Mathf.Clamp(Mathf.RoundToInt(w3), 1280, 1920);
        bool ok = false;
        for (int attempt = 0; attempt < 2 && !ok; attempt++)
        {
            if (attempt == 1) { if (lw <= 1280 || Dry) break; lw = 1280; }
            W = lw / 16 * 16;
            H = Mathf.Max(16, Mathf.RoundToInt(W * (shh / (float)Mathf.Max(1, sw)) / 16f) * 16);
            ok = Dry || JBegin(W, H, camName, sampleRate);
        }
        if (!ok) return Fail("The video could not start on this phone");
        Rate = sampleRate > 0 && (Dry || JHasSound()) ? sampleRate : 0;
        if (px.IsCreated) px.Dispose(); // (a dry run's last frame)
        px = new NativeArray<byte>(W * H * 3 / 2, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        int maxN = Rate > 0 ? Rate / Fps + 2 : 0;
        if (Rate > 0) { pcm = new NativeArray<short>(maxN * Channels, Allocator.Persistent, NativeArrayOptions.ClearMemory); mix = new float[maxN * Channels]; }
        if (!Dry && (!JInput() || (Rate > 0 && !JAudioInput()))) { JCancel(); FreeBuffers(); return Fail("The video could not start on this phone"); }
        open = true;
        Debug.Log($"VideoExport: {W}x{H} {Fps} fps, sound {(Rate > 0 ? Rate + " Hz" : "off")}{(Dry ? ", dry" : "")}");
        return true;
    }

    // the race camera draws into the video's pictures from now on (the encoders carry on where they were)
    public static bool Attach(Camera c)
    {
        if (!open || c == null) return false;
        Detach();
        mat = new Material(Resources.Load<Shader>("Camera/VideoYuv")) { name = "F2VideoYuv", hideFlags = HideFlags.HideAndDontSave };
        async = SystemInfo.supportsAsyncGPUReadback;
        int aa = Mathf.Max(1, QualitySettings.antiAliasing);
        scene = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            name = "F2_VideoScene", antiAliasing = aa, useMipMap = false, filterMode = FilterMode.Bilinear,
            memorylessMode = aa > 1 ? RenderTextureMemoryless.Depth | RenderTextureMemoryless.MSAA : RenderTextureMemoryless.Depth,
        };
        frame = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "F2_VideoFrame", useMipMap = false, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        yuv = new RenderTexture(W / 4, H * 3 / 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "F2_VideoYuv", useMipMap = false, filterMode = FilterMode.Point };
        scene.Create(); frame.Create(); yuv.Create();
        if (!async) cpu = new Texture2D(W / 4, H * 3 / 2, TextureFormat.RGBA32, false, true);
        mat.SetVector(VidId, new Vector4(W, H, W / 4, H * 3 / 2));
        mat.SetVector(FlipId, new Vector4(outFlip ? 1f : 0f, inFlip ? 1f : 0f, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f, 0f));
        calibrating = !Calibrated; calibShown = false;
        if (calibrating)
        {
            // the test picture: white in the top left quarter (Calibrate)
            pattern = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            pattern.SetPixels32(new[] { new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(255, 255, 255, 255), new Color32(0, 0, 0, 255) }); // (row 0 is the bottom)
            pattern.Apply(false);
        }
        cam = c;
        cam.targetTexture = scene; // (RenderScaleRT leaves a camera with someone else's target alone; Detach gives it back)
        Camera.onPostRender += OnPost;
        Debug.Log($"VideoExport: attached, {aa}x MSAA, {(async ? "async" : "sync")} read-back{(calibrating ? ", test frame first" : "")}");
        return true;
    }

    // the pictures freed and the camera given back; the frames on their way reach the encoder first
    public static void Detach()
    {
        Camera.onPostRender -= OnPost;
        if (qCount > 0) Flush();
        if (cam != null && cam.targetTexture == scene) cam.targetTexture = null;
        cam = null;
        Free(ref scene); Free(ref frame); Free(ref yuv);
        if (cpu != null) { UnityEngine.Object.Destroy(cpu); cpu = null; }
        if (pattern != null) { UnityEngine.Object.Destroy(pattern); pattern = null; }
        if (mat != null) { UnityEngine.Object.Destroy(mat); mat = null; }
        calibrating = false;
    }

    // the video over (saved, failed or cancelled): everything freed
    public static void Close()
    {
        Detach();
        if (!open) return;
        open = false;
        JDropInput();
        FreeBuffers();
    }
    static void FreeBuffers()
    {
        if (px.IsCreated && !Dry) px.Dispose(); // (dry: the last frame stays for the preview, DebugShots exp=3)
        if (pcm.IsCreated) pcm.Dispose();
        mix = null;
    }
    static void Free(ref RenderTexture rt) { if (rt == null) return; rt.Release(); UnityEngine.Object.Destroy(rt); rt = null; }

    static bool Fail(string why) { Failed = true; Error = why; Debug.LogWarning("VideoExport: " + why); return false; }

    // ---------------------------------------------------------------- each frame
    // after the race camera drew: its picture (MSAA resolved) into the one the HUD is drawn on; the test picture instead
    // while calibrating
    static int drawnFrame = -1;
    public static bool DrewNow => frame != null && drawnFrame == Time.frameCount; // the race camera drew into the picture this frame
    static void OnPost(Camera c)
    {
        if (c != cam || frame == null) return;
        drawnFrame = Time.frameCount;
        var was = RenderTexture.active; // (Blit leaves its target active: the GUI after it would draw into the picture)
        if (calibrating) { Graphics.Blit(pattern, frame); calibShown = true; }
        else Graphics.Blit(scene, frame);
        RenderTexture.active = was;
    }

    // OnGUI (Repaint), around the HUD's drawing: the GUI draws into the video's picture. The GUI's mapping is kept round it (GL.PushMatrix / PopMatrix): switching the target to the picture and back left
    // the GUI after it mapped to the picture's size (Dec 17 WebGL shots: the menus and the saving screen at 2/3 size while
    // a 1920 video saved on a 1280 screen)
    public static void HudBegin()
    {
        rtWas = RenderTexture.active; guiWas = GUI.matrix;
        GL.PushMatrix();
        RenderTexture.active = frame;
        if (guiFlip) GUI.matrix = Matrix4x4.TRS(new Vector3(0f, Screen.height, 0f), Quaternion.identity, new Vector3(1f, -1f, 1f)) * guiWas;
    }
    public static void HudEnd()
    {
        GUI.matrix = guiWas;
        RenderTexture.active = rtWas == frame || rtWas == scene ? null : rtWas; // (the GUI after it goes to the screen)
        GL.PopMatrix();
        GUI.matrix = guiWas;
    }

    // OnGUI (Repaint) of the test frame, once the camera's pass has put the test picture in: a white box in the top right
    // quarter drawn by the GUI (the picture has the top left). false: not yet (the camera has not drawn since Attach)
    public static bool CalibGui()
    {
        if (frame == null || !calibShown) return false;
        HudBegin();
        UiKit.Rect(new Rect(Screen.width * 0.58f, Screen.height * 0.08f, Screen.width * 0.34f, Screen.height * 0.34f), Color.white);
        HudEnd();
        return true;
    }

    // the frame after the test picture was drawn: which way up rows come back, and the picture and the GUI land
    public static bool Calibrate()
    {
        if (!calibrating || frame == null) return false;
        outFlip = false; inFlip = false;
        mat.SetVector(FlipId, new Vector4(0f, 0f, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f, 0f));
        Convert();
        if (!ReadNow()) return Fail("The video could not read the picture back");
        // the luma rows hold only 16 (black) or 235 (white), every chroma byte is 128 (the test picture has no colour):
        // a chroma row first = the rows come back reversed. (Not a row's mean: the top luma row is half white, half black.)
        float c0 = ChromaLike(0), cl = ChromaLike(H * 3 / 2 - 1);
        if (c0 > 0.9f && cl < 0.5f) outFlip = true;
        else if (cl > 0.9f && c0 < 0.5f) outFlip = false;
        else return Fail("The video's test picture did not come out (this phone's graphics)");
        // where the test picture's white quarter (top left) and the GUI's box (top right) landed
        float tl = LumaAt(0.25f, 0.25f), bl = LumaAt(0.25f, 0.75f), tr = LumaAt(0.75f, 0.25f), br = LumaAt(0.75f, 0.75f);
        Debug.Log($"VideoExport: test frame first row {c0:0.00} / last {cl:0.00} chroma -> rows {(outFlip ? "reversed" : "in order")}; luma TL {tl:0} BL {bl:0} TR {tr:0} BR {br:0}");
        if (White(tl) && Black(bl)) inFlip = false;
        else if (White(bl) && Black(tl)) inFlip = true;
        else return Fail("The video's test picture did not come out (this phone's graphics)");
        // the GUI's box, in the picture's own orientation
        float gt = inFlip ? br : tr, gb = inFlip ? tr : br;
        if (White(gt) && Black(gb)) { guiFlip = false; HudOk = true; }
        else if (White(gb) && Black(gt)) { guiFlip = true; HudOk = true; }
        else { HudOk = false; Debug.LogWarning("VideoExport: the GUI does not draw into the picture here: no HUD in the video"); }
        mat.SetVector(FlipId, new Vector4(outFlip ? 1f : 0f, inFlip ? 1f : 0f, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f, 0f));
        calibrating = false; Calibrated = true;
        if (pattern != null) { UnityEngine.Object.Destroy(pattern); pattern = null; }
        return true;
    }
    static bool White(float v) => v > 180f;
    static bool Black(float v) => v < 60f;
    static float LumaAt(float fx, float fy) // fy from the top, in the picture as packed (luma rows 0..H-1 = top to bottom)
    {
        int row = Mathf.Clamp((int)(fy * H), 0, H - 1);
        if (outFlip) row = H * 3 / 2 - 1 - row;
        int c0 = (int)(fx * W) - W / 16, n = W / 8; float s = 0;
        for (int k = 0; k < n; k++) s += px[row * W + Mathf.Clamp(c0 + k, 0, W - 1)];
        return s / n;
    }
    static float ChromaLike(int row) { int n = 0; for (int k = 0; k < W; k++) { int b = px[row * W + k]; if (b >= 96 && b <= 160) n++; } return n / (float)W; } // share of a row's bytes near 128

    // the frame drawn last (its HUD on it) -> YUV -> the encoder; frameIdx counts from 0 (its time in the video)
    public static void Submit(int frameIdx)
    {
        if (frame == null || Failed) return;
        Convert();
        if (!async)
        {
            if (!ReadNow()) { Fail("The video could not read the picture back"); return; }
            Send(frameIdx);
            return;
        }
        if (qCount >= InFlight) Wait();
        int at = (qHead + qCount) % InFlight;
        reqs[at] = AsyncGPUReadback.Request(yuv, 0, TextureFormat.RGBA32);
        reqIdx[at] = frameIdx; qCount++;
    }

    // the sound of video frame frameIdx: the buffer to mix into (Channels interleaved, n frames long) ...
    public static float[] MixBuffer(int frameIdx, out int n)
    {
        n = 0;
        if (!open || Rate <= 0 || mix == null) return null;
        long a = (long)frameIdx * Rate / Fps, b = (long)(frameIdx + 1) * Rate / Fps; // (whole samples, none lost between frames)
        n = Mathf.Clamp((int)(b - a), 0, mix.Length / Channels);
        return mix;
    }
    // ... then handed to the encoder as 16-bit PCM (a soft limit, no clicks if the mix runs hot)
    public static void SubmitSound(int frameIdx, int n)
    {
        if (!open || Rate <= 0 || mix == null || Failed || n <= 0) return;
        int m = n * Channels; double s2 = 0;
        for (int i = 0; i < m; i++)
        {
            float v = mix[i];
            if (float.IsNaN(v)) v = 0f;
            float a = Mathf.Abs(v);
            if (a > 0.9f) v = Mathf.Sign(v) * (0.9f + 0.1f * (float)Math.Tanh((a - 0.9f) * 10f));
            s2 += v * v;
            pcm[i] = (short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32767, 32767);
        }
        soundSum += s2; soundN += m; SoundRms = soundN > 0 ? Math.Sqrt(soundSum / soundN) : 0;
        if (Dry) return;
        long pts = (long)frameIdx * Rate / Fps * 1000000L / Rate;
        if (!JAudio(m * 2, pts)) Fail("The video's sound could not be saved");
    }

    // each frame: the read-backs that are done go to the encoder, in order
    public static void Pump()
    {
        while (qCount > 0 && !Failed)
        {
            var r = reqs[qHead];
            r.Update();
            if (!r.done) return;
            Take();
        }
    }
    // the oldest read-back, waited for
    static void Wait() { if (qCount == 0) return; reqs[qHead].WaitForCompletion(); Take(); }
    public static void Flush() { while (qCount > 0 && !Failed) Wait(); if (Failed) qCount = 0; }
    static void Take()
    {
        var r = reqs[qHead]; int idx = reqIdx[qHead];
        qHead = (qHead + 1) % InFlight; qCount--;
        if (r.hasError) { Fail("The video could not read the picture back"); return; }
        var d = r.GetData<byte>();
        if (d.Length != px.Length) { Fail("The video's picture had the wrong size"); return; }
        NativeArray<byte>.Copy(d, px);
        Send(idx);
    }

    static void Convert() => Graphics.Blit(frame, yuv, mat);

    // a plain (waiting) read of the packed picture into bytes: the test frame, and phones without AsyncGPUReadback
    static bool ReadNow()
    {
        if (async)
        {
            var r = AsyncGPUReadback.Request(yuv, 0, TextureFormat.RGBA32);
            r.WaitForCompletion();
            if (r.hasError) return false;
            var d = r.GetData<byte>();
            if (d.Length != px.Length) return false;
            NativeArray<byte>.Copy(d, px);
            return true;
        }
        var was = RenderTexture.active;
        RenderTexture.active = yuv;
        cpu.ReadPixels(new Rect(0, 0, yuv.width, yuv.height), 0, 0, false);
        RenderTexture.active = was;
        var raw = cpu.GetRawTextureData<byte>();
        if (raw.Length != px.Length) return false;
        NativeArray<byte>.Copy(raw, px);
        return true;
    }

    static void Send(int idx)
    {
        if (Dry) { Sent++; return; }
        if (!JFrame((long)idx * 1000000L / Fps)) { Fail("The video could not be saved"); return; }
        Sent++;
    }

    // ---------------------------------------------------------------- closing
    // the last frame was sent: the file is finished on its own thread (State)
    public static void Finish() { if (!Dry) JFinish(); }
    // 0 still finishing, 1 saved, -1 failed
    public static int State()
    {
        if (Dry) return Failed ? -1 : 1;
        int s = JState();
        if (s == 3 || s == 4) { JReset(); return s == 3 ? 1 : -1; }
        return s == 2 ? 0 : -1;
    }
    // Cancel or a failure: the file is removed
    public static void Cancel() { if (!Dry) JCancel(); }

    // DebugShots exp=3: the last frame's bytes turned back into a picture (checks the packing, the orientation and the
    // HUD on WebGL). Shots only (allocates).
    public static Texture2D Decoded()
    {
        if (!px.IsCreated || W <= 0) return null;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var pix = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float Y = (px[y * W + x] - 16f) * (255f / 219f);
                int cRow = H + y / 2, cCol = (x / 2) * 2;
                float U = px[cRow * W + cCol] - 128f, V = px[cRow * W + cCol + 1] - 128f;
                U *= 255f / 224f; V *= 255f / 224f;
                float r = Y + 1.5748f * V, g = Y - 0.1873f * U - 0.4681f * V, b = Y + 1.8556f * U;
                pix[(H - 1 - y) * W + x] = new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255);
            }
        t.SetPixels32(pix); t.Apply(false);
        return t;
    }

    // ---------------------------------------------------------------- Java (RaceExport.java)
#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaClass jc; static IntPtr cls, mFrame, mAudio, mState, mInput, mAInput, jbuf, jabuf; static bool bound, bindTried;
    static readonly jvalue[] args1 = new jvalue[1], args2 = new jvalue[2], args0 = new jvalue[0];
    static bool Bind()
    {
        if (bindTried) return bound;
        bindTried = true;
        try
        {
            jc = new AndroidJavaClass("com.f2racing.rec.RaceExport");
            cls = jc.GetRawClass();
            mFrame = AndroidJNI.GetStaticMethodID(cls, "frame", "(J)Z");
            mAudio = AndroidJNI.GetStaticMethodID(cls, "audio", "(IJ)Z");
            mState = AndroidJNI.GetStaticMethodID(cls, "state", "()I");
            mInput = AndroidJNI.GetStaticMethodID(cls, "input", "(Ljava/nio/ByteBuffer;)V");
            mAInput = AndroidJNI.GetStaticMethodID(cls, "audioInput", "(Ljava/nio/ByteBuffer;)V");
            bound = cls != IntPtr.Zero && mFrame != IntPtr.Zero && mAudio != IntPtr.Zero && mState != IntPtr.Zero && mInput != IntPtr.Zero && mAInput != IntPtr.Zero;
        }
        catch (Exception e) { Debug.LogWarning("VideoExport: " + e.Message); bound = false; }
        return bound;
    }
    static bool JSupported() { try { return Bind() && jc.CallStatic<bool>("supported"); } catch (Exception) { return false; } }
    static bool JBegin(int w, int h, string camName, int rate)
    {
        if (!Bind()) return false;
        try
        {
            int bps = Mathf.Clamp(Mathf.RoundToInt(w * h * Fps * 0.22f), 6000000, 16000000);
            bool ok;
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                ok = jc.CallStatic<bool>("begin", act, w, h, Fps, bps, camName ?? "", rate, rate > 0 ? Channels : 0, 192000);
            return ok;
        }
        catch (Exception e) { Debug.LogWarning("VideoExport begin: " + e.Message); return false; }
    }
    static bool JHasSound() { try { return bound && jc.CallStatic<bool>("hasSound"); } catch (Exception) { return false; } }
    // the encoders read each frame straight from px / pcm: Java direct buffers over their memory, handed over once
    static bool JInput()
    {
        if (!bound || !px.IsCreated) return false;
        IntPtr local = AndroidJNI.NewDirectByteBuffer(px);
        if (local == IntPtr.Zero) return false;
        jbuf = AndroidJNI.NewGlobalRef(local); AndroidJNI.DeleteLocalRef(local);
        args1[0] = new jvalue { l = jbuf };
        AndroidJNI.CallStaticVoidMethod(cls, mInput, args1);
        return true;
    }
    static bool JAudioInput()
    {
        if (!bound || !pcm.IsCreated) return false;
        IntPtr local = AndroidJNI.NewDirectByteBuffer(pcm.Reinterpret<byte>(2));
        if (local == IntPtr.Zero) return false;
        jabuf = AndroidJNI.NewGlobalRef(local); AndroidJNI.DeleteLocalRef(local);
        args1[0] = new jvalue { l = jabuf };
        AndroidJNI.CallStaticVoidMethod(cls, mAInput, args1);
        return true;
    }
    static void JDropInput()
    {
        if (!bound) return;
        if (jbuf != IntPtr.Zero)
        {
            args1[0] = new jvalue { l = IntPtr.Zero };
            AndroidJNI.CallStaticVoidMethod(cls, mInput, args1);
            AndroidJNI.DeleteGlobalRef(jbuf); jbuf = IntPtr.Zero;
        }
        if (jabuf != IntPtr.Zero)
        {
            args1[0] = new jvalue { l = IntPtr.Zero };
            AndroidJNI.CallStaticVoidMethod(cls, mAInput, args1);
            AndroidJNI.DeleteGlobalRef(jabuf); jabuf = IntPtr.Zero;
        }
    }
    static bool JFrame(long ptsUs)
    {
        if (!bound || jbuf == IntPtr.Zero) return false;
        args1[0] = new jvalue { j = ptsUs };
        return AndroidJNI.CallStaticBooleanMethod(cls, mFrame, args1);
    }
    static bool JAudio(int bytes, long ptsUs)
    {
        if (!bound || jabuf == IntPtr.Zero) return false;
        args2[0] = new jvalue { i = bytes }; args2[1] = new jvalue { j = ptsUs };
        return AndroidJNI.CallStaticBooleanMethod(cls, mAudio, args2);
    }
    static int JState() => bound ? AndroidJNI.CallStaticIntMethod(cls, mState, args0) : 4;
    static void JFinish() { if (bound) jc.CallStatic("finish"); }
    static void JCancel() { if (bound) jc.CallStatic("cancel"); }
    static void JReset() { if (bound) jc.CallStatic("reset"); }
#else
    static bool JSupported() => false;
    static bool JBegin(int w, int h, string camName, int rate) => false;
    static bool JHasSound() => false;
    static bool JInput() => false;
    static bool JAudioInput() => false;
    static void JDropInput() { }
    static bool JFrame(long ptsUs) => false;
    static bool JAudio(int bytes, long ptsUs) => false;
    static int JState() => 4;
    static void JFinish() { }
    static void JCancel() { }
    static void JReset() { }
#endif
}
