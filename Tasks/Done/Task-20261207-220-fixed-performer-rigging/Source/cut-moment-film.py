"""Encode the two Play Mode cameras without resampling the cut or the recovery."""
import csv
import json
import math
import shutil
import subprocess
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

NAMES = {"Penguin":"펭귄", "Seal":"물개", "Cat":"고양이", "Monkey":"원숭이"}
FPS, FRAMES, EVENT, SIZE = 30, 108, 30, 512
HEAD = 68
PAPER, INK = "#f6f4f0", "#302b37"

def font(size, bold=False):
    return ImageFont.truetype("C:/Windows/Fonts/"+("malgunbd.ttf" if bold else "malgun.ttf"),size)

def evidence(rows, actor, take, lost_left):
    if len(rows)!=FRAMES or [int(row["frame"]) for row in rows]!=list(range(FRAMES)):
        raise ValueError(f"{actor}/{take}: missing frame")
    times = [int(row["unity_frame"]) for row in rows]
    if any(b!=a+1 for a,b in zip(times,times[1:])): raise ValueError("Nonconsecutive game frames")
    mask = (1 if lost_left else 2) if take==2 else (4 if lost_left else 8)
    for i,row in enumerate(rows):
        if row["motion"] != ("Walk", "Run", "Hanging")[take]:
            raise ValueError(f"{actor}/{take}: unexpected game motion at frame {i}")
        if int(row["mask"])!=(0 if i<EVENT else mask) or int(row["pieces"])!=(0 if i<EVENT else 1):
            raise ValueError(f"{actor}/{take}: limb evidence at {i}")
    if take<2 and float(rows[29]["root_z"])-float(rows[0]["root_z"])<.6:
        raise ValueError(f"{actor}/{take}: player did not travel")
    def pos(r,bone):return [float(r[f"{bone}_{axis}"]) for axis in "xyz"]
    before=rows[EVENT-1]
    values=dict(actor=actor,take=("walk","run","hang")[take],cut_side="left" if lost_left else "right",
                first_hip_side_step_cm=round(100*abs(float(rows[EVENT]["hips_x"])-float(before["hips_x"])),2),
                pre_lean_deg=float(before["lean_deg"]),
                reaction_min_lean_deg=min(float(r["lean_deg"]) for r in rows[EVENT:EVENT+24]),
                reaction_max_lean_deg=max(float(r["lean_deg"]) for r in rows[EVENT:EVENT+24]))
    if take==2:
        original=pos(before,"palm")
        values["max_grip_drift_mm"]=round(max(math.dist(pos(row,"palm"),original) for row in rows[EVENT:])*1000,2)
        if values["max_grip_drift_mm"] > 10:
            raise ValueError(f"{actor}: surviving palm left its original bar contact")
    else:
        values["hip_drop_cm"]=round(100*(float(before["hips_y"])-min(float(row["hips_y"]) for row in rows[EVENT:EVENT+12])),2)
        values["post_foot_lift_cm"]=round(100*(max(float(row["stance_y"]) for row in rows[-40:])-min(float(row["stance_y"]) for row in rows[-40:])),2)
        if values["first_hip_side_step_cm"] > 3 or values["hip_drop_cm"] < 3 or values["post_foot_lift_cm"] < 4:
            raise ValueError(f"{actor}: inspect first-frame continuity, weight absorption and recovery: {values}")
    return values

def build(ffmpeg, source, review):
    with (source/"poses.csv").open(newline="") as file:
        data=list(csv.DictReader(file))
    dest=source/"cut-moment.mp4"
    frame_size=(SIZE*2,SIZE+HEAD)
    command=[str(ffmpeg),"-loglevel","error","-y","-f","rawvideo","-pix_fmt","rgb24","-s",
             f"{frame_size[0]}x{frame_size[1]}","-r",str(FPS),"-i","-","-c:v","libx264","-crf","17",
             "-pix_fmt","yuv420p","-movflags","+faststart",str(dest)]
    chapters,metrics=[],[]
    title_font,desc_font=font(24,True),font(17)
    stills=Image.new("RGB",(1000,620),PAPER)
    sheet=ImageDraw.Draw(stills)
    sheet.text((16,5),"펭귄 · 같은 동작을 절단 전부터 회복까지",font=title_font,fill=INK)
    events=(EVENT-1,EVENT+4,EVENT+11,EVENT+26)
    for j,i in enumerate(events):
        sheet.text((116+220*j,44),f"{(i-EVENT)/FPS:+.2f}초",font=desc_font,fill=INK)
    with subprocess.Popen(command,stdin=subprocess.PIPE) as proc:
        try:
            for a,(actor,label) in enumerate(NAMES.items()):
                for take,motion in enumerate(("걷기","달리기","봉 매달리기")):
                    left=(a+take)%2==0
                    side="왼" if left else "오른"
                    part=side+("팔" if take==2 else "다리")
                    title=f"{label} · {motion} 중 {part} 절단"
                    chapters.append([len(chapters)*FRAMES/FPS,title])
                    rows=[row for row in data if row["actor"]==actor and int(row["take"])==take]
                    metrics.append(evidence(rows,actor,take,left))
                    folder=source/actor/str(take)
                    frame=Image.new("RGB",frame_size,"#292733")
                    draw=ImageDraw.Draw(frame)
                    draw.text((12,4),title,font=title_font,fill="white")
                    draw.text((12,39),"정면 사선",font=desc_font,fill="#e0dce6")
                    draw.text((SIZE+12,39),"측면 사선",font=desc_font,fill="#e0dce6")
                    for i in range(FRAMES):
                        draw.rectangle((SIZE+185,0,2*SIZE,37),fill="#292733")
                        delta=(i-EVENT)/FPS
                        timestamp=f"절단 전  {abs(delta):.2f}초" if i<EVENT else f"절단 후  {delta:.2f}초"
                        draw.text((SIZE*2-14,5),timestamp,anchor="ra",font=title_font,fill="#ffc8a8" if i>=EVENT else "white")
                        for x,view in ((0,"front"),(SIZE,"side")):
                            with Image.open(folder/f"{view}-{i:03}.jpg") as img:
                                frame.paste(img,(x,HEAD))
                                if a==0 and view=="front" and i in events:
                                    mini=img.resize((178,178),Image.Resampling.LANCZOS)
                                    stills.paste(mini,(116+220*events.index(i),70+take*181))
                        if a==0 and i==EVENT:sheet.text((12,136+take*181),motion,font=desc_font,fill=INK)
                        if a==0 and take==2 and i==EVENT+9: frame.save(source/"poster.jpg",quality=95)
                        proc.stdin.write(frame.tobytes())
        finally:proc.stdin.close()
        if proc.wait():raise RuntimeError("Video encode failed")
    digest=subprocess.check_output([str(ffmpeg),"-loglevel","error","-i",str(dest),"-f","framemd5","-"],text=True)
    if sum(1 for line in digest.splitlines() if line and not line.startswith("#"))!=len(chapters)*FRAMES:
        raise ValueError("Encoded frame count differs from game recording")
    stills.save(review/"cut-moment-sequence.jpg",quality=94)
    shutil.copyfile(dest,review/dest.name)
    shutil.copyfile(source/"poster.jpg",review/"cut-moment-poster.jpg")
    shutil.copyfile(source/"poses.csv",review/"cut-moment-poses.csv")
    (review/"cut-moment-review.json").write_text(json.dumps(dict(chapters=chapters,metrics=metrics),ensure_ascii=False,indent=2),encoding="utf8")
    print(json.dumps(metrics,indent=1))

if __name__=="__main__":
    build(*map(Path,sys.argv[1:]))
