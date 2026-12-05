# usage: cmp_masked.py base1 base2 test
# The same build shot twice differs where things move with time (swaying trees, crowd, clouds): that is the noise mask
# (base1 vs base2, threshold 8, grown by 4 px). A change passes when test vs base1 differs (threshold 8) in under 0.1% of
# the pixels outside that mask, for every shot.
import sys, os
from PIL import Image, ImageChops, ImageFilter
b1, b2, t = sys.argv[1:4]
worst = 0.0; bad = 0
for dp, _, fs in os.walk(b1):
    for f in sorted(fs):
        if not f.endswith('.png') or f == 'contact_sheet.png': continue
        rel = os.path.relpath(os.path.join(dp, f), b1)
        p2, pt = os.path.join(b2, rel), os.path.join(t, rel)
        if not os.path.exists(pt): print(f'{rel:40s} MISSING in test'); bad += 1; continue
        a = Image.open(os.path.join(dp, f)).convert('RGB')
        noise = ImageChops.difference(a, Image.open(p2).convert('RGB')).convert('L').point(lambda v: 255 if v > 8 else 0) if os.path.exists(p2) else Image.new('L', a.size, 0)
        noise = noise.filter(ImageFilter.MaxFilter(9))
        d = ImageChops.difference(a, Image.open(pt).convert('RGB')).convert('L').point(lambda v: 255 if v > 8 else 0)
        outside = ImageChops.subtract(d, noise)
        n_all = sum(1 for v in d.get_flattened_data() if v) if hasattr(d, 'get_flattened_data') else sum(1 for v in d.getdata() if v)
        n_out = sum(1 for v in (outside.get_flattened_data() if hasattr(outside, 'get_flattened_data') else outside.getdata()) if v)
        frac = n_out / (a.size[0] * a.size[1])
        worst = max(worst, frac)
        ok = frac < 0.001
        if not ok: bad += 1
        print(f'{rel:40s} differing {n_all:7d} px, outside the noise mask {n_out:6d} px ({frac*100:.3f}%) {"ok" if ok else "FAIL"}' + (f' bbox {outside.getbbox()}' if not ok else ''))
print('SHOTS', 'PASS' if bad == 0 else 'FAIL', f'(worst {worst*100:.3f}% outside the noise mask)')
sys.exit(0 if bad == 0 else 1)
