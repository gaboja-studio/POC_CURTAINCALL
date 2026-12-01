using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace CurtainCall.LevelDesign.Editor
{
    public sealed class LevelObjectPaletteWindow : EditorWindow
    {
        const string IndexPath = "Assets/Scripts/LevelObjectPalette/Editor/LevelObjectIndex.json";
        static readonly List<string> Categories = new() { "전체", "공간 구조물", "공연·기믹", "가구·소품", "표식·장식", "캐릭터·관객" };

        [Serializable]
        sealed class Entry
        {
            public string id, label, path, guid, aliases;
            public int categories;
            public Part[] parts;
            public string FileName => Path.GetFileNameWithoutExtension(path);
            public string AssetPath => string.IsNullOrEmpty(guid) ? path : AssetDatabase.GUIDToAssetPath(guid);
        }
        [Serializable] sealed class Part { public string original, number, child; }

        [Serializable] sealed class Index { public Entry[] entries; }
        Entry[] entries = Array.Empty<Entry>();
        readonly List<Entry> matches = new();
        ListView list;
        Label count;
        ToolbarSearchField search;
        DropdownField category;
        Hash128 loadedIndex;

        [MenuItem("Tools/CurtainCall/레벨 디자인/오브젝트 프리팹 팔레트")]
        static void Open() => GetWindow<LevelObjectPaletteWindow>("오브젝트 프리팹 팔레트");

        public void CreateGUI()
        {
            ReadIndex();
            var toolbar = new Toolbar();
            category = new DropdownField(Categories, 0);
            search = new ToolbarSearchField { tooltip = "기획용 이름, 프리팹명 또는 원본 번호 검색" };
            search.style.flexGrow = 1;
            toolbar.Add(category);
            toolbar.Add(search);
            var resize = new ToolbarButton(() =>
            {
                if (list.selectedItem is Entry entry)
                    LevelObjectResizeWindow.ShowFor(entry.AssetPath);
            }) { text = "기준 규격 변경", tooltip = "선택한 원본과 정식 배치의 규격을 같은 비율로 변경합니다." };
            resize.SetEnabled(false);
            toolbar.Add(resize);
            rootVisualElement.Add(toolbar);
            count = new Label();
            rootVisualElement.Add(count);
            list = new ListView(matches, 27, () => new Label(), (element, i) =>
            {
                var entry = matches[i];
                ((Label)element).text = entry.label + "    " + entry.FileName + "    " + entry.id;
                element.tooltip = string.IsNullOrEmpty(entry.aliases) ? entry.AssetPath : entry.AssetPath + "\n" + entry.aliases;
            });
            list.style.flexGrow = 1;
            list.itemsChosen += items =>
            {
                foreach (Entry entry in items)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
                    if (prefab != null)
                    {
                        var stage = PrefabStageUtility.OpenPrefab(entry.AssetPath);
                        string term = search.value?.Trim();
                        var parts = Array.FindAll(entry.parts ?? Array.Empty<Part>(), p => p.number == term || p.original == term);
                        if (stage != null && parts.Length == 1)
                        {
                            var child = stage.prefabContentsRoot.transform.Find(parts[0].child);
                            if (child != null) Selection.activeGameObject = child.gameObject;
                        }
                    }
                    else ShowNotification(new GUIContent("프리팹을 찾을 수 없습니다. " + entry.id));
                }
            };
            list.selectionChanged += items =>
            {
                resize.SetEnabled(list.selectedItem is Entry);
                foreach (Entry entry in items)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
                    if (prefab != null) EditorGUIUtility.PingObject(prefab);
                }
            };
            rootVisualElement.Add(list);
            category.RegisterValueChangedCallback(_ => Filter());
            search.RegisterValueChangedCallback(_ => Filter());
            Filter();
        }

        void ReadIndex()
        {
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(IndexPath);
            entries = file != null ? JsonUtility.FromJson<Index>(file.text).entries : Array.Empty<Entry>();
            loadedIndex = AssetDatabase.GetAssetDependencyHash(IndexPath);
        }

        void OnProjectChange()
        {
            if (list == null || loadedIndex == AssetDatabase.GetAssetDependencyHash(IndexPath)) return;
            ReadIndex();
            Filter();
        }

        void Filter()
        {
            var query = search.value?.Trim() ?? "";
            matches.Clear();
            foreach (var entry in entries)
            {
                if (category.index > 0 && (entry.categories & (1 << (category.index - 1))) == 0) continue;
                if (query.Length > 0 && !Contains(entry.label, query) && !Contains(entry.FileName, query) && !Contains(entry.id, query) && !Contains(entry.aliases, query)) continue;
                matches.Add(entry);
            }
            matches.Sort((a, b) => string.Compare(a.label, b.label, StringComparison.Ordinal));
            count.text = $"{matches.Count:N0}개 원본 · 두 번 클릭하면 프리팹을 엽니다";
            list.RefreshItems();
        }

        static bool Contains(string value, string query) => value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
