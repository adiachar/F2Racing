// MpUi.cs — small drawing pieces shared by the multiplayer screens (UiKit's soft dark look): the page frame, a slanted
// text field, a ping meter, a country tag, a ready dot, an initials avatar and the room chat panel. Menu-time only;
// strings shown every frame are made when their data changes, not while drawing.
using F2Online;
using UnityEngine;

static class MpUi
{
    internal static float U(float v) { return UiKit.U(v); }

    // the page: the paper, the masthead with a caption on the right
    internal static UiKit.Frame Page(string caption)
    {
        var f = UiKit.PaperFrame();
        UiKit.PaperPage();
        UiKit.Masthead(f, UiKit.NavNone, false, caption);
        return f;
    }

    // "‹ BACK" in the action row (and the phone's back key)
    internal static bool BackLink(UiKit.Frame f, string sub = null)
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); return true; }
        return UiKit.Link(new Rect(f.x0, f.actY - U(22), U(120), U(44)), "‹  Back", sub);
    }

    // a slanted text field (the on-screen keyboard opens on a phone): the only one on its screen, so "focused" is any
    // keyboard focus. Returns the text.
    static GUIStyle field; static int fieldH = -1; static float fieldSize;
    internal static string Field(Rect r, string text, int max, string placeholder, float size)
    {
        if (field == null || fieldH != Screen.height || fieldSize != size)
        {
            fieldH = Screen.height; fieldSize = size;
            field = new GUIStyle(GUI.skin.textField)
            {
                font = UiKit.HeavyItalic, fontSize = Mathf.Max(8, Mathf.RoundToInt(U(size))), alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0),
                clipping = TextClipping.Clip, wordWrap = false,
            };
            field.normal.background = field.hover.background = field.focused.background = field.active.background = null;
            field.onNormal.background = field.onHover.background = field.onFocused.background = field.onActive.background = null;
            field.normal.textColor = field.hover.textColor = field.focused.textColor = field.active.textColor = UiKit.Fg;
            GUI.skin.settings.cursorColor = UiKit.Red;
            GUI.skin.settings.selectionColor = UiKit.A(UiKit.Red, 0.25f);
        }
        bool focused = GUIUtility.keyboardControl != 0;
        if (focused) UiKit.SlantFrame(r, UiKit.Team, UiKit.Paper, Mathf.Max(2f, Mathf.Round(U(1.4f))));
        else UiKit.Slant(r, UiKit.Chip);
        float sk = UiKit.SlantW(r.height);
        var fr = new Rect(r.x + sk + U(8), r.y, r.width - 2f * sk - U(14), r.height);
        // IMGUI gives the n-th text field of a frame the same control ID on every page, and a phone's keyboard keeps
        // writing to that ID after it closes: the country search ("ind") was the first field too, so it came back as
        // the racing name (Adi, Dec 13). A zero-size field takes the first ID here, so this one is never the
        // search's twin.
        GUI.TextField(new Rect(0f, 0f, 0f, 0f), "", 1, field);
        string s = GUI.TextField(fr, text ?? "", max, field);
        if (!focused && s.Length == 0) UiKit.Text(fr, placeholder, UiKit.HeavyItalic, size, UiKit.InkMuted);
        return s;
    }

    // four rising bars, green when good; ms < 0 = not measured
    internal static void Ping(Rect r, int ms)
    {
        int n = ms < 0 ? 0 : ms < 60 ? 4 : ms < 100 ? 3 : ms < 160 ? 2 : 1;
        float bw = Mathf.Max(2f, Mathf.Round(U(2.2f))), gap = Mathf.Max(1f, Mathf.Round(U(1.4f)));
        for (int i = 0; i < 4; i++)
        {
            float h = r.height * (0.35f + 0.65f * i / 3f);
            UiKit.Rect(new Rect(r.x + i * (bw + gap), r.yMax - h, bw, h), i < n ? (n == 1 ? UiKit.BadInk : UiKit.GoodInk) : UiKit.PaperTrack);
        }
    }

    // the country as a small grey tag ("IN")
    internal static float Cc(Rect r, string cc)
    {
        if (string.IsNullOrEmpty(cc)) return 0f;
        float w = U(17);
        UiKit.Rect(new Rect(r.x, r.center.y - U(6), w, U(12)), UiKit.Chosen, 2f);
        UiKit.Text(new Rect(r.x, r.center.y - U(6), w, U(12)), cc, UiKit.Heavy, 6.8f, UiKit.InkSoft, TextAnchor.MiddleCenter);
        return w + U(5);
    }

    internal static void ReadyDot(Vector2 c, bool ready)
    {
        float s = U(11);
        var r = new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s);
        if (ready)
        {
            UiKit.Rect(r, UiKit.GoodInk, 999f);
            UiKit.Icon(UiKit.Scale(r, 0.7f), UiKit.IconCheck, UiKit.Paper);
        }
        else UiKit.Outline(r, UiKit.RuleStrong, 999f, Mathf.Max(1.5f, U(1.3f)));
    }

    internal static void Avatar(Rect r, string initials, bool online)
    {
        UiKit.Rect(r, UiKit.Chosen, 999f);
        UiKit.Text(r, initials, UiKit.HeavyItalic, r.height / UiKit.K * 0.4f, UiKit.Fg, TextAnchor.MiddleCenter);
        if (online)
        {
            float d = r.height * 0.32f;
            UiKit.Rect(new Rect(r.xMax - d * 0.9f, r.yMax - d * 0.9f, d, d), UiKit.GoodInk, 999f);
        }
    }

    // ---------------------------------------------------------------- the room chat
    static string chatTyped = "";
    static string chatNote = "";
    static float chatNoteT;

    // the chat panel: lines from the bottom up, the quick lines, the field and SEND
    internal static void Chat(Rect r, MpLobby l, IMpRooms rooms, string head, string countText)
    {
        UiKit.Rect(r, UiKit.Chip);
        float pad = U(12), x0 = r.x + pad, w = r.width - 2f * pad;
        UiKit.Kicker(new Rect(x0, r.y + U(6), w, U(16)), head, UiKit.InkMuted, 9f);
        UiKit.Text(new Rect(x0, r.y + U(6), w, U(16)), countText, UiKit.Heavy, 7.6f, UiKit.InkMuted, TextAnchor.MiddleRight);
        // the field row
        float fh = U(30), fy = r.yMax - pad - fh, sendW = U(62);
        string typed = Field(new Rect(x0, fy, w - sendW - U(6), fh), chatTyped, MpRooms.ChatMax, "Say something...", 10f);
        if (typed != chatTyped) chatTyped = typed;
        var e = Event.current;
        bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUIUtility.keyboardControl != 0;
        if (UiKit.SlantButton(new Rect(x0 + w - sendW, fy, sendW, fh), "Send", UiKit.Team, false, 10.5f, chatTyped.Trim().Length > 0) || (enter && chatTyped.Trim().Length > 0))
        {
            if (enter) e.Use();
            rooms.SayChat(chatTyped, why => { if (why.Length == 0) chatTyped = ""; else { chatNote = MpRooms.Say(why); chatNoteT = Time.unscaledTime; } });
        }
        // the quick lines
        float qy = fy - U(8) - U(22), qx = x0;
        for (int i = 0; i < MpRooms.QuickLines.Length; i++)
        {
            string q = MpRooms.QuickLines[i];
            float qw = UiKit.Width(q, UiKit.Heavy, 8.6f) + U(16);
            if (qx + qw > x0 + w) break;
            var qr = new Rect(qx, qy, qw, U(22));
            bool hit = UiKit.Press(qr, true, out float p);
            UiKit.Rect(qr, Color.Lerp(UiKit.Chosen, UiKit.ChosenHi, p), 999f);
            UiKit.Text(qr, q, UiKit.Heavy, 8.6f, UiKit.Fg, TextAnchor.MiddleCenter);
            if (hit) rooms.SayChat(q, why => { if (why.Length > 0) { chatNote = MpRooms.Say(why); chatNoteT = Time.unscaledTime; } });
            qx += qw + U(6);
        }
        float bottom = qy - U(8);
        if (chatNote.Length > 0 && Time.unscaledTime - chatNoteT < 2.5f)
        {
            UiKit.Text(new Rect(x0, bottom - U(14), w, U(14)), chatNote, UiKit.Semi, 8.5f, UiKit.BadInk);
            bottom -= U(16);
        }
        // the lines, newest at the bottom
        float y = bottom, top = r.y + U(26);
        if (l == null) return;
        GUI.BeginClip(new Rect(r.x, top, r.width, bottom - top));
        y = bottom - top;
        for (int i = l.Chat.Count - 1; i >= 0 && y > 0f; i--)
        {
            var c = l.Chat[i];
            if (!c.System && rooms.Muted(c.PlayerId)) continue;
            if (c.System)
            {
                float hs = U(13);
                y -= hs;
                UiKit.Text(new Rect(pad, y, w, hs), c.Text, UiKit.Regular, 8.4f, UiKit.InkMuted);
                y -= U(5);
                continue;
            }
            float nw = UiKit.Width(c.Name, UiKit.Heavy, 9.6f) + U(6);
            float th = UiKit.Height(c.Text, UiKit.Body, 9.6f, w - nw);
            float lh = Mathf.Max(U(14), th);
            y -= lh;
            UiKit.Text(new Rect(pad, y, nw, U(14)), c.Name, UiKit.Heavy, 9.6f, c.Me ? UiKit.RedOnInk : UiKit.Fg, TextAnchor.UpperLeft);
            UiKit.Text(new Rect(pad + nw, y, w - nw, lh), c.Text, UiKit.Body, 9.6f, UiKit.InkSoft, TextAnchor.UpperLeft, true);
            y -= U(6);
        }
        GUI.EndClip();
    }
}
