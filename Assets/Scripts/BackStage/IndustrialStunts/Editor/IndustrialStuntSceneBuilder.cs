using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CurtainCall.EscapeRoute.EditorTools;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Volume = CurtainCall.BackStage.EditorTools.StuntMeshCarver.Volume;

namespace CurtainCall.BackStage.EditorTools
{
    /// <summary>
    /// 회의용 공장 씬을 복사해 07 크레인 · 08 용광로 · 09 프레스의 묘기 임시 구조물을 만든다(Task-20261229-248).
    /// 원본 씬과 원본 메시는 바꾸지 않는다. 다시 실행하면 복사본을 처음부터 새로 만든다. 좌표는 월드 미터다.
    /// </summary>
    public static class IndustrialStuntSceneBuilder
    {
        const string SourceScene = "Assets/Scenes/Tests/BackstageRework/FoundryTour/FoundryTour.unity";
        const string Folder = "Assets/Scenes/Tests/BackstageRework/IndustrialStunts";
        const string ScenePath = Folder + "/IndustrialStunts.unity";
        const string MeshFolder = Folder + "/Meshes";
        const string CannonKit = "Assets/Resources/Prefabs/Objects/ETCs/HumanCannonArtKit/Prepared/";
        const string RopeKit = "Assets/Resources/Prefabs/Objects/ETCs/TightropeArtKit/";
        const float High = 12.5f, Deck = 13f;
        static readonly Vector2 Furnace = new(5.3f, 69f);
        static Material steel, danger, guide, molten;

