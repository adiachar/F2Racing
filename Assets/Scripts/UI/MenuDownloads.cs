// MenuDownloads.cs — the DOWNLOADS page (Adi, Dec 17: "we need to have a section in menu for downloads and its status. It
// will help us in future for downloading bundles, outfits etc from servers"). Every item of Core/Downloads.cs in the
// order they save: today the race videos saved from Watch race (GameManagerVideo.cs), later the server's bundles and
// outfits (a new Downloads.Item kind shows here as it is). Each row: what it is, its status line (percentage and time
// left, why it waits, where it went), its bar, and PAUSE / RESUME and CANCEL (tap twice), or SAVED / FAILED and a
// remove button once it is finished. Opened from the round button left of the masthead's nav (UiKit.DownloadsNav:
// a bar while one saves, a count while some wait, a green dot when one finished). Videos save on this page too (its 3D
// is the menu's studio). Nothing is built per frame: the items keep their own strings.
// The look (Adi, Dec 25: every page of the Earth menu's family, EarthHome.cs): the Earth's horizon behind, the title
// with its quiet line, ONE plate with the rows divided by hairlines (the name and what it is on the left, its status and
// bar in a column, two quiet text buttons on the right), and the bottom row: the back square in its fixed place, how
// many there are, and Clear finished. No slanted panels, no tile: fewer draws than the page it replaces.
using UnityEngine;

public sealed partial class MenuUI
{
    int dlArmed = -1; float dlArmedT;           // CANCEL tapped once on this item: tap again within 3 s
    int dlKickN = -1; string dlKick = "";

    // DebugShots menu=downloads rows=N: the page with N made-up items (saving, paused, saved, failed, waiting), which never run
    sealed class ShotDl : Downloads.Item
    {
        public override bool Ready(out string why) { why = note; return false; }
        public override void Begin() { }
        public override void Step() { }
        public override void Hold() { }
        public override void Abort() { }
    }
    internal void ShotDownloads(int rows)
    {
        string[] where = { "GREENWOOD", "PARKSIDE", "THUNDER HILLS", "AIRFIELD", "RED HILL", "GOLD VALLEY" };
        string[] det = { "TV cameras  \u00b7  HUD on  \u00b7  sound  \u00b7  6:01", "Chase camera  \u00b7  HUD off  \u00b7  sound  \u00b7  4:12", "TV cameras  \u00b7  HUD on  \u00b7  sound  \u00b7  12:40", "Cockpit  \u00b7  HUD on  \u00b7  sound  \u00b7  3:36", "TV cameras  \u00b7  HUD off  \u00b7  sound  \u00b7  8:05", "Chase camera  \u00b7  HUD on  \u00b7  sound  \u00b7  5:20" };
        for (int i = 0; i < rows; i++)
        {
            var it = new ShotDl { id = 9000 + i, kind = "VIDEO", title = where[i % where.Length] + "  \u00b7  RACE VIDEO", detail = det[i % det.Length] };
            switch (i % 5)
            {
                case 0: it.state = Downloads.State.Running; it.Started = true; it.progress = 0.37f; it.note = "37%  \u00b7  about 1:20 left"; break;
                case 1: it.state = Downloads.State.Paused; it.held = true; it.progress = 0.12f; it.note = "Paused"; break;
                case 2: it.state = Downloads.State.Done; it.progress = 1f; it.seen = true; it.note = "Saved to Gallery  \u00b7  Movies \u203a REAL GRID GP"; break;
                case 3: it.state = Downloads.State.Failed; it.seen = true; it.note = "The video could not be saved"; break;
                default: it.state = Downloads.State.Queued; it.note = "Waiting for your other video"; break;
            }
            Downloads.All.Add(it);
        }
        Downloads.Changed();
        GoPage(Page.Downloads);
    }

    // the in-game updater was taken out (Adi, Dec 20): an APK it had downloaded may still be in the cache, deleted once a launch
    static bool updCleaned;
    static void UpdateCleanup()
    {
        if (updCleaned) return;
        updCleaned = true;
        if (Application.platform != RuntimePlatform.Android) return;
        try { string p = System.IO.Path.Combine(Application.temporaryCachePath, "update.apk"); if (System.IO.File.Exists(p)) System.IO.File.Delete(p); }
        catch (System.Exception) { }
    }

