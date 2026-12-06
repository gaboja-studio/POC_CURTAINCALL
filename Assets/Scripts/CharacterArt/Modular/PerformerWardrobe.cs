using System;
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
                var bounds = renderer.localBounds;
                renderer.sharedMesh = mesh;
                renderer.sharedMaterials = materials;
                renderer.bones = Array.ConvertAll(bones, i => skeleton[i]);
                renderer.localBounds = bounds;
            }
        }

        public PerformerBody body;
        public PerformerMask mask;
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
        bool initialised;
        int outfit = -1;
        bool stains = true;
        MaterialPropertyBlock paint;
        public Renderer torso;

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
                ends[i].enabled = open;
                midEnds[i].enabled = !open && openMid[i];
                sleeves[i].enabled = !open && (midJoint[i] || openMid[i]);
                segments[i].enabled = !open && !openMid[i];
            }
            Paint();
        }

        void Paint()
        {
            paint ??= new MaterialPropertyBlock();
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
    }
}

