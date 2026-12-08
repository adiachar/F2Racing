#!/usr/bin/env python3
# Tools/Logos/gen.py — the 11 rival teams' badges and wordmarks (Dec 2026: replaces the first set, whose names and marks
# echoed real teams). All names and marks are invented; one ink (white on alpha) so CarPaint tints them with the livery.
# SVG -> Chromium (Playwright). Fonts: SIL OFL Google Fonts, fetched once into ~/.cache/f2fonts (only rendered pixels ship).
#   python3 Tools/Logos/gen.py OUTDIR [--hires]     writes NN_name_badge.png (256), NN_name_wordmark.png (512x128) and
#   team_logos_sheet.png (preview in each team's colours). Badge rules: strokes >= 16 px at 256, gaps >= 8 px; wordmarks one word <= 9 letters.
import math, os, sys, urllib.request
OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
SCALE = 4 if '--hires' in sys.argv else 1
CACHE = os.path.expanduser('~/.cache/f2fonts'); os.makedirs(CACHE, exist_ok=True)
G = 'https://raw.githubusercontent.com/google/fonts/main/ofl/'
# key: (file in cache, google fonts path, css style, css weight)
FONTS = {
 'RUS': ('RussoOne.ttf', 'russoone/RussoOne-Regular.ttf', 'normal', '400'), 'ORB': ('Orbitron.ttf', 'orbitron/Orbitron%5Bwght%5D.ttf', 'normal', '400 900'),
 'MICH': ('Michroma.ttf', 'michroma/Michroma-Regular.ttf', 'normal', '400'), 'AUD': ('Audiowide.ttf', 'audiowide/Audiowide-Regular.ttf', 'normal', '400'),
 'ZEN': ('ZenDots.ttf', 'zendots/ZenDots-Regular.ttf', 'normal', '400'), 'KAN': ('Kanit.ttf', 'kanit/Kanit-ExtraBoldItalic.ttf', 'italic', '800'),
 'SXI': ('SairaItalic.ttf', 'saira/Saira-Italic%5Bwdth,wght%5D.ttf', 'italic', '100 900'), 'SX': ('Saira.ttf', 'saira/Saira%5Bwdth,wght%5D.ttf', 'normal', '100 900'),
 'EXOI': ('Exo2i.ttf', 'exo2/Exo2-Italic%5Bwght%5D.ttf', 'italic', '100 900'), 'EXO': ('Exo2.ttf', 'exo2/Exo2%5Bwght%5D.ttf', 'normal', '100 900'),
 'CHK': ('ChakraPetch.ttf', 'chakrapetch/ChakraPetch-BoldItalic.ttf', 'italic', '700'), 'OXA': ('Oxanium.ttf', 'oxanium/Oxanium%5Bwght%5D.ttf', 'normal', '200 800'),
 'BSD': ('BigShouldersDisplay.ttf', 'bigshouldersdisplay/BigShouldersDisplay%5Bwght%5D.ttf', 'normal', '100 900'),
 'UNB': ('Unbounded.ttf', 'unbounded/Unbounded%5Bwght%5D.ttf', 'normal', '200 900'), 'CIN': ('Cinzel.ttf', 'cinzel/Cinzel%5Bwght%5D.ttf', 'normal', '400 900'),
 'AXI': ('ArchivoI.ttf', 'archivo/Archivo-Italic%5Bwdth,wght%5D.ttf', 'italic', '100 900'), 'TIT': ('TitilliumBlack.ttf', 'titilliumweb/TitilliumWeb-Black.ttf', 'normal', '900'),
 'INT': ('Inter.ttf', 'inter/Inter%5Bopsz,wght%5D.ttf', 'normal', '100 900'), 'RAJ': ('Rajdhani.ttf', 'rajdhani/Rajdhani-Bold.ttf', 'normal', '700'),
 'TOM': ('TomorrowXBI.ttf', 'tomorrow/Tomorrow-ExtraBoldItalic.ttf', 'italic', '800'), 'SORA': ('Sora.ttf', 'sora/Sora%5Bwght%5D.ttf', 'normal', '100 800'),
}
def font_file(k):
    p = os.path.join(CACHE, FONTS[k][0])
    if not os.path.exists(p): urllib.request.urlretrieve(G + FONTS[k][1], p)
    return p

