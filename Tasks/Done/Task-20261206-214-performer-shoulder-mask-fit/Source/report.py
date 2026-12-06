"""Build a portable visual review from the two matching Play Mode captures."""
import base64
import csv
import io
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

TASK=Path(__file__).resolve().parents[1]
DATA=TASK/'Evidence'
COLORS=['노랑','초록','파랑','분홍']
MASKS=['토끼','곰','원숭이','강아지']
DOTS=['#d8a441','#9eab69','#9097ca','#df9b92']
def read(path):
    with (DATA/path).open(encoding='utf-8-sig') as f:return list(csv.DictReader(f))
def photo(path,label,crop=None):
    im=Image.open(DATA/(path+'.jpg'))
    if crop:im=im.crop(crop)
    buf=io.BytesIO();im.save(buf,'WEBP',quality=89,method=4)
    encoded=base64.b64encode(buf.getvalue()).decode('ascii')
    return f'<button class="photo" aria-label="{label} 확대"><img alt="{label}" src="data:image/webp;base64,{encoded}"></button>'
def figure(path,label,crop=None):
    return '<figure>'+photo(path,label,crop)+'<figcaption>'+label+'</figcaption></figure>'

before,after=[read(s+'/strain.csv') for s in ['Before','After']]
dims=[read(s+'/dimensions.csv') for s in ['Before','After']]
parts=read('body-sections.csv')
cards=[];rows=[]
for h,color in enumerate(COLORS):
    pending=[[r for r in s if r['pose']=='hang' and int(r['host'])==h] for s in (before,after)]
    assert all(len(s)==2 for s in pending)
    assert all(a[k]==b[k] for a,b in zip(*pending) for k in ['phase','leftReach','rightReach','edges'])
    maxima=[max(float(r['maxExtensionMM']) for r in s) for s in pending]
    group=''.join(figure(f'{folder}/axilla-{h}',caption) for folder,caption in [('Before','수정 전'),('After','수정 후')])
    cards.append(f'<article><header><b><i style="background:{DOTS[h]}"></i>{color} 단원</b><span>최대 늘어남 <strong>{maxima[0]:.0f} → {maxima[1]:.0f} mm</strong></span></header><div class="pair">{group}</div></article>')
    rest=float(dims[1][h*4]['restHeightM'])
    assert rest==float(dims[0][h*4]['restHeightM'])
    rows.append(f'<tr><th><i style="background:{DOTS[h]}"></i>{color}</th><td>{rest*100:.2f}</td><td>{float(parts[h]["waistWidthM"])*100:.1f}</td><td>{float(parts[h]["waistDepthM"])*100:.1f}</td></tr>')

bear=''.join(figure(f'{s}/{name}',label) for name,view in [('mask-0-1','정면'),('profile-1','옆면')] for s,label in [('Before',view+' · 수정 전'),('After',view+' · 수정 후')])
grid=''.join('<div class="maskrow"><b>'+color+'</b>'+''.join(photo(f'After/overview-{h}-{m}',color+' · '+mask) for m,mask in enumerate(MASKS))+'</div>' for h,color in enumerate(COLORS))
players=''.join(figure(f'After/body-{h}',color,(200,0,421,520)) for h,color in enumerate(COLORS))
poses=read('Playback/poses.csv')
fits=read('Fitting/grafts.csv');masks=read('Fitting/masks.csv')
assert len(poses)==636 and (DATA/'Playback/complete.txt').exists()
assert len(fits)==96 and all(r['samples']=='25' and r['bothSides']=='True' and float(r['maxGapMM'])<1 for r in fits)
assert len(masks)==16 and all(r['hiddenHumanHead']=='True' and r['headWeighted']=='True' and r['frontTailPixels']=='0' for r in masks)
assert all(abs(float(a['maskWidthM'])/float(b['maskWidthM'])-1.07)<.00002 for a,b in zip(dims[1],dims[0]))

