"""Запускать в Blender. Общие редактируемые формы из Unity TownKit.json."""
import bpy, json, math
from pathlib import Path
from mathutils import Vector

ROOT=Path(r'C:\Users\leo\vector-logistics')
kit=json.loads((ROOT/'Assets/VectorLogistics/Resources/TownKit.json').read_text(encoding='utf-8'))
scene=bpy.data.scenes.new('M2 Town Kit')
bpy.context.window.scene=scene
colors=[(48,61,65),(28,111,110),(214,210,183),(138,152,155),(130,136,122),(28,33,36),(52,89,109),(112,87,61),(231,163,61),(130,70,50),(91,91,80),(170,181,179),(255,225,144),(48,47,45),(117,83,60),(73,97,109)]
materials=[]
for i,rgb in enumerate(colors):
    mat=bpy.data.materials.new('M2 finish '+str(i));mat.use_nodes=True
    bsdf=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value=tuple(v/255 for v in rgb)+(1,)
    bsdf.inputs['Roughness'].default_value=.65
    materials.append(mat)
report=[]
for i,model in enumerate(kit['Models']):
    xoffset=(i%2)*18;yoffset=(i//2)*18
    counts=[]
    for low in (False,True):
        col=bpy.data.collections.new(model['Kind']+(' LOD1' if low else ' LOD0'));scene.collection.children.link(col)
        col.hide_render=low;col.hide_viewport=low
        faces=0
        for j,b in enumerate(model['Boxes']):
            if low and b['Detail']:continue
            verts=[(sx*b['Width']/2,sz*b['Length']/2,sy*b['Height']/2) for sx,sz,sy in [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
            mesh=bpy.data.meshes.new(model['Kind']+' part '+str(j));mesh.from_pydata(verts,[],[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]);mesh.update()
            obj=bpy.data.objects.new(model['Kind']+' '+str(j),mesh);col.objects.link(obj)
            obj.location=(b['X']+xoffset,b['Z']+yoffset,b['Y']);obj.data.materials.append(materials[b['Finish']]);obj['construction_stage']=b['Stage'];obj['detail']=b['Detail'];faces+=12
        counts.append(faces)
    report.append(dict(kind=model['Kind'],lod0Triangles=counts[0],lod1Triangles=counts[1]))
world=bpy.data.worlds.new('M2 studio');scene.world=world;world.use_nodes=True
next(n for n in world.node_tree.nodes if n.type=='BACKGROUND').inputs['Color'].default_value=(.65,.7,.72,1)
next(n for n in world.node_tree.nodes if n.type=='BACKGROUND').inputs['Strength'].default_value=.6
light=bpy.data.lights.new('M2 sun','SUN');light.energy=2.4;light.angle=.18
sun=bpy.data.objects.new('M2 sun',light);scene.collection.objects.link(sun);sun.rotation_euler=(.5,-.4,-.5)
camera_data=bpy.data.cameras.new('M2 camera');camera=bpy.data.objects.new('M2 camera',camera_data);scene.collection.objects.link(camera)
camera.location=(-30,-43,43);target=Vector((12,12,2));camera.rotation_euler=(target-camera.location).to_track_quat('-Z','Y').to_euler();camera_data.type='ORTHO';camera_data.ortho_scale=52;scene.camera=camera
scene.render.resolution_x=1800;scene.render.resolution_y=1200;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
output=ROOT/'art-source/town';output.mkdir(parents=True,exist_ok=True)
(output/'mesh-budgets.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(output/'m2-town-kit.blend'))
scene.render.filepath=str(ROOT/'docs/reports/M2-20261106/town-kit-blender-v2.png')
bpy.ops.render.render(write_still=True)
print(json.dumps(report))
