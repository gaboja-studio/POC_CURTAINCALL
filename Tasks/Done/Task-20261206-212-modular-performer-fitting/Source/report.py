"""Package the current Play Mode captures into a single offline review."""
import base64
import csv
import io
from pathlib import Path
from PIL import Image

task = Path(__file__).resolve().parents[1]
evidence = task / "Evidence"
bodies = ["노랑", "초록", "파랑", "분홍"]
masks = ["토끼", "곰", "원숭이", "강아지"]
def rows(name):
    with (evidence / (name + ".csv")).open(encoding="utf-8-sig") as f:
        return list(csv.DictReader(f))

grafts, fits, motion = rows("grafts"), rows("masks"), rows("motion")
assert len({(r["host"], r["donor"], r["limb"], r["depth"]) for r in grafts}) == 96
assert all(r["host"] != r["donor"] and r["bothSides"] == "True" and int(r["samples"]) == 15 for r in grafts)
gap = max(float(r["maxGapMM"]) for r in grafts)
assert gap < 1.0
assert len({(r["host"], r["mask"]) for r in fits}) == 16
assert all(r["hiddenHumanHead"] == r["headWeighted"] == "True" and int(r["frontTailPixels"]) == 0 and int(r["poses"]) == 5 for r in fits)
assert all(int(r["rearTailPixels"]) > 0 for r in fits if r["host"] == "3")
assert len(motion) == len({r["frame"] for r in motion}) == 12
assert all(min(int(r["legVisiblePixels"]), int(r["armVisiblePixels"])) > 0 for r in motion)
for i in range(4):
    assert len({r["handZ"] for r in motion if r["host"] == str(i)}) == 3

def photo(name, label, width=400):
    with Image.open(evidence / (name + ".png")) as im:
        im.thumbnail((width, width * 2))
        buf = io.BytesIO()
        im.convert("RGB").save(buf, format="WEBP", quality=88, method=4)
    data = base64.b64encode(buf.getvalue()).decode()
    return f'<button class="photo" aria-label="{label} 확대"><img alt="{label}" width="400" height="480" src="data:image/webp;base64,{data}"></button>'

strips = []
for h, body in enumerate(bodies):
    donor = bodies[(h+1) % 4]
    slides = "".join(f'<figure>{photo(f"graft-{h}-{j}", f"{body} 단원 달리기 {phase}%")}<figcaption>주기 {phase}%</figcaption></figure>' for j, phase in enumerate([12,40,68]))
    hide = "" if h == 3 else " hidden"
    strips.append(f'<div class="strip" data-host="{h}"{hide}><p><b>{body} 단원</b> · {donor} 단원의 왼팔꿈치 아래와 오른다리 전체를 이식</p><div class="frames">{slides}</div></div>')
mask_grid = '<span></span>' + "".join(f'<b>{m}</b>' for m in masks)
for h, body in enumerate(bodies):
    mask_grid += f'<b class="row">{body}</b>' + "".join(photo(f'mask-{h}-{m}', f'{body} 단원 · {mask}', 300) for m,mask in enumerate(masks))
