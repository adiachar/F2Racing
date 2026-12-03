# suit_normal.py — the race suit's detail normal map for the hero shader (People2Hero.shader): designed cloth folds
# (inner elbows, behind the knees, stacking over the boots, blousing over the belt line, drag folds from the crotch and
# fanning from the armpits), a soft overall undulation, pressed panel seams with a raised topstitch 3 mm in (from the
# albedo's red / black panel edges), proud sponsor patches and rib (stretch) panels under the arms. Everything is
# defined in 3D on the fitted suit and baked through its UV layout (a position map), so the folds run on across the UV
# islands. Output RGB: tangent-space normal xy (Unity: u right, v up) in rg, cavity (fold valleys, seam grooves) in b.
#   python3 suit_normal.py <in_dir: suit_uv_fit.obj, suit_albedo_game.png, anny_adi.npz> <out.png> [res=2048]
# (the cloth-sim route tried first — GarmentCode panels sewn and draped in Blender — gave random crumpling, not a suit)
import numpy as np, cv2, sys
from PIL import Image
IN, OUT = sys.argv[1], sys.argv[2]; R = int(sys.argv[3]) if len(sys.argv) > 3 else 2048

def posmap(src, R):
    Vs=[];VT=[];tri=[];tt=[]
    for l in open(src):
        t=l.split()
        if not t: continue
        if t[0]=='v': Vs.append([float(x) for x in t[1:4]])
        elif t[0]=='vt': VT.append([float(x) for x in t[1:3]])
        elif t[0]=='f':
            a=[x.split('/') for x in t[1:]]; f=[int(x[0])-1 for x in a]; g=[int(x[1])-1 for x in a]
            for k in range(1,len(f)-1): tri.append([f[0],f[k],f[k+1]]); tt.append([g[0],g[k],g[k+1]])
    Vs=np.array(Vs); VT=np.array(VT); tri=np.array(tri); tt=np.array(tt)
    fn=np.cross(Vs[tri[:,1]]-Vs[tri[:,0]],Vs[tri[:,2]]-Vs[tri[:,0]])
    vn=np.zeros_like(Vs)
    for k in range(3): np.add.at(vn,tri[:,k],fn)
    vn/=np.linalg.norm(vn,axis=1,keepdims=True)+1e-12
    POS=np.zeros((R,R,3),np.float32); NRM=np.zeros((R,R,3),np.float32); TAN=np.zeros((R,R,3),np.float32); BIT=np.zeros((R,R,3),np.float32)
    M=np.zeros((R,R),bool); FID=np.full((R,R),-1,np.int32)
    uvp=VT*[R,R]; uvp[:,1]=R-uvp[:,1]
    for fi,(t,u) in enumerate(zip(tri,tt)):
        p=uvp[u]
        # tangent frame of the triangle: dP/du (pixels, u right), dP/dv (v up = -row)
        e1=Vs[t[1]]-Vs[t[0]]; e2=Vs[t[2]]-Vs[t[0]]
        d1=p[1]-p[0]; d2=p[2]-p[0]; det=d1[0]*d2[1]-d2[0]*d1[1]
        if abs(det)<1e-12: continue
        dPdx=(e1*d2[1]-e2*d1[1])/det; dPdy=(e2*d1[0]-e1*d2[0])/det
        x0,y0=np.floor(p.min(0)).astype(int); x1,y1=np.ceil(p.max(0)).astype(int)+1
        x0=max(x0-1,0);y0=max(y0-1,0);x1=min(x1+1,R);y1=min(y1+1,R)
        xs,ys=np.meshgrid(np.arange(x0,x1)+0.5,np.arange(y0,y1)+0.5)
        d=(p[1,1]-p[2,1])*(p[0,0]-p[2,0])+(p[2,0]-p[1,0])*(p[0,1]-p[2,1])
        a=((p[1,1]-p[2,1])*(xs-p[2,0])+(p[2,0]-p[1,0])*(ys-p[2,1]))/d
        b=((p[2,1]-p[0,1])*(xs-p[2,0])+(p[0,0]-p[2,0])*(ys-p[2,1]))/d
        c=1-a-b; m=(a>=-0.03)&(b>=-0.03)&(c>=-0.03)
        if not m.any(): continue
        yy,xx=np.nonzero(m); yy=yy+y0; xx=xx+x0
        w=np.stack([a[m],b[m],c[m]],1)
        POS[yy,xx]=w@Vs[t]; NRM[yy,xx]=w@vn[t]; TAN[yy,xx]=dPdx; BIT[yy,xx]=-dPdy; M[yy,xx]=True; FID[yy,xx]=fi
    NRM/=np.linalg.norm(NRM,axis=2,keepdims=True)+1e-9
    return POS,NRM,TAN,BIT,M

