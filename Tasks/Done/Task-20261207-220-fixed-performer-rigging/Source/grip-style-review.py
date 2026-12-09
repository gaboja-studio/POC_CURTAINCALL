"""Compare matching Unity renders and package the offline review panels."""
import csv
import json
import subprocess
import sys
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageStat

ACTORS = {"Seal":"물개","Penguin":"펭귄","Cat":"고양이","Monkey":"원숭이"}
MOUNTS = {"pole":"그네 봉","rope":"외줄"}
STYLES = ("카툰","카툰 + 디더링","Unlit","Unlit + 디더링")
SIZE, FPS, COUNT = 448,18,54

def load(path):
    with Image.open(path) as img:
        return img.convert("RGB")

def difference(first,second):
    return sum(ImageStat.Stat(ImageChops.difference(first,second)).mean)/3

def build(source,dest,ffmpeg):
    rows=list(csv.DictReader((source/"frames.csv").open()))
    panels=[]
    header=38
    dimensions=(2*SIZE,2*(SIZE+header))
    title=ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf",20)
    font=ImageFont.truetype("C:/Windows/Fonts/malgun.ttf",17)
    video=source/"grip-style.mp4"
    args=[str(ffmpeg),"-y","-loglevel","error","-f","rawvideo","-pix_fmt","rgb24","-s",f"{dimensions[0]}x{dimensions[1]}","-r",str(FPS),"-i","-","-c:v","libx264","-crf","15","-pix_fmt","yuv420p","-movflags","+faststart",str(video)]
    with subprocess.Popen(args,stdin=subprocess.PIPE) as encoder:
        for actor,name in ACTORS.items():
            for m,(mount,label) in enumerate(MOUNTS.items()):
                folder=source/f"{actor}-{mount}"
                samples=[row for row in rows if row["actor"]==actor and int(row["mount"])==m]
                ticks=[int(r["unityFrame"]) for r in samples]
                assert len(ticks)==COUNT and ticks==list(range(ticks[0],ticks[0]+COUNT)),folder
                assert all((int(r["mask"])==0)==(i<18) for i,r in enumerate(samples)),folder
                if not m:
                    travel=[float(r["grip_z"]) for r in samples]
                    assert max(travel)-min(travel)>.08, "Trapeze did not swing"
                panels.append(dict(actor=name,mount=label,start=(len(panels)*COUNT)/FPS,key=folder.name))
                frame=Image.new("RGB",dimensions,"#25242f")
                draw=ImageDraw.Draw(frame)
                for i in range(COUNT):
                    images=[load(folder/f"{style}-{i:02}.png") for style in range(4)]
                    if i in (17,36):
                        diffs=[difference(images[a],images[b]) for a,b in ((0,1),(2,3),(0,2))]
                        if min(diffs)<.12:
                            raise ValueError(f"{folder.name} frame {i}: indistinguishable shader outputs {diffs}")
                    for j,img in enumerate(images):
                        x=(j%2)*SIZE;y=(j//2)*(SIZE+header)
                        draw.rectangle((x,y,x+SIZE,y+header-1),fill="#25242f")
                        draw.text((x+9,y+4),STYLES[j],font=title,fill="white")
                        draw.text((x+SIZE-9,y+7),f"{name} · {label} · {(i-18)/FPS:+.2f}초",font=font,fill="#f6d8c0",anchor="ra")
                        frame.paste(img,(x,y+header))
                    if i==36:
                        frame.save(dest/f"grip-{folder.name}-styles.png")
                        if len(panels)==1:frame.save(dest/"grip-style-poster.jpg",quality=94)
                    encoder.stdin.write(frame.tobytes())
                sheet=Image.new("RGB",(4*SIZE,2*(SIZE+header)),"#25242f")
                draw=ImageDraw.Draw(sheet)
                for k,i in enumerate((17,36)):
                    for j,view in enumerate(("hand","back","thumb","side")):
                        x=j*SIZE;y=k*(SIZE+header)
                        draw.text((x+12,y+6),("양손" if k==0 else "절단 후 남은 손")+" · "+("손 앞","손 뒤","엄지","어깨 측면")[j],font=title,fill="white")
                        sheet.paste(load(folder/f"{view}-{i}.png"),(x,y+header))
                sheet.save(dest/f"grip-{folder.name}-contact.jpg",quality=96)
        encoder.stdin.close()
        if encoder.wait(): raise RuntimeError("Video encode failed")
    import shutil
    raised=Image.new("RGB",(SIZE*3,4*(SIZE+header)),"#25242f")
    draw=ImageDraw.Draw(raised)
    for i,(actor,name) in enumerate(ACTORS.items()):
        for stage,label in enumerate(("정상","팔꿈치 아래 절단","어깨 절단")):
            x=SIZE*stage;y=(SIZE+header)*i
            draw.text((x+12,y+5),f"{name} · {label}",font=title,fill="white")
            raised.paste(load(source/f"{actor}-raise-{stage}.png"),(x,y+header))
    raised.save(dest/"grip-raised-sleeve.jpg",quality=94)
    shutil.copyfile(video,dest/video.name)
    shutil.copyfile(source/"contacts.csv",dest/"grip-contact-measurements.csv")
    shutil.copyfile(source/"frames.csv",dest/"grip-film-frames.csv")
    (dest/"grip-style-chapters.json").write_text(json.dumps(panels,ensure_ascii=False,indent=2),encoding="utf8")
    before=load(dest/"grip-seal-before.jpg")
    after=load(Path("Library/CutMomentReview/final/Seal/2/front-104.jpg"))
    compare=Image.new("RGB",(1024,474),"#25242f")
    draw=ImageDraw.Draw(compare)
    for i,(im,label) in enumerate(((before,"교정 전"),(after,"교정 후"))):
        draw.text((512*i+12,7),label,font=title,fill="white")
        crop=im.crop((112,50,400,295))
        compare.paste(crop.resize((512,436),Image.Resampling.LANCZOS),(512*i,38))
    compare.save(dest/"grip-seal-before-after.jpg",quality=95)

if __name__=="__main__":
    build(*map(Path,sys.argv[1:]))
