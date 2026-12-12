#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiTeams.png: 512x512, 4x4 cells of 128 px, the team badges in white on transparent
(Tools/Logos/png/NN_<team>_badge.png, made by Tools/Logos/gen.py): cell = the team's index in Livery.Teams (0 Tavrin ..
10 Auriel), cell 11 = the player's own badge. The menus tint them (TeamCard.Badge, MenuTeams.cs). Needs: pip install pillow."""
import glob, os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
C = 128
S = 108   # the badge inside its cell: a 10 px margin, so a neighbour never bleeds in when the card is drawn small
atlas = Image.new("RGBA", (512, 512), (255, 255, 255, 0))
files = sorted(glob.glob(os.path.join(HERE, "../Logos/png/*_badge.png")))
assert len(files) == 12, files
for i, f in enumerate(files):
    im = Image.open(f).convert("RGBA").resize((S, S), Image.LANCZOS)
    a = im.split()[3]
    cell = Image.new("RGBA", (S, S), (255, 255, 255, 0)); cell.putalpha(a)   # pure white ink, the alpha as drawn
    atlas.paste(cell, ((i % 4) * C + (C - S) // 2, (i // 4) * C + (C - S) // 2))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiTeams.png")
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes:", ", ".join(os.path.basename(f)[:-10] for f in files))