    // part n of the page comes in after the ones before it: slow enough to be felt (the family's pace, EarthHome.cs)
    static float DlIn(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    void DrawDownloadsPage()
    {
        var f = Masthead(UiKit.NavDownloads);
        float since = UiKit.Since(KeyNav);
        earth.Backdrop(f, since, !CarModel.LowDetail);
        if (since < 2.6f) UiKit.Busy(0.1f);
        float x0 = f.x0 + U(14), x1 = f.x1 - U(14), W = x1 - x0, top = f.safe.y;
        bool paint = Event.current.type == EventType.Repaint;
        var all = Downloads.All;
        int pending = Downloads.Pending;

        // ---- the bottom row's place is fixed; the plate takes what is between it and the heading
        float bh = U(52), by = f.bottom - U(38) - bh, sq = U(44);
        float cy0 = top + U(98), cy1 = by - U(10), rowH = U(48);
        int fit = Mathf.Max(1, (int)((cy1 - cy0 + 0.5f) / rowH));
        if (pending != dlKickN)
        {
            dlKickN = pending;
            dlKick = pending == 0 ? "Saved in the background" : pending == 1 ? "1 saving" : pending + " saving";
        }
        const string DlWhere = "Videos go to your Gallery  \u203a  Movies  \u203a  REAL GRID GP";
        string dlCount = HudNum.Int(all.Count), dlWord = all.Count == 1 ? "download" : "downloads";   // (a kept string per number: nothing is built here)
        string dlMore = all.Count > fit ? "More below: clear the finished ones to see them" : "They pause while you race";

        // ---- the heading: the title, how many are saving beside it, where the videos go on the right
        float e0 = DlIn(since, 0);
        UiKit.PushAlpha(e0);
        float hy = top + U(64) + (1f - e0) * U(10);
        float tw0 = UiKit.Width("DOWNLOADS", UiKit.HeavyItalic, 22f);
        UiKit.Text(new Rect(x0 - U(1), hy, tw0 + U(8), U(28)), "DOWNLOADS", UiKit.HeavyItalic, 22f, UiKit.Fg);
        UiKit.Text(new Rect(x0 + tw0 + U(14), hy + U(5), U(200), U(20)), dlKick, UiKit.Semi, 10.5f, UiKit.InkSub);
        float ww = Mathf.Max(U(60), x1 - (x0 + tw0 + U(14) + U(150)));
        UiKit.Text(new Rect(x1 - ww, hy + U(5), ww, U(20)), DlWhere, UiKit.Semi, UiKit.Fit(DlWhere, UiKit.Semi, 10.5f, ww, 7.5f), UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.PopAlpha();

        // ---- the plate and its rows (what fits, in the order they save)
        float e1 = DlIn(since, 1);
        UiKit.PushAlpha(e1);
        var plate = UiKit.Rise(new Rect(x0, cy0, W, cy1 - cy0), e1, 14f);
        if (paint) { UiKit.Shadow(plate, 0f, 10f, 0.45f, 5f); EarthHome.Plate(plate); }
        if (all.Count == 0)
        {
            UiKit.Text(new Rect(plate.x, plate.center.y - U(24), W, U(24)), "NOTHING HERE YET", UiKit.HeavyItalic, 15f, UiKit.InkSub, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(plate.x, plate.center.y + U(2), W, U(18)), "Videos you save from Watch race show here", UiKit.Semi, 10.5f, UiKit.InkSub, TextAnchor.MiddleCenter);
        }
        UiKit.PopAlpha();
        int shown = Mathf.Min(all.Count, fit);
        for (int i = 0; i < shown; i++)
        {
            var it = all[i];
            float ei = DlIn(since, 2 + i);
            UiKit.PushAlpha(ei);
            var row = UiKit.Rise(new Rect(x0, cy0 + i * rowH, W, rowH), ei, 10f);
            if (paint && i > 0) UiKit.Hair(row.x + U(16), row.xMax - U(16), row.y, UiKit.A(Color.white, 0.07f));
            bool changed = DownloadRow(row, it);
            UiKit.PopAlpha();
            if (changed) break; // (the list changed under the tap)
            if (paint && it.Finished && !it.seen) { it.seen = true; Downloads.Changed(); }
        }

        // ---- the bottom row: back in its fixed place, how many, clear the finished ones
        float eb = DlIn(since, 6);
        UiKit.PushAlpha(eb);
        float sy = by + (bh - sq) * 0.5f;
        if (EarthHome.Square(new Rect(x0, sy, sq, sq), UiKit.IconBack)) Back();
        float nx = x0 + sq + U(14), nw = UiKit.Width(dlCount, UiKit.HeavyItalic, 18f);
        UiKit.Text(new Rect(nx, sy, nw + U(6), sq), dlCount, UiKit.HeavyItalic, 18f, UiKit.Fg);
        float wx = nx + nw + U(8), wordW = UiKit.Width(dlWord, UiKit.Semi, 11.5f);
        UiKit.Text(new Rect(wx, sy, wordW + U(6), sq), dlWord, UiKit.Semi, 11.5f, UiKit.Fg);
        bool anyDone = all.Count > pending;
        float cw = anyDone ? UiKit.Width("Clear finished", UiKit.Semi, 10.5f) + U(28) : 0f;
        float mx = wx + wordW + U(18), mw = x1 - cw - U(14) - mx;
        if (mw > U(40)) UiKit.Text(new Rect(mx, sy, mw, sq), dlMore, UiKit.Semi, UiKit.Fit(dlMore, UiKit.Semi, 10.5f, mw, 7.5f), UiKit.InkSub);
        if (anyDone && DlButton(new Rect(x1 - cw, by + (bh - U(30)) * 0.5f, cw, U(30)), "Clear finished", false, true)) Downloads.ClearFinished();
        UiKit.PopAlpha();
    }

    // a quiet text button of the list: a darker inset on the plate (plate: on the page itself it is a plate), the team
    // colour while it is armed. True when tapped.
    static bool DlButton(Rect r, string label, bool armed = false, bool plate = false)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type == EventType.Repaint)
        {
            if (armed) UiKit.Rect(r, Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), p));
            else if (plate) { UiKit.Rect(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p)); UiKit.Rect(new Rect(r.x, r.y, r.width, UiKit.HairPx), UiKit.A(Color.white, 0.12f)); }
            else UiKit.Rect(r, UiKit.A(Color.black, 0.30f - 0.12f * p));
            UiKit.Text(r, label, UiKit.Semi, 10.5f, armed ? UiKit.OnColor(UiKit.Team) : Color.Lerp(UiKit.InkSoft, UiKit.Fg, p), TextAnchor.MiddleCenter);
        }
        return hit;
    }

    // one item; true when a tap changed the list (stop drawing it this pass)
    bool DownloadRow(Rect r, Downloads.Item it)
    {
        bool fin = it.Finished, run = it.state == Downloads.State.Running;
        bool waitsTap = !fin && (it.held || it.WantsTap);
        float pad = U(16), bh = U(30), bw = U(72), by = r.center.y - bh * 0.5f, xr = r.xMax - pad;
        bool changed = false;
        // ---- the buttons on the right
        if (fin)
        {
            var x = new Rect(xr - bh, by, bh, bh);
            bool rm = UiKit.Press(x, true, out float xp);
            if (Event.current.type == EventType.Repaint)
            {
                UiKit.Rect(x, UiKit.A(Color.black, 0.30f - 0.12f * xp));
                UiKit.Icon(UiKit.Scale(x, 0.4f), UiKit.IconClose, Color.Lerp(UiKit.InkSoft, UiKit.Fg, xp));
            }
            if (rm) { Downloads.Remove(it); return true; }
            xr = x.x - U(14);
        }
        else
        {
            bool armed = dlArmed == it.id && Time.unscaledTime - dlArmedT < 3f;
            if (armed) UiKit.Busy(0.2f);   // (the armed look ends by itself after 3 s)
            var cancel = new Rect(xr - bw, by, bw, bh);
            if (DlButton(cancel, armed ? "Sure?" : "Cancel", armed))
            {
                if (armed) { dlArmed = -1; Downloads.Cancel(it); changed = true; }
                else { dlArmed = it.id; dlArmedT = Time.unscaledTime; }
            }
            var pr = new Rect(cancel.x - bw, by, bw, bh);
            if (!changed && it.CanHold && DlButton(pr, waitsTap ? "Resume" : "Pause"))
            {
                if (waitsTap) Downloads.Resume(it); else Downloads.Pause(it);
                changed = true;
            }
            xr = pr.x - U(14);
        }
        if (Event.current.type != EventType.Repaint) return changed;
        // ---- its status in a column: the words, and the bar under them while it is not finished
        float cw = Mathf.Min(U(190), r.width * 0.26f), cx = xr - cw;
        Font nf = run ? UiKit.Bold : UiKit.Semi;
        Color nc = it.state == Downloads.State.Failed ? UiKit.BadInk : run || it.state == Downloads.State.Done ? UiKit.Fg : UiKit.InkSub;
        if (fin) UiKit.Text(new Rect(cx, r.y, cw, r.height), it.note, nf, UiKit.Fit(it.note, nf, 10f, cw, 7f), nc, TextAnchor.MiddleRight);
        else
        {
            UiKit.Text(new Rect(cx, r.center.y - U(15), cw, U(15)), it.note, nf, UiKit.Fit(it.note, nf, 10f, cw, 7f), nc, TextAnchor.MiddleRight);
            UiKit.Meter(new Rect(cx, r.center.y + U(6), cw, Mathf.Max(2f, Mathf.Round(U(3f)))), it.progress, run ? UiKit.Team : UiKit.InkMuted);
        }
        // ---- what it is: its name, and under it the kind of thing
        float lx = r.x + pad, lw = Mathf.Max(U(60), cx - U(14) - lx);
        UiKit.Text(new Rect(lx, r.center.y - U(16), lw, U(17)), it.title, UiKit.Bold, UiKit.Fit(it.title, UiKit.Bold, 12f, lw, 8f), UiKit.Fg);
        UiKit.Text(new Rect(lx, r.center.y + U(2), lw, U(14)), it.detail, UiKit.Body, UiKit.Fit(it.detail, UiKit.Body, 9.2f, lw, 6.5f), UiKit.InkSub);
        return changed;
    }
}
