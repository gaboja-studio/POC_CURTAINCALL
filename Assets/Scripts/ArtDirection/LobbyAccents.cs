using CurtainCall.Settings;
using CurtainCall.WaitingRoom.Pursuit;
using UnityEngine;

namespace CurtainCall.ArtDirection
{
    // Two soft pools on the canvas and the clock-in area. The gameplay lights
    // retain full control of the room whenever a pursuit or capture is active.
    [DefaultExecutionOrder(1190)]
    internal sealed class LobbyAccents : MonoBehaviour
    {
        PursuitLighting pursuit;
        Light canvas, desk;
        float level = 1;

        internal static void Install(Transform decor)
        {
            var layout = WaitingRoomScenes.FindLayout(decor.gameObject.scene);
            if (!layout) return;
            var lobby = layout.transform.Find("지상/로비");
            if (!lobby) return;
            var tent = lobby.Find("가구와 소품/낡은 로비 천막/SlumpedConeTent");
            var schedule = lobby.Find("게임플레이 연결/ScheduleFrame");
            if (!tent || !schedule || !tent.TryGetComponent<MeshRenderer>(out var fabric)) return;

            var accents = decor.gameObject.AddComponent<LobbyAccents>();
            foreach (var root in decor.gameObject.scene.GetRootGameObjects())
            {
                accents.pursuit = root.GetComponentInChildren<PursuitLighting>(true);
                if (accents.pursuit) break;
            }
            var center = fabric.bounds.center;
            accents.canvas = accents.Spot("Canvas work light", center + new Vector3(-3.4f,3.27f,-4.33f),
                center + new Vector3(0,-1.5f,-1.94f), new Color(1f,.78f,.53f), 8.8f, 67);
            accents.desk = accents.Spot("Call time", schedule.position + new Vector3(2.35f,2.5f,-1.82f),
                schedule.position + Vector3.down * 1.2f, new Color(.54f,.93f,.88f), 6.7f, 62);
            accents.level = accents.pursuit && accents.pursuit.Engaged ? 0 : 1;
            accents.Apply();
        }

        Light Spot(string label, Vector3 from, Vector3 target, Color color, float reach, float width)
        {
            var spot = new GameObject(label) { layer = 2 };
            spot.transform.SetParent(transform, false);
            spot.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
            var lamp = spot.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = reach;
            lamp.spotAngle = width;
            lamp.innerSpotAngle = width * .34f;
            lamp.color = color;
            lamp.shadows = LightShadows.None;
            return lamp;
        }

        void LateUpdate()
        {
            float target = pursuit && pursuit.Engaged ? 0 : 1;
            float next = target == 0 ? 0 : Mathf.MoveTowards(level, target, Time.deltaTime * 1.5f);
            if (level == next) return;
            level = next;
            Apply();
        }

        void Apply()
        {
            canvas.intensity = 26f * level;
            desk.intensity = 10f * level;
            canvas.enabled = desk.enabled = level > 0;
        }
    }
}
