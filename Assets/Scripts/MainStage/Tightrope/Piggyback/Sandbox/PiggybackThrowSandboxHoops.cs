using System.Collections.Generic;
using CurtainCall.MainStage.CheerPoints;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 테스트용 불고리 점수. 공연 환호 포인트(PerformanceCheerPoint)와 같은 외형·통과 판정(고리 평면·반지름)을 쓰되,
    /// 보상·공연 진행 없이 모든 화면이 각 단원의 몸 중심 이동으로 같은 점수를 센다. 통과한 고리는 잠시 뒤 다시 켜진다.
    /// </summary>
    public sealed class PiggybackThrowSandboxHoops : MonoBehaviour
    {
        [SerializeField] Transform[] hoops = new Transform[0];
        [SerializeField, Min(.5f)] float rearmSeconds = 2f;
        [SerializeField] string label = "불고리";

        readonly Dictionary<ulong, Vector3> previous = new();
        readonly Dictionary<ulong, int> scores = new();
        readonly Dictionary<Transform, float> takenUntil = new();
        readonly List<GameObject> visuals = new();

        void Start()
        {
            var prefab = GameSettings.PerformanceEquipment.Visual(CheerPointStyle.FireHoop);
            foreach (var hoop in hoops)
            {
                if (hoop == null) continue;
                if (prefab != null)
                {
                    var visual = Instantiate(prefab, hoop, false);
                    visual.AddComponent<CheerPointPresentation>();
                    visual.AddComponent<CheerPointGlow>();
                    visuals.Add(visual);
                }
            }
        }

        void Update()
        {
            foreach (var hoop in hoops)
                if (hoop != null && hoop.childCount > 0)
                    hoop.GetChild(0).gameObject.SetActive(!takenUntil.TryGetValue(hoop, out float until) || Time.time >= until);
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.IsSpawned) continue;
                ulong id = player.OwnerClientId;
                var body = player.GetComponent<CharacterController>();
                Vector3 center = body ? player.transform.TransformPoint(body.center) : player.transform.position + Vector3.up * .75f;
                if (previous.TryGetValue(id, out var last) && Vector3.Distance(last, center) < 10f)
                    foreach (var hoop in hoops)
                    {
                        if (hoop == null || takenUntil.TryGetValue(hoop, out float until) && Time.time < until) continue;
                        if (!PerformanceCheerPoint.CrossesOpening(hoop.InverseTransformPoint(last), hoop.InverseTransformPoint(center),
                                GameSettings.PerformanceEquipment.hoopRadius)) continue;
                        takenUntil[hoop] = Time.time + rearmSeconds;
                        scores[id] = (scores.TryGetValue(id, out int score) ? score : 0) + 1;
                        Debug.Log($"[PiggybackThrowSandbox] {id}번 단원 {label} 통과 ({scores[id]}점)");
                    }
                previous[id] = center;
            }
            var line = label + " 점수: ";
            if (scores.Count == 0) line += "아직 없음";
            foreach (var pair in scores) line += $"[{pair.Key}번 {pair.Value}점] ";
            PiggybackThrowSandbox.ReportScore(line);
        }

        void OnDrawGizmos()
        {
            float radius = GameSettings.PerformanceEquipment != null ? GameSettings.PerformanceEquipment.hoopRadius : 1.25f;
            Gizmos.color = new Color(1f, .45f, .05f);
            foreach (var hoop in hoops)
            {
                if (hoop == null) continue;
                var old = Gizmos.matrix;
                Gizmos.matrix = hoop.localToWorldMatrix;
                for (int i = 0; i < 32; i++)
                {
                    float a = i * Mathf.PI / 16, b = (i + 1) * Mathf.PI / 16;
                    Gizmos.DrawLine(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * radius, new Vector3(Mathf.Cos(b), Mathf.Sin(b)) * radius);
                }
                Gizmos.matrix = old;
            }
        }
    }
}