TEAMS = ['Tavrin', 'Kovari', 'Ostrel', 'Brevane', 'Maldris', 'Ixion', 'Lorken', 'Eskar', 'Sandrel', 'Verrick', 'Auriel']
SLUG = [t.lower() for t in TEAMS]
# livery primary, secondary, accent (sRGB 0..1) = Livery.cs Teams
LIV = [((0.22,0.05,0.48),(0.88,0.64,0.08),(0.96,0.96,0.97)), ((0.98,0.80,0.02),(0.06,0.06,0.07),(0.00,0.74,0.92)),
       ((0.00,0.38,0.42),(0.90,0.82,0.62),(1.00,0.36,0.26)), ((0.36,0.02,0.12),(0.88,0.86,0.90),(0.88,0.64,0.08)),
       ((0.78,0.02,0.44),(0.07,0.07,0.09),(0.96,0.96,0.97)), ((0.00,0.62,0.86),(0.03,0.03,0.04),(1.00,0.50,0.00)),
       ((0.55,0.25,0.07),(0.04,0.04,0.05),(0.95,0.88,0.72)), ((0.00,0.48,0.36),(0.95,0.95,0.96),(0.98,0.85,0.05)),
       ((0.93,0.93,0.95),(0.10,0.11,0.13),(0.62,0.90,0.05)), ((0.16,0.14,0.70),(1.00,0.62,0.05),(0.96,0.96,0.97)),
       ((0.03,0.03,0.04),(0.42,0.95,0.72),(0.96,0.96,0.97))]
def css(c): return 'rgb(%d,%d,%d)' % tuple(int(round(v * 255)) for v in c)
def lum(c): return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]
def P(*pts): return 'M' + ' L'.join('%.2f %.2f' % p for p in pts) + ' Z'
def mir(pts): return [(256 - x, y) for x, y in pts]
def rot(p, a, c=(128, 128)):
    s, co = math.sin(math.radians(a)), math.cos(math.radians(a)); x, y = p[0] - c[0], p[1] - c[1]
    return (c[0] + x * co - y * s, c[1] + x * s + y * co)
def masked(i, ink, knock=''):
    return (f'<defs><mask id="m{i}" maskUnits="userSpaceOnUse" x="0" y="0" width="256" height="256"><rect width="256" height="256" fill="#000"/>'
            f'<g fill="#fff" stroke="none">{ink}</g><g fill="#000" stroke="#000">{knock}</g></mask></defs><rect width="256" height="256" fill="currentColor" mask="url(#m{i})"/>')
def W(d, **k): return f'<path d="{d}" fill="#fff"' + ''.join(f' {a.replace("_", "-")}="{v}"' for a, v in k.items()) + '/>'
def S(d, w=18, **k): return f'<path d="{d}" fill="none" stroke="#fff" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"' + ''.join(f' {a.replace("_", "-")}="{v}"' for a, v in k.items()) + '/>'

B = {}
# 0 Tavrin: a T whose bar is two swept wings, split by a slit (the stem is a blade)
B[0] = masked(0, W(P((20,50),(122,50),(122,100),(150,100),(150,232),(106,232),(106,100),(40,100))) + W(P((134,50),(236,50),(216,100),(134,100))))
# 1 Kovari: a hexagon ring with a K built from a bar and two arrows
hexp = [(128 + 112 * math.cos(math.radians(60 * k + 30)), 128 + 112 * math.sin(math.radians(60 * k + 30))) for k in range(6)]
B[1] = masked(1, f'<path d="{P(*hexp)}" fill="none" stroke="#fff" stroke-width="20" stroke-linejoin="miter"/>' + W(P((84,72),(116,72),(116,184),(84,184))) +
              W(P((124,132),(172,72),(210,72),(148,142))) + W(P((124,124),(148,114),(210,184),(172,184))))
