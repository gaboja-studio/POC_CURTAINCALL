using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.BackStage.Editor
{
    [InitializeOnLoad]
    static class FoundryTourWorkspace
    {
        const string Menu = "Curtain Call/레벨 디자인/FoundryTour/";
        const string ModeKey = "CurtainCall.FoundryTour.WorkspaceMode";
        const int Closed = -2;
        const int Review = -1;
        const int LivingGroup = 4;
        const string Spaces = "Assets/Scenes/Tests/BackstageRework/FoundryTourSpaces/Spaces/";
        const string Industry = Spaces + "Industry/";
        const string OldIndustry = Spaces + "OldIndustry/";
        const string LivingQuarters = Spaces + "LivingQuarters/";
        const string Main = FoundryTourCamera.SplitTourPath;

        static readonly string[][] Groups =
        {
            new[] { Industry + "대형 크레인 작업장.unity", Industry + "거대 용광로.unity", Industry + "철판 프레스.unity" },
            new[] { Industry + "발전기실.unity", Industry + "고철 파쇄장.unity", OldIndustry + "무대 승강기 기계실.unity" },
            new[] { OldIndustry + "최초의 공연장.unity", OldIndustry + "생체 실험실.unity", OldIndustry + "시신 폐기장.unity" },
            new[] { OldIndustry + "옛 무대 승강장.unity", OldIndustry + "붕괴한 무대판.unity", OldIndustry + "탈출 집결지.unity" },
            new[]
            {
                LivingQuarters + "01 공연 준비 홀.unity", LivingQuarters + "02 단원 숙소.unity",
                LivingQuarters + "03 공연 연습실.unity", LivingQuarters + "04 공연장 집결지.unity",
                LivingQuarters + "05 옛 세탁장.unity", LivingQuarters + "06 은닉처.unity"
            }
        };

        static readonly string[] LivingScenes = Groups[LivingGroup];
        static readonly string[] IndustryScenes = ScenesIn(Industry);
        static readonly string[] OldIndustryScenes = ScenesIn(OldIndustry);
        static readonly string[] AllScenes = new[] { Main }.Concat(LivingScenes)
            .Concat(IndustryScenes).Concat(OldIndustryScenes).ToArray();
        static readonly (string Name, string[] Paths, Color Tint)[] Zones =
        {
            ("생활 구역", LivingScenes, new Color32(136, 205, 168, 255)),
            ("산업 구역", IndustryScenes, new Color32(231, 185, 110, 255)),
            ("구 산업 구역", OldIndustryScenes, new Color32(166, 186, 238, 255))
        };
        static readonly Dictionary<int, (GUIContent Badge, GUIContent SceneName, Color Tint)> ZoneRows = new();
        static GUIStyle zoneBadgeStyle;
        static int Mode => SessionState.GetInt(ModeKey, Closed);

        static string[] ScenesIn(string folder) => Groups.SelectMany(group => group)
            .Where(path => path.StartsWith(folder, StringComparison.Ordinal)).ToArray();

        static FoundryTourWorkspace()
        {
            EditorApplication.hierarchyWindowItemOnGUI += DrawZoneRow;
            EditorApplication.hierarchyChanged += RefreshZoneRows;
            EditorApplication.delayCall += RefreshZoneRows;
            EditorSceneManager.sceneOpening += (_, mode) =>
            {
                if (mode == OpenSceneMode.Single)
                    LeaveWorkspace();
            };
            EditorSceneManager.sceneOpened += (scene, _) => ApplyPicking(scene);
            EditorSceneManager.sceneClosing += (scene, _) =>
            {
                if (scene.path == Main)
                    LeaveWorkspace();
            };
        }

        static void RefreshZoneRows()
        {
            bool hadZoneRows = ZoneRows.Count > 0;
            ZoneRows.Clear();
            if (SceneManager.GetSceneByPath(Main).isLoaded)
            {
                var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
                foreach (var zone in Zones)
                {
                    for (int i = 0; i < scenes.Length; i++)
                    {
                        Scene scene = scenes[i];
                        if (!zone.Paths.Contains(scene.path))
                            continue;

                        bool first = i == 0 || !zone.Paths.Contains(scenes[i - 1].path);
                        bool last = i == scenes.Length - 1 || !zone.Paths.Contains(scenes[i + 1].path);
                        string label = first ? zone.Name : last ? zone.Name + " 끝" : string.Empty;
                        ZoneRows.Add(scene.handle, (new GUIContent(label, zone.Name), new GUIContent(scene.name), zone.Tint));
                    }
                }
            }

            if (hadZoneRows || ZoneRows.Count > 0)
                EditorApplication.RepaintHierarchyWindow();
        }

        static void DrawZoneRow(int instanceId, Rect row)
        {
            if (Event.current.type != EventType.Repaint || !ZoneRows.TryGetValue(instanceId, out var zone))
                return;

            zoneBadgeStyle ??= new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color32(25, 31, 41, 255) }
            };

            float right = row.xMax - 18f;
            float width = Mathf.Ceil(zoneBadgeStyle.CalcSize(zone.Badge).x) + 10f;
            float sceneNameEnd = row.xMin + EditorStyles.boldLabel.CalcSize(zone.SceneName).x;
            bool showLabel = zone.Badge.text.Length > 0 && right - width > sceneNameEnd + 8f;
            float badgeWidth = showLabel ? width : 3f;
            var badge = new Rect(right - badgeWidth, row.y + 1f, badgeWidth, row.height - 2f);
            EditorGUI.DrawRect(badge, zone.Tint);
            GUI.Label(badge, showLabel ? zone.Badge : new GUIContent(string.Empty, zone.Badge.tooltip), zoneBadgeStyle);
        }

        [MenuItem(Menu + "전체 연결성 검토", false, 0)]
        static void OpenReview() => Open(Review);

        [MenuItem(Menu + "작업자 1 공간 편집", false, 20)]
        static void OpenGroupOne() => Open(0);

        [MenuItem(Menu + "작업자 2 공간 편집", false, 21)]
        static void OpenGroupTwo() => Open(1);

        [MenuItem(Menu + "작업자 3 공간 편집", false, 22)]
        static void OpenGroupThree() => Open(2);

        [MenuItem(Menu + "작업자 4 공간 편집", false, 23)]
        static void OpenGroupFour() => Open(3);

        [MenuItem(Menu + "생활 구역 편집", false, 40)]
        static void OpenLivingQuarters() => Open(LivingGroup);

        [MenuItem(Menu + "구역 위치 보기/생활 구역", false, 60)]
        static void FrameLivingQuarters() => FrameZone(LivingScenes);

        [MenuItem(Menu + "구역 위치 보기/산업 구역", false, 61)]
        static void FrameIndustry() => FrameZone(IndustryScenes);

        [MenuItem(Menu + "구역 위치 보기/구 산업 구역", false, 62)]
        static void FrameOldIndustry() => FrameZone(OldIndustryScenes);

        static void FrameZone(string[] paths)
        {
            Scene[] scenes = paths.Select(SceneManager.GetSceneByPath).ToArray();
            if (scenes.Any(scene => !scene.isLoaded))
            {
                Debug.LogWarning("FoundryTour의 전체 연결성 검토 또는 공간 편집 메뉴로 구역 씬을 먼저 여세요.");
                return;
            }

            Bounds? bounds = null;
            foreach (Scene scene in scenes)
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled)
                    continue;

                Bounds combined = bounds ?? renderer.bounds;
                combined.Encapsulate(renderer.bounds);
                bounds = combined;
            }

            if (bounds.HasValue)
            {
                SceneView view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
                view.Focus();
                view.Frame(bounds.Value, true);
            }
        }

        static void Open(int mode)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            foreach (string path in AllScenes)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                {
                    Debug.LogError($"FoundryTour 씬을 찾을 수 없습니다. {path}");
                    return;
                }
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var opened = new List<Scene>(AllScenes.Length)
            {
                EditorSceneManager.OpenScene(Main, OpenSceneMode.Single)
            };
            foreach (string path in AllScenes.Skip(1))
                opened.Add(EditorSceneManager.OpenScene(path, OpenSceneMode.Additive));

            SceneManager.SetActiveScene(opened[0]);
            SessionState.SetInt(ModeKey, mode);
            foreach (Scene scene in opened)
                ApplyPicking(scene);
        }

        internal static bool IsSaveBlocked(string path)
        {
            int mode = Mode;
            return mode != Closed && AllScenes.Contains(path, StringComparer.OrdinalIgnoreCase)
                && (mode == Review || !Groups[mode].Contains(path, StringComparer.OrdinalIgnoreCase));
        }

        static void ApplyPicking(Scene scene)
        {
            if (Mode == Closed || !AllScenes.Contains(scene.path))
                return;

            if (IsSaveBlocked(scene.path))
                SceneVisibilityManager.instance.DisablePicking(scene);
            else
                SceneVisibilityManager.instance.EnablePicking(scene);
        }

        static void LeaveWorkspace()
        {
            if (Mode == Closed)
                return;

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && IsSaveBlocked(scene.path))
                    SceneVisibilityManager.instance.EnablePicking(scene);
            }
            SessionState.SetInt(ModeKey, Closed);
        }
    }

    sealed class FoundryTourSceneSaveGuard : AssetModificationProcessor
    {
        static string[] OnWillSaveAssets(string[] paths)
        {
            var allowed = new List<string>(paths.Length);
            foreach (string path in paths)
            {
                if (FoundryTourWorkspace.IsSaveBlocked(path))
                    Debug.LogWarning($"FoundryTour의 현재 작업 모드에서 저장할 수 없는 씬입니다. {path}");
                else
                    allowed.Add(path);
            }
            return allowed.ToArray();
        }
    }
}
