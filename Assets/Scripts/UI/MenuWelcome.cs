// MenuWelcome.cs — first launch only: "who are you?" (Adi, Dec 8): a username and a country before the game opens. Both stay on the
// device (PlayerPrefs drvName / drvCountry, the same profile as the Driver page); nothing is sent anywhere. `profileSet` marks it done.
// Flow: MenuCredits splash (logo + credits) -> this page (first launch only) -> Home. Nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    float welcomeT0 = -1f;

    // the end of the splash: the profile page on the first launch, else Home
    void AfterSplash()
    {
        // with a server: the first time (also on a phone that already had a profile) sign in and pick a racing name first
        // (MpScreens), then the local steps that are still due; `mpIntro` marks it done
        if (MpMenu.Ready && PlayerPrefs.GetInt("mpIntro", 0) == 0) { page = Page.Start; MpScreens.OpenSignIn(AfterMpIntro); return; }
        AfterSplashLocal();
    }

    void AfterMpIntro()
    {
        PlayerPrefs.SetInt("mpIntro", 1);
        string n = MpScreens.SignedIn ? global::Mp.Account.Name : "";
        if (n.Length > 0) { MenuProfile.SetName(n); PlayerPrefs.SetInt("profileSet", 1); }
        PlayerPrefs.Save();
        if (PlayerPrefs.GetInt("profileSet", 0) == 0) AfterSplashLocal();
        else if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize);
        else GoHome();
    }

    void AfterSplashLocal()
    {
        if (PlayerPrefs.GetInt("profileSet", 0) == 0) { page = Page.Welcome; welcomeT0 = Time.unscaledTime; nameTyped = ""; MenuProfile.SetName(""); }
        else GoHome();
    }

    void DrawWelcome()
    {
        if (countryOpen) { DrawCountryOverlay(); return; }
        float sw = Screen.width, now = Time.unscaledTime;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut((now - welcomeT0) / 0.35f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        float w = Mathf.Min(f.w * 0.62f, U(380)), x = sw * 0.5f - w * 0.5f, y = f.head + U(6) + U(14) * (1f - a);
        UiKit.Text(new Rect(x, y, w, U(30)), "WELCOME, DRIVER", UiKit.HeavyItalic, 24f, UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.Text(new Rect(x, y + U(32), w, U(16)), "Saved on this phone only. Change it any time on the Driver page.", UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        y += U(66);
        UiKit.Kicker(new Rect(x, y, w, U(13)), "Username", 8.5f);
        NameField(new Rect(x, y + U(15), w, U(40)));
        y += U(70);
        UiKit.Kicker(new Rect(x, y, w, U(13)), "Country", 8.5f);
        CountryField(new Rect(x, y + U(15), w, U(40)));
        y += U(70);
        float bw = Mathf.Min(UiKit.BlackButtonWidth("Continue", 18f) + U(24), w);
        if (UiKit.BlackButton(new Rect(sw * 0.5f - bw * 0.5f, y, bw, U(46)), "Continue", 18f))
        {
            PlayerPrefs.SetInt("profileSet", 1); PlayerPrefs.Save();
            GUIUtility.keyboardControl = 0;
            if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize); else GoHome();
        }
        UiKit.PopAlpha();
    }
}
