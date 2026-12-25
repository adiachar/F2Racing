// SessionFade.cs — the loading page into the race without a hard cut (Adi, Dec 17: "keep it smooth like a fade in out").
// The loading page stays on screen while the circuit is built in one blocking frame (Adi, Dec 18: no dark gap, "let the
// loading page stay till the map is loaded"); then this draws that page over the race's first frames and dissolves it over
// 0.7 s, so the race (its pre-race intro) appears under it. Without a page to draw it fades from black.
// It lives on its own small object, drawn above every other OnGUI (GUI.depth), and switches itself off when done, so a
// race pays nothing for it. Its clock skips the frames right after the build (their long delta would end it unseen).
using UnityEngine;

public sealed class SessionFade : MonoBehaviour
{
    const float Secs = 0.7f;
    static SessionFade inst;
    int armedFrame; float t = -1f; int tickFrame = -1;
    static Texture2D black;
    static MenuUI page;

    // the loading page (or black) now, dissolving from the third drawn frame on
    public static void Arm(MenuUI loading = null)
    {
        if (DebugShots.Bake) { if (loading != null) GameLogo.Release(); return; } // bake shots (the guide's top-down maps) capture the first frames: no cover
        page = loading;
        if (inst == null)
        {
            var go = new GameObject("SessionFade") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            inst = go.AddComponent<SessionFade>(); inst.useGUILayout = false;
        }
        inst.armedFrame = Time.frameCount; inst.t = -1f; inst.tickFrame = -1; inst.enabled = true;
    }

    // shot mode: drop the cover at once (a page screenshot taken right after the shot's own load)
    public static void Cancel() { if (inst != null && inst.enabled) { inst.enabled = false; if (page != null) GameLogo.Release(); page = null; } }

    void OnGUI()
    {
        GUI.depth = -1000;
        var e = Event.current; if (e.type != EventType.Repaint) return;
        if (Time.frameCount > armedFrame + 2 && tickFrame != Time.frameCount)
        {
            tickFrame = Time.frameCount;
            t = t < 0f ? 0f : t + Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
        }
        float a = t < 0f ? 1f : 1f - Mathf.Clamp01(t / Secs);
        a = a * a * (3f - 2f * a);
        if (a <= 0.001f) { enabled = false; if (page != null) GameLogo.Release(); page = null; return; } // the logo's big textures (~2.5 MB) go with the page
        if (page != null) { page.DrawLoadingCover(a); return; }
        if (black == null) { black = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave }; black.SetPixel(0, 0, Color.black); black.Apply(); }
        var c = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), black);
        GUI.color = c;
    }
}
