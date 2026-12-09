"""Compose Korean hand audit sheets. Python visual-hand-sheet.py <before root> <review dir> [after root]."""
import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

NAMES = {"Penguin": "펭귄", "Seal": "물개", "Cat": "고양이", "Monkey": "원숭이"}
VIEWS = [("palm", "손바닥"), ("back", "손등"), ("thumb", "엄지 측면"),
         ("little", "새끼 측면"), ("tips", "손끝 → 손목")]
PANELS = VIEWS + [("palm", "손바닥 · 메시 에지"), ("back", "손등 · 메시 에지")]
TILE, GAP, LEFT, TOP, ROW = 410, 10, 150, 154, 426
FONT = Path("C:/Windows/Fonts")


def write_sheet(name, before_root, review, after_root):
    sources = [("이전", before_root / name)]
    if after_root:
        sources.append(("재제작", after_root / name))
    rows = [(side, hand, state, pose, phase, folder)
            for side, hand in [("Left", "왼손"), ("Right", "오른손")]
            for state, pose in [("open", "폄"), ("closed", "쥠"), ("power", "강한 쥠")] for phase, folder in sources
            if state != "power" or (folder / f"{side}-power-palm.png").is_file()]
    canvas = Image.new("RGB", (LEFT + (TILE + GAP) * len(PANELS) + 18, TOP + ROW * len(rows) + 55), "#f7f6f1")
    draw = ImageDraw.Draw(canvas)
    regular = ImageFont.truetype(str(FONT / "malgun.ttf"), 24)
    large = ImageFont.truetype(str(FONT / "malgunbd.ttf"), 38)
    bold = ImageFont.truetype(str(FONT / "malgunbd.ttf"), 27)
    ink, accent = "#202830", "#215b6d"
    reports = [json.loads((folder / "geometry.json").read_text(encoding="utf-8")) for _, folder in sources]
    if len(reports) == 2 and reports[0]["sha256"] == reports[1]["sha256"]:
        raise ValueError(f"{name}: after input is identical to before")
    draw.text((24, 12), NAMES[name] + "  /  양손 형태 검사", font=large, fill=ink)
    details = "     ·     ".join(f'{phase} 리그 {r["sha256"][:10]}  |  폄 {r["frames"]["open"]}프레임, 쥠 {r["frames"]["closed"]}프레임'
                              for (phase, _), r in zip(sources, reports))
    if any(row[2] == "power" for row in rows):
        details += "     ·     강한 쥠 21/21단계  |  손가락 75°·90°·55°, 엄지 60°·72°·44°"
    draw.text((26, 68), details, font=regular, fill=accent)
    for col, (_, title) in enumerate(PANELS):
        draw.text((LEFT + (TILE + GAP) * col, 110), title, font=bold, fill=ink)
    for row, (side, hand, state, pose, phase, folder) in enumerate(rows):
        top = TOP + row * ROW
        draw.text((23, top + 22), hand, font=bold, fill=ink)
        draw.text((23, top + 65), pose, font=large, fill=ink)
        draw.text((23, top + 126), phase, font=regular, fill=accent)
        for col, (view, _) in enumerate(PANELS):
            file = folder / f"{side}-{state}-{view}.png"
            with Image.open(file) as img:
                rgba = img.convert("RGBA")
                x = LEFT + col * (TILE + GAP)
                bbox = rgba.getchannel("A").getbbox()
                if bbox is None or max(bbox[2]-bbox[0], bbox[3]-bbox[1]) < img.width * 0.70:
                    raise ValueError(f"Empty or undersized hand: {folder} {side}/{state}/{view}")
                if min(bbox[0],bbox[1],img.width-bbox[2],img.height-bbox[3]) < 3:
                    raise ValueError(f"Hand clips frame: {folder} {side}/{state}/{view}")
                tile = Image.new("RGB", img.size, "#65717b")
                tile.paste(rgba, mask=rgba.getchannel("A"))
                if col >= len(VIEWS):
                    edges = json.loads(file.with_suffix(".edges.json").read_text(encoding="utf-8"))
                    overlay = ImageDraw.Draw(tile, "RGBA")
                    for a, b in edges:
                        overlay.line((a[0]*img.width, a[1]*img.height, b[0]*img.width, b[1]*img.height),
                                     fill=(32, 42, 51, 145), width=1)
                canvas.paste(tile.resize((TILE, TILE), Image.Resampling.LANCZOS), (x, top))
    draw.text((24, canvas.height - 49), "캐릭터 기준 좌우  ·  실제 리그 변형  ·  형태 판독용 단색 조명  ·  각 칸은 손목부터 손끝까지 개별 확대", font=regular, fill=ink)
    suffix = "hand-audit" if after_root else "hand-audit-before"
    target = review / f"{name}-{suffix}.png"
    temporary = target.with_suffix(".tmp.png")
    canvas.save(temporary)
    temporary.replace(target)


if __name__ == "__main__":
    before, review, *after = map(Path, sys.argv[1:])
    review.mkdir(parents=True, exist_ok=True)
    for name in NAMES:
        write_sheet(name, before, review, after[0] if after else None)
