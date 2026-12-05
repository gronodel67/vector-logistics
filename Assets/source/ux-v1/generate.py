"""Vector Logistics asset set. Execute this file through Blender MCP, not in the game.
Blender Z-up is converted to glTF Y-up by the exporter; bow points towards Blender -Y.
Only scenes created by this script are removed. The user's original scene is preserved.
"""
import bpy
import math
import json
import hashlib
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'assets/source/ux-v1'
PUBLIC = ROOT / 'apps/client/public/assets/ux-v1'
for directory in [SOURCE, PUBLIC / 'models', PUBLIC / 'previews']:
    directory.mkdir(parents=True, exist_ok=True)

COLORS = {'dark':'#344B52','light':'#D9DED4','accent':'#C7672B','grass':'#7D9866','wood':'#BE9464','ore':'#A65C36'}
scene = None
materials = {}
generated = []

def rgb(value):
    vals = [int(value[i:i+2], 16)/255 for i in (1,3,5)]
    return tuple(v/12.92 if v <= .04045 else ((v+.055)/1.055)**2.4 for v in vals) + (1,)

def material(key, color):
    mat = bpy.data.materials.new('vector_' + key)
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = rgb(color)
    shader.inputs['Roughness'].default_value = .72
    mat.diffuse_color = rgb(color)
    return mat

def group(name, parent=None, position=(0,0,0)):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.parent = parent
    obj.location = position
    return obj

def finish(obj, name, mat, parent):
    obj.name = name
    if mat: obj.data.materials.append(materials[mat])
    obj.parent = parent
    return obj

def box(name, at, size, mat='light', parent=None, rotation=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at)
    obj = bpy.context.object
    obj.scale = size
    obj.rotation_euler.z = rotation
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(obj,name,mat,parent)

def cylinder(name, at, radius, height, mat='dark', parent=None, vertices=12):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=height, location=at)
    return finish(bpy.context.object,name,mat,parent)

def beam(name, a, b, radius=.14, mat='dark', parent=None):
    a,b = Vector(a),Vector(b)
    obj = cylinder(name,(a+b)/2,radius,(b-a).length,mat,parent,8)
    obj.rotation_euler = (b-a).to_track_quat('Z','Y').to_euler()
    return obj

def mesh(name, vertices, faces, mat, parent=None):
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices,[],faces)
    data.update()
    obj = bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    return finish(obj,name,mat,parent)

def roof(name, cx,cy,z,width,length,rise,mat='accent',parent=None):
    w,l=width/2,length/2
    return mesh(name,[(cx-w,cy-l,z),(cx+w,cy-l,z),(cx+w,cy+l,z),(cx-w,cy+l,z),(cx,cy-l,z+rise),(cx,cy+l,z+rise)],[(0,1,4),(3,5,2),(0,4,5,3),(4,1,2,5),(0,3,2,1)],mat,parent)

def platform(parent,radius):
    return cylinder('foundation',(0,0,.12),radius-.02,.24,'dark',parent,24)

def windows(parent,x,y,z,count=4,axis='x'):
    for i in range(count):
        at=(x+i*.65,y,z) if axis=='x' else (x,y+i*.65,z)
        box('window',at,(.42,.035,.5) if axis=='x' else (.035,.42,.5),'dark',parent)

def hall(parent,w=5,l=5,h=2.4):
    box('hall',(0,0,h/2+.25),(w,l,h),'light',parent)
    roof('roof_accent',0,0,h+.25,w+.15,l+.15,.8,'accent',parent)
    windows(parent,-w/2+.7,-l/2-.02,1.7,max(2,int(w/.8)))
    box('door',(0,-l/2-.03,.9),(1.2,.08,1.3),'dark',parent)

def port(root):
    body=group('terminal_body',root)
    platform(body,8)
    box('terminal',(0,1,1.5),(6,4,2.5),'light',body)
    box('terminal_roof',(0,1,2.85),(6.25,4.25,.25),'dark',body)
    windows(body,-2.2,-1.03,1.7,7)
    for i in range(3):
        box('container',(-3+i*2.3,-3.1,.9),(2,2.4,1.3),'accent' if i%2==0 else 'light',body)
    waterfront=group('waterfront',root)
    box('quay',(0,-4,-.2),(6,12,.65),'light',waterfront)
    for x in (-2.4,2.4):
        for y in (-8,-3,1): cylinder('pile',(x,y,-1.9),.3,4,'dark',waterfront,8)
    for x in (-1.8,1.8): beam('crane_leg',(x,-3,.15),(x,-3,7),.18,'accent',waterfront)
    beam('crane_bridge',(-2,-3,7),(2,-3,7),.25,'accent',waterfront)
    beam('crane_jib',(0,-3,7),(0,-9,7),.2,'accent',waterfront)
    beam('crane_cable',(0,-8.5,7),(0,-8.5,2.4),.035,'dark',waterfront)
    group('berth_anchor',waterfront,(0,-11,0))

