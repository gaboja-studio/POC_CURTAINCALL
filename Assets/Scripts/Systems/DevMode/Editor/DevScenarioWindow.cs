using UnityEditor;
using UnityEngine;

namespace CurtainCall.Dev.EditorTools
{
    public sealed class DevScenarioWindow : EditorWindow
    {
        [MenuItem("Curtain Call/플레이 검증/연속 시나리오 편집기")]
        static void Open() => GetWindow<DevScenarioWindow>("연속 시나리오");

        [SerializeField] DevScenario scenario;
        SerializedObject serialized;
        Vector2 scroll;
        static readonly string[] Moments = { "첫 공연", "아침 쉬는 시간", "둘째 공연", "공연 사이 쉬는 시간", "밤 정비", "탈출로" };
        static readonly string[] Actions = { "대기", "조작 입력으로 이동", "체크포인트 이동", "공연 결과 확정", "추격 시작", "단원 포획", "팀 공연 포인트 지급", "마지막 전투 완료 및 문 열기", "탈출 입구에 전원 집결", "탈출 결과 직접 확정", "대기실 탈출 통로 열기", "갈대밭 도착 구역으로 이동" };
        static readonly string[] Outcomes = { "변경 없음", "완주", "부상 후 완주", "부상", "탈락" };
        static readonly string[] Actors = { "단원 1", "단원 2", "단원 3", "단원 4" };
        static readonly string[] PursuitStages = { "1단계", "2단계", "3단계", "4단계" };

        void OnEnable() => EditorApplication.update += RepaintWhilePlaying;
        void OnDisable() => EditorApplication.update -= RepaintWhilePlaying;
        void RepaintWhilePlaying() { if (EditorApplication.isPlaying && DevScenarioRunner.Instance != null) Repaint(); }

        void OnGUI()
        {
            EditorGUILayout.LabelField("생존 사이클 · 연속 플레이", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("날짜와 시점을 정하고 행동을 위에서 아래로 추가하세요. 비어 있는 공연은 기본 완주, 쉬는 시간은 다음 공연, 밤은 생존 목표 통과로 진행합니다. 이동 행동은 실제 로컬 캐릭터의 조작 규칙을 사용합니다.", MessageType.Info);
            EditorGUILayout.HelpBox("2인 관전은 Unity 상단 Play 버튼 왼쪽에서 SurvivalAutoplayTwoEditors를 선택한 뒤 Play로 시작하세요. 이 창의 연속 실행은 빠른 판정 확인입니다.", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (DevScenario)EditorGUILayout.ObjectField("시나리오", scenario, typeof(DevScenario), false);
                if (next != scenario) Bind(next);
                if (GUILayout.Button("새 에셋", GUILayout.Width(80))) Create();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("1→3일차 예시 만들기")) CreateExample(false);
                if (GUILayout.Button("탈출 엔딩 예시 만들기")) CreateExample(true);
                if (GUILayout.Button("2인 관전 예시 열기")) Bind(AssetDatabase.LoadAssetAtPath<DevScenario>(DevMultiplayerAutoplay.ScenarioPath));
            }
            if (scenario == null) return;
            serialized ??= new SerializedObject(scenario);
            serialized.Update();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.PropertyField(serialized.FindProperty("startDay"), new GUIContent("시작 일차"));
            Popup(serialized.FindProperty("startMoment"), "시작 시점", Moments);
            EditorGUILayout.PropertyField(serialized.FindProperty("untilEnding"), new GUIContent("엔딩까지 실행"));
            if (!scenario.untilEnding)
            {
                EditorGUILayout.PropertyField(serialized.FindProperty("endDay"), new GUIContent("종료 일차"));
                Popup(serialized.FindProperty("endMoment"), "종료 시점", Moments);
            }
            EditorGUILayout.PropertyField(serialized.FindProperty("autoFillSurvivalGoal"), new GUIContent("기본 생존 목표 채우기"));
            if (serialized.FindProperty("autoFillSurvivalGoal").boolValue)
                EditorGUILayout.PropertyField(serialized.FindProperty("autoFillThroughDay"), new GUIContent("생존 목표를 채울 마지막 일차"));
            EditorGUILayout.PropertyField(serialized.FindProperty("scenePauseSeconds"), new GUIContent("시간대별 관찰 시간 (초)"));
            DrawSteps(serialized.FindProperty("steps"));
            EditorGUILayout.EndScrollView();
            serialized.ApplyModifiedProperties();
            if (GUILayout.Button("에셋 저장")) { EditorUtility.SetDirty(scenario); AssetDatabase.SaveAssets(); }
            if (!scenario.Validate(out var reason)) EditorGUILayout.HelpBox(reason, MessageType.Error);
            if (EditorApplication.isPlaying)
            {
                var runner = DevScenarioRunner.EnsureExists();
                if (runner != null)
                {
                    runner.Selected = scenario;
                    EditorGUILayout.LabelField(runner.Status, EditorStyles.wordWrappedLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(runner.IsRunning || DevStartLauncher.Instance != null && DevStartLauncher.Instance.IsBusy))
                        {
                            if (GUILayout.Button("시작 지점만 열기")) DevStartLauncher.EnsureExists()?.TryLaunch(DevScenarioRunner.StartPoint(scenario));
                            using (new EditorGUI.DisabledScope(!scenario.Validate(out _)))
                                if (GUILayout.Button("연속 실행")) runner.StartScenario(scenario);
                        }
                        using (new EditorGUI.DisabledScope(!runner.IsRunning))
                        {
                            if (GUILayout.Button(runner.IsPaused ? "계속" : "일시 정지")) runner.SetPaused(!runner.IsPaused);
                            if (GUILayout.Button("중지")) runner.StopScenario();
                        }
                    }
                }
            }
            else EditorGUILayout.HelpBox("Dev Mode를 켜고 Play를 누르면 이 창에서 시나리오를 실행할 수 있습니다.", MessageType.None);
        }

