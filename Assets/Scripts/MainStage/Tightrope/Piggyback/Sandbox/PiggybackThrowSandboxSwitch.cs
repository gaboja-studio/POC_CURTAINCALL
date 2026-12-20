using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 테스트용 발판 스위치. 살아 있는 단원이 발판 위(이 오브젝트의 상자 범위)에 서면 켜지고 계속 켜진 채로 남는다.
    /// 켜지면 <see cref="show"/>를 켜고 <see cref="hide"/>를 끈다(다리 연결·문 열기). 모든 화면이 공유된 단원 위치로 같은 결과를 계산한다.
    /// </summary>
    public sealed class PiggybackThrowSandboxSwitch : MonoBehaviour
    {
        [SerializeField] Vector3 size = new(1.2f, 1.2f, 1.6f);
        [SerializeField] GameObject[] show = new GameObject[0];
        [SerializeField] GameObject[] hide = new GameObject[0];
        [SerializeField] string label = "스위치";
        [SerializeField] Renderer lamp;

        bool pressed;
        public bool Pressed => pressed;

        void Start() => Apply();

        void Update()
        {
            if (!pressed)
                foreach (var player in NetworkPlayer.All)
                {
                    if (player == null || !player.IsSpawned || player.State != PlayerState.Normal) continue;
                    Vector3 local = transform.InverseTransformPoint(player.transform.position + Vector3.up * .1f);
                    if (Mathf.Abs(local.x) > size.x * .5f || Mathf.Abs(local.z) > size.z * .5f || local.y < -.3f || local.y > size.y) continue;
                    pressed = true;
                    Debug.Log($"[PiggybackThrowSandbox] {label}: {player.OwnerClientId}번 단원이 눌렀습니다.");
                    Apply();
                    break;
                }
            PiggybackThrowSandbox.ReportScore($"{label}: {(pressed ? "켜짐" : "꺼짐")}");
        }

        void Apply()
        {
            foreach (var target in show) if (target != null) target.SetActive(pressed);
            foreach (var target in hide) if (target != null) target.SetActive(!pressed);
            if (lamp != null) lamp.material.color = pressed ? Color.green : Color.red;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = pressed ? Color.green : new Color(1f, .3f, .2f);
            var old = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * size.y * .5f, size);
            Gizmos.matrix = old;
        }
    }
}
