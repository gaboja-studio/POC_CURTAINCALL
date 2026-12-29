using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.Settings.EditorTools
{
    internal static class GameTuningLabels
    {
        static readonly Regex Korean = new("[가-힣]");
        static readonly Regex Words = new(@"[A-Z]+(?=[A-Z][a-z]|\b)|[A-Z]?[a-z]+|\d+");
        static readonly Dictionary<string, string> Titles = Pairs(
            "GameSettings=설정 연결;WaitingRoomSettings=대기실 규칙;TightropeSettings=외줄타기;HumanCannonSettings=인간 대포;" +
            "TrampolineSettings=트램펄린;PoleSettings=봉과 스위치 봉;ExplorationSettings=탐색 규칙;EscapeRouteSettings=탈출로;" +
            "WorldUiSettings=공간 안내 표시;PerformanceLightingSettings=공연장 조명;PerformanceEquipment=공연 기물;" +
            "ItemCatalog=기물 목록;temporary-reward=공연 보상표;temporary-audience=관객 반응;performance-ending=공연 정산 화면;" +
            "ControlSettings=조작 키;PlatformControlScheme=기기별 조작;InteractionFocusSettings=상호작용 선택;" +
            "CameraViewSettings=시점 설정;FreeThirdPerson=자유 3인칭;DefaultThirdPerson=기본 3인칭;DefaultFirstPerson=기본 1인칭;" +
            "SoundCatalog=소리 목록;WaitingRoomHud=대기실 안내;PerformanceHud=공연 안내;HudPresentationSettings=게임 화면 안내;" +
            "PlayerAppearanceCatalog=단원 외형 목록;ShopUiTexts=상점 문구;StartMenuCredits=시작 화면 제작진;CommonIconCatalog=공통 아이콘");
        static readonly Dictionary<string, string> Fields = Pairs(
            "performanceSurvivalIntervalDays=생존 점검 간격 (일);performanceMinimumAllowance=공연 기본 수당 (점);" +
            "survivalFirstGoalBonus=첫 목표에 더할 점수;survivalIncreasePerMemberPerShow=다음 구간 목표 증가;" +
            "survivalCarryPercent=초과 점수 인정 한도 (%);performancesPerDay=하루 공연 횟수;dayCount=기존 고정 일정 호환값;" +
            "firstDayTricks=첫날 공연 순서;defaultTrick=기본 공연;performanceQuotaDisposalScene=생존 실패 컷씬 씬 경로;" +
            "restDuration=쉬는 시간 (초);guideRestDuration=첫 안내 뒤 쉬는 시간 (초);nightMaintenance=밤 정비;" +
            "morningRest=아침 쉬는 시간;noonRest=공연 사이 쉬는 시간;guideRest=첫 안내 뒤 쉬는 시간;" +
            "bodyRestoreBasePrice=부위당 신체복구비;performancePlacementGraceSeconds=공연장 배치 보호 시간 (초);" +
            "keepWaitingRoomOnExit=대기실과 탐색 공간 연결 유지;minPlayers=시작에 필요한 인원;maxPlayers=최대 인원;" +
            "resultDisplaySeconds=결과 화면 표시 시간 (초);resultDelaySeconds=결과 화면이 뜨기까지 (초);" +
            "blackLeadSeconds=화면이 가려진 뒤 이동까지 (초);loadedHoldSeconds=공간이 열린 뒤 대기 시간 (초);" +
            "session=방 설정;run=런 진행;rendering=화면 설정;sceneDither=화면 점무늬;venueLook=공간별 화면 스타일;" +
            "tightrope=외줄타기;humanCannon=인간 대포;waitingRoom=대기실;escapeRoute=탈출로;worldUi=공간 안내;" +
            "enabled=사용;key=키;rebind=키 바꾸기;fps=초당 화면 수;id=이름표;blend=변화 섞기;lock=잠금;" +
            "Alpha=투명도;bedBlocked=침대를 쓸 수 없을 때;circlePrefab=원형 표시 모양;circleSegments=원형 표시의 선 개수;" +
            "closingChase=마감 뒤 추격;contributors=참여한 사람;copy=표시할 문구;cues=재생 신호;danger=위험 표시;" +
            "dashGap=점선 사이 간격;dashLength=점선 길이;entries=목록;equipmentUnlocked=공연 기물 해금 안내;" +
            "fillOpacity=채움 불투명도;hatchSpacing=빗금 간격;items=기물 목록;ivory=아이보리색;Kind=종류;" +
            "licenses=사용 허가 안내;medicalBooked=신체복구 예약 안내;MediumHitsToDie=중간 피해로 쓰러지기까지 맞는 횟수;" +
            "mission=해야 할 일;models=단원 모델;MouseSensitivity=마우스 감도;ObstructionSeparation=가림 물체와의 간격;" +
            "Occlusion=가려짐 표시;outfitColors=의상 색;outfits=의상 목록;recall=소집;rectanglePrefab=사각형 표시 모양;" +
            "rehearsalCopy=리허설 안내 문구;safetyNet=안전망;shadowOpacity=그림자 불투명도;situations=재생 상황;" +
            "SmallHitsToDie=작은 피해로 쓰러지기까지 맞는 횟수;stageBlocked=무대에 들어갈 수 없을 때;" +
            "trajectoryPrefab=던지는 방향 표시 모양;tutorials=배우기 목록;UvDistraction=자외선 조명으로 시선 끌기");
        static readonly Dictionary<string, string> Terms = Pairs(
            "active=작동;add=추가;air=공중;alarm=경보;allowance=수당;allow=허용;amount=양;angle=각도;animation=움직임;" +
            "appearance=외형;approach=접근;arm=팔;asset=에셋;attach=붙이기;audio=소리;audience=관객;auto=자동;" +
            "background=배경;balance=균형;banner=안내 띠;base=기본;bias=차이;block=막기;body=신체;bonus=추가 점수;" +
            "bounce=반동;break=휴식;brightness=밝기;broadcast=방송;buffer=여유;camera=카메라;cancel=취소;" +
            "cannon=대포;cap=상한;capture=붙잡기;carry=운반;center=가운데;chance=확률;character=단원;charge=차징;" +
            "check=점검;cheer=환호;choice=선택;close=닫기;cloth=천;code=코드;color=색;common=공통;condition=상태;" +
            "connection=연결;control=조작;cooldown=다시 쓸 때까지;cost=비용;count=개수;course=코스;crowd=관객;" +
            "current=현재;curve=변화 곡선;cut=절단;damage=피해;damping=부드러움;dawn=다음 아침;day=일차;death=사망;" +
            "decay=감소;default=기본;delay=대기;depth=깊이;direction=방향;disable=끄기;distance=거리;" +
            "drag=끌기;drop=떨어뜨리기;duration=시간;effect=효과;enable=켜기;end=끝;ending=엔딩;enemy=추격자;" +
            "energy=힘;escape=탈출;exploration=탐색;extra=추가;fade=서서히 변화;fall=낙하;feedback=반응;" +
            "first=첫;floor=바닥;focus=바라보기;force=힘;forward=앞;frame=화면;frequency=빈도;free=자유;" +
            "funds=공동 자금;gain=획득;game=게임;gate=문;gather=집결;goal=목표;grab=잡기;gravity=중력;" +
            "ground=지면;group=묶음;guide=안내;hand=손;hang=매달리기;health=체력;height=높이;hide=숨기기;hit=충돌;" +
            "hold=유지;horizontal=가로;hud=화면 안내;human=인간;icon=아이콘;impact=충격;increase=증가;input=입력;" +
            "interaction=상호작용;interval=간격;inventory=소지품;item=기물;jump=점프;key=키;landing=착지;last=마지막;" +
            "launch=발사;layout=배치;left=왼쪽;level=단계;light=조명;limit=한도;line=줄;link=연결;load=열기;" +
            "local=내 화면;lock=잠금;look=시선;loss=잃음;maintenance=정비;marker=표시;material=겉모습;max=최대;" +
            "min=최소;mode=방식;model=모델;motion=움직임;move=이동;movement=이동;music=음악;name=이름;" +
            "near=가까이;network=온라인;night=밤;none=없음;notice=알림;offset=위치 보정;open=열기;outside=바깥;" +
            "part=부위;path=경로;pause=멈춤;penalty=감점;percent=비율;performance=공연;pickup=줍기;" +
            "piggyback=목마;pitch=높낮이;place=놓기;placement=배치;player=단원;point=점수;points=점수;pole=봉;" +
            "position=위치;power=힘;price=가격;priority=우선순위;progress=진행;prompt=안내 문구;pursuit=추격;" +
            "radius=반경;range=범위;rate=비율;ready=준비;recover=회복;recovery=회복;release=놓기;rendering=화면;" +
            "repair=복구;reset=초기화;rest=쉬는 시간;restore=복구;return=복귀;reward=보상;right=오른쪽;roll=기울기;" +
            "room=방;rope=외줄;rotation=회전;round=구간;run=런;saturation=색 선명도;saw=톱날;scale=크기;scene=공간 씬;" +
            "score=점수;seconds=초;segment=구간;select=선택;service=서비스;session=방;shake=흔들림;shape=모양;shop=상점;" +
            "show=표시;side=옆;size=크기;slot=칸;smooth=부드럽게;sound=소리;spawn=등장;speed=속도;start=시작;" +
            "step=단계;stop=멈춤;strength=세기;success=성공;surface=표면;survival=생존;sync=상태 공유;target=목표;" +
            "team=팀;text=문구;texture=질감;third=3인칭;throw=던지기;time=시간;timer=남은 시간;title=제목;" +
            "toggle=켜고 끄기;tool=도구;total=합계;track=따라가기;trampoline=트램펄린;transition=전환;trick=묘기;" +
            "trigger=시작 조건;turn=돌기;tutorial=배우기;type=종류;under=아래;unlimited=제한 없음;unlock=해금;" +
            "update=갱신;use=사용;value=값;velocity=이동 속도;vertical=세로;view=시점;visible=보이기;" +
            "voice=음성;volume=음량;wait=대기;waiting=대기;wall=벽;warning=경고;weight=무게;width=너비;world=공간;" +
            "yaw=좌우 회전;zone=구역;x=X축;y=Y축;z=Z축;on=켜기;off=끄기;yes=예;no=아니요;single=통째로 교체;additive=추가로 열기;" +
            "animationclip=움직임;cartoon=만화풍;unlit=조명 없이;unity=유니티;alpha=투명도;occlusion=가려짐;" +
            "clamp=범위 안에 맞춤;parent=부모 오브젝트;sprite=이미지");

        public static string AssetTitle(string name) => Titles.TryGetValue(name, out string title) ? title : Translate(name);

        public static GUIContent For(SerializedProperty property)
        {
            string tip = property.tooltip;
            var field = Field(property);
            string label = field?.GetCustomAttribute<InspectorNameAttribute>()?.displayName;
            if (Fields.TryGetValue(property.name, out string explicitName)) label = explicitName;
            if (string.IsNullOrWhiteSpace(label) || !Korean.IsMatch(label))
            {
                label = TranslateKnown(property.displayName);
                if (label == null && !string.IsNullOrWhiteSpace(tip) && Korean.IsMatch(tip))
                {
                    string first = Regex.Split(tip, @"[.。\n]|\s+[-–·]\s+")[0].Trim();
                    label = first.Length > 30 ? first[..29] + "…" : first;
                }
                label ??= Translate(property.displayName);
            }
            return new GUIContent(label, !string.IsNullOrEmpty(tip) && Korean.IsMatch(tip) ? tip : $"{label}에 적용할 값입니다.");
        }

        public static string Translate(string name)
        {
            if (Korean.IsMatch(name)) return name;
            return TranslateKnown(name) ?? "세부 설정";
        }

        static string TranslateKnown(string name)
        {
            if (Korean.IsMatch(name)) return name;
            var words = Words.Matches(name);
            if (words.Count == 0) return null;
            var translated = new List<string>(words.Count);
            foreach (Match word in words)
            {
                if (Terms.TryGetValue(word.Value, out var term)) translated.Add(term);
                else if (char.IsDigit(word.Value[0])) translated.Add(word.Value);
            }
            return translated.Count > 0 ? string.Join(" ", translated.Distinct()) : null;
        }

        public static FieldInfo Field(SerializedProperty property)
        {
            FieldInfo field = null;
            Type type = property.serializedObject.targetObject.GetType();
            foreach (string part in property.propertyPath.Replace(".Array.data[", "[").Split('.'))
            {
                int bracket = part.IndexOf('[');
                string identifier = bracket < 0 ? part : part[..bracket];
                field = null;
                for (Type owner = type; owner != null && field == null; owner = owner.BaseType)
                    field = owner.GetField(identifier, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null) return null;
                type = field.FieldType;
                if (bracket >= 0)
                    type = type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : type;
            }
            return field;
        }

        static Dictionary<string, string> Pairs(string entries) => entries.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);
    }
}
