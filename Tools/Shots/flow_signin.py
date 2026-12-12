#!/usr/bin/env python3
"""flow_signin.py — plays the REAL first-launch flow of a WebGL build, the way a new player does, and saves a picture of
every page: splash -> sign in -> "Play as guest" -> type a racing name -> pick a country -> "Take this name" -> the page
that follows. Nothing is simulated inside the game: its own sign-in code runs (MpAccount, MpUiSignIn, MenuWelcome); only
the server is a stand-in here (the HTTP calls are answered by this script), so no account is made on the live server.

Why (Dec 11): the previews of this flow were made from test pages, and the real flow on the phone was different (the name
was asked a second time). A change to the first-launch flow is checked with this before Adi is asked to look.

  python3 Tools/Shots/flow_signin.py --build /tmp/wgl/F2Racing --out /tmp/flow [--w 1280 --h 576] [--offline]

--offline taps "Play offline for now" instead of signing in. --profile DIR keeps the saved data, and a second run with
--relaunch shows what a returning player gets. The steps print what they do; look at the pictures.
"""
import argparse, base64, json, os, sys, time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shoot  # the build's web server and the Chrome flags


# every frame the game draws, as a small picture: the canvas keeps its picture (preserveDrawingBuffer), and a loop of the
# page's own takes it at each screen refresh; a picture equal to the one before is dropped
FRAMES_JS = """
(() => {
  const gc = HTMLCanvasElement.prototype.getContext;
  HTMLCanvasElement.prototype.getContext = function (kind, attrs) {
    if (kind === 'webgl2' || kind === 'webgl') attrs = Object.assign({}, attrs || {}, { preserveDrawingBuffer: true });
    return gc.call(this, kind, attrs);
  };
  window.__frames = []; window.__rec = false; window.__marks = [];
  let small = null, g = null, last = '';
  const loop = () => {
    requestAnimationFrame(loop);
    if (!window.__rec) return;
    const c = document.querySelector('#unity-canvas'); if (!c) return;
    if (!small) { small = document.createElement('canvas'); small.width = 400; small.height = 180; g = small.getContext('2d'); }
    try {
      g.drawImage(c, 0, 0, 400, 180);
      const d = small.toDataURL('image/jpeg', 0.7);
      if (d !== last) { last = d; window.__frames.push([performance.now(), d]); }
    } catch (e) {}
  };
  requestAnimationFrame(loop);
})();
"""


# The game's saved settings (PlayerPrefs) in a web build: one file in the browser's IndexedDB ("/idbfs", store FILE_DATA,
# key .../PlayerPrefs): "UnityPrf", 8 bytes, then entries [key length][key][0xFE int32 | 0xFD float32 | length + text],
# zero padded. set_prefs writes whole numbers into it (the 'prefs' line of --drive), e.g. drvXp=6000 for a driver who has
# raced a lot, so a page that depends on progress can be looked at without playing thirty races first.
PREFS_READ_JS = """
async () => {
  const db = await new Promise((res, rej) => { const r = indexedDB.open('/idbfs'); r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });
  const st = db.transaction('FILE_DATA', 'readonly').objectStore('FILE_DATA');
  const keys = await new Promise(res => { const r = st.getAllKeys(); r.onsuccess = () => res(r.result); });
  const key = keys.find(k => String(k).endsWith('/PlayerPrefs'));
  if (!key) { db.close(); return null; }
  const v = await new Promise(res => { const r = st.get(key); r.onsuccess = () => res(r.result); });
  const u = new Uint8Array(v.contents.buffer || v.contents);
  let s = ''; for (const c of u) s += String.fromCharCode(c);
  db.close();
  return { key: String(key), mode: v.mode, b64: btoa(s) };
}
"""
PREFS_WRITE_JS = """
async ([key, mode, b64]) => {
  const bin = atob(b64); const u = new Uint8Array(bin.length); for (let i = 0; i < bin.length; i++) u[i] = bin.charCodeAt(i);
  const db = await new Promise((res, rej) => { const r = indexedDB.open('/idbfs'); r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });
  const tx = db.transaction('FILE_DATA', 'readwrite');
  tx.objectStore('FILE_DATA').put({ timestamp: new Date(), mode: mode, contents: u }, key);
  await new Promise((res, rej) => { tx.oncomplete = res; tx.onerror = () => rej(tx.error); });
  db.close();
  return u.length;
}
"""