def quarry(root):
    body=group('quarry_body',root)
    platform(body,4.5)
    for r,z in [(3.6,.35),(2.6,.6),(1.6,.85)]: cylinder('terrace',(0,0,z),r,.35,'light',body,16)
    box('crusher',(-1.8,1.3,1.5),(2,1.6,1.8),'accent',body)
    beam('conveyor',(-1.5,1,1.6),(1.6,-1.8,2.6),.4,'dark',body)
    rotor=group('rotor',body,(1.6,-1.8,2.6))
    wheel=cylinder('wheel',(0,0,0),1,.35,'accent',rotor,12)
    wheel.rotation_euler.x=math.pi/2
    for i in range(8):
        a=2*math.pi*i/8
        box('bucket',(math.cos(a),0,math.sin(a)),(.38,.5,.35),'dark',rotor,rotation=a)

def logging(root):
    platform(root,4)
    box('shed',(-1,1,1.15),(3,2.8,1.8),'light',root)
    roof('shed_roof',-1,1,2.05,3.2,3,.8,'accent',root)
    for row in range(3):
        for j in range(3-row):
            obj=cylinder('timber',(1.4+j*.55+row*.25,-.7,.5+row*.45),.25,3,'wood',root,8)
            obj.rotation_euler.x=math.pi/2
    box('loader',(-1,-1.8,.8),(1.4,1.6,.9),'accent',root)
    for x in (-1.65,-.35):
        for y in (-2.3,-1.3):
            tire=cylinder('wheel',(x,y,.5),.35,.2,'dark',root,8)
            tire.rotation_euler.y=math.pi/2

def power(root):
    body=group('plant_body',root)
    platform(body,5.5)
    box('turbine_hall',(-1,-.5,1.6),(4.5,5,2.7),'light',body)
    box('turbine_roof',(-1,-.5,3),(4.8,5.25,.3),'accent',body)
    cylinder('stack',(2,1.4,4.5),.55,8.5,'light',body,12)
    cylinder('second_stack',(3.4,1.4,4),.5,7.5,'accent',body,12)
    box('coal_bunker',(2.2,-2,1.1),(2.4,2,1.7),'dark',body)
    for z in (5.3,6.5,7.7): cylinder('stack_band',(2,1.4,z),.57,.6,'accent',body,12)
    group('smoke_anchor',body,(2,1.4,8.8))
    for x in (-2,0):
        cylinder('cooling_tower',(x,2.8,2),1,3.5,'light',body,12)
        cylinder('tower_lip',(x,2.8,3.8),1.05,.2,'dark',body,12)
    windows(body,-2.8,-3.02,1.8,6)

def coke(root):
    platform(root,5)
    for x in (-2.8,-1.4,0,1.4,2.8):
        box('oven',(x,0,1.4),(1.2,5,2.3),'light',root)
        box('oven_door',(x,-2.53,1.2),(.75,.08,1.5),'accent',root)
        cylinder('vent',(x,1.4,3),.22,1.4,'dark',root,8)
    beam('gas_main',(-3.5,1.5,3.7),(3.5,1.5,3.7),.2,'accent',root)
    box('service_deck',(0,-3.2,.35),(6,1,.25),'dark',root)

def furnace(root):
    platform(root,6)
    cylinder('furnace',(0,0,3.3),1.7,5.8,'light',root,12)
    cylinder('furnace_crown',(0,0,6.7),1.2,1.2,'accent',root,12)
    for z in (1.4,3.3,5.1): cylinder('band',(0,0,z),1.8,.35,'dark',root,12)
    for x in (-2.5,2.5): beam('support',(x,0,.2),(x,0,6),.15,'dark',root)
    for y in (2.8,4.2): cylinder('stove',(-2,y,2.5),.75,4.4,'accent',root,10)
    box('casting_shed',(0,-3.1,1.15),(5,3.2,1.8),'light',root)
    roof('casting_roof',0,-3.1,2.05,5.3,3.4,.65,'dark',root)
    beam('hot_pipe',(-2,2.8,3.8),(0,0,4.2),.32,'dark',root)

