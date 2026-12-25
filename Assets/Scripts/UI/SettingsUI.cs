// SettingsUI.cs — the settings screen, drawn with IMGUI from GameManager.OnGUI (in a race = paused, and from the
// menu). It knows nothing about the game: GameManager (GameManagerSettings.cs) hands it tabs of rows, each row with a
// label, a one-line help text, a default and get/set callbacks.
//  * Slider rows: a real draggable slider with the live value and its unit; a tap on the line jumps there, and on
//    wide screens "-" / "+" buttons move one step.
//  * Choice rows: segments in a row; when the names do not fit they turn into a "< value >" stepper.
//  * Action rows: one button.
//  * Every tab has "Reset tab to defaults" (two taps, so a slip of the thumb does not reset anything).
// The list scrolls by dragging it. IMGUI's own buttons fire on release even after a drag, so all controls here
// are hit-tested by hand: a press becomes a tap, a list scroll (moved up/down) or a slider drag (moved sideways).
// Look (Adi, Dec 25: every page of the Earth menu's family, EarthHome.cs; preview: the "Settings" page of the menu
// designs): the sections as a rail on the left (one plate, a row each, the chosen one lit with the team colour's
// marker), the chosen section's rows in one plate on the right: the label and one quiet line on the left, the control
// on the right, hairlines between. Choices are a dark strip of segments, the chosen one in the team colour (an Off / On
// toggle's Off a raised grey: nothing is lit); sliders a thin line filled in the team colour with a light knob and the
// number; actions a quiet button. From the menu: the masthead with its nav (SETTINGS lit), the Earth's horizon
// behind (the menu's own: EarthHome.Behind loads nothing) and the back square bottom-left in its fixed place; one
// page, the rail switches the sections (the tile overview of Dec 14 is gone). Over a paused race: the paper page,
// "GAME PAUSED", no Earth, and RESUME as the one coloured block at the right end of the bottom row.
// Layout units: 390 units = screen height. Touch targets are 44 units where the rows allow, so the same layout fits
// a 19.5:9 phone (844 units wide) and a 4:3 tablet (520 units wide).
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class SettingsUI
{
    public enum Kind { Slider, Choice, Action }

    public sealed class Item
    {
        public Kind kind; public string label, help;
        public float min, max, step = 1, def; public bool resettable = true;
        public string[] options;
        public string[] optHelp;   // optional: one line per choice; the row shows the chosen one's line instead of help
        public Item OptionHelp(string[] lines) { optHelp = lines; return this; }
        public Func<float> get; public Action<float> set; public Func<float, string> fmt;
        public Action act; public Func<string> actText;
        public int icon = -1;                 // a glyph for the row (UiKit.GlyphNames): kept for its callers, the rows show none since Dec 25
        public int[] optIcon;                 // optional: a glyph per choice
        public int[] optThumb;                // optional: a thumbnail per choice (UiThumbs.png); the row is taller then
        public string helpShort, hStr; public float hW, hH;   // helpShort: the first sentence of help (made once); hStr / hW / hH: the shown line's wrapped height, measured when the text or width changes
        public float segW, segMin; public int segFor = -1;    // a choice's segment width (its widest name, with room / at the least), measured when the screen's size changes
        public Item Icon(string name) { icon = UiKit.GlyphIndex(name); return this; }
        public Item OptionIcons(params string[] names) { optIcon = new int[names.Length]; for (int i = 0; i < names.Length; i++) optIcon[i] = UiKit.GlyphIndex(names[i]); return this; }
        public Item OptionThumbs(params int[] t) { optThumb = t; return this; }
        public Func<string> locked;   // returns why the row cannot be used right now, or null
        public Func<bool> hidden;
        public Item LockedWhen(Func<string> why) { locked = why; return this; }
        public Item HiddenWhen(Func<bool> h) { hidden = h; return this; }
        public Item NoReset() { resettable = false; return this; }   // a session choice (track, car...), not a tuning value
        public bool stepper;  // always the ‹ value › picker, so the row looks the same whatever its names (Frame rate: Adi, Dec 20)
        public Item Stepper() { stepper = true; return this; }
    }

    public sealed class Tab
    {
        public readonly string name; public readonly List<Item> items = new List<Item>();
        public bool noReset;   // no "Reset tab to defaults" row (a tab of buttons only)
        public Tab(string name) { this.name = name; }
        public Item Slider(string label, string help, float min, float max, float step, float def, Func<float> get, Action<float> set, Func<float, string> fmt)
        {
            var it = new Item { kind = Kind.Slider, label = label, help = help, min = min, max = max, step = step, def = def, get = get, set = set, fmt = fmt };
            items.Add(it); return it;
        }
        public Item Choice(string label, string help, string[] options, int def, Func<int> get, Action<int> set)
        {
            var it = new Item { kind = Kind.Choice, label = label, help = help, options = options, min = 0, max = options.Length - 1, def = def, get = () => get(), set = v => set(Mathf.RoundToInt(v)) };
            items.Add(it); return it;
        }
        static readonly string[] OffOn = { "Off", "On" };
        public Item Toggle(string label, string help, bool def, Func<bool> get, Action<bool> set) =>
            Choice(label, help, OffOn, def ? 1 : 0, () => get() ? 1 : 0, v => set(v == 1));
        public Item Button(string label, string help, Func<string> text, Action act)
        {
            var it = new Item { kind = Kind.Action, label = label, help = help, actText = text, act = act, resettable = false };
            items.Add(it); return it;
        }
    }

    readonly List<Tab> tabs; readonly float[] scroll;
    readonly Action commit;   // called after a change is finished (finger lifted): GameManager saves
    public int tab;

    public SettingsUI(List<Tab> tabs, Action commit)
    {
        this.tabs = tabs; this.commit = commit; scroll = new float[tabs.Count];
        foreach (var t in tabs) foreach (var it in t.items)
        {
            string h = it.help ?? ""; int dot = h.IndexOf(". ", StringComparison.Ordinal);
            it.helpShort = dot > 8 ? h.Substring(0, dot + 1) : h;
        }
    }

    // ------------------------------------------------------------------ pointer (one finger or the mouse)
    const int EvNone = 0, EvDown = 1, EvDrag = 2, EvUp = 3, EvWheel = 4;
    const int Idle = 0, Pending = 1, Scrolling = 2, SliderDrag = 3;
    const int IdTab = 900000, IdReset = 900101;
    int evt, mode, pressId = -1, clickId = -1;
    bool pressSlider, pressInList, dirty;
    Vector2 mp, pressPos, origin; float pressScroll; Rect clip;
    float rowHCur;
    // A row is as tall as the others unless its help needs more lines than the row holds: then it grows to fit (over a
    // paused race "Customize HUD" has four lines, which touched the line under the row). hH is the help's measured
    // height, kept on the item, so this is a compare and no measuring.
    float RH(Item it)
    {
        if (it.optThumb != null) return rowHCur * 1.9f;
        float block = it.hH + S(21);   // the label and the help under it
        return block > rowHCur - S(6) ? block + S(12) : rowHCur;
    }
    float TotalH(Tab t) { float h = rowHCur; foreach (var it in t.items) if (it.hidden == null || !it.hidden()) h += RH(it); return h; } // + the reset row
    int resetArmedTab = -1; float resetArmedT = -10, resetDoneT = -10;

    static int EventKind(Event e)
    {
        switch (e.type)
        {
            case EventType.MouseDown: return e.button == 0 ? EvDown : EvNone;
            case EventType.MouseDrag: return e.button == 0 ? EvDrag : EvNone;
            case EventType.MouseUp: return e.button == 0 ? EvUp : EvNone;
            case EventType.TouchDown: return EvDown;
            case EventType.TouchMove: return EvDrag;
            case EventType.TouchUp: return EvUp;
            case EventType.ScrollWheel: return EvWheel;
        }
        return EvNone;
    }
    bool Hit(Rect screenRect) => screenRect.Contains(mp) && clip.Contains(mp);
    Rect OnScreen(Rect local) => new Rect(local.x + origin.x, local.y + origin.y, local.width, local.height);

    // ------------------------------------------------------------------ drawing (UiKit look)
    static float S(float v) => UiKit.U(v);
    const int LookGlass = 0, LookGhost = 2, LookNone = 4;
    // the type is main's own three faces (Heavy labels, Body help, HeavyItalic capitals for every value): each face a
    // page draws for the first time makes that font's 1024 x 1024 texture, 1 MB (Semi + Bold here: measured Dec 25)
    const float LabelSize = 13.5f, HelpSize = 9.4f, SegSize = 10.35f, NoteSize = 11f, ThumbSize = 9.775f;

    // a hand-tested button: true on the frame it is tapped. Draws by look: LookGlass = a quiet button of the plate (a
    // darker inset, its text centred in capitals), LookGhost = nothing (the caller draws it), LookNone = only the press tint.
    bool Btn(Rect r, int id, string text, int look, bool live = true, float size = SegSize)
    {
        var sr = OnScreen(r);
        bool held = live && mode == Pending && pressId == id && Hit(sr);
        float p = UiKit.Smooth(id ^ 0x3A000000, held ? 1f : 0f, 26f);
        if (look == LookGlass)
        {
            UiKit.Rect(r, UiKit.A(Color.black, 0.30f - 0.12f * p));
            if (text != null) { string cs = UiKit.Upper(text); UiKit.Text(r, cs, UiKit.HeavyItalic, UiKit.Fit(cs, UiKit.HeavyItalic, size, r.width - S(16), size * 0.6f), Color.Lerp(UiKit.InkSoft, UiKit.Fg, p), TextAnchor.MiddleCenter); }
        }
        else if (look == LookNone && p > 0.01f) UiKit.Rect(r, UiKit.A(UiKit.PaperTint, p));
        if (!live) return false;
        if (evt == EvDown && Hit(sr)) pressId = id;
        return evt == EvUp && clickId == id && Hit(sr);
    }
    const int KeyTabHl = 0x5E77AB, KeyTabSwitch = 0x5E77AC;

    void Set(Item it, float v)
    {
        if (it.step > 0) v = it.min + Mathf.Round((v - it.min) / it.step) * it.step;
        v = Mathf.Round(Mathf.Clamp(v, it.min, it.max) * 1000f) / 1000f;
        if (Mathf.Abs(v - it.get()) < 1e-4f) return;
        it.set(v); dirty = true;
    }


    // Draws the screen. Returns true when the player closes it. The front end's colours are exact (UiKit.Exact) only
    // while it draws.
    public bool Draw(string subtitle)
    {
        UiKit.Exact = true;
        try { return DrawScreen(subtitle); }
        finally { UiKit.Exact = false; }
    }

    int lastDrawFrame = -100; float openT = -9f;
    public static bool ShotPage;   // (kept for DebugShots page=1, which asked for a tab's page instead of the old overview: the page is always the list now)
    // The rail is words only (Dec 25, measured): a glyph per section was 8 draws on every tab, which put the short
    // ACCOUNT tab 10 draws over main's page, and over a paused race the glyphs loaded the icon sheet (about 1 MB)
    // on a tab where main's page loads nothing.
    string[] tabUpper;   // the rail's words (made once)

    // part n of the page comes in after the ones before it: slow enough to be felt (the family's pace, EarthHome.cs)
    static float PartIn(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    bool DrawScreen(string subtitle)
    {
        var e = Event.current; evt = EventKind(e); mp = e.mousePosition;
        float sw = Screen.width, sh = Screen.height;
        origin = Vector2.zero; clip = new Rect(0, 0, sw, sh);
        bool close = false, paint = e.type == EventType.Repaint;

        bool inRace = !string.IsNullOrEmpty(subtitle);
        var f = UiKit.PaperFrame(72f);
        float now = Time.unscaledTime;
        if (Time.frameCount - lastDrawFrame > 2) openT = now;   // a new visit
        lastDrawFrame = Time.frameCount;
        float since = inRace ? 999f : now - openT;              // over a paused race the page is there at once
        int nt = tabs.Count;
        if (tabUpper == null || tabUpper.Length != nt)
        {
            tabUpper = new string[nt];
            for (int t = 0; t < nt; t++) tabUpper[t] = UiKit.Upper(tabs[t].name);
        }
        tab = Mathf.Clamp(tab, 0, nt - 1);

        // ---- layout: the rail on the left, the plate of rows on the right. The bottom row's place is fixed (as on
        // Home): the back square under the rail; over a race the plate ends above it and RESUME closes the row
        float x0 = f.x0 + S(14), x1 = f.x1 - S(14), W = x1 - x0, top = f.safe.y;
        float bh = S(52), by = f.bottom - S(38) - bh, sq = S(44), cy0 = top + S(64);
        float railW = Mathf.Clamp(W * 0.235f, S(124), S(190)), railRow = Mathf.Min(S(31), (by - S(10) - cy0) / nt);
        float eR = PartIn(since, 0), eP = PartIn(since, 1), eB = PartIn(since, 2);
        var rail = UiKit.Rise(new Rect(x0, cy0, railW, railRow * nt), eR, 14f);
        var panel = UiKit.Rise(new Rect(x0 + railW + S(8), cy0, W - railW - S(8), (inRace ? by - S(10) : f.bottom - S(38)) - cy0), eP, 14f);
        float pad = S(16);
        var view = new Rect(panel.x + pad, panel.y + S(2), panel.width - 2f * pad, panel.height - S(4));
        float cw = view.width, listH = view.height;
        float lw = Mathf.Min(cw * 0.42f, S(270)), ctlW = cw - lw;
        float rowH = lw < S(200) ? S(70) : S(60); rowHCur = rowH; // main's row heights (a narrow label column, 4:3 screens: room for three lines of help)
        var cur = tabs[tab];
        int tabAtStart = tab;
        float maxScroll = Mathf.Max(0, TotalH(cur) - listH); // includes the reset row at the end of the list

        // ---- pointer state for this event
        clickId = -1;
        if (evt == EvDown) { mode = Pending; pressId = -1; pressSlider = false; pressPos = mp; pressInList = view.Contains(mp); pressScroll = scroll[tab]; }
        else if (evt == EvDrag && mode != Idle)
        {
            float dx = mp.x - pressPos.x, dy = mp.y - pressPos.y;
            if (mode == Pending)
            {
                if (pressSlider && Mathf.Abs(dx) > S(6) && Mathf.Abs(dx) >= Mathf.Abs(dy)) mode = SliderDrag;
                else if (pressInList && Mathf.Abs(dy) > S(8)) mode = Scrolling;
                else if (!pressInList && dx * dx + dy * dy > S(14) * S(14)) mode = Scrolling; // slid off a button: no tap
            }
            if (mode == Scrolling && pressInList) scroll[tab] = pressScroll - dy;
        }
        else if (evt == EvUp && mode == Pending) clickId = pressId;
        else if (evt == EvWheel && view.Contains(mp)) scroll[tab] += e.delta.y * S(18);
        scroll[tab] = Mathf.Clamp(scroll[tab], 0, maxScroll);

        // ---- frame: the page, the Earth behind it in the menu, the masthead (the nav in the menu; the brand and
        // "game paused" over a race)
        UiKit.PaperPage(inRace ? 0.97f : 1f);
        if (!inRace)
        {
            EarthHome.Behind(f, since);
            if (since < 2.6f) UiKit.Busy(0.1f);
            int nav = UiKit.Masthead(f, UiKit.NavSettings);
            if (nav == UiKit.NavPlay || nav == UiKit.NavChallenges || nav == UiKit.NavDriver || nav == UiKit.NavHome || nav == UiKit.NavDownloads) { UiKit.NavRequest = nav; close = true; }
        }
        else UiKit.Masthead(f, UiKit.NavNone, false, subtitle, true);   // (over a paused race: the text brand, no logo texture)

        // ---- the rail: a row for each section, the chosen one lit, the team colour's marker on its left edge
        UiKit.PushAlpha(eR);
        if (paint) EarthHome.Plate(rail, false);   // (no top hairline on the two plates and the back square: a draw each)
        for (int t = 0; t < nt; t++)
        {
            var row = new Rect(rail.x, rail.y + t * railRow, rail.width, railRow);
            bool tapped = Btn(row, IdTab + t, null, LookNone);
            float on = UiKit.Smooth(KeyTabHl ^ (t << 8), t == tab ? 1f : 0f, 18f);
            if (paint)
            {
                if (on > 0.01f)   // (an opaque surface colour: the game draws in linear colour, where white at 5% reads far brighter)
                {
                    UiKit.Rect(row, UiKit.A(UiKit.ChipHi, on));
                    UiKit.Rect(new Rect(row.x, row.y, Mathf.Max(2f, Mathf.Round(S(3f))), row.height), UiKit.A(UiKit.Team, on));
                }
                float tx = row.x + S(18), tw = row.xMax - S(8) - tx;
                UiKit.Text(new Rect(tx, row.y, tw, row.height), tabUpper[t], UiKit.HeavyItalic, UiKit.Fit(tabUpper[t], UiKit.HeavyItalic, 11.5f, tw, 8f), Color.Lerp(UiKit.InkSub, UiKit.Fg, on));
            }
            if (tapped && t != tab) { tab = t; resetArmedTab = -1; UiKit.Mark(KeyTabSwitch); }
        }
        UiKit.PopAlpha();

        // ---- the plate and its rows (a scrolling list); the rows fade in after a section switch
        if (tab != tabAtStart) { cur = tabs[tab]; maxScroll = Mathf.Max(0, TotalH(cur) - listH); scroll[tab] = Mathf.Clamp(scroll[tab], 0, maxScroll); }
        UiKit.PushAlpha(eP);
        if (paint) EarthHome.Plate(panel, false);
        float sinceTab = UiKit.Since(KeyTabSwitch);
        GUI.BeginGroup(view);
        origin = view.position; clip = view;
        float yAcc = 0;
        for (int i = 0; i < cur.items.Count; i++)
        {
            var it = cur.items[i];
            if (it.hidden != null && it.hidden()) continue;
            bool firstRow = yAcc == 0f;
            float rh = RH(it), y = yAcc - scroll[tab];
            if (y + rh < 0 || y > listH) { yAcc += rh; continue; }
            string why = it.locked != null ? it.locked() : null;
            bool live = why == null;
            // the help line and its height first: the row's own height follows from it (measured when the text or width changes)
            float tw = lw - S(14);
            string hs = live ? (it.optHelp != null && it.kind == Kind.Choice ? it.optHelp[Mathf.Clamp(Mathf.RoundToInt(it.get()), 0, it.optHelp.Length - 1)] : it.helpShort) : why;
            if (!ReferenceEquals(hs, it.hStr) || it.hW != tw) { it.hStr = hs; it.hW = tw; it.hH = string.IsNullOrEmpty(hs) ? 0f : UiKit.Height(hs, UiKit.Body, HelpSize, tw); rh = RH(it); }
            yAcc += rh;
            UiKit.PushAlpha(UiKit.EaseOut(sinceTab / 0.1f)); // all rows fade together, no stagger, no slide
            int id = tab * 10000 + i * 20;
            if (!firstRow && y > 0f) UiKit.Rect(new Rect(0, y, cw, UiKit.HairPx), UiKit.A(Color.white, 0.07f));   // a line between rows only: none over the first, none under the last
            var oc = GUI.color; if (!live) GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * 0.38f);
            // the label and one quiet line under it, the block centred on the row
            float block = S(19) + (it.hH > 0f ? S(2) + it.hH : 0f), ty = y + (rh - block) * 0.5f;
            UiKit.Text(new Rect(0, ty, tw, S(19)), it.label, UiKit.Heavy, UiKit.Fit(it.label, UiKit.Heavy, LabelSize, tw, 10.5f), UiKit.Fg);
            GUI.color = oc;
            UiKit.Text(new Rect(0, ty + S(21), tw, it.hH + S(2)), hs, UiKit.Body, HelpSize, live ? UiKit.InkSub : UiKit.BadInk, TextAnchor.UpperLeft, true);
            if (!live) GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * 0.38f);
            float chH = it.optThumb != null ? rh - S(14) : S(44);
            var cr = new Rect(lw, y + (rh - chH) / 2, ctlW, chH);
            if (it.kind == Kind.Slider) DrawSlider(it, cr, id, live);
            else if (it.kind == Kind.Choice) DrawChoice(it, cr, id, live);
            else if (live)   // (a locked action shows its reason, not a dead button)
            {
                float aw = Mathf.Min(cr.width, S(230));
                if (Btn(new Rect(cr.xMax - aw, cr.center.y - S(17), aw, S(34)), id, it.actText != null ? it.actText() : it.label, LookGlass, live, 12f)) { it.act?.Invoke(); dirty = true; }
            }
            GUI.color = oc;
            UiKit.PopAlpha();
        }
        // the reset row: the last row of the list (scrolls with it, nothing sticks to the bottom of the screen); none on a
        // tab of buttons only (ACCOUNT)
        if (!cur.noReset)
        {
            float now0 = Time.realtimeSinceStartup, ry = yAcc - scroll[tab];
            bool armed0 = resetArmedTab == tab && now0 - resetArmedT < 3f, done0 = now0 - resetDoneT < 1.5f;
            if (ry < listH && ry + rowH > 0)
            {
                if (yAcc > 0f && ry > 0f) UiKit.Rect(new Rect(0, ry, cw, UiKit.HairPx), UiKit.A(Color.white, 0.07f));   // the line between the last row and this one
                string rt0 = done0 ? "DEFAULTS RESTORED" : armed0 ? "TAP AGAIN TO RESET" : "RESET TAB TO DEFAULTS";
                float rbw0 = UiKit.Width(rt0, UiKit.HeavyItalic, 12.5f) + S(8);
                var rr0 = new Rect(0, ry + (rowH - S(44)) / 2, rbw0, S(44));
                if (Btn(rr0, IdReset, null, LookGhost, true))
                {
                    if (!armed0) { resetArmedTab = tab; resetArmedT = now0; resetDoneT = -10; }
                    else
                    {
                        foreach (var it in cur.items) if (it.resettable && it.kind != Kind.Action) Set(it, it.def);
                        resetArmedTab = -1; resetDoneT = now0; dirty = true;
                    }
                }
                UiKit.Text(new Rect(rr0.x, rr0.y + S(3), rr0.width, S(20)), rt0, UiKit.HeavyItalic, 12.5f, UiKit.Fg);
                if (armed0) UiKit.Rect(new Rect(rr0.x, rr0.y + S(21), rbw0 - S(8), Mathf.Max(2f, Mathf.Round(S(2f)))), UiKit.Team);
                UiKit.Text(new Rect(rr0.x, rr0.y + S(24), S(320), S(18)), armed0 ? "Every row on this tab goes back to its default" : "Every row on this tab, back to its default", UiKit.Body, NoteSize, UiKit.InkSub);
            }
        }
        GUI.EndGroup();
        origin = Vector2.zero; clip = new Rect(0, 0, sw, sh);
        if (maxScroll > 0)   // the list's place, in the plate's right margin
        {
            float bar = Mathf.Max(S(20), listH * listH / TotalH(cur)), bw = Mathf.Max(2f, Mathf.Round(S(2.5f))), bx = panel.xMax - S(6) - bw, ty0 = view.y + S(6), th0 = listH - S(12);
            UiKit.Rect(new Rect(bx, ty0 + (th0 - bar) * scroll[tab] / maxScroll, bw, bar), mode == Scrolling ? UiKit.Fg : UiKit.InkSub);
        }
        UiKit.PopAlpha();

        // ---- the bottom row: the back square in its fixed place (the menu), or RESUME as the one coloured block (a race)
        UiKit.PushAlpha(eB);
        float sy = by + (bh - sq) * 0.5f, hx = x0;
        if (!inRace)
        {
            if (EarthHome.Square(UiKit.Rise(new Rect(x0, sy, sq, sq), eB, 16f), UiKit.IconBack, false)) close = true;
            hx += sq + S(12);
        }
        else
        {
            float mw = Mathf.Min(S(170), W * 0.24f);
            if (EarthHome.Block(new Rect(x1 - mw, by, mw, bh), "RESUME")) close = true;
        }
        float hw = (inRace ? x0 + railW + S(8) + S(240) : x0 + railW) - hx;
        UiKit.Text(new Rect(hx, sy, hw, sq), "Changes apply at once", UiKit.Body, NoteSize, UiKit.InkSub);
        UiKit.PopAlpha();

        if (evt == EvUp)
        {
            mode = Idle; pressId = -1; pressSlider = false;
            if (dirty) { dirty = false; commit?.Invoke(); }
            e.Use();
        }
        else if (evt == EvDown || evt == EvDrag || evt == EvWheel) e.Use();
        if (close && dirty) { dirty = false; commit?.Invoke(); }
        return close;
    }

    // a quiet icon button (−, +): the icon alone, lit while held (no square behind it: a draw each)
    bool StepBtn(Rect r, int id, bool plus, bool live) => IconBtn(r, id, plus ? UiKit.IconPlus : UiKit.IconMinus, live);
    bool IconBtn(Rect r, int id, int icon, bool live)
    {
        bool hit = Btn(r, id, null, LookGhost, live);
        bool held = live && mode == Pending && pressId == id && Hit(OnScreen(r));
        float s = Mathf.Min(r.width, S(30)) * 0.46f;
        UiKit.Icon(new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s), icon, held ? UiKit.Team : UiKit.InkSoft);
        return hit;
    }

    // ‹ and › as characters of the values' face: a line icon is its own texture (87 KB the first time it is drawn), and
    // with the two chevrons this page built one icon more than main's (Dec 25)
    bool CharBtn(Rect r, int id, string ch, bool live)
    {
        bool hit = Btn(r, id, null, LookGhost, live);
        bool held = live && mode == Pending && pressId == id && Hit(OnScreen(r));
        UiKit.Text(new Rect(r.x, r.y - S(2), r.width, r.height), ch, UiKit.HeavyItalic, 19f, held ? UiKit.Team : UiKit.InkSoft, TextAnchor.MiddleCenter);   // (the face main's Back links draw ‹ with)
        return hit;
    }

    void DrawSlider(Item it, Rect r, int id, bool live)
    {
        float v = it.get(), vw = S(60);
        UiKit.Text(new Rect(r.xMax - vw, r.y, vw, r.height), it.fmt != null ? it.fmt(v) : v.ToString("0.##"), UiKit.HeavyItalic, 13f, UiKit.Fg, TextAnchor.MiddleRight);
        var ta = new Rect(r.x, r.y, r.width - vw - S(6), r.height);
        if (ta.width > S(250))
        {
            float b = S(36), by = ta.y + (ta.height - S(44)) / 2;
            if (StepBtn(new Rect(ta.x, by, b, S(44)), id + 1, false, live)) Set(it, v - it.step);
            if (StepBtn(new Rect(ta.xMax - b, by, b, S(44)), id + 2, true, live)) Set(it, v + it.step);
            ta = new Rect(ta.x + b + S(2), ta.y, ta.width - 2 * b - S(4), ta.height);
        }
        float x0 = ta.x + S(10), w = Mathf.Max(1, ta.width - S(20)), cy = ta.y + ta.height / 2;
        float t = Mathf.InverseLerp(it.min, it.max, v);
        bool active = live && mode == SliderDrag && pressId == id;
        float th = Mathf.Max(2f, Mathf.Round(S(4f)));
        UiKit.Rect(new Rect(x0, cy - th / 2, w, th), UiKit.A(Color.white, 0.12f));
        if (t > 0.001f) UiKit.Rect(new Rect(x0, cy - th / 2, w * t, th), UiKit.Team);
        if (it.resettable) UiKit.Rect(new Rect(x0 + w * Mathf.InverseLerp(it.min, it.max, it.def) - UiKit.HairPx * 0.5f, cy - S(9), UiKit.HairPx, S(18)), UiKit.InkMuted); // the default
        float a = UiKit.Smooth(id ^ 0x2B000000, active ? 1f : 0f, 20f);
        // the knob: a light block (a touch bigger while dragged)
        float kw = S(9f + 2f * a), kh = S(18f + 3f * a);
        UiKit.Rect(new Rect(x0 + w * t - kw * 0.5f, cy - kh * 0.5f, kw, kh), UiKit.Fg);
        if (!live) return;
        var hit = OnScreen(ta);
        if (evt == EvDown && Hit(hit)) { pressId = id; pressSlider = true; }
        bool tap = evt == EvUp && clickId == id && Hit(hit);
        if ((active && evt == EvDrag) || tap) Set(it, it.min + Mathf.Clamp01((mp.x - (origin.x + x0)) / w) * (it.max - it.min));
    }

    // a choice shown as pictures (graphics level, 3D resolution): a game shot per option, the chosen one framed, its name under it
    void DrawThumbChoice(Item it, Rect r, int id, bool live, int n, int sel)
    {
        float gap = S(8), cw = (r.width - (n - 1) * gap) / n, th = cw * 0.5f, lh = S(16), top = r.center.y - (th + S(6) + lh) * 0.5f;
        for (int k = 0; k < n; k++)
        {
            var cr = new Rect(r.x + k * (cw + gap), top, cw, th + S(6) + lh);
            bool tapped = Btn(cr, id + 1 + k, null, LookNone, live);
            float on = UiKit.Smooth(id ^ 0x2D000000 ^ (k << 8), k == sel ? 1f : 0f, 30f);
            var pic = new Rect(cr.x, cr.y, cw, th);
            UiKit.Rect(pic, UiKit.A(Color.black, 0.30f));
            UiKit.Thumb(pic, it.optThumb[k], Mathf.Lerp(0.55f, 1f, on));
            if (on > 0.01f) UiKit.Outline(new Rect(pic.x - S(1), pic.y - S(1), pic.width + S(2), pic.height + S(2)), new Color(UiKit.Team.r, UiKit.Team.g, UiKit.Team.b, on), 0f, 2f);
            UiKit.Text(new Rect(cr.x, pic.yMax + S(5), cw, lh), UiKit.Upper(it.options[k]), UiKit.HeavyItalic, ThumbSize, Color.Lerp(UiKit.InkSub, UiKit.Fg, on), TextAnchor.MiddleCenter);
            if (tapped && k != sel) Set(it, k);
        }
    }


    static readonly string[] OffOnNames = { "Off", "On" };
    void DrawChoice(Item it, Rect r, int id, bool live)
    {
        int n = it.options.Length, sel = Mathf.Clamp(Mathf.RoundToInt(it.get()), 0, n - 1);
        if (it.optThumb != null) { DrawThumbChoice(it, r, id, live, n, sel); return; }
        // every segment as wide as the widest name (measured when the screen's size changes), the strip against the right edge
        if (it.segFor != Screen.height)
        {
            it.segFor = Screen.height;
            float m = 0f; for (int k = 0; k < n; k++) m = Mathf.Max(m, UiKit.Width(UiKit.Upper(it.options[k]), UiKit.HeavyItalic, SegSize));
            float ic = it.optIcon != null ? S(17) : 0f;
            it.segW = m + S(16) + ic; it.segMin = m + S(7) + ic;
        }
        float ch = S(30), cy0 = r.center.y - ch * 0.5f;
        if (n <= 5 && !it.stepper && it.segMin * n <= r.width)   // (they shrink to their least width before the row becomes "‹ value ›")
        {
            float sw = Mathf.Min(Mathf.Max(it.segW, S(46)), r.width / n);
            bool toggle = n == 2 && it.options[0] == OffOnNames[0] && it.options[1] == OffOnNames[1];
            float pos = UiKit.Smooth(id ^ 0x1C000000, sel, 60f), sx = r.xMax - sw * n, in2 = Mathf.Max(1f, Mathf.Round(S(2f)));
            UiKit.Rect(new Rect(sx, cy0, sw * n, ch), UiKit.A(Color.black, 0.30f));
            // the chosen one: the team colour, sliding (an Off / On toggle's Off a raised grey: nothing is lit)
            Color selC = toggle ? Color.Lerp(UiKit.Chosen, UiKit.Team, Mathf.Clamp01(pos)) : UiKit.Team, onInk = UiKit.OnColor(UiKit.Team);
            UiKit.Rect(new Rect(sx + pos * sw + in2, cy0 + in2, sw - 2f * in2, ch - 2f * in2), selC);
            for (int k = 0; k < n; k++)
            {
                var sr = new Rect(sx + k * sw, r.y, sw, r.height);
                bool tapped = Btn(sr, id + 1 + k, null, LookGhost, live);
                float on = Mathf.Clamp01(1f - Mathf.Abs(pos - k));
                string o = UiKit.Upper(it.options[k]);
                var tcol = Color.Lerp(UiKit.InkSub, toggle && k == 0 ? UiKit.Fg : onInk, on);
                if (it.optIcon != null && it.optIcon[k] >= 0)
                {
                    float gs = S(13), tw0 = UiKit.Width(o, UiKit.HeavyItalic, SegSize), gx = sr.center.x - (tw0 + gs + S(4)) * 0.5f;
                    UiKit.Glyph(new Rect(gx, cy0 + (ch - gs) * 0.5f, gs, gs), it.optIcon[k], tcol);
                    UiKit.Text(new Rect(gx + gs + S(4), cy0, tw0 + S(6), ch), o, UiKit.HeavyItalic, SegSize, tcol, TextAnchor.MiddleLeft);
                }
                else UiKit.Text(new Rect(sr.x, cy0, sr.width, ch), o, UiKit.HeavyItalic, SegSize, tcol, TextAnchor.MiddleCenter);
                if (tapped && k != sel) Set(it, k);
            }
            return;
        }
        // too many or too long for segments in a row: "‹ value ›" in the same dark strip, a tick for each choice under the value
        float b = S(36), stripW = Mathf.Min(r.width, S(260)), sx0 = r.xMax - stripW;
        UiKit.Rect(new Rect(sx0, cy0, stripW, ch), UiKit.A(Color.black, 0.30f));
        if (CharBtn(new Rect(sx0, r.y, b, r.height), id + 1, "\u2039", live)) Set(it, (sel - 1 + n) % n);
        if (CharBtn(new Rect(r.xMax - b, r.y, b, r.height), id + 2, "\u203a", live)) Set(it, (sel + 1) % n);
        var mid = new Rect(sx0 + b, cy0, stripW - 2 * b, ch);
        string val = UiKit.Upper(it.options[sel]);
        UiKit.Text(new Rect(mid.x, mid.y - (n <= 12 ? S(2) : 0f), mid.width, mid.height), val, UiKit.HeavyItalic, UiKit.Fit(val, UiKit.HeavyItalic, 12f, mid.width - S(8), 8.5f), UiKit.Fg, TextAnchor.MiddleCenter);
        if (n <= 12)
        {
            float d = S(5), dg = S(3), tw = n * d + (n - 1) * dg, dx = mid.center.x - tw / 2, dy = cy0 + ch - S(6);
            for (int k = 0; k < n; k++) UiKit.Rect(new Rect(dx + k * (d + dg), dy, d, Mathf.Max(2f, Mathf.Round(S(2f)))), k == sel ? UiKit.Team : UiKit.A(Color.white, 0.14f));
        }
    }
}
