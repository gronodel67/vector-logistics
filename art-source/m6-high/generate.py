"""Author M6 close-range meshes in the connected Blender instance."""
import bpy
import hashlib
import json
import math
import struct
from pathlib import Path
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
original = root / 'art-source/detail-pass/generate.py'
destination = root / 'Assets/VectorLogistics/Resources/M6High'
destination.mkdir(parents=True, exist_ok=True)
source = original.read_text(encoding='utf-8')
header = source[source.index('COLORS ='):source.index('manifest=[]')]
scene = bpy.data.scenes.new('VL_M6_High')
scene.world = bpy.data.worlds.new('M6 neutral studio')
scene.world.color = (.19,.22,.26)
previous = bpy.context.window.scene
bpy.context.window.scene = scene
namespace = {'bpy': bpy, 'math': math, 'random': __import__('random'), 'Vector': Vector,
             'collection': scene.collection}
exec(compile(header, str(original), 'exec'), namespace)
Model, B, U, materials = (namespace[name] for name in ('Model','B','U','materials'))


class CloseModel(Model):
    def mesh(self, verts, faces, color, bevel=0, smooth=False):
        obj = super().mesh(verts, faces, color, bevel, smooth)
        if bevel:
            modifier = obj.modifiers[0]
            modifier.segments = 3
            modifier.harden_normals = True
            normal = obj.modifiers.new('Weighted panel normals', 'WEIGHTED_NORMAL')
            normal.keep_sharp = True
        return obj

    def beam(self, a, b, r=.07, c=18, n=None, r2=None):
        return super().beam(a, b, r, c, max(n or 10, 20), r2)

    def blob(self, p, s, c=8, seed=0):
        # Preserve the scale of the authored envelope and use irregular smooth facets.
        obj = super().blob(p, s, c, seed)
        if self.name.startswith(('Rock','Tree')) or c in (3, 8, 13, 25):
            normal = obj.modifiers.new('Rounded natural surface', 'SUBSURF')
            normal.levels = 2
            for polygon in obj.data.polygons:
                polygon.use_smooth = True
            if self.name.startswith('Rock'):
                noise = bpy.data.textures.get('M6 erosion') or bpy.data.textures.new('M6 erosion', type='CLOUDS')
                noise.noise_scale = .21
                displace = obj.modifiers.new('Rock strata', 'DISPLACE')
                displace.texture = noise
                displace.strength = min(s) * .065
        return obj


def vehicle_fittings(model, kind):
    if kind in ('Truck', 'RecruitmentBus'):
        for side in (-1, 1):
            x = side * .67
            for z in (-1.05, 1.05):
                name = ('Left' if side < 0 else 'Right') + ('RearWheel' if z < 0 else 'FrontWheel')
                model.node(name, (x,.36,z))
                for step in range(12):
                    angle = step * math.tau / 12
                    y, dz = .36 + math.cos(angle)*.330, z + math.sin(angle)*.330
                    obj = model.box((x,y,dz),(.236,.019,.046),0,.003)
                    obj.rotation_euler.x = angle
                for step in range(6):
                    angle = step * math.tau / 6
                    y, dz = .36 + math.cos(angle)*.101, z + math.sin(angle)*.101
                    model.beam((x+side*.132,y,dz),(x+side*.147,y,dz),.015,18,6)
        model.node('Body')
        for side in (-1, 1):
            model.box((side*.687,1.22,1.26),(.017,.036,.15),4,.006)
            for step in range(3):
                model.box((side*.676,.52+step*.084,1.24),(.055,.026,.32),18,.004)
        for step in range(7):
            model.box((0,.92+step*.021,1.65),(.64,.012,.016),18,.002)
    elif kind == 'ConstructionMachine':
        for x in (-.78,.78):
            for z in (-1.06,-.71,-.36,0,.36,.71,1.06):
                model.box((x,.056,z),(.41,.026,.073),18,.006)
        model.box((-.44,1.39,.792),(.66,.029,.023),0,.006)
        model.box((-.51,2.6,.85),(.15,.09,.04),23,.01)
        for i in range(6):
            model.box((.32+i*.067,1.42,-1.145),(.031,.13,.02),18,.004)