def sawmill(root):
    platform(root,4.5)
    hall(root,4,4,2)
    for i in range(4): box('lumber',(2.8,-1.5+i*.8,.6),(1.3,.6,.7),'accent',root)
    cylinder('dust_cyclone',(-2.7,1,2),.6,3.5,'light',root,10)
    beam('extraction',(-2.7,1,3),(0,1,3),.18,'dark',root)

def assembly(root):
    body=group('plant_body',root)
    platform(body,6.5)
    hall(body,7,7,3)
    for x in (-2,0,2):
        box('skylight',(x,0,4.03),(1,4,.12),'light',body)
        box('loading_door',(x,-3.55,1.25),(1.5,.12,1.9),'dark',body)
    for y in (-1.5,0,1.5): box('finished_modules',(4.5,y,.7),(1.2,1.2,.9),'accent',body)

def vessel(root):
    polygon=[(-3,7),(-3,-6),(-1.8,-10),(0,-12),(1.8,-10),(3,-6),(3,7),(2,9),(-2,9)]
    vertices=[]
    for z,scale in [(-1.4,.65),(0,1),(1.2,1)]:
        vertices += [(x*scale,y*scale,z) for x,y in polygon]
    n=len(polygon)
    faces=[tuple(range(n-1,-1,-1)),tuple(range(2*n,3*n))]
    for layer in range(2):
        for i in range(n): faces.append((layer*n+i,layer*n+(i+1)%n,(layer+1)*n+(i+1)%n,(layer+1)*n+i))
    mesh('hull',vertices,faces,'dark',root)
    box('deck',(0,-.3,1.25),(5.65,13,.22),'light',root)
    cargo=group('cargo_visual',root)
    for x in (-1.35,1.35):
        for y in (-4,-.7,2.6):
            box('container',(x,y,2.25),(2.35,2.9,1.7),'accent',cargo)
            for dz in (.4,.8,1.2): box('container_rib',(x,y-1.47,1.5+dz),(2.15,.025,.04),'light',cargo)
    box('bridge',(0,6.2,2.6),(4.4,3.2,2.6),'light',root)
    box('wheelhouse',(0,6.2,4.15),(4.8,3.5,.6),'light',root)
    windows(root,-1.8,4.42,4.15,6)
    cylinder('funnel',(1,6,5.1),.4,1.2,'accent',root,10)
    beam('mast',(-1,6,4.5),(-1,6,7),.06,'dark',root)
    group('bow_anchor',root,(0,-12,1))

def islands(root):
    for v in range(4):
        g=group('island_variant_%02d'%(v+1),root)
        vertices=[(0,0,8)]
        rings=[(70,8),(110,4),(140,0),(146,-4)]
        for r,z in rings:
            for i in range(32):
                a=2*math.pi*i/32
                variation=1+.04*math.sin(a*3+v)+.02*math.cos(a*5+v)
                vertices.append((r*math.cos(a)*variation,r*math.sin(a)*variation,z))
        faces=[]
        for i in range(32): faces.append((0,1+i,1+(i+1)%32))
        for j in range(3):
            for i in range(32): faces.append((1+j*32+i,1+j*32+(i+1)%32,1+(j+1)*32+(i+1)%32,1+(j+1)*32+i))
        obj=mesh('terrain',vertices,faces,'light',g)
        obj.data.materials.append(materials['accent'])
        obj.data.materials.append(materials['dark'])
        for face in obj.data.polygons: face.material_index=0 if face.index<64 else 1 if face.index<96 else 2


def coal_mine(root):
    platform(root,4.5)
    for x in (-1.8,1.8):
        for y in (-1,1): beam('headframe_leg',(x,y,.2),(x*.6,y*.6,6),.16,'dark',root)
    box('headframe_deck',(0,0,5.8),(3.2,2.4,.3),'accent',root)
    rotor=group('rotor',root,(0,0,6.3))
    wheel=cylinder('hoist_wheel',(0,0,0),.9,.25,'dark',rotor,16)
    wheel.rotation_euler.x=math.pi/2
    box('mine_house',(-2.2,1,1.2),(2,2.5,1.8),'light',root)
    beam('coal_conveyor',(0,0,1),(2.8,-2.2,.5),.4,'dark',root)
    for x,y,r in [(2,1.9,.8),(2.9,1.4,.6),(1.2,2.5,.55)]:
        cylinder('coal_heap',(x,y,.65),r,1,'dark',root,7)

