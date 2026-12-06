from pathlib import Path
import csv, colorsys
from PIL import Image
import numpy as np

folder=Path(__file__).resolve().parents[1]
raw=Path('Assets/_ThirdParty/CharacterArt/ModularPerformers/Game')
rows=[]
for body,hue,sat,val in [('Starling',.10,.66,.63),('Wanderer2',.14,.43,.43),('Page',.72,.27,.42),('Wanderer',.027,.40,.62)]:
    a=np.asarray(Image.open(raw/(body+'.png')).convert('RGB'))/255
    for kind,target in [('vest',(hue,sat,val)),('sleeve',(.08,.22,.84))]:
        best=None
        for y in range(32,len(a)-32,16):
            for x in range(32,a.shape[1]-32,16):
                tile=a[y-28:y+28:4,x-28:x+28:4]
                h,s,v=colorsys.rgb_to_hsv(*tile.mean(axis=(0,1)))
                dh=abs((h-target[0]+.5)%1-.5)
                loss=4*dh+.55*abs(s-target[1])+.40*abs(v-target[2])+tile.std(axis=(0,1)).sum()*.50
                if best is None or loss<best[0]:best=(loss,x,y)
        _,x,y=best;rows.append((body,kind,x/a.shape[1],1-y/len(a)))
with (folder/'Evidence/swatch.csv').open('w',newline='') as f:
    w=csv.writer(f);w.writerow(['body','fabric','u','v']);w.writerows(rows)