        static void DrawSteps(SerializedProperty list)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField($"순서별 행동 · {list.arraySize}개", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("같은 날짜·시점의 행동은 위에서 아래로 실행합니다. `공연 결과`의 단원 번호는 실제 접속한 캐릭터 자리입니다.", MessageType.None);
            for (int i = 0; i < list.arraySize; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"행동 {i + 1}", EditorStyles.boldLabel);
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("↑", GUILayout.Width(30))) { list.MoveArrayElement(i, i - 1); break; }
                        using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                            if (GUILayout.Button("↓", GUILayout.Width(30))) { list.MoveArrayElement(i, i + 1); break; }
                        if (GUILayout.Button("삭제", GUILayout.Width(50))) { list.DeleteArrayElementAtIndex(i); break; }
                    }
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("day"), new GUIContent("일차"));
                    Popup(item.FindPropertyRelative("moment"), "시간대", Moments);
                    var action = item.FindPropertyRelative("action");
                    Popup(action, "동작", Actions);
                    switch ((DevScenarioAction)action.enumValueIndex)
                    {
                        case DevScenarioAction.Wait:
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("waitSeconds"), new GUIContent("대기 시간 (초)"));
                            break;
                        case DevScenarioAction.Drive:
                            DrawSlot(item.FindPropertyRelative("actorSlot"), "이동할 단원");
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("driveSeconds"), new GUIContent("이동 시간 (초)"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("forward"), new GUIContent("앞뒤 입력"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("side"), new GUIContent("좌우 입력"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("sprint"), new GUIContent("달리기"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("jumpAtStart"), new GUIContent("시작에 점프"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("interactAtStart"), new GUIContent("시작에 상호작용"));
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("useDeviceAtStart"), new GUIContent("시작에 장치 사용"));
                            break;
                        case DevScenarioAction.TeleportCheckpoint:
                            DrawSlot(item.FindPropertyRelative("actorSlot"), "이동할 단원");
                            var checkpoint = item.FindPropertyRelative("checkpointOrder");
                            checkpoint.intValue = Mathf.Max(1, EditorGUILayout.IntField("F9 체크포인트 번호", checkpoint.intValue + 1)) - 1;
                            break;
                        case DevScenarioAction.SetPerformanceOutcomes:
                            DrawActors(item.FindPropertyRelative("actors"));
                            break;
                        case DevScenarioAction.StartPursuit:
                            var stage = item.FindPropertyRelative("pursuitStage");
                            stage.intValue = EditorGUILayout.Popup("추격 단계", stage.intValue, PursuitStages);
                            break;
                        case DevScenarioAction.CapturePlayer:
                            DrawSlot(item.FindPropertyRelative("actorSlot"), "잡힐 단원");
                            break;
                        case DevScenarioAction.GrantPerformancePoints:
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("points"), new GUIContent("지급할 팀 공연 포인트"));
                            break;
                        case DevScenarioAction.FinishEscape:
                            EditorGUILayout.PropertyField(item.FindPropertyRelative("escapeSuccess"), new GUIContent("한 명 이상 탈출 성공"));
                            break;
                    }
                }
            }
            if (GUILayout.Button("행동 추가"))
            {
                int next = list.arraySize++;
                var item = list.GetArrayElementAtIndex(next);
                item.FindPropertyRelative("day").intValue = list.serializedObject.FindProperty("startDay").intValue;
                item.FindPropertyRelative("moment").enumValueIndex = 0;
                item.FindPropertyRelative("action").enumValueIndex = 0;
                item.FindPropertyRelative("actorSlot").intValue = 0;
            }
        }

        static void DrawActors(SerializedProperty list)
        {
            EditorGUILayout.LabelField("단원별 공연 결과", EditorStyles.boldLabel);
            for (int i = 0; i < list.arraySize; i++)
            {
                var actor = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var slot = actor.FindPropertyRelative("slot");
                    slot.intValue = EditorGUILayout.Popup(slot.intValue, Actors, GUILayout.Width(85));
                    var outcome = actor.FindPropertyRelative("outcome");
                    outcome.enumValueIndex = EditorGUILayout.Popup(outcome.enumValueIndex, Outcomes, GUILayout.MinWidth(110));
                    if ((DevActorOutcome)outcome.enumValueIndex is DevActorOutcome.Injured or DevActorOutcome.InjuredFinished)
                    {
                        var injuries = actor.FindPropertyRelative("injuryCount");
                        injuries.intValue = 1 + EditorGUILayout.Popup(Mathf.Clamp(injuries.intValue - 1, 0, 2), InjuryCounts, GUILayout.Width(85));
                    }
                    if (GUILayout.Button("×", GUILayout.Width(25))) { list.DeleteArrayElementAtIndex(i); break; }
                }
            }
            if (list.arraySize < 4 && GUILayout.Button("단원 추가"))
            {
                int next = list.arraySize++;
                var actor = list.GetArrayElementAtIndex(next);
                actor.FindPropertyRelative("slot").intValue = next;
                actor.FindPropertyRelative("outcome").enumValueIndex = (int)DevActorOutcome.Finished;
                actor.FindPropertyRelative("injuryCount").intValue = 1;
            }
        }

        static void Popup(SerializedProperty property, string label, string[] choices)
            => property.enumValueIndex = EditorGUILayout.Popup(label, property.enumValueIndex, choices);

        static readonly string[] InjuryCounts = { "부상 1곳", "부상 2곳", "부상 3곳" };

        static void DrawSlot(SerializedProperty property, string label)
            => property.intValue = EditorGUILayout.Popup(label, property.intValue, Actors);

        void Bind(DevScenario value)
        {
            scenario = value;
            serialized = value != null ? new SerializedObject(value) : null;
        }

        void Create()
        {
            string path = EditorUtility.SaveFilePanelInProject("연속 시나리오 저장", "DevScenario", "asset", "테스트 시나리오 에셋의 위치를 선택하세요.");
            if (string.IsNullOrEmpty(path)) return;
            var asset = CreateInstance<DevScenario>();
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            Bind(asset);
            Selection.activeObject = asset;
        }

        void CreateExample(bool escape)
        {
            string path = EditorUtility.SaveFilePanelInProject("연속 시나리오 예시 저장",
                escape ? "DevScenarioEscape" : "DevScenarioSurvival", "asset", "예시를 새 에셋으로 저장합니다.");
            if (string.IsNullOrEmpty(path)) return;
            var asset = CreateInstance<DevScenario>();
            if (escape)
            {
                asset.untilEnding = true;
                asset.steps.Add(new DevScenarioStep { day = 2, moment = DevScenarioMoment.Between,
                    action = DevScenarioAction.OpenEscapePassage });
                asset.steps.Add(new DevScenarioStep { day = 2, moment = DevScenarioMoment.Between,
                    action = DevScenarioAction.EnterEscape });
                asset.steps.Add(new DevScenarioStep { day = 2, moment = DevScenarioMoment.Escape,
                    action = DevScenarioAction.OpenEscapeExit });
                asset.steps.Add(new DevScenarioStep { day = 2, moment = DevScenarioMoment.Escape,
                    action = DevScenarioAction.MoveCrewToEscapeFinish });
            }
            else
            {
                asset.steps.Add(new DevScenarioStep { day = 1, moment = DevScenarioMoment.FirstPerformance,
                    action = DevScenarioAction.Drive, driveSeconds = 1.5f, forward = 1f });
                asset.steps.Add(new DevScenarioStep { day = 1, moment = DevScenarioMoment.FirstPerformance,
                    action = DevScenarioAction.SetPerformanceOutcomes,
                    actors = new System.Collections.Generic.List<DevScenarioActor>
                    { new() { slot = 0, outcome = DevActorOutcome.InjuredFinished, injuryCount = 1 } } });
            }
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            Bind(asset);
            Selection.activeObject = asset;
        }
    }
}