def author_truck(model):
    namespace['wheels'](model)
    model.box((0,.61,.025),(1.28,.23,2.98),0,.034)
    for x in (-.45,.45):
        model.box((x,.55,-.12),(.116,.18,3.08),18,.014)
    # Trapezoidal cab with a raked windshield and rounded roof corners.
    profile = ((.54,.44),(.54,1.577),(1.28,1.555),(1.87,1.41),
               (2.04,1.21),(2.04,.64),(1.86,.49),(1.27,.44))
    points = [(side*(.666 if y<1.84 else .605),y,z) for side in (-1,1) for y,z in profile]
    count = len(profile)
    faces = [tuple(range(count)),tuple(range(count*2-1,count-1,-1))]
    faces += [(i,(i+1)%count,(i+1)%count+count,i+count) for i in range(count)]
    model.mesh(points,[tuple(reversed(face)) for face in faces],2,.031)
    # Glass panels follow the same slopes as the cab. Trim, gasket and
    # wipers remain thin so the mirrors still set the maximum width.
    model.mesh([(-.54,1.292,1.564),(.54,1.292,1.564),(.516,1.817,1.431),(-.516,1.817,1.431)],
               [(0,1,2,3)],19,0)
    for s in (-1,1):
        x=s*.676
        nodes=[(x,1.322,.594),(x,1.322,1.454),(s*.641,1.810,1.327),(s*.641,1.810,.596)]
        model.mesh(nodes,[(0,1,2,3) if s<0 else (3,2,1,0)],19,0)
        for a,b in zip(nodes,nodes[1:]+nodes[:1]):
            model.beam(a,b,.015,0,8)
        model.beam((s*.42,1.334,1.57),(s*.14,1.39,1.556),.012,0,8)
        model.beam((s*.654,1.53,1.29),(s*.755,1.58,1.48),.027,18,12)
        model.box((s*.77,1.59,1.48),(.104,.18,.078),0,.019)
        model.box((s*.53,1.015,1.623),(.19,.13,.064),30,.022)
        model.box((s*.53,.925,1.625),(.155,.031,.050),23,.01)
        model.box((s*.69,.85,.43),(.092,.12,.38),18,.012)
        model.box((s*.64,.63,-.35),(.10,.22,.34),0,.022)
        model.box((s*.667,1.105,-.56),(.116,.426,1.80),1,.014)
        model.box((s*.673,1.34,-.56),(.133,.059,1.82),4,.01)
        for z in (-1.28,-.71,-.14):
            model.box((s*.731,1.105,z),(.031,.34,.052),4,.008)
        model.box((s*.61,.88,-1.552),(.168,.085,.081),0,.013)
        model.box((s*.61,.88,-1.60),(.102,.056,.018),1,.005)
    model.box((0,.626,1.627),(1.36,.148,.128),18,.031)
    model.box((0,1.0,1.579),(.94,.206,.05),0,.014)
    model.box((0,.903,-.6),(1.29,.138,1.87),18,.014)
    model.node('Tailgate',(0,.82,-1.57))
    model.box((0,1.056,-1.55),(1.25,.478,.067),1,.014)
    model.box((0,1.275,-1.574),(1.26,.055,.071),4,.009)
    for x in (-.405,.405):
        model.box((x,1.014,-1.586),(.068,.307,.037),4,.01)
    model.node('Body')


def worker_fittings(model, variant):
    model.node('Torso',(0,.86,0))
    for side in (-1,1):
        model.box((side*.142,1.235,.161),(.096,.178,.021),23,.004)
        model.box((side*.11,1.007,.164),(.13,.057,.020),30,.004)
        model.box((side*.155,1.134,.167),(.06,.056,.023),18,.008)
    model.box((0,1.09,.168),(.018,.25,.018),18,.004)
    model.node('Body')


def fittings(model, base, stage):
    if stage == 2 and base == 'Warehouse':
        for x in (1.05,6.95):
            model.box((x,1.1,.827),(.16,.12,.08),23,.008)
    if stage == 2 and base == 'Steelworks':
        model.node('Body')
        for y in (8.9,9.25,9.6):
            for x in (-.4,1.5):
                model.cyl((x,y,8),.548,.031,4)
    if stage == 2 and base == 'OreMine':
        for x in (5.58,8.42):
            model.box((x,5.86,6.55),(.085,.12,2.15),23,.008)


