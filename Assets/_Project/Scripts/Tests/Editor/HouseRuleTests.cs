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
     * 하우스 룰 프로토타입의 규칙 순서와 규칙 4장이 전투 값에 주는 효과를 확인함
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

        [Test]
        public void 규칙은_11웨이브부터_ACT마다_정해진_순서로_붙는다()
        {
            Assert.IsNull(HouseRule.ForWave(10));
            Assert.AreEqual("pair_table", HouseRule.ForWave(11).Id);
            Assert.AreEqual("pair_table", HouseRule.ForWave(20).Id);
            Assert.AreEqual("spread_season", HouseRule.ForWave(21).Id);
            Assert.AreEqual("swarm_night", HouseRule.ForWave(31).Id);
            Assert.AreEqual("blood_bet", HouseRule.ForWave(50).Id);
            Assert.AreEqual("pair_table", HouseRule.ForWave(51).Id);

            Assert.IsTrue(HouseRule.StartsAt(21));
            Assert.IsFalse(HouseRule.StartsAt(22));
            Assert.IsTrue(HouseRule.EndsAt(30));
            Assert.IsFalse(HouseRule.EndsAt(10));
        }

        [Test]
        public void 페어_테이블은_페어_족보_유닛을_올리고_스트레이트_족보_유닛을_낮춘다()
        {
            UnitDefinition pair = assets.Unit(10f, range: 100f, id: "pair");
            UnitDefinition straight = assets.Unit(10f, id: "straight");
            UnitDefinition combination = assets.Unit(10f, id: "combination");

            var table = assets.Make<HandUnitTable>();
            var so = new SerializedObject(table);
            var entries = so.FindProperty("entries");
            entries.arraySize = 2;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("category").enumValueIndex = (int)HandCategory.OnePair;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("unit").objectReferenceValue = pair;
            entries.GetArrayElementAtIndex(1).FindPropertyRelative("category").enumValueIndex = (int)HandCategory.Straight;
            entries.GetArrayElementAtIndex(1).FindPropertyRelative("unit").objectReferenceValue = straight;
            so.ApplyModifiedPropertiesWithoutUndo();

            HouseRule rule = HouseRule.ForWave(11, table);

            Assert.AreEqual(1.5f, rule.PowerOf(pair), 0.0001f);
            Assert.AreEqual(0.75f, rule.PowerOf(straight), 0.0001f);
            Assert.AreEqual(1f, rule.PowerOf(combination), 0.0001f);

            // 첫 발이 실제로 1.5배 피해를 넣음
            var combat = new CombatContext(BoardWith(new UnitInstance(pair)),
                WaveOf(11, 0, 100f, (assets.Enemy(1000f, 0f), 1)), null, rule);
            combat.Tick(0.1f);
            Assert.AreEqual(15f, combat.TotalDamage, 0.0001f);
        }

        [Test]
        public void 산탄_시즌은_다중_공격이_2마리_더_맞히고_단일_공격_유닛을_낮춘다()
        {
            UnitDefinition multi = assets.Unit(10f, range: 100f, pattern: AttackPattern.Multi, multiTargets: 2);
            WaveDefinition wave = WaveOf(21, 0, 100f, (assets.Enemy(1000f, 0f), 5));

            var classic = new CombatContext(BoardWith(new UnitInstance(multi)), wave);
            var spread = new CombatContext(BoardWith(new UnitInstance(multi)), wave, null, HouseRule.ForWave(21));
            classic.Tick(0.1f);
            spread.Tick(0.1f);

            Assert.AreEqual(2, classic.RecentHits.Count);
            Assert.AreEqual(4, spread.RecentHits.Count);
            Assert.AreEqual(0.8f, HouseRule.ForWave(21).PowerOf(assets.Unit(10f)), 0.0001f);
        }

        [Test]
        public void 스웜_나이트는_보스가_아닌_적만_두_배로_늘리고_체력을_절반으로_만든다()
        {
            WaveDefinition wave = WaveOf(31, 0, 100f, (assets.Enemy(100f, 0f), 3), (Boss(1000f), 1));

            var combat = new CombatContext(new GridBoard(), wave, null, HouseRule.ForWave(31));
            var pending = combat.PendingEnemies().ToList();

            Assert.AreEqual(6, pending.Count(p => p.enemy.Type != EnemyType.Boss));
            Assert.IsTrue(pending.Where(p => p.enemy.Type != EnemyType.Boss).All(p => p.hp == 50f));
            Assert.AreEqual(1, pending.Count(p => p.enemy.Type == EnemyType.Boss));
            Assert.AreEqual(1000f, pending.Single(p => p.enemy.Type == EnemyType.Boss).hp, 0.0001f);
        }

        [Test]
        public void 블러드_베트는_라이프_피해가_두_배이고_ACT_마지막_웨이브_클리어에_조커_2장을_더_준다()
        {
            EnemyDefinition enemy = assets.Enemy(100f, 0f);
            WaveDefinition last = WaveOf(50, 1, 0.5f, (enemy, 3));

            var classic = new CombatContext(new GridBoard(), last);
            var blood = new CombatContext(new GridBoard(), last, null, HouseRule.ForWave(50));
            TestAssets.Run(classic, 1f);
            TestAssets.Run(blood, 1f);

            Assert.AreEqual(CombatOutcome.TimedOut, blood.Outcome);
            Assert.AreEqual(3, classic.LifeDamage);
            Assert.AreEqual(6, blood.LifeDamage);

            Assert.AreEqual(1, classic.JokerReward);
            Assert.AreEqual(3, blood.JokerReward);
            Assert.AreEqual(1, new CombatContext(new GridBoard(), WaveOf(49, 1, 0.5f, (enemy, 3)), null, HouseRule.ForWave(49)).JokerReward);
        }
    }
}
