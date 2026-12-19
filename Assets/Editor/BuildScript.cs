// BuildScript.cs — called by the cloud build (GameCI: buildMethod BuildScript.Build).
// Creates everything the build needs from code, so the project never has to be opened in the Unity editor:
// an empty startup scene (the game builds itself at runtime), a base material that keeps the Standard
// shader in the build, the player settings for Android / WebGL, and MSAA in the quality levels.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildScript
{
    const string ScenePath = "Assets/Scenes/Main.unity";

    static string Arg(string name)
    {
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
        return null;
    }

    [MenuItem("F2/Prepare project")]
    public static void Prepare()
    {
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory("Assets/Resources");
        if (!File.Exists("Assets/Resources/Base.mat"))
        {
            var m = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, "Assets/Resources/Base.mat");
        }
        // materials that keep the shaders we create at runtime inside the build
        if (!File.Exists("Assets/Resources/Sky.mat"))
            AssetDatabase.CreateAsset(new Material(Shader.Find("Skybox/Procedural")), "Assets/Resources/Sky.mat");
        if (!File.Exists("Assets/Resources/Glow.mat"))
        {
            // Standard shader with emission switched on, so that shader variant is part of the build (brake lights)
            var g = new Material(Shader.Find("Standard"));
            g.EnableKeyword("_EMISSION"); g.SetColor("_EmissionColor", Color.red);
            g.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(g, "Assets/Resources/Glow.mat");
        }
        if (!File.Exists("Assets/Resources/Diffuse.mat"))
        {
            var sh = Shader.Find("Legacy Shaders/Diffuse");
            if (sh != null) AssetDatabase.CreateAsset(new Material(sh), "Assets/Resources/Diffuse.mat");
        }
        // GPU instancing variants: with the default "Strip Unused" instancing setting Unity keeps a shader's
        // INSTANCING_ON variants only if a material in the build has GPU instancing on. The game makes its materials at
        // runtime, so these two assets keep them: the instanced model trees (FoliageInst, ModelInstancing.cs) and the
        // rivals' shared car material (CarPaint, CarModel.CreateMergedRival) and the shared pit garages (PitGarage.cs),
        // and the garages' crews (PitGarage.InstMats: every bay's crew in one draw)
        foreach (var nm in new[] { "FoliageInst", "CarPaint", "PitGarage", "People/People2Crew", "People/PeopleCrew" })
        {
            string mp = "Assets/Resources/" + nm + "Instanced.mat";
            if (File.Exists(mp)) continue;
            var sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/" + nm + ".shader");
            if (sh != null) AssetDatabase.CreateAsset(new Material(sh) { enableInstancing = true }, mp);
        }
        if (!File.Exists("Assets/Resources/Shadow.mat"))
            AssetDatabase.CreateAsset(new Material(Shader.Find("Unlit/Transparent")), "Assets/Resources/Shadow.mat");
        // Fog variants (Dec 19): with the default "Automatic" fog stripping Unity keeps a shader's FOG_LINEAR variants
        // only if a scene in the build has fog on. The startup scene was empty with fog off, so every FOG_LINEAR variant
        // was stripped: no linear fog and no aerial haze (Grade.cginc F2Haze) in any build, though Sky.cs turns fog on.
        // Keep linear fog (the only mode the game uses), strip exp / exp2.
        var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (gs != null && gs.Length > 0 && gs[0] != null)
        {
            var so = new SerializedObject(gs[0]);
            var strip = so.FindProperty("m_FogStripping");
            if (strip != null)
            {
                strip.intValue = 1; // custom
                var p = so.FindProperty("m_FogKeepLinear"); if (p != null) p.boolValue = true;
                p = so.FindProperty("m_FogKeepExp"); if (p != null) p.boolValue = false;
                p = so.FindProperty("m_FogKeepExp2"); if (p != null) p.boolValue = false;
                so.ApplyModifiedProperties();
            }
            else Debug.LogWarning("BuildScript: GraphicsSettings m_FogStripping not found, fog variants may be stripped");
        }
        if (!File.Exists(ScenePath))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; // (also keeps the variants under "Automatic")
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        AssetDatabase.SaveAssets();
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        // App icon (Adi's pick, option A): one 1024 px picture, Unity scales it for every launcher size.
        AssetDatabase.ImportAsset("Assets/Icons/AppIcon.png", ImportAssetOptions.ForceSynchronousImport);
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/AppIcon.png");
        if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        else Debug.LogWarning("BuildScript: Assets/Icons/AppIcon.png not found, default icon kept");
        PlayerSettings.companyName = "adiachar";
        PlayerSettings.productName = "Real Grid GP";
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.colorSpace = ColorSpace.Linear;

        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.adiachar.realgridgp");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel23;
        // Android Frame Pacing (Swappy): frames are shown at even intervals, and on 90/120 Hz screens the display is
        // asked for a rate the 30/60 fps target divides into. Without it a 60 fps target on a 90 Hz panel alternates
        // 11 ms and 22 ms frames, which reads as a judder of everything on screen.
        PlayerSettings.Android.optimizedFramePacing = true;
        // Graphics APIs, explicitly (the same order Unity 6 picks by default, so a changed default can't move it): Vulkan
        // first, OpenGL ES 3 as the fallback for phones whose Vulkan driver Unity blocks. On Mali-G68 / G57 class GPUs
        // Vulkan has the lower CPU cost per draw call and is where dynamic resolution works (GameManagerPerf.DynResWorks).
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan, UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
        // a separate render thread (the main thread runs the 240 Hz physics); graphics jobs are left at Unity's default
        PlayerSettings.SetMobileMTRendering(NamedBuildTarget.Android, true);
        PlayerSettings.Android.androidIsGame = true; // Android knows it is a game (game modes, game turbo); appCategory=game is added by AndroidGameManifest.cs
        PlayerSettings.enableFrameTimingStats = true; // FrameTimingManager in release players (PerfLab GPU ms)
        // incremental GC: a collection is spread over several frames instead of one long pause (a hitch mid-corner)
        PlayerSettings.gcIncremental = true;
        // ASTC for any imported texture (the game makes its textures at runtime; Texture2D.Compress picks its own format)
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

        QualityLevels();

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
    }

    // The project uses the built-in render pipeline (no URP package), so MSAA is QualitySettings.antiAliasing.
    // Every quality level gets 4x, so whatever level a platform starts on, the screen buffer is created with MSAA
    // from the first frame; GameManager.ApplyGraphics then sets the per-level value (4x Medium/High, 2x Low).
    static void QualityLevels()
    {
        int keep = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.antiAliasing = 4;
        }
        QualitySettings.SetQualityLevel(keep, false);
    }

    // the first of these environment variables that is set (secrets never logged)
    static string Env(string a, string b) { string v = System.Environment.GetEnvironmentVariable(a); return string.IsNullOrEmpty(v) ? System.Environment.GetEnvironmentVariable(b) : v; }

    public static void Build()
    {
        Prepare();
        var target = EditorUserBuildSettings.activeBuildTarget;
        string path = Arg("-customBuildPath") ?? (target == BuildTarget.Android ? "build/Android/F2Racing.apk" : "build/" + target);
        // Google Play release: F2_AAB=1 builds a signed .aab (Play needs a bundle, not an APK). The upload key comes only
        // from environment variables (never stored in the repo): F2_KEYSTORE_PATH, F2_KEYSTORE_PASS, F2_KEY_ALIAS, F2_KEY_PASS;
        // F2_VERSION_CODE must go up with every upload to Play.
        // The Play workflow (.github/workflows/play.yml) uses GameCI's own names: ANDROID_EXPORT_TYPE=androidAppBundle,
        // ANDROID_KEYSTORE_NAME (GameCI writes the file from the secret into the project), ANDROID_KEYSTORE_PASS,
        // ANDROID_KEYALIAS_NAME, ANDROID_KEYALIAS_PASS, ANDROID_VERSION_CODE, ANDROID_TARGET_SDK_VERSION (AndroidApiLevel36).
        if (target == BuildTarget.Android && (System.Environment.GetEnvironmentVariable("F2_AAB") == "1" || System.Environment.GetEnvironmentVariable("ANDROID_EXPORT_TYPE") == "androidAppBundle"))
        {
            EditorUserBuildSettings.buildAppBundle = true;
            if (Arg("-customBuildPath") == null) path = "build/Android/F2Racing.aab";
            // the in-game updater (UI/MenuUpdate.cs) installs APKs: Play does not allow that, so its library stays out of a bundle
            if (AssetImporter.GetAtPath(UpdateLib) is PluginImporter upd) { upd.SetCompatibleWithAnyPlatform(false); upd.SetCompatibleWithPlatform(BuildTarget.Android, false); upd.SaveAndReimport(); Debug.Log("[F2] Play bundle: updater library left out"); }
            else Debug.LogWarning("[F2] Play bundle: " + UpdateLib + " has no plugin importer: check that the bundle has no REQUEST_INSTALL_PACKAGES");
            string ks = Env("F2_KEYSTORE_PATH", "ANDROID_KEYSTORE_NAME");
            if (string.IsNullOrEmpty(ks)) { Debug.LogError("[F2] F2_AAB=1 needs F2_KEYSTORE_PATH (upload keystore)"); EditorApplication.Exit(1); return; }
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = ks;
            PlayerSettings.Android.keystorePass = Env("F2_KEYSTORE_PASS", "ANDROID_KEYSTORE_PASS");
            PlayerSettings.Android.keyaliasName = Env("F2_KEY_ALIAS", "ANDROID_KEYALIAS_NAME");
            PlayerSettings.Android.keyaliasPass = Env("F2_KEY_PASS", "ANDROID_KEYALIAS_PASS");
            if (int.TryParse(Env("F2_VERSION_CODE", "ANDROID_VERSION_CODE"), out int vc) && vc > 0) PlayerSettings.Android.bundleVersionCode = vc;
            // Play needs a recent target API level (API 36 for new apps from Aug 31 2026): the workflow names it and GameCI
            // installs that SDK platform; without it, the newest installed platform
            string tsdk = System.Environment.GetEnvironmentVariable("ANDROID_TARGET_SDK_VERSION");
            if (!string.IsNullOrEmpty(tsdk) && tsdk.StartsWith("AndroidApiLevel") && int.TryParse(tsdk.Substring(15), out int api))
                PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)api;
            else PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            Debug.Log($"[F2] Play bundle: version code {PlayerSettings.Android.bundleVersionCode}, version {PlayerSettings.bundleVersion}, target SDK {(int)PlayerSettings.Android.targetSdkVersion}, keystore set {!string.IsNullOrEmpty(ks)}, alias set {!string.IsNullOrEmpty(PlayerSettings.Android.keyaliasName)}");
        }
        else
        {
            EditorUserBuildSettings.buildAppBundle = false;
            // the cloud build's run number (build.yml writes f2build.txt) is the version: the in-game updater compares it
            // with build.txt on the "latest" release (UI/MenuUpdate.cs). It only goes up, so each APK installs over the last.
            if (target == BuildTarget.Android) { buildRun = RunNumber(); if (buildRun > 0) { PlayerSettings.Android.bundleVersionCode = buildRun; PlayerSettings.bundleVersion = "0.1." + buildRun; Debug.Log("[F2] APK build " + buildRun); } }
            // test APKs: the same upload key when the workflow gives it (build.yml), so each new APK installs over the last
            // one; without it Unity makes a new throwaway debug key every cloud build and the phone refuses the update
            string ks = target == BuildTarget.Android ? Env("F2_KEYSTORE_PATH", "ANDROID_KEYSTORE_NAME") : null;
            if (!string.IsNullOrEmpty(ks) && System.IO.File.Exists(ks))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = ks;
                PlayerSettings.Android.keystorePass = Env("F2_KEYSTORE_PASS", "ANDROID_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = Env("F2_KEY_ALIAS", "ANDROID_KEYALIAS_NAME");
                PlayerSettings.Android.keyaliasPass = Env("F2_KEY_PASS", "ANDROID_KEYALIAS_PASS");
                Debug.Log("[F2] APK signed with the upload key");
            }
            else if (target == BuildTarget.Android) Debug.Log("[F2] APK signed with a throwaway debug key (no upload key given)");
        }
        Debug.Log($"[F2] Building {target} -> {path}");
        LeaveOutUnusedLandmarks();
        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
        }
        finally { PutLandmarksBack(); }
        Debug.Log($"[F2] Build result: {report.summary.result}, size {report.summary.totalSize / 1048576f:0.0} MB, errors {report.summary.totalErrors}");
        if (report.summary.result != BuildResult.Succeeded) { EditorApplication.Exit(1); return; }
        // the number beside the APK: the publish step puts it on the release with it
        if (buildRun > 0) System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)), "build.txt"), buildRun.ToString());
    }

    // Adi's landmark asset pack (World/Landmarks.cs: Resources/Landmarks/landmarks.bytes and the 22 Photo/lm_*.png textures,
    // 11.9 MB in the Android build report) is only drawn where a map-edit file (Resources/MapEdits/<circuit>.json, or
    // MapEdits/Auto/) places a model. While none does, the build leaves the pack out: it is moved out of Resources just for
    // the build and put back afterwards, so the repo and the map editor keep it. The first file that places a model brings
    // it back into every build by itself. F2_KEEP_LANDMARKS=1 keeps it regardless. The game already copes with a missing
    // pack (Landmarks.Load returns false, nothing is placed). Performance lane, Dec 19 (APK size).
    const string PackOut = "Assets/LandmarkPackOut";
    static readonly List<string[]> packMoves = new List<string[]>();   // { moved from, moved to }

    static bool LandmarksPlaced()
    {
        const string dir = "Assets/Resources/MapEdits";
        if (!Directory.Exists(dir)) return false;
        foreach (var f in Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories))
        {
            try
            {
                var e = JsonUtility.FromJson<MapEdits.File>(File.ReadAllText(f));
                if (e != null && e.models != null && e.models.Count > 0) { Debug.Log($"[F2] Landmark pack: {f} places {e.models.Count} model(s)"); return true; }
            }
            catch (Exception x) { Debug.LogWarning($"[F2] Landmark pack: {f} unreadable ({x.Message}), pack kept"); return true; }
        }
        return false;
    }

    static void LeaveOutUnusedLandmarks()
    {
        packMoves.Clear();
        if (System.Environment.GetEnvironmentVariable("F2_KEEP_LANDMARKS") == "1") { Debug.Log("[F2] Landmark pack: kept (F2_KEEP_LANDMARKS=1)"); return; }
        if (LandmarksPlaced()) { Debug.Log("[F2] Landmark pack: a circuit places landmark models, kept in the build"); return; }
        var from = new List<string>();
        if (AssetDatabase.IsValidFolder("Assets/Resources/Landmarks")) from.Add("Assets/Resources/Landmarks");
        if (Directory.Exists("Assets/Resources/Photo"))
            foreach (var f in Directory.GetFiles("Assets/Resources/Photo", "lm_*.png")) from.Add(f.Replace('\\', '/'));
        if (from.Count == 0) return;
        if (!AssetDatabase.IsValidFolder(PackOut)) AssetDatabase.CreateFolder("Assets", "LandmarkPackOut");
        foreach (var a in from)
        {
            string to = PackOut + "/" + Path.GetFileName(a);
            string err = AssetDatabase.MoveAsset(a, to);
            if (string.IsNullOrEmpty(err)) packMoves.Add(new[] { a, to });
            else Debug.LogWarning($"[F2] Landmark pack: could not move {a} ({err}), it stays in the build");
        }
        Debug.Log($"[F2] Landmark pack: no circuit places a landmark model, {packMoves.Count} file(s) left out of this build");
    }

    static void PutLandmarksBack()
    {
        if (packMoves.Count == 0) return;
        int back = 0;
        foreach (var m in packMoves)
        {
            string err = AssetDatabase.MoveAsset(m[1], m[0]);
            if (string.IsNullOrEmpty(err)) back++;
            else Debug.LogError($"[F2] Landmark pack: could not put {m[1]} back to {m[0]} ({err}): move it back by hand");
        }
        if (back == packMoves.Count && AssetDatabase.IsValidFolder(PackOut) && AssetDatabase.FindAssets("", new[] { PackOut }).Length == 0) AssetDatabase.DeleteAsset(PackOut);
        Debug.Log($"[F2] Landmark pack: {back} of {packMoves.Count} file(s) put back");
        packMoves.Clear();
    }

    const string UpdateLib = "Assets/Plugins/Android/F2Update.androidlib";
    static int buildRun;
    static int RunNumber()
    {
        try { return System.IO.File.Exists("f2build.txt") && int.TryParse(System.IO.File.ReadAllText("f2build.txt").Trim(), out int n) && n > 0 ? n : 0; }
        catch (System.Exception) { return 0; }
    }
}
