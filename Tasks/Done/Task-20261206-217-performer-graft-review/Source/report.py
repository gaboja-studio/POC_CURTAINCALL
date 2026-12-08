from pathlib import Path
import csv
import numpy as np
from PIL import Image, ImageDraw, ImageFont
root=Path(__file__).resolve().parents[1]
e=root/'Evidence'
def rows(name):
    with (e/name).open(encoding='utf-8-sig') as f: return list(csv.DictReader(f))
def load(name): return Image.open(e/name).convert('RGB')
font_path='C:/Windows/Fonts/malgun.ttf'
def font(size): return ImageFont.truetype(font_path,size)
hosts=['노랑','초록','파랑','분홍']
masks=['토끼','곰','원숭이','강아지']
extremities=['왼다리','오른다리','왼팔','오른팔']
motions={'RopeHang':'외줄 매달리기','CannonRise':'대포 발사 상승','FlightApex':'비행 정점'}
photos=rows('photos.csv')
for group in range(2):
    panel=Image.new('RGB',(1048,640 if group==1 else 430),'#191e20');draw=ImageDraw.Draw(panel)
    for col,row in enumerate(photos[group*2:group*2+2]):
        h=int(row['host']); d=int(row['donor']); p=int(row['limb']); distal=int(row['distal'])
        joint=(['골반','무릎'] if p<2 else ['어깨','팔꿈치'])[distal]
        x=16+col*520
        draw.text((x,11),f"{hosts[h]} 단원  ·  {hosts[d]} 단원의 {extremities[p]}",font=font(23),fill='#f5eddf')
        draw.text((x,48),f"{motions[row['state']]}   /   {joint} 이식",font=font(17),fill='#d7bd91')
        pose=load(f'pose-{h}.jpg').resize((182,167),Image.Resampling.LANCZOS)
        loupe=load(f'joint-{h}.jpg').resize((320,293),Image.Resampling.LANCZOS)
        panel.paste(pose,(x,128));panel.paste(loupe,(x+184,84))
        fx=x+float(row['focusX'])*182;fy=128+float(row['focusY'])*167
        ry=max(8,float(row['cropHalfHeight'])*167);rx=ry*480/440
        draw.rectangle((fx-rx,fy-ry,fx+rx,fy+ry),outline='#ffda8c',width=2)
        draw.text((x,386),'전체 자세',font=font(16),fill='#b8c5c5')
        draw.text((x+184,386),'같은 각도의 접합부 확대',font=font(16),fill='#b8c5c5')
        if group==1:
            panel.paste(load(f'flight-profile-{h}.jpg').resize((438,192),Image.Resampling.LANCZOS),(x,425))
            draw.text((x+6,430),'같은 순간 · 비행 측면',font=font(16),fill='#fff0d4',stroke_width=1,stroke_fill='#1d2527')
    panel.save(e/('rope.jpg' if group==0 else 'cannon.jpg'),quality=94)
def array(name): return np.asarray(load(name),dtype=np.int16)
levels=[]; old_levels=[]
for i in range(4):
    clean=array(f'new-{i}-0.png')
    bg=clean[-1,0]
    silhouette=np.max(np.abs(clean-bg),axis=2)>10
    def pct(a):
        return round(100*(silhouette & (np.max(np.abs(clean-a),axis=2)>16)).sum()/silhouette.sum(),2)
    levels.append([pct(array(f'new-{i}-{n}.png')) for n in (0,1,2,3)])
    old0=array(f'old-{i}-0.png');old3=array(f'old-{i}-3.png')
    old_silhouette=np.max(np.abs(old0-old0[-1,0]),axis=2)>10
    old_levels.append(round(100*((np.max(np.abs(old0-old3),axis=2)>16)&old_silhouette).sum()/old_silhouette.sum(),2))
    if pct(array(f'off-{i}.png'))>.1: raise ValueError('Blood visibility off: '+str(i))
panel=Image.new('RGB',(1012,342),'#191e20')
draw=ImageDraw.Draw(panel)
for i in range(4):
    x=12+250*i
    panel.paste(load(f'new-{i}-3.png').resize((240,253),Image.Resampling.LANCZOS),(x,45))
    draw.text((x,9),masks[i],font=font(21),fill='#f5eddf')
    draw.text((x,306),f'탈 표면 변화  {levels[i][3]:.1f}%',font=font(17),fill='#d7bd91')
