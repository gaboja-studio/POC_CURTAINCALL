from pathlib import Path
import csv
import numpy as np
from PIL import Image, ImageDraw, ImageFont
root=Path(__file__).resolve().parents[1]
e=root/'Evidence'
cast=['노랑','초록','파랑','분홍']
masks=['토끼','곰','원숭이','강아지']
def read(tag,f):return np.array(Image.open(e/tag.title()/(f+'.png')).convert('RGB'),dtype=np.int16)
def rows(p):
    with p.open(encoding='utf-8-sig') as f:return list(csv.DictReader(f))
def font(n):return ImageFont.truetype('C:/Windows/Fonts/malgun.ttf',n)
def outline(frame):return np.max(abs(frame),axis=2)>16
metrics=[]
for tag in ('before','after'):
    bounds=[]
    for row in range(4):
        c=read(tag,f'{row}-clean');b=read(tag,f'{row}-blood');bg=read(tag,f'{row}-behind')
        for host in range(4):
            mask=([0,1,3,2][host]+row)%4
            x=325+234*host
            cut=np.s_[90:350,x:x+226]
            silhouette=outline(c[cut]-bg[cut])
            impact=outline(c[cut]-b[cut])&silhouette
            ys,xs=np.where(silhouette)
            if len(ys)<400:raise ValueError(('mask pixels',tag,row,host,len(ys)))
            bounds.append([row,host,mask+1,x+xs.min(),90+ys.min(),x+xs.max()+1,90+ys.max()+1])
            top=ys.min()+(ys.max()-ys.min())*.42
            high=silhouette & (np.indices(silhouette.shape)[0]<=top)
            metrics.append(dict(tag=tag,row=row,host=host,mask=mask,pixels=int(silhouette.sum()),
                changed=round(100*impact.sum()/silhouette.sum(),2),upper=round(100*(impact&high).sum()/max(1,high.sum()),2)))
    with (e/tag.title()/'boxes.csv').open('w',newline='') as f:
        writer=csv.writer(f)
        writer.writerow(['row','host','mask','minX','minY','maxX','maxY'])
        writer.writerows(bounds)
with (e/'coverage.csv').open('w',newline='') as f:
    writer=csv.DictWriter(f,metrics[0].keys());writer.writeheader();writer.writerows(metrics)
bodies={tag:rows(e/tag.title()/'body.csv') for tag in ('before','after')}
# Keep the same camera, scale and floor line for both exposures.
panel=Image.new('RGB',(972,858),'#1b2022');d=ImageDraw.Draw(panel)
for j,tag in enumerate(('before','after')):
    im=Image.open(e/tag.title()/'body.png').convert('RGB').crop((324,213,1252,563))
    off=9+426*j
    d.text((21,off),('수정 전','수정 후')[j],font=font(23),fill='#f8e4bf')
    panel.paste(im,(22,off+34))
    for h,name in enumerate(cast):
        x=140+h*235;cm=100*float(bodies[tag][h]['height'])
        d.text((x,off+393),f'{name}  {cm:.1f} cm',font=font(15),fill='#e2e8de',anchor='mt')
panel.save(e/'bodies.jpg',quality=94)
panel=Image.new('RGB',(974,355),'#1b2022');d=ImageDraw.Draw(panel)
for j,tag in enumerate(('before','after')):
    off=3+170*j; d.text((18,off+6),('수정 전','수정 후')[j],font=font(21),fill='#f8e4bf')
    im=Image.open(e/tag.title()/'0-blood.png').convert('RGB');clean=read(tag,'0-clean');back=read(tag,'0-behind')
    for h in range(4):
        x=325+234*h
        yy,xx=np.where(outline(clean[90:350,x:x+226]-back[90:350,x:x+226]))
        px=(xx.min()+xx.max())//2+x;py=(yy.min()+yy.max())//2+90
        tile=im.crop((int(px)-72,int(py)-66,int(px)+72,int(py)+66))
        pos=108+h*215;panel.paste(tile,(pos,off+4))
        val=next(r['changed'] for r in metrics if r['tag']==tag and r['row']==0 and r['host']==h)
        d.text((pos+72,off+139),f'{masks[[0,1,3,2][h]]}  {val:.1f}%',font=font(16),fill='#e2e8de',anchor='mt')
panel.save(e/'masks.jpg',quality=95)
def table(rows):return ''.join('<tr>'+''.join('<td>'+str(c)+'</td>' for c in r)+'</tr>' for r in rows)
headers='<tr><th>단원</th><th>키</th><th>어깨 겉폭</th><th>골반 겉폭</th></tr>'
mt=[]
for h in range(4):
    mt.append([cast[h]]+[f"{float(bodies['before'][h][key])*100:.1f} → {float(bodies['after'][h][key])*100:.1f}" for key in ['height','shoulder','hip']])
report=f"""<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>단원 체형과 탈 검수</title><style>*{{box-sizing:border-box}}body{{background:#1b2022;color:#f1f1e8;font:16px/1.55 'Malgun Gothic',sans-serif}}main{{max-width:980px;margin:32px auto;padding:0 12px 36px}}img{{width:100%;height:auto;display:block}}h2{{margin:30px 0 6px}}p{{color:#ced5cf;margin:4px 0 10px}}td,th{{padding:6px 12px;text-align:right;border-bottom:1px solid #475150}}a{{color:#eed2a1}}</style><main><h1>단원 체형과 탈 검수</h1><h2>같은 전신 시점에서 본 세 부위 절단</h2><p>같은 단원·탈·포인트색 조합을 같은 조명과 자세로 촬영했다. 수치는 각 탈이 화면에 차지하는 픽셀 중 혈흔을 켰을 때 RGB 채널 값이 16/255를 넘게 변한 비율이다.</p><a href="Evidence/masks.jpg"><img src="Evidence/masks.jpg" alt="토끼·곰·강아지·원숭이 탈의 혈흔 전후"/></a>
<h2>같은 바닥선에서 본 어깨·골반·키</h2><a href="Evidence/bodies.jpg"><img src="Evidence/bodies.jpg" alt="맨얼굴 네 단원의 체형 수정 전후"/></a><p>단위 cm. 키는 대기 자세에서 신발 밑창부터 머리카락 끝까지다. 어깨와 골반은 착용한 옷의 겉폭이다.</p><table>{headers}{table(mt)}</table>
<p><a href="Evidence/coverage.csv">16개 착용 조합 측정값</a> · <a href="Evidence/seams.csv">이식 접합부 동작 검수</a> · <a href="Evidence/After/0-blood.png">Unity 전체 화면</a></p></main></html>"""
(root/'review.html').write_text(report,encoding='utf-8')
print('first row:',[(r['tag'],masks[r['mask']],r['changed'],r['upper']) for r in metrics if r['row']==0])
print('all after ranges:',[(masks[m],min(r['changed'] for r in metrics if r['tag']=='after' and r['mask']==m),max(r['changed'] for r in metrics if r['tag']=='after' and r['mask']==m)) for m in range(4)])

