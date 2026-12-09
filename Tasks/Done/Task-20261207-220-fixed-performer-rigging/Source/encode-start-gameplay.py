"""Encode five completed takes from start-gameplay.py Penguin Seal Cat Monkey Lobby.
Run at project root. Use --ffmpeg PATH when ffmpeg is not on PATH."""
import argparse
from bisect import bisect_right
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path("Library/StartGameplay")
REVIEW = Path("Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review")
PREFIX = "Assets/Scenes/InGame/"
START = PREFIX + "Start.unity"
LOBBY = PREFIX + "Lobby.unity"
REHEARSAL = PREFIX + "WaitingRoom/WaitingRoom.unity"
NAMES = {"Penguin": "펭귄", "Seal": "물개", "Cat": "고양이", "Monkey": "원숭이"}
FPS = 24


def load_take(root, name):
    finished = sorted(root.glob(name + "-*/done.txt"))
    if not finished:
        raise ValueError("No complete take for " + name)
    folder = finished[-1].parent
    rows = list(map(json.loads, (folder / "frames.jsonl").read_text(encoding="utf-8-sig").splitlines()))
    if len(rows) != int(finished[-1].read_text()) or rows[0]["scene"] != START:
        raise ValueError(f"Incomplete take or unexpected start scene in {folder}")
    for i, row in enumerate(rows):
        if row["index"] != i or (i and row["clock"] <= rows[i-1]["clock"]):
            raise ValueError(f"Invalid frame sequence in {folder}")
    return folder, rows


def check_model(row, name, scene):
    expected = "Assets/_ThirdParty/CharacterArt/FixedPerformers/"
    if not (row["matched"] and row["instance"] == name and row["prefab"] == expected+"Candidates/"+name+".prefab"
            and row["avatar"] == expected+"Game/"+name+".fbx" and row["selection"] == 8+list(NAMES).index(name)
            and row["slot"] == 0 and row["mode"] == "Host" and row["peers"] == 1
            and row["scene"] == scene and row["sceneOfCamera"] == scene and row["camera"]):
        raise ValueError(f"Unexpected identity, host, scene or camera: {name} frame {row['index']}")


