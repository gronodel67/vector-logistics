"""Prepare a Tripo GLB for the private Ultra catalog with the pinned Blender CLI."""

import argparse
import json
import math
import sys
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector


def packed_image(name, output):
    image = next(item for item in bpy.data.images if item.name.startswith(name) and item.packed_file)
    data = bytes(image.packed_file.data)
    suffix = ".png" if data.startswith(b"\x89PNG") else ".jpg" if data.startswith(b"\xff\xd8") else None
    if suffix is None:
        raise ValueError(f"Unsupported packed image {image.name}")
    output.with_suffix(suffix).write_bytes(data)
    return image


def derived_map(values, size, output, is_data=True):
    image = bpy.data.images.new(output.stem, *size, alpha=True, is_data=is_data)
    image.pixels.foreach_set(values.ravel())
    image.file_format = "PNG"
    image.filepath_raw = str(output)
    image.save()


def find_bsdf_image(material, socket_name):
    if not material or not material.use_nodes:
        return None
    bsdf = next((n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if not bsdf or socket_name not in bsdf.inputs:
        return None
    seen, queue = set(), [bsdf.inputs[socket_name]]
    while queue:
        inp = queue.pop(0)
        if not inp or not inp.is_linked:
            continue
        node = inp.links[0].from_node
        if node in seen:
            continue
        seen.add(node)
        if node.type == "TEX_IMAGE" and node.image:
            return node.image
        queue.extend(node.inputs)
    return None


def sample_image_tile(image, inner, srgb, default_rgba):
    if image is None:
        return np.broadcast_to(np.array(default_rgba, dtype=np.float32), (inner, inner, 4)).copy()
    clone = image.copy()
    try:
        clone.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        if tuple(clone.size) != (inner, inner):
            clone.scale(inner, inner)
        raw = np.empty(inner * inner * 4, dtype=np.float32)
        clone.pixels.foreach_get(raw)
        return raw.reshape(inner, inner, 4)
    finally:
        bpy.data.images.remove(clone)


def pad_tile(tile, pad):
    h, w, c = tile.shape
    out = np.empty((h + 2 * pad, w + 2 * pad, c), dtype=np.float32)
    out[pad:pad + h, pad:pad + w] = tile
    out[:pad, pad:pad + w] = tile[:1, :]
    out[pad + h:, pad:pad + w] = tile[-1:, :]
    out[:, :pad] = out[:, pad:pad + 1]
    out[:, pad + w:] = out[:, pad + w - 1:pad + w]
    return out


def export_combined_textures(meshes, folder, options):
    used = []
    index_by_mat = {}
    for obj in meshes:
        mats = obj.data.materials
        for poly in obj.data.polygons:
            mat = mats[poly.material_index] if poly.material_index < len(mats) else None
            key = mat.name if mat else ""
            if key not in index_by_mat:
                index_by_mat[key] = len(used)
                used.append(mat)
    cols = max(1, math.ceil(math.sqrt(len(used))))
    atlas = 2048 if len(used) >= 4 else 1024
    ts = atlas // cols
    used_atlas = cols * ts
    pad = max(2, ts // 64)
    inner = ts - 2 * pad

    color_atlas = np.zeros((used_atlas, used_atlas, 4), dtype=np.float32)
    normal_atlas = np.broadcast_to(np.array([0.5, 0.5, 1.0, 1.0], dtype=np.float32), (used_atlas, used_atlas, 4)).copy()
    metal_atlas = np.ones((used_atlas, used_atlas, 4), dtype=np.float32)
    ao_atlas = np.ones((used_atlas, used_atlas, 4), dtype=np.float32)

    for idx, mat in enumerate(used):
        row, col = divmod(idx, cols)
        y0, x0 = row * ts, col * ts
        bc = find_bsdf_image(mat, "Base Color")
        nm = find_bsdf_image(mat, "Normal")
        orm = find_bsdf_image(mat, "Roughness") or find_bsdf_image(mat, "Metallic")
        color_atlas[y0:y0 + ts, x0:x0 + ts] = pad_tile(sample_image_tile(bc, inner, False, (0.8, 0.8, 0.8, 1.0)), pad)
        normal_atlas[y0:y0 + ts, x0:x0 + ts] = pad_tile(sample_image_tile(nm, inner, False, (0.5, 0.5, 1.0, 1.0)), pad)
        orm_tile = sample_image_tile(orm, inner, False, (1.0, 0.6, 0.0, 1.0))
        met = np.ones((inner, inner, 4), dtype=np.float32)
        met[:, :, :3] = orm_tile[:, :, 2:3]
        rough = np.maximum(orm_tile[:, :, 1], options.roughness_floor)
        if options.human:
            met[:, :, :3] = 0
            rough = np.maximum(rough, max(options.roughness_floor, 0.76))
        met[:, :, 3] = 1.0 - rough
        metal_atlas[y0:y0 + ts, x0:x0 + ts] = pad_tile(met, pad)
        occ = np.ones((inner, inner, 4), dtype=np.float32)
        occ[:, :, :3] = orm_tile[:, :, 0:1]
        ao_atlas[y0:y0 + ts, x0:x0 + ts] = pad_tile(occ, pad)

    combined = bpy.data.materials.new("UltraCombined")
    for obj in meshes:
        mats = obj.data.materials
        uv_layer = obj.data.uv_layers.active.data if obj.data.uv_layers.active else None
        if uv_layer is not None:
            for poly in obj.data.polygons:
                mat = mats[poly.material_index] if poly.material_index < len(mats) else None
                idx = index_by_mat[mat.name if mat else ""]
                row, col = divmod(idx, cols)
                u_off, v_off = col * ts + pad, row * ts + pad
                for li in poly.loop_indices:
                    u, v = uv_layer[li].uv
                    u = max(0.0, min(1.0, u))
                    v = max(0.0, min(1.0, v))
                    uv_layer[li].uv = ((u_off + u * inner) / used_atlas, (v_off + v * inner) / used_atlas)
                poly.material_index = 0
        mats.clear()
        mats.append(combined)
        obj.data.update()

    derived_map(color_atlas, (used_atlas, used_atlas), folder / "base-color.png", is_data=False)
    derived_map(normal_atlas, (used_atlas, used_atlas), folder / "normal.png", is_data=True)
    derived_map(metal_atlas, (used_atlas, used_atlas), folder / "metallic-smoothness.png", is_data=True)
    derived_map(ao_atlas, (used_atlas, used_atlas), folder / "occlusion.png", is_data=True)


def inspect_bounds(meshes):
    bpy.context.view_layer.update()
    samples = [obj.matrix_world @ Vector(point) for obj in meshes for point in obj.bound_box]
    lower = Vector(min(point[axis] for point in samples) for axis in range(3))
    upper = Vector(max(point[axis] for point in samples) for axis in range(3))
    return lower, upper


def humanoid_forward(rig):
    bpy.context.view_layer.update()
    bones = rig.data.bones
    toes = sum((rig.matrix_world @ bones[name].head_local for name in ("Left_Toes", "Right_Toes")), Vector())
    ankles = sum((rig.matrix_world @ bones[name].head_local for name in ("Left_Foot", "Right_Foot")), Vector())
    direction = toes - ankles
    axis = 0 if abs(direction.x) > abs(direction.y) else 1
    if abs(direction[axis]) < 0.01:
        raise ValueError("The humanoid's forward axis cannot be identified from the feet")
    return ("+" if direction[axis] > 0 else "-") + "xy"[axis]


def reduce_mesh(obj, ratio, keep_small=False):
    if keep_small and len(obj.data.polygons) <= 120:
        return
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    modifier = obj.modifiers.new("Ultra distance mesh", "DECIMATE")
    modifier.ratio = ratio
    bpy.ops.object.modifier_move_to_index(modifier=modifier.name, index=0)
    bpy.ops.object.modifier_apply(modifier=modifier.name)


def clip_meshes(meshes, axis, limit, keep_above):
    bpy.context.view_layer.update()
    point = Vector((0, 0, 0))
    point[axis] = limit
    direction = Vector((0, 0, 0))
    direction[axis] = 1 if keep_above else -1
    for obj in list(meshes):
        mesh = bmesh.new()
        mesh.from_mesh(obj.data)
        plane = obj.matrix_world.inverted() @ point
        normal = (obj.matrix_world.to_3x3().transposed() @ direction).normalized()
        bmesh.ops.bisect_plane(mesh, geom=list(mesh.verts) + list(mesh.edges) + list(mesh.faces),
                              dist=0.00001, plane_co=plane, plane_no=normal, clear_inner=True)
        mesh.to_mesh(obj.data)
        mesh.free()
        obj.data.update()
        if len(obj.data.polygons)==0:
            meshes.remove(obj)
            bpy.data.objects.remove(obj,do_unlink=True)
    if not meshes:
        raise ValueError("Crop removed all geometry")


def main(options):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(options.input.resolve()))
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    for obj in list(meshes):
        if len(obj.data.polygons) == 0:
            meshes.remove(obj)
            bpy.data.objects.remove(obj, do_unlink=True)
    if options.human:
        for obj in list(meshes):
            if obj.find_armature() is None:
                bpy.data.objects.remove(obj, do_unlink=True)
                meshes.remove(obj)
        rigs = {obj.find_armature() for obj in meshes}
        if len(rigs) != 1:
            raise ValueError(f"{options.input.name} needs one humanoid armature")
    if not meshes:
        raise ValueError(f"{options.input.name} contains no render geometry")

    # Map the selected source frontal view to Blender's forward axis for FBX.
    forward=humanoid_forward(next(iter(rigs))) if options.forward == "auto" else options.forward
    yaw = {"+x": -90, "-x": 90, "+y": 180, "-y": 0}[forward]
    if options.reverse:
        yaw += 180
    roots = [obj for obj in bpy.context.scene.objects if obj.parent is None]
    for obj in roots:
        obj.matrix_world = (Matrix.Rotation(math.radians(yaw), 4, "Z") @
                            Matrix.Rotation(math.radians(options.pitch), 4, "Y") @ obj.matrix_world)
    low, high = inspect_bounds(meshes)
    center = (low + high) * 0.5
    shift = Matrix.Translation(Vector((-center.x, -center.y, -low.z)))
    for obj in roots:
        obj.matrix_world = shift @ obj.matrix_world
    if options.cut_bottom:
        # Preserve the original running gear mount height.
        clip_meshes(meshes, 2, (high.z-low.z)*options.cut_bottom, True)
    if options.crop:
        low, high = inspect_bounds(meshes)
        for axis in range(3):
            start, end = options.crop[2*axis:2*axis+2]
            extent = high[axis]-low[axis]
            if start>0:
                clip_meshes(meshes, axis, low[axis]+extent*start, True)
            if end<1:
                clip_meshes(meshes, axis, low[axis]+extent*end, False)
        low, high = inspect_bounds(meshes)
        center = (low + high) * 0.5
        shift = Matrix.Translation(Vector((-center.x, -center.y, -low.z)))
        for obj in bpy.context.scene.objects:
            if obj.parent is None:
                obj.matrix_world = shift @ obj.matrix_world
    if options.cross_section:
        low, high = inspect_bounds(meshes)
        width = high.x - low.x
        source_left, source_right, target_left, target_right = options.cross_section
        for obj in meshes:
            to_world = obj.matrix_world.copy()
            to_local = to_world.inverted()
            for vertex in obj.data.vertices:
                point = to_world @ vertex.co
                across = (point.x - low.x) / width
                aligned = np.interp(across, (0, source_left, source_right, 1), (0, target_left, target_right, 1))
                point.x = low.x + aligned * width
                vertex.co = to_local @ point
            obj.data.update()

    folder = options.output.resolve()
    folder.mkdir(parents=True, exist_ok=True)
    has_single_pbr = (any(item.name.startswith("Color_") and item.packed_file for item in bpy.data.images) and
                      any(item.name.startswith("ORM_") and item.packed_file for item in bpy.data.images))
    if has_single_pbr and len({m.name for o in meshes for m in o.data.materials if m}) <= 1:
        packed_image("Color_", folder / "base-color")
        packed_image("NormalGL_", folder / "normal")
        orm = next(item for item in bpy.data.images if item.name.startswith("ORM_") and item.packed_file)
        orm.colorspace_settings.name = "Non-Color"
        source = np.empty(len(orm.pixels),dtype=np.float32)
        orm.pixels.foreach_get(source)
        channels = source.reshape(-1,4)
        metallic = np.ones_like(channels)
        # glTF ORM stores occlusion in R, roughness in G and metallic in B.
        metallic[:,:3] = channels[:,2:3]
        roughness = np.maximum(channels[:,1],options.roughness_floor)
        if options.human:
            metallic[:,:3] = 0
            roughness = np.maximum(roughness, max(options.roughness_floor, 0.76))
        metallic[:,3] = 1 - roughness
        derived_map(metallic,tuple(orm.size),folder / "metallic-smoothness.png")
        occlusion = np.ones_like(channels)
        occlusion[:,:3] = channels[:,0:1]
        derived_map(occlusion,tuple(orm.size),folder / "occlusion.png")
    else:
        export_combined_textures(meshes, folder, options)

    keep_small = len(meshes) > 1
    if options.base_ratio<1:
        for obj in meshes:
            reduce_mesh(obj,options.base_ratio,keep_small)
    before = 1.0
    counts = []
    for level, ratio in enumerate(options.ratio):
        if level:
            for mesh in meshes:
                reduce_mesh(mesh, ratio / before, keep_small)
        for mesh in meshes:
            mesh.data.calc_loop_triangles()
        counts.append(sum(len(mesh.data.loop_triangles) for mesh in meshes))
        bpy.ops.export_scene.fbx(
            filepath=str(folder / f"lod{level}.fbx"),
            object_types={"MESH","ARMATURE","EMPTY"},
            axis_forward="-Z", axis_up="Y", add_leaf_bones=False, bake_anim=False,
        )
        before = ratio
    passport = {
        "source": options.input.name,
        "blender": bpy.app.version_string,
        "sourceForward": forward,
        "pitch": options.pitch,
        "reverse": options.reverse,
        "trimmedHeightFraction": options.cut_bottom,
        "crop": options.crop,
        "crossSection": options.cross_section,
        "roughnessFloor": options.roughness_floor,
        "baseRatio": options.base_ratio,
        "size": list(high-low),
        "triangles": counts,
        "humanoid": options.human
    }
    (folder / "geometry.json").write_text(json.dumps(passport,indent=2)+"\n",encoding="utf-8")


if __name__ == "__main__":
    if not bpy.app.background:
        raise RuntimeError("Run in a dedicated Blender background process")
    parser = argparse.ArgumentParser()
    parser.add_argument("input",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--forward",choices=("auto","+x","-x","+y","-y"),default="+x")
    parser.add_argument("--pitch",type=float,choices=(-90,0,90),default=0)
    parser.add_argument("--reverse",action="store_true")
    parser.add_argument("--human",action="store_true")
    parser.add_argument("--cut-bottom",type=float,default=0)
    parser.add_argument("--crop",type=float,nargs=6,help="Normalized min/max for X, Y and Z after orientation")
    parser.add_argument("--cross-section",type=float,nargs=4,help="Normalized left and right rail centers before and after alignment")
    parser.add_argument("--roughness-floor",type=float,default=0)
    parser.add_argument("--base-ratio",type=float,default=1)
    parser.add_argument("--ratio",type=float,nargs="+",default=[1.0,0.45,0.17])
    options = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    if len(options.ratio)<3 or options.ratio[0]!=1 or any(
        a<=b or b<=0 for a,b in zip(options.ratio,options.ratio[1:])
    ):
        parser.error("LOD ratios must descend from 1 and include at least three levels")
    if not 0<=options.cut_bottom<0.5 or options.human and options.cut_bottom:
        parser.error("Underframe trim applies to unrigged vehicle geometry")
    if options.crop and (options.human or options.cut_bottom or
                         any(not 0<=a<b<=1 for a,b in zip(options.crop[::2],options.crop[1::2]))):
        parser.error("Use an ordered crop on an unrigged mesh without underframe trim")
    if options.cross_section and (options.human or
                                  any(not 0<a<b<1 for a,b in zip(options.cross_section[::2],options.cross_section[1::2]))):
        parser.error("Cross-section anchors must be ordered and inside the unrigged mesh")
    if not 0<options.base_ratio<=1:
        parser.error("Base ratio must be in (0, 1]")
    if not 0<=options.roughness_floor<=1:
        parser.error("Roughness floor must be in [0, 1]")
    if options.human and options.pitch:
        parser.error("Pitch adjustment applies to unrigged meshes")
    if options.forward=="auto" and not options.human:
        parser.error("Automatic orientation requires a humanoid")
    main(options)
