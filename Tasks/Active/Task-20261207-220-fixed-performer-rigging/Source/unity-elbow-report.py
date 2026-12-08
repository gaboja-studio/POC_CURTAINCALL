"""Publish a completed FixedElbowReview.Run capture offline. Requires Python 3.9+ and Pillow."""
import argparse
import csv
import math
import shutil
from itertools import product
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[4]
CACHE = ROOT / "Library/ElbowReview"
REVIEW = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review/UnityElbows"
BEFORE = REVIEW / "Unity-20261208-010436"
ACTORS = ("Penguin", "Seal", "Cat", "Monkey")
SURFACES = ("FBX-Stage0", "graft")
SIDES = ("Left", "Right")
STATES = ("Idle", "Walk", "Run", "RopeHang", "Hanging", "Carrying")
STATIONS = ("-0.30", "-0.12", "0.00", "0.12", "0.30", "0.85", "0.90", "0.94", "0.98")
PHASES = tuple(f"{k/7:.3f}" for k in range(7))
SHOTS = ("hang-elbow", "hang-wrist", "max-bend", "run", "idle")
VIEWS = ("front", "side")
KEY = ("actor", "surface", "side", "pose", "phase", "station")
MEASURES = ("narrow_mm", "broad_mm", "hull_mm2", "narrow_vs_bind", "broad_vs_bind",
            "area_vs_bind", "narrow_vs_adj", "broad_vs_adj", "area_vs_adj", "twist_deg")


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as file:
        return list(csv.DictReader(file))


