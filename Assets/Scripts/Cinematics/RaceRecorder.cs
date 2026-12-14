// RaceRecorder.cs — race videos in the phone's gallery (Movies / REAL GRID GP), two ways, Android 10+ only (Supported):
//  * Settings > Camera > Record races (Adi, Dec 10: "a game recorder"; back on Dec 13): each race filmed live, from the
//    moment the player has the car to a few seconds after the flag. "Recorded HUD: Hide": no HUD or touch controls drawn
//    while it records (GameManager.OnGUI skips the race HUD's Repaint; its taps still work), a clean picture.
//  * "Save video", the download button on the Watch race screen (Adi, Dec 13): the race's replay (RaceTape.cs, always
//    recorded as poses, nothing filmed while racing) filmed once from the camera picked (GameManagerReplay.cs).
// Both: Android's screen capture straight into the phone's hardware video encoder (RaceRec.java; the game renders
// nothing extra and reads nothing back; Android asks once each time the game is opened) and the AudioListener's final
// mix as the sound (RaceRecTap, added only while filming; no microphone permission).
// Off and idle it costs one test a frame; filming, nothing allocated per frame on the C# side (raw JNI, cached ids).
using System;
using UnityEngine;

public static class RaceRecorder
{
    const int JOff = 0, JAsking = 1, JReady = 2, JRecording = 3, JSaving = 4, JDenied = 5;
    const float Tail = 3f;   // Record races: seconds still filmed after the race stops being live (the flag)

    public static int ShotMode;              // DebugShots rec=: 1 Supported without a phone (the settings rows, Watch race's
                                             // download button), 2 + the Save video card (replay=) / the saved note,
                                             // 3 Record races filming with the HUD hidden, 4 the REC badge (previews)
    static bool ShotForce => ShotMode > 0;
    public static bool ShotClean => ShotMode == 3;
    static bool supportKnown, supported;
    static bool rec, liveRec, waitSave, asking, deniedNow, beginFailed;
    static float poll, offSince = -1f, badgeT0 = -100f, toastT0 = -100f;
    static string toast = "";
    static int savedSeen, failedSeen;

    public static bool Supported
    {
        get
        {
            if (ShotForce) return true;
            if (!supportKnown) { supportKnown = true; supported = Bind() && CallBool(mSupported); }
            return supported;
        }
    }
    public static bool Recording => rec;        // filming, either way
    public static bool LiveRecording => liveRec; // Record races filming the race itself

    // ---------------------------------------------------------------- the game's calls
    // Android's OK, asked once a run of the game. asked: the player asked now (Record races turned on, Save video
    // tapped), so a "no" earlier is asked again; a session starting with Record races on does not ask again after a "no".
    public static void Arm(bool asked)
    {
        if (ShotForce || !Supported) return;
        if (asked) deniedNow = false;
        if (deniedNow) return;
        int s = CallInt(mState);
        if (s == JReady || s == JRecording || s == JSaving || s == JAsking) return;
        beginFailed = false;
        ArmJava();
        asking = true; poll = Time.unscaledTime + 0.5f;
    }
    // Save video: 1 ready, 0 waiting (asking, or a video still being saved), -1 refused / not possible
    public static int ArmState()
    {
        if (ShotForce || !Supported) return -1;
        if (deniedNow) return -1;
        int s = CallInt(mState);
        return s == JReady ? 1 : s == JAsking || asking ? 0 : s == JRecording || s == JSaving || waitSave ? 0 : -1;
    }

    // Record races turned off: the race so far is saved, the capture ends
    public static void Stop()
    {
        if (ShotForce || !Supported) return;
        if (liveRec) { rec = false; liveRec = false; StopTap(); waitSave = true; }
        if (!rec) CallVoid(mStop); // (a replay being filmed keeps its capture)
        asking = false;
    }

    // Save video: the replay starts, a new file
    public static bool Begin()
    {
        if (ShotForce || !Supported || rec) return false;
        savedSeen = CallInt(mSaved); failedSeen = CallInt(mFailed);
        if (!CallBegin(AudioSettings.outputSampleRate, 2)) { Toast("The video could not start on this phone"); return false; }
        rec = true; liveRec = false; poll = Time.unscaledTime + 0.5f;
        StartTap();
        return true;
    }

    // Save video: the replay ended or was stopped, the file is finished and goes to the gallery
    public static void End()
    {
        if (!rec || liveRec) return;
        CallVoid(mEnd); rec = false; StopTap(); waitSave = true; poll = Time.unscaledTime + 0.5f;
    }

