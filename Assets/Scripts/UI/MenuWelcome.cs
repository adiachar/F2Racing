// MenuWelcome.cs — first launch only: "who are you?" (Adi, Dec 8): a username and a country before the game opens. Both stay on the
// device (PlayerPrefs drvName / drvCountry, the same profile as the Driver page); nothing is sent anywhere. `profileSet` marks it done.
// Flow: MenuCredits splash (logo + credits) -> this page (first launch only) -> Home. Nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    float welcomeT0 = -1f;
    string countryTyped = "";

    // typing a country: the first name starting with the text (else containing it) is chosen. Runs only when the text changed.
    static int FindCountry(string t)
    {
        if (string.IsNullOrEmpty(t)) return -1;
        var c = MenuProfile.Countries;
        for (int i = 1; i < c.Length; i++) if (c[i].StartsWith(t, System.StringComparison.OrdinalIgnoreCase)) return i;
        for (int i = 1; i < c.Length; i++) if (c[i].IndexOf(t, System.StringComparison.OrdinalIgnoreCase) >= 0) return i;
        return -1;
    }

    // the end of the splash: the profile page on the first launch, else Home
    void AfterSplash()
    {
        if (PlayerPrefs.GetInt("profileSet", 0) == 0) { page = Page.Welcome; welcomeT0 = Time.unscaledTime; nameTyped = ""; countryTyped = ""; MenuProfile.SetName(""); }
        else GoHome();
    }

    void DrawWelcome()
    {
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
        float sw1 = w * 0.55f, fw = w - sw1 - U(10);
        int ci = UiKit.Stepper(new Rect(x, y + U(15), sw1, U(40)), MenuProfile.Countries[MenuProfile.Country], MenuProfile.Country, MenuProfile.Countries.Length);
        if (ci != MenuProfile.Country) { MenuProfile.SetCountry(ci); countryTyped = ""; GUIUtility.keyboardControl = 0; }
        // ...or type it (nameStyle is built by NameField above)
        var cr = new Rect(x + sw1 + U(10), y + U(15), fw, U(40));
        UiKit.Slant(cr, UiKit.Chip);
        var tr = new Rect(cr.x + U(14), cr.y, cr.width - U(22), cr.height);
        string ct = GUI.TextField(tr, countryTyped, 20, nameStyle);
        if (ct != countryTyped) { countryTyped = ct; int fi = FindCountry(ct.Trim()); if (fi > 0) MenuProfile.SetCountry(fi); }
        if (countryTyped.Length == 0) UiKit.Text(tr, "or type it", UiKit.Body, 11f, UiKit.InkMuted);
        y += U(70);
        float bw = Mathf.Min(UiKit.BlackButtonWidth("Continue", 18f) + U(24), w);
        if (UiKit.BlackButton(new Rect(sw * 0.5f - bw * 0.5f, y, bw, U(46)), "Continue", 18f))
        {
            PlayerPrefs.SetInt("profileSet", 1); PlayerPrefs.Save();
            GUIUtility.keyboardControl = 0; GoHome();
        }
        UiKit.PopAlpha();
    }
}