def machinery(root):
    body=group('plant_body',root)
    platform(body,6.5)
    box('factory',(0,0,1.8),(7.2,6.4,3.2),'light',body)
    for x in (-2.4,0,2.4):
        roof('sawtooth_roof',x,0,3.4,2.4,6.6,1.2,'dark',body)
        box('skylight',(x,0,4.1),(.4,5,.2),'light',body)
    for x in (-2,0,2):box('loading_door',(x,-3.25,1.3),(1.4,.12,2.2),'dark',body)
    for x in (-4.5,4.5):beam('crane_support',(x,-2,.2),(x,-2,4.2),.18,'accent',body)
    beam('crane_bridge',(-4.5,-2,4.2),(4.5,-2,4.2),.24,'accent',body)
    for y in (-1,1.3):
        box('machine_base',(4.4,y,.6),(1.4,1.4,.7),'dark',body)
        cylinder('machine_gear',(4.4,y,1.2),.6,.3,'accent',body,12)
    group('roof_accent',body)

JOBS=[
 ('island_base_variants',islands,None,['island_variant_01','island_variant_02','island_variant_03','island_variant_04']),
 ('port_terminal',port,8,['terminal_body','waterfront','berth_anchor']),
 ('iron_quarry',quarry,4.5,['quarry_body','rotor']),
 ('coal_mine',coal_mine,4.5,['rotor']),
 ('logging_camp',logging,4,[]),('coal_power_plant',power,5.5,['plant_body','smoke_anchor']),
 ('coke_battery',coke,5,[]),('blast_furnace',furnace,6,[]),('sawmill',sawmill,4.5,[]),
 ('module_assembly_plant',assembly,6.5,['plant_body','roof_accent']),
 ('machinery_assembly_plant',machinery,6.5,['plant_body','roof_accent']),
 ('coastal_freighter',vessel,None,['hull','cargo_visual','bow_anchor'])]

