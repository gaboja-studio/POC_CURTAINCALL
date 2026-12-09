"""Pack the character review into one offline HTML file with embedded media."""
import base64
import csv
import html as markup
import io
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
REVIEW = HERE.parents[3] / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review"
ELBOW_CAPTURE = REVIEW / "UnityElbows" / "Final-20261207-161307583"
CHARACTERS = {
    "Penguin": ("펭귄", "통 넓은 바지의 푸른 줄무늬는 원화의 옆·뒤에서 더 또렷하다.", "3.30", "1.62"),
    "Seal": ("물개", "세일러 칼라가 어깨와 만나는 부분을 보정했다. 뒤통수의 푸른 무늬는 원화보다 옅다.", "1.97", "1.46"),
    "Cat": ("고양이", "보라색 재킷의 어깨가 팔을 따라 늘어나는 현상을 줄였다. 눈가의 마름모는 원화보다 옅다.", "4.24", "1.66"),
    "Monkey": ("원숭이", "무릎을 깊이 굽힐 때 바지 뒤가 눌리는 면적을 줄였다. 조끼의 라펠은 원화보다 단순하다.", "3.14", "1.57"),
}


def uri(mime, data):
    return f"data:{mime};base64," + base64.b64encode(data).decode("ascii")


def photo(image, quality=88):
    stream = io.BytesIO()
    image.convert("RGB").save(stream, "WEBP", quality=quality, method=5)
    return uri("image/webp", stream.getvalue())


def corrected_reference():
    """Compose the corrected orthographic sheets using the same panel grid as visual-hand-sheet."""
    tile, left, top = 270, 130, 100
    sheet = Image.new("RGB",(left+5*tile,top+8*(tile+5)+15),"#f7f6f1")
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf",24)
    small = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf",20)
    draw.text((16,8),"단원 4종 · 교정 손 제작 기준",font=font,fill="#222937")
    for col,view in enumerate(("손바닥","손등","엄지 측면","새끼 측면","손끝에서 손목")):
        draw.text((left+col*tile,61),view,font=small,fill="#222937")
    for actor,(key,spec) in enumerate(CHARACTERS.items()):
        with Image.open(REVIEW/f"{key}-hand-audit.png") as audit:
            if audit.size != (3108,4469):
                raise ValueError(f"{key} needs the final ten-row audit sheet")
            for side,source_row in enumerate((1,6)):
                y=top+(actor*2+side)*(tile+5)
                draw.text((14,y+20),spec[0],font=font,fill="#222937")
                draw.text((14,y+64),("왼손","오른손")[side],font=small,fill="#31576a")
                for col in range(5):
                    x0,y0=150+col*420,154+source_row*426
                    cell=audit.crop((x0,y0,x0+410,y0+410)).resize((tile-4,tile-4),Image.Resampling.LANCZOS)
                    sheet.paste(cell,(left+col*tile,y))
    sheet.save(REVIEW/"corrected-hands-reference.png")
    return photo(sheet)


def collect(name, spec):
    label, note, before, _ = spec
    metrics = json.loads((REVIEW.parent/name/"pose-qa.json").read_text(encoding="utf8"))
    after = format(metrics["actions"]["ShoulderRaise"]["p99_max_stretch"], ".2f")
    with Image.open(REVIEW / f"{name}-hand-audit.png") as audit:
        audit_photo = photo(audit,quality=92)
    with Image.open(REVIEW / f"{name}-unity-injury.png") as injury, \
         Image.open(REVIEW / f"{name}-motion.png") as pose, \
         Image.open(REVIEW / f"{name}-source-review.png") as source, \
         Image.open(REVIEW / f"{name}-unity-motion.png") as game:
        with Image.open(REVIEW / f"{name}-wrist-qa.png") as wrists:
            wrist_photo=photo(wrists,quality=91)
        with Image.open(ELBOW_CAPTURE / f"{name}-game-elbows.png") as elbows:
            elbow_photo = photo(elbows, quality=93)
        with Image.open(REVIEW / f"{name}-locomotion-hand.jpg") as hands:
            walking_hand = photo(hands, quality=93)
        return dict(name=label, note=note, before=before, after=after, audit=audit_photo,wrist=wrist_photo,elbow=elbow_photo,walkingHand=walking_hand,
                    hand=uri("video/mp4", (REVIEW / f"{name}-hand.mp4").read_bytes()),
                    portrait=photo(injury.crop((68, 22, 196, 150))),
                    injury=[photo(injury.crop((i*256, 0, (i+1)*256, 256))) for i in range(5)],
                    joints=[photo(pose.crop((0, i*320, 1280, (i+1)*320))) for i in range(5)],
                    reference=photo(source), game=photo(game),
                    original=photo(source.crop((40, 131, 472, 563))),
                    concept=photo(source.crop((40, 629, 472, 1061))))


