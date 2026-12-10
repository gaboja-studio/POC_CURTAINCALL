using System.Collections.Generic;
using CurtainCall.UI.SceneIntegration;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace CurtainCall.CharacterArt
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class FixedPerformerOutline : MonoBehaviour
    {
        static readonly List<FixedPerformerOutline> active = new();
        static readonly int ActorId = Shader.PropertyToID("_PerformerInkId");
        static uint nextId;
        readonly List<Renderer> surfaces = new();
        readonly List<Material> slots = new();
        Material mask;
        internal bool DrawFaceCreases { get; set; }
        static readonly int CreaseActor = Shader.PropertyToID("_CreaseActor");
        int currentCreaseId;

        internal static bool HasInstances => active.Count != 0;

        void OnEnable()
        {
            if (!gameObject.scene.IsValid()) return;
            surfaces.Clear();
            if (TryGetComponent<PerformerWardrobe>(out var wardrobe) && wardrobe.fixedCostume)
            {
                surfaces.Add(wardrobe.torso);
                surfaces.AddRange(wardrobe.sleeves);
                surfaces.AddRange(wardrobe.ends);
                surfaces.AddRange(wardrobe.midEnds);
                surfaces.AddRange(wardrobe.segments);
            }
            else if (TryGetComponent<SkinnedMeshRenderer>(out var detached))
                surfaces.Add(detached);
            else return;

            var shader = Resources.Load<Shader>("FixedPerformerInk");
            if (!shader) return;
            mask = CoreUtils.CreateEngineMaterial(shader);
            // Three exactly representable half-floats identify an instance, including
            // two players wearing the same costume. Zero eye depth denotes background.
            uint id = ++nextId;
            mask.SetVector(ActorId, new Vector4(id & 1023u, (id >> 10) & 2047u, id >> 21, 0));
            currentCreaseId = 0;
            active.Add(this);
        }

        void OnDisable()
        {
            active.Remove(this);
            CoreUtils.Destroy(mask);
            mask = null;
            surfaces.Clear();
        }

        internal static SilhouetteOutline.Draw[] Collect(Camera camera)
        {
            var draws = new List<SilhouetteOutline.Draw>();
            var planes = GeometryUtility.CalculateFrustumPlanes(camera);
            for (int index = 0; index < active.Count; index++)
            {
                var owner = active[index];
                // Negative mask IDs leave two channels for face normals. Half floats store 1..2048 exactly.
                int creaseId = owner.DrawFaceCreases && index < 2048 ? index + 1 : 0;
                if (creaseId != owner.currentCreaseId)
                {
                    owner.mask.SetFloat(CreaseActor, creaseId);
                    owner.currentCreaseId = creaseId;
                }
#if UNITY_EDITOR
                if (!StageUtility.IsGameObjectRenderedByCamera(owner.gameObject, camera)) continue;
#endif
                foreach (var source in owner.surfaces)
                {
                    if (!(source is SkinnedMeshRenderer skin) || !skin || !skin.enabled || skin.forceRenderingOff ||
                        skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !skin.gameObject.activeInHierarchy ||
                        (camera.cullingMask & (1 << skin.gameObject.layer)) == 0 ||
                        !GeometryUtility.TestPlanesAABB(planes, skin.bounds)) continue;
#if UNITY_EDITOR
                    if (camera.cameraType == CameraType.SceneView && SceneVisibilityManager.instance.IsHidden(skin.gameObject)) continue;
#endif
                    var mesh = skin.sharedMesh;
                    if (!mesh) continue;
                    skin.GetSharedMaterials(owner.slots);
                    int count = Mathf.Min(mesh.subMeshCount, owner.slots.Count);
                    for (int i = 0; i < count; ++i)
                    {
                        var material = owner.slots[i];
                        if (!material || material.renderQueue >= (int)RenderQueue.Transparent) continue;
                        draws.Add(new SilhouetteOutline.Draw(skin, owner.mask, i, false));
                    }
                }
            }
            return draws.ToArray();
        }
    }
}
