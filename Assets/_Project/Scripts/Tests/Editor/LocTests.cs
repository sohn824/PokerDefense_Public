using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * LocTests
     *
     * 문자열 표(Strings.csv)가 코드·데이터와 맞는지 검사하는 클래스
     * 코드가 부르는 키가 표에 모두 있는지, 유닛 이름이 에셋 값과 같은지 봄
     * 영어·일본어 칸이 모두 채워졌고 빈칸 번호가 한국어와 같은지 봄
     */
    public class LocTests
    {
        const string ScriptsRoot = "Assets/_Project/Scripts";

        [Test]
        public void ParseCsv_ReadsQuotedCommaQuoteAndNewline()
        {
            var rows = Loc.ParseCsv("﻿key,ko\r\na,\"x, \"\"y\"\"\r\nz\"\r\nb,w");

            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("key", rows[0][0]);
            Assert.AreEqual("x, \"y\"\nz", rows[1][1]);
            Assert.AreEqual("w", rows[2][1]);
        }

        [Test]
        public void EveryKeyUsedInCode_IsInTable()
        {
            var call = new Regex(@"Loc\.[TF]\(""([^""]+)""");
            foreach (string path in Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            {
                if (path.Replace('\\', '/').Contains("/Tests/"))
                {
                    continue;
                }
                foreach (Match match in call.Matches(File.ReadAllText(path)))
                {
                    string key = match.Groups[1].Value;
                    Assert.IsTrue(Loc.Entries.ContainsKey(key), $"{path}: 표에 없는 키 {key}");
                }
            }
        }

        [Test]
        public void EveryEntry_HasKorean()
        {
            foreach (var entry in Loc.Entries)
            {
                Assert.IsFalse(string.IsNullOrEmpty(entry.Value[(int)Loc.Language.Ko]), entry.Key);
            }
        }

        [Test]
        public void UnitNames_MatchAssets()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:UnitDefinition", new[] { "Assets/_Project/Data" }))
            {
                var unit = AssetDatabase.LoadAssetAtPath<UnitDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                string serialized = new SerializedObject(unit).FindProperty("displayName").stringValue;
                string key = $"unit.{unit.Id}.name";

                Assert.IsTrue(Loc.Entries.ContainsKey(key), key);
                Assert.AreEqual(serialized, Loc.Entries[key][(int)Loc.Language.Ko], key);
            }
        }

        // 언어 이름(lang.)은 비워 두고 한국어 칸의 이름을 그대로 씀
        [TestCase(Loc.Language.En)]
        [TestCase(Loc.Language.Ja)]
        public void EveryEntry_IsTranslatedWithSamePlaceholders(Loc.Language language)
        {
            var slot = new Regex(@"\{(\d+)");
            foreach (var entry in Loc.Entries)
            {
                if (entry.Key.StartsWith("lang."))
                {
                    continue;
                }
                string translated = entry.Value[(int)language];
                Assert.IsFalse(string.IsNullOrEmpty(translated), entry.Key);

                IEnumerable<string> Slots(string text) => slot.Matches(text).Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(s => s);
                CollectionAssert.AreEqual(Slots(entry.Value[(int)Loc.Language.Ko]), Slots(translated), entry.Key);
            }
        }

        // 씬 문구는 한국어 문장으로 키를 찾으므로 같은 문장이 두 키에 있으면 안 됨
        [Test]
        public void SceneEntries_HaveUniqueKorean()
        {
            var scene = Loc.Entries.Where(e => e.Key.StartsWith("scene.")).Select(e => e.Value[(int)Loc.Language.Ko]).ToList();

            Assert.AreEqual(scene.Count, scene.Distinct().Count());
        }

        [Test]
        public void Particles_OnlyInKorean()
        {
            Assert.AreEqual("트리플이", HandAdvice.WithSubject("트리플"));
            try
            {
                Loc.Current = Loc.Language.En;
                Assert.AreEqual("Flush", HandAdvice.WithSubject("Flush"));
            }
            finally
            {
                Loc.Current = Loc.Language.Ko;
            }
        }
    }

    // 플레이 모드에서 바꾼 언어가 에디터에 남아 있어도 테스트는 한국어 문구로 검사함
    [SetUpFixture]
    public class LocTestLanguage
    {
        [OneTimeSetUp]
        public void UseKorean() => Loc.Current = Loc.Language.Ko;
    }
}
