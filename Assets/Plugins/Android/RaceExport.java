// RaceExport.java — the race's replay saved as a video without filming the screen (Adi, Dec 17: "a Download button
// that exports that replay as a video straight away, instead of having to play it back and record it again", and
// "I want sound in it").
// The game draws every frame of the replay off-screen at exact 1/30 s steps of the race, packs it into YUV 4:2:0 on
// the GPU and hands the bytes here (VideoExport.cs, in its own memory: input()): the phone's hardware H.264 encoder.
// The sound is the game's own engine / tyre / wind mix made again from the race's recording, 1/30 s of it per frame
// (16-bit PCM in the game's memory: audioInput()), into an AAC encoder. Both go into one MP4 in Movies/REAL GRID GP.
// No screen capture, so no "start recording?" dialog. Android 10+.
// Flow: begin() -> frame() + audio() for every frame, on Unity's main thread (they wait for the encoders when they are
// behind, so the game never runs ahead of them). Between frames the game may stop for as long as it likes (a race:
// the encoders just wait, nothing runs). finish() closes the file on a thread of its own (FINISHING, then DONE or
// FAILED), or cancel() drops it.
package com.f2racing.rec;

import android.annotation.TargetApi;
import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.media.Image;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore;
import android.util.Log;

import java.nio.ByteBuffer;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.Locale;

@TargetApi(29)
public final class RaceExport
{
    public static final int IDLE = 0, RUNNING = 1, FINISHING = 2, DONE = 3, FAILED = 4;
    static final String TAG = "RaceExport";

    static volatile int state = IDLE;
    static MediaCodec codec, acodec;             // video (H.264), sound (AAC; null: a video without sound)
    static MediaMuxer mux;
    static ParcelFileDescriptor pfd;
    static ContentResolver cr;
    static Uri uri;
    static ByteBuffer buf;                       // one frame, NV12: w x h luma, then w x h/2 of U V pairs (the game's memory: input())
    static ByteBuffer abuf;                      // one frame's sound, 16-bit PCM interleaved (the game's memory: audioInput())
    static int w, h, frameUs, vTrack = -1, aTrack = -1, chroma = -1, arate, ach;
    static boolean muxing, wrote, vEnded, aEnded;
    static long lastPts, aNext;
    static final MediaCodec.BufferInfo info = new MediaCodec.BufferInfo(), ainfo = new MediaCodec.BufferInfo();
    // what the encoders made before the file could start (it starts once both have said what they make)
    static final class Early { ByteBuffer data; MediaCodec.BufferInfo bi; boolean audio; }
    static final ArrayList<Early> early = new ArrayList<>();

    public static boolean supported() { return Build.VERSION.SDK_INT >= 29; }
    public static int state() { return state; }
    // the game's frame bytes (a direct buffer over its memory), set after begin(); null while the game is away
    public static void input(ByteBuffer b) { buf = b; }
    public static void audioInput(ByteBuffer b) { abuf = b; }