# 2 Ostrel: a petrel in flight, wings swept up and back
wl = 'M126 148 C100 100 58 78 10 90 C52 102 80 130 100 176 L126 182 Z'
wr = 'M130 148 C156 100 198 78 246 90 C204 102 176 130 156 176 L130 182 Z'
B[2] = masked(2, W(wl) + W(wr) + W(P((112,176),(144,176),(128,244))) + '<ellipse cx="128" cy="158" rx="20" ry="34" fill="#fff"/><circle cx="128" cy="114" r="20" fill="#fff"/>' + W(P((128,112),(150,120),(128,124))))
# 3 Brevane: a weather vane (arrow on a post)
B[3] = masked(3, W(P((112,56),(144,56),(144,236),(112,236))) + W(P((70,236),(186,236),(186,214),(70,214))) +
              W(P((28,106),(196,106),(196,138),(28,138))) + W(P((186,84),(248,122),(186,160))) + W(P((22,84),(74,84),(102,122),(74,160),(22,160),(46,122))),
              '<circle cx="128" cy="122" r="14"/>')
# 4 Maldris: a heavy M, two blades with a notch
B[4] = masked(4, W(P((22,214),(22,48),(70,48),(128,138),(186,48),(234,48),(234,214),(188,214),(188,118),(138,204),(118,204),(68,118),(68,214))))
# 5 Ixion: the burning wheel: a ring and five swept spokes
spokes = ''.join(W(P(*[rot(p, 72 * k) for p in ((118,134),(138,134),(150,40),(118,40))])) for k in range(5))
B[5] = masked(5, '<circle cx="128" cy="128" r="102" fill="none" stroke="#fff" stroke-width="22"/>' + spokes + '<circle cx="128" cy="128" r="30" fill="#fff"/>', '<circle cx="128" cy="128" r="12"/>')
# 6 Lorken: antlers
def antler(): return S('M128 232 V148 Q 98 134 82 92 Q 74 66 84 34', 20) + S('M96 128 L52 116', 18) + S('M84 90 L46 70', 18) + S('M100 160 L60 160', 18)
B[6] = masked(6, antler() + f'<g transform="translate(256,0) scale(-1,1)">{antler()}</g>')
# 7 Eskar: three swept bars (an E in italic)
B[7] = masked(7, W(P((38,40),(226,40),(206,84),(38,84))) + W(P((38,106),(190,106),(170,150),(38,150))) + W(P((38,172),(226,172),(206,216),(38,216))))
# 8 Sandrel: an hourglass, sand in the lower bulb
B[8] = masked(8, S('M62 36 H194 L134 128 L194 220 H62 L122 128 Z', 18, stroke_linejoin='miter') + W(P((90,214),(166,214),(128,166))) + W(P((52,26),(204,26),(204,46),(52,46))) + W(P((52,210),(204,210),(204,230),(52,230))))
# 9 Verrick: a double V, wings folded
B[9] = masked(9, W(P((18,46),(80,46),(128,172),(176,46),(238,46),(152,230),(104,230))) + W(P((104,46),(152,46),(128,100))))
# 10 Auriel: a sun, a disc and twelve rays
rays = ''.join(W(P(*[rot(p, 30 * k) for p in ((118,56),(138,56),(142,14),(114,14))])) for k in range(12))
B[10] = masked(10, '<circle cx="128" cy="128" r="62" fill="#fff"/>' + rays, '<circle cx="128" cy="128" r="30" fill="#000"/>')
# the player's paper dart (unchanged from the first set)
PLAYER_SRC = '/mnt/project-files/logos/11_player_badge.png'

# wordmarks: family key, style, weight, letter spacing, skew
WM = [dict(f='UNB', w=800, ls=2, sk=0), dict(f='SXI', w=900, ls=2, sk=0, extra='font-stretch:125%'), dict(f='CIN', w=900, ls=6, sk=0), dict(f='RUS', w=400, ls=4, sk=0),
      dict(f='BSD', w=900, ls=8, sk=0), dict(f='ORB', w=900, ls=6, sk=0), dict(f='CHK', w=700, ls=6, sk=0), dict(f='AXI', w=900, ls=3, sk=0),
      dict(f='SORA', w=800, ls=3, sk=0), dict(f='TOM', w=800, ls=3, sk=0), dict(f='ZEN', w=400, ls=4, sk=0)]
def wordmark(i):
    d = WM[i]; fam = d['f']; st = FONTS[fam][2]
    return (f'<g class="fit"><g transform="skewX({d["sk"]})"><text x="0" y="0" font-family="{fam}" font-style="{st}" font-weight="{d["w"]}" font-size="100" '
            f'letter-spacing="{d["ls"]}" style="{d.get("extra", "")}" fill="currentColor">{TEAMS[i].upper()}</text></g></g>')

