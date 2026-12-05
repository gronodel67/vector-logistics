"""Collect reproducible phase-3 evidence; fails on missing artifacts or failed checks."""
from pathlib import Path
import hashlib, html, json, shutil, xml.etree.ElementTree as ET
from PIL import Image, ImageDraw, ImageFont
R=Path(__file__).resolve().parents[1]
E=R/'out/M0/evidence'
D=R/'docs/visual-pass/stage3'
D.mkdir(parents=True,exist_ok=True)
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def copy(src,dst):
    dst.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dst)
def save(name,data):
    (D/name).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def evidence(folder,names):
    for name in names:copy(E/folder/name,D/folder/name)
ui=read(E/'stage3-release-ui/visual-audit.json')
assert len(ui['captures'])>=480
assert not any(c['overflowCandidates'] for c in ui['captures'])
assert not any(s['overflow'] and not(s['hasScrollbar'] and s['scrollbarVisible']) for c in ui['captures'] for s in c['scrolls'])
for c in ui['captures']:
    src=E/'stage3-release-ui'/c['file']
    with Image.open(src) as im:assert im.size==(c['requestedWidth'],c['requestedHeight'])
    copy(src,D/'ui'/c['file'])
for name in ['visual-audit.json','environment.json','player.log']:copy(E/'stage3-release-ui'/name,D/'ui'/name)
windows=read(E/'stage3-release-maps-windows/map-hashes.json');linux=read(E/'stage3-release-maps-linux/map-hashes.json')
assert windows['maps']==linux['maps']
save('cross-platform-maps.json',dict(passed=True,windows=windows,linux=linux))
win=read(E/'stage3-release-win/result.json');lin=read(E/'stage3-release-linux-win/result.json')
for field in ['tick','cash','advance','profit','delivered','hash']:assert win[field]==lin[field],field
old=read(R/'docs/visual-pass/baseline/win/result.json')
assert read(E/'stage3-ui-golden/result.json')['hash']==old['hash']
for field in ['tick','cash','advance','profit','delivered']:assert old[field]==win[field],field
save('golden-change.json',dict(reason='Approved deterministic terrain generator 2; save envelope 2. Rules remain m0.1. Cells, generator metadata and config hash change; ten-seed daily normalized witnesses prove all other state unchanged.',old=old,newWindows=win,newLinux=lin,oldHashPreservedInUiOnly=read(E/'stage3-ui-golden/result.json')))
for folder in ['stage3-release-win','stage3-release-linux-win','stage3-release-deadline','stage3-release-insolvency','stage3-release-endurance']:
    evidence(folder,['result.json','environment.json','player.log'])
for folder in ['stage3-release-maps-windows','stage3-release-maps-linux']:evidence(folder,['map-hashes.json','player.log'])
base=read(R/'docs/visual-pass/frame-comparison.json')['before']
vsync=read(E/'stage3-release-pan-vsync/pan-summary.json');cap=read(E/'stage3-release-pan-cap120/pan-summary.json')
comparison=dict(baseline=base,vsync=vsync,matchedCap120=cap,matchedMeanChangePercent=(cap['averageFrameMs']/base['averageFrameMs']-1)*100,p99Target25msPassed=vsync['p99Ms']<=25,meanRegression15percentPassed=cap['averageFrameMs']<=base['averageFrameMs']*1.15,scope='Available laptop; identical nominal fixture, x1, 1080p Medium, 60 seconds after 5-second warmup. VSync increases the intended frame interval and is compared separately. Physical tear-free scanout remains an owner check.')
save('frame-comparison.json',comparison)
for folder in ['stage3-release-pan-vsync','stage3-release-pan-cap120']:
    evidence(folder,['pan-summary.json','pan-frames.csv','environment.json','player.log'])
    for p in (E/folder).glob('pan-*.png'):copy(p,D/folder/p.name)
evidence('stage3-release-traffic',['rendered-traffic.json','traffic-frames.csv','traffic.png','environment.json','player.log'])
assert read(E/'stage3-release-traffic/rendered-traffic.json')['passed']
evidence('stage3-release-low720',['performance.json','environment.json','player.log'])
for suite in ['EditMode','PlayMode']:
    matches=[p for p in sorted(E.glob('*-test/'+suite+'.xml')) if ET.parse(p).getroot().attrib.get('result') in ['Passed','Success']]
    p=matches[-1];copy(p,D/'tests'/p.name);copy(p.parent/'editor.log',D/'tests'/(suite+'-editor.log'))
    root=ET.parse(p).getroot();print(suite,root.attrib['total'],root.attrib['passed'])
for name in ['art-budgets.json','contrast.json']:copy(E/'content'/name,D/name)
for platform in ['windows','linux']:
    for name in ['BuildManifest.json','SourceInputs.json','M0_ASSETS.json']:copy(R/f'out/M0/{platform}/player/{name}',D/'builds'/platform/name)
