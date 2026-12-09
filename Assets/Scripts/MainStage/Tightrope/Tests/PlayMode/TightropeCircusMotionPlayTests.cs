using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace CurtainCall.Tightrope.SystemIntegration.Tests
{
    [DefaultExecutionOrder(2000)]
    public sealed class RescueMotionProbe : MonoBehaviour
    {
        public Animator Animator;
        public Vector3 Left,Right,Head;
        public Action Capture;
        void LateUpdate()
        {
            if(Animator==null)return;
            Vector3 Palm(bool left)
            {
                var h=Animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                var f=Animator.GetBoneTransform(left?HumanBodyBones.LeftMiddleProximal:HumanBodyBones.RightMiddleProximal);
                return f!=null?Vector3.Lerp(h.position,f.position,.7f):h.position;
            }
            Left=Palm(true);Right=Palm(false);Head=Animator.GetBoneTransform(HumanBodyBones.Head).position;
            var capture=Capture;Capture=null;capture?.Invoke();
        }
    }
    public sealed partial class TightropeCampaignPlayTests
    {
        static Animator RescueAnimator(Component view) => (Animator)Get(Get(view,"Model"),"Animator");
        static Vector3 RescuePalm(Animator a,bool left)
        {
            var hand=a.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            var finger=a.GetBoneTransform(left?HumanBodyBones.LeftMiddleProximal:HumanBodyBones.RightMiddleProximal);
            return finger!=null?Vector3.Lerp(hand.position,finger.position,.7f):hand.position;
        }
        void RescueShot(string name,Vector3 center)
        {
            var go=new GameObject("Rescue evidence");var camera=go.AddComponent<Camera>();
            var rt=new RenderTexture(1100,850,24);var previous=RenderTexture.active;
            camera.targetTexture=rt;camera.orthographic=true;camera.orthographicSize=2;
            var direction=(Vector3)Get(course,"Forward");
            camera.transform.position=center+Vector3.Cross(Vector3.up,direction)*5+Vector3.up*1.4f-direction*2;
            camera.transform.LookAt(center);camera.nearClipPlane=.02f;camera.farClipPlane=150;
            try
            {
                camera.Render();RenderTexture.active=rt;var tex=new Texture2D(1100,850,TextureFormat.RGB24,false);
                tex.ReadPixels(new Rect(0,0,1100,850),0,0);tex.Apply();
                string directory=Environment.GetEnvironmentVariable("CURTAINCALL_MOTION_EVIDENCE_DIR")
                    ?? ".harness/local/cannon-motion";
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,name+".png"),tex.EncodeToPNG());Object.Destroy(tex);
            }
            finally{camera.targetTexture=null;RenderTexture.active=previous;rt.Release();Object.Destroy(rt);Object.Destroy(go);}
        }

        static GameObject SelectRescuePerformer(Component who, string name)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/" + name + ".prefab");
            Assert.IsNotNull(prefab);
            var catalog = Static("CurtainCall.CharacterArt.PlayerAppearanceCatalog", "Current");
            var models = (Array)Get(catalog, "models");
            for (int i = 0; i < models.Length; i++)
            {
                if (Get(models.GetValue(i), "prefab") as GameObject != prefab) continue;
                // Set the replicated host selection for the simulated peer as well as the local performer.
                var model = Get(who, "appearanceModel");
                var outfit = Get(who, "appearanceOutfit");
                model.GetType().GetProperty("Value").SetValue(model, i);
                outfit.GetType().GetProperty("Value").SetValue(outfit, 0);
                return prefab;
            }
            throw new AssertionException("Missing rescue performer " + name);
        }

        // Run after the campaign fixture has finished shutting down its LAN host.
        sealed class UnloadCrawlCampaignAttribute : Attribute, IOuterUnityTestAction
        {
            float captureStep;
            public IEnumerator BeforeTest(ITest test)
            {
                captureStep = Time.captureDeltaTime;
                yield break;
            }
            public IEnumerator AfterTest(ITest test)
            {
                // Also restore the clock if the runner aborted the sampling coroutine.
                Time.captureDeltaTime = captureStep;
                var scene = SceneManager.GetSceneByPath(ScenePath);
                if (!scene.IsValid() || !scene.isLoaded) yield break;
                if (SceneManager.sceneCount == 1) SceneManager.CreateScene("PlayMode tests");
                yield return SceneManager.UnloadSceneAsync(scene);
            }
        }

        static readonly string[] CrawlPerformers = { "Cat", "Penguin", "Seal", "Monkey" };
        static readonly int[] CrawlLossMasks = { 12, 13, 14 };
        struct CrawlPose
        {
            public Vector3 palm;
            public float station, hips, curl;
            public int phase;
        }

        static float LeastCrawlFingerCurl(Array joints, int side)
        {
            float least = float.PositiveInfinity;
            for (int finger = 1; finger <= 4; finger++)
            {
                float sum = 0f;
                for (int segment = 0; segment < 3; segment++)
                {
                    var joint = joints.GetValue(15 * side + 3 * finger + segment);
                    var delta = Quaternion.Inverse((Quaternion)Get(joint, "open")) * ((Transform)Get(joint, "bone")).localRotation;
                    float twist = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), (Vector3)Get(joint, "axis"));
                    sum += Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(twist, delta.w));
                }
                least = Mathf.Min(least, sum);
            }
            return least;
        }

        static void CheckCrawlStroke(List<CrawlPose> samples, int phase, int direction, string label)
        {
            var moving = samples.Where(p => p.phase == phase).ToArray();
            float? anchor = null;
            bool opened = false, replanted = false;
            // Exclude the input change. A loaded palm holds one rope station for six frames
            // while the visible pelvis travels. Look for the same hand opening between holds.
            for (int i = 2; i < moving.Length - 6; i++)
            {
                if (anchor.HasValue && moving[i].curl < 20f) opened = true;
                var window = new ArraySegment<CrawlPose>(moving, i, 6);
                float slip = window.Max(p => p.station) - window.Min(p => p.station);
                float haul = (moving[i + 5].hips - moving[i].hips) * direction;
                if (slip > .001f || haul <= .12f || window.Min(p => p.curl) <= 35f) continue;
                if (!anchor.HasValue) anchor = moving[i].station;
                else if (opened && (moving[i].station - anchor.Value) * direction > .10f) replanted = true;
            }
            Assert.That(replanted, Is.True, $"{label}, direction {direction}: {moving.Length} frames, " +
                $"first planted station {anchor}, opened {opened}, replanted {replanted}");

            var stopped = samples.Where(p => p.phase == phase + 1).ToArray();
            Assert.That(stopped.Length, Is.GreaterThanOrEqualTo(4), label + " settled stop frames");
            var final = stopped[stopped.Length - 1];
            foreach (var pose in stopped.Skip(stopped.Length - 4))
            {
                Assert.That(Vector3.Distance(pose.palm, final.palm), Is.LessThan(.003f), label + " stopped palm");
                Assert.That(pose.curl, Is.GreaterThan(35f), label + " stopped grip");
            }
        }

        [UnityTest, UnloadCrawlCampaign, Category("FixedPerformerRegression")]
        public IEnumerator CrawlGripHaulsHipsAndReplantsOnHostRope(
            [ValueSource(nameof(CrawlPerformers))] string performer, [ValueSource(nameof(CrawlLossMasks))] int mask)
        {
            var balance = (Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerBalance"));
            var control = (Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerController"));
            bool wasBalanced = balance.enabled, wasControlled = control.enabled;
            float previousStep = Time.captureDeltaTime;
            Behaviour input = null;
            RescueMotionProbe probe = null;
            Animator animator = null;
            var culling = AnimatorCullingMode.AlwaysAnimate;
            var sides = new[] { 0, 1 }.Where(side => (mask & (1 << side)) == 0).ToArray();
            var samples = new[] { new List<CrawlPose>(150), new List<CrawlPose>(150) };
            try
            {
                yield return PrepareHangRescue();
                yield return StandOnRopeForSawTest(1, 5f);
                var prefab = SelectRescuePerformer(player, performer);
                var slot = player.GetComponent(GameType("CurtainCall.Player.PlayerModelSlot"));
                yield return Until(() => Get(slot, "CurrentPrefab") as GameObject == prefab, 2f, performer + " mounted");
                foreach (int bit in new[] { 1, 2, 4, 8 })
                    if ((mask & bit) != 0) Call(player, "ServerCutPart", Enum.ToObject(GameType("CurtainCall.Player.BodyPart"), bit));
                yield return new WaitForSeconds(.75f);
                Assert.That(Convert.ToInt32(Get(player, "LostParts")), Is.EqualTo(mask), performer);
                animator = RescueAnimator(player.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation")));
                culling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                input = (Behaviour)player.gameObject.AddComponent(GameType("CurtainCall.Tests.HumanoidPresentation.HumanoidMovementTestInput"));
                Set(input, "Mover", mover);
                Set(input, "Forward", 0f);
                control.enabled = false;
                probe = player.gameObject.AddComponent<RescueMotionProbe>();
                probe.Animator = animator;
                var joints = (Array)Get(animator.GetComponent("PerformerFingerRig"), "joints");
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var origin = (Vector3)Call(course, "GetLanePosition", 1, 5f);
                var forward = ((Vector3)Get(course, "Forward")).normalized;
                float Along(Vector3 point) => Vector3.Dot(point - origin, forward);
                int phase = 0;
                void Sample()
                {
                    foreach (int side in sides)
                    {
                        var palm = side == 0 ? probe.Left : probe.Right;
                        samples[side].Add(new CrawlPose { phase = phase, palm = palm, station = Along(palm),
                            hips = Along(hips.position), curl = LeastCrawlFingerCurl(joints, side) });
                    }
                    probe.Capture = Sample;
                }
                Time.captureFramerate = 30;
                probe.Capture = Sample;
                yield return new WaitForSeconds(.35f);
                float start = Along(player.transform.position);
                phase = 1; Set(input, "Forward", 1f); yield return new WaitForSeconds(2.1f);
                float distance = Along(player.transform.position) - start;
                phase = 2; Set(input, "Forward", 0f); yield return new WaitForSeconds(.45f);
                phase = 3; Set(input, "Forward", -1f); yield return new WaitForSeconds(1.35f);
                phase = 4; Set(input, "Forward", 0f); yield return new WaitForSeconds(.3f);
                Assert.That(distance, Is.GreaterThan(.25f), performer + " host moved forward");
                object[] support = { mover, 0 };
                var onRope = (bool)course.GetType().GetMethod("TryGetSupportingRope").Invoke(course, support);
                Assert.That(onRope, Is.True, "host ended on a supporting rope");
                Assert.That(support[1], Is.EqualTo(1), "host ended on lane 1");
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                if (probe) { probe.Capture = null; Object.Destroy(probe); }
                if (input) { input.enabled = false; Object.Destroy(input); }
                if (animator) animator.cullingMode = culling;
                if (control) control.enabled = wasControlled;
                if (balance) balance.enabled = wasBalanced;
            }
            foreach (int side in sides)
            {
                string label = $"{performer}/{mask} {(side == 0 ? "left" : "right")}";
                CheckCrawlStroke(samples[side], 1, 1, label);
                CheckCrawlStroke(samples[side], 3, -1, label);
            }
        }

        [UnityTest]
        public IEnumerator FixedPerformersKeepTheirSurvivingHandsTogetherDuringRescue()
        {
            yield return PrepareHangRescue();
            var hangs = (Component)Static("CurtainCall.Tightrope.TightropeHangSystem", "Current");
            string[] candidates = { "Penguin", "Cat", "Seal", "Monkey" };
            for (int pair = 0; pair < 4; pair++)
            {
                Call(player, "ServerRestoreAll");
                bool helperOneArm = (pair & 1) != 0, targetOneArm = (pair & 2) != 0;
                if (helperOneArm) Call(player, "ServerSetOneArm");
                yield return StandOnRopeForSawTest(1, 5.15f);
                var peer = SpawnHandholdHelper(1, 6.2f);
                var observer = player.gameObject.AddComponent<RescueMotionProbe>();
                try
                {
                    var target = peer.GetComponent(GameType("CurtainCall.Network.PlayerSync.NetworkPlayer"));
                    if (targetOneArm) Call(target, "ServerSetOneArm");
                    yield return null;
                    var helperPrefab = SelectRescuePerformer(player, candidates[pair]);
                    var receiverPrefab = SelectRescuePerformer(target, candidates[(pair+1) % candidates.Length]);
                    var slotType = GameType("CurtainCall.Player.PlayerModelSlot");
                    yield return Until(() => Get(player.GetComponent(slotType), "CurrentPrefab") as GameObject == helperPrefab &&
                        Get(target.GetComponent(slotType), "CurrentPrefab") as GameObject == receiverPrefab, 2f, "both replicated performers mounted");
                    var a = RescueAnimator(player.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation")));
                    var b = RescueAnimator(target.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation")));
                    a.cullingMode = b.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    observer.Animator = a;
                    Assert.IsTrue((bool)Call(hangs, "ServerTryHang", target, 6.2f, 1));
                    yield return new WaitForSeconds(.2f);
                    Call(hangs, "ServerRescue", Get(player, "OwnerClientId"), Get(target, "OwnerClientId"));
                    Assert.IsTrue((bool)Call(hangs, "IsRescuing", player));
                    yield return new WaitForSeconds(.2f);
                    float start = Time.time, worst = 0f;
                    int samples = 0;
                    void Measure()
                    {
                        if (!(bool)Call(hangs, "IsRescuing", player)) return;
                        float Gap(bool helperLeft, bool targetLeft) =>
                            Vector3.Distance(RescuePalm(a, helperLeft), RescuePalm(b, targetLeft));
                        // Two hands clasp opposite anatomical sides when the actors face each other.
                        // A single right arm can also take a partner's right hand.
                        float separation = helperOneArm && targetOneArm ? Gap(false, false)
                            : helperOneArm ? Mathf.Min(Gap(false, true), Gap(false, false))
                            : targetOneArm ? Mathf.Min(Gap(true, false), Gap(false, false))
                            : Mathf.Max(Gap(true, false), Gap(false, true));
                        worst = Mathf.Max(worst, separation);
                        samples++;
                        observer.Capture = Measure;
                    }
                    observer.Capture = Measure;
                    yield return Until(() => !(bool)Call(hangs, "IsRescuing", player), 3.5f, "pair completed lift");
                    Assert.IsFalse((bool)Call(hangs, "IsHanging", target), "receiver returned to the rope");
                    Assert.Greater(Time.time - start, .6f, "sampled through the lift");
                    Assert.Greater(samples, 3, "measured after both presenters' LateUpdate");
                    Assert.Less(worst, .09f, candidates[pair] + " paired palm centers during pull");
                }
                finally
                {
                    observer.Capture = null;
                    Object.Destroy(observer);
                    if (peer != null) Call(peer, "Despawn", true);
                }
            }
        }

        [UnityTest]
        public IEnumerator CircusMotion_RopeRescueUsesBothRolesAndAllSurvivingLimbVariants()
        {
            yield return PrepareHangRescue();
            var hangs=(Component)Static("CurtainCall.Tightrope.TightropeHangSystem","Current");
            for(int stage=0;stage<4;stage++)
            {
                Call(player,"ServerRestoreAll");if(stage>0)Call(player,"ServerCut",stage);
                // An injured rescuer also uses the common reduced interaction reach.
                yield return StandOnRopeForSawTest(1,stage==3?5f:4f);
                var helper=SpawnHandholdHelper(1,6.2f);
                var target=helper.GetComponent(GameType("CurtainCall.Network.PlayerSync.NetworkPlayer"));
                try
                {
                    yield return null;
                    // This synthetic remote peer is not a campaign damage participant.
                    // Use the real authoritative restoration API to seed its replicated injury state.
                    if(stage>0){Call(target,"ServerSetOneArm");for(int restore=stage;restore<3;restore++)Call(target,"ServerRestorePart");}
                    yield return null;
                    var view=player.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation"));
                    var targetView=target.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation"));
                    var probe=player.gameObject.AddComponent<RescueMotionProbe>();probe.Animator=RescueAnimator(view);
                    var other=target.gameObject.AddComponent<RescueMotionProbe>();other.Animator=RescueAnimator(targetView);
                    Assert.IsTrue((bool)Call(hangs,"ServerTryHang",target,6.2f,1));
                    yield return new WaitForSeconds(.25f);
                    string suffix=stage==0?"":"_Cut"+stage;
                    Assert.AreEqual("RopeHang"+suffix,Get(Get(targetView,"Model"),"Motion"));
                    if(stage==0||stage==3)
                    {
                        Call(hangs,"ServerRescue",Get(player,"OwnerClientId"),Get(target,"OwnerClientId"));
                        yield return new WaitForSeconds(.3f);
                        Call(hangs,"ServerCancel",Get(player,"OwnerClientId"));
                        yield return new WaitForSeconds(.35f);
                        Assert.IsNull(Get(view,"RescueMotion"),"cancel releases helper");
                        Assert.AreEqual("RopeHang"+suffix,Get(Get(targetView,"Model"),"Motion"),"cancel returns receiver to surviving-arm hang");
                    }
                    Call(hangs,"ServerRescue",Get(player,"OwnerClientId"),Get(target,"OwnerClientId"));
                    yield return new WaitForSeconds(.4f);
                    Assert.AreEqual("RopePull"+suffix,Get(view,"RescueMotion"));
                    Assert.AreEqual("RopeLift"+suffix,Get(targetView,"RescueMotion"));
                    var a=RescueAnimator(view);var b=RescueAnimator(targetView);
                    a.cullingMode=b.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                    var grip=(Vector3)Call(course,"GetLanePosition",1,6.2f);
                    float separation = float.NaN, startHead = 0f;
                    // Both presenters finish the pair in LateUpdate. Sample the two models together
                    // before the evidence camera renders and can change Animator culling.
                    probe.Capture = () =>
                    {
                        var helperPalm = RescuePalm(a, false);
                        separation = stage == 3 ? Vector3.Distance(helperPalm, RescuePalm(b, false))
                            : Mathf.Min(Vector3.Distance(helperPalm, RescuePalm(b, true)), Vector3.Distance(helperPalm, RescuePalm(b, false)));
                        startHead = b.GetBoneTransform(HumanBodyBones.Head).position.y;
                        RescueShot("play-rope-reach-cut"+stage, grip);
                    };
                    yield return Until(() => !float.IsNaN(separation), 1f, "captured the same rendered rescue frame");
                    Assert.Less(Mathf.Abs(a.GetCurrentAnimatorStateInfo(0).normalizedTime-b.GetCurrentAnimatorStateInfo(0).normalizedTime),.08f,"shared pull progress");
                    Assert.Less(separation,.16f,"remaining hands meet stage "+stage+" helper "+probe.Right+" receiver "+other.Left+"/"+other.Right+" grip "+grip);
                    yield return new WaitForSeconds(.85f);
                    Assert.Greater(other.Head.y,startHead+.25f,"receiver visibly rises");
                    probe.Capture=()=>RescueShot("play-rope-pull-cut"+stage,grip+Vector3.up*.3f);
                    yield return Until(()=>!(bool)Call(hangs,"IsRescuing",player),4,"rescue complete");
                    yield return new WaitForSeconds(.4f);
                    Assert.IsFalse((bool)Call(hangs,"IsHanging",target));
                    Assert.IsNull(Get(view,"RescueMotion"));Assert.IsNull(Get(targetView,"RescueMotion"));
                    Object.Destroy(probe);
                }
                finally{if(helper!=null)Call(helper,"Despawn",true);}
            }
        }
    }
}