POS,NRM,TAN,BIT,M=posmap(f'{IN}/suit_uv_fit.obj',R)
import numpy as np, cv2, sys
from PIL import Image
R=M.shape[0]
A=np.load(f'{IN}/anny_adi.npz',allow_pickle=True)
J={n:A['h'][i] for i,n in enumerate(A['names'])}; JT={n:A['t'][i] for i,n in enumerate(A['names'])}
P=POS[M]; N=NRM[M]; H=np.zeros(len(P))
def nz(v): return v/np.linalg.norm(v,axis=-1,keepdims=True)
rng=np.random.default_rng(7); G=rng.random((64,64,64)).astype(np.float32)
def vnoise(p,f):
    q=p*f+100.0; i=np.floor(q).astype(int); t=q-i; t=t*t*(3-2*t)
    out=0
    for dx in (0,1):
        for dy in (0,1):
            for dz in (0,1):
                w=(t[:,0] if dx else 1-t[:,0])*(t[:,1] if dy else 1-t[:,1])*(t[:,2] if dz else 1-t[:,2])
                out=out+w*G[(i[:,0]+dx)%64,(i[:,1]+dy)%64,(i[:,2]+dz)%64]
    return out*2-1
def fbm(p,f,o=3):
    s=0;a=1;n=0
    for k in range(o): s=s+a*vnoise(p,f*2**k); n+=a; a*=0.5
    return s/n
def ridge(ph):  # rounded crests, tighter valleys
    s=0.5+0.5*np.sin(ph); return s**1.6
def env(x,w): return np.exp(-(x/w)**2)
two=2*np.pi
# ---- wrinkles: individual folds laid on the cloth one by one, as an artist paints them (Adi: "very realistic", "match
# the reference"): each a lens-shaped crest (tapered at both ends, a little curved, a shallow valley either side) placed
# where a real suit creases on a standing driver: crowded at the inner elbows and above the cuffs, fanning from the
# armpits, blousing above the belt all round, dragging from the crotch to the inner thighs, round the knees, stacking
# over the boots, and a few long soft drape folds down the chest, back and legs. (The old version used regular sine
# rings round each joint: they read as CG ripples.)
from scipy.spatial import cKDTree
KT = cKDTree(P)
rs = np.random.default_rng(11)
def tang(d, n):
    d = d - np.dot(d, n) * n; return d / (np.linalg.norm(d) + 1e-9)
WAMP, WWID = 1.7, 1.25   # (overall: deeper and a little wider than first drawn, so they survive the game's 1.5 mm normal texels)
def fold(c, d, L, w, a, bend=0.0):
    """one fold at the surface point nearest c, running along d (3D, projected on the cloth) L long (half), w wide, a high"""
    global H
    k = KT.query(c)[1]; c = P[k]; n = N[k]; d = tang(np.asarray(d, float), n); e = np.cross(n, d)
    idx = np.array(KT.query_ball_point(c, L * 1.05), int)
    if len(idx) == 0: return
    r = P[idx] - c; ok = (np.abs(r @ n) < 0.3 * L + 0.006) & (N[idx] @ n > 0.25); idx = idx[ok]; r = r[ok]
    u = r @ d; v = r @ e - bend * u * u / L; w = w * WWID
    t = np.clip(1 - (u / L) ** 2, 0, 1) ** 2
    prof = np.exp(-(v / w) ** 2) - 0.3 * np.exp(-(v / (2.2 * w)) ** 2)
    H[idx] += WAMP * a * t * prof
def rnd(a, b): return rs.uniform(a, b)
def around(ax, rad, ang):
    """the direction round a limb (axis ax) at a point whose radial direction is rad, turned ang rad towards the axis"""
    c = np.cross(ax, rad); c /= np.linalg.norm(c) + 1e-9; return c * np.cos(ang) + ax * np.sin(ang)
def ring_pt(c0, ax, ang, r=0.2):
    e1 = tang(np.array([0, -1.0, 0]) if abs(ax[1]) < 0.9 else np.array([1.0, 0, 0]), ax); e2 = np.cross(ax, e1)
    rad = e1 * np.cos(ang) + e2 * np.sin(ang); return c0 + rad * r, rad