def generate(render_previews=True):
    global scene,materials
    original_scene=bpy.context.window.scene
    for key,builder,radius,nodes in JOBS:
        scene=bpy.data.scenes.new('VectorAsset_'+key)
        bpy.context.window.scene=scene
        scene.unit_settings.scale_length=1
        materials={k:material(k,c) for k,c in COLORS.items()}
        root=group(key)
        builder(root)
        meshes=[o for o in scene.objects if o.type=='MESH']
        for obj in meshes:
            bpy.context.view_layer.objects.active=obj
            obj.select_set(True)
            bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
            obj.select_set(False)
        vertices=[o.matrix_world@Vector(v) for o in meshes for v in o.bound_box]
        low=[min(v[i] for v in vertices) for i in range(3)]
        high=[max(v[i] for v in vertices) for i in range(3)]
        for obj in scene.objects: obj.select_set(True)
        formats=[i.identifier for i in bpy.ops.export_scene.gltf.get_rna_type().properties['export_format'].enum_items]
        if not formats:
            import io_scene_gltf2
            declaration=next(c.__annotations__['export_format'] for c in io_scene_gltf2.ExportGLTF2.__mro__ if 'export_format' in getattr(c,'__annotations__',{}))
            formats=[item[0] for item in declaration.keywords['items'](None,bpy.context)]
        export_format=next(f for f in formats if f=='GLB')
        path=PUBLIC/'models'/(key+'.glb')
        bpy.ops.export_scene.gltf(filepath=str(path),export_format=export_format,use_selection=True,use_active_scene=True,export_yup=True,export_apply=True,export_cameras=False,export_lights=False)
        for obj in scene.objects: obj.select_set(False)
        center=Vector([(low[i]+high[i])/2 for i in range(3)])
        extent=max(high[i]-low[i] for i in range(3))
        cam_data=bpy.data.cameras.new('PreviewCamera')
        camera=bpy.data.objects.new('PreviewCamera',cam_data)
        scene.collection.objects.link(camera)
        camera.location=center+Vector((1,-1,1))*(extent*1.5)
        camera.rotation_euler=(center-camera.location).to_track_quat('-Z','Y').to_euler()
        cam_data.type='ORTHO'
        cam_data.ortho_scale=extent*1.5
        cam_data.clip_end=max(1000,extent*10)
        scene.camera=camera
        for engine in ['BLENDER_WORKBENCH','BLENDER_WORKBENCH_NEXT']:
            try: scene.render.engine=engine; break
            except TypeError: continue
        scene.render.resolution_x=800
        scene.render.resolution_y=650
        scene.render.resolution_percentage=100
        scene.display.shading.light='STUDIO'
        scene.display.shading.color_type='MATERIAL'
        scene.display.shading.show_shadows=True
        scene.display.shading.show_cavity=True
        scene.display.shading.background_type='WORLD'
        scene.world=bpy.data.worlds.new('PreviewWorld')
        scene.world.color=(.82,.85,.83)
        scene.render.image_settings.file_format=next(i.identifier for i in scene.render.image_settings.bl_rna.properties['file_format'].enum_items if i.identifier=='PNG')
        scene.render.filepath=str(PUBLIC/'previews'/(key+'.png'))
        bpy.data.libraries.write(str(SOURCE/(key+'.blend')),{scene},fake_user=True)
        if render_previews: bpy.ops.render.render(write_still=True)
        entry={'key':key,'url':'/assets/ux-v1/models/'+key+'.glb','sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'bytes':path.stat().st_size,'source':'assets/source/ux-v1/'+key+'.blend','license':'CC0-1.0','triangles':sum(len(o.data.polygons)*2 for o in meshes),'materials':len(materials),'requiredNodes':nodes,'referenceRadius':radius,'accentMaterial':materials['accent'].name,'origin':[0,0,0],'forward':'+Z','boundingBox':{'min':[low[0],low[2],-high[1]],'max':[high[0],high[2],-low[1]]}}
        if key=='coastal_freighter': entry.update({'hullRadius':12.5,'waterlineOffset':0,'length':21,'width':6})
        generated.append(entry)
        print('EXPORTED',key,path.stat().st_size)
        bpy.context.window.scene=original_scene
        objects=list(scene.objects)
        bpy.data.scenes.remove(scene)
        for obj in objects:
            bpy.data.objects.remove(obj,do_unlink=True)
        for data in list(bpy.data.meshes)+list(bpy.data.materials)+list(bpy.data.cameras)+list(bpy.data.worlds):
            if data.users==0: type_collection='meshes' if isinstance(data,bpy.types.Mesh) else 'materials' if isinstance(data,bpy.types.Material) else 'cameras' if isinstance(data,bpy.types.Camera) else 'worlds'; getattr(bpy.data,type_collection).remove(data)
    manifest={'schemaVersion':2,'assetSetVersion':'ux-v1-industrial-v2','generator':{'method':'Blender CLI procedural export','blender':bpy.app.version_string,'script':'assets/source/ux-v1/generate.py'},'assets':generated,'buildingModels':{'port_terminal':'port_terminal','iron_quarry':'iron_quarry','coal_mine':'coal_mine','logging_camp':'logging_camp','coal_power_plant':'coal_power_plant','coke_battery':'coke_battery','blast_furnace':'blast_furnace','sawmill':'sawmill','module_assembly_plant':'module_assembly_plant','machinery_assembly_plant':'machinery_assembly_plant'}}
    manifest['aliases']={'mine_quarry':'iron_quarry','assembly_plant':'module_assembly_plant','cargo_vessel':'coastal_freighter'}
    manifest['buildingStyles']={'coal_mine': {'accent': '#526169'}, 'iron_quarry': {'accent': '#c97637'}, 'module_assembly_plant': {'accent': '#c69c63'}, 'machinery_assembly_plant': {'accent': '#527f91'}}
    (PUBLIC/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
    (SOURCE/'jobs.json').write_text(json.dumps({'style':'Low-Poly Modern Industrial','palette':COLORS,'blender':bpy.app.version_string,'export':{'format':'GLB','YUp':True,'selfContained':True},'jobs':[{'key':key,'footprintRadius':r,'requiredNodes':nodes,'description':'Generate named industrial geometry using generate.py; origin at base; three shared palette materials; bow along glTF +Z.'} for key,_,r,nodes in JOBS]},indent=2)+'\n')
    print(json.dumps({'exported':len(generated),'bytes':sum(a['bytes'] for a in generated),'blender':bpy.app.version_string}))

generate()