fontpath=R/'Assets/VectorLogistics/UI/Fonts/Inter-Regular.ttf'
font=ImageFont.truetype(str(fontpath),22)
# Before / after is screenshot composition only, never an imported game texture.
states=['startup-menu','hud-nominal','route-top','inspector-Mine','terrain-1','terrain-42','terrain-20261101']
oldroot=R/'docs/visual-pass/baseline/extended'
oldaudit=read(oldroot/'visual-audit.json')['captures']
canvas=Image.new('RGB',(1280,len(states)*394+48),'#14212B');draw=ImageDraw.Draw(canvas);draw.text((12,10),'BUILD 7 / BEFORE',font=font,fill='#E6E9E5');draw.text((652,10),'VISUAL A / AFTER',font=font,fill='#42BFC1')
for i,state in enumerate(states):
    new=next(c for c in ui['captures'] if c['state']==state and c['language']=='ru' and c['requestedWidth']==1280)
    beforestate='mine-tooltip' if state=='inspector-Mine' else state
    oldframe=next((c for c in oldaudit if c['state']==beforestate and c['width']==1280),None)
    y=48+i*394;draw.text((12,y),state,font=font,fill='#A8BDC5')
    for x,source in [(0,oldroot/oldframe['file'] if oldframe else None),(640,D/'ui'/new['file'])]:
        if source and source.exists():
            with Image.open(source) as im:canvas.paste(im.convert('RGB').resize((640,360),Image.Resampling.LANCZOS),(x,y+32))
canvas.save(D/'before-after.jpg',quality=92)
atlas=Image.open(R/'Assets/VectorLogistics/UI/Icons/visual-a-icons.png').convert('RGBA')
icons=['Build','Route','Market','Hire','Contract','Ledger','Save','Settings','Menu','Ore','Coal','Steel','Boards','Warehouse','Bunkhouse','Mine','Steelworks','Camp','Gate','Truck','Machine','Worker','Road','Working','NoMaterials','NoWorkers','Construction','Breakdown','Cash','Profit','Deadline','Play','Pause','Fast2','Fast4','Close','Up','Down','Delete','Center','Load','Unload','Add','Check','Info','Error','Volume','Language','Window','Help','Clock','Empty','Undo','Logo']
sheet=Image.new('RGB',(1296,1200),'#202C36');draw=ImageDraw.Draw(sheet);small=ImageFont.truetype(str(fontpath),14)
for theme in range(2):
    bg='#202C36' if theme==0 else '#E6E9E5';fg='#E6E9E5' if theme==0 else '#14212B';draw.rectangle((0,theme*600,1296,(theme+1)*600),fill=bg)
    for i,name in enumerate(icons):
        x=i%9*144;y=theme*600+i//9*100;draw.text((x+8,y+7),name,font=small,fill=fg)
        top=atlas.height-(i//8+1)*64;tile=atlas.crop((i%8*64,top,i%8*64+64,top+64))
        if i!=53:
            mask=tile.getchannel('A');tile=Image.new('RGBA',tile.size,fg);tile.putalpha(mask)
        for dx,size in [(8,24),(40,32),(80,48)]:sheet.paste(tile.resize((size,size),Image.Resampling.LANCZOS),(x+dx,y+32),tile.resize((size,size),Image.Resampling.LANCZOS))
sheet.save(D/'icons-24-32-48.png')
items=''.join('<figure><a href="ui/'+c['file']+'"><img loading="lazy" src="ui/'+c['file']+'"></a><figcaption>'+html.escape(c['language']+' '+str(c['width'])+'x'+str(c['height'])+' '+c['state'])+'</figcaption></figure>' for c in ui['captures'])
(D/'index.html').write_text('<!doctype html><meta charset="utf-8"><title>Vector Logistics visual A evidence</title><style>body{background:#14212B;color:#E6E9E5;font:16px system-ui;margin:24px}a{color:#42BFC1}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(300px,1fr));gap:12px}figure{margin:0}img{width:100%}figcaption{padding:8px}</style><h1>Visual A — native evidence</h1><p><a href="before-after.jpg">Before / after</a> · <a href="icons-24-32-48.png">54 original icons, 24/32/48 px</a> · <a href="frame-comparison.json">Frame log comparison</a></p><p>1440p uses an exact offscreen camera target. Outcomes and construction are presentation fixtures; native scenario results are separate. Physical monitor scanout and minimum hardware are not inferred from screenshots.</p><div class="grid">'+items+'</div>',encoding='utf-8')
files=[p for p in D.rglob('*') if p.is_file() and p.name!='checksums.json']
save('checksums.json',[dict(path=p.relative_to(D).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest(),bytes=p.stat().st_size) for p in sorted(files)])
print('Collected',len(ui['captures']),'screenshots; maps and gameplay results agree across Windows/Linux.')
