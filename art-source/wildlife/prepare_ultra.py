"""Prepare Tripo wildlife geometry for the private Ultra catalog in Blender 5.3."""
from math import radians
from pathlib import Path
import json
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "art-source/wildlife"
sys.path.insert(0,str(SOURCE))
sys.dont_write_bytecode=True
from build_animals import actions, crow, deer, skeleton


def interpolate(low, high, value):
    return max(0, min(1, (value-low)/(high-low)))


def remove_antlers(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00018)
    original_boundary = {edge for edge in bm.edges if edge.is_boundary}
    remaining = {v for v in bm.verts if v.co.x>.19 and v.co.z>.36}
    cut = []
    while remaining:
        group = [remaining.pop()]
        for vertex in group:
            for edge in vertex.link_edges:
                neighbor=edge.other_vert(vertex)
                if neighbor in remaining:
                    remaining.remove(neighbor)
                    group.append(neighbor)
        if max(v.co.z for v in group)>.48:
            cut.extend(group)
    bmesh.ops.delete(bm, geom=cut, context="VERTS")
    holes = [e for e in bm.edges if e.is_boundary and e not in original_boundary]
    uv = bm.loops.layers.uv.active
    boundary_uv = {loop.vert: loop[uv].uv.copy() for edge in holes for loop in edge.link_loops}
    for face in bmesh.ops.holes_fill(bm, edges=holes, sides=32)["faces"]:
        for loop in face.loops:
            if loop.vert in boundary_uv:
                loop[uv].uv = boundary_uv[loop.vert]
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    return len(cut)


def dimensions(mesh):
    return [max(v.co[i] for v in mesh.vertices)-min(v.co[i] for v in mesh.vertices) for i in range(3)]


def normalize(mesh, bird):
    mesh.transform(Matrix.Rotation(radians(90), 4, "Z"))
    if bird:
        # The source opens both wings upward. Rotate them down around the shoulder
        # with a gradual blend at the body, while preserving the original skin and UVs.
        for vertex in mesh.vertices:
            p = vertex.co
            sign = 1 if p.x>=0 else -1
            pivot = Vector((sign*.074, .015, -.04))
            angle = sign*34*interpolate(.072, .19, abs(p.x))
            vertex.co = pivot+Matrix.Rotation(radians(angle),3,"Y")@(p-pivot)
    sizes = dimensions(mesh)
    scale = .96/sizes[0] if bird else 1.15/sizes[1]
    minimum = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
    maximum = [max(v.co[i] for v in mesh.vertices) for i in range(3)]
    center = Vector(((minimum[0]+maximum[0])*.5, (minimum[1]+maximum[1])*.5,
                     -.275 if bird else minimum[2]))
    for vertex in mesh.vertices:
        vertex.co=(vertex.co-center)*scale


def crow_weights(p):
    x,y,z=p
    side="R" if x>=0 else "L"
    lateral=abs(x)
    wing=interpolate(.062,.16,lateral)
    tip=interpolate(.22,.31,lateral)
    head=interpolate(.064,.139,y)*(1-wing)
    tail=(1-interpolate(-.19,-.12,y))*(1-wing)
    foot=(1-interpolate(.053,.108,z))*(1-wing)*(1-tail)
    return {"Wing"+side:wing*(1-tip), "Primary"+side:wing*tip, "Head":head,
            "Tail":tail, "Foot"+side:foot, "Body":max(0,1-wing-head-tail-foot)}


def deer_weights(p):
    x,y,z=p
    side="R" if x>=0 else "L"
    leg=("Front" if y>0 else "Hind")+side
    limb=(1-interpolate(.45,.63,z))*interpolate(.025,.079,abs(x))
    shin=1-interpolate(.24,.38,z)
    neck=interpolate(.16,.33,y)*interpolate(.43,.64,z)
    head=neck*interpolate(.69,.85,z)
    ear=head*interpolate(.91,1.04,z)*interpolate(.046,.095,abs(x))
    tail=(1-interpolate(-.54,-.42,y))*interpolate(.46,.61,z)
    return {leg:limb*(1-shin), leg+"Shin":limb*shin, "Neck":neck-head, "Head":head-ear,
            "Ear"+side:ear,"Tail":tail,"Body":max(0,1-limb-neck-tail)}


