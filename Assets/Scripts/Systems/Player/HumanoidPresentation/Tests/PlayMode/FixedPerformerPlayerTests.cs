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
    public sealed class FixedPerformerPlayerTests
    {
        static readonly string[] Candidates = { "Penguin", "Seal", "Cat", "Monkey" };
        static readonly int[] LossMasks = { 0, 4, 12, 13, 15 }; // L leg, R leg, L arm, R arm.
        const string BloodKey = "CurtainCall.Settings.ShowBloodEffect";
        GameObject player, floor;
        Component model, wardrobe, condition, mover;
        SkinnedMeshRenderer[] segments, ends;
        Renderer torso;
        Color[] colors;
        bool background, hadBloodKey;
        int savedBlood;
        object savedDev;
        static FieldInfo DevCache => Runtime("Dev.DevMode").GetField("_enabled", BindingFlags.NonPublic | BindingFlags.Static);
        static PropertyInfo ShowBlood => Runtime("StartLobby.ClientSettings").GetProperty("ShowBloodEffect");

        // The runtime components live in Assembly-CSharp, outside this test asmdef.
        static Type Runtime(string name) => Type.GetType("CurtainCall." + name + ", Assembly-CSharp", true);
        static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name).GetValue(owner);
        static T Property<T>(object owner, string name) => (T)owner.GetType().GetProperty(name).GetValue(owner);
        Component Part(string name) => player.GetComponent(Runtime("Player." + name));
        static object Call(object owner, string name, params object[] args) =>
            owner.GetType().GetMethod(name).Invoke(owner, args);

        [SetUp]
        public void SetUp()
        {
            hadBloodKey = PlayerPrefs.HasKey(BloodKey);
            savedBlood = PlayerPrefs.GetInt(BloodKey);
            savedDev = DevCache.GetValue(null);
            background = Application.runInBackground;
            DevCache.SetValue(null, true); // In-memory only, as in SettingsUpgrade_BloodEffectToggle.
            Application.runInBackground = true;
        }

        IEnumerator Mount(string name)
        {
            string path = $"Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/{name}.prefab";
            var candidate = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(candidate, Is.Not.Null, path);
            var prefab = Resources.Load<GameObject>("Prefabs/Characters/Players/Player");
            Assert.That(prefab, Is.Not.Null, "Player.prefab");
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Vector3.down * .05f;
            floor.transform.localScale = new Vector3(100, .1f, 100);
            player = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            ((Behaviour)Part("PlayerController")).enabled = false;
            Call(Part("PlayerBalance"), "SetBalanceActive", false);
            yield return null;
            var slot = Part("PlayerModelSlot");
            Call(slot, "SetModel", candidate);
            yield return null;
            model = Property<Component>(Part("HumanoidPlayerPresentation"), "Model");
            Assert.That(Property<GameObject>(slot, "CurrentPrefab"), Is.SameAs(candidate));
            Assert.That(model.gameObject, Is.SameAs(Property<GameObject>(slot, "CurrentModel")));
            wardrobe = model.GetComponent(Runtime("CharacterArt.PerformerWardrobe"));
            Assert.That(wardrobe, Is.Not.Null, name);
            segments = Field<SkinnedMeshRenderer[]>(wardrobe, "segments");
            ends = Field<SkinnedMeshRenderer[]>(wardrobe, "ends");
            torso = Field<Renderer>(wardrobe, "torso");
            condition = Part("PlayerCondition");
            mover = Part("PlayerMover");
            colors = Field<Color[]>(Resources.Load("Settings/PlayerAppearanceCatalog"), "outfitColors");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (player) Object.Destroy(player);
            if (floor) Object.Destroy(floor);
            DevCache.SetValue(null, savedDev);
            if (hadBloodKey) PlayerPrefs.SetInt(BloodKey, savedBlood);
            else PlayerPrefs.DeleteKey(BloodKey);
            Application.runInBackground = background;
            yield return null;
        }

        void SetLoss(int stage) => Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), LossMasks[stage]));

        // Seed the outfit on this unspawned fixture. Player presentation reads it on Update.
        void SetOutfit(int index)
        {
            var network = player.GetComponent(Runtime("Network.PlayerSync.NetworkPlayer"));
            var variable = network.GetType().GetField("appearanceOutfit", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(network);
            Call(variable, "Reset", index);
        }

        static bool Draws(Renderer r) => r.gameObject.activeInHierarchy && r.enabled && !r.forceRenderingOff;

        // Per-material blocks take precedence over the renderer-wide block on a draw.
        static MaterialPropertyBlock DrawBlock(Renderer renderer, int slot)
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, slot);
            if (block.isEmpty) renderer.GetPropertyBlock(block);
            return block;
        }

        static float Float(Material material, MaterialPropertyBlock block, string key) =>
            block.HasFloat(key) ? block.GetFloat(key) : material.GetFloat(key);

        void CheckPalette(Renderer renderer, int slot, int outfit)
        {
            var material = renderer.sharedMaterials[slot];
            var block = DrawBlock(renderer, slot);
            string label = $"{renderer.name}[{slot}] outfit {outfit}";
            Assert.That(Float(material, block, "_Look"), Is.EqualTo(1f), label);
            Assert.That(Float(material, block, "_Outfit"), Is.EqualTo((float)outfit), label);
            Color accent = block.HasColor("_Accent") ? block.GetColor("_Accent") : material.GetColor("_Accent");
            Assert.That(Vector4.Distance(accent, colors[outfit]), Is.LessThan(.0001f), label);
        }

        void CheckBody(int stage, int outfit, bool blood)
        {
            Assert.That(Property<int>(model, "Stage"), Is.EqualTo(stage));
            Assert.That(Property<int>(model, "PieceCount"), Is.EqualTo(stage));
            Assert.That(Draws(torso), Is.True);
            for (int slot = 0; slot < torso.sharedMaterials.Length; slot++)
            {
                CheckPalette(torso, slot, outfit);
                var block = DrawBlock(torso, slot);
                for (int i = 0; i < 4; i++)
                {
                    var cuts = block.GetVector(i < 2 ? "_LegCuts" : "_ArmCuts");
                    Assert.That(cuts[i % 2] > 0, Is.EqualTo(blood && i < stage), $"stage {stage}, wound {i}");
                    Assert.That(cuts[2 + i % 2], Is.Zero, "Unexpected distal wound");
                }
            }
            for (int i = 0; i < 4; i++)
            {
                Assert.That(Draws(segments[i]), Is.EqualTo(i >= stage), $"stage {stage}, segment {i}");
                Assert.That(Draws(ends[i]), Is.EqualTo(i < stage), $"stage {stage}, cap {i}");
                if (i >= stage)
                    for (int slot = 0; slot < segments[i].sharedMaterials.Length; slot++)
                        CheckPalette(segments[i], slot, outfit);
                else
                    Assert.That(Float(ends[i].sharedMaterial, DrawBlock(ends[i], 0), "_CutFace") > .5f,
                        Is.EqualTo(blood), $"stage {stage}, cap {i}");
            }
        }

        [UnityTest]
        public IEnumerator CutsToggleAndRepair([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            bool gameBlood = (bool)Runtime("Damage.InjuryBloodEffects").GetProperty("IsEnabledByGame").GetValue(null);
            Assert.That(gameBlood, Is.True, "Enable the GameSettings blood effect to exercise both toggle states.");
            ShowBlood.SetValue(null, true);
            SetOutfit(1);
            yield return null;
            CheckBody(0, 1, true);
            var pieces = new Rigidbody[4];
            for (int stage = 1; stage <= 4; stage++)
            {
                SetLoss(stage);
                CheckBody(stage, 1, true);
                pieces[stage - 1] = (Rigidbody)Call(model, "GetPieceBody", stage - 1);
                Assert.That(pieces[stage - 1], Is.Not.Null);
                ShowBlood.SetValue(null, false);
                yield return null;
                CheckBody(stage, 1, false);
                ShowBlood.SetValue(null, true);
                yield return null;
                CheckBody(stage, 1, true);
            }
            SetOutfit(2);
            yield return null;
            for (int stage = 3; stage >= 0; stage--)
            {
                SetLoss(stage);
                yield return null;
                CheckBody(stage, 2, true);
                Assert.That(pieces[stage] == null, Is.True, $"Repaired fragment {stage} survived");
            }
        }

        [UnityTest]
        public IEnumerator DetachedSkinsKeepCutPaletteAndMoveIndependently([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var sources = Field<SkinnedMeshRenderer[]>(model, "Limbs");
            var skins = new SkinnedMeshRenderer[4];
            bool gameBlood = (bool)Runtime("Damage.InjuryBloodEffects").GetProperty("IsEnabledByGame").GetValue(null);
            for (int i = 0; i < 4; i++)
            {
                bool blood = gameBlood && i % 2 == 0;
                ShowBlood.SetValue(null, blood);
                SetOutfit(i);
                yield return null;
                SetLoss(i + 1);
                var root = (Rigidbody)Call(model, "GetPieceBody", i);
                Assert.That(root, Is.Not.Null, $"cut {i}");
                var skin = skins[i] = root.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(skin, Is.Not.Null);
                Assert.That(Draws(skin), Is.True);
                Assert.That(skin.sharedMesh, Is.SameAs(sources[i].sharedMesh));
                var materials = skin.sharedMaterials;
                Assert.That(materials, Is.EqualTo(sources[i].sharedMaterials));
                int cap = Array.FindIndex(materials, m => m && m.name == "CutLining");
                Assert.That(cap, Is.GreaterThanOrEqualTo(0), $"cut {i} lining");
                Assert.That(skin.sharedMesh.GetIndexCount(cap), Is.GreaterThan(0u));
                float cutFace = Float(materials[cap], DrawBlock(skin, cap), "_CutFace");
                Assert.That(cutFace > .5f, Is.EqualTo(blood),
                    $"{name} cut {i} lining, slot {cap}, _CutFace={cutFace}, " +
                    $"cloth _Look={Float(materials[0], DrawBlock(skin, 0), "_Look")}, outfit {i}");
                Assert.That(skin.bones.Length, Is.Positive);
                Assert.That(skin.bones.All(b => b && b.IsChildOf(root.transform)), Is.True, $"cut {i} skeleton");
                var joint = root.GetComponentInChildren<CharacterJoint>();
                Assert.That(joint, Is.Not.Null);
                Assert.That(joint.connectedBody, Is.SameAs(root));
                Assert.That(root.isKinematic || !root.useGravity, Is.False);
                Vector3 released = root.position;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(released, root.position), Is.GreaterThan(.001f), $"cut {i} physics");
                for (int previous = 0; previous <= i; previous++)
                {
                    var slots = skins[previous].sharedMaterials;
                    for (int slot = 0; slot < slots.Length; slot++)
                        if (slots[slot].name != "CutLining") CheckPalette(skins[previous], slot, previous);
                }
            }
        }

        [UnityTest]
        public IEnumerator ImpulsePointMatchesOriginalCutInWorldSpace([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var sources = Field<SkinnedMeshRenderer[]>(model, "Limbs");
            var animator = Field<Animator>(model, "Animator");
            var upper = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm };
            // CutPoint is the argument passed to Rigidbody.AddForceAtPosition. Read it
            // before the first physics step without adding instrumentation to gameplay.
            var pieces = (IList)model.GetType().GetField("pieces", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(model);
            var cutPoint = model.GetType().GetMethod("CutPoint", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(cutPoint, Is.Not.Null, "Check the impulse observation point if HumanoidModel changes.");
            for (int i = 0; i < sources.Length; i++)
            {
                var expected = WorldCapCenter(sources[i]);
                Vector3 joint = animator.GetBoneTransform(upper[i]).position;
                SetLoss(i + 1);
                var piece = pieces.Cast<object>().Single(p => Field<int>(p, "Index") == i);
                var applied = (Vector3)cutPoint.Invoke(null, new[] { piece });
                TestContext.Out.WriteLine($"{name} cut {i}: scale {sources[i].transform.lossyScale:F3}, " +
                    $"impulse to cap {Vector3.Distance(expected, applied):F5} m, cap to joint {Vector3.Distance(expected, joint):F4} m");
                CheckDistance(joint, expected, .30f, $"{name} cut {i} reference cap to original joint");
                CheckDistance(expected, applied, .05f, $"{name} cut {i} impulse, renderer scale {sources[i].transform.lossyScale}");
                yield return new WaitForFixedUpdate();
            }
        }

        // Skin the source vertices directly into world space. This reference uses
        // neither BakeMesh nor the detached object's transform/scale convention.
        static Vector3 WorldCapCenter(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            int cap = Array.FindIndex(skin.sharedMaterials, m => m && m.name == "CutLining");
            Assert.That(cap, Is.GreaterThanOrEqualTo(0), skin.name);
            var indices = mesh.GetTriangles(cap);
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            var matrices = skin.bones.Select((b, i) => b.localToWorldMatrix * bind[i]).ToArray();
            Vector3 Vertex(int i)
            {
                var v = vertices[i];
                var w = weights[i];
                return matrices[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0
                     + matrices[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1
                     + matrices[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2
                     + matrices[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
            }
            Vector3 sum = Vector3.zero;
            float area = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = Vertex(indices[i]);
                var b = Vertex(indices[i + 1]);
                var c = Vertex(indices[i + 2]);
                float weight = Vector3.Cross(b - a, c - a).magnitude;
                sum += (a + b + c) * (weight / 3f);
                area += weight;
            }
            Assert.That(float.IsFinite(area) && area > 0, Is.True, $"{skin.name} has no finite cut surface");
            return sum / area;
        }

        static void CheckDistance(Vector3 expected, Vector3 actual, float limit, string context)
        {
            float distance = Vector3.Distance(expected, actual);
            Assert.That(float.IsFinite(distance) && distance <= limit, Is.True,
                $"{context}: {distance:F4} m (limit {limit:F3} m), from {expected:F3} to {actual:F3}");
        }

        [UnityTest]
        public IEnumerator FragmentsStayNearReleaseAcrossPhysicsSteps([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var sources = Field<SkinnedMeshRenderer[]>(model, "Limbs");
            var animator = Field<Animator>(model, "Animator");
            var upper = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm };
            var lower = new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm };
            var tracked = new Dictionary<Rigidbody, Vector3>();
            for (int i = 0; i < sources.Length; i++)
            {
                Vector3 cut = WorldCapCenter(sources[i]);
                Vector3 upperBefore = animator.GetBoneTransform(upper[i]).position;
                Vector3 lowerBefore = animator.GetBoneTransform(lower[i]).position;
                SetLoss(i + 1);
                var body = (Rigidbody)Call(model, "GetPieceBody", i);
                Assert.That(body, Is.Not.Null, $"cut {i}");
                var joint = body.GetComponentInChildren<CharacterJoint>();
                Assert.That(joint, Is.Not.Null, $"cut {i}");
                var distal = joint.GetComponent<Rigidbody>();
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                CheckDistance(upperBefore, body.position, .02f, $"{name} cut {i} proximal spawn");
                CheckDistance(lowerBefore, distal.position, .02f, $"{name} cut {i} distal spawn");
                CheckDistance(cut, WorldCapCenter(skin), .02f, $"{name} cut {i} skin at release");
                tracked.Add(body, body.position);
                tracked.Add(distal, distal.position);
                var bodies = tracked.Keys.ToArray();
                float largestStep = 0;
                // At the project's 50 Hz this allows 30 cm per step, including joint
                // settling, floor contact and spin. Also watch earlier pieces on later cuts.
                for (int tick = 1; tick <= 5; tick++)
                {
                    yield return new WaitForFixedUpdate();
                    foreach (var rb in bodies)
                    {
                        largestStep = Mathf.Max(largestStep, Vector3.Distance(tracked[rb], rb.position));
                        CheckDistance(tracked[rb], rb.position, 15f * Time.fixedDeltaTime,
                            $"{name} cut {i} {rb.name} physics step {tick}");
                        tracked[rb] = rb.position;
                    }
                }
                Vector3 after = WorldCapCenter(skin);
                TestContext.Out.WriteLine($"{name} cut {i}: largest physics step {largestStep:F4} m, " +
                    $"cap travel after five steps {Vector3.Distance(cut, after):F4} m");
                CheckDistance(cut, after, .75f, $"{name} cut {i} skin after five physics steps");
            }
        }

        [UnityTest]
        public IEnumerator RaisedArmsKeepTheirElbowWidth([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (float phase in new[]{0f,.25f,.5f,.75f})
            {
                animator.Play("Hanging",0,phase);
                animator.Update(0f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash,Is.EqualTo(Animator.StringToHash("Hanging")));
                for (int i=2;i<4;i++)
                {
                    var elbow=animator.GetBoneTransform(i==2 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var wrist=animator.GetBoneTransform(i==2 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    float width=RetainedDiameter(segments[i],elbow,wrist);
                    Assert.That(width,Is.GreaterThan(.65f),$"{name}/{elbow.name} at {phase:F2}: retained {width:P0} of its native elbow width");
                }
            }
        }

        // Intersect the original visible sleeve with the plane at its elbow.
        // Follow the same opposite surface points after skinning, including UV splits.
        static float RetainedDiameter(SkinnedMeshRenderer skin, Transform elbow, Transform wrist)
        {
            var mesh=skin.sharedMesh;
            var bind=mesh.bindposes;
            var bones=skin.bones;
            var vertices=mesh.vertices;
            var weights=mesh.boneWeights;
            var posed=bones.Select((bone,i)=>bone.localToWorldMatrix*bind[i]).ToArray();
            var rest=vertices.Select(skin.transform.TransformPoint).ToArray();
            Vector3 Joint(Transform bone)=>skin.transform.TransformPoint(bind[Array.IndexOf(bones,bone)].inverse.MultiplyPoint3x4(Vector3.zero));
            var center=Joint(elbow);
            var axis=(Joint(wrist)-center).normalized;
            var x=Vector3.Cross(axis,Mathf.Abs(axis.y)<.8f ? Vector3.up : Vector3.right).normalized;
            var y=Vector3.Cross(axis,x);
            Vector3 Deform(int i)
            {
                var w=weights[i]; var v=vertices[i];
                return posed[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0 + posed[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1
                    + posed[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2 + posed[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;
            }
            var ring=new List<(Vector3 rest,Vector3 pose)>();
            var triangles=mesh.triangles;
            for(int f=0;f<triangles.Length;f+=3)
                for(int j=0;j<3;j++){
                    int a=triangles[f+j], b=triangles[f+(j+1)%3];
                    float da=Vector3.Dot(rest[a]-center,axis),db=Vector3.Dot(rest[b]-center,axis);
                    if((da<0)==(db<0))continue;
                    float t=da/(da-db);
                    ring.Add((Vector3.Lerp(rest[a],rest[b],t),Vector3.Lerp(Deform(a),Deform(b),t)));
                }
            Assert.That(ring.Count,Is.GreaterThan(5),skin.name+" has no measurable elbow ring");
            float worst=1;
            for(int j=0;j<8;j++){
                float a=j*Mathf.PI/8;
                var direction=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                var points=ring.OrderBy(p=>Vector3.Dot(p.rest,direction)).ToList();
                var low=points[0];var high=points[points.Count-1];
                worst=Mathf.Min(worst,Vector3.Distance(low.pose,high.pose)/Vector3.Distance(low.rest,high.rest));
            }
            return worst;
        }

        [UnityTest]
        public IEnumerator StandingGaitArmsSwingAndFlexThroughTheStride([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var healthy = Enum.ToObject(Runtime("Player.BodyPart"), 0);
            foreach (string state in new[] { "Walk", "Run" })
            {
                foreach (bool left in new[] { true, false })
                {
                    var shoulder = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var elbow = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var wrist = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var flexion = new List<float>();
                    var swings = new List<float>();
                    for (int i = 0; i <= 48; i++)
                    {
                        float phase = i / 48f;
                        animator.Play(state, 0, phase);
                        animator.Update(0f);
                        Call(model, "SampleInjuryPose", healthy, state, phase);
                        var upper = (elbow.position - shoulder.position).normalized;
                        flexion.Add(Vector3.Angle(upper, wrist.position - elbow.position));
                        swings.Add(Vector3.Dot(upper, animator.transform.forward));
                    }
                    string limb = $"{name}/{state}/{wrist.name}";
                    float sweep = swings.Max() - swings.Min();
                    Assert.That(sweep, Is.GreaterThan(.25f), limb + " fore/aft swing");
                    float largestStep = swings.Zip(swings.Skip(1), (a, b) => Mathf.Abs(b - a)).Max();
                    Assert.That(largestStep, Is.LessThan(.14f * sweep), limb + " smooth reversal");
                    Assert.That(flexion.Max(), Is.LessThan(68f), limb + " relaxed elbow");
                    Assert.That(flexion.Max() - flexion.Min(), Is.GreaterThan(8f), limb + " elbow follows the stride");
                    Assert.That(Mathf.Abs(swings[48] - swings[0]), Is.LessThan(.06f), limb + " continuous loop");
                }
            }
        }

        [UnityTest]
        public IEnumerator PlatformArmsFollowPostureAndSurvivingHand([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            if (name == "Seal" || name == "Monkey") floor.transform.rotation = Quaternion.Euler(-8f, 0f, 0f);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            input.Crouch = true;
            foreach (int mask in new[] { 0, 4, 12, 13, 14 })
            {
                Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), mask));
                bool crawl = (mask & 12) == 12;
                int state = Animator.StringToHash(crawl ? mask == 12 ? "ItemCrawl_Cut2" : "ItemCrawl_Cut3" : "CrouchWalk");
                float deadline = Time.realtimeSinceStartup + 6f;
                do { yield return null; } while ((animator.IsInTransition(0) ||
                    animator.GetCurrentAnimatorStateInfo(0).shortNameHash != state) && Time.realtimeSinceStartup < deadline);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.EqualTo(state), name + " mask " + mask);
                float lowest = float.MaxValue;
                for (int frame = 0; frame < 20; ++frame)
                {
                    yield return null;
                    foreach (bool left in new[] { true, false })
                    {
                        if ((mask & (left ? 1 : 2)) != 0) continue;
                        Transform Bone(HumanBodyBones l, HumanBodyBones r) => animator.GetBoneTransform(left ? l : r);
                        var hand = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                        var middle = Bone(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                        var radial = Bone(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal).position
                                   - Bone(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal).position;
                        var palm = Vector3.Cross(radial, middle.position - hand.position).normalized * (left ? 1 : -1);
                        float facing = Vector3.Dot(palm, crawl ? floor.transform.up : Vector3.up);
                        Assert.That(facing, Is.LessThan(crawl ? -.97f : .08f), name + " palm mask " + mask);
                        var floorTop = floor.transform.TransformPoint(Vector3.up * .5f);
                        float clearance = Vector3.Dot(Vector3.Lerp(hand.position, middle.position, .7f) - floorTop, floor.transform.up);
                        lowest = Mathf.Min(lowest, clearance);
                    }
                }
                if (crawl) Assert.That(lowest, Is.InRange(-.02f, .06f), name + " supporting palm");
            }
        }

        [UnityTest]
        public IEnumerator CrouchWalkReleasesHandsAndReturnsToRest([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            input.Crouch = true;
            foreach (float forward in new[] { 0f, 1f, 0f })
            {
                input.Forward = forward;
                yield return new WaitForSeconds(.4f);
                string state = forward == 0f ? "Crouch" : "CrouchWalk";
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(state), Is.True, name + "/" + state);
                for (int frame = 0; frame < 24; ++frame)
                {
                    yield return null;
                    foreach (bool left in new[] { true, false })
                    {
                        Transform Bone(HumanBodyBones l, HumanBodyBones r) => animator.GetBoneTransform(left ? l : r);
                        var shoulder = Bone(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                        var elbow = Bone(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                        var hand = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                        var middle = Bone(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                        var index = Bone(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal);
                        var little = Bone(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal);
                        var palm = Vector3.Cross(index.position - little.position, middle.position - hand.position).normalized
                            * (left ? 1f : -1f);
                        var centre = Vector3.Lerp(hand.position, middle.position, .68f);
                        int side = left ? 0 : 1;
                        float glove = FirstSurface(segments[side+2], centre, palm);
                        float cloth = Mathf.Min(FirstSurface(segments[side], centre, palm),
                            FirstSurface((SkinnedMeshRenderer)torso, centre, palm));
                        Assert.That(float.IsFinite(glove), Is.True, name + " palm surface");
                        if (forward == 0f)
                            Assert.That(cloth - glove, Is.InRange(-.008f, .008f), name + " resting palm gap");
                        else
                        {
                            Assert.That(cloth - glove, Is.GreaterThan(.012f), name + " walking palm clearance");
                            Vector3 outward = animator.transform.right * (left ? -1f : 1f);
                            Assert.That(Vector3.Dot(hand.position - elbow.position, outward), Is.LessThan(0f),
                                name + " walking wrist inside elbow");
                        }
                        Assert.That(Vector3.Angle(elbow.position - shoulder.position, hand.position - elbow.position),
                            Is.GreaterThan(28f), name + " folded elbow");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator FeetMeetVisibleTightrope([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var courseObject = Object.Instantiate(Resources.Load<GameObject>(
                "Prefabs/Objects/ETCs/TightropeArtKit/Prepared/TightropeCoursePrepared"), Vector3.up * 3f, Quaternion.identity);
            try
            {
                var course = courseObject.GetComponentInChildren(Runtime("Tightrope.TightropeCourse"));
                var start = (Vector3)Call(course, "GetLanePosition", 0, 4f);
                var forward = ((Vector3)Call(course, "GetLanePosition", 0, 5f) - start).normalized;
                Call(mover, "Relocate", start, Quaternion.LookRotation(forward));
                mover.GetType().GetProperty("CourseForwardOverride").SetValue(mover, forward);
                var settings = Runtime("Settings.GameSettings").GetProperty("Tightrope").GetValue(null);
                var movement = Property<object>(settings, "RopeMovement");
                mover.GetType().GetProperty("FreeMovement").SetValue(mover, false);
                mover.GetType().GetProperty("CourseSpeedOverride").SetValue(mover, Property<float>(movement, "MoveSpeed"));
                Call(Part("PlayerBalance"), "SetBalanceActive", true);
                var input = player.AddComponent<HumanoidMovementTestInput>();
                input.Mover = mover;
                var animator = Field<Animator>(model, "Animator");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var step in new[] { (0f, false, 0), (1f, false, 0), (0f, false, 0),
                    (-1f, true, 0), (0f, false, 0), (0f, false, 4) })
                {
                    Call(Part("PlayerBalance"), "ResetBalance");
                    input.Forward = step.Item1;
                    input.Crouch = step.Item2;
                    Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), step.Item3));
                    yield return new WaitForSeconds(.4f);
                    if (step.Item3 == 4)
                    {
                        Call(mover, "RequestJump");
                        float deadline = Time.time + 3f;
                        while (!Property<bool>(mover, "IsAirborne") && Time.time < deadline) yield return null;
                        Assert.That(Property<bool>(mover, "IsAirborne"), Is.True, name + " took off");
                        while (Property<bool>(mover, "IsAirborne") && Time.time < deadline) yield return null;
                        Assert.That(Property<bool>(mover, "IsAirborne"), Is.False, name + " touched down");
                    }
                    if (step.Item1 != 0f)
                    {
                        var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                        var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                        var side = Vector3.Cross(Vector3.up, forward).normalized;
                        // Sample after the pose solve. During Update the root may already
                        // have advanced while the bones still carry the previous pose.
                        var probe = player.AddComponent<CutReactionPoseProbe>();
                        var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                        Vector3 a = left.position, b = right.position;
                        float lowestHip = float.PositiveInfinity, highestHip = float.NegativeInfinity;
                        probe.ReadBones = () =>
                        {
                            a = left.position;
                            b = right.position;
                            float height = hips.position.y - player.transform.position.y;
                            lowestHip = Mathf.Min(lowestHip, height);
                            highestHip = Mathf.Max(highestHip, height);
                        };
                        bool leftAhead = Vector3.Dot(a - b, forward) > 0f;
                        int steps = 0, contacts = 0, support = 0;
                        float anchor = 0f;
                        float deadline = Time.time + 1f;
                        while (Time.time < deadline)
                        {
                            yield return null;
                            var feet = a - b;
                            Assert.Less(Mathf.Abs(Vector3.Dot(feet, side)), .16f, name + " lateral foot sweep");
                            bool ahead = Vector3.Dot(feet, forward) > 0f;
                            if (ahead != leftAhead) steps++;
                            leftAhead = ahead;

                            // Exclude double support where the braid may lift either sole.
                            if (Mathf.Abs(feet.y) < .014f) continue;
                            int loaded = feet.y < 0f ? -1 : 1;
                            float station = Vector3.Dot(loaded < 0 ? a : b, forward);
                            if (loaded != support) anchor = station;
                            else
                            {
                                Assert.That(station, Is.EqualTo(anchor).Within(.001f), name + " planted shoe slipped");
                                contacts++;
                            }
                            support = loaded;
                        }
                        probe.ReadBones = null;
                        Object.Destroy(probe);
                        Assert.Greater(contacts, 2, name + " consecutive planted samples");
                        if (step.Item1 > 0f)
                        {
                            Assert.That(steps, Is.InRange(4, 5), name + " steps per second");
                            Assert.Less(highestHip - lowestHip, .08f, name + " vertical hip bounce");
                        }
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        yield return null;
                        var support = new object[] { mover, 0 };
                        Assert.That((bool)Call(course, "TryGetSupportingRope", support), Is.True, name + " physical lane");
                        if (step.Item3 == 0)
                        {
                            var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                            var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                            float separation = Mathf.Abs(Vector3.Dot(left.position - right.position, forward.normalized));
                            if (separation < .09f)
                                Assert.Greater(Mathf.Abs(left.position.y - right.position.y), .04f, name + " passing shoe lift");
                            if (step.Item1 == 0f)
                                Assert.That(separation, Is.InRange(.34f, .38f), name + " settled stance");
                            else
                                Assert.That(separation, Is.LessThan(.69f), name + " walking stride");
                        }
                        float grounded = float.PositiveInfinity;
                        for (int side = step.Item3 == 4 ? 1 : 0; side < 2; side++)
                        {
                            var ankle = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                            float distance = (float)Call(course, "GetDistance", ankle.position);
                            float lowest = float.PositiveInfinity;
                            foreach (float along in new[] { -.06f, 0f, .06f, .12f })
                            {
                                var query = new object[] { support[1], distance + along, null, null };
                                Assert.That((bool)Call(course, "TryGetGripGeometry", query), Is.True);
                                var axis = Property<Vector3>(query[2], "Axis");
                                var normal = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
                                var center = (Vector3)query[3];
                                var radius = (float)Call(query[2], "RadiusAt", center, normal);
                                float hit = FirstSurface(segments[side], center - normal, normal);
                                lowest = Mathf.Min(lowest, hit - 1f - radius);
                            }
                            grounded = Mathf.Min(grounded, lowest);
                            if (step.Item1 == 0f)
                                Assert.That(lowest, Is.InRange(-.025f, .025f), name + " resting shoe " + side);
                        }
                        Assert.That(grounded, Is.InRange(-.025f, .025f), name + " loaded sole");
                    }
                }
                var joints = Field<System.Array>(animator.GetComponent("PerformerFingerRig"), "joints");
                input.Crouch = false;
                input.Forward = 1f;
                foreach (int lost in new[] { 12, 13, 14 })
                {
                    Call(mover, "Relocate", start, Quaternion.LookRotation(forward));
                    // Each grip starts a fresh run. Accumulated sway can otherwise
                    // replace the last grip with a fall before the sample.
                    Call(Part("PlayerBalance"), "ResetBalance");
                    Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), lost));
                    yield return new WaitForSeconds(.4f);
                    for (int frame = 0; frame < 12; frame++)
                    {
                        yield return null;
                        Assert.IsFalse(Property<bool>(Part("PlayerBalance"), "HasFallen"), name + " grip on rope");
                        for (int side = 0; side < 2; side++)
                        {
                            if ((lost & (1 << side)) != 0) continue;
                            int i = side * 15 + 6;
                            var middle = joints.GetValue(i);
                            var wrist = Field<Transform>(middle, "bone").parent;
                            var open = wrist.rotation * Field<Quaternion>(middle, "open");
                            var finger = Field<Vector3>(joints.GetValue(i + 1), "bindPosition").normalized;
                            // A small flex from the open middle finger travels toward the palmar surface.
                            var bent = Quaternion.AngleAxis(2f, Field<Vector3>(middle, "axis")) * finger;
                            Assert.That(Vector3.Dot(open * (bent - finger).normalized, Vector3.down),
                                Is.GreaterThan(.93f), name + " rope palm / loss " + lost + " side " + side +
                                " clip " + animator.GetCurrentAnimatorClipInfo(0)[0].clip.name);
                        }
                    }
                }
            }
            finally { Object.Destroy(courseObject); }
        }


        [UnityTest]
        public IEnumerator SuccessfulCatchAlignsAndReleasesEachWrist([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            var apply = model.GetType().GetMethod("TryRopeCatch", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (bool left in new[] { true, false })
            {
                Transform Bone(HumanBodyBones l, HumanBodyBones r) => animator.GetBoneTransform(left ? l : r);
                var upper = Bone(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                var lower = Bone(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                var wrist = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                var middle = Bone(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                var before = new[] { upper.localRotation, lower.localRotation, wrist.localRotation };
                object[] args = { left, player.transform, null };
                Assert.IsTrue((bool)apply.Invoke(model, args));
                var forearm = wrist.position - lower.position;
                Assert.That(Vector3.Angle(forearm, middle.position - wrist.position), Is.LessThan(8f));
                Assert.That(Vector3.Angle(lower.position - upper.position, forearm), Is.InRange(35f, 70f));
                args[2].GetType().GetMethod("Restore", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(args[2], null);
                Assert.That(Quaternion.Angle(upper.localRotation, before[0]), Is.LessThan(.1f));
                Assert.That(Quaternion.Angle(lower.localRotation, before[1]), Is.LessThan(.1f));
                Assert.That(Quaternion.Angle(wrist.localRotation, before[2]), Is.LessThan(.1f));
            }
        }

        // Intersect the rendered surfaces independently of the gameplay contact solver.
        static float FirstSurface(SkinnedMeshRenderer skin, Vector3 origin, Vector3 direction)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh, true);
                var vertices = mesh.vertices.Select(skin.transform.TransformPoint).ToArray();
                var triangles = mesh.triangles;
                float first = float.PositiveInfinity;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], e = vertices[triangles[i+1]] - a, f = vertices[triangles[i+2]] - a;
                    Vector3 h = Vector3.Cross(direction, f), q = Vector3.Cross(origin - a, e);
                    float det = Vector3.Dot(e, h);
                    if (Mathf.Abs(det) < 1e-10f) continue;
                    float u = Vector3.Dot(origin - a, h) / det, v = Vector3.Dot(direction, q) / det;
                    if (u < 0f || v < 0f || u+v > 1f) continue;
                    float distance = Vector3.Dot(f, q) / det;
                    if (distance >= 0f) first = Mathf.Min(first, distance);
                }
                return first;
            }
            finally { Object.Destroy(mesh); }
        }

        [UnityTest]
        public IEnumerator PiggybackSupportsFourPerformers()
        {
            yield return Mount(Candidates[0]);
            var actors = new GameObject[4];
            var riders = new Component[4];
            var animators = new Animator[4];
            var ride = model.GetType().GetMethod("RideStack", BindingFlags.Instance | BindingFlags.NonPublic);
            var crown = model.GetType().GetMethod("Crown", BindingFlags.Instance | BindingFlags.NonPublic);
            var prefab = Resources.Load<GameObject>("Prefabs/Characters/Players/Player");
            actors[0] = player;
            riders[0] = model;
            try
            {
                for (int i = 1; i < actors.Length; i++)
                {
                    actors[i] = Object.Instantiate(prefab, Vector3.up * (i * 2f), Quaternion.identity);
                    ((Behaviour)actors[i].GetComponent(Runtime("Player.PlayerController"))).enabled = false;
                    var slot = actors[i].GetComponent(Runtime("Player.PlayerModelSlot"));
                    string path = $"Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/{Candidates[i]}.prefab";
                    Call(slot, "SetModel", AssetDatabase.LoadAssetAtPath<GameObject>(path));
                    riders[i] = Property<GameObject>(slot, "CurrentModel").GetComponent(model.GetType());
                }
                for (int i = 0; i < actors.Length; i++)
                {
                    animators[i] = Field<Animator>(riders[i], "Animator");
                    animators[i].enabled = true;
                    animators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                yield return null;

                // Rotate the bottom player so each character takes every supported stance.
                int[] masks = { 0, 4, 12, 13, 14, 8 };
                for (int pass = 0; pass < masks.Length * actors.Length; pass++)
                {
                    int bottom = pass % actors.Length;
                    for (int level = 0; level < actors.Length; level++)
                    {
                        int i = (bottom + level) % actors.Length;
                        int mask = level == 0 ? 0 : masks[(pass / actors.Length + level - 1) % masks.Length];
                        var loss = Enum.ToObject(Runtime("Player.BodyPart"), mask);
                        Call(riders[i], "Apply", loss, loss, false, null);
                        animators[i].Play("Idle", 0, .2f);
                        animators[i].Update(0f);
                        actors[i].transform.position = Vector3.up * (level * 1.5f);
                        if (level == 0) continue;

                        var carrier = riders[(i + actors.Length - 1) % actors.Length];
                        var support = (Vector3)crown.Invoke(carrier, null);
                        ride.Invoke(riders[i], new object[] { carrier, actors[i].transform, level < 3, true, 0f, false });
                        if ((mask & 12) == 12)
                        {
                            var hips = animators[i].GetBoneTransform(HumanBodyBones.Hips);
                            Vector3 delta = hips.position - support;
                            Assert.Less(Vector3.ProjectOnPlane(delta, Vector3.up).magnitude, .015f);
                            Assert.That(delta.y, Is.InRange(.045f, .12f));
                            continue;
                        }
                        var costume = riders[i].GetComponent(wardrobe.GetType());
                        var skins = Field<SkinnedMeshRenderer[]>(costume, "segments");
                        for (int side = 0; side < 2; side++)
                        {
                            if ((mask & (4 << side)) != 0) continue;
                            var skin = skins[side];
                            bool pair = mask == 0;
                            float offset = pair ? (side == 0 ? -.08f : .08f) : 0f;
                            var origin = support + Vector3.right * offset - Vector3.up * .15f;
                            float gap = FirstSurface(skin, origin, Vector3.up) - .15f;
                            string label = $"{Candidates[i]} level {level+1} mask {mask} side {side}";
                            Assert.That(gap, Is.InRange(-.045f, .035f), label);
                        }
                    }
                }
            }
            finally
            {
                for (int i = 1; i < actors.Length; i++) if (actors[i]) Object.Destroy(actors[i]);
            }
        }

        [UnityTest]
        public IEnumerator StationGestureReleasesKeysAndClearsTemporaryBattery()
        {
            yield return Mount("Penguin");
            var view = Part("HumanoidPlayerPresentation");
            var point = player.transform.position + player.transform.forward * .52f + Vector3.up * .79f;
            var animator = Field<Animator>(model, "Animator");
            var finger = animator.GetBoneTransform(HumanBodyBones.RightIndexDistal);
            var gesture = Runtime("Player.StationGesture");
            void Send(string name) => Call(view, "ReceiveItemMotion", (int)Enum.Parse(gesture, name), point, false);
            bool Visible()
            {
                var prop = Property<GameObject>(view, "HeldItemVisual");
                return prop && prop.activeInHierarchy;
            }

            Send("Keyboard");
            yield return new WaitForSeconds(1.6f);
            float ready = finger.position.y;
            Send("Tap");
            Send("Release");
            yield return new WaitForSeconds(.4f);
            Assert.Less(finger.position.y, ready - .08f, "Closing the panel must release the typing pose.");

            Send("InsertCell");
            yield return new WaitForSeconds(.4f);
            Assert.IsTrue(Visible());
            yield return new WaitForSeconds(.65f);
            Assert.IsFalse(Visible(), "The hand must open after insertion.");
            Send("RemoveCell");
            yield return new WaitForSeconds(.25f);
            Assert.IsFalse(Visible());
            yield return new WaitForSeconds(.6f);
            Assert.IsTrue(Visible());
            // No inventory in this fixture. Once the stow timer runs, the
            // temporary battery must not be selected again by that timer.
            yield return new WaitForSeconds(1.6f);
            Assert.IsFalse(Visible());
        }

        [UnityTest]
        public IEnumerator SelectedToolKeepsCrawlSupportWhenStopping([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            input.Forward = 0f;
            var view = Part("HumanoidPlayerPresentation");
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var probe = player.AddComponent<CutReactionPoseProbe>();
            var carryType = Runtime("WaitingRoom.PropCarry");
            var carry = carryType.GetProperty("Instance").GetValue(null) as Component;
            var fixture = carry ? null : new GameObject("Test inventory");
            if (fixture) carry = fixture.AddComponent(carryType);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var held = (IDictionary)carryType.GetField("receivedHeld", flags).GetValue(carry);
            var selected = (IDictionary<ulong, int>)carryType.GetField("selected", flags).GetValue(carry);
            var previous = held[0UL];
            bool wasSelected = selected.TryGetValue(0UL, out int previousUid);
            float delta = Time.captureDeltaTime;
            try
            {
                Time.captureFramerate = 24;
                float ground = floor.GetComponent<Collider>().bounds.max.y;
                var listType = held.GetType().GetGenericArguments()[1];
                var items = (IList)Activator.CreateInstance(listType);
                items.Add(Activator.CreateInstance(listType.GetGenericArguments()[0], 777, "magician-hairpin", "머리핀", -1));
                held[0UL] = items;
                foreach (int mask in new[] { 12, 13, 14 })
                {
                    Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), mask));
                    var support = animator.GetBoneTransform(mask == 13 ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    var upper = animator.GetBoneTransform(mask == 13 ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                    yield return new WaitForSeconds(.3f);
                    float height = float.PositiveInfinity;
                    // At 24 fps a single-frame elbow flip rotated the upper arm
                    // by more than 120 degrees despite stable end poses.
                    float maxTurn = 0f;
                    var previousArm = upper.localRotation;
                    var previousHand = support.localRotation;
                    probe.ReadBones = () =>
                    {
                        height = support.position.y - ground;
                        maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(previousArm, upper.localRotation));
                        maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(previousHand, support.localRotation));
                        previousArm = upper.localRotation;
                        previousHand = support.localRotation;
                    };
                    Vector3 Target() => player.transform.position + player.transform.forward * .48f;
                    Call(view, "ReceiveItemMotion", 4, Target(), true);
                    selected[0UL] = 777;
                    yield return new WaitForSeconds(1.55f);
                    if (mask != 12) Assert.Less(maxTurn, 60f, $"mask {mask} putting away");
                    foreach (var step in new[] { (0f, false), (1f, false), (1f, true), (0f, false) })
                    {
                        input.Forward = step.Item1;
                        input.Sprint = step.Item2;
                        yield return new WaitForSeconds(.42f);
                        Assert.That(Property<string>(model, "Motion"), Does.StartWith("ItemCrawl"), $"mask {mask}, {step}");
                        Assert.IsTrue(Property<GameObject>(view, "HeldItemVisual").activeSelf);
                        if (step.Item1 == 0f)
                            Assert.That(height, Is.InRange(.005f, .09f), $"mask {mask} supporting wrist");
                    }
                    if (mask != 12)
                    {
                        maxTurn = 0f;
                        Call(view, "ReceiveItemMotion", 1, Target() + Vector3.up * .24f, true);
                        yield return new WaitForSeconds(1.5f);
                        Assert.Less(maxTurn, 60f, $"mask {mask} using tool");
                    }
                    maxTurn = 0f;
                    Call(view, "ReceiveDropMotion", Target(), 777);
                    selected.Remove(0UL);
                    yield return new WaitForSeconds(1f);
                    if (mask != 12) Assert.Less(maxTurn, 60f, $"mask {mask} taking out");
                    probe.ReadBones = null;
                }
            }
            finally
            {
                probe.ReadBones = null;
                Time.captureDeltaTime = delta;
                if (previous == null) held.Remove(0UL);
                else held[0UL] = previous;
                if (wasSelected) selected[0UL] = previousUid;
                else selected.Remove(0UL);
                if (fixture) Object.Destroy(fixture);
            }
        }

        [UnityTest]
        public IEnumerator GroundCrawlPalmsHoldAndRecoverOnMovingSupport([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var arms = model.GetType().GetField("platformArms", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
            var mesh = new Mesh();
            var vertices = new List<Vector3>();
            var gloveVertices = new int[2][];
            for (int side = 0; side < 2; side++)
            {
                var skin = segments[side + 2];
                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var bones = skin.bones;
                var weights = skin.sharedMesh.boneWeights;
                gloveVertices[side] = Enumerable.Range(0, weights.Length).Where(i =>
                    bones[weights[i].boneIndex0].IsChildOf(hand)).ToArray();
                Assert.That(gloveVertices[side], Is.Not.Empty);
            }
            float oldDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                foreach (int mask in new[] { 12, 13, 14 })
                {
                    var loss = Enum.ToObject(Runtime("Player.BodyPart"), mask);
                    Call(condition, "SetLostParts", loss);
                    int clip = Animator.StringToHash(mask == 12 ? "ItemCrawl_Cut2" : "ItemCrawl_Cut3");
                    animator.Play(clip, 0, 0f);
                    animator.Update(0f);
                    bool useRight = (mask & 1) != 0;
                    var upper = animator.GetBoneTransform(useRight ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                    var elbow = animator.GetBoneTransform(useRight ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                    var wrist = animator.GetBoneTransform(useRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    float length = Vector3.Distance(upper.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
                    Assert.That(length, Is.Positive);
                    var previous = new Vector3[2];
                    const int movingFrames = 96;
                    const float bodyStep = 1.95f / 60f;
                    foreach (int sign in new[] { 1, -1 })
                    {
                        floor.transform.rotation = Quaternion.AngleAxis(sign < 0 ? 8f : 0f, Vector3.forward);
                        var held = new int[2];
                        var airborneFrames = new int[2];
                        var awaitingPlant = new bool[2];
                        var completed = new int[2];
                        for (int frame = 0; frame < movingFrames + (sign < 0 ? 48 : 0); frame++)
                        {
                            bool moving = frame < movingFrames;
                            var platformTravel = Vector3.right * (.035f * length);
                            floor.transform.position += platformTravel;
                            player.transform.position += platformTravel;
                            if (moving) player.transform.position += Vector3.forward * (sign * bodyStep);
                            Physics.SyncTransforms();
                            // The clip wraps several times, independently of the controlled body displacement.
                            animator.Play(clip, 0, moving ? Mathf.Repeat(frame * .037f, 1f) : 0f);
                            animator.Update(0f);
                            Call(arms, "ApplyController", loss);
                            for (int side = 0; side < 2; side++)
                            {
                                if ((mask & (1 << side)) != 0) continue;
                                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                                var middle = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                                Vector3 palm = Vector3.Lerp(hand.position, middle.position, .7f) - floor.transform.position;
                                float delta = Vector3.Distance(previous[side], palm) / length;
                                var skin = segments[side + 2];
                                skin.BakeMesh(mesh);
                                mesh.GetVertices(vertices);
                                var surface = floor.transform.TransformPoint(Vector3.up * .5f);
                                Vector3 up = floor.transform.up;
                                Vector3 bakeUp = Quaternion.Inverse(skin.transform.rotation) * up;
                                float lowest = float.PositiveInfinity;
                                foreach (int vertex in gloveVertices[side])
                                    lowest = Mathf.Min(lowest, Vector3.Dot(vertices[vertex], bakeUp));
                                float gap = lowest + Vector3.Dot(skin.transform.position - surface, up);
                                previous[side] = palm;
                                if (frame == 0 && sign > 0) continue;
                                string label = $"{name} loss {mask} direction {sign} side {side} frame {frame}";
                                Assert.That(delta, Is.LessThan(.04f + 4f * bodyStep / length), label + " palm snapped relative to platform");
                                if (!moving)
                                {
                                    if (frame >= movingFrames + 42)
                                    {
                                        Assert.That(delta, Is.LessThan(.009f), label + " settled palm drift");
                                        Assert.That(Mathf.Abs(gap), Is.LessThan(.006f), label + " settled glove clearance");
                                    }
                                    continue;
                                }
                                held[side] = delta < .009f && Mathf.Abs(gap) < .006f ? held[side] + 1 : 0;
                                airborneFrames[side] = gap > .04f * length ? airborneFrames[side] + 1 : 0;
                                if (airborneFrames[side] >= 4) awaitingPlant[side] = true;
                                if (awaitingPlant[side] && held[side] >= 6)
                                {
                                    completed[side]++;
                                    awaitingPlant[side] = false;
                                }
                            }
                        }
                        for (int side = 0; side < 2; side++)
                        {
                            if ((mask & (1 << side)) != 0) continue;
                            string label = $"{name} loss {mask} direction {sign} side {side}";
                            Assert.That(completed[side], Is.GreaterThanOrEqualTo(2), label + " repeated recovery followed by sustained load");
                        }
                    }
                }
            }
            finally { Object.Destroy(mesh); Time.captureDeltaTime = oldDelta; }
        }

        [UnityTest]
        public IEnumerator LeglessLandingTransfersToSupportedCrawl([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            var input = player.AddComponent<HumanoidMovementTestInput>();
            input.Mover = mover;
            foreach (int mask in new[] { 12, 13, 14 })
            {
                Call(condition, "SetLostParts", Enum.ToObject(Runtime("Player.BodyPart"), mask));
                input.Forward = mask == 13 ? 1f : 0f;
                yield return new WaitForSeconds(.45f);
                Call(mover, "RequestJump");
                bool sawAir = false, impact = false, transfer = false;
                string suffix = mask == 12 ? "_Cut2" : "_Cut3";
                float deadline = Time.time + 3f;
                do
                {
                    yield return null;
                    string motion = (string)model.GetType().GetProperty("Motion").GetValue(model);
                    sawAir |= motion == "TrampolineRise" + suffix || motion == "PanicFall" + suffix;
                    impact |= sawAir && motion == "FlightLand" + suffix;
                    transfer |= impact && animator.IsInTransition(0) &&
                        animator.GetNextAnimatorStateInfo(0).IsName("ItemCrawl" + suffix);
                    if (transfer && !animator.IsInTransition(0)) break;
                } while (Time.time < deadline);
                Assert.That(sawAir && impact && transfer, Is.True, $"{name}/{mask} air {sawAir}, impact {impact}, transfer {transfer}");
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                Assert.That(Vector3.Dot((head.position - hips.position).normalized, animator.transform.forward),
                    Is.GreaterThan(.6f), $"{name}/{mask} forward support");
                input.Forward = 0f;
                yield return new WaitForSeconds(.45f);
                Assert.That(Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f),
                    Is.LessThan(.01f), $"{name}/{mask} stopped on the planted pose");
            }
        }

        [UnityTest]
        public IEnumerator WalkingDrivesBonesAndRenderedLeg([ValueSource(nameof(Candidates))] string name)
        {
            yield return Mount(name);
            var animator = Field<Animator>(model, "Animator");
            Assert.That(animator.avatar && animator.avatar.isValid && animator.avatar.isHuman, Is.True);
            Assert.That(animator.applyRootMotion, Is.False);
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // The test scene has no camera.
            var knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Assert.That(knee, Is.Not.Null);
            foreach (var bone in new[] { HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal })
                Assert.That(animator.GetBoneTransform(bone), Is.Not.Null, bone.ToString());
            mover.GetType().GetProperty("FreeMovement").SetValue(mover, true);
            player.AddComponent<HumanoidMovementTestInput>().Mover = mover;
            float deadline = Time.realtimeSinceStartup + 5f;
            int walk = Animator.StringToHash("Walk");
            while (animator.GetCurrentAnimatorStateInfo(0).shortNameHash != walk && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash, Is.EqualTo(walk));
            var skin = segments[0];
            Assert.That(Draws(skin), Is.True);
            var mesh = new Mesh();
            try
            {
                Quaternion start = knee.localRotation;
                skin.BakeMesh(mesh);
                var rest = mesh.vertices;
                Assert.That(rest.Length, Is.Positive);
                mesh.RecalculateBounds();
                float minimumTravel = .005f * mesh.bounds.size.magnitude;
                Assert.That(minimumTravel, Is.Positive, "Visible leg has zero extent");
                float angle = 0, displacement = 0;
                deadline = Time.realtimeSinceStartup + 3f;
                while ((angle < 2f || displacement < minimumTravel) && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    angle = Mathf.Max(angle, Quaternion.Angle(start, knee.localRotation));
                    skin.BakeMesh(mesh);
                    var vertices = mesh.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                        displacement = Mathf.Max(displacement, Vector3.Distance(vertices[i], rest[i]));
                }
                Assert.That(angle, Is.GreaterThanOrEqualTo(2f), "Left knee remained in its initial pose");
                Assert.That(displacement, Is.GreaterThanOrEqualTo(minimumTravel), "Visible leg skin did not follow the rig");
            }
            finally { Object.Destroy(mesh); }
        }
    }
}
#endif
