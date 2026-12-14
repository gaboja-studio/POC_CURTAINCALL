using CurtainCall.Cameras;
using CurtainCall.CheerGauge;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Reward;
using CurtainCall.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CurtainCall.ArtDirection
{
    /// <summary>Local scenery. Never register a network object, collider or gameplay light target.</summary>
    [DefaultExecutionOrder(1180)]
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
        readonly SurfaceFinish surfaces = new();
        readonly HouseLight lamps = new();
        readonly C1GaugeProjection gauge = new();
        System.IDisposable corridorCamera;
        CameraOcclusionFade fade;
        System.Func<Transform, bool> audienceOnly;
        PerformanceRewards rewards;
        Material gallery, speaker;
        bool stage;
        float level, target, rescanAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.activeSceneChanged -= ChangeSpace;
            SceneManager.activeSceneChanged += ChangeSpace;
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            ClearLighting();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FirstSpace() => ChangeSpace(default, SceneManager.GetActiveScene());

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == SceneManager.GetActiveScene()) ChangeSpace(default, scene);
        }

        static void ChangeSpace(Scene previous, Scene next)
        {
            if (current && next == current.gameObject.scene) return;
            if (current)
            {
                current.gameObject.SetActive(false);
                Destroy(current.gameObject);
                current = null;
            }
            if (!next.IsValid() || !next.isLoaded || GameRenderStyle.VenuePass(next.name) < 0) return;
            var root = new GameObject("Venue presentation") { layer = 2 };
            SceneManager.MoveGameObjectToScene(root, next);
            current = root.AddComponent<VenuePresentation>();
            current.Build(next);
        }

        void Build(Scene scene)
        {
            stage = GameRenderStyle.VenuePass(scene.name) == 1;
            if (!stage)
            {
                surfaces.Apply(scene);
                corridorCamera = StageCorridorCamera.Apply(scene);
                // Scene installers can populate the escape corridor a frame after activation.
                rescanAt = Time.unscaledTime + 1.5f;
                return;
            }

            bool cannon = scene.name == GameSettings.Base.SpaceTransition.HumanCannonScene;
            surfaces.ApplyDecks(scene);
            rescanAt = Time.unscaledTime + 1.5f;
            float span = cannon ? 1.88f : 1f;
            var tower = FlyTower.Build(transform, cannon);
            gaze.Place(cannon);
            var shell = Resources.Load<GameObject>("ArtDirection/House");
            var paint = Resources.Load<Shader>("ArtDirection/Gallery");
            if (shell && paint && paint.isSupported)
            {
                gallery = new Material(paint) { name = "Balcony paint" };
                var house = Instantiate(shell, transform, false);
                house.transform.localRotation = Quaternion.Euler(0, 180, 0);
                foreach (var r in house.GetComponentsInChildren<MeshRenderer>())
                {
                    r.gameObject.layer = 2;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.sharedMaterial = gallery;
                    if (tower && (r.name.StartsWith("Banners") || r.name == "HouseEye_183"))
                        r.enabled = false;
                    if (cannon && r.name.StartsWith("PitWings"))
                        r.transform.localScale = Vector3.Scale(r.transform.localScale, new Vector3(span, 1, 1));
                }
                lamps.Install(transform, span, tower != null);
                // The entire auditorium fits in one mesh. Its bounds enclose the camera
                // even though all seats are behind the rail, well outside the play area.
                var auditorium = house.transform;
                audienceOnly = candidate => candidate == lamps.Audience || candidate == tower
                    || candidate.IsChildOf(auditorium);
                RingBalcony.Build(transform);
                InstallSpeakers();
            }
            Understage.Build(transform, cannon);
            Shader.SetGlobalFloat(Ring, cannon ? 0 : 1);
            BindRewards(PerformanceRewards.Instance);
            UpdateLights();
        }

        void InstallSpeakers()
        {
            var model = Resources.Load<GameObject>("Venue/HouseSpeaker");
            var albedo = Resources.Load<Texture2D>("Venue/SpeakerAlbedo");
            var shader = Resources.Load<Shader>("ArtDirection/Speaker");
            if (!model || !albedo || !shader || !shader.isSupported) return;
            speaker = new Material(shader) { name = "House PA", mainTexture = albedo, enableInstancing = true };
            // Fixed to the balcony fascia, with the back plate at the post and lens facing in.
            for (int side = -1; side <= 1; side += 2)
                for (int bay = 1; bay < 12; bay += 3)
                {
                    var g = Instantiate(model, transform, false);
                    g.transform.localPosition = new Vector3(side * 33.2f, 6.72f, 5 + bay * 12.5f);
                    g.transform.localRotation = Quaternion.LookRotation(new Vector3(-side, -.13f, -.18f));
                    g.transform.localScale = Vector3.one * 1.84f;
                    foreach (var r in g.GetComponentsInChildren<MeshRenderer>())
                    {
                        r.gameObject.layer = 2;
                        r.sharedMaterial = speaker;
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }
                }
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
            if (stage)
            {
                if (audienceOnly != null)
                {
                    var director = CameraViewDirector.Current;
                    var next = director ? director.GetComponent<CameraOcclusionFade>() : null;
                    if (fade != next)
                    {
                        if (fade) fade.ReleaseSource(this);
                        fade = next;
                    }
                    // Disabled camera rigs clear their registrations when suspended.
                    if (fade && fade.isActiveAndEnabled) fade.RegisterExclusion(this, audienceOnly);
                }
                if (Time.unscaledTime >= rescanAt)
                {
                    rescanAt = Time.unscaledTime + 1;
                    if (surfaces.MissingDeck())
                    {
                        surfaces.Dispose();
                        surfaces.ApplyDecks(gameObject.scene);
                    }
                }
                BindRewards(PerformanceRewards.Instance);
                level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime * .42f);
                UpdateLights();
            }
            else if (rescanAt > 0 && Time.unscaledTime >= rescanAt)
            {
                rescanAt = 0;
                surfaces.Apply(gameObject.scene);
                corridorCamera ??= StageCorridorCamera.Apply(gameObject.scene);
                if (gameObject.scene.name == GameSettings.Base.SpaceTransition.WaitingRoomScene)
                    LobbyAccents.Install(transform);
            }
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
            Shader.SetGlobalVector(EyePose, gaze.Sample());
            Shader.SetGlobalFloat(Cheer, level);
            Shader.SetGlobalFloat(Live, lit ? 1 : 0);
            Shader.SetGlobalFloat(StageLight, lit ? 1 : 0);
            lamps.Show(lit);
        }

        static void ClearLighting()
        {
            Shader.SetGlobalVector(EyePose, Vector4.zero);
            Shader.SetGlobalFloat(Cheer, 0);
            Shader.SetGlobalFloat(Live, 0);
            Shader.SetGlobalFloat(StageLight, 0);
            Shader.SetGlobalFloat(Ring, 0);
        }

        void OnDisable()
        {
            if (current == this) ClearLighting();
            surfaces.Dispose();
            if (fade) fade.ReleaseSource(this);
            fade = null;
            corridorCamera?.Dispose();
            corridorCamera = null;
            BindRewards(null);
        }

        void OnDestroy()
        {
            if (current == this) current = null;
            lamps.Release();
            if (gallery) Destroy(gallery);
            if (speaker) Destroy(speaker);
        }
    }
}
