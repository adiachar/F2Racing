// MenuCountry.cs — the country picker (Adi, Dec 9): one field showing the flag and the name; a tap opens a full-page search with
// a dropdown list of countries with flags (type to filter, drag to scroll, tap to choose). Used by the racing-name page
// (MpUiSignIn, Adi Dec 11: the country is asked there, under the name), the Driver page and the no-server Welcome page.
// A static class so any page can show it: Field(rect) where the field goes, and while Open the page draws Draw() instead
// of itself. The match list is rebuilt only when the search text changes; nothing is allocated per frame.
using UnityEngine;

public static class CountryPicker
{
    public static bool Open;
    static string search = "", last = null; static float scroll, downY, downScroll; static bool drag, moved, focus;
    static int[] match; static int matches;
    static GUIStyle style; static int styleH = -1;
    static readonly int glyphDown = UiKit.GlyphIndex("down"), glyphCross = UiKit.GlyphIndex("cross");
    static float U(float v) => UiKit.U(v);

    static void EnsureStyle()
    {
        if (style != null && styleH == Screen.height) return;
        styleH = Screen.height;
        style = new GUIStyle(GUI.skin.textField)
        {
            font = UiKit.HeavyItalic, fontSize = Mathf.Max(8, Mathf.RoundToInt(U(15))), alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0),
            clipping = TextClipping.Clip, wordWrap = false,
        };
        style.normal.background = null; style.hover.background = null; style.focused.background = null; style.active.background = null;
        style.onNormal.background = null; style.onHover.background = null; style.onFocused.background = null; style.onActive.background = null;
        style.normal.textColor = style.hover.textColor = style.focused.textColor = style.active.textColor = UiKit.Fg;
    }

    public static void Field(Rect r)
    {
        bool hit = UiKit.Press(r, true, out float p);
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, p));
        float sk = UiKit.SlantW(r.height), x = r.x + sk + U(8);
        int c = MenuProfile.Country;
        if (c > 0)
        {
            UiKit.Flag(new Rect(x, r.center.y - U(9), U(24), U(18)), c);
            UiKit.Text(new Rect(x + U(34), r.y, r.width - sk * 2f - U(70), r.height), MenuProfile.Countries[c], UiKit.HeavyItalic, 15f, UiKit.Fg);
        }
        else UiKit.Text(new Rect(x, r.y, r.width - sk * 2f - U(30), r.height), "Choose country", UiKit.Body, 12f, UiKit.InkMuted);
        UiKit.Glyph(new Rect(r.xMax - sk - U(26), r.center.y - U(9), U(18), U(18)), glyphDown, UiKit.InkSub);
        if (hit) { Open = true; search = ""; last = null; scroll = 0f; focus = true; }
    }

    // closes the list without a choice (the page under it is drawn again)
    public static void Close() { if (Open) { Open = false; GUIUtility.keyboardControl = 0; } }

    public static void Draw()
    {
        // the phone's back key closes the list, not the page under it
        var ek = Event.current;
        if (ek.type == EventType.KeyDown && ek.keyCode == KeyCode.Escape) { ek.Use(); Close(); return; }
        float sw = Screen.width;
        UiKit.PaperPage();
        UiKit.Busy(0.1f);
        var f = UiKit.PaperFrame(20f);
        var cs = MenuProfile.Countries;
        if (match == null || match.Length < cs.Length) match = new int[cs.Length];
        if (search != last)
        {
            last = search; matches = 0; scroll = 0f;
            string q = search.Trim();
            for (int pass = 0; pass < 2; pass++)   // names starting with the text first, then names containing it
                for (int i = 1; i < cs.Length; i++)
                {
                    if (q.Length == 0) { if (pass == 0) match[matches++] = i; continue; }
                    bool starts = cs[i].StartsWith(q, System.StringComparison.OrdinalIgnoreCase);
                    if (pass == 0 ? starts : (!starts && cs[i].IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0)) match[matches++] = i;
                }
        }
        float w = Mathf.Min(f.w * 0.7f, U(420)), x = sw * 0.5f - w * 0.5f, y = f.safe.y + U(12);
        // the search field (focused at once so the keyboard opens)
        EnsureStyle();
        var fr = new Rect(x, y, w - U(48), U(40));
        UiKit.SlantFrame(fr, UiKit.Red, UiKit.Paper, Mathf.Max(2f, Mathf.Round(U(1.4f))));
        var tr = new Rect(fr.x + UiKit.SlantW(fr.height) + U(8), fr.y, fr.width - 2f * UiKit.SlantW(fr.height) - U(12), fr.height);
        GUI.SetNextControlName("country");
        search = GUI.TextField(tr, search, 20, style);
        if (focus && Event.current.type == EventType.Repaint) { GUI.FocusControl("country"); focus = false; }
        if (search.Length == 0 && GUI.GetNameOfFocusedControl() != "country") UiKit.Text(tr, "Search country", UiKit.Body, 12f, UiKit.InkMuted);
        // close without choosing
        var xr = new Rect(fr.xMax + U(8), y, U(40), U(40));
        if (UiKit.Press(xr, true, out float pc)) { Open = false; GUIUtility.keyboardControl = 0; }
        UiKit.Glyph(new Rect(xr.x + U(10), xr.y + U(10), U(20), U(20)), glyphCross, Color.Lerp(UiKit.InkSub, UiKit.Fg, pc));

        // the list: rows 34 units, clipped, dragged to scroll, tapped to choose
        float rowH = U(34), top = y + U(48), lh = f.bottom - U(8) - top;
        var lr = new Rect(x, top, w, lh);
        float maxScroll = Mathf.Max(0f, matches * rowH - lh);
        var e = Event.current;
        int pick = -1;
        if (e.type == EventType.ScrollWheel && lr.Contains(e.mousePosition)) { scroll = Mathf.Clamp(scroll + e.delta.y * U(18), 0f, maxScroll); e.Use(); }
        else if (e.type == EventType.MouseDown && lr.Contains(e.mousePosition)) { drag = true; moved = false; downY = e.mousePosition.y; downScroll = scroll; }
        else if (e.type == EventType.MouseDrag && drag)
        {
            float d = e.mousePosition.y - downY;
            if (Mathf.Abs(d) > U(6)) moved = true;
            scroll = Mathf.Clamp(downScroll - d, 0f, maxScroll); e.Use();
        }
        else if (e.type == EventType.MouseUp && drag)
        {
            drag = false;
            if (!moved && lr.Contains(e.mousePosition)) { int k = Mathf.FloorToInt((e.mousePosition.y - top + scroll) / rowH); if (k >= 0 && k < matches) pick = match[k]; }
            e.Use();
        }
        if (e.type == EventType.Repaint)
        {
            GUI.BeginGroup(lr);
            int k0 = Mathf.Max(0, Mathf.FloorToInt(scroll / rowH)), k1 = Mathf.Min(matches, k0 + Mathf.CeilToInt(lh / rowH) + 2);
            for (int k = k0; k < k1; k++)
            {
                int ci = match[k]; float ry = k * rowH - scroll;
                if (ci == MenuProfile.Country) UiKit.Rect(new Rect(0, ry + U(1), w, rowH - U(2)), UiKit.Chosen);
                UiKit.Flag(new Rect(U(10), ry + (rowH - U(18)) * 0.5f, U(24), U(18)), ci);
                UiKit.Text(new Rect(U(46), ry, w - U(56), rowH), cs[ci], UiKit.Medium, 13f, UiKit.Fg);
                UiKit.Rect(new Rect(0, ry + rowH - 1f, w, 1f), UiKit.PaperTrack);
            }
            if (matches == 0) UiKit.Text(new Rect(0, 0, w, rowH), "No match", UiKit.Body, 12f, UiKit.InkMuted);
            GUI.EndGroup();
        }
        if (pick > 0) { MenuProfile.SetCountry(pick); Open = false; GUIUtility.keyboardControl = 0; MpMenu.CountryChanged(); }   // (also to the racer's account)
    }
}

// the menus' own pages keep their names for it
public sealed partial class MenuUI
{
    bool countryOpen => CountryPicker.Open;
    void CountryField(Rect r) { CountryPicker.Field(r); }
    void DrawCountryOverlay() { CountryPicker.Draw(); }
}
