#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

// The race recorder's Android parts (Assets/Plugins/Android/RaceRec*.java; RaceRecorder.cs): the invisible activity that
// shows the "start recording?" dialog, the foreground service Android requires while the screen can be captured, and
// its two permissions (normal permissions: no prompt). Added to the unityLibrary manifest after Unity writes the
// Gradle project, the same way AndroidGameManifest marks the app as a game.
public class AndroidRecorderManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 101;
    const string NsAndroid = "http://schemas.android.com/apk/res/android";

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string file = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(file)) return;
        var doc = new XmlDocument();
        doc.Load(file);
        var man = doc.DocumentElement;
        var app = doc.SelectSingleNode("/manifest/application") as XmlElement;
        if (man == null || app == null) return;
        Permission(doc, man, "android.permission.FOREGROUND_SERVICE");
        Permission(doc, man, "android.permission.FOREGROUND_SERVICE_MEDIA_PROJECTION");
        if (Find(app, "activity", "com.f2racing.rec.RaceRecActivity") == null)
        {
            var a = doc.CreateElement("activity");
            a.SetAttribute("name", NsAndroid, "com.f2racing.rec.RaceRecActivity");
            a.SetAttribute("exported", NsAndroid, "false");
            a.SetAttribute("theme", NsAndroid, "@android:style/Theme.Translucent.NoTitleBar.Fullscreen");
            a.SetAttribute("configChanges", NsAndroid, "orientation|screenSize|screenLayout|smallestScreenSize|keyboardHidden|keyboard|navigation|uiMode");
            a.SetAttribute("excludeFromRecents", NsAndroid, "true");
            app.AppendChild(a);
        }
        if (Find(app, "service", "com.f2racing.rec.RaceRecService") == null)
        {
            var s = doc.CreateElement("service");
            s.SetAttribute("name", NsAndroid, "com.f2racing.rec.RaceRecService");
            s.SetAttribute("exported", NsAndroid, "false");
            s.SetAttribute("foregroundServiceType", NsAndroid, "mediaProjection");
            app.AppendChild(s);
        }
        doc.Save(file);
        // C# calls RaceRec by name (JNI): kept whole if a release build is ever minified
        string pg = Path.Combine(path, "proguard-unity.txt");
        if (File.Exists(pg) && !File.ReadAllText(pg).Contains("com.f2racing.rec")) File.AppendAllText(pg, "\n-keep class com.f2racing.rec.** { *; }\n");
    }

    static void Permission(XmlDocument doc, XmlElement man, string name)
    {
        foreach (XmlNode n in man.ChildNodes)
            if (n is XmlElement e && e.Name == "uses-permission" && e.GetAttribute("name", NsAndroid) == name) return;
        var p = doc.CreateElement("uses-permission");
        p.SetAttribute("name", NsAndroid, name);
        man.InsertBefore(p, man.FirstChild);
    }

    static XmlElement Find(XmlElement app, string tag, string name)
    {
        foreach (XmlNode n in app.ChildNodes)
            if (n is XmlElement e && e.Name == tag && e.GetAttribute("name", NsAndroid) == name) return e;
        return null;
    }
}
#endif