panel.save(e/'masks.jpg',quality=94)
with (e/'coverage.csv').open('w',encoding='utf-8') as f:
    f.write('mask,old3,new0,new1,new2,new3\n')
    for i in range(4): f.write(str(i)+','+str(old_levels[i])+','+','.join(map(str,levels[i]))+'\n')
metrics=rows('seams.csv')
assert len(metrics)==480
assert len(set((r['host'],r['donor'],r['limb'],r['distal']) for r in metrics))==96
gap=max(float(r['maxGapMM']) for r in metrics)
live=rows('live.csv')
gap=max(gap,max(float(r['maximumGapMM']) for r in live))
images=''
for name,cap in [('rope.jpg','외줄 매달리기'),('cannon.jpg','대포 발사와 비행')]:
    images+=f'<figure><h2>{cap}</h2><a href="Evidence/{name}"><img src="Evidence/{name}" alt="{cap} 전신과 접합부 확대"/></a></figure>'
report=f"""<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>단원 이식 검수</title>
<style>*{{box-sizing:border-box}}body{{margin:0;background:#161b1c;color:#eee9df;font:16px/1.6 'Malgun Gothic',sans-serif}}main{{max-width:1100px;margin:auto;padding:30px 16px 46px}}h1{{margin:0;font-size:clamp(26px,5vw,40px)}}h2{{margin:0 0 8px;font-size:22px}}p{{margin:4px 0 14px;color:#c3cdca}}small,figcaption{{color:#bbc3bd}}figure{{margin:26px 0}}img{{display:block;width:100%;height:auto}}a{{color:#dcc59f}}.compare{{display:grid;grid-template-columns:1fr 1fr;gap:10px;max-width:750px}}.compare figure{{margin:0}}.compare figcaption{{margin:4px 0}}details{{margin:20px 0}}</style><main>
<h1>이식한 팔다리의 접합부</h1><p>4명 × 다른 단원 3명 × 팔다리 4개 × 이식 위치 2곳 = 96조합. 외줄 매달리기와 대포 상승·정점·추락·착지에서 이식 띠 양쪽의 정점을 측정했다.</p>
<p><strong>가장 큰 틈 {gap:.4f} mm</strong>　검수 기준 1 mm · 480개 조합별 동작 확인 · 무작위 전신 이식 상태로 매달리기·상승·정점 연속 재생</p>
{images}
<details><summary>접합 띠의 정확한 위치 보기</summary><p>초록 점은 같은 확대 사진에 투영한 이식 띠의 실제 정점이다. 덧소매 아래 가려진 점도 표시했다.</p><div class="compare">{''.join('<figure><img src="Evidence/rim-'+str(i)+'.jpg"><figcaption>'+hosts[i]+' 단원</figcaption></figure>' for i in range(4))}</div></details>
<h2>세 부위 절단 시 탈과 의상의 혈흔</h2><p>왼다리·오른다리·왼팔 순으로 절단했다. 같은 자세와 조명에서 맨 아래 턱과 다친 쪽 볼로 번지는 흔적을 비교했다.</p>
<a href="Evidence/masks.jpg"><img src="Evidence/masks.jpg" alt="세 부위 절단 후 토끼, 곰, 원숭이, 강아지 탈의 혈흔"/></a><small>표면 변화는 정면 사선에서 보이는 탈 픽셀 중 정상 상태와 RGB 채널 값이 16/255 넘게 달라진 비율이다.</small>
<div class="compare"><figure><img src="Evidence/off-context.png" alt="세 부위 절단 상태에서 혈흔 표시 끔"/><figcaption>3부위 절단 · 혈흔 끔</figcaption></figure><figure><img src="Evidence/after-context.png" alt="같은 자세에서 혈흔 표시 켬"/><figcaption>같은 자세 · 혈흔 켬</figcaption></figure></div>
<details><summary>단계별 수치와 검증 기록</summary><p><a href="Evidence/coverage.csv">탈 변화율 0–3단계</a> · <a href="Evidence/seams.csv">이식별 실측</a> · <a href="Evidence/live.csv">실시간 재생</a> · <a href="Evidence/buttons.txt">화면 버튼 확인</a></p></details></main></html>"""
(root/'review.html').write_text(report,encoding='utf-8')
print('max mm',gap,'coverage',levels,'old',old_levels)

