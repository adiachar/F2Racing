// EarthHome.cs — the Home page in the "Earth" look (Adi, Dec 24-25: design 1 of the premium menus, "everything belongs
// to the same family", animations "slower and felt"). The page: the Earth on the right (turning slowly; a drag turns
// it), the next thing to do as big type on the left, a solid dock with the other ways in, and ONE coloured block.
//  * The Earth is one quad with Ui/Earth.shader (the sphere is worked out per pixel): no mesh, no camera, no layer, one
//    draw. Its two pictures (Resources/Ui/EarthDay, EarthFx: 2048 x 1024, compressed by the build) and its material are
//    loaded when the page first draws and given back in Release() (MenuUI.ReleaseStudio: before a session loads), so a
//    race carries none of it. On the Low quality level the clouds and city lights are left out (one texture read).
//  * MenuUI owns the navigation: Draw() only says what was tapped (Tap*). This class knows nothing about MenuUI.
//  * No allocation per frame: the strings come from the caller (built when they change), rects are structs.
using UnityEngine;

public sealed class EarthHome
{
    public const int TapNone = 0, TapMain = 1, TapNext = 2, TapPick = 3, TapPickView = 4, TapDock = 10;   // TapDock + i: dock cell i; TapPick: the chosen circuit (Picked); TapPickView: a new one came into view
    const float Pad = 1.16f;                         // the quad is this much bigger than the globe (room for the air glow)
    const float TurnSpeed = 1.6f, Tilt = 18f;        // degrees a second, the axis' lean towards the viewer
    static readonly Color Dock = new Color32(0x1B, 0x1D, 0x20, 0xFF);
    static readonly int R0 = Shader.PropertyToID("_R0"), R1 = Shader.PropertyToID("_R1"), R2 = Shader.PropertyToID("_R2"),
        Sun = Shader.PropertyToID("_Sun"), PadId = Shader.PropertyToID("_Pad"), Lod = Shader.PropertyToID("_Lod"), Px = Shader.PropertyToID("_Px"),
        AlphaId = Shader.PropertyToID("_Alpha"), Drift = Shader.PropertyToID("_Drift"), Rich = Shader.PropertyToID("_Rich"), Fx = Shader.PropertyToID("_Fx");

    Texture2D day, fx; Material mat; bool tried;
    float yaw = 55f, tilt = Tilt, lastT = -1f, t0 = -1f; bool drag;
    Matrix4x4 turn = Matrix4x4.identity;   // this frame's turn of the globe (the pins use it)

    // ---- Quick race on the Earth (Adi, Dec 25: "when I click on quick race, I want the map to be shown"): every circuit
    // is a point on the globe where it is in the world; the chosen one shows its outline. The caller fills the pins once.
    int pinN; float[] pinLon, pinLat; string[] pinName, pinInfo; bool[] pinLocked;
    bool pick; int sel; float pickT0 = -1f;
    bool aim; float aimLon, aimLat;   // the career's way in: the globe glides to this place (Dive)
    public bool Picking => pick;
    public int Picked => sel;
    public int PinCount => pinN;
    public void SetPins(int n) { pinN = n; pinLon = new float[n]; pinLat = new float[n]; pinName = new string[n]; pinInfo = new string[n]; pinLocked = new bool[n]; }
    public void SetPin(int i, string name, string info, float lon, float lat, bool locked) { pinName[i] = name; pinInfo[i] = info; pinLon[i] = lon; pinLat[i] = lat; pinLocked[i] = locked; }
    public void OpenPick(int i) { if (pinN <= 0) return; pick = true; sel = Mathf.Clamp(i, 0, pinN - 1); pickT0 = Time.unscaledTime; UiKit.Busy(1.5f); }
    public void ClosePick() { pick = false; t0 = Time.unscaledTime - 0.6f; }
    float PickIn(int n) => UiKit.EaseOut((Time.unscaledTime - pickT0 - 0.09f * n - 0.05f) / 0.95f);

