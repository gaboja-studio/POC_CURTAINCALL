from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import csv
root = Path(__file__).resolve().parents[1]
ev = root / 'Evidence'
names = ['노랑', '초록', '파랑', '분홍']
fonts = 'C:/Windows/Fonts/malgun'
def f(size, bold=False):
    return ImageFont.truetype(fonts + ('bd.ttf' if bold else '.ttf'), size)
def rows(tag):
    with (ev / tag / 'poses.csv').open(encoding='utf-8-sig') as stream:
        return list(csv.DictReader(stream))
def grid(filename, labels, rows_of_tiles, row_names):
    width = 322
    margin = 22
    head = 50
    pad = 14
    tile_height = width
    image = Image.new('RGB',(2*margin+(width+pad)*len(labels)-pad,head+len(row_names)*(tile_height+40)+10),'#202628')
    draw = ImageDraw.Draw(image)
    for j,label in enumerate(labels):
        draw.text((margin+j*(width+pad),9),label,font=f(21,True),fill='#f4e9cc')
    for i,tiles in enumerate(rows_of_tiles):
        y=head+i*(tile_height+40)
        for j,tile in enumerate(tiles):
            x=margin+j*(width+pad)
            draw.text((x,y),row_names[i],font=f(16),fill='#b3c3bf')
            pic=Image.open(tile).convert('RGB').resize((width,tile_height),Image.Resampling.LANCZOS)
            image.paste(pic,(x,y+28))
    image.save(ev/filename,quality=94)
def jpg(tag,kind,h,d):
    return ev/tag/f'{kind}-{h}-{d}.jpg'
grid('shoulders.jpg',['초록 단원 · 파랑 팔','분홍 단원 · 파랑 팔'],
     [[jpg('After',v,h,2) for h in (1,3)] for v in ('front','side')],['정면','왼쪽 측면'])
grid('idle.jpg',['초록 단원 · 본인 팔','분홍 단원 · 본인 팔'],
     [[jpg(tag,'idle',h,h) for h in (1,3)] for tag in ('Before','After')],['수정 전','수정 후'])
html = ['''<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>외줄 이식 어깨 검수</title><style>*{box-sizing:border-box}body{background:#202628;color:#f3ecdd;font:16px/1.6 "Malgun Gothic",sans-serif;margin:0}main{max-width:1060px;margin:32px auto 64px;padding:0 18px}h1{font-size:29px}h2{margin:32px 0 4px}h3{font-size:18px;margin:6px 0}p{color:#c7d3d0;margin:5px 0 16px}a{color:#fae0a4}img{display:block;width:100%;height:auto}section{margin-bottom:25px}.donors{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:14px}.donors p{margin:6px 0 0}.donors img{margin-bottom:6px}.idle{max-width:680px}@media(max-width:680px){.donors{grid-template-columns:1fr}h1{font-size:24px}}</style><main><h1>외줄에서 양팔을 올린 순간</h1><p>실제 Player 프리팹에서 양팔을 어깨부터 이식하고 외줄 동작(RopeHang)과 게임의 양손 접점 보정을 적용했다. 흔들림이 중앙을 지날 때 한 주기 61개 시점에서 양쪽 손목이 어깨보다 가장 높이 올라간 자세를 골랐다. 정면·측면은 같은 자세와 배율이며, 왼쪽 어깨를 확대했다. 위쪽 사진의 가는 줄은 손 접점 위치를 표시한 검수용 줄이다. 사진을 누르면 원본 크기로 열린다.</p>''']
for h in (1,3):
    html.append(f'<section><h2>{names[h]} 단원</h2><div class="donors">')
    for donor in range(4):
        if donor==h: continue
        html.append(f'<div><h3>{names[donor]} 단원의 양팔</h3>')
        for kind,label in [('grip','양손 자세'),('front','어깨 정면'),('side','어깨 왼쪽 측면')]:
            link=f'Evidence/After/{kind}-{h}-{donor}.jpg'
            html.append(f'<p>{label}</p><a href="{link}"><img loading="lazy" src="{link}" alt="{names[h]} 단원 {names[donor]} 팔 {label}"></a>')
        html.append('</div>')
    html.append('</div></section>')
with (ev/'After'/'seams.csv').open() as stream: gaps=list(csv.DictReader(stream))
worst=max(float(row['maxGapMM']) for row in gaps)
html.append(f'<p>양쪽 어깨 봉합 경계 12곳의 최대 벌어짐은 {worst:.4f} mm였다. 측면에서는 몸판에 덧붙인 둥근 소매산의 윤곽이 보인다. <a href="Evidence/After/seams.csv">접합부 측정값</a></p>')
html.append('<h2>서 있을 때 팔의 벌어짐</h2><p>초록·분홍 전용 대기 자세에서 팔꿈치와 손목을 조금 모았다. 같은 대기 시점에서 손목이 몸 쪽으로 약 3 cm 이동했다. <a href="Evidence/Before/poses.csv">수정 전 수치</a> · <a href="Evidence/After/poses.csv">수정 후 수치</a></p><a href="Evidence/idle.jpg"><img class="idle" src="Evidence/idle.jpg" alt="자기 팔을 단 초록과 분홍 단원의 대기 자세 보정 전후"></a></main></html>')
(root/'review.html').write_text(''.join(html),encoding='utf-8')

