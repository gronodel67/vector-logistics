# Vector Logistics — editable detail models

Original project work, generated in the connected Blender MCP (5.2.3 LTS), 2026-11-03. References: `docs/art/concepts/detail-pass-20261103/02…09`. These are real meshes used by Unity, not renders mapped onto primitives.

`vector-logistics-detail.blend` contains the complete authored scene with 44 models, all three LODs and a shared palette. LOD0 is visible; LOD1/2 are hidden in the source overview. Separate worker limbs retain their pivots. Nothing from the user's initial scene was removed or modified.

To regenerate through Blender MCP, execute `generate.py` using `exec(compile(path.read_text(), str(path), 'exec'), {'__file__':str(path)})`, restoring `bpy.context.window.scene` afterwards. The script creates a new named scene and writes only that scene and its dependencies to the project `.blend`. It never saves over the user's current file. No external geometry is downloaded.

Coordinates are metres, Unity Y-up / Z-front. Authoring converts them to Blender Z-up; export converts positions and normals back explicitly. `Assets/VectorLogistics/Art/DetailModels/*.json` retains triangle positions, normals, palette UVs, wind weights, part names and pivots. `DetailArtImporter.cs` produces stable Unity Mesh assets and LOD prefabs. Unity `ContentBuilder` fails if an export is absent; there is no fallback to the previous primitive set.

`manifest.json` pins each interchange file with SHA-256 and LOD triangle counts. `mesh-volume-check.json` checks closed primitive winding. `renders/` and `blender-overview.png` are source previews; actual player captures and performance are recorded separately in `docs/visual-pass/detail-pass-20261103/`.

Six tree silhouettes: umbrella-crown pine, dense spruce, airy larch, white-barked birch, narrow aspen, broad drooping willow. Flora: short/dry grass, clover, compound fern fronds, flowers, reeds and shrubs. Buildings and construction stages retain the simulation footprints. Truck mirror width is kept within the existing 1.7m lane separation; new meshes do not alter headway or traffic rules.