    // each frame (GameManager.Update): on = Record races, live = the player is racing (no menu page, intro, formation
    // lap, post-race film or replay). The sound to Java while filming, the "saved" note after. Off and idle: one test.
    public static void Tick(bool on, bool live)
    {
        if (!on && !rec && !waitSave && !asking) return;
        if (ShotForce) return;
        float now = Time.unscaledTime;
        if (rec)
        {
            Pump();
            if (liveRec) { if (on && live) offSince = -1f; else if (offSince < 0f) offSince = now; }
            if (now >= poll)
            {
                poll = now + 0.5f;
                if (CallInt(mState) != JRecording) { rec = false; liveRec = false; StopTap(); waitSave = true; return; } // stopped from the status bar or the lock screen: kept
            }
            if (liveRec && (!on || (offSince >= 0f && now - offSince > Tail))) { CallVoid(mEnd); rec = false; liveRec = false; StopTap(); waitSave = true; poll = now + 0.5f; }
            return;
        }
        if (now < poll) return;
        poll = now + 0.5f;
        int s = CallInt(mState);
        if (asking)
        {
            if (s == JAsking) return;
            asking = false;
            if (s == JDenied) { deniedNow = true; Toast(on ? "Not recording: Android's OK was not given" : "No video: Android's OK was not given"); }
        }
        if (waitSave)
        {
            if (s == JSaving) return;
            waitSave = false;
            int sv = CallInt(mSaved), fl = CallInt(mFailed);
            if (sv > savedSeen) Toast("Race video saved to Gallery");
            else if (fl > failedSeen) Toast("The race video could not be saved");
            savedSeen = sv; failedSeen = fl;
            return;
        }
        if (!on || !live || beginFailed || s != JReady) return;
        // Record races: the race starts being live, a new file
        savedSeen = CallInt(mSaved); failedSeen = CallInt(mFailed);
        if (!CallBegin(AudioSettings.outputSampleRate, 2)) { beginFailed = true; Toast("Recording could not start on this phone"); return; }
        rec = true; liveRec = true; offSince = -1f; badgeT0 = now; poll = now + 0.5f;
        StartTap();
    }

    // ---------------------------------------------------------------- the sound (audio thread -> ring -> main thread -> Java)
    const int Chunk = 2048;                  // 1024 stereo frames a call (about 21 ms)
    static readonly short[] ring = new short[96000 * 2];
    static readonly short[] chunk = new short[Chunk];
    static readonly object ringLock = new object();
    static int rHead, rCount;
    static RaceRecTap tap;

    // RaceRecTap.OnAudioFilterRead: the mix as stereo 16-bit
    internal static void Feed(float[] data, int channels)
    {
        if (channels <= 0) return;
        lock (ringLock)
        {
            int frames = data.Length / channels, cap = ring.Length;
            for (int f = 0; f < frames; f++)
            {
                float l = data[f * channels], r = channels > 1 ? data[f * channels + 1] : l;
                for (int c = 0; c < 2; c++)
                {
                    float v = c == 0 ? l : r;
                    v = v > 1f ? 1f : (v < -1f ? -1f : v);
                    ring[(rHead + rCount) % cap] = (short)(v * 32767f);
                    if (rCount < cap) rCount++; else rHead = (rHead + 1) % cap;
                }
            }
        }
    }

    static void Pump()
    {
        while (true)
        {
            lock (ringLock)
            {
                if (rCount < Chunk) return;
                for (int i = 0; i < Chunk; i++) { chunk[i] = ring[rHead]; rHead = (rHead + 1) % ring.Length; }
                rCount -= Chunk;
            }
            SendAudio(chunk, Chunk);
        }
    }

    static void StartTap()
    {
        lock (ringLock) { rHead = 0; rCount = 0; }
        var l = UnityEngine.Object.FindFirstObjectByType<AudioListener>();
        if (l != null && tap == null) tap = l.gameObject.AddComponent<RaceRecTap>(); // after EngineAudio's filter: the engine is in the mix
    }

    static void StopTap()
    {
        if (tap != null) UnityEngine.Object.Destroy(tap);
        tap = null;
    }

    // ---------------------------------------------------------------- on screen
    static void Toast(string s) { toast = s; toastT0 = Time.unscaledTime; }

    // GameManager.OnGUI, last: the REC badge for 3 s after Record races starts a race (not with the HUD hidden) and a note
    // when a video is saved (not while a replay is filmed: its picture stays clean). Nothing to draw: one test and out.
    public static void Gui(bool cleanHud)
    {
        if (Event.current.type != EventType.Repaint) return;
        float now = Time.unscaledTime;
        bool badge = ShotMode == 4 || (liveRec && !cleanHud && now - badgeT0 < 3f);
        bool note = (ShotMode == 2 || now - toastT0 < 4f) && (!rec || liveRec);
        if (!badge && !note) return;
        float u = UiKit.U(1f), sw = Screen.width, sh = Screen.height;
        var safe = Screen.safeArea;
        if (badge)
        {
            float w = UiKit.Width("REC", UiKit.Heavy, 9f) + u * 34f, h = u * 22f;
            var r = new Rect(sw * 0.5f - w * 0.5f, sh - safe.yMax + u * 8f, w, h);
            UiKit.Rect(r, new Color(0.05f, 0.06f, 0.08f, 0.72f), 999f);
            float blink = Mathf.Repeat(now * 1.6f, 1f) < 0.62f ? 1f : 0.35f;
            float d = u * 8f;
            UiKit.Rect(new Rect(r.x + u * 11f, r.center.y - d * 0.5f, d, d), new Color(1f, 0.16f, 0.12f, blink), 999f);
            UiKit.Text(new Rect(r.x + u * 24f, r.y, w - u * 28f, h), "REC", UiKit.Heavy, 9f, Color.white);
            return;
        }
        string s = ShotMode == 2 ? "Race video saved to Gallery" : toast;
        float tw = UiKit.Width(s, UiKit.Semi, 10f) + u * 40f, th = u * 30f;
        var tr = new Rect(sw * 0.5f - tw * 0.5f, sh - safe.yMax + u * 10f, tw, th);   // top middle, between the logo and the nav
        UiKit.Rect(tr, new Color(0.05f, 0.06f, 0.08f, 0.86f), 999f);
        UiKit.Glyph(new Rect(tr.x + u * 13f, tr.center.y - u * 7f, u * 14f, u * 14f), glyphFilm, Color.white);
        UiKit.Text(new Rect(tr.x + u * 33f, tr.y, tw - u * 36f, th), s, UiKit.Semi, 10f, Color.white);
    }
    static readonly int glyphFilm = UiKit.GlyphIndex("film");

