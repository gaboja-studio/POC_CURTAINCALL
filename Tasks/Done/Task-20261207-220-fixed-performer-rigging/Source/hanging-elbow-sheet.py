"""Compare the same two gameplay moments and directions, at a fixed orthographic scale."""
import csv
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont


def build(work, review, pole=False):
    phases = ("before", "after")
    tile = 448
    band = 50
    sheet = Image.new("RGB", (4 * tile, 2 * (band + tile)), "#25242f")
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 22)
    records = []
    for phase in phases:
        folder = ("pole" if phase == "before" else "pole-after") if pole else phase
        with (work / folder / "elbows.csv").open(newline="") as handle:
            records.extend(dict(row, phase=phase) for row in csv.DictReader(handle))
    assert len(records) == 12
    for row, (actor, name, frame) in enumerate((("Cat", "고양이 · 양손", 13), ("Penguin", "펭귄 · 한 손", 27))):
        y = row * (band + tile)
        for col, (view, direction) in enumerate((("front", "앞"), ("side", "옆"))):
            for i, phase in enumerate(phases):
                x = (col * 2 + i) * tile
                label = ("이전", "교정 후")[i]
                draw.text((x + 12, y + 8), f"{name}   {direction} · {label}", font=font, fill="white")
                folder = ("pole" if phase == "before" else "pole-after") if pole else phase
                path = work / folder / (actor + ("-pole" if pole else "-rope")) / f"elbow-{view}-{frame}.png"
                with Image.open(path) as image:
                    assert image.size == (tile, tile)
                    sheet.paste(image.convert("RGB"), (x, y + band))
    prefix = "pole-elbow" if pole else "hanging-elbow"
    sheet.save(review / f"{prefix}-comparison.jpg", quality=95)
    with (review / f"{prefix}-measures.csv").open("w", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=records[0])
        writer.writeheader()
        writer.writerows(records)


if __name__ == "__main__":
    build(Path(sys.argv[1]), Path(sys.argv[2]), "--pole" in sys.argv[3:])
