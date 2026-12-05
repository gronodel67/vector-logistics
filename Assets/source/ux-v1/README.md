# Industrial diorama v2

Original procedural models exported with Blender 5.2.2 LTS. All twelve `.blend` sources are included. No game geometry, footprints, collision radii, generation rules or sea routes are changed by the visual alias layer.

Rebuild models and previews from the repository root:

```sh
blender --background --python assets/source/ux-v1/generate.py
python3 scripts/ux/export-images.py
node scripts/check-stage3-assets.mjs --ux --update
pnpm assets:check
python3 scripts/ux/contact-sheet.py
```

`generate.py` exports GLB and PNG preview sources. The postprocessor creates WebP delivery previews. The GLTF checker computes the exported triangle/material counts and validates SHA, bytes, nodes, footprint, origin, hull, license and source paths. Review changes before using `--update` on a new export.

The four PNGs in `illustrations/` were generated with the built-in Image Gen tool. Exact prompts are in `image-prompts.json`; provenance and source SHA-256 are in `provenance.json`. Hero, cooperative and market images become menu previews. The resource atlas becomes nine self-contained SVG containers with embedded WebP images; these are raster illustrations, not traced vector paths. Interface outline icons remain native SVG under `apps/client/src/ui/icons/`.

Inter is locally hosted under OFL-1.1. The original variable font is retained in `fonts/`. The delivery subset keeps Latin, Cyrillic, punctuation, currency and symbols with fontTools 4.60.1:

```sh
pyftsubset assets/source/ux-v1/fonts/inter-variable-original.woff2 --output-file=apps/client/public/assets/fonts/inter-variable.woff2 --flavor=woff2 --unicodes='U+0000-024F,U+0400-052F,U+2000-206F,U+20A0-20CF,U+2100-214F,U+2190-22FF' --layout-features='*'
```

Font license and source are shipped with the font. Contact sheets in `docs/ux/` are review candidates; recognition by five participants has not been claimed.
