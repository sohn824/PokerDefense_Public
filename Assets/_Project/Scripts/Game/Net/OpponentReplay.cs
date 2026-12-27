using System;
using System.Collections.Generic;
using System.Linq;

namespace PokerDefense.Game
{
    /**
     * OpponentReplay - 서버가 전해 준 상대의 카드, 손패, 조작으로 상대의 보드와 전투를 이 기기에서 한 벌 더 계산함
     *
     * 전투에 무작위가 없고 계산 간격도 같으므로, 같은 조작을 같은 시점(Tick)에 넣으면 상대가 본 것과 똑같이 진행됨
     * 하우스 룰 효과는 라이프, 조커, 연속 클리어에도 달려 있어 상대의 진행(StageContext)도 따로 셈
     * 조작이 도착하는 데 걸리는 시간이 있어 상대보다 1초 늦게 재생함
     *
     * 이미 지나간 시점의 조작이 늦게 오면, 그 웨이브를 시작할 때로 돌아가 처음부터 다시 계산해 따라잡음
     * (늦은 조작이 오고 있는지는 미리 알 수 없어 기다리지 못함)
     */
    public sealed class OpponentReplay
    {
        const double Delay = 1;
        const double LateStep = 0.5;   // 조작이 늦게 올 때마다 재생을 더 늦추는 시간
        const double TicksPerSecond = 60;

        // 한 번에 계산하는 횟수 (따라잡느라 내 화면이 멈추지 않도록 10초 분량씩 나눔)
        const int MaxTicksPerAdvance = 600;

        // 웨이브 하나를 다시 계산하는 데 필요한 것 (받은 것과 시작할 때의 상태)
        sealed class WaveLog
        {
            public int Number;
            public MatchHouseTurn Turn;         // 이 웨이브 앞에서 고른 카드 (없으면 null)
            public MatchHand Hand;              // 공개되기 전이면 null
            public WaveDefinition Definition;   // 전투를 시작하기 전이면 null
            public readonly List<MatchAction> Actions = new List<MatchAction>();

            public UnitInstance[] StartBoard;
            public StageContext StartStage;
            public int StartPicks;
        }

        readonly HandUnitTable table;
        readonly List<WaveLog> waves = new List<WaveLog>();
        StageContext stage;
        double opponentSeconds;   // 상대의 마지막 웨이브 전투가 지금 몇 초째인지 어림한 값

        // 계산하는 중인 웨이브 (앞 웨이브를 아직 못 끝냈으면 마지막 웨이브보다 뒤처짐)
        int position = -1;
        int applied;              // Actions에서 보드에 넣은 개수
        UnitInstance pending;     // 상대의 배치 대기 유닛
        int pendingCopies;        // pending 뒤에 이어서 나올 같은 유닛 수
        bool triedPending;        // 이번 웨이브에 대기 유닛을 놓거나 버리려 했는지

        // stage - 상대가 판을 시작할 때의 상태
        public OpponentReplay(HandUnitTable table, StageContext stage)
        {
            this.table = table;
            this.stage = stage;
            House = new HouseRun(1, table);
        }

        public GridBoard Board { get; private set; } = new GridBoard();

        // 상대가 고른 하우스 룰 카드 (후보는 서버가 정하므로 시드는 쓰지 않음)
        public HouseRun House { get; private set; }

        // 상대의 라이프, 조커, 연속 클리어
        public StageContext Stage => stage;

        // 이번 웨이브의 첫 계산 전이면 null
        public CombatContext Combat { get; private set; }

        // 따라잡는 중인지 (보드와 적이 옛 상태이므로 화면은 마지막 그림을 그대로 둠)
        public bool IsCatchingUp { get; private set; }

        // 마지막 계산 뒤로 지난 시간(초), 적을 이만큼 앞선 위치에 그려 움직임이 끊겨 보이지 않게 함
        public float SecondsSinceTick => Combat == null || Combat.Outcome != CombatOutcome.InProgress ? 0f
            : (float)Math.Min(Math.Max(opponentSeconds - Delay - Combat.Ticks / TicksPerSecond, 0), CombatClock.Step);

