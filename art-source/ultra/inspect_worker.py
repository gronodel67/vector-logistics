"""Render orthographic views of an Ultra source or prepared mesh in Blender."""

import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector


def point_at(obj, focus):
    obj.rotation_euler = (focus - obj.location).to_track_quat("-Z", "Y").to_euler()


def inspect(source, destination, export_fbx, portrait):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if source.suffix.lower()==".fbx":
        bpy.ops.import_scene.fbx(filepath=str(source))
    else:
        bpy.ops.import_scene.gltf(filepath=str(source))
    scene = bpy.context.scene
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    if not meshes:
        raise ValueError(f"No meshes in {source.name}")
    bounds = [obj.matrix_world @ Vector(corner) for obj in meshes for corner in obj.bound_box]
    low = Vector(min(vertex[axis] for vertex in bounds) for axis in range(3))
    high = Vector(max(vertex[axis] for vertex in bounds) for axis in range(3))
    size = high - low
    center = (low + high) * 0.5
    height = size.z
    if height <= 0:
        raise ValueError(f"Degenerate height in {source.name}")
    materials = {slot.material for obj in meshes for slot in obj.material_slots if slot.material}
    images = {
        node.image for material in materials if material.use_nodes
        for node in material.node_tree.nodes if node.type == "TEX_IMAGE" and node.image
    }
    for obj in meshes:
        obj.data.calc_loop_triangles()
    stats = {
        "blender": bpy.app.version_string,
        "source": source.name,
        "meshCount": len(meshes),
        "triangles": sum(len(obj.data.loop_triangles) for obj in meshes),
        "materialCount": len(materials),
        "boundsMin": list(low),
        "boundsMax": list(high),
        "armatures": [
            {"name": obj.name, "bones": len(obj.data.bones)}
            for obj in scene.objects if obj.type == "ARMATURE"
        ],
        "images": [
            {"name": image.name, "size": list(image.size), "colorSpace": image.colorspace_settings.name}
            for image in sorted(images, key=lambda image: image.name)
        ],
    }
    destination.mkdir(parents=True, exist_ok=True)
    (destination / "geometry.json").write_text(json.dumps(stats, indent=2) + "\n", encoding="utf-8")

    if export_fbx:
        rigs = {mesh.find_armature() for mesh in meshes if mesh.find_armature()}
        if len(rigs) != 1:
            raise ValueError("The FBX probe expects one skinned character")
        rig = next(iter(rigs))
        for obj in scene.objects:
            obj.select_set(obj == rig or (obj.type == "MESH" and obj.find_armature() == rig))
        bpy.context.view_layer.objects.active = rig
        bpy.ops.export_scene.fbx(
            filepath=str(destination / (source.stem + ".fbx")),
            use_selection=True,
            object_types={"ARMATURE", "MESH"},
            axis_forward="-Z",
            axis_up="Y",
            add_leaf_bones=False,
            bake_anim=False,
        )

    scene.world = bpy.data.worlds.new("Neutral background")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.16, 0.16, 0.16, 1)
    background.inputs["Strength"].default_value = 0.55
    for name, offset, power in (
        ("Key", (1.5, -1.7, 1.8), 55),
        ("Fill", (-1.5, -0.3, 0.8), 32),
        ("Rim", (0, 1.5, 1.2), 36),
    ):
        light = bpy.data.lights.new(name, "AREA")
        light.energy = power * height ** 2
        light.shape = "DISK"
        light.size = height * 1.25
        lamp = bpy.data.objects.new(name, light)
        scene.collection.objects.link(lamp)
        lamp.location = center + Vector(offset) * height
        point_at(lamp, center)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = 640
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"

    camera = bpy.data.objects.new("Inspection camera", bpy.data.cameras.new("Orthographic"))
    scene.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    scene.camera = camera
    views=(
        ("negative-y", Vector((0, -1, 0))),
        ("positive-x", Vector((1, 0, 0))),
        ("positive-y", Vector((0, 1, 0))),
        ("negative-x", Vector((-1, 0, 0))),
    )
    if portrait:
        direction=next(direction for name,direction in views if name==portrait)
        for name,focus,scale in (
            ("front",center,max(height,size.x,size.y)*1.10),
            ("face",center+Vector((0,0,height*.37)),height*.32),
        ):
            camera.location=focus+direction*height*2
            camera.data.ortho_scale=scale
            point_at(camera,focus)
            scene.render.filepath=str(destination/f"{name}.png")
            bpy.ops.render.render(write_still=True)
        return
    for view,direction in views:
        camera.location = center + direction * height * 2
        camera.data.ortho_scale = max(height, size.x, size.y) * 1.10
        point_at(camera, center)
        scene.render.filepath = str(destination / f"{view}.png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    if not bpy.app.background:
        raise RuntimeError("Run inspection in a dedicated Blender background process")
    source_path, output_path, *options = sys.argv[sys.argv.index("--") + 1:]
    portrait=next((option.partition("=")[2] for option in options if option.startswith("--portrait=")),None)
    if len(options)>1 or options and options!=["--fbx"] and portrait not in {"negative-y","positive-x","positive-y","negative-x"}:
        raise ValueError("Expected <source.glb> <output-directory> [--fbx | --portrait=positive-x]")
    inspect(Path(source_path).resolve(),Path(output_path).resolve(),"--fbx" in options,portrait)