def bake(objects, plant, height):
    deps = bpy.context.evaluated_depsgraph_get()
    vertices, indices, unique = [], [], {}
    for obj in objects:
        ev = obj.evaluated_get(deps)
        mesh = ev.to_mesh()
        mesh.calc_loop_triangles()
        swatch = materials.index(obj.data.materials[0])
        matrix = obj.rotation_euler.to_matrix()
        for triangle in mesh.loop_triangles:
            for index in triangle.loops:
                point = U(matrix @ mesh.vertices[mesh.loops[index].vertex_index].co)
                normal = U(matrix @ mesh.corner_normals[index].vector)
                leaf = 1 if swatch in (8,12,13,25) else 0
                color = (leaf if plant else 1, min(1,max(.06,height*.85)) if plant else 1,1,
                         max(0,min(1,(point[1]+U(obj.location)[1])/max(.1,height))) if plant else 0)
                v = tuple(round(x,5) for x in (*point,*normal,(swatch%8+.5)/8,(swatch//8+.5)/4,*color))
                if v not in unique:
                    unique[v] = len(vertices)
                    vertices.append(v)
                indices.append(unique[v])
        ev.to_mesh_clear()
    return vertices, indices


def attach_rig(model, offset):
    rig = bpy.data.objects.new(model.name,None)
    scene.collection.objects.link(rig)
    rig.location = offset
    nodes = {}
    pivots = {name: objects[0].location.copy() for name, objects in model.parts.items()}
    for part in model.parts:
        node = bpy.data.objects.new(part,None)
        scene.collection.objects.link(node)
        nodes[part] = node
    for part, objects in model.parts.items():
        parent = model.parents.get(part)
        node = nodes[part]
        node.parent = nodes[parent] if parent else rig
        node.location = pivots[part] - pivots[parent] if parent else pivots[part]
        for obj in objects:
            obj.parent = node
            obj.location = (0,0,0)
        # Frame the keyed editorial pose independently of runtime path following.
        if part.endswith('Wheel') or 'TrackRoller' in part or part in ('Fan','Pulley'):
            axis = 1 if part in ('Fan','Pulley') else 0
            for frame in (1,25,49):
                node.rotation_euler[axis] = (frame-1)/48 * math.tau
                node.keyframe_insert(data_path='rotation_euler',index=axis,frame=frame,group=part)
        elif part in ('Boom','Stick','Bucket','Tailgate','Head','LeftLeg','RightLeg','LeftArm','RightArm','LeftShin','RightShin'):
            amplitude = {'Boom':.16,'Stick':-.23,'Bucket':.38,'Tailgate':-.75,'Head':.09,
                         'LeftLeg':.36,'RightLeg':-.36,'LeftArm':-.26,'RightArm':.26,
                         'LeftShin':.43,'RightShin':-.43}[part]
            for frame, weight in ((1,0),(13,1),(25,0),(37,-1),(49,0)):
                node.rotation_euler.x = amplitude * (abs(weight) if part in ('Tailgate',) else weight)
                node.keyframe_insert(data_path='rotation_euler',index=0,frame=frame,group=part)


def sample_motion():
    # These are small secondary motion layers. Root travel, clearance and sole
    # contact are handled by the Unity presentation rig.
    poses = {
        'Torso': [(1,0),(10,-1.05),(25,0),(39,1.05),(49,0)],
        'Head': [(1,0),(9,1.2),(17,.6),(26,0),(38,-1),(49,0)],
        'LeftForearm': [(1,0),(10,2.8),(24,0),(39,-2.5),(49,0)],
        'RightForearm': [(1,0),(10,-2.5),(24,0),(39,2.8),(49,0)],
        'Boom': [(1,0),(15,-.52),(30,.35),(42,.24),(49,0)],
        'Stick': [(1,0),(15,.7),(30,-.45),(42,.08),(49,0)],
        'Bucket': [(1,0),(15,-.68),(30,.38),(42,.38),(49,0)],
    }
    rig = bpy.data.collections.new('High secondary actions')
    scene.collection.children.link(rig)
    tracks = []
    for joint, keys in poses.items():
        control = bpy.data.objects.new(joint+' Motion',None)
        rig.objects.link(control)
        for frame, angle in keys:
            control.rotation_euler.x = math.radians(angle)
            control.keyframe_insert(data_path='rotation_euler',index=0,frame=frame,group=joint)
        samples = []
        for frame in range(1,50):
            scene.frame_set(frame)
            samples.append(round(math.degrees(control.rotation_euler.x),5))
        tracks.append({'Joint':joint,'Degrees':samples})
    output = destination / 'SecondaryMotion.json'
    output.write_text(json.dumps({'Tracks':tracks},separators=(',',':'))+'\n',encoding='utf-8')
    return hashlib.sha256(output.read_bytes()).hexdigest()


manifest = []
try:
    for i, name in enumerate(namespace['NAMES']):
        model = CloseModel(name,0)
        base, stage = name, 2
        for suffix, phase in (('Site',0),('Frame',1)):
            if name != suffix and name.endswith(suffix):
                base, stage = name[:-len(suffix)], phase
        call = lambda function,*args: namespace[function](model,*args)
        plant = name.startswith('Tree') or name in ('Grass','DryGrass','Clover','Fern','Flowers','Reeds','Shrub')
        if base in ('Camp','Warehouse','Bunkhouse'):
            call('support',base,stage)
        elif base in ('OreMine','Steelworks'):
            call('industry',base,stage)
        elif name in ('Truck','RecruitmentBus','ConstructionMachine'):
            if name == 'Truck':
                author_truck(model)
            else:
                call('vehicle',name)
            vehicle_fittings(model,name)
        elif name.startswith('Worker'):
            call('worker',int(name=='WorkerB'))
            worker_fittings(model,int(name=='WorkerB'))
        elif name.startswith('Tree'):
            call('tree',name)
        elif plant or name=='Pebbles':
            call('flora',name)
        else:
            call('props',name)
        fittings(model,base,stage)
        bpy.context.view_layer.update()
        height = max((U(obj.matrix_world @ Vector(corner))[1] for items in model.parts.values()
                      for obj in items for corner in obj.bound_box), default=1) if plant else 1
        output = destination / (name+'.bytes')
        total = 0
        with output.open('wb') as handle:
            handle.write(b'VLH1'+struct.pack('<i',len(model.parts)))
            for part, objects in model.parts.items():
                vertices, indices = bake(objects, plant, height)
                total += len(indices)//3
                label = part.encode('ascii')
                handle.write(bytes((len(label),))+label+struct.pack('<ii',len(vertices),len(indices)))
                for vertex in vertices:
                    handle.write(struct.pack('<12f',*vertex))
                handle.write(struct.pack('<'+'i'*len(indices),*indices))
        manifest.append({'model':name,'triangles':total,'sha256':hashlib.sha256(output.read_bytes()).hexdigest()})
        attach_rig(model, (i%8*18,i//8*18,0))
    motion_hash = sample_motion()
    scene.frame_start = 1
    scene.frame_end = 49
    scene.frame_set(1)
    light = bpy.data.objects.new('Soft daylight',bpy.data.lights.new('Soft daylight','SUN'))
    light.data.energy = 2.4
    light.data.angle = .15
    light.rotation_euler = (.55,-.65,-.38)
    scene.collection.objects.link(light)
    source_dir = Path(__file__).resolve().parent
    library = source_dir / 'vector-logistics-high.blend'
    bpy.data.libraries.write(str(library),{scene},compress=True)
    manifest_file = source_dir/'manifest.json'
    existing = json.loads(manifest_file.read_text(encoding='utf-8')) if manifest_file.exists() else {}
    existing.update(blender=bpy.app.version_string,baseModels=manifest,motionSha256=motion_hash)
    manifest_file.write_text(json.dumps(existing,indent=2)+'\n',encoding='utf-8')
    result = {'file':str(library),'models':len(manifest),'triangles':sum(row['triangles'] for row in manifest)}
finally:
    bpy.context.window.scene = previous
