// MenuWelcome.cs — the first-launch flow of the menus (Adi, Dec 11: "after pick your racing name, put the country there
// itself, and remove the Welcome driver page"):
//   splash -> sign in (MpScreens: Google / guest / play offline) -> racing name + country on ONE page (MpUiSignIn.DrawName)
//          -> the kit (MenuCustomize) -> Home.
// The name is asked once, on the racing-name page; nothing asks it again. A player who plays offline goes straight to
// the kit as "Driver" (the Driver page has the name and the country). A step left half way (the app closed) is the next
// launch's first page. `mpIntro` = the sign-in step was shown, `profileSet` = the name step is behind, `customDone` = the kit.
// The old Welcome page (a name and a country, kept on the phone) is left only for a build that knows no server, where
// there is no sign-in to ask them. Nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    float welcomeT0 = -1f;
    bool mpIntroOpen;   // the first-launch sign-in screens are up (any way out of them goes on: AfterMpIntro)

    // the end of the splash: the first-launch steps still due, else Home
    void AfterSplash()
    {
        // with a server: the first time (also on a phone that already had a profile) sign in and pick a racing name
        // (MpScreens); `mpIntro` marks it done
        if (MpMenu.Ready && PlayerPrefs.GetInt("mpIntro", 0) == 0) { page = Page.Start; mpIntroOpen = true; MpScreens.OpenSignIn(AfterMpIntro); return; }
        AfterSplashLocal();
    }

    // each menu frame: the sign-in screens closed without finishing (their Back): the same as "Play offline for now"
    void WatchMpIntro()
    {
        if (mpIntroOpen && !MpScreens.Open) MpScreens.SignInDone();
    }

    // the sign-in step is over: a racing name was taken (it is the driver's name now: SyncAccount), or the player plays
    // offline. Either way no other page asks for a name.
    void AfterMpIntro()
    {
        if (!mpIntroOpen) return;
        mpIntroOpen = false;
        CountryPicker.Close();
        PlayerPrefs.SetInt("mpIntro", 1); PlayerPrefs.SetInt("profileSet", 1);
        if (MpMenu.ReturningRacer) PlayerPrefs.SetInt("customDone", 1);   // an existing racer goes straight Home (Adi, Dec 13)
        racerDue = true; SyncAccount();
        PlayerPrefs.Save();
        AfterSplashLocal();
    }

    void AfterSplashLocal()
    {
        if (PlayerPrefs.GetInt("profileSet", 0) == 0)
        {
            if (!MpMenu.Ready) { OpenWelcome(); return; }                 // no server in this build: the phone's own name page
            PlayerPrefs.SetInt("profileSet", 1); PlayerPrefs.Save();      // (an older build's Welcome page left open: not shown again)
        }
        if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize);   // closed half way: on with the kit
        else GoHome();
    }

    // ---------------------------------------------------------------- builds without a server only
    void OpenWelcome()
    {
        page = Page.Welcome; welcomeT0 = Time.unscaledTime; GUIUtility.keyboardControl = 0;
        // a name typed before stays; the default "Driver" is not a name
        MenuProfile.Load();
        string t = MenuProfile.HasName ? MenuProfile.Typed.Trim() : "";
        if (t == "Driver") t = "";
        nameTyped = t; MenuProfile.SetName(t);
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
        UiKit.Text(new Rect(x, y + U(32), w, U(16)), "Shown in every race. Change it any time on the Driver page.", UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        y += U(66);
        UiKit.Kicker(new Rect(x, y, w, U(13)), "Driver name", 8.5f);
        NameField(new Rect(x, y + U(15), w, U(40)), "Type your name");
        y += U(70);
        UiKit.Kicker(new Rect(x, y, w, U(13)), "Country", 8.5f);
        CountryField(new Rect(x, y + U(15), w, U(40)));
        y += U(70);
        float bw = Mathf.Min(UiKit.BlackButtonWidth("Continue", 18f) + U(24), w);
        if (UiKit.BlackButton(new Rect(sw * 0.5f - bw * 0.5f, y, bw, U(46)), "Continue", 18f, MenuProfile.HasName && MenuProfile.Country > 0))   // both fields (Adi, Dec 12)
        {
            PlayerPrefs.SetInt("profileSet", 1); PlayerPrefs.Save();
            GUIUtility.keyboardControl = 0;
            if (PlayerPrefs.GetInt("customDone", 0) == 0) GoPage(Page.Customize); else GoHome();
        }
        if (MenuProfile.HasName && MenuProfile.Country == 0)
            UiKit.Text(new Rect(x, y + U(49), w, U(14)), "Choose your country to continue.", UiKit.Semi, 9.5f, UiKit.Red, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
    }
}
