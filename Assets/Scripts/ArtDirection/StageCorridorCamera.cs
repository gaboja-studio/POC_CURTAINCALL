using System;
using CurtainCall.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CurtainCall.ArtDirection
{
    // The corridor kept CAM 03's View through the layout rotation, but lost its casing.
    // Use only shared geometry. The monitor, viewpoint and collision stay untouched.
    internal sealed class StageCorridorCamera : IDisposable
    {
        const string ArmPrefab = "Prefabs/LevelObjects/공간 구조물/WallArm0p04x0p192x0p04";
        readonly GameObject visual;

        StageCorridorCamera(Transform mount)
        {
            visual = new GameObject("Corridor CCTV casing") { layer = 2 };
            visual.transform.SetParent(mount, false);
        }

        internal static IDisposable Apply(Scene scene)
        {
            if (!WaitingRoomScenes.IsWaitingRoom(scene)) return null;
            var layout = WaitingRoomScenes.FindLayout(scene);
            if (!layout) return null;
            var rack = layout.transform.Find("공간 공용 기능/보안 카메라");
            if (!rack) return null;
            var mount = rack.Find("무대 통로 카메라");
            // Leave an authored replacement (or a previous application) alone.
            if (!mount || mount.childCount != 1) return null;
            var eye = mount.Find("View");
            if (!eye || !eye.gameObject.activeInHierarchy) return null;

            var donor = rack.Find("로비 카메라/Housing");
            if (!donor || !donor.TryGetComponent<MeshFilter>(out var body) || !body.sharedMesh ||
                !donor.TryGetComponent<MeshRenderer>(out var finish) || !finish.sharedMaterial) return null;

            // Unlike the lobby wall mount this one is in the middle of the passage.
            // Suspend the rear bracket from the actual vault, behind the lens.
            var bracket = mount.TransformPoint(.014f, -.075f, -.255f);
            if (!scene.GetPhysicsScene().Raycast(bracket, Vector3.up, out var ceiling, 4.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                ceiling.rigidbody || ceiling.distance < .25f) return null;
            var arm = Resources.Load<GameObject>(ArmPrefab);
            if (!arm || !arm.TryGetComponent<MeshFilter>(out var post) || !post.sharedMesh ||
                !arm.TryGetComponent<MeshRenderer>(out var steel) || !steel.sharedMaterial) return null;

            var result = new StageCorridorCamera(mount);
            var camera = result.Part("Housing", body.sharedMesh, finish.sharedMaterial);
            camera.SetLocalPositionAndRotation(donor.localPosition, donor.localRotation);
            camera.localScale = donor.localScale;
            var support = result.Part("Ceiling support", post.sharedMesh, steel.sharedMaterial);
            support.SetPositionAndRotation((bracket + ceiling.point) * .5f, Quaternion.identity);
            var scale = arm.transform.localScale;
            scale.y = ceiling.distance / post.sharedMesh.bounds.size.y;
            support.localScale = scale;
            return result;
        }

        Transform Part(string name, Mesh mesh, Material material)
        {
            var part = new GameObject(name) { layer = 2 };
            part.transform.SetParent(visual.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        public void Dispose()
        {
            if (!visual) return;
            visual.SetActive(false);
            UnityEngine.Object.Destroy(visual);
        }
    }
}