def write_csv(path, records):
    with path.open("w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, fieldnames=list(records[0]))
        writer.writeheader()
        writer.writerows(records)


def number(row, field):
    try:
        value = float(row[field])
        if math.isfinite(value) and (value > 0 or field == "twist_deg"):
            return value
    except (KeyError, ValueError, TypeError):
        pass
    return math.nan


def measurements(path):
    data = {}
    for r in rows(path / "measurements.csv"):
        if r["trial"] not in ("native", "baseline"):
            continue
        key = tuple(r[k] for k in KEY)
        if key in data:
            raise ValueError(f"Duplicate measurement {key}")
        data[key] = r
    return data


def historical_value(data, key, field):
    r = data.get(key, {})
    if not r:
        return math.nan
    # Older builds could report zero caliper widths on tiny hull edges with
    # measurable area. Invalidate each affected metric independently.
    if field.endswith("_vs_adj"):
        raw = {"narrow_vs_adj": "narrow_mm", "broad_vs_adj": "broad_mm",
               "area_vs_adj": "hull_mm2"}[field]
        values = [number(data.get((*key[:-1], s), {}), raw) for s in STATIONS[:5]]
        if not all(map(math.isfinite, values)):
            return math.nan
        return min(values[1:4]) / ((values[0] + values[4]) / 2)
    return number(r, field)


def comparison(old, now):
    records = []
    for key, r in now.items():
        row = dict(zip(KEY, key))
        row["historical_frame_station"] = "matched" if key in old else "not sampled"
        for field in MEASURES:
            before = historical_value(old, key, field)
            current = number(r, field)
            for tag, v in (("before", before), ("current", current), ("delta", current-before)):
                row[f"{field}_{tag}"] = round(v, 5) if math.isfinite(v) else ""
        records.append(row)
    return records


def old_photo(actor, surface, side, view):
    path, = BEFORE.glob(f"{actor}-{surface}-{side}-Hanging-*-{view}.png")
    return path, path.stem.split("-")[-2]


def font(size):
    for face in ("C:/Windows/Fonts/segoeui.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(face, size)
        except OSError:
            continue
    return ImageFont.load_default()


def sheet(path, title, columns, grid):
    tile = 248
    caption = 43
    height = tile + caption
    sheet_image = Image.new("RGB", (len(columns)*tile, 68 + height*len(grid)), "#192128")
    draw = ImageDraw.Draw(sheet_image)
    draw.text((8, 5), title, font=font(22), fill="white")
    heading, label = font(16), font(14)
    for i, text in enumerate(columns):
        draw.text((i*tile+6, 42), text, font=heading, fill="#cde2ee")
    bad = []
    for j, line in enumerate(grid):
        for i, (photo, text) in enumerate(line):
            x, y = i*tile, 68+j*height
            with Image.open(photo) as source:
                im = source.convert("RGB")
                diff = ImageChops.difference(im, Image.new("RGB", im.size, im.getpixel((0, 0))))
                if sum(diff.convert("L").histogram()[7:]) < im.width*im.height*.001:
                    text += "\nEMPTY CAPTURE"
                    bad.append(photo.name)
                sheet_image.paste(im.resize((tile,tile), Image.Resampling.LANCZOS), (x,y))
            draw.multiline_text((x+5, y+tile+2), text, font=label, fill="white", spacing=0)
    sheet_image.save(path)
    return bad


def expected_keys():
    for a, s, side in product(ACTORS, SURFACES, SIDES):
        for st in STATIONS:
            yield a, s, side, "Bind", "0.000", st
            for pose, phase in product(STATES, PHASES):
                yield a, s, side, pose, phase, st


def publish(run, out):
    old, now = measurements(BEFORE), measurements(run)
    missing = set(expected_keys()) ^ now.keys()
    if missing:
        raise ValueError(f"Incomplete measurement grid ({len(missing)} differing keys), example {min(missing)}")
    photos = {}
    for r in rows(run / "photos.csv"):
        key = tuple(r[k] for k in ("actor", "surface", "side", "selection", "view"))
        if key in photos:
            raise ValueError(f"Duplicate image {key}")
        photos[key] = r
    required = set(product(ACTORS, SURFACES, SIDES, (*SHOTS, "historic"), VIEWS))
    if required != photos.keys():
        raise ValueError(f"Incomplete photo manifest ({len(required ^ photos.keys())} differing keys)")
    out.mkdir(parents=True, exist_ok=True)
    shutil.copy2(run / "measurements.csv", out / "measurements.csv")
    shutil.copy2(run / "photos.csv", out / "photos.csv")
    shutil.copytree(run / "photos", out / "photos", dirs_exist_ok=True)
    write_csv(out / "before-after.csv", comparison(old, now))
    issues = []
    historic_blanks = []
    worst = []
    for key, r in now.items():
        if r["section_status"] != "ok" or not all(math.isfinite(number(r, f)) for f in MEASURES):
            issues.append(f"Invalid section or reference {key}")
    for a, s, side in product(ACTORS, SURFACES, SIDES):
        for st, field, limit in (("0.00","narrow_vs_adj",.75), ("0.00","broad_vs_adj",.75),
                                 ("0.00","area_vs_adj",None),
                                 *((st,f,lim) for st in STATIONS[5:] for f,lim in
                                   (("narrow_vs_bind",.75),("broad_vs_bind",.75),("area_vs_bind",.75**2)))):
            observations = [(number(now[a,s,side,"Hanging",p,st], field), p) for p in PHASES]
            valid = [(v,p) for v,p in observations if math.isfinite(v)]
            value, phase = min(valid) if valid else (math.nan, "")
            historic = historical_value(old,(a,s,side,"Hanging",phase,st),field)
            worst.append(dict(actor=a,surface=s,side=side,pose="Hanging",station=st,metric=field,
                              phase=phase,current=value,before_at_same_phase=historic if math.isfinite(historic) else "",
                              valid_frames=len(valid),review_floor=limit))
            if limit and value < limit:
                issues.append(f"{a} {s} {side} Hanging {phase} station {st} {field} {value:.3f} < {limit:.3f}")
    write_csv(out / "worst-hanging.csv", worst)
    for a in ACTORS:
        grid, history = [], []
        for shot in SHOTS:
            line = []
            for side, s, view in product(SIDES,SURFACES,VIEWS):
                r = photos[a,s,side,shot,view]
                other = photos[a,"graft",side,shot,view]
                if (r["pose"], r["phase"], r["clip"]) != (other["pose"], other["phase"],other["clip"]):
                    raise ValueError(f"Unmatched animation {a} {side} {shot}")
                if r["status"] != "ok":
                    issues.append(f"Empty photo {r['file']}")
                field = "narrow_vs_bind" if shot=="hang-wrist" else "narrow_vs_adj"
                st = "0.98" if shot=="hang-wrist" else "0.00"
                metric = now[a,s,side,r["pose"],r["phase"],st][field]
                if shot=="max-bend" and float(r["bend_deg"]) < 45:
                    issues.append(f"Bent frame under 45 degrees {a} {s} {side}")
                line.append((out/"photos"/r["file"], f"{shot}  {r['pose']} @ {r['phase']}\n"
                             f"bend {r['bend_deg']} deg   {'wrist/bind' if shot=='hang-wrist' else 'elbow/adj'} {metric}"))
            grid.append(line)
        headers = [f"{side} | {s} | {view}" for side,s,view in product(SIDES,SURFACES,VIEWS)]
        blanks = sheet(out/f"{a}-front-side.png", f"{a}   Native Stage0 and gallery candidate", headers, grid)
        issues.extend("Empty photo "+b for b in blanks)
        for s,side in product(SURFACES,SIDES):
            line = []
            for view in VIEWS:
                photo, phase = old_photo(a,s,side,view)
                r = photos[a,s,side,"historic",view]
                if r["phase"] != phase or r["pose"] != "Hanging":
                    raise ValueError(f"Historical photo phase mismatch {a} {s} {side}")
                for img, data, label in ((photo,old,"before"), (out/"photos"/r["file"],now,"current")):
                    ratio = historical_value(data,(a,s,side,"Hanging",phase,"0.00"),"narrow_vs_adj")
                    line.append((img, f"{s} {side}  Hanging @ {phase}\n{label}   elbow/adj {ratio:.3f}"))
                if r["status"] != "ok":
                    issues.append(f"Empty current historical comparison photo {r['file']}")
            history.append(line)
        blanks = sheet(out/f"{a}-before-after.png", f"{a}   Matched historical Hanging frames",
                       ["Before | front","Current | front","Before | side","Current | side"], history)
        sheet(out/f"{a}-game-elbows.png", f"{a}   In-game arms   Left / Right",
              ["Before | front","Current | front","Before | side","Current | side"],
              [row for row, (surface, _) in zip(history, product(SURFACES, SIDES)) if surface == "graft"])
        for b in blanks:
            if "-historic-" in b:
                issues.append("Empty current photo "+b)
            else:
                historic_blanks.append(b)
    notes = ["# Unity elbow and wrist review", "", f"Capture `{run.name}`. Reference `{BEFORE.name}`.",
             "", f"{len(now)} measured sections. {len(photos)} individual camera captures.",
             "Stations are signed fractions of bind segment length from the elbow. Widths are minimum caliper and perpendicular span. Area is projected convex hull area.",
             "Elbow ratios use the minimum central section divided by the mean of the two adjacent sleeve sections. Distal forearm and wrist ratios use each section's own bind size.",
             "The Hanging screening floors are 0.75 on both widths and 0.5625 on distal area. The elbow area is reported for inspection.",
             "Each arm's candidate selects the Hanging frames with lowest elbow width and lowest wrist width, and the greatest actual elbow bend among all sampled poses. Native uses the identical clip and frame.",
             "Each before/after photo uses the original camera framing and the original photo phase. Blank historical widths or absent stations have no comparable historical value.",
             "", "## Worst sampled candidate Hanging frames", "",
             "|Actor|Arm|Elbow phase|Elbow / adjacent|Wrist phase|Wrist / bind|",
             "|---|---|---:|---:|---:|---:|"]
    for a,side in product(ACTORS,SIDES):
        per_arm = [r for r in worst if (r["actor"],r["side"],r["surface"])==(a,side,"graft")]
        elbow = next(r for r in per_arm if r["metric"]=="narrow_vs_adj")
        wrist = next(r for r in per_arm if r["station"]=="0.98" and r["metric"]=="narrow_vs_bind")
        ep = photos[a,"graft",side,"hang-elbow","front"]["phase"]
        wp = photos[a,"graft",side,"hang-wrist","front"]["phase"]
        for row, photo_phase in ((elbow,ep), (wrist,wp)):
            photographed = number(now[a,"graft",side,"Hanging",photo_phase,row["station"]],row["metric"])
            if abs(photographed-row["current"]) > .00011:
                issues.append(f"Photo misses worst sampled frame {a} {side} {row['metric']}")
        notes.append(f"|{a}|{side}|{ep}|{elbow['current']:.4f}|{wp}|{wrist['current']:.4f}|")
    notes += ["", "## Photo sheets", ""]
    for a in ACTORS:
        notes.append(f"- {a} [native and candidate]({a}-front-side.png) and [matched before/after]({a}-before-after.png)")
    notes += ["", "## Review", "", *(sorted(set(issues)) or ["All numeric and image coverage checks passed."]),
              "", "Historical images with insufficient visible content", "", *(historic_blanks or ["None"])]
    (out/"report.md").write_text("\n".join(notes)+"\n",encoding="utf-8")
    print(out/"report.md")
    return int(bool(issues))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", nargs="?", type=Path)
    parser.add_argument("--penguin-roll-trials", action="store_true",
                        help="Publish the preserved Penguin before, ForeArm-only and ForeArm+Hand trials.")
    args = parser.parse_args()
    if args.penguin_roll_trials:
        return roll_trials()
    if not args.capture:
        parser.error("Pass the Final-* capture directory.")
    run = args.capture.resolve()
    return publish(run, REVIEW/run.name)


def roll_trials():
    runs = (("Before", BEFORE), ("ForeArm", CACHE/"RollCandidate-20261208-010603"),
            ("ForeArm+Hand", CACHE/"RollCandidate-20261208-010834"))
    out = REVIEW/"Penguin-roll-trials"
    out.mkdir(parents=True, exist_ok=True)
    table, photo_grid, summary = [], [], []
    for version, folder in runs:
        data = measurements(folder)
        for surface, side, phase, station in product(SURFACES, SIDES, PHASES, ("0.00","0.85","0.98")):
            key = ("Penguin",surface,side,"Hanging",phase,station)
            r = data.get(key, {})
            table.append(dict(revision=version, **dict(zip(KEY,key)), source=folder.name,
                              **{f:r.get(f,"") for f in MEASURES}))
        line = []
        for side, view in product(SIDES,VIEWS):
            photo, = [p for p in folder.glob(f"Penguin-graft-{side}-Hanging-*-{view}.png")
                      if len(p.stem.split("-")) == 6]
            phase = photo.stem.split("-")[-2]
            width = data["Penguin","graft",side,"Hanging",phase,"0.00"]["narrow_vs_adj"]
            line.append((photo, f"{version}  Hanging @ {phase}\nelbow/adj {width}"))
        photo_grid.append(line)
        for side in SIDES:
            elbow = min((r for k,r in data.items() if k[:4]==("Penguin","graft",side,"Hanging")
                         and k[-1]=="0.00"), key=lambda r: number(r,"narrow_vs_adj"))
            key = ("Penguin","graft",side,"Hanging","0.286")
            wrist = data.get((*key,"0.98"),{})
            summary.append(f"|{version}|{side}|{elbow['phase']}|{elbow['narrow_vs_adj']}|"
                           f"{data[(*key,'0.00')]['narrow_vs_adj']}|{wrist.get('narrow_vs_bind','—')}|"
                           f"{wrist.get('broad_vs_bind','—')}|{wrist.get('area_vs_bind','—')}|")
    write_csv(out/"penguin-hanging.csv", table)
    blanks = sheet(out/"penguin-front-side.png","Penguin candidate   Hanging   Original trial camera phases",
                   [f"{side} | {view}" for side,view in product(SIDES,VIEWS)], photo_grid)
    report = ["# Penguin bind-roll trials", "", "The CSV covers seven matched Hanging phases on both arms of the native FBX and gallery candidate. The original capture predates the 0.98 wrist station.",
              "", "The elbow ratio uses adjacent sleeve width. Wrist ratios use bind dimensions. The last four columns compare the same frame across all three revisions.",
              "", "|Revision|Arm|Worst elbow phase|Worst elbow|Elbow @ .286|Wrist narrow @ .286|Wrist broad @ .286|Wrist area @ .286|",
              "|---|---|---:|---:|---:|---:|---:|---:|", *summary, "",
              "The photo sheet shows the archived camera frames chosen by each trial. Captions identify their actual phases. The CSV provides the frame-matched comparison.",
              "", "![Penguin front and side](penguin-front-side.png)", "",
              "Source runs: " + ", ".join(folder.name for _,folder in runs)]
    (out/"report.md").write_text("\n".join(report)+"\n", encoding="utf-8")
    print(out/"report.md")
    if blanks:
        raise ValueError(f"Empty Penguin trial photos: {blanks}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
