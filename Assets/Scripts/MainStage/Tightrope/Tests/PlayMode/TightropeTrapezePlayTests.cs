using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CurtainCall.Tightrope.SystemIntegration.Tests
{
    public sealed partial class TightropeCampaignPlayTests
    {
        // 봉 점유·비행 검사는 TightropeCommonPolesPlayTests와 공통 HumanCannon 검사로 이동했다.
        void EnableTrapezeForEntryTest()
        {
            JsonUtility.FromJsonOverwrite("{\"trapezeEnabled\":true}", legacyCourseSettings);
            JsonUtility.FromJsonOverwrite("{\"trapezeEnabled\":true}", Get(course, "Shape"));
            Call(course, "Rebuild");
        }
        [UnityTest, Category("FixedPerformerRegression")]
        public IEnumerator PiggybackPushesAndCatchesSeatedRider()
        {
            yield return BeginPerformance();
            DisableSwingHazards();
            yield return StandOnRopeForSawTest(1, 8f);
            var carrier = CreatePracticeBotTestPartner(1, 8.7f);
            var reader = (Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerInputReader"));
            float previousStep = Time.captureDeltaTime;
            try
            {
                reader.enabled = true;
                SelectRescuePerformer(carrier, "Seal");
                SelectRescuePerformer(player, "Monkey");
                var stack = Static("CurtainCall.Tightrope.PiggybackSystem", "Current");
                var follow = UnityEngine.Object.FindAnyObjectByType(GameType("CurtainCall.Tightrope.PiggybackFollow"));
                Call(stack, "ServerTryLink", (ulong)Get(player, "OwnerClientId"));
                Assert.AreSame(carrier, Call(stack, "GetBelow", player));
                Call(player, "ServerCut", 3);
                Time.captureDeltaTime = 1f / 30f;
                yield return new WaitForSeconds(.6f);
                yield return Until(() => !(bool)Static("CurtainCall.Player.InputGate", "IsBlocked"), 3f, "input release");
                yield return new WaitForEndOfFrame();

                var view = GameType("CurtainCall.Player.HumanoidPlayerPresentation");
                var top = Get(player.GetComponent(view), "Model");
                var bottom = Get(carrier.GetComponent(view), "Model");
                var wrist = ((Animator)Get(bottom, "Animator")).GetBoneTransform(HumanBodyBones.RightHand);
                var pelvis = ((Animator)Get(top, "Animator")).GetBoneTransform(HumanBodyBones.Hips);
                Vector3 start = pelvis.position;
                Vector3 grip = wrist.position;
                Set(reader, "<Current>k__BackingField", CatchFrame(jump: true));
                Call(follow, "UpdateHop", player);
                Set(reader, "<Current>k__BackingField", CatchFrame());
                Assert.IsTrue((bool)Get(follow, "hopping"));
                yield return null;
                yield return new WaitForEndOfFrame();
                Assert.Less(Vector3.Distance(grip, wrist.position), .18f, "Keep the grip during the push.");
                Assert.Less(Vector3.Distance(start, pelvis.position), .18f, "Ease out of the seat.");
                float peak = 0f;
                for (int i = 0; i < 90 && (bool)Get(follow, "hopping"); i++)
                {
                    peak = Mathf.Max(peak, pelvis.position.y - start.y);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                Assert.Greater(peak, .4f);
                Assert.IsFalse((bool)Get(follow, "hopping"));
                Assert.AreSame(carrier, Call(stack, "GetBelow", player));
                Assert.Less(Vector3.Distance(wrist.position, (Vector3)Call(top, "Waist", false)), .16f,
                    "The carrier must already be reaching the waist at contact.");
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                reader.enabled = false;
                DestroyPracticeBotTestPartner(carrier);
            }
        }

        [UnityTest, Category("FixedPerformerRegression")]
        public IEnumerator PiggybackKeepsSeatedRidersAboveTheirCarriers()
        {
            yield return BeginPerformance();
            DisableSwingHazards();
            yield return StandOnRopeForSawTest(1, 8f);
            var stack = Static("CurtainCall.Tightrope.PiggybackSystem", "Current");
            var members = new Component[] { player, null, null, null };
            var names = new[] { "Penguin", "Cat", "Seal", "Monkey" };
            var viewType = GameType("CurtainCall.Player.HumanoidPlayerPresentation");
            var partType = GameType("CurtainCall.Player.BodyPart");
            try
            {
                SelectRescuePerformer(player, names[0]);
                for (int i = 1; i < members.Length; i++)
                {
                    var rider = CreatePracticeBotTestPartner(1, 8.7f, (ulong)(779 + i));
                    members[i] = rider;
                    SelectRescuePerformer(rider, names[i]);
                    var result = Call(stack, "ServerTryLink", (ulong)Get(rider, "OwnerClientId"));
                    Assert.AreSame(members[i-1], Call(stack, "GetBelow", rider), result.ToString());
                    yield return null;
                }
                int[] losses = { 4, 8, 1 };
                for (int i = 1; i < members.Length; i++)
                    for (int j = 0; j < i; j++)
                        Call(members[i], "ServerCutPart", Enum.ToObject(partType, losses[j]));
                yield return new WaitForSeconds(.55f);
                yield return new WaitForEndOfFrame();

                Assert.AreEqual(4, Call(stack, "GetStackSize", player));
                for (int i = 1; i < members.Length; i++)
                {
                    var carrier = Get(members[i-1].GetComponent(viewType), "Model");
                    var rider = Get(members[i].GetComponent(viewType), "Model");
                    Assert.AreEqual(i, Get(rider, "Stage"));
                    var crown = (Vector3)Call(carrier, "Crown");
                    var animator = (Animator)Get(rider, "Animator");
                    if (i == 1)
                    {
                        var foot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                        Assert.Less(Vector3.Distance(foot.position, crown), .19f, names[i]);
                        continue;
                    }
                    var seat = animator.GetBoneTransform(HumanBodyBones.Hips).position - crown;
                    Assert.Less(Vector3.ProjectOnPlane(seat, Vector3.up).magnitude, .025f, names[i]);
                    Assert.That(seat.y, Is.InRange(.04f, .24f), names[i]);
                    var below = (Animator)Get(carrier, "Animator");
                    var hand = below.GetBoneTransform(HumanBodyBones.RightHand);
                    Assert.Less(Vector3.Distance(hand.position, (Vector3)Call(rider, "Waist", false)), .16f, names[i]);
                }
            }
            finally
            {
                for (int i = members.Length - 1; i > 0; i--) DestroyPracticeBotTestPartner(members[i]);
            }
        }

        [UnityTest, Category("TightropeJourneyRegression")]
        [Category("CommonMotionRegression")]
        public IEnumerator PiggybackInPlaceHopUsesJumpAndLandingPresentation()
        {
            yield return BeginPerformance(); DisableSwingHazards();
            yield return StandOnRopeForSawTest(1,8f);
            var partner=CreatePracticeBotTestPartner(1,8.7f);
            var reader=(Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerInputReader"));
            try
            {
                reader.enabled=true;
                yield return Until(()=>!(bool)Static("CurtainCall.Player.InputGate","IsBlocked"),2f,"input release");
                var stack=Static("CurtainCall.Tightrope.PiggybackSystem","Current");
                var follow=UnityEngine.Object.FindAnyObjectByType(GameType("CurtainCall.Tightrope.PiggybackFollow"));
                Call(stack,"ServerTryLink",(ulong)Get(player,"OwnerClientId"));
                Assert.AreSame(partner,Call(stack,"GetBelow",player));
                Call(follow,"LateUpdate");
                Set(reader,"<Current>k__BackingField",CatchFrame(jump:true));
                Call(follow,"LateUpdate");reader.enabled=false;
                Assert.IsTrue((bool)Get(follow,"hopping"));
                yield return null;yield return null;
                var view=player.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation"));
                Assert.That(new[]{"JumpStart","JumpLoop"},Does.Contain((string)Get(Get(view,"Model"),"Motion")),
                    "The top rider's hop has its own movement driver, but must still animate as a jump.");
                yield return Until(()=>!(bool)Get(follow,"hopping"),3f,"hop landing");
                yield return new WaitForSeconds(.3f);
                Assert.That((string)Get(Get(view,"Model"),"Motion"),Is.EqualTo("Idle"));
                Assert.AreSame(partner,Call(stack,"GetBelow",player),"An in-place hop retains the stack.");
            }
            finally{reader.enabled=false;DestroyPracticeBotTestPartner(partner);}
        }

        [UnityTest, Category("TightropeJourneyRegression")]
        public IEnumerator MountAndForwardJumpInSameFrameStartsFromPartnersHead()
        {
            yield return BeginPerformance(); DisableSwingHazards();
            yield return StandOnRopeForSawTest(1, 8f);
            var partner = CreatePracticeBotTestPartner(1, 8.7f);
            var reader = (Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerInputReader"));
            try
            {
                reader.enabled = true;
                yield return Until(() => !(bool)Static("CurtainCall.Player.InputGate", "IsBlocked"), 2f, "키 해제 대기");
                var stack = Static("CurtainCall.Tightrope.PiggybackSystem", "Current");
                var follow = UnityEngine.Object.FindAnyObjectByType(GameType("CurtainCall.Tightrope.PiggybackFollow"));
                Call(stack, "ServerTryLink", (ulong)Get(player, "OwnerClientId"));
                Assert.AreSame(partner, Call(stack, "GetBelow", player));
                Assert.IsNull(Get(follow, "localMover"), "이번 프레임에 처음 승인된 탑승을 재현한다.");
                Set(reader, "<Current>k__BackingField", CatchFrame(move: 1f, jump: true));
                Assert.IsFalse((bool)Static("CurtainCall.Player.InputGate", "IsBlocked"), "목마 입력 검사는 입력 잠금 해제 후 실행한다.");
                Call(follow, "LateUpdate");
                reader.enabled = false;
                Assert.IsNull(Call(stack, "GetBelow", player), "같은 프레임의 W+Space도 목마 분리 점프를 해야 한다.");
                Assert.IsTrue((bool)Get(mover, "Simulated"));
                float height = (float)Get(partner.GetComponent(GameType("CurtainCall.Player.PlayerMover")), "BodyHeight");
                Assert.That(player.transform.position.y, Is.EqualTo(partner.transform.position.y + height).Within(.04f));
                var switcher = UnityEngine.Object.FindAnyObjectByType(GameType("CurtainCall.Tightrope.CourseControlSwitcher"));
                Call(switcher, "UpdateSurfaceMode");
                Assert.IsFalse((bool)Get(mover, "FreeMovement"), "운동 Update 직전에도 목마 점프를 플랫폼 착지로 오인하지 않는다.");
                Assert.That(Get(player.GetComponent(GameType("CurtainCall.Player.PlayerController")), "Scheme").GetType().Name,
                    Is.EqualTo("TightropeControlScheme"));
                yield return null;
                Assert.IsTrue((bool)Get(mover, "IsAirborne"));
            }
            finally { reader.enabled = false; DestroyPracticeBotTestPartner(partner); }
        }
    }
}
