// RaceRec.java — records the race to a video in the phone's gallery (Adi, Dec 10: real races from the halo cam for the
// trailer). The screen through MediaProjection straight into the hardware H.264 encoder (no copy through the game), the
// game's own sound handed in by Unity (RaceRecorder.cs: the AudioListener's mix, so no microphone permission) into AAC,
// both written to an MP4 in Movies/REAL GRID GP. Android 10+.
// Flow: arm() -> the system's "start recording?" dialog (RaceRecActivity) -> RaceRecService in the foreground -> one
// MediaProjection and one VirtualDisplay for the whole run of the game, its surface empty between races (nothing is
// captured then) -> begin() / end() per race swap an encoder's surface in and out. The player stopping it (status bar
// chip, screen lock) ends a race's file cleanly and turns the state back to OFF.
package com.f2racing.rec;

import android.annotation.TargetApi;
import android.app.Activity;
import android.app.Service;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Display;
import android.view.Surface;
import android.view.WindowManager;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

@TargetApi(29)
public final class RaceRec
{
    public static final int OFF = 0, ASKING = 1, READY = 2, RECORDING = 3, SAVING = 4, DENIED = 5;
    static final String TAG = "RaceRec";

    static volatile int state = OFF;
    static volatile int saved, failed;          // finished files: kept in the gallery / lost (RaceRecorder.cs shows which)
    static Context app;
    static Service service;
    static MediaProjection projection;
    static VirtualDisplay display;
    static int vw, vh, dpi;
    static Encoder enc;
    static HandlerThread thread;
    static Handler handler;

    public static boolean supported() { return Build.VERSION.SDK_INT >= 29; }
    public static int state() { return state; }
    public static int saved() { return saved; }
    public static int failed() { return failed; }

    static Handler handler()
    {
        if (handler == null) { thread = new HandlerThread("RaceRec"); thread.start(); handler = new Handler(thread.getLooper()); }
        return handler;
    }

