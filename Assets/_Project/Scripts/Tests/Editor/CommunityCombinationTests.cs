using System;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * CommunityCombinationTests
     *
     * 커뮤니티의 조합·복원과 밀집한 적에게 나누지 않고 주는 폭발 피해를 검사함
     */
    public class CommunityCombinationTests
    {
        HandUnitTable table;
        UnitDefinition community;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            community = table.FindById("community");
            Assert.NotNull(community);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyThreeStarMaterialsCombineAtDestination(bool reverse)
        {
            var bomber = UnitInstance.Restore(table.FindById("flush"), 3);
            var battery = UnitInstance.Restore(table.FindById("full_house"), 3);
            Assert.IsNull(table.FindCombination(bomber, new UnitInstance(battery.Definition)));
            Assert.IsNull(table.FindCombination(new UnitInstance(bomber.Definition), battery));
            var a = reverse ? battery : bomber;
            var b = reverse ? bomber : battery;
            var board = new GridBoard();
            board.TryPlace(0, a);
            board.TryPlace(1, b);
            Assert.IsTrue(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
            Assert.IsNull(board[0]);
            Assert.AreSame(community, board[1].Definition);
            Assert.AreEqual(UnitInstance.NoStar, board[1].Star);
            Assert.IsFalse(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
        }

        [Test]
        public void SavedCommunityHasNoStarsAndAllVisuals()
        {
            var save = new RunSaveData();
            save.boardUnitIds[4] = community.Id;
            save.boardStars[4] = UnitInstance.NoStar;
            var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save));
            var restored = UnitInstance.Restore(table.FindById(loaded.boardUnitIds[4]), loaded.boardStars[4]);
            Assert.AreSame(community, restored.Definition);
            Assert.IsFalse(restored.HasStars);
            Assert.IsFalse(restored.CanMergeWith(new UnitInstance(community)));
            Assert.Throws<InvalidOperationException>(() => restored.Promoted());
            Assert.IsFalse(table.TryGetCategory(community, out _));
            Assert.IsTrue(community.HasArt);
            var visuals = AssetDatabase.LoadAssetAtPath<SummonVisualTable>("Assets/_Project/Data/SummonVisualTable.asset");
            Assert.IsTrue(visuals.TryGet(community, out _));
            Assert.Greater(community.SplashRadius, table.FindById("flush").SplashRadius);
            Assert.Less(community.AttacksPerSecond, table.FindById("flush").AttacksPerSecond);
            Assert.LessOrEqual(community.Range, table.FindById("flush").Range);
        }

        [TestCase(1)]
        [TestCase(6)]
        public void ExplosionDealsFullDamageToEveryTargetAndWaitsForNextShot(int count)
        {
            var enemy = ScriptableObject.CreateInstance<EnemyDefinition>();
            var wave = ScriptableObject.CreateInstance<WaveDefinition>();
            try
            {
                var es = new SerializedObject(enemy);
                es.FindProperty("maxHp").floatValue = 10000f;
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
                int closest = 0;
                for (int i = 1; i < GridBoard.SlotCount; i++)
                {
                    if (Vector2.Distance(GridBoard.SlotToLocalPosition(i), GridBoard.TrackPosition(0f))
                        < Vector2.Distance(GridBoard.SlotToLocalPosition(closest), GridBoard.TrackPosition(0f))) closest = i;
                }
                var board = new GridBoard();
                board.TryPlace(closest, new UnitInstance(community));
                var combat = new CombatContext(board, wave);
                combat.Tick(0.01f);
                Assert.AreEqual(count, combat.RecentHits.Count);
                Assert.AreEqual(1, combat.RecentSplashes.Count);
                Assert.AreEqual(community.SplashRadius, combat.RecentSplashes[0].Radius);
                combat.Tick(1f);
                foreach (var target in combat.Enemies)
                    Assert.AreEqual(enemy.MaxHp - community.AttackPower, target.Hp);
                combat.Tick(1f);
                foreach (var target in combat.Enemies)
                    Assert.AreEqual(enemy.MaxHp - community.AttackPower * 2f, target.Hp);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wave);
                UnityEngine.Object.DestroyImmediate(enemy);
            }
        }
    }
}
