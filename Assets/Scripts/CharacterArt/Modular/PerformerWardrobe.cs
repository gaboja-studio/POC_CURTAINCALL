using System;
using System.Linq;
using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.CharacterArt
{
    public enum PerformerBody { Ochre, Moss, Blue, Rose }
    public enum PerformerMask { Bare, Bunny, Bear, Monkey, Pup }

    // A graft and its sewn transition are skinned to the receiving skeleton.
    [DisallowMultipleComponent]
    public sealed class PerformerWardrobe : MonoBehaviour
    {
        [Serializable]
        public struct Skin
        {
            public Mesh mesh;
            public Material[] materials;
            public int[] bones;
            public void Bind(SkinnedMeshRenderer renderer, Transform[] skeleton)
            {
                var nextBones = Array.ConvertAll(bones, i => skeleton[i]);
                if (renderer.sharedMesh == mesh && renderer.bones.SequenceEqual(nextBones))
                {
                    if (!renderer.sharedMaterials.SequenceEqual(materials)) renderer.sharedMaterials = materials;
                    return;
                }
                var bounds = renderer.localBounds;
                bool wasEnabled = renderer.enabled;
                renderer.enabled = false;
                try
                {
                    renderer.sharedMesh = null;
                    renderer.bones = nextBones;
                    renderer.sharedMaterials = materials;
                    renderer.sharedMesh = mesh;
                    renderer.localBounds = bounds;
                }
                finally { renderer.enabled = wasEnabled; }
            }
        }

        public PerformerBody body;
        public PerformerMask mask;
        public bool fixedCostume;
        public HumanoidModel model;
        public Transform[] skeleton;
        public Renderer humanHead;
        public Renderer[] masks, tails;
        public SkinnedMeshRenderer[] sleeves, ends, midEnds, segments;
        public Skin[] grafts, loose;
        [SerializeField] PerformerBody[] donors = new PerformerBody[4];
        [SerializeField] bool[] midJoint = new bool[4];
        [SerializeField] bool[] openMid = new bool[4];
        BodyPart losses;
        public BodyPart LostParts => losses;
        bool initialised;
        int outfit = -1;
        bool stains = true;
        MaterialPropertyBlock paint;
        static readonly int FlatFacesId = Shader.PropertyToID("_FlatFaces");
        bool flatFaces;
        public Renderer torso;
        readonly ShoulderStump[] shoulderStumps = new ShoulderStump[2];

        // Both cut depths share weighted seams with the torso. Use one resting
        // palette for the receiver's cloth and caps while its arm is unsupported.
        // The animator, donor and detached piece keep their own bones.
        sealed class ShoulderStump
        {
            readonly Transform[] animated, resting;
            readonly SkinnedMeshRenderer[] skins;
            bool open;

            public ShoulderStump(Animator animator, bool left, SkinnedMeshRenderer body, SkinnedMeshRenderer end,
                SkinnedMeshRenderer sleeve, SkinnedMeshRenderer midEnd)
            {
                skins = new[] { body, end, sleeve, midEnd };
                animated = new[] {
                    animator.GetBoneTransform(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder),
                    animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
                    animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm)
                };
                var chest = animated[0].parent;
                var bones = body.bones;
                var bind = body.sharedMesh.bindposes;
                var chestBind = bind[Array.IndexOf(bones, chest)];
                resting = new Transform[animated.Length];
                for (int i = 0; i < animated.Length; i++)
                {
                    var pose = chestBind * bind[Array.IndexOf(bones, animated[i])].inverse;
                    var joint = new GameObject(animated[i].name + " (stump)").transform;
                    joint.SetParent(chest, false);
                    joint.SetLocalPositionAndRotation(pose.GetColumn(3), pose.rotation);
                    joint.localScale = pose.lossyScale;
                    resting[i] = joint;
                }
            }

            public void SetOpen(bool next)
            {
                if (next == open) return;
                var from = open ? resting : animated;
                var to = next ? resting : animated;
                foreach (var skin in skins) Rebind(skin, from, to);
                open = next;
            }

            static void Rebind(SkinnedMeshRenderer skin, Transform[] from, Transform[] to)
            {
                var bones = skin.bones;
                for (int i = 0; i < from.Length; i++)
                {
                    int slot = Array.IndexOf(bones, from[i]);
                    if (slot >= 0) bones[slot] = to[i];
                }
                skin.bones = bones;
            }
        }

        public void SetSurface(int nextOutfit, bool showStains)
        {
            if (outfit == nextOutfit && stains == showStains) return;
            outfit = nextOutfit;
            stains = showStains;
            Paint();
        }

        void Awake()
        {
            model.Original.forceRenderingOff = true;
            foreach (var proxy in model.Bodies) proxy.forceRenderingOff = true;
            for (int i = 0; i < 4; i++) Bind(i);
            initialised = true;
            Refresh();
        }

        public void Wear(PerformerMask next)
        {
            if (fixedCostume) return;
            if ((uint)next > 4) throw new ArgumentOutOfRangeException(nameof(next));
            mask = next;
            Refresh();
        }

        public void Attach(BodyPart part, PerformerBody donor, bool atElbowOrKnee)
        {
            if ((uint)donor > 3) throw new ArgumentOutOfRangeException(nameof(donor));
            int i = Index(part);
            donors[i] = donor;
            midJoint[i] = atElbowOrKnee;
            openMid[i] = false;
            Bind(i);
            Refresh();
        }

        public void DetachDistal(BodyPart part)
        {
            int i = Index(part);
            openMid[i] = true;
            Refresh();
        }

        public void ApplyLoss(BodyPart parts)
        {
            losses = parts;
            if (initialised) Refresh();
        }

        static int Index(BodyPart part)
        {
            for (int i = 0; i < 4; i++) if (PlayerCondition.CutOrder[i] == part) return i;
            throw new ArgumentOutOfRangeException(nameof(part));
        }

        void Bind(int i)
        {
            int index = (i * 2 + (midJoint[i] ? 1 : 0)) * 4 + (int)donors[i];
            grafts[index].Bind(segments[i], skeleton);
            loose[index].Bind(model.Limbs[i], skeleton);
        }

        void Refresh()
        {
            humanHead.enabled = mask == PerformerMask.Bare;
            for (int i = 0; i < masks.Length; i++)
            {
                masks[i].enabled = (int)mask == i + 1;
                if (i < tails.Length) tails[i].enabled = masks[i].enabled;
            }
            for (int i = 0; i < 4; i++)
            {
                bool open = (losses & PlayerCondition.CutOrder[i]) != 0;
                if (fixedCostume && i >= 2)
                {
                    int side = i - 2;
                    bool unsupported = open || openMid[i];
                    if (unsupported && shoulderStumps[side] == null)
                        shoulderStumps[side] = new ShoulderStump(model.Animator, side == 0,
                            (SkinnedMeshRenderer)torso, ends[i], sleeves[i], midEnds[i]);
                    shoulderStumps[side]?.SetOpen(unsupported);
                }
                ends[i].enabled = open;
                midEnds[i].enabled = !open && openMid[i];
                sleeves[i].enabled = !open && (midJoint[i] || openMid[i]);
                segments[i].enabled = !open && !openMid[i];
            }
            Paint();
        }

        public void SetFlatFaceLighting(bool enabled)
        {
            flatFaces = enabled;
            if (TryGetComponent<FixedPerformerOutline>(out var outline))
                outline.DrawFaceCreases = enabled;
            var properties = new MaterialPropertyBlock();
            foreach (var surface in GetComponentsInChildren<Renderer>(true))
            {
                surface.GetPropertyBlock(properties);
                properties.SetFloat(FlatFacesId, enabled ? 1f : 0f);
                surface.SetPropertyBlock(properties);
            }
        }

        void Paint()
        {
            paint ??= new MaterialPropertyBlock();
            paint.SetFloat(FlatFacesId, flatFaces ? 1f : 0f);
            var catalog = PlayerAppearanceCatalog.Current;
            bool hasLook = catalog && outfit >= 0 && outfit < catalog.outfitColors.Length;
            paint.SetFloat("_Look", hasLook ? 1 : 0);
            paint.SetFloat("_Outfit", outfit);
            if (hasLook)
            {
                paint.SetColor("_Accent", catalog.outfitColors[outfit]);
                paint.SetFloat("_Pattern", catalog.PatternFor(outfit));
            }
            Vector4 legs = Vector4.zero, arms = Vector4.zero;
            int cuts = 0;
            for (int i = 0; i < 4; i++)
            {
                bool proximal = (losses & PlayerCondition.CutOrder[i]) != 0;
                if (!proximal && !openMid[i]) continue;
                int channel = i % 2 + (proximal ? 0 : 2);
                if (i < 2) legs[channel] = 1; else arms[channel] = 1;
                cuts++;
            }
            float extent = stains && cuts>0 ? .24f+.082f*Mathf.Min(3,cuts) : 0;
            paint.SetVector("_LegCuts", legs * extent);
            paint.SetVector("_ArmCuts", arms * extent);
            paint.SetFloat("_MaskSurface",0);
            paint.SetFloat("_CutFace",0);
            torso.SetPropertyBlock(paint);
            for (int i = 0; i < 4; i++)
            {
                sleeves[i].SetPropertyBlock(paint);
                segments[i].SetPropertyBlock(paint);
            }
            paint.SetFloat("_CutFace",stains && cuts>0 ? 1 : 0);
            for(int i=0;i<4;i++)
            {
                ends[i].SetPropertyBlock(paint);
                midEnds[i].SetPropertyBlock(paint);
            }
            paint.SetFloat("_CutFace",0);
            paint.SetFloat("_MaskSurface",1);
            foreach(var shell in masks) shell.SetPropertyBlock(paint);
        }

        public void InitialiseDonors()
        {
            for (int i = 0; i < donors.Length; i++) donors[i] = body;
        }

        internal void PaintDetached(SkinnedMeshRenderer piece, int limb)
        {
            if (TryGetComponent<FixedPerformerOutline>(out var outline) && outline.isActiveAndEnabled &&
                !piece.TryGetComponent<FixedPerformerOutline>(out _))
                piece.gameObject.AddComponent<FixedPerformerOutline>().DrawFaceCreases = flatFaces;
            // Detached cloth keeps its donor's JPG and the lobby metadata at release.
            // The final submesh is the exposed cut, independent of the source's slot count.
            var snapshot = new MaterialPropertyBlock();
            torso.GetPropertyBlock(snapshot);
            string channels = limb < 2 ? "_LegCuts" : "_ArmCuts";
            var wounds = snapshot.GetVector(channels);
            wounds[limb % 2 + (midJoint[limb] ? 2 : 0)] = stains ? .322f : 0;
            snapshot.SetVector(channels,wounds);
            int count = piece.sharedMesh.subMeshCount;
            for (int slot=0;slot<count;slot++)
            {
                snapshot.SetFloat("_CutFace",stains && slot==count-1 ? 1f : 0f);
                piece.SetPropertyBlock(snapshot,slot);
            }
        }
    }
}

