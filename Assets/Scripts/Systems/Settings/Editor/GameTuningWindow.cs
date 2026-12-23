using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.Settings;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.Settings.EditorTools
{
    internal sealed class GameTuningWindow : EditorWindow
    {
        static readonly string[] Tabs = { "런·생존", "공연", "대기실", "탐색·탈출", "단원·조작", "화면·소리", "기타" };
        static readonly string[] TabDescriptions =
        {
            "방과 런의 진행, 공연 일정, 쉬는 시간, 생존 점검을 설정합니다.",
            "외줄, 인간 대포, 봉, 트램펄린, 공연 보상과 무대 연출을 설정합니다.",
            "대기실의 상점, 신체복구, 밤 정비와 안내를 설정합니다.",
            "탐색 중 발견하는 기물과 길, 추격, 탈출로와 실패 연출을 설정합니다.",
            "단원의 이동, 조작, 목마, 균형과 신체 손상을 설정합니다.",
            "카메라, 화면, 게임 안내 표시와 소리를 설정합니다.",
            "연결할 설정 에셋과 선택한 씬·프리팹 오브젝트의 값을 편집합니다."
        };
        static readonly (string Key, int Tab, string Title)[] CommonGroups =
        {
            ("run", 0, "런·생존 규칙"), ("session", 0, "방과 인원"), ("sync", 0, "온라인 상태 공유"),
            ("spaceTransition", 3, "이동할 공간과 폐기 컷씬"), ("itemCarry", 4, "기물 소지"),
            ("carryDevices", 4, "기물 운반"), ("character", 4, "단원 이동"), ("input", 4, "입력 반응"),
            ("interaction", 4, "상호작용"), ("airControl", 4, "공중 조작"), ("balance", 4, "균형"),
            ("bodyDamage", 4, "부상과 절단"), ("frameRate", 5, "화면 갱신"),
            ("rendering", 5, "화면과 조명"), ("hudLayout", 5, "화면 안내 위치"),
            ("landingMarker", 5, "착지 위치 표시"), ("navigation", 5, "길 안내"),
            ("presentation", 5, "화면 연출"), ("voiceChat", 5, "음성 채팅")
        };
        static readonly string[] MainRunFields =
        {
            "performanceSurvivalIntervalDays", "performanceMinimumAllowance", "survivalFirstGoalBonus",
            "survivalIncreasePerMemberPerShow", "survivalCarryPercent", "performancesPerDay", "dayCount"
        };

        sealed class Section
        {
            public UnityEngine.Object Asset;
            public string Root, Title;
            public int Tab;
            public string Key => Asset.GetInstanceID() + ":" + Root;
        }

        [SerializeField] int tab;
        [SerializeField] string search = "";
        [SerializeField] Vector2 scroll;
        readonly HashSet<string> expandedSections = new();
        readonly HashSet<UnityEngine.Object> unsaved = new();
        List<Section> sections;

        [MenuItem("Curtain Call/게임 설정/통합 설정", priority = 0)]
        public static void Open()
        {
            var window = GetWindow<GameTuningWindow>("게임 통합 설정");
            window.minSize = new Vector2(680, 420);
            window.Show();
        }

        void OnProjectChange() => sections = null;
        void OnSelectionChange() => Repaint();
        void OnEnable() => Undo.undoRedoPerformed += Repaint;
        void OnDisable() => Undo.undoRedoPerformed -= Repaint;

        void OnGUI()
        {
            sections ??= CollectSections();
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("게임 통합 설정", EditorStyles.boldLabel);
                if (GUILayout.Button("변경 내용 저장", GUILayout.Width(118)))
                {
                    foreach (var asset in unsaved)
                        if (asset != null && EditorUtility.IsPersistent(asset)) AssetDatabase.SaveAssetIfDirty(asset);
                    unsaved.RemoveWhere(asset => asset == null || !EditorUtility.IsPersistent(asset));
                }
            }
            string status = unsaved.Any(asset => asset != null && EditorUtility.IsDirty(asset))
                ? "저장할 설정 에셋이 있습니다. Ctrl+Z로 되돌릴 수 있습니다." : "변경한 값은 바로 반영됩니다.";
            EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
            int selected = GUILayout.Toolbar(tab, Tabs);
            if (selected != tab) { tab = selected; scroll = Vector2.zero; }
            search = EditorGUILayout.TextField("모든 탭에서 찾기", search);
            string query = search.Trim();
            EditorGUILayout.HelpBox(query.Length == 0 ? TabDescriptions[tab] : $"모든 탭에서 ‘{query}’ 검색", MessageType.None);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            bool found = false;
            if (tab == 0 && query.Length == 0 && EditorUtility.IsPersistent(GameSettings.Base))
            {
                DrawSurvival();
                found = true;
            }
            foreach (var section in sections)
            {
                if (!section.Asset || query.Length == 0 && section.Tab != tab) continue;
                found |= DrawSection(section, query);
            }
            if (tab == 6 || query.Length > 0) found |= DrawSelectedSettings(query);
            if (!found) EditorGUILayout.HelpBox("해당하는 설정이 없습니다.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        bool DrawSelectedSettings(string query)
        {
            if (query.Length == 0)
                EditorGUILayout.HelpBox("씬이나 프리팹에서 오브젝트를 선택하면 여기서 해당 오브젝트의 게임 설정을 바꿀 수 있습니다. 씬의 변경은 평소처럼 씬을 저장하세요.",
                    MessageType.None);
            if (Selection.activeObject is ScriptableObject asset && EditorUtility.IsPersistent(asset)
                && sections.All(s => s.Asset != asset))
                return DrawSection(new Section { Asset = asset, Title = GameTuningLabels.AssetTitle(asset.name) }, query);
            var item = Selection.activeGameObject;
            if (!item) return false;
            bool found = false;
            foreach (var component in item.GetComponents<MonoBehaviour>())
                if (component && component.GetType().Namespace?.StartsWith("CurtainCall", StringComparison.Ordinal) == true)
                    found |= DrawSection(new Section { Asset = component, Title = GameTuningLabels.Translate(component.GetType().Name) }, query);
            return found;
        }

        void DrawSurvival()
        {
            var asset = GameSettings.Base;
            using var obj = new SerializedObject(asset);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("생존 점검", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("구간 마지막 날까지 번 점수로 판단합니다. 보너스를 받아도 팀 누적 점수는 그대로 유지됩니다.",
                    EditorStyles.wordWrappedLabel);
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    EditorGUILayout.HelpBox("플레이를 멈추면 기간과 목표를 바꿀 수 있습니다.", MessageType.Info);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !AssetDatabase.IsOpenForEdit(asset)))
                    foreach (string field in MainRunFields)
                        DrawProperty(obj.FindProperty($"run.{field}"), "");
                Apply(obj);
                var rules = GameSettings.Base.Run;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("인원", EditorStyles.miniBoldLabel, GUILayout.Width(60));
                    EditorGUILayout.LabelField("첫 목표", EditorStyles.miniBoldLabel);
                    EditorGUILayout.LabelField("두 번째 목표", EditorStyles.miniBoldLabel);
                    EditorGUILayout.LabelField("두 번째 보너스 한도", EditorStyles.miniBoldLabel);
                }
                for (int players = 2; players <= 4; players++)
                {
                    long next = rules.PerformanceSurvivalGoal(2, players);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"{players}명", GUILayout.Width(60));
                        EditorGUILayout.LabelField($"{rules.PerformanceSurvivalGoal(1, players):N0}점");
                        EditorGUILayout.LabelField($"{next:N0}점");
                        EditorGUILayout.LabelField($"{rules.PerformanceSurvivalCredit(long.MaxValue, next):N0}점");
                    }
                }
                EditorGUILayout.LabelField($"현재 일정에서 점검 {rules.DayCount / rules.PerformanceSurvivalIntervalDays}회",
                    EditorStyles.miniLabel);
            }
        }

        bool DrawSection(Section section, string query)
        {
            using var obj = new SerializedObject(section.Asset);
            var parent = string.IsNullOrEmpty(section.Root) ? null : obj.FindProperty(section.Root);
            if (parent == null && !string.IsNullOrEmpty(section.Root)) return false;
            var props = Children(obj, parent).Where(p => p.name != "m_Script").ToArray();
            if (query.Length == 0 && section.Root == "run")
                props = props.Where(p => !MainRunFields.Contains(p.name)).ToArray();
            string filter = Matches(section.Title, query) ? "" : query;
            if (!props.Any(p => PropertyMatches(p, filter))) return false;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool open = query.Length > 0 || expandedSections.Contains(section.Key);
                bool foldout = EditorGUILayout.Foldout(open, section.Title, true, EditorStyles.foldoutHeader);
                if (foldout && !open) expandedSections.Add(section.Key);
                if (!foldout && open) expandedSections.Remove(section.Key);
                if (!foldout) return true;
                using (new EditorGUI.DisabledScope(EditorUtility.IsPersistent(section.Asset) && !AssetDatabase.IsOpenForEdit(section.Asset) ||
                    section.Root == "run" && EditorApplication.isPlayingOrWillChangePlaymode))
                    foreach (var prop in props) DrawProperty(prop, filter);
                Apply(obj);
            }
            return true;
        }

        void Apply(SerializedObject obj)
        {
            if (obj.ApplyModifiedProperties() && EditorUtility.IsPersistent(obj.targetObject)) unsaved.Add(obj.targetObject);
        }

        static IEnumerable<SerializedProperty> Children(SerializedObject obj, SerializedProperty parent)
        {
            var prop = parent?.Copy() ?? obj.GetIterator();
            int parentDepth = parent?.depth ?? -1;
            if (!prop.NextVisible(true)) yield break;
            do
            {
                if (prop.depth != parentDepth + 1) yield break;
                yield return prop.Copy();
            } while (prop.NextVisible(false));
        }

        static bool Matches(string value, string query) =>
            query.Length == 0 || value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        static bool PropertyMatches(SerializedProperty property, string query)
        {
            if (query.Length == 0) return true;
            var label = GameTuningLabels.For(property);
            if (Matches(label.text, query) || Matches(label.tooltip, query)) return true;
            return property.propertyType == SerializedPropertyType.Generic && !property.isArray
                && Children(property.serializedObject, property).Any(p => PropertyMatches(p, query));
        }

        static void DrawProperty(SerializedProperty prop, string query, GUIContent label = null)
        {
            if (prop == null || !PropertyMatches(prop, query)) return;
            label ??= GameTuningLabels.For(prop);
            if (prop.name == "performanceQuotaDisposalScene" && prop.propertyType == SerializedPropertyType.String)
            {
                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(prop.stringValue);
                EditorGUI.BeginChangeCheck();
                var selected = (SceneAsset)EditorGUILayout.ObjectField(label, scene, typeof(SceneAsset), false);
                if (EditorGUI.EndChangeCheck())
                    prop.stringValue = selected ? AssetDatabase.GetAssetPath(selected) : "";
                if (!string.IsNullOrEmpty(prop.stringValue) &&
                    !EditorBuildSettings.scenes.Any(s => s.enabled && s.path == prop.stringValue))
                    EditorGUILayout.HelpBox("이 씬을 빌드에 포함해야 폐기 컷씬을 재생할 수 있습니다.", MessageType.Warning);
                return;
            }
            if (prop.propertyType == SerializedPropertyType.Generic && prop.hasVisibleChildren)
            {
                prop.isExpanded = EditorGUILayout.Foldout(prop.isExpanded || query.Length > 0, label, true);
                if (!prop.isExpanded) return;
                using (new EditorGUI.IndentLevelScope())
                {
                    if (prop.isArray)
                    {
                        int size = Mathf.Max(0, EditorGUILayout.DelayedIntField(
                            new GUIContent("항목 수", "목록에 있는 항목의 개수입니다."), prop.arraySize));
                        if (size != prop.arraySize) prop.arraySize = size;
                        for (int i = 0; i < prop.arraySize; i++)
                            DrawProperty(prop.GetArrayElementAtIndex(i), "", new GUIContent($"{i + 1}번째 항목", label.tooltip));
                    }
                    else
                    {
                        string filter = Matches(label.text, query) || Matches(label.tooltip, query) ? "" : query;
                        foreach (var child in Children(prop.serializedObject, prop)) DrawProperty(child, filter);
                    }
                }
                return;
            }
            if (prop.propertyType == SerializedPropertyType.Enum && prop.enumDisplayNames.Length > 0
                && !Attribute.IsDefined(GameTuningLabels.Field(prop)?.FieldType ?? typeof(int), typeof(FlagsAttribute)))
            {
                string[] options = prop.enumDisplayNames.Select(GameTuningLabels.Translate).ToArray();
                int choice = EditorGUILayout.Popup(label, prop.enumValueIndex, options.Select(s => new GUIContent(s)).ToArray());
                if (choice >= 0 && choice != prop.enumValueIndex) prop.enumValueIndex = choice;
                return;
            }
            EditorGUILayout.PropertyField(prop, label, true);
        }

        static List<Section> CollectSections()
        {
            var output = new List<Section>();
            if (EditorUtility.IsPersistent(GameSettings.Base))
                foreach (var (key, group, title) in CommonGroups)
                    output.Add(new Section { Asset = GameSettings.Base, Root = key, Tab = group, Title = title });

            var paths = AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/Resources/Settings" })
                .Select(AssetDatabase.GUIDToAssetPath).ToHashSet();
            foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/Resources" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type?.Namespace?.StartsWith("CurtainCall", StringComparison.Ordinal) == true &&
                    (type.Name.EndsWith("Settings") || type.Name.EndsWith("Profile") || type.Name.EndsWith("Catalog")))
                    paths.Add(path);
            }
            foreach (string path in paths.OrderBy(p => p, StringComparer.Ordinal))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (!asset || asset == GameSettings.Base) continue;
                int group = Category(path);
                string title = GameTuningLabels.AssetTitle(Path.GetFileNameWithoutExtension(path));
                output.Add(new Section { Asset = asset, Tab = group, Title = title });
            }
            return output;
        }

        static int Category(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name is "WaitingRoomSettings" or "WaitingRoomHud" or "ShopUiTexts") return 2;
            if (name is "ExplorationSettings" or "EscapeRouteSettings") return 3;
            if (path.Contains("/Tricks/") || name is "PerformanceEquipment" or "PerformanceLightingSettings") return 1;
            if (path.Contains("/Control/") || name is "PlayerAppearanceCatalog" or "InteractionFocusSettings") return 4;
            if (path.Contains("/Camera/") || path.Contains("/Sound/") || path.Contains("/UI/") || name is "WorldUiSettings") return 5;
            return 6;
        }
    }
}
