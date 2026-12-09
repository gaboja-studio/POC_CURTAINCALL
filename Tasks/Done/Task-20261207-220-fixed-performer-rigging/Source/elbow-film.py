"""Compare identical hanging timestamps in the two encoded Unity gallery films."""
import io
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


def decode(ffmpeg, film, frame):
    data = subprocess.check_output([
        str(ffmpeg), "-hide_banner", "-loglevel", "error", "-i", str(film),
        "-vf", f"select=eq(n\\,{frame})", "-frames:v", "1",
        "-f", "image2pipe", "-c:v", "png", "-",
    ])
    image = Image.open(io.BytesIO(data)).convert("RGB")
    if image.size != (1280,720):
        raise ValueError(f"Gallery camera framing changed in {film}")
    return image


def compare(ffmpeg, before, after, output):
    films = [[decode(ffmpeg, path, frame) for frame in (180,612)] for path in (before,after)]
    names = ("펭귄", "물개", "고양이", "원숭이")
    paper = "#f6f5f3"
    ink = "#292536"
    # The gallery keeps these two performers in a fixed camera frame for each take.
    centers = (373,906)
    canvas = Image.new("RGB", (792,1160), paper)
    draw = ImageDraw.Draw(canvas)
    bold = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 25)
    small = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 18)
    for c, label in enumerate(("교정 전", "교정 후")):
        draw.text((123+327*c,10),label,font=bold,fill=ink)
    for i,name in enumerate(names):
        row_y=54+i*276
        x=centers[i%2]
        draw.text((10,row_y+89),name,font=bold,fill=ink)
        draw.text((10,row_y+128),"매달리기",font=small,fill=ink)
        for col,frames in enumerate(films):
            view=frames[i//2].crop((x-150,22,x+150,274))
            canvas.paste(view,(124+col*327,row_y))
    canvas.save(output)


if __name__ == "__main__":
    compare(*map(Path,sys.argv[1:]))
