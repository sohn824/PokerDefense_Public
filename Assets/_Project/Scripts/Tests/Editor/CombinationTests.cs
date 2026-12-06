using System;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.Tests
{
    /**
     * CombinationTests
     *
     * 조합표의 모든 레시피가 ★3 재료 두 기를 결과 유닛으로 합치고, 성급 없이 저장·복원되는지 검사함
     */
    public class CombinationTests
    {
        HandUnitTable table;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
        }

        [Test]
        public void 모든_레시피는_별3_재료_둘을_도착_칸의_결과_유닛으로_합친다()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<SummonVisualTable>("Assets/_Project/Data/SummonVisualTable.asset");
            Assert.Greater(table.Combinations.Count, 0);

            foreach (HandUnitTable.Combination recipe in table.Combinations)
            foreach (bool reverse in new[] { false, true })
            {
                string label = $"{recipe.result.Id} reverse={reverse}";
                var a = UnitInstance.Restore(reverse ? recipe.second : recipe.first, 3);
                var b = UnitInstance.Restore(reverse ? recipe.first : recipe.second, 3);
                if (b.HasStars)
                {
                    Assert.IsNull(table.FindCombination(a, UnitInstance.Restore(b.Definition, 2)), label + " ★2 재료");
                }

                // 가득 찬 보드에서도 합칠 수 있어야 함
                var board = new GridBoard();
                board.TryPlace(0, a);
                board.TryPlace(1, b);
                for (int i = 2; i < GridBoard.SlotCount; i++) board.TryPlace(i, new UnitInstance(recipe.first));

                Assert.AreSame(recipe, table.FindCombination(a, b), label);
                Assert.IsTrue(board.TryCombine(0, 1, a, b, recipe), label);
                Assert.IsNull(board[0], label);
                Assert.AreSame(recipe.result, board[1].Definition, label);
                Assert.AreEqual(GridBoard.SlotCount - 1, board.OccupiedCount, label);
                Assert.IsFalse(board.TryCombine(0, 1, a, b, recipe), label + " 재료가 이미 없음");
            }

            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                UnitDefinition result = recipe.result;
                var save = new RunSaveData();
                save.boardUnitIds[4] = result.Id;
                save.boardStars[4] = UnitInstance.NoStar;
                var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save));
                var restored = UnitInstance.Restore(table.FindById(loaded.boardUnitIds[4]), loaded.boardStars[4]);

                Assert.AreSame(result, restored.Definition, result.Id);
                Assert.AreEqual(UnitInstance.NoStar, restored.Star, result.Id);
                Assert.IsFalse(restored.CanMergeWith(new UnitInstance(result)), result.Id);
                Assert.Throws<InvalidOperationException>(() => restored.Promoted(), result.Id);
                Assert.AreEqual(result.CombinationOnly, table.TryGetCategory(result, out _) == false, result.Id + " 조합 전용이면 족보 유닛이 아님");
                Assert.IsTrue(result.HasArt, result.Id);
                Assert.IsTrue(visuals.TryGet(result, out _), result.Id + " 컷인");
            }
        }

        [Test]
        public void 재료가_되는_조합_유닛은_영웅_이하이고_전설_이상_조합_유닛은_종점이다()
        {
            foreach (HandUnitTable.Combination recipe in table.Combinations)
            foreach (UnitDefinition material in new[] { recipe.first, recipe.second })
            {
                if (material.CombinationOnly)
                {
                    Assert.LessOrEqual(material.Rarity, UnitRarity.Epic, material.Id);
                }
            }

            var community = new UnitInstance(table.FindById("community"));
            var checkRaise = new UnitInstance(table.FindById("check_raise"));
            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                Assert.AreNotSame(community.Definition, recipe.first);
                Assert.AreNotSame(community.Definition, recipe.second);
                Assert.AreNotSame(checkRaise.Definition, recipe.first);
                Assert.AreNotSame(checkRaise.Definition, recipe.second);
            }
        }

        [Test]
        public void 레시피가_아니거나_확인_뒤_보드가_바뀌면_합치지_않는다()
        {
            var a = UnitInstance.Restore(table.FindById("high_card"), 3);
            var b = UnitInstance.Restore(table.FindById("one_pair"), 3);
            Assert.IsNull(table.FindCombination(a, UnitInstance.Restore(a.Definition, 3)), "같은 유닛");
            Assert.IsNull(table.FindCombination(a, new UnitInstance(table.FindById("kicker"))), "조합 유닛");

            var board = new GridBoard();
            board.TryPlace(0, a);
            board.TryPlace(1, b);
            board.TrySwapSlots(0, 1);
            Assert.IsFalse(board.TryCombine(0, 1, a, b, table.FindCombination(a, b)));
            Assert.AreSame(b, board[0]);
            Assert.AreSame(a, board[1]);
        }
    }
}
