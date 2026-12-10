// MenuWelcome.cs — first launch only: "who are you?" (Adi, Dec 8): a name and a country before the game opens. Both stay on the
// device (PlayerPrefs drvName / drvCountry, the same profile as the Driver page). `profileSet` marks it done.
// Flow (Adi, Dec 10: one name, asked once, no step skipped or repeated):
//   splash -> [server live, first time: sign in (MpScreens) -> racing name] -> this page -> the kit (MenuCustomize) -> Home.
//   Signed in, the racing name is the name: shown read-only here, only the country is asked. Offline (or "Play offline for
//   now"), the name is typed here. A step left half way (the app closed) is the next launch's first page. Nothing is
//   allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    float welcomeT0 = -1f;
    bool mpIntroOpen;   // the first-launch sign-in screens are up (any way out of them goes on: AfterMpIntro)

    // the end of the splash: the first-launch steps still due, else Home
    void AfterSplash()
    {
        // with a server: the first time (also on a phone that already had a profile) sign in and pick a racing name first
        // (MpScreens), then the local steps that are still due; `mpIntro` marks it done
        if (MpMenu.Ready && PlayerPrefs.GetInt("mpIntro", 0) == 0) { page = Page.Start; mpIntroOpen = true; MpScreens.OpenSignIn(AfterMpIntro); return; }
        AfterSplashLocal();
    }

    // each menu frame: the sign-in screens closed without finishing (their Back): the same as "Play offline for now"
    void WatchMpIntro()
    {
        if (mpIntroOpen && !MpScreens.Open) MpScreens.SignInDone();
    }

    void AfterMpIntro()
    {
        if (!mpIntroOpen) return;
        mpIntroOpen = false;
        PlayerPrefs.SetInt("mpIntro", 1);
        racerDue = true; SyncAccount();   // signed in: the racing name is the name
        // a racer from another phone (Google) brings its country
        if (MpScreens.SignedIn && MenuProfile.Country == 0) { int c = MenuProfile.CountryOf(global::Mp.Account.Country); if (c > 0) MenuProfile.SetCountry(c); }
        PlayerPrefs.Save();
        AfterSplashLocal();
    }

    void AfterSplashLocal()
    {
        if (PlayerPrefs.GetInt("profileSet", 0) == 0) OpenWelcome();
        else if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize);   // closed half way: on with the kit
        else GoHome();
    }

    void OpenWelcome()
    {
        page = Page.Welcome; welcomeT0 = Time.unscaledTime; GUIUtility.keyboardControl = 0;
        // a name typed before (an older version, or the app closed half way) stays; the default "Driver" is not a name
        MenuProfile.Load();
        string t = MenuProfile.HasName ? MenuProfile.Typed.Trim() : "";
        if (t == "Driver") t = "";
        nameTyped = t; MenuProfile.SetName(t);
    }

    void DrawWelcome()
    {
        if (countryOpen) { DrawCountryOverlay(); return; }
        float sw = Screen.width, now = Time.unscaledTime;
        bool locked = NameLocked;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut((now - welcomeT0) / 0.35f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        float w = Mathf.Min(f.w * 0.62f, U(380)), x = sw * 0.5f - w * 0.5f, y = f.head + U(6) + U(14) * (1f - a);
        UiKit.Text(new Rect(x, y, w, U(30)), "WELCOME, DRIVER", UiKit.HeavyItalic, 24f, UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.Text(new Rect(x, y + U(32), w, U(16)), locked ? "Your racing name is set. Add your country to finish."
            : "Shown in every race. Change it any time on the Driver page.", UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        y += U(66);
        UiKit.Kicker(new Rect(x, y, w, U(13)), locked ? "Racing name" : "Driver name", 8.5f);
        if (locked) LockedName(new Rect(x, y + U(15), w, U(40)), true);
        else NameField(new Rect(x, y + U(15), w, U(40)), "Type your name");
        y += U(70);
        UiKit.Kicker(new Rect(x, y, w, U(13)), "Country", 8.5f);
        CountryField(new Rect(x, y + U(15), w, U(40)));
        y += U(70);
        float bw = Mathf.Min(UiKit.BlackButtonWidth("Continue", 18f) + U(24), w);
        if (UiKit.BlackButton(new Rect(sw * 0.5f - bw * 0.5f, y, bw, U(46)), "Continue", 18f, locked || MenuProfile.HasName))
        {
            PlayerPrefs.SetInt("profileSet", 1); PlayerPrefs.Save();
            PushCountry();
            GUIUtility.keyboardControl = 0;
            if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize); else GoHome();
        }
        UiKit.PopAlpha();
    }
}
