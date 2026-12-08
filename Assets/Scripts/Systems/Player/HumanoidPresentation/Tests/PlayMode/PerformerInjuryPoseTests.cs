#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.Tests.HumanoidPresentation
{
    [Category("FixedPerformerRegression")]
    public sealed class PerformerInjuryPoseTests
    {
        static readonly string[] Performers = { "Penguin", "Seal", "Cat", "Monkey" };
        static Type Runtime(string type) => Type.GetType("CurtainCall." + type + ", Assembly-CSharp", true);
        static object Mask(int bits) => Enum.ToObject(Runtime("Player.BodyPart"), bits);
        static object Call(Component target, string method, params object[] args) =>
            target.GetType().GetMethod(method).Invoke(target, args);
        GameObject actor, player, floor;
        Component model, wardrobe;
        Animator animator;

        void Bind(GameObject instance)
        {
            model = instance.GetComponent(Runtime("Player.HumanoidModel"));
            wardrobe = instance.GetComponent(Runtime("CharacterArt.PerformerWardrobe"));
            animator = instance.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(
            $"Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/{name}.prefab");
        void Apply(int from, int to, bool spawn = false) => Call(model, "Apply", Mask(from), Mask(to), spawn, null);
        void Sample(int lost, string motion, float phase)
        {
            animator.Play(motion, 0, phase);
            animator.Update(0f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.EqualTo(Animator.StringToHash(motion)));
            Call(model, "SampleInjuryPose", Mask(lost), motion, phase);
        }
        Transform Bone(HumanBodyBones id) => animator.GetBoneTransform(id);
        Vector3 Local(Transform t) => model.transform.InverseTransformPoint(t.position);
        bool Segment(int i) => ((Renderer[])wardrobe.GetType().GetField("segments").GetValue(wardrobe))[i].enabled;
        int Value(string property) => Convert.ToInt32(model.GetType().GetProperty(property).GetValue(model));
        SkinnedMeshRenderer Skin(string field, int limb) =>
            ((SkinnedMeshRenderer[])wardrobe.GetType().GetField(field).GetValue(wardrobe))[limb];

        static Vector3[] BakeWorld(SkinnedMeshRenderer skin, Mesh scratch)
        {
            skin.BakeMesh(scratch, false);
            // BakeMesh(false) on these FBX skins already includes the posed size.
            // Only translate and rotate; TransformPoint would apply the import scale a second time.
            var frame = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            var world = Array.ConvertAll(scratch.vertices, frame.MultiplyPoint3x4);
            // Independently check the conversion against world-space linear blend skinning.
            var mesh = skin.sharedMesh;
            var rest = mesh.vertices;
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            var bones = skin.bones;
            foreach (int i in new[] { 0, rest.Length / 2, rest.Length - 1 })
            {
                var w = weights[i];
                Vector3 At(int bone) => bones[bone].localToWorldMatrix.MultiplyPoint3x4(bind[bone].MultiplyPoint3x4(rest[i]));
                Vector3 expected = At(w.boneIndex0) * w.weight0 + At(w.boneIndex1) * w.weight1
                    + At(w.boneIndex2) * w.weight2 + At(w.boneIndex3) * w.weight3;
                Assert.That(Vector3.Distance(world[i], expected), Is.LessThan(.001f),
                    $"{skin.name} baked vertex {i} in world metres, baked {world[i]:F4}, weighted {expected:F4}");
            }
            return world;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (actor) Object.Destroy(actor);
            if (player) Object.Destroy(player);
            if (floor) Object.Destroy(floor);
            yield return null;
        }

        [Test]
        [Category("FixedPerformerShoulderStump")]
        public void RaisedArmLeavesAClosedDownwardShoulder([ValueSource(nameof(Performers))] string performer)
        {
            actor = Object.Instantiate(Prefab(performer));
            Bind(actor);
            var body = (SkinnedMeshRenderer)wardrobe.GetType().GetField("torso").GetValue(wardrobe);
            var mesh = new Mesh();
            Vector3[] Bake(SkinnedMeshRenderer skin) => BakeWorld(skin, mesh);
            Apply(0, 0);
            try
            {
                foreach (bool left in new[] { true, false })
                {
                    int limb = left ? 2 : 3, mask = left ? 1 : 2;
                    var end = Skin("ends", limb);
                    var other = Skin("segments", left ? 3 : 2);
                    var shoulder = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                    var upper = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var lower = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var chest = shoulder.parent;
                    var bind = end.sharedMesh.bindposes;
                    var chestBind = bind[Array.IndexOf(end.bones, chest)];
                    var socket = chestBind * bind[Array.IndexOf(end.bones, upper)].inverse;
                    var rim = CutRim(end, body, chest);
                    Sample(0, "Hanging", .32f);
                    var healthy = Bake(body);
                    var intact = Bake(other);
                    Apply(0, mask, true);
                    Assert.That(end.enabled && !Skin("sleeves", limb).enabled && !Segment(limb), Is.True);
                    Assert.That(MaxDistance(intact, Bake(other)), Is.LessThan(.001f), "Cut changed the intact arm");

                    foreach (string motion in new[] { "Hanging", "Idle" })
                    {
                        Sample(mask, motion, .32f);
                        var cap = Bake(end);
                        var cloth = Bake(body);
                        float gap = rim.Max(pair => Vector3.Distance(cap[pair.cap], cloth[pair.torso]));
                        Vector3 center = cap.Aggregate(Vector3.zero, (sum, p) => sum + p) / cap.Length;
                        var chestSpace = chest.localToWorldMatrix * chestBind;
                        var restCap = Array.ConvertAll(end.sharedMesh.vertices, chestSpace.MultiplyPoint3x4);
                        var restCenter = restCap.Aggregate(Vector3.zero, (sum, p) => sum + p) / restCap.Length;
                        float restRadius = restCap.Max(p => Vector3.Distance(p, restCenter));
                        float radiusRatio = cap.Max(p => Vector3.Distance(p, center)) / restRadius;
                        Vector3 up = (chest.position - Bone(HumanBodyBones.Hips).position).normalized;
                        float drop = Vector3.Dot(chest.TransformPoint(socket.GetColumn(3)) - center, up);
                        // Raise and twist just the absent arm, including the clavicle. Skin the
                        // actual meshes twice in the same body pose to expose even one flaring tip.
                        shoulder.Rotate(0f, 0f, 35f, Space.Self);
                        upper.Rotate(90f, 40f, 0f, Space.Self);
                        lower.Rotate(0f, 0f, 70f, Space.Self);
                        float tipDrift = Mathf.Max(MaxDistance(cap, Bake(end)), MaxDistance(cloth, Bake(body)));
                        string label = $"{performer} {(left ? "left" : "right")} {motion}";
                        TestContext.Out.WriteLine($"{label}: drop {drop:F4} m, radius/rest {radiusRatio:F3}, rim gap {gap:F4} m, max cloth/cap drift {tipDrift:F4} m");
                        Assert.That(drop, Is.GreaterThan(.015f), label + " cap must sit below its chest-relative socket");
                        Assert.That(radiusRatio, Is.LessThan(1.25f), label + " flared beyond the authored cap radius");
                        Assert.That(gap, Is.LessThan(.002f), label + " exposed cap-to-torso seam");
                        Assert.That(tipDrift, Is.LessThan(.001f), label + " cloth followed the missing arm");
                    }
                    Apply(mask, 0);
                    Sample(0, "Hanging", .32f);
                    Assert.That(!end.enabled && Segment(limb), Is.True);
                    Assert.That(MaxDistance(healthy, Bake(body)), Is.LessThan(.001f), "Repair must restore animated shoulder weights");
                }
            }
            finally { Object.Destroy(mesh); }
        }

        [Test, Category("FixedPerformerDistalStump")]
        public void OpenElbowRestsUntilTheForearmIsAttached([ValueSource(nameof(Performers))] string performer)
        {
            actor = Object.Instantiate(Prefab(performer), new Vector3(2, 1, -3), Quaternion.Euler(0, 53, 0));
            Bind(actor);
            var body = (SkinnedMeshRenderer)wardrobe.GetType().GetField("torso").GetValue(wardrobe);
            var native = wardrobe.GetType().GetField("body").GetValue(wardrobe);
            var donor = Enum.ToObject(native.GetType(), (Convert.ToInt32(native) + 1) % 4);
            var mesh = new Mesh();
            Vector3[] Bake(SkinnedMeshRenderer skin) => BakeWorld(skin, mesh);
            Apply(0, 0);
            try
            {
                foreach (bool left in new[] { true, false })
                {
                    int limb = left ? 2 : 3, mask = left ? 1 : 2;
                    var sleeve = Skin("sleeves", limb);
                    var cap = Skin("midEnds", limb);
                    var graft = Skin("segments", limb);
                    var other = Skin("segments", left ? 3 : 2);
                    var shoulder = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                    var upper = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var lower = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var chest = shoulder.parent;
                    var bind = cap.sharedMesh.bindposes;
                    var socket = bind[Array.IndexOf(cap.bones, chest)] * bind[Array.IndexOf(cap.bones, upper)].inverse;
                    var rim = CutRim(cap, sleeve, chest);

                    Call(wardrobe, "Attach", Mask(mask), donor, true);
                    Sample(0, "Hanging", .32f);
                    var healthyBody = Bake(body);
                    var healthySleeve = Bake(sleeve);
                    var healthyGraft = Bake(graft);
                    var intact = Bake(other);
                    Call(wardrobe, "DetachDistal", Mask(mask));
                    Assert.That(Value("LostParts"), Is.Zero, "Studio elbow cut must leave the gameplay mask intact");
                    Assert.That(sleeve.enabled && cap.enabled && !graft.enabled && !Skin("ends", limb).enabled, Is.True);
                    var cloth = Bake(sleeve);
                    var end = Bake(cap);
                    var torso = Bake(body);
                    float gap = rim.Max(pair => Vector3.Distance(end[pair.cap], cloth[pair.torso]));
                    var center = end.Aggregate(Vector3.zero, (sum, p) => sum + p) / end.Length;
                    float drop = Vector3.Dot(chest.TransformPoint(socket.GetColumn(3)) - center,
                        (chest.position - Bone(HumanBodyBones.Hips).position).normalized);
                    Assert.That(MaxDistance(intact, Bake(other)), Is.LessThan(.001f), "Distal cut changed the other arm");
                    shoulder.Rotate(0f, 0f, 35f, Space.Self);
                    upper.Rotate(90f, 40f, 0f, Space.Self);
                    lower.Rotate(0f, 0f, 70f, Space.Self);
                    float drift = Mathf.Max(MaxDistance(end, Bake(cap)), MaxDistance(cloth, Bake(sleeve)), MaxDistance(torso, Bake(body)));
                    TestContext.Out.WriteLine($"{performer} {(left ? "left" : "right")} elbow: drop {drop:F4} m, rim gap {gap:F4} m, max drift {drift:F4} m");
                    Assert.That(drop, Is.GreaterThan(.015f), "Exposed elbow must hang below its shoulder");
                    Assert.That(gap, Is.LessThan(.002f), "Elbow cap-to-sleeve seam");
                    Assert.That(drift, Is.LessThan(.001f), "Unsupported cloth followed the arm raise");

                    // Clearing a superimposed whole-arm loss must reveal the still-open elbow.
                    Apply(0, mask);
                    Apply(mask, 0);
                    Assert.That(cap.enabled && sleeve.enabled && !graft.enabled, Is.True);
                    Assert.That(MaxDistance(end, Bake(cap)), Is.LessThan(.001f), "Failed to preserve distal opening");
                    Sample(0, "Hanging", .32f);
                    Call(wardrobe, "Attach", Mask(mask), donor, true);
                    Assert.That(sleeve.enabled && graft.enabled && !cap.enabled, Is.True);
                    Assert.That(MaxDistance(healthyBody, Bake(body)), Is.LessThan(.001f), "Shoulder did not reattach");
                    Assert.That(MaxDistance(healthySleeve, Bake(sleeve)), Is.LessThan(.001f), "Sleeve did not regain raised pose");
                    Assert.That(MaxDistance(healthyGraft, Bake(graft)), Is.LessThan(.001f), "Attached donor forearm changed");
                    Call(wardrobe, "Attach", Mask(mask), native, false);
                }
            }
            finally { Object.Destroy(mesh); }
        }

        static float MaxDistance(Vector3[] a, Vector3[] b) => a.Zip(b, Vector3.Distance).Max();

        // FBX splits vertices at UV/normal seams. Weld coincident cap vertices before
        // counting triangle edges so only the outside rim is paired to the body cloth.
        static List<(int cap, int torso)> CutRim(SkinnedMeshRenderer cap, SkinnedMeshRenderer torso, Transform chest)
        {
            // Put both authored boundaries in the same chest-relative pose in world metres.
            Vector3[] BindWorld(SkinnedMeshRenderer skin)
            {
                var frame = chest.localToWorldMatrix * skin.sharedMesh.bindposes[Array.IndexOf(skin.bones, chest)];
                return Array.ConvertAll(skin.sharedMesh.vertices, frame.MultiplyPoint3x4);
            }
            var points = BindWorld(cap);
            var cloth = BindWorld(torso);
            var ids = new Dictionary<Vector3Int, int>();
            var welded = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var key = Vector3Int.RoundToInt(points[i] * 100000f);
                if (!ids.TryGetValue(key, out int id)) ids.Add(key, id = i);
                welded[i] = id;
            }
            var edges = new Dictionary<(int, int), int>();
            var triangles = cap.sharedMesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    int a = welded[triangles[i + j]], b = welded[triangles[i + (j + 1) % 3]];
                    if (a == b) continue;
                    var edge = a < b ? (a, b) : (b, a);
                    edges.TryGetValue(edge, out int count);
                    edges[edge] = count + 1;
                }
            var rim = edges.Where(e => e.Value == 1).SelectMany(e => new[] { e.Key.Item1, e.Key.Item2 }).Distinct();
            var pairs = new List<(int, int)>();
            foreach (int i in rim)
            {
                int closest = 0;
                for (int j = 1; j < cloth.Length; j++)
                    if ((points[i] - cloth[j]).sqrMagnitude < (points[i] - cloth[closest]).sqrMagnitude) closest = j;
                Assert.That(Vector3.Distance(points[i], cloth[closest]), Is.LessThan(.001f), cap.name + " unpaired bind rim");
                pairs.Add((i, closest));
            }
            Assert.That(pairs.Count, Is.GreaterThan(2), cap.name + " needs a measurable cut boundary");
            return pairs;
        }

        [Test]
        public void GallerySamplesPlantAndLiftTheSurvivingFoot([ValueSource(nameof(Performers))] string performer)
        {
            actor = Object.Instantiate(Prefab(performer), new Vector3(2, 1, -3), Quaternion.Euler(0, 67, 0));
            Bind(actor);
            var hips = Bone(HumanBodyBones.Hips);
            foreach (int lost in new[] { 4, 8 })
            {
                Apply(0, lost);
                var foot = Bone(lost == 4 ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                Sample(lost, "Idle", .25f);
                var idle = Local(foot);
                float lean = Local(hips).x;
                Sample(lost, "Idle", .75f);
                Assert.That(Vector3.Distance(Local(foot), idle), Is.LessThan(.003f), "Idle support drift");
                Assert.That(lean * idle.x, Is.GreaterThan(0), "Pelvis must shift onto surviving side");
                foreach (string gait in new[] { "Walk", "Run" })
                {
                    Sample(lost, gait, .01f);
                    float contact = Local(foot).y;
                    float hipAtContact = Local(hips).y;
                    Sample(lost, gait, .28f);
                    Assert.That(Local(foot).y, Is.EqualTo(contact).Within(.003f), "Grounded contact height");
                    Assert.That(Local(hips).y, Is.LessThan(hipAtContact - .01f), "Load the knee before push-off");
                    Sample(lost, gait, gait == "Walk" ? .84f : .74f);
                    Assert.That(Local(foot).y, Is.GreaterThan(contact + .025f), gait + " foot clearance");
                    var apex = Local(foot);
                    Sample(lost, gait, gait == "Walk" ? .84f : .74f);
                    Assert.That(Vector3.Distance(Local(foot), apex), Is.LessThan(.003f), "Paused seek drift");
                }
            }
        }

        [Test]
        public void MirroredHangKeepsOnePalmAtGripAndRecoversTheClip([ValueSource(nameof(Performers))] string performer)
        {
            actor = Object.Instantiate(Prefab(performer));
            Bind(actor);
            foreach (string motion in new[] { "Hanging", "RopeHang_Cut3" })
            {
                foreach (int loss in new[] { 13, 14 })
                {
                    Apply(0, loss);
                    bool left = loss == 14;
                    var hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var finger = Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    var shoulder = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    Vector3 Grip() => Vector3.Lerp(hand.position, finger.position, .7f);
                    Sample(loss, motion, .2f);
                    Vector3 anchor = Grip();
                    Assert.That(anchor.y, Is.GreaterThan(shoulder.position.y + .1f));
                    Sample(loss, motion, .7f);
                    Assert.That(Vector3.Distance(Grip(), anchor), Is.LessThan(.003f));
                    Assert.That(Segment(left ? 2 : 3), Is.True);
                    Assert.That(Segment(left ? 3 : 2), Is.False);
                }
                var resolve = model.GetType().GetMethod("ResolveInjuryState");
                Assert.That(resolve.Invoke(null, new[] { Mask(3), motion }), Is.EqualTo("Fall"));
                Assert.That(resolve.Invoke(null, new[] { Mask(15), motion }), Is.EqualTo("Death"));
                Apply(14, 3);
                Sample(3, motion, .3f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Fall"), Is.True);
                Assert.That(Segment(0) && Segment(1) && !Segment(2) && !Segment(3), Is.True);
                Apply(3, 0);
                animator.Play(motion, 0, .3f);
                animator.Update(0);
                var hips = Bone(HumanBodyBones.Hips);
                var baseline = Local(hips);
                Call(model, "SampleInjuryPose", Mask(0), motion, .3f);
                Assert.That(Vector3.Distance(Local(hips), baseline), Is.LessThan(.0001f));
                Assert.That(Segment(2) && Segment(3), Is.True);
            }
        }

        [UnityTest]
        public IEnumerator PlayerConditionSnapshotCutsAndRepairsActualSide()
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Vector3.down * .05f;
            floor.transform.localScale = new Vector3(100f, .1f, 100f);
            // The prefab is saved 1 m above its origin. Test the ground pose at the floor surface.
            player = Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),
                Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
            Component Part(string name) => player.GetComponent(Runtime("Player." + name));
            ((Behaviour)Part("PlayerController")).enabled = false;
            var condition = Part("PlayerCondition");
            var slot = Part("PlayerModelSlot");
            Call(slot, "SetModel", Prefab("Cat"));
            Bind((GameObject)slot.GetType().GetProperty("CurrentModel").GetValue(slot));
            var network = player.GetComponent(Runtime("Network.PlayerSync.NetworkPlayer"));
            var initial = network.GetType().GetProperty("IsApplyingInitialCondition");
            initial.SetValue(network, true);
            try { Call(condition, "SetLostParts", Mask(8)); }
            finally { initial.SetValue(network, false); }
            Assert.That(Value("PieceCount"), Is.Zero, "Initial model snapshot");
            Assert.That(Value("LostParts"), Is.EqualTo(8));
            Assert.That(Segment(0) && !Segment(1), Is.True);
            Call(Part("PlayerBalance"), "SetBalanceActive", false);
            var body = player.GetComponent<CharacterController>();
            bool GroundedIdle() => body.isGrounded && animator.GetCurrentAnimatorStateInfo(0).IsName("Idle")
                && !animator.IsInTransition(0);
            float settleUntil = Time.realtimeSinceStartup + 5f;
            while (!GroundedIdle() && Time.realtimeSinceStartup < settleUntil) yield return null;
            Assert.That(GroundedIdle(), Is.True, $"Expected grounded Idle, got {model.GetType().GetProperty("Motion").GetValue(model)}, grounded={body.isGrounded}");
            // Let LateUpdate apply the settled clip and mask before reading the rendered pose.
            yield return null;
            var hip = Bone(HumanBodyBones.Hips);
            var ankle = Bone(HumanBodyBones.LeftFoot);
            Assert.That(Local(hip).x * Local(ankle).x, Is.GreaterThan(0), "Playable idle shifts onto the left leg");

            var mover = Part("PlayerMover");
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var drive = player.AddComponent<HumanoidMovementTestInput>();
            drive.Mover = mover;
            float planted = Local(ankle).y;
            foreach (bool sprint in new[] { false, true })
            {
                drive.Sprint = sprint;
                string gait = sprint ? "Run" : "Walk";
                bool touched = false, lifted = false;
                float deadline = Time.realtimeSinceStartup + 5f;
                while ((!touched || !lifted) && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (!animator.GetCurrentAnimatorStateInfo(0).IsName(gait) || animator.IsInTransition(0)) continue;
                    float height = Local(ankle).y - planted;
                    touched |= Mathf.Abs(height) < .005f;
                    lifted |= height > .025f;
                }
                Assert.That(touched && lifted, Is.True, gait + " must alternate support and flight on the playable model");
            }
            drive.enabled = false;
            Call(condition, "SetLostParts", Mask(11)); // Both arms, only right leg missing.
            Assert.That(Value("Stage"), Is.EqualTo(3));
            Assert.That(Value("MotionStage"), Is.EqualTo(1));
            Assert.That(Segment(0) && !Segment(1) && !Segment(2) && !Segment(3), Is.True);
            Assert.That(Value("PieceCount"), Is.EqualTo(2));
            Call(condition, "SetLostParts", Mask(9)); // Restore right arm.
            Assert.That(Segment(3) && !Segment(2), Is.True);
            Assert.That(Value("PieceCount"), Is.EqualTo(1));
            Call(condition, "RestoreAll");
            Assert.That(Value("LostParts"), Is.Zero);
            Assert.That(Value("PieceCount"), Is.Zero);
            Assert.That(Segment(0) && Segment(1) && Segment(2) && Segment(3), Is.True);
        }

        [UnityTest]
        public IEnumerator VisibleMountGraspsThePalmAndOpposingDigits([ValueSource(nameof(Performers))] string performer)
        {
            player = Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"));
            Component Part(string name) => player.GetComponent(Runtime("Player." + name));
            ((Behaviour)Part("PlayerController")).enabled = false;
            Part("PlayerMover").GetType().GetProperty("Simulated").SetValue(Part("PlayerMover"), false);
            Call(Part("PlayerBalance"), "SetBalanceActive", false);
            var slot = Part("PlayerModelSlot");
            Call(slot, "SetModel", Prefab(performer));
            Bind((GameObject)slot.GetType().GetProperty("CurrentModel").GetValue(slot));
            var presentation = Part("HumanoidPlayerPresentation");
            var condition = Part("PlayerCondition");
            var probe = player.AddComponent<MountedGripTestProbe>();

            floor = new GameObject("Grip test pole system");
            var service = (Component)Runtime("HumanCannon.HumanCannonPoleSystem").GetMethod("Ensure").Invoke(null, new object[] { floor });
            var pole = new GameObject("Grip test pole").AddComponent(Runtime("HumanCannon.HumanCannonPole"));
            pole.transform.SetParent(floor.transform);
            pole.transform.rotation = Quaternion.Euler(0, 63, 0);
            int index = (int)Call(service, "Register", pole);
            // The service replaces its seat state when it first observes Offline.
            // Acquire the live seat only after that Update and the first rendered swing.
            yield return null;
            yield return null;
            var state = Call(service, "State", index);
            var network = player.GetComponent(Runtime("Network.PlayerSync.NetworkPlayer"));
            var id = network.GetType().GetProperty("OwnerClientId").GetValue(network);
            Assert.That(state.GetType().GetMethod("TryGrab").Invoke(state, new[] { id,
                state.GetType().GetProperty("Revision").GetValue(state), service.GetType().GetProperty("Clock").GetValue(service),
                pole.GetType().GetProperty("HoldSeconds").GetValue(pole), false, -1 }), Is.True);
            player.transform.SetPositionAndRotation((Vector3)pole.GetType().GetMethod("HangingPosition", new[]{typeof(float)})
                .Invoke(pole, new object[]{0f}), pole.transform.rotation);
            yield return null;
            Assert.That(Call(service, "HeldBy", id), Is.EqualTo(index), "Offline seat must survive the service Update");
            for (int mount = 0; mount < 2; mount++)
            {
                if (mount == 1)
                {
                    actor = Object.Instantiate(Resources.Load<GameObject>("Prefabs/Objects/ETCs/TightropeArtKit/Prepared/TightropeCoursePrepared"));
                    var course = actor.GetComponentInChildren(Runtime("Tightrope.TightropeCourse"));
                    var top = (Vector3)Call(course, "GetLanePosition", 0, 4f);
                    player.transform.SetPositionAndRotation(top - Vector3.up, course.transform.rotation);
                    Call(presentation, "SetPresentationRopeGrip", course, 0, 4f);
                }
                foreach (int loss in new[] { 1, 2 })
                {
                    Call(condition, "SetLostParts", Mask(0));
                    yield return new WaitForSeconds(.4f);
                    bool survivingLeft = loss == 2;
                    var wrist = Bone(survivingLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var knuckle = Bone(survivingLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    Vector3 PalmPoint() => Vector3.Lerp(wrist.position, knuckle.position, .7f);
                    Transform apparatusFrame = null;
                    Pose held = default;
                    string stage = "two hands";
                    string Context(bool left) =>
                        $"{performer} mount={(mount == 0 ? "pole" : "tightrope")} hand={(left ? "left" : "right")} " +
                        $"stage={stage} mask={Value("LostParts")} cutMask={loss} frame={Time.frameCount} " +
                        $"animTime={animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F4}";
                    void Contact(bool left) => VerifyRenderedContact(presentation, left, mount == 0, Context(left));
                    void CheckElbow(bool left)
                    {
                        VerifyLoadedElbow(left, Context(left));
                    }
                    void CheckAttachment()
                    {
                        Assert.That(Vector3.Distance(PalmPoint(), apparatusFrame.TransformPoint(held.position)),
                            Is.LessThan(.010f), $"{Context(survivingLeft)} palm helper drift");
                        Assert.That(Quaternion.Angle(knuckle.rotation, apparatusFrame.rotation * held.rotation),
                            Is.LessThan(.5f), $"{Context(survivingLeft)} supporting knuckle rotation");
                    }
                    yield return probe.AfterAlignment(() => {
                        Contact(true);
                        Contact(false);
                        CheckElbow(true);
                        CheckElbow(false);
                        apparatusFrame = ((MeshFilter)Call(presentation, "GetHangContactMesh", survivingLeft)).transform;
                        held = new Pose(apparatusFrame.InverseTransformPoint(PalmPoint()), Quaternion.Inverse(apparatusFrame.rotation) * knuckle.rotation);
                    });
                    yield return probe.AfterAlignment(CheckAttachment, 30);
                    Call(condition, "SetLostParts", Mask(loss));
                    stage = "cut frame";
                    yield return probe.AfterAlignment(() => {
                        CheckAttachment();
                        Contact(survivingLeft);
                        CheckElbow(survivingLeft);
                        Assert.That(Segment(survivingLeft ? 3 : 2), Is.False, Context(!survivingLeft));
                        Assert.That(Call(presentation, "GetHangContactMesh", !survivingLeft), Is.Null, Context(!survivingLeft));
                    });
                    stage = "single-hand sway";
                    int swayFrame = 0;
                    yield return probe.AfterAlignment(() => {
                        CheckAttachment();
                        ++swayFrame;
                        if (swayFrame == 9 || swayFrame == 18 || swayFrame == 77) CheckElbow(survivingLeft);
                    }, 77);
                    if (mount == 0)
                    {
                        pole.transform.position += new Vector3(.23f, .11f, -.18f);
                        pole.transform.rotation = Quaternion.AngleAxis(18f, Vector3.up) * pole.transform.rotation;
                        stage = "moved pole";
                        yield return probe.AfterAlignment(CheckAttachment, 3);
                    }
                    stage = "settled";
                    yield return probe.AfterAlignment(() => Contact(survivingLeft));
                }
            }
        }

        void VerifyLoadedElbow(bool left, string context)
        {
            var skin = Skin("segments", left ? 2 : 3);
            Assert.That(skin.enabled && skin.gameObject.activeInHierarchy, Is.True, context);
            var upper = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var elbow = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var wrist = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            var bind = mesh.bindposes;
            Matrix4x4 RestBone(Transform bone) => bind[Array.IndexOf(bones, bone)].inverse;
            Vector3 RestPoint(Transform bone) => RestBone(bone).MultiplyPoint3x4(Vector3.zero);
            var fore = RestPoint(wrist) - RestPoint(elbow);
            var bindRotation = (RestBone(upper).inverse * RestBone(elbow)).rotation;
            var delta = Quaternion.Inverse(bindRotation) * elbow.localRotation;
            var rollAxis = RestBone(elbow).inverse.MultiplyVector(fore).normalized;
            float roll = Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(
                Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), rollAxis), delta.w));
            float flex = Vector3.Angle(elbow.position - upper.position, wrist.position - elbow.position);
            Assert.That(flex, Is.InRange(5f, 70f), $"{context} loaded elbow flexion {flex:F1} degrees");
            Assert.That(Mathf.Abs(roll), Is.LessThan(15f), $"{context} axial roll {roll:F1} degrees");

            // Track the same outer sleeve triangle crossings from bind into the rendered pose.
            var center = RestPoint(elbow);
            var normal = (fore.normalized + (center - RestPoint(upper)).normalized).normalized;
            var rest = mesh.vertices;
            var triangles = mesh.triangles;
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked, false);
                var posed = baked.vertices;
                var frame = GripBakeFrame(skin, posed, mesh.boneWeights, triangles[0], context);
                var ring = new List<(Vector3 bind, Vector3 posed)>();
                for (int i = 0; i < triangles.Length; i += 3)
                    for (int edge = 0; edge < 3; edge++)
                    {
                        int a = triangles[i + edge], b = triangles[i + (edge + 1) % 3];
                        float da = Vector3.Dot(rest[a] - center, normal), db = Vector3.Dot(rest[b] - center, normal);
                        if ((da < 0f) == (db < 0f)) continue;
                        float t = da / (da - db);
                        ring.Add((skin.transform.TransformPoint(Vector3.Lerp(rest[a], rest[b], t)),
                            frame.MultiplyPoint3x4(Vector3.Lerp(posed[a], posed[b], t))));
                    }
                Assert.That(ring.Count, Is.GreaterThan(5), context);
                var origin = ring.Aggregate(Vector3.zero, (sum, p) => sum + p.bind) / ring.Count;
                var bindNormal = skin.transform.worldToLocalMatrix.transpose.MultiplyVector(normal).normalized;
                var x = Vector3.ProjectOnPlane(ring[0].bind - origin, bindNormal).normalized;
                var y = Vector3.Cross(bindNormal, x);
                var ordered = ring.OrderBy(p => Mathf.Atan2(Vector3.Dot(p.bind - origin, y), Vector3.Dot(p.bind - origin, x))).ToArray();
                var native = SleeveSection(ordered.Select(p => p.bind).ToArray());
                var loaded = SleeveSection(ordered.Select(p => p.posed).ToArray());
                Assert.That(loaded.x / native.x, Is.GreaterThanOrEqualTo(.75f), $"{context} minimum sleeve thickness / bind (flex={flex:F1}, roll={roll:F1})");
                Assert.That(loaded.y / native.y, Is.GreaterThanOrEqualTo(.65f), $"{context} sleeve area / bind");
            }
            finally { Object.Destroy(baked); }
        }

        // Minimum caliper width and convex hull area in the deformed ring's own plane.
        static Vector2 SleeveSection(Vector3[] ring)
        {
            var center = ring.Aggregate(Vector3.zero, (sum, p) => sum + p) / ring.Length;
            var normal = Vector3.zero;
            for (int i = 0; i < ring.Length; i++)
                normal += Vector3.Cross(ring[i] - center, ring[(i + 1) % ring.Length] - center);
            Assert.That(normal.sqrMagnitude, Is.GreaterThan(1e-16f), "Collapsed elbow section");
            normal /= normal.magnitude;
            var x = Vector3.Cross(normal, Mathf.Abs(normal.y) < .8f ? Vector3.up : Vector3.right).normalized;
            var y = Vector3.Cross(normal, x);
            var points = ring.Select(p => new Vector2(Vector3.Dot(p - center, x), Vector3.Dot(p - center, y)))
                .Distinct().OrderBy(p => p.x).ThenBy(p => p.y).ToArray();
            float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
            var hull = new List<Vector2>();
            void AddHalf(IEnumerable<Vector2> sequence)
            {
                int start = hull.Count;
                foreach (var p in sequence)
                {
                    while (hull.Count >= start + 2 && Cross(hull[^1] - hull[^2], p - hull[^1]) <= 0f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            AddHalf(points);
            AddHalf(points.Reverse());
            Assert.That(hull.Count, Is.GreaterThanOrEqualTo(3), "Collapsed elbow hull");
            float width = float.PositiveInfinity, twiceArea = 0f;
            for (int i = 0; i < hull.Count; i++)
            {
                var a = hull[i];
                var b = hull[(i + 1) % hull.Count];
                var edge = b - a;
                if (edge.sqrMagnitude == 0f) continue;
                var across = Vector2.Perpendicular(edge) / edge.magnitude;
                width = Mathf.Min(width, hull.Max(p => Vector2.Dot(p, across)) - hull.Min(p => Vector2.Dot(p, across)));
                twiceArea += Cross(a, b);
            }
            return new Vector2(width, Mathf.Abs(twiceArea) * .5f);
        }

        struct GripFace
        {
            public Vector3 a, b, c, normal;
            public Bounds bounds;

            static float EdgeSquared(Vector3 p, Vector3 a, Vector3 b)
            {
                var span = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p-a, span) / Mathf.Max(span.sqrMagnitude, 1e-16f));
                return (p - a - t*span).sqrMagnitude;
            }

            public float SquaredDistance(Vector3 p, float height)
            {
                if (Vector3.Dot(Vector3.Cross(b-a, p-a), normal) >= 0f &&
                    Vector3.Dot(Vector3.Cross(c-b, p-b), normal) >= 0f &&
                    Vector3.Dot(Vector3.Cross(a-c, p-c), normal) >= 0f) return height*height;
                return Mathf.Min(EdgeSquared(p,a,b), Mathf.Min(EdgeSquared(p,b,c), EdgeSquared(p,c,a)));
            }
        }

        static List<GripFace> SupportTriangles(MeshFilter filter, Vector3 hand, string context)
        {
            var vertices = Array.ConvertAll(filter.sharedMesh.vertices, filter.transform.TransformPoint);
            var triangles = filter.sharedMesh.triangles;
            var faces = new List<GripFace>();
            for (int i = 0; i < triangles.Length; i+=3)
            {
                var face = new GripFace { a = vertices[triangles[i]], b = vertices[triangles[i+1]], c = vertices[triangles[i+2]] };
                face.bounds = new Bounds(face.a, Vector3.zero);
                face.bounds.Encapsulate(face.b);
                face.bounds.Encapsulate(face.c);
                if (face.bounds.SqrDistance(hand) > .09f) continue;
                var cross = Vector3.Cross(face.b-face.a, face.c-face.a);
                if (cross.sqrMagnitude < 1e-16f) continue;
                face.normal = cross / cross.magnitude;
                faces.Add(face);
            }
            Assert.That(faces.Count, Is.Positive, $"{context} visible support triangles near the wrist");
            return faces;
        }

        static Matrix4x4 GripBakeFrame(SkinnedMeshRenderer skin, Vector3[] baked, BoneWeight[] weights, int sample, string context)
        {
            var mesh = skin.sharedMesh;
            var rest = mesh.vertices[sample];
            var bind = mesh.bindposes;
            var bones = skin.bones;
            Vector3 World(int index) => bones[index].TransformPoint(bind[index].MultiplyPoint3x4(rest));
            var w = weights[sample];
            var actual = World(w.boneIndex0)*w.weight0 + World(w.boneIndex1)*w.weight1 +
                         World(w.boneIndex2)*w.weight2 + World(w.boneIndex3)*w.weight3;
            var scaled = skin.transform.localToWorldMatrix;
            var metres = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            // Different import/slot scales can already be present in BakeMesh's output.
            // Resolve this with an actual hand vertex from this renderer at this pose.
            var frame = (scaled.MultiplyPoint3x4(baked[sample])-actual).sqrMagnitude <
                        (metres.MultiplyPoint3x4(baked[sample])-actual).sqrMagnitude ? scaled : metres;
            Assert.That(Vector3.Distance(frame.MultiplyPoint3x4(baked[sample]), actual), Is.LessThan(.001f),
                $"{context} {skin.name} baked grip vertex versus world skinning");
            return frame;
        }

        void VerifyRenderedContact(Component presentation, bool left, bool pole, string context)
        {
            object[] args = { left, Vector3.zero, Vector3.zero, 0f };
            Assert.That(Call(presentation, "TryGetHangContact", args), Is.True,
                $"{context} missing rendered contact");
            Vector3 station = (Vector3)args[1], axis = (Vector3)args[2];
            var filter = (MeshFilter)Call(presentation, "GetHangContactMesh", left);
            Assert.That(filter, Is.Not.Null, $"{context} missing support mesh filter");
            context += $" support={filter.name}";
            var supportRenderer = filter.GetComponent<MeshRenderer>();
            Assert.That(supportRenderer && supportRenderer.enabled && !supportRenderer.forceRenderingOff &&
                        supportRenderer.gameObject.activeInHierarchy && filter.sharedMesh, Is.True, $"{context} support must be drawable");
            var baked = new Mesh();
            try
            {
                var hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var faces = SupportTriangles(filter, hand.position, context);
                var thumb = Bone(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
                var distal = new HashSet<Transform>();
                var first = left ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal;
                for (int i = 0; i < 4; i++) distal.Add(Bone((HumanBodyBones)((int)first + i * 3)));
                var acrossCrest = Vector3.Cross(axis, Vector3.up).normalized;
                if (Vector3.Dot(acrossCrest, hand.position - station) > 0f) acrossCrest = -acrossCrest;
                var hooked = new HashSet<Transform>();
                float[] nearest = { float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity };
                int[] samples = new int[3];
                var depths = new List<float>();
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy || !skin.sharedMesh) continue;
                    var bones = skin.bones;
                    var groups = Array.ConvertAll(bones, b => b == hand ? 0 : !b || !b.IsChildOf(hand) ? -1 : b.IsChildOf(thumb) ? 1 : 2);
                    if (!Array.Exists(groups, g => g >= 0)) continue;
                    var weights = skin.sharedMesh.boneWeights;
                    int sample = Array.FindIndex(weights, w => groups[w.boneIndex0] >= 0);
                    if (sample < 0) continue;
                    skin.BakeMesh(baked);
                    var vertices = baked.vertices;
                    var frame = GripBakeFrame(skin, vertices, weights, sample, context);
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        int index = weights[i].boneIndex0, group = groups[index];
                        if (group < 0) continue;
                        samples[group]++;
                        var p = frame.MultiplyPoint3x4(vertices[i]);
                        float squared = float.PositiveInfinity;
                        bool inside = false;
                        foreach (var face in faces)
                        {
                            if (face.bounds.SqrDistance(p) >= squared) continue;
                            float height = Vector3.Dot(face.normal, p-face.a);
                            float candidate = face.SquaredDistance(p, height);
                            if (candidate >= squared) continue;
                            squared = candidate;
                            inside = height < 0f;
                        }
                        float gap = Mathf.Sqrt(squared);
                        nearest[group] = Mathf.Min(nearest[group], gap);
                        var delta = Vector3.ProjectOnPlane(p - station, axis);
                        if (distal.Contains(bones[index]) && gap < .006f && delta.y > 0f && Vector3.Dot(delta, acrossCrest) > .004f)
                            hooked.Add(bones[index]);
                        depths.Add(inside ? gap : 0f);
                    }
                }
                context += $" vertexCounts(palm/thumb/fingers)={samples[0]}/{samples[1]}/{samples[2]}";
                Assert.That(samples, Has.All.GreaterThan(0), $"{context} actual palm, thumb and finger skin samples required");
                Assert.That(nearest[0], Is.LessThan(.005f), $"{context} palm skin clearance");
                Assert.That(nearest[1], Is.LessThan(.008f), $"{context} opposing thumb clearance");
                Assert.That(nearest[2], Is.LessThan(.005f), $"{context} finger pad clearance");
                if (pole)
                {
                    Assert.That(hooked.Count, Is.GreaterThanOrEqualTo(2), $"{context} two distal finger pads must contact the descending side of the bar");
                    var rig = model.GetComponent(Runtime("CharacterArt.PerformerFingerRig"));
                    var joints = (Array)rig.GetType().GetField("joints").GetValue(rig);
                    float Flex(int local)
                    {
                        var joint = joints.GetValue((left ? 0 : 15) + local);
                        var bind = (Quaternion)joint.GetType().GetField("open").GetValue(joint);
                        var bone = (Transform)joint.GetType().GetField("bone").GetValue(joint);
                        return Quaternion.Angle(bind, bone.localRotation);
                    }
                    for (int digit = 1; digit < 5; digit++)
                    {
                        Assert.That(Flex(3*digit+1), Is.GreaterThan(5f), $"{context} digit {digit} PIP on rendered bar");
                        Assert.That(Flex(3*digit+2), Is.GreaterThan(3f), $"{context} digit {digit} DIP on rendered bar");
                    }
                }
                depths.Sort();
                Assert.That(depths[(depths.Count-1)*95/100], Is.LessThan(.005f), $"{context} 95th percentile skin penetration (m)");
            }
            finally { Object.Destroy(baked); }
        }

        [UnityTest]
        public IEnumerator PlayableHangIKPlacesEachSurvivingPalmOnWorldContact()
        {
            player = Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"));
            Component Part(string name) => player.GetComponent(Runtime("Player." + name));
            ((Behaviour)Part("PlayerController")).enabled = false;
            var slot = Part("PlayerModelSlot");
            Call(slot, "SetModel", Prefab("Penguin"));
            Bind((GameObject)slot.GetType().GetProperty("CurrentModel").GetValue(slot));
            var presentation = Part("HumanoidPlayerPresentation");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var align = presentation.GetType().GetMethod("ApplyHangPose", flags);
            var restore = presentation.GetType().GetMethod("RestoreHangAlignment", flags);
            foreach (int loss in new[] { 1, 2 })
            {
                Call(Part("PlayerCondition"), "SetLostParts", Mask(loss));
                foreach (bool rope in new[] { false, true })
                {
                    var grip = player.transform.position + new Vector3(.15f, 2f, .3f);
                    Sample(loss, rope ? "RopeHang" : "Hanging", .3f);
                    align.Invoke(presentation, new object[] { grip, rope ? Vector3.forward : Vector3.right, rope });
                    var wrist = Bone(loss == 2 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var finger = Bone(loss == 2 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    var palm = Vector3.Lerp(wrist.position, finger.position, .7f);
                    Assert.That(Vector3.Distance(palm, grip - Vector3.up * (rope ? 0f : .06f)), Is.LessThan(.015f));
                    restore.Invoke(presentation, null);
                }
            }
            yield return null;
        }
    }

    [DefaultExecutionOrder(1000)]
    public sealed class MountedGripTestProbe : MonoBehaviour
    {
        Action sample;
        Exception failure;
        int remaining;
        public IEnumerator AfterAlignment(Action action, int frames = 1)
        {
            failure = null;
            remaining = frames;
            sample = action;
            float deadline = Time.realtimeSinceStartup + Mathf.Max(5f, .5f * frames);
            while (sample != null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(sample, Is.Null, "Actual LateUpdate grip solve required");
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
        void LateUpdate()
        {
            if (sample == null) return;
            try { sample(); }
            catch (Exception e) { failure = e; }
            finally { if (--remaining == 0 || failure != null) sample = null; }
        }
    }
}
#endif
