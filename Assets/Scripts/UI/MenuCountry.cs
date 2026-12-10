// MenuCountry.cs — the country picker (Adi, Dec 9): one field showing the flag and the name; a tap opens a full-page search with
// a dropdown list of countries with flags (type to filter, drag to scroll, tap to choose). Used by the first-launch page and the
// Driver page. The match list is rebuilt only when the search text changes; nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    bool countryOpen; string countrySearch = "", countryLast = null; float countryScroll, downY, downScroll; bool countryDrag, countryMoved, countryFocus;
    int[] countryMatch; int countryMatches;

    void CountryField(Rect r)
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
        UiKit.Glyph(new Rect(r.xMax - sk - U(26), r.center.y - U(9), U(18), U(18)), UiKit.GlyphIndex("down"), UiKit.InkSub);
        if (hit) { countryOpen = true; countrySearch = ""; countryLast = null; countryScroll = 0f; countryFocus = true; }
    }

    void DrawCountryOverlay()
    {
        float sw = Screen.width;
        UiKit.PaperPage();
        UiKit.Busy(0.1f);
        var f = UiKit.PaperFrame(20f);
        var cs = MenuProfile.Countries;
        if (countryMatch == null || countryMatch.Length < cs.Length) countryMatch = new int[cs.Length];
        if (countrySearch != countryLast)
        {
            countryLast = countrySearch; countryMatches = 0; countryScroll = 0f;
            string q = countrySearch.Trim();
            for (int pass = 0; pass < 2; pass++)   // names starting with the text first, then names containing it
                for (int i = 1; i < cs.Length; i++)
                {
                    if (q.Length == 0) { if (pass == 0) countryMatch[countryMatches++] = i; continue; }
                    bool starts = cs[i].StartsWith(q, System.StringComparison.OrdinalIgnoreCase);
                    if (pass == 0 ? starts : (!starts && cs[i].IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0)) countryMatch[countryMatches++] = i;
                }
        }
        float w = Mathf.Min(f.w * 0.7f, U(420)), x = sw * 0.5f - w * 0.5f, y = f.safe.y + U(12);
        // the search field (focused at once so the keyboard opens)
        EnsureNameStyle();
        var fr = new Rect(x, y, w - U(48), U(40));
        UiKit.SlantFrame(fr, UiKit.Red, UiKit.Paper, Mathf.Max(2f, Mathf.Round(U(1.4f))));
        var tr = new Rect(fr.x + UiKit.SlantW(fr.height) + U(8), fr.y, fr.width - 2f * UiKit.SlantW(fr.height) - U(12), fr.height);
        GUI.SetNextControlName("country");
        countrySearch = GUI.TextField(tr, countrySearch, 20, nameStyle);
        if (countryFocus && Event.current.type == EventType.Repaint) { GUI.FocusControl("country"); countryFocus = false; }
        if (countrySearch.Length == 0 && GUI.GetNameOfFocusedControl() != "country") UiKit.Text(tr, "Search country", UiKit.Body, 12f, UiKit.InkMuted);
        // close without choosing
        var xr = new Rect(fr.xMax + U(8), y, U(40), U(40));
        if (UiKit.Press(xr, true, out float pc)) { countryOpen = false; GUIUtility.keyboardControl = 0; }
        UiKit.Glyph(new Rect(xr.x + U(10), xr.y + U(10), U(20), U(20)), UiKit.GlyphIndex("cross"), Color.Lerp(UiKit.InkSub, UiKit.Fg, pc));

        // the list: rows 34 units, clipped, dragged to scroll, tapped to choose
        float rowH = U(34), top = y + U(48), lh = f.bottom - U(8) - top;
        var lr = new Rect(x, top, w, lh);
        float maxScroll = Mathf.Max(0f, countryMatches * rowH - lh);
        var e = Event.current;
        int pick = -1;
        if (e.type == EventType.ScrollWheel && lr.Contains(e.mousePosition)) { countryScroll = Mathf.Clamp(countryScroll + e.delta.y * U(18), 0f, maxScroll); e.Use(); }
        else if (e.type == EventType.MouseDown && lr.Contains(e.mousePosition)) { countryDrag = true; countryMoved = false; downY = e.mousePosition.y; downScroll = countryScroll; }
        else if (e.type == EventType.MouseDrag && countryDrag)
        {
            float d = e.mousePosition.y - downY;
            if (Mathf.Abs(d) > U(6)) countryMoved = true;
            countryScroll = Mathf.Clamp(downScroll - d, 0f, maxScroll); e.Use();
        }
        else if (e.type == EventType.MouseUp && countryDrag)
        {
            countryDrag = false;
            if (!countryMoved && lr.Contains(e.mousePosition)) { int k = Mathf.FloorToInt((e.mousePosition.y - top + countryScroll) / rowH); if (k >= 0 && k < countryMatches) pick = countryMatch[k]; }
            e.Use();
        }
        if (e.type == EventType.Repaint)
        {
            GUI.BeginGroup(lr);
            int k0 = Mathf.Max(0, Mathf.FloorToInt(countryScroll / rowH)), k1 = Mathf.Min(countryMatches, k0 + Mathf.CeilToInt(lh / rowH) + 2);
            for (int k = k0; k < k1; k++)
            {
                int ci = countryMatch[k]; float ry = k * rowH - countryScroll;
                if (ci == MenuProfile.Country) UiKit.Rect(new Rect(0, ry + U(1), w, rowH - U(2)), UiKit.Chosen);
                UiKit.Flag(new Rect(U(10), ry + (rowH - U(18)) * 0.5f, U(24), U(18)), ci);
                UiKit.Text(new Rect(U(46), ry, w - U(56), rowH), cs[ci], UiKit.Medium, 13f, UiKit.Fg);
                UiKit.Rect(new Rect(0, ry + rowH - 1f, w, 1f), UiKit.PaperTrack);
            }
            if (countryMatches == 0) UiKit.Text(new Rect(0, 0, w, rowH), "No match", UiKit.Body, 12f, UiKit.InkMuted);
            GUI.EndGroup();
        }
        if (pick > 0) { MenuProfile.SetCountry(pick); PushCountry(); countryOpen = false; GUIUtility.keyboardControl = 0; }
    }
}
