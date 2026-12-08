# build_flags.py — bakes Assets/Resources/Ui/UiFlags.png: 512x512, 8x8 cells of 64x64, the flag (4:3, 64x48) at the top of its cell.
# Cell n = MenuProfile.Countries[n]. Flags: flag-icons (MIT, github.com/lipis/flag-icons); `npm pack flag-icons`, unpack, FLAGDIR=.../package/flags/4x3
import os, sys, io, cairosvg
from PIL import Image
NAMES = ["—", "Argentina", "Australia", "Austria", "Belgium", "Brazil", "Canada", "China", "Denmark", "Finland", "France",
 "Germany", "Great Britain", "Ireland", "Italy", "Japan", "Mexico", "Monaco", "Netherlands", "New Zealand", "Norway",
 "Poland", "Portugal", "South Africa", "Spain", "Sweden", "Switzerland", "Thailand", "United States",
 "India", "Indonesia", "Malaysia", "Singapore", "South Korea", "Vietnam", "Philippines", "Pakistan", "Bangladesh", "Sri Lanka", "Nepal",
 "United Arab Emirates", "Saudi Arabia", "Qatar", "Turkey", "Egypt", "Nigeria", "Kenya", "Chile", "Colombia", "Peru", "Czechia", "Hungary", "Greece", "Romania", "Ukraine"]
CODE = {"Argentina":"ar","Australia":"au","Austria":"at","Belgium":"be","Brazil":"br","Canada":"ca","China":"cn","Denmark":"dk","Finland":"fi","France":"fr",
 "Germany":"de","Great Britain":"gb","Ireland":"ie","Italy":"it","Japan":"jp","Mexico":"mx","Monaco":"mc","Netherlands":"nl","New Zealand":"nz","Norway":"no",
 "Poland":"pl","Portugal":"pt","South Africa":"za","Spain":"es","Sweden":"se","Switzerland":"ch","Thailand":"th","United States":"us","India":"in","Indonesia":"id",
 "Malaysia":"my","Singapore":"sg","South Korea":"kr","Vietnam":"vn","Philippines":"ph","Pakistan":"pk","Bangladesh":"bd","Sri Lanka":"lk","Nepal":"np",
 "United Arab Emirates":"ae","Saudi Arabia":"sa","Qatar":"qa","Turkey":"tr","Egypt":"eg","Nigeria":"ng","Kenya":"ke","Chile":"cl","Colombia":"co","Peru":"pe",
 "Czechia":"cz","Hungary":"hu","Greece":"gr","Romania":"ro","Ukraine":"ua"}
d = sys.argv[1]; out = sys.argv[2]
im = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
for n, name in enumerate(NAMES):
    if name not in CODE: continue
    png = cairosvg.svg2png(url=os.path.join(d, CODE[name] + ".svg"), output_width=128, output_height=96)
    f = Image.open(io.BytesIO(png)).convert("RGBA").resize((64, 48), Image.LANCZOS)
    im.paste(f, ((n % 8) * 64, (n // 8) * 64))
im.save(out)
