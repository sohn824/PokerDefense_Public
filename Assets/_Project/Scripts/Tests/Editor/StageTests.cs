using System;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;

namespace PokerDefense.Tests
{
    /**
     * StageTests
     *
     * 스테이지 규칙
     * 라이프 피해 / 조커 카드 획득·사용 / Run 통계
     */
    public class StageTests
    {
        readonly TestAssets assets = new TestAssets();

        [TearDown]
        public void TearDown() => assets.Dispose();

        WaveDefinition MakeWave(int number, int jokerReward)
        {
            var wave = assets.Make<WaveDefinition>();
            var so = new UnityEditor.SerializedObject(wave);
            so.FindProperty("waveNumber").intValue = number;
            so.FindProperty("jokerReward").intValue = jokerReward;
            so.FindProperty("entries").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            return wave;
        }

        StageDefinition MakeStage(int startingLife, int dangerLife, params WaveDefinition[] waves)
        {
            var stage = assets.Make<StageDefinition>();
            var so = new UnityEditor.SerializedObject(stage);
            so.FindProperty("startingLife").intValue = startingLife;
            so.FindProperty("dangerLife").intValue = dangerLife;

            var list = so.FindProperty("waves");
            list.arraySize = waves.Length;
            for (int i = 0; i < waves.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = waves[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return stage;
        }

        UnitDefinition MakeUnit(string id, float attackPower, float attacksPerSecond)
            => assets.Unit(attackPower, attacksPerSecond, id: id);

        // ---------- 라이프 피해와 클리어 ----------

        [Test]
        public void 시간_초과하면_라이프_피해만큼_상한_없이_깎이고_클리어하면_그대로다()
        {
            foreach (var (unresolved, expectedLife) in new[] { (3, 12), (12, 3), (20, 0) })
            {
                var stage = new StageContext(MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0)));

                stage.ApplyResult(CombatOutcome.TimedOut, unresolved, 0);

                Assert.AreEqual(expectedLife, stage.Life, $"라이프 피해 {unresolved}");
                Assert.AreEqual(15 - expectedLife, stage.LastLifeLost, "실제로 깎인 라이프만 기록한다");
            }

            var cleared = new StageContext(MakeStage(15, 3, MakeWave(1, 0)));
            cleared.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.AreEqual(15, cleared.Life);
            Assert.AreEqual(0, cleared.LastLifeLost);
        }

        [Test]
        public void 시간_초과_조커는_라이프가_남아야_받고_회복은_시작_라이프까지다()
        {
            var stage = new StageContext(MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0)));
            Assert.IsTrue(stage.IsLifeFull);

            stage.ApplyResult(CombatOutcome.TimedOut, 3, 0, 2);
            Assert.AreEqual(2, stage.Jokers);
            Assert.IsFalse(stage.IsLifeFull);

            stage.AddLife(1);
            Assert.AreEqual(13, stage.Life);
            stage.AddLife(5);
            Assert.AreEqual(15, stage.Life);