for s, sg in (('l', 1.0), ('r', -1.0)):
    Ua, Ea, Wa = J['upperarm_' + s], J['lowerarm_' + s], J['hand_' + s]
    up_ax = nz(Ea - Ua); fo_ax = nz(Wa - Ea)
    inner = nz((fo_ax - up_ax) - np.dot(fo_ax - up_ax, nz(up_ax + fo_ax)) * nz(up_ax + fo_ax))
    ax = nz(up_ax + fo_ax)
    # inner elbow: a crowd of short folds across the arm, the bend's side
    for _ in range(16):
        ang = rnd(-1.6, 1.6); e1 = inner; e2 = np.cross(ax, e1); rad = e1 * np.cos(ang) + e2 * np.sin(ang)
        c = Ea + ax * rnd(-0.045, 0.045) + rad * 0.2
        fold(c, around(ax, rad, rnd(-0.45, 0.45)), rnd(0.02, 0.045), rnd(0.0035, 0.006), rnd(0.0016, 0.0030) * (1.2 - 0.4 * abs(ang) / 1.6), rnd(-0.4, 0.4))
    # the outer elbow: a few soft ones
    for _ in range(4):
        ang = rnd(2.4, 3.9); e1 = inner; e2 = np.cross(ax, e1); rad = e1 * np.cos(ang) + e2 * np.sin(ang)
        fold(Ea + ax * rnd(-0.03, 0.03) + rad * 0.2, around(ax, rad, rnd(-0.3, 0.3)), rnd(0.02, 0.035), 0.005, rnd(0.0008, 0.0014), rnd(-0.3, 0.3))
    # the sleeve stacking a little above the cuff
    for _ in range(10):
        c, rad = ring_pt(Wa - fo_ax * rnd(0.035, 0.10), fo_ax, rnd(0, 2 * np.pi))
        fold(c, around(fo_ax, rad, rnd(-0.5, 0.5)), rnd(0.018, 0.035), rnd(0.003, 0.005), rnd(0.0012, 0.0022), rnd(-0.5, 0.5))
    # forearm: a few long diagonal twists
    for _ in range(4):
        c, rad = ring_pt(Ea + fo_ax * rnd(0.06, 0.16), fo_ax, rnd(0, 2 * np.pi))
        fold(c, around(fo_ax, rad, rnd(0.5, 0.9) * rs.choice([-1, 1])), rnd(0.04, 0.07), 0.006, rnd(0.0008, 0.0014), rnd(-0.2, 0.2))
    # armpit: folds fanning from the armpit over the front and back of the upper arm and onto the chest / back
    Ap = np.array([sg * 0.165, 0.0, 0.40])
    for _ in range(14):
        side = rs.choice([-1.0, 1.0])                                   # front (-y) or back
        c = Ua + up_ax * rnd(0.03, 0.10) + np.array([0, side * 0.2, 0])
        dvec = (c - Ap); dvec = nz(dvec - up_ax * np.dot(dvec, up_ax) * 0.4)
        fold(c, around(up_ax, np.array([0, side, 0.0]), rnd(-0.9, -0.3)), rnd(0.025, 0.05), rnd(0.004, 0.007), rnd(0.0012, 0.0024), rnd(-0.4, 0.4))
    for _ in range(6):
        side = rs.choice([-1.0, 1.0])
        c = np.array([sg * rnd(0.10, 0.15), side * 0.3, rnd(0.33, 0.42)])
        fold(c, nz(np.array([sg * 1.0, 0, rnd(0.2, 0.9)])), rnd(0.03, 0.06), rnd(0.005, 0.008), rnd(0.0010, 0.0018), rnd(-0.3, 0.3))
    # knees: folds round the leg, deeper behind
    Kj, Fj = J['calf_' + s], J['foot_' + s]; lg = nz(Fj - Kj); th = nz(Kj - J['thigh_' + s])
    for _ in range(14):
        ang = rnd(0, 2 * np.pi); c, rad = ring_pt(Kj + lg * rnd(-0.06, 0.06), lg, ang)
        back = max(rad[1], 0.0)
        fold(c, around(lg, rad, rnd(-0.4, 0.4)), rnd(0.025, 0.05), rnd(0.004, 0.007), rnd(0.0008, 0.0016) * (1 + 1.2 * back), rnd(-0.4, 0.4))
    # long drape folds down the thigh and the shin (a straight-hanging trouser leg)
    for _ in range(7):
        base = J['thigh_' + s] if rs.random() < 0.4 else Kj; axl = th if base is J['thigh_' + s] else lg
        c, rad = ring_pt(base + axl * rnd(0.10, 0.28), axl, rnd(-2.0, 2.0))
        fold(c, axl + np.cross(axl, rad) * rnd(-0.2, 0.2), rnd(0.07, 0.13), rnd(0.006, 0.010), rnd(0.0008, 0.0015), rnd(-0.15, 0.15))
    # stacking over the boot tops: irregular rings
    for _ in range(14):
        c, rad = ring_pt(Fj + np.array([0, 0, rnd(0.035, 0.11)]), np.array([0, 0, 1.0]), rnd(0, 2 * np.pi))
        fold(c, around(np.array([0, 0, 1.0]), rad, rnd(-0.35, 0.35)), rnd(0.025, 0.05), rnd(0.004, 0.006), rnd(0.0014, 0.0026), rnd(-0.5, 0.5))
    # crotch: drag folds from the crotch out onto the inner thigh, front and back
    for _ in range(6):
        side = rs.choice([-1.0, 1.0]); c = np.array([sg * rnd(0.03, 0.09), side * 0.3, rnd(-0.16, -0.04)])
        fold(c, nz(np.array([sg * 1.0, 0, rnd(-1.3, -0.5)])), rnd(0.035, 0.07), rnd(0.005, 0.008), rnd(0.0012, 0.0022), rnd(-0.3, 0.3))