def patch_prefs(data, sets):
    """data: the PlayerPrefs file; sets: {key: int}. Returns the new file."""
    import struct
    assert data[:8] == b"UnityPrf", "not a PlayerPrefs file"
    head, i, entries = data[:16], 16, []
    while i < len(data) and data[i] != 0:
        kl = data[i]; key = data[i + 1:i + 1 + kl].decode("utf-8", "replace"); j = i + 1 + kl; t = data[j]
        if t in (0xFE, 0xFD):
            n = 5
        elif t == 0x80:
            n = 5 + struct.unpack_from("<I", data, j + 1)[0]
        else:
            n = 1 + t
        entries.append((key, data[i:j + n])); i = j + n
    out = [(k, raw) for k, raw in entries if k not in sets]
    for k, v in sets.items():
        kb = k.encode()
        out.append((k, bytes([len(kb)]) + kb + b"\xfe" + struct.pack("<i", int(v))))
    out.sort(key=lambda e: e[0])
    body = head + b"".join(raw for _, raw in out)
    return body + b"\0" * (max(len(data), (len(body) + 511) // 512 * 512) - len(body))


def set_prefs(page, sets):
    r = page.evaluate(PREFS_READ_JS)
    if not r:
        print("  prefs: the game has saved nothing yet (no PlayerPrefs file)", flush=True)
        return False
    new = patch_prefs(base64.b64decode(r["b64"]), sets)
    page.evaluate(PREFS_WRITE_JS, [r["key"], r["mode"], base64.b64encode(new).decode()])
    return True


def jwt(exp):
    p = base64.urlsafe_b64encode(json.dumps({"exp": int(exp), "uid": "flow-test-user"}).encode()).decode().rstrip("=")
    return "e30." + p + ".sig"


def save_frames(page, out):
    """every recorded frame to out/frames/, and sheets of 30 (out/frames_N.jpg) with the time and the taps written on"""
    page.evaluate("window.__rec = false")
    n = page.evaluate("window.__frames.length")
    marks = page.evaluate("window.__marks")
    d = os.path.join(out, "frames")
    os.makedirs(d, exist_ok=True)
    frames = []
    for i in range(0, n, 40):
        for t, url in page.evaluate("([a, b]) => window.__frames.slice(a, b)", [i, i + 40]):
            f = os.path.join(d, f"{len(frames):04d}.jpg")
            open(f, "wb").write(base64.b64decode(url.split(",", 1)[1]))
            frames.append((t, f))
    print(f"{len(frames)} frames kept", flush=True)
    if not frames:
        return
    from PIL import Image, ImageDraw
    t0 = frames[0][0]
    cols, per = 5, 30
    for s0 in range(0, len(frames), per):
        part = frames[s0:s0 + per]
        rows = (len(part) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * 404, rows * 200), (40, 40, 40))
        dr = ImageDraw.Draw(sheet)
        for k, (t, f) in enumerate(part):
            x, y = (k % cols) * 404 + 2, (k // cols) * 200 + 18
            sheet.paste(Image.open(f), (x, y))
            prev = frames[s0 + k - 1][0] if s0 + k > 0 else t
            tag = f"#{s0 + k}  {(t - t0) / 1000:.2f}s"
            for mt, mw in marks:
                if prev < mt <= t:
                    tag += "  <- " + mw
            dr.text((x + 2, y - 15), tag, fill=(255, 220, 90))
        sheet.save(os.path.join(out, f"frames_{s0 // per + 1}.jpg"), quality=85)
    print(f"sheets: frames_1..{(len(frames) + per - 1) // per}.jpg", flush=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--build", required=True, help="folder with index.html (an unpacked WebGL build)")
    ap.add_argument("--out", required=True)
    ap.add_argument("--w", type=int, default=1280)
    ap.add_argument("--h", type=int, default=576)
    ap.add_argument("--port", type=int, default=8791)
    ap.add_argument("--name", default="Speedy_Adi")
    ap.add_argument("--country", default="Ind")
    ap.add_argument("--offline", action="store_true")
    ap.add_argument("--profile", default="", help="a folder that keeps the game's saved data between runs (a second run = opening the game again)")
    ap.add_argument("--relaunch", action="store_true", help="only open the game and save its first page (with --profile: the page a returning player gets)")
    ap.add_argument("--back", action="store_true", help="on the racing-name page tap Back instead of taking a name (first launch: on as offline)")
    ap.add_argument("--stop", default="", choices=["", "name"], help="name: close the game on the racing-name page (then --relaunch with the same --profile)")
    ap.add_argument("--frames", action="store_true", help="keep EVERY frame the game draws after the first page (small pictures, frames/ and frames_N.jpg sheets): to find a wrong picture that shows for a moment between two pages")
    ap.add_argument("--query", default="", help="added to the page's address, e.g. 'shot=1&menu=mp&mpscreen=signin': the sign-in opened from the Multiplayer page instead of first launch")
    ap.add_argument("--drive", default="", help="a text file read line by line while the game runs, to walk a flow by hand: 'tap X Y' (pixels), 'type TEXT', 'key Escape', 'shot NAME', 'wait SECONDS', 'prefs KEY=NUMBER ...' (changes saved numbers, e.g. drvXp=6000, and opens the game again), 'quit'; lines are taken as they are added")
    ap.add_argument("--old", action="store_true", help="the name page as it was before Dec 11 (no country on it): to replay the old bug")
    ap.add_argument("--boot", type=float, default=0, help="seconds to wait for the game to start (0 = until the picture stops being the loader)")
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    shoot.LOG = open(os.path.join(a.out, "console.log"), "w")
    shoot.T0 = time.time()
    shoot.serve(a.build, a.port, False)
    W, H = a.w, a.h
    U = H / 390.0          # the game's layout unit
    state = {"name": "", "country": "", "calls": []}

    def api(route):
        req = route.request
        path = req.url.split("/v2/", 1)[1].split("?")[0]
        body = {}
        try:
            body = json.loads(req.post_data or "{}")
            if isinstance(body, str):
                body = json.loads(body)
        except Exception:
            pass
        now = time.time()
        if path.startswith("account/authenticate") or path.startswith("account/session/refresh"):
            out = {"token": jwt(now + 7200), "refresh_token": jwt(now + 30 * 86400), "created": True}
        elif path == "rpc/mp_profile":
            out = {"ok": True, "playerId": "4827193056", "name": state["name"], "country": state["country"], "google": False, "nameDays": 0}
        elif path == "rpc/mp_name_check":
            out = {"ok": True, "why": "", "ideas": []}
        elif path == "rpc/mp_name_claim":
            state["name"] = body.get("name", "")
            out = {"ok": True, "name": state["name"], "nameDays": 0}
        elif path == "rpc/mp_set_country":
            state["country"] = body.get("country", "")
            out = {"ok": True}
        else:
            out = {"ok": True}
        state["calls"].append(path + " " + json.dumps(body))
        print(f"  server: {path} {json.dumps(body)} -> {json.dumps(out)[:90]}", flush=True)
        time.sleep(0.25)  # a real server is not instant (the bug of Dec 11 lived in this gap)
        route.fulfill(status=200, content_type="application/json", body=json.dumps(out),
                      headers={"Access-Control-Allow-Origin": "*", "Access-Control-Allow-Headers": "*", "Access-Control-Allow-Methods": "*"})

    from playwright.sync_api import sync_playwright
    with sync_playwright() as p:
        launch = dict(headless=True, args=shoot.CHROME_ARGS + ["--disable-web-security"])
        if os.path.exists(shoot.CHROME):
            launch["executable_path"] = shoot.CHROME
        if a.profile:
            browser = None
            ctx = p.chromium.launch_persistent_context(a.profile, viewport={"width": W, "height": H}, device_scale_factor=1, **launch)
        else:
            browser = p.chromium.launch(**launch)
            ctx = browser.new_context(viewport={"width": W, "height": H}, device_scale_factor=1)
        ctx.route("**/v2/**", api)
        page = ctx.pages[0] if a.profile and ctx.pages else ctx.new_page()
        page.add_init_script(shoot.INIT_JS % (W, H))
        if a.frames:
            page.add_init_script(FRAMES_JS)
            if a.relaunch:   # the launch itself: every frame from the game's first one
                page.add_init_script("window.__rec = true;")
        page.on("console", lambda m: (shoot.LOG.write(f"console.{m.type}: {m.text.rstrip()}\n"), shoot.LOG.flush(),
                                      print("  EXCEPTION: " + m.text[:300], flush=True) if "Exception" in m.text else None))
        page.on("requestfailed", lambda r: print(f"  REQUEST FAILED: {r.url[:120]} {r.failure}", flush=True) if "/v2/" in r.url else None)
        page.goto(f"http://127.0.0.1:{a.port}/index.html" + ("?" + a.query if a.query else ""), wait_until="load", timeout=120_000)

        n = [0]

        def shot(label):
            n[0] += 1
            f = os.path.join(a.out, f"{n[0]:02d}_{label}.png")
            page.screenshot(path=f)
            print(f"[{time.time() - shoot.T0:6.1f}s] {os.path.basename(f)}", flush=True)
            return f

        def tap(ux, uy, what, right=False):
            # layout units from the left (or from the right edge) and from the top
            x = (W - ux * U) if right else ux * U
            y = uy * U
            print(f"[{time.time() - shoot.T0:6.1f}s] tap {what} at {x:.0f},{y:.0f}", flush=True)
            if a.frames:
                page.evaluate("w => window.__marks.push([performance.now(), w])", "tap " + what)
            page.mouse.move(x, y); page.mouse.down(); page.wait_for_timeout(300); page.mouse.up()

        def wait(sec):
            page.wait_for_timeout(sec * 1000)

        def wait_call(path, timeout=60):
            # until the game has made this server call (the software renderer is slow: fixed waits are not enough)
            t = time.time()
            while time.time() - t < timeout:
                if any(c.startswith(path) for c in state["calls"]):
                    return True
                page.wait_for_timeout(250)
            print(f"  NOT SEEN within {timeout} s: {path}", flush=True)
            return False

        def name_steps():
            tap(130, 196 if a.old else 147, "the racing name field")
            wait(2)
            page.keyboard.type(a.name, delay=180)
            wait_call("rpc/mp_name_check", 30); wait(4); shot("name_typed")
            if not a.old:
                tap(130, 226, "the country field")
                wait(5); shot("country_list")
                page.keyboard.type(a.country, delay=180)
                wait(4); shot("country_search")
                tap(W / U / 2, 77, "the first country in the list")
                wait(5); shot("name_and_country")
            tap(110, 292 if a.old else 276, "Take this name")
            wait_call("rpc/mp_name_claim", 30); wait(3); shot("just_after_take")
            wait(8); shot("page_after_take")
            wait(6); shot("page_after_take_later")

        # the game starts (SwiftShader is slow), the splash plays (about 4 s of game time), then the first page comes
        wait(a.boot if a.boot > 0 else 75)
        shot("first_page")
        if a.frames:
            page.evaluate("window.__rec = true")
        if a.drive:
            done = 0
            open(a.drive, "a").close()
            t_idle = time.time()
            while time.time() - t_idle < 600:   # (ten minutes with no new line: stop)
                lines = open(a.drive).read().split("\n")
                if done >= len(lines) - 1:
                    page.wait_for_timeout(300); continue
                cmd = lines[done].strip(); done += 1; t_idle = time.time()
                if not cmd:
                    continue
                w = cmd.split(" ", 1)
                arg = w[1] if len(w) > 1 else ""
                if w[0] == "quit":
                    break
                elif w[0] == "tap":
                    x, y = [float(v) for v in arg.split()[:2]]
                    print(f"[{time.time() - shoot.T0:6.1f}s] tap {x:.0f},{y:.0f}", flush=True)
                    if a.frames:
                        page.evaluate("w => window.__marks.push([performance.now(), w])", "tap " + arg)
                    page.mouse.move(x, y); page.mouse.down(); page.wait_for_timeout(300); page.mouse.up()
                elif w[0] == "type":
                    page.keyboard.type(arg, delay=180)
                elif w[0] == "key":
                    page.keyboard.press(arg)
                elif w[0] == "wait":
                    wait(float(arg))
                elif w[0] == "shot":
                    shot(arg or "step")
                elif w[0] == "prefs":
                    # saved numbers changed, then the game opened again so it reads them: "prefs drvXp=6000 quickTeam=-1"
                    sets = {kv.split("=")[0]: int(kv.split("=")[1]) for kv in arg.split()}
                    wait(3)   # (the game writes its own file a moment after a change: let that finish first)
                    if set_prefs(page, sets):
                        page.reload(wait_until="load", timeout=120_000)
                        wait(a.boot if a.boot > 0 else 75)
                print(f"done: {cmd}", flush=True)
        elif a.relaunch:
            wait(8); shot("first_page_later")
        elif a.offline:
            tap(70, 352, "Play offline for now", right=True)
            wait(8); shot("after_play_offline")
            wait(6); shot("after_play_offline_later")
        else:
            tap(150, 268, "Play as guest")
            wait_call("rpc/mp_profile"); wait(6); shot("after_guest")
            if a.stop == "name":
                pass
            elif a.back:
                tap(51, 351, "Back")
                wait(8); shot("after_back")
                wait(6); shot("after_back_later")
            else:
                name_steps()
        print("server calls:", flush=True)
        for c in state["calls"]:
            print("   " + c, flush=True)
        if not (a.relaunch or a.offline or a.back or a.old or a.stop):
            sent = [c for c in state["calls"] if c.startswith("rpc/mp_set_country")]
            print("country sent to the account: " + (sent[-1] if sent else "NO (check MpMenu.CountryChanged)"), flush=True)
        if a.frames:
            save_frames(page, a.out)
        wait(3)   # the saved data reaches the browser's store
        ctx.close()
        if browser:
            browser.close()


if __name__ == "__main__":
    main()
