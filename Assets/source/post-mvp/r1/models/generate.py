"""R1 industrial set: source-owned procedural Blender assets, three explicit LODs.

Run with Blender --background --factory-startup --python this_file. Legacy files are read-only.
"""
import ast, bpy, math, json, hashlib, sys
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[5]
SOURCE=ROOT/'assets/source/post-mvp/r1/models'
PUBLIC=ROOT/'apps/client/public/assets/post-mvp/r1/v1'
for folder in [SOURCE,PUBLIC/'models',PUBLIC/'previews',PUBLIC/'manifests']:folder.mkdir(parents=True,exist_ok=True)
# Reuse the original authored modeling primitives without executing its exporter.
legacy=ROOT/'assets/source/ux-v1/generate.py'
tree=ast.parse(legacy.read_text());functions=[node for node in tree.body if isinstance(node,(ast.FunctionDef,ast.Import,ast.ImportFrom))]
exec(compile(ast.Module(body=functions,type_ignores=[]),str(legacy),'exec'),globals())
COLORS={'dark':'#27343B','light':'#B8B7AB','accent':'#C59A42','wood':'#956E48','zinc':'#8D9C9E','oxide':'#934F3E'}
scene=None;materials={}
def platform(parent,radius):return cylinder('foundation',(0,0,.12),radius-.02,.24,'light',parent,24)
JOBS=[('port_terminal',port,8),('coal_mine',coal_mine,4.5),('coastal_freighter',vessel,None),
 ('iron_quarry',quarry,4.5),('logging_camp',logging,4),('coal_power_plant',power,5.5),
 ('coke_battery',coke,5),('blast_furnace',furnace,6),('sawmill',sawmill,4.5),
 ('module_assembly_plant',assembly,6.5),('machinery_assembly_plant',machinery,6.5),
 ('bulk_carrier',vessel,None),('container_ship',vessel,None),('island_base_variants',islands,None)]
if '--references' in sys.argv:JOBS=JOBS[:3]
if '--asset' in sys.argv:JOBS=[j for j in JOBS if j[0]==sys.argv[sys.argv.index('--asset')+1]]
BUILDINGS=['port_terminal','iron_quarry','coal_mine','logging_camp','coal_power_plant','coke_battery','blast_furnace','sawmill','module_assembly_plant','machinery_assembly_plant']
def find(root,name):return next((o for o in root.children_recursive if o.name==name),None)
def reparent_keep(obj,parent):
 bpy.context.view_layer.update();world=obj.matrix_world.copy();obj.parent=parent;obj.matrix_world=world
