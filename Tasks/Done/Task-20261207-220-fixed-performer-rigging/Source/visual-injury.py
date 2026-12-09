"""Assemble the four actual Unity damage captures at native resolution."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

review=Path(__file__).resolve().parents[4]/"Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review"
names={"Penguin":"펭귄","Seal":"물개","Cat":"고양이","Monkey":"원숭이"}
labels=["정상","세 부위 손실","같은 손실 · 혈흔 켬","다른 단원의 아래팔 이식","원래 부위 복원"]
font=ImageFont.truetype("C:/Windows/Fonts/malgun.ttf",19)
title=ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf",27)
sheet=Image.new("RGB",(1376,1148),"#f2efe9")
draw=ImageDraw.Draw(sheet)
draw.text((22,12),"고정 외형 단원 4종 · Unity 검수",font=title,fill="#1d252c")
for i,label in enumerate(labels):
    draw.text((92+(i+.5)*256,76),label,font=font,anchor="mm",fill="#29333b")
for row,(name,display) in enumerate(names.items()):
    with Image.open(review/(name+"-unity-injury.png")) as source:
        assert source.size==(1280,256)
        y=99+row*256
        sheet.paste(source,(92,y))
        draw.text((47,y+126),display,font=font,anchor="mm",fill="#29333b")
sheet.save(review/"unity-injury-review.png")