            stage.ApplyResult(CombatOutcome.TimedOut, 15, 0, 2);
            Assert.AreEqual(2, stage.Jokers, "게임 오버면 받지 않음");
        }

        [Test]
        public void 보스가_남으면_라이프와_관계없이_패배한다()
        {
            var stage = new StageContext(MakeStage(15, 3, MakeWave(1, 1), MakeWave(2, 0)));

            stage.ApplyResult(CombatOutcome.TimedOut, 1, 1);

            Assert.IsTrue(stage.IsGameOver);
            Assert.AreEqual(0, stage.Life);
            Assert.AreEqual(15, stage.LastLifeLost);
        }

        [Test]
        public void 스테이지_클리어는_모든_웨이브를_치르고_라이프가_남아야_한다()
        {
            var bossMissed = new StageContext(MakeStage(15, 3, MakeWave(1, 1)));
            bossMissed.ApplyResult(CombatOutcome.TimedOut, 1, 1);
            Assert.IsTrue(bossMissed.IsAllWavesCleared, "모든 웨이브는 치렀다");
            Assert.IsFalse(bossMissed.IsCleared, "마지막 웨이브에서 보스를 놓쳐 라이프가 0이라 패배다");

            var survived = new StageContext(MakeStage(15, 3, MakeWave(1, 0)));
            survived.ApplyResult(CombatOutcome.TimedOut, 2, 0);
            Assert.IsTrue(survived.IsCleared);
            Assert.AreEqual(13, survived.Life);
        }

        [Test]
        public void 모든_웨이브를_치러야_클리어다()
        {
            var definition = MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 0));
            var stage = new StageContext(definition);

            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.IsFalse(stage.IsCleared, "마지막 웨이브가 남았다");
            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.IsTrue(stage.IsCleared);
        }

        [Test]
        public void 중간_웨이브에서_지면_클리어가_아니다()
        {
            var definition = MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0));
            var stage = new StageContext(definition);
            stage.ApplyResult(CombatOutcome.TimedOut, 1, 1);
            Assert.IsTrue(stage.IsGameOver);
            Assert.IsFalse(stage.IsCleared);
        }

        [Test]
        public void 난이도_급상승_웨이브는_범위_안일_때만_쓴다()
        {
            var definition = MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 0));
            var so = new UnityEditor.SerializedObject(definition);
            so.FindProperty("surgeWave").intValue = 3;
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.AreEqual(3, new StageContext(definition).SurgeWave);

            so.FindProperty("surgeWave").intValue = 4;
            so.ApplyModifiedPropertiesWithoutUndo();
            Assert.AreEqual(0, new StageContext(definition).SurgeWave, "웨이브 수를 넘으면 경고 없음");
        }

        // ---------- 조커 카드 ----------

        [Test]
        public void 보스_웨이브를_클리어해야_Joker를_받는다()
        {
            var stage = new StageContext(MakeStage(15, 5, MakeWave(1, 0), MakeWave(2, 1), MakeWave(3, 0)));

            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.AreEqual(0, stage.Jokers, "일반 웨이브는 주지 않는다");

            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.AreEqual(1, stage.Jokers);

            var missed = new StageContext(MakeStage(15, 5, MakeWave(1, 1), MakeWave(2, 0)));
            missed.ApplyResult(CombatOutcome.TimedOut, 3, 0);
            Assert.AreEqual(0, missed.Jokers, "보스 웨이브를 놓치면 받지 못한다");
        }

        [Test]
        public void Joker는_있을_때만_쓰고_보상은_상한_없이_쌓인다()
        {
            var stage = new StageContext(MakeStage(15, 5, MakeWave(1, 1), MakeWave(2, 1), MakeWave(3, 1), MakeWave(4, 0)));
            Assert.IsFalse(stage.TryUseJoker(), "Joker가 없으면 거부한다");
            Assert.AreEqual(0, stage.Jokers);

            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.AreEqual(3, stage.Jokers, "보유 상한이 없다");

            Assert.IsTrue(stage.TryUseJoker());
            Assert.AreEqual(2, stage.Jokers);
        }

        [Test]
        public void 퇴장_점수를_다_모으면_Joker를_받고_남은_점수는_이월된다()
        {
            var cannon = MakeUnit("cannon", 100f, 0.5f);
            Assert.AreEqual(1, UnitInstance.Restore(cannon, 1).RetirePoints);
            Assert.AreEqual(2, UnitInstance.Restore(cannon, 2).RetirePoints);
            Assert.AreEqual(4, UnitInstance.Restore(cannon, 3).RetirePoints);

            var stage = new StageContext(MakeStage(15, 5, MakeWave(1, 0)));
            Assert.AreEqual(0, stage.AddRetirePoints(7));
            Assert.AreEqual(0, stage.Jokers);

            Assert.AreEqual(1, stage.AddRetirePoints(4));
            Assert.AreEqual(1, stage.Jokers);
            Assert.AreEqual(3, stage.RetirePoints, "남은 점수는 이월된다");

            var restored = new StageContext(MakeStage(15, 5, MakeWave(1, 0)));
            restored.Restore(10, 1, 0, 3);
            Assert.AreEqual(3, restored.RetirePoints);
            Assert.Throws<ArgumentOutOfRangeException>(() => restored.Restore(10, 1, 0, 8));
        }

        // ---------- Run 통계 ----------

        [Test]
        public void 최고_족보는_enum_순서가_아니라_희귀도로_정해진다()
        {
            foreach (HandCategory category in Enum.GetValues(typeof(HandCategory)))
            {
                Assert.DoesNotThrow(() => HandRarity.RankOf(category), $"{category}가 희귀도 표에 없다");
            }

            var stats = new RunStats();

            stats.RecordHand(HandCategory.Straight);
            stats.RecordHand(HandCategory.BackStraight);

            // BackStraight는 enum에서 Straight보다 뒤에 있지만, 그것과 무관하게 더 희귀함
            Assert.AreEqual(HandCategory.BackStraight, stats.BestHand);

            stats.RecordHand(HandCategory.OnePair);
            Assert.AreEqual(HandCategory.BackStraight, stats.BestHand, "더 흔한 족보로 덮이면 안 된다");
        }

        [Test]
        public void 소환_수와_최고_유닛을_기록한다()
        {
            var stats = new RunStats();
            var scout = MakeUnit("scout", 10f, 1f);
            var unit = new UnitInstance(scout);

            stats.RecordSummon(unit);
            stats.RecordSummon(new UnitInstance(scout));
            stats.RecordUnit(unit.Promoted());

            Assert.AreEqual(2, stats.Summons, "머지는 소환으로 치지 않는다");
            Assert.AreEqual(2, stats.BestUnit.Star, "머지 결과가 최고 유닛이 된다");

            var strong = new UnitInstance(MakeUnit("cannon", 100f, 0.5f));
            stats.RecordSummon(strong);
            stats.RecordSummon(new UnitInstance(scout));
            Assert.AreSame(strong, stats.BestUnit, "약한 유닛으로 덮이지 않는다");
        }

        [Test]
        public void 최고_유닛은_희귀도가_DPS보다_먼저다()
        {
            var stats = new RunStats();
            var epic = MakeUnit("epic", 1000f, 1f);
            var mythic = MakeUnit("mythic", 10f, 1f);
            SetRarity(epic, UnitRarity.Epic);
            SetRarity(mythic, UnitRarity.Mythic);

            var best = new UnitInstance(mythic);
            stats.RecordCombination(best);
            stats.RecordUnit(new UnitInstance(epic));

            Assert.AreSame(best, stats.BestUnit, "DPS가 높아도 희귀도가 낮으면 덮지 않는다");
            Assert.AreEqual(1, stats.Combinations);
            Assert.AreEqual(0, stats.Summons, "조합은 소환으로 치지 않는다");
        }

        static void SetRarity(UnitDefinition unit, UnitRarity rarity)
        {
            var serialized = new UnityEditor.SerializedObject(unit);
            serialized.FindProperty("rarity").intValue = (int)rarity;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- 하우스 룰 ----------

        [Test]
        public void 리엔트리는_진_판을_한_번만_이어_가고_마지막_웨이브에서는_쓰지_않는다()
        {
            var context = new StageContext(MakeStage(20, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 0), MakeWave(4, 0)));
            Assert.IsFalse(context.TryReEnter(10), "지지 않음");

            context.ApplyResult(CombatOutcome.TimedOut, 0, 1, 2);
            Assert.IsFalse(context.TryReEnter(0, 2), "카드 없음");
            Assert.AreEqual(0, context.Jokers);
            Assert.IsTrue(context.TryReEnter(10, 2));
            Assert.AreEqual(2, context.Jokers, "시간 초과로 받는 조커도 받음");
            Assert.AreEqual(10, context.Life);
            Assert.AreEqual(1, context.WaveIndex);

            context.ApplyResult(CombatOutcome.TimedOut, 10, 0);
            Assert.IsFalse(context.TryReEnter(10, 2), "두 번째");
            Assert.AreEqual(2, context.Jokers);
            Assert.IsTrue(context.IsGameOver);

            var last = new StageContext(MakeStage(20, 3, MakeWave(1, 0)));
            last.ApplyResult(CombatOutcome.TimedOut, 0, 1);
            Assert.IsFalse(last.TryReEnter(10));
            Assert.IsFalse(last.IsCleared);
        }

        [Test]
        public void 연속_클리어는_시간_초과면_처음부터_세고_이어하기로_되돌아온다()
        {
            StageDefinition stage = MakeStage(20, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 0), MakeWave(4, 0));
            var context = new StageContext(stage);
            context.ApplyResult(CombatOutcome.Cleared, 0, 0);
            context.ApplyResult(CombatOutcome.Cleared, 0, 0);
            Assert.AreEqual(2, context.ClearStreak);

            var restored = new StageContext(stage);
            restored.Restore(context.Life, context.Jokers, context.WaveIndex, 0, context.ClearStreak, true);
            Assert.AreEqual(2, restored.ClearStreak);
            Assert.IsTrue(restored.HasReEntered);
            Assert.Throws<ArgumentOutOfRangeException>(() => new StageContext(stage).Restore(20, 0, 1, 0, 2));

            restored.ApplyResult(CombatOutcome.TimedOut, 1, 0);
            Assert.AreEqual(0, restored.ClearStreak);
        }

        // ---------- 이어하기 복원 ----------

        [Test]
        public void 복원한_스테이지는_그_웨이브부터_규칙대로_이어진다()
        {
            var context = new StageContext(MakeStage(20, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 1)));

            context.Restore(12, 2, 2);

            Assert.AreEqual(12, context.Life);
            Assert.AreEqual(2, context.Jokers);
            Assert.AreEqual(2, context.WaveIndex);

            context.ApplyResult(CombatOutcome.Cleared, 0, 0);

            Assert.AreEqual(3, context.Jokers, "복원한 웨이브(보스)를 클리어하면 보상을 받는다");
            Assert.IsTrue(context.IsAllWavesCleared);
        }

        [Test]
        public void 끝났거나_범위_밖인_스테이지는_복원하지_않는다()
        {
            var cases = new[]
            {
                (0, 0, 0, "라이프 0"),
                (21, 0, 0, "시작 라이프보다 많은 라이프"),
                (10, -1, 0, "음수 조커"),
                (10, 0, 3, "모든 웨이브를 넘긴 번호"),
            };

            foreach (var (life, jokers, waveIndex, label) in cases)
            {
                var context = new StageContext(MakeStage(20, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 1)));

                Assert.Throws<ArgumentOutOfRangeException>(() => context.Restore(life, jokers, waveIndex), label);
                Assert.AreEqual(20, context.Life, "실패하면 값을 바꾸지 않는다");
            }
        }

        [Test]
        public void 복원한_통계는_이후_기록과_이어진다()
        {
            var stats = new RunStats();
            var best = UnitInstance.Restore(MakeUnit("cannon", 100f, 0.5f), 2);

            stats.Restore(7, HandCategory.FullHouse, best);
            stats.RecordHand(HandCategory.OnePair);
            stats.RecordSummon(new UnitInstance(MakeUnit("scout", 10f, 1f)));

            Assert.AreEqual(8, stats.Summons);
            Assert.AreEqual(HandCategory.FullHouse, stats.BestHand, "더 흔한 족보로 덮이지 않는다");
            Assert.AreSame(best, stats.BestUnit);
        }

        [Test]
        public void 유닛은_저장한_랭크로_복원되어_보드에서도_그대로다()
        {
            var cannon = MakeUnit("cannon", 100f, 0.5f);

            var restored = UnitInstance.Restore(cannon, 2);
            Assert.AreEqual(2, restored.Star);
            Assert.AreEqual(3, restored.Promoted().Star);
            Assert.Throws<ArgumentOutOfRangeException>(() => UnitInstance.Restore(cannon, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => UnitInstance.Restore(cannon, UnitDefinition.MaxStar + 1));

            var board = new GridBoard();
            Assert.AreEqual(PlacementResult.Placed, board.TryPlace(4, UnitInstance.Restore(cannon, 3)));
            Assert.AreEqual(PlacementResult.Placed, board.TryPlace(5, UnitInstance.Restore(cannon, 3)));
            Assert.AreEqual(3, board[4].Star);
            Assert.AreEqual(3, board[5].Star, "옆 칸에 같은 ★3이 있어도 빈 칸 배치는 합치지 않는다");
        }

        // ---------- 튜토리얼 ----------

        [Test]
        public void 튜토리얼_정의는_앞_웨이브만_쓰고_라이프를_바꾸며_원본은_그대로다()
        {
            var source = MakeStage(15, 3, MakeWave(1, 0), MakeWave(2, 0), MakeWave(3, 1));
            var tutorial = StageDefinition.CreateTutorial(source, 2, 99);
            try
            {
                Assert.AreEqual(99, tutorial.StartingLife);
                Assert.AreEqual(2, tutorial.Waves.Count);
                Assert.AreEqual(0, tutorial.SurgeWave);
                Assert.AreSame(source.Waves[1], tutorial.Waves[1]);
                Assert.AreEqual(15, source.StartingLife);
                Assert.AreEqual(3, source.Waves.Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tutorial);
            }
        }
    }
}
