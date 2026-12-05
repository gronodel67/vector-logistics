"""Original VL detail set, authored in the connected Blender through MCP.
Run with exec(compile(path.read_text(), str(path), 'exec'), {'__file__':str(path)}).
Does not remove or modify the user's scene. Metres; Unity +Y up/+Z front.
JSON is an explicit mesh interchange, not a substitute for the editable .blend.
"""
import bpy, math, json, random, hashlib
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT/'Assets/VectorLogistics/Art/DetailModels'
OUT.mkdir(parents=True, exist_ok=True)
SOURCE = Path(__file__).resolve().parent
scene = bpy.data.scenes.new('VL_Detail_20261103')
bpy.context.window.scene=scene
collection = scene.collection
COLORS = ['202C36','EE785C','E6E9E5','788B92','B1C2C7','7F9B8C','3F9EAE','788B92','326A63','414D55','E6E9E5','675C54','255B54','55917A','B8BAA2','C7C7AF','596D77','D1D4C5','4B6470','263F4C','1D2A30','D9B89B','A98D71','FFAC69','859586','A2B29E','8B9D87','9EAAA8','6BB9BF','42BFC1','BDCAC7','7E5950']
materials=[]
for i,c in enumerate(COLORS):
    m=bpy.data.materials.new('VLDP_%02d'%i); m.diffuse_color=tuple((int(c[j:j+2],16)/255)**2.2 for j in (0,2,4))+(1,); m.roughness=.78
    m.use_nodes=True;m.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=m.diffuse_color;m.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value=.78;materials.append(m)

def B(p): return (p[0],-p[2],p[1])
def U(p): return (p[0],p[2],-p[1])

