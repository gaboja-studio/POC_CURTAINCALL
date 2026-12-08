"""Publish the recorded Unity frames without external assets or libraries."""
import base64
import csv
import io
import json
from pathlib import Path
from PIL import Image

task = Path(__file__).resolve().parents[1]
evidence = task / 'Evidence'
def csv_rows(p):
    with p.open(encoding='utf-8-sig') as f:
        return list(csv.DictReader(f))
def uri(blob):
    return 'data:image/webp;base64,' + base64.b64encode(blob).decode()
def picture(path, width=960):
    with Image.open(path) as img:
        img.thumbnail((width,width*2))
        stream=io.BytesIO()
        img.save(stream,'WEBP',quality=87,method=4)
    return uri(stream.getvalue())

after=evidence/'After'
rows=csv_rows(after/'poses.csv')
fits=csv_rows(evidence/'Fitting/grafts.csv')
masks=csv_rows(evidence/'Fitting/masks.csv')
assert len(rows)==636 and len({(r['layer'],r['state'],r['body']) for r in rows})==636
assert len(fits)==96 and all(r['bothSides']=='True' and float(r['maxGapMM'])<1 for r in fits)
assert len(masks)==16 and all(r['hiddenHumanHead']=='True' and r['headWeighted']=='True' and int(r['frontTailPixels'])==0 for r in masks)
assert (after/'complete.txt').read_text().strip()=='636 state/body runs'
assert (after/'0-jumploop.jpg').read_bytes()==(after/'original-dye.jpg').read_bytes()
mover=csv_rows(evidence/'Game-jump/mover.csv')
assert {r['motion'] for r in mover}>={'Idle','JumpStart','JumpLoop','JumpLand'}
frames=[Image.open(evidence/'Game-jump'/(r['frame'].zfill(3)+'.jpg')).convert('RGB') for r in mover]
stream=io.BytesIO()
frames[0].save(stream,'WEBP',save_all=True,append_images=frames[1:],duration=[33,33,34]*(len(frames)//3)+[33]*(len(frames)%3),loop=0,quality=82,method=4)
movie=uri(stream.getvalue())
choices=[]
for r in rows:
    if r['body']=='0':
        choices.append({'layer':r['layer'],'name':r['state'],'clip':r['clip'],'samples':int(r['samples']),
                        'pic':picture(after/(r['layer']+'-'+r['state'].lower().replace('_','-')+'.jpg'),800)})
labels=['기본 동작','운반','오른손 기물','오른팔 기물']
before=picture(evidence/'Before/0-jumploop.jpg')
fixed=picture(after/'0-jumploop.jpg')
old_dye=picture(evidence/'Preview/outfit.jpg')
no_dye=picture(evidence/'Preview/albedo.jpg')
views=[(before,'최초 게임 프리팹'),(fixed,'수정한 게임 프리팹')]
def figure(src,cap):
    return f'<figure><img src="{src}" alt="{cap}"><figcaption>{cap}</figcaption></figure>'
compare=''.join(figure(*v) for v in views)
palette=''.join([figure(old_dye,'기존 착색 · 소매와 무릎으로 퍼짐'),figure(no_dye,'동일 자세의 원본 색 · 단추와 원단 경계')])
poster=picture(evidence/'Game-jump/020.jpg')
states=len(choices);clips=len({r['clip'] for r in rows});samples=sum(int(r['samples']) for r in rows)
gap=max(float(r['seamMM']) for r in rows)
template="""<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>단원 점프 및 복장 수정 · Curtain Call</title><style>
*{box-sizing:border-box}body{margin:0;background:#f3f1eb;color:#272b2b;font:15px/1.55 'Malgun Gothic',system-ui,sans-serif;word-break:keep-all}main{max-width:1080px;margin:auto;padding:24px clamp(16px,4vw,46px) 40px}
header{border-top:5px solid #904633;padding:15px 0 12px}small{color:#5e625e;font-size:12px;letter-spacing:.045em}h1{font-size:clamp(28px,4.5vw,48px);margin:6px 0;line-height:1.2}h2{margin:0 0 8px;font-size:23px}p{margin:6px 0 12px}section{border-top:1px solid #bebeb5;padding-top:16px;margin-top:18px}.pair{display:grid;grid-template-columns:1fr 1fr;gap:8px}figure{margin:0}figure img,.movie img,#all{width:100%;height:auto;display:block;background:#30363b}figcaption,.muted{font-size:13px;color:#555c57;margin-top:4px}.body{display:grid;grid-template-columns:1.2fr 1fr;gap:22px;align-items:center}.movie{max-width:270px;margin:auto}.controls{display:flex;gap:8px;align-items:center;margin:7px 0;flex-wrap:wrap}select,button{font:inherit;padding:5px 10px;border:1px solid #a9ada5;border-radius:4px;background:#fffcf6;color:#272b2b}button{cursor:pointer}button:focus-visible,select:focus-visible{outline:3px solid #a25938}b{font-weight:700}summary{cursor:pointer;font-weight:700}details{margin:8px 0}footer{border-top:1px solid #bebeb5;margin-top:22px;padding-top:10px;color:#585f5c;font-size:13px}@media(max-width:650px){.pair,.body{grid-template-columns:1fr}.movie{max-width:220px}.controls{font-size:13px}}
</style><main><header><small>CURTAIN CALL · UNITY PLAY MODE · 2026.12.06</small><h1>점프 자세와 복장 수정</h1><p>네 단원의 바지 가중치를 다시 칠하고, 공중에서 무릎과 팔이 움직이는 방향을 바꿨다.</p></header>
<div class="pair">__COMPARE__</div>
<section class="body"><div><h2>실제 플레이어 점프</h2><p>발가락에 연결돼 있던 허벅지와 골반 정점을 바로잡았다. 소매는 겨드랑이를 기준으로 팔과 몸통 사이의 가중치를 나눴다.</p><p>기존 공중 클립은 양팔을 옆으로 펴고 한쪽 무릎을 바깥으로 들었다. 단원 전용 클립은 팔꿈치를 몸 가까이 굽히고 무릎을 앞쪽으로 접는다.</p><p class="muted">오른쪽 영상은 플레이어 이동 컴포넌트의 점프 요청으로 촬영했다. 이륙, 공중, 착지, 대기 순으로 전환됐다.</p></div>
<div class="movie"><img id="jump" src="__POSTER__" alt="점프 정점에 있는 노랑 단원"><button id="play" type="button" aria-pressed="false">실제 점프 재생</button></div></section>
<section><h2>옷 색이 번진 원인</h2><p>기존 재질은 정점 사이로 조끼 색을 보간했다. 기본 복장은 원본 색을 사용하고, 다른 팔레트는 원본 텍스처의 색상과 조끼 높이로 염색 범위를 제한했다. 같은 자세에서 기본 복장과 착색을 끈 캡처의 픽셀 차이는 0이었다.</p><details><summary>같은 자세에서 착색만 비교</summary><div class="pair">__PALETTE__</div></details></section>
<section><h2>전체 동작 검증</h2><p><b>4개 레이어 · __STATES__개 상태 · __CLIPS__개 클립</b>을 네 단원에서 재생했다. 총 __SAMPLES__개 자세에서 맞닿은 정점 사이의 최대 거리는 __GAP__ mm였다. 다른 단원의 사지 이식 96조합과 탈 16조합도 다시 확인했다.</p>
<div class="controls"><label>레이어 <select id="layer">__LAYERS__</select></label><label>상태 <select id="state"></select></label></div><img id="all" alt=""><p id="caption" class="muted"></p></section><footer>Unity 6000.3.25f1 · 로컬 Play Mode. 접합 거리와 원단의 늘어남은 별개다. 양팔을 머리 위로 올리는 매달리기에서는 겨드랑이 천이 당겨지는 모습이 남는다.</footer></main>
<script>const states=__DATA__;const movie=__MOVIE__;const j=document.querySelector('#jump'),p=document.querySelector('#play');const poster=j.src;p.onclick=()=>{const on=p.getAttribute('aria-pressed')!=='true';j.src=on?movie:poster;p.textContent=on?'정점 사진 보기':'실제 점프 재생';p.setAttribute('aria-pressed',on)};
const layer=document.querySelector('#layer'),select=document.querySelector('#state'),photo=document.querySelector('#all');function show(){const s=states[Number(select.value)];photo.src=s.pic;photo.alt=s.name+' 상태의 네 단원';document.querySelector('#caption').textContent=s.clip+' · 단원당 '+s.samples+'개 자세 측정 · 클립 중간 프레임'}function options(initial){select.replaceChildren();states.forEach((s,i)=>{if(s.layer===layer.value){const o=new Option(s.name,i);select.add(o);if(initial&&s.name==='JumpLoop')o.selected=true}});show()}layer.onchange=()=>options(false);select.onchange=show;options(true)</script></html>"""
for k,v in {'COMPARE':compare,'POSTER':poster,'PALETTE':palette,'STATES':states,'CLIPS':clips,'SAMPLES':f'{samples:,}','GAP':f'{gap:.3f}','LAYERS':''.join(f'<option value="{i}">{s}</option>' for i,s in enumerate(labels)),'DATA':json.dumps(choices,ensure_ascii=False),'MOVIE':json.dumps(movie)}.items():
    template=template.replace('__'+k+'__',str(v))
(task/'jump-review.html').write_text(template,encoding='utf-8')


