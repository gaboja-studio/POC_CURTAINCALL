"""Publish the measured Blender elbow sections and three textured views per pose."""
import json
import sys
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

PROJECT=Path(__file__).resolve().parents[4]
WORK=PROJECT/"Library/ElbowReview/Blender"
REVIEW=PROJECT/"Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review"

def sheet(name):
    qa=json.loads((REVIEW/f"{name}-elbow-qa.json").read_text())
    paper,ink=(244,243,239),(29,46,52)
    w,h=288,258
    font=lambda n:ImageFont.truetype("segoeui.ttf",n)
    image=Image.new("RGB",(2*(3*w+30)+16,3*(h+85)+122),paper)
    draw=ImageDraw.Draw(image)
    draw.text((20,10),name+"  /  Elbow sleeve",font=font(34),fill=ink)
    draw.text((20,60),"Blender armature and native materials   ·   "+qa["rig_sha256"][:12]+
              "   ·   Diameter measured across 24 directions in the elbow section",font=font(21),fill=ink)
    for col,side in enumerate(("Left","Right")):
        for row,(key,label) in enumerate((("Rest","Bind pose"),("Hang","Overhead hanging"),("Flex","Elbow flexion"))):
            data=min(qa[key][side],key=lambda v:v["center_min_ratio"])
            x=12+col*(3*w+30);y=105+row*(h+85)
            text=f"{side}   /   {label}     {data['angle_deg']:.1f}° flexion     {data['center_min_width_mm']:.1f} mm diameter"
            draw.text((x,y),text,font=font(23),fill=ink)
            for j,view in enumerate(("front","side","oblique")):
                src=Image.open(WORK/name/f"{side}-{key}-{view}.png").convert("RGBA")
                src.thumbnail((w,h),Image.Resampling.LANCZOS)
                tile=Image.new("RGBA",src.size,(80,93,98,255));tile.alpha_composite(src)
                xx=x+j*(w+5);image.paste(tile.convert("RGB"),(xx,y+37))
                draw.text((xx,y+h+39),view.capitalize(),font=font(17),fill=ink)
    image.save(REVIEW/f"{name}-elbow-qa.png",optimize=True)

for name in sys.argv[1:]:sheet(name)
