using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace CurtainCall.WaitingRoom.Tests
{
    public sealed class WaitingRoomTextTests
    {
        const string FilePath = "Assets/Resources/Settings/WaitingRoom/WaitingRoomTexts.txt";

        // 코드의 Get/Format("키", "기본 문구") 호출. 기본 문구는 하나의 일반 문자열이어야 한다.
        static readonly Regex Call = new(@"WaitingRoomText\.(?:Get|Format)\(\s*""([^""]+)""\s*,\s*""((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);

        [TearDown] public void Restore() => WaitingRoomText.Clear();

        [Test] public void FileOverridesAndMissingKeyUsesFallback()
        {
            WaitingRoomText.Install("# 설명\na.b | 바꾼 {item:을} 줍기\\n둘째 줄\n빈키 |\n형식 틀림");
            Assert.AreEqual("바꾼 머리핀을 줍기\n둘째 줄", WaitingRoomText.Format("a.b", "기본", ("item", "머리핀")));
            Assert.AreEqual("기본 3", WaitingRoomText.Format("없음", "기본 {n}", ("n", 3)));
            Assert.AreEqual("기본", WaitingRoomText.Get("빈키", "기본"), "빈 문구는 무시");
            Assert.AreEqual("{모름} 그대로", WaitingRoomText.Format("x", "{모름} 그대로", ("n", 1)));
        }

        [Test] public void ParticlesFollowFinalConsonant()
        {
            Assert.AreEqual("을", WaitingRoomText.Particle("머리핀", "를"));
            Assert.AreEqual("를", WaitingRoomText.Particle("UV 등 상자", "을"));
            Assert.AreEqual("가", WaitingRoomText.Particle("배관함 문 하나 더 열 거야", "이"));
            Assert.AreEqual("이", WaitingRoomText.Particle("벽", "가"));
            Assert.AreEqual("로", WaitingRoomText.Particle("연습실", "으로"));
            Assert.AreEqual("으로", WaitingRoomText.Particle("소품방", "로"));
            Assert.AreEqual("로", WaitingRoomText.Particle("로비", "으로"));
            Assert.AreEqual("이", WaitingRoomText.Particle("3", "가"), "삼");
            Assert.AreEqual("가", WaitingRoomText.Particle("2", "이"), "이");
        }

        [Test] public void ShippedFileCoversEveryCodeKeyWithSameNames()
        {
            var file = WaitingRoomText.Parse(File.ReadAllText(FilePath));
            var problems = new System.Collections.Generic.List<string>();
            var seen = new System.Collections.Generic.Dictionary<string, string>();
            foreach (var path in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                if (path.Contains("/Tests/") || path.Contains("\\Tests\\")) continue;
                foreach (Match m in Call.Matches(File.ReadAllText(path)))
                {
                    string key = m.Groups[1].Value, fallback = Regex.Unescape(m.Groups[2].Value);
                    if (seen.TryGetValue(key, out var other) && other != fallback) problems.Add($"{key}: 기본 문구가 두 가지 ({Path.GetFileName(path)})");
                    seen[key] = fallback;
                    if (!file.TryGetValue(key, out var text)) { problems.Add($"{key}: 문구 파일에 없음 ({Path.GetFileName(path)})"); continue; }
                    var extra = WaitingRoomText.Names(text).Except(WaitingRoomText.Names(fallback)).ToList();
                    if (extra.Count > 0) problems.Add($"{key}: 코드가 채우지 않는 이름 {{{string.Join("}, {", extra)}}}");
                }
            }
            Assert.Greater(seen.Count, 0, "코드에서 키를 찾지 못함");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        const string ScenePath = "Assets/Scenes/InGame/WaitingRoom/WaitingRoom.unity";

        static IEnumerable<string> RoomSources()
        {
            // 재질 및 모델 의존성을 임포트하지 않고 씬에 배치된 프리팹만 따라간다.
            var pending = new Queue<string>();
            var seen = new HashSet<string>();
            pending.Enqueue(ScenePath);
            while (pending.Count > 0)
            {
                string source = File.ReadAllText(pending.Dequeue());
                yield return source;
                foreach (Match m in Regex.Matches(source, @"m_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})"))
                {
                    string guid = m.Groups[1].Value;
                    if (!seen.Add(guid)) continue;
                    string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    if (path.StartsWith("Assets/Resources/Prefabs/") && path.EndsWith(".prefab"))
                        pending.Enqueue(path);
                }
            }
        }

        // 문구를 전달하는 래퍼와 id로 조립하는 키도 해당 소스의 실제 인자로부터 수집한다.
        static HashSet<string> CodeKeys()
        {
            var used = new HashSet<string>();
            void Pair(string prefix) { used.Add(prefix + ".title"); used.Add(prefix + ".body"); }
            foreach (var path in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
            {
                var parts = path.Replace('\\', '/');
                if (parts.Contains("/Tests/") || parts.Contains("/Editor/")) continue;
                var source = File.ReadAllText(path);
                string name = Path.GetFileName(path);
                foreach (Match m in Regex.Matches(source, @"""([\w.:-]+)"""))
                {
                    string id = m.Groups[1].Value;
                    if (id.Contains(".")) used.Add(id);
                    if (name == "ItemCarryBook.cs" || name == "ItemPickupGuide.cs")
                    {
                        used.Add("guide.item." + id);
                        used.Add("guide.item." + id + ".controls");
                    }
                    if (name.StartsWith("WaitingRoomRehearsal."))
                    {
                        used.Add("rehearsal.quest." + id);
                        used.Add("rehearsal.quest." + id + ".title");
                    }
                    if (name == "WaitingRoomFirstDayFlow.cs") Pair("first-day.quest." + id);
                    if (name == "EventGuides.cs") Pair("guide." + id);
                }
                if (name.StartsWith("WaitingRoomCannonRehearsal"))
                {
                    foreach (Match m in Regex.Matches(source, @"\bT\(""([\w-]+)"""))
                        used.Add("cannon-rehearsal." + m.Groups[1].Value);
                    foreach (Match m in Regex.Matches(source, @"\bQueueGuide\(""([\w-]+)"""))
                        Pair("cannon-rehearsal.guide." + m.Groups[1].Value);
                }
                if (name == "RehearsalStage.cs")
                    foreach (Match m in Regex.Matches(source, @"\bId\s*=\s*""([\d-]+)"""))
                        foreach (string part in new[] { "title", "intro", "guide-title", "goal" })
                            used.Add($"rehearsal.stage.{m.Groups[1].Value}.{part}");
            }
            foreach (var source in RoomSources())
                foreach (Match m in Regex.Matches(source, @"\n  (guideId|textKey): ([\w.-]+)"))
                    Pair((m.Groups[1].Value == "guideId" ? "guide." : "") + m.Groups[2].Value);
            return used;
        }

        [Test] public void ShippedFileHasNoUnusedKeys()
        {
            var file = WaitingRoomText.Parse(File.ReadAllText(FilePath));
            var used = CodeKeys();
            var unused = file.Keys.Where(k => !used.Contains(k) && !k.StartsWith("item.") && !k.StartsWith("target.")
                && !Regex.IsMatch(k, @"^pursuit\.stage\.\d+$")).ToList();
            Assert.IsEmpty(unused, "쓰지 않는 키(오타?): " + string.Join(", ", unused));
        }

        [Test] public void TargetKeysMatchSceneTargets()
        {
            var file = WaitingRoomText.Parse(File.ReadAllText(FilePath));
            // 씬 오버라이드와 공간 내부의 중첩 프리팹에 각각 id가 있을 수 있다.
            var ids = RoomSources().SelectMany(text => Regex.Matches(text, @"\n  targetId: (.+)").Cast<Match>()
                    .Concat(Regex.Matches(text, @"propertyPath: targetId\r?\n\s+value: (.+)").Cast<Match>()))
                .Select(m => m.Groups[1].Value.Trim()).ToHashSet();
            var keys = file.Keys.Where(k => k.StartsWith("target.")).ToList();
            Assert.Greater(keys.Count, 0, "탐색 대상 이름 구역이 비었음");
            var wrong = keys.Where(k =>
            {
                int dot = k.LastIndexOf('.');
                string id = k.Substring("target.".Length, dot - "target.".Length), part = k.Substring(dot + 1);
                // 숙소 입구 잠금 안내는 탐색 대상 대신 DormEntryEvent가 직접 읽는다.
                if (k == "target.dorm:entry-door.locked")
                    return !Call.Matches(File.ReadAllText("Assets/Scripts/WaitingRoom/PassageGimmicks/DormEntryEvent.cs"))
                        .Cast<Match>().Any(m => m.Groups[1].Value == k);
                return !ids.Contains(id) || part is not ("name" or "desc" or "text" or "hint" or "secret"
                    or "striking" or "insert" or "remove" or "in" or "out" or "view" or "view-text" or "view-help");
            }).ToList();
            Assert.IsEmpty(wrong, "씬에 없는 대상 id 또는 잘못된 끝말: " + string.Join(", ", wrong));
        }
    }
}
