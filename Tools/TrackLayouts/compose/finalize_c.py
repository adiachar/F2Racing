"""finalize_c.py choices.json: render the chosen composed laps to /mnt/project-files/tracks/new-layouts/."""
import sys, json, glob, os
sys.path.insert(0, '/home/claude/tl'); sys.path.insert(0, '/home/claude/tl/compose')
import numpy as np, render
from gen import OLD
NAMES = {
 "marina": ("Riva Azzurra Street Circuit", "Porto Reale Street Circuit"),
 "greenwood": ("Sylvane Forest Circuit", "Ardennes Forest Circuit"),
 "parkside": ("Autodromo Verdano", "Autodromo del Parco"),
 "airfield": ("Wexmoor Airfield Circuit", "Old Airfield Circuit"),
 "thunderhills": ("Kaminari Hills Circuit", "Ise Bay Circuit"),
 "redhill": ("Bluestem Ridge Circuit", "Texas Hill Country Circuit"),
 "goldvalley": ("Arany Valley Ring", "Danube Valley Ring"),
 "redsun": ("Sol Roig Circuit", "Circuit del Valles"),
 "alpinering": ("Edelgrat Ring", "Styrian Alpine Ring"),
 "sanddunes": ("Duinwind Circuit", "North Sea Dunes Circuit"),
}
ORDER = ["marina", "greenwood", "parkside", "airfield", "thunderhills", "redhill", "goldvalley", "redsun", "alpinering", "sanddunes"]
ch = json.load(open(sys.argv[1]))
rows = []
for k, cid in enumerate(ORDER, 1):
    if cid not in ch: continue
    c = ch[cid]
    res = json.load(open(c['json']))
    cs = render.corners(res)
    hr = c.get('climb', 0)
    o = OLD[cid]; new, old = NAMES[cid]
    stats = "%.2f km (original %.2f)  |  %d corners (original %d)  |  AI lap %.1f s (original %.1f)  |  climb %.0f m" % (res['length'] / 1000, o[1] / 1000, len(cs), o[2], res['lap'], o[0], hr)
    path = os.environ.get("OUTDIR", "/mnt/project-files/tracks/new-layouts") + "/%02d-%s.png" % (k, cid)
    render.draw(cid, res, "%s  (replaces %s)" % (new, old), path, sub=c['sub'] + "\n" + stats)
    rows.append(dict(id=cid, new=new, old=old, sub=c['sub'], length=res['length'], lap=res['lap'], corners=len(cs), climb=hr, path=path))
    print(path)
json.dump(rows, open('/home/claude/tl/compose/final_c.json', 'w'), indent=1)
