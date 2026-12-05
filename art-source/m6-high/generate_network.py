"""Bake close-range city, industrial, station and rail meshes with Blender MCP.

The JSON input is exported from Unity's shared world kit. It describes the
permitted silhouette and the material atlas slots in metres.
"""
import bmesh
import bpy
import hashlib
import json
import math
import struct
from functools import lru_cache
from pathlib import Path
from mathutils import Vector

source = Path(__file__).resolve().parent
root = source.parents[1]
game = root / 'Assets/VectorLogistics/Resources/M6High'
input_path = root / 'out/M6/art/high-envelopes.json'
models = json.loads(input_path.read_text(encoding='utf-8-sig'))
scene = bpy.data.scenes.new('VL_M6_Industry_Transport')
previous = bpy.context.window.scene
bpy.context.window.scene = scene

finishes = ['303D41','1C6F6E','D6D2B7','8A989B','82887A','1C2124','34596D','70573D',
            'E7A33D','824632','5B5B50','AA B5 B3'.replace(' ',''),'FFE190','302F2D','75533C','49616D']


def to_blender(v):
    return Vector((v[0],-v[2],v[1]))


def to_game(v):
    return v[0],v[2],-v[1]


@lru_cache(maxsize=16)
def finish(index):
    rgb = tuple((int(finishes[index][i:i+2],16)/255)**2.2 for i in (0,2,4))
    material = bpy.data.materials.new('M6 finish %02d' % index)
    material.diffuse_color = (*rgb,1)
    material.use_nodes = True
    shader = material.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = material.diffuse_color
    shader.inputs['Metallic'].default_value = .65 if index in (3,11) else .08
    shader.inputs['Roughness'].default_value = .22 if index==6 else .53
    return material


def weld(model):
    bm = bmesh.new()
    vertices = {}
    points = model['coordinates']
    for slot in range(16):
        if slot != 0:
            finish(slot)
    uv = model['uv']
    for offset in range(0,len(model['triangles']),3):
        triangle = model['triangles'][offset:offset+3]
        u = sum(uv[i][0] for i in triangle) / 3
        v = sum(uv[i][1] for i in triangle) / 3
        slot = int(u*4) + 4*int(v*4)
        nodes = []
        for i in reversed(triangle):
            point = points[i]
            key = (slot,*(round(x,5) for x in point))
            if key not in vertices:
                vertices[key] = bm.verts.new(to_blender(point))
            nodes.append(vertices[key])
        if len(set(nodes)) != 3:
            continue
        try:
            face = bm.faces.new(nodes)
            face.material_index = slot
            face.smooth = True
        except ValueError:
            pass
    bm.normal_update()
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(.2), use_dissolve_boundaries=False,
                             verts=list(bm.verts), edges=list(bm.edges), delimit={'MATERIAL'})
    return bm


def make_model(model, index):
    name = model['name']
    data = bpy.data.meshes.new(name)
    bm = weld(model)
    bm.to_mesh(data)
    bm.free()
    for i in range(16):
        data.materials.append(finish(i))
    node = bpy.data.objects.new(name,data)
    scene.collection.objects.link(node)
    bevel = node.modifiers.new('Rolled steel and panel edges','BEVEL')
    bevel.limit_method = 'ANGLE'
    bevel.angle_limit = math.radians(24)
    bevel.width = .013 if name.startswith(('Link_','Freight_wheel')) else .028
    bevel.segments = 3
    bevel.harden_normals = True
    shading = node.modifiers.new('Weighted surface normals','WEIGHTED_NORMAL')
    shading.keep_sharp = True
    bpy.context.view_layer.update()
    evaluated = node.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = evaluated.to_mesh()
    mesh.calc_loop_triangles()
    bounds = [(min(v[i] for v in model['coordinates']),max(v[i] for v in model['coordinates'])) for i in range(3)]
    vertices, indices, unique = [], [], {}
    for face in mesh.loop_triangles:
        swatch = face.material_index
        for li in reversed(face.loops):
            point0 = to_game(mesh.vertices[mesh.loops[li].vertex_index].co)
            point = tuple(max(a,min(b,value)) for value,(a,b) in zip(point0,bounds))
            normal = to_game(mesh.corner_normals[li].vector)
            # Coordinates within each original atlas tile show its wear and sheet pattern.
            u = (swatch%4+.11+.78*((point[0]*.51+point[2]*.29)%1))/4
            v = (swatch//4+.11+.78*((point[1]*.47+point[2]*.37)%1))/4
            row = tuple(round(x,5) for x in (*point,*normal,u,v,1,1,1,0))
            if row not in unique:
                unique[row] = len(vertices)
                vertices.append(row)
            indices.append(unique[row])
    evaluated.to_mesh_clear()
    path = game / (name+'.bytes')
    with path.open('wb') as handle:
        handle.write(b'VLH1'+struct.pack('<i',1)+b'\x04Body'+struct.pack('<ii',len(vertices),len(indices)))
        for vertex in vertices:
            handle.write(struct.pack('<12f',*vertex))
        handle.write(struct.pack('<'+'i'*len(indices),*indices))
    node.location = (index%8*34,index//8*17,0)
    return {'model':name,'triangles':len(indices)//3,'sha256':hashlib.sha256(path.read_bytes()).hexdigest()}


try:
    records = [make_model(model,i) for i,model in enumerate(models) if model['triangles']]
    library = source / 'vector-logistics-network-high.blend'
    bpy.data.libraries.write(str(library),{scene},compress=True)
    catalog = source / 'manifest.json'
    metadata = json.loads(catalog.read_text(encoding='utf-8'))
    metadata['networkModels'] = records
    catalog.write_text(json.dumps(metadata,indent=2)+'\n',encoding='utf-8')
    result = {'file':str(library),'models':len(records),'triangles':sum(row['triangles'] for row in records)}
finally:
    bpy.context.window.scene = previous
