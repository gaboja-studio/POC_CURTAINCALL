using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.LevelDesign.Editor
{
    public sealed class LevelObjectResizeWindow : EditorWindow
    {
        string assetPath;
        Vector3 original, requested;
        string message;

        internal static void ShowFor(string path)
        {
            var window = GetWindow<LevelObjectResizeWindow>(true, "기준 규격 변경");
            window.assetPath = path;
            window.original = window.requested = Measure(path);
            window.message = "";
            window.minSize = new Vector2(390, 170);
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField(Path.GetFileNameWithoutExtension(assetPath), EditorStyles.boldLabel);
            EditorGUILayout.LabelField("폭 × 높이 × 깊이 (m)", original.ToString("F3"));
            requested = EditorGUILayout.Vector3Field("새 기준 규격 (m)", requested);
            EditorGUILayout.HelpBox("X는 폭, Y는 높이, Z는 깊이입니다. 각 배치는 현재 원본 대비 배율을 유지합니다.", MessageType.Info);
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            using (new EditorGUI.DisabledScope(requested == original || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("정식 배치에 적용"))
                {
                    try
                    {
                        var factor = Vector3.one;
                        for (int i = 0; i < 3; i++)
                        {
                            if (original[i] <= 0.000001f && requested[i] == original[i]) continue;
                            if (original[i] <= 0.000001f || requested[i] <= 0 || !float.IsFinite(requested[i]))
                                throw new InvalidOperationException("입체 축에는 양수, 두께가 없는 축에는 기존 값을 입력하세요.");
                            factor[i] = requested[i] / original[i];
                        }
                        if (PrefabStageUtility.GetCurrentPrefabStage() != null)
                            throw new InvalidOperationException("열려 있는 프리팹 편집을 마치고 씬으로 돌아온 뒤 적용하세요.");
                        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                        for (int i = 0; i < SceneManager.sceneCount; i++)
                            if (SceneManager.GetSceneAt(i).isDirty)
                                throw new InvalidOperationException("열려 있는 씬을 저장한 뒤 적용하세요.");
                        int files = Resize(assetPath, factor);
                        original = requested = Measure(assetPath);
                        message = $"원본과 배치 파일 {files}개의 변경을 저장했습니다.";
                    }
                    catch (Exception e) { message = e.Message; Debug.LogException(e); }
                }
        }

        internal static Vector3 Measure(string path)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Bounds bounds = default;
                bool first = true;
                var matrix = Matrix4x4.TRS(root.transform.position, root.transform.rotation, Vector3.one).inverse;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer) continue;
                    bool visible = true;
                    for (var t = renderer.transform; t != root.transform; t = t.parent)
                        if (!t.gameObject.activeSelf || System.Text.RegularExpressions.Regex.IsMatch(t.name, @"(?:^|_)LOD[1-9](?:_|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) { visible = false; break; }
                    if (!visible) continue;
                    var local = renderer.localBounds;
                    var transform = matrix * renderer.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var point = transform.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                            (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z));
                        if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                        else bounds.Encapsulate(point);
                    }
                }
                return bounds.size;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static readonly string[] RouteScenes = { "Start", "Lobby", "WaitingRoom", "performance_background", "HumanCannon", "Tightrope", "escape_route" };
        static readonly string[] RouteTemplates = { "FailureEndingA", "SuccessEndingArt", "SuccessMeadowTile", "RehearsalCourseFromPerformance" };

        internal static int Resize(string source, Vector3 factor)
        {
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled && RouteScenes.Contains(Path.GetFileNameWithoutExtension(s.path))).Select(s => s.path).ToList();
            foreach (var name in RouteTemplates)
                roots.AddRange(AssetDatabase.FindAssets(name + " t:Prefab", new[] { "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileNameWithoutExtension(p) == name));
            var candidates = AssetDatabase.GetDependencies(roots.ToArray(), true).Concat(roots).Distinct()
                .Where(p => p != source && (p.EndsWith(".prefab") || p.EndsWith(".unity")))
                .Where(p => AssetDatabase.GetDependencies(p, true).Contains(source)).ToArray();
            var backup = Path.Combine("Library", "LevelObjectResize", Guid.NewGuid().ToString("N"));
            var saved = new List<(string path, string copy)>();
            void Backup(string path)
            {
                Directory.CreateDirectory(backup);
                var copy = Path.Combine(backup, saved.Count.ToString());
                File.Copy(path, copy);
                saved.Add((path, copy));
            }
            try
            {
                foreach (var path in candidates)
                {
                    var prefab = path.EndsWith(".prefab");
                    GameObject owner = null;
                    var scene = SceneManager.GetSceneByPath(path);
                    bool wasOpen = scene.IsValid() && scene.isLoaded;
                    if (prefab) owner = PrefabUtility.LoadPrefabContents(path);
                    else if (!wasOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try
                    {
                        var sceneRoots = prefab ? new[] { owner } : scene.GetRootGameObjects();
                        bool changed = false;
                        foreach (var root in sceneRoots)
                            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                                if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                                    changed |= ScaleOverrides(t.gameObject, source, factor);
                        if (!changed) continue;
                        Backup(path);
                        if (prefab) { if (!PrefabUtility.SaveAsPrefabAsset(owner, path)) throw new IOException(path); }
                        else if (!EditorSceneManager.SaveScene(scene)) throw new IOException(path);
                    }
                    finally
                    {
                        if (prefab) PrefabUtility.UnloadPrefabContents(owner);
                        else if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
                    }
                }
                Backup(source);
                var asset = PrefabUtility.LoadPrefabContents(source);
                try
                {
                    asset.transform.localScale = Vector3.Scale(asset.transform.localScale, factor);
                    if (!PrefabUtility.SaveAsPrefabAsset(asset, source)) throw new IOException(source);
                }
                finally { PrefabUtility.UnloadPrefabContents(asset); }
                return saved.Count;
            }
            catch
            {
                foreach (var entry in saved.AsEnumerable().Reverse())
                {
                    File.Copy(entry.copy, entry.path, true);
                    AssetDatabase.ImportAsset(entry.path, ImportAssetOptions.ForceUpdate);
                    var open = SceneManager.GetSceneByPath(entry.path);
                    if (open.IsValid() && open.isLoaded)
                    {
                        EditorSceneManager.CloseScene(open, true);
                        EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Additive);
                    }
                }
                throw;
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static bool ScaleOverrides(GameObject instance, string source, Vector3 factor)
        {
            var mods = PrefabUtility.GetPropertyModifications(instance);
            if (mods == null) return false;
            bool changed = false;
            foreach (var mod in mods)
            {
                int axis = Array.IndexOf(ScaleAxes, mod.propertyPath);
                if (axis < 0 || factor[axis] == 1 || !(mod.target is Transform target)) continue;
                bool matches = false;
                for (var t = target; t != null; t = PrefabUtility.GetCorrespondingObjectFromSource(t))
                    if (t.parent == null && AssetDatabase.GetAssetPath(t) == source) { matches = true; break; }
                if (!matches) continue;
                float value = float.Parse(mod.value, CultureInfo.InvariantCulture);
                mod.value = (value * factor[axis]).ToString("R", CultureInfo.InvariantCulture);
                changed = true;
            }
            if (changed) PrefabUtility.SetPropertyModifications(instance, mods);
            return changed;
        }

        static readonly string[] ScaleAxes = { "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
    }
}
