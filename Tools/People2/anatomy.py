# anatomy.py — the driver's extra rest-pose joints (PPL2 v3): 15 finger joints per hand (thumb, index, middle, ring, pinky x 3
# phalanges) and three twist joints per side (upper arm, forearm, thigh), positioned from the source skeleton's own bones
# (the new driver's 52 Mixamo bones: the 30 finger bones the 22-joint game skeleton merged into the hand come back).
# They are children of the game's joints with identity local rotation (their world orientation is their parent's rest one),
# so they do nothing until code poses them; no clip drives them. Convention for the twist joints (for the later animation
# code): the joint sits at mid-bone on the bone's axis; a vertex's weight on the bone moves to the twist joint by its
# distance along the bone (0 at the proximal end, 1 at the distal end): roll the twist joint by the distal bone's roll about
# the shared axis and the sleeve twists smoothly instead of pinching.
import numpy as np
from retarget import MIX

FINGERS = ['Thumb', 'Index', 'Middle', 'Ring', 'Pinky']
# side: (hand, upper arm, forearm, thigh, calf) game joint indices
SIDES = {'Left': (9, 7, 8, 14, 15), 'Right': (13, 11, 12, 18, 19)}
NJ = 22


def extra_joints(src, W22):
    """-> dict(list=[dict(name, parent, t, q, bind)], node_idx={source node: extra bone index}, twist=[(bone, bone_a, bone_b, idx)])"""
    M = src.M; out = []; node_idx = {}; twist = []
    for side, (hand, up, lo, th, calf) in SIDES.items():
        Rh = W22[hand][:3, :3]; ph = W22[hand][:3, 3]
        for f in FINGERS:
            prev = hand; prev_pos = ph
            for k in (1, 2, 3):
                name = f'{side}Hand{f}{k}'; node = M.byname[name]; pos = src.P2[node]
                R = W22[prev][:3, :3] if prev < NJ else Rh
                t = R.T @ (pos - prev_pos)
                Wx = np.eye(4); Wx[:3, :3] = Rh; Wx[:3, 3] = pos
                idx = NJ + len(out); node_idx[node] = idx
                out.append(dict(name=name, parent=prev, t=t, q=(0.0, 0.0, 0.0, 1.0), bind=np.linalg.inv(Wx)))
                prev = idx; prev_pos = pos
        for nm, bone, a, b in (('UpperTwist', up, up, lo), ('ForeTwist', lo, lo, hand), ('ThighTwist', th, th, calf)):
            pa = W22[a][:3, 3]; pb = W22[b][:3, 3]; mid = 0.5 * (pa + pb); R = W22[bone][:3, :3]
            Wx = np.eye(4); Wx[:3, :3] = R; Wx[:3, 3] = mid
            idx = NJ + len(out)
            out.append(dict(name=side + nm, parent=bone, t=R.T @ (mid - W22[bone][:3, 3]), q=(0.0, 0.0, 0.0, 1.0), bind=np.linalg.inv(Wx)))
            twist.append((bone, pa, pb, idx))
    return dict(list=out, node_idx=node_idx, twist=twist)


def weights_ext(src, J, Wt, P, ex):
    """game-joint weights with the finger bones kept (not merged into the hand) and the twist split: (n, 22 + extras)"""
    n = len(J); KW = np.zeros((n, NJ + len(ex['list'])))
    km = {}
    for k in range(J.shape[1]):
        for node in np.unique(J[:, k]):
            if node not in km: km[node] = ex['node_idx'].get(node, src.keep_of(node))
            sel = J[:, k] == node
            KW[sel, km[node]] += Wt[sel, k]
    KW /= np.maximum(KW.sum(1, keepdims=True), 1e-9)
    for bone, pa, pb, idx in ex['twist']:
        axis = pb - pa; t = np.clip(((P - pa) @ axis) / (axis @ axis), 0.0, 1.0)
        moved = KW[:, bone] * t; KW[:, bone] -= moved; KW[:, idx] += moved
    return KW


def pad(KW, nx):
    return np.concatenate([KW, np.zeros((len(KW), nx))], axis=1)