def encode(ffmpeg, root, destination, staging):
    takes = {name: load_take(root, name) for name in [*NAMES, "Lobby"]}
    timeline, chapters, cuts, stills, subjects = [], [], [], [], []

    def clip(take, label, rows):
        if not rows:
            raise ValueError("Empty clip: " + label)
        offset = len(timeline)
        chapters.append({"time": round(offset/FPS, 4), "label": label})
        clocks = [r["clock"] for r in rows]
        if any(b-a > 0.6 for a, b in zip(clocks, clocks[1:])):
            raise ValueError("Unexpected recording gap: " + label)
        count = max(1, round((clocks[-1]-clocks[0])*FPS)+1)
        for j in range(count):
            source = rows[bisect_right(clocks, clocks[0]+j/FPS)-1]
            timeline.append((takes[take][0], source))
        cuts.append({"take": takes[take][0].name, "start": round(offset/FPS, 4),
                     "firstSourceFrame": rows[0]["index"], "lastSourceFrame": timeline[-1][1]["index"],
                     "sourceClockStart": clocks[0], "camera": rows[0]["camera"], "scene": rows[0]["scene"]})
        return offset, len(timeline)

    def still(begin, end, name, caption, target=None):
        if target is None:
            index = (begin+end)//2
        else:
            index = min(range(begin,end), key=lambda i: abs(timeline[i][1]["index"]-target))
        folder, frame = timeline[index]
        filename = "start-"+name.lower()+".jpg"
        shutil.copyfile(folder/("%05d.jpg" % frame["index"]), staging/filename)
        stills.append({"file": filename, "caption": caption, "time": round(index/FPS, 4),
                       "subject": name, "scene": frame["scene"], "unityFrame":frame["unityFrame"]})

    lobby = takes["Lobby"][1]
    clip("Lobby","타이틀에서 LAN 접속 열기",[r for r in lobby if r["section"] in ("title","lan")])
    for name, korean in NAMES.items():
        rows = [r for r in lobby if r["section"] == "portrait-"+name]
        for row in rows:
            check_model(row,name,LOBBY)
        begin, end = clip("Lobby", korean+" · 로비 기본 모델" if name=="Penguin" else korean+" · 로비에서 모델 변경",rows)
        if name in ("Penguin","Seal"):
            still(begin,end,name, "펭귄이 1번 슬롯의 기본 모델로 로비 카메라를 향해 서 있다." if name=="Penguin"
                  else "로비의 모델 변경 버튼으로 선택한 물개가 출연 명단 앞쪽에 서 있다.")

    penguin = takes["Penguin"][1]
    curtain_start = next(r["clock"] for r in penguin if r["section"]=="curtain")
    clip("Penguin","출연 명단 서명과 커튼 레버 작동",
         [r for r in penguin if r["section"] in ("sign","lever") or
          (r["section"]=="curtain" and r["clock"] < curtain_start+1.5)])

    for name, korean in NAMES.items():
        rows = [r for r in takes[name][1] if r["section"]=="play"]
        for row in rows:
            check_model(row,name,REHEARSAL)
        first, last = rows[0], rows[-1]
        z_range = max(r["position"]["z"] for r in rows)-min(r["position"]["z"] for r in rows)
        apex = max(rows,key=lambda r:r["position"]["y"])
        if z_range < .5 or apex["position"]["y"]-first["position"]["y"] < .4:
            raise ValueError("Movement or jump not observed: "+name)
        begin, end = clip(name,korean+" · 연습실 외줄 리허설",rows)
        if name=="Cat":
            still(begin,end,name,"고양이가 연습실 외줄에서 Space 입력으로 점프했다. 화면 아래에 균형 게이지가 보인다.",apex["index"])
        if name=="Monkey":
            moving = [r for r in rows if r["move"]>0 and abs(r["side"])>0 and r["clock"] < first["clock"]+3.5]
            still(begin,end,name,"원숭이가 W로 외줄을 따라 전진하며 A·D 입력으로 균형을 조절한다.",moving[len(moving)//2]["index"])
        subjects.append({"subject":name,"modelIndex":first["selection"],"prefab":first["prefab"],"avatar":first["avatar"],
                         "player":first["player"],"instance":first["instance"],"slot":first["slot"],"peersIncludingHost":first["peers"],
                         "authority":first["mode"],"camera":first["camera"],"scene":first["scene"],"loadedScenes":first["loadedScenes"].split("|"),
                         "verifiedGameplayFrames":len(rows),"keysSent":list(dict.fromkeys(r["keys"] for r in rows if r["keys"])),
                         "positionAtStart":first["position"],"positionAtJumpApex":apex["position"],"positionAtEnd":last["position"],
                         "forwardTravelRangeMetres":round(z_range,3)})

    output = staging/"start-gameplay.mp4"
    cmd = [ffmpeg,"-hide_banner","-loglevel","error","-y","-f","image2pipe","-framerate",str(FPS),
           "-c:v","mjpeg","-i","pipe:0","-an","-c:v","libx264","-crf","18","-preset","medium",
           "-pix_fmt","yuv420p","-movflags","+faststart",str(output)]
    with subprocess.Popen(cmd, stdin=subprocess.PIPE) as process:
        for folder, frame in timeline:
            process.stdin.write((folder/("%05d.jpg"%frame["index"])).read_bytes())
        process.stdin.close()
        if process.wait():
            raise RuntimeError("Video encoding failed")
    subprocess.run([ffmpeg,"-v","error","-xerror","-i",str(output),"-f","null","-"],check=True)
    metadata = {
        "summary":"일반 플레이의 기본 단원은 플레이어 슬롯 순서대로 펭귄·물개·고양이·원숭이다. "
                  "이번 촬영은 다섯 회차 모두 에디터 개발자 모드에서 Start 타이틀의 LAN 접속으로 방을 열었고, 매회 참가자는 호스트 한 명뿐이었다. "
                  "호스트의 1번 슬롯은 펭귄으로 시작했다. 물개·고양이·원숭이는 개발자 모드에서만 표시되는 로비의 모델 변경 버튼으로 차례로 선택했다. "
                  "각 단원으로 출연 명단에 다가가 F로 서명하고 커튼 레버를 F로 당겼다. 대기실 연습장으로 넘어간 뒤 실제 플레이어로 외줄에 올라 전진하고 점프했다.",
        "stills":stills,"chapters":chapters,"duration":round(len(timeline)/FPS,4),
        "session":"에디터의 1인 개발 모드. 타이틀에서는 미접속, 이후에는 외부 참가자 없이 NGO LAN 호스트 1명으로 플레이했다.",
        "editing":"모두 Start에서 시작한 5회 플레이의 게임 뷰를 편집했다. 로비 선택은 한 회차, 리허설은 단원별 네 회차다. "
                  "반복 메뉴와 로딩 대기를 잘랐다. 게임 화면과 HUD를 함께 녹화했고, 구간 안에서는 실측 시각을 기준으로 24fps에 맞췄다. 배속과 오디오는 없다.",
        "actions":"타이틀과 모델 버튼은 활성 UI에 포인터 클릭 이벤트를 보냈다. 이동·상호작용·점프는 Input System 키보드를 거쳐 실행했다. "
                  "외줄에서 D는 균형 보정이며 Shift와 Ctrl 입력은 달리기·앉기 성공으로 집계하지 않았다.",
        "verification":"각 리허설 프레임에서 소유권과 스폰 상태, 카탈로그와 모델 슬롯의 프리팹 일치, 현재 프레젠테이션과 모델 인스턴스 일치, 아바타 FBX와 카메라 씬을 확인했다.",
        "scenePaths":[START,LOBBY,REHEARSAL],"subjects":subjects,"cuts":cuts,"fps":FPS,"frameCount":len(timeline)
    }
    (staging/"start-gameplay.json").write_text(json.dumps(metadata,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    destination.mkdir(parents=True,exist_ok=True)
    for path in [output, *(staging/s["file"] for s in stills), staging/"start-gameplay.json"]:
        shutil.copyfile(path,destination/path.name)
    print(f"{len(timeline)} frames, {metadata['duration']} s, {len(stills)} stills: {destination}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ffmpeg", default=shutil.which("ffmpeg"))
    parser.add_argument("--takes", type=Path, default=ROOT)
    parser.add_argument("--output", type=Path, default=REVIEW)
    args = parser.parse_args()
    if not args.ffmpeg:
        parser.error("Pass --ffmpeg or add ffmpeg to PATH.")
    with tempfile.TemporaryDirectory(dir=args.takes) as tmp:
        encode(args.ffmpeg,args.takes,args.output,Path(tmp))
