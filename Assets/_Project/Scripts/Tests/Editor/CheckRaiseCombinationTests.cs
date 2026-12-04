using System;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * CheckRaiseCombinationTests
     *
     * 체크레이즈의 조합·저장·직선 관통 피해와 궤적을 검사함
     */
    public class CheckRaiseCombinationTests
    {
        HandUnitTable table;
        UnitDefinition checkRaise;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            checkRaise = table.FindById("check_raise");
            Assert.NotNull(checkRaise);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyThreeStarMaterialsCombineAtDestination(bool reverse)
        {
            var marksman = UnitInstance.Restore(table.FindById("three_of_a_kind"), 3);
            var breacher = UnitInstance.Restore(table.FindById("straight"), 3);
            Assert.IsNull(table.FindCombination(marksman, new UnitInstance(breacher.Definition)));
            Assert.IsNull(table.FindCombination(new UnitInstance(marksman.Definition), breacher));
            var a = reverse ? breacher : marksman;
            var b = reverse ? marksman : breacher;
            var board = new GridBoard();
            board.TryPlace(0, a);
            board.TryPlace(1, b);
            Assert.IsTrue(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
            Assert.IsNull(board[0]);
            Assert.AreSame(checkRaise, board[1].Definition);
            Assert.AreEqual(UnitInstance.NoStar, board[1].Star);
            Assert.IsFalse(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
        }

        [Test]
        public void SavedCheckRaiseHasNoStarsAndAllVisuals()
        {
            var save = new RunSaveData();
            save.boardUnitIds[4] = checkRaise.Id;
            save.boardStars[4] = UnitInstance.NoStar;
            var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save));
            var restored = UnitInstance.Restore(table.FindById(loaded.boardUnitIds[4]), loaded.boardStars[4]);
            Assert.AreSame(checkRaise, restored.Definition);
            Assert.IsFalse(restored.HasStars);
            Assert.IsFalse(restored.CanMergeWith(new UnitInstance(checkRaise)));
            Assert.Throws<InvalidOperationException>(() => restored.Promoted());
            Assert.IsFalse(table.TryGetCategory(checkRaise, out _));
            Assert.IsTrue(checkRaise.HasArt);
            var visuals = AssetDatabase.LoadAssetAtPath<SummonVisualTable>("Assets/_Project/Data/SummonVisualTable.asset");
            Assert.IsTrue(visuals.TryGet(checkRaise, out _));
            Assert.AreEqual(AttackPattern.Pierce, checkRaise.Pattern);
            Assert.IsTrue(checkRaise.StraightPierce);
            Assert.Greater(checkRaise.PierceLength, table.FindById("straight_flush").PierceLength);
            Assert.Less(checkRaise.AttacksPerSecond, table.FindById("three_of_a_kind").AttacksPerSecond);
        }

        [Test]
        public void PierceHitsAlignedEnemiesButNotAroundTrackCorner()
        {
            var enemy = ScriptableObject.CreateInstance<EnemyDefinition>();
            var wave = ScriptableObject.CreateInstance<WaveDefinition>();
            try
            {
                var es = new SerializedObject(enemy);
                es.FindProperty("maxHp").floatValue = 10000;
                es.FindProperty("moveSpeed").floatValue = 1;
                es.ApplyModifiedPropertiesWithoutUndo();
                var ws = new SerializedObject(wave);
                ws.FindProperty("timeLimit").floatValue = 30;
                var entries = ws.FindProperty("entries"); entries.arraySize = 1;
                var e = entries.GetArrayElementAtIndex(0);
                e.FindPropertyRelative("enemy").objectReferenceValue = enemy;
                e.FindPropertyRelative("count").intValue = 3;
                e.FindPropertyRelative("interval").floatValue = 0;
                e.FindPropertyRelative("startDelay").floatValue = 0;
                ws.ApplyModifiedPropertiesWithoutUndo();
                var board = new GridBoard();
                var combat = new CombatContext(board, wave);
                combat.Tick(0.01f);
                combat.Enemies[0].Move(8);
                combat.Enemies[1].Move(7.85f);
                combat.Enemies[2].Move(4);
                int closest = 0;
                for (int i = 1; i < GridBoard.SlotCount; i++)
                    if (Vector2.Distance(GridBoard.SlotToLocalPosition(i), combat.Enemies[0].Position)
                        < Vector2.Distance(GridBoard.SlotToLocalPosition(closest), combat.Enemies[0].Position)) closest = i;
                board.TryPlace(closest, new UnitInstance(checkRaise));
                combat.Tick(0.01f);
                Assert.AreEqual(10000 - checkRaise.AttackPower, combat.Enemies[0].Hp);
                Assert.AreEqual(10000 - checkRaise.AttackPower, combat.Enemies[1].Hp);
                Assert.AreEqual(10000, combat.Enemies[2].Hp);
                Assert.AreEqual(1, combat.RecentPierces.Count);
                combat.Tick(1);
                Assert.AreEqual(10000 - checkRaise.AttackPower, combat.Enemies[0].Hp, "발사 공백 유지");
            }
            finally { UnityEngine.Object.DestroyImmediate(wave); UnityEngine.Object.DestroyImmediate(enemy); }
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        public void BulletContinuesStraightBeyondTarget(float angle)
        {
            var muzzle = new Vector2(0.3f, -0.2f);
            var direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            var target = muzzle + direction * 2f;
            var end = PierceGeometry.End(muzzle, target, checkRaise.PierceLength);
            Assert.That(Vector2.Distance(end, target + direction * checkRaise.PierceLength), Is.LessThan(0.0001f));
            Assert.IsTrue(PierceGeometry.Contains(muzzle, end, target + direction));
            var side = new Vector2(-direction.y, direction.x);
            Assert.IsFalse(PierceGeometry.Contains(muzzle, end, target + side));
        }
    }
}
