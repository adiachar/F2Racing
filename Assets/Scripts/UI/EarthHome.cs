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
    public const int TapNone = 0, TapMain = 1, TapNext = 2, TapDock = 10;   // TapDock + i: dock cell i
    public const int DockCells = 4;
    const float Pad = 1.16f;                         // the quad is this much bigger than the globe (room for the air glow)
    const float TurnSpeed = 1.6f, Tilt = 18f;        // degrees a second, the axis' lean towards the viewer
    static readonly Color Dock = new Color32(0x1B, 0x1D, 0x20, 0xFF);
    static readonly int R0 = Shader.PropertyToID("_R0"), R1 = Shader.PropertyToID("_R1"), R2 = Shader.PropertyToID("_R2"),
        Sun = Shader.PropertyToID("_Sun"), PadId = Shader.PropertyToID("_Pad"), Lod = Shader.PropertyToID("_Lod"), Px = Shader.PropertyToID("_Px"),
        AlphaId = Shader.PropertyToID("_Alpha"), Drift = Shader.PropertyToID("_Drift"), Rich = Shader.PropertyToID("_Rich"), Fx = Shader.PropertyToID("_Fx");

    Texture2D day, fx; Material mat; bool tried;
    float yaw = 205f, lastT = -1f, t0 = -1f; bool drag;

    public bool Loaded => mat != null;

    // the textures and the material, back to the system (the page loads them again when it next draws)
    public void Release()
    {
        if (mat != null) Object.Destroy(mat);
        if (day != null) Resources.UnloadAsset(day);
        if (fx != null) Resources.UnloadAsset(fx);
        mat = null; day = null; fx = null; tried = false; t0 = -1f; lastT = -1f; drag = false;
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
    void Globe(Vector2 c, float radius, float alpha, bool rich)
    {
        var ev = Event.current;
        float now = Time.unscaledTime;
        var hit = new Rect(c.x - radius, c.y - radius, radius * 2f, radius * 2f);
        if (ev.type == EventType.MouseDown && ev.button == 0 && GUIUtility.hotControl == 0 && (ev.mousePosition - c).sqrMagnitude < radius * radius) drag = true;
        else if (ev.rawType == EventType.MouseUp) drag = false;
        else if (ev.type == EventType.MouseDrag && drag) { yaw -= ev.delta.x * 90f / Mathf.Max(1f, radius); UiKit.Busy(0.3f); }
        if (ev.type != EventType.Repaint) return;
        if (lastT >= 0f && !drag) yaw += TurnSpeed * Mathf.Min(0.1f, now - lastT);
        lastT = now;
        if (yaw > 360f) yaw -= 360f; else if (yaw < 0f) yaw += 360f;
        if (!Load(rich)) return;
        var rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-Tilt, 0f, 0f);
        var m = Matrix4x4.Rotate(rot);
        mat.SetVector(R0, m.GetRow(0)); mat.SetVector(R1, m.GetRow(1)); mat.SetVector(R2, m.GetRow(2));
        mat.SetFloat(Lod, Mathf.Max(0f, Mathf.Log(day.width / (Mathf.PI * Mathf.Max(8f, radius)), 2f)));
        mat.SetFloat(Px, radius);
        mat.SetFloat(AlphaId, alpha * GUI.color.a);
        mat.SetFloat(Drift, now * 0.0012f);
        float q = radius * Pad;
        Graphics.DrawTexture(new Rect(c.x - q, c.y - q, q * 2f, q * 2f), day, mat);
    }

    // a dock cell: the icon in a tinted square, the title in italic capitals, a quiet line under it; a line in the team
    // colour grows under it while it is held. True when tapped.
    static bool Cell(Rect r, int icon, string title, string sub, bool first)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type != EventType.Repaint) return hit;
        if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * p));
        if (!first) UiKit.Rect(new Rect(r.x, r.y + UiKit.U(12), UiKit.HairPx, r.height - UiKit.U(24)), UiKit.A(Color.white, 0.10f));
        float b = UiKit.U(34);
        var box = new Rect(r.x + UiKit.U(10), r.center.y - b * 0.5f, b, b);
        UiKit.Rect(box, Color.Lerp(UiKit.A(UiKit.Team, 0.16f), UiKit.Team, p));
        UiKit.Icon(UiKit.Scale(box, 0.56f), icon, Color.Lerp(UiKit.Team, UiKit.OnColor(UiKit.Team), p));
        float tx = box.xMax + UiKit.U(9), tw = r.xMax - UiKit.U(6) - tx;
        string cap = UiKit.Upper(title);
        UiKit.Text(new Rect(tx, r.center.y - UiKit.U(15), tw, UiKit.U(16)), cap, UiKit.HeavyItalic, UiKit.Fit(cap, UiKit.HeavyItalic, 12.5f, tw, 9f), UiKit.Fg);
        UiKit.Text(new Rect(tx, r.center.y + UiKit.U(1), tw, UiKit.U(13)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 9.4f, tw, 7.5f), UiKit.InkSub);
        if (p > 0.01f) UiKit.Rect(new Rect(r.x, r.yMax - UiKit.U(2.5f), r.width * p, UiKit.U(2.5f)), UiKit.Team);
        return hit;
    }

    // the page under the masthead. kicker / title / info: the next thing to do; main: the coloured block's word;
    // dockIcon / dockTitle / dockSub: the dock's cells. Returns Tap*.
    public int Draw(UiKit.Frame f, string kicker, string title, string info, string main, int[] dockIcon, string[] dockTitle, string[] dockSub, bool rich)
    {
        if (t0 < 0f) t0 = Time.unscaledTime;
        if (Time.unscaledTime - t0 < 2.2f) UiKit.Busy(0.1f);
        int tap = TapNone;
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, x1 = f.x1 - 14f * U1, w = x1 - x0, top = f.safe.y, h = f.safe.height;

        // ---- the Earth, right of the middle; it rises a little as the page opens
        float eg = In(0);
        float radius = Mathf.Min(h * 0.40f, w * 0.24f);
        Globe(new Vector2(x0 + w * 0.70f, top + h * 0.47f + (1f - eg) * 18f * U1), radius, eg, rich);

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
            UiKit.Shadow(dock, 0f, 10f, 0.45f, 5f);
            UiKit.Rect(dock, Dock);
            UiKit.Rect(new Rect(dock.x, dock.y, dock.width, UiKit.HairPx), UiKit.A(Color.white, 0.12f));
        }
        float cw = dock.width / DockCells;
        for (int i = 0; i < DockCells; i++)
            if (Cell(new Rect(dock.x + cw * i, dock.y, cw, bh), dockIcon[i], dockTitle[i], dockSub[i], i == 0)) tap = TapDock + i;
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
