// SeasonUI.cs — the career pages and the qualifying results, drawn with IMGUI through MenuUI in the "F · Soft dark" look
// (UiKit.cs: soft dark page, dark greys and off-white, the masthead, Back as a text link, secondary actions as raised grey slanted blocks and
// the one accent-coloured slanted button with its arrow at the bottom):
//  * Story cards (Story.cs): full-screen, one at a time: a chapter (the giant round number in heavy italic with a
//    thin accent bar, big type, 1-3 lines), a message (Mia, Lena) or a quote (Raske) beside a portrait silhouette on a
//    grey slanted plate, a memory of Teo (faded, his helmet), the weekend's goals (slanted boxes; after the race: black
//    with a tick = met, MET / MISSED tags). Tap anywhere or "Continue"; "Skip" ends the run of cards.
//  * Career hub (Home's RACE / Continue career, the results' "Next round"): career · season · tier · difficulty, the
//    round as the title, your standing on the right as a black card (position in heavy italic, points, team with a
//    small mark in its colour, the gap to Raske), the 10-round calendar strip as slanted cells (done rounds grey with
//    your result, the next one black, the rest framed), then three columns: this round's goals and the season's goals
//    with boxes, the drivers' top five + you, the teams' top three + yours + the rival team (tagged RIVAL). The accent
//    button: Qualifying / Race (the grid is set) / Next season. Black blocks: Practice, Skip qualifying (= start from
//    the back), Difficulty (tap: the next preset), Setup (laps, weather). "All" opens the full tables (drivers / teams
//    / calendar, the pill tabs) with "New career" (asks twice: accent when armed) and "Prologue".
//  * Contract offers (a new career: the first page; the story starts after "Sign", for that team): the midfield teams as grey slanted cells with a small mark in
//    the team's colour (the chosen one black with a thin accent bar), the difficulty presets (Easy ... Master, Custom)
//    as the pill tabs with what each sets; "Sign" starts the career (Season.New: his suit is the team's) and its story.
//  * Qualifying results: your position as the giant italic figure with the accent bar, your best and pole, the
//    classification with gaps, the "Start race" button (grid = this order) or the "Menu" link. In a career the grid is
//    saved at once.
//  * Story films (StoryFilm.cs, Settings > GAME "Story": Film / Cards / Off, pref "storyMode"): Film plays each run of
//    cards that have a 3D scene as one real-time film (FilmStep; the goals cards stay cards); Cards = the cards only;
//    Off = only the goals cards. "Prologue" on the full-tables page plays the prologue again.
// Tables and strings are rebuilt only when the career changes (a session, a new season, the difficulty), not per frame.
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public sealed class SeasonUI
{
    readonly MenuUI m;
    public Qualifying lastQuali;
    int tab;                 // full tables: 0 drivers, 1 teams, 2 calendar
    bool picking, confirmNew, full; int pickTeam, pickDiff;
    static readonly string[] TabNames = { "Drivers", "Teams", "Calendar" };
    List<StoryCard> cards; int cardIdx;
    int filmTo = -1, filmRefusedAt = -1; // the film of cards [cardIdx, filmTo) is playing / from this card on no film (one could not start)

    public SeasonUI(MenuUI menu) { m = menu; }

    public void ShowQuali(Qualifying q)
    {
        lastQuali = q;
        var l = q.Classified(); // once per session: a pole counts in the driver's career stats (MenuDriver.cs)
        if (l.Count > 1 && l[0].Player && !double.IsNaN(l[0].best)) MenuProfile.RecordPole();
        // a career round: the grid is saved now (leaving from here keeps it; no second go at qualifying)
        if (m.mode == MenuUI.ModeChampionship && Season.Active && !Season.Over && Season.Data.stage == Season.StageQuali)
        {
            var ids = new List<int>(l.Count); int pos = 0;
            for (int i = 0; i < l.Count; i++)
            {
                int id = l[i].Player ? 0 : Season.IdOf(l[i].who);
                if (id < 0) continue;
                if (id == 0 && !double.IsNaN(l[i].best)) pos = ids.Count + 1;
                ids.Add(id);
            }
            Season.SetGrid(ids.ToArray(), pos);
        }
    }

    // the career: Home, Play, the results' "Next round". Settles a session left behind, then the story due, then the hub.
    public void Open()
    {
        if (!Season.Active) Season.Load();
        m.mode = MenuUI.ModeChampionship; PlayerPrefs.SetInt("gameMode", m.mode);
        confirmNew = false; full = false;
        m.page = MenuUI.Page.Season;
        if (!Season.Active) { StartNew(); return; }
        picking = false; pickTeam = Season.Data.team;
        BuildStory();
    }

    // Android back / Escape on the career page
    public void Back()
    {
        if (cards != null) { EndCards(); return; }
        if (picking && Season.Active) { picking = false; return; }
        if (full) { full = false; return; }
        m.GoHome();
    }

    void StartNew()
    {
        Season.Data = null; // the old save stays on disk until "Sign" (Back = it comes back on the next Open)
        cards = null; cardIdx = 0; filmTo = filmRefusedAt = -1; picking = true; // (the contract is picked first: the story starts at the signing, for that team)
        confirmNew = false; full = false;
        pickTeam = BestOffer(); // (the fastest team that signs a driver of his level; before Dec 12: the first midfield team)
        pickDiff = Difficulty.Current; // Custom stays Custom: nothing the player set changes unless he picks a preset
    }

    void BuildStory()
    {
        var d = Season.Data; var l = new List<StoryCard>();
        Season.ResolvePending(); // qualifying left = no time; a race left on Hard+ = retired (Season.cs)
        if (!d.prologue) { l.AddRange(Story.Prologue()); d.prologue = true; } // (an old save: the story, now with his team)
        if (d.storyPost < d.results.Count) { l.AddRange(Story.PostRound(d.results.Count - 1)); d.storyPost = d.results.Count; }
        if (Season.Over) { if (!d.endShown) { l.AddRange(Story.SeasonEnd()); d.endShown = true; } }
        else if (d.storyPre < d.round) { l.AddRange(Story.PreRound()); d.storyPre = d.round; }
        else if (d.goalsFor != d.round) Career.FreezeGoals();
        Season.Save();
        cards = l.Count > 0 ? StoryFilms.Filter(l) : null; cardIdx = 0; filmTo = filmRefusedAt = -1; cacheKey = int.MinValue;
    }
    void EndCards() { cards = null; cardIdx = 0; filmTo = filmRefusedAt = -1; cacheKey = int.MinValue; }

    // Story = Film: the run of cards with a 3D scene from cardIdx on plays as one film (StoryFilm.cs: the game draws it
    // instead of this page; the result comes back here when it ends). True = nothing else to draw this frame.
    bool FilmStep()
    {
        if (StoryFilms.Busy) { UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), Color.black); return true; }
        if (filmTo >= 0)
        {
            int to = filmTo; filmTo = -1;
            if (StoryFilms.TakeResult()) { cardIdx = to; if (cardIdx >= cards.Count) { EndCards(); return true; } }
            else filmRefusedAt = cardIdx; // it did not start: these as cards
        }
        if (StoryFilms.Mode != StoryFilms.ModeFilm || (filmRefusedAt >= 0 && cardIdx >= filmRefusedAt) || cardIdx >= cards.Count || cards[cardIdx].scene == StoryCard.SNone) return false;
        int j = cardIdx; while (j < cards.Count && cards[j].scene != StoryCard.SNone) j++;
        if (!StoryFilms.Request(cards, cardIdx, j)) { filmRefusedAt = cardIdx; return false; }
        filmTo = j;
        UiKit.Rect(new Rect(0, 0, Screen.width, Screen.height), Color.black); // (the film starts on the next frame, from black)
        return true;
    }

    static float U(float v) => UiKit.U(v);

    // ---------------------------------------------------------------- shared page parts
    // page frame: the paper page and the masthead (nav: the PLAY item underlined; false: the wordmark and a caption)
    UiKit.Frame Page(bool nav, string caption = null)
    {
        UiKit.PaperPage();
        if (nav) return m.Masthead(UiKit.NavPlay, 72f);
        var f = UiKit.PaperFrame(72f);
        UiKit.Masthead(f, UiKit.NavNone, false, caption);
        return f;
    }

    // kicker, big title (ExtraBold), one line under it
    static void Header(string scr, UiKit.Frame f, float w, string eyebrow, string title, string sub)
    {
        float e0 = UiKit.Enter(scr, 0), e1 = UiKit.Enter(scr, 1), e2 = UiKit.Enter(scr, 2);
        UiKit.PushAlpha(e0); UiKit.Kicker(new Rect(f.x0, f.top - U(4), w, U(14)), eyebrow, UiKit.Fit(UiKit.Caps(eyebrow), UiKit.Body, 10f, w, 7f)); UiKit.PopAlpha();
        UiKit.PushAlpha(e1);
        string tu = UiKit.Upper(title);
        UiKit.Text(UiKit.Rise(new Rect(f.x0 - U(1), f.top + U(8), w, U(30)), e1, 10f), tu, UiKit.HeavyItalic, UiKit.Fit(tu, UiKit.HeavyItalic, 23f, w, 14f), UiKit.Fg);
        UiKit.PopAlpha();
        if (sub != null) { UiKit.PushAlpha(e2); UiKit.Text(new Rect(f.x0, f.top + U(37), w, U(16)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 11f, w, 8f), UiKit.InkSub); UiKit.PopAlpha(); }
    }

    // the action row: the red button on the right; returns true when it is tapped
    static float PrimaryW(string label, float size = 16f) => Mathf.Max(U(170) * size / 16f, UiKit.BlackButtonWidth(label, size));
    static bool Primary(UiKit.Frame f, string label, float size = 16f)
    {
        float w = PrimaryW(label, size);
        return UiKit.BlackButton(new Rect(f.x1 - w, f.actY - U(24), w, U(48)), label, size);
    }
    // a text link in the action row at x (Back, Hub, Menu); returns true when tapped, x moves on past it
    static bool LinkAt(UiKit.Frame f, ref float x, string title, string sub, bool armed = false)
    {
        float w = UiKit.LinkWidth(title, sub) + U(12);
        bool hit = UiKit.Link(new Rect(x, f.actY - U(22), w, U(44)), title, sub, true, 13f, TextAnchor.MiddleLeft, armed);
        x += w + U(14);
        return hit;
    }
    // a black slanted block in the action row at x (sub = null: the title only); returns true when tapped
    static bool BtnAt(UiKit.Frame f, ref float x, string title, string sub, bool armed = false, float size = 12f)
    {
        float w = UiKit.InkButtonWidth(title, sub, size);
        bool hit = UiKit.InkButton(new Rect(x, f.actY - U(22), w, U(44)), title, sub, size, true, armed);
        x += w + U(8);
        return hit;
    }

    static void Head(Rect r, string s, TextAnchor a = TextAnchor.MiddleLeft) => UiKit.Kicker(r, s, 8.5f, a);
    // the ink rule under a table's column heads
    static void HeadRule(float x0, float x1, float y) => UiKit.Rect(new Rect(x0, Mathf.Round(y), x1 - x0, Mathf.Max(2f, Mathf.Round(U(1.6f)))), UiKit.RuleStrong);
    // a team's colour: a short slanted bar in a table row
    static void TeamMark(float x, float y, float rh, Color c) { float h = rh * 0.52f; UiKit.Slant(new Rect(x, y + (rh - h) * 0.5f, Mathf.Round(U(4f)) + UiKit.SlantW(h), h), c); }

    // a goal's box (slanted): black with a white tick = met, grey framed in ink = on course, an ink frame = open, grey
    // with a dash = missed
    static void Box(Rect r, int state)
    {
        r.width += UiKit.SlantW(r.height);
        float bt = Mathf.Max(2f, Mathf.Round(U(1.3f)));
        if (state == Career.Done) { UiKit.Slant(r, UiKit.Chosen); float k = r.height * 0.8f; UiKit.Icon(new Rect(r.center.x - k * 0.5f, r.center.y - k * 0.5f, k, k), UiKit.IconCheck, UiKit.Fg); }
        else if (state == Career.OnCourse) UiKit.SlantFrame(r, UiKit.Fg, UiKit.ChipHi, bt);
        else if (state == Career.Failed) { UiKit.Slant(r, UiKit.Chip); UiKit.Rect(new Rect(r.x + r.width * 0.28f, r.center.y - bt * 0.5f, r.width * 0.44f, bt), UiKit.InkMuted); }
        else UiKit.SlantFrame(r, UiKit.InkSub, UiKit.Paper, bt);
    }

    // ================================================================ story cards
    static readonly string[] CardKeys = MakeKeys(12);
    static string[] MakeKeys(int n) { var a = new string[n]; for (int i = 0; i < n; i++) a[i] = "card" + i; return a; }
    int sizeKey = -1; float titleSize, bodySize;
    string cardCaption; int cardCaptionFor = -1;

    void DrawCard()
    {
        var c = cards[Mathf.Clamp(cardIdx, 0, cards.Count - 1)];
        string scr = CardKeys[cardIdx % CardKeys.Length];
        if (cardCaptionFor != cards.Count * 100 + cardIdx)
        {
            cardCaptionFor = cards.Count * 100 + cardIdx;
            cardCaption = Season.Active ? "Career  ·  season " + Season.Data.seasonNo + "  ·  " + Season.TierNames[Season.Tier] + " tier  ·  " + (cardIdx + 1) + " / " + cards.Count
                                        : "Career  ·  " + (cardIdx + 1) + " / " + cards.Count;
        }
        var f = Page(false, cardCaption);
        float e0 = UiKit.Enter(scr, 0, 0.06f, 0.45f), e1 = UiKit.Enter(scr, 1, 0.06f, 0.5f), e2 = UiKit.Enter(scr, 3, 0.06f, 0.5f);

        // a tap anywhere on the card: the next one
        var content = new Rect(f.safe.x, f.head + U(2), f.safe.width, f.foot - f.head - U(4));
        bool next = UiKit.Press(content, true, out float _);

        bool portrait = c.kind == StoryCard.Message || c.kind == StoryCard.Quote || c.kind == StoryCard.Memory;
        float pw = portrait ? Mathf.Min(U(150), f.w * 0.22f) : 0f;
        float x = f.x0, w = f.w - (portrait ? pw + U(40) : 0f);
        float top = f.top + U(18), bottom = f.foot - U(16);

        if (c.kind == StoryCard.Goals) DrawGoalsCard(c, f, scr);
        else
        {
            // the giant red figure (round number, final position) on chapter cards
            if (c.figure != null)
            {
                const float fs = 120f;
                float fw = UiKit.Width(c.figure, UiKit.HeavyItalic, fs);
                UiKit.PushAlpha(e0);
                UiKit.BigNumberBar(UiKit.Rise(new Rect(x - U(4), top - U(6), fw + U(10), U(130)), e0, 16f), c.figure, fs, UiKit.Fg, UiKit.Team);
                UiKit.PopAlpha();
                x += fw + U(44); w -= fw + U(44);
            }
            // sizes once per card and screen: the title as big as fits (up to 3 lines)
            Font tf = c.kind == StoryCard.Chapter || c.kind == StoryCard.Quote || c.kind == StoryCard.Memory && c.title.StartsWith("“", System.StringComparison.Ordinal) ? UiKit.HeavyItalic : UiKit.Heavy;
            int sk = cardIdx * 100000 + cards.Count * 1000 + Screen.height + Mathf.RoundToInt(w);
            float maxTitleH = (bottom - top) * (c.body != null ? 0.62f : 0.85f);
            if (sk != sizeKey)
            {
                sizeKey = sk; titleSize = 32f;
                while (titleSize > 16f && UiKit.Height(c.title, tf, titleSize, w) > maxTitleH) titleSize -= 2f;
                bodySize = 14f;
            }
            float th = UiKit.Height(c.title, tf, titleSize, w), bh = c.body != null ? UiKit.Height(c.body, UiKit.Body, bodySize, w) : 0f;
            float total = U(22) + th + (c.body != null ? U(14) + bh : 0f);
            float y = Mathf.Max(top, (top + bottom) * 0.5f - total * 0.5f);
            UiKit.PushAlpha(e0);
            UiKit.Kicker(new Rect(x, y, w, U(14)), c.kicker, c.kind == StoryCard.Chapter ? UiKit.Fg : UiKit.InkSub, UiKit.Fit(UiKit.Caps(c.kicker), UiKit.Heavy, 9.2f, w, 7f));
            UiKit.PopAlpha();
            y += U(22);
            UiKit.PushAlpha(e1);
            UiKit.Text(UiKit.Rise(new Rect(x, y, w, th + U(4)), e1, 12f), c.title, tf, titleSize, c.kind == StoryCard.Memory ? UiKit.InkSub : UiKit.Fg, TextAnchor.UpperLeft, true);
            UiKit.PopAlpha();
            y += th + U(14);
            if (c.body != null)
            {
                UiKit.PushAlpha(e2);
                UiKit.Text(new Rect(x, y, w, bh + U(4)), c.body, UiKit.Body, bodySize, UiKit.InkSub, TextAnchor.UpperLeft, true);
                UiKit.PopAlpha();
            }
            if (portrait)
            {
                float ph = Mathf.Min(bottom - top - U(20), pw * 1.25f);
                var pr = new Rect(f.x1 - pw, (top + bottom) * 0.5f - ph * 0.5f - U(6), pw, ph);
                UiKit.PushAlpha(e1);
                Portrait(UiKit.Slide(pr, e1, 14f), c.who);
                UiKit.PopAlpha();
            }
        }

        // the action row: Skip (all the cards), ticks for the run, Continue
        bool last = cardIdx >= cards.Count - 1;
        string label = last ? (Season.Over ? "Standings" : "To the hub") : "Continue";
        float bw = Mathf.Max(U(170), UiKit.BlackButtonWidth(label));
        if (UiKit.BlackButton(new Rect(f.x1 - bw, f.actY - U(24), bw, U(48)), label)) next = true;
        float lx = f.x0;
        bool skip = !last && BtnAt(f, ref lx, "Skip", "All the story cards");
        // progress: one slanted tick per card, the current one red
        int n = cards.Count; float dg = U(14), dx = (f.x0 + f.x1) * 0.5f - (n - 1) * dg * 0.5f;
        for (int i = 0; i < n; i++) UiKit.Slant(new Rect(dx + i * dg - U(5), f.actY - U(3), U(10), U(6)), i == cardIdx ? UiKit.Team : i < cardIdx ? UiKit.InkSub : UiKit.PaperTrack);
        if (skip) EndCards();
        else if (next) { if (last) EndCards(); else cardIdx++; }
    }

    // the weekend's goals, or the result with them ticked
    void DrawGoalsCard(StoryCard c, UiKit.Frame f, string scr)
    {
        float e0 = UiKit.Enter(scr, 0, 0.06f, 0.45f), e1 = UiKit.Enter(scr, 1, 0.06f, 0.5f);
        float x = f.x0, w = f.w, top = f.top + U(14);
        if (c.figure != null)
        {
            const float fs = 110f;
            float fw = UiKit.Width(c.figure, UiKit.HeavyItalic, fs);
            UiKit.PushAlpha(e0);
            UiKit.BigNumberBar(UiKit.Rise(new Rect(x - U(4), top - U(8), fw + U(10), U(120)), e0, 16f), c.figure, fs, UiKit.Fg, UiKit.Team);
            UiKit.PopAlpha();
            x += fw + U(46); w -= fw + U(46);
        }
        UiKit.PushAlpha(e0);
        UiKit.Kicker(new Rect(x, top, w, U(14)), c.kicker, UiKit.InkSub, UiKit.Fit(UiKit.Caps(c.kicker), UiKit.Heavy, 9.5f, w, 7f));
        string gt = UiKit.Upper(c.title);
        UiKit.Text(UiKit.Rise(new Rect(x, top + U(18), w, U(34)), e0, 10f), gt, UiKit.HeavyItalic, UiKit.Fit(gt, UiKit.HeavyItalic, 26f, w, 15f), UiKit.Fg);
        UiKit.PopAlpha();
        float y = top + U(66), rh = U(40);
        UiKit.Rect(new Rect(x, y - U(7), w, Mathf.Max(2f, Mathf.Round(U(2f)))), UiKit.RuleStrong);
        if (c.goals != null)
            for (int i = 0; i < c.goals.Length; i++)
            {
                var g = c.goals[i]; if (g == null) continue;
                float ei = UiKit.Enter(scr, 2 + i, 0.08f, 0.45f);
                UiKit.PushAlpha(ei);
                var r = UiKit.Slide(new Rect(x, y + i * rh, w, rh), ei, 12f);
                float bs = Mathf.Round(U(18));
                Box(new Rect(r.x, r.center.y - bs * 0.5f, bs, bs), c.judged ? (g.done ? Career.Done : Career.Failed) : Career.Open);
                UiKit.Text(new Rect(r.x + bs + U(18), r.y, r.width - bs - U(90), r.height), g.text, UiKit.Heavy, UiKit.Fit(g.text, UiKit.Heavy, 17f, r.width - bs - U(100), 11f), c.judged && !g.done ? UiKit.InkSub : UiKit.Fg);
                if (c.judged)
                {
                    string mt = g.done ? "MET" : "MISSED"; float mw = UiKit.StampWidth(mt, 9f) + U(6);
                    UiKit.Stamp(new Rect(r.xMax - mw, r.center.y - U(9), mw, U(18)), mt, g.done ? UiKit.Chosen : UiKit.Chip, g.done ? UiKit.Fg : UiKit.InkSub, 9f);
                }
                UiKit.Hair(r.x, r.xMax, r.yMax - UiKit.HairPx, UiKit.PaperTrack);
                UiKit.PopAlpha();
            }
        if (c.footer != null)
        {
            UiKit.PushAlpha(e1);
            UiKit.Kicker(new Rect(x, y + 2 * rh + U(10), w, U(16)), c.footer, 10f);
            UiKit.PopAlpha();
        }
    }

    // a portrait plate: a head-and-shoulders silhouette on a tint, the speaker's name under it. Teo is a memory:
    // grey, in his old helmet. Mia is small, with a red hair band. Raske wears Tavrin's colour at the collar.
    static void Portrait(Rect r, int who)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        Color ink = who == StoryCard.Teo ? UiKit.InkMuted : UiKit.Fg;
        float s = who == StoryCard.Mia ? 0.78f : 1f, cx = r.center.x, baseY = r.yMax;
        float headR = r.width * 0.17f * s, headY = baseY - r.height * 0.52f * s;
        float sw = r.width * 0.74f * s, sh = r.height * 0.36f * s;
        // shoulders (taller than shown: the plate's bottom cuts them square)
        UiKit.Rect(new Rect(cx - sw * 0.5f, baseY - sh, sw, sh + sh * 0.6f), ink, sw * 0.42f / U(1));
        UiKit.Rect(new Rect(cx - headR * 0.45f, headY + headR * 0.6f, headR * 0.9f, baseY - sh - headY), ink); // neck
        if (who == StoryCard.Teo || who == StoryCard.Mate)
        {
            // the helmet: a bigger shell, the visor as a paper band, a stripe over the top (Teo: red; the team-mate: his team's)
            float hr = headR * 1.3f;
            UiKit.Rect(new Rect(cx - hr, headY - hr, 2 * hr, 2 * hr * 0.98f), ink, hr / U(1));
            UiKit.Rect(new Rect(cx - hr * 0.78f, headY - hr * 0.1f, hr * 1.5f, hr * 0.38f), UiKit.Paper, hr * 0.12f / U(1));
            UiKit.Rect(new Rect(cx - hr * 0.12f, headY - hr, hr * 0.24f, hr * 0.85f), who == StoryCard.Mate && Season.Active ? Season.TeamColour(Season.Data.team) : UiKit.Red);
        }
        else
        {
            UiKit.Rect(new Rect(cx - headR, headY - headR, 2 * headR, 2 * headR), ink, headR / U(1));
            if (who == StoryCard.Mia) UiKit.Rect(new Rect(cx - headR * 0.95f, headY - headR * 0.62f, headR * 1.9f, Mathf.Max(2f, headR * 0.2f)), UiKit.Red, 1f);
        }
        // the collar: the team's colour
        Color col = who == StoryCard.Viktor || who == StoryCard.Nico ? Season.Colour(Season.RivalId)
                  : (who == StoryCard.Boss || who == StoryCard.Mate) && Season.Active ? Season.TeamColour(Season.Data.team) : UiKit.PaperTrack;
        if (who != StoryCard.Teo && who != StoryCard.Mia) UiKit.Rect(new Rect(cx - sw * 0.16f, baseY - sh, sw * 0.32f, Mathf.Max(2f, sh * 0.14f)), col);
        // cut the plate's bottom square; a bar in the speaker's colour, the name under it
        UiKit.Rect(new Rect(r.x - U(2), baseY, r.width + U(4), sh), UiKit.Paper);
        Color sc = who == StoryCard.Teo ? UiKit.InkMuted : UiKit.Fg;
        UiKit.Rect(new Rect(r.x, baseY, r.width, Mathf.Max(3f, Mathf.Round(U(3f)))), sc);
        string nm = who == StoryCard.Teo ? Story.TeoName : who == StoryCard.Mia ? Story.MiaName : who == StoryCard.Boss ? Story.BossName : who == StoryCard.Viktor ? "Viktor Raske" : "Nico Raske";
        UiKit.Kicker(new Rect(r.x, baseY + U(6), r.width, U(14)), nm, 8.5f, TextAnchor.MiddleCenter);
    }

    // ================================================================ the hub
    int cacheKey = int.MinValue;
    int[] st, ts; int rank;
    string[] drvPts, drvMove, drvTeam, teamPts, teamDrivers, calGp, calCircuit, calRes, calCode, calMine, calNum;
    Color[] moveCol;
    string hubEyebrow, hubTitle, hubSub, nextKick, nextTitle, teamSub, statPos, statPts, statTeam, statGap, diffSub;
    readonly List<int> colDrivers = new List<int>(8), colTeams = new List<int>(6);
    string[] colDrvPos = new string[8], colTeamPos = new string[6];
    readonly string[] sgText = new string[Career.SeasonGoalCount]; readonly int[] sgState = new int[Career.SeasonGoalCount];
    readonly int[] rgState = new int[4];

    void Refresh()
    {
        var d = Season.Data;
        int key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(d) ^ (d.round * 7919) ^ (d.results.Count * 104729) ^ (m.lapsIdx * 131) ^ (m.qualiIdx * 1031)
                ^ (d.team * 17) ^ (d.stage * 524287) ^ (Difficulty.Current * 37) ^ (d.seasonNo * 999331) ^ Mathf.RoundToInt(Difficulty.LastXp * 100f) * 7;
        if (key == cacheKey && st != null) return;
        cacheKey = key;
        bool over = Season.Over;
        st = Season.Standings(); ts = Season.TeamStandings(); rank = System.Array.IndexOf(st, 0) + 1;
        int n = st.Length;
        drvPts = new string[n]; drvMove = new string[n]; drvTeam = new string[n]; moveCol = new Color[n];
        for (int i = 0; i < n; i++)
        {
            int id = st[i];
            drvPts[i] = d.points[id].ToString();
            drvTeam[i] = Season.Teams[Season.TeamOf(id)];
            int prev = d.prevRank != null && id < d.prevRank.Length ? d.prevRank[id] : 0;
            if (prev > 0 && d.results.Count >= 2 && prev != i + 1)
            {
                bool up = prev > i + 1;
                drvMove[i] = up ? "+" + (prev - i - 1) : "-" + (i + 1 - prev);
                moveCol[i] = up ? UiKit.GoodInk : UiKit.InkSub; // gains good (green), drops quiet grey
            }
        }
        teamPts = new string[ts.Length]; teamDrivers = new string[ts.Length];
        for (int i = 0; i < ts.Length; i++)
        {
            int t = ts[i]; teamPts[i] = Season.TeamPoints(t).ToString();
            var sb = new System.Text.StringBuilder();
            for (int id = 0; id < Season.RosterCount; id++) if (Season.TeamOf(id) == t) { if (sb.Length > 0) sb.Append("   "); sb.Append(Season.Name(id)).Append("  ").Append(d.points[id]); }
            teamDrivers[i] = sb.ToString();
        }
        int R = Season.Rounds;
        calGp = new string[R]; calCircuit = new string[R]; calRes = new string[R]; calCode = new string[R]; calMine = new string[R]; calNum = new string[R];
        for (int r = 0; r < R; r++)
        {
            calGp[r] = Season.GpNames[r]; calCircuit[r] = Circuits.All[Season.CircuitIndex(r)].name; calCode[r] = (r + 1) + "  " + Season.GpCodes[r]; calNum[r] = (r + 1).ToString();
            if (r < d.results.Count)
            {
                int me = Season.FinishOf(r); bool dnf = d.results[r].dnf;
                calRes[r] = Season.Winner(r) + "  ·  you " + (dnf ? "DNF" : "P" + me);
                calMine[r] = dnf ? "DNF" : "P" + me;
            }
        }
        string tier = Season.TierNames[Season.Tier] + " tier";
        hubEyebrow = "Career  ·  season " + d.seasonNo + "  ·  " + tier + "  ·  " + Difficulty.Name;
        hubTitle = over ? "SEASON COMPLETE" : "ROUND " + (d.round + 1) + " OF " + R + "  ·  " + Season.GpNames[d.round].ToUpperInvariant();
        string grid = d.stage == Season.StageGrid || d.stage == Season.StageRace ? (d.qualiPos > 0 ? "on the grid P" + d.qualiPos : "starting from the back") : "qualifying " + MenuUI.QualiMinutes[m.qualiIdx] + " min";
        nextKick = over ? "Season " + d.seasonNo + "  \u00b7  complete" : "Next  \u00b7  round " + (d.round + 1) + " of " + R;
        nextTitle = over ? "SEASON COMPLETE" : Season.GpNames[d.round].ToUpperInvariant();
        teamSub = tier + "  \u00b7  " + CarConfig.ClassNames[Season.TierClass];
        hubSub = over ? "Champion: " + Season.Name(st[0]) + "  ·  you P" + rank + (d.tier < Season.TierPremier ? (rank <= Season.PromoteTop ? "  ·  promoted" : "  ·  top " + Season.PromoteTop + " move up") : "")
                      : Circuits.All[Season.CircuitIndex(d.round)].name + "  ·  " + CarConfig.ClassNames[Season.TierClass] + "  ·  " + MenuUI.LapCounts[m.lapsIdx] + " laps  ·  " + grid;
        statPos = d.results.Count > 0 ? "P" + rank : "P—"; statPts = d.points[0] + " pts"; statTeam = Season.Teams[d.team];
        int gap = Career.RivalGap();
        statGap = Season.RivalName + " P" + Season.Rank(Season.RivalId) + "  ·  " + (gap > 0 ? "you +" + gap : gap < 0 ? "you –" + (-gap) : "level") + " pts";
        diffSub = Difficulty.Name + "  ·  " + Difficulty.XpLabel(Difficulty.Current == Difficulty.Custom ? Difficulty.LastXp : Difficulty.Xp[Difficulty.Current]);

        // the columns: drivers' top five + you, teams' top three + yours + the rival team
        colDrivers.Clear(); for (int i = 0; i < n && colDrivers.Count < 5; i++) colDrivers.Add(i);
        if (rank > 5) colDrivers.Add(rank - 1);
        for (int i = 0; i < colDrivers.Count; i++) colDrvPos[i] = (colDrivers[i] + 1).ToString();
        colTeams.Clear(); for (int i = 0; i < ts.Length && colTeams.Count < 3; i++) colTeams.Add(i);
        int myT = System.Array.IndexOf(ts, d.team), rvT = System.Array.IndexOf(ts, d.rivalTeam);
        if (myT >= 3) colTeams.Add(myT);
        if (rvT >= 3 && rvT != myT) colTeams.Add(rvT);
        colTeams.Sort();
        for (int i = 0; i < colTeams.Count; i++) colTeamPos[i] = (colTeams[i] + 1).ToString();
        // goals
        if (!over && d.goalsFor != d.round) Career.FreezeGoals();
        Career.SeasonGoals(sgText, sgState);
        for (int i = 0; i < rgState.Length; i++) rgState[i] = Career.Open;
        if (!over)
            for (int i = 0; i < d.goals.Count && i < rgState.Length; i++)
                if (d.goals[i].kind == Career.GoalQuali && (d.stage == Season.StageGrid || d.stage == Season.StageRace))
                    rgState[i] = d.qualiPos > 0 && d.qualiPos <= d.goals[i].n ? Career.Done : Career.Failed; // known after qualifying
    }

    public MenuUI.Choice DrawHub(ref int map)
    {
        if (cards != null && cards.Count > 0) { if (!FilmStep() && cards != null) DrawCard(); return MenuUI.Choice.None; }
        if (picking || !Season.Active) { DrawPick(); return MenuUI.Choice.None; }
        Refresh();
        if (full) { DrawFull(); return MenuUI.Choice.None; }
        var d = Season.Data; bool over = Season.Over;
        const string scr = "season";
        var f = Page(true);

        // (Dec 14, Adi: the canvas v2 design) the title; YOUR TEAM and the 10-round CALENDAR on the left; the next round as a big
        // photo card; STANDINGS (P, points, the top five + you, All = the full tables); THIS ROUND / SEASON goals. A narrow
        // screen drops the photo card and the header carries the round instead.
        float bx0 = f.x0, W = f.w, gap = Mathf.Max(3f, U(8f));
        bool wide = W >= U(620);
        float by = f.top + U(wide ? 46 : 58), bb = f.foot - U(10), bh = bb - by;
        if (wide)
        {
            float e0 = UiKit.Enter(scr, 0);
            UiKit.PushAlpha(e0);
            UiKit.Kicker(new Rect(f.x0 + U(2), f.top - U(6), W * 0.6f, U(14)), hubEyebrow, UiKit.Fit(UiKit.Caps(hubEyebrow), UiKit.Heavy, 8.6f, W * 0.6f, 6.5f));
            float tw0 = UiKit.Width("CHAMPIONSHIP", UiKit.HeavyItalic, 26f);
            UiKit.Text(new Rect(f.x0, f.top + U(6), tw0 + U(8), U(34)), "CHAMPIONSHIP", UiKit.HeavyItalic, 26f, UiKit.Fg);
            UiKit.Slant(new Rect(f.x0 + tw0 + U(6), f.top + U(13), U(7), U(20)), UiKit.Team);
            UiKit.PopAlpha();
        }
        else Header(scr, f, W, hubEyebrow, hubTitle, hubSub);
        const float sk = UiKit.SkewPanel;
        float lw = Mathf.Round(W * (wide ? 0.22f : 0.3f)), pw = wide ? Mathf.Round(W * 0.31f) : 0f, sw = Mathf.Round(W * (wide ? 0.25f : 0.36f));
        float es = UiKit.Enter(scr, 3);
        UiKit.PushAlpha(es);
        float th = Mathf.Round(Mathf.Min(U(62), bh * 0.34f));
        TeamTile(UiKit.Rise(new Rect(bx0, by, lw, th), es, 8f));
        CalendarTile(UiKit.Rise(new Rect(bx0, by + th + gap, lw, bh - th - gap), es, 8f), over);
        float x = bx0 + lw + U(12);
        if (wide) { NextTile(UiKit.Rise(new Rect(x, by, pw, bh), es, 10f)); x += pw + U(12); }
        StandingsTile(UiKit.Rise(new Rect(x, by, sw, bh), es, 10f));
        x += sw + U(12);
        GoalsTile(UiKit.Rise(new Rect(x, by, f.x1 - x, bh), es, 10f), over);
        UiKit.PopAlpha();

        // the action row
        float eb = UiKit.Enter(scr, 6);
        UiKit.PushAlpha(eb);
        int hit = -1; float lx = f.x0;
        string prim = over ? "Next season" : d.stage == Season.StageGrid ? "Race" : "Qualifying";
        bool skipQ = !over && d.stage == Season.StageNone;
        HubRowFit(f, prim, skipQ, over);
        if (Primary(f, prim, 16f * hubK)) hit = over ? 5 : d.stage == Season.StageGrid ? 4 : 3;
        if (LinkAt(f, ref lx, "‹  Back", "Home")) hit = 0;
        // the black blocks: with their sub-lines when they fit beside the primary button, else the titles only, smaller
        // on a narrow screen (HubRowFit)
        float bs = 12f * hubK;
        if (!over)
        {
            if (BtnAt(f, ref lx, "Practice", hubSubs ? "Free practice" : null, false, bs)) hit = 1;
            if (skipQ && BtnAt(f, ref lx, "Skip qualifying", hubSubs ? "Start from the back" : null, false, bs)) hit = 2;
        }
        if (BtnAt(f, ref lx, "Difficulty", hubSubs ? diffSub : null, false, bs)) hit = 6;
        if (!over && BtnAt(f, ref lx, "Setup", hubSubs ? "Laps  ·  weather" : null, false, bs)) hit = 7;
        UiKit.PopAlpha();
        switch (hit)
        {
            case 0: m.GoHome(); break;
            case 1: map = Season.CircuitIndex(d.round); m.BeginLoading(true); break;
            case 2: Season.GridFromBack(); cacheKey = int.MinValue; map = Season.CircuitIndex(d.round); m.BeginLoading(false); break;
            case 3: map = Season.CircuitIndex(d.round); m.BeginLoading(false, true); break;
            case 4: map = Season.CircuitIndex(d.round); m.BeginLoading(false); break;
            case 5: Season.NextSeason(); BuildStory(); break;
            case 6: Difficulty.Set((Difficulty.Current + 1) % Difficulty.Names.Length); cacheKey = int.MinValue; break;
            case 7: m.GoPlay(MenuUI.StepSetup, 1); break;
        }
        return MenuUI.Choice.None;
    }

    static float Lean(Rect r, float y) => r.x + UiKit.SlantW(r.yMax - y, UiKit.SkewPanel);
    static float Inner(Rect r) => r.width - UiKit.SlantW(r.height, UiKit.SkewPanel) - U(26);

    void TeamTile(Rect r)
    {
        var d = Season.Data;
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float iw = Inner(r), y = r.y + U(10);
        float mx = Lean(r, r.center.y) + U(12), ms = Mathf.Min(U(26), r.height - U(22));
        UiKit.Slant(new Rect(mx, r.center.y - ms * 0.5f, ms * 0.5f + UiKit.SlantW(ms), ms), Season.TeamColour(d.team));
        float tx = mx + ms * 0.5f + UiKit.SlantW(ms) + U(9), tw = r.xMax - UiKit.SlantW(r.height * 0.5f, UiKit.SkewPanel) - U(12) - tx;
        UiKit.Kicker(new Rect(tx, y, tw, U(12)), "Your team", 7.6f);
        UiKit.Text(new Rect(tx, y + U(11), tw + U(6), U(22)), UiKit.Upper(statTeam), UiKit.HeavyItalic, UiKit.Fit(UiKit.Upper(statTeam), UiKit.HeavyItalic, 15f, tw, 9f), UiKit.Fg);
        UiKit.Text(new Rect(tx, y + U(32), tw, U(13)), teamSub, UiKit.Body, UiKit.Fit(teamSub, UiKit.Body, 8.2f, tw, 6f), UiKit.InkSub);
    }

    // the ten rounds in two rows of five: the number, the code, your result (the next one lit, NEXT in the accent)
    static readonly string CalKicker = "Calendar  \u00b7  " + Season.Rounds + " rounds";   // (Dec 18: 9 without Marina)
    void CalendarTile(Rect r, bool over)
    {
        var d = Season.Data;
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float iw = Inner(r), y = r.y + U(10);
        UiKit.Kicker(new Rect(Lean(r, y + U(6)) + U(14), y, iw, U(12)), CalKicker, 7.6f);
        int R = Season.Rounds, cols = (R + 1) / 2;
        float top = y + U(18), rowH = (r.yMax - U(8) - top) / 2f, cg = U(3);
        for (int row = 0; row < 2; row++)
        {
            float ry = top + row * rowH, ch = rowH - cg, lx = Lean(r, ry + ch) + U(12);
            float cw = (iw - (cols - 1) * cg) / cols;
            for (int c = 0; c < cols; c++)
            {
                int k = row * cols + c; if (k >= R) break;
                bool done = k < d.results.Count, next = !over && k == d.round;
                var cr = new Rect(lx + c * (cw + cg), ry, cw, ch);
                UiKit.Slant(cr, next ? UiKit.Chosen : done ? UiKit.ChipHi : Color.Lerp(UiKit.Chip, UiKit.Paper, 0.5f), UiKit.SkewPanel);
                if (next) UiKit.Slant(new Rect(cr.x + UiKit.SlantW(ch, UiKit.SkewPanel) - UiKit.SlantW(U(2), UiKit.SkewPanel), cr.y, cr.width - UiKit.SlantW(ch, UiKit.SkewPanel) + UiKit.SlantW(U(2), UiKit.SkewPanel), Mathf.Max(2f, Mathf.Round(U(2f)))), UiKit.Fg, UiKit.SkewPanel);
                float tx = cr.x + UiKit.SlantW(ch * 0.5f, UiKit.SkewPanel) + U(4), tw = cw - UiKit.SlantW(ch, UiKit.SkewPanel) - U(4);
                float ls = Mathf.Min(ch / 3.2f, U(13));
                Color tc = next || done ? UiKit.Fg : UiKit.InkMuted;
                UiKit.Text(new Rect(tx + U(1), cr.y + U(2), tw, ls), calNum[k], UiKit.HeavyItalic, Mathf.Min(9.5f, ls / U(1) * 0.75f), tc);
                UiKit.Text(new Rect(tx, cr.y + U(2) + ls, tw, ls), Season.GpCodes[k], UiKit.Heavy, UiKit.Fit(Season.GpCodes[k], UiKit.Heavy, Mathf.Min(7f, ls / U(1) * 0.6f), tw, 5f), next || done ? UiKit.InkSoft : UiKit.InkMuted);
                string res = done ? calMine[k] : next ? "NEXT" : null;
                if (res != null) UiKit.Text(new Rect(tx - U(1), cr.y + U(2) + 2f * ls, tw, ls), res, UiKit.Heavy, UiKit.Fit(res, UiKit.Heavy, Mathf.Min(7f, ls / U(1) * 0.6f), tw, 5f), next ? UiKit.RedOnInk : UiKit.InkSub);
            }
        }
    }

    // the next round: the start render across the top fading into the card, NEXT · ROUND n OF 10, the name, the line
    void NextTile(Rect r)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        UiKit.PhotoTop(r, UiKit.PhotoNext);
        float iw = Inner(r), ty = r.yMax - U(58);
        UiKit.Kicker(new Rect(Lean(r, ty + U(6)) + U(14), ty, iw, U(12)), nextKick, UiKit.Fg, 7.8f);
        UiKit.Text(new Rect(Lean(r, ty + U(26)) + U(13), ty + U(13), iw + U(8), U(28)), nextTitle, UiKit.HeavyItalic, UiKit.Fit(nextTitle, UiKit.HeavyItalic, 22f, iw, 12f), UiKit.Fg);
        UiKit.Text(new Rect(Lean(r, ty + U(48)) + U(14), ty + U(41), iw, U(14)), hubSub, UiKit.Body, UiKit.Fit(hubSub, UiKit.Body, 8.8f, iw, 6f), UiKit.InkSub);
    }

    // STANDINGS: your position big at the right, points and the gap to the rival under it, the top five + you, All
    void StandingsTile(Rect r)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float iw = Inner(r), y = r.y + U(10), lx = Lean(r, y + U(6)) + U(14);
        UiKit.Kicker(new Rect(lx, y, iw, U(12)), "Standings", 7.6f);
        // DRIVERS / TEAMS (the hub's two tables, one at a time) and All (the full tables)
        float x = lx;
        for (int i = 0; i < 2; i++)
        {
            string nm = i == 0 ? "DRIVERS" : "TEAMS"; float w = UiKit.Width(nm, UiKit.HeavyItalic, 8.6f) + U(10);
            var tr = new Rect(x, y + U(15), w, U(18));
            if (UiKit.Press(new Rect(tr.x, tr.y - U(10), tr.width, U(38)), true, out float _)) hubTeams = i == 1;
            bool on = hubTeams == (i == 1);
            if (on) UiKit.Slant(tr, UiKit.Chosen);
            UiKit.Text(tr, nm, UiKit.HeavyItalic, 8.6f, on ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleCenter);
            x += w + U(3);
        }
        float aw = UiKit.LinkWidth("All", null, 8.6f) + U(14), kw = UiKit.Width(UiKit.Caps("Standings"), UiKit.Heavy, 7.6f * 0.92f);
        if (UiKit.Link(new Rect(lx + kw + U(8), y - U(8), aw, U(28)), "All  \u203a", null, true, 8.6f, TextAnchor.MiddleLeft)) { full = true; tab = hubTeams ? 1 : 0; }
        float rx = r.xMax - UiKit.SlantW(U(30), UiKit.SkewPanel) - U(14);
        UiKit.Text(new Rect(rx - iw, y - U(2), iw, U(30)), statPos, UiKit.HeavyItalic, 24f, UiKit.Fg, TextAnchor.MiddleRight);
        UiKit.Text(new Rect(rx - iw, y + U(28), iw, U(12)), statPts, UiKit.Heavy, 8f, UiKit.InkSub, TextAnchor.MiddleRight);
        float top = y + U(44);
        UiKit.Text(new Rect(Lean(r, top + U(5)) + U(14), top - U(2), iw, U(12)), statGap, UiKit.Body, UiKit.Fit(statGap, UiKit.Body, 8f, iw, 6f), UiKit.InkSub);
        top += U(14);
        if (hubTeams) { TeamsList(r, top, iw); return; }
        int n = colDrivers.Count;
        float rh = Mathf.Min(U(19), (r.yMax - U(8) - top) / Mathf.Max(1, n)), fs = Mathf.Clamp(rh / U(1) * 0.55f, 7.5f, 10.5f);
        for (int k = 0; k < n; k++)
        {
            int i = colDrivers[k], id = st[i]; bool me = id == 0;
            float ry = top + k * rh, x0 = Lean(r, ry + rh * 0.5f) + U(10), w = iw + U(6);
            if (me) UiKit.Slant(new Rect(x0 - U(4), ry + U(1), w + U(4), rh - U(2)), UiKit.ChosenPanel, UiKit.SkewPanel);
            UiKit.Text(new Rect(x0 + U(2), ry, U(18), rh), colDrvPos[k], UiKit.HeavyItalic, fs, i < 3 || me ? UiKit.Fg : UiKit.InkSub);
            TeamMark(x0 + U(18), ry, rh, Season.Colour(id));
            UiKit.Text(new Rect(x0 + U(30), ry, w - U(60), rh), Season.Name(id), me || id == Season.RivalId ? UiKit.Heavy : UiKit.Medium, fs, UiKit.Fg);
            UiKit.Text(new Rect(x0, ry, w - U(4), rh), drvPts[i], UiKit.HeavyItalic, fs, UiKit.Fg, TextAnchor.MiddleRight);
        }
    }

    bool hubTeams;
    // the teams' top three + yours + the rival team (tagged RIVAL), in the standings tile
    void TeamsList(Rect r, float top, float iw)
    {
        var d = Season.Data;
        int n = colTeams.Count;
        float rh = Mathf.Min(U(19), (r.yMax - U(8) - top) / Mathf.Max(1, n)), fs = Mathf.Clamp(rh / U(1) * 0.55f, 7.5f, 10.5f);
        for (int k = 0; k < n; k++)
        {
            int i = colTeams[k], t = ts[i]; bool me = t == d.team, rv = t == d.rivalTeam;
            float ry = top + k * rh, x0 = Lean(r, ry + rh * 0.5f) + U(10), w = iw + U(6);
            if (me) UiKit.Slant(new Rect(x0 - U(4), ry + U(1), w + U(4), rh - U(2)), UiKit.ChosenPanel, UiKit.SkewPanel);
            UiKit.Text(new Rect(x0 + U(2), ry, U(18), rh), colTeamPos[k], UiKit.HeavyItalic, fs, i < 3 || me ? UiKit.Fg : UiKit.InkSub);
            TeamMark(x0 + U(18), ry, rh, Season.TeamColour(t));
            string nm = Season.Teams[t];
            float nfs = UiKit.Fit(nm, UiKit.Medium, fs, w - U(110), 7f);
            UiKit.Text(new Rect(x0 + U(30), ry, w - U(60), rh), nm, me ? UiKit.Heavy : UiKit.Medium, nfs, UiKit.Fg);
            if (rv) { float tw = UiKit.Width(nm, me ? UiKit.Heavy : UiKit.Medium, nfs), rw2 = UiKit.StampWidth("RIVAL", 6.5f); UiKit.Stamp(new Rect(x0 + U(36) + tw, ry + rh * 0.5f - U(6), rw2, U(12)), "RIVAL", UiKit.Chosen, UiKit.Fg, 6.5f); }
            UiKit.Text(new Rect(x0, ry, w - U(4), rh), teamPts[i], UiKit.HeavyItalic, fs, UiKit.Fg, TextAnchor.MiddleRight);
        }
    }

    void GoalsTile(Rect r, bool over)
    {
        UiKit.Slant(r, UiKit.Chip, UiKit.SkewPanel);
        float sl = UiKit.SlantW(r.height, UiKit.SkewPanel), pad = sl * 0.5f + U(12);
        GoalsColumn(new Rect(r.x + pad, r.y + U(10), Inner(r), r.height - U(14)), over, r);
    }

    // the hub's action row on this screen: sub-lines on or off and a type scale, so Back, the black blocks and the
    // primary button fit in one row (worked out when the screen, the stage or the difficulty changes, not per frame)
    int hubFitKey = int.MinValue; bool hubSubs = true; float hubK = 1f;
    void HubRowFit(UiKit.Frame f, string prim, bool skipQ, bool over)
    {
        int key = Screen.width * 31 + Screen.height + (skipQ ? 7 : 0) + (over ? 13 : 0) + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(diffSub) + prim.Length * 101;
        if (key == hubFitKey) return;
        hubFitKey = key;
        float avail = f.x1 - f.x0 - (UiKit.LinkWidth("‹  Back", "Home") + U(12) + U(14)) - U(12);
        for (int pass = 0; pass < 12; pass++)
        {
            bool subs = pass == 0; float k = pass <= 1 ? 1f : 1f - 0.05f * (pass - 1);
            float bs = 12f * k, need = PrimaryW(prim, 16f * k) + UiKit.InkButtonWidth("Difficulty", subs ? diffSub : null, bs) + U(8);
            if (!over) need += UiKit.InkButtonWidth("Practice", subs ? "Free practice" : null, bs) + UiKit.InkButtonWidth("Setup", subs ? "Laps  ·  weather" : null, bs) + U(16);
            if (skipQ) need += UiKit.InkButtonWidth("Skip qualifying", subs ? "Start from the back" : null, bs) + U(8);
            hubSubs = subs; hubK = k;
            if (need <= avail) return;
        }
    }

    // this round's goals, then the season's
    // the goals in the tile; each line starts the same distance in from the tile's slanted edge (Adi, Dec 18: the text
    // leans with the box)
    void GoalsColumn(Rect a, bool over, Rect tile)
    {
        var d = Season.Data;
        int rows = (over ? 0 : d.goals.Count) + Career.SeasonGoalCount;
        float rh = Mathf.Min(U(22), (a.height - U(44)) / Mathf.Max(1, rows)), bs = Mathf.Round(U(10)), fs = Mathf.Clamp(rh / U(1) * 0.5f, 8.5f, 11f);
        float y = a.y, w = a.width;
        float X(float yy) => Lean(tile, yy) + U(14);
        if (!over)
        {
            float hx = X(y + U(7));
            Head(new Rect(hx, y, w, U(14)), "This round"); HeadRule(X(y + U(15)), X(y + U(15)) + w, y + U(15)); y += U(18);
            for (int i = 0; i < d.goals.Count; i++, y += rh)
            {
                float x = X(y + rh * 0.5f);
                Box(new Rect(x, y + rh * 0.5f - bs * 0.5f, bs, bs), i < rgState.Length ? rgState[i] : Career.Open);
                string t = d.goals[i].text;
                UiKit.Text(new Rect(x + bs + U(8), y, w - bs - U(8), rh), t, UiKit.Medium, UiKit.Fit(t, UiKit.Medium, fs, w - bs - U(10), 5.6f), UiKit.Fg);
            }
            y += U(6);
        }
        Head(new Rect(X(y + U(7)), y, w, U(14)), "Season goals"); HeadRule(X(y + U(15)), X(y + U(15)) + w, y + U(15)); y += U(18);
        for (int i = 0; i < Career.SeasonGoalCount; i++, y += rh)
        {
            float x = X(y + rh * 0.5f);
            Box(new Rect(x, y + rh * 0.5f - bs * 0.5f, bs, bs), sgState[i]);
            string t = sgText[i];
            UiKit.Text(new Rect(x + bs + U(8), y, w - bs - U(8), rh), t, UiKit.Medium, UiKit.Fit(t, UiKit.Medium, fs, w - bs - U(10), 5.6f), sgState[i] == Career.Failed ? UiKit.InkMuted : UiKit.Fg);
        }
    }

    // ---------------------------------------------------------------- the full tables (and New career)
    void DrawFull()
    {
        const string scr = "seasonfull";
        var f = Page(true);
        Header(scr, f, f.w, hubEyebrow, "STANDINGS", hubSub);
        float ty = f.top + U(58);
        float et = UiKit.Enter(scr, 3);
        UiKit.PushAlpha(et);
        tab = UiKit.Tabs(new Rect(f.x0, ty - U(2), f.w, U(28)), TabNames, tab, 12f);
        UiKit.PopAlpha();
        var area = new Rect(f.x0, ty + U(30), f.w, f.foot - U(6) - (ty + U(30)));
        float ep = UiKit.Enter(scr, 4, 0.04f, 0.45f);
        UiKit.PushAlpha(ep);
        area = UiKit.Rise(area, ep, 10f);
        if (tab == 0) DriverTable(area); else if (tab == 1) TeamTable(area); else CalendarTable(area);
        UiKit.PopAlpha();

        float eb = UiKit.Enter(scr, 6);
        UiKit.PushAlpha(eb);
        int hit = -1; float lx = f.x0;
        if (LinkAt(f, ref lx, "‹  Hub", "Career hub")) hit = 0;
        if (BtnAt(f, ref lx, confirmNew ? "Tap again: new career" : "New career", confirmNew ? "This career is wiped" : "Start over as a rookie", confirmNew)) hit = 1;
        if (BtnAt(f, ref lx, "Prologue", "The story again")) hit = 2;
        UiKit.PopAlpha();
        if (hit == 0) { full = false; confirmNew = false; }
        else if (hit == 1) { if (confirmNew) StartNew(); else confirmNew = true; }
        else if (hit == 2) { full = false; confirmNew = false; cards = Story.Prologue(); cardIdx = 0; filmTo = filmRefusedAt = -1; } // (Off: as cards)
    }

    static readonly string[] Ord = { "", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "30" };
    static string O(int i) => i < Ord.Length ? Ord[i] : i.ToString();

    void DriverTable(Rect a)
    {
        int n = st.Length, cols = 2, per = (n + 1) / 2;
        float gap = U(24), cw = (a.width - gap) / cols, rh = Mathf.Min(U(22), (a.height - U(16)) / per), fs = Mathf.Clamp(rh / U(1) * 0.62f, 8.5f, 11.5f);
        for (int c = 0; c < cols; c++)
        {
            float x = a.x + c * (cw + gap);
            Head(new Rect(x + U(8), a.y, cw * 0.1f, U(14)), "Pos");
            Head(new Rect(x + cw * 0.17f, a.y, cw * 0.4f, U(14)), "Driver");
            Head(new Rect(x + cw * 0.52f, a.y, cw * 0.3f, U(14)), "Team");
            Head(new Rect(x + cw * 0.80f, a.y, cw * 0.18f, U(14)), "Pts", TextAnchor.MiddleRight);
            HeadRule(x, x + cw, a.y + U(15));
        }
        for (int i = 0; i < n; i++)
        {
            int id = st[i]; bool me = id == 0;
            float x = a.x + (i / per) * (cw + gap), y = a.y + U(16) + (i % per) * rh;
            UiKit.PaperRow(new Rect(x, y, cw, rh), me);
            UiKit.Text(new Rect(x + U(10), y, cw * 0.06f, rh), O(i + 1), UiKit.HeavyItalic, fs, i < 3 ? UiKit.Fg : UiKit.InkSub);
            if (drvMove[i] != null) UiKit.Text(new Rect(x + cw * 0.075f, y, cw * 0.07f, rh), drvMove[i], UiKit.Heavy, fs * 0.8f, moveCol[i]);
            TeamMark(x + cw * 0.135f, y, rh, Season.Colour(id));
            UiKit.Text(new Rect(x + cw * 0.17f, y, cw * 0.35f, rh), Season.Name(id), me ? UiKit.Heavy : UiKit.Medium, fs, UiKit.Fg);
            UiKit.Text(new Rect(x + cw * 0.52f, y, cw * 0.28f, rh), drvTeam[i], UiKit.Body, fs * 0.92f, UiKit.InkSub);
            UiKit.Text(new Rect(x + cw * 0.80f, y, cw * 0.18f, rh), drvPts[i], UiKit.HeavyItalic, fs, UiKit.Fg, TextAnchor.MiddleRight);
        }
    }

    void TeamTable(Rect a)
    {
        int n = ts.Length, myTeam = Season.Data.team;
        float rh = Mathf.Min(U(24), (a.height - U(16)) / n), w = a.width, fs = Mathf.Clamp(rh / U(1) * 0.55f, 9f, 12f);
        Head(new Rect(a.x + U(8), a.y, w * 0.06f, U(14)), "Pos");
        Head(new Rect(a.x + w * 0.08f, a.y, w * 0.3f, U(14)), "Team");
        Head(new Rect(a.x + w * 0.36f, a.y, w * 0.5f, U(14)), "Drivers");
        Head(new Rect(a.x + w * 0.86f, a.y, w * 0.13f, U(14)), "Pts", TextAnchor.MiddleRight);
        HeadRule(a.x, a.xMax, a.y + U(15));
        for (int i = 0; i < n; i++)
        {
            int t = ts[i]; float y = a.y + U(16) + i * rh; bool me = t == myTeam;
            UiKit.PaperRow(new Rect(a.x, y, w, rh), me);
            UiKit.Text(new Rect(a.x + U(10), y, w * 0.05f, rh), O(i + 1), UiKit.HeavyItalic, fs, i < 3 ? UiKit.Fg : UiKit.InkSub);
            TeamMark(a.x + w * 0.058f, y, rh, Season.TeamColour(t));
            UiKit.Text(new Rect(a.x + w * 0.08f, y, w * 0.28f, rh), Season.Teams[t], me ? UiKit.Heavy : UiKit.Medium, fs, UiKit.Fg);
            UiKit.Text(new Rect(a.x + w * 0.36f, y, w * 0.5f, rh), teamDrivers[i], UiKit.Body, fs * 0.9f, UiKit.InkSub);
            UiKit.Text(new Rect(a.x + w * 0.86f, y, w * 0.13f, rh), teamPts[i], UiKit.HeavyItalic, fs, UiKit.Fg, TextAnchor.MiddleRight);
        }
    }

    void CalendarTable(Rect a)
    {
        var d = Season.Data; int n = Season.Rounds, per = (n + 1) / 2;
        float gap = U(24), cw = (a.width - gap) / 2, rh = Mathf.Min(U(32), (a.height - U(16)) / per), fs = Mathf.Clamp(rh / U(1) * 0.42f, 9f, 12f);
        for (int c = 0; c < 2; c++)
        {
            float x = a.x + c * (cw + gap);
            Head(new Rect(x + U(8), a.y, cw * 0.1f, U(14)), "Rnd");
            Head(new Rect(x + cw * 0.12f, a.y, cw * 0.5f, U(14)), "Round");
            Head(new Rect(x + cw * 0.55f, a.y, cw * 0.43f, U(14)), "Winner / you", TextAnchor.MiddleRight);
            HeadRule(x, x + cw, a.y + U(15));
        }
        for (int r = 0; r < n; r++)
        {
            float x = a.x + (r / per) * (cw + gap), y = a.y + U(16) + (r % per) * rh;
            bool next = r == d.round, done = r < d.results.Count;
            UiKit.PaperRow(new Rect(x, y, cw, rh), next);
            UiKit.Text(new Rect(x + U(10), y, cw * 0.08f, rh), O(r + 1), UiKit.HeavyItalic, fs, done ? UiKit.InkSub : UiKit.Fg);
            float gw = UiKit.Width(calGp[r], next ? UiKit.Heavy : UiKit.Medium, fs);
            UiKit.Text(new Rect(x + cw * 0.12f, y, cw * 0.5f, rh), calGp[r], next ? UiKit.Heavy : UiKit.Medium, fs, done ? UiKit.InkSub : UiKit.Fg);
            UiKit.Text(new Rect(x + cw * 0.12f + gw + U(8), y, cw * 0.3f, rh), calCircuit[r], UiKit.Body, fs * 0.85f, UiKit.InkSub);
            var rr = new Rect(x + cw * 0.55f, y, cw * 0.43f, rh);
            if (done) UiKit.Text(rr, calRes[r], UiKit.Body, fs * 0.92f, UiKit.InkSub, TextAnchor.MiddleRight);
            else if (next) { float w = UiKit.StampWidth("NEXT", 8f); UiKit.Stamp(new Rect(rr.xMax - w, y + rh * 0.5f - U(8f), w, U(16)), "NEXT", UiKit.Chosen, UiKit.Fg, 8f); }
        }
    }

    // ---------------------------------------------------------------- contract offers (a new career)
    // Every team as a card with its badge and colours, from the slowest to the fastest (TeamCard, MenuTeams.cs; Adi, Dec 12:
    // "a grid of teams with the team logo"). A team opens at a driver level (the faster, the higher); the nemesis' team
    // never signs him. The career's three levels stand beside the title as a ladder: he starts at level 1.
    int pickInfoFor = -1; string pickInfo, pickEyebrow, pickNote = ""; string[] teamMate; int[] offers; int rivalTeam;
    const string RivalLock = "RIVAL TEAM";
    const int PickNoteKey = 0x7EA1;
    static readonly string[] LadderNum = { "R", "C", "P" }, LadderCap = { "You start here", "Next step", "The world title" },
                             LadderName = { "APEX ROOKIE", "APEX CHALLENGER", "APEX PREMIER" };
    static readonly float[] LadderFrac = { 0.4f, 0.66f, 1f };
    bool PickOpen(int t) => t != rivalTeam && !TeamCard.Locked(t);
    void PickSetup()
    {
        if (offers != null) return;
        int nt = Season.Teams.Count;
        rivalTeam = Season.TeamIndexOf(DriverProfile.Grid[Season.RivalId - 1].team);
        offers = new int[nt]; teamMate = new string[nt];
        for (int k = 0; k < nt; k++) offers[k] = Mathf.Min(TeamCard.ByPace(k), nt - 1);
        for (int t = 0; t < nt; t++) { int mate = Season.TeammateFor(t); teamMate[t] = mate > 0 ? Season.Name(mate) : "Open seat"; }
        pickEyebrow = "New career  ·  " + Season.Rounds + " rounds  ·  contract offers";
    }
    // the best team that would sign him now (the fastest open one)
    int BestOffer()
    {
        PickSetup();
        for (int k = offers.Length - 1; k >= 0; k--) if (PickOpen(offers[k])) return offers[k];
        return offers[0];
    }
    void DrawPick()
    {
        const string scr = "pick";
        PickSetup();
        if (pickTeam < 0 || pickTeam >= offers.Length || !PickOpen(pickTeam)) pickTeam = BestOffer();
        if (pickInfoFor != pickTeam)
        {
            pickInfoFor = pickTeam;
            int mate = Season.TeammateFor(pickTeam), moved = Season.DisplacedFor(pickTeam);
            pickInfo = Season.Teams[pickTeam] + "  ·  " + (mate > 0 ? "teammate " + Season.Name(mate) : "no teammate");
            if (moved > 0) pickInfo += "  ·  " + Season.Name(moved) + " moves to " + Season.Teams[Mathf.Max(0, Season.OpenTeam())];
        }
        var f = Page(true);
        // the career's levels: a ladder at the right of the title (level 1 lit: a new career starts there)
        float lw = Mathf.Min(U(170), f.w * 0.21f), lg = U(6), ladX = f.x1 - 3f * lw - 2f * lg, hw = ladX - f.x0 - U(14);
        bool note = UiKit.Since(PickNoteKey) < 3.5f;
        if (note) UiKit.Busy(0.2f);
        Header(scr, f, hw, pickEyebrow, "Pick your team", note ? pickNote : pickInfo);
        float el = UiKit.Enter(scr, 2);
        UiKit.PushAlpha(el);
        UiKit.Kicker(new Rect(ladX + U(4), f.top - U(6), 3f * lw, U(13)), "Career ladder  ·  the top 3 of a season move up", 8.6f);
        UiKit.PopAlpha();
        for (int k = 0; k < 3; k++)
            TeamCard.Level(new Rect(ladX + k * (lw + lg), f.top + U(9), lw, U(42)), LadderNum[k], LadderCap[k], LadderName[k], null, LadderFrac[k], k == 0, k > 0, null, 0x7E50 + k, el, false);

        // the teams: six a row; tap one to pick it (the chosen one: raised, an accent bar over it)
        int cols = f.w >= U(720) ? 6 : 4;   // (a 16:9 or 4:3 screen: four a row, three short rows)
        int no = offers.Length, rows = (no + cols - 1) / cols;
        float diffH = U(64);
        var a = new Rect(f.x0, f.top + U(60), f.w, f.foot - U(10) - diffH - (f.top + U(60)));
        float gap = U(8), cw = (a.width - (cols - 1) * gap) / cols, ch = Mathf.Min(U(58), (a.height - (rows - 1) * U(6)) / rows);
        for (int k = 0; k < no; k++)
        {
            int t = offers[k], c = k % cols, r = k / cols;
            var cr = new Rect(a.x + c * (cw + gap), a.y + r * (ch + U(6)), cw, ch);
            bool rival = t == rivalTeam, locked = rival || TeamCard.Locked(t);
            if (TeamCard.Draw(cr, t, Livery.Teams[Mathf.Min(t, Livery.Teams.Length - 1)], TeamCard.NameUpper(t), teamMate[t], TeamCard.Strength(t), t == pickTeam, locked, rival ? RivalLock : TeamCard.LockLine(t), 0x7E00 + t, UiKit.Enter(scr, 3 + c + r, 0.035f)))
            {
                if (!locked) pickTeam = t;
                else
                {
                    MenuProfile.Load();
                    pickNote = rival ? Season.Teams[t] + " is your rival's team: it has no seat for you"
                                     : Season.Teams[t] + " signs drivers from driver level " + TeamCard.NeedLevel(t) + "  ·  you are level " + MenuProfile.Level;
                    UiKit.Mark(PickNoteKey);
                }
            }
        }

        // the difficulty: the six presets as text tabs, what the chosen one sets under them
        float dy = f.foot - U(8) - diffH, ed = UiKit.Enter(scr, 5);
        UiKit.PushAlpha(ed);
        UiKit.Kicker(new Rect(f.x0, dy + U(10), U(90), U(28)), "Difficulty", 9f);
        pickDiff = UiKit.Tabs(new Rect(f.x0 + U(96), dy + U(10), f.w - U(96), U(28)), Difficulty.Names, pickDiff, 12f);
        string sum = Difficulty.Summary[Mathf.Clamp(pickDiff, 0, Difficulty.Summary.Length - 1)];
        UiKit.Text(new Rect(f.x0 + U(96), dy + U(42), f.w - U(96), U(16)), sum, UiKit.Body, UiKit.Fit(sum, UiKit.Body, 10.5f, f.w - U(96), 7.5f), UiKit.InkSub);
        UiKit.PopAlpha();

        float eb = UiKit.Enter(scr, 6);
        UiKit.PushAlpha(eb);
        int hit = -1; float lx = f.x0;
        if (Primary(f, "Sign")) hit = 1;
        if (LinkAt(f, ref lx, "‹  Back", Season.Active ? "Career hub" : "Home")) hit = 0;
        UiKit.PopAlpha();
        if (hit == 0) { picking = false; if (!Season.Active) m.GoHome(); }
        else if (hit == 1)
        {
            Difficulty.Set(pickDiff);
            Season.New(pickTeam); picking = false; tab = 0; cacheKey = int.MinValue;
            var l = Story.Prologue(); l.AddRange(Story.PreRound()); Season.Data.storyPre = 0; Season.Save(); // (the story starts at the signing: his team's box, his team's suit)
            cards = StoryFilms.Filter(l); cardIdx = 0; filmTo = filmRefusedAt = -1;
        }
    }

    // ---------------------------------------------------------------- shot mode (DebugShots.cs menu=season)
    // sub: hub | full (tab=0..2) | pick | card (card=N: the prologue's N-th card) | goals (the round's goals card). The
    // hub and the tables show a made-up career two rounds in (the player P4 then P2). Shot builds only.
    internal void Shot(string sub, int n, int tabN)
    {
        m.mode = MenuUI.ModeChampionship;
        m.page = MenuUI.Page.Season;
        if (sub == "pick" || sub == "card")
        {
            Season.Data = null; StartNew();
            if (sub == "pick") return;
            int ct = 0; for (int t = 0; t < Season.Teams.Count; t++) if (Season.Midfield(t)) { ct = t; break; }
            Season.New(ct); picking = false; cards = Story.Prologue();
            cardIdx = Mathf.Clamp(n, 0, cards.Count - 1); filmRefusedAt = 0;
            return;
        }
        int team = 0; for (int t = 0; t < Season.Teams.Count; t++) if (Season.Midfield(t)) { team = t; break; }
        Season.New(team);
        int rc = Season.RosterCount;
        for (int r = 0; r < 2; r++)
        {
            var order = new int[rc]; int k = 0, me = r == 0 ? 3 : 1;
            for (int id = 1; id < rc; id++) { if (k == me) order[k++] = 0; order[k++] = id; }
            if (k < rc) order[k] = 0;
            Season.Record(order, order, order[0]);
        }
        var d = Season.Data; d.prologue = true; d.storyPost = d.results.Count; d.storyPre = d.round; Season.Save();
        cards = null; picking = false; confirmNew = false; full = sub == "full"; tab = Mathf.Clamp(tabN, 0, 2); cacheKey = int.MinValue;
        if (sub == "goals")
        {
            var l = Story.PreRound(); int gi = 0;
            for (int i = 0; i < l.Count; i++) if (l[i].kind == StoryCard.Goals) { gi = i; break; }
            cards = l; cardIdx = gi; filmRefusedAt = 0;
        }
    }

    // ---------------------------------------------------------------- qualifying results
    Qualifying qFor; List<Qualifying.Entry> qList;
    string[] qTime, qGap; string qHead, qPos, qOf, qBest, qPole, qPoleName, qPoleCap; int qMe;

    void CacheQuali(Qualifying q)
    {
        qFor = q; qList = q.Classified(); double pole = q.Fastest;
        int n = qList.Count; qTime = new string[n]; qGap = new string[n];
        qMe = qList.FindIndex(e => e.Player);
        for (int i = 0; i < n; i++)
        {
            var e = qList[i];
            qTime[i] = Qualifying.Fmt(e.best);
            qGap[i] = double.IsNaN(e.best) ? "no time" : i == 0 ? "Pole" : $"+{e.best - pole:0.000}";
        }
        qHead = $"Qualifying  ·  {q.circuit}  ·  {Qualifying.Clock(q.length)}";
        qPos = "P" + (qMe + 1); qOf = "of " + n + "  ·  the race grid is set from this order";
        qBest = Qualifying.Fmt(qMe >= 0 ? qList[qMe].best : double.NaN);
        qPole = n > 0 && !double.IsNaN(pole) ? Qualifying.Fmt(pole) : "—"; qPoleName = n > 0 ? qList[0].name : "";
        qPoleCap = "Pole  ·  " + qPoleName;
    }

    public MenuUI.Choice DrawQuali()
    {
        var q = lastQuali;
        if (q == null) { m.GoHome(); return MenuUI.Choice.None; }
        if (!ReferenceEquals(q, qFor) || qList == null) CacheQuali(q);
        const string scr = "quali";
        var f = Page(false, qHead);
        float e1 = UiKit.Enter(scr, 1), e2 = UiKit.Enter(scr, 2);

        // data: your best, pole (right-aligned on the header line)
        UiKit.PushAlpha(e2);
        float dx = f.x1, dy = UiKit.Rise(new Rect(0, f.top + U(4), 0, 0), e2, 8f).y;
        float w2 = UiKit.DatumWidth(qPoleCap, qPole, 16f); UiKit.Datum(new Rect(dx - w2, dy, w2, U(36)), qPoleCap, qPole, UiKit.Fg, 16f, TextAnchor.MiddleRight); dx -= w2 + U(26);
        float w1 = UiKit.DatumWidth("Your best", qBest, 16f); UiKit.Datum(new Rect(dx - w1, dy, w1, U(36)), "Your best", qBest, UiKit.Fg, 16f, TextAnchor.MiddleRight); dx -= w1 + U(26);
        UiKit.PopAlpha();

        // the position: the giant red italic figure, "of 20 · the race grid is set from this order"
        UiKit.PushAlpha(e1);
        const float ps = 78f;
        float bx = UiKit.BigNumberBar(UiKit.Rise(new Rect(f.x0 - U(3), f.top - U(6), U(220), U(72)), e1, 14f), qPos, ps, UiKit.Fg, UiKit.Team) + U(14), bw = Mathf.Max(U(60), dx - bx);
        UiKit.Text(new Rect(bx, f.top + U(16), bw, U(20)), qOf, UiKit.HeavyItalic, UiKit.Fit(qOf, UiKit.HeavyItalic, 14f, bw, 9f), UiKit.Fg);
        UiKit.PopAlpha();

        // classification
        var tp = new Rect(f.x0, f.top + U(74), f.w, f.foot - U(8) - (f.top + U(74)));
        float et = UiKit.Enter(scr, 4, 0.04f, 0.45f);
        UiKit.PushAlpha(et);
        tp = UiKit.Rise(tp, et, 12f);
        int n = qList.Count, cols = n > 9 ? 2 : 1, per = (n + cols - 1) / Mathf.Max(1, cols);
        float tx = tp.x, tw = tp.width, gap = U(24);
        if (cols == 1) tw = Mathf.Min(tw, U(560));
        float cw = (tw - (cols - 1) * gap) / cols, ty = tp.y;
        float rh = Mathf.Min(U(24), (tp.yMax - ty - U(16)) / Mathf.Max(1, per)), fs = Mathf.Clamp(rh / U(1) * 0.55f, 9f, 12f);
        for (int c = 0; c < cols; c++)
        {
            float x = tx + c * (cw + gap);
            Head(new Rect(x + U(8), ty, cw * 0.1f, U(14)), "Pos");
            Head(new Rect(x + cw * 0.15f, ty, cw * 0.4f, U(14)), "Driver");
            Head(new Rect(x + cw * 0.55f, ty, cw * 0.22f, U(14)), "Time");
            Head(new Rect(x + cw * 0.76f, ty, cw * 0.22f, U(14)), "Gap", TextAnchor.MiddleRight);
            HeadRule(x, x + cw, ty + U(15));
        }
        for (int i = 0; i < n; i++)
        {
            var e = qList[i];
            float x = tx + (i / per) * (cw + gap), y = ty + U(16) + (i % per) * rh;
            UiKit.PaperRow(new Rect(x, y, cw, rh), e.Player);
            UiKit.Text(new Rect(x + U(10), y, cw * 0.08f, rh), O(i + 1), UiKit.HeavyItalic, fs, i < 3 ? UiKit.Fg : UiKit.InkSub);
            TeamMark(x + cw * 0.11f, y, rh, e.colour);
            UiKit.Text(new Rect(x + cw * 0.15f, y, cw * 0.40f, rh), e.name, e.Player ? UiKit.Heavy : UiKit.Medium, fs, UiKit.Fg);
            bool pole = i == 0 && !double.IsNaN(e.best);
            UiKit.Text(new Rect(x + cw * 0.55f, y, cw * 0.22f, rh), qTime[i], pole ? UiKit.Heavy : UiKit.Body, fs, pole ? UiKit.Fg : UiKit.InkSub);
            UiKit.Text(new Rect(x + cw * 0.76f, y, cw * 0.22f, rh), qGap[i], pole ? UiKit.Medium : UiKit.Body, fs, pole ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleRight);
        }
        UiKit.PopAlpha();

        float eb = UiKit.Enter(scr, 6);
        UiKit.PushAlpha(eb);
        int hit = -1; float lx = f.x0;
        if (Primary(f, "Start race")) hit = 1;
        if (LinkAt(f, ref lx, "Menu", m.mode == MenuUI.ModeChampionship ? "Career hub  ·  the grid is kept" : "Home")) hit = 0;
        UiKit.PopAlpha();
        if (hit == 0) { if (m.mode == MenuUI.ModeChampionship) Open(); else m.GoHome(); }
        else if (hit == 1) return MenuUI.Choice.StartRace;
        return MenuUI.Choice.None;
    }
}
