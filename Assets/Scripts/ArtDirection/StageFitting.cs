using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // Each fitting has one shared mesh and one enamel finish per venue.
    // Only the visual mesh is mounted. Imported physics and scripts never enter the course.
    internal sealed class StageFitting
    {
        readonly Mesh mesh;
        readonly Material finish;
        readonly Transform parent;

        internal StageFitting(Transform parent, string id, string label, float brightness = 1.24f)
        {
            this.parent = parent;
            var source = Resources.Load<GameObject>("Venue/House" + id);
            var texture = Resources.Load<Texture2D>("Venue/" + id + "Albedo");
            var shader = Resources.Load<Shader>("ArtDirection/Speaker");
            if (!source || !texture || !shader || !shader.isSupported) return;
            mesh = source.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            if (!mesh) return;
            finish = new Material(shader) { name = label + " • enamel", mainTexture = texture, enableInstancing = true };
            finish.SetFloat("_Brightness", brightness);
        }

        internal Transform Mount(Vector3 center, Quaternion facing, float scale)
        {
            if (!finish) return null;
            var part = new GameObject(mesh.name) { layer = 2 };
            var frame = part.transform;
            frame.SetParent(parent, false);
            frame.SetLocalPositionAndRotation(center, facing);
            frame.localScale = Vector3.one * scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var view = part.AddComponent<MeshRenderer>();
            view.sharedMaterial = finish;
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.lightProbeUsage = LightProbeUsage.Off;
            view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return frame;
        }

        internal void Release()
        {
            if (finish) Object.Destroy(finish);
        }
    }
}
