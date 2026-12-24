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
        static float Value(HousePick pick) => HouseCard.Of(pick.id).ValueOf(pick.grade);
        static float Penalty(HousePick pick) => HouseCard.Of(pick.id).PenaltyOf(pick.grade);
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
            var maxed = RuleOf(Enumerable.Repeat(Mythic("no_change"), 5).Concat(Enumerable.Repeat(Mythic("spread_season"), 5)).ToArray());
            for (int seed = 1; seed <= 500; seed++)
            {
                HousePick[] offer = HouseCard.Offer(seed, 10, 26, maxed);
                Assert.IsFalse(offer.Any(p => p.id == "no_change" || p.id == "spread_season" || p.id == "splash_the_pot"));
            }

            for (int seed = 1; seed <= 20; seed++)
            {
                var run = new HouseRun(seed, null);
                for (int wave = 2; wave <= 100; wave++)
                {
                    Assert.AreEqual(3, run.Offer().Select(p => p.id).Distinct().Count());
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
            foreach ((int wave, float rare, float legendary, float mythic) in new[] { (2, 0.8f, 0.18f, 0.02f), (21, 0.65f, 0.28f, 0.07f), (51, 0.45f, 0.4f, 0.15f) })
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

            float pairSum = Value(Rare("pair_table")) + Value(Mythic("pair_table"));
            float power = 1f + pairSum + Value(Rare("house_edge"));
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
            HouseRule low = RuleOf(Enumerable.Repeat(Mythic("splash_the_pot"), 9).ToArray());
            Assert.AreEqual(0.3f, low.PowerOf(assets.Unit(10f)), 0.0001f);
            Assert.AreEqual(4, low.SpreadBonus);

            HouseRule swarm = RuleOf(Enumerable.Repeat(Mythic("swarm_night"), 3).ToArray());
            Assert.AreEqual(2.5f, swarm.EnemyCount, 0.0001f);
            Assert.AreEqual(0.3f * (1f + HouseRule.EnemyHpBonusFor(3)), swarm.EnemyHpOf(EnemyType.Normal), 0.0001f);

            Assert.AreEqual(1f, RuleOf(Enumerable.Repeat(Mythic("glass_cannon"), 9).ToArray()).RangeOf(assets.Unit(10f, range: 1.5f)), 0.0001f);
            Assert.AreEqual(2, RuleOf(Enumerable.Repeat(Mythic("no_change"), 3).ToArray()).ExchangeLimit);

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

            var rule = new HouseRule(new[] { Rare("pair_table"), Rare("set_table"), Rare("straight_table") }, table);

            float pairPower = 1f + Value(Rare("pair_table"));
            Assert.AreEqual(pairPower, rule.PowerOf(kicker), 0.0001f);
            Assert.AreEqual(1f, rule.RateOf(kicker), 0.0001f);
            Assert.AreEqual(pairPower, rule.PowerOf(allIn), 0.0001f, "페어 재료 효과");
            Assert.AreEqual(1f + Value(Rare("straight_table")), rule.RateOf(allIn), 0.0001f, "스트레이트 재료 효과");
            Assert.AreEqual(1f + Value(Rare("set_table")), rule.PowerOf(triple), 0.0001f, "트리플은 페어가 아니라 세트 계열");
            Assert.AreEqual(1f, rule.PowerOf(high), 0.0001f);
            Assert.AreEqual(1f, rule.PowerOf(plain), 0.0001f);

            // 페어 올인은 페어의 이득과 스트레이트의 페널티를 함께 받음
            Assert.AreEqual(1f + Value(Rare("pair_all_in")) + Penalty(Rare("pair_all_in")), new HouseRule(new[] { Rare("pair_all_in") }, table).PowerOf(allIn), 0.0001f);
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
            var pick = new HousePick("spread_season", HouseGrade.Legendary);
            HouseRule rule = RuleOf(pick);
            UnitDefinition multi = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, multiTargets: 2);
            var spread = new CombatContext(BoardWith(new UnitInstance(multi)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 5)), null, rule);
            spread.Tick(0.1f);
            Assert.AreEqual(2 + (int)Value(pick), spread.RecentHits.Count);

            UnitDefinition shotgun = assets.Unit(10f, range: 100f, pattern: AttackPattern.Shotgun);
            var pellets = new CombatContext(BoardWith(new UnitInstance(shotgun)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            pellets.Tick(0.1f);
            Assert.AreEqual(shotgun.PelletCount + (int)Value(pick), pellets.RecentPellets.Count);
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
            Assert.AreEqual(1f + Value(Mythic("straight_table")), fast.TotalDamage / classic.TotalDamage, 0.08f);

            // 적까지 거리보다 조금 짧은 사거리의 유닛은 플러시 테이블을 받아야 닿음
            var probe = new CombatContext(new GridBoard(), wave);
            probe.Tick(0.1f);
            float distance = UnityEngine.Vector2.Distance(GridBoard.SlotToLocalPosition(7), probe.Enemies[0].Position);
            UnitDefinition flush = assets.Unit(1f, range: distance - 0.05f, id: "flush");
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
            Assert.AreEqual(1f + Value(Mythic("big_pot")), blast.RecentSplashes[0].Radius, 0.0001f);
        }

        [Test]
        public void 스웜_나이트는_보스가_아닌_적만_바꾸고_고른_횟수만큼_모든_적의_체력이_오른다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 10), (Boss(1000f), 1));

            var combat = new CombatContext(new GridBoard(), wave, null, RuleOf(Rare("swarm_night"), Rare("joker_tip")));
            var pending = combat.PendingEnemies().ToList();

            HousePick swarm = Rare("swarm_night");
            int count = UnityEngine.Mathf.RoundToInt(10 * (1f + Penalty(swarm)));
            float scale = 1f + HouseRule.EnemyHpBonusFor(2);
            Assert.AreEqual(count, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.AreEqual(count + 1, combat.TotalEnemies, "남은 적 표시의 전체 수도 늘어난 수로 센다");
            Assert.IsTrue(pending.Where(p => p.enemy.Type != EnemyType.Boss).All(p => System.Math.Abs(p.hp - 100f * (1f + Value(swarm)) * scale) < 0.01f));
            Assert.AreEqual(1000f * scale, pending.Single(p => p.enemy.Type == EnemyType.Boss).hp, 0.01f);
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

        // rule을 적용해 unit이 적 하나를 shots번 때린 피해 (적은 체력이 커서 죽지 않음)
        float DamageAfter(UnitInstance unit, HouseRule rule, EnemyDefinition enemy, int shots)
        {
            var combat = new CombatContext(BoardWith(unit), WaveOf(21, 0, 100f, (enemy, 1)), null, rule);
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

            HouseRule bounty = RuleOf(Rare("bounty_hunter"));
            Assert.AreEqual(10f * (1f + Value(Rare("bounty_hunter"))), DamageAfter(unit, bounty, Boss(10000f), 1), 0.01f);
            Assert.AreEqual(10f, DamageAfter(unit, bounty, normal, 1), 0.01f, "보스가 아닌 적");

            // 보정 뒤 체력이 약 33이라 두 번째 발부터는 남은 체력이 80% 아래임
            HouseRule opening = RuleOf(Rare("opening_bet"));
            Assert.AreEqual(10f * (1f + Value(Rare("opening_bet"))) + 10f, DamageAfter(unit, opening, assets.Enemy(32f, 0f), 2), 0.01f);

            HouseRule river = RuleOf(Rare("river"));
            Assert.AreEqual(40f, DamageAfter(unit, river, normal, 4), 0.01f);
            Assert.AreEqual(50f + 10f * Value(Rare("river")), DamageAfter(unit, river, normal, 5), 0.01f);
        }

        [Test]
        public void 트리플_배럴은_3랭크만_플러시_드로우는_플러시만_강하게_하고_스피드_테이블은_모두_빨라진다()
        {
            UnitDefinition flush = assets.Unit(10f, pattern: AttackPattern.Multi, id: "flush");
            HandUnitTable table = TableOf(new[] { (HandCategory.Flush, flush) });
            var one = new UnitInstance(flush);
            UnitInstance three = one.Promoted().Promoted();
            HouseRule barrel = RuleOf(Rare("triple_barrel"));

            Assert.AreEqual(one.AttackPower, HouseRule.PowerOf(one, barrel), 0.001f);
            Assert.AreEqual(three.AttackPower * (1f + Value(Rare("triple_barrel"))), HouseRule.PowerOf(three, barrel), 0.001f);

            var draw = new HouseRule(new[] { Rare("flush_draw") }, table);
            Assert.AreEqual(1f + Value(Rare("flush_draw")), draw.PowerOf(flush), 0.0001f);
            Assert.AreEqual(1f, draw.PowerOf(assets.Unit(10f, pattern: AttackPattern.Multi)), 0.0001f);
            Assert.AreEqual(1f + Value(Rare("speed_table")), RuleOf(Rare("speed_table")).RateOf(flush), 0.0001f);

            // 스트레이트 속도와 합쳐도 같은 상한을 넘지 않음
            UnitDefinition straight = assets.Unit(10f, id: "straight");
            HandUnitTable straights = TableOf(new[] { (HandCategory.Straight, straight) });
            var fast = new HouseRule(Enumerable.Repeat(Mythic("speed_table"), 6).Concat(Enumerable.Repeat(Mythic("straight_table"), 6)).ToArray(), straights);
            Assert.AreEqual(3.5f, fast.RateOf(straight), 0.0001f);
        }

        [Test]
        public void 제한_시간은_한도_안에서_바뀌고_전투가_그_시간에_끝난다()
        {
            WaveDefinition wave = WaveOf(21, 0, 20f, (assets.Enemy(100f, 0f), 1));
            Assert.AreEqual(26f, HouseRule.TimeLimitOf(wave, RuleOf(Enumerable.Repeat(Mythic("time_bank"), 9).ToArray())), 0.0001f);
            Assert.AreEqual(20f, HouseRule.TimeLimitOf(wave, null), 0.0001f);

            var combat = new CombatContext(new GridBoard(), wave, null, RuleOf(Enumerable.Repeat(Mythic("speed_table"), 9).ToArray()));
            Assert.AreEqual(15f, combat.TimeLimit, 0.0001f);
            TestAssets.Run(combat, 14.5f);
            Assert.AreEqual(CombatOutcome.InProgress, combat.Outcome);
            TestAssets.Run(combat, 1f);
            Assert.AreEqual(CombatOutcome.TimedOut, combat.Outcome);
        }

        [Test]
        public void 헤비_나이트는_보스가_아닌_적을_줄이고_체력을_늘린다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 20), (Boss(1000f), 1));
            HousePick heavy = Rare("heavy_night");
            var pending = new CombatContext(new GridBoard(), wave, null, RuleOf(heavy)).PendingEnemies().ToList();

            Assert.AreEqual(15, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.AreEqual(1, pending.Count(p => p.enemy.Type == EnemyType.Boss));
            Assert.AreEqual(100f * (1f + Penalty(heavy)) * (1f + HouseRule.EnemyHpBonusFor(1)), pending.First(p => p.enemy.Type != EnemyType.Boss).hp, 0.01f);
            Assert.AreEqual(0.4f, RuleOf(Mythic("heavy_night"), Mythic("heavy_night")).EnemyCount, 0.0001f);
        }

        [Test]
        public void 스탠드_팻과_숏_스택은_조건을_채운_웨이브에만_모든_유닛을_강하게_한다()
        {
            UnitDefinition unit = assets.Unit(10f);
            HouseRule pat = RuleOf(Rare("stand_pat"));
            Assert.AreEqual(Value(Rare("stand_pat")), pat.MomentBonusOf(unit, new HouseMoment(HandCategory.HighCard, 2, 20)), 0.0001f);
            Assert.AreEqual(0f, pat.MomentBonusOf(unit, new HouseMoment(HandCategory.HighCard, 3, 20)), 0.0001f, "3장 교체");
            Assert.AreEqual(0f, pat.MomentBonusOf(unit, new HouseMoment(null, 0, 20)), 0.0001f, "확정 전");

            HouseRule stack = RuleOf(Rare("short_stack"));
            Assert.AreEqual(Value(Rare("short_stack")), stack.MomentBonusOf(unit, new HouseMoment(null, 5, 10)), 0.0001f);
            Assert.AreEqual(0f, stack.MomentBonusOf(unit, new HouseMoment(null, 5, 11)), 0.0001f);
        }

        [Test]
        public void 핫_핸드는_이번_손패와_같은_계열만_강하게_한다()
        {
            UnitDefinition pair = assets.Unit(10f, id: "pair");
            UnitDefinition flush = assets.Unit(10f, id: "flush");
            UnitDefinition high = assets.Unit(10f, id: "high");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.Flush, flush), (HandCategory.HighCard, high) });
            var rule = new HouseRule(new[] { Rare("hot_hand") }, table);
            float Bonus(UnitDefinition unit, HandCategory hand) => rule.MomentBonusOf(unit, new HouseMoment(hand, 5, 20));

            Assert.AreEqual(Value(Rare("hot_hand")), Bonus(pair, HandCategory.TwoPair), 0.0001f);
            Assert.AreEqual(0f, Bonus(flush, HandCategory.TwoPair), 0.0001f);
            Assert.AreEqual(Value(Rare("hot_hand")), Bonus(flush, HandCategory.StraightFlush), 0.0001f);
            Assert.AreEqual(0f, Bonus(high, HandCategory.HighCard), 0.0001f, "하이카드는 계열이 없음");
        }

        [Test]
        public void 테이블_메이트는_상하좌우에_같은_계열이_있어야_하고_줄이_바뀌면_이웃이_아니다()
        {
            UnitDefinition pair = assets.Unit(10f, id: "pair");
            UnitDefinition two = assets.Unit(10f, id: "two");
            UnitDefinition flush = assets.Unit(10f, id: "flush");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.TwoPair, two), (HandCategory.Flush, flush) });
            var rule = new HouseRule(new[] { Rare("table_mate") }, table);
            float value = Value(Rare("table_mate"));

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

            HouseRule rule = RuleOf(Rare("mixed_game"), Rare("stand_pat"));
            Assert.AreEqual(2f * Value(Rare("mixed_game")), rule.KindBonusOf(board.Slots), 0.0001f, "랭크가 달라도 한 종류");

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

            float kinds = 2f * Value(Rare("mixed_game"));
            Assert.AreEqual(10f * (1f + kinds), DamageIn(new HouseMoment(HandCategory.OnePair, 5, 20)), 0.01f);
            Assert.AreEqual(10f * (1f + kinds + Value(Rare("stand_pat"))), DamageIn(new HouseMoment(HandCategory.OnePair, 1, 20)), 0.01f);
        }

        [Test]
        public void 리바이는_라이프가_가득_차면_나오지_않는다()
        {
            bool Offered(bool full) => Enumerable.Range(1, 500).Any(seed => HouseCard.Offer(seed, 0, 26, null, full).Any(p => p.id == "rebuy"));
            Assert.IsTrue(Offered(false));
            Assert.IsFalse(Offered(true));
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