def page():
    ff = ''.join(f"@font-face{{font-family:{k};src:url('file://{font_file(k)}');font-style:{v[2]};font-weight:{v[3]};}}" for k, v in FONTS.items())
    h = [f'<!doctype html><html><head><meta charset="utf-8"><style>{ff} body{{margin:0;background:#17181b;color:#fff;font-family:INT}} .cell{{display:block;color:#fff}} '
         '.row{display:flex;flex-wrap:wrap;gap:16px;padding:16px} .tile{padding:14px;border-radius:10px;display:flex;flex-direction:column;align-items:center;gap:10px;width:300px} '
         '.lab{font:600 14px INT} h1{font:700 40px INT;margin:24px 16px 0} p{margin:6px 16px;color:#b9bcc4;font:400 18px INT}</style></head><body>']
    h.append('<div class="row" id="cells" style="background:#000">')
    for i in range(11): h.append(f'<svg class="cell" id="b{i:02d}" width="256" height="256" viewBox="0 0 256 256">{B[i]}</svg>')
    h.append('</div><div class="row" style="background:#000">')
    for i in range(11): h.append(f'<svg class="cell" id="w{i:02d}" width="512" height="128" viewBox="0 0 512 128">{wordmark(i)}</svg>')
    h.append('</div><h1>Team logos</h1><p>One original badge and name mark per team (all made up). One colour each, so the car paint tints them.</p><div class="row" id="tiles">')
    for i in range(11):
        pr, sc, ac = LIV[i]
        ink = '#fff' if lum(pr) < 0.45 else '#111'
        bi = B[i].replace('id="m', f'id="t{i}m').replace('url(#m', f'url(#t{i}m')
        h.append(f'<div class="tile" style="background:{css(pr)};color:{ink}"><svg width="170" height="170" viewBox="0 0 256 256" style="color:{ink}">{bi}</svg>'
                 f'<svg width="256" height="64" viewBox="0 0 512 128" style="color:{ink}">{wordmark(i)}</svg><div class="lab">{i} {TEAMS[i]}</div></div>')
    h.append('</div><script>document.fonts.ready.then(()=>{ for (const g of document.querySelectorAll("g.fit")) { const b=g.getBBox(); const Wd=512-28,Ht=128-28; '
             'const s=Math.min(Wd/b.width,Ht/b.height); const tx=256-(b.x+b.width/2)*s, ty=64-(b.y+b.height/2)*s; g.setAttribute("transform",`translate(${tx} ${ty}) scale(${s})`);} document.body.dataset.ok=1; });</script></body></html>')
    return ''.join(h)

def main():
    from playwright.sync_api import sync_playwright
    os.makedirs(OUT, exist_ok=True)
    html = os.path.join(OUT, '_logos.html'); open(html, 'w').write(page())
    with sync_playwright() as pw:
        b = pw.chromium.launch(executable_path=os.environ.get('CHROMIUM', '/opt/pw-browsers/chromium'), args=['--no-sandbox']); pg = b.new_page(device_scale_factor=SCALE, viewport={'width': 1400, 'height': 900})
        pg.goto('file://' + os.path.abspath(html)); pg.evaluate('document.fonts.ready'); pg.wait_for_selector('body[data-ok]'); pg.wait_for_timeout(400)
        for i in range(11):
            pg.locator(f'#b{i:02d}').screenshot(path=os.path.join(OUT, f'{i:02d}_{SLUG[i]}_badge.png'), omit_background=True)
            pg.locator(f'#w{i:02d}').screenshot(path=os.path.join(OUT, f'{i:02d}_{SLUG[i]}_wordmark.png'), omit_background=True)
        pg.locator('#tiles').screenshot(path=os.path.join(OUT, 'team_logos_sheet.png'))
        b.close()
    # the cells were drawn white on black: white RGB, alpha = the ink's coverage (what make_decals.py / the shader read)
    from PIL import Image
    for i in range(11):
        for kind in ('badge', 'wordmark'):
            f = os.path.join(OUT, f'{i:02d}_{SLUG[i]}_{kind}.png'); a = Image.open(f).convert('L')
            im = Image.new('RGBA', a.size, (255, 255, 255, 0)); im.putalpha(a); im.save(f, optimize=True)
    os.remove(html)
if __name__ == '__main__': main()
