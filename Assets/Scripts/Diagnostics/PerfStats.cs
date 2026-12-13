// PerfStats.cs — debug-only render statistics overlay (Settings > GRAPHICS > "Render stats (debug)", or the WebGL shot
// mode parameter stats=1, which also logs one "PERF_STATS ..." console line per shot for Tools/PerfAudit/audit.py).
// Off by default; when off nothing here runs (no Update work, no OnGUI).
// What it shows (refreshed twice a second, memory every 5 s):
//  * the engine's own counters where the player has them (ProfilerRecorder: draw calls, batches, SetPass calls,
//    triangles; release players on most platforms report them, WebGL may not: then "n/a")
//  * our own counters, valid in every build: world renderers drawn now (Renderer.isVisible and not culled by the
//    sector sets) and their triangles; the same "before" (bounds in the camera frustum, ignoring the sector sets: what
//    Unity alone would draw, LOD culling aside); other renderers drawn (cars, people, sky); distinct materials and
//    shader variants (shader + keywords) among the drawn world renderers
//  * alpha-tested card overdraw: the area of the foliage / fence cards (SectorVisibility's 12 m clusters) projected
//    on the screen, in screens (1.0 = every pixel shaded once by a card), drawn and before; each cluster is tested
//    against the frustum, clipped to the screen rectangle and capped at 1 screen (near-plane / off-screen cards no
//    longer blow the sum up)
//  * sector: current sector / count, renderers hidden by the sets, average set size, the build time of the sets
//  * rlod: RibbonLod's far twins drawn now (road, verges, gravel, run-off strips), their triangles and the triangles
//    their fine tiles would have cost on top
//  * memory: textures (incl. runtime-generated: EnvTex atlases, photo textures, the model atlas, people, wheel), from
//    size, format and mips (x2 for the ones still readable: CPU copy), and meshes (vertex streams + indices, x2 readable)
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

public class PerfStats : MonoBehaviour
{
    static PerfStats inst;
    static bool show, log, noOverlay; static int showRead = -1;
    public static bool Show
    {
        get { if (showRead < 0) { showRead = 1; show = PlayerPrefs.GetInt("perfStats", 0) == 1; } return show; }
        set { show = value; showRead = 1; PlayerPrefs.SetInt("perfStats", value ? 1 : 0); if (value) Ensure(); }
    }

    // shot mode (DebugShots.Init): stats=1 shows the overlay and logs a line per shot
    internal static void FromQuery(Dictionary<string, string> q)
    {
        if (q == null || DebugShots.Get(q, "stats", "0") != "1") return;
        show = true; showRead = 1; log = true; Ensure();
        noOverlay = DebugShots.Get(q, "statsovl", "1") == "0"; // statsovl=0: log the lines, draw no overlay (its own cost out of the shot)
    }
    internal static void ShotLog(string label)
    {
        if (!log || inst == null) return;
        inst.Refresh(true);
        Debug.Log("PERF_STATS " + label + " " + inst.Line());
    }

    public static void Ensure()
    {
        if (inst != null || !Show) return;
        var go = new GameObject("PerfStats"); DontDestroyOnLoad(go);
        inst = go.AddComponent<PerfStats>();
        go.AddComponent<PerfLabEarly>(); go.AddComponent<PerfLabLate>(); // timings and A/B switches (PerfLab.cs)
    }

    ProfilerRecorder rDraw, rBatch, rSetPass, rTris;
    void OnEnable()
    {
        rDraw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        rBatch = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        rSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        rTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        PerfLab.StartRecorders();
    }
    void OnDisable() { rDraw.Dispose(); rBatch.Dispose(); rSetPass.Dispose(); rTris.Dispose(); PerfLab.StopRecorders(); }
    static string Rec(ProfilerRecorder r) => r.Valid && r.Count > 0 ? r.LastValue.ToString() : "n/a";