class Model:
    def __init__(self,name,lod):
        self.name=name; self.lod=lod; self.parts={}; self.parents={}; self.part='Body'; self.pivot=(0,0,0); self.rng=random.Random(9173)
    def node(self,name,pivot=(0,0,0),parent=''):
        self.part=name; self.pivot=pivot; self.parents[name]=parent
    def mesh(self,verts,faces,color,bevel=0,smooth=False):
        data=bpy.data.meshes.new('VLDP_'+self.name+'_'+self.part)
        data.from_pydata([B(tuple(v[i]-self.pivot[i] for i in range(3))) for v in verts],[],faces); data.materials.append(materials[color]); data.update()
        obj=bpy.data.objects.new(data.name,data); collection.objects.link(obj)
        obj.location=B(self.pivot)
        for p in data.polygons:p.use_smooth=smooth
        if bevel and self.lod==0:
            mod=obj.modifiers.new('Small manufactured edge','BEVEL'); mod.width=bevel; mod.segments=1
        if self.lod==2:
            mod=obj.modifiers.new('Distant silhouette','DECIMATE');mod.ratio=.5
        self.parts.setdefault(self.part,[]).append(obj)
        return obj
    def box(self,p,s,c=2,bevel=.025):
        verts=[(p[0]+x*s[0]/2,p[1]+y*s[1]/2,p[2]+z*s[2]/2) for x,y,z in [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
        return self.mesh(verts,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],c,bevel)
    def beam(self,a,b,r=.07,c=18,n=None,r2=None):
        n=n or (10 if self.lod==0 else 6); direction=Vector(b)-Vector(a); q=direction.normalized(); side=q.cross(Vector((0,0,1)))
        if side.length<.01:side=q.cross(Vector((1,0,0)))
        side.normalize(); up=q.cross(side).normalized(); verts=[]
        for p,rad in [(a,r),(b,r if r2 is None else r2)]:
            for j in range(n):verts.append(tuple(Vector(p)+(side*math.cos(j*math.tau/n)+up*math.sin(j*math.tau/n))*rad))
        faces=[tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
        return self.mesh(verts,faces,c,0,True)
    def cyl(self,p,r,h,c=18,n=None,r2=None):return self.beam((p[0],p[1]-h/2,p[2]),(p[0],p[1]+h/2,p[2]),r,c,n,r2)
    def blob(self,p,s,c=8,seed=0):
        rng=random.Random(seed); n=8 if self.lod==0 else 5; rings=4 if self.lod==0 else 2; v=[(p[0],p[1]-s[1],p[2])]
        for row in range(1,rings+1):
            a=-math.pi/2+math.pi*row/(rings+1)
            for j in range(n):
                b=j*math.tau/n+row*.19; k=rng.uniform(.87,1.13)
                v.append((p[0]+math.cos(a)*math.cos(b)*s[0]*k,p[1]+math.sin(a)*s[1],p[2]+math.cos(a)*math.sin(b)*s[2]*k))
        v.append((p[0],p[1]+s[1],p[2])); faces=[]
        for j in range(n):faces.append((0,1+(j+1)%n,1+j));faces.append((len(v)-1,1+(rings-1)*n+j,1+(rings-1)*n+(j+1)%n))
        for row in range(rings-1):
            for j in range(n):a=1+row*n+j;b=1+row*n+(j+1)%n;faces.append((a,b,b+n,a+n))
        return self.mesh(v,[tuple(reversed(face)) for face in faces],c)
    def roof(self,cx,cz,y,w,d,rise=.7):
        self.mesh([(cx-w/2,y,cz-d/2),(cx+w/2,y,cz-d/2),(cx+w/2,y,cz+d/2),(cx-w/2,y,cz+d/2),(cx,y+rise,cz-d/2),(cx,y+rise,cz+d/2)],[(0,4,1),(3,2,5),(0,3,5,4),(1,4,5,2),(0,1,2,3)],0)
    def rail(self,a,b,y=0):
        self.beam(a,b,.035,4,6)
        if self.lod==0:
            for t in (0,.5,1):
                p=Vector(a).lerp(Vector(b),t);self.beam(p-Vector((0,.8,0)),p,.035,4,6)
    def windows(self,x,z,y,count=3,floors=1,spacing=2):
        for f in range(floors):
            for k in range(count):
                a=x+k*spacing;h=y+f*2.45
                self.box((a,h,z),(1.05,1.1,.07),19,0)
                if self.lod==0:
                    self.box((a,h-.59,z-.04),(1.2,.08,.16),4,0);self.box((a,h,z-.05),(.045,1.08,.035),4,0)
    def stairs(self,x,z,y,width=.9):
        count=8 if self.lod==0 else 4
        for i in range(count):self.box((x,y+(i+1)*2.4/count,z+i*2.4/count),(width,.12,2.4/count+.05),18,0)
        self.rail((x+width/2,y+1,z),(x+width/2,y+3.4,z+2.4))
    def ribbed(self,x,y,z,w,h,count=10):
        self.box((x,y,z),(w,h,.08),18,0)
        if self.lod==0:
            for j in range(count):self.box((x,y-h/2+j*h/count,z-.055),(w,.025,.025),4,0)

def support(m,kind,stage=2):
    w=12 if kind=='Camp' else 8;d=w;cx=(w-4)/2;cz=(d-4)/2
    m.box((cx,.08,cz),(w-.15,.16,d-.15),27,0)
    if kind=='Camp':
        for x in (0,5):
            m.box((x,.35,4),(3.8,.5,5.8),18)
            m.box((x,1.9,4),(3.8,2.6,5.8),2);m.box((x,3.25,4),(4.1,.18,6.05),0)
            m.box((x,1.7,1.06),(.85,2.1,.08),8);m.windows(x-1.1,1.04,2,1)
            m.box((x,.4,.8),(2.5,.2,.8),18)
            if m.lod==0:
                for k in range(8):m.box((x-1.8+k*.51,1.9,1.08),(.025,2.5,.03),4,0)
                m.cyl((x+1.2,3.55,4),.24,.5,4)
        m.box((3,.4,0),(1.5,.8,1.2),22)
        return
    height=7.5 if kind=='Bunkhouse' else 4.5
    if stage==2:
        m.box((2,height/2+.15,2),(7.6,height,7.6),2);m.roof(2,2,height+.15,8,8,.3 if kind=='Bunkhouse' else .9)
    else:
        for x in (-1.7,2,5.7):
            for z in (-1.7,5.7):m.beam((x,.2,z),(x,height,z),.1,18,6)
        for y in (height, height/2):
            for z in (-1.7,5.7):m.beam((-1.7,y,z),(5.7,y,z),.1,18,6)
        if stage==1:
            m.box((2,height/2,5.7),(7.5,height,.1),2);m.box((-1.7,height/2,2),(.1,height,7.5),2);m.roof(2,2,height,8,8,.6)
        m.box((0,.35,0),(1.4,.5,2),22)
        return
    if kind=='Warehouse':
        for k in range(3):
            x=-.45+k*2.45;m.ribbed(x,1.75,-1.85,1.95,3.1)
            m.box((x,3.5,-2),(2.2,.18,.5),1);m.box((x,.23,-2.1),(2.2,.32,.8),4)
            for side in (-1,1):m.box((x+side*1.04,.7,-2.05),(.1,1.3,.12),1,0)
        for x in (-1.75,5.75):m.box((x,2.3,-1.85),(.11,4.6,.12),8)
        if m.lod==0:
            for z in range(7):m.box((2,5.15,0+z*.75),(6,.03,.06),18,0)
            m.box((6,1.3,3),(.18,2.5,1.1),8);m.cyl((5.8,3.8,5),.12,2,18)
    else:
        m.windows(-.5,-1.84,1.65,3,3,2.3)
        for f in range(3):
            m.box((2,.2+f*2.45,2),(7.7,.12,7.7),4,0)
            m.stairs(5.95,0,.1+f*2.4)
        m.box((-1.82,3.7,2),(.12,7.1,.5),1,0)
        if m.lod==0:
            for z in (0,2,4):m.box((-1.84,6.6,z),(.1,.7,1),19,0)
            for x in (0,3.5):m.box((x,7.95,3),(1.1,.4,1),4)

def industry(m,kind,stage=2):
    m.box((4,.08,4),(11.8,.16,11.8),27,0)
    if stage<2:
        for x in (0,4,8):
            for z in (1,8):m.beam((x,0,z),(x,5.2,z),.13,18,6)
        for z in (1,8):m.beam((0,5.2,z),(8,5.2,z),.14,18,6)
        if stage==1:
            m.box((4,2.5,8),(8,5,.12),2);m.roof(4,4.5,5.2,8.5,7.5,.8)
            if kind=='Steelworks':m.cyl((-.4,4,7),.55,8,18)
        m.box((3,.3,2),(2,.5,2),22);return
    if kind=='OreMine':
        for x in (5.5,8.5):
            for z in (5,8):m.beam((x,.2,z),(x,5.8,z),.12,18,6)
        m.box((7,5.6,6.5),(3.5,.25,3.6),4)
        m.cyl((7,4.5,6.5),1.7,1.8,4,10,.55)
        m.box((7,5.8,6.5),(3.7,.25,3.8),0)
        a=Vector((-.5,1,0));b=Vector((7,4.3,6));side=Vector((.55,0,-.68))
        for off in (-1,1):m.beam(a+side*off,b+side*off,.1,18,6)
        m.beam(a,b,.36,0,6)
        for k in range(5):
            t=k/4;p=a.lerp(b,t);m.beam((p.x,0,p.z),p,.09,4,6)
            if m.lod==0:m.beam(p-side,p+side,.08,4,6);m.beam(a.lerp(b,min(1,t+.25))-side,p+side,.035,4,6)
        m.box((9,1.45,1),(2.3,2.8,3.4),2);m.box((9,2.9,1),(2.5,.18,3.6),0);m.windows(9,-.74,1.9,1)
        m.blob((2,.8,7),(2.6,1.2,2),3,14)
        m.stairs(5.1,3.2,0,.8)
        m.rail((5.3,6.5,4.7),(8.8,6.5,4.7));m.rail((8.8,6.5,4.7),(8.8,6.5,8.2))
        if m.lod==0:
            for k in range(4):m.box((9,2.4-k*.35,-.77),(1.5,.14,.04),19,0)
            m.cyl((6,6.2,6),.3,.7,1);m.beam((7,1,7),(7,3.8,7),.38,18)
    else:
        m.box((5,2.65,4.5),(7.8,5.2,6.8),2);m.roof(5,4.5,5.3,8.2,7.2,1)
        m.ribbed(5,1.8,1.06,3.2,3.3);m.box((5,3.6,.85),(3.6,.2,.65),1)
        for x in (-.4,1.5):
            m.cyl((x,5.7,8),.52,11.4,18,12);m.cyl((x,10.3,8),.54,.65,1);m.cyl((x,11.45,8),.66,.2,0)
        m.cyl((-.2,2.4,2),1.35,4.7,4,12);m.cyl((-.2,4.9,2),1.35,.45,18,12,.3)
        m.beam((-.2,4.9,2),(2.4,4.9,2),.3,18);m.beam((2.4,4.9,2),(2.4,3.8,2),.3,18)
        m.box((7.8,2.7,1.03),(1.3,3.5,.15),0)
        for k in range(5):m.box((7.8,1.3+k*.6,.92),(1.2,.17,.13),18,0)
        m.box((5,4.7,1),(7.4,.3,.15),1)
        if m.lod==0:
            for z in (3,4.5,6):m.box((8.94,2.9,z),(.1,1.1,1.1),19,0)
            m.stairs(8.7,6,0,.8)
            m.cyl((3,6.6,4),.35,.8,18);m.box((5,5.7,4),(1.5,.25,2.8),4)
        m.rail((-.9,5.2,.5),(-.9,5.2,3.5))
    # Serviceable low-poly mechanisms, kept within the reserved industrial plot.
    pivot=(7,6.15,6.5) if kind=='OreMine' else (5,4.25,.88)
    m.node('Pulley' if kind=='OreMine' else 'Fan',pivot)
    m.beam((pivot[0],pivot[1],pivot[2]-.06),(pivot[0],pivot[1],pivot[2]+.06),.17,18,8)
    for k in range(4):
        a=k*math.tau/4;dx=math.cos(a);dy=math.sin(a)
        m.beam((pivot[0]+dx*.12,pivot[1]+dy*.12,pivot[2]),(pivot[0]+dx*.58,pivot[1]+dy*.58,pivot[2]),.09,4,6)
    m.node('Body')

def wheels(m,long=False):
    for x in (-.67,.67):
        for z in (-1.05,1.05):
            m.node(('Left' if x<0 else 'Right')+('RearWheel' if z<0 else 'FrontWheel'),(x,.36,z))
            m.beam((x-.12,.36,z),(x+.12,.36,z),.34,20,12 if m.lod==0 else 8)
            if m.lod<2:m.beam((x-.13,.36,z),(x+.13,.36,z),.16,4,8)
            m.box((x+(-.145 if x<0 else .145),.36,z),(.015,.24,.055),18,0)
    m.node('Body')

def vehicle(m,kind):
    if kind=='ConstructionMachine':
        for x in (-.78,.78):
            m.box((x,.35,0),(.45,.6,2.8),20)
            for k,z in enumerate((-1,-.5,0,.5,1)):
                m.node(('Left' if x<0 else 'Right')+'TrackRoller'+str(k),(x,.36,z))
                m.beam((x-.24,.36,z),(x+.24,.36,z),.24,18,8 if m.lod==0 else 6)
                m.box((x+(-.241 if x<0 else .241),.36,z),(.012,.24,.045),4,0)
            m.node('Body')
            if m.lod==0:
                for z in range(12):m.box((x,.67,-1.3+z*.23),(.46,.045,.12),18,0)
        m.cyl((0,.85,0),.7,.35,18);m.box((0,1.2,-.25),(1.9,.6,1.8),1)
        m.box((-.45,1.95,.15),(.9,1.3,1.25),2);m.box((-.45,2.05,.79),(.72,.8,.045),19,0)
        m.box((-.92,2.05,.2),(.045,.8,.95),19,0);m.box((-.45,2.64,.15),(1.02,.12,1.4),0)
        a=(.48,1.35,.5);b=(.48,3.1,1.65);c=(.48,1.2,2.55)
        m.node('Boom',a);m.beam(a,b,.18,1,8);m.beam((.48,1.4,.6),(.48,2.7,1.8),.06,4,8)
        m.node('Stick',b,'Boom');m.beam(b,c,.14,1,8);m.beam((.48,2.95,1.7),(.48,1.6,2.3),.055,4,8)
        m.node('Bucket',c,'Stick');m.box((.48,.85,2.6),(1.1,.6,.7),0)
        if m.lod==0:
            for x in (.15,.45,.75):m.box((x,.62,2.95),(.12,.16,.25),4,0)
        m.node('Body')
        if m.lod==0:
            for k in range(4):m.box((.4,1.3,-1.18),(.1,.3,.05),0,0)
        return
    wheels(m);m.box((0,.65,0),(1.35,.3,2.9),0)
    if kind=='Truck':
        m.box((0,1.25,1),(1.35,1.45,1.15),2);m.box((0,1.62,1.6),(1.13,.6,.05),19,0)
        for x in (-.69,.69):
            m.box((x,1.6,1),(.035,.6,.8),19,0);m.box((x*.95,1.1,-.6),(.12,.6,1.9),1)
            if m.lod==0:m.beam((x,1.55,1.4),(x*1.12,1.55,1.48),.035,18,6);m.box((x*1.12,1.6,1.48),(.13,.22,.08),0)
        m.box((0,.91,-.6),(1.35,.15,1.9),18)
        m.node('Tailgate',(0,.82,-1.57));m.box((0,1.1,-1.57),(1.3,.6,.1),1);m.node('Body')
        m.box((0,.98,1.61),(1.25,.28,.08),0);m.box((0,.6,1.64),(1.4,.15,.12),18)
        if m.lod==0:
            for x in (-.48,.48):m.box((x,1.04,1.67),(.23,.14,.05),30)
            for z in (-1.3,-.7,-.1):
                for x in (-.72,.72):m.box((x,1.18,z),(.06,.65,.065),4,0)
            m.box((0,2.01,1),(1.4,.07,1.2),2);m.cyl((-.5,.65,-.2),.2,.4,4)
    else:
        m.box((0,1.3,0),(1.36,1.8,3.2),2);m.box((0,2.24,0),(1.4,.12,3.3),0)
        for x in (-.7,.7):
            for z in (-1.13,-.38,.38,1.13):m.box((x,1.65,z),(.04,.6,.6),19,0)
            m.box((x,1,0),(.05,.14,3.1),8,0)
        m.box((0,1.6,1.63),(1.15,.7,.04),19,0);m.box((0,.85,1.66),(1.2,.18,.08),1)

def worker(m,variant=0):
    m.box((0,.82,0),(.43,.12,.3),0)
    m.node('Torso',(0,.86,0))
    m.box((0,1.13,0),(.43,.57,.28),1);m.box((0,1.42,0),(.42,.08,.28),18)
    m.node('Head',(0,1.45,0),'Torso')
    m.blob((0,1.61,.01),(.15,.2,.15),21 if variant==0 else 22,3)
    m.cyl((0,1.81,0),.21,.08,2,10);m.blob((0,1.83,0),(.19,.12,.17),2,5)
    m.node('Torso',(0,.86,0))
    for x in (-.13,.13):m.box((x,1.17,.15),(.045,.42,.015),30,0)
    m.box((0,.93,.16),(.39,.06,.02),30,0)
    m.node('Body')
    if m.lod==0:m.box((.24,.87,0),(.12,.18,.13),22);m.box((0,.83,.17),(.1,.07,.025),4,0)
    for side in (-1,1):
        prefix='Left' if side<0 else 'Right';x=side*.13
        m.node(prefix+'Leg',(x,.83,0));m.box((x,.65,0),(.19,.36,.23),18)
        m.node(prefix+'Shin',(x,.47,0),prefix+'Leg');m.box((x,.31,0),(.18,.32,.22),18)
        m.box((x,.1,.065),(.21,.2,.35),20)
        m.node(prefix+'Arm',(side*.29,1.39,0),'Torso');m.box((side*.29,1.26,0),(.16,.26,.18),18)
        m.node(prefix+'Forearm',(side*.29,1.13,0),prefix+'Arm');m.box((side*.29,1.01,0),(.15,.24,.17),18);m.box((side*.29,.84,.015),(.17,.13,.19),20)
    m.node('Body')

def tree(m,kind):
    h={'Tree':8,'TreePine':8.5,'TreeLarch':8.3,'TreeBroad':7,'TreeAspen':8,'TreeWillow':5.5}[kind]
    bark=2 if kind=='TreeBroad' else 27 if kind=='TreeAspen' else 11
    m.beam((0,0,0),(.12,h*.87,.1),.18,bark,7 if m.lod==0 else 5,.055)
    if kind=='Tree': # Pine: exposed trunk and an irregular umbrella crown.
        count=8 if m.lod==0 else 3
        for k in range(count):
            a=k*2.4;r=1.2+(k%3)*.3;y=h*.7+(k%3)*.45;p=(math.cos(a)*r,y,math.sin(a)*r)
            m.beam((0,h*.52,0),p,.065,11,5,.02);m.blob(p,(1.35,.9,1.2),8 if k%3 else 13,k+31)
    elif kind in ('TreePine','TreeLarch'):
        count=8 if m.lod==0 else 3
        for row in range(count):
            t=row/(count+1);y=h*.19+row*h*.72/count;r=(1-t)*1.95
            branches=3 if m.lod==0 else 1
            for k in range(branches):
                a=k*math.tau/3+row*1.7
                if kind=='TreeLarch':
                    p=(math.cos(a)*r*.7,y,math.sin(a)*r*.7);m.beam((0,y+.35,0),p,.04,11,5,.012);m.blob(p,(r*.52,.58,r*.52),13 if row%2 else 25,row*4+k)
                else:
                    p=(math.cos(a)*r*.3,y,math.sin(a)*r*.3);m.blob(p,(r*.85,h*.16,r*.85),8 if row%2 else 12,row*4+k)
    elif kind=='TreeWillow': # Broad low crown, long hanging lobes.
        count=11 if m.lod==0 else 3
        for k in range(count):
            a=k*2.4;r=1.3+(k%3)*.45;p=(math.cos(a)*r,3.3+(k%2)*.5,math.sin(a)*r)
            m.beam((0,2.3,0),(p[0],4,p[2]),.085,11,5,.025);m.blob(p,(1.25,1.8,1.1),13 if k%3 else 8,k+81)
    else:
        count=(9 if kind=='TreeBroad' else 7) if m.lod==0 else 3
        for k in range(count):
            a=k*2.4;r=(.7 if kind=='TreeAspen' else 1.2)*(.65+(k%3)*.2);y=h*.51+(k%4)*h*.095
            p=(math.cos(a)*r,y,math.sin(a)*r)
            m.beam((0,h*.39,0),p,.055,bark,5,.018);m.blob(p,(.85 if kind=='TreeAspen' else 1.15,1.75 if kind=='TreeAspen' else 1.2,.8 if kind=='TreeAspen' else 1.1),[25,13,8][k%3],k+17)
        if m.lod==0:
            for j in range(7):m.box((.14,.5+j*.5,-.12),(.15,.05,.025),0,0)

def flora(m,kind):
    rng=random.Random(73+len(kind));count=20 if m.lod==0 else 7
    if kind=='Shrub':
        for k in range(4 if m.lod==0 else 2):m.blob((rng.uniform(-.5,.5),.35,rng.uniform(-.5,.5)),(.5,.5,.45),13 if k%2 else 8,k)
        return
    if kind=='Pebbles':
        for k in range(6 if m.lod==0 else 2):m.blob((rng.uniform(-.6,.6),.08,rng.uniform(-.6,.6)),(.18,.12,.22),7,k)
        return
    def leaf(x,y,z,dx,dz,length,width,c):
        m.mesh([(x,y,z),(x+dx*length*.5-dz*width,y+length*.2,z+dz*length*.5+dx*width),(x+dx*length,y+length*.1,z+dz*length),(x+dx*length*.5+dz*width,y+length*.2,z+dz*length*.5-dx*width)],[(0,1,2),(0,2,3),(2,1,0),(3,2,0)],c)
    if kind=='Fern':
        for k in range(7 if m.lod==0 else 3):
            a=k*2.4;dx=math.cos(a);dz=math.sin(a)
            for j in range(1,6 if m.lod==0 else 4):
                t=j/6;px=dx*t*.65;pz=dz*t*.65;py=math.sin(t*math.pi*.85)*.35
                for side in (-1,1):leaf(px,py,pz,dx*.35-dz*side,dz*.35+dx*side,.24*(1-t*.65),.07,13 if k%2 else 8)
        return
    if kind=='Clover':
        for k in range(12 if m.lod==0 else 4):
            x=rng.uniform(-.6,.6);z=rng.uniform(-.6,.6);y=rng.uniform(.06,.16)
            for j in range(3):a=j*math.tau/3;leaf(x,y,z,math.cos(a),math.sin(a),.13,.065,13 if k%2 else 25)
        return
    for k in range(count):
        x=rng.uniform(-.75,.75);z=rng.uniform(-.75,.75);h=rng.uniform(.16,.38);w=rng.uniform(.012,.027)
        c=25 if kind=='Grass' else 14 if kind=='DryGrass' else 13
        if kind=='Reeds':h=rng.uniform(.7,1.4);w=.025;c=14
        a=rng.random()*math.tau;dx=math.cos(a);dz=math.sin(a);verts=[]
        for j in range(4):
            t=j/3;cx=x+dx*t*t*.18;cz=z+dz*t*t*.18;ww=w*(1-t*.9)
            verts.extend([(cx-dz*ww,h*t,cz+dx*ww),(cx+dz*ww,h*t,cz-dx*ww)])
        faces=[]
        for j in range(3):i=j*2;faces.extend([(i,i+1,i+3,i+2),(i+2,i+3,i+1,i)])
        m.mesh(verts,faces,c)
        if kind=='Flowers' and k%3==0:
            for j in range(5):
                a=j*math.tau/5;leaf(x+dx*.18,h,z+dz*.18,math.cos(a),math.sin(a),.055,.025,2)
            m.blob((x+dx*.18,h+.005,z+dz*.18),(.023,.015,.023),23,k)
        if kind=='Reeds' and k%3==0:m.cyl((x+dx*.18,h-.06,z+dz*.18),.026,.22,11,5)

def props(m,kind):
    if kind=='Road':
        m.box((0,.03,0),(4,.06,3.4),9,0)
        for x in (-1.2,1.2):m.box((x,.064,0),(.7,.01,.06),30,0)
        for z in (-1.65,1.65):m.box((0,.04,z),(4,.03,.09),16,0)
    elif kind=='ExternalGate':
        m.box((-1.7,1.35,4.2),(2.8,2.7,3),2);m.box((-1.7,2.76,4.2),(3.1,.16,3.3),0);m.windows(-1.7,2.66,1.8,1)
        for z in (-2.5,2.5):m.box((0,.8,z),(.28,1.6,.3),18)
        m.node('Barrier',(0,1.5,-2.5))
        m.box((0,1.5,0),(.16,.16,5.6),2)
        for z in range(5):m.box((0,1.51,-2+z),(.18,.18,.4),1,0)
        m.node('Body')
    elif kind in ('Site','Frame'):
        m.box((0,.08,0),(3.8,.16,3.8),27,0)
        for x in (-1.7,1.7):
            for z in (-1.7,1.7):m.beam((x,0,z),(x,3.6,z),.09,18,6)
        for z in (-1.7,1.7):m.beam((-1.7,3.6,z),(1.7,3.6,z),.09,18,6)
        if kind=='Frame':m.box((0,1.8,1.7),(3.6,3.6,.1),2)
    elif kind.startswith('Rock'):
        n=ord(kind[-1])-ord('A');m.blob((0,.55,0),(1.5,.9+n*.3,1.2+n*.1),7,n+20);m.blob((.9,.3,.5),(.8,.5,.7),27,n+5)
    elif kind in ('OreMarker','CoalMarker'):
        for k in range(5 if m.lod==0 else 3):m.blob(((k%3-1)*.35,.22+k//3*.2,k%2*.28),(.45,.4,.4),3 if kind=='OreMarker' else 20,k+10)
    elif kind=='SteelMarker':
        for y in range(3):
            for x in (-.36,.36):m.box((x,.1+y*.19,0),(.22,.16,1.4),4,0)
        for z in (-.45,.45):m.box((0,.36,z),(.96,.65,.04),18,0)
    elif kind=='BoardsMarker':
        for y in range(3):
            for x in (-.36,0,.36):m.box((x,.08+y*.15,0),(.3,.12,1.5),22,0)
        for z in (-.5,.5):m.box((0,.25,z),(1.1,.5,.035),18,0)
    else:
        m.box((0,.4,0),(.85,.8,.85),22)
        for x in (-.3,.3):m.box((x,.4,-.44),(.06,.78,.035),18,0)

NAMES=['Camp','Warehouse','Bunkhouse','OreMine','Steelworks','Truck','ConstructionMachine','Worker','RecruitmentBus','Road','CargoMarker','Tree','Site','Frame','ExternalGate','OreMarker','CoalMarker','SteelMarker','BoardsMarker','TreeBroad','TreePine','RockA','RockB','RockC','TreeLarch','TreeAspen','TreeWillow','Grass','DryGrass','Clover','Fern','Flowers','Reeds','Shrub','Pebbles','WorkerB']
for kind in ('Warehouse','Bunkhouse','OreMine','Steelworks'):
    NAMES += [kind+'Site',kind+'Frame']

manifest=[]
for index,name in enumerate(NAMES):
    lods=[];source_objects=[]
    for lod in range(3):
        m=Model(name,lod)
        base=name;stage=2
        if name.endswith('Site') and name!='Site':base=name[:-4];stage=0
        if name.endswith('Frame') and name!='Frame':base=name[:-5];stage=1
        if base in ('Camp','Warehouse','Bunkhouse'):support(m,base,stage)
        elif base in ('OreMine','Steelworks'):industry(m,base,stage)
        elif name in ('Truck','RecruitmentBus','ConstructionMachine'):vehicle(m,name)
        elif name.startswith('Worker'):worker(m,1 if name=='WorkerB' else 0)
        elif name.startswith('Tree'):tree(m,name)
        elif name in ('Grass','DryGrass','Clover','Fern','Flowers','Reeds','Shrub','Pebbles'):flora(m,name)
        else:props(m,name)
        bpy.context.view_layer.update();deps=bpy.context.evaluated_depsgraph_get();parts=[]
        plant=name.startswith('Tree') or name in ('Grass','DryGrass','Clover','Fern','Flowers','Reeds','Shrub')
        plant_height=max((U(obj.matrix_world@Vector(corner))[1] for objects in m.parts.values() for obj in objects for corner in obj.evaluated_get(deps).bound_box),default=1) if plant else 1
        for part,objects in m.parts.items():
            verts=[];normals=[];uv=[];colors=[];tris=[]
            pivot=U(objects[0].location)
            for obj in objects:
                ev=obj.evaluated_get(deps);mesh=ev.to_mesh();mesh.calc_loop_triangles()
                color=materials.index(obj.data.materials[0]); normal_data=mesh.corner_normals
                for tri in mesh.loop_triangles:
                    for li in tri.loops:
                        vi=mesh.loops[li].vertex_index;v=U(mesh.vertices[vi].co);n=U(normal_data[li].vector)
                        verts.extend(round(t,5) for t in v);normals.extend(round(t,5) for t in n);uv.extend(((color%8+.5)/8,(color//8+.5)/4));tris.append(len(tris))
                        weight=max(0,min(1,(v[1]+pivot[1])/max(.1,plant_height))) if plant else 0
                        leaf=1 if not name.startswith('Tree') or color in (8,12,13,25) else 0
                        colors.extend((leaf,min(1,max(.06,plant_height*.85)) if plant else 1,1,weight))
                ev.to_mesh_clear()
            parts.append(dict(name=part,parent=m.parents.get(part,''),pivot=pivot,vertices=verts,normals=normals,uv=uv,colors=colors,triangles=tris))
            for obj in objects:
                obj.name='VLDP_'+name+'_LOD'+str(lod)+'_'+part
                obj.location += Vector((index%8*18,index//8*18,0))
                obj.hide_render=lod>0;obj.hide_viewport=lod>0
                source_objects.append(obj)
        lods.append(dict(parts=parts,triangles=sum(len(p['triangles'])//3 for p in parts)))
        # Editable scene hierarchy mirrors the procedural Unity rig at every LOD.
        rig=bpy.data.objects.new('VLDP_'+name+'_LOD'+str(lod)+'_Rig',None);collection.objects.link(rig)
        rig.location=(index%8*18,index//8*18,0);rig['animation_source']='Assets/VectorLogistics/Runtime/Views/WorldObjectAnimation.cs'
        nodes={}
        for p in parts:
            node=bpy.data.objects.new('VLDP_'+name+'_LOD'+str(lod)+'_Joint_'+p['name'],None);collection.objects.link(node);nodes[p['name']]=node
        pivots={p['name']:p['pivot'] for p in parts}
        for p in parts:
            node=nodes[p['name']];parent=p.get('parent','');node.parent=nodes[parent] if parent else rig
            node.location=B(tuple(p['pivot'][i]-(pivots[parent][i] if parent else 0) for i in range(3)))
            for obj in m.parts[p['name']]:obj.parent=node;obj.location=(0,0,0)
        bpy.context.view_layer.update()
    payload=dict(name=name,version=1,units='metres',axis='Unity Y up, Z front',lods=lods)
    path=OUT/(name+'.json');path.write_text(json.dumps(payload,separators=(',',':')),encoding='utf-8')
    manifest.append(dict(name=name,lodTriangles=[l['triangles'] for l in lods],sha256=hashlib.sha256(path.read_bytes()).hexdigest()))

scene.world=bpy.data.worlds.new('VLDP_World');scene.world.color=(.4,.45,.5)
camera=bpy.data.objects.new('VLDP_Camera',bpy.data.cameras.new('VLDP_Camera'));collection.objects.link(camera);scene.camera=camera
camera.location=(50,-65,85);target=Vector((55,40,0));camera.rotation_euler=(target-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=165
light=bpy.data.objects.new('VLDP_Sun',bpy.data.lights.new('VLDP_Sun','SUN'));collection.objects.link(light);light.rotation_euler=(.4,-.6,-.5);light.data.energy=2.3;light.data.angle=.12
scene.render.engine='CYCLES';scene.cycles.samples=16;scene.render.resolution_x=1800;scene.render.resolution_y=1200;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.filepath=str(SOURCE/'blender-overview.png')
blend=SOURCE/'vector-logistics-detail.blend';bpy.data.libraries.write(str(blend),{scene},compress=True)
(SOURCE/'manifest.json').write_text(json.dumps(dict(blender=bpy.app.version_string,models=manifest),indent=2),encoding='utf-8')
result={'blend':str(blend),'models':len(manifest),'lod0Triangles':sum(x['lodTriangles'][0] for x in manifest),'maxModel':max(manifest,key=lambda x:x['lodTriangles'][0]),'scene':scene.name}
