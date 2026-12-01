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
# ---- elbows: rings round the joint, strongest on the inner side of the bend
for s in 'lr':
    E=J['lowerarm_'+s]; U=nz(J['lowerarm_'+s]-J['upperarm_'+s]); Fd=nz(J['hand_'+s]-J['lowerarm_'+s])
    ax=nz(U+Fd); inner=nz(Fd-U-np.dot(Fd-U,ax)*ax)
    rel=P-E; sa=rel@ax; rd=rel-np.outer(sa,ax); rr=np.linalg.norm(rd,axis=1); rdn=rd/np.maximum(rr,1e-6)[:,None]
    near=rr<0.09
    wi=np.clip(0.5+0.5*(rdn@inner),0,1)**1.5
    side=np.cross(ax,inner); tilt=0.35*(rdn@side)*rr
    ph=two*(sa+tilt*0.25+0.016*fbm(P,14))/0.026
    am=np.clip(0.45+0.9*fbm(P,22),0,1)
    H+=near*0.0030*ridge(ph)*env(sa,0.065)*(0.2+0.8*wi)*am
    # loose diagonal folds down the forearm
    s2=(P-E)@Fd; rd2=(P-E)-np.outer(s2,Fd); a2=np.arctan2(rd2@side,rd2@inner)
    fa=(s2>0.03)&(s2<0.24)&(np.linalg.norm(rd2,axis=1)<0.08)
    H+=fa*0.0012*ridge(two*(s2*0.7+a2*0.025+0.006*fbm(P,15))/0.045)*env(s2-0.12,0.08)
# ---- knees: softer rings, more behind the knee
for s in 'lr':
    K=J['calf_'+s]; U=nz(J['calf_'+s]-J['thigh_'+s]); Fd=nz(JT['calf_'+s]-J['calf_'+s]); ax=nz(U+Fd)
    back=np.array([0,1.0,0]); back=nz(back-np.dot(back,ax)*ax)
    rel=P-K; sa=rel@ax; rd=rel-np.outer(sa,ax); rr=np.linalg.norm(rd,axis=1); rdn=rd/np.maximum(rr,1e-6)[:,None]
    near=(rr<0.12)&(np.sign(P[:,0])==(1 if s=='l' else -1))
    wb=np.clip(0.5+0.5*(rdn@back),0,1)
    ph=two*(sa+0.04*(rdn@np.array([1.0,0,0]))*rr*3+0.010*fbm(P,14))/0.03
    H+=near*0.0018*ridge(ph)*env(sa,0.07)*(0.35+0.65*wb)*np.clip(0.45+0.9*fbm(P,20),0,1)
# ---- ankles: the suit stacks over the boot tops
for s in 'lr':
    Fo=J['foot_'+s]; sel=(np.sign(P[:,0])==(1 if s=='l' else -1))&(P[:,2]<-0.55)
    z=P[:,2]-(Fo[2]+0.07)
    H+=sel*0.0024*ridge(two*(z+0.006*fbm(P,20))/0.022)*env(np.maximum(z,0),0.06)*(z>-0.03)
# ---- waist: the suit blouses over the belt line in loose horizontal folds, clumped round the body
torso=(np.abs(P[:,0])<0.24)&(P[:,2]>-0.05)&(P[:,2]<0.3)
zw=P[:,2]-0.128
clump=np.clip(0.55+0.6*fbm(P*np.array([1,1,0.2]),9),0,1)
H+=torso*0.0026*ridge(two*(zw+0.004*np.sin(two*np.arctan2(P[:,1],P[:,0])*1.5)+0.012*fbm(P,12))/0.032)*env(zw,0.055)*clump
# ---- crotch: radial drag folds from the crotch onto the inner thighs (front and back)
C=np.array([0,0.0,-0.075])
rel=P-C; rxz=np.sqrt(rel[:,0]**2+rel[:,2]**2)+1e-6; ang=np.arctan2(rel[:,2],np.abs(rel[:,0]))
cz=(rxz>0.02)&(rxz<0.17)&(P[:,2]<0.0)&(P[:,2]>-0.25)
H+=cz*0.0020*ridge(ang*7+0.6*fbm(P,12))*env(rxz-0.07,0.06)
# ---- armpits: radial folds fanning from the armpit over the chest, back and the sleeve underside
for s,sg in (('l',1),('r',-1)):
    Ap=np.array([sg*0.165,0.005,0.38])
    rel=P-Ap; r=np.linalg.norm(rel,axis=1)
    out=nz(np.array([sg*1.0,0,-0.3]))
    # angle round the armpit in the plane perpendicular to "out"
    e1=np.array([0,-1.0,0]); e2=np.cross(out,e1)
    ang=np.arctan2(rel@e2,rel@e1)
    near=(r>0.015)&(r<0.13)
    H+=near*0.0018*ridge(ang*6+0.8*fbm(P,12))*env(r-0.05,0.045)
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
# rib (stretch) panels under the arms: torso sides between armpit and waist
side=(np.abs(NRM[...,0])>0.55)&(np.abs(POS[...,0])>0.11)&(np.abs(POS[...,0])<0.22)&(POS[...,2]>0.14)&(POS[...,2]<0.36)&M
ribw=cv2.GaussianBlur(side.astype(np.float32),(0,0),3)
H2+=ribw*0.00025*np.sin(2*np.pi*POS[...,1]/0.007)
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