    // ---------------------------------------------------------------- counters
    int wDrawn, wBefore, wDraws, oDrawn, mats, variants; long wTris, wTrisBefore, oTris; float cardNow, cardBefore;
    float texMB, texGenMB, meshMB; int texCount, meshCount; float nextT, nextMem; string text = ""; int lines = 12;
    readonly Plane[] planes = new Plane[6];
    readonly HashSet<Material> matSet = new HashSet<Material>(); readonly HashSet<string> varSet = new HashSet<string>();
    readonly List<Material> matTmp = new List<Material>(8); readonly Dictionary<Material, string> varKey = new Dictionary<Material, string>(); // (lead, frame-time investigation: less garbage per refresh)
    readonly StringBuilder sb = new StringBuilder(768);
    // managed allocation per frame (standing rule: nothing allocated per frame): the heap's growth from the end of one refresh
    // to the start of the next (so PerfStats' own strings are left out), skipping a window with a garbage collection; the last
    // 8 windows (about 4 s). Boehm counts in 4 KB blocks, so it reads to about 100 B a frame over that span.
    long allocEnd = -1; int allocFrame, allocGc, allocI; readonly long[] allocB = new long[8]; readonly int[] allocF = new int[8];
    readonly Dictionary<string, long> otherTop = new Dictionary<string, long>();
    readonly long[] texTopB = new long[4]; readonly string[] texTopN = new string[4]; readonly long[] meshTopB = new long[4]; readonly string[] meshTopN = new string[4]; float meshRdMB; // (debug overlay: biggest meshes, * = CPU copy kept)
    // where the drawn world triangles are: by distance from the camera (box to eye) and outside the corridor (the box
    // is more than CorridorM from every centreline point: never near the racing surface); the biggest drawn groups
    const float CorridorM = 250f;
    const float ClusterHalf = 6f, ClusterR = 10.4f; // SectorVisibility card clusters: 12 m cubes
    readonly long[] distTris = new long[4]; long offCorTris; int offCorDrawn;
    int rlodDrawn; long rlodTris, rlodSaved; // RibbonLod far twins drawn now
    float[] corr; string[] group; SectorVisibility corrFor;
    readonly Dictionary<string, long> groupTris = new Dictionary<string, long>();
    readonly List<KeyValuePair<string, long>> topList = new List<KeyValuePair<string, long>>();
    void Corridor(SectorVisibility sv)
    {
        corrFor = sv; int n = sv.Rs.Length; corr = new float[n]; group = new string[n];
        var t = sv.TrackRef;
        for (int i = 0; i < n; i++)
        {
            var b = sv.Box[i]; float best = float.MaxValue;
            if (t != null)
                for (int k = 0; k < t.N; k += 4)
                {
                    float px = (float)t.pts[k].x, pz = (float)t.pts[k].y;
                    float dx = Mathf.Max(0f, Mathf.Max(b.min.x - px, px - b.max.x)), dz = Mathf.Max(0f, Mathf.Max(b.min.z - pz, pz - b.max.z));
                    float d = dx * dx + dz * dz; if (d < best) best = d;
                }
            corr[i] = Mathf.Sqrt(best);
            var r = sv.Rs[i]; string nm = r != null ? r.name : "?";
            int cut = nm.IndexOfAny(new[] { ' ', '#', '(' }); if (cut > 0) nm = nm.Substring(0, cut);
            var m = r != null ? r.sharedMaterial : null; group[i] = nm + (m != null && m.shader != null ? "/" + m.shader.name.Replace("F2/", "") : "");
        }
    }

    void Update()
    {
        if (!Show) return;
        if (Time.unscaledTime >= nextT) Refresh(false);
    }

