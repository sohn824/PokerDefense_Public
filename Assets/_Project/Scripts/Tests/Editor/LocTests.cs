using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * LocTests
     *
     * 문자열 표(Strings.csv)가 코드·데이터와 맞는지 검사하는 클래스
     * 코드가 부르는 키가 표에 모두 있는지, 유닛 이름이 에셋 값과 같은지 봄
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
    }
}
