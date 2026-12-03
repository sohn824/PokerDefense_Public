using System;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * SplitPotCombinationTests
     *
     * 스카우트의 두 조합 분기, 스플릿 팟의 성급 없는 복원과 최대 3기 사격을 검사함
     */
    public class SplitPotCombinationTests
    {
        HandUnitTable table;
        UnitDefinition splitPot;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            splitPot = table.FindById("split_pot");
            Assert.NotNull(splitPot);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScoutRecipesChooseDifferentResultsAndConsumeMaterials(bool reverse)
        {
            var scout = UnitInstance.Restore(table.FindById("high_card"), 3);
            var twin = UnitInstance.Restore(table.FindById("two_pair"), 3);
            var gun = UnitInstance.Restore(table.FindById("one_pair"), 3);
            Assert.AreSame(table.FindById("kicker"), table.FindCombination(scout, gun).result);
            Assert.IsNull(table.FindCombination(scout, new UnitInstance(twin.Definition)));
            Assert.IsNull(table.FindCombination(gun, twin));
            var board = new GridBoard();
            var first = reverse ? twin : scout;
            var second = reverse ? scout : twin;
            board.TryPlace(0, first);
            board.TryPlace(1, second);
            for (int i = 2; i < GridBoard.SlotCount; i++) board.TryPlace(i, new UnitInstance(scout.Definition));
            Assert.IsTrue(board.TryCombine(0, 1, first, second, table.FindCombination(first, second)));
            Assert.IsNull(board[0]);
            Assert.AreSame(splitPot, board[1].Definition);
            Assert.AreEqual(UnitInstance.NoStar, board[1].Star);
            Assert.AreEqual(14, board.OccupiedCount);
        }

        [Test]
        public void SavedSplitPotKeepsIdentityWithoutStarsOrPokerCategory()
        {
            var save = new RunSaveData();
            save.boardUnitIds[4] = splitPot.Id;
            save.boardStars[4] = UnitInstance.NoStar;
            var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save));
            var restored = UnitInstance.Restore(table.FindById(loaded.boardUnitIds[4]), loaded.boardStars[4]);
            Assert.AreSame(splitPot, restored.Definition);
            Assert.IsFalse(restored.HasStars);
            Assert.IsFalse(restored.CanMergeWith(new UnitInstance(splitPot)));
            Assert.Throws<InvalidOperationException>(() => restored.Promoted());
            Assert.IsFalse(table.TryGetCategory(splitPot, out _));
            Assert.IsTrue(splitPot.HasArt);
        }

        [TestCase(1, 1)]
        [TestCase(4, 3)]
        public void OneShotHitsAtMostThreeDistinctEnemies(int count, int expectedHits)
        {
            var enemy = ScriptableObject.CreateInstance<EnemyDefinition>();
            var wave = ScriptableObject.CreateInstance<WaveDefinition>();
            try
            {
                var es = new SerializedObject(enemy);
                es.FindProperty("maxHp").floatValue = 1000f;
                es.FindProperty("moveSpeed").floatValue = 0f;
                es.ApplyModifiedPropertiesWithoutUndo();
                var ws = new SerializedObject(wave);
                ws.FindProperty("timeLimit").floatValue = 30f;
                var entries = ws.FindProperty("entries");
                entries.arraySize = 1;
                var entry = entries.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
                entry.FindPropertyRelative("count").intValue = count;
                entry.FindPropertyRelative("interval").floatValue = 0f;
                entry.FindPropertyRelative("startDelay").floatValue = 0f;
                ws.ApplyModifiedPropertiesWithoutUndo();
                var board = new GridBoard();
                int closest = 0;
                for (int i = 1; i < GridBoard.SlotCount; i++)
                {
                    if (Vector2.Distance(GridBoard.SlotToLocalPosition(i), GridBoard.TrackPosition(0f))
                        < Vector2.Distance(GridBoard.SlotToLocalPosition(closest), GridBoard.TrackPosition(0f))) closest = i;
                }
                board.TryPlace(closest, new UnitInstance(splitPot));
                var combat = new CombatContext(board, wave);
                combat.Tick(0.01f);
                int damaged = 0;
                foreach (EnemyInstance target in combat.Enemies)
                {
                    if (target.Hp < enemy.MaxHp)
                    {
                        damaged++;
                        Assert.AreEqual(enemy.MaxHp - splitPot.AttackPower, target.Hp);
                    }
                }
                Assert.AreEqual(expectedHits, damaged);
                Assert.AreEqual(expectedHits, combat.RecentHits.Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wave);
                UnityEngine.Object.DestroyImmediate(enemy);
            }
        }
    }
}