    public bool Loaded => mat != null;

    // the textures and the material, back to the system (the page loads them again when it next draws)
    public void Release()
    {
        if (mat != null) Object.Destroy(mat);
        if (day != null) Resources.UnloadAsset(day);
        if (fx != null) Resources.UnloadAsset(fx);
        mat = null; day = null; fx = null; tried = false; t0 = -1f; lastT = -1f; drag = false; pick = false; aim = false;
    }

    bool Load(bool rich)
    {
        if (mat != null) return true;
        if (tried) return false;
        tried = true;
        var sh = Resources.Load<Shader>("Ui/Earth");
        day = Resources.Load<Texture2D>("Ui/EarthDay");
        if (sh == null || !sh.isSupported || day == null) return false;
        if (rich) fx = Resources.Load<Texture2D>("Ui/EarthFx");
        day.wrapModeU = TextureWrapMode.Repeat; day.wrapModeV = TextureWrapMode.Clamp;
        if (fx != null) { fx.wrapModeU = TextureWrapMode.Repeat; fx.wrapModeV = TextureWrapMode.Clamp; }
        mat = new Material(sh) { name = "MenuEarth", hideFlags = HideFlags.HideAndDontSave };
        mat.SetTexture(Fx, fx != null ? fx : day);
        mat.SetFloat(Rich, fx != null ? 1f : 0f);
        mat.SetFloat(PadId, Pad);
        mat.SetVector(Sun, new Vector3(-0.58f, 0.36f, 0.73f).normalized);
        return true;
    }

    // one part's entry (0..1), parts one after another: slow enough to be felt
    float In(int n) => UiKit.EaseOut((Time.unscaledTime - t0 - 0.09f * n - 0.05f) / 0.95f);

