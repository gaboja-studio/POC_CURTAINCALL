#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.Tests.HumanoidPresentation
{
    // The presentation removes its previous world IK alignment during Update. A coroutine
    // reading Transform.position after yield null can therefore miss the visible palm pose.
    [DefaultExecutionOrder(10000)]
    public sealed class CutReactionPoseProbe : MonoBehaviour
    {
        public Action ReadBones;
        public Action AfterPose;
        public Exception CutError { get; private set; }
        public int Frame { get; private set; }
        void LateUpdate()
        {
            ReadBones?.Invoke();
            Frame = Time.frameCount;
            if (AfterPose == null) return;
            var cut = AfterPose;
            AfterPose = null;
            try { cut(); }
            catch (Exception ex) { CutError = ex; }
        }
    }

    [Category("FixedPerformerRegression"), Category("FixedPerformerCutReaction")]
    public sealed class FixedPerformerCutReactionTests
    {
        static readonly bool[] LeftAndRight = { true, false };
        const float Step = 1f / 60f;
        readonly List<GameObject> objects = new();
        float previousCaptureDelta;
        GameObject player;
        Component condition, model;
        Animator animator;
        CutReactionPoseProbe probe;
        Action removePoleRegistration;

        // Runtime types are in Assembly-CSharp, outside this asmdef.
        static Type Runtime(string name) => Type.GetType("CurtainCall." + name + ", Assembly-CSharp", true);
        static object Mask(int bits) => Enum.ToObject(Runtime("Player.BodyPart"), bits);
        static object Call(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method).Invoke(target, args);
        static T Property<T>(object target, string name) => (T)target.GetType().GetProperty(name).GetValue(target);
        Component Part(string name) => player.GetComponent(Runtime("Player." + name));

        GameObject Track(GameObject instance)
        {
            objects.Add(instance);
            return instance;
        }

        static GameObject Cat()
        {
            const string path = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/Cat.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab;
        }

        [SetUp]
        public void SetUp()
        {
            previousCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = Step;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = previousCaptureDelta;
            try { removePoleRegistration?.Invoke(); }
            finally
            {
                removePoleRegistration = null;
                foreach (var instance in objects)
                    if (instance) Object.Destroy(instance);
                objects.Clear();
            }
            yield return null;
        }

        void MountPlayer()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = Vector3.down * .05f;
            floor.transform.localScale = new Vector3(100f, .1f, 100f);
            player = Track(Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),
                Vector3.zero, Quaternion.identity));
            Physics.SyncTransforms();
            ((Behaviour)Part("PlayerController")).enabled = false;
            Call(Part("PlayerBalance"), "SetBalanceActive", false);
            Call(Part("PlayerModelSlot"), "SetModel", Cat());
            condition = Part("PlayerCondition");
            model = Property<Component>(Part("HumanoidPlayerPresentation"), "Model");
            animator = model.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            probe = player.AddComponent<CutReactionPoseProbe>();
        }

        IEnumerator Sustain(string motion, Action checkFrame = null, Func<string> describe = null)
        {
            int consecutive = 0;
            for (int i = 0; i < 240 && consecutive < 18; i++)
            {
                yield return null;
                checkFrame?.Invoke();
                consecutive = animator.GetCurrentAnimatorStateInfo(0).IsName(motion) && !animator.IsInTransition(0)
                    ? consecutive + 1 : 0;
            }
            if (consecutive < 18) Assert.Fail($"Player did not sustain {motion}. {describe?.Invoke()}");
        }

        // Positions in metres relative to the gameplay root let the moving player advance
        // normally between rendered frames. World measurements below retain contact drift.
        static Pose[] ReadPose(Transform root, Transform[] bones)
        {
            var result = new Pose[bones.Length];
            var inverse = Quaternion.Inverse(root.rotation);
            for (int i = 0; i < bones.Length; i++)
                result[i] = new Pose(inverse * (bones[i].position - root.position), inverse * bones[i].rotation);
            return result;
        }

        static void NearPose(Pose[] before, Pose[] after, Transform[] bones, float metres, float degrees, string when)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                Assert.That(Vector3.Distance(before[i].position, after[i].position), Is.LessThan(metres),
                    $"{when}, {bones[i].name} displacement (m)");
                Assert.That(Quaternion.Angle(before[i].rotation, after[i].rotation), Is.LessThan(degrees),
                    $"{when}, {bones[i].name} rotation (degrees)");
            }
        }

        Transform Bone(HumanBodyBones id) => animator.GetBoneTransform(id);

        void Cut(int mask, Transform[] bones)
        {
            var before = ReadPose(player.transform, bones);
            Call(condition, "SetLostParts", Mask(mask));
            Assert.That(Convert.ToInt32(Property<object>(model, "LostParts")), Is.EqualTo(mask));
            Assert.That(Property<int>(model, "PieceCount"), Is.EqualTo(1), "A live edge must detach one piece");
            NearPose(before, ReadPose(player.transform, bones), bones, .008f, 3f, "Inside SetLostParts");
        }

        [UnityTest]
        public IEnumerator WalkingCutCatchesAndRecovers([ValueSource(nameof(LeftAndRight))] bool loseLeft)
            => GroundCut(loseLeft, false);

        [UnityTest]
        public IEnumerator RunningCutCatchesAndRecovers([ValueSource(nameof(LeftAndRight))] bool loseLeft)
            => GroundCut(loseLeft, true);

        IEnumerator GroundCut(bool loseLeft, bool sprint)
        {
            MountPlayer();
            yield return Sustain("Idle");
            var hips = Bone(HumanBodyBones.Hips);
            var spine = Bone(HumanBodyBones.Spine);
            var knee = Bone(loseLeft ? HumanBodyBones.RightLowerLeg : HumanBodyBones.LeftLowerLeg);
            var ankle = Bone(loseLeft ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
            var bones = new[] { hips, spine, knee, ankle };
            float idleAnkleHeight = ankle.position.y;
            float supportSide = Mathf.Sign(Vector3.Dot(ankle.position - hips.position, model.transform.right));
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = Part("PlayerMover");
            input.Mover.GetType().GetProperty("FreeMovement").SetValue(input.Mover, true);
            input.Sprint = sprint;
            string gait = sprint ? "Run" : "Walk";
            Pose[] rendered = null;
            Vector3 worldFoot = default;
            float roll = 0f;
            probe.ReadBones = () =>
            {
                rendered = ReadPose(player.transform, bones);
                worldFoot = ankle.position;
                var axis = model.transform.InverseTransformDirection(spine.position - hips.position);
                roll = supportSide * Mathf.Atan2(-axis.x, axis.y) * Mathf.Rad2Deg;
            };
            yield return Sustain(gait);
            // Fire after the visible intact pose, including the mover's update for this tick.
            probe.AfterPose = () => Cut(loseLeft ? 4 : 8, bones);
            yield return null;
            if (probe.CutError != null) throw probe.CutError;
            Assert.That(probe.AfterPose, Is.Null, "Cut must occur after the intact rendered pose");
            var before = rendered;
            float initialRoll = roll;
            Vector3 catchPoint = worldFoot;
            Vector3 start = player.transform.position;
            int cutFrame = probe.Frame;
            float peak = float.NegativeInfinity, settledPeak = float.NegativeInfinity;
            float catchDrift = 0f;
            var recoveryHeights = new List<float>();
            for (int frame = 1; frame <= 180; frame++)
            {
                yield return null;
                Assert.That(probe.Frame, Is.EqualTo(cutFrame + frame), "One completed LateUpdate per observation");
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(gait), Is.True, gait + " was interrupted");
                if (frame == 1) NearPose(before, rendered, bones, .12f, 22f, "First visible gait frame");
                if (frame <= 30) peak = Mathf.Max(peak, roll);
                // The catch ends sooner at sprint speed as the moving hips pass the support foot.
                if (frame <= 5)
                    catchDrift = Mathf.Max(catchDrift, Vector3.ProjectOnPlane(worldFoot - catchPoint, Vector3.up).magnitude);
                if (frame >= 60)
                {
                    settledPeak = Mathf.Max(settledPeak, roll);
                    recoveryHeights.Add(worldFoot.y);
                }
            }
            Assert.That(Vector3.Distance(start, player.transform.position), Is.GreaterThan(.5f), "Gait needs a moving root");
            TestContext.Out.WriteLine($"{gait}, loss on {(loseLeft ? "left" : "right")}: signed roll {initialRoll:F1}° before, {peak:F1}° peak, {settledPeak:F1}° recovered maximum; catch drift {catchDrift:F3} m");
            Assert.That(settledPeak, Is.GreaterThan(1f), "Recovered torso must show the surviving support side");
            Assert.That(peak, Is.GreaterThan(Mathf.Max(initialRoll, settledPeak) + 2f),
                $"{gait} cut on {(loseLeft ? "left" : "right")}, signed frontal roll before {initialRoll:F1}, peak {peak:F1}, recovered maximum {settledPeak:F1} degrees");
            Assert.That(catchDrift, Is.LessThan(.09f), "Surviving ankle slid horizontally during the catch (m)");
            CheckPlantCycle(recoveryHeights, idleAnkleHeight);
        }

        static void CheckPlantCycle(List<float> heights, float idleHeight)
        {
            float low = Mathf.Min(heights.ToArray());
            Assert.That(low, Is.EqualTo(idleHeight).Within(.07f), "Recovered support ankle height above floor");
            int plantedFrames = 0;
            bool planted = false, lifted = false;
            foreach (float y in heights)
            {
                plantedFrames = y < low + .012f ? plantedFrames + 1 : 0;
                if (lifted && plantedFrames >= 3) return;
                planted |= plantedFrames >= 3;
                lifted |= planted && y > low + .035f;
            }
            Assert.Fail($"Expected plant, lift and replant on the surviving ankle, observed {low:F3} to {Mathf.Max(heights.ToArray()):F3} m");
        }

        [UnityTest]
        public IEnumerator PoleCutSwingsUnderTheOriginalSurvivingPalm([ValueSource(nameof(LeftAndRight))] bool loseLeft)
            => HangCut(loseLeft, false);

        [UnityTest]
        public IEnumerator RopeCutSwingsUnderTheOriginalSurvivingPalm([ValueSource(nameof(LeftAndRight))] bool loseLeft)
            => HangCut(loseLeft, true);

        // Register reserves stable wire IDs and has no public inverse. On a borrowed
        // singleton remove only the fixture's slot and mappings, even if the test fails.
        static void RemoveBorrowedPole(Component system, Component pole, int index)
        {
            if (!system || !ReferenceEquals(Call(system, "Pole", index), pole)) return;
            Call(Call(system, "State", index), "Reset");
            FieldInfo Field(string name) => system.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            var paths = (Dictionary<string, int>)Field("registeredPaths").GetValue(system);
            var localToWire = (Dictionary<int, int>)Field("localToWire").GetValue(system);
            var wireToLocal = (Dictionary<int, int>)Field("wireToLocal").GetValue(system);
            string path = null;
            foreach (var pair in paths)
                if (pair.Value == index) { path = pair.Key; break; }
            if (path != null) paths.Remove(path);
            wireToLocal.Remove(localToWire[index]);
            localToWire.Remove(index);
            var poles = (Array)Field("poles").GetValue(system);
            poles.SetValue(null, index);
            // Later registrations, if any, must keep their indices.
            if (index != poles.Length - 1) return;
            foreach (string name in new[] { "poles", "states" })
            {
                var field = Field(name);
                var slots = (Array)field.GetValue(system);
                var trimmed = Array.CreateInstance(field.FieldType.GetElementType(), index);
                Array.Copy(slots, trimmed, index);
                field.SetValue(system, trimmed);
            }
        }

        IEnumerator HangCut(bool loseLeft, bool onRope)
        {
            MountPlayer();
            var grip = new Vector3(.3f, 2f, .2f);
            var axis = onRope ? Vector3.forward : Vector3.right;
            Action checkPole = null;
            Func<string> describePole = null;
            if (onRope)
                Call(Part("HumanoidPlayerPresentation"), "SetPresentationHangGrip", grip, axis, true);
            else
            {
                var owner = Track(new GameObject("Cut reaction pole fixture"));
                var type = Runtime("HumanCannon.HumanCannonPoleSystem");
                var system = (Component)type.GetMethod("Ensure").Invoke(null, new object[] { owner });
                var mover = Part("PlayerMover");
                mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
                mover.GetType().GetProperty("Simulated").SetValue(mover, false);
                // On its first Update the pole service attaches to the session. Its initial
                // Offline notification replaces every seat runtime, including occupied seats.
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That(type.GetProperty("Current").GetValue(null), Is.SameAs(system));
                var sessionField = type.GetField("session", BindingFlags.Instance | BindingFlags.NonPublic);
                var sessionInstance = Runtime("Network.Session.NetworkSessionManager").GetProperty("Instance");
                Assert.That(sessionField.GetValue(system), Is.SameAs(sessionInstance.GetValue(null)),
                    $"Pole service in {system.gameObject.scene.name} has not completed session binding");
                var bar = new GameObject("Pole " + owner.GetInstanceID());
                bar.transform.SetParent(owner.transform, false);
                bar.transform.position = Vector3.up * 2.55f;
                var pole = bar.AddComponent(Runtime("HumanCannon.HumanCannonPole"));
                int index = (int)Call(system, "Register", pole);
                if (!system.transform.IsChildOf(owner.transform))
                    removePoleRegistration = () => RemoveBorrowedPole(system, pole, index);
                var seat = Call(system, "State", index);
                var network = player.GetComponent(Runtime("Network.PlayerSync.NetworkPlayer"));
                ulong actor = Property<ulong>(network, "OwnerClientId");
                var presentation = Part("HumanoidPlayerPresentation");
                int grabFrame = Time.frameCount;
                describePole = () =>
                {
                    var current = (Component)type.GetProperty("Current").GetValue(null);
                    var session = (Component)sessionInstance.GetValue(null);
                    var held = system ? Call(system, "HeldBy", actor) : null;
                    var liveSeat = system && ((Behaviour)system).isActiveAndEnabled && index < Property<int>(system, "PoleCount")
                        ? Call(system, "State", index) : null;
                    var state = animator.GetCurrentAnimatorStateInfo(0);
                    return $"frame +{Time.frameCount - grabFrame}, active scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, " +
                        $"player {player.scene.name}, pole {(pole ? pole.gameObject.scene.name : "destroyed")}, service current={current == system}, " +
                        $"session={(session ? Property<object>(session, "ConnectionState") : null)}, actor={actor}/{Property<ulong>(network, "OwnerClientId")}, " +
                        $"player state={Property<object>(network, "State")}, expected slot={index}, HeldBy={held}, seat replaced={!ReferenceEquals(seat, liveSeat)}, " +
                        $"occupant={liveSeat?.GetType().GetProperty("Occupant").GetValue(liveSeat)}, revision={liveSeat?.GetType().GetProperty("Revision").GetValue(liveSeat)}, " +
                        $"IsHanging={Property<bool>(presentation, "IsHanging")}, motion={Property<string>(model, "Motion")}, " +
                        $"animator hash={state.shortNameHash}, next={animator.GetNextAnimatorStateInfo(0).shortNameHash}, in transition={animator.IsInTransition(0)}";
                };
                checkPole = () =>
                {
                    if (!system || !ReferenceEquals(type.GetProperty("Current").GetValue(null), system) ||
                        !((Behaviour)system).isActiveAndEnabled || index >= Property<int>(system, "PoleCount") ||
                        !ReferenceEquals(Call(system, "State", index), seat) || (int)Call(system, "HeldBy", actor) != index)
                        Assert.Fail("Pole registration or occupancy changed. " + describePole());
                    if (Time.frameCount == grabFrame + 1) TestContext.Out.WriteLine("First pole update. " + describePole());
                };
                Assert.That(Call(seat, "TryGrab", actor, Property<uint>(seat, "Revision"), Property<double>(system, "Clock"),
                    Property<float>(pole, "HoldSeconds"), false, 0),
                    Is.EqualTo(true), "Could not occupy the test pole. " + describePole());
                checkPole();
                var hangingPosition = system.GetType().GetMethod("HangingPosition", new[] { typeof(int), typeof(ulong) });
                player.transform.SetPositionAndRotation((Vector3)hangingPosition.Invoke(system, new object[] { index, actor }),
                    (Quaternion)Call(system, "RiderRotation", index, actor));
                Physics.SyncTransforms();
                axis = player.transform.right;
                grip = player.transform.position + Vector3.up * Property<float>(pole, "HangLength");
            }
            var hips = Bone(HumanBodyBones.Hips);
            var spine = Bone(HumanBodyBones.Spine);
            var elbow = Bone(loseLeft ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            var hand = Bone(loseLeft ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var finger = Bone(loseLeft ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            var bones = new[] { hips, spine, elbow, hand };
            Pose[] rendered = null;
            Vector3 palm = default;
            float offset = 0f;
            probe.ReadBones = () =>
            {
                rendered = ReadPose(player.transform, bones);
                palm = Vector3.Lerp(hand.position, finger.position, .7f);
                offset = Vector3.Dot(hips.position - palm, axis);
            };
            string motion = onRope ? "RopeHang" : "Hanging";
            yield return Sustain(motion, checkPole, describePole);
            Assert.That(Property<bool>(Part("HumanoidPlayerPresentation"), "IsHanging"), Is.True);
            probe.AfterPose = () => Cut(loseLeft ? 1 : 2, bones);
            yield return null;
            if (probe.CutError != null) throw probe.CutError;
            Assert.That(probe.AfterPose, Is.Null, "Cut must occur after the intact two-hand IK solve");
            Vector3 anchor = palm;
            Assert.That(Vector3.ProjectOnPlane(anchor - grip, axis).magnitude, Is.LessThan(.12f),
                "Pre-cut palm must actually be on the support");
            Assert.That(Mathf.Abs(Vector3.Dot(anchor - grip, axis)), Is.GreaterThan(.08f),
                "Two-handed grip must start clear of the support centre");
            var before = rendered;
            float initialOffset = offset;
            float drift = 0f;
            var sway = new List<float>();
            for (int frame = 1; frame <= 72; frame++)
            {
                yield return null;
                checkPole?.Invoke();
                if (frame == 1) NearPose(before, rendered, bones, .075f, 18f, "First visible hang frame");
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(motion), Is.True);
                drift = Mathf.Max(drift, Vector3.Distance(anchor, palm));
                sway.Add(offset);
            }
            Assert.That(drift, Is.LessThan(.035f), "Surviving palm moved from its own pre-cut world contact (m)");
            // Travel beyond the settled one-hand position and come back. A simple slide
            // from two hands to one, or ordinary pole sway about the bar axis, cannot pass.
            float settleMin = float.PositiveInfinity, settleMax = float.NegativeInfinity;
            for (int i = sway.Count - 12; i < sway.Count; i++)
            {
                settleMin = Mathf.Min(settleMin, sway[i]);
                settleMax = Mathf.Max(settleMax, sway[i]);
            }
            float overshoot = 0f;
            foreach (float x in sway)
                overshoot = Mathf.Max(overshoot, x - Mathf.Max(initialOffset, settleMax), Mathf.Min(initialOffset, settleMin) - x);
            TestContext.Out.WriteLine($"{motion}, loss on {(loseLeft ? "left" : "right")}: palm drift {drift:F3} m, lateral overshoot {overshoot:F3} m");
            Assert.That(overshoot, Is.GreaterThan(.015f), "Lateral hip swing beyond recovered position (m)");
        }

        Component MovingModel(int slot, int initialMask)
        {
            var actor = Track(Object.Instantiate(Cat(), Vector3.right * (slot * 4f), Quaternion.identity));
            var view = actor.GetComponent(Runtime("Player.HumanoidModel"));
            Call(view, "Apply", Mask(0), Mask(initialMask), false, null);
            var anim = actor.GetComponent<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.Play("Walk", 0, .24f);
            anim.Update(0f);
            return view;
        }

        static Pose[] ModelPose(Component view)
        {
            var anim = view.GetComponent<Animator>();
            return ReadPose(view.transform, new[] { anim.GetBoneTransform(HumanBodyBones.Hips),
                anim.GetBoneTransform(HumanBodyBones.Spine), anim.GetBoneTransform(HumanBodyBones.LeftFoot),
                anim.GetBoneTransform(HumanBodyBones.RightFoot) });
        }

        static void SameModelPose(Component actual, Component reference, string reason)
        {
            var a = ModelPose(actual);
            var b = ModelPose(reference);
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(Vector3.Distance(a[i].position, b[i].position), Is.LessThan(.008f), reason + " position " + i);
                Assert.That(Quaternion.Angle(a[i].rotation, b[i].rotation), Is.LessThan(2f), reason + " rotation " + i);
            }
        }

        [UnityTest]
        public IEnumerator SnapshotDuplicateRepairAndRecutUseOnlyNewLossEdges()
        {
            var actual = MovingModel(0, 0);
            var reference = MovingModel(1, 4);
            var healthy = MovingModel(2, 0);
            for (int i = 0; i < 60; i++) yield return null;
            void Apply(Component view, int from, int to, bool spawn) => Call(view, "Apply", Mask(from), Mask(to), spawn, null);
            Apply(actual, 0, 4, false);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                SameModelPose(actual, reference, "Snapshot must immediately match established loss");
            }
            Assert.That(Property<int>(actual, "PieceCount"), Is.Zero);
            Apply(actual, 4, 0, true);
            Apply(reference, 4, 0, true);
            yield return null;
            SameModelPose(actual, healthy, "Repair after snapshot");
            Apply(actual, 0, 8, true);
            Apply(reference, 0, 8, true);
            var firstPiece = (Rigidbody)Call(actual, "GetPieceBody", 1);
            Assert.That(firstPiece, Is.Not.Null);
            for (int i = 0; i < 8; i++) yield return null;
            Apply(actual, 8, 8, true);
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                SameModelPose(actual, reference, "Repeated mask must preserve the reaction already in flight");
            }
            Assert.That(Call(actual, "GetPieceBody", 1), Is.SameAs(firstPiece));
            Assert.That(Property<int>(actual, "PieceCount"), Is.EqualTo(1));
            Apply(actual, 8, 0, true);
            Assert.That(Property<int>(actual, "PieceCount"), Is.Zero);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                SameModelPose(actual, healthy, "Repair during recoil must clear the previous reaction");
            }
            Apply(actual, 0, 8, true);
            var secondPiece = (Rigidbody)Call(actual, "GetPieceBody", 1);
            Assert.That(secondPiece, Is.Not.Null);
            Assert.That(secondPiece, Is.Not.SameAs(firstPiece));
            yield return null;
            Apply(actual, 8, 12, true);
            Assert.That(Convert.ToInt32(Property<object>(actual, "LostParts")), Is.EqualTo(12));
            Assert.That(Property<int>(actual, "PieceCount"), Is.EqualTo(2));
            yield return null;
            Assert.That(actual.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Crawl"), Is.True);
        }
    }
}
#endif