        int Ticks => Combat == null ? 0 : Combat.Ticks;
        bool IsLast => position == waves.Count - 1;
        bool IsFinished => Combat != null && Combat.Outcome != CombatOutcome.InProgress;
        double Target => IsLast ? (opponentSeconds - Delay) * TicksPerSecond : double.MaxValue;

        // BeginWave - 새 웨이브를 준비함 (앞 웨이브를 끝까지 계산한 뒤에 넘어감)
        // turn - 이 웨이브 앞에서 고른 하우스 룰 카드 (없으면 null)
        public void BeginWave(int number, MatchHouseTurn turn = null)
        {
            waves.Add(new WaveLog { Number = number, Turn = turn });
            if (position < 0)
            {
                Enter(0);
            }
        }

        // Reveal - 상대가 확정한 손패를 받음 (족보의 유닛이 배치 대기가 됨)
        public void Reveal(MatchHand hand)
        {
            waves[waves.Count - 1].Hand = hand;
            if (IsLast)
            {
                Summon();
            }
        }

        public void StartCombat(WaveDefinition definition)
        {
            waves[waves.Count - 1].Definition = definition;
            opponentSeconds = 0;
        }

        // Act - 상대의 조작을 받음 (서버가 순서대로 전함)
        // 끊겼다 이어지면 앞 웨이브의 조작이 새 웨이브를 시작한 뒤에 올 수 있음
        public void Act(MatchAction action)
        {
            int index = waves.FindIndex(wave => wave.Number == action.Wave);
            waves[index].Actions.Add(action);
            bool current = index == waves.Count - 1;
            if (index < position || index == position && action.Tick < Ticks)
            {
                opponentSeconds -= current ? LateStep : 0;
                Enter(index, true);
            }

            // 상대가 어림한 것보다 앞서 있음
            if (current)
            {
                opponentSeconds = Math.Max(opponentSeconds, action.Tick / TicksPerSecond);
            }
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

            int left = MaxTicksPerAdvance;
            while (Run(ref left) && IsLast == false)
            {
                Enter(position + 1);
            }

            IsCatchingUp = IsLast == false || waves[position].Definition != null && IsFinished == false && Ticks + 1 <= Target;
        }

        // Run - 지금 웨이브를 left번까지 계산함 (전투를 끝냈거나 할 전투가 없으면 true)
        bool Run(ref int left)
        {
            WaveDefinition definition = waves[position].Definition;
            Apply(Ticks);
            for (; definition != null && IsFinished == false && Ticks + 1 <= Target; left--)
            {
                if (left == 0)
                {
                    return false;
                }

                Combat ??= NewCombat(definition);
                Combat.Tick(CombatClock.Step);
                if (IsFinished)
                {
                    FinishCombat();
                }

                Apply(Ticks);
            }

            return definition == null || IsFinished;
        }

        // Enter - index번째 웨이브의 처음으로 감
        // again - 이미 계산한 웨이브를 다시 할 때, 그 웨이브를 시작할 때의 상태로 되돌림
        void Enter(int index, bool again = false)
        {
            WaveLog wave = waves[index];
            if (again)
            {
                Restore(wave);
            }
            else
            {
                wave.StartBoard = Board.Slots.ToArray();
                wave.StartStage = stage.Copy();
                wave.StartPicks = House.Picks.Count;
            }

            position = index;
            applied = 0;
            pending = null;
            pendingCopies = 0;
            triedPending = false;
            Combat = null;

            if (wave.Turn != null && wave.Turn.OpponentCard != MatchHouseTurn.NoCard)
            {
                TakeCard(HouseCard.All[wave.Turn.OpponentCard], unchecked((int)wave.Turn.Random));
            }

            Board.ClearSummoned();
            if (wave.Hand != null)
            {
                Summon();
            }
        }

        void Restore(WaveLog wave)
        {
            Board = new GridBoard();
            for (int i = 0; i < wave.StartBoard.Length; i++)
            {
                if (wave.StartBoard[i] != null)
                {
                    Board.TryPlace(i, wave.StartBoard[i]);
                }
            }

            stage = wave.StartStage.Copy();
            House = new HouseRun(1, table, House.Picks.Take(wave.StartPicks));
        }

