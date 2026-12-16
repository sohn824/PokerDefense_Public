using System.Linq;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using PokerDefense.UI;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * HandAdviceTests
     *
     * 교체 안내 문구(깸·노림·지킴)와 보드 꼬리표(합치기·★3 완성·조합)를 검사함
     */
    public class HandAdviceTests
    {
        HandUnitTable table;

        [SetUp]
        public void SetUp()
        {
            table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
        }

        [Test]
        public void 페어_카드를_고르면_깬다고_알린다()
        {
            var hand = Hand.Of("As Ah 3d 5c 9h");
            StringAssert.Contains("지금 원페어가 깨집니다", HandAdvice.Exchange(hand, new[] { 0 }, null));
        }

        [Test]
        public void 페어를_남기면_지키는_교체로_알린다()
        {
            var hand = Hand.Of("As Ah 3d 5c 9h");
            StringAssert.Contains("원페어는 그대로 남습니다", HandAdvice.Exchange(hand, new[] { 2, 3, 4 }, null));
        }

        [Test]
        public void 같은_무늬_4장을_남기면_플러시까지_1장이다()
        {
            var hand = Hand.Of("2s 7s 9s Ks 4h");
            StringAssert.Contains("1장만 더 맞으면 플러시", HandAdvice.Exchange(hand, new[] { 4 }, null));
        }

        [Test]
        public void 페어를_깨고_스트레이트를_노리면_둘_다_알린다()
        {
            var hand = Hand.Of("5s 6h 7d 8c 8h");
            string advice = HandAdvice.Exchange(hand, new[] { 4 }, null);
            StringAssert.Contains("원페어를 버리고", advice);
            StringAssert.Contains("스트레이트에 도전", advice);
        }

        [Test]
        public void 투페어를_깨도_더_높은_족보가_나올_수_있으면_도전으로_알린다()
        {
            var hand = Hand.Of("8s 8h 5d 5c Kh");
            int[] picked = { 3, 4 };
            var odds = new[]
            {
                new HandOddsEntry(HandCategory.ThreeOfAKind, 90, 1000),
                new HandOddsEntry(HandCategory.FullHouse, 10, 1000),
                new HandOddsEntry(HandCategory.TwoPair, 100, 1000),
                new HandOddsEntry(HandCategory.OnePair, 800, 1000),
            };
            string advice = HandAdvice.Exchange(hand, picked, odds);
            StringAssert.Contains("투페어를 버리고", advice);
            StringAssert.Contains("트리플에 도전", advice);
            StringAssert.Contains("트리플 이상", advice);

            // 확률을 모르거나 더 높은 족보가 나올 수 없으면 깬다고만 알림
            StringAssert.Contains("지금 투페어가 깨집니다", HandAdvice.Exchange(hand, picked, null));
            var lower = new[] { new HandOddsEntry(HandCategory.OnePair, 1000, 1000) };
            StringAssert.Contains("지금 투페어가 깨집니다", HandAdvice.Exchange(hand, picked, lower));
        }

        [Test]
        public void 노리는_족보의_성공_확률은_같은_계열을_모두_더한다()
        {
            var hand = Hand.Of("2s 7s 9s Ks 4h");
            var odds = new[]
            {
                new HandOddsEntry(HandCategory.Flush, 9, 47),
                new HandOddsEntry(HandCategory.HighCard, 38, 47),
            };
            StringAssert.Contains("성공 19.1%", HandAdvice.Exchange(hand, new[] { 4 }, odds));
        }

        [Test]
        public void 하이카드에서_노릴_족보가_없으면_안내하지_않는다()
        {
            var hand = Hand.Of("2s 7h 9d Kc 4h");
            Assert.IsNull(HandAdvice.Exchange(hand, new[] { 0, 1, 2 }, null));
        }

        [Test]
        public void A를_양쪽으로_보고_스트레이트를_노린다()
        {
            var hand = Hand.Of("As 2h 3d 4c 9h");
            Assert.IsNotNull(HandAdvice.DrawFamily(hand, new[] { 4 }, HandCategory.HighCard, out HandCategory target));
            Assert.AreEqual(HandCategory.Straight, target);
            hand = Hand.Of("As Kh Qd Jc 4h");
            Assert.IsNotNull(HandAdvice.DrawFamily(hand, new[] { 4 }, HandCategory.HighCard, out _));
        }

        [Test]
        public void 보드의_같은_유닛과_합쳐지는_성급을_알린다()
        {
            UnitDefinition unit = table.Entries.First(e => e.unit.HasStars).unit;
            var board = new GridBoard();
            Assert.IsNull(HandAdvice.BoardTag(unit, board, table));

            board.TryPlace(0, UnitInstance.Restore(unit, 1));
            StringAssert.StartsWith("합치면 ★2", HandAdvice.BoardTag(unit, board, table));

            board.TryPlace(1, UnitInstance.Restore(unit, 2));
            StringAssert.StartsWith("★3 완성", HandAdvice.BoardTag(unit, board, table));
        }

        [Test]
        public void 별3이_되면서_짝이_준비되면_조합_가능을_알린다()
        {
            HandUnitTable.Combination recipe = table.Combinations.First(r => r.first.HasStars && r.second.HasStars);
            var board = new GridBoard();
            board.TryPlace(0, UnitInstance.Restore(recipe.second, 3));
            StringAssert.Contains(recipe.result.DisplayName + " 재료", HandAdvice.BoardTag(recipe.first, board, table));

            board.TryPlace(1, UnitInstance.Restore(recipe.first, 1));
            board.TryPlace(2, UnitInstance.Restore(recipe.first, 2));
            string tag = HandAdvice.BoardTag(recipe.first, board, table);
            Assert.AreEqual(3, HandAdvice.TagWeight(tag), tag);
            StringAssert.EndsWith("조합 가능", tag);
        }

        [Test]
        public void 지정한_목표는_특수_재료가_없어도_표시한다()
        {
            var recipe = table.Combinations.First(r => !r.first.HasStars || !r.second.HasStars);
            string text = HandAdvice.NextGoal(new GridBoard(), table, recipe);
            StringAssert.Contains(recipe.result.DisplayName, text);
            StringAssert.Contains("필요", text);
            StringAssert.DoesNotContain("-1", text);
        }

        [Test]
        public void 누적_딜미터는_성급을_합산하고_이어하기_후에도_피해량순으로_정렬한다()
        {
            var first = new UnitInstance(table.Combinations[0].first);
            var second = new UnitInstance(table.Combinations[0].second);
            var stats = new RunStats();
            stats.RecordDamage(new[]
            {
                new CombatContext.UnitDamage { Unit = first, Amount = 30 },
                new CombatContext.UnitDamage { Unit = second, Amount = 60 }
            });
            var resumed = new RunStats();
            resumed.RestoreHighlights(0, stats.CaptureDamage());
            resumed.RecordDamage(new[] { new CombatContext.UnitDamage { Unit = first.Promoted(), Amount = 45 } });
            var ranked = resumed.RankedDamage();
            Assert.AreEqual(2, ranked.Length);
            Assert.AreEqual(first.Definition.Id, ranked[0].id);
            Assert.AreEqual(75d, ranked[0].amount);
            Assert.AreEqual(60d, ranked[1].amount);
        }

        [Test]
        public void 이어하기에서_누적_피해와_최초_신화_웨이브를_유지한다()
        {
            var stats = new RunStats();
            var unit = new UnitInstance(table.Combinations[0].first);
            var row = new CombatContext.UnitDamage { Unit = unit, Amount = 100 };
            stats.RecordDamage(new[] { row, row });
            stats.RecordMythic(37);
            var data = new RunSaveData { firstMythicWave = stats.FirstMythicWave, damageTotals = stats.CaptureDamage() };
            var saved = UnityEngine.JsonUtility.FromJson<RunSaveData>(UnityEngine.JsonUtility.ToJson(data));
            stats = new RunStats();
            stats.RestoreHighlights(saved.firstMythicWave, saved.damageTotals);
            stats.RecordMythic(50);
            stats.RecordDamage(new[] { row });
            Assert.AreEqual(37, stats.FirstMythicWave);
            Assert.AreEqual(300, stats.Mvp.amount);
            Assert.AreEqual(unit.Definition.Id, stats.Mvp.id);
        }

        [Test]
        public void 다음_목표는_남은_횟수가_가장_적은_조합이다()
        {
            HandUnitTable.Combination first = table.Combinations[0];
            Assert.IsTrue(first.first.HasStars && first.second.HasStars, "첫 레시피는 일반 재료 둘이어야 함");

            // 빈 보드면 등록 순서 첫 레시피, 재료마다 4번 더
            var board = new GridBoard();
            string goal = HandAdvice.NextGoal(board, table);
            StringAssert.Contains($"다음 목표 {first.result.DisplayName}", goal);
            StringAssert.Contains("4번 더 필요", goal);

            // ★3 하나와 ★2·★1이 있으면 준비됨과 1번 더
            board.TryPlace(0, UnitInstance.Restore(first.first, 3));
            board.TryPlace(1, UnitInstance.Restore(first.second, 2));
            board.TryPlace(2, UnitInstance.Restore(first.second, 1));
            goal = HandAdvice.NextGoal(board, table);
            StringAssert.Contains("준비됨", goal);
            StringAssert.Contains("1번 더", goal);

            // 두 재료가 다 ★3이면 만들 수 있다고 알림
            board.ClearAt(1);
            board.ClearAt(2);
            board.TryPlace(1, UnitInstance.Restore(first.second, 3));
            StringAssert.Contains("만들 수 있습니다", HandAdvice.NextGoal(board, table));
        }

        [Test]
        public void 조합_유닛의_출처는_재료_족보를_잇는다()
        {
            HandUnitTable.Combination first = table.Combinations[0];
            table.TryGetCategory(first.first, out HandCategory a);
            table.TryGetCategory(first.second, out HandCategory b);
            Assert.AreEqual($"{HandCategoryNames.Of(a)}+{HandCategoryNames.Of(b)}", HandCategoryNames.SourceOf(table, first.result));
            Assert.AreEqual(HandCategoryNames.Of(a), HandCategoryNames.SourceOf(table, first.first));
        }

        [Test]
        public void 레시피가_둘인_조합_유닛의_출처는_둘_다_보인다()
        {
            UnitDefinition allIn = table.FindById("all_in");
            var recipes = new System.Collections.Generic.List<HandUnitTable.Combination>();
            foreach (HandUnitTable.Combination recipe in table.Combinations)
                if (recipe.result == allIn) recipes.Add(recipe);
            Assert.AreEqual(2, recipes.Count);
            string expected = string.Join("/", recipes.ConvertAll(r =>
                $"{HandCategoryNames.BriefOf(table, r.first)}+{HandCategoryNames.BriefOf(table, r.second)}"));
            Assert.AreEqual(expected, HandCategoryNames.SourceOf(table, allIn));
        }

        [Test]
        public void 같은_유닛_두_기를_쓰는_레시피는_두_기째가_있어야_조합_가능하다()
        {
            HandUnitTable.Combination recipe = table.Combinations.First(r => r.first == r.second);
            var board = new GridBoard();
            board.TryPlace(0, UnitInstance.Restore(recipe.first, 3));
            StringAssert.Contains("4번 더 필요", HandAdvice.NextGoal(board, table, recipe));
            Assert.IsNull(table.FindCombination(board[0], UnitInstance.Restore(recipe.first, 2)));

            board.TryPlace(1, UnitInstance.Restore(recipe.first, 3));
            StringAssert.Contains("만들 수 있습니다", HandAdvice.NextGoal(board, table, recipe));
            Assert.AreSame(recipe, table.FindCombination(board[0], board[1]));
        }
    }
}