buttons = "".join(f'<button class="toggle" type="button" aria-pressed="{str(h==3).lower()}" data-body="{h}">{b}</button>' for h,b in enumerate(bodies))
gap_text = "0.01 mm 미만" if gap < .01 else f"{gap:.2f} mm"
document = """<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>단원 프리팹 피팅 검증 · Curtain Call</title><style>
*{box-sizing:border-box}body{margin:0;background:#f4f1eb;color:#242724;font:15px/1.5 'Malgun Gothic',system-ui,sans-serif;word-break:keep-all}main{max-width:1050px;margin:auto;padding:28px clamp(16px,4vw,48px) 36px}
header{border-top:5px solid #894531;padding-top:14px}small{font-size:12px;color:#5c625d;letter-spacing:.04em}h1{font-size:clamp(30px,5vw,54px);line-height:1.14;margin:9px 0}h2{font-size:23px;margin:0 0 4px}p{margin:4px 0 12px}.metrics{border-block:1px solid #bdb9b1;display:grid;grid-template-columns:repeat(3,1fr);padding:14px 0;margin:21px 0;gap:8px}.metrics span{display:block;color:#595e58;font-size:13px}.metrics strong{font-size:clamp(18px,3.5vw,29px)}section{margin-top:25px}.panel,.maskpanel{display:grid;grid-template-columns:minmax(0,2.3fr) minmax(155px,1fr);gap:16px;align-items:start}.frames{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px}figure{margin:0}.photo{background:#2d3339;border:0;margin:0;display:block;padding:0;width:100%;cursor:zoom-in}.photo img{display:block;width:100%;height:auto}figcaption,.note{color:#535850;font-size:13px;margin-top:4px}.tabs{display:flex;gap:5px;margin:10px 0}.toggle{background:transparent;border:1px solid #b7b6ae;border-radius:18px;padding:4px 13px;color:#363930;cursor:pointer}.toggle[aria-pressed=true]{background:#363930;color:white}.side .photo{max-width:180px}.side{border-left:1px solid #c9c6bd;padding-left:16px}.side strong{display:block;margin-top:5px}.maskgrid{display:grid;grid-template-columns:32px repeat(4,minmax(0,1fr));gap:3px;text-align:center;align-items:center}.maskgrid b{font-size:13px}.maskgrid img{aspect-ratio:1.18;width:100%;object-fit:cover;object-position:center 37%}.maskgrid .row{text-align:left}.maskpanel{margin-top:12px}footer{margin-top:24px;padding-top:12px;border-top:1px solid #bdb9b1;font-size:13px;color:#50564e}dialog{padding:10px;background:#f4f1eb;border:0;max-width:min(600px,95vw);border-radius:4px}dialog::backdrop{background:#111c}dialog img{display:block;width:auto;max-width:86vw;max-height:76vh}dialog button{float:right;padding:4px 12px;cursor:pointer}button:focus-visible{outline:3px solid #e88b34;outline-offset:2px}[hidden]{display:none!important}@media(max-width:630px){.panel,.maskpanel{grid-template-columns:1fr}.side{border:0;padding:0;display:grid;grid-template-columns:85px 1fr;gap:12px}.side .photo{width:85px}.metrics span{font-size:11px}main{padding-top:15px}.maskgrid{grid-template-columns:30px repeat(4,minmax(0,1fr))}}
</style><main><header><small>CURTAIN CALL &nbsp; / &nbsp; UNITY PLAY MODE &nbsp; / &nbsp; 2026.12.06</small><h1>단원 프리팹 피팅 검증</h1><p>게임의 Player 프리팹과 로비 기본 슬롯에 네 단원을 연결했다.</p></header>
<div class="metrics"><div><span>다른 단원의 사지 이식</span><strong>96 / 96</strong></div><div><span>움직일 때 최대 경계 오차</span><strong>__GAP__</strong></div><div><span>내부 머리카락 숨김</span><strong>16 / 16</strong></div></div>
<section><h2>이식한 팔과 다리</h2><p>걷기·달리기·웅크려 걷기의 다섯 자세씩, 총 1,440회에서 봉합부 양쪽의 대응 정점 사이 거리를 측정했다.</p><div class="tabs" aria-label="이식받은 단원">__BUTTONS__</div><div class="panel"><div>__STRIPS__</div><aside class="side">__CLOSE__<div><strong>분홍 단원의 왼팔꿈치</strong><p class="note">옷감이 만나는 선은 가까이서 보인다. 달리기 중에도 경계 정점은 붙어 있었다.</p></div></aside></div></section>
<section><h2>네 단원 × 네 가지 탈</h2><p>각 조합에서 목을 다섯 방향으로 움직였다. 탈을 쓰면 얼굴과 내부 머리카락이 함께 숨겨지고, 분홍 단원은 묶은 머리 끝만 남는다.</p><div class="maskpanel"><div class="maskgrid">__GRID__</div><aside class="side">__TAIL__<div><strong>분홍 단원 · 강아지탈 뒷면</strong><p class="note">네 탈 모두 뒤에서 머리 끝이 보였다. 정면 상부에서 이 머리카락이 차지한 픽셀은 모두 0개였다.</p></div></aside></div></section>
<footer>Unity 에디터 단일 인스턴스에서 실제 프리팹과 게임 애니메이터로 검사했다. 네트워크 플레이어 간 이식 상태 동기화는 이번 검증 범위 밖이다.</footer>
<dialog><button type="button">닫기</button><p></p><img alt=""></dialog></main>
<script>const d=document.querySelector('dialog');document.querySelectorAll('.toggle').forEach(b=>b.onclick=()=>{document.querySelectorAll('.strip').forEach(s=>s.hidden=s.dataset.host!==b.dataset.body);document.querySelectorAll('.toggle').forEach(t=>t.setAttribute('aria-pressed',t===b))});document.querySelectorAll('.photo').forEach(b=>b.onclick=()=>{const im=b.firstElementChild;d.querySelector('img').src=im.src;d.querySelector('img').alt=im.alt;d.querySelector('p').textContent=im.alt;d.showModal()});d.querySelector('button').onclick=()=>d.close();d.onclick=e=>{if(e.target===d)d.close()};</script></html>"""
for key, value in {"GAP":gap_text,"BUTTONS":buttons,"STRIPS":"".join(strips),"CLOSE":photo("graft-close","분홍 단원의 왼팔꿈치 접합부"),"GRID":mask_grid,"TAIL":photo("tail-3","분홍 단원 강아지탈 뒤의 머리 끝")}.items():
    document = document.replace("__"+key+"__",value)
(task / "performer-fitting.html").write_text(document, encoding="utf-8")

