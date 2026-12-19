// MenuDownloads.cs — the DOWNLOADS page (Adi, Dec 17: "we need to have a section in menu for downloads and its status. It
// will help us in future for downloading bundles, outfits etc from servers"). Every item of Core/Downloads.cs in the
// order they save: today the race videos saved from Watch race (GameManagerVideo.cs), later the server's bundles and
// outfits (a new Downloads.Item kind shows here as it is). Each row: what it is, its status line (percentage and time
// left, why it waits, where it went), its bar, and PAUSE / RESUME and CANCEL (tap twice), or SAVED / FAILED and a
// remove button once it is finished. Opened from the round button left of the masthead's nav (UiKit.DownloadsNav:
// a bar while one saves, a count while some wait, a green dot when one finished). Videos save on this page too (its 3D
// is the menu's studio). Nothing is built per frame: the items keep their own strings.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyDownloads = "downloads";
    int dlArmed = -1; float dlArmedT;           // CANCEL tapped once on this item: tap again within 3 s
    int dlKickN = -1; string dlKick = "";
    static int glyphFilmDl = -2, glyphDownDl = -1;

    void DrawDownloadsPage()
    {
        var f = Masthead(UiKit.NavDownloads);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float e0 = UiKit.Enter(KeyDownloads, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        var all = Downloads.All;
        int pending = Downloads.Pending;
        if (pending != dlKickN) { dlKickN = pending; dlKick = pending == 0 ? "Saved in the background" : pending == 1 ? "1 saving" : pending + " saving"; }

        // ---- the heading (kicker, the big italic title with the accent slash)
        float y = f.top - U(6);
        UiKit.Kicker(new Rect(x0 + U(2), y, U(260), U(14)), dlKick, 8.6f);
        float tw0 = UiKit.Width("DOWNLOADS", UiKit.HeavyItalic, 26f);
        UiKit.Text(new Rect(x0, y + U(12), tw0 + U(8), U(34)), "DOWNLOADS", UiKit.HeavyItalic, 26f, UiKit.Fg);
        UiKit.Slant(new Rect(x0 + tw0 + U(6), y + U(19), U(7), U(20)), UiKit.Team);

        // ---- the list: what fits, in the order they save
        float by = f.top + U(50), bb = f.foot - U(12), rowH = U(66), gap = Mathf.Max(3f, U(8f));
        if (all.Count == 0)
        {
            float cy = (by + bb) * 0.5f;
            UiKit.Text(new Rect(x0, cy - U(26), W, U(26)), "NOTHING HERE YET", UiKit.HeavyItalic, 15f, UiKit.InkSub, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(x0 + W * 0.15f, cy + U(2), W * 0.7f, U(40)), "Race videos you save from Watch race show here with their progress. They save in the background on the menu pages and pause while you race.", UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.UpperCenter, true);
        }
        int fit = Mathf.Max(1, (int)((bb - by + gap) / (rowH + gap)));
        bool paint = Event.current.type == EventType.Repaint;
        for (int i = 0; i < all.Count && i < fit; i++)
        {
            var it = all[i];
            float ei = UiKit.Enter(KeyDownloads, 1 + i, 0.06f, 0.4f);
            if (DownloadRow(UiKit.Rise(new Rect(x0, by + i * (rowH + gap), W, rowH), ei, 10f), it)) break; // (the list changed under the tap)
            if (paint && it.Finished && !it.seen) { it.seen = true; Downloads.Changed(); }
        }
        if (all.Count > fit) UiKit.Text(new Rect(x0, bb - U(4), W, U(16)), "+ " + (all.Count - fit) + " more below the finished ones: clear them to see", UiKit.Body, 8.4f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();

        // ---- the foot: back, where the videos go, clear the finished ones
        if (UiKit.Link(new Rect(x0, f.actY - U(22), U(96), U(44)), "\u2039  Back", "Home")) Back();
        bool anyDone = all.Count > pending;
        float cw = anyDone ? UiKit.LinkWidth("Clear finished", null, 11f) + U(8) : 0f;
        UiKit.Text(new Rect(x0 + U(120), f.actY - U(8), x1 - x0 - U(120) - cw - U(18), U(16)), "Videos go to your Gallery  \u203a  Movies  \u203a  REAL GRID GP", UiKit.Body, 8.4f, UiKit.InkMuted, TextAnchor.MiddleRight);
        if (anyDone && UiKit.Link(new Rect(x1 - cw, f.actY - U(22), cw, U(44)), "Clear finished", null, true, 11f, TextAnchor.MiddleRight)) Downloads.ClearFinished();
    }

    // one item; true when a tap changed the list (stop drawing it this pass)
    bool DownloadRow(Rect r, Downloads.Item it)
    {
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, UiKit.Chip, sk);
        float slw = UiKit.SlantW(r.height, sk);
        bool fin = it.Finished, run = it.state == Downloads.State.Running;
        bool waitsTap = !fin && (it.held || it.WantsTap);
        // the kind's tile: a film for a video
        float ts = r.height - U(20), tx = r.x + slw + U(6);
        var tile = new Rect(tx, r.y + U(10), ts, ts);
        UiKit.Slant(tile, it.state == Downloads.State.Done ? UiKit.A(UiKit.GoodInk, 0.25f) : UiKit.Chosen);
        if (glyphFilmDl == -2) { glyphFilmDl = UiKit.GlyphIndex("film"); glyphDownDl = UiKit.GlyphIndex("down"); }
        float gs = ts * 0.5f;
        bool upd = it is UpdateItem;   // the game's own update (MenuUpdate.cs): an arrow, and INSTALL once it is done
        int gl = upd ? glyphDownDl : glyphFilmDl;
        if (gl >= 0) UiKit.Glyph(new Rect(tile.center.x - gs * 0.5f, tile.center.y - gs * 0.5f, gs, gs), gl, it.state == Downloads.State.Done ? UiKit.GoodInk : UiKit.Fg);
        // the buttons on the right
        float bh = U(34), bw = U(104), by = r.center.y - bh * 0.5f, xr = r.xMax - slw - U(8);
        bool changed = false;
        if (fin)
        {
            var x = new Rect(xr - U(40), by, U(40), bh);
            if (UiKit.BlockButton(x, UiKit.IconClose, UiKit.Chosen, true, 0.42f)) { Downloads.Remove(it); return true; }
            if (upd && it.state == Downloads.State.Done)
            {
                var ib = new Rect(x.x - U(10) - bw, by, bw, bh);
                if (UiKit.InkButton(ib, "Install", null, 10.5f)) UpdateInstall();
                xr = ib.x;
            }
            else
            {
                string st = it.state == Downloads.State.Done ? "SAVED" : it.state == Downloads.State.Failed ? "FAILED" : "CANCELLED";
                Color sc = it.state == Downloads.State.Done ? UiKit.GoodInk : it.state == Downloads.State.Failed ? UiKit.BadInk : UiKit.PaperTrack;
                float sw = UiKit.StampWidth(st, 9f) + U(12);
                UiKit.Stamp(new Rect(x.x - U(10) - sw, r.center.y - U(11), sw, U(22)), st, sc, UiKit.OnColor(sc), 9f);
                xr = x.x - U(10) - sw;
            }
        }
        else
        {
            bool armed = dlArmed == it.id && Time.unscaledTime - dlArmedT < 3f;
            var cancel = new Rect(xr - bw, by, bw, bh);
            if (UiKit.InkButton(cancel, armed ? "Sure?" : "Cancel", armed ? "tap again" : null, 10.5f, true, armed))
            {
                if (armed) { dlArmed = -1; Downloads.Cancel(it); changed = true; }
                else { dlArmed = it.id; dlArmedT = Time.unscaledTime; }
            }
            var pr = new Rect(cancel.x - U(8) - bw, by, bw, bh);
            if (!changed && it.CanHold && UiKit.InkButton(pr, waitsTap ? "Resume" : "Pause", null, 10.5f))
            {
                if (waitsTap) Downloads.Resume(it); else Downloads.Pause(it);
                changed = true;
            }
            xr = pr.x;
        }
        // the words and the bar between the tile and the buttons
        float lx = tile.xMax + U(14), lw = Mathf.Max(U(60), xr - U(14) - lx);
        UiKit.Text(new Rect(lx, r.y + U(8), lw + U(6), U(18)), it.title, UiKit.HeavyItalic, UiKit.Fit(it.title, UiKit.HeavyItalic, 11.5f, lw, 8f), UiKit.Fg);
        UiKit.Text(new Rect(lx, r.y + U(25), lw, U(14)), it.detail, UiKit.Body, UiKit.Fit(it.detail, UiKit.Body, 8.6f, lw, 6.5f), UiKit.InkSub);
        Color nc = it.state == Downloads.State.Done ? UiKit.GoodInk : it.state == Downloads.State.Failed ? UiKit.BadInk : run ? UiKit.Fg : UiKit.InkSoft;
        UiKit.Text(new Rect(lx, r.y + U(39), lw, U(14)), it.note, run ? UiKit.Heavy : UiKit.Body, UiKit.Fit(it.note, run ? UiKit.Heavy : UiKit.Body, 8.6f, lw, 6.5f), nc);
        if (!fin) UiKit.Meter(new Rect(lx, r.yMax - U(9), lw, Mathf.Max(2f, Mathf.Round(U(3.5f)))), it.progress, run ? UiKit.Team : UiKit.InkMuted);
        return changed;
    }
}
