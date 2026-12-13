#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiCard.png (1024x1024), the driver card's art (MenuCard.cs):
  card backgrounds, 256x384 each, the card's 4 degree lean baked into the alpha (the card is drawn as one quad):
    0 CARBON  1 ASPHALT  2 SLIPSTREAM  3 CIRCUIT   at y 0, x 0/256/512/768
    4 NIGHT RACE  5 PODIUM GOLD                    at y 384, x 0/256
  driver pictures (made-up helmet portraits), 128 px, 4x2 at x 512, y 384 (cells 0-7)
  status emblems ROOKIE CLUB PRO ELITE MASTER LEGEND, 128 px, at y 768, x 0..640 (prestige p0..p5 as the badges,
    the kite shape with a helmet, drawn with build_badges.py's medal())
Needs: pip install pillow, and the Inter font (as build_badges.py)."""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter, ImageChops
HERE = os.path.dirname(os.path.abspath(__file__))
_g = {"__file__": os.path.join(HERE, "build_badges.py"), "__name__": "bb"}
exec(open(os.path.join(HERE, "build_badges.py")).read().split("cells = []")[0], _g)
medal, mix = _g["medal"], _g["mix"]
FG = (228, 228, 231)
LEAN = math.tan(math.radians(4.0))     # MenuCard.Lean
ST = [(0x8A, 0x8C, 0x93), (0xB0, 0x7A, 0x4E), (0x9E, 0xA8, 0xB8), (0x4F, 0xA3, 0xA0), (0x7E, 0x8C, 0xE0), (0xE0, 0xB0, 0x48)]
def kite(cx, cy, w, h, i):
    a = w * 0.5 - i; b = h * 0.5 - i
    return [(cx, cy - b), (cx + a, cy - b * 0.42), (cx + a * 0.80, cy + b * 0.50), (cx, cy + b), (cx - a * 0.80, cy + b * 0.50), (cx - a, cy - b * 0.42)]
def helmet(d, cx, cy, w, h, p):
    r = h * 0.23; c = (255, 250, 235, 255) if p == 5 else FG + (255,); T = (0, 0, 0, 0)
    ox, oy = cx - r * 0.05, cy + r * 0.05
    d.ellipse([ox - r, oy - r, ox + r * 1.05, oy + r * 0.95], fill=c)
    d.polygon([(ox - r * 1.1, oy + r * 0.25), (ox - r * 0.2, oy + r * 0.55), (ox - r * 0.35, oy + r * 1.2), (ox - r * 1.2, oy + r * 1.2)], fill=T)
    d.rectangle([ox - r * 0.4, oy + r * 0.62, ox + r * 1.3, oy + r * 1.2], fill=T)
    d.polygon([(ox + r * 0.05, oy - r * 0.22), (ox + r * 1.08, oy - r * 0.22), (ox + r * 1.02, oy + r * 0.22), (ox + r * 0.12, oy + r * 0.22)], fill=(30, 32, 38, 255))
    d.polygon([(ox - r * 0.75, oy - r * 0.58), (ox + r * 0.55, oy - r * 0.80), (ox + r * 0.62, oy - r * 0.66), (ox - r * 0.70, oy - r * 0.42)], fill=T)
def mixc(a, b, t): return mix(a, b, t)
Z = 4
# ---------- driver pictures: illustrated helmet portraits (made-up liveries) ----------
def avatar(base,acc,pat,bgc):
    N=256*Z; im=Image.new('RGBA',(N,N),(0,0,0,0)); d=ImageDraw.Draw(im)
    # tile background: dark gradient tinted
    for y in range(N): d.line([(0,y),(N,y)],fill=mixc(mixc(bgc,(18,19,23),0.55),(14,15,18),y/N)+(255,))
    # speed streaks
    rnd=random.Random(sum(map(ord, pat)))
    for k in range(7):
        yy=rnd.uniform(0.15,0.9)*N; d.line([(0,yy),(N,yy-N*0.21)],fill=mixc(bgc,(255,255,255),0.2)+(26,),width=int(rnd.uniform(3,10)*Z))
    cx,cy,R=N*0.5,N*0.47,N*0.36
    shell=Image.new('L',(N,N),0); sd=ImageDraw.Draw(shell)
    sd.ellipse([cx-R,cy-R,cx+R,cy+R*1.25],fill=255); sd.rectangle([cx-R*1.1,cy+R*0.98,cx+R*1.1,N],fill=0)
    
    L=Image.new('RGBA',(N,N),base+(255,)); ld=ImageDraw.Draw(L)
    if pat=='stripe': ld.rectangle([cx-R*0.14,0,cx+R*0.14,N],fill=acc); ld.rectangle([cx-R*0.24,0,cx-R*0.19,N],fill=(240,240,240)); ld.rectangle([cx+R*0.19,0,cx+R*0.24,N],fill=(240,240,240))
    if pat=='half': ld.rectangle([0,0,cx,N],fill=acc)
    if pat=='chev':
        for k in range(3): ld.polygon([(cx-R,cy-R*0.2-k*R*0.32),(cx,cy-R*0.55-k*R*0.32),(cx+R,cy-R*0.2-k*R*0.32),(cx+R,cy-R*0.08-k*R*0.32),(cx,cy-R*0.43-k*R*0.32),(cx-R,cy-R*0.08-k*R*0.32)],fill=acc)
    if pat=='star':
        for k in range(5):
            a=math.radians(-90+72*k); ld.polygon([(cx+R*0.42*math.cos(a+s*0.25),cy-R*0.5+R*0.42*math.sin(a+s*0.25)) for s in (-1,0,1)]+[(cx,cy-R*0.5)],fill=acc)
        ld.ellipse([cx-R*0.16,cy-R*0.66,cx+R*0.16,cy-R*0.34],fill=acc)
    if pat=='wave':
        for k in range(3): ld.line([(cx-R+i*4,cy-R*0.35-k*R*0.22+R*0.12*math.sin(i*4/R*4)) for i in range(int(R*2/4))],fill=acc,width=int(R*0.09))
    if pat=='diag': 
        for k in range(-3,4): ld.polygon([(cx+k*R*0.42,cy-R),(cx+k*R*0.42+R*0.18,cy-R),(cx+k*R*0.42-R*0.32,cy+R),(cx+k*R*0.42-R*0.5,cy+R)],fill=acc)
    if pat=='ring': ld.ellipse([cx-R*0.7,cy-R*0.95,cx+R*0.7,cy-R*0.05],outline=acc,width=int(R*0.13))
    if pat=='bolt': ld.polygon([(cx+R*0.1,cy-R),(cx-R*0.35,cy-R*0.3),(cx-R*0.02,cy-R*0.3),(cx-R*0.2,cy+R*0.1),(cx+R*0.38,cy-R*0.52),(cx+R*0.05,cy-R*0.52),(cx+R*0.25,cy-R)],fill=acc)
    # shading
    sh=Image.new('RGBA',(N,N),(0,0,0,0)); shd=ImageDraw.Draw(sh)
    shd.ellipse([cx-R*1.6,cy-R*0.3,cx+R*0.6,cy+R*2],fill=(0,0,0,90)); sh=sh.filter(ImageFilter.GaussianBlur(R*0.3)); L.alpha_composite(sh)
    hl=Image.new('RGBA',(N,N),(0,0,0,0)); ImageDraw.Draw(hl).ellipse([cx-R*0.55,cy-R*0.98,cx+R*0.15,cy-R*0.55],fill=(255,255,255,70)); hl=hl.filter(ImageFilter.GaussianBlur(R*0.08)); L.alpha_composite(hl)
    # visor
    vd=ImageDraw.Draw(L); vy=cy+R*0.12
    vd.rounded_rectangle([cx-R*0.80,vy-R*0.10,cx+R*0.80,vy+R*0.32],radius=R*0.12,fill=(14,15,18))
    vd.polygon([(cx-R*0.70,vy-R*0.04),(cx+R*0.05,vy-R*0.04),(cx-R*0.12,vy+R*0.10),(cx-R*0.70,vy+R*0.10)],fill=mixc(acc,(255,255,255),0.3)+(110,))
    vd.rounded_rectangle([cx-R*0.86,vy-R*0.16,cx+R*0.86,vy-R*0.08],radius=R*0.04,fill=(30,32,36))
    im.paste(L,(0,0),shell)
    rim=Image.new('RGBA',(N,N),(255,255,255,0)); rim.putalpha(shell.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(5)).point(lambda v:90 if v>40 else 0)); im.alpha_composite(rim)
    # vents on chin
    for k in (-1,0,1): d.rounded_rectangle([cx+k*R*0.22-R*0.07,cy+R*0.80,cx+k*R*0.22+R*0.07,cy+R*0.88],radius=R*0.03,fill=(20,21,25))
    return im.resize((256,256),Image.LANCZOS)
AV=[((225,30,30),(245,245,245),'stripe',(225,30,30)),((25,90,200),(250,200,40),'chev',(25,90,200)),((245,245,245),(20,160,120),'half',(20,160,120)),((20,20,24),(240,120,20),'bolt',(240,120,20)),
    ((240,190,30),(20,20,24),'diag',(240,190,30)),((120,40,170),(240,240,240),'star',(120,40,170)),((0,140,170),(250,90,60),'wave',(0,140,170)),((235,235,235),(210,20,40),'ring',(210,20,40))]
avatars=[avatar(*a) for a in AV]
# ---------- card backgrounds (290x440 card, drawn at 2x) ----------
W, H = 512, 768   # drawn at 2x, stored at 256x384
def grad(c1,c2):
    im=Image.new('RGBA',(W,H)); d=ImageDraw.Draw(im)
    for y in range(H): d.line([(0,y),(W,y)],fill=mixc(c1,c2,y/H)+(255,))
    return im
def bg_carbon():
    im=grad((36,38,43),(26,27,31)); d=ImageDraw.Draw(im)
    for y in range(0,H,12):
        for x in range(0,W,12):
            o=6 if (x//12+y//12)%2 else 0; d.rectangle([x,y+o//2,x+11,y+o//2+5],fill=(44,46,52) if o else (31,33,37))
    return im
def bg_asphalt():
    im=grad((44,45,50),(24,25,29)); rnd=random.Random(3); d=ImageDraw.Draw(im)
    for _ in range(9000): x,y=rnd.randrange(W),rnd.randrange(H); v=rnd.randint(-14,14); c=im.getpixel((x,y)); d.point((x,y),fill=(c[0]+v,c[1]+v,c[2]+v,255))
    for k in range(6): d.rectangle([W*0.12,k*170+40,W*0.12+10,k*170+120],fill=(200,200,200,90))   # lane line
    return im
def bg_speed(c):
    im=grad(mixc(c,(20,21,25),0.55),(20,21,25)); L=Image.new('RGBA',(W,H),(0,0,0,0)); d=ImageDraw.Draw(L); rnd=random.Random(7)
    for _ in range(40):
        y=rnd.uniform(-200,H); w=rnd.uniform(2,9); d.line([(-50,y+200),(W+50,y-120)],fill=mixc(c,(255,255,255),0.3)+(int(rnd.uniform(15,60)),),width=int(w))
    im.alpha_composite(L.filter(ImageFilter.GaussianBlur(1.5))); return im
def bg_track(c):
    im=grad((30,32,38),(18,19,23)); d=ImageDraw.Draw(im)
    for gx in range(0,W,40): d.line([(gx,0),(gx,H)],fill=(255,255,255,10))
    for gy in range(0,H,40): d.line([(0,gy),(W,gy)],fill=(255,255,255,10))
    pts=[(0.2,0.25),(0.55,0.12),(0.85,0.2),(0.8,0.45),(0.55,0.5),(0.7,0.72),(0.4,0.85),(0.18,0.7),(0.3,0.5),(0.12,0.4)]
    P=[(x*W,y*H) for x,y in pts]; L=Image.new('RGBA',(W,H),(0,0,0,0)); ld=ImageDraw.Draw(L)
    ld.line(P+[P[0],P[1]],fill=c+(150,),width=14,joint='curve'); g=L.filter(ImageFilter.GaussianBlur(10)); im.alpha_composite(g); im.alpha_composite(L)
    return im
def bg_night():
    im=grad((48,24,70),(12,12,22)); d=ImageDraw.Draw(im); hz=H*0.42
    for k in range(14):
        y=hz+(k**1.7)*6; d.line([(0,y),(W,y)],fill=(240,80,160,120 if k else 200),width=2)
    for k in range(-12,13): d.line([(W/2+k*20,hz),(W/2+k*140,H)],fill=(240,80,160,90),width=2)
    d.ellipse([W/2-110,hz-170,W/2+110,hz+50],fill=(255,150,90,255)); d.rectangle([0,hz,W,hz+60],fill=(30,16,44,255))
    for k in range(5): d.rectangle([0,hz-110+k*22,W,hz-104+k*22],fill=(48,24,70,255) if k else (0,0,0,0))
    for y in range(int(hz)+60,int(hz)+60): pass
    return im
def bg_gold():
    im=grad((70,52,20),(22,18,12)); L=Image.new('RGBA',(W,H),(0,0,0,0)); d=ImageDraw.Draw(L); cx,cy=W/2,H*0.3
    for k in range(24):
        a=math.radians(k*15); b=math.radians(k*15+6)
        d.polygon([(cx,cy),(cx+1400*math.cos(a),cy+1400*math.sin(a)),(cx+1400*math.cos(b),cy+1400*math.sin(b))],fill=(255,215,120,34))
    im.alpha_composite(L.filter(ImageFilter.GaussianBlur(3)))
    gl=Image.new('RGBA',(W,H),(0,0,0,0)); ImageDraw.Draw(gl).ellipse([cx-200,cy-200,cx+200,cy+200],fill=(255,220,140,90)); im.alpha_composite(gl.filter(ImageFilter.GaussianBlur(60)))
    return im
BG=[('CARBON',bg_carbon(),0),('ASPHALT',bg_asphalt(),0),('SLIPSTREAM',bg_speed((30,110,220)),2),('CIRCUIT',bg_track((79,163,160)),3),('NIGHT RACE',bg_night(),4),('PODIUM GOLD',bg_gold(),5)]
def dim(img):
    """the card's own shade baked in: a little everywhere, heavy towards the bottom where the numbers sit"""
    w, h = img.size; dk = Image.new("RGBA", (w, h)); d = ImageDraw.Draw(dk)
    for j in range(h): d.line([(0, j), (w, j)], fill=(18, 19, 23, int(70 + 150 * min(1, max(0, (j / h - 0.35) / 0.4)))))
    img = img.copy(); img.alpha_composite(dk); return img
def lean(img):
    """the card's lean baked into the alpha: top edge shifted right by LEAN*h (both sides)"""
    w, h = img.size; o = LEAN * h; m = Image.new("L", (w * 4, h * 4), 0)
    ImageDraw.Draw(m).polygon([(o * 4, 0), (w * 4, 0), ((w - o) * 4, h * 4), (0, h * 4)], fill=255)
    img.putalpha(ImageChops.multiply(img.split()[3], m.resize((w, h), Image.LANCZOS))); return img
atlas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
for i, (n, b, t) in enumerate(BG):
    atlas.paste(lean(dim(b.resize((256, 384), Image.LANCZOS))), ((i % 4) * 256, (i // 4) * 384))
for i, a in enumerate(avatars): atlas.paste(a.resize((128, 128), Image.LANCZOS), (512 + (i % 4) * 128, 384 + (i // 4) * 128))
for i in range(6): atlas.paste(medal(kite, i, ST[i], None, helmet), (i * 128, 768))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiCard.png")
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