style="""*{box-sizing:border-box}body{margin:0;background:#181a1d;color:#f6f2eb;font:15px/1.55 'Malgun Gothic',sans-serif}main{max-width:1120px;margin:auto;padding:38px 24px 56px}h1,h2,p,figure{margin:0}h1{font-size:clamp(25px,4.1vw,43px);letter-spacing:-.075em;line-height:1.2}h2{font-size:24px;letter-spacing:-.06em;line-height:1.35}section{margin-top:34px}p,.sub{color:#c4c1ba}.intro{border-top:2px solid #e3c99e;padding-top:17px}.intro p,section>p{margin:8px 0 14px}.cards{display:grid;grid-template-columns:1fr 1fr;gap:19px}.pair,.bear,.bodies{display:grid;gap:2px}.pair{grid-template-columns:1fr 1fr}.bear,.bodies{grid-template-columns:repeat(4,minmax(0,1fr))}.cards article{background:#26292c;border:1px solid #41454b;border-radius:8px;overflow:hidden}article header{display:flex;justify-content:space-between;align-items:center;gap:5px;padding:10px 12px;font-size:15px}header span{font-size:12px;color:#cac5ba}strong{color:#f3dcbb}.photo{width:100%;display:block;background:#393e42;padding:0;line-height:0;border:0;cursor:zoom-in}.photo:focus-visible,summary:focus-visible{outline:3px solid #e7c98c;outline-offset:-3px}img{width:100%;height:auto;display:block}figcaption{text-align:center;background:#292d30;padding:4px 0 5px;font-size:13px;color:#eee7db}i{display:inline-block;width:9px;height:9px;border-radius:50%;margin-right:7px}details{margin-top:12px}summary{cursor:pointer;padding:10px 0;color:#e6d4af}table{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums;font-size:14px;text-align:right}td,th{padding:7px 9px;border-bottom:1px solid #41454b}th:first-child{text-align:left}thead{color:#ccc6b9}tbody th{font-weight:normal}.sizes{display:grid;grid-template-columns:minmax(260px,.9fr) minmax(300px,1.2fr);align-items:center;gap:24px}.maskrow{display:grid;grid-template-columns:34px repeat(4,minmax(0,1fr));text-align:center;align-items:center;gap:2px;margin-bottom:2px}.maskrow b{font-size:12px}.proof{color:#cdc8bc;font-size:13px;border-top:1px solid #58554d;margin-top:24px;padding-top:12px}.poses{display:grid;grid-template-columns:repeat(4,1fr);gap:2px}dialog{max-width:95vw;max-height:94vh;background:#262a2d;color:white;border:1px solid #777;border-radius:7px;padding:9px}dialog::backdrop{background:#000b}dialog img{width:auto;max-width:87vw;max-height:78vh}dialog button{display:block;margin:6px 0 0 auto;padding:4px 14px;cursor:pointer}.note{font-size:13px;color:#c9c2b5}button{font:inherit}@media(max-width:740px){main{padding:24px 12px}.cards,.sizes{grid-template-columns:1fr}.sizes{gap:9px}.bear,.poses{grid-template-columns:1fr 1fr}.maskrow{grid-template-columns:26px repeat(4,minmax(0,1fr))}.maskrow b{font-size:10px}h2{font-size:21px}}"""
whole=''.join(figure(f'After/whole-{i}',c) for i,c in enumerate(COLORS))
html=f"""<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>단원 착용 검수 · 매달리기와 탈</title><style>{style}</style><main>
<div class="intro"><h1>매달릴 때의 소매와 탈 착용</h1><p>Unity 플레이어 프리팹 4종 · 수정 전후 동일한 자세, 카메라, 조명</p></div>
<section><h2>팔을 끝까지 올렸을 때</h2><p>소매 밑이 옆으로 뾰족하게 당겨지던 길이를 줄였다. 수치는 양쪽 겨드랑이에서 가장 많이 늘어난 메시 모서리의 길이 변화다.</p>
<div class="cards">{''.join(cards)}</div>
<details><summary>비교에 사용한 매달리기 전신 자세</summary><div class="poses">{whole}</div><p class="note">Hanging 한 주기를 61개 시점으로 나눠 양손이 함께 가장 높이 닿은 시점(27.9%)을 선택했다. 확대 사진은 모두 왼쪽 겨드랑이다.</p></details></section>
<section><h2>곰탈의 정면과 옆면</h2><p>네 탈의 크기를 7% 키웠다. 곰은 턱을 12° 내려 눈과 주둥이가 정면을 향하게 했고, 토끼는 3°, 원숭이는 2°, 강아지는 5° 내려 맞췄다.</p><div class="bear">{bear}</div>
<details><summary>단원 4명 × 탈 4종 착용 사진</summary><div class="maskrow"><b></b>{''.join('<b>'+m+'</b>' for m in MASKS)}</div>{grid}<p class="note">16조합을 고개 방향 5가지에서 검사했다. 얼굴 앞에 노출된 머리카락은 0픽셀이었고 분홍 단원의 뒤쪽 머리꼬리는 네 탈에서 모두 보였다.</p></details></section>
<section><h2>네 단원의 키 차이는 2.1 mm</h2><p>머리카락과 신발을 포함한 기본 자세의 키다. 체격 차이는 조끼를 입은 몸통 폭에서 더 뚜렷하다.</p><div class="sizes"><div class="bodies">{players}</div><table><thead><tr><th>단원</th><th>키 (cm)</th><th>몸통 폭 (cm)</th><th>앞뒤 두께 (cm)</th></tr></thead><tbody>{''.join(rows)}</tbody></table></div><p class="note">폭과 두께는 Blender에서 바닥 위 103 cm의 조끼 단면을 측정했다. 사진은 같은 배율의 대기 자세다. 같은 노랑 단원도 토끼 귀 끝과 원숭이 탈 꼭대기까지의 착용 높이는 약 {(float(dims[1][0]['idleMaskedHeightM'])-float(dims[1][2]['idleMaskedHeightM']))*100:.0f} cm 차이 난다.</p></section>
<p class="proof">Unity Play Mode에서 사지 이식 96조합을 조합당 25개 자세로 확인했다. 걷기·달리기·웅크려 걷기·매달리기·줄 매달리기를 포함한다. 전체 애니메이터 159개 상태 × 4명에서 같은 단원 옷 경계의 최대 오차는 {max(float(r['seamMM']) for r in poses):.3f} mm였다.</p></main>
<dialog><img alt=""><button>닫기</button></dialog><script>const d=document.querySelector('dialog');document.querySelectorAll('.photo').forEach(b=>b.onclick=()=>{{let i=b.querySelector('img'),v=d.querySelector('img');v.src=i.src;v.alt=i.alt;d.showModal()}});d.querySelector('button').onclick=()=>d.close();d.onclick=e=>{{if(e.target===d)d.close()}}</script></html>"""
(TASK/'fit-review.html').write_text(html,encoding='utf-8')

font=ImageFont.truetype('C:/Windows/Fonts/malgun.ttf',22)
canvas=Image.new('RGB',(1040,508),(35,38,40));draw=ImageDraw.Draw(canvas)
for h,label in enumerate(COLORS):
    draw.text((260*h+10,3),label,fill='#f3e5ca',font=font)
    for row,folder in enumerate(['Before','After']):
        top=32+row*237
        frame=Image.open(DATA/f'{folder}/axilla-{h}.jpg').resize((260,218),Image.Resampling.LANCZOS)
        canvas.paste(frame,(h*260,top))
        draw.rectangle((h*260+3,top+3,h*260+81,top+34),fill='#25292c')
        draw.text((h*260+7,top+3),['수정 전','수정 후'][row],font=font,fill='white')
canvas.save(DATA/'shoulders.jpg',quality=93)
