using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PokerDefense.Game;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * CombatClockTests - 프레임 속도가 달라도 전투가 똑같이 계산되는지 검사하는 클래스
     *
     * 실제 웨이브와 유닛 에셋을 쓰고, 결과는 오차 허용 없이 비교함
     */
    public class CombatClockTests
    {
        static StageDefinition Stage => AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset");

        // 모든 유닛 중 앞에서부터 count종을 0번 칸부터 하나씩 놓은 보드
        static GridBoard Board(int count)
        {
            var board = new GridBoard();
            string[] paths = AssetDatabase.FindAssets("t:UnitDefinition", new[] { "Assets/_Project/Data/Units" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal).Take(count).ToArray();
            for (int slot = 0; slot < paths.Length; slot++)
            {
                board.TryPlace(slot, new UnitInstance(AssetDatabase.LoadAssetAtPath<UnitDefinition>(paths[slot])));
            }

            return board;
        }

        // 프레임 길이를 차례로 만들어 줌 (30, 60, 144fps, 3배속, 들쭉날쭉한 프레임과 0.3초 멈춤)
        static IEnumerable<Func<float>> FramePatterns()
        {
            yield return () => 1f / 30f;
            yield return () => 1f / 60f;
            yield return () => 1f / 144f;
            yield return () => 3f / 60f;
            var random = new Random(7);
            yield return () => random.Next(50) == 0 ? 0.3f : 0.004f + (float)random.NextDouble() * 0.03f;
        }

        // 결과를 한 줄로 옮김 (float은 비트까지 같아야 같은 글자가 되는 "R" 형식)
        static string Summary(CombatContext combat, GridBoard board)
        {
            return $"{combat.Outcome} {combat.Ticks} {combat.LifeDamage} "
                + string.Join(",", combat.Enemies.Select(enemy => enemy.Hp.ToString("R") + "@" + enemy.Progress.ToString("R"))) + " "
                + string.Join(",", board.Slots.Select(unit => unit == null ? "-" : combat.DamageOf(unit).ToString("R")));
        }

        [Test]
        public void 프레임_속도가_달라도_전투_결과가_같다()
        {
            var outcomes = new HashSet<CombatOutcome>();
            foreach ((int wave, int units) in new[] { (5, 5), (15, 1), (30, 5) })
            {
                var results = new List<string>();
                foreach (Func<float> frame in FramePatterns())
                {
                    GridBoard board = Board(units);
                    var combat = new CombatContext(board, Stage.Waves[wave - 1]);
                    var clock = new CombatClock();
                    while (combat.Outcome == CombatOutcome.InProgress)
                    {
                        clock.Advance(combat, frame());
                        Assert.That(clock.Leftover, Is.InRange(0f, CombatClock.Step));
                    }

                    results.Add(Summary(combat, board));
                    outcomes.Add(combat.Outcome);
                }

                Assert.AreEqual(1, results.Distinct().Count(), $"웨이브 {wave}\n" + string.Join("\n", results));
            }

            Assert.AreEqual(2, outcomes.Count, "막아 낸 전투와 시간 초과가 모두 있어야 함");
        }

        [Test]
        public void 전투_중_조작을_적어_둔_시점에_다시_넣으면_결과가_같다()
        {
            var random = new Random(3);
            foreach (Func<float> frame in FramePatterns())
            {
                // 프레임 사이에 유닛을 옮기며 그때의 계산 횟수를 적어 둠
                GridBoard board = Board(9);
                var combat = new CombatContext(board, Stage.Waves[29]);
                var clock = new CombatClock();
                var moves = new Queue<(int tick, int from, int to)>();
                while (combat.Outcome == CombatOutcome.InProgress)
                {
                    clock.Advance(combat, frame());
                    int from = random.Next(GridBoard.SlotCount);
                    int to = random.Next(GridBoard.SlotCount);
                    if (random.Next(3) == 0 && combat.Outcome == CombatOutcome.InProgress && board.TryMoveSlot(from, to))
                    {
                        moves.Enqueue((combat.Ticks, from, to));
                    }
                }

                Assert.Greater(moves.Count, 10);

                GridBoard replayBoard = Board(9);
                var replay = new CombatContext(replayBoard, Stage.Waves[29]);
                while (replay.Outcome == CombatOutcome.InProgress)
                {
                    while (moves.Count > 0 && moves.Peek().tick == replay.Ticks)
                    {
                        var move = moves.Dequeue();
                        Assert.IsTrue(replayBoard.TryMoveSlot(move.from, move.to));
                    }

                    replay.Tick(CombatClock.Step);
                }

                Assert.AreEqual(Summary(combat, board), Summary(replay, replayBoard));
            }
        }

        [Test]
        public void 시간_초과까지_계산한_횟수는_서버가_받는_범위_안이다()
        {
            // 1/60을 계속 더하면 오차가 쌓여 한 번 더 계산할 수 있음, 서버는 (제한 시간 × 60 + 1)번째 조작까지 받음
            for (int wave = 1; wave <= 15; wave++)
            {
                var combat = new CombatContext(new GridBoard(), Stage.Waves[wave - 1]);
                new CombatClock().Advance(combat, 1000f);
                Assert.AreEqual(CombatOutcome.TimedOut, combat.Outcome);
                Assert.That(combat.Ticks, Is.InRange(combat.TimeLimit * 60f, combat.TimeLimit * 60f + 1f), "웨이브 " + wave);
            }
        }
    }
}
