using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace CurtainCall.Tests.HumanoidPresentation
{
    [DefaultExecutionOrder(-40)]
    public sealed class HumanoidMovementTestInput : MonoBehaviour
    {
        public Component Mover;
        public bool Sprint;
        public bool Crouch;
        public float Forward = 1f;
        void Update()
        {
            if (Mover == null) return;
            var type = Mover.GetType();
            type.GetMethod("SetMoveInput", new[] { typeof(float), typeof(float) }).Invoke(Mover, new object[] { 0f, Forward });
            type.GetMethod("SetLocomotionInput").Invoke(Mover, new object[] { Sprint, Crouch });
        }
    }

    public sealed class HumanoidPlayerTests
    {
        readonly List<GameObject> objects = new();
        bool previousBackground;
        static Type TypeFor(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        static Component Part(GameObject player, string name) => player.GetComponent(TypeFor("CurtainCall.Player." + name));
        static object Get(object target, string name) => target.GetType().GetProperty(name).GetValue(target);
        // 오버로드(예: RequestItemMotion 2/3인자)는 인자 수로 고른다.
        static object Call(object target, string name, params object[] args) => target.GetType().GetMethods()
            .First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);
        static Component Model(GameObject player) => (Component)Get(Part(player, "HumanoidPlayerPresentation"), "Model");
        static int TintSlot(Component model)
        {
            var slots = (int[])model.GetType().GetField("PlayerTintMaterialSlots").GetValue(model);
            return slots != null && slots.Length > 0 ? slots[0] : 0;
        }
        static void Mask(GameObject player, int mask)
        {
            Call(Part(player, "PlayerCondition"), "SetLostParts", Enum.ToObject(TypeFor("CurtainCall.Player.BodyPart"), mask));
        }
        GameObject Player(bool useRabbit = false)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/Characters/Players/Player");
            Assert.That(prefab, Is.Not.Null);
            var player = Object.Instantiate(prefab, new Vector3(objects.Count * 4f, 0, 0), Quaternion.identity);
            if (useRabbit)
                Call(Part(player, "PlayerModelSlot"), "SetModel", Resources.Load<GameObject>("Prefabs/Characters/Players/Models/Rabbit/Rabbit"));
            objects.Add(player);
            var input = player.GetComponent(TypeFor("CurtainCall.Player.PlayerController")) as Behaviour;
            if (input != null) input.enabled = false;
            Call(Part(player, "PlayerBalance"), "SetBalanceActive", false);
            return player;
        }
        // 의상 상태 검사가 이 PC의 혈흔 표시 설정에 흔들리지 않게 켠 상태로 고정하고 끝나면 되돌린다.
        static PropertyInfo ShowBloodSetting => TypeFor("CurtainCall.StartLobby.ClientSettings").GetProperty("ShowBloodEffect");
        bool previousShowBlood;
        [SetUp]
        public void Setup()
        {
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            previousShowBlood = (bool)ShowBloodSetting.GetValue(null);
            ShowBloodSetting.SetValue(null, true);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0, -.05f, 0);
            floor.transform.localScale = new Vector3(100, .1f, 100);
            objects.Add(floor);
        }
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var target in objects) if (target != null) Object.Destroy(target);
            objects.Clear();
            yield return null;
            Application.runInBackground = previousBackground;
            ShowBloodSetting.SetValue(null, previousShowBlood);
        }

        [UnityTest, Category("CommonMotionRegression")]
        public IEnumerator StoppingAfterALeglessLandingDoesNotReplayTheLanding()
        {
            var player = Player();
            yield return null;
            Mask(player, 12);
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var driver = player.AddComponent<HumanoidMovementTestInput>();
            driver.Mover = mover;
            yield return new WaitForSeconds(.3f);
            Call(mover, "RequestJump");
            yield return null; yield return null;
            Assert.IsTrue((bool)Get(mover, "IsAirborne"));
            float deadline = Time.time + 3f;
            while ((bool)Get(mover, "IsAirborne") && Time.time < deadline) yield return null;
            Assert.IsFalse((bool)Get(mover, "IsAirborne"));
            yield return new WaitForSeconds(.3f);
            driver.enabled = false;
            yield return null; yield return null;
            Assert.That((string)Get(Model(player), "Motion"), Does.StartWith("ItemCrawl"),
                "Stopping long after landing must not replay an old landing pose.");
        }

        [UnityTest]
        public IEnumerator InteractionPoliciesControlMovementInterruptionsAndUpperBodyLayer()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var presentationSettings = Get(settings, "Presentation");
            var policy = presentationSettings.GetType().GetMethod("InteractionPolicy").Invoke(presentationSettings, new object[] { 4 });
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var movement = policy.GetType().GetField("allowMovement", flags);
            var interrupt = policy.GetType().GetField("allowInterrupt", flags);
            bool oldMovement = (bool)movement.GetValue(policy), oldInterrupt = (bool)interrupt.GetValue(policy);
            try
            {
                movement.SetValue(policy, false); interrupt.SetValue(policy, false);
                var player = Player();
                yield return null;
                var view = Part(player, "HumanoidPlayerPresentation");
                Call(view, "RequestItemMotion", 4, player.transform.position + player.transform.forward);
                Assert.That((bool)Get(view, "InteractionMovementLocked"), Is.True);
                Assert.That((bool)Get(view, "InteractionActionLocked"), Is.True);
                Call(view, "RequestItemMotion", 0, player.transform.position + player.transform.forward);
                Assert.That((string)Get(view, "ItemMotion"), Is.EqualTo("ItemManipulate"));

                interrupt.SetValue(policy, true);
                movement.SetValue(policy, true);
                Call(view, "RequestItemMotion", 4, player.transform.position + player.transform.forward * 3f);
                Assert.That((bool)Get(view, "InteractionMovementLocked"), Is.False);
                Assert.That((bool)Get(view, "InteractionActionLocked"), Is.False);
                var driver = player.AddComponent<HumanoidMovementTestInput>();
                driver.Mover = Part(player, "PlayerMover");
                yield return null;
                yield return null;
                var animator = (Animator)Model(player).GetType().GetField("Animator").GetValue(Model(player));
                int layer = animator.GetLayerIndex("ItemRightHand");
                Assert.That(layer, Is.GreaterThanOrEqualTo(0));
                Assert.That(animator.GetLayerWeight(layer), Is.EqualTo(1f));
                Assert.That(animator.GetCurrentAnimatorStateInfo(layer).IsName("ItemManipulate"), Is.True);
                Assert.That((bool)Get(Part(player, "PlayerMover"), "IsMoving"), Is.True);
            }
            finally { movement.SetValue(policy, oldMovement); interrupt.SetValue(policy, oldInterrupt); }
        }

        // 2026-11-02: holding a key froze torso and both arms in ItemHold, so the rigid
        // arms bobbed with each walk-cycle hip drop. Only the right arm may hold.
        [UnityTest]
        public IEnumerator HeldKeyKeepsLocomotionTorsoAndLeftArmSwing()
        {
            var player = Player();
            var carryType = TypeFor("CurtainCall.WaitingRoom.PropCarry");
            var carry = carryType.GetProperty("Instance").GetValue(null) as Component;
            if (carry == null) { var go = new GameObject("Carry"); objects.Add(go); carry = go.AddComponent(carryType); }
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var held = (IDictionary)carryType.GetField("receivedHeld", flags).GetValue(carry);
            var selected = (IDictionary<ulong, int>)carryType.GetField("selected", flags).GetValue(carry);
            var itemType = TypeFor("CurtainCall.WaitingRoom.PropItem");
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            list.Add(Activator.CreateInstance(itemType, 777, "route-key", "열쇠 1", -1));
            held[0UL] = list; selected[0UL] = 777;
            try
            {
                var driver = player.AddComponent<HumanoidMovementTestInput>();
                driver.Mover = Part(player, "PlayerMover");
                for (int i = 0; i < 60; i++) yield return null;
                var animator = (Animator)Model(player).GetType().GetField("Animator").GetValue(Model(player));
                int upper = animator.GetLayerIndex("ItemRightHand"), arm = animator.GetLayerIndex("ItemRightArm");
                Assert.That(arm, Is.GreaterThanOrEqualTo(0));
                Assert.That(animator.GetLayerWeight(arm), Is.EqualTo(1f));
                Assert.That(animator.GetLayerWeight(upper), Is.EqualTo(0f));
                Assert.That(animator.GetCurrentAnimatorStateInfo(arm).IsName("ItemHold"), Is.True);
                var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < 90; i++)
                {
                    yield return null;
                    float z = player.transform.InverseTransformPoint(left.position).z;
                    min = Mathf.Min(min, z); max = Mathf.Max(max, z);
                }
                // Walk swing is ~0.48m; the frozen hold pose left it at ~0.02m.
                Assert.That(max - min, Is.GreaterThan(.2f));
            }
            finally { held.Clear(); selected.Clear(); }
        }

        [UnityTest]
        public IEnumerator HeldKeySurvivesSceneUnloadWithoutRestartingHoldPose()
        {
            var carryType = TypeFor("CurtainCall.WaitingRoom.PropCarry");
            var carry = carryType.GetProperty("Instance").GetValue(null) as Component;
            if (carry == null) { var go = new GameObject("Carry"); objects.Add(go); carry = go.AddComponent(carryType); }
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var held = (IDictionary)carryType.GetField("receivedHeld", flags).GetValue(carry);
            var selected = (IDictionary<ulong, int>)carryType.GetField("selected", flags).GetValue(carry);
            var itemType = TypeFor("CurtainCall.WaitingRoom.PropItem");
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            list.Add(Activator.CreateInstance(itemType, 778, "route-key", "열쇠 1", -1));
            held[0UL] = list; selected[0UL] = 778;
            var original = SceneManager.GetActiveScene();
            var source = SceneManager.CreateScene("HeldKeyDeparture");
            try
            {
                SceneManager.SetActiveScene(source);
                var player = Player();
                Object.DontDestroyOnLoad(player);
                yield return new WaitForSeconds(1f);
                var view = Part(player, "HumanoidPlayerPresentation");
                var visual = (GameObject)Get(view, "HeldItemVisual");
                Assert.IsNotNull(visual);
                var animator = (Animator)Model(player).GetType().GetField("Animator").GetValue(Model(player));
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                int arm = animator.GetLayerIndex("ItemRightArm");
                SceneManager.SetActiveScene(original);
                yield return SceneManager.UnloadSceneAsync(source);
                yield return null;
                Assert.IsTrue(visual != null, "플레이어와 함께 열쇠 표시도 씬 언로드를 견뎌야 한다");
                Assert.AreSame(visual, Get(view, "HeldItemVisual"));
                Assert.AreEqual(player.scene, visual.scene);
                Assert.IsTrue(visual.transform.IsChildOf(player.transform));
                float previousTime = animator.GetCurrentAnimatorStateInfo(arm).normalizedTime;
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Quaternion previous = hand.localRotation;
                float largestStep = 0;
                for (int i = 0; i < 45; i++)
                {
                    yield return null;
                    var state = animator.GetCurrentAnimatorStateInfo(arm);
                    Assert.IsTrue(state.IsName("ItemHold"));
                    Assert.GreaterOrEqual(state.normalizedTime, previousTime, "쥠 동작을 매 프레임 다시 시작하지 않는다");
                    Assert.AreEqual(1f, animator.GetLayerWeight(arm));
                    largestStep = Mathf.Max(largestStep, Quaternion.Angle(previous, hand.localRotation));
                    previous = hand.localRotation; previousTime = state.normalizedTime;
                }
                Assert.Less(largestStep, 5f, "정지한 쥠 자세의 손목이 급격히 튀지 않는다");
                Object.Destroy(visual);
                yield return null;
                yield return null;
                var recovered = (GameObject)Get(view, "HeldItemVisual");
                Assert.IsTrue(recovered != null, "선택한 기물이 같아도 유실된 표시는 복구한다");
                Assert.IsTrue(recovered.transform.IsChildOf(player.transform));
                var recoveredState = animator.GetCurrentAnimatorStateInfo(arm);
                Assert.IsTrue(recoveredState.IsName("ItemHold"));
                Assert.GreaterOrEqual(recoveredState.normalizedTime, previousTime, "표시 복구는 꺼내기 동작을 재시작하지 않는다");
                animator.Rebind();
                animator.Update(0);
                yield return null;
                yield return null;
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(arm).IsName("ItemHold"),
                    "Animator가 초기화되어도 캐시한 이름 대신 실제 쥠 상태를 복구해야 한다");
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                if (source.isLoaded) SceneManager.UnloadSceneAsync(source);
                held.Clear(); selected.Clear();
            }
        }

        [UnityTest]
        public IEnumerator MovingPickupDoesNotAimBonesAtWorldTarget()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var presentationSettings = Get(settings, "Presentation");
            var policy = presentationSettings.GetType().GetMethod("InteractionPolicy").Invoke(presentationSettings, new object[] { 4 });
            var movement = policy.GetType().GetField("allowMovement", BindingFlags.Instance | BindingFlags.NonPublic);
            bool previous = (bool)movement.GetValue(policy);
            try
            {
                movement.SetValue(policy, true);
                var a = Player(); var b = Player();
                yield return null;
                foreach (var player in new[] { a, b })
                {
                    var driver = player.AddComponent<HumanoidMovementTestInput>();
                    driver.Mover = Part(player, "PlayerMover");
                }
                Call(Part(a, "HumanoidPlayerPresentation"), "RequestItemMotion", 4, a.transform.position + Vector3.up * 3f + Vector3.left * 3f);
                Call(Part(b, "HumanoidPlayerPresentation"), "RequestItemMotion", 4, b.transform.position + Vector3.down * 2f + Vector3.right * 3f);
                yield return null;
                yield return new WaitForSeconds(.25f);
                var aa = (Animator)Model(a).GetType().GetField("Animator").GetValue(Model(a));
                var ba = (Animator)Model(b).GetType().GetField("Animator").GetValue(Model(b));
                foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand })
                    Assert.That(Quaternion.Angle(aa.GetBoneTransform(bone).localRotation, ba.GetBoneTransform(bone).localRotation), Is.LessThan(.1f), bone.ToString());
            }
            finally { movement.SetValue(policy, previous); }
        }

        [UnityTest]
        public IEnumerator StationaryInteractionsDoNotTurnBonesTowardWorldTarget()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var policies = Get(settings, "Presentation");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var changed = new List<(object policy, FieldInfo movement, bool oldMovement, FieldInfo interrupt, bool oldInterrupt)>();
            try
            {
                foreach (int kind in new[] { 1, 2, 4 })
                {
                    var policy = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { kind });
                    var movement = policy.GetType().GetField("allowMovement", flags);
                    var interrupt = policy.GetType().GetField("allowInterrupt", flags);
                    changed.Add((policy, movement, (bool)movement.GetValue(policy), interrupt, (bool)interrupt.GetValue(policy)));
                    movement.SetValue(policy, false); interrupt.SetValue(policy, true);
                }
                var a = Player(); var b = Player();
                yield return null;
                foreach (int kind in new[] { 1, 2, 4 })
                {
                    Call(Part(a, "HumanoidPlayerPresentation"), "RequestItemMotion", kind, a.transform.position + Vector3.up * 3f + Vector3.left * 3f);
                    Call(Part(b, "HumanoidPlayerPresentation"), "RequestItemMotion", kind, b.transform.position + Vector3.down * 2f + Vector3.right * 3f);
                    yield return null;
                    yield return new WaitForSeconds(.25f);
                    var aa = (Animator)Model(a).GetType().GetField("Animator").GetValue(Model(a));
                    var ba = (Animator)Model(b).GetType().GetField("Animator").GetValue(Model(b));
                    foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand })
                        Assert.That(Quaternion.Angle(aa.GetBoneTransform(bone).localRotation, ba.GetBoneTransform(bone).localRotation), Is.LessThan(.1f), $"kind={kind}, bone={bone}");
                }
            }
            finally
            {
                foreach (var entry in changed)
                { entry.movement.SetValue(entry.policy, entry.oldMovement); entry.interrupt.SetValue(entry.policy, entry.oldInterrupt); }
            }
        }

        /// <summary>열쇠 줍기는 줍기(4) 동작을 재생하고 이동·스킵 허용은 열쇠(3) 설정을 따른다. 이전에는 조작(1) 설정이었다.</summary>
        [Test]
        public void KeyPickupPlaysPickupAndFollowsKeyPolicy()
        {
            var reach = TypeFor("CurtainCall.WaitingRoom.ShopReach");
            var gateType = TypeFor("CurtainCall.WaitingRoom.ExplorationGate");
            var go = new GameObject("Key pickup motion test");
            go.SetActive(false);
            try
            {
                var key = go.AddComponent(gateType);
                gateType.GetMethod("ConfigureRoute").Invoke(key, new object[] { "structure-a:key-1", null, null });
                Assert.That(reach.GetMethod("MotionKind").Invoke(null, new object[] { key }), Is.EqualTo(4));
                Assert.That(reach.GetMethod("PolicyKind").Invoke(null, new object[] { key }), Is.EqualTo(3));
                var child = new GameObject("Open gate motion test");
                child.transform.SetParent(go.transform);
                var other = child.AddComponent(gateType);
                gateType.GetMethod("ConfigureRoute").Invoke(other, new object[] { "structure-a:motion-test-door", null, null });
                Assert.That(reach.GetMethod("MotionKind").Invoke(null, new object[] { other }), Is.EqualTo(1));
                Assert.That(reach.GetMethod("PolicyKind").Invoke(null, new object[] { other }), Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator PolicyKindDecidesMovementLockSeparatelyFromMotion()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var policies = Get(settings, "Presentation");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var key = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { 3 });
            var pickup = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { 4 });
            var movement = key.GetType().GetField("allowMovement", flags);
            var interrupt = key.GetType().GetField("allowInterrupt", flags);
            bool keyMove = (bool)movement.GetValue(key), pickupMove = (bool)movement.GetValue(pickup);
            bool keySkip = (bool)interrupt.GetValue(key), pickupSkip = (bool)interrupt.GetValue(pickup);
            try
            {
                interrupt.SetValue(key, true); interrupt.SetValue(pickup, true);
                var player = Player();
                yield return null;
                var view = Part(player, "HumanoidPlayerPresentation");
                var request = view.GetType().GetMethod("RequestItemMotion", new[] { typeof(int), typeof(Vector3), typeof(int) });
                movement.SetValue(key, true); movement.SetValue(pickup, false);
                request.Invoke(view, new object[] { 4, player.transform.position + player.transform.forward, 3 });
                Assert.That(Get(view, "InteractionMovementLocked"), Is.False, "key policy allows movement");
                Assert.That(Get(view, "ItemMotion"), Is.EqualTo("ItemManipulate"), "pickup motion still plays");
                yield return null;
                movement.SetValue(key, false); movement.SetValue(pickup, true);
                request.Invoke(view, new object[] { 4, player.transform.position + player.transform.forward, 3 });
                Assert.That(Get(view, "InteractionMovementLocked"), Is.True, "key policy blocks movement");
            }
            finally
            {
                movement.SetValue(key, keyMove); movement.SetValue(pickup, pickupMove);
                interrupt.SetValue(key, keySkip); interrupt.SetValue(pickup, pickupSkip);
            }
        }

        [UnityTest]
        public IEnumerator ReceivedPickupUsesSendersMovementPolicy()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var policies = Get(settings, "Presentation");
            var policy = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { 4 });
            var movement = policy.GetType().GetField("allowMovement", BindingFlags.Instance | BindingFlags.NonPublic);
            bool previous = (bool)movement.GetValue(policy);
            try
            {
                movement.SetValue(policy, false);
                var player = Player();
                yield return null;
                var view = Part(player, "HumanoidPlayerPresentation");
                Call(view, "ReceiveItemMotion", 4, player.transform.position + player.transform.forward, true);
                yield return null;
                yield return null;
                var animator = (Animator)Model(player).GetType().GetField("Animator").GetValue(Model(player));
                int layer = animator.GetLayerIndex("ItemRightHand");
                Assert.That(animator.GetLayerWeight(layer), Is.EqualTo(1f), "remote pose follows the sender even when local policy differs");
                Assert.That(animator.GetCurrentAnimatorStateInfo(layer).IsName("ItemManipulate"), Is.True);
            }
            finally { movement.SetValue(policy, previous); }
        }

        [UnityTest]
        public IEnumerator ActualPrefabCutsAllLimbsAndRestoresWithoutLegacyPieces()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            Assert.That(view, Is.Not.Null);
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            Assert.That(animator.applyRootMotion, Is.False);
            var legacy = player.GetComponent(TypeFor("CurtainCall.Damage.LimbDismemberment"));
            foreach (int stage in Enumerable.Range(1, 4))
            {
                int mask = new[] { 0, 4, 12, 13, 15 }[stage];
                Mask(player, mask);
                Assert.That((int)Get(view, "Stage"), Is.EqualTo(stage));
                Assert.That((int)Get(view, "PieceCount"), Is.EqualTo(stage));
                var rb = (Rigidbody)Call(view, "GetPieceBody", stage - 1);
                Assert.That(rb, Is.Not.Null);
                Assert.That(rb.GetComponentInChildren<SkinnedMeshRenderer>(), Is.Not.Null);
                Assert.That(rb.GetComponentsInChildren<CharacterJoint>().Length, Is.EqualTo(1));
                Assert.That(rb.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(2));
                Assert.That(rb.useGravity, Is.True);
                Assert.That(rb.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.vertexCount, Is.GreaterThan(0));
                Assert.That((int)Get(legacy, "PieceCount"), Is.Zero);
                Vector3 start = rb.position;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(start, rb.position), Is.GreaterThan(.001f));
            }
            // 사망으로 분리된 모델도 기존 래그돌 복구 경로를 사용한다.
            Call(Part(player, "PlayerRagdoll"), "Restore");
            Mask(player, 0);
            yield return null;
            view = Model(player);
            Assert.That((int)Get(view, "Stage"), Is.Zero);
            Assert.That((int)Get(view, "PieceCount"), Is.Zero);
        }

        [UnityTest]
        public IEnumerator DetachedLimbsKeepCutSurfaceAndBendTheirRenderedSkinImmediately()
        {
            var player = Player();
            player.transform.position += Vector3.up * 10f;
            yield return null;
            var view = Model(player);
            var limbs = (SkinnedMeshRenderer[])view.GetType().GetField("Limbs").GetValue(view);
            for (int index = 0; index < 4; index++)
            {
                var before = new Mesh();
                var after = new Mesh();
                try
                {
                    limbs[index].BakeMesh(before);
                    var expected = before.vertices.Select(v => limbs[index].transform.TransformPoint(v)).ToArray();
                    Mask(player, new[] { 4, 12, 13, 15 }[index]);
                    var root = (Rigidbody)Call(view, "GetPieceBody", index);
                    var renderer = root.GetComponentInChildren<SkinnedMeshRenderer>();
                    Assert.That(renderer, Is.Not.Null);
                    Assert.That(renderer.sharedMesh.subMeshCount, Is.EqualTo(limbs[index].sharedMesh.subMeshCount));
                    renderer.BakeMesh(after);
                    var initial = after.vertices;
                    for (int i = 0; i < initial.Length; i++)
                        Assert.That(Vector3.Distance(renderer.transform.TransformPoint(initial[i]), expected[i]), Is.LessThan(.003f), $"절단 순간의 위치·캡을 유지해야 한다(부위{index}, 정점{i}).");
                    foreach (var bone in renderer.bones)
                        Assert.That(bone.IsChildOf(root.transform) || bone == root.transform, Is.True, "살아 있는 원본 뼈를 참조하면 안 된다.");
                    var lower = root.GetComponentInChildren<CharacterJoint>();
                    Quaternion held = Quaternion.Inverse(root.rotation) * lower.transform.rotation;
                    foreach (var rb in root.GetComponentsInChildren<Rigidbody>()) Assert.That(rb.isKinematic, Is.False);
                    for (int i = 0; i < 25; i++) yield return new WaitForFixedUpdate();
                    Assert.That(Quaternion.Angle(held, Quaternion.Inverse(root.rotation) * lower.transform.rotation), Is.GreaterThan(15f), "절단 직후 무릎/팔꿈치가 물리로 움직여야 한다.");
                    renderer.BakeMesh(after);
                    Assert.That(after.vertices.Zip(initial, Vector3.Distance).Max(), Is.GreaterThan(.03f), "덩어리 회전뿐 아니라 실제 표시 메시가 구부러져야 한다.");
                }
                finally { Object.Destroy(before); Object.Destroy(after); }
            }
        }

        [UnityTest]
        public IEnumerator InitialInjuryRebindBatchCutsAndDisableDoNotReplayHistory()
        {
            var player = Player();
            yield return null;
            var presenter = (Behaviour)Part(player, "HumanoidPlayerPresentation");
            presenter.enabled = false;
            Mask(player, 12);
            presenter.enabled = true;
            var view = Model(player);
            Assert.That((int)Get(view, "Stage"), Is.EqualTo(2));
            Assert.That((int)Get(view, "PieceCount"), Is.Zero);
            Mask(player, 13);
            Assert.That((int)Get(view, "PieceCount"), Is.EqualTo(1));
            Mask(player, 12);
            Assert.That((int)Get(view, "PieceCount"), Is.Zero);
            Mask(player, 0);
            Mask(player, 13);
            Assert.That((int)Get(view, "PieceCount"), Is.EqualTo(3));
            var slot = Part(player, "PlayerModelSlot");
            Call(slot, "SetModel", Get(slot, "CurrentPrefab"));
            view = Model(player);
            Assert.That((int)Get(view, "Stage"), Is.EqualTo(3));
            Assert.That((int)Get(view, "PieceCount"), Is.Zero);
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("ItemCrawl_Cut3"));
            Assert.That(((Animator)view.GetType().GetField("Animator").GetValue(view)).speed, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator InitialLegLossStartsProneWithoutWaitingForMovement()
        {
            var player = Player();
            yield return null;
            var presenter = (Behaviour)Part(player, "HumanoidPlayerPresentation");
            foreach (int mask in new[] { 12, 13 })
            {
                presenter.enabled = false;
                Mask(player, mask);
                presenter.enabled = true;
                var view = Model(player);
                var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
                Assert.That((string)Get(view, "Motion"), Is.EqualTo("Crawl"));
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Crawl"), "첫 표시부터 서 있는 기본 상태 대신 기어가기 상태");
                Assert.IsFalse(animator.IsInTransition(0), "정지 속도로 느려진 전환을 기다리지 않는다");
                yield return null;
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName(mask == 12 ? "ItemCrawl_Cut2" : "ItemCrawl_Cut3"));
            }
        }

        [UnityTest]
        public IEnumerator FourColorsPreserveCapsSharedMaterialsAndFragmentSnapshot()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            var original = (SkinnedMeshRenderer)view.GetType().GetField("Original").GetValue(view);
            var bodies = (SkinnedMeshRenderer[])view.GetType().GetField("Bodies").GetValue(view);
            var materials = original.sharedMaterials;
            var shared = materials.Select(m => m.color).ToArray();
            var cap = bodies[0].sharedMaterials.Last();
            Color capBefore = cap.color;
            var settingsType = TypeFor("CurtainCall.Settings.GameSettings");
            var settings = settingsType.GetProperty("Base", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            var character = Get(settings, "Character");
            var colors = Enumerable.Range(0, 4).Select(i => (Color)Call(character, "GetPlayerColor", i)).ToArray();
            Assert.That(colors.Distinct().Count(), Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
            {
                Call(view, "SetColor", colors[i]);
                var block = new MaterialPropertyBlock();
                original.GetPropertyBlock(block, TintSlot(view));
                Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(colors[i]));
                original.GetPropertyBlock(block, 0);
                Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(Color.white), "원화 고유색은 플레이어 색으로 덮지 않는다.");
            }
            Color snapshot = (Color)Get(view, "SurfaceColor");
            Mask(player, 4);
            var piece = (Rigidbody)Call(view, "GetPieceBody", 0);
            Call(view, "SetColor", Color.magenta);
            var pieceBlock = new MaterialPropertyBlock();
            piece.GetComponentInChildren<Renderer>().GetPropertyBlock(pieceBlock, TintSlot(view));
            Assert.That(pieceBlock.GetColor("_BaseColor"), Is.EqualTo(snapshot));
            Assert.That(cap.color, Is.EqualTo(capBefore));
            for (int i = 0; i < materials.Length; i++) Assert.That(materials[i].color, Is.EqualTo(shared[i]));
            Assert.That(Physics.GetIgnoreCollision(piece.GetComponentInChildren<Collider>(), player.GetComponent<CharacterController>()), Is.True);
            Assert.That(piece.gameObject.layer, Is.EqualTo(Physics.IgnoreRaycastLayer));
        }

        [UnityTest]
        public IEnumerator RagdollReplacementPreservesInjuryWithoutReplayingFragments()
        {
            var player = Player();
            yield return null;
            var slot = Part(player, "PlayerModelSlot");
            var ragdoll = Part(player, "PlayerRagdoll");
            Mask(player, 4);
            var previous = Model(player);
            Call(ragdoll, "GoLimp");
            Assert.That((bool)Get(ragdoll, "IsLimp"), Is.True);
            Assert.That(Model(player), Is.Null);
            Assert.That(((Animator)previous.GetType().GetField("Animator").GetValue(previous)).enabled, Is.False);
            Assert.That(previous.GetComponents<Collider>().All(c => !c.enabled), Is.True,
                "관절 래그돌에서는 루트 충돌체가 없거나 비활성화되어야 한다.");
            var animator = (Animator)previous.GetType().GetField("Animator").GetValue(previous);
            var collider = animator.GetBoneTransform(HumanBodyBones.Hips).GetComponentInChildren<CapsuleCollider>();
            Assert.That(collider, Is.Not.Null);
            Assert.That(collider.enabled, Is.True);
            Assert.That(previous.GetComponentsInChildren<CharacterJoint>().Length, Is.GreaterThan(1));
            foreach (var body in previous.GetComponentsInChildren<Rigidbody>())
            {
                Assert.That(body.isKinematic, Is.False);
                Assert.That(body.useGravity, Is.True);
            }
            previous.transform.position += new Vector3(2f, 1f, 0f);
            Vector3 detachedPosition = previous.transform.position;
            Mask(player, 15);
            Assert.That(Vector3.Distance(previous.transform.position, detachedPosition), Is.LessThan(.001f));
            Assert.That((int)Get(previous, "Stage"), Is.EqualTo(4));
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Assert.That(collider.bounds.min.y, Is.GreaterThan(-.1f));
            Mask(player, 4);
            Call(ragdoll, "Restore");
            yield return null;
            var current = Model(player);
            Assert.That(current, Is.Not.Null);
            Assert.That(current, Is.Not.SameAs(previous));
            Assert.That((int)Get(current, "Stage"), Is.EqualTo(1));
            Assert.That((int)Get(current, "PieceCount"), Is.Zero);
        }

        [UnityTest]
        public IEnumerator HangingDeathImmediatelyReleasesAnimatedArmsAndFalls()
        {
            var player = Player();
            player.transform.position += Vector3.up * 8f;
            yield return null;
            var view = Model(player);
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            animator.Play("Hanging", 0, .5f);
            animator.Update(0f);
            var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 heldHand = hips.InverseTransformPoint(hand.position);
            var skin = (SkinnedMeshRenderer)view.GetType().GetField("Original").GetValue(view);
            var mesh = new Mesh();
            skin.BakeMesh(mesh);
            var heldSkin = mesh.vertices.Select(v => hips.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
            Object.Destroy(mesh);
            float startY = hips.position.y;
            Quaternion startRotation = hips.rotation;
            var ragdoll = Part(player, "PlayerRagdoll");
            Call(ragdoll, "GoLimp");
            Assert.That(animator.enabled, Is.False, "사망 호출 프레임부터 애니메이션을 중지해야 한다.");
            Vector3 spin = view.transform.InverseTransformDirection(hips.GetComponent<Rigidbody>().angularVelocity);
            Assert.That(Mathf.Abs(spin.x), Is.GreaterThan(1f));
            Assert.That(Mathf.Abs(spin.y), Is.GreaterThan(1f));
            Assert.That(Mathf.Abs(spin.z), Is.GreaterThan(1f), "몸통도 한 축이 아닌 세 축으로 회전하며 낙하해야 한다.");
            Assert.That(view.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(11));
            Assert.That(view.GetComponentsInChildren<CharacterJoint>().Length, Is.EqualTo(10));
            Call(ragdoll, "GoLimp");
            Assert.That(view.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(11), "사망 재확정은 멱등이어야 한다.");
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            Assert.That(hips.position.y, Is.LessThan(startY - 1f));
            Assert.That(Quaternion.Angle(startRotation, hips.rotation), Is.GreaterThan(45f), "낙하 중 몸통의 실제 회전도 눈에 띄게 변해야 한다.");
            Assert.That(Vector3.Distance(heldHand, hips.InverseTransformPoint(hand.position)), Is.GreaterThan(.2f),
                "몸 전체 회전과 낙하를 제외하고도 손이 20cm 이상 풀려야 한다.");
            mesh = new Mesh();
            skin.BakeMesh(mesh);
            var releasedSkin = mesh.vertices.Select(v => hips.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
            Object.Destroy(mesh);
            Assert.That(releasedSkin.Zip(heldSkin, Vector3.Distance).Max(), Is.GreaterThan(.2f), "표시 스킨도 Hanging 스냅샷에 고정되면 안 된다.");
        }

        [UnityTest]
        public IEnumerator HangPalmsStayOnContactAndRopePoleSwayAreIndependent()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            var presentation = Part(player, "HumanoidPlayerPresentation");
            var rules = Get(TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null), "Presentation");
            var rope = rules.GetType().GetField("ropeHangSwayAngle", BindingFlags.Instance | BindingFlags.NonPublic);
            var pole = rules.GetType().GetField("poleHangSwayAngle", BindingFlags.Instance | BindingFlags.NonPublic);
            object oldRope = rope.GetValue(rules), oldPole = pole.GetValue(rules);
            var restore = presentation.GetType().GetMethod("RestoreHangAlignment", BindingFlags.Instance | BindingFlags.NonPublic);
            var pose = presentation.GetType().GetMethod("ApplyHangPose", BindingFlags.Instance | BindingFlags.NonPublic);
            var palm = presentation.GetType().GetMethod("Palm", BindingFlags.Static | BindingFlags.NonPublic);
            Vector3 grip = player.transform.position + Vector3.up * 2f;
            Quaternion Pose(bool onRope)
            {
                restore.Invoke(presentation, null);
                animator.Play("Hanging", 0, .5f);
                animator.Update(0f);
                Vector3 axis = onRope ? Vector3.forward : Vector3.right;
                pose.Invoke(presentation, new object[] { grip, axis, onRope });
                Vector3 contact = grip + (onRope ? Vector3.zero : Vector3.down * .06f);
                foreach (bool left in new[] { true, false })
                {
                    var actual = (Vector3)palm.Invoke(null, new object[] { animator, left });
                    Assert.That(Vector3.Distance(actual, contact + axis * (left ? -.18f : .18f)), Is.LessThan(.015f),
                        $"{(onRope ? "줄" : "봉")} {(left ? "왼손" : "오른손")} 접점이 흔들림 중에도 유지되어야 한다.");
                }
                return view.transform.rotation;
            }
            try
            {
                while (Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * 1.6f)) < .5f) yield return null;
                rope.SetValue(rules, 0f); pole.SetValue(rules, 0f);
                Quaternion ropeStill = Pose(true), poleStill = Pose(false);
                pole.SetValue(rules, 20f);
                Assert.That(Quaternion.Angle(ropeStill, Pose(true)), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(poleStill, Pose(false)), Is.GreaterThan(5f));
                pole.SetValue(rules, 0f); rope.SetValue(rules, 20f);
                Assert.That(Quaternion.Angle(poleStill, Pose(false)), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(ropeStill, Pose(true)), Is.GreaterThan(5f));
                rope.SetValue(rules, 45f); pole.SetValue(rules, 45f);
                Pose(true); Pose(false);
            }
            finally
            {
                restore.Invoke(presentation, null);
                rope.SetValue(rules, oldRope); pole.SetValue(rules, oldPole);
            }
        }

        /// <summary>
        /// 2026-11-01 버그: 줄 매달림 중 흔들림마다 모델이 줄 오른쪽 ↔ 왼쪽으로 뒤집혔다.
        /// 애니메이션 시점·흔들림과 상관없이 같은 쪽(줄에 수직)을 보고, 손은 줄을 따라 잡아야 한다.
        /// </summary>
        [UnityTest]
        public IEnumerator RopeHangFacingStaysOnOneSideThroughSwayAndAnimation()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            var presentation = Part(player, "HumanoidPlayerPresentation");
            var restore = presentation.GetType().GetMethod("RestoreHangAlignment", BindingFlags.Instance | BindingFlags.NonPublic);
            var pose = presentation.GetType().GetMethod("ApplyHangPose", BindingFlags.Instance | BindingFlags.NonPublic);
            Vector3 grip = player.transform.position + Vector3.up * 2f;
            Vector3 rope = player.transform.forward;
            Vector3? first = null;
            try
            {
                for (int i = 0; i < 24; i++)
                {
                    restore.Invoke(presentation, null);
                    animator.Play("Hanging", 0, (i * .137f) % 1f);
                    animator.Update(0f);
                    pose.Invoke(presentation, new object[] { grip, i % 2 == 0 ? rope : -rope, true });
                    Vector3 facing = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
                    Assert.That(Mathf.Abs(Vector3.Dot(facing, rope)), Is.LessThan(.35f), "몸은 줄에 수직으로 매달린다");
                    first ??= facing;
                    Assert.That(Vector3.Dot(facing, first.Value), Is.GreaterThan(.8f), $"프레임 {i}: 바라보는 쪽이 뒤집히지 않는다");
                    yield return null;
                }
            }
            finally { restore.Invoke(presentation, null); }
        }

        [UnityTest]
        public IEnumerator PropertyBlockColorSurvivesCameraFadeAndRestore()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            var renderer = (SkinnedMeshRenderer)view.GetType().GetField("Original").GetValue(view);
            var originals = renderer.sharedMaterials;
            Color color = new(.2f, .4f, .7f, .8f);
            Call(view, "SetColor", color);
            var type = TypeFor("CurtainCall.Cameras.CameraOcclusionFade");
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var template = Resources.Load<Material>("Prefabs/Controllers/Camera/CameraFadeTemplate");
            Assert.That(template, Is.Not.Null);
            var entry = type.GetMethod("CreateFaded", flags).Invoke(null, new object[] { renderer, template });
            Assert.That(entry, Is.Not.Null);
            entry.GetType().GetField("Alpha").SetValue(entry, .25f);
            type.GetMethod("ApplyAlpha", flags).Invoke(null, new[] { entry });
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, TintSlot(view));
            var faded = block.GetColor("_BaseColor");
            Assert.That(faded.r, Is.EqualTo(color.r).Within(.00001f));
            Assert.That(faded.a, Is.EqualTo(.2f).Within(.001f));
            var fade = player.GetComponent(type);
            if (fade == null) fade = player.AddComponent(type);
            var entries = (IDictionary)type.GetField("faded", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(fade);
            entries.Add(renderer, entry);
            type.GetMethod("Restore", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(fade, new object[] { renderer });
            renderer.GetPropertyBlock(block, TintSlot(view));
            Assert.That(Vector4.Distance(block.GetColor("_BaseColor"), color), Is.LessThan(.00001f));
            Assert.That(renderer.sharedMaterials, Is.EqualTo(originals));
        }

        [UnityTest]
        public IEnumerator SurvivingCrawlArmsKeepElbowRoomThroughoutStroke()
        {
            var player = Player();
            yield return null;
            foreach (int mask in new[] { 12, 13 })
            {
                Mask(player, mask);
                var view = Model(player);
                var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
                string motion = mask == 12 ? "ItemCrawl_Cut2" : "ItemCrawl_Cut3";
                for (int sample = 0; sample <= 48; sample++)
                {
                    animator.Play(motion, 0, sample / 48f);
                    animator.Update(0f);
                    Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(motion), Is.True);
                    CheckElbow(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                    if (mask == 12)
                        CheckElbow(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);

                    void CheckElbow(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
                    {
                        Vector3 elbow = animator.GetBoneTransform(lower).position;
                        float angle = Vector3.Angle(animator.GetBoneTransform(upper).position - elbow,
                            animator.GetBoneTransform(hand).position - elbow);
                        Assert.That(angle, Is.GreaterThan(45f), $"{motion} {lower} at sample {sample}");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator CrawlSamplesRecordGroundClearanceWithoutClaimingFootContact()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            ((Behaviour)Part(player, "HumanoidPlayerPresentation")).enabled = false;
            ((Behaviour)Part(player, "PlayerMover")).enabled = false;
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            var bodies = (SkinnedMeshRenderer[])view.GetType().GetField("Bodies").GetValue(view);
            var mesh = new Mesh();
            try
            {
                foreach (int mask in new[] { 12, 13 })
                {
                    Call(view, "Apply", Enum.ToObject(TypeFor("CurtainCall.Player.BodyPart"), 0),
                        Enum.ToObject(TypeFor("CurtainCall.Player.BodyPart"), mask), false, player.GetComponent<CharacterController>());
                    float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
                    var renderer = bodies[mask == 12 ? 1 : 2];
                    for (int i = 0; i <= 120; i++)
                    {
                        animator.Play("Crawl", 0, i / 120f);
                        animator.Update(0f);
                        renderer.BakeMesh(mesh);
                        float lowest = mesh.vertices.Min(v => renderer.transform.TransformPoint(v).y - player.transform.position.y);
                        Assert.That(float.IsNaN(lowest) || float.IsInfinity(lowest), Is.False);
                        minimum = Mathf.Min(minimum, lowest);
                        maximum = Mathf.Max(maximum, lowest);
                    }
                    TestContext.WriteLine($"Crawl mask={mask}, 121 samples, skin lowest range={minimum:F4}..{maximum:F4} m relative to root/floor. Contact quality is not asserted.");
                }
            }
            finally { Object.Destroy(mesh); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrawlSlopeAndJumpRecordClearanceWithoutClaimingContactQuality()
        {
            var floor = objects[0];
            floor.transform.rotation = Quaternion.Euler(-10f, 0f, 0f);
            var player = Player();
            yield return null;
            Mask(player, 12);
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
            Call(mover, "RequestJump");
            var view = Model(player);
            var renderer = ((SkinnedMeshRenderer[])view.GetType().GetField("Bodies").GetValue(view))[1];
            var mesh = new Mesh();
            bool sawAir = false, landed = false;
            float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
            float end = Time.realtimeSinceStartup + 6f;
            Vector3 normal = floor.transform.up;
            Vector3 surface = floor.transform.position + normal * .05f;
            try
            {
                do
                {
                    yield return new WaitForFixedUpdate();
                    bool air = (bool)Get(mover, "IsAirborne");
                    sawAir |= air;
                    landed = sawAir && !air;
                    renderer.BakeMesh(mesh);
                    float lowest = mesh.vertices.Min(v => Vector3.Dot(renderer.transform.TransformPoint(v) - surface, normal));
                    Assert.That(float.IsNaN(lowest) || float.IsInfinity(lowest), Is.False);
                    minimum = Mathf.Min(minimum, lowest);
                    maximum = Mathf.Max(maximum, lowest);
                } while (!landed && Time.realtimeSinceStartup < end);
                Assert.That(sawAir, Is.True, "실제 Mover 점프 진입");
                Assert.That(landed, Is.True, "경사 바닥에 실제 착지");
                yield return new WaitForSeconds(.2f);
                Assert.That((string)Get(view, "Motion"), Is.EqualTo("ItemCrawl_Cut2"));
                TestContext.WriteLine($"Crawl 10-degree slope and jump/landing: skin plane clearance={minimum:F4}..{maximum:F4} m. Contact quality is not asserted.");
            }
            finally { Object.Destroy(mesh); }
        }

        [UnityTest]
        public IEnumerator LiveSettingsColorReachesBodyButNotOldFragment()
        {
            var player = Player();
            yield return null;
            var view = Model(player);
            Mask(player, 4);
            var piece = (Rigidbody)Call(view, "GetPieceBody", 0);
            var block = new MaterialPropertyBlock();
            piece.GetComponentInChildren<Renderer>().GetPropertyBlock(block, TintSlot(view));
            Color snapshot = block.GetColor("_BaseColor");
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            var character = Get(settings, "Character");
            var field = character.GetType().GetField("playerColorRed", BindingFlags.NonPublic | BindingFlags.Instance);
            Color original = (Color)field.GetValue(character);
            try
            {
                field.SetValue(character, Color.cyan);
                yield return null;
                yield return null;
                Assert.That((Color)Get(view, "SurfaceColor"), Is.EqualTo(Color.cyan));
                piece.GetComponentInChildren<Renderer>().GetPropertyBlock(block, TintSlot(view));
                Assert.That(block.GetColor("_BaseColor"), Is.EqualTo(snapshot));
            }
            finally { field.SetValue(character, original); }
        }

        [UnityTest]
        public IEnumerator InitialNetworkConditionDoesNotSuppressNextSameFrameCut()
        {
            var player = Player();
            yield return null;
            var network = player.GetComponent(TypeFor("CurtainCall.Network.PlayerSync.NetworkPlayer"));
            var flag = network.GetType().GetProperty("IsApplyingInitialCondition");
            try
            {
                flag.SetValue(network, true);
                Mask(player, 4);
                Assert.That((int)Get(Model(player), "PieceCount"), Is.Zero);
            }
            finally { flag.SetValue(network, false); }
            Mask(player, 12);
            Assert.That((int)Get(Model(player), "PieceCount"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator KeyboardEventsReachReaderControllerAndHumanoidAnimation()
        {
            var originalSettings = InputSystem.settings;
            var previousBackground = originalSettings.backgroundBehavior;
            var previousEditorInput = originalSettings.editorInputBehaviorInPlayMode;
            var working = originalSettings;
            var previousKeyboard = Keyboard.current;
            Keyboard keyboard = null;
            try
            {
                working.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                working.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>("Humanoid Input Test");
                keyboard.MakeCurrent();
                var player = Player();
                var controller = (Behaviour)Part(player, "PlayerController");
                var scheme = Resources.Load<ScriptableObject>("Settings/Control/PlatformControlScheme");
                Assert.That(scheme, Is.Not.Null);
                Call(controller, "SetScheme", scheme);
                controller.enabled = true;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 4; i++) yield return null;
                var mover = Part(player, "PlayerMover");
                var view = Model(player);
                Vector3 start = player.transform.position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That((bool)Get(mover, "IsMoving"), Is.True);
                Assert.That((string)Get(view, "Motion"), Is.EqualTo("Walk"));
                Assert.That(Vector3.Distance(start, player.transform.position), Is.GreaterThan(.001f));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That((bool)Get(mover, "IsSprinting"), Is.True);
                Assert.That((string)Get(view, "Motion"), Is.EqualTo("Run"));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift, Key.Space));
                yield return null;
                yield return null;
                Assert.That(Get(mover, "CurrentJump").ToString(), Is.EqualTo("InPlace"), "Sprint and movement must not suppress the jump action.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 120 && Get(mover, "CurrentJump").ToString() != "None"; i++) yield return null;
                Assert.That(Get(mover, "CurrentJump").ToString(), Is.EqualTo("None"));
                yield return new WaitForSeconds(.4f); // Wait for the landing animation before checking crouch.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftCtrl));
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That((bool)Get(mover, "IsCrouched"), Is.True);
                Assert.That((string)Get(view, "Motion"), Is.EqualTo("CrouchWalk"));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That((bool)Get(mover, "IsCrouched"), Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                yield return null;
                Assert.That(Get(mover, "CurrentJump").ToString(), Is.EqualTo("InPlace"));
                Assert.That(new[] { "JumpStart", "JumpLoop" }, Does.Contain((string)Get(view, "Motion")));
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                originalSettings.backgroundBehavior = previousBackground;
                originalSettings.editorInputBehaviorInPlayMode = previousEditorInput;
            }
        }

        /// <summary>실제 경로(F로 열쇠 줍기 → W 이동)에서 key 설정이 이동을 허용하면 줍기 중에도 걷는다.</summary>
        [UnityTest]
        public IEnumerator KeyPickupThroughShopReachAllowsWalkingWhenKeyPolicyAllows()
        {
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            var policies = Get(settings, "Presentation");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var key = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { 3 });
            var pickup = policies.GetType().GetMethod("InteractionPolicy").Invoke(policies, new object[] { 4 });
            var movement = key.GetType().GetField("allowMovement", flags);
            bool keyMove = (bool)movement.GetValue(key), pickupMove = (bool)movement.GetValue(pickup);
            var originalSettings = InputSystem.settings;
            var previousBackground = originalSettings.backgroundBehavior;
            var previousEditorInput = originalSettings.editorInputBehaviorInPlayMode;
            var previousKeyboard = Keyboard.current;
            Keyboard keyboard = null;
            GameObject gate = null;
            try
            {
                movement.SetValue(key, true); movement.SetValue(pickup, false);
                originalSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                originalSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>("Key Pickup Walk Test");
                keyboard.MakeCurrent();
                var player = Player();
                // This fixture has no network session. An unspawned network actor is
                // deliberately ineligible under the common interaction rules.
                Object.Destroy(player.GetComponent(TypeFor("CurtainCall.Network.PlayerSync.NetworkPlayer")));
                yield return null;
                var controller = (Behaviour)Part(player, "PlayerController");
                Call(controller, "SetScheme", Resources.Load<ScriptableObject>("Settings/Control/PlatformControlScheme"));
                controller.enabled = true;
                gate = new GameObject("Key pickup walk test");
                gate.SetActive(false);
                gate.transform.position = player.transform.position + player.transform.forward * .5f + Vector3.up * .6f;
                var gateType = TypeFor("CurtainCall.WaitingRoom.ExplorationGate");
                var component = gate.AddComponent(gateType);
                gateType.GetMethod("ConfigureRoute").Invoke(component, new object[] { "structure-a:key-1", null, null });
                gate.SetActive(true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(TypeFor("CurtainCall.WaitingRoom.ShopReach").GetProperty("Focused").GetValue(null), Is.SameAs(component), "key in reach");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null; yield return null;
                var view = Part(player, "HumanoidPlayerPresentation");
                Assert.That(Get(view, "ItemMotion"), Is.EqualTo("ItemManipulate"), "pickup motion started");
                Assert.That(Get(view, "InteractionMovementLocked"), Is.False, "key policy allows movement");
                Vector3 start = player.transform.position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                for (int i = 0; i < 15; i++) yield return null;
                Assert.That(Vector3.Distance(start, player.transform.position), Is.GreaterThan(.05f), "walks during key pickup");
            }
            finally
            {
                movement.SetValue(key, keyMove); movement.SetValue(pickup, pickupMove);
                if (gate != null) Object.Destroy(gate);
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                originalSettings.backgroundBehavior = previousBackground;
                originalSettings.editorInputBehaviorInPlayMode = previousEditorInput;
            }
        }

        /// <summary>반대 키 동시 입력은 마지막에 누른 방향이다. 그 키를 떼면 아직 누른 이전 키로 돌아간다.</summary>
        [UnityTest]
        public IEnumerator OppositeKeysFollowLastPressedDirection()
        {
            var originalSettings = InputSystem.settings;
            var previousBackground = originalSettings.backgroundBehavior;
            var previousEditorInput = originalSettings.editorInputBehaviorInPlayMode;
            var previousKeyboard = Keyboard.current;
            Keyboard keyboard = null;
            try
            {
                originalSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                originalSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>("Opposite Key Test");
                keyboard.MakeCurrent();
                var player = Player();
                var reader = Part(player, "PlayerInputReader");
                object Frame() => Get(reader, "Current");
                float Read(string name)
                {
                    var frame = Frame(); var type = frame.GetType();
                    return Convert.ToSingle(type.GetField(name)?.GetValue(frame) ?? type.GetProperty(name).GetValue(frame));
                }
                IEnumerator Press(params Key[] keys) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); yield return null; yield return null; }

                yield return Press();
                yield return Press(Key.W);
                Assert.That(Read("Move"), Is.EqualTo(1f), "W");
                yield return Press(Key.W, Key.S);
                Assert.That(Read("Move"), Is.EqualTo(-1f), "W then S: S wins");
                yield return Press(Key.W);
                Assert.That(Read("Move"), Is.EqualTo(1f), "S released: the still-held W resumes");
                yield return Press(Key.W, Key.S);
                Assert.That(Read("Move"), Is.EqualTo(-1f), "S pressed again");
                yield return Press(Key.S);
                yield return Press(Key.S, Key.W);
                Assert.That(Read("Move"), Is.EqualTo(1f), "S then W: W wins");

                yield return Press(Key.A);
                yield return Press(Key.A, Key.D);
                Assert.That(Read("Posture"), Is.EqualTo(1f), "A then D: D wins");
                yield return Press(Key.D);
                yield return Press(Key.D, Key.A);
                Assert.That(Read("Posture"), Is.EqualTo(-1f), "D then A: A wins");

                yield return Press();
                Assert.That(Read("Move"), Is.EqualTo(0f));
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                originalSettings.backgroundBehavior = previousBackground;
                originalSettings.editorInputBehaviorInPlayMode = previousEditorInput;
            }
        }

        [UnityTest]
        public IEnumerator RabbitSurfaceStatesPreserveCapsTintAndDetachedSnapshots()
        {
            var player = Player(useRabbit: true);
            yield return null;
            var view = Model(player);
            ((Behaviour)Part(player, "HumanoidPlayerPresentation")).enabled = false;
            var partType = TypeFor("CurtainCall.Player.BodyPart");
            int lastMask = 0;
            void Cut(int mask)
            {
                Call(view, "Apply", Enum.ToObject(partType, lastMask), Enum.ToObject(partType, mask), true, null);
                lastMask = mask;
            }
            var state = view.GetComponent(TypeFor("CurtainCall.CharacterArt.RabbitSurfaceStates"));
            Assert.That(state, Is.Not.Null);
            var stateType = state.GetType().GetNestedType("SurfaceState");
            void SetSurface(int value) => Call(state, "SetState", Enum.ToObject(stateType, value));
            var original = (SkinnedMeshRenderer)view.GetType().GetField("Original").GetValue(view);
            var bodies = (SkinnedMeshRenderer[])view.GetType().GetField("Bodies").GetValue(view);
            var limbs = (SkinnedMeshRenderer[])view.GetType().GetField("Limbs").GetValue(view);
            var skins = new[] { original }.Concat(bodies).Concat(limbs).ToArray();
            var meshes = skins.Select(s => s.sharedMesh).ToArray();
            var caps = skins.Select(s => s.sharedMaterials.Skip(2).ToArray()).ToArray();
            var clean = original.sharedMaterials;
            Color tint = new Color(.12f, .45f, .8f, .65f);
            Call(view, "SetColor", tint);
            foreach (int value in new[] { 1, 2, 0 })
            {
                SetSurface(value);
                for (int i = 0; i < skins.Length; i++)
                {
                    var mats = skins[i].sharedMaterials;
                    Assert.That(skins[i].sharedMesh, Is.SameAs(meshes[i]));
                    Assert.That(mats.Skip(2), Is.EqualTo(caps[i]), "단면 재질은 상태 교체 대상이 아니다.");
                    if (value == 0) Assert.That(mats.Take(2), Is.EqualTo(clean));
                    else
                    {
                        Assert.That(mats[0].name, Is.EqualTo(value == 1 ? "RabbitCostume_Light" : "RabbitCostume_Heavy"));
                        Assert.That(mats[1], Is.SameAs(mats[0]));
                    }
                    var block = new MaterialPropertyBlock();skins[i].GetPropertyBlock(block, TintSlot(view));
                    Assert.That(Vector4.Distance(block.GetColor("_BaseColor"), tint), Is.LessThan(1e-6f));
                }
            }
            SetSurface(1);Cut(4);
            var first = ((Rigidbody)Call(view, "GetPieceBody", 0)).GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(first.sharedMaterials[0].name, Is.EqualTo("RabbitCostume_Light"));
            SetSurface(2);Cut(12);
            var second = ((Rigidbody)Call(view, "GetPieceBody", 1)).GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(first.sharedMaterials[0].name, Is.EqualTo("RabbitCostume_Light"), "기존 조각은 절단 당시 상태를 유지한다.");
            Assert.That(second.sharedMaterials[0].name, Is.EqualTo("RabbitCostume_Heavy"));
            Cut(0);
            Assert.That((int)Get(view, "PieceCount"), Is.Zero);
            Assert.That(original.sharedMaterials[0].name, Is.EqualTo("RabbitCostume_Heavy"), "부위 복구는 표면을 자동 세척하지 않는다.");
            SetSurface(0);
        }

        [UnityTest]
        public IEnumerator InjuryCountSelectsSurfaceAndRestoresAfterModelReplacement()
        {
            var player = Player(useRabbit: true);
            yield return null;
            string Surface(Component view) => Get(view.GetComponent(TypeFor("CurtainCall.CharacterArt.RabbitSurfaceStates")), "State").ToString();
            Assert.That(Surface(Model(player)), Is.EqualTo("Clean"));
            foreach (var entry in new[] { (4, "Light"), (12, "Light"), (13, "Heavy"), (15, "Heavy"), (0, "Clean") })
            {
                Mask(player, entry.Item1);
                Assert.That(Surface(Model(player)), Is.EqualTo(entry.Item2));
                yield return null;
                Assert.That(Surface(Model(player)), Is.EqualTo(entry.Item2));
            }
            Mask(player, 13);
            var slot = Part(player, "PlayerModelSlot");
            Call(slot, "SetModel", Get(slot, "CurrentPrefab"));
            Assert.That(Surface(Model(player)), Is.EqualTo("Heavy"));
            Mask(player, 0);
            Assert.That(Surface(Model(player)), Is.EqualTo("Clean"));
            var network = player.GetComponent(TypeFor("CurtainCall.Network.PlayerSync.NetworkPlayer"));
            var variable = network.GetType().GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(network);
            var valueProperty = variable.GetType().GetProperty("Value");
            foreach (int value in new[] { 1, 3, 0 })
            {
                valueProperty.SetValue(variable, Enum.ToObject(valueProperty.PropertyType, value));
                yield return null;
                Assert.That(Surface(Model(player)), Is.EqualTo(value == 0 ? "Clean" : "Heavy"), "Fallen/Retired death without missing limbs");
            }
        }

        [UnityTest]
        public IEnumerator BloodSettingOffKeepsCleanSurfaceRegardlessOfInjury()
        {
            Assume.That((bool)TypeFor("CurtainCall.Damage.InjuryBloodEffects").GetProperty("IsEnabledByGame").GetValue(null),"게임 설정에서 혈흔 연출이 꺼져 있다.");
            var player = Player(useRabbit: true);
            yield return null;
            string Surface() => Get(Model(player).GetComponent(TypeFor("CurtainCall.CharacterArt.RabbitSurfaceStates")), "State").ToString();
            ShowBloodSetting.SetValue(null, false);
            foreach (int mask in new[] { 4, 13, 15 })
            {
                Mask(player, mask);
                Assert.That(Surface(), Is.EqualTo("Clean"), $"혈흔 표시를 끄면 부상({mask})과 상관없이 처음 의상을 유지한다.");
                yield return null;
                Assert.That(Surface(), Is.EqualTo("Clean"));
            }
            Mask(player, 13);
            ShowBloodSetting.SetValue(null, true);
            yield return null;
            Assert.That(Surface(), Is.EqualTo("Heavy"), "다시 켜면 현재 부상에 맞는 의상으로 바로 돌아간다.");
            ShowBloodSetting.SetValue(null, false);
            yield return null;
            Assert.That(Surface(), Is.EqualTo("Clean"), "끄면 바로 처음 의상으로 돌아간다.");
        }

        [UnityTest]
        public IEnumerator BearCatalogModelKeepsMovementCutsSurfacesAndOutfits()
            => CatalogModelKeepsMovementCutsSurfacesAndOutfits("Bear");

        [UnityTest]
        public IEnumerator BluePierrotCatalogModelKeepsMovementCutsSurfacesAndOutfits()
            => CatalogModelKeepsMovementCutsSurfacesAndOutfits("BluePierrot");

        [UnityTest]
        public IEnumerator PinkGirlCatalogModelKeepsMovementCutsSurfacesAndOutfits()
            => CatalogModelKeepsMovementCutsSurfacesAndOutfits("PinkGirl");

        IEnumerator CatalogModelKeepsMovementCutsSurfacesAndOutfits(string modelName)
        {
            var catalog = Resources.Load("Settings/PlayerAppearanceCatalog");
            var options = (Array)catalog.GetType().GetField("models").GetValue(catalog);
            int bearIndex = Enumerable.Range(0, options.Length).Single(i =>
                ((GameObject)options.GetValue(i).GetType().GetField("prefab").GetValue(options.GetValue(i))).name == modelName);
            var bear = (GameObject)Call(catalog, "PrefabFor", bearIndex, 0);
            for (int outfit = 0; outfit < 4; outfit++) Assert.That(Call(catalog, "PrefabFor", bearIndex, outfit), Is.SameAs(bear));
            var player = Player();
            yield return null;
            var slot = Part(player, "PlayerModelSlot");
            Call(slot, "SetModel", bear);
            yield return null;
            var view = Model(player);
            var animator = (Animator)view.GetType().GetField("Animator").GetValue(view);
            Assert.That(animator.avatar.isValid && animator.avatar.isHuman, Is.True);
            Assert.That(animator.applyRootMotion, Is.False);
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("Walk"));
            input.Sprint = true;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("Run"));
            input.Sprint = false; input.Crouch = true;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("CrouchWalk"));
            input.Crouch = false;
            yield return null;
            Call(mover, "RequestJump");
            yield return null;
            yield return null;
            Assert.That(new[] { "JumpStart", "JumpLoop" }, Does.Contain((string)Get(view, "Motion")));
            Object.Destroy(input);
            var surface = view.GetComponent(TypeFor("CurtainCall.CharacterArt.RabbitSurfaceStates"));
            var original = (SkinnedMeshRenderer)view.GetType().GetField("Original").GetValue(view);
            var colors = (Color[])catalog.GetType().GetField("outfitColors").GetValue(catalog);
            var block = new MaterialPropertyBlock();
            var network = player.GetComponent(TypeFor("CurtainCall.Network.PlayerSync.NetworkPlayer"));
            var outfitVariable = network.GetType().GetField("appearanceOutfit", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(network);
            for (int outfit = 0; outfit < 4; outfit++)
            {
                outfitVariable.GetType().GetProperty("Value").SetValue(outfitVariable, outfit);
                yield return null;
                original.GetPropertyBlock(block, 0);
                Assert.That(((Vector4)block.GetColor("_VariantColor") - (Vector4)colors[outfit]).sqrMagnitude, Is.LessThan(1e-6f));
            }
            Assert.That(Get(surface, "State").ToString(), Is.EqualTo("Clean"));
            for (int stage = 1; stage <= 4; stage++)
            {
                Mask(player, new[] { 0, 4, 12, 13, 15 }[stage]);
                Assert.That((int)Get(view, "Stage"), Is.EqualTo(stage));
                Assert.That((int)Get(view, "PieceCount"), Is.EqualTo(stage));
                Assert.That(Get(surface, "State").ToString(), Is.EqualTo(stage <= 2 ? "Light" : "Heavy"));
                var rb = (Rigidbody)Call(view, "GetPieceBody", stage - 1);
                var detached = rb.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(rb.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(2));
                Assert.That(rb.GetComponentsInChildren<CharacterJoint>().Length, Is.EqualTo(1));
                Assert.That(detached.bones.All(b => b.IsChildOf(rb.transform) || b == rb.transform), Is.True);
                detached.GetPropertyBlock(block, 0);
                Assert.That(((Vector4)block.GetColor("_VariantColor") - (Vector4)colors[3]).sqrMagnitude, Is.LessThan(1e-6f));
                Vector3 start = rb.position;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(start, rb.position), Is.GreaterThan(.001f));
            }
            Call(Part(player, "PlayerRagdoll"), "Restore");
            Mask(player, 0);
            yield return null;
            Assert.That((int)Get(Model(player), "Stage"), Is.Zero);
            Assert.That((int)Get(Model(player), "PieceCount"), Is.Zero);
            Assert.That(Get(Model(player).GetComponent(surface.GetType()), "State").ToString(), Is.EqualTo("Clean"));
            Mask(player, 13);
            Call(slot, "SetModel", bear);
            Assert.That(Get(Model(player).GetComponent(surface.GetType()), "State").ToString(), Is.EqualTo("Heavy"));
            Mask(player, 0);
            var variable = network.GetType().GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(network);
            var valueProperty = variable.GetType().GetProperty("Value");
            valueProperty.SetValue(variable, Enum.ToObject(valueProperty.PropertyType, 1));
            yield return null;
            Assert.That(Get(Model(player).GetComponent(surface.GetType()), "State").ToString(), Is.EqualTo("Heavy"));
            valueProperty.SetValue(variable, Enum.ToObject(valueProperty.PropertyType, 0));
            yield return null;
            Assert.That(Get(Model(player).GetComponent(surface.GetType()), "State").ToString(), Is.EqualTo("Clean"));
        }

        [UnityTest]
        [Category("CommonMotionRegression")]
        public IEnumerator LocomotionRateFollowsSlowerMovementWithoutSlowingTheUpperBody()
        {
            var player = Player(); yield return null;
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>(); input.Mover = mover;
            yield return new WaitForSeconds(.5f);
            var animator = (Animator)Model(player).GetType().GetField("Animator").GetValue(Model(player));
            float normal = animator.GetFloat("LocomotionRate");
            Assert.That(normal, Is.GreaterThan(.5f));
            Mask(player, 4); // The actual shared one-leg penalty, applied by BodyDamageEffects.
            yield return new WaitForSeconds(.5f);
            var settings = TypeFor("CurtainCall.Settings.GameSettings").GetProperty("Base").GetValue(null);
            float expected = (float)Call(Get(settings, "BodyDamage"), "MoveMultiplier", 1);
            Assert.That(animator.GetFloat("LocomotionRate") / normal, Is.EqualTo(expected).Within(.08f),
                "Slower physical movement must slow the walking cycle too.");
            Assert.That(animator.speed, Is.EqualTo(1f), "The whole Animator must not slow the hand/interaction layers.");
        }

        [UnityTest]
        [Category("CommonMotionRegression")]
        public IEnumerator BackwardRopeMovementReversesTheWalkingCycle()
        {
            var player = Player(); yield return null;
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, false);
            Call(Part(player, "PlayerBalance"), "SetBalanceActive", true);
            var input = player.AddComponent<HumanoidMovementTestInput>(); input.Mover = mover; input.Forward = -1f;
            yield return new WaitForSeconds(.5f);
            var model = Model(player);
            var animator = (Animator)model.GetType().GetField("Animator").GetValue(model);
            Assert.That((string)Get(model, "Motion"), Is.EqualTo("Tightrope"));
            Assert.That(animator.GetFloat("LocomotionRate"), Is.LessThan(-.1f));
            float phase = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            yield return new WaitForSeconds(.2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.LessThan(phase),
                "The feet must step backwards while the player keeps the selected rope facing.");
            Assert.That(animator.speed, Is.EqualTo(1f));
        }

        [UnityTest]
        [Category("CommonMotionRegression")]
        public IEnumerator ExternalMovementDoesNotKeepThePreviousWalkingPose()
        {
            var player = Player();
            yield return null;
            var mover = Part(player, "PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            yield return null; yield return null;
            Assert.That((string)Get(Model(player), "Motion"), Is.EqualTo("Walk"));
            input.enabled = false;
            mover.GetType().GetProperty("Simulated").SetValue(mover, false);
            yield return null; yield return null;
            Assert.That((bool)Get(mover, "IsMoving"), Is.False, "A transport owns movement; the last walking input is no longer locomotion.");
            Assert.That((string)Get(Model(player), "Motion"), Is.EqualTo("Idle"));
        }

        [UnityTest]
        public IEnumerator ActualMoverDrivesWalkRunCrouchAndJumpStates()
        {
            var player = Player();
            yield return null;
            var mover = Part(player, "PlayerMover");
            var view = Model(player);
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("Walk"));
            input.Sprint = true;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("Run"));
            input.Sprint = false;
            input.Crouch = true;
            yield return null;
            yield return null;
            Assert.That((string)Get(view, "Motion"), Is.EqualTo("CrouchWalk"));
            input.Crouch = false;
            yield return null;
            Call(mover, "RequestJump");
            yield return null;
            yield return null;
            Assert.That(new[] { "JumpStart", "JumpLoop" }, Does.Contain((string)Get(view, "Motion")));
            Assert.That(((Animator)view.GetType().GetField("Animator").GetValue(view)).applyRootMotion, Is.False);
        }
    }
}
