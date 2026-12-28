# Kraken materials

## Painted on the mesh — 1 November 2026

The Kraken was rebuilt as a creature out of the old sea charts, on real giant-octopus anatomy, and
its materials are now painted onto the model instead of tiled from an atlas.

`tools/generate-kraken.py` gives every face its own place in five textures (skin, underside, sucker,
beak, eye), at about 24 texels per block on the hide and 36 on the suckers, roughly the density of
the game's own 1.22 animals. The eight arms are twins in pairs: arms of the same parity share one
layout. The shape's UV space is 2048 units square; each PNG maps onto that space at its own size.

The textures were painted in TextureCraft on the shape exported from Blender as glTF. It baked
ambient occlusion, curvature, thickness and world normals from the mesh, and these layers sit on top of them:

- **Hide:** soft cloud mottling in oxblood and brick over a darker tone field, freckles and a fine
  grain. It is shaded darker on the back and paler on every down-facing surface, and
  darkened by the baked occlusion in every fold and crease.
- **Rust wounds:** crusted scabs split by molten fissures, projected as decals on the mantle and
  arms. Their orange pixels are what the rust pulse shader makes breathe.
- **Sucker wells:** they smoulder orange too, so the pulse runs through every cup.
- **Small parts:** the eye's ringed gold iris and bar pupil, the ridged sucker rims and the beak's
  amber-to-black chitin are pixel art drawn onto their faces' places in the layout.

The layout and the paint are a pair: the generator writes the UVs, the PNGs were painted on them.
Changing the geometry moves the UVs, and the textures then have to be painted again. Re-running the
generator on unchanged geometry keeps the layout.

## Vintage resolution revision — 31 October 2026 (0.2.1)

User direction: the Kraken textures are too high resolution and need a more
Vintage Story appearance. This supersedes the earlier full-resolution material
choice below, while keeping the rust identity, geometry and emission behaviour.

The built-in ImageGen tool edited the original atlas into coarse pixel clusters.
The selected output is retained as `kraken-vintage-atlas.png` (1536×1024, RGB).
`tools/kraken_materials.py` crops its five 512px source tiles, area-averages each
to **64×64**, then uses median-cut quantization to **24 colours per material**,
without dithering. Runtime PNGs are opaque RGB. These are actual 64px textures,
not 512px files with a pixelation filter. No generation service is used at runtime
or when regenerating the assets locally.

The model's declared dimensions are 64×64. All former UV coordinates are divided
by eight: skin/underside crops are 48px with 4px offsets; other materials use the
full 64px tile. Geometry, face rotations, animation data and glow flags are
unchanged. The documentation renderer samples the new textures with nearest
neighbour projection, including a mask sized from the actual skin texture.
The original `kraken-corruption-atlas.png`, previous release ZIPs and a separate
pre-edit backup remain preserved. The 0.2.1 verification is in Git history (tag `archive/docs-2026-11-29`).

### Final edit prompt (built-in ImageGen)

Use case: style-transfer. Asset type: production material atlas for an existing Vintage Story Kraken mod. Edit the supplied atlas into visibly low-resolution pixel art appropriate to Vintage Story. Preserve the exact 3-column by 2-row grid of equal square tiles, no gutters. Keep the same material identity and muted palette in every tile: top-left charcoal hide with burnt-orange rust islands and near-black cracks; top-middle decayed gray-brown underside with broad sinewy marks; top-right tarnished ochre and gray sucker-rim material; bottom-left darkest blackened beak with sparse orange chips; bottom-middle amber/orange glowing iris material with sparse pale yellow flecks, no pupil since it is separate geometry; bottom-right alternate rusted hide. Replace all fine grain, photographic pits and wispy detail with large deliberate angular pixel clusters, stepped cracks, grouped highlights and simple shading. Each tile must read like an actual 64x64 pixel-art texture enlarged by nearest-neighbor to its tile size. Hard square pixels; restrained roughly 16-24 colors per material; no dithering or tiny speckle. Tiles fill edge to edge as flat orthographic swatches. Preserve relative brightness so skin remains dark and orange markings remain readable; underside ashen and sucker material lighter, beak darkest and eye brightest. No objects, baked reflections, gradients, text, borders, labels, transparency or watermark. Output one landscape 1536x1024 atlas with the exact original tile layout.

## Historical high-detail materials — 17 October 2026 (0.1.8–0.2.0)

Created with the built-in ImageGen tool. The user requested a Kraken spawned from
the Rust world, with the existing 3D shape preserved, rusty corrupted surfaces,
glowing eyes for night visibility, and detailed textures appropriate to its size.

`kraken-corruption-atlas.png` is the retained 1536×1024 source. The 3×2 grid has
512×512 cells: skin, underside, sucker across the first row; beak, eye and an
unused alternative skin across the second. The generator performs lossless tile
extraction into the five existing material paths. No runtime texture-generation
dependency is required. The source atlas is not bundled in the mod ZIP.

The generated source has more fine surface detail than the original pixel-art
request below. Its full 512px tiles were retained following the user's request
for detailed surfaces on this large creature. The unchanged cuboid geometry,
dark eye pupils, named joints and all eight animations come from the existing
model. Skin/underside faces use stable 384px crops and quarter-turn rotations;
the eyes use native face `glow: 224`.

Version 0.1.9 keeps these diffuse textures unchanged. Skin faces now carry a native
`glow: 1` marker (under 0.4% brightness without the extension). The client shader
recognizes those marked Kraken faces, masks the orange diffuse pixels and applies
a faint 8–22% emission floor over a smooth eight-second cycle. The eyes stay steady.
This is a shader effect, with no additional image-generation call or geometry.

## Final generation prompt

Use case: stylized-concept. Asset type: production diffuse texture atlas for a low-poly Vintage Story corrupted Kraken from the Rust world. Create ONE 1536x1024 opaque image consisting of exactly a 3-column by 2-row grid of six square 512x512 material tiles, with no gutters, no labels, no text, no borders. All tiles are flat orthographic surface material swatches filling their tile edge to edge, no objects or lighting gradients. Chunky hand-painted pixel-art clusters, crisp low-resolution 64x64 pixel logic enlarged to each tile, muted earthy game palette, readable coarse corrosion, not photographic micro-noise. TOP LEFT: charcoal gray corrupted leathery skin fused with dark iron, irregular large burnt-orange and ochre flaky rust islands covering roughly 40%, branching nearly-black deep cracks, scattered pits. TOP MIDDLE: decayed ashen gray-brown underside flesh with sinewy cracked fibers, dark lesions and rust staining, slightly lighter than skin. TOP RIGHT: corroded sucker-rim material, tarnished ochre bone/iron, chalky gray edges, rust pitting, sufficient contrast against dark underside; material field, no literal cup. BOTTOM LEFT: blackened iron beak material with angular charcoal ridges and sparse small orange corrosion chips, darkest of all. BOTTOM MIDDLE: luminous molten amber eye iris material field, predominantly saturated orange gold with several pale yellow hot flecks and faint branching darker amber fibers; no pupil, no eyeball, no round outline, must fill the whole tile as texture since pupil is separate geometry. BOTTOM RIGHT: repeat top-left skin with alternate rust-island pattern. No neon green, purple, gears, bolts, machinery, recognizable objects, cast shadows, baked reflections, vignette, watermark.
