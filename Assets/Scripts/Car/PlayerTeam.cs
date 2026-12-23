// PlayerTeam.cs — the player's own team (Adi, Dec 23: "I can give my team a name, a color, and also I can customize the
// car for my team"): its name, three colours, the paint pattern and the finish. ONE home for that data: the My Team page
// (UI/MenuMyTeam.cs) edits it, the car, the suit, the pit crew and the menus' accent read it, and the career can too.
//  * Its look is a livery like the six ready-made ones: Livery.Player[Livery.Custom], so everything that takes a livery
//    index (car, suit, helmet, garage, podium, videos) works with no code of its own. An old save keeps its livery 0..5.
//  * The name goes where a team's name goes: on the car (CarDecals: an empty cell of the sticker atlas, so no texture is
//    added), the captions and the team card. It must not be a rival team's name (code finds a team by its name).
//  * Saved: teamName, teamFor, teamC1..3 (0xRRGGBB), teamStyle, teamMatte. Nothing here runs per frame.
using UnityEngine;

public static class PlayerTeam
{
    public const int MaxName = F2Online.MpNames.TeamMax;
    const string KName = "teamName", KC1 = "teamC1", KC2 = "teamC2", KC3 = "teamC3", KStyle = "teamStyle", KMatte = "teamMatte", KFor = "teamFor";

    static bool loaded;
    public static void Ensure() => Load();
    public static string Name { get; private set; } = "";
    public static string CheckedFor { get; private set; } = "";           // the Player ID the server gave the name to ("" = not checked)
    public static bool HasName => Name.Length > 0;
    public static string Label { get; private set; } = "My team";        // the name, or "My team"
    public static string LabelUpper { get; private set; } = "MY TEAM";
    public static bool Matte { get; private set; }
    public static bool Made { get; private set; }                        // he made one: a name or a design was saved
    public static Livery Look => Livery.Player[Livery.Custom];
    public static Color Main => Look.primary;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Load()
    {
        if (loaded) return; loaded = true;                               // (CarDecals.Init runs at the same moment, in no set order)
        SetLabel(Clean(PlayerPrefs.GetString(KName, ""))); CheckedFor = PlayerPrefs.GetString(KFor, "");
        Made = HasName || PlayerPrefs.HasKey(KC1);
        if (!PlayerPrefs.HasKey(KC1)) return;                            // (Livery.cs has the starting design)
        Matte = PlayerPrefs.GetInt(KMatte, 0) == 1;
        Put(FromRgb(PlayerPrefs.GetInt(KC1, 0)), FromRgb(PlayerPrefs.GetInt(KC2, 0)), FromRgb(PlayerPrefs.GetInt(KC3, 0)), PlayerPrefs.GetInt(KStyle, 0));
    }

    static void Put(Color a, Color b, Color c, int style) => Livery.Player[Livery.Custom] = new Livery(Livery.CustomName, a, b, c, Mathf.Clamp(style, 0, 3));

    // a new design: kept and saved. The caller redraws the car.
    public static void SetLook(Livery l, bool matte)
    {
        Put(l.primary, l.secondary, l.accent, l.style); Matte = matte; Made = true;
        PlayerPrefs.SetInt(KC1, ToRgb(l.primary)); PlayerPrefs.SetInt(KC2, ToRgb(l.secondary)); PlayerPrefs.SetInt(KC3, ToRgb(l.accent));
        PlayerPrefs.SetInt(KStyle, Mathf.Clamp(l.style, 0, 3)); PlayerPrefs.SetInt(KMatte, matte ? 1 : 0);
        PlayerSuit.OwnChanged();
    }

    // false: a rival team has that name (nothing is changed). The menus go through MpTeamName.Ask, which has the server judge it
    public static bool SetName(string s, string checkedFor = "")
    {
        s = Clean(s);
        if (Taken(s)) return false;
        CheckedFor = checkedFor; PlayerPrefs.SetString(KFor, checkedFor);
        if (s == Name) return true;
        SetLabel(s); if (HasName) Made = true;
        PlayerPrefs.SetString(KName, s);
        CarDecals.NameChanged();
        return true;
    }
    public static bool Taken(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        string all = F2Online.MpNames.Key(s.Replace(" ", ""));               // look-alikes folded, as the racer names
        for (int i = 0; i < Livery.Teams.Length; i++)
        {
            string t = F2Online.MpNames.Key(Livery.Teams[i].name);
            if (all == t) return true;
            foreach (string w in s.Split(' ')) if (F2Online.MpNames.Key(w) == t) return true;
        }
        return false;
    }
    static void SetLabel(string s) { Name = Taken(s) ? "" : s; Label = HasName ? Name : "My team"; LabelUpper = Label.ToUpperInvariant(); }
    public static string Clean(string s)
    {
        s = (s ?? "").Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Length > MaxName ? s.Substring(0, MaxName).Trim() : s;
    }

    // the team's name for a caption: his own when the car wears one of his own liveries, else the livery's (a rival team)
    public static string NameOf(Livery l) => IsOwn(l.name) ? Label : l.name;
    public static bool IsOwn(string livery)
    {
        for (int i = 0; i < Livery.Player.Length; i++) if (Livery.Player[i].name == livery) return true;
        return false;
    }

    public static int ToRgb(Color c) { Color32 k = c; return k.r << 16 | k.g << 8 | k.b; }
    static Color FromRgb(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
}
