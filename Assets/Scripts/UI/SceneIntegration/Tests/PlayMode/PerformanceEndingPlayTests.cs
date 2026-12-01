using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed class PerformanceEndingPlayTests
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        GameObject space, service;
        Scene destination;
        static Type T(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        static object Get(object obj, string name) => obj.GetType().GetProperty(name, Fields) is PropertyInfo property
            ? property.GetValue(obj) : obj.GetType().GetField(name, Fields).GetValue(obj);
        static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Fields).SetValue(obj, value);
        static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Fields).Invoke(obj, args);

        [UnityTest]
        public IEnumerator TeammateDeathNotifiesOnceAndLateSnapshotDoesNotReplayIt()
        {
            service = new GameObject("DeathNoticeRewards");
            var reward = (Behaviour)service.AddComponent(T("CurtainCall.Reward.PerformanceRewards"));
            reward.enabled = false;
            space = new GameObject("DeathNoticeSpace");
            space.AddComponent(T("CurtainCall.UI.SceneIntegration.PerformanceSceneBinding"));
            var type = T("CurtainCall.UI.SceneIntegration.PerformanceEndingPresentation");
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (type.GetProperty("Current").GetValue(null) == null && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var ending = (Component)type.GetProperty("Current").GetValue(null);
            Assert.IsNotNull(ending);
            string session = "44444444444444444444444444444444";
            var model = Activator.CreateInstance(T("CurtainCall.Reward.PerformanceRewardModel"), session, 1);
            var id = Activator.CreateInstance(T("CurtainCall.Results.PerformanceIdentity"), session, 1, 1, 0, "HumanCannon");
            var person = Activator.CreateInstance(T("CurtainCall.Reward.RewardParticipantSeed"), "other", (ulong)9, 1, 0, false);
            var people = Array.CreateInstance(person.GetType(), 1); people.SetValue(person, 0);
            var rules = Activator.CreateInstance(T("CurtainCall.Reward.RewardRules"), 10, 5, 100, 0, 30);
            Call(model, "Begin", id, people, rules);
            Set(reward, "state", Call(model, "Snapshot", -1)); yield return null; yield return null;
            Assert.AreEqual(false, (bool)(UnityEngine.Object)Get(ending,"TeamWarning"));
            Call(model, "Observe", "other", 0, true, true, rules, false);
            Set(reward, "state", Call(model, "Snapshot", -1)); yield return null;
            yield return new WaitForSecondsRealtime(.2f);
            var warning=(Component)Get(ending,"TeamWarning");
            Assert.IsTrue(warning);
            Assert.AreEqual(Vector2.one,((RectTransform)warning.transform).anchorMin);
            Assert.AreEqual("SystemEvent",Get(warning,"role").ToString());
            Assert.AreEqual("Warning",Get(warning.GetComponent(T("CurtainCall.UI.SceneIntegration.HudEventAppearance")),"Kind").ToString());
            Assert.AreEqual(false, Get(ending, "DeathVisible"), "동료 사망이 개인 사망 화면을 열면 안 됩니다");
            Call(Get(ending,"TeamWarning"),"Close",true);
            yield return null; yield return null;
            Assert.AreEqual(false, (bool)(UnityEngine.Object)Get(ending,"TeamWarning"), "동일 사망 스냅샷은 다시 알리지 않는다");
            Set(ending, "observedPerformance", null); // 뒤늦게 구독한 클라이언트와 같은 초기 상태
            yield return null;
            Assert.AreEqual(false, (bool)(UnityEngine.Object)Get(ending,"TeamWarning"));
        }

        [UnityTest]
        public IEnumerator BothOutcomesWaitShowResultCoverAndReleaseAfterDestination()
        {
            service = new GameObject("EndingTestRewards");
            var reward = (Behaviour)service.AddComponent(T("CurtainCall.Reward.PerformanceRewards"));
            reward.enabled = false; // 실제 모델의 스냅샷을 공급하고 온라인 세션 수명은 이 테스트에서 제외한다.
            space = new GameObject("EndingTestSpace");
            space.AddComponent(T("CurtainCall.UI.SceneIntegration.PerformanceSceneBinding"));
            var type = T("CurtainCall.UI.SceneIntegration.PerformanceEndingPresentation");
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (type.GetProperty("Current").GetValue(null) == null && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var ending = (Component)type.GetProperty("Current").GetValue(null);
            Assert.IsNotNull(ending);
            Assert.AreEqual("DontDestroyOnLoad", ending.gameObject.scene.name);
            destination = SceneManager.CreateScene("WaitingRoom");
            int generation = 0;
            foreach (bool succeeded in new[] { true, false })
            {
                generation++;
                string session = "33333333333333333333333333333333";
                var model = Activator.CreateInstance(T("CurtainCall.Reward.PerformanceRewardModel"), session, generation);
                var id = Activator.CreateInstance(T("CurtainCall.Results.PerformanceIdentity"), session, generation, 1, 0, "Tightrope");
                var person = Activator.CreateInstance(T("CurtainCall.Reward.RewardParticipantSeed"), "p", (ulong)1, 0, 0, false);
                var people = Array.CreateInstance(person.GetType(), 1); people.SetValue(person, 0);
                var rules = Activator.CreateInstance(T("CurtainCall.Reward.RewardRules"), 10, 5, 100, 0, 30);
                Assert.AreEqual(true, Call(model, "Begin", id, people, rules));
                Call(model, "React", "p", 40, rules, false);
                var confirm = new object[] { succeeded, "TestEnd", null, 1, rules, null };
                Assert.AreEqual(true, Call(model, "Confirm", confirm));
                Set(reward, "state", Call(model, "Snapshot", -1));
                // 첫 프레임은 이전 공연 표시를 초기화하고 다음 프레임에서 새 스냅샷을 복원한다.
                yield return null; yield return null;
                Assert.AreEqual(false, Get(ending, "ResultVisible"));
                Assert.AreEqual(true, T("CurtainCall.Player.InputGate").GetProperty("IsRequested").GetValue(null));
                Set(ending, "started", Time.unscaledTimeAsDouble - 2);
                yield return null;
                Assert.AreEqual(true, Get(ending, "ResultVisible"));
                var title = Get(Get(Get(ending, "resultsView"), "textLayers"), "title");
                Assert.AreEqual(succeeded ? "공연 성공" : "공연 실패", Get(title, "text"));
                Set(ending, "started", Time.unscaledTimeAsDouble - 6);
                yield return null;
                Assert.AreEqual(true, Get(ending, "BlackVisible"));
                Assert.AreEqual(false, Get(ending, "ResultVisible"));
                Call(ending, "SceneLoaded", destination, LoadSceneMode.Single);
                Assert.AreEqual(true, Get(ending, "BlackVisible"));
                Set(ending, "loadedAt", Time.unscaledTimeAsDouble - 1);
                // 목적지 준비 후에도 실제 커튼의 열림 애니메이션이 끝나야 가림이 해제된다.
                deadline = Time.realtimeSinceStartupAsDouble + 5;
                while ((bool)Get(ending, "BlackVisible") && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual(false, Get(ending, "BlackVisible"));
                Assert.AreEqual(false, T("CurtainCall.Player.InputGate").GetProperty("IsRequested").GetValue(null));
                yield return null;
                Assert.AreEqual(false, Get(ending, "ResultVisible"), "같은 결과 스냅샷으로 다시 열리지 않아야 한다");
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (space != null) Object.Destroy(space);
            if (service != null) Object.Destroy(service);
            foreach (string name in new[] { "CommonUiSceneLoader", "PerformanceEndingPresentation" })
            {
                var obj = Object.FindFirstObjectByType(T("CurtainCall.UI.SceneIntegration." + name)) as Component;
                if (obj != null) Object.Destroy(obj.gameObject);
            }
            yield return null;
            foreach (string path in new[] { "Assets/Scenes/InGame/UI/CommonPerformanceUI.unity", "Assets/Scenes/InGame/UI/PerformanceTransitionUI.unity" })
            {
                var scene = SceneManager.GetSceneByPath(path);
                if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            }
            if (destination.IsValid() && destination.isLoaded) yield return SceneManager.UnloadSceneAsync(destination);
        }
    }
}
