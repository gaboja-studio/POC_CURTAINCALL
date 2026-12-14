using UnityEditor;
using UnityEngine;

namespace CurtainCall.Settings.EditorTools
{
    public sealed class GameRenderingSettingsWindow : EditorWindow
    {
        const string WindowTitle = "게임 렌더링 설정";
        const string UndoName = "게임 렌더링 기본값 변경";
        static readonly string[] LightingLabels = { "카툰", "언릿" };

        [MenuItem("Window/Curtain Call/게임 렌더링 설정")]
        static void Open() => GetWindow<GameRenderingSettingsWindow>(WindowTitle);

        // Persist this window's named edits even if the window was closed before Undo.
        [InitializeOnLoadMethod]
        static void RegisterUndoSave() => Undo.undoRedoEvent += SaveAfterUndo;

        static void SaveAfterUndo(in UndoRedoInfo info)
        {
            if (info.undoName != UndoName || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var asset = GameSettings.Base;
            if (EditorUtility.IsPersistent(asset)) AssetDatabase.SaveAssetIfDirty(asset);
        }

        void OnEnable() => Undo.undoRedoPerformed += Repaint;
        void OnDisable() => Undo.undoRedoPerformed -= Repaint;
        void OnProjectChange() => Repaint();

        void OnGUI()
        {
            var asset = GameSettings.Base;
            if (!asset || !EditorUtility.IsPersistent(asset))
            {
                EditorGUILayout.HelpBox("GameSettings 에셋의 공통 설정에 BaseGameSettings 에셋을 연결하세요.", MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("게임 기본값", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(AssetDatabase.GetAssetPath(asset), EditorStyles.wordWrappedMiniLabel);
            using var settings = new SerializedObject(asset);
            settings.Update();
            var lighting = settings.FindProperty("rendering.characterLighting");
            var dither = settings.FindProperty("rendering.sceneDither");
            if (lighting?.propertyType != SerializedPropertyType.Enum || dither?.propertyType != SerializedPropertyType.Boolean)
            {
                EditorGUILayout.HelpBox("공통 설정에서 캐릭터 조명과 화면 스타일 항목을 찾을 수 없습니다.", MessageType.Warning);
                return;
            }

            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            bool editable = AssetDatabase.IsOpenForEdit(asset);
            if (playing)
                EditorGUILayout.HelpBox("재생을 중지하면 게임 기본값을 변경할 수 있습니다.", MessageType.Info);
            else if (!editable)
                EditorGUILayout.HelpBox("공통 설정 에셋의 쓰기 권한을 확인하세요.", MessageType.Warning);
            else
                EditorGUILayout.LabelField("변경하면 에셋에 바로 저장되며 다음 Play와 새 빌드에 적용됩니다.", EditorStyles.wordWrappedLabel);

            using (new EditorGUI.DisabledScope(playing || !editable))
            {
                EditorGUI.BeginChangeCheck();
                int mode = EditorGUILayout.Popup("캐릭터 조명", lighting.enumValueIndex, LightingLabels);
                bool enabled = EditorGUILayout.Toggle("화면 스타일 사용", dither.boolValue);
                using (new EditorGUI.DisabledScope(!enabled))
                    EditorGUILayout.PropertyField(settings.FindProperty("rendering.venueLook"),
                        new GUIContent("장소별 자동", "대기실과 탈출로는 디더링 없이 표시하고, 공연에는 공통 무대 효과를 적용합니다."));
                var screen = settings.FindProperty("rendering.screen");
                if (screen != null)
                {
                    using (new EditorGUI.DisabledScope(!enabled))
                    using (new EditorGUI.IndentLevelScope())
                        EditorGUILayout.PropertyField(screen, new GUIContent("화면 질감 (스타일 선택 포함)"), true);
                }
                if (!EditorGUI.EndChangeCheck()) return;

                lighting.enumValueIndex = mode;
                dither.boolValue = enabled;
                if (settings.ApplyModifiedProperties())
                {
                    Undo.SetCurrentGroupName(UndoName);
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
            }
        }
    }
}
