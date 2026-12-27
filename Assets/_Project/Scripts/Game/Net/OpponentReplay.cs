using System;
using System.Collections.Generic;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    /**
     * OpponentReplay - 서버가 전해 준 상대의 손패와 조작으로 상대의 보드와 전투를 이 기기에서 한 벌 더 계산함
     *
     * 전투에 무작위가 없고 계산 간격도 같으므로, 같은 조작을 같은 시점(Tick)에 넣으면 상대가 본 것과 똑같이 진행됨
     * 조작이 도착하는 데 걸리는 시간이 있어 상대보다 1초 늦게 재생함
     *
     * 이미 지나간 시점의 조작이 늦게 오면, 웨이브 시작 때의 보드로 돌아가 처음부터 다시 계산해 따라잡음
     * (늦은 조작이 오고 있는지는 미리 알 수 없어 기다리지 못함)
     */
    public sealed class OpponentReplay
    {
        const double Delay = 1;
        const double LateStep = 0.5;   // 조작이 늦게 올 때마다 재생을 더 늦추는 시간
        const double TicksPerSecond = 60;

        // 한 번에 계산하는 횟수 (따라잡느라 내 화면이 멈추지 않도록 10초 분량씩 나눔)
        const int MaxTicksPerAdvance = 600;

        readonly HandUnitTable table;

        // 이번 웨이브 (다시 계산할 때 처음부터 쓰므로 웨이브가 끝날 때까지 보관함)
        readonly UnitInstance[] startBoard = new UnitInstance[GridBoard.SlotCount];
        readonly List<(int tick, MatchAction action)> actions = new List<(int, MatchAction)>();
        HandCategory? hand;
        WaveDefinition wave;      // 전투를 시작하기 전이면 null
        double opponentSeconds;   // 상대의 전투가 지금 몇 초째인지 어림한 값

        int applied;              // actions에서 보드에 넣은 개수
        UnitInstance pending;     // 상대의 배치 대기 유닛

        public OpponentReplay(HandUnitTable table)
        {
            this.table = table;
        }

        public GridBoard Board { get; private set; } = new GridBoard();

        // 첫 계산 전이면 null
        public CombatContext Combat { get; private set; }

        // 따라잡는 중인지 (보드와 적이 옛 상태이므로 화면은 마지막 그림을 그대로 둠)
        public bool IsCatchingUp { get; private set; }

        // 마지막 계산 뒤로 지난 시간(초), 적을 이만큼 앞선 위치에 그려 움직임이 끊겨 보이지 않게 함
        public float SecondsSinceTick => Combat == null || Combat.Outcome != CombatOutcome.InProgress ? 0f
            : (float)Math.Min(Math.Max(opponentSeconds - Delay - Combat.Ticks / TicksPerSecond, 0), CombatClock.Step);

        int Ticks => Combat == null ? 0 : Combat.Ticks;

        // BeginWave - 남은 조작을 모두 넣어 앞 웨이브의 보드를 마무리하고 새 웨이브를 준비함
        public void BeginWave()
        {
            Apply(int.MaxValue);
            for (int i = 0; i < startBoard.Length; i++)
            {
                startBoard[i] = Board[i];
            }

            actions.Clear();
            applied = 0;
            hand = null;
            pending = null;
            wave = null;
            Combat = null;
            IsCatchingUp = false;
        }

        // Reveal - 상대가 확정한 족보의 유닛을 배치 대기로 둠
        public void Reveal(HandCategory category)
        {
            hand = category;
            pending = new UnitInstance(table.GetDefinition(category));
        }

        public void StartCombat(WaveDefinition definition)
        {
            wave = definition;
            opponentSeconds = 0;
        }

        // Act - 상대의 조작을 받음 (서버가 순서대로 전함)
        // currentWave - 지금 웨이브, 끊겼다 이어진 상대의 앞 웨이브 조작은 새 웨이브 시작 때 한 것으로 침
        public void Act(MatchAction action, int currentWave)
        {
            int tick = action.Wave < currentWave ? 0 : action.Tick;
            actions.Add((tick, action));
            if (tick < Ticks)
            {
                opponentSeconds -= LateStep;
                Restart();
            }

            // 상대가 어림한 것보다 앞서 있음
            opponentSeconds = Math.Max(opponentSeconds, tick / TicksPerSecond);
        }

        // Advance - seconds만큼 시간을 흘려 재생함
        // calculate - false면 시간만 흘리고, 다음에 true로 부를 때 밀린 만큼 따라잡음
        public void Advance(double seconds, bool calculate = true)
        {
            opponentSeconds += seconds;
            if (calculate == false)
            {
                return;
            }

            Apply(Ticks);
            if (wave == null)
            {
                return;
            }

            double target = (opponentSeconds - Delay) * TicksPerSecond;
            for (int i = 0; i < MaxTicksPerAdvance && Ticks + 1 <= target; i++)
            {
                Combat ??= new CombatContext(Board, wave);
                if (Combat.Outcome != CombatOutcome.InProgress)
                {
                    break;
                }

                Combat.Tick(CombatClock.Step);
                Apply(Combat.Outcome == CombatOutcome.InProgress ? Ticks : int.MaxValue);
            }

            IsCatchingUp = Ticks + 1 <= target && (Combat == null || Combat.Outcome == CombatOutcome.InProgress);
        }

        void Restart()
        {
            Board = new GridBoard();
            for (int i = 0; i < startBoard.Length; i++)
            {
                if (startBoard[i] != null)
                {
                    Board.TryPlace(i, startBoard[i]);
                }
            }

            pending = hand.HasValue ? new UnitInstance(table.GetDefinition(hand.Value)) : null;
            applied = 0;
            Combat = null;
            IsCatchingUp = true;
        }

        // tick까지의 조작을 순서대로 넣음
        void Apply(int tick)
        {
            while (applied < actions.Count && actions[applied].tick <= tick)
            {
                Apply(actions[applied].action);
                applied++;
            }
        }

        // 서버가 상대의 손패를 대신 확정하면 할 수 없게 된 조작이 섞여 올 수 있음, 상대 기기처럼 건너뜀
        void Apply(MatchAction action)
        {
            int from = action.From;
            int to = action.To;
            switch (action.Type)
            {
                case MatchActionType.Place:
                    if (pending != null && Board.TryPlace(from, pending) != PlacementResult.Rejected)
                    {
                        pending = null;
                    }

                    break;

                case MatchActionType.Replace:
                    if (Board.TryReplace(from, Board[from], pending))
                    {
                        pending = null;
                    }

                    break;

                case MatchActionType.Discard: pending = null; break;
                case MatchActionType.Move: Board.TryMoveSlot(from, to); break;
                case MatchActionType.Swap: Board.TrySwapSlots(from, to); break;
                case MatchActionType.Merge: Board.TryMergeSlots(from, to); break;
                case MatchActionType.Combine:
                    Board.TryCombine(from, to, Board[from], Board[to], table.FindCombination(Board[from], Board[to]));
                    break;

                case MatchActionType.Retire: Board.ClearAt(from); break;
            }
        }
    }
}