# above the belt: the suit blouses in short horizontal folds all the way round
for _ in range(40):
    a_ = rnd(0, 2 * np.pi); c = np.array([0.3 * np.cos(a_), 0.3 * np.sin(a_), rnd(0.112, 0.165)])
    rad = nz(np.array([np.cos(a_), np.sin(a_), 0.0]))
    fold(c, around(np.array([0, 0, 1.0]), rad, rnd(-0.25, 0.25)), rnd(0.02, 0.05), rnd(0.004, 0.007), rnd(0.0012, 0.0026), rnd(-0.5, 0.5))
# below the belt: a few softer ones
for _ in range(14):
    a_ = rnd(0, 2 * np.pi); c = np.array([0.3 * np.cos(a_), 0.3 * np.sin(a_), rnd(0.00, 0.06)])
    rad = nz(np.array([np.cos(a_), np.sin(a_), 0.0]))
    fold(c, around(np.array([0, 0, 1.0]), rad, rnd(-0.3, 0.3)), rnd(0.02, 0.04), 0.005, rnd(0.0008, 0.0014), rnd(-0.4, 0.4))
# chest and back: a few long soft drape folds from the shoulders towards the belt's middle
for side in (-1.0, 1.0):
    for _ in range(5):
        sg = rs.choice([-1.0, 1.0]); x0 = sg * rnd(0.05, 0.13); z0 = rnd(0.18, 0.34)
        c = np.array([x0, side * 0.3, z0])
        fold(c, nz(np.array([-sg * rnd(0.3, 0.7), 0, -1.0])), rnd(0.06, 0.11), rnd(0.008, 0.012), rnd(0.0007, 0.0013), rnd(-0.15, 0.15))
H = 0.0045 * np.tanh(H / 0.0045)   # (where folds cross they do not stack into a ridge)
print('wrinkles: range mm', 1000 * H.min(), 1000 * H.max())
# ---- soft overall undulation of the cloth (no garment is a perfect shell)
H+=0.0004*fbm(P,9,3)+0.0002*fbm(P,40,2)
Hf=np.zeros((R,R),np.float32); Hf[M]=H
print('folds range mm',1000*H.min(),1000*H.max())
H=Hf
import os
if os.path.exists(f'{IN}/suit_lines.png'):
    # (suit_paint.py's design: r = seam grooves, g = piping cords, b = the belt strap)
    LN=np.asarray(Image.open(f'{IN}/suit_lines.png').convert('RGB').resize((R,R),Image.LANCZOS),np.float32)/255
    gr,cd,bt=LN[...,0],LN[...,1],LN[...,2]
    cdb=cv2.GaussianBlur(cd,(0,0),0.9); btb=cv2.GaussianBlur(bt,(0,0),1.6)
    H2=H*(1-0.85*btb)-0.00045*gr+0.0005*cdb+0.0011*btb
    tex=1000*np.median(np.linalg.norm(TAN[M],axis=1))
