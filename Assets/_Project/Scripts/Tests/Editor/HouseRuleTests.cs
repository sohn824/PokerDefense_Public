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

        [Test]
        public void 등급은_장마다_따로_뽑고_정해진_확률에_가깝게_나온다()
        {
            // 웨이브 구간마다 일반·희귀·전설·신화 확률
            foreach ((int wave, float common, float rare, float legendary, float mythic) in new[] { (2, 0.6f, 0.3f, 0.085f, 0.015f), (21, 0.45f, 0.35f, 0.17f, 0.03f), (51, 0.3f, 0.38f, 0.27f, 0.05f) })
            {
                var count = new Dictionary<HouseGrade, int> { { HouseGrade.Common, 0 }, { HouseGrade.Rare, 0 }, { HouseGrade.Legendary, 0 }, { HouseGrade.Mythic, 0 } };
                int mixed = 0;
                const int Offers = 4000;

                for (int seed = 1; seed <= Offers; seed++)
                {
                    HouseCard[] offer = HouseCard.Offer(seed, 0, wave);
                    foreach (HouseCard pick in offer)
                    {
                        count[pick.Grade]++;
                    }
                    mixed += offer.Select(p => p.Grade).Distinct().Count() > 1 ? 1 : 0;
                }

                float total = Offers * HouseCard.OfferSize;
                Assert.AreEqual(common, count[HouseGrade.Common] / total, 0.02f, $"{wave}웨이브 일반");
                Assert.AreEqual(rare, count[HouseGrade.Rare] / total, 0.02f, $"{wave}웨이브 희귀");
                Assert.AreEqual(legendary, count[HouseGrade.Legendary] / total, 0.02f, $"{wave}웨이브 전설");
                Assert.AreEqual(mythic, count[HouseGrade.Mythic] / total, 0.006f, $"{wave}웨이브 신화");
                Assert.Greater(mixed, 0);
            }
        }

        [Test]
        public void 같은_종류의_값은_곱하지_않고_더한다()
        {
            UnitDefinition pair = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, id: "pair");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair) });

            var rule = new HouseRule(new[] { Card("pair_table"), Card("pair_table"), Card("house_edge") }, table);

            float pairSum = Card("pair_table").Value + Card("pair_table").Value;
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

            float pairPower = 1f + Card("pair_table").Value;
            Assert.AreEqual(pairPower, rule.PowerOf(kicker), 0.0001f);
            Assert.AreEqual(1f, rule.RateOf(kicker), 0.0001f);
            Assert.AreEqual(pairPower, rule.PowerOf(allIn), 0.0001f, "페어 재료 효과");
            Assert.AreEqual(1f + Card("straight_table").Value, rule.RateOf(allIn), 0.0001f, "스트레이트 재료 효과");
            Assert.AreEqual(1f + Card("set_table").Value, rule.PowerOf(triple), 0.0001f, "트리플은 페어가 아니라 세트 계열");
            Assert.AreEqual(1f, rule.PowerOf(high), 0.0001f);
            Assert.AreEqual(1f, rule.PowerOf(plain), 0.0001f);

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
                Assert.IsTrue(rule.PowerOf(unit) > 1f || rule.RateOf(unit) > 1f || rule.RangeOf(unit) > unit.Range, unit.Id);
            }
        }

        [Test]
        public void 산탄_시즌은_다중_공격_수와_산탄_수를_늘리고_한_적에게_맞는_최대_탄_수는_그대로다()
        {
            var pick = Card("spread_season");
            HouseRule rule = RuleOf(pick);
            UnitDefinition multi = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, multiTargets: 2);
            var spread = new CombatContext(BoardWith(new UnitInstance(multi)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 5)), null, rule);
            spread.Tick(0.1f);
            Assert.AreEqual(2 + (int)pick.Value, spread.RecentHits.Count);

            UnitDefinition shotgun = assets.Unit(10f, range: 100f, pattern: AttackPattern.Shotgun);
            var pellets = new CombatContext(BoardWith(new UnitInstance(shotgun)), WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            pellets.Tick(0.1f);
            Assert.AreEqual(shotgun.PelletCount + (int)pick.Value, pellets.RecentPellets.Count);
            Assert.LessOrEqual(pellets.TotalDamage, 10f * shotgun.MaxPelletsPerTarget + 0.0001f);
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

        [Test]
        public void 블러드_베트는_라이프_피해를_늘리고_보스_웨이브_클리어_조커를_더_준다()
        {
            HouseRule rule = RuleOf(Card("blood_bet"));
            var blood = new CombatContext(new GridBoard(), WaveOf(50, 1, 0.5f, (assets.Enemy(100f, 0f), 3)), null, rule);
            TestAssets.Run(blood, 1f);

            Assert.AreEqual(CombatOutcome.TimedOut, blood.Outcome);
            Assert.AreEqual(6, blood.LifeDamage);
            Assert.AreEqual(1, blood.JokerReward, "보스가 없는 웨이브");
            Assert.AreEqual(1 + (int)Card("blood_bet").Value, new CombatContext(new GridBoard(), WaveOf(50, 1, 0.5f, (Boss(100f), 1)), null, rule).JokerReward);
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
        public void 트리플_배럴은_3랭크만_플러시_드로우는_플러시만_강하게_하고_스피드_테이블은_모두_빨라진다()
        {
            UnitDefinition flush = assets.Unit(10f, pattern: AttackPattern.Multi, id: "flush");
            HandUnitTable table = TableOf(new[] { (HandCategory.Flush, flush) });
            var one = new UnitInstance(flush);
            UnitInstance three = one.Promoted().Promoted();
            HouseRule barrel = RuleOf(Card("triple_barrel"));

            Assert.AreEqual(one.AttackPower, HouseRule.PowerOf(one, barrel), 0.001f);
            Assert.AreEqual(three.AttackPower * (1f + Card("triple_barrel").Value), HouseRule.PowerOf(three, barrel), 0.001f);

            var draw = new HouseRule(new[] { Card("flush_draw") }, table);
            Assert.AreEqual(1f + Card("flush_draw").Value, draw.PowerOf(flush), 0.0001f);
            Assert.AreEqual(1f, draw.PowerOf(assets.Unit(10f, pattern: AttackPattern.Multi)), 0.0001f);
            Assert.AreEqual(1f + Card("speed_table").Value, RuleOf(Card("speed_table")).RateOf(flush), 0.0001f);

            // 스트레이트 속도와 합쳐도 같은 상한을 넘지 않음
            UnitDefinition straight = assets.Unit(10f, id: "straight");
            HandUnitTable straights = TableOf(new[] { (HandCategory.Straight, straight) });
            var fast = new HouseRule(Cards("speed_table", 12).Concat(Cards("straight_table", 12)).ToArray(), straights);
            Assert.AreEqual(3.5f, fast.RateOf(straight), 0.0001f);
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
        public void 헤비_나이트는_보스가_아닌_적을_줄이고_체력을_늘린다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 20), (Boss(1000f), 1));
            HouseCard heavy = Card("heavy_night");
            var pending = new CombatContext(new GridBoard(), wave, null, RuleOf(heavy)).PendingEnemies().ToList();

            Assert.AreEqual(13, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.AreEqual(1, pending.Count(p => p.enemy.Type == EnemyType.Boss));
            Assert.AreEqual(100f * (1f + heavy.Penalty) * (1f + HouseRule.EnemyHpBonusFor(1)), pending.First(p => p.enemy.Type != EnemyType.Boss).hp, 0.01f);
            Assert.AreEqual(0.4f, RuleOf(Card("heavy_night"), Card("heavy_night")).EnemyCount, 0.0001f);
        }

        [Test]
        public void 스탠드_팻과_숏_스택은_조건을_채운_웨이브에만_모든_유닛을_강하게_한다()
        {
            UnitDefinition unit = assets.Unit(10f);
            HouseRule pat = RuleOf(Card("stand_pat"));
            Assert.AreEqual(Card("stand_pat").Value, pat.MomentBonusOf(unit, new HouseMoment(HandCategory.HighCard, 2, 20)), 0.0001f);
            Assert.AreEqual(0f, pat.MomentBonusOf(unit, new HouseMoment(HandCategory.HighCard, 3, 20)), 0.0001f, "3장 교체");
            Assert.AreEqual(0f, pat.MomentBonusOf(unit, new HouseMoment(null, 0, 20)), 0.0001f, "확정 전");

            HouseRule stack = RuleOf(Card("short_stack"));
            Assert.AreEqual(Card("short_stack").Value, stack.MomentBonusOf(unit, new HouseMoment(null, 5, 10)), 0.0001f);
            Assert.AreEqual(0f, stack.MomentBonusOf(unit, new HouseMoment(null, 5, 11)), 0.0001f);
        }

        [Test]
        public void 핫_핸드는_이번_손패와_같은_계열만_강하게_한다()
        {
            UnitDefinition pair = assets.Unit(10f, id: "pair");
            UnitDefinition flush = assets.Unit(10f, id: "flush");
            UnitDefinition high = assets.Unit(10f, id: "high");
            HandUnitTable table = TableOf(new[] { (HandCategory.OnePair, pair), (HandCategory.Flush, flush), (HandCategory.HighCard, high) });
            var rule = new HouseRule(new[] { Card("hot_hand") }, table);
            float Bonus(UnitDefinition unit, HandCategory hand) => rule.MomentBonusOf(unit, new HouseMoment(hand, 5, 20));

            Assert.AreEqual(Card("hot_hand").Value, Bonus(pair, HandCategory.TwoPair), 0.0001f);
            Assert.AreEqual(0f, Bonus(flush, HandCategory.TwoPair), 0.0001f);
            Assert.AreEqual(Card("hot_hand").Value, Bonus(flush, HandCategory.StraightFlush), 0.0001f);
            Assert.AreEqual(0f, Bonus(high, HandCategory.HighCard), 0.0001f, "하이카드는 계열이 없음");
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

            Assert.AreEqual(1f + Card("pair_table").Value + Card("set_table").Value * share, rule.PowerOf(pair), 0.0001f);
            Assert.AreEqual(1f + (Card("pair_table").Value + Card("set_table").Value) * share, rule.PowerOf(high), 0.0001f);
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

        [Test]
        public void 빅_핸드는_플러시_이상으로_확정한_웨이브에만_공격_속도를_두_배로_한다()
        {
            var unit = new UnitInstance(assets.Unit(1f, attacksPerSecond: 2f, range: 100f));
            HouseRule rule = RuleOf(Card("big_hand"));
            float RateIn(HandCategory? hand) => HouseRule.RateOf(unit, rule, new HouseMoment(hand, 5, 20));

            Assert.AreEqual(4f, RateIn(HandCategory.Flush), 0.0001f);
            Assert.AreEqual(4f, RateIn(HandCategory.BackStraight), 0.0001f, "플러시보다 희귀한 족보");
            Assert.AreEqual(2f, RateIn(HandCategory.Straight), 0.0001f);
            Assert.AreEqual(2f, RateIn(null), 0.0001f, "확정 전");

            var combat = new CombatContext(BoardWith(unit), WaveOf(21, 0, 100f, (assets.Enemy(10000f, 0f), 1)), null, rule, new HouseMoment(HandCategory.Flush, 5, 20));
            TestAssets.Run(combat, 10f);
            Assert.AreEqual(40, combat.ShotCountOf(unit), 2);
        }

        [Test]
        public void 하우스_조커는_3의_배수_웨이브에서만_클리어_조커를_더_준다()
        {
            HouseRule rule = RuleOf(Card("house_joker"));
            int RewardOf(int wave) => new CombatContext(new GridBoard(), WaveOf(wave, 1, 10f, (assets.Enemy(1f, 0f), 1)), null, rule).JokerReward;

            Assert.AreEqual(2, RewardOf(33));
            Assert.AreEqual(1, RewardOf(34));
            Assert.AreEqual(1, RewardOf(35));
        }

        [Test]
        public void 리바이는_라이프가_가득_차면_나오지_않는다()
        {
            bool Offered(bool full) => Enumerable.Range(1, 500).Any(seed => HouseCard.Offer(seed, 0, 26, null, full ? 20 : 19, 20).Any(p => p.Id == "rebuy"));
            Assert.IsTrue(Offered(false));
            Assert.IsFalse(Offered(true));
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
        public void 카드_카운터를_고르면_일반_카드가_나오지_않는다()
        {
            HouseRule rule = RuleOf(Card("card_counter"));
            for (int seed = 1; seed <= 1000; seed++)
            {
                Assert.IsFalse(HouseCard.Offer(seed, 1, 3, rule).Any(card => card.Grade == HouseGrade.Common));
            }
        }

        [Test]
        public void 랭크와_공격_방식과_하이카드_효과는_맞는_유닛에만_듣는다()
        {
            UnitDefinition high = assets.Unit(10f, id: "high");
            UnitDefinition multi = assets.Unit(10f, pattern: AttackPattern.Multi, id: "multi");
            HandUnitTable table = TableOf(new[] { (HandCategory.HighCard, high), (HandCategory.OnePair, multi) });
            float Power(string id, UnitInstance unit) => HouseRule.PowerOf(unit, new HouseRule(new[] { Card(id) }, table)) / unit.AttackPower - 1f;
            var one = new UnitInstance(high);
            UnitInstance two = one.Promoted();

            Assert.AreEqual(Card("ante").Value, Power("ante", one), 0.0001f);
            Assert.AreEqual(0f, Power("ante", two), 0.0001f);
            Assert.AreEqual(Card("second_barrel").Value, Power("second_barrel", two), 0.0001f);
            Assert.AreEqual(0f, Power("second_barrel", two.Promoted()), 0.0001f);
            Assert.AreEqual(Card("light_call").Value, Power("light_call", one), 0.0001f);
            Assert.AreEqual(0f, Power("light_call", new UnitInstance(multi)), 0.0001f);
            Assert.AreEqual(Card("multiway_pot").Value, Power("multiway_pot", new UnitInstance(multi)), 0.0001f);
            Assert.AreEqual(0f, Power("multiway_pot", one), 0.0001f);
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
            Assert.AreEqual(Card("joker_bank").Value * 3f, Bonus("joker_bank", MomentOf(HandCategory.Flush, jokers: 3)), 0.0001f);
            Assert.AreEqual(Card("joker_bank").Value * 10f, Bonus("joker_bank", MomentOf(HandCategory.Flush, jokers: 40)), 0.0001f, "한도");
            Assert.AreEqual(Card("rush").Value * 15f, Bonus("rush", MomentOf(HandCategory.Flush, streak: 40)), 0.0001f, "한도");
        }

        [Test]
        public void 헤즈업과_버튼과_트립스와_숏_핸디드는_보드_배치를_본다()
        {
            UnitDefinition unit = assets.Unit(10f, id: "same");
            UnitDefinition other = assets.Unit(10f, id: "other");
            var board = new GridBoard();
            board.TryPlace(0, new UnitInstance(unit));
            board.TryPlace(1, new UnitInstance(other));
            board.TryPlace(12, new UnitInstance(unit));

            HouseRule alone = RuleOf(Card("heads_up"));
            Assert.AreEqual(0f, alone.IsolatedBonusOf(board.Slots, 0), 0.0001f, "오른쪽에 유닛");
            Assert.AreEqual(Card("heads_up").Value, alone.IsolatedBonusOf(board.Slots, 12), 0.0001f);
            Assert.AreEqual(0f, alone.IsolatedBonusOf(board.Slots, -1), 0.0001f, "놓기 전");

            HouseRule corner = RuleOf(Card("button"));
            CollectionAssert.AreEqual(new[] { 0, 4, 10, 14 }, Enumerable.Range(-1, GridBoard.SlotCount + 1).Where(slot => corner.CornerRateOf(slot) > 0f));

            HouseRule trips = RuleOf(Card("trips"));
            Assert.AreEqual(0f, trips.TripsBonusOf(unit, board.Slots), 0.0001f, "2기");
            board.TryPlace(14, new UnitInstance(unit).Promoted());
            Assert.AreEqual(Card("trips").Value, trips.TripsBonusOf(unit, board.Slots), 0.0001f, "랭크가 달라도 같은 종류");
            Assert.AreEqual(0f, trips.TripsBonusOf(other, board.Slots), 0.0001f);

            Assert.AreEqual(Card("short_handed").Value * 11f, RuleOf(Card("short_handed")).EmptyBonusOf(board.Slots), 0.0001f);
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
        public void 밸류_벳은_체력이_절반_이하인_적에게만_피해를_더_준다()
        {
            HouseRule rule = RuleOf(Card("value_bet"));
            EnemyDefinition enemy = assets.Enemy(100f, 0f);
            Assert.AreEqual(Card("value_bet").Value, rule.HitBonusOf(Wounded(enemy, 0.5f), 1), 0.0001f);
            Assert.AreEqual(0f, rule.HitBonusOf(Wounded(enemy, 0.4f), 1), 0.0001f);
        }

        // 최대 체력의 lost만큼 깎인 적
        static EnemyInstance Wounded(EnemyDefinition definition, float lost)
        {
            var enemy = new EnemyInstance(definition, 1f);
            enemy.TakeDamage(enemy.MaxHp * lost);
            return enemy;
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
        public void 더블_업은_5의_배수_웨이브에만_적용된다()
        {
            HouseRule rule = RuleOf(Card("double_up"));
            CollectionAssert.AreEqual(new[] { 5, 10, 15 }, Enumerable.Range(1, 16).Where(rule.IsDoubleUp));
            Assert.IsFalse(RuleOf(Card("fold")).IsDoubleUp(5));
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
    }
}