        [MenuItem("Curtain Call/제작·유지보수/백스테이지/산업 구역 묘기 임시 씬 다시 만들기")]
        static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("산업 구역 묘기 임시 씬",
                "복사본에서 직접 고친 내용은 사라집니다. 원본 씬에서 다시 만들까요?", "다시 만들기", "취소")) return;
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Build();
        }

        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("편집 모드에서 실행하세요.");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new System.InvalidOperationException("저장하지 않은 씬 변경이 있습니다. 먼저 저장하세요.");
            EnsureFolder(Folder);
            var scene = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, ScenePath, true)) throw new IOException("씬 복사 실패");
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            AssetDatabase.DeleteAsset(MeshFolder); EnsureFolder(MeshFolder);
            steel = MaterialAsset("StuntSteel", new Color(.42f, .45f, .5f), 0f);
            danger = MaterialAsset("StuntDanger", new Color(.75f, .12f, .08f), .25f);
            guide = MaterialAsset("StuntGuide", new Color(1f, .78f, .1f), .8f);
            molten = MaterialAsset("StuntMolten", new Color(1f, .33f, .04f), 2.2f);

            var industry = Root(scene, "산업 구역");
            var craneZone = industry.Find("대형 크레인 작업장");
            foreach (var name in new[] { "공중그네", "크레인 와이어", "전자석", "매달린 철판", "크레인 이동 장치" })
                craneZone.Find(name).gameObject.SetActive(false);
            CarveScene(industry);

            var root = new GameObject("묘기 임시 구조물").transform;
            root.gameObject.SetActive(false);
            var ropes = new List<BoxCollider>();
            var pole = BuildCrane(Group(root, "07 크레인"));
            var course = Group(root, "외줄");
            var station = BuildFurnace(Group(root, "08 용광로"), course, ropes);
            BuildPress(Group(root, "09 프레스"), course, ropes);
            ConfigureCourse(course, ropes);

            var devices = Group(root, "묘기 장치 연결");
            Assign(devices.gameObject.AddComponent<HumanCannonSystem>(), "stations", station);
            Assign(devices.gameObject.AddComponent<HumanCannonPoleSystem>(), "poles", pole);
            BuildTestPoints(Group(root, "시험 순간이동 지점"));
            root.gameObject.SetActive(true);
            MoveSpawns();
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[IndustrialStunts] 세 구역 임시 구조물 배치 완료");
        }

        static void CarveScene(Transform industry)
        {
            var volumes = new List<Volume>
            {
                // 용광로 위쪽: 12.5m 작업층 위로 솟은 몸통과 꼭대기
                Volume.Drum(Furnace.x, Furnace.y, 9.2f, High + .03f, 60f),
                // 작업층 높이에 남은 뚜껑 면과 몸통 속
                Volume.Drum(Furnace.x, Furnace.y, 8.3f, 11.5f, High + .1f),
                Volume.Drum(Furnace.x, Furnace.y, 7.6f, 7.5f, 11.6f),
                // 그네 도약을 받는 난간 구멍
                Volume.Box(9f, 12f, High + .05f, 15f, 58.4f, 60.8f),
                // 외줄 끝에서 대포 발판으로 나가는 난간 구멍
                Volume.Box(-5f, -2.8f, High + .05f, 14.6f, 62.75f, 64.2f),
                // 프레스 가운데 작업대와 롤러
                Volume.Box(-19.45f, -13.55f, -9f, 4.6f, 38.4f, 52.4f),
                // 프레스 남쪽 출구의 턱
                Volume.Box(-18.7f, -14.3f, .02f, 4.6f, 37f, 38.5f),
                // 금형 교체장 남쪽·서쪽 벽과 가운데 금형 선반
                Volume.Box(-18.7f, -12.9f, .05f, 3.6f, 52.2f, 56.8f),
                // 승강대에서 조종석 발판으로 나가는 난간 구멍
                Volume.Box(15.9f, 17.3f, Deck + .02f, 14.8f, 41f, 42f),
            };
            var cache = new Dictionary<(Mesh, Matrix4x4), Mesh>();
            foreach (string zone in new[] { "대형 크레인 작업장", "거대 용광로", "철판 프레스" })
                foreach (var part in industry.Find(zone).GetComponentsInChildren<Transform>(true))
                {
                    if (part.TryGetComponent(out MeshFilter filter) && filter.sharedMesh) filter.sharedMesh = Carved(filter.sharedMesh, part, "외형");
                    if (part.TryGetComponent(out MeshCollider body) && body.sharedMesh) body.sharedMesh = Carved(body.sharedMesh, part, "판정");
                }

            Mesh Carved(Mesh source, Transform part, string kind)
            {
                var key = (source, part.localToWorldMatrix);
                if (cache.TryGetValue(key, out var known)) return known;
                var mesh = StuntMeshCarver.Carve(source, part.localToWorldMatrix, volumes);
                if (mesh == null) return cache[key] = source;
                mesh.name = $"{source.name} 임시 {kind}";
                AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath($"{MeshFolder}/{part.parent.name} - {part.name} {kind}.asset"));
                return cache[key] = mesh;
            }
        }

        static HumanCannonPole BuildCrane(Transform parent)
        {
            Block(parent, "출발대 바닥", new Vector3(13.95f, Deck - .1f, 43.5f), new Vector3(4.1f, .2f, 3.4f), steel);
            var near = Console(parent, "조종석 (출발대)", new Vector3(16.7f, Deck, 44.2f), Vector3.forward);
            Block(parent, "조종석 발판", new Vector3(16.7f, Deck - .1f, 43.4f), new Vector3(1.6f, .2f, 4.2f), steel);
            var far = Console(parent, "조종석 (용광로 쪽)", new Vector3(12.6f, High, 62.2f), Vector3.back);
            var bridge = Block(parent, "움직이는 천장 보", new Vector3(11f, 24.4f, 46.5f), new Vector3(10f, .5f, .7f), steel, false).transform;
            var carriage = Group(parent, "그네 운반부");
            carriage.position = new Vector3(13f, 15.5f, 46.5f);
            Block(carriage, "이동 상자", new Vector3(13f, 23.9f, 46.5f), new Vector3(1.6f, .6f, 1.2f), guide, false);
            foreach (float side in new[] { -.6f, .6f })
                Block(carriage, "그네 줄", new Vector3(13f + side, 19.7f, 46.5f), new Vector3(.06f, 8.2f, .06f), steel, false);
            var pole = Pole(carriage, "크레인 공중그네", new Vector3(13f, 15.5f, 46.5f), Vector3.forward);
            // 도약 지점: 천장에서 내려온 노란 표시 네 개 안쪽(반지름 1.5m)에 그네를 세운다.
            for (int i = 0; i < 4; i++)
            {
                var offset = Quaternion.Euler(0, 45 + i * 90, 0) * Vector3.forward * 1.8f;
                Block(parent, "도약 지점 표시", new Vector3(10f, 18f, 52.5f) + offset, new Vector3(.18f, 1.2f, .18f), guide, false);
                Block(parent, "도약 지점 표시 줄", new Vector3(10f, 21.5f, 52.5f) + offset, new Vector3(.04f, 6f, .04f), steel, false);
            }
            Block(parent, "도약 착지 표시", new Vector3(10.4f, High + .015f, 60.6f), new Vector3(2.6f, .03f, .5f), guide, false);

            var crane = parent.gameObject.AddComponent<StuntCrane>();
            var data = new SerializedObject(crane);
            data.FindProperty("carriage").objectReferenceValue = carriage;
            data.FindProperty("bridge").objectReferenceValue = bridge;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assign(crane, "seats", near, far);
            return pole;
        }

        static HumanCannonStation BuildFurnace(Transform parent, Transform course, List<BoxCollider> ropes)
        {
            var surface = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            surface.name = "쇳물"; surface.transform.SetParent(parent, false);
            surface.transform.position = new Vector3(Furnace.x, 7.9f, Furnace.y);
            surface.transform.localScale = new Vector3(15.3f, .1f, 15.3f);
            Object.DestroyImmediate(surface.GetComponent<Collider>());
            surface.GetComponent<Renderer>().sharedMaterial = molten;
            var death = new GameObject("쇳물 즉사 영역").transform;
            death.SetParent(parent, false); death.position = new Vector3(Furnace.x, 8.1f, Furnace.y);
            death.gameObject.AddComponent<StuntDeathVolume>();
            // 자른 자리의 안쪽 벽. 위에서 내려다볼 때 뒷면이 비어 보이지 않게 한다.
            for (int i = 0; i < 32; i++)
            {
                var turn = Quaternion.Euler(0, i * 11.25f, 0);
                var wall = Block(parent, "용광로 안쪽 벽", new Vector3(Furnace.x, 10.1f, Furnace.y) + turn * Vector3.forward * 8f,
                    new Vector3(1.68f, 4.6f, .1f), steel, false);
                wall.transform.rotation = turn * Quaternion.Euler(11.3f, 0, 0); // 몸통처럼 위가 넓다
            }

            Vector3 from = new(13.7f, High, 73.9f), to = new(-3.1f, High, 64.15f);
            ropes.Add(Rope(course, "용광로 외줄", from, to));

            Block(parent, "대포 발판", new Vector3(-6.7f, High - .15f, 62.4f), new Vector3(3.8f, .3f, 3f), steel);
            Block(parent, "대포 발판 연결부", new Vector3(-3.95f, High - .15f, 63.45f), new Vector3(1.9f, .3f, 1.4f), steel);
            Vector3 cannonAt = new(-7f, High, 62.5f), target = new(-7.5f, 0f, 55.5f);
            var cannon = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CannonKit + "RehearsalCourseFromPerformance.prefab")
                .GetComponentInChildren<HumanCannonStation>(true).gameObject, parent);
            cannon.SetActive(true); cannon.name = "인간 대포";
            cannon.transform.SetPositionAndRotation(cannonAt, Quaternion.LookRotation(Vector3.ProjectOnPlane(target - cannonAt, Vector3.up)));
            var station = cannon.GetComponent<HumanCannonStation>();
            // 포구 위치에서 표적까지 맞는 수평 속도를 실제 포구 높이로 계산한다.
            const float up = 8f, pad = .5f;
            float gravity = GameSettings.Base.Character.Gravity;
            float fall = station.Muzzle.position.y - pad;
            float seconds = (up + Mathf.Sqrt(up * up + 2f * gravity * fall)) / gravity;
            float distance = Vector3.ProjectOnPlane(target - station.Muzzle.position, Vector3.up).magnitude;
            var data = new SerializedObject(station);
            data.FindProperty("upwardSpeed").floatValue = up;
            data.FindProperty("forwardSpeed").floatValue = distance / seconds;
            data.ApplyModifiedPropertiesWithoutUndo();

            var trampoline = Block(parent, "고정 트램펄린", target + Vector3.up * pad * .5f, new Vector3(3.6f, pad, 3.6f), guide);
            trampoline.AddComponent<HumanCannonLandingZone>();
            trampoline.AddComponent<StuntTrampoline>();
            foreach (float side in new[] { -2.1f, 2.1f })
            {
                Block(parent, "위험 테두리", target + new Vector3(side, .02f, 0), new Vector3(.6f, .04f, 4.8f), danger, false);
                Block(parent, "위험 테두리", target + new Vector3(0, .02f, side), new Vector3(4.8f, .04f, .6f), danger, false);
            }
            return station;
        }

        static void BuildPress(Transform parent, Transform course, List<BoxCollider> ropes)
        {
            const float west = -18f, east = -15f;
            ropes.Add(Rope(course, "프레스 외줄 1", new Vector3(west, 0, 52.5f), new Vector3(west, 0, 46.9f)));
            ropes.Add(Rope(course, "프레스 외줄 2", new Vector3(east, 0, 48.4f), new Vector3(east, 0, 42.6f)));
            ropes.Add(Rope(course, "프레스 외줄 3", new Vector3(west, 0, 44.1f), new Vector3(west, 0, 38.4f)));
            parent.position = new Vector3(-16.5f, 0, 45.5f);
            Block(parent, "프레스 출발 발판", new Vector3(-18f, -.1f, 53.6f), new Vector3(2f, .2f, 2.4f), steel);
            var press = parent.gameObject.AddComponent<StuntPress>();
            var data = new SerializedObject(press);
            var pairs = data.FindProperty("pairs");
            float[] centers = { 49.8f, 45.5f, 41.2f };
            pairs.arraySize = centers.Length;
            for (int i = 0; i < centers.Length; i++)
            {
                var size = new Vector3(3.1f, 3.2f, 1.6f);
                var left = Block(parent, $"프레스 판 {i + 1} 서쪽", new Vector3(-16.5f - 4.65f, 1.3f, centers[i]), size, danger, false);
                var right = Block(parent, $"프레스 판 {i + 1} 동쪽", new Vector3(-16.5f + 4.65f, 1.3f, centers[i]), size, danger, false);
                var pair = pairs.GetArrayElementAtIndex(i);
                pair.FindPropertyRelative("west").objectReferenceValue = left.transform;
                pair.FindPropertyRelative("east").objectReferenceValue = right.transform;
                pair.FindPropertyRelative("delay").floatValue = i * 2.2f;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigureCourse(Transform parent, List<BoxCollider> ropes)
        {
            var course = parent.gameObject.AddComponent<TightropeCourse>();
            JsonUtility.FromJsonOverwrite(GameSettings.Tightrope.Course.ToJson(),
                typeof(TightropeCourse).GetField("sceneShape", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(course));
            var data = new SerializedObject(course);
            data.FindProperty("useSceneGeometry").boolValue = true;
            data.FindProperty("independentSceneRopes").boolValue = true;
            var shape = data.FindProperty("sceneShape");
            shape.FindPropertyRelative("laneCount").intValue = ropes.Count;
            foreach (string extra in new[] { "swingGapEnabled", "relayGapEnabled", "trapezeEnabled" })
                shape.FindPropertyRelative(extra).boolValue = false;
            var ends = shape.FindPropertyRelative("laneEndDistances");
            var list = data.FindProperty("sceneRopes");
            ends.arraySize = list.arraySize = ropes.Count;
            float longest = 0f;
            for (int i = 0; i < ropes.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = ropes[i];
                ends.GetArrayElementAtIndex(i).floatValue = ropes[i].size.z;
                longest = Mathf.Max(longest, ropes[i].size.z);
            }
            shape.FindPropertyRelative("finishDistance").floatValue = longest;
            data.ApplyModifiedPropertiesWithoutUndo();
            var go = parent.gameObject;
            go.AddComponent<CourseControlSwitcher>();
            go.AddComponent<TightropeRun>();
            go.AddComponent<TightropeHangSystem>();
            go.AddComponent<TightropeRopeSway>();
            go.AddComponent<RopeLaneJumpRules>();
            if (!go.GetComponent<TightropeCatchSystem>()) go.AddComponent<TightropeCatchSystem>();
            if (!go.GetComponent<TightropeBalancePoseView>()) go.AddComponent<TightropeBalancePoseView>();
            EscapeBackgroundBuilder.InstallOriginalBalanceDisplay(parent);
            course.Rebuild();
        }

        static BoxCollider Rope(Transform parent, string name, Vector3 from, Vector3 to)
        {
            float length = Vector3.Distance(from, to);
            var rope = new GameObject(name);
            rope.transform.SetParent(parent, false);
            rope.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            var settings = GameSettings.Tightrope.Course;
            var support = rope.AddComponent<BoxCollider>();
            support.center = new Vector3(0, -settings.RopeThickness * .5f, length * .5f);
            support.size = new Vector3(settings.RopeWalkWidth, settings.RopeThickness, length);
            var visual = Group(rope.transform, "Visual");
            var unit = AssetDatabase.LoadAssetAtPath<GameObject>(RopeKit + "WalkingRope.prefab");
            for (float at = 0; at < length - .001f; at += 3f)
            {
                float size = Mathf.Min(3f, length - at);
                var tile = (GameObject)PrefabUtility.InstantiatePrefab(unit, visual);
                tile.transform.SetLocalPositionAndRotation(new Vector3(0, -.1f, at + size * .5f), Quaternion.identity);
                tile.transform.localScale = new Vector3(.19924f, .19924f, size);
            }
            return support;
        }

        static HumanCannonPole Pole(Transform parent, string name, Vector3 grip, Vector3 forward)
        {
            var pole = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CannonKit + "ReleasePolePrepared.prefab"), parent);
            pole.name = name;
            pole.transform.SetPositionAndRotation(grip, Quaternion.LookRotation(forward));
            foreach (var renderer in pole.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = false;
            var source = GameSettings.Poles.Visual(false);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(source, pole.transform);
            visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            var component = pole.GetComponent<HumanCannonPole>();
            var data = new SerializedObject(component);
            data.FindProperty("sceneVisual").objectReferenceValue = visual.transform;
            data.FindProperty("sceneVisualSource").objectReferenceValue = source;
            data.ApplyModifiedPropertiesWithoutUndo();
            return component;
        }

        static Transform Console(Transform parent, string name, Vector3 floor, Vector3 forward)
        {
            var seat = Group(parent, name);
            seat.SetPositionAndRotation(floor, Quaternion.LookRotation(forward));
            Block(seat, "조작반", floor + forward * .75f + Vector3.up * .5f, new Vector3(1f, 1f, .4f), guide);
            return seat;
        }

        static void BuildTestPoints(Transform parent)
        {
            Point("07 크레인 출발대", new Vector3(14f, Deck, 40.4f), Vector3.forward);
            Point("07 크레인 건너편", new Vector3(10.8f, High, 61f), Vector3.back);
            Point("08 용광로 외줄 앞", new Vector3(13.6f, High, 73.9f), new Vector3(-16.8f, 0, -9.75f));
            Point("08 인간 대포 앞", new Vector3(-5.6f, High, 63f), Vector3.back);
            Point("07 크레인 조종석", new Vector3(16.7f, Deck, 43.2f), Vector3.forward);
            Point("08 트램펄린 옆", new Vector3(-11f, 0, 55.5f), Vector3.right);
            Point("09 프레스 앞", new Vector3(-18f, 0, 53.6f), Vector3.back);

            void Point(string name, Vector3 at, Vector3 forward)
                => Group(parent, name).SetPositionAndRotation(at, Quaternion.LookRotation(forward));
        }

        static void MoveSpawns()
        {
            var spawns = Object.FindAnyObjectByType<PlayerSpawnPoints>();
            var points = new SerializedObject(spawns).FindProperty("points");
            for (int i = 0; i < points.arraySize; i++)
                ((Transform)points.GetArrayElementAtIndex(i).objectReferenceValue).SetPositionAndRotation(
                    new Vector3(13.4f + i % 2 * 1.6f, Deck + .1f, 39f + i / 2 * 1.4f), Quaternion.identity);
        }

        static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        static GameObject Block(Transform parent, string name, Vector3 at, Vector3 size, Material material, bool solid = true)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.localScale = size;
            block.transform.position = at;
            block.transform.SetParent(parent, true);
            block.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(block.GetComponent<Collider>());
            return block;
        }

        static void Assign(Component target, string field, params Object[] values)
        {
            var data = new SerializedObject(target);
            var list = data.FindProperty(field);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static Material MaterialAsset(string name, Color color, float glow)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) AssetDatabase.CreateAsset(material = new Material(Shader.Find("Universal Render Pipeline/Lit")), path);
            material.SetColor("_BaseColor", color);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", color * glow);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static Transform Root(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects()) if (root.name == name) return root.transform;
            throw new System.InvalidOperationException($"씬에 '{name}'이 없습니다.");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
