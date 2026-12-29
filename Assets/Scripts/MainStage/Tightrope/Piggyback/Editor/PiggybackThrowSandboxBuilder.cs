using System;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Tightrope.Sandbox;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CurtainCall.Tightrope.EditorTools
{
    /// <summary>
    /// 목마 던지기 테스트 씬 3종(대기실·외줄·인간대포, Task-20261220-244)을 실제 준비 프리팹으로 배치한다.
    /// 다시 실행하면 같은 경로의 테스트 씬을 새로 만든다(테스트 전용 씬만 덮어쓴다).
    /// </summary>
    public static class PiggybackThrowSandboxBuilder
    {
        public const string Folder = "Assets/Scenes/Tests/MainStage/PiggybackThrow";
        public const string WaitingRoomPath = Folder + "/PiggybackThrowWaitingRoom.unity";
        public const string TightropePath = Folder + "/PiggybackThrowTightrope.unity";
        public const string HumanCannonPath = Folder + "/PiggybackThrowHumanCannon.unity";

        const string Kit = "Assets/Resources/Prefabs/Objects/ETCs/";
        const string Floor = Kit + "PerformanceArtKit/Prepared/FloorModulePrepared.prefab";
        const string Plate = Kit + "PerformanceArtKit/Prepared/PressurePlatePrepared.prefab";
        const string Rope = Kit + "PerformanceArtKit/Prepared/RopeSegmentPrepared.prefab";
        const string Trampoline = Kit + "HumanCannonArtKit/Prepared/RoundTrampolinePrepared.prefab";
        const string Cushion = Kit + "HumanCannonArtKit/Prepared/LandingCushionPrepared.prefab";
        const string Cannon = Kit + "HumanCannonArtKit/Prepared/CannonStationPrepared.prefab";
        const string Course = Kit + "TightropeArtKit/Prepared/TightropeCoursePrepared.prefab";
        const string CameraRig = "Assets/Resources/Prefabs/Controllers/Camera/PlayerFollowCamera.prefab";

        [MenuItem("Curtain Call/제작·유지보수/목마 던지기/테스트 씬 3종 구성")]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Play를 종료한 뒤 구성하세요.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Scenes/Tests/MainStage")) AssetDatabase.CreateFolder("Assets/Scenes/Tests", "MainStage");
                AssetDatabase.CreateFolder("Assets/Scenes/Tests/MainStage", "PiggybackThrow");
            }
            BuildWaitingRoom();
            BuildTightrope();
            BuildHumanCannon();
            EditorSceneManager.OpenScene(WaitingRoomPath);
            Debug.Log("[PiggybackThrowSandbox] 테스트 씬 3종 저장 완료. Play → 방 만들기(LAN Host) → 자동 게임 시작.");
        }

        // ── 대기실: 5 낭떠러지 너머 스위치로 외줄 연결 · 6 잠긴 문 너머로 던져 문 열기 ──

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes/Tests/MainStage")) AssetDatabase.CreateFolder("Assets/Scenes/Tests", "MainStage");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Scenes/Tests/MainStage", "PiggybackThrow");
        }

        public static void BuildWaitingRoom()
        {
            EnsureFolder();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Common("대기실 · 목마 던지기", new[]
            {
                "[왼쪽] 낭떠러지(6m) 너머 발판으로 친구를 던져 보낸다 → 친구가 빨간 발판 스위치를 밟으면 외줄 다리가 연결된다 → 나머지가 건넌다.",
                "[오른쪽] 2인 목마 → 아래 사람이 점프 → 공중에서 F로 4.2m 벽 너머로 던진다 → 친구가 안쪽 발판 스위치를 밟으면 잠긴 문이 열린다.",
                "아래 바닥(-1.2m)으로 떨어지면 계단 블록으로 올라온다. 이 씬은 대기실 이름이 아니라서 공통 낙하 규칙(5m 이상 부상)이 그대로 적용된다.",
            }, scene);
            Spawns(new Vector3(-2f, .05f, 2f), Vector3.right * 1.5f);

            var world = new GameObject("World").transform;
            Block(world, "SafetyGround", new Vector3(0f, -1.2f, 10f), new Vector3(60f, .25f, 50f));
            Block(world, "Corridor", new Vector3(-.5f, 0f, 2f), new Vector3(15f, .25f, 4f));

            // 왼쪽: 출발대 z 0..8, 낭떠러지 z 8..14, 건너편 z 14..22
            var left = new GameObject("Scenario5_CliffRope").transform;
            left.SetParent(world, false);
            Block(left, "StartPlatform", new Vector3(-12f, 0f, 4f), new Vector3(8f, .25f, 8f));
            Block(left, "FarPlatform", new Vector3(-12f, 0f, 18f), new Vector3(8f, .25f, 8f));
            Block(left, "PitStep", new Vector3(-12f, -.6f, 8.5f), new Vector3(8f, .6f, 1f), solid: true);
            Block(left, "FarPitStep", new Vector3(-12f, -.6f, 13.5f), new Vector3(8f, .6f, 1f), solid: true);
            var bridge = new GameObject("RopeBridge (스위치로 연결)");
            bridge.transform.SetParent(left, false);
            // 줄 모양은 장식만 쓰고 충돌은 끈다. 밟는 면은 아래 외줄 지지면 하나뿐이어야 줄 위 조작(균형)으로 바뀐다.
            for (int i = 0; i < 2; i++)
                foreach (var visualCollider in Place(Rope, bridge.transform, new Vector3(-12f, 0f, 8f + i * 3f), Quaternion.identity, Vector3.one, "RopeSegment" + i)
                    .GetComponentsInChildren<Collider>(true))
                    visualCollider.enabled = false;
            RopeBridgeCourse(left, bridge.transform, new Vector3(-12f, 0f, 8f), 6f);
            bridge.SetActive(false);
            var plateA = Place(Plate, left, new Vector3(-12f, 0f, 20f), Quaternion.identity, Vector3.one, "SwitchPlate_RopeBridge");
            AddSwitch(plateA, "외줄 다리 스위치", new[] { bridge }, new GameObject[0]);

            // 오른쪽: 바닥 z -2..18, z=8에 문 달린 4.2m 벽, 뒤쪽 절반은 벽으로 둘러쌈
            var right = new GameObject("Scenario6_LockedDoor").transform;
            right.SetParent(world, false);
            Block(right, "Floor", new Vector3(12f, 0f, 8f), new Vector3(10f, .25f, 20f));
            Block(right, "FrontStep", new Vector3(12f, -.6f, -2.5f), new Vector3(10f, .6f, 1f), solid: true);
            const float wallHeight = 4.2f, doorWidth = 1.6f, doorHeight = 2.4f;
            Wall(right, "Wall_Left", new Vector3(9.1f, 0f, 8f), 4.2f, wallHeight, false);
            Wall(right, "Wall_Right", new Vector3(14.9f, 0f, 8f), 4.2f, wallHeight, false);
            Wall(right, "Wall_AboveDoor", new Vector3(12f, doorHeight, 8f), doorWidth, wallHeight - doorHeight, false);
            Wall(right, "Wall_SideL", new Vector3(7.25f, 0f, 13f), 10f, wallHeight, true);
            Wall(right, "Wall_SideR", new Vector3(16.75f, 0f, 13f), 10f, wallHeight, true);
            Wall(right, "Wall_Back", new Vector3(12f, 0f, 17.75f), 10f, wallHeight, false);
            var door = Wall(right, "LockedDoor (안쪽 스위치로 열림)", new Vector3(12f, 0f, 8f), doorWidth, doorHeight, false);
            var plateB = Place(Plate, right, new Vector3(12f, 0f, 13f), Quaternion.identity, Vector3.one, "SwitchPlate_Door");
            AddSwitch(plateB, "문 스위치", new GameObject[0], new[] { door });
            Save(scene, WaitingRoomPath);
        }

        // ── 외줄: 1 먼 옆 외줄로 던지기 · 3 끊어진 줄 건너 트리거 봉 · 4 불고리 ──

        public static void BuildTightrope()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Common("외줄 · 목마 던지기", new[]
            {
                "[8m 이후] 가운데 줄이 끝나 양쪽 줄이 6m 떨어진다. 목마 → 아래 사람이 A/D를 누른 채 F → 그쪽 먼 줄로 착지(가장 가까운 닿는 줄로 맞춤).",
                "[한쪽 바깥 줄 18~24m] 줄이 끊겨 있다. 목마 → F로 앞으로 던져 끊긴 구간을 넘긴다 → 건너간 친구가 26m 트리거 봉을 F로 잡으면 줄이 연결된다.",
                "[34m] 줄 위 4m 높이에 불고리 2개. 목마 → 아래 사람이 점프 → 공중에서 F로 던져 통과하면 점수.",
                "줄에서 떨어지면 아래 바닥(3m 아래)으로 떨어지고 2초 뒤 출발대로 돌아온다.",
            }, scene);
            var world = new GameObject("World").transform;
            Block(world, "GroundBelowRopes", new Vector3(0f, -3f, 20f), new Vector3(30f, .25f, 70f));
            var course = Place(Course, world, Vector3.zero, Quaternion.identity, Vector3.one, "TightropeCourse (테스트 모양)");
            course.SetActive(false);
            var builder = new GameObject("SandboxCourse").AddComponent<PiggybackThrowSandboxCourse>();
            var data = new SerializedObject(builder);
            data.FindProperty("courseRoot").objectReferenceValue = course;
            data.FindProperty("shapeOverride").stringValue =
                "{\"laneCount\":3,\"laneEndDistances\":[44,8,44],\"finishDistance\":44,\"startPlatformLength\":4,\"finishPlatformLength\":4," +
                "\"swingGapEnabled\":false,\"relayGapEnabled\":false,\"trapezeEnabled\":false}";
            var poles = data.FindProperty("relayPoleLaneDistanceTarget");
            poles.arraySize = 1;
            poles.GetArrayElementAtIndex(0).vector3Value = new Vector3(2f, 26f, 2f);
            var gaps = data.FindProperty("relayGapFromTo");
            gaps.arraySize = 1;
            gaps.GetArrayElementAtIndex(0).vector2Value = new Vector2(18f, 24f);
            data.ApplyModifiedPropertiesWithoutUndo();
            Hoops(world, "FireHoops", new[] { new Vector3(-3f, 4.2f, 34f), new Vector3(3f, 4.2f, 34f) }, Quaternion.identity);
            Save(scene, TightropePath);
        }

        // ── 인간대포: 2 트램펄린 위 친구에게 떨어져 목마 탑승 · 4 트램펄린 반동 중 던져 불고리 ──

        public static void BuildHumanCannon()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Common("인간대포 · 목마 던지기", new[]
            {
                "[트램펄린] 한 명이 트램펄린 위에서 튀는 동안, 다른 친구가 3m 단상에서 뛰어내려 튀는 친구 머리 위에 떨어지면 바로 목마로 탑승해 함께 튄다.",
                "[불고리] 2인 목마로 트램펄린에 올라 튀는 중(또는 점프 중) 아래 사람이 F로 위 사람을 던져 6m·8m 높이 불고리를 통과하면 점수.",
                "주황 착지 쿠션은 높은 곳에서 떨어져도 낙하 피해가 없다(공통 안전 착지대).",
            }, scene);
            Spawns(new Vector3(-2f, .05f, 0f), Vector3.right * 1.5f);
            var world = new GameObject("World").transform;
            Block(world, "Ground", new Vector3(0f, 0f, 10f), new Vector3(30f, .25f, 40f));
            var systemObject = new GameObject("HumanCannonSystem");
            var system = systemObject.AddComponent<HumanCannonSystem>();
            var station = Place(Cannon, world, new Vector3(10f, 0f, 26f), Quaternion.Euler(0f, 180f, 0f), Vector3.one, "CannonStation");
            var systemData = new SerializedObject(system);
            var list = systemData.FindProperty("stations");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = station.GetComponent<HumanCannonStation>();
            systemData.ApplyModifiedPropertiesWithoutUndo();
            Place(Trampoline, world, new Vector3(0f, 0f, 10f), Quaternion.identity, Vector3.one, "RoundTrampoline");
            Place(Cushion, world, new Vector3(8f, 0f, 4f), Quaternion.identity, Vector3.one, "LandingCushion");
            // 3m 단상과 0.6m 계단
            Block(world, "DropTower", new Vector3(-4.5f, 3f, 10f), new Vector3(2.5f, 3f, 3f), solid: true);
            for (int i = 0; i < 4; i++)
                Block(world, "TowerStep" + (i + 1), new Vector3(-4.5f, .6f * (i + 1), 6.5f - i * 1f), new Vector3(2.5f, .6f * (i + 1), 1f), solid: true);
            Hoops(world, "FireHoops", new[] { new Vector3(0f, 6f, 12f), new Vector3(0f, 8f, 14f) }, Quaternion.identity);
            Save(scene, HumanCannonPath);
        }

        /// <summary>
        /// 대기실·탈출로의 "이미 배치한 줄" 외줄과 같은 방식(useSceneGeometry)으로 줄 하나를 코스로 만든다.
        /// 줄 위에 서면 외줄 조작·균형, 발판에 서면 일반 이동으로 공용 전환기(CourseControlSwitcher)가 바꾼다.
        /// 지지면은 <paramref name="bridge"/> 아래에 두어 다리가 숨겨진 동안은 줄로 쓰지 않는다.
        /// </summary>
        static void RopeBridgeCourse(Transform parent, Transform bridge, Vector3 start, float length)
        {
            var settings = CurtainCall.Settings.GameSettings.Tightrope.Course;
            var supportObject = new GameObject("RopeSupport_0 (외줄 지지면)");
            supportObject.transform.SetParent(bridge, false);
            supportObject.transform.SetPositionAndRotation(start, Quaternion.identity);
            var support = supportObject.AddComponent<BoxCollider>();
            support.center = new Vector3(0f, -settings.RopeThickness * .5f, length * .5f);
            support.size = new Vector3(settings.RopeWalkWidth, settings.RopeThickness, length);

            var root = new GameObject("RopeBridgeCourse (줄 위 조작 전환)");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(start, Quaternion.identity);
            var course = root.AddComponent<TightropeCourse>();
            var data = new SerializedObject(course);
            data.FindProperty("useSceneGeometry").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
            var shapeField = typeof(TightropeCourse).GetField("sceneShape", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            JsonUtility.FromJsonOverwrite(settings.ToJson(), shapeField.GetValue(course));
            data.Update();
            var shape = data.FindProperty("sceneShape");
            shape.FindPropertyRelative("laneCount").intValue = 1;
            shape.FindPropertyRelative("finishDistance").floatValue = length;
            shape.FindPropertyRelative("laneEndDistances").arraySize = 0;
            shape.FindPropertyRelative("swingGapEnabled").boolValue = false;
            shape.FindPropertyRelative("relayGapEnabled").boolValue = false;
            shape.FindPropertyRelative("trapezeEnabled").boolValue = false;
            var ropes = data.FindProperty("sceneRopes");
            ropes.arraySize = 1;
            ropes.GetArrayElementAtIndex(0).objectReferenceValue = support;
            // 독립 줄: 지지면이 꺼져 있으면(다리 숨김) 줄로 쓰지 않는다(착지 보정·줄 판정 모두).
            data.FindProperty("independentSceneRopes").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<CourseControlSwitcher>();
            root.AddComponent<TightropeRun>();
            root.AddComponent<TightropeHangSystem>();
            root.AddComponent<TightropeRopeSway>();
            root.AddComponent<TightropeCatchSystem>();
            root.AddComponent<TightropeBalancePoseView>();
            course.Rebuild();
            // 탈출로 기존 줄과 같은 균형 게이지 표시(줄 위에서만 보임).
            CurtainCall.EscapeRoute.EditorTools.EscapeBackgroundBuilder.InstallOriginalBalanceDisplay(root.transform);
        }

        // ── 공통 ──

        static void Common(string title, string[] scenarios, Scene scene)
        {
            var root = new GameObject("PiggybackThrowSandbox");
            root.AddComponent<NetworkSessionTestUI>();
            var sandbox = root.AddComponent<PiggybackThrowSandbox>();
            var data = new SerializedObject(sandbox);
            data.FindProperty("title").stringValue = title;
            var list = data.FindProperty("scenarios");
            list.arraySize = scenarios.Length;
            for (int i = 0; i < scenarios.Length; i++) list.GetArrayElementAtIndex(i).stringValue = scenarios[i];
            data.ApplyModifiedPropertiesWithoutUndo();

            var piggyback = new GameObject("CommonPiggyback");
            piggyback.AddComponent<PiggybackSystem>();
            piggyback.AddComponent<PiggybackFollow>();

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<CinemachineBrain>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 10f, -14f), Quaternion.Euler(30f, 0f, 0f));
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRig);
            if (rig != null) PrefabUtility.InstantiatePrefab(rig, scene);
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.gameObject.AddComponent<UniversalAdditionalLightData>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        static void Spawns(Vector3 origin, Vector3 step)
        {
            var spawnObject = new GameObject("SpawnPoints");
            var spawns = spawnObject.AddComponent<PlayerSpawnPoints>();
            var data = new SerializedObject(spawns);
            var points = data.FindProperty("points");
            points.arraySize = 4;
            for (int i = 0; i < 4; i++)
            {
                var point = new GameObject("Player" + (i + 1)).transform;
                point.SetParent(spawnObject.transform, false);
                point.position = origin + step * i;
                points.GetArrayElementAtIndex(i).objectReferenceValue = point;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>바닥 모듈 프리팹(4×0.25×4, 윗면 y=0)을 늘려 윗면이 <paramref name="top"/>에 오는 판을 만든다. solid면 두께가 size.y다.</summary>
        static GameObject Block(Transform parent, string name, Vector3 top, Vector3 size, bool solid = false)
        {
            float thickness = solid ? size.y : .25f;
            return Place(Floor, parent, top, Quaternion.identity, new Vector3(size.x / 4f, thickness / .25f, size.z / 4f), name);
        }

        /// <summary>바닥 모듈을 세워 벽을 만든다. 아래 가운데가 <paramref name="bottom"/>, 두께 0.5m. alongZ면 z축으로 길다.</summary>
        static GameObject Wall(Transform parent, string name, Vector3 bottom, float width, float height, bool alongZ)
        {
            // 모듈을 X축으로 -90도 세우면 길이(z)가 높이가 되고, 두께(아래쪽 y)가 -Z(옆으로 돌리면 -X) 한쪽으로 쏠린다. 가운데로 맞춘다.
            var rotation = Quaternion.Euler(-90f, alongZ ? 90f : 0f, 0f);
            Vector3 center = bottom + Vector3.up * height * .5f + (alongZ ? Vector3.left * .25f : Vector3.back * .25f);
            return Place(Floor, parent, center, rotation, new Vector3(width / 4f, .5f / .25f, height / 4f), name);
        }

        static void AddSwitch(GameObject plate, string label, GameObject[] show, GameObject[] hide)
        {
            var sw = plate.AddComponent<PiggybackThrowSandboxSwitch>();
            var data = new SerializedObject(sw);
            data.FindProperty("label").stringValue = label;
            var s = data.FindProperty("show");
            s.arraySize = show.Length;
            for (int i = 0; i < show.Length; i++) s.GetArrayElementAtIndex(i).objectReferenceValue = show[i];
            var h = data.FindProperty("hide");
            h.arraySize = hide.Length;
            for (int i = 0; i < hide.Length; i++) h.GetArrayElementAtIndex(i).objectReferenceValue = hide[i];
            data.FindProperty("lamp").objectReferenceValue = plate.GetComponentInChildren<Renderer>();
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Hoops(Transform parent, string name, Vector3[] positions, Quaternion rotation)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var hoops = root.AddComponent<PiggybackThrowSandboxHoops>();
            var data = new SerializedObject(hoops);
            var list = data.FindProperty("hoops");
            list.arraySize = positions.Length;
            for (int i = 0; i < positions.Length; i++)
            {
                var hoop = new GameObject("Hoop" + (i + 1)).transform;
                hoop.SetParent(root.transform, false);
                hoop.SetPositionAndRotation(positions[i], rotation);
                list.GetArrayElementAtIndex(i).objectReferenceValue = hoop;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static GameObject Place(string path, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("프리팹이 없습니다: " + path);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.transform.localScale = scale;
            return instance;
        }

        static void Save(Scene scene, string path)
        {
            if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("테스트 씬 저장 실패: " + path);
        }
    }
}
