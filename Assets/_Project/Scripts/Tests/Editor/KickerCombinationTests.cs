using System;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * KickerCombinationTests
     *
     * 가득 찬 보드의 이종 조합, 재료 재검사, 고정 성능과 저장용 유닛 조회를 검사함
     */
    public class KickerCombinationTests
    {
        HandUnitTable table;
        UnitDefinition scout;
        UnitDefinition gunslinger;
        UnitDefinition kicker;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            scout = table.FindById("high_card");
            gunslinger = table.FindById("one_pair");
            kicker = table.FindById("kicker");
            Assert.NotNull(scout);
            Assert.NotNull(gunslinger);
            Assert.NotNull(kicker);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FullBoardCombinationConsumesBothAndUsesDestination(bool reverse)
        {
            var board = new GridBoard();
            var a = UnitInstance.Restore(reverse ? gunslinger : scout, 3);
            var b = UnitInstance.Restore(reverse ? scout : gunslinger, 3);
            board.TryPlace(0, a);
            board.TryPlace(1, b);
            for (int i = 2; i < GridBoard.SlotCount; i++) board.TryPlace(i, new UnitInstance(scout));
            Assert.IsTrue(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
            Assert.IsNull(board[0]);
            Assert.AreSame(kicker, board[1].Definition);
            Assert.AreEqual(14, board.OccupiedCount);
            Assert.IsFalse(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
        }

        [Test]
        public void InvalidRecipesAndStaleConfirmationLeaveBoardUnchanged()
        {
            var a = UnitInstance.Restore(scout, 3);
            var b = UnitInstance.Restore(gunslinger, 3);
            Assert.IsNull(table.FindCombination(a, new UnitInstance(gunslinger)));
            Assert.IsNull(table.FindCombination(a, UnitInstance.Restore(scout, 3)));
            Assert.IsNull(table.FindCombination(a, new UnitInstance(kicker)));
            var board = new GridBoard();
            board.TryPlace(0, a);
            board.TryPlace(1, b);
            board.TrySwapSlots(0, 1);
            Assert.IsFalse(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
            Assert.AreSame(b, board[0]);
            Assert.AreSame(a, board[1]);
        }

        [Test]
        public void KickerIsFixedPowerAndCannotMergeOrPromote()
        {
            var unit = new UnitInstance(kicker);
            Assert.AreEqual(140f, unit.AttackPower * unit.AttacksPerSecond);
            Assert.AreEqual(2.5f, unit.Range);
            Assert.IsFalse(unit.CanMergeWith(new UnitInstance(kicker)));
            Assert.Throws<InvalidOperationException>(() => unit.Promoted());
            var board = new GridBoard();
            board.TryPlace(0, unit);
            Assert.AreEqual(PlacementResult.Rejected, board.TryPlace(0, new UnitInstance(kicker)));
            Assert.IsFalse(unit.GradeLabel.Contains("★"));
            Assert.IsTrue(kicker.HasArt);
        }

        [Test]
        public void SaveIdsResolveCombinationWithoutAddingPokerCategory()
        {
            var save = new RunSaveData();
            save.boardUnitIds[4] = kicker.Id;
            save.boardStars[4] = UnitInstance.NoStar;
            save.bestUnitId = kicker.Id;
            save.bestUnitStar = UnitInstance.NoStar;
            var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save));
            var restored = UnitInstance.Restore(table.FindById(loaded.boardUnitIds[4]), loaded.boardStars[4]);
            Assert.AreSame(kicker, restored.Definition);
            Assert.AreEqual(140f, restored.AttackPower * restored.AttacksPerSecond);
            Assert.IsFalse(table.TryGetCategory(kicker, out _));
            Assert.AreEqual(UnitInstance.NoStar, restored.Star);
            Assert.AreEqual(UnitInstance.NoStar, UnitInstance.Restore(kicker, 1).Star, "예전 저장의 성급 1도 이어서 씀");
            Assert.Throws<ArgumentOutOfRangeException>(() => UnitInstance.Restore(kicker, -1));
        }
    }
}
