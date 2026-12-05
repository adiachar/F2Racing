# Tools/Trees — the card trees, rendered from grown 3D trees

The card trees (every tree beyond the real-model range, and every tree on Low; `EnvTex.Foliage`, 16 cells of a
2048 x 2048 atlas) were painted at load from leaf clusters. They now come from real 3D trees, grown here and
path-traced in Blender, and shipped as `Assets/Resources/Textures/treecards.bytes`. Same format, same meshes,
same shader: **no cost per frame on any level** (the atlas is 2.8 MB more memory for the second / third shapes). Without the file the game paints the old cards (`EnvTex.PaintCards`); shot param `treecards=0` forces
the painted ones for A/B.

| card | tree | leaves |
|---|---|---|
| Spruce | Norway spruce: whorls of near-level branches, hanging twig curtains, narrow spire | EZ-Tree spruce twig |
| Broadleaf | round park tree (lime / maple) | aspen sprays turned summer green ("lime") |
| Pine | umbrella pine: bare leaning trunk, wide flat crown | needle tufts drawn by `prep_textures.py` |
| Palm | Canary / date palm: ringed curved trunk, 34 arching pinnate fronds | frond drawn by `prep_textures.py` |
| Oak | spreading oak / plane: short trunk, heavy limbs, wide crown (also the scrub card's top) | EZ-Tree oak sprays |
| Poplar | Lombardy poplar | "lime" |
| Grove, Grove2 | 24 m of forest edge: tall crowns (Grove2 with two poplars), a middle row, bushes to the ground | "lime" |
| Spruce2, Spruce3, Broadleaf2, Broadleaf3, Oak2, Pine2, Palm2, Poplar2 | the same species grown again (other seed, a little other build: younger / older spruce, wider / slimmer park tree) | as their species |

`EnvTex.Variant` gives each tree, and each crossed card of a tree, one of its species' shapes by a hash of the
tree's foot (not the random stream: placement is unchanged), so neighbours never repeat one silhouette.

## Run

```bash
pip install bpy                     # Blender as a Python module (5.3 tested), in a venv; numpy comes with it
# EZ-Tree's assets (MIT): the npm package @dgreenheck/ez-tree, src/lib/assets/leaves/*.png and bark/*_color_1k.jpg
python3 -I Tools/Trees/prep_textures.py <ez-tree assets dir> /tmp/trees/tex
python Tools/Trees/render_cards.py /tmp/trees/tex /tmp/trees/final --px 1024 --samples 96   # ~25 min on 4 cores
python3 -I Tools/Trees/pack_cards.py /tmp/trees/final Tools/Trees/old_means.txt Assets/Resources/Textures/treecards.bytes /tmp/trees/atlas.png
```

- `grow.py`: our own generator (numpy): trunk and up to three branch levels as tapered tubes grown section by
  section (random bend, growth force up or down), children spread or in whorls, length profiles (cone, dome),
  leaf sprays on crossed quads. The idea follows EZ-Tree's; no third-party code runs.
- `render_cards.py`: species parameters, Cycles (sky dome + high sun on the viewer's side, leaf translucency,
  per-spray shade and hue jitter), orthographic, each tree fitted to its card box as `Environment.EmitTree` draws it
  (spruce 7.2 x 15, park tree 8.8 x 10, umbrella pine 9.5 x 9.6, palm 8.4 x 9.4, oak 10.6 x 9.2, poplar 4.4 x 12.5,
  groves 24 x 20 m), foot at the bottom centre.
- `pack_cards.py`: squashes each render into its 512 px cell (premultiplied filtering), and matches the leaves' mean
  colour per channel to the painted card's (`old_means.txt`, the painted cards' `EnvTex.CardLeaf`: their painting
  code compiled offline with .NET and stubbed Unity types), so every circuit's tint gives the same colours as before.
  Writes "F2TC" + JPEG colour + PNG alpha (~1 MB).

Keep the shapes close to the old cards' (crown height and width in the box): RoadShadow (dappled tree shadows)
and LightBake (crowns in the roof map) use fixed crown profiles per card kind.

## Cores (the solid middles: fill rate)

```bash
python3 -I Tools/Trees/cores.py Assets/Resources/Textures/treecards.bytes Assets/Resources/Textures/treecores.bytes
```

Re-run it whenever `treecards.bytes` changes (the game checks the cores belong to that atlas and drops them if not).
For each card (and its crown-only set) it fits one six-cornered polygon inside the leaves that the alpha test keeps
whole on mips 1 to 4. `TreeCores.cs` / `TreeCore.shader` draw those polygons in the opaque queue before the cards:
the GPU then skips the trees, bands and ground behind a tree's middle (an alpha-tested card alone can't hide them
before its leaf shader runs). Same picture; shot param `cores=0` for A/B, `cores=show` draws them in magenta.
Share of the kept leaves: groves ~47%, park trees / oaks / pines 25-33%, spruces / poplars 10-20%, palms none.

Credits: leaf cut-outs and bark maps from EZ-Tree (https://github.com/dgreenheck/ez-tree, MIT, Copyright (c) 2024
Daniel Greenheck); its bark maps come from Poly Haven (bark_brown_02, CC0) and texturecan (pine, CC0).