def bind(mesh_object, rig, bird):
    for group in list(mesh_object.vertex_groups):
        mesh_object.vertex_groups.remove(group)
    groups = {bone.name:mesh_object.vertex_groups.new(name=bone.name) for bone in rig.data.bones}
    for vertex in mesh_object.data.vertices:
        weights = (crow_weights if bird else deer_weights)(vertex.co)
        used = sorted([(w,k) for k,w in weights.items() if w>.0001], reverse=True)[:4]
        total = sum(w for w,_ in used)
        for weight, key in used:
            groups[key].add([vertex.index], weight/total, "REPLACE")
    mesh_object.parent=rig
    modifier=mesh_object.modifiers.new("Skeleton", "ARMATURE")
    modifier.object=rig


def prepare(species, folder, bird):
    bpy.ops.wm.read_homefile(use_empty=True,use_factory_startup=True)
    bpy.context.scene.render.fps=30
    bpy.ops.import_scene.gltf(filepath=str(SOURCE/"tripo"/(folder+".glb")))
    mesh=next(o for o in bpy.context.selected_objects if o.type=="MESH")
    mesh.data.transform(mesh.matrix_world)
    mesh.matrix_world=Matrix.Identity(4)
    if not bird:
        print("WILDLIFE_REMOVED_ANTLER_VERTICES",remove_antlers(mesh.data))
    normalize(mesh.data,bird)
    original=list(bpy.data.images)
    image=next(image for image in original if image.size[0]>16 and image.source in ("FILE","GENERATED"))
    image.filepath_raw=str(out/folder/"base-color.png")
    image.file_format="PNG"
    if max(image.size)>2048:
        factor=2048/max(image.size)
        image.scale(round(image.size[0]*factor),round(image.size[1]*factor))
    image.save()
    image.pack()
    bones, _ = (crow if bird else deer)()
    rig=skeleton(species,bones)
    actions(rig,species)
    for level, ratio in enumerate((1,.53,.26)):
        shape=mesh.copy()
        shape.data=mesh.data.copy()
        bpy.context.collection.objects.link(shape)
        shape.name=f"LOD{level}"
        bpy.ops.object.select_all(action="DESELECT")
        shape.select_set(True)
        bpy.context.view_layer.objects.active=shape
        if ratio!=1:
            modifier=shape.modifiers.new("LOD reduction","DECIMATE")
            modifier.ratio=ratio
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        bind(shape,rig,bird)
        rig.select_set(True)
        bpy.context.view_layer.objects.active=rig
        bpy.ops.export_scene.fbx(filepath=str(out/folder/f"lod{level}.fbx"),use_selection=True,
                                 axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_UNITS",
                                 add_leaf_bones=False,bake_anim=level==0,bake_anim_use_nla_strips=False,
                                 bake_anim_use_all_actions=level==0,bake_anim_simplify_factor=0)
        shape.data.calc_loop_triangles()
        print("WILDLIFE_ULTRA", species,level,len(shape.data.loop_triangles),dimensions(shape.data))
        shape.hide_set(level!=0)
    mesh.hide_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/"tripo"/(folder+".blend")))


if __name__=="__main__":
    out=Path(sys.argv[sys.argv.index("--")+1]).resolve()
    for species,folder,bird in (("Crow","crow",True),("RoeDeer","roe-deer",False)):
        (out/folder).mkdir(parents=True,exist_ok=True)
        prepare(species,folder,bird)
    prepared=out/"catalog.json"
    if prepared.exists():
        catalog=json.loads(prepared.read_text(encoding="utf-8-sig"))
        catalog["Version"]="ultra.20261201.wildlife.2"
        ids={"wildlife.Crow":"crow","wildlife.RoeDeer":"roe-deer"}
        catalog["Visuals"]=[row for row in catalog["Visuals"] if row["VisualId"] not in ids]
        catalog["Visuals"].extend({"VisualId":id,"Folder":folder,"Group":"wildlife","Levels":3,"Humanoid":False}
                                  for id,folder in ids.items())
        prepared.write_text(json.dumps(catalog,indent=2)+"\n",encoding="utf-8")