def add_contract(root,key,radius):
 base=group('base',root);working=group('working',root);owner=group('owner_accent',root)
 if radius:
  box('owner_panel',(0,-min(radius*.6,2),.32),(max(.35,radius*.13),.09,.32),'accent',owner)
 for name,position in [('audio_anchor',(0,0,2)),('selection_anchor',(0,0,1)),('input_anchor',(-1,0,.4)),('output_anchor',(1,0,.4))]:group(name,root,position)
 motion=[]
 def animate(node,axis='z',mode='rotate',low=0,high=math.pi*2,period=8):
  motion.append({'node':node.name,'parent':node.parent.name,'pivot':[0,0,0],'mode':mode,'axis':axis,'min':low,'max':high,'periodSeconds':period})
 if key=='iron_quarry':animate(find(root,'rotor'))
 elif key=='coal_mine':
  rotor=find(root,'rotor');rotor.name='hoist';animate(rotor)
 elif key=='port_terminal':
  parent=find(root,'waterfront')
  for x in [-2.4,2.4]:
   for y in [-8,-5,-2]:cylinder('bollard',(x,y,.25),.16,.4,'dark',parent,8)
  beam('quay_railing',(-2.8,-8,.8),(-2.8,1,.8),.055,'dark',parent)
  trolley=group('crane_trolley',parent,(0,-5,6.8));box('trolley_body',(0,0,0),(1,.8,.4),'dark',trolley);animate(trolley,'x','translate',-.7,.7,8)
 elif key=='logging_camp':
  node=group('manipulator',working,(-1,-1.8,1.3));beam('handling_arm',(0,0,0),(.8,.2,1.7),.14,'accent',node);animate(node,'y','oscillate',-.12,.12,7)
 elif key=='coal_power_plant':
  node=group('fan',working,(-1,-3.1,2));wheel=cylinder('ventilator',(0,0,0),.6,.15,'dark',node,12);wheel.rotation_euler.x=math.pi/2;beam('fan_blade',(-.5,0,0),(.5,0,0),.1,'accent',node);animate(node)
 elif key=='coke_battery':
  door=find(root,'oven_door');door.name='oven_door_panel';node=group('oven_door',working,(-2.8,-2.55,.6));reparent_keep(door,node);animate(node,'x','oscillate',0,.12,9)
 elif key=='blast_furnace':
  node=group('tap',working,(0,-2.6,1));box('tap_glow',(0,0,0),(.7,.25,.25),'accent',node);animate(node,'x','glow',.6,1,7);group('smoke_anchor',root,(0,0,7.5));group('slag_anchor',root,(2,-2,.4))
 elif key=='sawmill':
  node=group('feed',working,(1,-2.4,.65));box('feed_bed',(0,0,0),(1.2,.5,.3),'wood',node);animate(node,'x','translate',-.2,.2,6)
 elif key=='module_assembly_plant':
  for x in [-3.5,3.5]:beam('gantry_column',(x,-2,.2),(x,-2,5.5),.12,'dark',root)
  beam('gantry_frame',(-3.5,-2,5.5),(3.5,-2,5.5),.16,'accent',root)
  node=group('gantry_payload',working,(0,-2,4.3));box('module_payload',(0,0,0),(1.4,1,.6),'light',node);animate(node,'x','translate',-.8,.8,10)
 elif key=='machinery_assembly_plant':
  node=group('machine_hoist',working,(0,-2,3.5));box('hoist_load',(0,0,0),(.8,.8,.8),'accent',node);animate(node,'y','translate',-.3,.3,8)
 if key in ['coastal_freighter','bulk_carrier','container_ship']:
  group('wake_anchor',root,(0,9,0))
  if key=='coastal_freighter':
   cargo=find(root,'cargo_visual')
   for child in list(cargo.children_recursive):bpy.data.objects.remove(child,do_unlink=True)
   for y in [-4,-.7,2.6]:box('hatch_cover',(0,y,1.6),(4.6,2.9,.25),'light',cargo)
  elif key=='bulk_carrier':
   root.scale=(1.15,1.35,1)
   cargo=find(root,'cargo_visual')
   for child in list(cargo.children_recursive):bpy.data.objects.remove(child,do_unlink=True)
   for y in [-4,-.7,2.6]:box('bulk_hatch',(0,y,1.65),(4.8,2.9,.35),'light',cargo)
  else:
   root.scale=(1.1,1.18,1.1)
   cargo=find(root,'cargo_visual')
   for y in [-4,-.7,2.6]:box('upper_container',(0,y,3.85),(2.35,2.9,1.5),'accent',cargo)
 return motion
def world_bounds(objects):
 vertices=[o.matrix_world@Vector(v) for o in objects if o.type=='MESH' for v in o.bound_box]
 low=[min(v[i] for v in vertices) for i in range(3)];high=[max(v[i] for v in vertices) for i in range(3)]
 return low,high
