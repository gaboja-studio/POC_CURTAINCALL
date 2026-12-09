"""Encode synchronized Unity body/detail frames and publish the reviewed hand comparisons."""
import csv
import json
import subprocess
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

NAMES = {"Penguin":"펭귄","Seal":"물개","Cat":"고양이","Monkey":"원숭이"}
FRAMES = 36
FPS = 24
PANEL = 448
WIDTH, HEIGHT = 2*PANEL, PANEL+74

def font(size, bold=False):
    return ImageFont.truetype("C:/Windows/Fonts/" + ("malgunbd.ttf" if bold else "malgun.ttf"),size)

def scenes(index):
    support_leg = "오른발" if index%2==0 else "왼발"
    support_arm = "오른손" if index%2==0 else "왼손"
    return ["대기","걷기","달리기",support_leg+"로 균형 잡기",support_leg+"로 걷기",support_leg+"로 뛰기",
            "두 다리 손실 · 기어가기",support_arm+"으로 매달리기",support_arm+"으로 줄 잡기","복구 후 걷기"]

def hand_sheet(name,label,cache,out):
    w,h = 350,280
    canvas = Image.new("RGB",(3*w,2*h+100),"#eeece8")
    draw = ImageDraw.Draw(canvas)
    draw.text((12,4),label+" · 오른손",font=font(24,True),fill="#252632")
    for chapter,action in enumerate(scenes(0)[:3]):
        draw.text((chapter*w+10,44),action,font=font(19),fill="#252632")
        for i,revision in enumerate(("before","final")):
            path=cache/revision/name/f"{chapter:02}/detail-18.jpg"
            with Image.open(path) as img:
                canvas.paste(img.crop((20,60,428,386)).resize((w,h)),(chapter*w,78+i*h))
            x,y=chapter*w+8,85+i*h
            draw.rectangle((x,y,x+64,y+26),fill="#2a2931")
            draw.text((x+5,y+1),("교정 전","교정 후")[i],font=font(17),fill="white")
    canvas.save(out/f"{name}-locomotion-hand.jpg",quality=92)

def build(ffmpeg,cache,out):
    final=cache/"final"
    with (final/"poses.csv").open() as f:
        rows=list(csv.DictReader(f))
    expected=len(NAMES)*10*FRAMES
    if len(rows)!=expected: raise ValueError(f"Expected {expected} live poses, found {len(rows)}")
    lift={"walk":[],"run":[]}
    drift=[]
    for index,name in enumerate(NAMES):
        left=index%2==1
        missing_leg,missing_arm=(8,2) if left else (4,1)
        masks=[0,0,0,missing_leg,missing_leg,missing_leg,12,missing_arm,12|missing_arm,0]
        for chapter,mask in enumerate(masks):
            samples=[r for r in rows if r["actor"]==name and int(r["chapter"])==chapter]
            assert len(samples)==FRAMES and {int(r["missing"]) for r in samples}=={mask},(name,chapter)
            if chapter in (4,5):
                ankle=[float(r["left_foot_y" if left else "right_foot_y"]) for r in samples]
                excursion=max(ankle)-min(ankle)
                assert excursion>.045, (name,chapter,"planted foot never lifted")
                assert sum(y<=min(ankle)+.008 for y in ankle)>=4,(name,chapter,"missing stance")
                lift["walk" if chapter==4 else "run"].append(excursion*100)
            if chapter in (7,8):
                drift.append(max(float(r["grip_drift_mm"]) for r in samples))
    if max(drift)>15: raise ValueError(f"Grip drift {max(drift)} mm")
    frames=iter(rows)
    dest=cache/"support-motion.mp4"
    command=[str(ffmpeg),"-hide_banner","-loglevel","error","-y","-f","rawvideo","-pix_fmt","rgb24",
             "-video_size",f"{WIDTH}x{HEIGHT}","-framerate",str(FPS),"-i","-","-c:v","libx264",
             "-crf","18","-pix_fmt","yuv420p","-movflags","+faststart",str(dest)]
    chapters=[]
    with subprocess.Popen(command,stdin=subprocess.PIPE) as proc:
        try:
            for a,(name,label) in enumerate(NAMES.items()):
                hand_sheet(name,label,cache,out)
                for chapter,title in enumerate(scenes(a)):
                    path=final/name/f"{chapter:02}"
                    base=Image.new("RGB",(WIDTH,HEIGHT),"#292633")
                    draw=ImageDraw.Draw(base)
                    draw.text((14,6),label+"   "+title,font=font(23,True),fill="white")
                    draw.text((14,44),"전신",font=font(16),fill="#dfdce2")
                    detail="오른손 확대" if chapter<3 or chapter==9 else "지지 다리" if chapter<6 else "측면"
                    draw.text((PANEL+12,44),detail,font=font(16),fill="#dfdce2")
                    chapters.append([len(chapters)*FRAMES/FPS,label+" · "+title])
                    for i in range(FRAMES):
                        row=next(frames)
                        if (row["actor"],int(row["chapter"]),int(row["frame"]))!=(name,chapter,i):
                            raise ValueError(row)
                        for x,view in ((0,"body"),(PANEL,"detail")):
                            with Image.open(path/f"{view}-{i:02}.jpg") as im: base.paste(im,(x,74))
                        proc.stdin.write(base.tobytes())
                        if a==0 and chapter==4 and i==15: base.save(out/"support-poster.jpg",quality=93)
        finally:
            proc.stdin.close()
        if proc.wait():raise RuntimeError("Video encode failed")
    decoded=subprocess.check_output([str(ffmpeg),"-loglevel","error","-i",str(dest),"-f","framemd5","-"],text=True)
    if sum(1 for s in decoded.splitlines() if s and not s.startswith("#"))!=expected:
        raise ValueError("Decoded frame count differs from capture")
    (out/dest.name).write_bytes(dest.read_bytes())
    (out/"support-chapters.json").write_text(json.dumps(chapters,ensure_ascii=False),encoding="utf8")
    (out/"support-poses.csv").write_bytes((final/"poses.csv").read_bytes())
    (out/"support-hands.csv").write_bytes((final/"hands.csv").read_bytes())
    proof={"walk_ankle_travel_cm":lift["walk"],"run_ankle_travel_cm":lift["run"],
           "max_grip_drift_mm":max(drift),"frames":len(rows),"fps":FPS}
    (out/"support-measurements.json").write_text(json.dumps(proof,indent=2),encoding="utf8")
    print(f"{expected} frames at {FPS} fps; {len(chapters)} chapters")

if __name__=="__main__":
    build(*map(Path,sys.argv[1:]))
