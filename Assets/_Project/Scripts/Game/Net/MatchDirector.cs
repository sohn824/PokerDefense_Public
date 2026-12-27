using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * MatchDirector - 대전 판에서 서버의 진행과 게임을 맞춤 (대전 판이 아니면 꺼짐)
     *
     * 서버 -> 게임
     *   웨이브 시작 - 서버가 준 카드로 다음 라운드를 엶
     *   전투 시작 - 두 사람이 함께 전투를 시작함
     *   하우스 룰 후보 - 선택 창을 띄움 (고른 자리는 HouseRuleScreen이 보냄)
     *   하우스 룰 공개 - 내가 고른 카드의 효과를 반영함
     * 게임 -> 서버
     *   손패 확정, 성공한 보드 조작, 전투 결과를 보냄 (준비 완료는 CombatScreen의 버튼이 보냄)
     *
     * 두 사람의 웨이브별 라이프와 합계도 모아 결과 화면(MatchResultScreen)에 넘김
     *
     * 준비 시간과 추가 시간을 다 쓰면 지금 손패로 확정하고 빈칸에 놓은 뒤 준비 완료를 보냄
     * 연결이 끊기거나 게임이 멈춰 그 전에 서버가 처음 손패로 대신 확정했으면, 웨이브 시작 때로 되돌려 그 손패로 다시 맞춤
     */
    public sealed class MatchDirector : MonoBehaviour
    {
        const int TicksPerSecond = 60;

        [SerializeField] GameFlowController flow;
        [SerializeField] RoundController round;
        [SerializeField] PlacementController placement;
        [SerializeField] CombatController combat;
        [SerializeField] StageController stage;

        MatchClient client;

        // 이번 웨이브를 시작할 때의 상태 (서버의 손패로 다시 맞출 때 되돌림)
        readonly UnitInstance[] startBoard = new UnitInstance[GridBoard.SlotCount];
        int startJokers;
        int startRetirePoints;
        HandCategory? startLastHand;
        int startHandStreak;

        // 이번 웨이브에 한 보드 조작과, 그중 손패를 확정하기 전에 한 수 (아직 확정하지 않았으면 -1)
        readonly List<(MatchActionType type, int from, int to)> actions = new List<(MatchActionType, int, int)>();
        int actionsBeforeHand;

        bool fought;     // 이번 웨이브의 전투를 시작했는지 (내 전투가 먼저 끝나도 다음 웨이브까지 true)
        bool replaying;  // 이미 보낸 조작을 다시 하는 중 (서버에 또 보내지 않음)

        // 웨이브가 끝났을 때의 라이프 (0번이 1웨이브, 끝나지 않은 웨이브는 -1)
        public int[] LifeByWave { get; } = NoLives();
        public int[] OpponentLifeByWave { get; } = NoLives();

        public int Life => stage.Stage.Life;
        public int TotalDamage { get; private set; }
        public uint TotalCombatMs { get; private set; }

        // 마지막으로 받은 상대 상태 (대전이 끝나면 MatchClient는 비우므로 따로 보관함)
        public MatchOpponentState Opponent { get; private set; } = new MatchOpponentState { Life = StageController.MatchLife };

        static int[] NoLives()
        {
            int[] lives = new int[StageController.MatchWaves];
            Array.Fill(lives, -1);
            return lives;
        }

        void Awake()
        {
            if (GameSession.IsMatch == false)
            {
                enabled = false;
                return;
            }

            client = MatchSession.Client;
            client.WaveStarted += OnWaveStarted;
            client.HandConfirmed += OnHandConfirmed;
            client.CombatStarted += OnCombatStarted;
            client.OpponentChanged += OnOpponentChanged;
            client.HouseOffered += flow.BeginMatchPick;
            client.HouseRevealed += OnHouseRevealed;
            round.Evaluated += OnEvaluated;
            placement.Acted += OnActed;
            combat.CombatFinished += OnCombatFinished;

            // 첫 라운드는 GameFlowController가 엶
            BeginWave();
        }

        void OnOpponentChanged()
        {
            Opponent = client.OpponentState;
            if (client.OpponentWaveDamage.HasValue)
            {
                LifeByWave[client.Wave.Wave - 1] = Life;
                OpponentLifeByWave[client.Wave.Wave - 1] = Opponent.Life;
            }
        }

        void OnDestroy()
        {
            if (client == null)
            {
                return;
            }

            client.WaveStarted -= OnWaveStarted;
            client.HandConfirmed -= OnHandConfirmed;
            client.CombatStarted -= OnCombatStarted;
            client.OpponentChanged -= OnOpponentChanged;
            client.HouseOffered -= flow.BeginMatchPick;
            client.HouseRevealed -= OnHouseRevealed;
            round.Evaluated -= OnEvaluated;
            placement.Acted -= OnActed;
            combat.CombatFinished -= OnCombatFinished;
        }

        void Update()
        {
            if (client.Wave != null && client.IsReady == false && fought == false && MatchSession.Now >= client.BankEndsAt)
            {
                FinishPreparing();
            }

            if (client.HouseOffer != null && client.IsPicked == false)
            {
                // 서버는 유닛 공격력 같은 값의 한도를 몰라 고를 수 없는 카드를 줄 수 있으므로, 시간이 다 되면 여기서 먼저 고름
                int slot = FirstHouseSlot();
                if (slot == MatchHouseTurn.NoCard || MatchSession.Now >= client.PickEndsAt)
                {
                    client.PickHouse(slot);
                }
            }
        }

        // 고를 수 있는 첫 후보 (없으면 NoCard)
        int FirstHouseSlot()
        {
            int slot = Array.FindIndex(client.HouseOffer.Cards, card => stage.CanPickHouseCard(HouseCard.All[card]));
            return slot < 0 ? MatchHouseTurn.NoCard : slot;
        }

        void OnHouseRevealed(MatchHouseTurn turn)
        {
            if (turn.Card != MatchHouseTurn.NoCard)
            {
                stage.TakeHouseCard(HouseCard.All[turn.Card], unchecked((int)turn.Random));
            }
        }

        void BeginWave()
        {
            for (int i = 0; i < startBoard.Length; i++)
            {
                startBoard[i] = placement.Board[i];
            }

            startJokers = stage.Stage.Jokers;
            startRetirePoints = stage.Stage.RetirePoints;
            startLastHand = stage.Stage.LastHand;
            startHandStreak = stage.Stage.HandStreak;
            actions.Clear();
            actionsBeforeHand = -1;
            fought = false;
        }

        void OnWaveStarted()
        {
            BeginWave();
            flow.StartMatchRound(client.Wave.Deal);
        }

        void OnEvaluated(HandResult result)
        {
            if (replaying)
            {
                return;
            }

            actionsBeforeHand = actions.Count;
            List<int> exchanged = new List<int>();
            int joker = MatchHand.NoJoker;
            foreach (RoundAction action in round.Actions)
            {
                if (action.Type == RoundActionType.Exchange)
                {
                    exchanged.AddRange(action.Indices);
                }
                else if (action.Type == RoundActionType.PlaceJoker)
                {
                    joker = action.Indices[0];
                }
            }

            client.ConfirmHand(exchanged, joker, result.Category);
        }

        void OnActed(MatchActionType type, int from, int to)
        {
            if (replaying == false)
            {
                actions.Add((type, from, to));
                client.SendAction(fought ? combat.LatestCombatContext.Ticks : 0, type, from, to);
            }
        }

        void OnHandConfirmed(MatchHandConfirmed confirmed)
        {
            if (confirmed.Automatic == false)
            {
                return;
            }

            // 서버는 교체도 조커도 없는 처음 손패로 확정함
            if (round.UsedExchanges > 0 || round.HasJoker)
            {
                Rewind();
            }

            FinishPreparing();
        }

        // Rewind - 웨이브 시작 때로 돌아가 처음 손패로 확정하고, 이번 웨이브에 한 보드 조작을 순서대로 다시 함
        // 손패가 바뀌어 더는 할 수 없는 조작은 건너뜀
        void Rewind()
        {
            replaying = true;
            try
            {
                stage.RewindWave(startJokers, startRetirePoints, startLastHand, startHandStreak);
                placement.Rewind(startBoard);
                round.SetNextDeckTop(client.Wave.Deal);
                round.StartRound();
                for (int i = 0; i < actions.Count; i++)
                {
                    if (i == actionsBeforeHand)
                    {
                        round.ConfirmHand();
                    }

                    Apply(actions[i].type, actions[i].from, actions[i].to);
                }

                round.ConfirmHand();
            }
            finally
            {
                replaying = false;
            }
        }

        void Apply(MatchActionType type, int from, int to)
        {
            switch (type)
            {
                case MatchActionType.Place: placement.TryPlace(from); break;
                case MatchActionType.Replace: placement.TryReplacePending(from, placement.Board[from]); break;
                case MatchActionType.Discard: placement.TryDiscardPending(); break;
                case MatchActionType.Move: placement.TryMoveSlot(from, to); break;
                case MatchActionType.Swap: placement.TrySwapSlots(from, to); break;
                case MatchActionType.Merge: placement.TryMergeSlots(from, to); break;
                case MatchActionType.Combine: placement.TryCombineSlots(from, to, placement.Board[from], placement.Board[to]); break;
                case MatchActionType.Retire: placement.TryRetireSlot(from); break;
            }
        }

        // FinishPreparing - 남은 준비를 대신 마치고 준비 완료를 보냄 (이미 마친 것은 건너뜀)
        void FinishPreparing()
        {
            round.ConfirmHand();
            while (placement.Pending != null)
            {
                if (TryPlacePending() == false)
                {
                    placement.TryDiscardPending();
                }
            }

            client.SendReady();
        }

        // 빈칸에 놓고, 빈칸이 없으면 합칠 수 있는 유닛에 합침
        bool TryPlacePending()
        {
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (placement.Board[i] == null)
                {
                    return placement.TryPlace(i);
                }
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (placement.TryPlace(i))
                {
                    return true;
                }
            }

            return false;
        }

        void OnCombatStarted()
        {
            FinishPreparing();
            fought = true;
            combat.StartCombat();
        }

        // 보스를 놓치면 라이프를 모두 잃으므로 실제로 잃은 라이프와 비교해 큰 쪽을 보냄
        void OnCombatFinished(CombatOutcome outcome, int unresolved)
        {
            CombatContext context = combat.LatestCombatContext;
            int damage = Math.Max(context.LifeDamage, stage.Stage.LastLifeLost);
            uint combatMs = (uint)(context.Ticks * 1000L / TicksPerSecond);
            TotalDamage += damage;
            TotalCombatMs += combatMs;
            client.SendResult(damage, combatMs);
        }
    }
}
