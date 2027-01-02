using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * HouseRuleTests
     *
     * 하우스 룰 카드의 후보 뽑기, 합산과 상한·하한, 족보 계열 판정, 전투 값에 주는 효과를 확인함
     * 유닛·적 에셋은 그대로 두고 CombatContext가 배율을 곱하는지 봄
     */
    public class HouseRuleTests
    {
        readonly TestAssets assets = new TestAssets();

        [TearDown]
        public void TearDown() => assets.Dispose();

        // 웨이브 번호·조커 보상·제한 시간을 정한 웨이브 (적 종류마다 같은 시각에 한꺼번에 나옴)
        WaveDefinition WaveOf(int waveNumber, int jokerReward, float timeLimit, params (EnemyDefinition enemy, int count)[] spawns)
        {
            var wave = assets.Make<WaveDefinition>();
            var so = new SerializedObject(wave);
            so.FindProperty("waveNumber").intValue = waveNumber;
            so.FindProperty("jokerReward").intValue = jokerReward;
            so.FindProperty("timeLimit").floatValue = timeLimit;

            var entries = so.FindProperty("entries");
            entries.arraySize = spawns.Length;
            for (int i = 0; i < spawns.Length; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("enemy").objectReferenceValue = spawns[i].enemy;
                entry.FindPropertyRelative("count").intValue = spawns[i].count;
                entry.FindPropertyRelative("interval").floatValue = 0f;
                entry.FindPropertyRelative("startDelay").floatValue = 0f;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return wave;
        }

        EnemyDefinition Boss(float maxHp)
        {
            var boss = assets.Enemy(maxHp, 0f);
            var so = new SerializedObject(boss);
            so.FindProperty("type").enumValueIndex = (int)EnemyType.Boss;
            so.ApplyModifiedPropertiesWithoutUndo();
            return boss;
        }

        UnitDefinition UnitOf(UnitRarity rarity, float range = 2f)
        {
            UnitDefinition unit = assets.Unit(10f, range: range);
            var so = new SerializedObject(unit);
            so.FindProperty("rarity").intValue = (int)rarity;
            so.ApplyModifiedPropertiesWithoutUndo();
            return unit;
        }

        static GridBoard BoardWith(UnitInstance unit)
        {
            var board = new GridBoard();
            board.TryPlace(7, unit);
            return board;
        }

        static HouseCard Card(string id) => HouseCard.Of(id);
        static HouseCard[] Cards(string id, int count) => Enumerable.Repeat(Card(id), count).ToArray();
        static HouseRule RuleOf(params HouseCard[] picks) => new HouseRule(picks, null);

        // 족보와 조합식을 정한 표
        HandUnitTable TableOf((HandCategory hand, UnitDefinition unit)[] hands, params (UnitDefinition a, UnitDefinition b, UnitDefinition result)[] recipes)
        {
            var table = assets.Make<HandUnitTable>();
            var so = new SerializedObject(table);
            var entries = so.FindProperty("entries");
            entries.arraySize = hands.Length;
            for (int i = 0; i < hands.Length; i++)
            {
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("category").enumValueIndex = (int)hands[i].hand;
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("unit").objectReferenceValue = hands[i].unit;
            }

            var combinations = so.FindProperty("combinations");
            combinations.arraySize = recipes.Length;
            for (int i = 0; i < recipes.Length; i++)
            {
                combinations.GetArrayElementAtIndex(i).FindPropertyRelative("first").objectReferenceValue = recipes[i].a;
                combinations.GetArrayElementAtIndex(i).FindPropertyRelative("second").objectReferenceValue = recipes[i].b;
                combinations.GetArrayElementAtIndex(i).FindPropertyRelative("result").objectReferenceValue = recipes[i].result;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return table;
        }

        [Test]
        public void 카드는_첫_웨이브_뒤로_웨이브마다_한_장씩_모두_99번_고른다()
        {
            Assert.AreEqual(0, HouseRun.PicksDue(1));
            Assert.AreEqual(1, HouseRun.PicksDue(2));
            Assert.AreEqual(50, HouseRun.PicksDue(51));
            Assert.AreEqual(99, HouseRun.PicksDue(100));

            var run = new HouseRun(7, null);
            Assert.IsNull(run.Rule);
            Assert.IsFalse(run.NeedsPick(1));
            Assert.IsTrue(run.NeedsPick(2));
            run.Pick(0);
            Assert.IsFalse(run.NeedsPick(2));
            Assert.IsTrue(run.NeedsPick(3));
            Assert.IsNotNull(run.Rule);
        }

        [Test]
        public void 효과나_페널티가_한도에_닿은_카드는_후보에서_빠지고_끝까지_3장이_나온다()
        {
            // 노 체인지를 한도까지 고르면 페널티 없이 조커만 주는 카드가 되므로 더 나오지 않아야 함
            var maxed = RuleOf(Cards("no_change", 5).Concat(Cards("spread_season", 5)).ToArray());
            for (int seed = 1; seed <= 500; seed++)
            {
                HouseCard[] offer = HouseCard.Offer(seed, 10, 26, maxed);
                Assert.IsFalse(offer.Any(p => p.Id == "no_change" || p.Id == "blind_all_in" || p.Id == "spread_season" || p.Id == "splash_the_pot"));
            }

            for (int seed = 1; seed <= 20; seed++)
            {
                var run = new HouseRun(seed, null);
                for (int wave = 2; wave <= 100; wave++)
                {
                    Assert.AreEqual(3, run.Offer().Select(p => p.Id).Distinct().Count());
                    run.Pick(seed % 3);
                }
            }
        }

        [Test]
        public void 후보는_같은_시드와_고른_횟수면_늘_같고_이어서_만들어도_이어진다()
        {
            var run = new HouseRun(1234, null);
            run.Pick(1);
            run.Pick(2);
            var resumed = new HouseRun(run.Seed, null, run.Picks);

            CollectionAssert.AreEqual(run.Offer(), run.Offer());
            CollectionAssert.AreEqual(run.Offer(), resumed.Offer());
            foreach (HouseStat stat in System.Enum.GetValues(typeof(HouseStat)))
            {
                Assert.AreEqual(run.Rule.Sum(stat), resumed.Rule.Sum(stat), 0.0001f, stat.ToString());
            }

            Assert.Throws<System.ArgumentException>(() => new HouseRun(0, null));
            Assert.Throws<System.ArgumentException>(() => Card("unknown"));
        }

        [Test]
        public void 후보_3장은_서로_다른_카드이고_페널티_카드는_한_장까지만_나온다()
        {
            for (int seed = 1; seed <= 2000; seed++)
            {
                HouseCard[] offer = HouseCard.Offer(seed, seed % 14, 26);

                Assert.AreEqual(3, offer.Select(p => p.Id).Distinct().Count());
                Assert.LessOrEqual(offer.Count(p => p.PenaltyStat.HasValue), 1);
            }
        }

        // waveNumber 웨이브를 앞둔 후보 4000번에서 등급마다 나온 비율 (HouseGrade 순서)
        static float[] GradeShares(int waveNumber, HouseRule rule)
        {
            const int Offers = 4000;
            var shares = new float[5];
            for (int seed = 1; seed <= Offers; seed++)
            {
                foreach (HouseCard pick in HouseCard.Offer(seed, 0, waveNumber, rule))
                {
                    shares[(int)pick.Grade] += 1f / (Offers * HouseCard.OfferSize);
                }
            }

            return shares;
        }

        [Test]
        public void 등급은_장마다_따로_뽑고_정해진_확률에_가깝게_나온다()
        {
            void AssertShares(float[] expected, int wave, params HouseCard[] picks)
            {
                float[] shares = GradeShares(wave, picks.Length == 0 ? null : RuleOf(picks));
                for (int grade = 0; grade < expected.Length; grade++)
                {
                    Assert.AreEqual(expected[grade], shares[grade], grade < (int)HouseGrade.Legendary ? 0.02f : 0.008f, $"{wave}웨이브 {(HouseGrade)grade}");
                }
            }

            AssertShares(new[] { 0.61f, 0.28f, 0.077f, 0.03f, 0.003f }, 2);
            AssertShares(new[] { 0.48f, 0.33f, 0.143f, 0.04f, 0.007f }, 21);
            AssertShares(new[] { 0.35f, 0.35f, 0.22f, 0.07f, 0.01f }, 51);

            // 카드 카운터는 일반의 몫을 희귀와 영웅에만 나누고, VIP 테이블은 전설과 신화를 1.5배로 키움 (두 배까지)
            AssertShares(new[] { 0f, 0.5649f, 0.3551f, 0.07f, 0.01f }, 51, Card("card_counter"));
            AssertShares(new[] { 0.3348f, 0.3348f, 0.2104f, 0.105f, 0.015f }, 51, Card("vip_table"));
            AssertShares(new[] { 0.3196f, 0.3196f, 0.2009f, 0.14f, 0.02f }, 51, Cards("vip_table", 2));
        }

        [Test]
        public void 같은_종류의_값은_곱하지_않고_더한다()
        {
            UnitDefinition pair = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, id: "pair");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair) });

            var rule = new HouseRule(new[] { Card("pair_all_in"), Card("pair_all_in"), Card("house_edge") }, table);

            float pairSum = Card("pair_all_in").Value + Card("pair_all_in").Value;
            float power = 1f + pairSum + Card("house_edge").Value;
            Assert.AreEqual(pairSum, rule.Sum(HouseStat.PairPower), 0.0001f);
            Assert.AreEqual(power, rule.PowerOf(pair), 0.0001f);

            // 첫 발이 실제로 합산 배율만큼 피해를 넣음
            var combat = new CombatContext(BoardWith(new UnitInstance(pair)),
                WaveOf(11, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            combat.Tick(0.1f);
            Assert.AreEqual(10f * power, combat.TotalDamage, 0.001f);
        }

        [Test]
        public void 합산_값은_하한과_상한을_넘지_않는다()
        {
            HouseRule low = RuleOf(Cards("splash_the_pot", 9));
            Assert.AreEqual(0.3f, low.PowerOf(assets.Unit(10f)), 0.0001f);
            Assert.AreEqual(4, low.SpreadBonus);

            HouseRule swarm = RuleOf(Cards("swarm_night", 3));
            Assert.AreEqual(2.5f, swarm.EnemyCount, 0.0001f);
            Assert.AreEqual(0.3f * (1f + HouseRule.EnemyHpBonusFor(3)), swarm.EnemyHpOf(EnemyType.Normal), 0.0001f);

            Assert.AreEqual(1f, RuleOf(Cards("glass_cannon", 9)).RangeOf(assets.Unit(10f, range: 1.5f)), 0.0001f);
            Assert.AreEqual(2, RuleOf(Cards("no_change", 3)).ExchangeLimit);

            // 선택 창에 적는 고른 뒤 합계도 같은 상한을 씀
            Assert.AreEqual(4f, HouseRule.SumAfter(low, HouseStat.Spread, 6f), 0.0001f);
        }

        [Test]
        public void 조합_전용_유닛은_재료의_족보_계열_효과를_모두_받는다()
        {
            UnitDefinition Unit(string id) => assets.Unit(10f, pattern: AttackPattern.Multi, id: id);
            UnitDefinition pair = Unit("pair"), triple = Unit("triple"), straight = Unit("straight"), high = Unit("high");
            UnitDefinition kicker = Unit("kicker"), allIn = Unit("all_in"), plain = Unit("plain");
            // 재료보다 결과가 먼저 적혀 있어도 이어지게 조합식 순서를 뒤집어 둠
            HandUnitTable table = TableOf(
                new[] { (HandCategory.OnePair, pair), (HandCategory.ThreeOfAKind, triple), (HandCategory.BackStraight, straight), (HandCategory.HighCard, high) },
                (kicker, straight, allIn), (high, pair, kicker));

            var rule = new HouseRule(new[] { Card("pair_table"), Card("set_table"), Card("straight_table") }, table);
            var board = new GridBoard();
            board.TryPlace(0, new UnitInstance(kicker));
            board.TryPlace(1, new UnitInstance(allIn));
            board.TryPlace(2, new UnitInstance(triple));
            float Crowd(UnitDefinition unit) => rule.CrowdBonusOf(unit, board.Slots);

            // 보드의 페어 계열은 키커와 올인 2기
            float pairPower = Card("pair_table").Value * 2f;
            Assert.AreEqual(pairPower, Crowd(kicker), 0.0001f);
            Assert.AreEqual(1f, rule.RateOf(kicker), 0.0001f);
            Assert.AreEqual(pairPower, Crowd(allIn), 0.0001f, "페어 재료 효과");
            Assert.AreEqual(1f + Card("straight_table").Value, rule.RateOf(allIn), 0.0001f, "스트레이트 재료 효과");
            Assert.AreEqual(Card("set_table").Value, Crowd(triple), 0.0001f, "트리플은 페어가 아니라 세트 계열");
            Assert.AreEqual(0f, Crowd(high), 0.0001f);
            Assert.AreEqual(0f, Crowd(plain), 0.0001f);

            // 페어 올인은 페어의 이득과 스트레이트의 페널티를 함께 받음
            Assert.AreEqual(1f + Card("pair_all_in").Value + Card("pair_all_in").Penalty, new HouseRule(new[] { Card("pair_all_in") }, table).PowerOf(allIn), 0.0001f);
        }

        [Test]
        public void 실제_조합표의_조합_유닛은_모두_족보_계열이_있다()
        {
            var table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            var rule = new HouseRule(new[] { Card("pair_table"), Card("set_table"), Card("straight_table"), Card("flush_table") }, table);

            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                UnitDefinition unit = recipe.result;
                var board = BoardWith(new UnitInstance(unit));
                Assert.IsTrue(rule.CrowdBonusOf(unit, board.Slots) > 0f || rule.RateOf(unit) > 1f || rule.RangeOf(unit) > unit.Range, unit.Id);
            }
        }

        [Test]
        public void 공격_속도와_사거리와_폭발_반경도_전투에_적용된다()
        {
            UnitDefinition straight = assets.Unit(1f, attacksPerSecond: 2f, range: 100f, id: "straight");
            HandUnitTable table = TableOf(new[] { (HandCategory.Straight, straight) });
            WaveDefinition wave = WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 1));
            var classic = new CombatContext(BoardWith(new UnitInstance(straight)), wave);
            var fast = new CombatContext(BoardWith(new UnitInstance(straight)), wave, null, new HouseRule(new[] { Card("straight_table") }, table));
            TestAssets.Run(classic, 10f);
            TestAssets.Run(fast, 10f);
            Assert.AreEqual(1f + Card("straight_table").Value, fast.TotalDamage / classic.TotalDamage, 0.08f);

            // 적까지 거리보다 조금 짧은 사거리의 유닛은 플러시 테이블을 받아야 닿음
            var probe = new CombatContext(new GridBoard(), wave);
            probe.Tick(0.1f);
            float distance = UnityEngine.Vector2.Distance(GridBoard.SlotToLocalPosition(7), probe.Enemies[0].Position);
            UnitDefinition flush = assets.Unit(1f, range: distance - 0.05f, id: "flush");
            HandUnitTable flushTable = TableOf(new[] { (HandCategory.Flush, flush) });
            var near = new CombatContext(BoardWith(new UnitInstance(flush)), wave);
            var far = new CombatContext(BoardWith(new UnitInstance(flush)), wave, null, new HouseRule(new[] { Card("flush_table") }, flushTable));
            near.Tick(0.1f);
            far.Tick(0.1f);
            Assert.AreEqual(0f, near.TotalDamage);
            Assert.Greater(far.TotalDamage, 0f);

            UnitDefinition splash = assets.Unit(1f, range: 100f, pattern: AttackPattern.Splash, splashRadius: 1f);
            var blast = new CombatContext(BoardWith(new UnitInstance(splash)), wave, null, RuleOf(Card("big_pot")));
            blast.Tick(0.1f);
            Assert.AreEqual(1f + Card("big_pot").Value, blast.RecentSplashes[0].Radius, 0.0001f);
        }

        [Test]
        public void 스웜_나이트는_보스가_아닌_적만_바꾸고_고른_횟수만큼_모든_적의_체력이_오른다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 10), (Boss(1000f), 1));

            var combat = new CombatContext(new GridBoard(), wave, null, RuleOf(Card("swarm_night"), Card("joker_tip")));
            var pending = combat.PendingEnemies().ToList();

            HouseCard swarm = Card("swarm_night");
            int count = UnityEngine.Mathf.RoundToInt(10 * (1f + swarm.Penalty));
            float scale = 1f + HouseRule.EnemyHpBonusFor(2);
            Assert.AreEqual(count, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.AreEqual(count + 1, combat.TotalEnemies, "남은 적 표시의 전체 수도 늘어난 수로 센다");
            Assert.IsTrue(pending.Where(p => p.enemy.Type != EnemyType.Boss).All(p => System.Math.Abs(p.hp - 100f * (1f + swarm.Value) * scale) < 0.01f));
            Assert.AreEqual(1000f * scale, pending.Single(p => p.enemy.Type == EnemyType.Boss).hp, 0.01f);
        }

        // rule을 적용해 unit이 적 하나를 shots번 때린 피해 (적은 체력이 커서 죽지 않음)
        float DamageAfter(UnitInstance unit, HouseRule rule, EnemyDefinition enemy, int shots, HouseMoment moment = default)
        {
            var combat = new CombatContext(BoardWith(unit), WaveOf(21, 0, 100f, (enemy, 1)), null, rule, moment);
            while (combat.ShotCountOf(unit) < shots)
            {
                combat.Tick(0.05f);
            }

            return combat.TotalDamage;
        }

        [Test]
        public void 보스와_체력이_많은_적과_다섯_번째_공격에는_피해를_더_준다()
        {
            var unit = new UnitInstance(assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi));
            EnemyDefinition normal = assets.Enemy(10000f, 0f);

            HouseRule bounty = RuleOf(Card("bounty_hunter"));
            Assert.AreEqual(10f * (1f + Card("bounty_hunter").Value), DamageAfter(unit, bounty, Boss(10000f), 1), 0.01f);
            Assert.AreEqual(10f, DamageAfter(unit, bounty, normal, 1), 0.01f, "보스가 아닌 적");

            // 보정 뒤 체력이 약 33이라 두 번째 발부터는 남은 체력이 80% 아래임
            HouseRule opening = RuleOf(Card("opening_bet"));
            Assert.AreEqual(10f * (1f + Card("opening_bet").Value) + 10f, DamageAfter(unit, opening, assets.Enemy(32f, 0f), 2), 0.01f);

            HouseRule river = RuleOf(Card("river"));
            Assert.AreEqual(40f, DamageAfter(unit, river, normal, 4), 0.01f);
            Assert.AreEqual(50f + 10f * Card("river").Value, DamageAfter(unit, river, normal, 5), 0.01f);
        }

        [Test]
        public void 제한_시간은_한도_안에서_바뀌고_전투가_그_시간에_끝난다()
        {
            WaveDefinition wave = WaveOf(21, 0, 20f, (assets.Enemy(100f, 0f), 1));
            Assert.AreEqual(26f, HouseRule.TimeLimitOf(wave, RuleOf(Cards("time_bank", 13))), 0.0001f);
            Assert.AreEqual(20f, HouseRule.TimeLimitOf(wave, null), 0.0001f);

            var combat = new CombatContext(new GridBoard(), wave, null, RuleOf(Cards("speed_table", 9)));
            Assert.AreEqual(15f, combat.TimeLimit, 0.0001f);
            TestAssets.Run(combat, 14.5f);
            Assert.AreEqual(CombatOutcome.InProgress, combat.Outcome);
            TestAssets.Run(combat, 1f);
            Assert.AreEqual(CombatOutcome.TimedOut, combat.Outcome);
        }

        [Test]
        public void 테이블_메이트는_상하좌우에_같은_계열이_있어야_하고_줄이_바뀌면_이웃이_아니다()
        {
            UnitDefinition pair = assets.Unit(10f, id: "pair");
            UnitDefinition two = assets.Unit(10f, id: "two");
            UnitDefinition flush = assets.Unit(10f, id: "flush");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.TwoPair, two), (HandCategory.Flush, flush) });
            var rule = new HouseRule(new[] { Card("table_mate") }, table);
            float value = Card("table_mate").Value;

            // 4번은 첫 줄 오른쪽 끝, 5번은 둘째 줄 왼쪽 끝
            var board = new GridBoard();
            board.TryPlace(4, new UnitInstance(pair));
            board.TryPlace(5, new UnitInstance(two));
            Assert.AreEqual(0f, rule.MateBonusOf(pair, board.Slots, 4), 0.0001f, "줄이 다름");
            Assert.AreEqual(value, rule.MateBonusOf(pair, board.Slots, 0), 0.0001f, "아래 칸");
            Assert.AreEqual(value, rule.MateBonusOf(pair, board.Slots, 6), 0.0001f, "왼쪽 칸");
            Assert.AreEqual(value, rule.MateBonusOf(pair, board.Slots, 10), 0.0001f, "위 칸");
            Assert.AreEqual(value, rule.MateBonusOf(pair, board.Slots, 3), 0.0001f, "오른쪽 칸");
            Assert.AreEqual(0f, rule.MateBonusOf(flush, board.Slots, 6), 0.0001f, "다른 계열");
            Assert.AreEqual(0f, rule.MateBonusOf(pair, board.Slots, -1), 0.0001f, "놓기 전");
        }

        [Test]
        public void 믹스_게임은_종류_수만큼_강해지고_조건_효과가_전투_피해에_더해진다()
        {
            UnitDefinition first = assets.Unit(10f, range: 100f, id: "first");
            UnitDefinition second = assets.Unit(10f, range: 0f, id: "second");
            var board = new GridBoard();
            var shooter = new UnitInstance(first);
            board.TryPlace(7, shooter);
            board.TryPlace(0, new UnitInstance(second));
            board.TryPlace(1, new UnitInstance(second).Promoted());

            HouseRule rule = RuleOf(Card("mixed_game"), Card("stand_pat"));
            Assert.AreEqual(2f * Card("mixed_game").Value, rule.KindBonusOf(board.Slots), 0.0001f, "랭크가 달라도 한 종류");

            WaveDefinition wave = WaveOf(21, 0, 100f, (assets.Enemy(10000f, 0f), 1));
            float DamageIn(HouseMoment moment)
            {
                var combat = new CombatContext(board, wave, null, rule, moment);
                while (combat.ShotCountOf(shooter) < 1)
                {
                    combat.Tick(0.05f);
                }

                return combat.DamageOf(shooter);
            }

            float kinds = 2f * Card("mixed_game").Value;
            Assert.AreEqual(10f * (1f + kinds), DamageIn(new HouseMoment(HandCategory.OnePair, 5, 20)), 0.01f);
            Assert.AreEqual(10f * (1f + kinds + Card("stand_pat").Value), DamageIn(new HouseMoment(HandCategory.OnePair, 1, 20)), 0.01f);
        }

        [Test]
        public void 신화_카드는_이미_골랐으면_나오지_않고_한_등급_아래_카드가_대신_나온다()
        {
            HouseCard[] mythics = HouseCard.All.Where(card => card.Grade == HouseGrade.Mythic).ToArray();
            HouseRule all = RuleOf(mythics);
            HouseRule one = RuleOf(mythics[0]);
            bool Offered(HouseRule rule, HouseCard card) => Enumerable.Range(1, 1000).Any(seed => HouseCard.Offer(seed, 0, 60, rule).Contains(card));

            Assert.IsTrue(Offered(null, mythics[0]));
            Assert.IsFalse(Offered(one, mythics[0]));
            Assert.IsTrue(Offered(one, mythics[1]));
            Assert.IsFalse(mythics.Any(card => Offered(all, card)));
        }

        [Test]
        public void 와일드_테이블은_다른_계열의_효과를_비율만큼_주고_자기_계열은_그대로다()
        {
            UnitDefinition pair = assets.Unit(10f, pattern: AttackPattern.Multi, id: "pair");
            UnitDefinition high = assets.Unit(10f, pattern: AttackPattern.Multi, id: "high");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.HighCard, high) });
            var rule = new HouseRule(new[] { Card("wild_table"), Card("pair_table"), Card("set_table"), Card("straight_table"), Card("flush_table"), Card("hot_hand"), Card("table_mate") }, table);
            float share = Card("wild_table").Value;

            // 와일드 테이블로 효과만 받는 유닛은 기수에 세지 않음 (세트 계열은 0기)
            var crowd = new GridBoard();
            crowd.TryPlace(0, new UnitInstance(pair));
            crowd.TryPlace(1, new UnitInstance(high));
            Assert.AreEqual(Card("pair_table").Value, rule.CrowdBonusOf(pair, crowd.Slots), 0.0001f);
            Assert.AreEqual(Card("pair_table").Value * share, rule.CrowdBonusOf(high, crowd.Slots), 0.0001f);
            Assert.AreEqual(1f + Card("straight_table").Value * share, rule.RateOf(pair), 0.0001f);
            Assert.AreEqual(pair.Range + Card("flush_table").Value * share, rule.RangeOf(pair), 0.0001f);

            float Hot(HandCategory hand) => rule.MomentBonusOf(pair, new HouseMoment(hand, 5, 20));
            Assert.AreEqual(Card("hot_hand").Value, Hot(HandCategory.TwoPair), 0.0001f);
            Assert.AreEqual(Card("hot_hand").Value * share, Hot(HandCategory.Flush), 0.0001f);
            Assert.AreEqual(0f, Hot(HandCategory.HighCard), 0.0001f, "하이카드는 계열이 없음");

            var board = new GridBoard();
            board.TryPlace(1, new UnitInstance(pair));
            Assert.AreEqual(Card("table_mate").Value, rule.MateBonusOf(pair, board.Slots, 0), 0.0001f);
            Assert.AreEqual(Card("table_mate").Value * share, rule.MateBonusOf(high, board.Slots, 0), 0.0001f);
        }

        [Test]
        public void 폴드는_체력이_기준_이하로_남은_적을_바로_처치하고_보스에는_듣지_않는다()
        {
            HouseRule rule = RuleOf(Card("fold"));
            float hp = 100f * (1f + rule.EnemyHpBonus);
            float limit = hp * Card("fold").Value;

            float DamageBy(float power, EnemyDefinition enemy) => DamageAfter(new UnitInstance(assets.Unit(power, range: 100f)), rule, enemy, 1);

            Assert.AreEqual(hp, DamageBy(hp - limit + 0.1f, assets.Enemy(100f, 0f)), 0.01f, "남은 체력까지 피해로 셈");
            Assert.AreEqual(hp - limit - 0.1f, DamageBy(hp - limit - 0.1f, assets.Enemy(100f, 0f)), 0.01f, "기준보다 많이 남음");
            Assert.AreEqual(hp - limit + 0.1f, DamageBy(hp - limit + 0.1f, Boss(100f)), 0.01f, "보스");
        }

        // hand로 확정하고 나머지 조건은 채우지 않은 순간
        static HouseMoment MomentOf(HandCategory hand, bool lifeFull = false, int jokers = 0, int streak = 0) => new HouseMoment(hand, 5, 20, lifeFull, jokers, streak);

        [Test]
        public void 라이프를_내는_카드는_내고도_라이프가_남을_때만_나오고_인슈어런스가_절반으로_줄인다()
        {
            bool Offered(string id, int life, HouseRule rule = null) => Enumerable.Range(1, 3000).Any(seed => HouseCard.Offer(seed, 0, 60, rule, life, 20).Contains(Card(id)));
            HouseRule insured = RuleOf(Card("insurance"));

            Assert.IsFalse(Offered("marker", 5));
            Assert.IsTrue(Offered("marker", 6));
            Assert.IsFalse(Offered("loose_call", 2));
            Assert.IsTrue(Offered("loose_call", 3));
            Assert.AreEqual(-2f, HouseRule.PenaltyOf(insured, Card("marker")), 0.0001f, "5의 절반을 이로운 쪽으로 올림");
            Assert.IsTrue(Offered("marker", 3, insured));

            // 먼저 고른 카드의 페널티도 줄고, 이로운 값은 그대로임
            HouseRule rule = RuleOf(Card("no_change"), Card("no_change"), Card("glass_cannon"), Card("insurance"));
            Assert.AreEqual(4, rule.ExchangeLimit);
            Assert.AreEqual(Card("glass_cannon").Penalty / 2f, rule.Sum(HouseStat.AllRange), 0.0001f);
            Assert.AreEqual(Card("glass_cannon").Value, rule.Sum(HouseStat.AllPower), 0.0001f);
            Assert.AreEqual(5, RuleOf(Card("no_change"), Card("insurance")).ExchangeLimit);
        }

        [Test]
        public void 블러프와_딥_스택과_조커_뱅크와_러시는_조건만큼만_강하게_한다()
        {
            UnitDefinition unit = assets.Unit(10f);
            float Bonus(string id, HouseMoment moment) => RuleOf(Card(id)).MomentBonusOf(unit, moment);

            Assert.AreEqual(Card("bluff").Value, Bonus("bluff", MomentOf(HandCategory.OnePair)), 0.0001f);
            Assert.AreEqual(0f, Bonus("bluff", MomentOf(HandCategory.TwoPair)), 0.0001f);
            Assert.AreEqual(0f, Bonus("bluff", new HouseMoment(null, 0, 20)), 0.0001f, "확정 전");
            Assert.AreEqual(Card("deep_stack").Value, Bonus("deep_stack", MomentOf(HandCategory.Flush, true)), 0.0001f);
            Assert.AreEqual(0f, Bonus("deep_stack", MomentOf(HandCategory.Flush)), 0.0001f);
            HouseRule bank = RuleOf(Card("joker_bank"));
            Assert.AreEqual(1f + Card("joker_bank").Value * 3f, bank.MomentScaleOf(MomentOf(HandCategory.Flush, jokers: 3)), 0.0001f);
            Assert.AreEqual(1f + Card("joker_bank").Value * 10f, bank.MomentScaleOf(MomentOf(HandCategory.Flush, jokers: 40)), 0.0001f, "한도");
            Assert.AreEqual(Card("rush").Value * 15f, Bonus("rush", MomentOf(HandCategory.Flush, streak: 40)), 0.0001f, "한도");
        }

        [Test]
        public void 헤즈업과_버튼과_숏_핸디드는_보드_배치를_본다()
        {
            UnitDefinition unit = assets.Unit(10f, id: "same");
            UnitDefinition other = assets.Unit(10f, id: "other");
            var board = new GridBoard();
            board.TryPlace(0, new UnitInstance(unit));
            board.TryPlace(1, new UnitInstance(other));
            board.TryPlace(12, new UnitInstance(unit));

            HouseRule alone = RuleOf(Card("heads_up"));
            Assert.AreEqual(0f, alone.IsolatedScaleOf(board.Slots, 0), 0.0001f, "오른쪽에 유닛");
            Assert.AreEqual(Card("heads_up").Value, alone.IsolatedScaleOf(board.Slots, 12), 0.0001f);
            Assert.AreEqual(0f, alone.IsolatedScaleOf(board.Slots, -1), 0.0001f, "놓기 전");

            HouseRule corner = RuleOf(Card("button"));
            CollectionAssert.AreEqual(new[] { 0, 4, 10, 14 }, Enumerable.Range(-1, GridBoard.SlotCount + 1).Where(slot => corner.CornerRateOf(slot) > 0f));

            Assert.AreEqual(Card("short_handed").Value * 12f, RuleOf(Card("short_handed")).EmptyBonusOf(board.Slots), 0.0001f);
        }

        [Test]
        public void 스틸은_첫_10초에만_빨라지고_라스트_콜은_마지막_10초에만_강해진다()
        {
            var unit = new UnitInstance(assets.Unit(10f, attacksPerSecond: 1f, range: 100f, pattern: AttackPattern.Multi));
            WaveDefinition wave = WaveOf(21, 0, 30f, (assets.Enemy(100000f, 0f), 1));

            var steal = new CombatContext(BoardWith(unit), wave, null, RuleOf(Card("steal")));
            steal.Tick(9.9f);
            Assert.AreEqual(1f + Card("steal").Value, steal.RateOf(unit, 7), 0.0001f);
            steal.Tick(0.2f);
            Assert.AreEqual(1f, steal.RateOf(unit, 7), 0.0001f);

            var last = new CombatContext(BoardWith(unit), wave, null, RuleOf(Card("last_call")));
            last.Tick(19.8f);
            Assert.AreEqual(10f, last.TotalDamage, 0.01f);
            last.Tick(1f);
            Assert.AreEqual(20f + 10f * Card("last_call").Value, last.TotalDamage, 0.01f);
        }

        [Test]
        public void 더블_탭은_네_번째_공격마다_한_번_더_쏘고_발사_횟수는_그대로_센다()
        {
            var unit = new UnitInstance(assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi));
            HouseRule rule = RuleOf(Card("double_tap"));

            Assert.AreEqual(30f, DamageAfter(unit, rule, assets.Enemy(10000f, 0f), 3), 0.01f);
            Assert.AreEqual(50f, DamageAfter(unit, rule, assets.Enemy(10000f, 0f), 4), 0.01f);
            Assert.AreEqual(100f, DamageAfter(unit, rule, assets.Enemy(10000f, 0f), 8), 0.01f);
        }

        [Test]
        public void 오버킬은_남은_피해를_없어질_때까지_다음_적에게_넘긴다()
        {
            HouseRule rule = RuleOf(Card("overkill"));
            float hp = 10f * (1f + rule.EnemyHpBonus);
            float DamageWith(HouseRule used, float power)
            {
                var combat = new CombatContext(BoardWith(new UnitInstance(assets.Unit(power, range: 100f))), WaveOf(21, 0, 100f, (assets.Enemy(10f, 0f), 4)), null, used);
                combat.Tick(0.7f);
                return combat.TotalDamage;
            }

            Assert.AreEqual(hp * 2.5f, DamageWith(rule, hp * 2.5f), 0.01f);
            Assert.AreEqual(hp * 4f, DamageWith(rule, hp * 9f), 0.01f, "남은 적이 없으면 사라짐");
            Assert.AreEqual(hp, DamageWith(RuleOf(Card("joker_tip")), hp * 2.5f), 0.01f, "카드가 없으면 한 마리만");
        }

        [Test]
        public void 교체_장수가_줄면_그만큼만_바꿀_수_있고_저장한_기록도_같은_장수로_재현된다()
        {
            int limit = RuleOf(Cards("no_change", 2)).ExchangeLimit;
            var round = new RoundContext(5, limit);
            round.Draw();
            Assert.AreEqual(3, round.ExchangeableCount);

            round.Exchange(new[] { 0, 1 });
            Assert.AreEqual(1, round.ExchangeableCount);
            Assert.Throws<System.InvalidOperationException>(() => round.Exchange(new[] { 2, 3 }));
            round.Exchange(new[] { 2 });
            Assert.AreEqual(0, round.ExchangeableCount);

            CollectionAssert.AreEqual(round.Hand, RoundContext.Replay(5, round.Actions, limit).Hand);
        }

        [Test]
        public void 언더_더_건은_교체를_한_번으로_줄이고_인슈어런스가_있으면_두_번이다()
        {
            Assert.AreEqual(int.MaxValue, RuleOf(Card("joker_tip")).ExchangeTurns);
            Assert.AreEqual(2, RuleOf(Card("under_the_gun"), Card("insurance")).ExchangeTurns);

            int turns = RuleOf(Card("under_the_gun")).ExchangeTurns;
            var round = new RoundContext(5, exchangeTurns: turns);
            round.Draw();
            round.Exchange(new[] { 0, 1, 2 });
            Assert.AreEqual(0, round.ExchangeableCount);
            Assert.Throws<System.InvalidOperationException>(() => round.Exchange(new[] { 3 }));

            CollectionAssert.AreEqual(round.Hand, RoundContext.Replay(5, round.Actions, exchangeTurns: turns).Hand);
        }

        [Test]
        public void 더블_스택은_뒤에_고른_일반과_희귀_카드의_이로운_값만_2배로_한다()
        {
            HouseRule rule = RuleOf(Card("house_edge"), Card("double_stack"), Card("house_edge"), Card("late_position"), Card("river"));

            Assert.AreEqual(Card("house_edge").Value * 3f, rule.Sum(HouseStat.AllPower), 0.0001f, "먼저 고른 카드는 그대로");
            Assert.AreEqual(Card("late_position").Value * 2f, rule.Sum(HouseStat.AllRange), 0.0001f);
            Assert.AreEqual(Card("late_position").Penalty, rule.Sum(HouseStat.AllRate), 0.0001f, "페널티는 그대로");
            Assert.AreEqual(Card("river").Value, rule.Sum(HouseStat.RiverPower), 0.0001f, "영웅은 그대로");
        }

        [Test]
        public void 손패와_웨이브_기록에_따른_효과는_조건을_채워야_받는다()
        {
            UnitDefinition unit = assets.Unit(10f);
            void Check(string id, HouseMoment on, HouseMoment off)
            {
                Assert.AreEqual(Card(id).Value, RuleOf(Card(id)).MomentBonusOf(unit, on), 0.0001f, id);
                Assert.AreEqual(0f, RuleOf(Card(id)).MomentBonusOf(unit, off), 0.0001f, id);
            }

            var plain = new HouseMoment(HandCategory.Flush, 4, 20);
            Check("tilt", new HouseMoment(HandCategory.Flush, 4, 20, lostLastWave: true), plain);
            Check("cold_call", new HouseMoment(HandCategory.Flush, 5, 20), plain);
            Check("wild_draw", new HouseMoment(HandCategory.Flush, 4, 20, usedJoker: true), new HouseMoment(null, 0, 20, usedJoker: true));
            Check("muck", new HouseMoment(HandCategory.Flush, 4, 20, hasRetired: true), plain);
            Check("hot_streak", new HouseMoment(HandCategory.Flush, 4, 20, handStreak: 1), new HouseMoment(null, 0, 20, handStreak: 1));
            Assert.AreEqual(Card("hot_streak").Value * 5f, RuleOf(Card("hot_streak")).MomentBonusOf(unit, new HouseMoment(HandCategory.Flush, 4, 20, handStreak: 9)), 0.0001f, "한도");
        }

        [Test]
        public void 남은_적_수와_첫_타격과_웨이브_초반을_보는_효과가_전투에_적용된다()
        {
            var unit = new UnitInstance(assets.Unit(10f, range: 100f));
            float FirstHit(HouseRule rule, int enemies)
            {
                var combat = new CombatContext(BoardWith(unit), WaveOf(21, 0, 100f, (assets.Enemy(10000f, 0f), enemies)), null, rule);
                combat.Tick(0.05f);
                return combat.TotalDamage;
            }

            Assert.AreEqual(10f * (1f + Card("dead_money").Value), FirstHit(RuleOf(Card("dead_money")), 5), 0.01f);
            Assert.AreEqual(10f, FirstHit(RuleOf(Card("dead_money")), 6), 0.01f, "아직 안 나온 적도 셈");
            Assert.AreEqual(20f + 10f * Card("overbet").Value, DamageAfter(unit, RuleOf(Card("overbet")), assets.Enemy(10000f, 0f), 2), 0.01f, "두 번째 공격은 그대로");

            var cooler = new CombatContext(BoardWith(unit), WaveOf(21, 0, 100f, (assets.Enemy(10000f, 0f), 1)), null, RuleOf(Card("cooler")));
            cooler.Tick(9.9f);
            Assert.AreEqual(10f * (1f + Card("cooler").Value), cooler.TotalDamage, 0.01f);
            cooler.Tick(1f);
            Assert.AreEqual(20f + 10f * Card("cooler").Value, cooler.TotalDamage, 0.01f, "10초 뒤");
        }

        [Test]
        public void 히어로_콜은_이번_손패로_소환한_유닛에만_듣고_합친_결과가_이어받는다()
        {
            var board = new GridBoard();
            UnitDefinition unit = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi);
            board.TryPlace(7, new UnitInstance(unit));
            board.TryPlace(8, new UnitInstance(unit));
            HouseRule rule = RuleOf(Card("hero_call"));
            float FirstHit()
            {
                var combat = new CombatContext(board, WaveOf(21, 0, 100f, (assets.Enemy(10000f, 0f), 1)), null, rule);
                combat.Tick(0.05f);
                return combat.TotalDamage;
            }

            Assert.AreEqual(20f, FirstHit(), 0.01f);
            board.MarkSummoned(7);
            Assert.AreEqual(10f + 10f * rule.HeroScale, FirstHit(), 0.01f);
            board.TryMergeSlots(7, 8);
            Assert.AreEqual(board[8].AttackPower * rule.HeroScale, FirstHit(), 0.01f, "합친 유닛");
            board.ClearSummoned();
            Assert.AreEqual(board[8].AttackPower, FirstHit(), 0.01f, "다음 손패");
        }

        [Test]
        public void 풀_링과_스퀴즈는_같은_가로줄만_본다()
        {
            var board = new GridBoard();
            for (int slot = 4; slot < 10; slot++)
            {
                board.TryPlace(slot, new UnitInstance(assets.Unit(10f)));
            }

            HouseRule ring = RuleOf(Card("full_ring"));
            HouseRule squeeze = RuleOf(Card("squeeze"));
            IEnumerable<int> On(System.Func<int, float> bonus) => Enumerable.Range(-1, GridBoard.SlotCount + 1).Where(slot => bonus(slot) > 0f);
            CollectionAssert.AreEqual(new[] { 5, 6, 7, 8, 9 }, On(slot => ring.FullRingRateOf(board.Slots, slot)));
            CollectionAssert.AreEqual(new[] { 6, 7, 8 }, On(slot => squeeze.SqueezeBonusOf(board.Slots, slot)));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, On(slot => RuleOf(Card("early_position")).TopRowBonusOf(slot)));
        }

        [Test]
        public void 라이트_콜과_언더독은_보드에_모은_수만큼_강해진다()
        {
            UnitDefinition high = assets.Unit(10f);
            UnitDefinition pair = assets.Unit(10f);
            HandUnitTable table = TableOf(new[] { (HandCategory.HighCard, high), (HandCategory.OnePair, pair) });
            var board = new GridBoard();
            board.TryPlace(0, new UnitInstance(high));
            board.TryPlace(1, new UnitInstance(high));
            board.TryPlace(2, new UnitInstance(pair));

            var call = new HouseRule(new[] { Card("light_call") }, table);
            Assert.AreEqual(Card("light_call").Value * 2f, call.BoardBonusOf(high, board.Slots, 0), 0.0001f);
            Assert.AreEqual(0f, call.BoardBonusOf(pair, board.Slots, 2), 0.0001f);
            var underdog = new HouseRule(new[] { Card("underdog") }, table);
            Assert.AreEqual(Card("underdog").Value * 3f, underdog.BoardBonusOf(pair, board.Slots, 2), 0.0001f);

            Assert.AreSame(Card("ante"), Card("second_barrel"), "예전 저장");
        }

        [Test]
        public void 앤티는_일반_등급_유닛을_소환한_웨이브마다_쌓이고_일반_등급_유닛만_받는다()
        {
            UnitDefinition common = assets.Unit(10f);
            UnitDefinition epic = UnitOf(UnitRarity.Epic);
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, common), (HandCategory.FourOfAKind, epic) });
            var rule = new HouseRule(Cards("ante", 2), table);
            float step = Card("ante").Value * 2f;
            var stage = new StageContext(AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset"));
            void Play(HandCategory hand, CombatOutcome outcome)
            {
                stage.RecordHand(hand);
                stage.ApplyResult(outcome, 1, 0);
                stage.ApplyHouseResult(rule, outcome, 0);
            }

            Play(HandCategory.OnePair, CombatOutcome.Cleared);
            Assert.AreEqual(step, stage.AntePower, 0.0001f);
            Play(HandCategory.FourOfAKind, CombatOutcome.Cleared);
            Assert.AreEqual(step, stage.AntePower, 0.0001f, "영웅 유닛");
            Play(HandCategory.OnePair, CombatOutcome.TimedOut);
            Assert.AreEqual(step * 2f, stage.AntePower, 0.0001f, "막지 못해도 쌓임");

            HouseMoment moment = HouseMoment.Of(stage, HandCategory.OnePair, 5, false);
            Assert.AreEqual(step * 2f, rule.MomentBonusOf(common, moment), 0.0001f);
            Assert.AreEqual(0f, rule.MomentBonusOf(epic, moment), 0.0001f);
        }

        [Test]
        public void 코어는_조건에_맞는_유닛의_최종_공격력에_곱하고_한_번만_나온다()
        {
            UnitDefinition pair = UnitOf(UnitRarity.Common), triple = UnitOf(UnitRarity.Epic);
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.ThreeOfAKind, triple) });
            var rule = new HouseRule(new[] { Card("pocket_pair"), Card("trips"), Card("upset"), Card("trips"), Card("connector"), Card("heads_up"), Card("monotone"), Card("chip_and_a_chair"), Card("joker_bank") }, table);
            float pocket = 1f + Card("pocket_pair").Value, trips = 1f + Card("trips").Value, upset = 1f + Card("upset").Value;
            var board = new GridBoard();
            void Add(int slot, UnitDefinition unit) => board.TryPlace(slot, new UnitInstance(unit));

            Add(0, pair);
            float alone = 1f + Card("heads_up").Value;
            Assert.AreEqual(upset * alone, rule.CoreScaleOf(pair, board.Slots, 0), 0.0001f, "1기");
            Add(1, pair);
            Assert.AreEqual(upset * pocket, rule.CoreScaleOf(pair, board.Slots, 0), 0.0001f, "2기");
            Add(2, pair);
            Assert.AreEqual(upset, rule.CoreScaleOf(pair, board.Slots, 0), 0.0001f, "3기면 페어도 아니고 세트 계열도 아님");

            Add(5, triple);
            Add(6, triple);
            Assert.AreEqual(1f, rule.CoreScaleOf(triple, board.Slots, 5), 0.0001f);
            Add(7, triple);
            Assert.AreEqual(trips, rule.CoreScaleOf(triple, board.Slots, 5), 0.0001f, "두 장을 골라도 한 장 값");

            foreach (string id in new[] { "pocket_pair", "trips", "upset", "connector", "heads_up", "monotone", "chip_and_a_chair", "joker_bank" })
            {
                Assert.IsTrue(HouseCard.CanPick(Card(id), null, 20, 20, true), id);
                Assert.IsFalse(HouseCard.CanPick(Card(id), rule, 20, 20, true), id);
            }

            // 더하는 효과를 모두 더한 뒤에 곱함
            var fightRule = new HouseRule(new[] { Card("upset"), Card("house_edge") }, table);
            UnitDefinition hitter = UnitOf(UnitRarity.Common, 100f);
            Assert.AreEqual(10f * (1f + Card("house_edge").Value) * upset,
                DamageAfter(new UnitInstance(hitter), fightRule, assets.Enemy(1000000f, 0f), 1), 0.01f);
        }

        [Test]
        public void 커넥터는_가로로_이어진_스트레이트_계열만_세고_한_줄을_다_이으면_커진다()
        {
            UnitDefinition straight = UnitOf(UnitRarity.Epic), flush = UnitOf(UnitRarity.Epic);
            HandUnitTable table = TableOf(new[] { (HandCategory.Straight, straight), (HandCategory.Flush, flush) });
            var rule = new HouseRule(new[] { Card("connector"), Card("wild_table") }, table);
            float value = Card("connector").Value;
            var board = new GridBoard();
            float At(int slot) => rule.ConnectorScaleOf(board[slot].Definition, board.Slots, slot);

            // 첫째 줄 끝의 두 기와 둘째 줄 앞의 한 기는 이어지지 않음
            foreach (int slot in new[] { 3, 4, 5 }) board.TryPlace(slot, new UnitInstance(straight));
            Assert.AreEqual(0f, At(4), 0.0001f);
            Assert.AreEqual(0f, At(5), 0.0001f);

            board.TryPlace(2, new UnitInstance(straight));
            Assert.AreEqual(value, At(2), 0.0001f, "끝");
            Assert.AreEqual(value, At(3), 0.0001f, "가운데");

            // 다른 계열이 끼면 끊기고, 와일드 테이블이 있어도 이어 주지 않음
            board.TryPlace(1, new UnitInstance(flush));
            board.TryPlace(0, new UnitInstance(straight));
            Assert.AreEqual(0f, At(0), 0.0001f);
            Assert.AreEqual(0f, At(1), 0.0001f);
            Assert.AreEqual(value, At(4), 0.0001f);

            // 아직 놓지 않은 유닛을 그 칸에 두었을 때의 값
            Assert.AreEqual(value * HouseRule.ConnectorFullRate, rule.ConnectorScaleOf(straight, board.Slots, 1), 0.0001f);
            Assert.AreEqual(0f, rule.ConnectorScaleOf(straight, board.Slots, -1), 0.0001f);
            Assert.IsTrue(rule.HasSpotEffect(straight, board.Slots, 1));
            Assert.IsFalse(rule.HasSpotEffect(flush, board.Slots, 1));
        }

        [Test]
        public void 칩_앤_어_체어는_시작_라이프보다_줄어든_만큼_모든_유닛을_강하게_한다()
        {
            var stage = new StageContext(AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset"));
            HouseRule rule = RuleOf(Card("chip_and_a_chair"));
            float value = Card("chip_and_a_chair").Value;
            float Scale() => rule.MomentScaleOf(HouseMoment.Of(stage, HandCategory.OnePair, 5, false));

            Assert.AreEqual(1f, Scale(), 0.0001f);
            stage.AddLife(-4);
            Assert.AreEqual(1f + value * 4f, Scale(), 0.0001f);
            stage.SetMaxLifeBonus(-15);
            Assert.AreEqual(1f + value * (stage.StartingLife - 5), Scale(), 0.0001f, "최대 라이프가 줄어도 시작 라이프부터 셈");

            var moment = new HouseMoment(HandCategory.OnePair, 5, 10, lostLife: 10);
            Assert.AreEqual(10f * (1f + value * 10f),
                DamageAfter(new UnitInstance(UnitOf(UnitRarity.Common, 100f)), rule, assets.Enemy(1000000f, 0f), 1, moment), 0.01f);
        }

        [Test]
        public void 모노톤은_플러시_계열에_맞은_적이_잠시_모두에게_피해를_더_받게_한다()
        {
            UnitDefinition flush = assets.Unit(10f, attacksPerSecond: 0.1f, range: 100f, id: "flush"), other = assets.Unit(10f, range: 100f);
            HandUnitTable table = TableOf(new[] { (HandCategory.Flush, flush), (HandCategory.OnePair, other) });
            var rule = new HouseRule(new[] { Card("monotone"), Card("wild_table") }, table);
            Assert.IsTrue(rule.LeavesMark(flush));
            Assert.IsFalse(rule.LeavesMark(other), "와일드 테이블로 효과만 받는 유닛");

            // 플러시 유닛은 시작할 때 한 번만 쏘고, 다른 유닛은 1초마다 쏨
            var board = new GridBoard();
            var hitter = new UnitInstance(other);
            board.TryPlace(0, new UnitInstance(flush));
            board.TryPlace(1, hitter);
            WaveDefinition wave = WaveOf(21, 0, 100f, (assets.Enemy(1000000f, 0f), 1));
            var combat = new CombatContext(board, wave, null, rule);
            float last = 0f;
            var shots = new System.Collections.Generic.List<float>();
            for (int i = 0; i < 30 * 5; i++)
            {
                combat.Tick(1f / 30f);
                float dealt = combat.DamageOf(hitter);
                if (dealt > last)
                {
                    shots.Add(dealt - last);
                }

                last = dealt;
            }

            Assert.GreaterOrEqual(shots.Count, 4);
            Assert.AreEqual(10f * rule.MarkScale, shots[0], 0.05f, "플러시가 먼저 맞힌 뒤");
            Assert.AreEqual(10f, shots[shots.Count - 1], 0.05f, "표식이 사라진 뒤");
            Assert.AreEqual(10f, combat.DamageOf(board[0]), 0.05f, "표식을 남긴 그 공격은 그대로");
        }

        [Test]
        public void 한_번만_고를_수_있다는_안내는_실제로_다시_못_고르는_카드에만_붙는다()
        {
            foreach (HouseCard card in HouseCard.All)
            {
                Assert.AreEqual(HouseCard.CanPick(card, RuleOf(card), 15, 20, true) == false, HouseCard.IsOnce(card, null), card.Id);
            }

            HouseRule insured = RuleOf(Card("insurance"));
            Assert.IsTrue(HouseCard.IsOnce(Card("under_the_gun"), null));
            Assert.IsFalse(HouseCard.IsOnce(Card("under_the_gun"), insured), "페널티가 절반이라 두 번 고를 수 있음");
        }

        [Test]
        public void 콤프는_보스_웨이브를_클리어할_때만_퇴장_점수를_준다()
        {
            var stage = new StageContext(AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset"));
            HouseRule rule = RuleOf(Card("comp"));
            void Finish(CombatOutcome outcome)
            {
                stage.ApplyResult(outcome, 1, 0);
                stage.ApplyHouseResult(rule, outcome, 0);
            }

            stage.Restore(20, 0, 3);
            Finish(CombatOutcome.Cleared);
            Assert.AreEqual(0, stage.RetirePoints, "4웨이브는 보스가 없음");
            Finish(CombatOutcome.Cleared);
            Assert.AreEqual((int)Card("comp").Value, stage.RetirePoints, "5웨이브 보스");
            stage.Restore(20, 0, 9);
            Finish(CombatOutcome.TimedOut);
            Assert.AreEqual(0, stage.RetirePoints, "10웨이브 시간 초과");
        }

        [Test]
        public void 조건을_채울_수_없는_카드는_후보에_나오지_않는다()
        {
            bool Offered(string id, HouseRule rule, bool canPromote = true)
                => Enumerable.Range(1, 3000).Any(seed => HouseCard.Offer(seed, 0, 60, rule, 20, 20, canPromote).Contains(Card(id)));

            Assert.IsTrue(Offered("cold_call", null));
            Assert.IsFalse(Offered("cold_call", RuleOf(Card("no_change"))));
            Assert.IsTrue(Offered("dealers_choice", null));
            Assert.IsFalse(Offered("dealers_choice", null, false));
            Assert.IsFalse(Offered("vip_comp", RuleOf(Card("vip_comp"))), "한 번만 고름");
            Assert.IsFalse(Offered("rake", RuleOf(Card("rake"))));
        }

        [Test]
        public void 플레이_기록은_후보와_고른_카드와_걸린_시간을_남긴다()
        {
            HouseCard[] offer = { HouseCard.All[3], HouseCard.All[0], HouseCard.All[7] };
            string json = UnityEngine.JsonUtility.ToJson(new RunJournal.HousePickRecord(12, offer, offer[1], 2.5f));
            var record = UnityEngine.JsonUtility.FromJson<RunJournal.HousePickRecord>(json);

            Assert.AreEqual(12, record.wave);
            CollectionAssert.AreEqual(offer.Select(card => card.Id), record.offer);
            Assert.AreEqual(offer[1].Id, record.pick);
            Assert.AreEqual(2.5f, record.seconds);
        }
    }
}
