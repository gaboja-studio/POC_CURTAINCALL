using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CurtainCall.SpaceLink.EditorTools
{
    public sealed class OfficialSceneShortcut : ScriptableObject
    {
        [SerializeField] SceneAsset scene;

        [OnOpenAsset]
        static bool OnOpen(EntityId instanceId, int line)
        {
            if (EditorUtility.EntityIdToObject(instanceId) is not OfficialSceneShortcut shortcut)
                return false;

            OpenScene(AssetDatabase.GetAssetPath(shortcut.scene));
            return true;
        }

        internal static void OpenScene(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("씬 열기", "플레이를 종료한 뒤 씬을 열어 주세요.", "확인");
                return;
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                EditorUtility.DisplayDialog("씬을 찾을 수 없습니다", "프로젝트와 비공개 에셋 저장소의 동기화 상태를 확인해 주세요.", "확인");
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(path);
        }
    }

    static class OfficialSceneMenu
    {
        const string Menu = "Curtain Call/씬 열기/";
        const string InGame = "Assets/Scenes/InGame/";

        [MenuItem(Menu + "시작 화면")]
        static void Start() => OfficialSceneShortcut.OpenScene(InGame + "Start.unity");

        [MenuItem(Menu + "로비")]
        static void Lobby() => OfficialSceneShortcut.OpenScene(InGame + "Lobby.unity");

        [MenuItem(Menu + "대기실")]
        static void WaitingRoom() => OfficialSceneShortcut.OpenScene(InGame + "WaitingRoom/WaitingRoom.unity");

        [MenuItem(Menu + "공연/인간 대포")]
        static void Cannon() => OfficialSceneShortcut.OpenScene(InGame + "MainStage/HumanCannon.unity");

        [MenuItem(Menu + "공연/외줄")]
        static void Tightrope() => OfficialSceneShortcut.OpenScene(InGame + "MainStage/Tightrope.unity");

        [MenuItem(Menu + "공연/공연장 배경")]
        static void Background() => OfficialSceneShortcut.OpenScene(AssetDatabase.GUIDToAssetPath("f9b7e653977b7ef48b30283d90f479c4"));

        [MenuItem("Curtain Call/도움말/기획자 가이드 위치 열기")]
        static void Guide() => EditorUtility.RevealInFinder(Path.GetFullPath("Docs/Guides/designer-editor.md"));
    }
}
