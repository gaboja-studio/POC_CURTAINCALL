"""Compose the native-colour wrist QA panels from wrist-qa.py --render."""
import json
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

PROJECT=Path(__file__).resolve().parents[4]
REVIEW=PROJECT/"Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review"
FRAMES=PROJECT/"Library/HandRigScratch/WristRevision"
REST=(("before","Prior cuff"),("palm","Palm"),("back","Back"),("thumb","Thumb side"),("little","Little-finger side"))
MOTION=(("Curl","Finger curl"),("Walk","Walk"),("Hang","Hanging"),("Flex","Flexion +60°"),("Extend","Extension 60°"))

def font(size,bold=False):
    return ImageFont.truetype("segoeuib.ttf" if bold else "segoeui.ttf",size)

def sheet(name):
    qa=json.loads((REVIEW/f"{name}-wrist-qa.json").read_text())
    paper=(244,243,239);ink=(29,46,52);muted=(69,88,93)
    panel=(75,90,98);arm=(117,219,230);hand=(255,195,114)
    cellw,cellh=384,344
    image=Image.new("RGB",(5*cellw+6*12,4*(cellh+68)+132),paper)
    draw=ImageDraw.Draw(image)
    draw.text((14,7),f"{name}   /   Wrist and cuff",font=font(33,True),fill=ink)
    draw.text((16,55),f"Blender 5.2   ·   {qa['rig_sha256'][:12]}   ·   Native materials   ·   Same orthographic scale in all panels",font=font(20),fill=muted)
    for si,side in enumerate(("Left","Right")):
        for group,columns in enumerate((REST,MOTION)):
            y=96+(si*2+group)*(cellh+68)
            for j,(key,title) in enumerate(columns):
                x=12+j*(cellw+12)
                draw.text((x,y),f"{side}   /   {title}",font=font(19,True),fill=ink)
                snap=Image.open(FRAMES/name/f"{side}-{key}.png").convert("RGBA")
                tile=Image.new("RGBA",snap.size,panel+(255,))
                tile.alpha_composite(snap)
                image.paste(tile.convert("RGB"),(x,y+31))
                if group:
                    shot=qa["pictured"][side][key]
                    cx,cy=x+41,y+31+cellh-40
                    draw.rounded_rectangle((cx-32,cy-32,cx+32,cy+32),8,fill=(37,52,58))
                    for vec,col in zip(shot["projected_axes"],(arm,hand)):
                        dx,dy=vec
                        draw.line((cx,cy,cx+dx*26,cy+dy*26),fill=col,width=4)
                    draw.ellipse((cx-3,cy-3,cx+3,cy+3),fill=paper)
                    draw.text((x,y+cellh+33),f"Forearm to palm   {shot['angle']:.1f}°",font=font(16),fill=muted)
    draw.text((14,image.height-32),"Axis inset   ·   Cyan: elbow direction   /   Amber: middle knuckle direction   ·   Angles measured in 3D. Walk and hanging use FBX motion sampled in Blender.",font=font(17),fill=muted)
    image.save(REVIEW/f"{name}-wrist-qa.png",optimize=True)

for name in sys.argv[1:]:sheet(name)
