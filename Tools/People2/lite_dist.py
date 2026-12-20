# lite_dist.py: point-to-mesh distances for hero_lite.py (how far the lighter copy lies off LOD 0, which suit sits under a logo)
import numpy as np
from scipy.spatial import cKDTree
def pt_tri(p, a, b, c):
    # closest point distance from points p (n,3) to triangles a,b,c (n,3) each; returns signed dist along tri normal and abs dist
    ab=b-a; ac=c-a; ap=p-a
    d1=(ab*ap).sum(1); d2=(ac*ap).sum(1)
    bp=p-b; d3=(ab*bp).sum(1); d4=(ac*bp).sum(1)
    cp=p-c; d5=(ab*cp).sum(1); d6=(ac*cp).sum(1)
    va=d3*d6-d5*d4; vb=d5*d2-d1*d6; vc=d1*d4-d3*d2
    denom=va+vb+vc; denom=np.where(np.abs(denom)<1e-20,1e-20,denom)
    v=vb/denom; w=vc/denom
    q=a+ab*v[:,None]+ac*w[:,None]
    # clamp fallbacks
    inside=(va>=0)&(vb>=0)&(vc>=0)
    def seg(x,y):
        t=np.clip(((p-x)*(y-x)).sum(1)/np.maximum(1e-20,((y-x)**2).sum(1)),0,1); return x+(y-x)*t[:,None]
    qs=[seg(a,b),seg(b,c),seg(c,a)]
    ds=np.stack([np.linalg.norm(p-qq,axis=1) for qq in qs],1); k=ds.argmin(1)
    qo=np.choose(k[:,None].repeat(3,1).T, [qs[0].T,qs[1].T,qs[2].T]).T
    q=np.where(inside[:,None],q,qo)
    n=np.cross(ab,ac); n/=np.maximum(1e-20,np.linalg.norm(n,axis=1,keepdims=True))
    return ((p-q)*n).sum(1), np.linalg.norm(p-q,axis=1)
def surf_dist(Q, P, I, k=24):
    cen=P[I].mean(1); t=cKDTree(cen); _,ii=t.query(Q,k=k)
    best=np.full(len(Q),1e9); sgn=np.zeros(len(Q))
    for j in range(k):
        f=I[ii[:,j]]; s,d=pt_tri(Q,P[f[:,0]],P[f[:,1]],P[f[:,2]])
        m=d<best; best[m]=d[m]; sgn[m]=s[m]
    return sgn,best
def surf_dist_dir(Q, Nq, P, I, reach, k=24):
    """True where the surface (P, I) is within `reach` of Q along +Nq (a ray hit, Moller-Trumbore on the k nearest faces)"""
    cen=P[I].mean(1); t=cKDTree(cen); _,ii=t.query(Q+Nq*reach*0.5,k=k)
    hit=np.zeros(len(Q),bool)
    for j in range(k):
        f=I[ii[:,j]]; a,b,c=P[f[:,0]],P[f[:,1]],P[f[:,2]]
        e1=b-a; e2=c-a; pv=np.cross(Nq,e2); det=(e1*pv).sum(1); ok=np.abs(det)>1e-12; inv=1/np.where(ok,det,1)
        tv=Q-a; u=(tv*pv).sum(1)*inv; qv=np.cross(tv,e1); v=(Nq*qv).sum(1)*inv; tt=(e2*qv).sum(1)*inv
        hit|=ok&(u>=-1e-4)&(v>=-1e-4)&(u+v<=1+1e-4)&(tt>-0.001)&(tt<reach)
    return hit
def surf_cover(Q, P, I, reach, k=24):
    """True where the closest point of the surface (P, I) to Q is inside a triangle (not on an edge) within `reach`"""
    cen=P[I].mean(1); t=cKDTree(cen); _,ii=t.query(Q,k=k)
    best=np.full(len(Q),1e9); ins=np.zeros(len(Q),bool)
    for j in range(k):
        f=I[ii[:,j]]; a,b,c=P[f[:,0]],P[f[:,1]],P[f[:,2]]
        ab=b-a; ac=c-a; n=np.cross(ab,ac); nn=np.linalg.norm(n,axis=1,keepdims=True); n=n/np.maximum(nn,1e-20)
        d=((Q-a)*n).sum(1); q=Q-d[:,None]*n
        # barycentrics of the projection
        v0=ab; v1=ac; v2=q-a
        d00=(v0*v0).sum(1); d01=(v0*v1).sum(1); d11=(v1*v1).sum(1); d20=(v2*v0).sum(1); d21=(v2*v1).sum(1)
        den=d00*d11-d01*d01; den=np.where(np.abs(den)<1e-24,1e-24,den)
        v=(d11*d20-d01*d21)/den; w=(d00*d21-d01*d20)/den; u=1-v-w
        inside=(u>=0)&(v>=0)&(w>=0); dist=np.abs(d)
        m=inside&(dist<best); best[m]=dist[m]; ins[m]=True
    return ins&(best<reach)
