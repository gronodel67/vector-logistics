"""Оригинальный набор M2. Единицы — метры; общие формы для Unity и Blender."""
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
models=[]
def model(kind,w,d,height):
    boxes=[]
    def box(f,x,y,z,sx,sy,sz,stage=2,detail=False):
        boxes.append(dict(Finish=f,X=x,Y=y,Z=z,Width=sx,Height=sy,Length=sz,Stage=stage,Detail=detail))
    cx=(w-1)*2;cz=(d-1)*2;ww=w*4-1.0;dd=d*4-1.0
    box(4,cx,0,cz,ww+.35,.8,dd+.35,0)
    for x in (cx-ww/2+.18,cx+ww/2-.18):
        for z in (cz-dd/2+.18,cz+dd/2-.18):box(3,x,height/2,z,.24,height,.24,1)
    box(2,cx,height/2+.25,cz,ww,height-.5,dd)
    box(0,cx,height+.13,cz,ww+.3,.24,dd+.3,1)
    box(3,cx,height+.29,cz,ww+.38,.08,dd+.38,detail=True)
    front=cz-dd/2-.06
    box(1,cx,height*.52,front,ww+.06,.42,.10)
    box(1,0,1.35,front-.06,1.48,2.7,.22)
    box(6,0,1.4,front-.185,1.12,2.18,.035)
    box(3,.4,1.33,front-.22,.06,.44,.08,detail=True)
    box(1,0,2.65,front-.47,2.0,.14,.92)
    box(12,0,2.43,front-.25,.5,.09,.12,detail=True)
    floors=3 if kind=='Residence' else 1
    for floor in range(floors):
        y=1.65+floor*2.65
        for x in [cx-ww*.32,cx+ww*.04,cx+ww*.33]:
            if floor==0 and abs(x)<1:continue
            box(0,x,y,front-.045,1.95,1.5,.12)
            box(6,x,y,front-.12,1.74,1.28,.045)
            box(12,x+.37,y-.12,front-.15,.52,1.0,.025,detail=True)
            box(3,x,y,front-.16,.055,1.38,.04,detail=True)
        for side in (-1,1):
            xx=cx+side*(ww/2+.055)
            box(6,xx,y,cz, .07,1.3,dd*.56)
            box(3,xx+side*.04,y,cz,.04,1.4,.07,detail=True)
    box(0,cx+ww*.25,height+.6,cz+dd*.24,1.55,.72,1.2)
    for n in range(4):box(3,cx+ww*.25,height+.4+n*.12,cz+dd*.24-.62,1.36,.045,.07,detail=True)
    if kind=='Residence':
        box(1,0,height/2,front-.12,2.0,height,.32)
        for floor in (1,2):
            y=floor*2.65+.4
            box(4,cx+2,y,front-.42,4.2,.16,.85)
            box(3,cx+2,y+.5,front-.78,4.2,.75,.08,detail=True)
    if kind=='Canteen':
        box(9,cx,2.85,front-.44,ww+.1,.2,.9)
        for x in (cx-ww*.38,cx+ww*.38):box(7,x,.48,front-.55,1.4,.18,.38,detail=True)
    if kind=='Clinic':
        box(2,cx+1,height+.6,front+.4,2.2,1.5,.8)
        # Геометрический щит, без охраняемого красного креста и текста.
        box(1,cx+1,height+.7,front-.025,1.25,.8,.08)
        box(2,cx+1,height+.7,front-.075,.58,.35,.04)
    if kind=='Shop':box(1,cx,2.85,front-.3,ww,.35,.55)
    models.append(dict(Kind=kind,Boxes=boxes))

model('Residence',3,3,8.5)
model('Canteen',3,2,3.65)
model('Shop',2,2,3.45)
model('Clinic',2,2,3.65)
dest=ROOT/'Assets/VectorLogistics/Resources/TownKit.json'
dest.parent.mkdir(parents=True,exist_ok=True)
dest.write_text(json.dumps(dict(Models=models),indent=2)+'\n',encoding='utf-8')
print(dest)
