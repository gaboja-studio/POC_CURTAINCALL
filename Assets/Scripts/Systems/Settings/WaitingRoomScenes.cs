using UnityEngine;
using UnityEngine.SceneManagement;
using CurtainCall.WaitingRoom;
namespace CurtainCall.Settings
{
    public static class WaitingRoomScenes
    {
        public const string Name = "WaitingRoom";
        public const string Path = "Assets/Scenes/InGame/WaitingRoom/WaitingRoom.unity";
        public const string LayoutRootName = "배치";
        public static bool IsWaitingRoom(string name) => name == Name;
        public static bool IsWaitingRoom(Scene scene) => scene.IsValid() && IsWaitingRoom(scene.name);
        public static WaitingRoomLayout FindLayout()
        {
            var active = SceneManager.GetActiveScene();
            var roomScene = IsWaitingRoom(active) ? active : SceneManager.GetSceneByName(GameSettings.Base.SpaceTransition.WaitingRoomScene);
            return FindLayout(roomScene);
        }
        public static WaitingRoomLayout FindLayout(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var layout = root.GetComponentInChildren<WaitingRoomLayout>(true);
                if (layout != null && layout.isActiveAndEnabled) return layout;
            }
            return null;
        }
        public static Transform FindPracticeRoom() => ActivePracticeRoom(FindLayout());
        public static Transform FindPracticeRoom(Scene scene) => ActivePracticeRoom(FindLayout(scene));

        static Transform ActivePracticeRoom(WaitingRoomLayout layout)
        {
            var room = layout != null ? layout.PracticeRoom : null;
            return room != null && room.gameObject.activeInHierarchy ? room : null;
        }
        public static bool IsLoaded => SceneManager.GetSceneByName(Name).isLoaded;
        public static bool PursuitEnabled => GameSettings.WaitingRoom.Pursuit.Enabled;
    }
}