    // ---------------------------------------------------------------- a new file
    // false when this phone's encoder does not take the size (the game then asks for a smaller one). sampleRate 0: no sound.
    public static boolean begin(Activity a, int width, int height, int fps, int bps, String camera, int sampleRate, int channels, int abps)
    {
        if (!supported() || a == null || state == RUNNING || state == FINISHING) return false;
        cr = a.getApplicationContext().getContentResolver();
        try
        {
            MediaFormat f = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height);
            f.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible);
            f.setInteger(MediaFormat.KEY_BIT_RATE, bps);
            f.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
            f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
            // what the game packs (VideoYuv.shader): BT.709, studio range, the usual video gamma
            f.setInteger(MediaFormat.KEY_COLOR_STANDARD, MediaFormat.COLOR_STANDARD_BT709);
            f.setInteger(MediaFormat.KEY_COLOR_RANGE, MediaFormat.COLOR_RANGE_LIMITED);
            f.setInteger(MediaFormat.KEY_COLOR_TRANSFER, MediaFormat.COLOR_TRANSFER_SDR_VIDEO);
            codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);
            codec.configure(f, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            acodec = null;
            if (sampleRate > 0 && channels > 0)
            {
                try
                {
                    MediaFormat af = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, sampleRate, channels);
                    af.setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC);
                    af.setInteger(MediaFormat.KEY_BIT_RATE, abps);
                    af.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16384);
                    acodec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC);
                    acodec.configure(af, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
                }
                catch (Exception e) { Log.w(TAG, "no sound: " + e); if (acodec != null) try { acodec.release(); } catch (Exception e2) { } acodec = null; }
            }
            // the file: Movies/REAL GRID GP/Race 2026-12-17 21.04.33 TV.mp4, hidden from the gallery until it is finished
            String name = "Race " + new SimpleDateFormat("yyyy-MM-dd HH.mm.ss", Locale.US).format(new Date()) + (camera != null && camera.length() > 0 ? " " + camera : "") + ".mp4";
            ContentValues cv = new ContentValues();
            cv.put(MediaStore.Video.Media.DISPLAY_NAME, name);
            cv.put(MediaStore.Video.Media.MIME_TYPE, "video/mp4");
            cv.put(MediaStore.Video.Media.RELATIVE_PATH, Environment.DIRECTORY_MOVIES + "/REAL GRID GP");
            cv.put(MediaStore.Video.Media.IS_PENDING, 1);
            uri = cr.insert(MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY), cv);
            if (uri == null) throw new IllegalStateException("no gallery entry");
            pfd = cr.openFileDescriptor(uri, "rw");
            mux = new MediaMuxer(pfd.getFileDescriptor(), MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
            codec.start();
            if (acodec != null) acodec.start();
            w = width; h = height; frameUs = 1000000 / Math.max(1, fps); arate = sampleRate; ach = channels;
            vTrack = -1; aTrack = -1; chroma = -1; muxing = false; wrote = false; vEnded = false; aEnded = false; lastPts = 0; aNext = 0;
            early.clear();
            state = RUNNING;
            return true;
        }
        catch (Exception e)
        {
            Log.w(TAG, "begin " + width + "x" + height + ": " + e);
            close(false);
            state = IDLE;
            return false;
        }
    }
    public static boolean hasSound() { return acodec != null; }

    // ---------------------------------------------------------------- a frame (the bytes are in input())
    // waits for a free input of the encoder (writing out what it has made meanwhile); false: the video failed
    public static boolean frame(long ptsUs)
    {
        if (state != RUNNING || buf == null || buf.capacity() < w * h * 3 / 2) return false;
        try
        {
            int i = inputIndex(codec, false);
            ByteBuffer ib = codec.getInputBuffer(i);
            int cap = ib != null ? ib.capacity() : w * h * 3 / 2;
            Image img = codec.getInputImage(i);   // (the buffer above is not used after this)
            if (img != null) fill(img);
            else
            {
                ByteBuffer b = codec.getInputBuffer(i);   // no image for this codec: its own layout is NV12 as asked
                b.clear(); buf.clear(); b.put(buf);
            }
            codec.queueInputBuffer(i, 0, img != null ? cap : w * h * 3 / 2, ptsUs, 0);
            lastPts = ptsUs;
            drain(false);
            return true;
        }
        catch (Exception e) { return fail("frame", e); }
    }

    // a frame's sound: bytes of 16-bit PCM in audioInput(), starting at ptsUs; false: the video failed
    public static boolean audio(int bytes, long ptsUs)
    {
        if (state != RUNNING) return false;
        if (acodec == null) return true;
        if (abuf == null || bytes <= 0 || bytes > abuf.capacity()) return bytes <= 0;
        try
        {
            int frameBytes = 2 * Math.max(1, ach), off = 0;
            while (off < bytes)
            {
                int i = inputIndex(acodec, true);
                ByteBuffer b = acodec.getInputBuffer(i);
                b.clear();
                int n = Math.min(bytes - off, b.remaining()) / frameBytes * frameBytes;
                if (n <= 0) throw new IllegalStateException("the sound encoder's buffer is too small");
                abuf.limit(off + n); abuf.position(off);
                b.put(abuf);
                long pts = ptsUs + (long) (off / frameBytes) * 1000000L / Math.max(1, arate);
                acodec.queueInputBuffer(i, 0, n, pts, 0);
                aNext = ptsUs + (long) ((off + n) / frameBytes) * 1000000L / Math.max(1, arate);
                off += n;
            }
            abuf.clear();
            drainAudio(false);
            return true;
        }
        catch (Exception e) { return fail("audio", e); }
    }

    static boolean fail(String where, Exception e)
    {
        Log.w(TAG, where + ": " + e);
        close(false);
        state = FAILED;
        return false;
    }

    static int inputIndex(MediaCodec c, boolean audio) throws Exception
    {
        long until = System.nanoTime() + 4000000000L;
        while (true)
        {
            int i = c.dequeueInputBuffer(4000);
            if (i >= 0) return i;
            drain(false); drainAudio(false);
            if (System.nanoTime() > until) throw new IllegalStateException("the " + (audio ? "sound" : "video") + " encoder stopped taking frames");
        }
    }

    // NV12 in buf -> the encoder's picture, whatever its strides (planar or semi-planar). Each plane's buffer is a view
    // that ends at that plane's own last pixel (an NV12 U plane stops one byte before the last V: MediaCodec's Image),
    // and buf's limit is opened to the whole frame again before every read that is not inside a row's own limit.
    // (Dec 18, Adi: "video not saved" on every save: the luma rows left buf's limit at the end of the luma, and the last
    // V byte and the planar copy read past it: IndexOutOfBounds on the first frame on every phone. Tools/VideoFill tests
    // this method on NV12, NV21 and I420 layouts with and without row padding.)
    static void fill(Image img)
    {
        Image.Plane[] p = img.getPlanes();
        ByteBuffer yb = p[0].getBuffer();
        int yr = p[0].getRowStride(), yp = p[0].getPixelStride();
        buf.clear();
        if (yp == 1)
            for (int r = 0; r < h; r++) { buf.limit(r * w + w); buf.position(r * w); yb.position(r * yr); yb.put(buf); }
        else
            for (int r = 0; r < h; r++) for (int c = 0; c < w; c++) yb.put(r * yr + c * yp, buf.get(r * w + c));
        buf.clear(); // (the whole frame readable again)
        ByteBuffer ub = p[1].getBuffer(), vb = p[2].getBuffer();
        int ur = p[1].getRowStride(), up = p[1].getPixelStride(), vr = p[2].getRowStride(), vp = p[2].getPixelStride();
        int cw = w / 2, ch = h / 2, base = w * h;
        if (chroma < 0)
        {
            // NV12 in the encoder's memory (V one byte after U on every row): whole rows copy at once. Two different
            // probes, so a byte that happens to hold the first one can not pass for V sitting after U (NV21: U after V).
            chroma = 0;
            if (up == 2 && vp == 2 && ur == vr && ub.capacity() > 1 && vb.capacity() > 0)
            {
                byte old = vb.get(0); boolean same = true;
                for (int k = 0; k < 2 && same; k++) { byte probe = (byte) (old ^ (k == 0 ? 0x5A : 0xA5)); vb.put(0, probe); same = ub.get(1) == probe; }
                vb.put(0, old);
                if (same) chroma = 1;
            }
        }
        if (chroma == 1)
        {
            int cap = ub.capacity();
            for (int r = 0; r < ch; r++)
            {
                int n = Math.min(w, cap - r * ur);   // (the U plane's view ends one byte before the last V)
                if (n <= 0) break;
                buf.limit(base + r * w + n); buf.position(base + r * w);
                ub.position(r * ur); ub.put(buf);
            }
            buf.clear();
            vb.put((ch - 1) * vr + (cw - 1) * vp, buf.get(base + (ch - 1) * w + w - 1)); // the last V, outside the U plane's view
        }
        else
        {
            for (int r = 0; r < ch; r++)
            {
                int s = base + r * w;
                for (int c = 0; c < cw; c++)
                {
                    ub.put(r * ur + c * up, buf.get(s + 2 * c));
                    vb.put(r * vr + c * vp, buf.get(s + 2 * c + 1));
                }
            }
        }
        buf.clear();
    }

    // what the encoders have made, into the file; toEnd: until the end of that stream (at most 5 s)
    static void drain(boolean toEnd) throws Exception { if (codec != null && !vEnded) vEnded = drainOne(codec, info, false, toEnd); }
    static void drainAudio(boolean toEnd) throws Exception { if (acodec != null && !aEnded) aEnded = drainOne(acodec, ainfo, true, toEnd); }

    // returns true once the stream's end came out
    static boolean drainOne(MediaCodec c, MediaCodec.BufferInfo bi, boolean audio, boolean toEnd) throws Exception
    {
        long until = System.nanoTime() + 5000000000L;
        while (true)
        {
            int o = c.dequeueOutputBuffer(bi, toEnd ? 10000 : 0);
            if (o == MediaCodec.INFO_TRY_AGAIN_LATER)
            {
                if (!toEnd || System.nanoTime() > until) return false;
                continue;
            }
            if (o == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED)
            {
                if (!muxing)
                {
                    if (audio && aTrack < 0) aTrack = mux.addTrack(c.getOutputFormat());
                    if (!audio && vTrack < 0) vTrack = mux.addTrack(c.getOutputFormat());
                    if (vTrack >= 0 && (acodec == null || aTrack >= 0)) startMux();
                }
                continue;
            }
            if (o < 0) continue;
            ByteBuffer b = c.getOutputBuffer(o);
            if (b != null && bi.size > 0 && (bi.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0)
            {
                b.position(bi.offset); b.limit(bi.offset + bi.size);
                if (muxing) { mux.writeSampleData(audio ? aTrack : vTrack, b, bi); wrote = true; }
                else
                {
                    // before the file starts: kept until the other encoder has said what it makes
                    Early e = new Early(); e.audio = audio; e.data = ByteBuffer.allocateDirect(bi.size); e.data.put(b); e.data.flip();
                    e.bi = new MediaCodec.BufferInfo(); e.bi.set(0, bi.size, bi.presentationTimeUs, bi.flags);
                    early.add(e);
                }
            }
            boolean end = (bi.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0;
            c.releaseOutputBuffer(o, false);
            if (end) return true;
        }
    }

    static void startMux()
    {
        mux.start(); muxing = true;
        for (Early e : early) { mux.writeSampleData(e.audio ? aTrack : vTrack, e.data, e.bi); wrote = true; }
        early.clear();
    }

    // ---------------------------------------------------------------- the end
    // the last frame is in: the streams are closed and the file shown in the gallery, on a thread of its own
    public static void finish()
    {
        if (state != RUNNING) return;
        state = FINISHING;
        new Thread(new Runnable() { @Override public void run()
        {
            boolean ok = false;
            try
            {
                int i = inputIndex(codec, false);
                codec.queueInputBuffer(i, 0, 0, lastPts + frameUs, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
                if (acodec != null)
                {
                    int j = inputIndex(acodec, true);
                    acodec.queueInputBuffer(j, 0, 0, aNext, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
                }
                drain(true); drainAudio(true);
                ok = muxing && wrote;
            }
            catch (Exception e) { Log.w(TAG, "finish: " + e); }
            ok = close(ok);
            state = ok ? DONE : FAILED;
        } }, "RaceExportSave").start();
    }

    // Cancel: the file is removed
    public static void cancel()
    {
        if (state == RUNNING) close(false);
        if (state != FINISHING) state = IDLE;
    }

    // DONE / FAILED seen by the game: ready for the next one
    public static void reset() { if (state == DONE || state == FAILED) state = IDLE; }

    static boolean close(boolean keep)
    {
        if (mux != null)
        {
            try { if (muxing) mux.stop(); } catch (Exception e) { Log.w(TAG, "mux: " + e); keep = false; }
            try { mux.release(); } catch (Exception e) { }
        }
        if (codec != null)
        {
            try { codec.stop(); } catch (Exception e) { }
            try { codec.release(); } catch (Exception e) { }
        }
        if (acodec != null)
        {
            try { acodec.stop(); } catch (Exception e) { }
            try { acodec.release(); } catch (Exception e) { }
        }
        if (pfd != null) try { pfd.close(); } catch (Exception e) { }
        try
        {
            if (uri != null)
            {
                if (keep) { ContentValues cv = new ContentValues(); cv.put(MediaStore.Video.Media.IS_PENDING, 0); cr.update(uri, cv, null, null); }
                else cr.delete(uri, null, null);
            }
        }
        catch (Exception e) { Log.w(TAG, "gallery: " + e); keep = false; }
        mux = null; codec = null; acodec = null; pfd = null; uri = null; muxing = false; early.clear();
        return keep;
    }
}
