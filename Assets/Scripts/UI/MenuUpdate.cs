// MenuUpdate.cs — the game updates itself (Adi, Dec 19: "download game once and see the updates ... in the game itself?
// Instead of again deleting it and reinstalling it"; "Update available" button: "Yeah, that would be great").
//  * Android test builds only. The cloud build stamps its run number as the version (BuildScript reads f2build.txt;
//    Application.version is "0.1.<run>") and publishes the same number as build.txt beside the APK on the "latest"
//    release. A Play build, a laptop build or the web has no number (0): it never asks.
//  * Once a launch, on the first Home: one small request (build.txt, a few bytes, 10 s timeout). Offline or any error:
//    nothing shows. Nothing of this runs in a race.
//  * Newer: an UPDATE button left of the Downloads button. Tapping it adds a Downloads item (the APK, saved in the
//    game's cache folder): it downloads on the menu pages only, pauses while you race and carries on from where it
//    stopped (a Range request), and the Downloads page shows its progress. Done: Android's installer opens
//    (Plugins/Android/F2Update.androidlib: a FileProvider); every APK is signed with the same key (build.yml), so it
//    installs over this one and the saves stay. The file is deleted on the next launch.
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public sealed partial class MenuUI
{
    const string UpdBase = "https://github.com/adiachar/F2Racing/releases/download/latest/";
    static int updLocal = -1, updRemote;          // updLocal -1: not asked yet this launch; 0: never asks
    static UnityWebRequest updAsk;
    static UpdateItem updItem;
    static string updPath;
    static string updLabel = "";
    static int updLabelKey = -99;

    static string UpdApk => updPath ?? (updPath = Path.Combine(Application.temporaryCachePath, "update.apk"));
    static bool UpdateShown => updLocal > 0 && updRemote > updLocal;

    // this build's run number: "0.1.<run>" (0 without one)
    static int LocalBuild()
    {
        string v = Application.version; int dot = v.LastIndexOf('.');
        return dot >= 0 && int.TryParse(v.Substring(dot + 1), out int n) ? n : 0;
    }

    // every Home frame: one test once asked
    static void UpdateTick()
    {
        if (updLocal == -1)
        {
            updLocal = 0;
            var q = DebugShots.Query();
            if (q != null && DebugShots.Get(q, "upd", "0") != "0") { updLocal = 1; updRemote = 2; return; }   // preview shots: the button as it shows
            if (Application.platform != RuntimePlatform.Android) return;
            updLocal = LocalBuild();
            if (updLocal <= 0) return;
            try { if (File.Exists(UpdApk)) File.Delete(UpdApk); } catch (System.Exception) { }   // the last update, installed (or not)
            updAsk = UnityWebRequest.Get(UpdBase + "build.txt");
            updAsk.timeout = 10;
            updAsk.SendWebRequest();
            return;
        }
        if (updAsk != null && updAsk.isDone)
        {
            if (updAsk.result == UnityWebRequest.Result.Success && int.TryParse(updAsk.downloadHandler.text.Trim(), out int n)) updRemote = n;
            updAsk.Dispose(); updAsk = null;
        }
    }

    // the button left of the Downloads button (Home only): NEW UPDATE, then UPDATING n%, then INSTALL UPDATE
    void UpdateButton(UiKit.Frame f)
    {
        UpdateTick();
        if (!UpdateShown) return;
        var it = updItem;
        int key = it == null || it.state == Downloads.State.Failed || it.state == Downloads.State.Cancelled ? -1
                : it.state == Downloads.State.Done ? 101 : Mathf.Clamp((int)(it.progress * 100f), 0, 100);
        if (key != updLabelKey) { updLabelKey = key; updLabel = key == -1 ? "NEW UPDATE" : key == 101 ? "INSTALL UPDATE" : "UPDATING " + key + "%"; }
        float h = U(30), cy = f.safe.y + U(28), size = 9.5f;
        float w = UiKit.Width(updLabel, UiKit.HeavyItalic, size) + U(40) + UiKit.SlantW(h);
        float xr = UiKit.DownloadsLeft(f) - U(10);
        if (xr - w < f.x0 + RggLogo.SymbolWidth(U(21f)) + U(12)) return;   // no room (a narrow screen): the Downloads page still has it
        var r = new Rect(xr - w, cy - h * 0.5f, w, h);
        bool hit = UiKit.Press(r, true, out float pd);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Slant(r, Color.Lerp(UiKit.Team, Color.black, 0.25f * pd));
            if (key >= 0 && key <= 100) UiKit.Slant(new Rect(r.x, r.y, Mathf.Max(h, r.width * key * 0.01f), r.height), Color.Lerp(UiKit.Team, Color.white, 0.18f));
            Color fg = UiKit.OnColor(UiKit.Team);
            float sk = UiKit.SlantW(h), ix = r.x + sk * 0.5f + U(12), s = U(10);
            UiKit.Icon(new Rect(ix, r.center.y - s * 0.5f, s, s), UiKit.IconDown, fg);
            UiKit.Text(new Rect(ix + s + U(6), r.y, r.xMax - ix - s - U(6), r.height), updLabel, UiKit.HeavyItalic, size, fg, TextAnchor.MiddleLeft);
        }
        if (!hit) return;
        if (key == 101) { UpdateInstall(); return; }
        if (key == -1) { updItem = new UpdateItem(this, updRemote); Downloads.Add(updItem); }
        GoPage(Page.Downloads);
    }

    // Android's installer for the downloaded APK (it installs over this game; the saves stay)
    static bool UpdateInstall()
    {
        if (Application.platform != RuntimePlatform.Android || !File.Exists(UpdApk)) return false;
        PlayerPrefs.Save();
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var upd = new AndroidJavaClass("com.adiachar.f2update.F2Update"))
                return upd.CallStatic<bool>("install", act, UpdApk);
        }
        catch (System.Exception e) { Debug.LogWarning("[F2] update install: " + e.Message); return false; }
    }

    // a Downloads row for the update (the Downloads page shows INSTALL once it is done: MenuDownloads.cs)
    sealed class UpdateItem : Downloads.Item
    {
        readonly MenuUI ui;
        UnityWebRequest req;
        long have, total; int pct = -1; bool restarted;

        public UpdateItem(MenuUI ui, int build)
        {
            this.ui = ui; kind = "UPDATE"; title = "GAME UPDATE";
            detail = "Build " + build + "  \u00b7  installs over this one, your progress stays";
            note = "Waiting";
        }

        public override bool Ready(out string why)
        {
            why = null;
            if (!ui.Showing || ui.page == Page.Loading) { why = "Paused while you race"; return false; }
            return true;
        }

        public override void Begin()
        {
            have = 0;
            try { if (File.Exists(UpdApk)) have = new FileInfo(UpdApk).Length; } catch (System.Exception) { have = 0; }
            req = new UnityWebRequest(UpdBase + "F2Racing.apk", UnityWebRequest.kHttpVerbGET, new DownloadHandlerFile(UpdApk, have > 0) { removeFileOnAbort = false }, null);
            if (have > 0) req.SetRequestHeader("Range", "bytes=" + have + "-");
            req.SendWebRequest();
            total = 0; pct = -1;
            note = have > 0 ? "Carrying on" : "Starting";
        }

        public override void Step()
        {
            if (!req.isDone)
            {
                if (total <= 0 && req.responseCode != 0)
                {
                    // the server sent the whole file again instead of the rest: start from nothing
                    if (have > 0 && req.responseCode == 200 && !restarted) { restarted = true; Drop(); Begin(); return; }
                    string cl = req.GetResponseHeader("Content-Length");
                    if (!string.IsNullOrEmpty(cl) && long.TryParse(cl, out long n)) total = (req.responseCode == 206 ? have : 0) + n;
                    if (total <= 0) total = -1;   // (no length: asked once)
                }
                long got = (req.responseCode == 206 ? have : 0) + (long)req.downloadedBytes;
                progress = total > 0 ? Mathf.Clamp01(got / (float)total) : 0f;
                int p = (int)(progress * 100f);
                if (p != pct) { pct = p; note = total > 0 ? p + "%  \u00b7  " + (got >> 20) + " of " + (total >> 20) + " MB" : (got >> 20) + " MB"; }
                return;
            }
            bool ok = req.result == UnityWebRequest.Result.Success && (req.responseCode == 200 || req.responseCode == 206);
            req.Dispose(); req = null;
            long size = 0;
            try { if (File.Exists(UpdApk)) size = new FileInfo(UpdApk).Length; } catch (System.Exception) { }
            if (ok && size > (1 << 20) && (total <= 0 || size == total))
            {
                state = Downloads.State.Done; progress = 1f; note = "Downloaded  \u00b7  tap Install";
                UpdateInstall();
            }
            else
            {
                state = Downloads.State.Failed; note = "Couldn't download: check your connection, then tap Update again";
                try { if (File.Exists(UpdApk)) File.Delete(UpdApk); } catch (System.Exception) { }
            }
        }

        void Drop() { if (req != null) { req.Abort(); req.Dispose(); req = null; } try { if (File.Exists(UpdApk)) File.Delete(UpdApk); } catch (System.Exception) { } have = 0; }

        // paused: the part downloaded stays (the next Begin asks for the rest)
        public override void Hold() { if (req != null) { req.Abort(); req.Dispose(); req = null; } }
        public override void Abort() => Drop();
    }
}
