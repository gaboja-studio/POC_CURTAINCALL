using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed partial class DevStartLauncherPlayTests
    {
        const string ComparisonType = "CurtainCall.Cameras.GameRenderStyle";
        const string UnlitRow = "DevCharacterUnlit";
        const string DitherRow = "DevSceneDither";
        const string LightingGlobal = "_CurtainCallCharacterLighting";

        static bool ReadComparison(string property) => (bool)Static(ComparisonType, property);
        static void SetComparison(string property, bool value) => T(ComparisonType).GetProperty(property).SetValue(null, value);

        static void AssertComparison(bool unlit, bool dither)
        {
            Assert.AreEqual(unlit, ReadComparison("Unlit"), "Unlit");
            Assert.AreEqual(dither, ReadComparison("Dither"), "Dither");
            Assert.AreEqual(unlit, Shader.GetGlobalFloat(LightingGlobal) > 1.5f, LightingGlobal);
        }

        static void ApplyRenderDefaults() => T(ComparisonType).GetMethod("ApplyProjectDefaults",
            BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null).Invoke(null, null);

        static void InvokeRenderStartup(RuntimeInitializeLoadType phase)
        {
            var hook = T(ComparisonType).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Single(m => m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>()?.loadType == phase);
            hook.Invoke(null, null);
        }

        // Route the real GameSettings.Base getter to transient copies for the duration of the test.
        sealed class RenderSettingsScope : IDisposable
        {
            const string SettingsType = "CurtainCall.Settings.GameSettings";
            readonly FieldInfo current = T(SettingsType).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
            readonly object previousCurrent, previousDev;
            readonly bool previousUnlit, previousDither;
            readonly ScriptableObject root, settings;

            public RenderSettingsScope()
            {
                previousCurrent = current.GetValue(null);
                previousDev = DevCache.GetValue(null);
                previousUnlit = ReadComparison("Unlit");
                previousDither = ReadComparison("Dither");
                root = Object.Instantiate((ScriptableObject)Static(SettingsType, "Current"));
                settings = Object.Instantiate((ScriptableObject)Static(SettingsType, "Base"));
                root.hideFlags = settings.hideFlags = HideFlags.HideAndDontSave;
                T(SettingsType).GetField("baseSettings", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(root, settings);
                current.SetValue(null, root);
            }

            public void Author(bool unlit, bool dither)
            {
                using var serialized = new UnityEditor.SerializedObject(settings);
                serialized.FindProperty("rendering.characterLighting").intValue = unlit ? 1 : 0;
                serialized.FindProperty("rendering.sceneDither").boolValue = dither;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssertAuthored(unlit, dither);
            }

            public void AssertAuthored(bool unlit, bool dither)
            {
                var rendering = Get(Static(SettingsType, "Base"), "Rendering");
                var lighting = Get(rendering, "CharacterLighting");
                Assert.AreEqual(unlit ? "Unlit" : "Cartoon", lighting.ToString());
                Assert.AreEqual(dither, Get(rendering, "SceneDither"));
                using var serialized = new UnityEditor.SerializedObject(settings);
                Assert.AreEqual(unlit ? 1 : 0, serialized.FindProperty("rendering.characterLighting").intValue);
                Assert.AreEqual(dither, serialized.FindProperty("rendering.sceneDither").boolValue);
            }

            public void Dispose()
            {
                current.SetValue(null, previousCurrent);
                try
                {
                    DevCache.SetValue(null, true);
                    ApplyRenderDefaults();
                    if (ReadComparison("Unlit") != previousUnlit) SetComparison("Unlit", previousUnlit);
                    if (ReadComparison("Dither") != previousDither) SetComparison("Dither", previousDither);
                }
                finally
                {
                    current.SetValue(null, previousCurrent);
                    DevCache.SetValue(null, previousDev);
                    Object.DestroyImmediate(settings);
                    Object.DestroyImmediate(root);
                }
            }
        }

        [Test, Category("DevRenderComparison")]
        public void ProductionRendering_StartupReadsAuthoredSettingsAndDevPreviewIsSessionOnly()
        {
            using var project = new RenderSettingsScope();
            foreach (bool unlit in new[] { false, true })
            foreach (bool dither in new[] { false, true })
            {
                project.Author(unlit, dither);
                DevCache.SetValue(null, true);
                SetComparison("Unlit", true);
                SetComparison("Dither", true);
                DevCache.SetValue(null, false);
                InvokeRenderStartup(RuntimeInitializeLoadType.SubsystemRegistration);
                AssertComparison(false, false);
                InvokeRenderStartup(RuntimeInitializeLoadType.BeforeSceneLoad);
                AssertComparison(unlit, dither);

                SetComparison("Unlit", !unlit);
                SetComparison("Dither", !dither);
                AssertComparison(unlit, dither);
                DevCache.SetValue(null, true);
                SetComparison("Unlit", !unlit);
                AssertComparison(!unlit, dither);
                SetComparison("Dither", !dither);
                AssertComparison(!unlit, !dither);
                project.AssertAuthored(unlit, dither);

                InvokeRenderStartup(RuntimeInitializeLoadType.SubsystemRegistration);
                AssertComparison(false, false);
                InvokeRenderStartup(RuntimeInitializeLoadType.BeforeSceneLoad);
                AssertComparison(unlit, dither);
                project.AssertAuthored(unlit, dither);
            }
        }

        static void ClickComparisonControl(Selectable control)
        {
            Assert.IsTrue(control.isActiveAndEnabled && control.IsInteractable(), control.name);
            var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            Assert.IsTrue(ExecuteEvents.Execute(control.gameObject, click, ExecuteEvents.pointerClickHandler));
        }

        [UnityTest, Category("DevRenderComparison")]
        public IEnumerator ComparisonGraphics_DraftApplyCancelSessionResetAndStandardPlay()
        {
            var graphics = CaptureGraphics();
            var restoreExtras = CaptureSettingsExtras();
            int rate = Application.targetFrameRate, vsync = QualitySettings.vSyncCount;
            const string languageKey = "CurtainCall.Language";
            string language = PlayerPrefs.HasKey(languageKey) ? PlayerPrefs.GetString(languageKey) : null;
            string[] keys = { "CurtainCall.Settings." + UnlitRow, "CurtainCall.Settings." + DitherRow };
            var prefs = keys.Select(k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null).ToArray();
            using var project = new RenderSettingsScope();
            object view = null;

            IEnumerator OpenGraphics()
            {
                var menu = Find("CurtainCall.StartLobby.StartMenu");
                Call(menu, "Show", Enum.Parse(T("CurtainCall.StartLobby.StartMenu+Page"), "Settings"));
                yield return null;
                var settings = Get(Find("CurtainCall.UI.SceneIntegration.CommonMenuUI"), "Settings");
                view = Get(settings, "Main");
                Assert.IsTrue((bool)Get(view, "IsVisible"));
                Call(view, "ShowPage", 1);
                yield return null;
                Assert.IsNotNull(SettingsRow(view, 1, "HideNearbyCharacter"));
            }

            IEnumerator CloseWith(string button)
            {
                var control = (Button)Get(view, button);
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!control.IsInteractable() && Time.realtimeSinceStartup < deadline) yield return null;
                ClickComparisonControl(control);
                while ((bool)Get(view, "IsVisible") && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsFalse((bool)Get(view, "IsVisible"), button);
                yield return null;
            }

            try
            {
                project.Author(true, true);
                yield return SceneManager.LoadSceneAsync("Start");
                yield return MenuReady();
                ApplyRenderDefaults();
                SetComparison("Unlit", false);
                SetComparison("Dither", false);
                yield return OpenGraphics();
                Assert.IsFalse(SettingsToggle(view, UnlitRow).isOn);
                Assert.IsFalse(SettingsToggle(view, DitherRow).isOn);
                ClickComparisonControl(SettingsToggle(view, UnlitRow));
                ClickComparisonControl(SettingsToggle(view, DitherRow));
                AssertComparison(false, false);
                yield return CloseWith("CancelButton");

                yield return OpenGraphics();
                Assert.IsFalse(SettingsToggle(view, UnlitRow).isOn);
                Assert.IsFalse(SettingsToggle(view, DitherRow).isOn);
                ClickComparisonControl(SettingsToggle(view, UnlitRow));
                yield return CloseWith("ApplyButton");
                AssertComparison(true, false);

                yield return OpenGraphics();
                Assert.IsTrue(SettingsToggle(view, UnlitRow).isOn);
                ClickComparisonControl(SettingsToggle(view, UnlitRow));
                ClickComparisonControl(SettingsToggle(view, DitherRow));
                AssertComparison(true, false);
                yield return CloseWith("ApplyButton");
                AssertComparison(false, true);
                project.AssertAuthored(true, true);

                yield return OpenGraphics();
                Assert.IsTrue(SettingsToggle(view, DitherRow).isOn);
                ClickComparisonControl(SettingsToggle(view, DitherRow));
                yield return CloseWith("ApplyButton");
                AssertComparison(false, false);
                project.AssertAuthored(true, true);

                yield return OpenGraphics();
                ClickComparisonControl(SettingsToggle(view, UnlitRow));
                ClickComparisonControl(SettingsToggle(view, DitherRow));
                yield return CloseWith("ApplyButton");
                AssertComparison(true, true);
                for (int i = 0; i < keys.Length; i++)
                    Assert.AreEqual(prefs[i], PlayerPrefs.HasKey(keys[i]) ? (int?)PlayerPrefs.GetInt(keys[i]) : null, keys[i]);

                project.AssertAuthored(true, true);
                InvokeRenderStartup(RuntimeInitializeLoadType.SubsystemRegistration);
                AssertComparison(false, false);
                InvokeRenderStartup(RuntimeInitializeLoadType.BeforeSceneLoad);
                yield return SceneManager.LoadSceneAsync("Start");
                yield return MenuReady();
                yield return OpenGraphics();
                AssertComparison(true, true);
                Assert.IsTrue(SettingsToggle(view, UnlitRow).isOn);
                Assert.IsTrue(SettingsToggle(view, DitherRow).isOn);
                yield return CloseWith("CancelButton");

                DevCache.SetValue(null, false);
                SetComparison("Unlit", false);
                SetComparison("Dither", false);
                AssertComparison(true, true);
                yield return OpenGraphics();
                Assert.IsNull(SettingsContent(view).Find(UnlitRow + "_Row"));
                Assert.IsNull(SettingsContent(view).Find(DitherRow + "_Row"));
                yield return CloseWith("CancelButton");
            }
            finally
            {
                // The render settings scope restores the original singleton, Dev mode and effects.
                for (int i = 0; i < keys.Length; i++)
                    if (prefs[i].HasValue) PlayerPrefs.SetInt(keys[i], prefs[i].Value); else PlayerPrefs.DeleteKey(keys[i]);
                if (language == null) PlayerPrefs.DeleteKey(languageKey); else PlayerPrefs.SetString(languageKey, language);
                restoreExtras();
                RestoreGraphics(graphics);
                Application.targetFrameRate = rate;
                QualitySettings.vSyncCount = vsync;
            }
        }

        [UnityTest, Category("DevRenderComparison")]
        public IEnumerator ComparisonPixels_ToonUnlitAndDitherFollowReplacementMainCamera()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Pixel readback requires a graphics device.");
            yield return null;
            var mains = Camera.allCameras.Where(c => c.CompareTag("MainCamera")).ToArray();
            using var project = new RenderSettingsScope();
            var root = new GameObject("Render comparison pixel fixture");
            var target = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(64, 64, TextureFormat.RGB24, false);
            var savedGraphics = CaptureGraphics();
            var screenLook = T(ComparisonType).GetProperty("Look");
            void Choose(string name) => screenLook.SetValue(null, Enum.Parse(screenLook.PropertyType, name));
            Material cloth = null;
            Camera MakeCamera()
            {
                var go = new GameObject("Comparison camera");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = Vector3.back * 3;
                var cam = go.AddComponent<Camera>();
                cam.tag = "MainCamera";
                cam.orthographic = true;
                cam.orthographicSize = 1;
                cam.cullingMask = 1 << 30;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.417f, .369f, .513f);
                cam.allowHDR = false;
                cam.allowMSAA = false;
                cam.targetTexture = target;
                Assert.AreSame(cam, Camera.main);
                return cam;
            }
            Color32[] Read(Camera cam)
            {
                var saved = RenderTexture.active;
                try
                {
                    cam.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 64, 64), 0, 0, false);
                    image.Apply(false);
                    return image.GetPixels32();
                }
                finally { RenderTexture.active = saved; }
            }
            // Use flat interior regions, away from the silhouette and render-target edges.
            Color32[] Patch(Color32[] pixels, int start, int size) =>
                Enumerable.Range(0, size * size).Select(i => pixels[(start + i / size) * 64 + start + i % size]).ToArray();

            bool fog = RenderSettings.fog;
            try
            {
                foreach (var c in mains) c.tag = "Untagged";
                RenderSettings.fog = false;
                root.transform.position = new Vector3(8000, 8000, 8000);
                var subject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                subject.transform.SetParent(root.transform, false);
                subject.layer = 30;
                var shader = Shader.Find("CurtainCall/Characters/Modular cloth");
                Assert.IsNotNull(shader);
                cloth = new Material(shader);
                cloth.SetColor("_ClothColor", new Color(.37f, .59f, .81f));
                subject.GetComponent<Renderer>().sharedMaterial = cloth;
                var first = MakeCamera();
                DevCache.SetValue(null, false);
                InvokeRenderStartup(RuntimeInitializeLoadType.SubsystemRegistration);
                cloth.SetFloat("_FixedToon", 2);
                // Let Unity register the newly positioned renderer before taking the reference.
                yield return null;
                Read(first);
                var reference = Patch(Read(first), 24, 16);
                project.Author(false, false);
                ApplyRenderDefaults(); // Project Cartoon must override even an authored Unlit material.
                var toon = Patch(Read(first), 24, 16);
                Assert.IsTrue(toon.Where((p, i) => Math.Abs(p.b - reference[i].b) > 5).Count() > 32,
                    "The toon-lit cloth must visibly differ from the authored unlit reference.");
                cloth.SetFloat("_FixedToon", 1);
                project.Author(true, false);
                ApplyRenderDefaults();
                var unlit = Read(first);
                CollectionAssert.AreEqual(reference, Patch(unlit, 24, 16));
                var flat = Patch(unlit, 4, 12);
                Assert.AreEqual(1, flat.Distinct().Count(), "Uniform camera clear before dithering");

                project.Author(true, true);
                Choose("LowFi");
                ApplyRenderDefaults();
                var dithered = Patch(Read(first), 4, 12);
                Assert.Greater(dithered.Distinct().Count(), 1, "Screen-space dither must vary a uniform field.");
                first.enabled = false;
                first.tag = "Untagged";
                var replacement = MakeCamera();
                CollectionAssert.AreEqual(dithered, Patch(Read(replacement), 4, 12));
                Choose("Original");
                CollectionAssert.AreEqual(flat, Patch(Read(replacement), 4, 12));
                Choose("Automatic");
                var automatic = Read(replacement);
                Choose("Poster");
                var poster = Read(replacement);
                Assert.IsFalse(automatic.SequenceEqual(poster), "Poster must visibly change the frame");
                Choose("Automatic");
                CollectionAssert.AreEqual(automatic, Read(replacement), "Automatic must drop the previous manual palette");

                // Keep the same camera and the waiting room loaded across additive scene changes.
                var initial = SceneManager.GetActiveScene();
                var venues = new System.Collections.Generic.List<Scene>();
                Color32[] At(string name)
                {
                    var scene = SceneManager.GetSceneByName(name);
                    if (!scene.isLoaded)
                    {
                        scene = SceneManager.CreateScene(name);
                        venues.Add(scene);
                    }
                    Assert.IsTrue(SceneManager.SetActiveScene(scene));
                    return Read(replacement);
                }
                try
                {
                    var lobby = At("Lobby");
                    var backstage = At("WaitingRoom");
                    var show = At("Tightrope");
                    Assert.IsFalse(lobby.SequenceEqual(backstage));
                    Assert.IsFalse(backstage.SequenceEqual(show));
                    CollectionAssert.AreEqual(show, At("HumanCannon"));
                    CollectionAssert.AreEqual(backstage, At("escape_route"));
                    CollectionAssert.AreEqual(backstage, At("WaitingRoom"));
                    CollectionAssert.AreEqual(lobby, At("Lobby"));
                }
                finally
                {
                    SceneManager.SetActiveScene(initial);
                    foreach (var scene in venues) SceneManager.UnloadSceneAsync(scene);
                }
                Choose("LowFi");

                DevCache.SetValue(null, true);
                SetComparison("Dither", false);
                var undithered = Read(replacement);
                CollectionAssert.AreEqual(flat, Patch(undithered, 4, 12));
                CollectionAssert.AreEqual(reference, Patch(undithered, 24, 16));
                SetComparison("Unlit", false);
                CollectionAssert.AreEqual(toon, Patch(Read(replacement), 24, 16));
                project.AssertAuthored(true, true);
                DevCache.SetValue(null, false);
                ApplyRenderDefaults();
                CollectionAssert.AreEqual(dithered, Patch(Read(replacement), 4, 12));
            }
            finally
            {
                RestoreGraphics(savedGraphics);
                RenderSettings.fog = fog;
                Object.DestroyImmediate(root);
                foreach (var c in mains) if (c) c.tag = "MainCamera";
                Object.DestroyImmediate(cloth);
                Object.DestroyImmediate(image);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }
    }
}