    // ---------------------------------------------------------------- Java (RaceRec.java), raw JNI with cached ids
#if UNITY_ANDROID && !UNITY_EDITOR
    static readonly jvalue[] args0 = new jvalue[0], args2 = new jvalue[2];
    static AndroidJavaClass jc; static IntPtr cls, mSupported, mState, mBegin, mAudio, mEnd, mStop, mSaved, mFailed;
    static bool bound, bindTried;
    static bool Bind()
    {
        if (bindTried) return bound;
        bindTried = true;
        try
        {
            jc = new AndroidJavaClass("com.f2racing.rec.RaceRec");
            cls = jc.GetRawClass();
            mSupported = AndroidJNI.GetStaticMethodID(cls, "supported", "()Z");
            mState = AndroidJNI.GetStaticMethodID(cls, "state", "()I");
            mBegin = AndroidJNI.GetStaticMethodID(cls, "begin", "(II)Z");
            mAudio = AndroidJNI.GetStaticMethodID(cls, "audio", "([SI)V");
            mEnd = AndroidJNI.GetStaticMethodID(cls, "end", "()V");
            mStop = AndroidJNI.GetStaticMethodID(cls, "stop", "()V");
            mSaved = AndroidJNI.GetStaticMethodID(cls, "saved", "()I");
            mFailed = AndroidJNI.GetStaticMethodID(cls, "failed", "()I");
            bound = cls != IntPtr.Zero && mState != IntPtr.Zero && mAudio != IntPtr.Zero;
        }
        catch (Exception e) { Debug.LogWarning("RaceRecorder: " + e.Message); bound = false; }
        return bound;
    }
    static int CallInt(IntPtr m) => bound && m != IntPtr.Zero ? AndroidJNI.CallStaticIntMethod(cls, m, args0) : 0;
    static bool CallBool(IntPtr m) => bound && m != IntPtr.Zero && AndroidJNI.CallStaticBooleanMethod(cls, m, args0);
    static bool CallBegin(int rate, int ch)
    {
        if (!bound || mBegin == IntPtr.Zero) return false;
        args2[0] = new jvalue { i = rate }; args2[1] = new jvalue { i = ch };
        return AndroidJNI.CallStaticBooleanMethod(cls, mBegin, args2);
    }
    static void CallVoid(IntPtr m) { if (bound && m != IntPtr.Zero) AndroidJNI.CallStaticVoidMethod(cls, m, args0); }
    static void SendAudio(short[] pcm, int n)
    {
        if (!bound) return;
        IntPtr arr = AndroidJNI.ToShortArray(pcm);
        args2[0] = new jvalue { l = arr }; args2[1] = new jvalue { i = n };
        AndroidJNI.CallStaticVoidMethod(cls, mAudio, args2);
        AndroidJNI.DeleteLocalRef(arr);
    }
    static void ArmJava()
    {
        if (!bound) return;
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                jc.CallStatic("arm", act);
        }
        catch (Exception e) { Debug.LogWarning("RaceRecorder arm: " + e.Message); }
    }
#else
    static readonly IntPtr mSupported = IntPtr.Zero, mState = IntPtr.Zero, mBegin = IntPtr.Zero, mEnd = IntPtr.Zero, mStop = IntPtr.Zero, mSaved = IntPtr.Zero, mFailed = IntPtr.Zero;
    static bool Bind() => false;
    static int CallInt(IntPtr m) => 0;
    static bool CallBool(IntPtr m) => false;
    static bool CallBegin(int rate, int ch) => false;
    static void CallVoid(IntPtr m) { }
    static void SendAudio(short[] pcm, int n) { }
    static void ArmJava() { }
#endif
}

// next to the AudioListener while a race or its replay is filmed: hands the final mix to RaceRecorder (audio thread)
public sealed class RaceRecTap : MonoBehaviour
{
    void OnAudioFilterRead(float[] data, int channels) { RaceRecorder.Feed(data, channels); }
}