    // ---------------------------------------------------------------- permission and the session
    // ask the player (the system dialog); READY when they say yes, DENIED when not
    public static void arm(Activity a)
    {
        if (!supported() || a == null) return;
        if (state == ASKING || state == READY || state == RECORDING || state == SAVING) return;
        app = a.getApplicationContext();
        state = ASKING;
        try
        {
            Intent i = new Intent(a, RaceRecActivity.class);
            i.addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION);
            a.startActivity(i);
        }
        catch (Exception e) { Log.w(TAG, "arm: " + e); state = OFF; }
    }

    // RaceRecActivity: the dialog's answer
    static void consent(Context c, int code, Intent data)
    {
        if (code != Activity.RESULT_OK || data == null) { state = DENIED; return; }
        try
        {
            Intent s = new Intent(c, RaceRecService.class);
            s.putExtra("code", code);
            s.putExtra("data", data);
            c.startForegroundService(s);
        }
        catch (Exception e) { Log.w(TAG, "service: " + e); state = OFF; }
    }

    static void denied() { state = DENIED; }

    // RaceRecService, once it runs in the foreground (Android 14 wants that before getMediaProjection)
    static void started(Service s, int code, Intent data)
    {
        service = s;
        try
        {
            MediaProjectionManager m = (MediaProjectionManager) s.getSystemService(Context.MEDIA_PROJECTION_SERVICE);
            projection = m.getMediaProjection(code, data);
            if (projection == null) { stop(); return; }
            projection.registerCallback(new MediaProjection.Callback() { @Override public void onStop() { projectionStopped(); } }, handler());
            // the picture: the screen, landscape, the long side at most 1920, both sides multiples of 16
            DisplayMetrics dm = new DisplayMetrics();
            Display d = ((WindowManager) s.getSystemService(Context.WINDOW_SERVICE)).getDefaultDisplay();
            d.getRealMetrics(dm);
            Size(Math.max(dm.widthPixels, dm.heightPixels), Math.min(dm.widthPixels, dm.heightPixels), 1920);
            dpi = dm.densityDpi;
            display = projection.createVirtualDisplay("RaceRec", vw, vh, dpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, null, null, handler());
            state = READY;
        }
        catch (Exception e) { Log.w(TAG, "start: " + e); stop(); }
    }

    static void Size(int longSide, int shortSide, int max)
    {
        int w = Math.min(max, longSide) / 16 * 16;
        int h = Math.round(w * (shortSide / (float) Math.max(1, longSide)) / 16f) * 16;
        vw = w; vh = Math.max(16, h);
    }

    // the player or the system ended the capture (status bar chip, screen lock, another app): the race so far is kept
    static void projectionStopped()
    {
        if (state == RECORDING) end();
        if (display != null) { display.release(); display = null; }
        projection = null;
        if (service != null) { try { service.stopForeground(Service.STOP_FOREGROUND_REMOVE); service.stopSelf(); } catch (Exception e) { } service = null; }
        if (state != SAVING) state = OFF;
    }

    // the setting turned off: everything goes (a race being recorded is saved first)
    public static void stop()
    {
        if (state == RECORDING) end();
        MediaProjection p = projection;
        if (p != null) { try { p.stop(); } catch (Exception e) { } }   // -> projectionStopped
        else projectionStopped();
    }

    // ---------------------------------------------------------------- a race
    // a new file; the screen goes into it from now on
    public static boolean begin(int rate, int channels)
    {
        if (state != READY || display == null) return false;
        Encoder e = null;
        try { e = new Encoder(app, vw, vh, rate, channels, 16000000); }
        catch (Exception x)
        {
            Log.w(TAG, "encoder " + vw + "x" + vh + ": " + x);
            int lw = vw, lh = vh;
            Size(lw, lh, 1280);   // an encoder that can not do 1080p: 720p
            try { e = new Encoder(app, vw, vh, rate, channels, 8000000); display.resize(vw, vh, dpi); }
            catch (Exception y) { Log.w(TAG, "encoder 720p: " + y); vw = lw; vh = lh; return false; }
        }
        enc = e;
        display.setSurface(e.surface);
        state = RECORDING;
        return true;
    }

    // the game's sound, 16-bit interleaved, count values (RaceRecorder.cs, on Unity's main thread)
    public static void audio(short[] pcm, int count)
    {
        Encoder e = enc;
        if (e != null) e.audio(pcm, count);
    }

    // the race is over: the file is finished and put in the gallery on a thread of its own
    public static void end()
    {
        if (state != RECORDING) return;
        if (display != null) display.setSurface(null);   // nothing is captured between races
        final Encoder e = enc; enc = null;
        state = SAVING;
        new Thread(new Runnable() { @Override public void run()
        {
            boolean ok = e != null && e.finish();
            if (ok) saved++; else failed++;
            state = projection != null ? READY : OFF;
        } }, "RaceRecSave").start();
    }
}

// one race's file: H.264 from the screen, AAC from the game's sound, an MP4 written straight into the gallery
@TargetApi(29)
final class Encoder
{
    final Surface surface;
    final MediaCodec video, audio;
    final MediaMuxer mux;
    final ParcelFileDescriptor pfd;
    final ContentResolver cr;
    final Uri uri;
    final Object lock = new Object();
    int vTrack = -1, aTrack = -1;
    volatile boolean muxing, ending, written;
    final Thread vThread, aThread;
    // the sound: a ring the game writes and the audio thread reads
    final short[] ring; int rHead, rCount;
    final int rate, ch;
    long frames, t0 = -1;

