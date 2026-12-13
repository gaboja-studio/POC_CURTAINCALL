using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 정비 시간 무대 입구 통로 봉쇄·소등(Task-129, 2026-11-14 사용자).
    /// 밤 정비(이어지는 새벽 전환 포함) 동안 로비 → ⑥ 무대 입구 통로 입구를 다른 밤 철창과 같은 철창(<see cref="NightDoorLock"/>)으로 닫고,
    /// 통로(S06)·공연 스테이지 입구(S07) 조명을 끈다(<see cref="NightPower"/>). 쉬는 시간에는 열려 있다.
    /// 철창은 최종본 배치(로비 북쪽 통로) 씬에만 실행 중에 세운다. 씬 파일은 바꾸지 않는다.
    /// </summary>
    public static class StageCorridorClosure
    {
        /// <summary>런타임 철창 이름. <see cref="NightDoorLock"/>가 이 이름으로 잠김 규칙을 고른다.</summary>
        public const string GateName = "StageCorridorGate";
        const string RootName = "StageCorridorClosure (runtime)";

        // 최종본 로비 북쪽 입구(FinalLayoutBuilder.Lobby: StageX0·StageX1·StageMouthZ). 양쪽 ReturnWall 안쪽 면 사이, 입구 끝(z 91.65)~벽 끝(z 91.9).
        const float MouthX0 = -14.43f, MouthX1 = -4.97f, GateZ = 91.75f;
        const string GateResource = "Prefabs/LevelObjects/공연·기믹/MaintenanceGate";

        /// <summary>지금 무대 입구 통로를 닫고 조명을 꺼야 하는가. 모든 화면이 같은 런 상태로 정한다.</summary>
        public static bool IsClosed(CampaignSnapshot state)
            => (state.Phase == CampaignPhase.Night || state.Phase == CampaignPhase.Dawn)
               && GameSettings.WaitingRoom.CloseStageCorridorDuringMaintenance;

        static NightDoorLock gate;

        /// <summary>이 씬에 철창이 서 있고 지금 닫혀 있어 무대 입구로 갈 수 없는가(임무 문구에서 공연장 이동을 뺀다).</summary>
        public static bool BlocksStage(CampaignSnapshot state) => gate != null && gate.isActiveAndEnabled && IsClosed(state);

        /// <summary>최종본 배치(통로가 로비 북쪽)인가. 편집 도구가 남긴 표식으로 구분한다.</summary>
        public static bool IsFinalLayout(Transform layout) =>
            layout != null && layout.TryGetComponent<WaitingRoomLayout>(out var bindings) && bindings.IsFinalLayout;

        /// <summary>무대 입구 통로·공연 스테이지 입구의 조명. 최종본 배치가 아니면 빈 목록.</summary>
        public static Light[] CorridorLights(Transform layout)
        {
            if (!IsFinalLayout(layout)) return System.Array.Empty<Light>();
            var bindings = layout.GetComponent<WaitingRoomLayout>();
            var lights = new List<Light>();
            foreach (var room in new[] { bindings.StageCorridor, bindings.StageEntrance })
            {
                if (room == null) continue;
                foreach (var light in room.GetComponentsInChildren<Light>(true))
                    if (light.type != LightType.Directional) lights.Add(light);
            }
            return lights.ToArray();
        }

        /// <summary>최종본 배치면 로비 → 통로 입구에 밤 철창을 세운다(한 번만). 모양·재질은 기존 밤 정비 철창과 같다.</summary>
        public static NightDoorLock InstallGate(Transform nightRoot)
        {
            var layout = nightRoot != null ? WaitingRoomScenes.FindLayout(nightRoot.gameObject.scene) : null;
            if (layout == null || !layout.IsFinalLayout) return null;
            if (gate != null && gate.gameObject.scene == layout.gameObject.scene) return gate;

            var prefab = Resources.Load<GameObject>(GateResource);
            var template = prefab != null ? prefab.GetComponent<NightDoorLock>() : null;
            if (template == null)
            {
                Debug.LogError($"[NightSchedule] 정비 철창 원본을 열 수 없습니다. {GateResource}");
                return null;
            }

            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(layout.StageCorridor != null ? layout.StageCorridor : layout.transform, false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            gate = Object.Instantiate(template, root.transform, false);
            gate.name = GateName;
            gate.SetGateId(GateName);
            gate.transform.SetPositionAndRotation(new Vector3((MouthX0 + MouthX1) * .5f, 0f, GateZ), Quaternion.identity);
            root.SetActive(true);
            return gate;
        }
    }
}
