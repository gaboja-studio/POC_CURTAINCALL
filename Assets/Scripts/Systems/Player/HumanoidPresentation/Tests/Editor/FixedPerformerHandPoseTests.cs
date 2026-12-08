using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.Tests.HumanoidPresentation
{
    public sealed class FixedPerformerHandPoseTests
    {
        [TestCase("Penguin")]
        [TestCase("Seal")]
        [TestCase("Cat")]
        [TestCase("Monkey")]
        [Category("FixedPerformerHands")]
        public void ControllerAndExplicitSampleConstrainBothHandsOnce(string name)
        {
            var preview = new PreviewRenderUtility();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/{name}.prefab");
                Assert.That(prefab, Is.Not.Null, name);
                var actor = preview.InstantiatePrefabInScene(prefab);
                var rig = actor.GetComponent("PerformerFingerRig");
                var sample = rig.GetType().GetMethod("ApplySampledPose");
                var late = rig.GetType().GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                var serialized = new SerializedObject(rig).FindProperty("joints");
                Assert.That(serialized.arraySize, Is.EqualTo(30));
                var hinges = Enumerable.Range(0, 30).Select(i =>
                {
                    var j = serialized.GetArrayElementAtIndex(i);
                    return (bone: (Transform)j.FindPropertyRelative("bone").objectReferenceValue,
                            open: j.FindPropertyRelative("open").quaternionValue);
                }).ToArray();
                var anim = actor.GetComponent<Animator>();
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();
                actor.transform.rotation = Quaternion.Euler(0, 63, 0);
                var transforms = actor.GetComponentsInChildren<Transform>(true);
                foreach (string state in new[] { "Idle", "Walk", "Run", "Crouch", "CrouchWalk", "JumpStart", "JumpLoop", "Fall", "JumpLand" })
                    foreach (float phase in new[] { 0f, .25f, .5f, .75f })
                    {
                        int hash = Animator.StringToHash(state);
                        anim.Play("Base Layer." + state, 0, phase);
                        anim.Update(0);
                        Assert.That(anim.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.EqualTo(hash), state);
                        var rawRot = transforms.Select(b => b.localRotation).ToArray();
                        var rawPos = transforms.Select(b => b.localPosition).ToArray();
                        var rawScale = transforms.Select(b => b.localScale).ToArray();
                        late.Invoke(rig, null);
                        var corrected = transforms.Select(b => b.localRotation).ToArray();
                        var correctedPos = transforms.Select(b => b.position).ToArray();

                        foreach (bool left in new[] { true, false })
                        {
                            Transform Bone(HumanBodyBones l, HumanBodyBones r) => anim.GetBoneTransform(left ? l : r);
                            var wrist = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                            var index = Bone(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal);
                            var little = Bone(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal);
                            var middle = Bone(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                            var thumb = Bone(HumanBodyBones.LeftThumbProximal, HumanBodyBones.RightThumbProximal);
                            var thumbEnd = Bone(HumanBodyBones.LeftThumbDistal, HumanBodyBones.RightThumbDistal);
                            var radial = (index.position - little.position).normalized;
                            var distal = (middle.position - wrist.position).normalized;
                            var pad = Vector3.Cross(radial, distal).normalized * (left ? 1 : -1);
                            string label = $"{name} {state} {phase} {(left ? "left" : "right")}";
                            var hand = hinges.Skip(left ? 0 : 15).Take(15).ToArray();
                            var curls = hand.Select(j => Quaternion.Angle(j.open, j.bone.localRotation)).ToArray();
                            Assert.That(curls.Average(), Is.InRange(15f, 40f), label + " relaxed curl");
                            Assert.That(curls.Skip(3).Min(), Is.GreaterThan(10f), label + " extended finger");
                            Assert.That(curls.Take(3).Max(), Is.LessThan(18f), label + " thumb opposition");
                            if (state is "Idle" or "Walk" or "Run")
                            {
                                Assert.That(Vector3.Dot(pad, actor.transform.right * (left ? 1 : -1)),
                                            Is.GreaterThan(.5f), label + " inward palm");
                                Assert.That(Vector3.Dot((thumbEnd.position - thumb.position).normalized, actor.transform.forward),
                                            Is.GreaterThan(0), label + " forward thumb");
                            }
                            else
                            {
                                var elbow = Bone(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                                Assert.That(Vector3.Angle(wrist.position - elbow.position, distal),
                                            Is.LessThan(55f), label + " wrist folded across forearm");
                            }
                        }
                        // Feed the identical bone sample back through the direct entry with
                        // an unrelated controller state. Five calls also exercise a paused rig.
                        anim.Play("Base Layer.RopeHang", 0, 0);
                        anim.Update(0);
                        Assert.That(anim.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.Not.EqualTo(hash));
                        for (int i = 0; i < transforms.Length; i++)
                        {
                            transforms[i].localRotation = rawRot[i];
                            transforms[i].localPosition = rawPos[i];
                            transforms[i].localScale = rawScale[i];
                        }
                        for (int repeat = 0; repeat < 5; repeat++)
                            sample.Invoke(rig, new object[] { hash });
                        for (int i = 0; i < transforms.Length; i++)
                        {
                            Assert.That(Quaternion.Angle(corrected[i], transforms[i].localRotation),
                                        Is.LessThan(.1f), $"{name} {state} {transforms[i].name} rotation");
                            Assert.That(Vector3.Distance(correctedPos[i], transforms[i].position),
                                        Is.LessThan(.00005f), $"{name} {state} {transforms[i].name} position");
                        }
                    }
            }
            finally { preview.Cleanup(); }
        }
    }
}
