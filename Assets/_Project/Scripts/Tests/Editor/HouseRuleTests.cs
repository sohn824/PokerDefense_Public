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

        static GridBoard BoardWith(UnitInstance unit)
        {
            var board = new GridBoard();
            board.TryPlace(7, unit);
            return board;
        }

        static HousePick Rare(string id) => new HousePick(id, HouseGrade.Rare);
        static HousePick Mythic(string id) => new HousePick(id, HouseGrade.Mythic);
        static HouseRule RuleOf(params HousePick[] picks) => new HouseRule(picks, null);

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
        public void 카드는_6웨이브부터_5웨이브마다_51웨이브부터_10웨이브마다_모두_14번_고른다()
        {
            Assert.AreEqual(0, HouseRun.PicksDue(5));
            Assert.AreEqual(1, HouseRun.PicksDue(6));
            Assert.AreEqual(1, HouseRun.PicksDue(10));
            Assert.AreEqual(2, HouseRun.PicksDue(11));
            Assert.AreEqual(9, HouseRun.PicksDue(50));
            Assert.AreEqual(10, HouseRun.PicksDue(60));
            Assert.AreEqual(14, HouseRun.PicksDue(100));

            var run = new HouseRun(7, null);
            Assert.IsNull(run.Rule);
            Assert.IsFalse(run.NeedsPick(5));
            Assert.IsTrue(run.NeedsPick(6));
            run.Pick(0);
            Assert.IsFalse(run.NeedsPick(10));
            Assert.IsNotNull(run.Rule);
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
            Assert.Throws<System.ArgumentException>(() => new HouseRun(1, null, new[] { Rare("unknown") }));
        }

        [Test]
        public void 후보_3장은_서로_다른_카드이고_페널티_카드는_한_장까지만_나온다()
        {
            for (int seed = 1; seed <= 2000; seed++)
            {
                HousePick[] offer = HouseCard.Offer(seed, seed % 14, 26);

                Assert.AreEqual(3, offer.Select(p => p.id).Distinct().Count());
                Assert.LessOrEqual(offer.Count(p => HouseCard.Of(p.id).PenaltyStat.HasValue), 1);
            }
        }

        [Test]
        public void 등급은_장마다_따로_뽑고_정해진_확률에_가깝게_나온다()
        {
            // 웨이브 구간마다 희귀·전설·신화 확률
            foreach ((int wave, float rare, float legendary, float mythic) in new[] { (6, 0.75f, 0.22f, 0.03f), (26, 0.5f, 0.38f, 0.12f), (51, 0f, 0.65f, 0.35f) })
            {
                var count = new Dictionary<HouseGrade, int> { { HouseGrade.Rare, 0 }, { HouseGrade.Legendary, 0 }, { HouseGrade.Mythic, 0 } };
                int mixed = 0;
                const int Offers = 4000;

                for (int seed = 1; seed <= Offers; seed++)
                {
                    HousePick[] offer = HouseCard.Offer(seed, 0, wave);
                    foreach (HousePick pick in offer)
                    {
                        count[pick.grade]++;
                    }
                    mixed += offer.Select(p => p.grade).Distinct().Count() > 1 ? 1 : 0;
                }

                float total = Offers * HouseCard.OfferSize;
                Assert.AreEqual(rare, count[HouseGrade.Rare] / total, 0.02f, $"{wave}웨이브 희귀");
                Assert.AreEqual(legendary, count[HouseGrade.Legendary] / total, 0.02f, $"{wave}웨이브 전설");
                Assert.AreEqual(mythic, count[HouseGrade.Mythic] / total, 0.02f, $"{wave}웨이브 신화");
                Assert.Greater(mixed, 0);
            }
        }

        [Test]
        public void 같은_종류의_값은_곱하지_않고_더한다()
        {
            UnitDefinition pair = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, id: "pair");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair) });

            var rule = new HouseRule(new[] { Rare("pair_table"), Mythic("pair_table"), Rare("house_edge") }, table);

            Assert.AreEqual(0.95f, rule.Sum(HouseStat.PairPower), 0.0001f);
            Assert.AreEqual(2.03f, rule.PowerOf(pair), 0.0001f);

            // 첫 발이 실제로 2.03배 피해를 넣음
            var combat = new CombatContext(BoardWith(new UnitInstance(pair)),
                WaveOf(11, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            combat.Tick(0.1f);
            Assert.AreEqual(20.3f, combat.TotalDamage, 0.001f);
        }

        [Test]
        public void 합산_값은_하한과_상한을_넘지_않는다()
        {
            HouseRule low = RuleOf(Enumerable.Repeat(Mythic("splash_the_pot"), 5).ToArray());
            Assert.AreEqual(0.3f, low.PowerOf(assets.Unit(10f)), 0.0001f);
            Assert.AreEqual(8, low.SpreadBonus);

            HouseRule swarm = RuleOf(Enumerable.Repeat(Mythic("swarm_night"), 3).ToArray());
            Assert.AreEqual(2.5f, swarm.EnemyCount, 0.0001f);
            Assert.AreEqual(0.3f * 1.18f, swarm.EnemyHpOf(EnemyType.Normal), 0.0001f);

            Assert.AreEqual(1f, RuleOf(Enumerable.Repeat(Mythic("glass_cannon"), 9).ToArray()).RangeOf(assets.Unit(10f, range: 2f)), 0.0001f);
            Assert.AreEqual(2, RuleOf(Enumerable.Repeat(Mythic("no_change"), 3).ToArray()).ExchangeLimit);

            // 선택 창에 적는 고른 뒤 합계도 같은 상한을 씀
            Assert.AreEqual(8f, HouseRule.SumAfter(low, HouseStat.Spread, 6f), 0.0001f);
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

            var rule = new HouseRule(new[] { Rare("pair_table"), Rare("set_table"), Rare("straight_table") }, table);

            Assert.AreEqual(1.25f, rule.PowerOf(kicker), 0.0001f);
            Assert.AreEqual(1f, rule.RateOf(kicker), 0.0001f);
            Assert.AreEqual(1.25f, rule.PowerOf(allIn), 0.0001f, "페어 재료 효과");
            Assert.AreEqual(1.15f, rule.RateOf(allIn), 0.0001f, "스트레이트 재료 효과");
            Assert.AreEqual(1.15f, rule.PowerOf(triple), 0.0001f, "트리플은 페어가 아니라 세트 계열");
            Assert.AreEqual(1f, rule.PowerOf(high), 0.0001f);
            Assert.AreEqual(1f, rule.PowerOf(plain), 0.0001f);

            // 페어 올인은 페어의 이득과 스트레이트의 페널티를 함께 받음
            Assert.AreEqual(1.3f, new HouseRule(new[] { Rare("pair_all_in") }, table).PowerOf(allIn), 0.0001f);
        }

        [Test]
        public void 실제_조합표의_조합_유닛은_모두_족보_계열이_있다()
        {
            var table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            var rule = new HouseRule(new[] { Rare("pair_table"), Rare("set_table"), Rare("straight_table"), Rare("flush_table") }, table);

            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                UnitDefinition unit = recipe.result;
                Assert.IsTrue(rule.PowerOf(unit) > 1f || rule.RateOf(unit) > 1f || rule.RangeOf(unit) > unit.Range, unit.Id);
            }
        }

        [Test]
        public void 산탄_시즌은_다중_공격_수와_산탄_수를_늘리고_한_적에게_맞는_최대_탄_수는_그대로다()
        {
            HouseRule rule = RuleOf(new HousePick("spread_season", HouseGrade.Legendary));
            UnitDefinition multi = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, multiTargets: 2);
            var spread = new CombatContext(BoardWith(new UnitInstance(multi)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 5)), null, rule);
            spread.Tick(0.1f);
            Assert.AreEqual(4, spread.RecentHits.Count);

            UnitDefinition shotgun = assets.Unit(10f, range: 100f, pattern: AttackPattern.Shotgun);
            var pellets = new CombatContext(BoardWith(new UnitInstance(shotgun)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            pellets.Tick(0.1f);
            Assert.AreEqual(shotgun.PelletCount + 2, pellets.RecentPellets.Count);
            Assert.LessOrEqual(pellets.TotalDamage, 10f * shotgun.MaxPelletsPerTarget + 0.0001f);
        }

        [Test]
        public void 공격_속도와_사거리와_폭발_반경도_전투에_적용된다()
        {
            UnitDefinition straight = assets.Unit(1f, attacksPerSecond: 2f, range: 100f, id: "straight");
            HandUnitTable table = TableOf(new[] { (HandCategory.Straight, straight) });
            WaveDefinition wave = WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 1));
            var classic = new CombatContext(BoardWith(new UnitInstance(straight)), wave);
            var fast = new CombatContext(BoardWith(new UnitInstance(straight)), wave, null, new HouseRule(new[] { Mythic("straight_table") }, table));
            TestAssets.Run(classic, 10f);
            TestAssets.Run(fast, 10f);
            Assert.AreEqual(1.45f, fast.TotalDamage / classic.TotalDamage, 0.08f);

            // 적까지 거리보다 조금 짧은 사거리의 유닛은 플러시 테이블을 받아야 닿음
            var probe = new CombatContext(new GridBoard(), wave);
            probe.Tick(0.1f);
            float distance = UnityEngine.Vector2.Distance(GridBoard.SlotToLocalPosition(7), probe.Enemies[0].Position);
            UnitDefinition flush = assets.Unit(1f, range: distance - 0.2f, id: "flush");
            HandUnitTable flushTable = TableOf(new[] { (HandCategory.Flush, flush) });
            var near = new CombatContext(BoardWith(new UnitInstance(flush)), wave);
            var far = new CombatContext(BoardWith(new UnitInstance(flush)), wave, null, new HouseRule(new[] { Rare("flush_table") }, flushTable));
            near.Tick(0.1f);
            far.Tick(0.1f);
            Assert.AreEqual(0f, near.TotalDamage);
            Assert.Greater(far.TotalDamage, 0f);

            UnitDefinition splash = assets.Unit(1f, range: 100f, pattern: AttackPattern.Splash, splashRadius: 1f);
            var blast = new CombatContext(BoardWith(new UnitInstance(splash)), wave, null, RuleOf(Mythic("big_pot")));
            blast.Tick(0.1f);
            Assert.AreEqual(1.4f, blast.RecentSplashes[0].Radius, 0.0001f);
        }

        [Test]
        public void 스웜_나이트는_보스가_아닌_적만_바꾸고_고른_횟수만큼_모든_적의_체력이_오른다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 10), (Boss(1000f), 1));

            var combat = new CombatContext(new GridBoard(), wave, null, RuleOf(Rare("swarm_night"), Rare("joker_tip")));
            var pending = combat.PendingEnemies().ToList();

            Assert.AreEqual(14, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.AreEqual(15, combat.TotalEnemies, "남은 적 표시의 전체 수도 늘어난 수로 센다");
            Assert.IsTrue(pending.Where(p => p.enemy.Type != EnemyType.Boss).All(p => System.Math.Abs(p.hp - 65f * 1.12f) < 0.01f));
            Assert.AreEqual(1120f, pending.Single(p => p.enemy.Type == EnemyType.Boss).hp, 0.01f);
        }

        [Test]
        public void 블러드_베트는_라이프_피해를_늘리고_보스_웨이브_클리어_조커를_더_준다()
        {
            HouseRule rule = RuleOf(Mythic("blood_bet"));
            var blood = new CombatContext(new GridBoard(), WaveOf(50, 1, 0.5f, (assets.Enemy(100f, 0f), 3)), null, rule);
            TestAssets.Run(blood, 1f);

            Assert.AreEqual(CombatOutcome.TimedOut, blood.Outcome);
            Assert.AreEqual(6, blood.LifeDamage);
            Assert.AreEqual(1, blood.JokerReward, "보스가 없는 웨이브");
            Assert.AreEqual(4, new CombatContext(new GridBoard(), WaveOf(50, 1, 0.5f, (Boss(100f), 1)), null, rule).JokerReward);
        }

        [Test]
        public void 교체_장수가_줄면_그만큼만_바꿀_수_있고_저장한_기록도_같은_장수로_재현된다()
        {
            int limit = RuleOf(Mythic("no_change")).ExchangeLimit;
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
    }
}
