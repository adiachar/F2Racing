// MpGoogle.cs — Google sign-in on the phone, for MpAccount (a Google ID token for the server). Android only: Google's
// own account sheet through Credential Manager (Plugins/Android/F2Google.androidlib). The web client ID comes from
// Resources/mpserver.txt (third line, from the build's MP_GOOGLE_CLIENT_ID); without it the button shows a line and
// the guest sign-in is the way in. Costs nothing until the button is tapped: the Java side and a small waiter object
// exist only for one sign-in.
using System;
using UnityEngine;

public static class MpGoogle
{
    public static bool Available
    {
        get { return Application.platform == RuntimePlatform.Android && Mp.GoogleClientId.Length > 0; }
    }

    // done(idToken, null) or done(null, a line to show the player); called on the main thread
    public static void SignIn(Action<string, string> done)
    {
        if (!Available) { done(null, "Google sign-in opens soon. Play as guest for now: you can add Google later."); return; }
        if (Waiter.Busy) return;
        try
        {
            var w = Waiter.Start(done);
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var g = new AndroidJavaClass("com.adiachar.f2google.F2Google"))
                g.CallStatic("signIn", act, Mp.GoogleClientId, new Reply(w));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[MP] Google sign-in: " + e.Message);
            Waiter.Finish(null, "fail:start");
        }
    }

    internal static string Say(string why)
    {
        if (why == "cancel") return "";
        if (why == "none") return "No Google account on this phone. Add one in Settings, or play as guest.";
        string code = why != null && why.StartsWith("fail:") ? why.Substring(5) : "?";
        return "Google sign-in failed (" + code + "). Try again, or play as guest.";
    }

    // Java calls this on its own thread; the Waiter hands the answer to the main thread
    sealed class Reply : AndroidJavaProxy
    {
        readonly Waiter w;
        public Reply(Waiter w) : base("com.adiachar.f2google.F2GoogleCallback") { this.w = w; }
        public void onResult(string token, string error) { w.Set(token, error); }
    }

    // lives only while one sign-in is open, then destroys itself
    sealed class Waiter : MonoBehaviour
    {
        static Waiter cur;
        Action<string, string> done;
        volatile bool has;
        string token, error;

        internal static bool Busy { get { return cur != null; } }

        internal static Waiter Start(Action<string, string> done)
        {
            var go = new GameObject("MpGoogle");
            DontDestroyOnLoad(go);
            cur = go.AddComponent<Waiter>();
            cur.done = done;
            return cur;
        }

        internal static void Finish(string token, string error) { if (cur != null) cur.Set(token, error); }

        internal void Set(string t, string e) { token = t; error = e; has = true; }

        void Update()
        {
            if (!has) return;
            var d = done;
            done = null;
            cur = null;
            Destroy(gameObject);
            if (token != null && token.Length > 0) d(token, null);
            else
            {
                if (error != null && error.StartsWith("fail")) Debug.LogWarning("[MP] Google sign-in: " + error);
                d(null, Say(error));
            }
        }
    }
}
