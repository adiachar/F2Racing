// MenuCard.cs — the driver card (Adi, Dec 13): a player's profile card, the same for everyone, shown on its own page (tap your
// card strip on Home), and drawn by the lobby and results through MenuUI.DriverCard. It shows the driver's picture (one of the
// made-up helmet portraits, later their own photo), name, flag, number, level, a status title with its own emblem (ROOKIE ..
// LEGEND, by level), the ranked medal, the driver and safety rating badges, and races / wins / podiums. The status climbs from
// plain to prestigious: a richer frame, the tier's colour, light rays (ELITE+) and a glow (MASTER+), as the badges do.
// Art: Resources/Ui/UiCard.png (Tools/UiIcons/build_card.py): six backgrounds with the card's 4 degree lean and shade baked in
// (the card is one quad), eight pictures and the six status emblems. The rays and glow are UiKit.Rays (UiRays.png).
// Cost: about 20 quads and 12 labels, nothing allocated per frame (DriverCardInfo strings are built when a value changes).
using UnityEngine;

// what one card shows (filled once per change: MenuUI.MyCard for the player, the lobby / results from the server's profile)
public sealed class DriverCardInfo
{
    public string name = "Driver", num = "1", lv = "LV 1", rankCap = "UNRANKED", rankVal = "", dr = "1,000", sr = "S3";
    public string races = "0", wins = "0", podiums = "0";
    public int country, picture, background, status, rankCell = UiKit.BadgeRank, rankPips = -1, drCell = UiKit.BadgeDr, drPips = -1, srCell = UiKit.BadgeSr;
    public bool ranked;   // false: the medal is drawn dim
}

public sealed partial class MenuUI
{
    public const float CardLean = 4f;            // degrees (the backgrounds are baked with it: build_card.py LEAN)
    public const float CardAspect = 2f / 3f;     // width / height (a background cell is 256x384)
    public const int CardPictures = 8, CardBackgrounds = 6;
    public static readonly string[] StatusNames = { "ROOKIE", "CLUB", "PRO", "ELITE", "MASTER", "LEGEND" };
    public static readonly int[] StatusLevel = { 1, 10, 25, 40, 60, 80 };
    public static readonly string[] BackgroundNames = { "Carbon", "Asphalt", "Slipstream", "Circuit", "Night race", "Podium gold" };
    static readonly string[] BackgroundCaps = { "Background  \u00b7  Carbon", "Background  \u00b7  Asphalt", "Background  \u00b7  Slipstream", "Background  \u00b7  Circuit", "Background  \u00b7  Night race", "Background  \u00b7  Podium gold" };
    public static readonly int[] BackgroundStatus = { 0, 0, 2, 3, 4, 5 };   // the status that unlocks each background
    static readonly Color[] StatusCol =
    {
        new Color(0.54f, 0.55f, 0.58f), new Color(0.69f, 0.48f, 0.31f), new Color(0.62f, 0.66f, 0.72f),
        new Color(0.31f, 0.64f, 0.63f), new Color(0.49f, 0.55f, 0.88f), new Color(0.88f, 0.69f, 0.28f),
    };
    static readonly Color CardGold = new Color(0.85f, 0.69f, 0.33f);
    public static int StatusOf(int level) { int s = 0; while (s < 5 && level >= StatusLevel[s + 1]) s++; return s; }
    // the status title's colour (grey for ROOKIE, the tier lifted towards white, warm white for LEGEND)
    public static Color StatusInk(int s) => s <= 0 ? UiKit.InkSub : s >= 5 ? new Color(1f, 0.94f, 0.78f) : Color.Lerp(StatusCol[s], UiKit.Fg, 0.45f);