    void Refresh(bool full)
    {
        long hu = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); int fc = Time.frameCount;
        if (allocEnd >= 0 && System.GC.CollectionCount(0) == allocGc && fc > allocFrame && hu >= allocEnd)
        { allocB[allocI] = hu - allocEnd; allocF[allocI] = fc - allocFrame; allocI = (allocI + 1) & 7; }
        nextT = Time.unscaledTime + 0.5f;
        var cam = Camera.main; var sv = SectorVisibility.Cur;
        otherTop.Clear();
        wDrawn = wBefore = wDraws = oDrawn = 0; wTris = wTrisBefore = oTris = 0; cardNow = cardBefore = 0f;
        matSet.Clear(); varSet.Clear();
        for (int k = 0; k < distTris.Length; k++) distTris[k] = 0; offCorTris = 0; offCorDrawn = 0; groupTris.Clear();
        rlodDrawn = 0; rlodTris = rlodSaved = 0;
        if (cam != null && sv != null)
        {
            if (corrFor != sv || corr == null || corr.Length != sv.Rs.Length) Corridor(sv);
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            float f = Screen.height / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)), scr = (float)Screen.width * Screen.height;
            var cp = cam.transform.position; var fw = cam.transform.forward; var rt = cam.transform.right; var up = cam.transform.up;
            for (int i = 0; i < sv.Rs.Length; i++)
            {
                var r = sv.Rs[i]; if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                bool inF = GeometryUtility.TestPlanesAABB(planes, sv.Box[i]);
                bool drawn = r.isVisible && !r.forceRenderingOff;
                int twin = i < sv.TwinFine.Length ? sv.TwinFine[i] : 0; // (a far twin: only its fine tile counts "before")
                bool before = drawn || (inF && r.forceRenderingOff && twin == 0);
                if (!before) continue;
                float card = 0f;
                if (sv.Alpha[i])
                    for (int c = sv.CardStart[i], e = c + sv.CardCount[i]; c < e; c++)
                    {
                        var q = sv.Cards[c]; var d = new Vector3(q.x, q.y, q.z) - cp; float z = Vector3.Dot(d, fw);
                        // the 12 m cluster as a sphere (r 10.4 m) against the frustum: behind the camera or off-screen = 0
                        if (z < -ClusterR || z > cam.farClipPlane + ClusterR) continue;
                        bool outF = false;
                        for (int k = 0; k < 6; k++) if (planes[k].GetDistanceToPoint(cp + d) < -ClusterR) { outF = true; break; }
                        if (outF) continue;
                        // project the cluster's square (12 m side) at no less than its half size (camera inside or near it)
                        // and clip it to the screen rectangle: only the visible fraction of the card area counts
                        float zc = Mathf.Max(z, ClusterHalf), px = f / zc, hs = ClusterHalf * px;
                        float sx = Screen.width * 0.5f + Vector3.Dot(d, rt) * px, sy = Screen.height * 0.5f + Vector3.Dot(d, up) * px;
                        float vx = Mathf.Min(sx + hs, Screen.width) - Mathf.Max(sx - hs, 0f), vy = Mathf.Min(sy + hs, Screen.height) - Mathf.Max(sy - hs, 0f);
                        if (vx <= 0f || vy <= 0f) continue;
                        float frac = vx * vy / (4f * hs * hs);
                        // (cards at random angles: about half their area faces the camera); one cluster covers at most 1 screen
                        card += Mathf.Min(0.5f * q.w * px * px * frac, scr);
                    }
                wBefore++; wTrisBefore += sv.Tris[i]; cardBefore += card;
                if (!drawn) continue;
                wDrawn++; wTris += sv.Tris[i]; cardNow += card;
                if (twin > 0) { rlodDrawn++; rlodTris += sv.Tris[i]; rlodSaved += twin - sv.Tris[i]; }
                float dc = Mathf.Sqrt(sv.Box[i].SqrDistance(cp));
                distTris[dc < 150f ? 0 : dc < 400f ? 1 : dc < 1000f ? 2 : 3] += sv.Tris[i];
                if (corr[i] > CorridorM) { offCorTris += sv.Tris[i]; offCorDrawn++; }
                groupTris.TryGetValue(group[i], out long gt); groupTris[group[i]] = gt + sv.Tris[i];
                r.GetSharedMaterials(matTmp); wDraws += matTmp.Count; // (sharedMaterials made an array per renderer)
                for (int mi = 0; mi < matTmp.Count; mi++)
                {
                    var m = matTmp[mi];
                    if (m == null || !matSet.Add(m) || m.shader == null) continue;
                    if (!varKey.TryGetValue(m, out var vk)) { vk = m.shader.name + "|" + string.Join(" ", m.shaderKeywords); varKey[m] = vk; } // once per material, not per refresh
                    varSet.Add(vk);
                }
            }
            cardNow /= scr; cardBefore /= scr;
        }
        mats = matSet.Count; variants = varSet.Count;
        // everything else that is drawn (cars, people, sky, HUD-free 3D)
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.isVisible || r.forceRenderingOff || (sv != null && r is MeshRenderer && r.transform.IsChildOf(sv.transform))) continue;
            oDrawn++;
            Mesh m = r is SkinnedMeshRenderer smr ? smr.sharedMesh : (r is MeshRenderer && !r.isPartOfStaticBatch ? r.GetComponent<MeshFilter>()?.sharedMesh : null);
            long rt = 0;
            if (m != null) for (int s = 0; s < m.subMeshCount; s++) rt += m.GetIndexCount(s) / 3;
            oTris += rt;
            // the biggest "other" renderers, by root object (debug overlay only: names the triangle spenders)
            if (rt > 0)
            {
                string key = r.transform.root.name + "/" + r.name;
                otherTop.TryGetValue(key, out long ot); otherTop[key] = ot + rt;
            }
        }
        if (full || Time.unscaledTime >= nextMem) { nextMem = Time.unscaledTime + 5f; Memory(); }
        text = Line().Replace("  ", "\n");
        lines = 1; for (int k = 0; k < text.Length; k++) if (text[k] == '\n') lines++;
        allocEnd = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); allocFrame = Time.frameCount; allocGc = System.GC.CollectionCount(0);
    }

    void Memory()
    {
        long tex = 0, gen = 0, mesh = 0, meshRd = 0; texCount = meshCount = 0; for (int q = 0; q < 4; q++) { meshTopB[q] = 0; meshTopN[q] = ""; texTopB[q] = 0; texTopN[q] = ""; }
        foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
        {
            long b = 0; int w = t.width, h = t.height; var fmt = t.graphicsFormat;
            uint bw = GraphicsFormatUtility.GetBlockWidth(fmt), bh = GraphicsFormatUtility.GetBlockHeight(fmt), bs = GraphicsFormatUtility.GetBlockSize(fmt);
            for (int m = 0; m < t.mipmapCount; m++) { b += (long)((Mathf.Max(1, w >> m) + bw - 1) / bw) * ((Mathf.Max(1, h >> m) + bh - 1) / bh) * bs; }
            if (t.isReadable) b *= 2;
            tex += b; texCount++;
            if (!IsAsset(t))
            {
                gen += b;
                for (int q = 0; q < 4; q++) if (b > texTopB[q]) { for (int r = 3; r > q; r--) { texTopB[r] = texTopB[r - 1]; texTopN[r] = texTopN[r - 1]; } texTopB[q] = b; texTopN[q] = t.name + ":" + t.format + (t.isReadable ? "*" : ""); break; }
            }
        }
        foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
        {
            long b = 0;
            for (int s = 0; s < m.vertexBufferCount; s++) b += (long)m.vertexCount * m.GetVertexBufferStride(s);
            long idx = 0; for (int s = 0; s < m.subMeshCount; s++) idx += m.GetIndexCount(s);
            b += idx * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);
            if (m.isReadable) { b *= 2; meshRd += b; }
            mesh += b; meshCount++;
            for (int q = 0; q < 4; q++) if (b > meshTopB[q]) { for (int r = 3; r > q; r--) { meshTopB[r] = meshTopB[r - 1]; meshTopN[r] = meshTopN[r - 1]; } meshTopB[q] = b; meshTopN[q] = m.name + (m.isReadable ? "*" : ""); break; }
        }
        texMB = tex / 1048576f; texGenMB = gen / 1048576f; meshMB = mesh / 1048576f; meshRdMB = meshRd / 1048576f;
    }
    // textures made at run time have no asset behind them (loaded assets have positive instance ids, run-time objects negative)
    static bool IsAsset(Object o) => o.GetInstanceID() > 0;

    string Line()
    {
        var sv = SectorVisibility.Cur;
        sb.Clear();
        sb.Append("gpu draws=").Append(Rec(rDraw)).Append(" batches=").Append(Rec(rBatch)).Append(" setpass=").Append(Rec(rSetPass)).Append(" tris=").Append(Rec(rTris));
        sb.Append("  world drawn=").Append(wDrawn).Append(" draws=").Append(wDraws).Append(" tris=").Append(wTris);
        sb.Append("  before drawn=").Append(wBefore).Append(" tris=").Append(wTrisBefore);
        sb.Append("  other drawn=").Append(oDrawn).Append(" tris=").Append(oTris);
        if (otherTop.Count > 0)
        {
            // top 6 other renderers by triangles (name with no spaces, so audit.py's key=value parsing keeps it)
            sb.Append("  otop");
            var used = new HashSet<string>();
            for (int n = 0; n < 6; n++)
            {
                string best = null; long bt = 0;
                foreach (var kv in otherTop) if (kv.Value > bt && !used.Contains(kv.Key)) { best = kv.Key; bt = kv.Value; }
                if (best == null) break;
                used.Add(best);
                sb.Append(' ').Append(best.Replace(' ', '_').Replace('=', '-')).Append('=').Append(bt);
            }
        }
        sb.Append("  inst draws=").Append(ModelInstancing.Draws).Append(" shown=").Append(ModelInstancing.Shown).Append('/').Append(ModelInstancing.Cur != null ? ModelInstancing.Count : 0).Append(" tris=").Append(ModelInstancing.Tris);
        sb.Append("  cards now=").Append(cardNow.ToString("0.00")).Append(" before=").Append(cardBefore.ToString("0.00"));
        sb.Append("  mats=").Append(mats).Append(" variants=").Append(variants);
        if (sv != null)
            sb.Append("  sector=").Append(sv.Bypass ? "all" : sv.Sector.ToString()).Append('/').Append(sv.Sectors).Append(" hidden=").Append(sv.Hidden).Append('/').Append(sv.Rs.Length)
              .Append(" avgset=").Append(sv.AvgSet).Append(" occ=").Append(sv.Occlusion ? 1 : 0).Append(" build=").Append(sv.BuildMs.ToString("0")).Append("ms split=").Append(sv.SplitFrom).Append("->").Append(sv.SplitInto);
        sb.Append("  rlod drawn=").Append(rlodDrawn).Append(" tris=").Append(rlodTris).Append(" saved=").Append(rlodSaved);
        sb.Append("  tex=").Append(texMB.ToString("0.0")).Append("MB (runtime ").Append(texGenMB.ToString("0.0")).Append(") n=").Append(texCount).Append(" ttop");
        for (int q = 0; q < 4; q++) if (texTopB[q] > 0) sb.Append(' ').Append(texTopN[q]).Append('=').Append((texTopB[q] / 1048576f).ToString("0.0"));
        sb.Append(" mesh=").Append(meshMB.ToString("0.0")).Append("MB n=").Append(meshCount).Append(" readable=").Append(meshRdMB.ToString("0.0")).Append("MB mtop");
        for (int q = 0; q < 4; q++) if (meshTopB[q] > 0) sb.Append(' ').Append(meshTopN[q]).Append('=').Append((meshTopB[q] / 1048576f).ToString("0.0"));
        sb.Append("  fps=").Append((1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)).ToString("0"));
        // managed heap in use / reserved (MB) and garbage collections so far: a UI that allocates per frame shows as a
        // climbing gcs count between shots (Performance lane, UI checks)
        sb.Append("  heap=").Append((UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576f).ToString("0.0")).Append('/')
          .Append((UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / 1048576f).ToString("0.0")).Append("MB gcs=").Append(System.GC.CollectionCount(0));
        long ab = 0; int af = 0; for (int k = 0; k < 8; k++) { ab += allocB[k]; af += allocF[k]; }
        sb.Append(" alloc=").Append(af > 0 ? (ab / af).ToString() : "n/a").Append("B/f upd=").Append(PerfLab.PhAllocB[0]).Append(" co=").Append(PerfLab.PhAllocB[1]).Append(" late=").Append(PerfLab.PhAllocB[2])
          .Append(" rnd=").Append(PerfLab.PhAllocB[3]).Append(" gui=").Append(PerfLab.PhAllocB[4]).Append(" gmui=").Append(PerfLab.GmGuiAllocB);
        // frame timing (PerfLab.cs): Unity's CPU / main / render thread / GPU ms, and our own script brackets
        sb.Append("  ms cpu=").Append(Ms(PerfLab.CpuMs)).Append(" main=").Append(Ms(PerfLab.MainMs)).Append(" render=").Append(Ms(PerfLab.RenderMs)).Append(" gpu=").Append(Ms(PerfLab.GpuMs));
        sb.Append("  scripts update=").Append(Ms(PerfLab.UpdateMs)).Append(" ongui=").Append(Ms(PerfLab.GuiMs));
        if (PerfLab.HasPhys) sb.Append(" physics=").Append(Ms(PerfLab.PhysMs));
        if (PerfLab.HasGmGui) sb.Append(" hud=").Append(Ms(PerfLab.GmGuiMs));
        sb.Append("  screen res=").Append(Screen.width).Append('x').Append(Screen.height).Append(" base=").Append(RenderScale.Scale.ToString("0.00"))
          .Append(" native=").Append(RenderScale.NativeW > 0 ? RenderScale.NativeW : Screen.currentResolution.width).Append('x').Append(RenderScale.NativeH > 0 ? RenderScale.NativeH : Screen.currentResolution.height)
          .Append(" msaa=").Append(QualitySettings.antiAliasing).Append(" shadows=").Append(QualitySettings.shadows == ShadowQuality.Disable ? 0 : 1)
          .Append(" vsync=").Append(QualitySettings.vSyncCount).Append(" target=").Append(Application.targetFrameRate)
          .Append(" api=").Append(SystemInfo.graphicsDeviceType.ToString());
        // where the drawn world triangles are (by distance from the camera, and outside the track corridor)
        sb.Append("  wdist <150=").Append(distTris[0]).Append(" <400=").Append(distTris[1]).Append(" <1000=").Append(distTris[2]).Append(" far=").Append(distTris[3])
          .Append(" offcorridor=").Append(offCorTris).Append(" n=").Append(offCorDrawn);
        topList.Clear(); foreach (var kv in groupTris) topList.Add(kv);
        topList.Sort((a, b) => b.Value.CompareTo(a.Value));
        sb.Append("  top");
        for (int k = 0; k < topList.Count && k < 6; k++) sb.Append(' ').Append(topList[k].Key.Replace(' ', '_')).Append('=').Append(topList[k].Value);
        return sb.ToString();
    }

    static string Ms(float v) => v < 0f ? "n/a" : v.ToString("0.0");

    GUIStyle style, btn;
    void OnGUI()
    {
        if (!Show) return;
        if (Event.current.type != EventType.Repaint) { if (!log) Lab(); return; }
        if (noOverlay) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(11, Screen.height / 60), wordWrap = false };
        style.fontSize = Mathf.Max(11, Screen.height / 60);
        float w = Screen.height * 0.75f, h = style.fontSize * 1.35f * lines;
        GUI.depth = -100;
        var c = GUI.color; GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(new Rect(4, Screen.height * 0.18f, w, h), Texture2D.whiteTexture); GUI.color = c;
        GUI.Label(new Rect(10, Screen.height * 0.18f + 4, w - 12, h - 8), text, style);
        if (!log) Lab();
    }

    // PerfLab's one-tap A/B switches, in two rows under the overlay (green = on, red = switched off)
    void Lab()
    {
        if (style == null) return;
        if (btn == null) btn = new GUIStyle(GUI.skin.button);
        btn.fontSize = Mathf.Max(11, Screen.height / 48);
        float bw = Screen.height * 0.16f, bh = Screen.height * 0.07f, x0 = 4, y0 = Screen.height * 0.18f + style.fontSize * 1.35f * lines + 6;
        var c = GUI.backgroundColor;
        for (int i = 0; i < PerfLab.Names.Length; i++)
        {
            int row = i / 6, col = i % 6;
            GUI.backgroundColor = PerfLab.Get(i) ? new Color(0.3f, 0.8f, 0.4f) : new Color(0.95f, 0.3f, 0.25f);
            if (GUI.Button(new Rect(x0 + col * (bw + 4), y0 + row * (bh + 4), bw, bh), PerfLab.Caption(i), btn)) PerfLab.Toggle(i);
        }
        GUI.backgroundColor = c;
    }
}
