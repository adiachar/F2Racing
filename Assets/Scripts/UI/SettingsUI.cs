// SettingsUI.cs — the tabbed settings screen, drawn with IMGUI from GameManager.OnGUI (in a race = paused, and
// from the start menu). It knows nothing about the game: GameManager (GameManagerSettings.cs) hands it tabs of
// rows, each row with a label, a one-line help text, a default and get/set callbacks.
//  * Slider rows: a real draggable slider with the live value and its unit; a tap on the track jumps there,
//    and on wide screens "-" / "+" buttons move one step.
//  * Choice rows: segmented buttons; when the names do not fit they turn into a "< value >" stepper.
//  * Action rows: one button.
//  * Every tab has "Reset tab to defaults" (two taps, so a slip of the thumb does not reset anything).
// The list scrolls by dragging it. IMGUI's own buttons fire on release even after a drag, so all controls here
// are hit-tested by hand: a press becomes a tap, a list scroll (moved up/down) or a slider drag (moved sideways).
// Look: the front end's "F · Soft dark" page (UiKit.cs), from the menu and in a paused race alike: the masthead
// (in the menu with the nav pill, SETTINGS lit, PLAY / DRIVER / the brand leave through UiKit.NavRequest; in a race the
// brand and "GAME PAUSED"), the tabs as the grey pill segmented control under it (the chosen one a black pill that
// slides; the type shrinks to keep one row on a narrow screen), rows clean on white as label / help on the left and the
// control on the right over quiet rules: sliders with a black fill and a black slanted knob, choices as grey slanted
// chips (the chosen one black; an Off / On toggle's Off dark grey), "‹ value ›" steppers with black slanted arrow blocks
// and a small accent tick for the position, black slanted action buttons; at the bottom the "Reset tab to defaults"
// link and the accent DONE (RESUME in a race) button with its arrow.
// Layout units: 390 units = screen height. Touch targets are 44 units, so the same layout fits a 19.5:9 phone (844
// units wide) and a 4:3 tablet (520 units wide).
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
        public int icon = -1;                 // the row's glyph (UiKit.GlyphNames); set from the label when not given
        public int[] optIcon;                 // optional: a glyph per choice
        public int[] optThumb;                // optional: a thumbnail per choice (UiThumbs.png); the row is taller then
        public string helpShort, hStr; public float hW, hH;   // hStr / hW / hH: the help text's wrapped height, measured when the text or width changes              // the first sentence of help (made once)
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

    string[] tabNames;   // the tab names for the pill (made once)
    public SettingsUI(List<Tab> tabs, Action commit)
    {
        this.tabs = tabs; this.commit = commit; scroll = new float[tabs.Count];
        int off = UiKit.GlyphIndex("cross"), on = UiKit.GlyphIndex("check");
        foreach (var t in tabs) foreach (var it in t.items)
        {
            if (it.icon < 0) it.icon = UiKit.GlyphIndex(AutoIcon(it.label));
            if (it.optIcon == null && it.kind == Kind.Choice && it.options.Length == 2 && it.options[0] == "Off" && it.options[1] == "On") it.optIcon = new[] { off, on };
            string h = it.help ?? ""; int dot = h.IndexOf(". ", StringComparison.Ordinal);
            it.helpShort = dot > 8 ? h.Substring(0, dot + 1) : h;
        }
    }

    // ------------------------------------------------------------------ pointer (one finger or the mouse)
    const int EvNone = 0, EvDown = 1, EvDrag = 2, EvUp = 3, EvWheel = 4;
    const int Idle = 0, Pending = 1, Scrolling = 2, SliderDrag = 3;
    const int IdTab = 900000, IdClose = 900100, IdReset = 900101;
    int evt, mode, pressId = -1, clickId = -1;
    bool pressSlider, pressInList, dirty;
    Vector2 mp, pressPos, origin; float pressScroll; Rect clip;
    float rowHCur;
    float RH(Item it) => it.optThumb != null ? rowHCur * 1.9f : rowHCur;
    float TotalH(Tab t) { float h = rowHCur; foreach (var it in t.items) if (it.hidden == null || !it.hidden()) h += RH(it); return h; } // + the reset row
    int resetArmedTab = -1; float resetArmedT = -10, resetDoneT = -10;

    // a glyph for each setting, from its label (made once, in the constructor)
    static string AutoIcon(string l)
    {
        l = l.ToLowerInvariant();
        switch (l)
        {
            case "steering": return "steer";
            case "steering sensitivity": return "sens";
            case "steering curve": return "curve";
            case "maximum steering lock": return "maxlock";
            case "return to centre": return "center";
            case "steering at speed": return "speed";
            case "tilt direction": return "swap";
            case "tilt centre": return "compass";
            case "tilt dead zone": return "deadzone";
            case "tilt for full lock": return "angle";
            case "tilt response": return "pulse";
            case "tilt smoothing": return "smooth";
            case "throttle pedal": return "bolt";
            case "brake pedal": return "pedal";
            case "brake sensitivity": return "gauge";
            case "brake curve": return "chart";
            case "difficulty": return "trophy";
            case "career restarts": return "restart";
            case "traction control": return "tire";
            case "abs brakes": return "lockc";
            case "steering assist": return "grab";
            case "braking assist": return "brake";
            case "racing line": return "line";
            case "car": return "carside";
            case "tyre compound": return "tire";
            case "aero balance": return "wind";
            case "brake bias": return "scales";
            case "brake migration": return "merge";
            case "engine braking": return "engine";
            case "diff lock, on throttle": return "lockc";
            case "diff lock, off throttle": return "unlock";
            case "front ride height": return "up";
            case "rear ride height": return "down";
            case "camera": return "camera";
            case "chase field of view": return "aperture";
            case "cockpit field of view": return "eye";
            case "cockpit seat height": return "vert";
            case "cockpit seat position": return "cockpit";
            case "camera shake": return "vibrate";
            case "braking jolt": return "jolt";
            case "halo cam: helmet in view": return "halo";
            case "halo in cockpit": return "far";
            case "look back button": return "back";
            case "tilt lock": return "tilt";
            case "graphics level": return "gfx";
            case "frame rate": return "speed";
            case "3d resolution": return "monitor";
            case "resolution scale": return "corners";
            case "shadows": return "shadow";
            case "show fps": return "gauge";
            case "render stats (debug)": return "chart";
            case "performance graph (debug)": return "pulse";
            case "sound": return "sound";
            case "master volume": return "sliders";
            case "engine volume": return "engine";
            case "tyre volume": return "tire";
            case "effects volume": return "pulse";
            case "team radio": return "headset";
            case "commentary": return "mic";
            case "commentary volume": return "chart";
            case "speed units": return "gauge";
            case "driver read-out": return "user";
            case "map": return "map";
            case "timing tower": return "chart";
            case "sector times": return "timer";
            case "live delta": return "pulse";
            case "damage": return "carside";
            case "flags & safety car": return "flag";
            case "race start": return "bolt";
            case "post-race": return "trophy";
            case "story": return "film";
            case "race distance": return "ruler";
            case "vibration": return "vibrate";
            case "livery": return "palette";
            case "restart": return "restart";
            case "retire from race": return "exit";
            case "leave": return "back";
            case "reset progress (debug)": return "warn";
        }
        return "sliders";
    }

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
    const int LookGlass = 0, LookAccent = 1, LookGhost = 2, LookArmed = 3, LookNone = 4;
    const float LabelSize = 13.5f, HelpSize = 10f, SegSize = 11.5f, TabSize = 11.5f;

    // a hand-tested button: true on the frame it is tapped. Draws by look: LookGlass = an outlined ink rectangle (a
    // secondary action), LookAccent = the black primary (tracked caps, the red square), LookGhost = a text link,
    // LookArmed = ink text over a red underline (confirm), LookNone = only the press tint. Text centred.
    bool Btn(Rect r, int id, string text, int look, bool live = true, float size = SegSize, float radius = 0f)
    {
        var sr = OnScreen(r);
        bool held = live && mode == Pending && pressId == id && Hit(sr);
        float p = UiKit.Smooth(id ^ 0x3A000000, held ? 1f : 0f, 26f);
        Color tc = Color.Lerp(UiKit.Fg, UiKit.Red, p);
        switch (look)
        {
            case LookGlass: // a black slanted block, white italic capitals
            {
                UiKit.Slant(r, Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, p));
                if (text != null)
                {
                    string cs = UiKit.Upper(text); float sk = UiKit.SlantW(r.height);
                    UiKit.Text(r, cs, UiKit.HeavyItalic, UiKit.Fit(cs, UiKit.HeavyItalic, size, r.width - 2f * sk - S(16), size * 0.6f), UiKit.Fg, TextAnchor.MiddleCenter);
                    text = null;
                }
                break;
            }
            case LookAccent: // the primary: a red slanted block, white italic capitals and an arrow
            {
                UiKit.Slant(r, Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), p));
                if (text != null)
                {
                    string cs = UiKit.Upper(text); float aw = Mathf.Round(S(size * 0.95f)), gap = S(10), sk = UiKit.SlantW(r.height);
                    float ts = UiKit.Fit(cs, UiKit.HeavyItalic, size, r.width - 2f * sk - S(28) - aw - gap, size * 0.6f), tw = UiKit.Width(cs, UiKit.HeavyItalic, ts);
                    float x = r.center.x - (tw + gap + aw) * 0.5f;
                    UiKit.Text(new Rect(x, r.y, tw + S(4), r.height), cs, UiKit.HeavyItalic, ts, Color.white);
                    UiKit.Icon(new Rect(x + tw + gap, r.center.y - aw * 0.5f, aw, aw), UiKit.IconArrow, Color.white);
                    text = null;
                }
                break;
            }
            case LookGhost:
                break;
            case LookArmed:
                UiKit.Rect(new Rect(r.x, r.yMax - Mathf.Max(2f, Mathf.Round(S(2f))), r.width, Mathf.Max(2f, Mathf.Round(S(2f)))), UiKit.Red);
                break;
            default:
                if (p > 0.01f) UiKit.Rect(r, UiKit.A(UiKit.PaperTint, p));
                break;
        }
        if (text != null) UiKit.Text(r, text, UiKit.Heavy, size, tc, TextAnchor.MiddleCenter);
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
    bool DrawScreen(string subtitle)
    {
        var e = Event.current; evt = EventKind(e); mp = e.mousePosition;
        float sw = Screen.width, sh = Screen.height;
        origin = Vector2.zero; clip = new Rect(0, 0, sw, sh);
        bool close = false;

        // ---- layout: the paper page frame; a row of text tabs under the masthead (two on a narrow screen), the rows
        bool inRace = !string.IsNullOrEmpty(subtitle);
        var f = UiKit.PaperFrame(72f);
        // (Dec 14, Adi: the canvas v2 design) from the menu, Settings opens on an overview of tiles, one per tab; a tile opens
        // today's list on that tab, whose Back returns here. In a race the list opens straight away, as before.
        if (Time.frameCount - lastDrawFrame > 2) { overview = !inRace && !ShotPage; if (overview) BuildOverview(); }
        lastDrawFrame = Time.frameCount;
        if (inRace) overview = false;
        if (overview) return DrawOverview(f, e);
        int nt = tabs.Count;
        if (tabNames == null || tabNames.Length != nt) { tabNames = new string[nt]; for (int i = 0; i < nt; i++) tabNames[i] = tabs[i].name; }
        // one row of tabs in the black pill: the type shrinks until it fits the page width
        float tabSize = TabSize * 0.82f, tw0 = UiKit.PillTabsWidth(tabNames, tabSize);
        if (tw0 > f.w) { float fixedW = UiKit.U(8) + nt * UiKit.U(26); tabSize = Mathf.Max(6.5f, tabSize * (f.w - fixedW) / Mathf.Max(1f, tw0 - fixedW)); }
        float tabH = S(30), tabsTop = f.head - S(2);
        float bodyY = tabsTop + tabH + S(10);
        float cx = f.x0, cw = f.w;
        float listH = f.foot - S(8) - bodyY;
        var view = new Rect(cx, bodyY, cw, listH);
        float lw = Mathf.Min(cw * 0.42f, S(300)), ctlW = cw - lw - S(10);
        float rowH = lw < S(220) ? S(70) : S(60); rowHCur = rowH; // a narrow label column (4:3 screens): room for three lines of help
        tab = Mathf.Clamp(tab, 0, tabs.Count - 1);
        var cur = tabs[tab];
        int tabAtStart = tab;
        int shown = 0; foreach (var it in cur.items) if (it.hidden == null || !it.hidden()) shown++;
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

        // ---- frame: the paper page and the masthead (nav in the menu; the wordmark and "game paused" in a race)
        UiKit.PaperPage(inRace ? 0.97f : 1f);
        float ent = UiKit.Enter("settings", 0, 0.04f, 0.4f);
        if (!inRace)
        {
            int nav = UiKit.Masthead(f, UiKit.NavSettings);
            if (nav == UiKit.NavPlay || nav == UiKit.NavChallenges || nav == UiKit.NavDriver || nav == UiKit.NavHome || nav == UiKit.NavDownloads) { UiKit.NavRequest = nav; close = true; }
        }
        else UiKit.Masthead(f, UiKit.NavNone, false, subtitle, true);   // (over a paused race: the text brand, no logo texture)
        UiKit.PushAlpha(ent);

        // ---- tabs: the black pill, the chosen one a red pill that slides
        // (Dec 18, Adi) from the menu a section page shows only its own name: the overview's tiles switch sections
        if (inRace)
        {
            int nTab = UiKit.PillTabs(new Rect(f.x0, tabsTop, 0f, tabH), tabNames, tab, tabSize, true, false, KeyTabHl);
            if (nTab != tab) { tab = nTab; resetArmedTab = -1; UiKit.Mark(KeyTabSwitch); }
        }
        else UiKit.Text(new Rect(f.x0, tabsTop, f.w, tabH), tabNames[tab], UiKit.Heavy, 17f, UiKit.Fg, TextAnchor.MiddleLeft);

        // ---- rows (a scrolling list); they slide in after a tab switch
        if (tab != tabAtStart) { cur = tabs[tab]; shown = 0; foreach (var it in cur.items) if (it.hidden == null || !it.hidden()) shown++; maxScroll = Mathf.Max(0, TotalH(cur) - listH); scroll[tab] = Mathf.Clamp(scroll[tab], 0, maxScroll); }
        float since = UiKit.Since(KeyTabSwitch);
        GUI.BeginGroup(view);
        origin = view.position; clip = view;
        int row = 0; float yAcc = 0;
        for (int i = 0; i < cur.items.Count; i++)
        {
            var it = cur.items[i];
            if (it.hidden != null && it.hidden()) continue;
            float rh = RH(it), y = yAcc - scroll[tab]; yAcc += rh; row++;
            if (y + rh < 0 || y > listH) continue;
            float ra = UiKit.EaseOut(since / 0.1f); // all rows fade together, no stagger, no slide
            UiKit.PushAlpha(ra);
                        string why = it.locked != null ? it.locked() : null;
            bool live = why == null;
            int id = tab * 10000 + i * 20;
            UiKit.Hair(0, cw - S(8), y + rh - UiKit.HairPx, UiKit.PaperTrack);
            var oc = GUI.color; if (!live) GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * 0.38f);
            // the round icon plate, then the label and one short line, the plate and the text block centred on the row
            float px = S(38), tx = px + S(10), tw = lw - tx - S(12);
            string hs = live ? (it.optHelp != null && it.kind == Kind.Choice ? it.optHelp[Mathf.Clamp(Mathf.RoundToInt(it.get()), 0, it.optHelp.Length - 1)] : it.helpShort) : why;
            if (!ReferenceEquals(hs, it.hStr) || it.hW != tw) { it.hStr = hs; it.hW = tw; it.hH = UiKit.Height(hs, UiKit.Body, HelpSize, tw); }
            float block = S(19) + S(3) + it.hH, top = y + (rh - block) * 0.5f, pcy = y + rh * 0.5f;
            UiKit.Rect(new Rect(0, pcy - px * 0.5f, px, px), UiKit.Chip, 999f);
            UiKit.Glyph(new Rect(px * 0.2f, pcy - px * 0.3f, px * 0.6f, px * 0.6f), it.icon, UiKit.Fg);
            UiKit.Text(new Rect(tx, top, tw, S(19)), it.label, UiKit.Heavy, UiKit.Fit(it.label, UiKit.Heavy, LabelSize, tw, 10.5f), UiKit.Fg);
            GUI.color = oc;
            UiKit.Text(new Rect(tx, top + S(22), tw, it.hH + S(2)), hs, UiKit.Body, HelpSize, live ? UiKit.InkSub : UiKit.BadInk, TextAnchor.UpperLeft, true);
            if (!live) GUI.color = new Color(oc.r, oc.g, oc.b, oc.a * 0.38f);
            float chH = it.optThumb != null ? rh - S(14) : S(44);
            var cr = new Rect(lw, y + (rh - chH) / 2, ctlW - S(8), chH);
            if (it.kind == Kind.Slider) DrawSlider(it, cr, id, live);
            else if (it.kind == Kind.Choice) DrawChoice(it, cr, id, live);
            else if (Btn(new Rect(cr.x, cr.y, Mathf.Min(cr.width, S(280)), cr.height), id, it.actText != null ? it.actText() : it.label, LookGlass, live, 12f)) { it.act?.Invoke(); dirty = true; }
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
                string rt0 = UiKit.Upper(done0 ? "Defaults restored" : armed0 ? "Tap again to reset" : "Reset tab to defaults");
                float rbw0 = UiKit.Width(rt0, UiKit.HeavyItalic, 12.5f) + S(8);
                var rr0 = new Rect(0, ry + (rowH - S(44)) / 2, rbw0, S(44));
                if (Btn(rr0, IdReset, null, LookNone, true))
                {
                    if (!armed0) { resetArmedTab = tab; resetArmedT = now0; resetDoneT = -10; }
                    else
                    {
                        foreach (var it in cur.items) if (it.resettable && it.kind != Kind.Action) Set(it, it.def);
                        resetArmedTab = -1; resetDoneT = now0; dirty = true;
                    }
                }
                UiKit.Text(new Rect(rr0.x, rr0.y + S(3), rr0.width, S(20)), rt0, UiKit.HeavyItalic, 12.5f, UiKit.Fg);
                if (armed0) UiKit.Rect(new Rect(rr0.x, rr0.y + S(21), rbw0 - S(8), Mathf.Max(2f, Mathf.Round(S(2f)))), UiKit.Red);
                UiKit.Text(new Rect(rr0.x, rr0.y + S(24), S(320), S(18)), armed0 ? "Every row on this tab goes back to its default" : "Every row on this tab, back to its default", UiKit.Body, 11f, UiKit.InkSub);
            }
        }
        if (maxScroll > 0)
        {
            float bar = Mathf.Max(S(20), listH * listH / TotalH(cur)), bw = S(3);
            UiKit.Rect(new Rect(cw - bw, S(4), bw, listH - S(8)), UiKit.PaperTrack);
            UiKit.Rect(new Rect(cw - bw, S(4) + (listH - S(8) - bar) * scroll[tab] / maxScroll, bw, bar), mode == Scrolling ? UiKit.Fg : UiKit.InkSub);
        }
        GUI.EndGroup();
        origin = Vector2.zero; clip = new Rect(0, 0, sw, sh);

        // ---- the action row: "Reset tab to defaults" (two taps) and a hint on the left, the red DONE / RESUME right
                float doneW = Mathf.Max(S(150), UiKit.BlackButtonWidth(inRace ? "Resume" : "Done"));
        if (Btn(new Rect(f.x1 - doneW, f.actY - S(24), doneW, S(48)), IdClose, inRace ? "Resume" : "Done", LookAccent, true, 16f)) close = true;
        float hx = f.x0;
        if (!inRace)
        {   // Back: the overview
            if (UiKit.Link(new Rect(f.x0, f.actY - S(22), S(96), S(44)), "\u2039  Back", "Settings")) { overview = true; BuildOverview(); }
            hx += S(120);
        }
        UiKit.Text(new Rect(hx, f.actY - S(9), S(420), S(18)), maxScroll <= 0 ? "Changes apply at once" : "Drag the list to scroll  ·  changes apply at once", UiKit.Body, 11f, UiKit.InkSub);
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

    // ------------------------------------------------------------------ the overview (menu only)
    int lastDrawFrame = -100; bool overview;
    public static bool ShotPage;   // screenshots (DebugShots menu=settings page=1): the asked tab's page, not the overview
    static readonly string[] TabGlyph = { "steer", "sliders", "carside", "camera", "gfx", "sound", "user", "helmet" };
    static readonly int[] TopRow = { 0, 1, 2, 4 }, BottomRow = { 3, 5, 6, 7 };   // CONTROLS ASSISTS CAR SETUP GRAPHICS / CAMERA AUDIO GAME ACCOUNT (Dec 22)
    string[] tabSum, tabUpper; int[] tabGlyph;
    readonly string[] phoneCap = new string[3], phoneVal = new string[3];
    string phoneName, phoneSub;
    const int IdTile = 900200;

    static string ValueText(Item it)
    {
        if (it.kind == Kind.Choice) return it.options[Mathf.Clamp(Mathf.RoundToInt(it.get()), 0, it.options.Length - 1)];
        if (it.kind == Kind.Slider) { float v = it.get(); return it.fmt != null ? it.fmt(v) : v.ToString("0.##"); }
        return it.actText != null ? it.actText() : it.label;
    }
    // the tiles' lines: the first two shown choices / sliders of each tab ("Drag  ·  Off"), made when the overview opens
    void BuildOverview()
    {
        int n = tabs.Count;
        if (tabSum == null || tabSum.Length != n) { tabSum = new string[n]; tabUpper = new string[n]; tabGlyph = new int[n]; }
        for (int t = 0; t < n; t++)
        {
            tabUpper[t] = UiKit.Upper(tabs[t].name);
            tabGlyph[t] = UiKit.GlyphIndex(t < TabGlyph.Length ? TabGlyph[t] : "sliders");
            string a = null, b = null;
            foreach (var it in tabs[t].items)
            {
                if (it.kind == Kind.Action || (it.hidden != null && it.hidden())) continue;
                if (a == null) a = it.label + " " + ValueText(it).ToLowerInvariant(); else { b = ValueText(it); break; }
            }
            if (a == null)   // a tab of buttons only (ACCOUNT): its first shown button's text
                foreach (var it in tabs[t].items)
                    if (it.kind == Kind.Action && !(it.hidden != null && it.hidden())) { a = ValueText(it); break; }
            tabSum[t] = a == null ? "" : b == null ? a : a + "  \u00b7  " + b;
        }
        if (phoneName == null)
        {
            phoneName = UiKit.Upper(SystemInfo.deviceModel ?? "This device");
            int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            string gpu = SystemInfo.graphicsDeviceName ?? "";
            int cut = gpu.IndexOf('('); if (cut > 3) gpu = gpu.Substring(0, cut).TrimEnd(' ', ',');
            if (gpu.Length > 26) gpu = gpu.Substring(0, 26).TrimEnd() + "\u2026";
            phoneSub = gpu + (hz > 0 ? "  \u00b7  " + hz + " Hz screen" : "");
        }
        // THIS PHONE: the graphics tab's first three rows (level, frame rate, 3D resolution)
        int g = 4 < n ? 4 : n - 1, k = 0;
        foreach (var it in tabs[g].items)
        {
            if (k >= 3) break;
            if (it.kind == Kind.Action || (it.hidden != null && it.hidden())) continue;
            phoneCap[k] = UiKit.Upper(it.label); phoneVal[k] = ValueText(it); k++;
        }
        for (; k < 3; k++) { phoneCap[k] = ""; phoneVal[k] = ""; }
    }

    bool DrawOverview(UiKit.Frame f, Event e)
    {
        bool close = false;
        clickId = -1; origin = Vector2.zero; clip = new Rect(0, 0, Screen.width, Screen.height);
        if (evt == EvDown) { mode = Pending; pressId = -1; pressSlider = false; pressPos = mp; pressInList = false; }
        else if (evt == EvDrag && mode == Pending) { float dx = mp.x - pressPos.x, dy = mp.y - pressPos.y; if (dx * dx + dy * dy > S(14) * S(14)) mode = Scrolling; }
        else if (evt == EvUp && mode == Pending) clickId = pressId;

        UiKit.PaperPage();
        float ent = UiKit.Enter("settings", 0, 0.04f, 0.4f);
        int nav = UiKit.Masthead(f, UiKit.NavSettings);
        if (nav == UiKit.NavPlay || nav == UiKit.NavChallenges || nav == UiKit.NavDriver || nav == UiKit.NavHome || nav == UiKit.NavDownloads) { UiKit.NavRequest = nav; close = true; }
        UiKit.PushAlpha(ent);
        const float sk = UiKit.SkewPanel;
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float y = f.top - S(6);
        // ---- the heading
        UiKit.Kicker(new Rect(x0 + S(2), y, S(260), S(14)), "Every setting, one place", 8.6f);
        float tw0 = UiKit.Width("SETTINGS", UiKit.HeavyItalic, 26f);
        UiKit.Text(new Rect(x0, y + S(12), tw0 + S(8), S(34)), "SETTINGS", UiKit.HeavyItalic, 26f, UiKit.Fg);
        UiKit.Slant(new Rect(x0 + tw0 + S(6), y + S(19), S(7), S(20)), UiKit.Team);
        // ---- the body: THIS PHONE on the left (under a line of text), the tab tiles in two rows on the right
        float by = f.top + S(46), bb = f.foot - S(10), bh = bb - by, gap = Mathf.Max(3f, S(8f));
        float lw = Mathf.Clamp(W * 0.25f, S(132), S(200));
        float ph = Mathf.Round(bh * 0.62f);
        UiKit.Text(new Rect(x0 + S(2), by, lw - S(10), bh - ph - gap), "Changes apply at once. A tile opens its page.", UiKit.Body, 9.4f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        PhoneTile(new Rect(x0, bb - ph, lw, ph));
        float rx0 = x0 + lw + S(14), RW = x1 - rx0;
        float h1 = Mathf.Round((bh - gap) * 0.5f), h2 = bh - gap - h1;
        float sl1 = UiKit.SlantW(h1, sk), cw1 = (RW + 3f * (sl1 - gap)) / 4f;
        for (int i = 0; i < TopRow.Length; i++)
            if (TopRow[i] < tabs.Count && TabTile(new Rect(rx0 + i * (cw1 - sl1 + gap), by, cw1, h1), TopRow[i], false)) { tab = TopRow[i]; overview = false; UiKit.Mark(KeyTabSwitch); }
        // the bottom row: CAMERA wide with the cockpit render, then AUDIO, GAME and ACCOUNT as wide as the top tiles; it starts further
        // left by the lean so the columns of the two rows line up along the slant
        float bx = rx0 - UiKit.SlantW(h1 + gap, sk), sl2 = UiKit.SlantW(h2, sk);
        float small = cw1 - sl1 + sl2, wide = (x1 - UiKit.SlantW(h1 + gap, sk) - bx) - (BottomRow.Length - 1) * (small - sl2 + gap);
        float bxs = bx;
        for (int i = 0; i < BottomRow.Length; i++)
        {
            float w = i == 0 ? wide : small;
            if (BottomRow[i] < tabs.Count && TabTile(new Rect(bxs, by + h1 + gap, w, h2), BottomRow[i], i == 0)) { tab = BottomRow[i]; overview = false; UiKit.Mark(KeyTabSwitch); }
            bxs += w - sl2 + gap;
        }
        UiKit.PopAlpha();

        float doneW = Mathf.Max(S(150), UiKit.BlackButtonWidth("Done"));
        if (Btn(new Rect(f.x1 - doneW, f.actY - S(24), doneW, S(48)), IdClose, "Done", LookAccent, true, 16f)) close = true;
        if (UiKit.Link(new Rect(f.x0, f.actY - S(22), S(96), S(44)), "\u2039  Back", "Home")) close = true;

        if (evt == EvUp) { mode = Idle; pressId = -1; pressSlider = false; e.Use(); }
        else if (evt == EvDown || evt == EvDrag || evt == EvWheel) e.Use();
        return close;
    }

    static float Lean(Rect r, float y) => r.x + UiKit.SlantW(r.yMax - y, UiKit.SkewPanel);

    void PhoneTile(Rect r)
    {
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, UiKit.Chip, sk);
        float iw = r.width - UiKit.SlantW(r.height, sk) - S(26);
        float y = r.y + S(12);
        UiKit.Kicker(new Rect(Lean(r, y + S(7)) + S(14), y, iw, S(14)), "This phone", 8.2f);
        y += S(18);
        UiKit.Text(new Rect(Lean(r, y + S(9)) + S(13), y, iw + S(6), S(18)), phoneName, UiKit.HeavyItalic, UiKit.Fit(phoneName, UiKit.HeavyItalic, 12.5f, iw, 8f), UiKit.Fg);
        y += S(18);
        UiKit.Text(new Rect(Lean(r, y + S(7)) + S(14), y, iw, S(14)), phoneSub, UiKit.Body, UiKit.Fit(phoneSub, UiKit.Body, 8.4f, iw, 6f), UiKit.InkSub);
        float ry = y + S(22), rh = Mathf.Min(S(26), (r.yMax - S(8) - ry) / 3f);
        for (int i = 0; i < 3; i++, ry += rh)
        {
            float lx = Lean(r, ry + rh * 0.5f) + S(14), w = iw - S(6);
            UiKit.Hair(lx, lx + w, ry, UiKit.PaperTrack);
            UiKit.Text(new Rect(lx, ry, w * 0.44f, rh), phoneCap[i], UiKit.Heavy, UiKit.Fit(phoneCap[i], UiKit.Heavy, 7.2f, w * 0.44f, 5f), UiKit.InkSub);
            UiKit.Text(new Rect(lx + w * 0.46f, ry, w * 0.54f, rh), phoneVal[i], UiKit.HeavyItalic, UiKit.Fit(phoneVal[i], UiKit.HeavyItalic, 10f, w * 0.54f, 6f), UiKit.Fg, TextAnchor.MiddleRight);
        }
    }

    // a tab as a tile: the glyph, the name, the line; the camera tile shows the cockpit render. true when tapped
    bool TabTile(Rect r, int t, bool photo)
    {
        const float sk = UiKit.SkewPanel;
        int id = IdTile + t;
        float slh = UiKit.SlantW(r.height, sk) * 0.5f;
        var hr = new Rect(r.x + slh, r.y, r.width - 2f * slh, r.height);
        bool held = mode == Pending && pressId == id && Hit(OnScreen(hr));
        float p = UiKit.Smooth(id ^ 0x3A000000, held ? 1f : 0f, 26f);
        bool hit = Btn(hr, id, null, LookGhost);
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), sk);
        if (photo && r.height * 600f / 244f <= r.width * 0.92f) UiKit.PhotoRight(r, UiKit.PhotoCamera, 0.9f);   // narrow: no picture over the name
        float iw = r.width - UiKit.SlantW(r.height, sk) - S(24);
        float gs = Mathf.Min(S(22), r.height * 0.22f), gy = r.y + S(14);
        UiKit.Glyph(new Rect(Lean(r, gy + gs * 0.5f) + S(14), gy, gs, gs), tabGlyph[t], UiKit.Fg);
        UiKit.Icon(new Rect(r.xMax - UiKit.SlantW(S(20), sk) - S(22), r.y + S(14), S(9), S(9)), UiKit.IconChevR, UiKit.InkSub);
        float ty = r.yMax - S(42), lw0 = photo ? Mathf.Min(iw, r.width * 0.45f) : iw;
        UiKit.Text(new Rect(Lean(r, ty + S(9)) + S(13), ty, lw0 + S(6), S(18)), tabUpper[t], UiKit.HeavyItalic, UiKit.Fit(tabUpper[t], UiKit.HeavyItalic, 12.5f, lw0, 8f), UiKit.Fg);
        UiKit.Text(new Rect(Lean(r, ty + S(25)) + S(14), ty + S(18), lw0, S(14)), tabSum[t], UiKit.Body, UiKit.Fit(tabSum[t], UiKit.Body, 8.2f, lw0, 6f), UiKit.InkSub);
        return hit;
    }

    // a black slanted block with an icon (−, +, ‹, ›)
    bool StepBtn(Rect r, int id, bool plus, bool live) => IconBtn(r, id, plus ? UiKit.IconPlus : UiKit.IconMinus, live);
    bool IconBtn(Rect r, int id, int icon, bool live)
    {
        bool hit = Btn(r, id, null, LookNone, live, SegSize);
        bool held = live && mode == Pending && pressId == id && Hit(OnScreen(r));
        var b = new Rect(r.x + S(2), r.y + S(3), r.width - S(4), r.height - S(6));
        UiKit.Slant(b, held ? UiKit.ChosenHi : UiKit.Chosen);
        float s = Mathf.Min(b.width, b.height) * 0.45f;
        UiKit.Icon(new Rect(b.center.x - s * 0.5f, b.center.y - s * 0.5f, s, s), icon, UiKit.Fg);
        return hit;
    }

    void DrawSlider(Item it, Rect r, int id, bool live)
    {
        float v = it.get(), vw = S(72);
        var box = new Rect(r.xMax - vw, r.y, vw, r.height);
        UiKit.Text(box, it.fmt != null ? it.fmt(v) : v.ToString("0.##"), UiKit.HeavyItalic, 13f, UiKit.Fg, TextAnchor.MiddleRight);
        var ta = new Rect(r.x, r.y, r.width - vw - S(8), r.height);
        if (ta.width > S(250))
        {
            float b = S(44), by = ta.y + (ta.height - b) / 2;
            if (StepBtn(new Rect(ta.x, by, b, b), id + 1, false, live)) Set(it, v - it.step);
            if (StepBtn(new Rect(ta.xMax - b, by, b, b), id + 2, true, live)) Set(it, v + it.step);
            ta = new Rect(ta.x + b + S(4), ta.y, ta.width - 2 * b - S(8), ta.height);
        }
        float x0 = ta.x + S(10), w = Mathf.Max(1, ta.width - S(20)), cy = ta.y + ta.height / 2;
        float t = Mathf.InverseLerp(it.min, it.max, v);
        bool active = live && mode == SliderDrag && pressId == id;
        float th = Mathf.Round(S(5f));
        UiKit.Slant(new Rect(x0, cy - th / 2, w, th), UiKit.Chip);
        if (t > 0.001f) UiKit.Slant(new Rect(x0, cy - th / 2, Mathf.Max(th, w * t), th), UiKit.Fg);
        if (it.resettable) UiKit.Rect(new Rect(x0 + w * Mathf.InverseLerp(it.min, it.max, it.def) - UiKit.HairPx * 0.5f, cy - S(9), UiKit.HairPx, S(18)), UiKit.InkMuted); // the default
        float a = UiKit.Smooth(id ^ 0x2B000000, active ? 1f : 0f, 20f);
        // the knob: a black slanted block (a touch bigger while dragged)
        float kw = S(12f + 2f * a), kh = S(24f + 3f * a);
        UiKit.Slant(new Rect(x0 + w * t - kw * 0.5f - UiKit.SlantW(kh) * 0.5f, cy - kh * 0.5f, kw + UiKit.SlantW(kh), kh), Color.Lerp(UiKit.Fg, UiKit.InkSub, a));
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
            bool tapped = Btn(cr, id + 1 + k, null, LookNone, live, SegSize);
            float on = UiKit.Smooth(id ^ 0x2D000000 ^ (k << 8), k == sel ? 1f : 0f, 30f);
            var pic = new Rect(cr.x, cr.y, cw, th);
            UiKit.Rect(pic, UiKit.Chip, 4f);
            UiKit.Thumb(pic, it.optThumb[k], Mathf.Lerp(0.55f, 1f, on));
            if (on > 0.01f) UiKit.Outline(new Rect(pic.x - S(1), pic.y - S(1), pic.width + S(2), pic.height + S(2)), new Color(UiKit.Team.r, UiKit.Team.g, UiKit.Team.b, on), 4f, 2f);
            UiKit.Text(new Rect(cr.x, pic.yMax + S(5), cw, lh), UiKit.Upper(it.options[k]), UiKit.HeavyItalic, SegSize * 0.85f, Color.Lerp(UiKit.InkSub, UiKit.Fg, on), TextAnchor.MiddleCenter);
            if (tapped && k != sel) Set(it, k);
        }
    }

    static readonly string[] OffOnNames = { "Off", "On" };
    void DrawChoice(Item it, Rect r, int id, bool live)
    {
        int n = it.options.Length, sel = Mathf.Clamp(Mathf.RoundToInt(it.get()), 0, n - 1);
        if (it.optThumb != null) { DrawThumbChoice(it, r, id, live, n, sel); return; }
        float gap = S(4), sw = (r.width - (n - 1) * gap) / n;
        bool fits = n <= 5 && !it.stepper;
        for (int k = 0; k < n && fits; k++) if (UiKit.Width(UiKit.Upper(it.options[k]), UiKit.HeavyItalic, SegSize * 0.9f) + S(18) + (it.optIcon != null ? S(20) : 0f) > sw) fits = false;
        if (fits)
        {
            // grey slanted chips; the chosen one black (an Off / On toggle's Off dark grey) and sliding
            bool toggle = n == 2 && it.options[0] == OffOnNames[0] && it.options[1] == OffOnNames[1];
            float pos = UiKit.Smooth(id ^ 0x1C000000, sel, 60f), ch = S(32), cy0 = r.center.y - ch * 0.5f;
            for (int k = 0; k < n; k++) UiKit.Slant(new Rect(r.x + k * (sw + gap), cy0, sw, ch), UiKit.Chip);
            Color selC = UiKit.Chosen; // the chosen chip raised grey
            UiKit.Slant(new Rect(r.x + pos * (sw + gap), cy0, sw, ch), selC);
            for (int k = 0; k < n; k++)
            {
                var sr = new Rect(r.x + k * (sw + gap), r.y, sw, r.height);
                bool tapped = Btn(sr, id + 1 + k, null, LookNone, live, SegSize);
                float on = Mathf.Clamp01(1f - Mathf.Abs(pos - k));
                string o = UiKit.Upper(it.options[k]);
                var tcol = Color.Lerp(UiKit.InkSub, UiKit.Fg, on);
                if (it.optIcon != null && it.optIcon[k] >= 0)
                {
                    float gs = S(15), tw0 = UiKit.Width(o, UiKit.HeavyItalic, SegSize * 0.9f), x0 = sr.center.x - (tw0 + gs + S(5)) * 0.5f;
                    UiKit.Glyph(new Rect(x0, cy0 + (ch - gs) * 0.5f, gs, gs), it.optIcon[k], Color.Lerp(UiKit.InkSub, UiKit.Team, on));
                    UiKit.Text(new Rect(x0 + gs + S(5), cy0, tw0 + S(6), ch), o, UiKit.HeavyItalic, SegSize * 0.9f, tcol, TextAnchor.MiddleLeft);
                }
                else UiKit.Text(new Rect(sr.x, cy0, sr.width, ch), o, UiKit.HeavyItalic, SegSize * 0.9f, tcol, TextAnchor.MiddleCenter);
                if (tapped && k != sel) Set(it, k);
            }
            return;
        }
        // too many or too long for chips in a row: raised grey slanted ‹ › blocks at the ends of a grey plate, position ticks
        float b = r.height * 0.9f;
        var lb = new Rect(r.x, r.y, b, r.height); var rb = new Rect(r.xMax - b, r.y, b, r.height);
        UiKit.Slant(new Rect(r.x + b * 0.5f, r.y + S(3), r.width - b, r.height - S(6)), UiKit.Chip);
        if (IconBtn(lb, id + 1, UiKit.IconChevL, live)) Set(it, (sel - 1 + n) % n);
        if (IconBtn(rb, id + 2, UiKit.IconChevR, live)) Set(it, (sel + 1) % n);
        var mid = new Rect(r.x + b, r.y, r.width - 2 * b, r.height);
        string val = UiKit.Upper(it.options[sel]);
        UiKit.Text(new Rect(mid.x, mid.y - S(3), mid.width, mid.height), val, UiKit.HeavyItalic, UiKit.Fit(val, UiKit.HeavyItalic, 12f, mid.width - S(10), 8.5f), UiKit.Fg, TextAnchor.MiddleCenter);
        // position ticks under the value (up to 12 choices), the chosen one red
        if (n <= 12)
        {
            float d = S(5), dg = S(3), tw = n * d + (n - 1) * dg, dx = mid.center.x - tw / 2, dy = r.yMax - S(11);
            for (int k = 0; k < n; k++) UiKit.Slant(new Rect(dx + k * (d + dg), dy, d, Mathf.Max(2f, Mathf.Round(S(2.5f)))), k == sel ? UiKit.Team : UiKit.PaperTrack);
        }
    }
}
