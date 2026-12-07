#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.Tests.HumanoidPresentation
{
    public sealed class FixedPerformerArmRenderingTests
    {
        const string Gallery = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/Fixed Performer Gallery.unity";
        const int Width = 1440, Height = 810;
        static readonly string[] Names = { "Penguin", "Seal", "Cat", "Monkey" };
        Scene gallery;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == Gallery) gallery = scene;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (gallery.IsValid() && gallery.isLoaded) yield return SceneManager.UnloadSceneAsync(gallery);
        }

        [UnityTest, Category("FixedPerformerRegression"), Category("FixedPerformerArmPixels")]
        public IEnumerator BothArmsDrawInTheGalleryBeforeCutAndAfterRepair()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Gallery, new LoadSceneParameters(LoadSceneMode.Additive));
            }
            finally { SceneManager.sceneLoaded -= OnSceneLoaded; }
            Assert.That(gallery.IsValid() && gallery.isLoaded, Is.True, Gallery);
            yield return null;
            var roots = gallery.GetRootGameObjects();
            var camera = roots.Select(go => go.GetComponent<Camera>()).Single(c => c);
            var actors = Names.Select(name => roots.Single(go => go.name == name)).ToArray();
            var arms = new List<(SkinnedMeshRenderer skin, Animator animator, bool left)>();
            foreach (var actor in actors)
            {
                var wardrobe = actor.GetComponent("PerformerWardrobe");
                var segments = (SkinnedMeshRenderer[])wardrobe.GetType().GetField("segments").GetValue(wardrobe);
                var animator = actor.GetComponent<Animator>();
                animator.speed = 0; // Hold the same gallery pose on both sides of each comparison.
                for (int i = 2; i < 4; i++)
                {
                    var skin = segments[i];
                    skin.shadowCastingMode = ShadowCastingMode.Off; // A cast shadow cannot satisfy the pixel test.
                    arms.Add((skin, animator, i == 2));
                }
            }

            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var oldTarget = camera.targetTexture;
            bool oldEnabled = camera.enabled;
            var copies = new List<(SkinnedMeshRenderer skin, Mesh original, Mesh copy, Mesh smaller)>();
            try
            {
                camera.enabled = false;
                camera.targetTexture = target;
                var initial = new int[arms.Count];
                var failures = new List<string>();
                void Measure(string state)
                {
                    var on = Capture(camera, pixels);
                    for (int i = 0; i < arms.Count; i++)
                    {
                        var (arm, animator, left) = arms[i];
                        string label = $"{animator.name} {(left ? "left" : "right")} {state}";
                        bool hidden = arm.forceRenderingOff;
                        Color32[] off;
                        try
                        {
                            arm.forceRenderingOff = true;
                            off = Capture(camera, pixels);
                        }
                        finally { arm.forceRenderingOff = hidden; }
                        int count = CountArmPixels(camera, animator, left, on, off);
                        int required = Mathf.Max(240, Mathf.CeilToInt(initial[i] * .75f));
                        TestContext.Out.WriteLine($"{label}: {count} changed arm pixels, minimum {required}");
                        if (count < required) failures.Add($"{label}: {count} < {required}");
                        if (state == "normal") initial[i] = count;
                    }
                }
                Measure("normal");
                // Exercise a hot regeneration on disposable copies. Keep the same Mesh
                // and same live renderer while replacing buffers with two different sizes.
                var builder = Type.GetType("CurtainCall.CharacterArt.Editor.FixedPerformerBuilder, Assembly-CSharp-Editor", true);
                var replace = builder.GetMethod("ReplaceLoadedMesh", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(replace, Is.Not.Null);
                foreach (var (arm, animator, _) in arms)
                {
                    var wardrobe = animator.GetComponent("PerformerWardrobe");
                    var segments = (SkinnedMeshRenderer[])wardrobe.GetType().GetField("segments").GetValue(wardrobe);
                    var original = arm.sharedMesh;
                    var different = segments.Select(s => s.sharedMesh).First(m => m.vertexCount != original.vertexCount);
                    var copy = Object.Instantiate(original);
                    copies.Add((arm, original, copy, different));
                    arm.sharedMesh = copy;
                }
                Capture(camera, pixels); // Allocate native buffers on the handles that will be reused.
                foreach (var c in copies)
                {
                    replace.Invoke(null, new object[] { c.copy, c.smaller, new[] { c.skin } });
                    Assert.That(c.copy.vertexCount, Is.EqualTo(c.smaller.vertexCount));
                }
                Capture(camera, pixels);
                yield return null;
                foreach (var c in copies)
                {
                    replace.Invoke(null, new object[] { c.copy, c.original, new[] { c.skin } });
                    Assert.That(c.skin.sharedMesh, Is.SameAs(c.copy));
                    Assert.That(c.copy.vertexCount, Is.EqualTo(c.original.vertexCount));
                }
                yield return null;
                Measure("hot rebuild");
                foreach (var actor in actors) ChangeLoss(actor, false);
                Assert.That(arms.All(a => !a.skin.enabled), Is.True, "Both attached arm renderers must actually be cut");
                Capture(camera, pixels); // Submit the fully cut state before restoring the same renderers.
                yield return null;
                foreach (var actor in actors) ChangeLoss(actor, true);
                yield return null;
                Measure("restored");
                Assert.That(failures, Is.Empty, string.Join("\n", failures));
            }
            finally
            {
                foreach (var c in copies)
                {
                    c.skin.sharedMesh = c.original;
                    Object.Destroy(c.copy);
                }
                camera.targetTexture = oldTarget;
                camera.enabled = oldEnabled;
                Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        static void ChangeLoss(GameObject actor, bool restore)
        {
            // The same HumanoidModel.Apply entry point used by the gallery controls.
            var model = actor.GetComponent("HumanoidModel");
            var apply = model.GetType().GetMethod("Apply");
            var part = apply.GetParameters()[0].ParameterType;
            object fullLoss = Enum.Parse(part, "LeftLeg, RightLeg, LeftArm, RightArm");
            object intact = Enum.ToObject(part, 0);
            apply.Invoke(model, new[] { restore ? fullLoss : intact, restore ? intact : fullLoss, (object)false, null });
        }

        static Color32[] Capture(Camera camera, Texture2D pixels)
        {
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = camera.targetTexture;
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                return pixels.GetPixels32();
            }
            finally { RenderTexture.active = previous; }
        }

        static int CountArmPixels(Camera camera, Animator animator, bool left, Color32[] on, Color32[] off)
        {
            var shoulder = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
            var elbow = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
            var hand = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
            var bounds = new Bounds(animator.GetBoneTransform(shoulder).position, Vector3.zero);
            bounds.Encapsulate(animator.GetBoneTransform(elbow).position);
            bounds.Encapsulate(animator.GetBoneTransform(hand).position);
            bounds.Expand(.36f); // Include gloves and sleeves around the projected joint chain.
            // The gallery camera faces along -Z, so opposite AABB corners give the entire ROI.
            var a = camera.WorldToViewportPoint(bounds.min);
            var b = camera.WorldToViewportPoint(bounds.max);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x,b.x)*Width), 0, Width);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x,b.x)*Width), 0, Width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y,b.y)*Height), 0, Height);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y,b.y)*Height), 0, Height);
            int count = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int p = y * Width + x;
                    if (Math.Abs(on[p].r-off[p].r) >= 12 || Math.Abs(on[p].g-off[p].g) >= 12 ||
                        Math.Abs(on[p].b-off[p].b) >= 12) count++;
                }
            return count;
        }
    }
}
#endif