    Encoder(Context c, int w, int h, int rate, int ch, int bps) throws Exception
    {
        this.rate = rate; this.ch = ch;
        ring = new short[rate * ch];   // 1 s
        MediaFormat vf = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, w, h);
        vf.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
        vf.setInteger(MediaFormat.KEY_BIT_RATE, bps);
        vf.setInteger(MediaFormat.KEY_FRAME_RATE, 60);
        vf.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
        vf.setFloat(MediaFormat.KEY_MAX_FPS_TO_ENCODER, 60f);          // a 120 Hz screen: 60 frames a second in the file
        vf.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 100000); // a still picture (paused) keeps the video going
        MediaCodec v = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);
        MediaCodec a = null;
        Surface s = null;
        ParcelFileDescriptor fd = null;
        Uri u = null;
        cr = c.getContentResolver();
        try
        {
            v.configure(vf, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            s = v.createInputSurface();
            MediaFormat af = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, rate, ch);
            af.setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC);
            af.setInteger(MediaFormat.KEY_BIT_RATE, 192000);
            af.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16384);
            a = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC);
            a.configure(af, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            // the file: Movies/REAL GRID GP/Race 2026-12-10 21.04.33.mp4, hidden from the gallery until it is finished
            String name = "Race " + new SimpleDateFormat("yyyy-MM-dd HH.mm.ss", Locale.US).format(new Date()) + ".mp4";
            ContentValues cv = new ContentValues();
            cv.put(MediaStore.Video.Media.DISPLAY_NAME, name);
            cv.put(MediaStore.Video.Media.MIME_TYPE, "video/mp4");
            cv.put(MediaStore.Video.Media.RELATIVE_PATH, Environment.DIRECTORY_MOVIES + "/REAL GRID GP");
            cv.put(MediaStore.Video.Media.IS_PENDING, 1);
            u = cr.insert(MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY), cv);
            if (u == null) throw new IllegalStateException("no gallery entry");
            fd = cr.openFileDescriptor(u, "rw");
            mux = new MediaMuxer(fd.getFileDescriptor(), MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
            v.start(); a.start();
        }
        catch (Exception e)
        {
            try { v.release(); } catch (Exception x) { }
            if (a != null) try { a.release(); } catch (Exception x) { }
            if (s != null) s.release();
            if (fd != null) try { fd.close(); } catch (Exception x) { }
            if (u != null) try { cr.delete(u, null, null); } catch (Exception x) { }
            throw e;
        }
        video = v; audio = a; surface = s; pfd = fd; uri = u;
        vThread = new Thread(new Runnable() { @Override public void run() { drainVideo(); } }, "RaceRecVideo");
        aThread = new Thread(new Runnable() { @Override public void run() { runAudio(); } }, "RaceRecAudio");
        vThread.start(); aThread.start();
    }

    // the muxer starts once both tracks are known (the sound may never come: then after 1.5 s without it)
    void tryStart(boolean force)
    {
        synchronized (lock)
        {
            if (muxing || vTrack < 0 || (aTrack < 0 && !force)) return;
            mux.start(); muxing = true; lock.notifyAll();
        }
    }

    void write(int track, ByteBuffer b, MediaCodec.BufferInfo bi)
    {
        if ((bi.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0 || bi.size <= 0 || track < 0) return;
        b.position(bi.offset); b.limit(bi.offset + bi.size);
        synchronized (lock) { if (muxing) { mux.writeSampleData(track, b, bi); written = true; } }
    }

    void drainVideo()
    {
        MediaCodec.BufferInfo bi = new MediaCodec.BufferInfo();
        try
        {
            while (true)
            {
                int i = video.dequeueOutputBuffer(bi, 10000);
                if (i == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED)
                {
                    synchronized (lock) { if (vTrack < 0 && !muxing) vTrack = mux.addTrack(video.getOutputFormat()); }
                    tryStart(false);
                    long until = System.nanoTime() + 1500000000L;
                    synchronized (lock) { while (!muxing && System.nanoTime() < until) lock.wait(50); }
                    tryStart(true);
                }
                else if (i >= 0)
                {
                    ByteBuffer b = video.getOutputBuffer(i);
                    if (b != null) write(vTrack, b, bi);
                    video.releaseOutputBuffer(i, false);
                    if ((bi.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) break;
                }
            }
        }
        catch (Exception e) { Log.w(RaceRec.TAG, "video: " + e); }
    }
    // (the end of stream ends the loop; finish() waits at most 3 s for it, then releasing the codec ends it)

    // the game's sound into the ring (dropping the oldest if the encoder falls a second behind)
    void audio(short[] pcm, int count)
    {
        if (ending) return;
        synchronized (ring)
        {
            if (t0 < 0) t0 = System.nanoTime() / 1000;
            int n = Math.min(count, ring.length);
            for (int k = 0; k < n; k++)
            {
                int at = (rHead + rCount) % ring.length;
                ring[at] = pcm[k];
                if (rCount < ring.length) rCount++; else rHead = (rHead + 1) % ring.length;
            }
            ring.notifyAll();
        }
    }

    void runAudio()
    {
        MediaCodec.BufferInfo bi = new MediaCodec.BufferInfo();
        boolean eosIn = false;
        int chunk = 1024 * ch;
        try
        {
            while (true)
            {
                // feed: whole chunks of sound, then the end of the stream once the race is over
                if (!eosIn)
                {
                    int have;
                    synchronized (ring) { if (rCount < chunk && !ending) ring.wait(20); have = rCount; }
                    if (have >= chunk || (ending && have >= 0))
                    {
                        int i = audio.dequeueInputBuffer(10000);
                        if (i >= 0)
                        {
                            ByteBuffer b = audio.getInputBuffer(i);
                            int n;
                            long pts;
                            synchronized (ring)
                            {
                                n = Math.min(rCount, Math.min(chunk, b.capacity() / 2));
                                n -= n % ch;
                                pts = (t0 < 0 ? System.nanoTime() / 1000 : t0) + frames * 1000000L / rate;
                                b.clear(); b.order(ByteOrder.nativeOrder());
                                for (int k = 0; k < n; k++) { b.putShort(ring[rHead]); rHead = (rHead + 1) % ring.length; }
                                rCount -= n;
                                frames += n / ch;
                            }
                            boolean last = ending && n < chunk;
                            audio.queueInputBuffer(i, 0, n * 2, pts, last ? MediaCodec.BUFFER_FLAG_END_OF_STREAM : 0);
                            if (last) eosIn = true;
                        }
                    }
                }
                // drain
                int o = audio.dequeueOutputBuffer(bi, eosIn ? 10000 : 0);
                if (o == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED)
                {
                    synchronized (lock) { if (aTrack < 0 && !muxing) aTrack = audio.getOutputFormat() != null ? mux.addTrack(audio.getOutputFormat()) : -1; }
                    tryStart(false);
                }
                else if (o >= 0)
                {
                    ByteBuffer b = audio.getOutputBuffer(o);
                    if (b != null) write(aTrack, b, bi);
                    audio.releaseOutputBuffer(o, false);
                    if ((bi.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) break;
                }
            }
        }
        catch (Exception e) { Log.w(RaceRec.TAG, "audio: " + e); }
    }

    // the end: both streams closed, the file finished and shown in the gallery (or removed when nothing was written)
    boolean finish()
    {
        ending = true;
        try { video.signalEndOfInputStream(); } catch (Exception e) { }
        synchronized (ring) { ring.notifyAll(); }
        try { vThread.join(3000); } catch (InterruptedException e) { }
        try { aThread.join(3000); } catch (InterruptedException e) { }
        boolean ok = false;
        synchronized (lock)
        {
            try { if (muxing) { mux.stop(); ok = written; } } catch (Exception e) { Log.w(RaceRec.TAG, "mux: " + e); ok = false; }
            try { mux.release(); } catch (Exception e) { }
        }
        try { video.stop(); } catch (Exception e) { }
        try { video.release(); } catch (Exception e) { }
        try { audio.stop(); } catch (Exception e) { }
        try { audio.release(); } catch (Exception e) { }
        surface.release();
        try { pfd.close(); } catch (Exception e) { }
        try
        {
            if (ok) { ContentValues cv = new ContentValues(); cv.put(MediaStore.Video.Media.IS_PENDING, 0); cr.update(uri, cv, null, null); }
            else cr.delete(uri, null, null);
        }
        catch (Exception e) { Log.w(RaceRec.TAG, "gallery: " + e); ok = false; }
        return ok;
    }
}
