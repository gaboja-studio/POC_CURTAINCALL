using CurtainCall.Cameras;
using CurtainCall.CheerGauge;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Reward;
using CurtainCall.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.ArtDirection
{
    /// <summary>Local scenery. Never register a network object, collider or gameplay light target.</summary>
    [ExecuteAlways, DefaultExecutionOrder(1180)]
    internal sealed class VenuePresentation : MonoBehaviour
    {
        static readonly int Cheer = Shader.PropertyToID("_CCCheer");
        static readonly int Live = Shader.PropertyToID("_CCLive");
        static readonly int StageLight = Shader.PropertyToID("_CCStageLight");
        static readonly int Ring = Shader.PropertyToID("_CCRing");
        static readonly int Feet = Shader.PropertyToID("_CCFeet");
        static readonly int EyePose = Shader.PropertyToID("_CCEyePose");
        readonly HouseGaze gaze = new();
        readonly Vector4[] feet = new Vector4[4];
        static VenuePresentation current;
        readonly C1GaugeProjection gauge = new();
        [SerializeField] Transform eye;
        CameraOcclusionFade fade;
        System.Func<Transform, bool> isScenery;
        PerformanceRewards rewards;
        float level, target;

        void OnEnable()
        {
            // The scene owns its scenery. Additive loading must not give an inactive
            // performance control of the active camera or the shared lighting state.
            isScenery = candidate => candidate.IsChildOf(transform);
            if (gameObject.scene == SceneManager.GetActiveScene()) Activate();
        }

        void Activate()
        {
            if (current == this) return;
            if (current) current.Release();
            current = this;
            bool cannon = gameObject.scene.name == GameSettings.Base.SpaceTransition.HumanCannonScene;
            Shader.SetGlobalFloat(Ring, cannon ? 0 : 1);
            if (!Application.IsPlaying(gameObject))
                Shader.SetGlobalFloat(StageLight, GameSettings.PerformanceLighting.enabled ? 1 : 0);
        }

        void BindRewards(PerformanceRewards next)
        {
            if (ReferenceEquals(rewards, next)) return;
            if (!ReferenceEquals(rewards, null)) rewards.Changed -= ReadCheer;
            rewards = next;
            if (rewards) rewards.Changed += ReadCheer;
            ReadCheer();
        }

        void ReadCheer()
        {
            target = rewards && rewards.State != null && gauge.TryProject(rewards.State, out var frame) && frame.Capacity > 0
                ? Mathf.Clamp01((float)frame.Total / frame.Capacity) : 0f;
        }

        void LateUpdate()
        {
            if (gameObject.scene != SceneManager.GetActiveScene())
            {
                if (current == this) Release();
                return;
            }
            Activate();
            if (!Application.IsPlaying(gameObject)) return;
            var director = CameraViewDirector.Current;
            var next = director ? director.GetComponent<CameraOcclusionFade>() : null;
            if (fade != next)
            {
                if (fade) fade.ReleaseSource(this);
                fade = next;
            }
            // Disabled camera rigs clear their registrations when suspended.
            if (fade && fade.isActiveAndEnabled) fade.RegisterExclusion(this, isScenery);
            BindRewards(PerformanceRewards.Instance);
            level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime * .42f);
            UpdateLights();
        }

        void UpdateLights()
        {
            bool lit = GameSettings.PerformanceLighting.enabled;
            int i = 0;
            foreach (var actor in NetworkPlayer.All)
            {
                if (!actor || !actor.IsSpawned) continue;
                var pos = actor.transform.position;
                feet[i++] = new Vector4(pos.x, pos.y, pos.z, 1);
                if (i == feet.Length) break;
            }
            while (i < feet.Length) feet[i++] = Vector4.zero;
            Shader.SetGlobalVectorArray(Feet, feet);
            Shader.SetGlobalVector(EyePose, eye ? gaze.Sample(eye) : Vector4.zero);
            Shader.SetGlobalFloat(Cheer, level);
            Shader.SetGlobalFloat(Live, lit ? 1 : 0);
            Shader.SetGlobalFloat(StageLight, lit ? 1 : 0);
        }

        void ClearLighting()
        {
            System.Array.Clear(feet, 0, feet.Length);
            Shader.SetGlobalVectorArray(Feet, feet);
            Shader.SetGlobalVector(EyePose, Vector4.zero);
            Shader.SetGlobalFloat(Cheer, 0);
            Shader.SetGlobalFloat(Live, 0);
            Shader.SetGlobalFloat(StageLight, 0);
            Shader.SetGlobalFloat(Ring, 0);
        }

        void OnDisable()
        {
            if (current == this) Release();
        }

        void Release()
        {
            current = null;
            ClearLighting();
            if (fade) fade.ReleaseSource(this);
            fade = null;
            BindRewards(null);
            level = target = 0;
        }
    }
}
