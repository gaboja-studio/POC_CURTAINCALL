"""Assemble private review PNGs with Pillow: visual-sheet.py <renders> <reference-pngs> <output>."""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

NAMES = {"Penguin": "펭귄", "Seal": "물개", "Cat": "고양이", "Monkey": "원숭이"}
VIEWS = [("front", "front", "정면"), ("left", "left", "좌측면"),
         ("rear", "back", "후면"), ("right", "right", "우측면")]
REF_HAND_X = {"Penguin": 0.218, "Seal": 0.196, "Cat": 0.235, "Monkey": 0.214}
MARGIN, TILE, GAP = 40, 432, 12
WIDTH = 2 * MARGIN + 4 * TILE + 3 * GAP
BG, INK, SECONDARY = "#f6f4ee", "#20252b", "#535b65"


def paste_tile(sheet, image, col, top):
    resized = image.convert("RGBA").resize((TILE, TILE), Image.Resampling.LANCZOS)
    x = MARGIN + col * (TILE + GAP)
    sheet.paste("#747474", (x, top, x + TILE, top + TILE))
    sheet.paste(resized, (x, top), resized)


def build(name, renders, refs, output):
    sheet = Image.new("RGB", (WIDTH, 1618), BG)
    draw = ImageDraw.Draw(sheet)
    regular = Path("C:/Windows/Fonts/malgun.ttf")
    bold = regular.with_name("malgunbd.ttf")
    title = ImageFont.truetype(str(bold), 37)
    heading = ImageFont.truetype(str(bold), 24)
    label = ImageFont.truetype(str(regular), 22)
    small = ImageFont.truetype(str(regular), 18)
    draw.text((MARGIN, 14), f"{NAMES[name]}   /   {name}", font=title, fill=INK)
    for y, text in [(68, "3D 원본 텍스처"), (566, "2D 원화"), (1064, "손과 소맷단")]:
        draw.text((MARGIN, y), text, font=heading, fill=INK)
    for i, (model_view, ref_view, korean_view) in enumerate(VIEWS):
        x = MARGIN + i * (TILE + GAP)
        for y in (101, 599):
            draw.text((x, y), korean_view, font=label, fill=SECONDARY)
        with Image.open(renders / f"{name}-{model_view}.png") as image:
            paste_tile(sheet, image, i, 131)
        with Image.open(refs / f"{name.lower()}-{ref_view}.png") as image:
            paste_tile(sheet, image, i, 629)

    for index, (side, korean_side) in enumerate([("right", "오른손"), ("left", "왼손")]):
        col = index * 2
        for offset, source in enumerate(["3D 원본", "2D 원화"]):
            x = MARGIN + (col + offset) * (TILE + GAP)
            draw.text((x, 1097), f"{korean_side}  ·  {source}", font=label, fill=SECONDARY)
        with Image.open(renders / f"{name}-{side}-hand.png") as image:
            paste_tile(sheet, image, col, 1127)
        with Image.open(refs / f"{name.lower()}-front.png") as image:
            x = REF_HAND_X[name] if index == 0 else 1 - REF_HAND_X[name]
            box = [round(v * image.width) for v in (x - 0.09, 0.416, x + 0.09, 0.596)]
            paste_tile(sheet, image.crop(box), col + 1, 1127)
    draw.text((MARGIN, 1576), f"{name}-source.blend    /    3D 직교 투영    /    좌우는 캐릭터 기준",
              font=small, fill=SECONDARY)
    sheet.save(output / f"{name}-source-review.png")


if __name__ == "__main__":
    renders, refs, output = [Path(arg) for arg in sys.argv[1:]]
    output.mkdir(parents=True, exist_ok=True)
    for name in NAMES:
        build(name, renders, refs, output)
