// RaceExport.java — the race's replay saved as a video without filming the screen (Adi, Dec 17: "a Download button
// that exports that replay as a video straight away, instead of having to play it back and record it again").
// The game draws every frame of the replay off-screen at exact 1/30 s steps of the race, packs it into YUV 4:2:0 on
// the GPU and hands the bytes here (VideoExport.cs, in its own memory: input()): the phone's hardware H.264
// encoder, an MP4 in Movies/REAL GRID GP. No screen capture, so no "start recording?" dialog. No sound track (the
// replay plays none). Android 10+.
// Flow: begin() -> frame() for every frame, on Unity's main thread (it waits for the encoder when the encoder is
// behind, so the game never runs ahead of it) -> finish() closes the file on a thread of its own (FINISHING, then
// DONE or FAILED), or cancel() drops it.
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
import java.util.Date;
import java.util.Locale;

@TargetApi(29)
public final class RaceExport
{
    public static final int IDLE = 0, RUNNING = 1, FINISHING = 2, DONE = 3, FAILED = 4;
    static final String TAG = "RaceExport";

    static volatile int state = IDLE;
    static MediaCodec codec;
    static MediaMuxer mux;
    static ParcelFileDescriptor pfd;
    static ContentResolver cr;
    static Uri uri;
    static ByteBuffer buf;                       // one frame, NV12: w x h luma, then w x h/2 of U V pairs (the game's memory: input())
    static int w, h, frameUs, track = -1, chroma = -1;
    static boolean muxing, wrote;
    static long lastPts;
    static final MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();

    public static boolean supported() { return Build.VERSION.SDK_INT >= 29; }
    public static int state() { return state; }
    // the game's frame bytes (a direct buffer over its memory), set once after begin(); null when the video ends
    public static void input(ByteBuffer b) { buf = b; }

    // ---------------------------------------------------------------- a new file
    // false when this phone's encoder does not take the size (the game then asks for a smaller one)
    public static boolean begin(Activity a, int width, int height, int fps, int bps, String camera)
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
            w = width; h = height; frameUs = 1000000 / Math.max(1, fps);
            track = -1; chroma = -1; muxing = false; wrote = false; lastPts = 0;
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

    // ---------------------------------------------------------------- a frame (the bytes are in buffer())
    // waits for a free input of the encoder (writing out what it has made meanwhile); false: the video failed
    public static boolean frame(long ptsUs)
    {
        if (state != RUNNING || buf == null || buf.capacity() < w * h * 3 / 2) return false;
        try
        {
            int i = inputIndex();
            int cap = codec.getInputBuffer(i).capacity();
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
        catch (Exception e)
        {
            Log.w(TAG, "frame: " + e);
            close(false);
            state = FAILED;
            return false;
        }
    }

    static int inputIndex() throws Exception
    {
        long until = System.nanoTime() + 4000000000L;
        while (true)
        {
            int i = codec.dequeueInputBuffer(4000);
            if (i >= 0) return i;
            drain(false);
            if (System.nanoTime() > until) throw new IllegalStateException("the encoder stopped taking frames");
        }
    }

    // NV12 in buf -> the encoder's picture, whatever its strides (planar or semi-planar)
    static void fill(Image img)
    {
        Image.Plane[] p = img.getPlanes();
        ByteBuffer yb = p[0].getBuffer();
        int yr = p[0].getRowStride(), yp = p[0].getPixelStride();
        if (yp == 1)
            for (int r = 0; r < h; r++) { buf.limit(r * w + w); buf.position(r * w); yb.position(r * yr); yb.put(buf); }
        else
            for (int r = 0; r < h; r++) for (int c = 0; c < w; c++) yb.put(r * yr + c * yp, buf.get(r * w + c));
        ByteBuffer ub = p[1].getBuffer(), vb = p[2].getBuffer();
        int ur = p[1].getRowStride(), up = p[1].getPixelStride(), vr = p[2].getRowStride(), vp = p[2].getPixelStride();
        int cw = w / 2, ch = h / 2, base = w * h;
        if (chroma < 0)
        {
            // NV12 in the encoder's memory (V one byte after U on every row): whole rows copy at once
            chroma = 0;
            if (up == 2 && vp == 2 && ur == vr && ub.capacity() > 1 && vb.capacity() > 0)
            {
                byte old = vb.get(0), probe = (byte) (old ^ 0x5A);
                vb.put(0, probe);
                if (ub.get(1) == probe) chroma = 1;
                vb.put(0, old);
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
            vb.put((ch - 1) * vr + (cw - 1) * vp, buf.get(base + (ch - 1) * w + w - 1));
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

    // what the encoder has made, into the file; toEnd: until the end of the stream (at most 5 s)
    static void drain(boolean toEnd) throws Exception
    {
        long until = System.nanoTime() + 5000000000L;
        while (true)
        {
            int o = codec.dequeueOutputBuffer(info, toEnd ? 10000 : 0);
            if (o == MediaCodec.INFO_TRY_AGAIN_LATER)
            {
                if (!toEnd || System.nanoTime() > until) return;
                continue;
            }
            if (o == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED)
            {
                if (!muxing) { track = mux.addTrack(codec.getOutputFormat()); mux.start(); muxing = true; }
                continue;
            }
            if (o < 0) continue;
            ByteBuffer b = codec.getOutputBuffer(o);
            if (b != null && info.size > 0 && (info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0 && muxing)
            {
                b.position(info.offset); b.limit(info.offset + info.size);
                mux.writeSampleData(track, b, info);
                wrote = true;
            }
            codec.releaseOutputBuffer(o, false);
            if ((info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) return;
        }
    }

    // ---------------------------------------------------------------- the end
    // the last frame is in: the stream is closed and the file shown in the gallery, on a thread of its own
    public static void finish()
    {
        if (state != RUNNING) return;
        state = FINISHING;
        new Thread(new Runnable() { @Override public void run()
        {
            boolean ok = false;
            try
            {
                int i = inputIndex();
                codec.queueInputBuffer(i, 0, 0, lastPts + frameUs, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
                drain(true);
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
        mux = null; codec = null; pfd = null; uri = null; muxing = false;
        return keep;
    }
}
