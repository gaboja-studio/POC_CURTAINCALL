using System.Linq;
using System.Reflection;
using CurtainCall.Settings;
using CurtainCall.UI.SceneIntegration;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.Cameras.EditorTools
{
    public sealed class VenueRenderingTests
    {
        static int Pass(string name) => (int)typeof(GameRenderStyle)
            .GetMethod("VenuePass", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { name });

        [Test]
        public void AutomaticLookDoesNotInheritAnOldManualPalette()
        {
            const string auto = "CurtainCall.Settings.VenueLook";
            const string manual = "CurtainCall.Settings.ScreenLook";
            const string current = "CurtainCall.Settings.ScreenLookV2";
            var keys = new[] { auto, manual, current };
            var previous = System.Array.ConvertAll(keys, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
            try
            {
                PlayerPrefs.DeleteKey(current);
                PlayerPrefs.SetInt(auto, 0);
                PlayerPrefs.SetInt(manual, (int)GameRenderStyle.ScreenLook.Poster);
                Assert.AreEqual(GameRenderStyle.ScreenLook.Automatic, GameRenderStyle.Look);
                foreach (var look in new[] { GameRenderStyle.ScreenLook.Poster, GameRenderStyle.ScreenLook.Automatic,
                                             GameRenderStyle.ScreenLook.Original })
                {
                    GameRenderStyle.Look = look;
                    Assert.AreEqual((int)look, PlayerPrefs.GetInt(current));
                    Assert.AreEqual(look, GameRenderStyle.Look);
                }
                PlayerPrefs.SetInt(current, 99);
                Assert.AreEqual(GameRenderStyle.DefaultLook, GameRenderStyle.Look);
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (previous[i].HasValue) PlayerPrefs.SetInt(keys[i], previous[i].Value);
                    else PlayerPrefs.DeleteKey(keys[i]);
            }
        }

        [Test]
        public void ObservationLensFollowsBothSidesWithinFixedRing()
        {
            var type = typeof(GameRenderStyle).Assembly.GetType("CurtainCall.ArtDirection.HouseGaze", true);
            var offset = type.GetMethod("Offset", BindingFlags.NonPublic | BindingFlags.Static);
            Vector2 Look(float x, float y, float z) => (Vector2)offset.Invoke(null, new object[]{new Vector3(x,y,z)});
            Vector2 left = Look(-7.5f, -10, -178), right = Look(7.5f, -10, -178);
            Assert.Less(left.x, -1f);
            Assert.AreEqual(-left.x, right.x, .001f);
            Assert.Greater(Look(0,5,-30).y, 0);
            Assert.Less(left.y, 0);
            Assert.LessOrEqual(Look(30, 14, 0).magnitude, 2.49f);
        }

        [Test]
        public void DormitoryBedMeshesMatchTheirBlockersAndLaundryHasCollision()
        {
            var dorm = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Resources/Prefabs/Spaces/WaitingRoom/S02_Dormitory.prefab");
            var beds = dorm.GetComponentsInChildren<WaitingRoom.NightBed>(true);
            Assert.AreEqual(4, beds.Length);
            foreach (var bed in beds)
            {
                var shape = bed.GetComponent<BoxCollider>();
                var model = bed.GetComponentInChildren<MeshFilter>();
                var center = bed.transform.InverseTransformPoint(model.transform.TransformPoint(model.sharedMesh.bounds.center));
                Assert.AreEqual(shape.center.x, center.x, .01f, bed.name);
                Assert.AreEqual(shape.center.z, center.z, .01f, bed.name);
            }
            var sack = System.Array.Find(dorm.GetComponentsInChildren<MeshCollider>(true), c => c.name == "LaundrySack");
            Assert.IsNotNull(sack);
            Assert.IsTrue(sack.enabled && !sack.isTrigger && sack.sharedMesh != null);
        }

        [Test]
        public void BathroomSkinCoversBlockerAndBreaksWithItsFragments()
        {
            var dorm = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Resources/Prefabs/Spaces/WaitingRoom/S02_Dormitory.prefab");
            var wall = System.Array.Find(dorm.GetComponentsInChildren<WaitingRoom.BreakableWall>(true),
                w => w.TargetId == "restroom-breach");
            Assert.IsNotNull(wall);
            var blocker = wall.GetComponent<BoxCollider>();
            var front = blocker.center.z + blocker.size.z * .5f;
            var coverage = new Bounds(new Vector3(blocker.center.x,blocker.center.y,front),Vector3.zero);
            int count = 0;
            foreach (var part in wall.GetComponentsInChildren<MeshFilter>(true))
            {
                if (part.name != "RestroomFace") continue;
                Assert.IsNotNull(part.sharedMesh);
                Assert.IsTrue(part.transform.parent.name.StartsWith("Block_"));
                foreach (var point in part.sharedMesh.vertices)
                {
                    var local = wall.transform.InverseTransformPoint(part.transform.TransformPoint(point));
                    Assert.AreEqual(front, local.z, .0002f);
                    coverage.Encapsulate(local);
                }
                count++;
            }
            Assert.AreEqual(40, count);
            Assert.AreEqual(blocker.size.x, coverage.size.x, .0002f);
            Assert.AreEqual(blocker.size.y, coverage.size.y, .0002f);
            Assert.AreEqual(blocker.center.x, coverage.center.x, .0002f);
            Assert.AreEqual(blocker.center.y, coverage.center.y, .0002f);
            Assert.IsNotNull(wall.transform.Find("CrackWeb/BreachLedger"));
        }

        [Test]
        public void GameplayScenesUseTheCorrectShaderPass()
        {
            var spaces = GameSettings.Base.SpaceTransition;
            var shader = Resources.Load<Shader>("Prefabs/Controllers/Camera/VenueFinish");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            var mat = new Material(shader);
            try
            {
                Assert.AreEqual(4, mat.passCount);
                Assert.AreEqual(2, mat.FindPass("TitleStage"));
                Assert.AreEqual(0, mat.FindPass("Backstage"));
                Assert.AreEqual(1, mat.FindPass("Performance"));
                Assert.AreEqual(3, mat.FindPass("WaitingRoom"));
                Assert.AreEqual(3, Pass(spaces.WaitingRoomScene));
                Assert.AreEqual(0, Pass(spaces.EscapeRouteScene));
                Assert.AreEqual(1, Pass(spaces.TightropeScene));
                Assert.AreEqual(1, Pass(spaces.HumanCannonScene));
                Assert.AreEqual(1, Pass(spaces.PerformanceScene));
                Assert.AreEqual(-1, Pass(spaces.HubScene));
                Assert.AreEqual(-1, Pass("Start"));
                Assert.AreEqual(-1, Pass("TightropeAssetReview"));
            }
            finally { Object.DestroyImmediate(mat); }
        }

        [Test]
        public void OnlyUsableObjectsTintVisibleSurfaces()
        {
            const BindingFlags inspect = BindingFlags.NonPublic | BindingFlags.Instance;
            var target = new GameObject("Test interaction");
            var material = new Material(Resources.Load<Shader>("TightropeOutline"));
            material.SetFloat("_OutlinePixels", 3);
            material.SetColor("_OutlineColor", Color.white);
            try
            {
                using var outline = new InteractionOutline(target.transform, material);
                var ink = (SilhouetteOutline)typeof(InteractionOutline).GetField("silhouette", inspect).GetValue(outline);
                var apply = typeof(InteractionOutline).GetMethod("Present", inspect);
                var cue = apply.GetParameters()[1].ParameterType;
                float Draw(string value)
                {
                    apply.Invoke(outline, new[] { material, System.Enum.Parse(cue, value) });
                    return (float)typeof(SilhouetteOutline).GetProperty("SurfaceTint", inspect).GetValue(ink);
                }
                float nearby = Draw("Nearby");
                Assert.Greater(nearby, 0);
                float focused = Draw("Selected");
                Assert.Greater(focused, nearby);
                Assert.LessOrEqual(focused, .12f);
                Assert.Greater(ink.Color.g, ink.Color.r);
                Assert.AreEqual(0f, Draw("Unavailable"));
                Assert.AreEqual(0f, Draw("Original"));
                Assert.AreEqual(Color.white, ink.Color);
                Assert.AreEqual(3, ink.Pixels);
            }
            finally { Object.DestroyImmediate(material); Object.DestroyImmediate(target); }
        }

        [TestCase("HumanCannon")]
        [TestCase("Tightrope")]
        public void VenueHasEditableSceneryBeforePlayback(string venue)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Scenes/InGame/MainStage/Scenery/{venue} Scenery.prefab");
            Assert.IsNotNull(root);
            Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));
            Assert.IsNotNull(root.transform.Find("Velvet balcony rails"));
            var components = root.GetComponentsInChildren<MonoBehaviour>(true);
            var host = components.Single(x => x.GetType().Name == "VenuePresentation");
            Assert.IsNotNull(new SerializedObject(host).FindProperty("eye").objectReferenceValue);
            var rig = components.Single(x => x.GetType().Name == "Understage");
            var drives = new SerializedObject(rig).FindProperty("drives");
            Assert.Greater(drives.arraySize, 0);
            for (int i = 0; i < drives.arraySize; ++i)
                Assert.IsNotNull(drives.GetArrayElementAtIndex(i).FindPropertyRelative("part").objectReferenceValue);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Assert.IsNotNull(r.GetComponent<MeshFilter>().sharedMesh, r.name);
                Assert.IsNotNull(r.sharedMaterial, r.name);
            }
        }

        [Test]
        public void PracticeUsesPerformanceTrampolineAndAuthoredPlatforms()
        {
            const string kits = "Assets/Resources/Prefabs/Objects/ETCs/";
            var native = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/LevelObjects/공연·기믹/PerformanceTrampoline5p35x0p65x4p951.prefab");
            var parts = native.GetComponentsInChildren<MeshFilter>(true).Where(f => f.transform.parent && f.transform.parent.name == "CC_Trampoline").ToArray();
            Assert.AreEqual(3, parts.Length);
            foreach (var path in new[] { kits + "HumanCannonArtKit/Prepared/RoundTrampolinePrepared.prefab",
                         "Assets/Resources/Prefabs/Spaces/WaitingRoom/S11_StageGear.prefab" })
            {
                var partsInRoom = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>(true);
                foreach (var part in parts)
                {
                    var matches = partsInRoom.Where(f => f.transform.parent && f.transform.parent.name == "CC_Trampoline" && f.name == part.name).ToArray();
                    Assert.IsNotEmpty(matches, path);
                    foreach (var f in matches)
                    {
                        Assert.AreSame(part.sharedMesh, f.sharedMesh, path);
                        Assert.AreSame(part.GetComponent<MeshRenderer>().sharedMaterial, f.GetComponent<MeshRenderer>().sharedMaterial);
                    }
                }
            }
            var tightrope = AssetDatabase.LoadAssetAtPath<GameObject>(kits + "TightropeArtKit/Prepared/TightropeCoursePrepared.prefab");
            foreach (var label in new[] { "Start", "Finish" })
                Assert.IsNotNull(tightrope.transform.Find($"{label} deck anchor/{label}PlatformSafeGround").GetComponent<ArtDirection.DeckSurface>());
            var course = AssetDatabase.LoadAssetAtPath<GameObject>(kits + "HumanCannonArtKit/Prepared/RehearsalCourseFromPerformance.prefab")
                .GetComponent<WaitingRoom.RehearsalCannonCourse>();
            Assert.IsNotNull(course.FinishDeck.Find("FinishSafeGround").GetComponent<ArtDirection.DeckSurface>());
        }

        [Test]
        public void StageAssetsHaveNoGameplayComponents()
        {
            foreach (string name in new[] { "ArtDirection/House", "Venue/HouseSpeaker", "Venue/HouseWheel", "Venue/HouseWeight",
                         "Venue/HouseBezel", "Venue/HouseGearbox", "Venue/HousePelmet", "Venue/AtelierCatMask" })
            {
                var model = Resources.Load<GameObject>(name);
                Assert.IsNotNull(model, name);
                Assert.IsNotEmpty(model.GetComponentsInChildren<MeshRenderer>(true), name);
                Assert.IsEmpty(model.GetComponentsInChildren<Collider>(true), name);
                Assert.IsEmpty(model.GetComponentsInChildren<Rigidbody>(true), name);
            }
            Assert.IsNotNull(Resources.Load<Texture2D>("Venue/SpeakerAlbedo"));
            Assert.IsNotNull(Resources.Load<Texture2D>("Venue/WheelAlbedo"));
            Assert.IsNotNull(Resources.Load<Texture2D>("Venue/WeightAlbedo"));
            foreach (var id in new[] { "Bezel", "Gearbox", "Pelmet" })
            {
                var map = Resources.Load<Texture2D>("Venue/" + id + "Albedo");
                Assert.IsNotNull(map, id);
                Assert.AreEqual(2048, map.width, id);
                var asset = Resources.Load<GameObject>("Venue/House" + id);
                var filter = asset.GetComponentInChildren<MeshFilter>();
                var mesh = filter.sharedMesh;
                Assert.AreEqual(1, mesh.subMeshCount, id);
                Assert.LessOrEqual(mesh.GetIndexCount(0), 3000u, id);
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0), id);
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal), id);
                Assert.Less(mesh.bounds.center.magnitude, .012f, id);
                Assert.AreEqual(1f, Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y), .012f, id);
            }
            var tower = Resources.Load<Shader>("ArtDirection/FlyTower");
            var backstage = Resources.Load<Shader>("ArtDirection/Backstage");
            Assert.IsNotNull(backstage);
            Assert.IsFalse(ShaderUtil.ShaderHasError(backstage));
            Assert.IsNotNull(tower);
            Assert.IsFalse(ShaderUtil.ShaderHasError(tower));
            var floor = Resources.Load<Shader>("ArtDirection/StageFloor");
            Assert.IsNotNull(floor);
            Assert.IsFalse(ShaderUtil.ShaderHasError(floor));
            Assert.IsNotNull(Resources.Load<Sprite>("Venue/Callboard"));
            var cat = System.Array.Find(CharacterArt.PlayerAppearanceCatalog.Current.models,
                m => m.prefab && m.prefab.name == "Cat").prefab;
            Assert.IsNotNull(cat);
            var atlas = cat.GetComponent<Player.HumanoidModel>().Original.sharedMaterial.GetTexture("_BaseMap");
            Assert.IsNotNull(atlas);
            Assert.AreEqual("AtelierCat", atlas.name);
            var porcelain = Resources.Load<Shader>("ArtDirection/Porcelain");
            Assert.IsNotNull(porcelain);
            Assert.IsFalse(ShaderUtil.ShaderHasError(porcelain));
        }
    }
}
