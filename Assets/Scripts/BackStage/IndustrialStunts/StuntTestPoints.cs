using System.Collections.Generic;
using CurtainCall.Dev;
using CurtainCall.Network.PlayerSync;
using UnityEngine;

namespace CurtainCall.BackStage
{
    /// <summary>시험용 순간이동 지점. 자식 오브젝트의 이름·위치·방향을 기존 Dev 치트 패널에 보여 준다.</summary>
    public sealed class StuntTestPoints : MonoBehaviour
    {
        static StuntTestPoints current;

        void OnEnable()
        {
            current = this;
            DevCheats.RegisterTeleportSource(Collect);
        }

        void OnDisable() { if (current == this) current = null; }

        static void Collect(NetworkPlayer local, List<DevCheats.TeleportPoint> results)
        {
            if (current == null) return;
            foreach (Transform point in current.transform)
                results.Add(new DevCheats.TeleportPoint(point.name, point.position, point.rotation));
        }
    }
}