    static Texture2D cardTex;
    static bool CardTex() { if (cardTex == null) cardTex = Resources.Load<Texture2D>("Ui/UiCard"); return cardTex != null; }
    // a cell of the 1024x1024 atlas, in pixels from the top-left
    static Rect CardUv(float x, float y, float w, float h) => new Rect(x / 1024f, 1f - (y + h) / 1024f, w / 1024f, h / 1024f);
    public static void CardPicture(Rect r, int i)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!CardTex()) return; i = Mathf.Clamp(i, 0, CardPictures - 1);
        GUI.DrawTextureWithTexCoords(r, cardTex, CardUv(512 + (i % 4) * 128 + 1, 384 + (i / 4) * 128 + 1, 126, 126));
    }
    public static void CardBackground(Rect r, int i)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!CardTex()) return; i = Mathf.Clamp(i, 0, CardBackgrounds - 1);
        GUI.DrawTextureWithTexCoords(r, cardTex, CardUv((i % 4) * 256, (i / 4) * 384, 256, 384));
    }
    public static void StatusEmblem(Rect r, int s)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (!CardTex()) return; s = Mathf.Clamp(s, 0, 5);
        GUI.DrawTextureWithTexCoords(r, cardTex, CardUv(s * 128, 768, 128, 128));
    }

    // ---- the card. r: its box (keep it CardAspect wide; the content scales with its height, designed at 440 units)
    public static void DriverCard(Rect r, DriverCardInfo c)
    {
        if (c == null) return;
        float k = r.height / U(440f);
        float K(float v) => U(v) * k;   // local functions over locals: a struct closure, nothing allocated
        int t = Mathf.Clamp(c.status, 0, 5);
        Color col = StatusCol[t];
        float sk = UiKit.SlantW(r.height, CardLean);
        // the glow round the top two (one quad of the rays texture, glow half only)
        if (t >= 4) { float g = r.height * 1.25f; UiKit.Rays(new Rect(r.center.x - g * 0.5f, r.center.y - g * 0.5f, g, g), col, t >= 5 ? 0.85f : 0.5f, true); }
        // frame: plain grey -> metal -> the tier's colour -> gold
        float fw = Mathf.Max(1f, Mathf.Round(K(1.5f + 0.5f * t)));
        Color fc = t == 0 ? new Color(0.24f, 0.25f, 0.27f) : t == 1 ? Color.Lerp(col, new Color(0.24f, 0.25f, 0.27f), 0.4f) : t == 5 ? CardGold : col;
        UiKit.Slant(r, fc, CardLean);
        var inner = UiKit.SlantGrow(r, -fw, CardLean);
        UiKit.Slant(inner, UiKit.Chip, CardLean);
        CardBackground(inner, c.background);
        // light rays behind the status emblem (ELITE and up)
        float ex = r.center.x, ey = r.y + K(138);
        if (t >= 3) { float rs = r.width * 1.05f; UiKit.Rays(new Rect(ex - rs * 0.5f, ey - rs * 0.5f, rs, rs), Color.Lerp(col, Color.white, 0.3f), t >= 5 ? 0.75f : t == 4 ? 0.5f : 0.35f); }
        // the left and right edges at a height (the content keeps clear of the lean)
        float L(float y) => r.x + sk * (1f - (y - r.y) / r.height) + K(14);
        float R(float y) => r.xMax - sk * (y - r.y) / r.height - K(14);

        // header: picture (framed), name, flag, level
        float py = r.y + K(16), ps = K(58), px = L(py + ps) + K(4);
        UiKit.Rect(new Rect(px - fw, py - fw, ps + 2f * fw, ps + 2f * fw), fc, 6f * k);
        CardPicture(new Rect(px, py, ps, ps), c.picture);
        float nx = px + ps + K(12), nw = R(py) - K(52) - nx;
        UiKit.Text(new Rect(nx, py + K(4), nw, K(24)), c.name, UiKit.HeavyItalic, UiKit.Fit(c.name, UiKit.HeavyItalic, 17f * k, nw, 10f * k), UiKit.Fg);
        UiKit.Flag(new Rect(nx, py + K(32), K(16), K(12)), c.country);
        var lvr = new Rect(R(py) - K(44), py + K(4), K(42), K(20));
        UiKit.Slant(lvr, new Color(0f, 0f, 0f, 0.45f), CardLean);
        UiKit.Text(lvr, c.lv, UiKit.Heavy, 9.5f * k, UiKit.Fg, TextAnchor.MiddleCenter);
        // the number, faint, behind the emblem
        UiKit.Text(new Rect(r.x, r.y + K(52), R(r.y + K(100)) - r.x, K(96)), c.num, UiKit.HeavyItalic, 96f * k, UiKit.A(UiKit.Fg, 0.06f + 0.012f * t), TextAnchor.UpperRight);
        // the status emblem (bigger as it climbs) and title
        float es = K(96f + 7f * t);
        StatusEmblem(new Rect(ex - es * 0.5f, ey - es * 0.5f, es, es), t);
        UiKit.Text(new Rect(r.x, r.y + K(198), r.width, K(32)), StatusNames[t], UiKit.HeavyItalic, (t >= 5 ? 28f : 26f) * k, StatusInk(t), TextAnchor.MiddleCenter);

        // the ratings row: ranked medal, driver rating, safety rating
        float hy = r.y + K(238);
        UiKit.Rect(new Rect(L(hy), hy, R(hy) - L(hy), Mathf.Max(1f, K(1))), UiKit.A(Color.white, 0.16f));
        float ry = hy + K(8), cw = (R(ry) - L(ry)) / 3f, bs = K(48);
        for (int i = 0; i < 3; i++)
        {
            float cx = L(ry) + cw * (i + 0.5f);
            bool dim = i == 0 && !c.ranked;
            var bc0 = GUI.color; if (dim) GUI.color = new Color(bc0.r * 0.6f, bc0.g * 0.6f, bc0.b * 0.6f, bc0.a);   // (Adi, Dec 17: no rank yet = darker, but solid, not see-through)
            UiKit.Badge(new Rect(cx - bs * 0.5f, ry, bs, bs), i == 0 ? c.rankCell : i == 1 ? c.drCell : c.srCell, i == 0 ? c.rankPips : i == 1 ? c.drPips : -1);
            GUI.color = bc0;
            UiKit.Text(new Rect(cx - cw * 0.5f, ry + K(50), cw, K(14)), i == 0 ? c.rankCap : i == 1 ? "DRIVER" : "SAFETY", UiKit.Heavy, 7.6f * k, UiKit.InkSub, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(cx - cw * 0.5f, ry + K(63), cw, K(18)), i == 0 ? c.rankVal : i == 1 ? c.dr : c.sr, UiKit.HeavyItalic, 12f * k, UiKit.Fg, TextAnchor.MiddleCenter);
        }
        // stats, on the card under a hairline (no box: Adi, Dec 13)
        float sy = r.yMax - K(62);
        UiKit.Rect(new Rect(L(sy), sy, R(sy) - L(sy), Mathf.Max(1f, K(1))), UiKit.A(Color.white, 0.16f));
        float sw = (R(sy) - L(sy)) / 3f;
        for (int i = 0; i < 3; i++)
        {
            float cx = L(sy + K(30)) + sw * (i + 0.5f);
            UiKit.Text(new Rect(cx - sw * 0.5f, sy + K(12), sw, K(22)), i == 0 ? c.races : i == 1 ? c.wins : c.podiums, UiKit.HeavyItalic, 16f * k, UiKit.Fg, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(cx - sw * 0.5f, sy + K(33), sw, K(14)), i == 0 ? "RACES" : i == 1 ? "WINS" : "PODIUMS", UiKit.Heavy, 7.4f * k, UiKit.InkSub, TextAnchor.MiddleCenter);
        }
    }

    // ---- the player's own card: built from the profile and MpRank, again only when one of them changes
    static readonly DriverCardInfo myCard = new DriverCardInfo();
    static long myCardKey = long.MinValue; static string myCardName;
    public static int CardPictureChoice => PlayerPrefs.GetInt("drvPicture", 0);
    public static int CardBackgroundChoice => PlayerPrefs.GetInt("drvCardBg", 0);
    static int myPicture = -1, myBackground = -1;
    public static void SetCardPicture(int i) { myPicture = Mathf.Clamp(i, 0, CardPictures - 1); PlayerPrefs.SetInt("drvPicture", myPicture); myCardKey = long.MinValue; }
    public static void SetCardBackground(int i) { myBackground = Mathf.Clamp(i, 0, CardBackgrounds - 1); PlayerPrefs.SetInt("drvCardBg", myBackground); myCardKey = long.MinValue; }
    public static DriverCardInfo MyCard()
    {
        MenuProfile.Load();
        if (myPicture < 0) { myPicture = Mathf.Clamp(CardPictureChoice, 0, CardPictures - 1); myBackground = Mathf.Clamp(CardBackgroundChoice, 0, CardBackgrounds - 1); }
        long key = MenuProfile.Xp * 7919L + MenuProfile.Dr * 131L + MenuProfile.Grade * 17L + MenuProfile.Races * 3L + MenuProfile.Wins * 5L
                 + MenuProfile.Podiums * 11L + MenuProfile.Num * 13L + MenuProfile.Country * 29L + MpRank.Version * 1000003L
                 + (MpRank.Available ? 1L : 0L) * 37L + (MpRank.Placed ? 1L : 0L) * 41L;
        if (key == myCardKey && ReferenceEquals(myCardName, MenuProfile.Name)) return myCard;
        myCardKey = key; myCardName = MenuProfile.Name;
        var c = myCard;
        c.name = MenuProfile.Name; c.num = MenuProfile.Num.ToString("00"); c.lv = "LV " + MenuProfile.Level; c.country = MenuProfile.Country;
        c.picture = myPicture; c.status = StatusOf(MenuProfile.Level);
        // a background above the status (a lower level after a reset) falls back to the plain one
        c.background = BackgroundStatus[myBackground] <= c.status ? myBackground : 0;
        c.dr = MenuProfile.DrStr; c.drCell = UiKit.BadgeDr + MenuProfile.DrGrade; c.drPips = DrPips();
        c.sr = Progression.GradesUp[Mathf.Clamp(5 - MenuProfile.Grade, 0, 5)]; c.srCell = SrCell();
        c.races = MenuProfile.Races.ToString("N0"); c.wins = MenuProfile.Wins.ToString("N0"); c.podiums = MenuProfile.Podiums.ToString("N0");
        c.ranked = MpRank.Available && MpRank.Placed;
        int tier = Mathf.Clamp(MpRank.Tier, 0, 5);
        c.rankCell = UiKit.BadgeRank + (c.ranked ? tier : 0);
        c.rankPips = c.ranked && tier < 5 ? Mathf.Clamp(MpRank.Division, 0, 2) + 1 : -1;
        c.rankCap = c.ranked ? (string.IsNullOrEmpty(MpRank.TierName) ? RankNames[tier].ToUpperInvariant() : MpRank.TierName) : "RANKED";
        c.rankVal = c.ranked ? MpRank.Points.ToString("N0") : "UNRANKED";
        return c;
    }

    // ================================================================== the card page: your card, its picture and background
    const string KeyCard = "card";
    bool cardFromDriver;   // the card page was opened from the Driver page (Back / Done return there), else from Home
    static readonly int lockGlyph = UiKit.GlyphIndex("lockc");
    internal void ShotCard() { cardFromDriver = true; GoPage(Page.Card); }   // DebugShots menu=card
    // ---- the profile page (Adi, Dec 25: the Driver page shows who he is; his name, number and country are set here)
    void DrawProfilePage()
    {
        if (countryOpen) { DrawCountryOverlay(); return; }
        MenuProfile.Load();
        var f = Masthead(UiKit.NavDriver);
        float since = UiKit.Since(KeyNav), e0 = ChIn(since, 0);
        if (since < 1.6f) UiKit.Busy(0.1f);
        float x0 = f.x0 + U(14), top = f.safe.y, iw = Mathf.Min(U(360), f.w * 0.5f), y = top + U(70) + (1f - e0) * U(12);
        UiKit.PushAlpha(e0);
        UiKit.Text(new Rect(x0 - U(1), y, iw, U(28)), "PROFILE", UiKit.HeavyItalic, 22f, UiKit.Fg);
        y += U(40);
        float numW = U(120), nameW = iw - numW - U(12);
        bool locked = NameLocked;
        UiKit.Kicker(new Rect(x0, y, nameW, U(13)), locked ? "Racing name" : "Name", 8.5f);
        UiKit.Kicker(new Rect(x0 + nameW + U(12), y, numW, U(13)), "Number", 8.5f);
        if (locked) LockedName(new Rect(x0, y + U(15), nameW, U(40)));
        else NameField(new Rect(x0, y + U(15), nameW, U(40)));
        int num = UiKit.Stepper(new Rect(x0 + nameW + U(12), y + U(15), numW, U(40)), MenuProfile.NumStr, MenuProfile.Num - 1, 99) + 1;
        if (num != MenuProfile.Num) MenuProfile.SetNum(num);
        y += U(66);
        UiKit.Kicker(new Rect(x0, y, iw, U(13)), "Country", 8.5f);
        CountryField(new Rect(x0, y + U(15), iw, U(40)));
        UiKit.PopAlpha();
        if (EarthHome.Square(new Rect(x0, f.bottom - U(38) - U(48), U(44), U(44)), UiKit.IconBack, false)) Back();
    }
    void DrawCardPage()
    {
        var c = MyCard();
        var f = Masthead(UiKit.NavDriver);
        float x0 = f.x0, x1 = f.x1;
        float e0 = UiKit.Enter(KeyCard, 0, 0.05f, 0.45f), e1 = UiKit.Enter(KeyCard, 1, 0.05f, 0.45f);
        // ---- left: the card itself, as others see it
        // the card takes the left column from under the masthead to the bottom (Back is the system back and Done)
        float ct = f.head + U(4), ch = f.bottom - U(14) - ct, cw = ch * CardAspect;
        UiKit.PushAlpha(e0);
        float cx = x0 + U(14) + U(44) + U(14);   // (right of the back square's place)
        DriverCard(UiKit.Slide(new Rect(cx, ct, cw, ch), e0, -24f), c);
        UiKit.PopAlpha();

        // ---- right: the pickers
        UiKit.PushAlpha(e1);
        float ix = cx + cw + U(34), iw = x1 - U(14) - ix, y = f.top - U(6);
        bool narrow = iw < U(400);   // (4:3 tablets: pictures on two rows of five, backgrounds with only their status emblem)
        y += U(8);
        UiKit.Kicker(new Rect(ix, y, iw, U(13)), "Picture", 8f);
        float gap = narrow ? U(6) : U(8);
        int pc = narrow ? 5 : CardPictures + 1;
        float ps = Mathf.Min(narrow ? U(42) : U(54), (iw - (pc - 1) * gap) / pc);
        int prow = (CardPictures + pc) / pc;
        for (int i = 0; i <= CardPictures; i++)
        {
            var r = new Rect(ix + (i % pc) * (ps + gap), y + U(16) + (i / pc) * (ps + gap), ps, ps);
            if (i == CardPictures)
            {
                UiKit.Rect(r, UiKit.Chip, 6f);
                UiKit.Text(new Rect(r.x, r.y, r.width, r.height * 0.62f), "PHOTO", UiKit.Heavy, 7.4f, UiKit.InkMuted, TextAnchor.LowerCenter);
                UiKit.Text(new Rect(r.x, r.y + r.height * 0.55f, r.width, r.height * 0.3f), "Soon", UiKit.Medium, 7.4f, UiKit.InkMuted, TextAnchor.MiddleCenter);
                continue;
            }
            bool sel = c.picture == i;
            if (UiKit.Press(r, true, out float pr)) SetCardPicture(i);
            if (sel) UiKit.Rect(new Rect(r.x - U(3), r.y - U(3), r.width + U(6), r.height + U(6)), UiKit.Fg, 8f);
            CardPicture(new Rect(r.x + pr * U(2), r.y + pr * U(2), r.width - pr * U(4), r.height - pr * U(4)), i);
        }
        // backgrounds: unlocked by status (a lock and the status that opens it on the rest). Each sits in a slot wide enough
        // for its name; a narrow column puts them on two rows
        y += U(16) + prow * (ps + gap) + U(14);
        UiKit.Kicker(new Rect(ix, y, iw, U(13)), narrow ? BackgroundCaps[Mathf.Clamp(c.background, 0, CardBackgrounds - 1)] : "Background", 8f);
        int bc = CardBackgrounds;
        float slotW = iw / bc, rowH = f.foot - (y + U(16)) - U(6);
        float bh = Mathf.Min(U(120), rowH - (narrow ? U(20) : U(38))), bw = Mathf.Min(bh * CardAspect, slotW - (narrow ? U(6) : U(14)));
        bh = bw / CardAspect;
        for (int i = 0; i < CardBackgrounds; i++)
        {
            float sx0 = ix + i * slotW, sy0 = y + U(16);
            var r = new Rect(sx0 + (slotW - bw) * 0.5f, sy0, bw, bh);
            bool open = BackgroundStatus[i] <= c.status, sel = c.background == i;
            if (UiKit.Press(r, open, out float pr) && open) SetCardBackground(i);
            int st = BackgroundStatus[i];
            if (sel) UiKit.Slant(UiKit.SlantGrow(r, U(3)), UiKit.Fg, CardLean);
            UiKit.Slant(r, st == 0 ? new Color(0.31f, 0.32f, 0.36f) : st >= 5 ? CardGold : StatusCol[st], CardLean);
            var ir = UiKit.SlantGrow(r, -Mathf.Max(1f, U(1.5f)), CardLean);
            UiKit.Slant(ir, UiKit.Chip, CardLean);
            if (!open) UiKit.PushAlpha(0.4f);
            CardBackground(ir, i);
            if (!open) UiKit.PopAlpha();
            if (!open) UiKit.Glyph(new Rect(r.center.x - U(9), r.center.y - U(9), U(18), U(18)), lockGlyph, UiKit.Fg);
            if (narrow) { float e2 = U(14); StatusEmblem(new Rect(r.center.x - e2 * 0.5f, r.yMax + U(4), e2, e2), st); continue; }
            string bn = BackgroundNames[i];
            UiKit.Text(new Rect(sx0, r.yMax + U(4), slotW, U(14)), bn, UiKit.HeavyItalic, UiKit.Fit(bn, UiKit.HeavyItalic, 8.4f, slotW - U(4), 6.5f), open ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleCenter);
            string sn = st == 0 ? "FREE" : StatusNames[st];
            float es = U(13), tw = UiKit.Width(sn, UiKit.Heavy, 7f);
            float sx = r.center.x - (es + U(3) + tw) * 0.5f;
            StatusEmblem(new Rect(sx, r.yMax + U(19), es, es), st);
            UiKit.Text(new Rect(sx + es + U(3), r.yMax + U(19), tw + U(4), es), sn, UiKit.Heavy, 7f, st == 0 ? UiKit.InkSub : StatusInk(st));
        }
        UiKit.PopAlpha();
        if (EarthHome.Square(new Rect(x0 + U(14), f.bottom - U(38) - U(48), U(44), U(44)), UiKit.IconBack, false)) Back();
    }

    // ---- Home's strip of your card (in the driver block, where the ratings were): picture, status emblem, title and level,
    // the ranked medal; true when tapped (opens the card page)
    static bool CardStrip(Rect r)
    {
        var c = MyCard();
        bool hit = UiKit.Press(r, true, out float pr);
        int t = c.status;
        Color fc = t == 0 ? new Color(0.31f, 0.32f, 0.36f) : t >= 5 ? CardGold : StatusCol[t];
        UiKit.Slant(r, fc);
        UiKit.Slant(UiKit.SlantGrow(r, -Mathf.Max(1f, U(1.5f))), Color.Lerp(UiKit.Chip, UiKit.ChipHi, pr));
        float sk = UiKit.SlantW(r.height), h = r.height, ps = h - U(14), x = r.x + sk * 0.5f + U(8), y = r.y + U(7);
        // narrow screens (4:3, 16:10): the medal goes first, then the emblem, so the title always has room
        bool medal = r.width >= U(210), emblem = r.width >= U(165);
        CardPicture(new Rect(x, y, ps, ps), c.picture);
        x += ps + U(6);
        // idle motion (Adi, Dec 17): the emblem and the medal glow softly and pop in turn (UiKit.BadgeIdle)
        if (emblem) { var er = new Rect(x - U(2), r.y + U(3), h - U(6), h - U(6)); UiKit.IdleGlow(er, 0.5f, UiKit.Fg, 0.08f); StatusEmblem(UiKit.Pop(er, 0.5f), t); x += h - U(4); }
        float bs = h - U(10), bx = medal ? r.xMax - sk * 0.5f - U(10) - bs : r.xMax - sk * 0.5f - U(6);
        float tw = bx - x - U(4);
        string title = StatusNames[t];
        UiKit.Text(new Rect(x, r.y + U(7), tw, U(20)), title, UiKit.HeavyItalic, UiKit.Fit(title, UiKit.HeavyItalic, 15f, tw, 8f), StatusInk(t));
        UiKit.Text(new Rect(x, r.y + h * 0.5f + U(2), tw, U(14)), c.lv, UiKit.Heavy, 8.4f, UiKit.InkSub);
        if (medal)
        {
            var mc0 = GUI.color; if (!c.ranked) GUI.color = new Color(mc0.r * 0.6f, mc0.g * 0.6f, mc0.b * 0.6f, mc0.a);   // (solid, darker: as above)
            UiKit.BadgeIdle(new Rect(bx, r.center.y - bs * 0.5f, bs, bs), c.rankCell, -1, 0.75f);
            GUI.color = mc0;
        }
        return hit;
    }
}
