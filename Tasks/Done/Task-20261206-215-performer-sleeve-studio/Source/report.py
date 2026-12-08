import base64,csv,io
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw,ImageFont

task=Path(__file__).resolve().parents[1];e=task/'Evidence'
prior=next((Path.cwd()/'Tasks/Done').glob('Task-*-214-performer-shoulder-mask-fit'))/'Evidence/After'
colors=['노랑','초록','파랑','분홍']
font=ImageFont.truetype('C:/Windows/Fonts/malgun.ttf',18)
bold=ImageFont.truetype('C:/Windows/Fonts/malgunbd.ttf',20)
def im(p):return Image.open(p).convert('RGB')
def thumb(p):return np.asarray(im(p)).astype('int16')
def rows(p):
    with p.open(encoding='utf-8-sig') as f:return list(csv.DictReader(f))
def pic(p,label,crop=None):
    image=im(p)
    if crop:image=image.crop(crop)
    buf=io.BytesIO();image.save(buf,'WEBP',quality=88,method=4)
    src=base64.b64encode(buf.getvalue()).decode()
    return f'<button class="photo" aria-label="{label} 확대"><img alt="{label}" src="data:image/webp;base64,{src}"></button>'
def fig(p,label,crop=None):return '<figure>'+pic(p,label,crop)+'<figcaption>'+label+'</figcaption></figure>'

assert (e/'studio-ok.txt').exists() and (e/'sequence-ok.txt').exists()
assert len(rows(e/'studio-states.csv'))==636 and len(rows(e/'sequence.csv'))==159
assert len(rows(e/'Fitting/grafts.csv'))==96 and (e/'Fitting/review-ok.txt').exists()
assert all(r['frontTailPixels']=='0' for r in rows(e/'Fitting/masks.csv'))
assert all(r['meshySha256']==r['gameSha256'] for r in rows(e/'albedo-hashes.csv'))
comparisons=[]
for h,native in [(1,3),(2,1)]:
    base=thumb(e/f'dye-{h}-raw.png')
    for palette in range(4):
        d=np.abs(base-thumb(e/f'dye-{h}-{palette}.png')).max(2)
        # Front camera: all rows below the hem, including both legs and the shoes.
        changed=int(np.count_nonzero(d[250:]))
        comparisons.append([colors[h],palette,int(np.count_nonzero(d)),changed])
        assert changed==0 and (np.max(d)==0)==(native==palette)
with (e/'palette-check.csv').open('w',newline='',encoding='utf-8-sig') as f:
    w=csv.writer(f);w.writerow(['host','palette','changedPixels','changedPixelsBelowHem']);w.writerows(comparisons)