def gltf_bounds(low,high):return {'min':[low[0],low[2],-high[1]],'max':[high[0],high[2],-low[1]]}
def file_ref(path):return {'url':'/'+str(path.relative_to(ROOT/'apps/client/public')),'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'bytes':path.stat().st_size}
def render_preview(key,low,high,silhouette=False,size=256):
 center=Vector([(low[i]+high[i])/2 for i in range(3)]);extent=max(high[i]-low[i] for i in range(3))
 cam_data=bpy.data.cameras.new('ReviewCamera');camera=bpy.data.objects.new('ReviewCamera',cam_data);scene.collection.objects.link(camera)
 camera.location=center+Vector((1,-1,math.sqrt(2)))*(extent*1.5);camera.rotation_euler=(center-camera.location).to_track_quat('-Z','Y').to_euler();cam_data.type='ORTHO';cam_data.ortho_scale=extent*1.3;cam_data.clip_end=max(1000,extent*10);scene.camera=camera
 scene.render.engine='BLENDER_WORKBENCH';scene.render.resolution_x=size;scene.render.resolution_y=size;scene.render.resolution_percentage=100
 scene.render.film_transparent=False;scene.display.shading.light='FLAT' if silhouette else 'STUDIO';scene.display.shading.color_type='SINGLE' if silhouette else 'MATERIAL';scene.display.shading.single_color=(0,0,0);scene.display.shading.show_shadows=not silhouette;scene.display.shading.show_cavity=not silhouette
 scene.display.shading.background_type='WORLD';scene.world=bpy.data.worlds.new('ReviewWorld');scene.world.color=(1,1,1) if silhouette else (.88,.9,.87)
 scene.view_settings.view_transform='Standard';scene.view_settings.exposure=0;scene.view_settings.gamma=1
 path=PUBLIC/'previews'/f'{key}_{"silhouette"+str(size) if silhouette else "color"}.png';scene.render.image_settings.file_format='PNG';scene.render.filepath=str(path);bpy.ops.render.render(write_still=True)
 bpy.data.objects.remove(camera,do_unlink=True);return file_ref(path)
assets=[]
for key,builder,radius in JOBS:
 scene=bpy.data.scenes.new('R1_'+key);bpy.context.window.scene=scene;scene.unit_settings.scale_length=1
 materials={k:material(k,color) for k,color in COLORS.items()}
 for name,mat in materials.items():
  shader=mat.node_tree.nodes.get('Principled BSDF');shader.inputs['Roughness'].default_value=.65 if name in ['dark','accent'] else .85;shader.inputs['Metallic'].default_value=.7 if name=='zinc' else .3 if name in ['dark','accent'] else .08
 root=group(key);builder(root);bpy.context.view_layer.update();motions=add_contract(root,key,radius);bpy.context.view_layer.update()
 for obj in root.children_recursive:
  if obj.type!='MESH':continue
  replacement=None
  if key in ['coke_battery','blast_furnace'] and obj.name.startswith(('oven','furnace','stove')):replacement='oxide'
  elif key in ['port_terminal','coal_power_plant','module_assembly_plant','machinery_assembly_plant','blast_furnace'] and 'roof' in obj.name:replacement='zinc'
  if replacement:
   for index in range(len(obj.data.materials)):obj.data.materials[index]=materials[replacement]

 meshes=[o for o in scene.objects if o.type=='MESH'];low,high=world_bounds(meshes)
 # A final composition fit preserves existing saved navigation/building envelopes.
 body=[]
 for obj in meshes:
  parent=obj.parent;dock=False
  while parent:
   if parent.name=='waterfront':dock=True
   parent=parent.parent
  if not dock:body.append(obj)
 hull=12.5 if key=='coastal_freighter' else 20 if key in ['bulk_carrier','container_ship'] else None
 limit=radius or hull
 if limit:
  extent=max(math.hypot((o.matrix_world@Vector(v)).x,(o.matrix_world@Vector(v)).y) for o in body for v in o.bound_box)
  fit=min(1,(limit-.04)/extent)
  # Never scale a historical footprint; fit the art inside that existing envelope.
  root.scale*=fit;bpy.context.view_layer.update();low,high=world_bounds(meshes)
 nodes={o.name for o in scene.objects};required=['base','working','owner_accent','audio_anchor','selection_anchor']
 if radius:required+=['input_anchor','output_anchor']
 if key=='port_terminal':required+=['terminal_body','waterfront','berth_anchor']
 if hull:required+=['hull','cargo_visual','bow_anchor','wake_anchor']
 required+=list({m['node'] for m in motions})
 for n in ['smoke_anchor','slag_anchor']:
  if n in nodes:required.append(n)
 previews={'color':render_preview(key,low,high),'silhouette64':render_preview(key,low,high,True,64),'silhouette150':render_preview(key,low,high,True,150)}
 source=SOURCE/(key+'.blend');bpy.data.libraries.write(str(source),{scene},fake_user=True)
 lods=[]
 for level in [0,1,2]:
  temporary=[]
  for obj in meshes:
   if level:
    mod=obj.modifiers.new('R1_LOD','DECIMATE');mod.ratio=.58 if level==1 else .24;temporary.append((obj,mod))
   obj.select_set(True)
  for obj in scene.objects:
   if obj.type=='EMPTY':obj.select_set(True)
  path=PUBLIC/'models'/f'{key}_lod{level}.glb'
  bpy.ops.export_scene.gltf(filepath=str(path),export_format='GLB',use_selection=True,use_active_scene=True,export_yup=True,export_apply=True,export_cameras=False,export_lights=False)
  triangles=0;deps=bpy.context.evaluated_depsgraph_get()
  for obj in meshes:
   evaluated=obj.evaluated_get(deps);data=evaluated.to_mesh();data.calc_loop_triangles();triangles+=len(data.loop_triangles);evaluated.to_mesh_clear()
  lods.append({**file_ref(path),'level':level,'triangles':triangles})
  for obj,mod in temporary:obj.modifiers.remove(mod)
  for obj in scene.objects:obj.select_set(False)
 used=sorted({mat.name for obj in meshes for mat in obj.data.materials})
 entry={'key':key,'role':'building' if radius else 'ship' if hull else 'terrain','active':key not in ['bulk_carrier','container_ship'],'source':str(source.relative_to(ROOT)),'provenanceId':key,'referenceRadius':radius,'hullRadius':hull,'origin':[0,0,0],'waterlineY':0 if hull else None,'boundingBox':gltf_bounds(low,high),'requiredNodes':required,'nodeMap':{n:n for n in required},'attachmentPoints':{},'materials':[{'name':name,'ownerAccent':name.startswith('vector_accent')} for name in used],'motions':motions,'lods':lods,'previews':previews}
 for name in required:
  if name.endswith('_anchor'):
   obj=scene.objects[name];p=obj.matrix_world.translation;entry['attachmentPoints'][name]={'node':name,'position':[p.x,p.z,-p.y]}
 assets.append(entry);print('R1_EXPORTED',key,sum(x['bytes'] for x in lods),flush=True)
 bpy.context.window.scene=bpy.data.scenes[0];objects=list(scene.objects);bpy.data.scenes.remove(scene)
 for obj in objects:
  if obj.name in bpy.data.objects:bpy.data.objects.remove(obj,do_unlink=True)
 for collection in [bpy.data.meshes,bpy.data.materials,bpy.data.worlds,bpy.data.cameras]:
  for item in list(collection):
   if item.users==0:collection.remove(item)
if '--asset' in sys.argv:
 previous=json.loads((PUBLIC/'manifests/models.json').read_text())['assets'];changed={a['key']:a for a in assets};assets=[changed.get(a['key'],a) for a in previous]
manifest={'schemaVersion':3,'assetSetVersion':'r1-industrial-v1','contentHash':'0'*64,'buildingModels':{k:k for k in BUILDINGS},'vesselModels':{'coastal_freighter':'coastal_freighter'},'legacyBuildingModels':{'mine_quarry':{'iron_quarry':'iron_quarry','coal_mine':'coal_mine'},'assembly_plant':{'module_assembly_plant':'module_assembly_plant','machinery_assembly_plant':'machinery_assembly_plant'}},'aliases':{'cargo_vessel':'coastal_freighter'},'assets':assets}
canonical=json.dumps({k:v for k,v in manifest.items() if k!='contentHash'},sort_keys=True,separators=(',',':'))
manifest['contentHash']=hashlib.sha256(canonical.encode()).hexdigest();(PUBLIC/'manifests/models.json').write_text(json.dumps(manifest,indent=2)+'\n')
(SOURCE/'jobs.json').write_text(json.dumps({'generator':str(Path(__file__).relative_to(ROOT)),'derivedPrimitives':str(legacy.relative_to(ROOT)),'blender':bpy.app.version_string,'palette':COLORS,'preview':'orthographic azimuth 45 elevation 45','assetIds':[a['key'] for a in assets]},indent=2)+'\n')
print(json.dumps({'models':len(assets),'lods':sum(len(a['lods']) for a in assets),'bytes':sum(l['bytes'] for a in assets for l in a['lods'])}),flush=True)
