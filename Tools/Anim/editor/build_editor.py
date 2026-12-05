# build_editor.py — editor.template.html + skeleton.json + presets/*.json -> index.html (one self-contained page)
#   python3 Tools/Anim/editor/build_editor.py [out.html]
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
LABELS = {'walk_hero': 'Walk: hero (the last one I made)', 'walk_neutral': 'Walk: natural, slow (100STYLE Neutral)',
          'walk_brisk': 'Walk: brisk (CMU 39_01)', 'walk_confident': 'Walk: confident (CMU 82_12)', 'stand': 'Empty: standing (for sit, clap, wave...)'}
def main(out):
    sk = open(os.path.join(HERE, 'skeleton.json')).read()
    pr = {}
    for k in LABELS:
        pr[k] = dict(label=LABELS[k], design=json.load(open(os.path.join(HERE, 'presets', k + '.json'))))
    html = open(os.path.join(HERE, 'editor.template.html')).read()
    html = html.replace('/*SKELETON*/', sk).replace('/*PRESETS*/', json.dumps(pr, separators=(',', ':')))
    open(out, 'w').write(html); print('wrote', out, len(html), 'bytes')
if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'index.html'))