def build():
    films = [REVIEW / f"runtime.{ext}" for ext in ("mp4", "webm")]
    film = next(p for p in films if p.is_file() and p.stat().st_size)
    poster = (REVIEW / "runtime-poster.jpg").read_bytes()
    actors = [collect(name, spec) for name, spec in CHARACTERS.items()]
    html = (HERE / "report-template.html").read_text(encoding="utf-8")
    gameplay = json.loads((REVIEW/"start-gameplay.json").read_text(encoding="utf-8-sig"))
    html = html.replace("START_SUMMARY", markup.escape(gameplay["summary"]))
    html = html.replace("START_EDITING", markup.escape(gameplay["editing"]))
    html = html.replace("START_MOVIE", uri("video/mp4", (REVIEW/"start-gameplay.mp4").read_bytes()))
    html = html.replace("CROUCH_JUMP_MOVIE", uri("video/mp4", (REVIEW/"crouch-jump.mp4").read_bytes()))
    html = html.replace("CROUCH_STRIDE_STILL", uri("image/jpeg", (REVIEW/"four-players-stride.jpg").read_bytes()))
    html = html.replace("CROUCH_JUMP_STILL", uri("image/jpeg", (REVIEW/"four-players-jump.jpg").read_bytes()))
    html = html.replace("START_CHAPTERS", "".join(
        f'<option value="{float(ch["time"])}">{markup.escape(ch["label"])}</option>' for ch in gameplay["chapters"]))
    stills = []
    for i, still in enumerate(gameplay["stills"]):
        caption = markup.escape(still["caption"])
        image = uri("image/jpeg", (REVIEW/still["file"]).read_bytes())
        stills.append(f'<figure><button class="photo" data-expand="play-{i}"><img id="play-{i}" src="{image}" alt="{caption}"></button><figcaption>{caption}</figcaption></figure>')
    html = html.replace("START_STILLS", "".join(stills))
    html = html.replace("HANGING_ELBOW_SHEET", uri("image/jpeg", (REVIEW/"hanging-elbow-comparison.jpg").read_bytes()))
    html = html.replace("POLE_ELBOW_SHEET", uri("image/jpeg", (REVIEW/"pole-elbow-comparison.jpg").read_bytes()))
    with (REVIEW/"hanging-elbow-measures.csv").open(newline="") as handle:
        sections = {(r["actor"], r["frame"], r["phase"]): float(r["thickness_mm"]) for r in csv.DictReader(handle)}
    widths = []
    for actor, frame in (("Cat", "13"), ("Penguin", "27")):
        before, after = (sections[actor, frame, phase] for phase in ("before", "after"))
        widths.append(f"{CHARACTERS[actor][0]} {before:.0f} → {after:.0f} mm")
    html = html.replace("HANGING_ELBOW_WIDTH", "같은 팔꿈치 단면의 가장 좁은 폭은 " + ", ".join(widths) + "였습니다.")
    cut = json.loads((REVIEW/"cut-moment-review.json").read_text(encoding="utf8"))
    grips = json.loads((REVIEW/"grip-style-chapters.json").read_text(encoding="utf8"))
    for panel in grips:
        prefix = "grip-" + panel["key"]
        panel["contact"] = uri("image/jpeg", (REVIEW/(prefix+"-contact.jpg")).read_bytes())
        panel["styles"] = uri("image/png", (REVIEW/(prefix+"-styles.png")).read_bytes())
    html = html.replace("GRIP_MOVIE", uri("video/mp4", (REVIEW/"grip-style.mp4").read_bytes()))
    html = html.replace("GRIP_POSTER", uri("image/jpeg", (REVIEW/"grip-style-poster.jpg").read_bytes()))
    html = html.replace("GRIP_BEFORE", uri("image/jpeg", (REVIEW/"grip-seal-before-after.jpg").read_bytes()))
    html = html.replace("RAISED_SLEEVE", uri("image/jpeg", (REVIEW/"grip-raised-sleeve.jpg").read_bytes()))
    html = html.replace("GRIP_DATA", json.dumps(grips, ensure_ascii=False))
    with (REVIEW/"grip-contact-measurements.csv").open(newline="") as f:
        contacts = list(csv.DictReader(f))
    html = html.replace("GRIP_SAMPLES", str(len(contacts)))
    html = html.replace("GRIP_PALM", f"{max(float(c['palm_min_mm']) for c in contacts):.2f}")
    digit_columns = ("thumb_mm", "index_mm", "middle_mm", "ring_mm", "pinky_mm")
    html = html.replace("GRIP_DIGIT", f"{max(float(c[key]) for c in contacts for key in digit_columns):.2f}")
    deepest = max(contacts, key=lambda c: float(c["inward_face_distance_p95_mm"]))
    apparatus = "외줄" if deepest["mount"] == "1" else "봉"
    hand = "왼손" if deepest["hand"] == "left" else "오른손"
    html = html.replace("GRIP_OVERLAP", f"{CHARACTERS[deepest['actor']][0]}의 {apparatus} {hand}({float(deepest['inward_face_distance_p95_mm']):.1f} mm)")
    cut_tests = json.loads((REVIEW/"cut-moment-tests.json").read_text(encoding="utf-8-sig"))["summary"]
    html = html.replace("MOMENT_TESTS", f"{cut_tests['passed']}/{cut_tests['total']}")
    ground = [row for row in cut["metrics"] if row["take"] != "hang"]
    steps = [10 * row["first_hip_side_step_cm"] for row in ground]
    drops = [row["hip_drop_cm"] for row in ground]
    grip_error = max(row["max_grip_drift_mm"] for row in cut["metrics"] if row["take"] == "hang")
    html = html.replace("MOMENT_STEP", f"{min(steps):.1f}~{max(steps):.1f}")
    html = html.replace("MOMENT_DROP", f"{min(drops):.1f}~{max(drops):.1f}")
    html = html.replace("MOMENT_DRIFT", f"{grip_error + .1:.1f}")
    html = html.replace("MOMENT_MOVIE",uri("video/mp4",(REVIEW/"cut-moment.mp4").read_bytes()))
    html = html.replace("MOMENT_POSTER",uri("image/jpeg",(REVIEW/"cut-moment-poster.jpg").read_bytes()))
    html = html.replace("MOMENT_STILLS",uri("image/jpeg",(REVIEW/"cut-moment-sequence.jpg").read_bytes()))
    html = html.replace("MOMENT_CHAPTERS",json.dumps(cut["chapters"],ensure_ascii=False))
    html = html.replace("SUPPORT_MOVIE", uri("video/mp4",(REVIEW/"support-motion.mp4").read_bytes()))
    html = html.replace("SUPPORT_POSTER", uri("image/jpeg",(REVIEW/"support-poster.jpg").read_bytes()))
    html = html.replace("SUPPORT_CHAPTERS",(REVIEW/"support-chapters.json").read_text(encoding="utf-8"))
    with (REVIEW/"locomotion-hand-measurements.csv").open(encoding="utf-8-sig",newline="") as file:
        hand_samples=list(csv.DictReader(file))
    curls=[float(row["mean_flex_deg"]) for row in hand_samples]
    motion=json.loads((REVIEW/"support-measurements.json").read_text(encoding="utf-8"))
    def span(values):
        low,high=f"{min(values):.1f}",f"{max(values):.1f}"
        return low if low==high else f"{low}~{high}"
    html=html.replace("REST_CURL_RANGE",span(curls)).replace("HAND_POSE_COUNT",str(len(curls)))
    html=html.replace("WALK_LIFT_RANGE",span(motion["walk_ankle_travel_cm"])).replace("RUN_LIFT_RANGE",span(motion["run_ankle_travel_cm"]))
    with (REVIEW / "unity-wrists.csv").open(encoding="utf-8-sig", newline="") as f:
        wrists = list(csv.DictReader(f))
    html = html.replace("WRIST_ANGLE", f"{max(float(w['forearm_to_palm_degrees']) for w in wrists):.1f}")
    html = html.replace("WRIST_SAMPLES", f"{len(wrists):,}")
    tests = json.loads((REVIEW / "support-tests.json").read_text(encoding="utf-8"))
    for mode, marker in (("PlayMode","PLAYMODE_RESULTS"),("EditMode","EDITMODE_RESULTS")):
        result=tests[mode]["summary"]
        html=html.replace(marker, f"{result['passed']}/{result['total']}")
    html = html.replace("FILM_SOURCE", uri("video/" + film.suffix[1:], film.read_bytes()))
    html = html.replace("POSTER_SOURCE", uri("image/jpeg", poster))
    html = html.replace("ACTOR_DATA", json.dumps(actors, ensure_ascii=False))
    html = html.replace("CORRECTED_REFERENCE",corrected_reference())
    for marker, filename in (("FILM_PROOF","arm-film-proof.jpg"),("ELBOW_FILM","elbow-film-comparison.png"),("TROUSER_SECTION","Penguin-section.png"),("SLEEVE_SECTION","Seal-section.png")):
        with Image.open(REVIEW/filename) as shot:
            html=html.replace(marker,photo(shot,quality=93))
    chapters = json.loads((REVIEW / "runtime-chapters.json").read_text(encoding="utf-8-sig"))
    html = html.replace("CHAPTER_DATA", json.dumps(chapters, ensure_ascii=False).replace("<", "\\u003c"))
    results = [json.loads((REVIEW / f"{name}-{side}-unity-fingers.json").read_text(encoding="utf8"))
               for name in CHARACTERS for side in ("Left","Right")]
    affected = sum(len({row[0] for pair in state.values() for row in pair})
                   for hand in results for state in hand["intersections"].values())
    html = html.replace("UNITY_HAND_TOTAL", str(sum(h["poses"] for h in results)))
    html = html.replace("UNITY_HAND_OVERLAPS", str(affected))
    output = REVIEW / "performer-review.html"
    output.write_text(html, encoding="utf-8")
    print(f"{output}: {output.stat().st_size:,} bytes")


if __name__ == "__main__":
    build()
