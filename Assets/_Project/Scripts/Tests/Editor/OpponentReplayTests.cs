using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;

namespace PokerDefense.Tests
{
    /**
     * OpponentReplayTests - 상대의 조작이 늦게 도착해도 재생 결과가 상대의 실제 전투와 같은지 검사하는 클래스
     */
    public class OpponentReplayTests
    {
        static StageDefinition Stage => AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset");
        static HandUnitTable Table => AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");

        static string Slots(GridBoard board) => string.Join(",", board.Slots.Select(unit => unit == null ? "-" : unit.Definition.Id + unit.Star));

        // 지연 0.3초, 전투 5초째부터 2초 동안 끊겼다가 밀린 것이 한꺼번에 도착, 상대 게임이 1.5초 늦게 시작
        [TestCase(0.3, false, 0.0)]
        [TestCase(0.3, true, 0.0)]
        [TestCase(0.3, false, 1.5)]
        public void 조작이_늦게_와도_상대의_전투와_같다(double latency, bool stall, double startLate)
        {
            const double Frame = 1 / 50.0;
            var random = new Random(5);
            var replay = new OpponentReplay(Table);
            var board = new GridBoard();
            int sequence = 0;
            foreach (int wave in new[] { 1, 5, 15 })
            {
                replay.BeginWave();
                Assert.AreEqual(Slots(board), Slots(replay.Board), "앞 웨이브를 마친 보드");

                var sent = new Queue<(double at, MatchAction action)>();
                void Send(double now, int tick, MatchActionType type, int from, int to)
                {
                    double at = now + latency;
                    sent.Enqueue((stall && at >= 5 && at < 7 ? 7 : at,
                        new MatchAction { Wave = wave, Sequence = sequence++, Tick = tick, Type = type, From = from, To = to }));
                }

                HandCategory hand = (HandCategory)(wave % 5 + 2);
                replay.Reveal(hand);
                int slot = Enumerable.Range(0, GridBoard.SlotCount).First(i => board[i] == null);
                board.TryPlace(slot, new UnitInstance(Table.GetDefinition(hand)));
                Send(-latency, 0, MatchActionType.Place, slot, 0);

                WaveDefinition definition = Stage.Waves[wave - 1];
                replay.StartCombat(definition);
                var combat = new CombatContext(board, definition);
                var clock = new CombatClock();
                double time = 0;
                for (; combat.Outcome == CombatOutcome.InProgress || sent.Count > 0; time += Frame)
                {
                    while (sent.Count > 0 && sent.Peek().at <= time)
                    {
                        replay.Act(sent.Dequeue().action, wave);
                    }

                    replay.Advance(Frame);
                    if (time >= startLate && combat.Outcome == CombatOutcome.InProgress)
                    {
                        clock.Advance(combat, (float)Frame);
                        int from = random.Next(GridBoard.SlotCount);
                        int to = random.Next(GridBoard.SlotCount);
                        if (random.Next(20) == 0 && board.TryMoveSlot(from, to))
                        {
                            Send(time, combat.Ticks, MatchActionType.Move, from, to);
                        }
                    }
                }

                // 웨이브 결과를 보여 주는 3초 안에 재생도 끝나야 함
                for (double end = time + 3; time < end; time += Frame)
                {
                    replay.Advance(Frame);
                }

                Assert.AreEqual((combat.Outcome, combat.Ticks, combat.LifeDamage, Slots(board)),
                    (replay.Combat.Outcome, replay.Combat.Ticks, replay.Combat.LifeDamage, Slots(replay.Board)), "웨이브 " + wave);
            }
        }
    }
}