    // the Earth: centre and radius in pixels
    void Globe(Vector2 c, float radius, float alpha, bool rich, bool touch = true, float clipTop = 0f)
    {
        var ev = Event.current;
        float now = Time.unscaledTime;
        var hit = new Rect(c.x - radius, c.y - radius, radius * 2f, radius * 2f);
        if (!touch) drag = false;
        else if (ev.type == EventType.MouseDown && ev.button == 0 && GUIUtility.hotControl == 0 && (ev.mousePosition - c).sqrMagnitude < radius * radius) drag = true;
        else if (ev.rawType == EventType.MouseUp) drag = false;
        else if (ev.type == EventType.MouseDrag && drag) { yaw -= ev.delta.x * 90f / Mathf.Max(1f, radius); UiKit.Busy(0.3f); }
        if (ev.type != EventType.Repaint) return;
        float dt = lastT >= 0f ? Mathf.Min(0.1f, now - lastT) : 0f;
        lastT = now;
        if (!drag)
        {
            if (!pick && !aim) { yaw += TurnSpeed * dt; tilt = Mathf.Lerp(tilt, Tilt, 1f - Mathf.Exp(-2.2f * dt)); }
            else
            {
                // glide to the chosen circuit: slow enough to be felt
                float lon = aim ? aimLon : pinLon[sel], lat = aim ? aimLat : pinLat[sel];
                float k = 1f - Mathf.Exp(-2.6f * dt), goalTilt = Mathf.Clamp(lat * 0.8f, -40f, 50f);
                float d = Mathf.DeltaAngle(yaw, lon);
                yaw += d * k; tilt = Mathf.Lerp(tilt, goalTilt, k);
                if (Mathf.Abs(d) > 0.2f || Mathf.Abs(tilt - goalTilt) > 0.2f) UiKit.Busy(0.2f);
            }
        }
        if (yaw > 360f) yaw -= 360f; else if (yaw < 0f) yaw += 360f;
        if (!Load(rich)) return;
        var rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-tilt, 0f, 0f);
        var m = Matrix4x4.Rotate(rot); turn = m;
        mat.SetVector(R0, m.GetRow(0)); mat.SetVector(R1, m.GetRow(1)); mat.SetVector(R2, m.GetRow(2));
        mat.SetFloat(Lod, Mathf.Max(0f, Mathf.Log(day.width / (Mathf.PI * Mathf.Max(8f, radius)), 2f)));
        mat.SetFloat(Px, radius);
        mat.SetFloat(AlphaId, alpha * GUI.color.a);
        mat.SetFloat(Drift, now * 0.0012f);
        // only the part of the quad that is on the screen (and under clipTop) is drawn: a big globe costs what is seen of it
        float q = radius * Pad, inv = 0.5f / q;
        float xa = Mathf.Max(c.x - q, 0f), xb = Mathf.Min(c.x + q, Screen.width), ya = Mathf.Max(c.y - q, clipTop), yb = Mathf.Min(c.y + q, Screen.height);
        if (xb <= xa || yb <= ya) return;
        Graphics.DrawTexture(new Rect(xa, ya, xb - xa, yb - ya), day, new Rect((xa - c.x + q) * inv, (c.y + q - yb) * inv, (xb - xa) * inv, (yb - ya) * inv), 0, 0, 0, 0, mat);
    }

    // a dock cell: the icon in a tinted square, the title in italic capitals, a quiet line under it; a line in the team
    // colour grows under it while it is held. True when tapped.
    public static bool Cell(Rect r, int icon, string title, string sub, bool first, float titleSize = 0f, float subSize = 0f)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type != EventType.Repaint) return hit;
        if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * p));
        float b = Mathf.Min(UiKit.U(34), r.width * 0.24f);   // (five cells on a narrow screen: a smaller square)
        var box = new Rect(r.x + Mathf.Min(UiKit.U(10), r.width * 0.07f), r.center.y - b * 0.5f, b, b);
        UiKit.Rect(box, Color.Lerp(UiKit.A(UiKit.Team, 0.16f), UiKit.Team, p));
        UiKit.Icon(UiKit.Scale(box, 0.56f), icon, Color.Lerp(UiKit.Team, UiKit.OnColor(UiKit.Team), p));
        float tx = box.xMax + UiKit.U(9), tw = r.xMax - UiKit.U(6) - tx;
        string cap = UiKit.Upper(title);
        UiKit.Text(new Rect(tx, r.center.y - UiKit.U(15), tw, UiKit.U(16)), cap, UiKit.HeavyItalic, titleSize > 0f ? titleSize : UiKit.Fit(cap, UiKit.HeavyItalic, 12.5f, tw, 7.5f), UiKit.Fg);
        UiKit.Text(new Rect(tx, r.center.y + UiKit.U(1), tw, UiKit.U(13)), sub, UiKit.Body, subSize > 0f ? subSize : UiKit.Fit(sub, UiKit.Body, 9.4f, tw, 6.5f), UiKit.InkSub);
        if (p > 0.01f) UiKit.Rect(new Rect(r.x, r.yMax - UiKit.U(2.5f), r.width * p, UiKit.U(2.5f)), UiKit.Team);
        return hit;
    }

    // a circuit's point on the globe in pixels; false when it is on the far side
    bool PinAt(int i, Vector2 c, float radius, out Vector2 at)
    {
        float lo = pinLon[i] * Mathf.Deg2Rad, la = pinLat[i] * Mathf.Deg2Rad, cl = Mathf.Cos(la);
        var e = new Vector3(cl * Mathf.Sin(lo), Mathf.Sin(la), cl * Mathf.Cos(lo));
        var n = turn.transpose.MultiplyVector(e);
        at = new Vector2(c.x + n.x * radius, c.y - n.y * radius);
        return n.z > 0.14f;
    }

    // ---- the career's way in (Adi, Dec 23-26: "moving into the earth", "the fall must feel real"): the Earth turns to the
    // chapter's circuit (DiveTurn seconds), then the view falls to it, faster and faster with a shake, into cloud
    // (DiveFall seconds). t: seconds since it began. Returns the cloud's cover, 0..1 (at 1 nothing of the Earth is left
    // to see and nothing is drawn: the caller draws the cloud and what comes after).
    public const float DiveTurn = 1.6f, DiveFall = 1.8f;
    public float Dive(UiKit.Frame f, float t, float lon, float lat, bool rich)
    {
        float k = Mathf.Clamp01((t - DiveTurn) / DiveFall), cloud = Mathf.Clamp01((k - 0.70f) / 0.30f);
        if (cloud >= 1f) { aim = false; return 1f; }
        aim = true; aimLon = lon; aimLat = lat;
        UiKit.Busy(0.1f);
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, w = f.x1 - f.x0 - 28f * U1, top = f.safe.y, h = f.safe.height;
        float r0 = Mathf.Min(h * 0.36f, w * 0.22f), radius = r0 * Mathf.Pow(56f, k * k);
        // where the place is on the globe now (last frame's turn), so the fall keeps it in the middle of the screen
        float lo = lon * Mathf.Deg2Rad, la = lat * Mathf.Deg2Rad, cl = Mathf.Cos(la);
        var n = turn.transpose.MultiplyVector(new Vector3(cl * Mathf.Sin(lo), Mathf.Sin(la), cl * Mathf.Cos(lo)));
        var c0 = new Vector2(x0 + w * 0.70f, top + h * 0.525f);
        var c1 = new Vector2(Screen.width * 0.5f - n.x * radius, Screen.height * 0.5f + n.y * radius);
        var c = Vector2.Lerp(c0, c1, UiKit.EaseInOut(k * 2.2f));
        float amp = 7f * U1 * k * k;
        c.x += Mathf.Sin(t * 61f) * amp; c.y += Mathf.Cos(t * 47f) * amp;
        Globe(c, radius, 1f, rich, false);
        if (Event.current.type == EventType.Repaint && n.z > 0.14f && k < 0.5f)
        {   // the place: a point in the team colour, gone as the fall begins
            var at = new Vector2(c.x + n.x * radius, c.y - n.y * radius);
            float a = UiKit.EaseOut((t - 0.5f) / 0.8f) * (1f - k * 2f);
            UiKit.Dot(at, 5.2f, UiKit.A(Color.black, 0.45f * a)); UiKit.Dot(at, 4.2f, UiKit.A(UiKit.Team, a)); UiKit.Dot(at, 1.9f, UiKit.A(Color.white, a));
        }
        return cloud;
    }
    public void EndDive() { aim = false; }

    // ---- the Earth behind another page of the family (Challenges): a quiet horizon along the bottom. Coming from Home
    // it glides there from Home's place, slowly; from any other page it fades in where it rests. since: seconds the
    // page has been open. Only the band that is seen is drawn (Globe's clip).
    float backT = -9f; bool backCold;
    public void Backdrop(UiKit.Frame f, float since, bool rich)
    {
        float now = Time.unscaledTime;
        if (Event.current.type == EventType.Repaint)
        {
            if (now - backT > 0.3f) backCold = lastT < 0f || now - lastT > 0.3f;   // this visit's first frame: was the Earth on screen just now?
            backT = now;
        }
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, w = f.x1 - f.x0 - 28f * U1, top = f.safe.y, h = f.safe.height;
        float k = backCold ? 1f : UiKit.EaseInOut(since / 1.5f), a = backCold ? UiKit.EaseOut(since / 0.9f) : 1f;
        float r0 = Mathf.Min(h * 0.36f, w * 0.22f), r1 = h * 1.7f;
        var c = Vector2.Lerp(new Vector2(x0 + w * 0.70f, top + h * 0.525f), new Vector2(x0 + w * 0.42f, top + h * 0.67f + r1), k);
        float r = Mathf.Lerp(r0, r1, k);
        if (since < 1.6f) UiKit.Busy(0.1f);
        Globe(c, r, a * Mathf.Lerp(1f, 0.62f, k), rich, false, k >= 1f ? c.y - r * 1.12f : 0f);
    }

    // the same backdrop for a page drawn outside MenuUI (Multiplayer's hub, Settings): the menu's own Earth, and NOTHING
    // when it is not loaded (Settings also opens in a race: it must never load the Earth's pictures there)
    static EarthHome menus;
    public EarthHome() { menus = this; }
    public static void Behind(UiKit.Frame f, float since)
    {
        if (menus != null && menus.mat != null) menus.Backdrop(f, since, menus.fx != null);
    }

    // the one coloured block of a page (RACE, SELECT, RACE NOW): the team colour, italic capitals. True when tapped.
    public static bool Block(Rect r, string label)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(UiKit.Scale(r, 1f - 0.03f * p), Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), p));
            UiKit.Text(r, label, UiKit.HeavyItalic, UiKit.Fit(label, UiKit.HeavyItalic, 18f, r.width - UiKit.U(20), 11f), UiKit.OnColor(UiKit.Team), TextAnchor.MiddleCenter);
        }
        return hit;
    }

    // a plate of the dock's surface (cards, bars): the fill and the light hairline along its top
    // (hair = false: a small plate among several, one draw each)
    public static void Plate(Rect r, bool hair = true)
    {
        if (Event.current.type != EventType.Repaint) return;
        UiKit.Rect(r, Dock);
        if (hair) UiKit.Rect(new Rect(r.x, r.y, r.width, UiKit.HairPx), UiKit.A(Color.white, 0.12f));
    }

    // a square button with an icon (back, previous, next): the dock's surface. True when tapped.
    public static bool Square(Rect r, int icon, bool hair = true)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(r, Color.Lerp(Dock, UiKit.ChipHi, p));
            if (hair) UiKit.Rect(new Rect(r.x, r.y, r.width, UiKit.HairPx), UiKit.A(Color.white, 0.12f));
            UiKit.Icon(UiKit.Scale(r, 0.42f), icon, UiKit.Fg);
        }
        return hit;
    }

    // Quick race: the circuits on the Earth. thumb: the chosen circuit's outline (null until it is made).
    int DrawPick(UiKit.Frame f, Texture2D thumb, bool rich)
    {
        int tap = TapNone;
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, x1 = f.x1 - 14f * U1, w = x1 - x0, top = f.safe.y, h = f.safe.height;
        float radius = Mathf.Min(h * 0.36f, w * 0.22f);
        var c = new Vector2(x0 + w * 0.70f, top + h * 0.525f);
        Globe(c, radius, 1f, rich);

        // ---- the circuits: the chosen one as its outline on a plate, the others as points (a tap chooses)
        for (int i = 0; i < pinN; i++)
        {
            if (i == sel || !PinAt(i, c, radius, out Vector2 at)) continue;
            var hr = new Rect(at.x - 13f * U1, at.y - 13f * U1, 26f * U1, 26f * U1);
            if (UiKit.Press(hr, true, out float pp)) { sel = i; pickT0 = Time.unscaledTime - 0.3f; tap = TapPickView; UiKit.Busy(1.5f); }
            if (Event.current.type == EventType.Repaint)
            {
                UiKit.Dot(at, 5.2f + pp, UiKit.A(Color.black, 0.45f));
                UiKit.Dot(at, 3.6f + pp, pinLocked[i] ? UiKit.InkSub : UiKit.Fg);
            }
        }
        if (PinAt(sel, c, radius, out Vector2 sa) && Event.current.type == EventType.Repaint)
        {
            float e = PickIn(1), ps = 46f * U1;
            var plate = new Rect(sa.x - ps * 0.5f, sa.y - ps - 9f * U1 - (1f - e) * 8f * U1, ps, ps);
            UiKit.PushAlpha(e);
            UiKit.Rect(new Rect(sa.x - UiKit.HairPx, plate.yMax, UiKit.HairPx * 2f, 9f * U1), UiKit.Team);
            UiKit.Shadow(plate, 0f, 8f, 0.5f, 4f);
            UiKit.Rect(plate, Dock);
            UiKit.Rect(new Rect(plate.x, plate.yMax - 2.5f * U1, plate.width, 2.5f * U1), UiKit.Team);
            if (thumb != null)
            {
                float a = thumb.width / (float)Mathf.Max(1, thumb.height), box = ps - 12f * U1;
                float tw = a >= 1f ? box : box * a, th = a >= 1f ? box / a : box;
                GUI.DrawTexture(new Rect(plate.center.x - tw * 0.5f, plate.center.y - 1f * U1 - th * 0.5f, tw, th), thumb, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(UiKit.Fg), 0f, 0f);
            }
            UiKit.PopAlpha();
            UiKit.Dot(sa, 4.4f, UiKit.Team); UiKit.Dot(sa, 2f, Color.white);
        }

        // ---- left: the chosen circuit
        float e1 = PickIn(0), lw = w * 0.46f;
        UiKit.PushAlpha(e1);
        var block = UiKit.Rise(new Rect(x0, top + 86f * U1, lw, 122f * U1), e1, 14f);
        UiKit.Text(new Rect(block.x, block.y, lw, 16f * U1), pinLocked[sel] ? "Quick race  ·  Locked" : "Quick race  ·  Choose a circuit", UiKit.Semi, 11.5f, UiKit.InkSub);
        string cap = pinName[sel];
        UiKit.Text(new Rect(block.x - 2f * U1, block.y + 20f * U1, lw + 4f * U1, 58f * U1), cap, UiKit.HeavyItalic, UiKit.Fit(cap, UiKit.HeavyItalic, 46f, lw, 24f), UiKit.Fg);
        UiKit.Text(new Rect(block.x, block.y + 82f * U1, lw, 40f * U1), pinInfo[sel], UiKit.Body, 10.5f, UiKit.InkSoft, TextAnchor.UpperLeft);
        UiKit.PopAlpha();

        // ---- bottom: back in its fixed place (bottom left), previous / next, and the one coloured block
        float bh = 52f * U1, by = f.bottom - 38f * U1 - bh, mw = Mathf.Min(170f * U1, w * 0.24f), sq = 44f * U1, sy = by + (bh - sq) * 0.5f;
        if (Square(new Rect(x0, sy, sq, sq), UiKit.IconBack)) { ClosePick(); return TapNone; }
        int step = 0;
        if (Square(new Rect(x1 - mw - 8f * U1 - sq, sy, sq, sq), UiKit.IconChevR)) step = 1;
        if (Square(new Rect(x1 - mw - 14f * U1 - sq * 2f, sy, sq, sq), UiKit.IconChevL)) step = -1;
        if (step != 0) { sel = (sel + step + pinN) % pinN; pickT0 = Time.unscaledTime - 0.3f; tap = TapPickView; UiKit.Busy(1.5f); }
        var mr = new Rect(x1 - mw, by, mw, bh);
        bool mHit = UiKit.Press(mr, true, out float mp);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(UiKit.Scale(mr, 1f - 0.03f * mp), Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), mp));
            UiKit.Text(mr, "SELECT", UiKit.HeavyItalic, 18f, UiKit.OnColor(UiKit.Team), TextAnchor.MiddleCenter);
        }
        if (mHit) tap = TapPick;
        return tap;
    }

    // the page under the masthead. kicker / title / info: the next thing to do; main: the coloured block's word;
    // dockIcon / dockTitle / dockSub: the dock's cells. Returns Tap*.
    public int Draw(UiKit.Frame f, string kicker, string title, string info, string main, int[] dockIcon, string[] dockTitle, string[] dockSub, bool rich, Texture2D thumb)
    {
        if (t0 < 0f) t0 = Time.unscaledTime;
        aim = false;
        if (pick) return DrawPick(f, thumb, rich);
        if (Time.unscaledTime - t0 < 2.2f) UiKit.Busy(0.1f);
        int tap = TapNone;
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, x1 = f.x1 - 14f * U1, w = x1 - x0, top = f.safe.y, h = f.safe.height;

        // ---- the Earth, right of the middle; it rises a little as the page opens
        float eg = In(0);
        float radius = Mathf.Min(h * 0.36f, w * 0.22f);   // (its top stays under the masthead's pill)
        Globe(new Vector2(x0 + w * 0.70f, top + h * 0.525f + (1f - eg) * 18f * U1), radius, eg, rich);

        // ---- left: the next thing to do
        float e1 = In(1), lw = w * 0.46f;
        UiKit.PushAlpha(e1);
        var block = UiKit.Rise(new Rect(x0, top + 86f * U1, lw, 122f * U1), e1, 14f);
        UiKit.Text(new Rect(block.x, block.y, lw, 16f * U1), kicker, UiKit.Semi, 11.5f, UiKit.InkSub);
        string cap = UiKit.Upper(title);
        UiKit.Text(new Rect(block.x - 2f * U1, block.y + 20f * U1, lw + 4f * U1, 58f * U1), cap, UiKit.HeavyItalic, UiKit.Fit(cap, UiKit.HeavyItalic, 46f, lw, 24f), UiKit.Fg);
        UiKit.Text(new Rect(block.x, block.y + 82f * U1, lw, 40f * U1), info, UiKit.Body, 10.5f, UiKit.InkSoft, TextAnchor.UpperLeft);
        if (UiKit.Press(block, true, out _)) tap = TapNext;
        UiKit.PopAlpha();

        // ---- bottom: the dock and the one coloured block
        float bh = 52f * U1, by = f.bottom - 38f * U1 - bh, mw = Mathf.Min(170f * U1, w * 0.24f);
        float e2 = In(2);
        UiKit.PushAlpha(e2);
        var dock = UiKit.Rise(new Rect(x0, by, w - mw - 8f * U1, bh), e2, 16f);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(dock, Dock);   // (no shadow, no dividers: five cells for the draws of four)
            UiKit.Rect(new Rect(dock.x, dock.y, dock.width, UiKit.HairPx), UiKit.A(Color.white, 0.12f));
        }
        int cells = dockIcon.Length; float cw = dock.width / cells;
        // one type size for every cell (the longest title sets it), so the row reads as one line
        float ctw = cw - UiKit.U(6) - (Mathf.Min(UiKit.U(10), cw * 0.07f) + Mathf.Min(UiKit.U(34), cw * 0.24f) + UiKit.U(9)), cts = 12.5f, css = 9.4f;
        for (int i = 0; i < cells; i++) { cts = Mathf.Min(cts, UiKit.Fit(UiKit.Upper(dockTitle[i]), UiKit.HeavyItalic, 12.5f, ctw, 7.5f)); css = Mathf.Min(css, UiKit.Fit(dockSub[i], UiKit.Body, 9.4f, ctw, 6.5f)); }
        for (int i = 0; i < cells; i++)
            if (Cell(new Rect(dock.x + cw * i, dock.y, cw, bh), dockIcon[i], dockTitle[i], dockSub[i], i == 0, cts, css)) tap = TapDock + i;
        UiKit.PopAlpha();

        float e3 = In(3);
        UiKit.PushAlpha(e3);
        var mr = UiKit.Rise(new Rect(x1 - mw, by, mw, bh), e3, 16f);
        bool mHit = UiKit.Press(mr, true, out float mp);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(UiKit.Scale(mr, 1f - 0.03f * mp), Color.Lerp(UiKit.Team, UiKit.PressedOf(UiKit.Team), mp));
            string mc = UiKit.Upper(main);
            UiKit.Text(mr, mc, UiKit.HeavyItalic, UiKit.Fit(mc, UiKit.HeavyItalic, 18f, mw - 20f * U1, 11f), UiKit.OnColor(UiKit.Team), TextAnchor.MiddleCenter);
        }
        if (mHit) tap = TapMain;
        UiKit.PopAlpha();
        return tap;
    }
}
