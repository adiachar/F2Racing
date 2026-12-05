# from_editor.py — Adi's animation design (the editor's "Export JSON") -> the game.
#   python3 Tools/Anim/from_editor.py design.json [--gif preview.gif]
# Saves the design as Tools/Anim/designs/<name>.json (kept in the repo), rebuilds Assets/Resources/People2/anim.bytes
# (build_anim.py: every design becomes a clip of that name; "DWalk" replaces the walk) and renders the clip on the real
# driver mesh.
import argparse, json, os, shutil, sys
import numpy as np
import retarget_bvh as R, mocap_walk as M, editorlib as E

HERE = os.path.dirname(os.path.abspath(__file__))


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('design'); ap.add_argument('--gif'); ap.add_argument('--no-build', action='store_true')
    a = ap.parse_args()
    d = E.load(a.design); name = d['name']
    os.makedirs(os.path.join(HERE, 'designs'), exist_ok=True)
    dst = os.path.join(HERE, 'designs', name + '.json')
    if os.path.abspath(a.design) != os.path.abspath(dst): json.dump(d, open(dst, 'w'), indent=1)
    G = R.GameSkel(); c = E.design_clip(G, d)
    print('%s: %d frames @%g, %.2f s, speed %.2f m/s, stride %.2f m%s' % (name, len(c['q']), c['fps'], c['T'], c['stride'] / c['T'] if c['T'] else 0, c['stride'], ', feet planted' if d.get('plant') else ''))
    if d.get('plant') and d.get('loop', True) and c['stride'] > 0.3: c = M.ground_and_lock(G, c)
    if not a.no_build:
        import build_anim; build_anim.main()
    if a.gif:
        import walk_mesh_preview as WP
        WP.render_walks(a.gif, [(name, c)], cycles=3 if d.get('loop', True) else 1,
                        views=[('side', np.array([3.2, 1.1, 0.0]), 34), ('front 3/4', np.array([-1.9, 1.3, 2.7]), 34), ('back 3/4', np.array([1.9, 1.3, -2.7]), 34)])


if __name__ == '__main__':
    main()
