using System.Collections.Generic;
using CurtainCall.Player;
using CurtainCall.StartLobby;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.Cameras
{
    /// <summary>게임 카메라가 렌더링하는 동안만 내 현재 모델을 숨긴다. 부상 계산의 Renderer.enabled는 보존한다.</summary>
    [RequireComponent(typeof(CameraViewDirector))]
    public sealed class CameraModelVisibility : MonoBehaviour
    {
        CameraViewDirector director;
        readonly List<Renderer> renderers = new();
        readonly Dictionary<Renderer, bool> originals = new();
        bool hiddenNearby;
        const float HideDistance = 1.2f;
        const float ShowDistance = 1.5f;

        void Awake() => director = GetComponent<CameraViewDirector>();

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
            Camera.onPreCull += BeginBuiltin;
            Camera.onPostRender += EndBuiltin;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            Camera.onPreCull -= BeginBuiltin;
            Camera.onPostRender -= EndBuiltin;
            Restore();
            hiddenNearby = false;
        }

        void BeginCamera(ScriptableRenderContext context, Camera camera) => Hide(camera);
        void EndCamera(ScriptableRenderContext context, Camera camera) => Restore();

        void BeginBuiltin(Camera camera)
        {
            if (GraphicsSettings.currentRenderPipeline == null) Hide(camera);
        }

        void EndBuiltin(Camera camera)
        {
            if (GraphicsSettings.currentRenderPipeline == null) Restore();
        }

        void Hide(Camera camera)
        {
            Restore();
            if (camera != Camera.main || director == null || director.LocalPlayer == null) return;
            // The bed camera frames the posed model, which is offset from the standing player root.
            if (director.LocalPlayer.TryGetComponent<WaitingRoom.NetworkBedPose>(out var bed) && bed.IsLying)
            {
                hiddenNearby = false;
                return;
            }
            bool nearEnabled = ClientSettings.HideNearbyCharacter && director.CanHideNearbyModel && director.CurrentView != null;
            if (nearEnabled)
            {
                Vector3 center = director.LocalPlayer.transform.position + Vector3.up * Mathf.Max(.1f, director.CurrentView.LookHeight);
                float distance = Vector3.Distance(camera.transform.position, center);
                hiddenNearby = hiddenNearby ? distance < ShowDistance : distance < HideDistance;
            }
            else hiddenNearby = false;
            if (!director.HideLocalModel && !director.HideModelDuringAimReturn && !hiddenNearby) return;
            HidePlayerModel(director.LocalPlayer);
            // 1인칭(던지기 조준 포함)에서 바로 머리 위 목마 승객의 발이 시야와 궤적을 가리지 않게 숨긴다.
            if (director.HideLocalModel || director.HideModelDuringAimReturn)
            {
                var stack = Tightrope.PiggybackSystem.Current;
                if (stack != null && stack.IsGameplayActive)
                    for (var rider = stack.GetAbove(director.LocalPlayer); rider != null; rider = stack.GetAbove(rider))
                        HidePlayerModel(rider);
            }
        }

        void HidePlayerModel(Network.PlayerSync.NetworkPlayer player)
        {
            if (player == null) return;
            var slot = player.GetComponent<PlayerModelSlot>();
            var model = slot != null ? slot.CurrentModel : null;
            if (model == null || !model.transform.IsChildOf(player.transform)) return;
            model.GetComponentsInChildren(true, renderers);
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                if (!originals.ContainsKey(renderer)) originals[renderer] = renderer.forceRenderingOff;
                renderer.forceRenderingOff = true;
            }
            renderers.Clear();
        }

        void Restore()
        {
            foreach (var pair in originals)
                if (pair.Key != null) pair.Key.forceRenderingOff = pair.Value;
            originals.Clear();
        }
    }
}
