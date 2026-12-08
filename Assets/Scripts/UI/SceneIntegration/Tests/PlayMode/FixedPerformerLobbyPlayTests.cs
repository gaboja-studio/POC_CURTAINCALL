#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed partial class DevStartLauncherPlayTests
    {
        [UnityTest, Category("FixedPerformerRegression")]
        public IEnumerator LobbyModelButtonEquipsAllFixedPerformersOnHost()
        {
            var remaining = new HashSet<GameObject>();
            foreach (string name in new[] { "Penguin", "Seal", "Cat", "Monkey" })
            {
                string path = $"Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/{name}.prefab";
                var candidate = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.That(candidate, Is.Not.Null, path);
                remaining.Add(candidate);
            }
            yield return SceneManager.LoadSceneAsync("Start", LoadSceneMode.Single);
            yield return MenuReady();
            yield return IsolatedMenuHost();
            Assert.That(Call(Find("CurtainCall.StartLobby.StartLobbyFlow"), "OpenLobbyAsHost"), Is.EqualTo(true));
            const string playerType = "CurtainCall.Network.PlayerSync.NetworkPlayer";
            float deadline = Time.realtimeSinceStartup + 30f;
            const string buttonPath = "Appearance Panel/Model";
            while ((!SceneManager.GetSceneByName("Lobby").isLoaded || !GameObject.Find(buttonPath) ||
                Static(playerType, "Local") == null || (bool)Static("CurtainCall.Player.InputGate", "IsBlocked"))
                && Time.realtimeSinceStartup < deadline)
                yield return null;
            var local = (Component)Static(playerType, "Local");
            Assert.That(local, Is.Not.Null);
            Assert.That(Get(local, "IsHost"), Is.EqualTo(true));
            var control = GameObject.Find(buttonPath);
            Assert.That(control, Is.Not.Null, "Lobby model button");
            var slot = local.GetComponent(T("CurtainCall.Player.PlayerModelSlot"));
            var presentation = local.GetComponent(T("CurtainCall.Player.HumanoidPlayerPresentation"));
            var catalog = Resources.Load("Settings/PlayerAppearanceCatalog");
            int count = ((Array)Field(catalog, "models")).Length;
            var button = control.GetComponent<Button>();
            for (int step = 0; step < count && remaining.Count > 0; step++)
            {
                int previous = (int)Get(local, "AppearanceModel");
                Assert.That(button.IsInteractable(), Is.True);
                button.onClick.Invoke();
                deadline = Time.realtimeSinceStartup + 5f;
                while ((int)Get(local, "AppearanceModel") == previous && Time.realtimeSinceStartup < deadline)
                    yield return null;
                int selected = (int)Get(local, "AppearanceModel");
                Assert.That(selected, Is.Not.EqualTo(previous), "Host did not accept the lobby choice");
                var prefab = (GameObject)Call(catalog, "PrefabFor", selected, Get(local, "AppearanceOutfit"));
                Assert.That(prefab, Is.Not.Null, $"catalog model {selected}");
                while ((GameObject)Get(slot, "CurrentPrefab") != prefab && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(Get(slot, "CurrentPrefab"), Is.SameAs(prefab), prefab.name);
                if (!remaining.Remove(prefab)) continue;
                var model = (Component)Get(presentation, "Model");
                Assert.That(model, Is.Not.Null, prefab.name);
                Assert.That(model.gameObject, Is.SameAs(Get(slot, "CurrentModel")));
                Assert.That(model.GetComponent(T("CurtainCall.CharacterArt.PerformerWardrobe")), Is.Not.Null);
            }
            Assert.That(remaining, Is.Empty, "Some candidate prefabs were never equipped by the lobby model button");
        }
    }
}
#endif