canvas=Image.new('RGB',(920,533),'#1e2224');draw=ImageDraw.Draw(canvas)
titles=['Meshy 원본','게임 FBX','Unity 기본색','Unity 분홍 포인트']
for c,title in enumerate(titles):draw.text((112+c*200,6),title,font=font,fill='#f4e8d0')
for row,(h,body) in enumerate([(1,'wanderer2'),(2,'page')]):
    y=37+row*247;draw.text((20,y+92),colors[h],font=bold,fill='#ebece9')
    for col,file in enumerate(['raw-'+body,'game-'+body,f'dye-{h}-raw',f'dye-{h}-0']):
        photo=im(e/(file+'.png'));photo.thumbnail((195,238))
        canvas.paste(photo,(90+col*205+(195-photo.width)//2,y))
canvas.save(e/'palette.jpg',quality=94)
shoulders=Image.new('RGB',(1000,463),'#25292b');draw=ImageDraw.Draw(shoulders)
for h,color in enumerate(colors):
    draw.text((h*250+8,3),color,font=bold,fill='#f4e8d0')
    for i,(d,title) in enumerate([(prior,'이전'),(e/'After','현재')]):
        y=32+i*213;p=im(d/f'axilla-{h}.jpg').resize((248,208),Image.Resampling.LANCZOS)
        shoulders.paste(p,(h*250,y));draw.rectangle((h*250+2,y+2,h*250+50,y+28),fill='#262b2f')
        draw.text((h*250+7,y+2),title,font=font,fill='white')
shoulders.save(e/'shoulders.jpg',quality=94)

style="""*{box-sizing:border-box}body{margin:0;background:#171b1c;color:#edeeea;font:16px/1.55 'Malgun Gothic',sans-serif}main{max-width:1000px;margin:auto;padding:30px 22px 55px}header{border-top:2px solid #cabb98;padding:16px 0 2px}h1,h2,p,figure{margin:0}h1{font-size:clamp(28px,4.5vw,43px);letter-spacing:-.07em;line-height:1.25}h2{font-size:23px;letter-spacing:-.05em}section{margin-top:29px}p{margin:7px 0 12px;color:#d0d4ce}.small,figcaption{font-size:13px;color:#c2c6be}button.photo{width:100%;border:0;padding:0;line-height:0;background:#282e30;cursor:zoom-in}img{display:block;width:100%}figcaption{padding:4px 7px 7px;text-align:center}details{margin-top:8px}summary{color:#e2d2ad;cursor:pointer;padding:6px 0}.grid{display:grid;grid-template-columns:1fr 1fr;gap:7px}strong{color:#f1dcba}.note{border-top:1px solid #525653;padding-top:12px;margin-top:18px}.path{font:14px monospace;color:#d1ddd3;overflow-wrap:anywhere}dialog{max-width:96vw;max-height:94vh;padding:8px;background:#242a2b;border:1px solid #727a79;color:white}dialog img{width:auto;max-width:90vw;max-height:79vh}dialog::backdrop{background:#000b}dialog button{float:right;margin-top:6px;padding:4px 12px}.controls{padding-left:24px;color:#d0d4ce}.controls li{margin:3px 0}@media(max-width:600px){main{padding:20px 12px}.grid{grid-template-columns:1fr}}"""
html=f"""<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>단원 검수실 · 의상과 애니메이션</title><style>{style}</style><main><header><h1>단원 검수실</h1></header>
<section><h2>초록과 파랑의 원래 배색</h2><p>초록은 <strong>올리브 조끼와 카키갈색 바지</strong>, 파랑은 <strong>조끼와 바지 모두 청보라 계열</strong>이다. 두 단원의 기본색 텍스처는 Meshy ZIP과 게임 파일의 내용이 일치한다.</p>
{pic(e/'palette.jpg','원본 FBX와 게임 FBX 및 분홍 포인트색 비교')}
<p class="small">왼쪽 두 열은 Blender의 같은 기본 자세와 조명, 오른쪽 두 열은 Unity의 같은 대기 프레임이다. 두 단원 모두 네 팔레트 전체에서 바지와 신발을 포함한 하단 영역의 변경 픽셀은 0개였다.</p></section>
<section><h2>머리 위로 팔을 올린 순간</h2><p>기존 조끼의 뾰족한 끝을 안으로 넣고, 조끼 원단으로 둥근 소매산을 지어 크림색 끝단으로 마감했다. 소매 윗부분은 쇄골과 위팔 회전을 나눠 따른다.</p>{pic(e/'shoulders.jpg','네 단원의 왼쪽 겨드랑이 · 동일한 매달리기 자세와 카메라')}
<details><summary>양쪽 어깨 보기</summary><div class="grid">{''.join(fig(e/f'After/raised-{h}.jpg',color+' 단원') for h,color in enumerate(colors))}</div></details></section>
<section><h2>검수 씬 사용법</h2><p class="path">Assets/Scenes/Tests/CharacterArt/PerformerAnimationStudio.unity</p>{pic(e/'studio.png','실제 Unity 게임 뷰 · 매달리기')}
<ol class="controls"><li>씬을 열고 <strong>Play</strong>를 누르면 네 명이 순차 재생을 시작한다. <strong>동작 선택</strong>에서 상태명이나 클립명을 검색해 반복할 수 있다.</li><li><strong>매달리기 · 팔 최대 높이</strong>를 누르면 비교 프레임에서 멈춘다. 단원 하나를 선택하고 <strong>왼쪽 어깨</strong>와 회전 슬라이더로 마감을 살펴본다.</li><li>단원별로 동작을 고른 다음 <strong>전체</strong>를 누르면 서로 다른 동작을 나란히 볼 수 있다. <strong>착용 · 절단</strong>에서는 원본색, 네 포인트색, 탈, 이식할 단원과 절단 위치를 바꿀 수 있다.</li></ol></section>
<p class="small note">네 명 모두 159개 상태를 순서대로 한 바퀴 재생했다. 이식 96조합은 매달리기 두 종류를 포함한 25개 자세에서 접합부가 1 mm 이내였다. 탈 16조합은 머리 방향 5가지에서 앞쪽 머리카락 노출이 0픽셀이었다. 최대 각도에서는 소매 안쪽 원단에 국소 당김이 남는다.</p></main>
<dialog><img alt=""><button>닫기</button></dialog><script>const d=document.querySelector('dialog');document.querySelectorAll('.photo').forEach(b=>b.onclick=()=>{{const i=b.firstElementChild;d.firstElementChild.src=i.src;d.firstElementChild.alt=i.alt;d.showModal()}});d.lastElementChild.onclick=()=>d.close();d.onclick=e=>{{if(e.target===d)d.close()}}</script></html>"""
(task/'studio-review.html').write_text(html,encoding='utf-8')