else:
    alb=np.asarray(Image.open(f'{IN}/suit_albedo_game.png').convert('RGB').resize((R,R),Image.LANCZOS),np.float32)/255
    r,g,b=alb[...,0],alb[...,1],alb[...,2]; lum=0.3*r+0.6*g+0.1*b
    red=(r>0.35)&(g<0.25)&(b<0.25); black=lum<0.12
    patch=M&~red&~black
    cls=np.where(red,0,np.where(black,1,2)).astype(np.uint8)
    # class boundaries inside the islands
    bd=np.zeros((R,R),bool)
    for dy,dx in ((0,1),(1,0)):
        a=cls; b2=np.roll(cls,(-dy,-dx),(0,1)); mm=M&np.roll(M,(-dy,-dx),(0,1))
        e=(a!=b2)&mm; bd|=e; bd|=np.roll(e,(dy,dx),(0,1))
    dist=cv2.distanceTransform((~bd).astype(np.uint8),cv2.DIST_L2,3)
    tex=1000*np.median(np.linalg.norm(TAN[M],axis=1))   # mm per texel
    dmm=dist*tex
    # panel seams (red/black trim lines): a pressed groove and a raised topstitch 3 mm in, both sides
    rb=np.zeros((R,R),bool)
    for dy,dx in ((0,1),(1,0)):
        a=cls; b2=np.roll(cls,(-dy,-dx),(0,1)); mm=M&np.roll(M,(-dy,-dx),(0,1))
        e=((a==0)&(b2==1)|(a==1)&(b2==0))&mm; rb|=e; rb|=np.roll(e,(dy,dx),(0,1))
    dseam=cv2.distanceTransform((~rb).astype(np.uint8),cv2.DIST_L2,3)*tex
    P=POS
    dash=0.5+0.5*np.sin(2*np.pi*(P[...,0]+P[...,1]*0.7+P[...,2]*1.3)/0.004)
    seam=-0.00045*np.exp(-(dseam/1.0)**2)+0.00018*np.exp(-((dseam-3.2)/0.7)**2)*(0.6+0.4*dash)
    seam*=(dseam<6)
    # patches: embroidered / printed badges stand a little proud, a soft edge
    pm=patch.astype(np.float32); pm=cv2.GaussianBlur(pm,(0,0),0.8)
    H2=H+seam+0.00022*pm
H2[~M]=0
# gradient per texel, only between texels of the same island (both in M)
def deriv(Hh,axis):
    f=np.roll(Hh,-1,axis); b=np.roll(Hh,1,axis); mf=np.roll(M,-1,axis); mb=np.roll(M,1,axis)
    g=np.where(mf&mb,(f-b)/2,np.where(mf,f-Hh,np.where(mb,Hh-b,0)))
    return g
hx=deriv(H2,1); hy=deriv(H2,0)
tl=np.linalg.norm(TAN,axis=2)+1e-9; bl=np.linalg.norm(BIT,axis=2)+1e-9
dt=hx/tl; db=-hy/bl     # slope along T (u right) and B (v up = -row)
n=np.stack([-dt,-db,np.ones_like(dt)],-1); n/=np.linalg.norm(n,axis=2,keepdims=True)
# cavity: valleys of the folds, seam grooves darker
lo=cv2.GaussianBlur(H2,(0,0),6); cav=np.clip(1+(H2-lo)*350,0.55,1.0)
lo2=cv2.GaussianBlur(H2,(0,0),20); cav*=np.clip(1+(H2-lo2)*120,0.7,1.0)
out=np.zeros((R,R,3),np.float32); out[...,0]=n[...,0]*0.5+0.5; out[...,1]=n[...,1]*0.5+0.5; out[...,2]=cav
out[~M]=(0.5,0.5,1.0)
# bleed into the gutters
cov=M.copy(); img=out.copy()
for _ in range(8):
    k=np.ones((3,3),np.float32)
    s=cv2.filter2D(img*cov[...,None],-1,k,borderType=cv2.BORDER_CONSTANT); c=cv2.filter2D(cov.astype(np.float32),-1,k,borderType=cv2.BORDER_CONSTANT)
    new=(~cov)&(c>0); img[new]=s[new]/c[new][:,None]; cov|=new
Image.fromarray((np.clip(img,0,1)*255+0.5).astype(np.uint8)).save(OUT)
print('texel mm',tex,'->',OUT)
