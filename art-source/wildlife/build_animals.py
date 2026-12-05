"""Rebuild the original wildlife FBX assets in an empty Blender session."""
from math import radians, sin, tau
from pathlib import Path

import bpy
from mathutils import Euler


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "art-source/wildlife"
EXPORT = ROOT / "Assets/VectorLogistics/Art/Wildlife/Resources/Wildlife"
LEVELS = {"High": (12, 7), "Medium": (9, 6), "Low": (6, 4), "Distant": (5, 3)}
PALETTES = {
    "Crow": ["#74767a", "#25272c", "#35383e", "#494953", "#131619", "#555058"],
    "RoeDeer": ["#98623d", "#754b35", "#c5a17e", "#ceb08e", "#3b3230", "#aa8067"],
}


def palette(species):
    material = bpy.data.materials.new(species + " matte coat")
    material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = .86
    image = bpy.data.images.new(species + " palette", 96, 16, alpha=False)
    colors = [[int(code[i:i+2], 16) / 255 for i in (1, 3, 5)] for code in PALETTES[species]]
    image.pixels[:] = [component for y in range(16) for x in range(96)
                       for component in (*colors[x // 16], 1)]
    image.filepath_raw = str(EXPORT / (species + ".png"))
    image.file_format = "PNG"
    image.save()
    image.pack()
    texture = material.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image = image
    material.node_tree.links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    return material


def skeleton(species, bones):
    data = bpy.data.armatures.new(species + " skeleton")
    rig = bpy.data.objects.new("Rig", data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, head, tail, parent in bones:
        bone = data.edit_bones.new(name)
        bone.head, bone.tail = head, tail
        if parent:
            bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def crow():
    bones = [
        ("Motion", (0, 0, 0), (0, 0, .1), None),
        ("Body", (0, 0, .18), (0, .12, .18), "Motion"),
        ("Head", (0, .085, .22), (0, .17, .245), "Body"),
        ("Tail", (0, -.10, .16), (0, -.24, .12), "Body"),
    ]
    parts = [
        ("Body", 0, (0, 0, .17), (.079, .148, .078), None),
        ("Head", 1, (0, .115, .239), (.053, .071, .054), None),
        ("Head", 1, (0, .178, .231), (.022, .059, .019), None),
        ("Tail", 2, (0, -.169, .139), (.068, .101, .014), None),
    ]
    for sign, side in ((-1, "L"), (1, "R")):
        wing, tip, foot = ("Wing" + side, "Primary" + side, "Foot" + side)
        bones += [(wing, (sign*.04, .04, .199), (sign*.26, -.022, .19), "Body"),
                  (tip, (sign*.25, -.019, .19), (sign*.47, -.11, .16), wing),
                  (foot, (sign*.043, .01, .13), (sign*.043, .022, .02), "Body")]
        parts += [
            (wing, 2, (sign*.15, -.004, .195), (.119, .099, .021), None),
            (tip, 1, (sign*.323, -.051, .177), (.151, .058, .015), (0, 0, -sign*.36)),
            (foot, 3, (sign*.041, .019, .055), (.009, .01, .052), None),
            (foot, 1, (sign*.041, .044, .014), (.021, .034, .012), None),
            ("Head", 4, (sign*.043, .14, .254), (.012, .012, .012), None),
        ]
    return bones, parts


def deer():
    bones = [
        ("Motion", (0, 0, 0), (0, 0, .15), None),
        ("Body", (0, 0, .61), (0, .24, .63), "Motion"),
        ("Neck", (0, .22, .62), (0, .385, .91), "Body"),
        ("Head", (0, .385, .91), (0, .52, .855), "Neck"),
        ("Tail", (0, -.424, .68), (0, -.53, .59), "Body"),
    ]
    parts = [
        ("Body", 0, (0, -.062, .61), (.151, .41, .167), None),
        ("Body", 1, (0, -.307, .618), (.157, .205, .167), None),
        ("Body", 2, (0, -.435, .588), (.101, .083, .113), None),
        ("Neck", 0, (0, .286, .745), (.077, .105, .208), (-.54, 0, 0)),
        ("Head", 1, (0, .408, .896), (.075, .122, .078), (.34, 0, 0)),
        ("Head", 2, (0, .493, .854), (.052, .073, .045), None),
        ("Head", 4, (0, .546, .853), (.042, .027, .029), None),
        ("Tail", 2, (0, -.49, .637), (.037, .067, .055), None),
    ]
    for sign, side in ((-1, "L"), (1, "R")):
        ear = "Ear" + side
        bones.append((ear, (sign*.049, .36, .938), (sign*.138, .298, 1.073), "Head"))
        parts.extend([(ear, 5, (sign*.089, .33, .997), (.034, .023, .087), (.38, sign*.49, 0)),
                      ("Head", 4, (sign*.062, .437, .917), (.013, .013, .012), None)])
        for label, y, knee in (("Front", .207, .185), ("Hind", -.316, -.368)):
            leg, shin = label+side, label+side+"Shin"
            x = sign*.103
            bones.extend([(leg, (x, y, .63), (x, knee, .303), "Body"),
                          (shin, (x, knee, .303), (x, y+.014, .04), leg)])
            parts.extend([(leg, 0, (x, (y+knee)/2, .47), (.054, .063, .199), None),
                          (shin, 1, (x, (y+knee)/2, .166), (.024, .031, .151), None),
                          (shin, 4, (x, y+.015, .034), (.032, .046, .034), None)])
    return bones, parts


def mesh_for(rig, materials, parts, level):
    pieces = []
    sectors, rings = LEVELS[level]
    if rig.data.name.startswith("Crow") and level=="High":
        sectors-=1
    for index, (bone, tint, center, size, rotation) in enumerate(parts):
        major = index < 8
        sides, rows = (sectors, rings) if major else (max(5, sectors-4), max(3, rings-2))
        bpy.ops.mesh.primitive_uv_sphere_add(segments=sides, ring_count=rows, location=center)
        part = bpy.context.object
        part.scale = size
        if rotation:
            part.rotation_euler = rotation
        part.data.materials.append(materials)
        for polygon in part.data.polygons:
            polygon.use_smooth = level in ("High", "Medium")
        for loop in part.data.uv_layers.active.data:
            loop.uv.x = (tint + .18 + loop.uv.x*.64) / 6
        part.vertex_groups.new(name=bone).add(range(len(part.data.vertices)), 1.0, "REPLACE")
        pieces.append(part)
    bpy.ops.object.select_all(action="DESELECT")
    for part in pieces:
        part.select_set(True)
    bpy.context.view_layer.objects.active = pieces[0]
    bpy.ops.object.join()
    mesh = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    mesh.name = level
    mesh.parent = rig
    modifier = mesh.modifiers.new("Skeleton", "ARMATURE")
    modifier.object = rig
    return mesh


def crow_pose(name, t):
    wave = sin(t*tau)
    folded = 1 if name in ("GroundIdle", "Peck") else 0
    if name == "Takeoff":
        folded = max(0, 1-t*3)
    if name == "Land":
        folded = max(0, (t-.72)/.28)
    flap = -48 * wave if name in ("Flap", "Takeoff", "Land") else 4*wave
    if name in ("Takeoff", "Land"):
        flap *= sin(t*3.14159265)
    pose = {"Head": (54*max(0, wave)**2 if name=="Peck" else 3*wave, 0, 7*wave),
            "Tail": (6*wave, 0, 0), "Body": (0, 0, 3*wave*(1-folded))}
    for side, sign in (("L", -1), ("R", 1)):
        pose["Wing"+side] = (sign*flap*(1-folded)+sign*10*folded, sign*6*folded, -sign*67*folded)
        pose["Primary"+side] = (sign*flap*.38*(1-folded), 0, -sign*12*folded)
        pose["Foot"+side] = (0, 0, -62*(1-folded))
    return pose


def crow_wing_rotation(bone, angles):
    # Wing axes follow the animal, while the two rest bones point outward.
    # Conjugate the anatomical rotation by each bone's rest orientation.
    flap, roll, fold = angles
    anatomical = Euler(tuple(map(radians, (roll, -flap, fold))), "XYZ").to_quaternion()
    basis = bone.bone.matrix_local.to_quaternion()
    return (basis.inverted() @ anatomical @ basis).to_euler("XYZ")


def deer_pose(name, t):
    wave = sin(t*tau)
    graze = sin(t*3.14159265)**2 if name == "Graze" else 0
    alert = sin(t*3.14159265)**2 if name == "Alert" else 0
    turn = sin(t*3.14159265)**2 if name == "Turn" else 0
    pose = {"Neck": (50*graze-8*alert+wave*2, 0, 0), "Head": (14*graze, 0, 24*alert+6*wave),
            "Tail": (0, 0, 16*wave), "EarL": (0, 0, 14*wave), "EarR": (0, 0, -9*wave),
            "Body": (0, 0, 5*turn)}
    for axis, group in enumerate(("Front", "Hind")):
        for offset, side in enumerate(("L", "R")):
            if name in ("Walk", "Trot", "Turn"):
                phase = (0.25 if name=="Walk" else .5)*axis + .5*offset
                step = sin((t+phase)*tau)
                amp = (29 if name=="Trot" else 19) if name!="Turn" else 11*turn
                pose[group+side] = (amp*step, 0, 0)
                pose[group+side+"Shin"] = (-amp*1.35*max(0, step), 0, 0)
    return pose


def actions(rig, species):
    bird = species == "Crow"
    names = ("GroundIdle", "Peck", "Flap", "Glide", "Takeoff", "Land") if bird else (
        "Idle", "Graze", "Walk", "Trot", "Alert", "Turn")
    duration = (60, 38, 18, 60, 28, 29) if bird else (75, 96, 32, 24, 45, 28)
    rig.animation_data_create()
    for name, length in zip(names, duration):
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        rig.animation_data.action = action
        for frame in sorted({round(i*length/8) for i in range(9)}):
            pose = (crow_pose if bird else deer_pose)(name, frame/length)
            for bone in rig.pose.bones:
                bone.rotation_mode = "XYZ"
                angles = pose.get(bone.name, (0, 0, 0))
                if bird and bone.name.startswith(("Wing","Primary")):
                    bone.rotation_euler = crow_wing_rotation(bone,angles)
                else:
                    bone.rotation_euler = tuple(map(radians,angles))
                bone.keyframe_insert(data_path="rotation_euler", frame=1+frame, group=bone.name)
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.rotation_euler = (0, 0, 0)


def generate(selected=None):
    EXPORT.mkdir(parents=True, exist_ok=True)
    for species, definition in (("Crow", crow), ("RoeDeer", deer)):
        if selected and species!=selected:
            continue
        if bpy.data.objects:
            bpy.ops.wm.read_homefile(use_empty=True, use_factory_startup=True)
        bpy.context.scene.render.fps = 30
        bones, parts = definition()
        material = palette(species)
        rig = skeleton(species, bones)
        lods = [mesh_for(rig, material, parts, level) for level in LEVELS]
        actions(rig, species)
        for mesh, level in zip(lods, LEVELS):
            bpy.ops.object.select_all(action="DESELECT")
            mesh.select_set(True)
            rig.select_set(True)
            bpy.context.view_layer.objects.active = rig
            bpy.ops.export_scene.fbx(filepath=str(EXPORT / f"{species}-{level}.fbx"), use_selection=True,
                                     axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
                                     add_leaf_bones=False, bake_anim_use_nla_strips=False,
                                     bake_anim_use_all_actions=level!="Distant", bake_anim=level!="Distant",
                                     mesh_smooth_type="FACE", bake_anim_simplify_factor=0)
            mesh.data.calc_loop_triangles()
            print(species, level, len(mesh.data.loop_triangles))
            mesh.hide_set(level!="High")
        bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / (species + ".blend")))


if __name__ == "__main__":
    generate()