        void TakeCard(HouseCard card, int seed)
        {
            House.Add(card);
            var random = new Random(seed);
            for (int left = stage.ApplyHouseCard(House.Rule, card); left > 0 && Board.PromoteRandom(random) >= 0; left--)
            {
            }
        }

        void Summon()
        {
            WaveLog wave = waves[position];
            pending = HouseRule.SummonOf(table.GetDefinition(wave.Hand.Category), House.Rule, wave.Number);
            pendingCopies = House.Rule?.IsSummonTwice(wave.Number) == true ? 1 : 0;
        }

        // 준비를 마친 상대의 상태로 전투를 만듦 (손패에 쓴 조커와 손패 기록도 이때 반영함)
        CombatContext NewCombat(WaveDefinition definition)
        {
            MatchHand hand = waves[position].Hand;
            bool usedJoker = hand.JokerSlot != MatchHand.NoJoker;
            if (usedJoker)
            {
                stage.TryUseJoker();
            }

            stage.RecordHand(hand.Category);
            return new CombatContext(Board, definition, null, House.Rule, HouseMoment.Of(stage, hand.Category, hand.Exchanged.Count, usedJoker));
        }

        // 라이프가 0이면 상대는 이미 진 것이라 진행을 더 세지 않음
        void FinishCombat()
        {
            if (stage.IsGameOver == false)
            {
                stage.ApplyResult(Combat.Outcome, Combat.LifeDamage, Combat.UnresolvedBosses, Combat.BonusJokers);
                stage.ApplyHouseResult(House.Rule, Combat.Outcome, Combat.BonusJokers);
            }
        }

        // tick까지의 조작을 순서대로 넣음 (전투가 끝났으면 남은 조작을 모두 넣음)
        void Apply(int tick)
        {
            List<MatchAction> actions = waves[position].Actions;
            while (applied < actions.Count && (IsFinished || actions[applied].Tick <= tick))
            {
                Apply(actions[applied]);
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
                    triedPending = true;
                    if (pending != null && Board.TryPlace(from, pending) != PlacementResult.Rejected)
                    {
                        NextPending();
                        Board.MarkSummoned(from);
                    }

                    break;

                case MatchActionType.Replace:
                    triedPending = true;
                    UnitInstance replaced = Board[from];
                    if (Board.TryReplace(from, replaced, pending))
                    {
                        NextPending();
                        Board.MarkSummoned(from);
                        RewardRetire(replaced);
                    }

                    break;

                case MatchActionType.Discard:
                    triedPending = true;
                    if (pending != null)
                    {
                        UnitInstance discarded = pending;
                        NextPending();
                        RewardRetire(discarded);
                    }

                    break;

                case MatchActionType.Move: Board.TryMoveSlot(from, to); break;
                case MatchActionType.Swap: Board.TrySwapSlots(from, to); break;
                case MatchActionType.Merge: Board.TryMergeSlots(from, to); break;
                case MatchActionType.Combine:
                    Board.TryCombine(from, to, Board[from], Board[to], table.FindCombination(Board[from], Board[to]));
                    break;

                case MatchActionType.Retire:
                    // 대기 유닛이 있으면 퇴장시킬 수 없음 (놓으려 한 적이 없으면 손패를 확정하기 전에 한 퇴장임)
                    UnitInstance retired = Board[from];
                    if (retired != null && (pending == null || triedPending == false))
                    {
                        Board.ClearAt(from);
                        RewardRetire(retired);
                    }

                    break;
            }
        }

        void NextPending()
        {
            pending = pendingCopies > 0 ? UnitInstance.Restore(pending.Definition, pending.Star) : null;
            pendingCopies = 0;
        }

        void RewardRetire(UnitInstance unit)
        {
            stage.MarkRetired();
            stage.AddRetirePoints(House.Rule?.RetirePointsOf(unit.RetirePoints) ?? unit.RetirePoints);
        }
    }
}
