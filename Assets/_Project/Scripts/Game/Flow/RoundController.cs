using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * RoundController
     *
     * RoundContext를 씬에서 구동하는 MonoBehaviour
     * 라운드마다 새 시드로 RoundContext를 만들고, 손패·단계·확률이 바뀌면 이벤트로 알림
     * 화면(RoundScreen·HandOddsScreen)은 이 클래스의 이벤트를 받아 갱신되고,
     * 버튼 입력은 이 클래스의 메서드를 불러 전달함
     * 반대로 이 클래스는 UI 쪽을 참조하지 않음 (UI를 바꿔도 이 클래스는 고칠 필요 없음)
     * 조커 넣기는 보유 조커(StageController)를 1장 쓰고 손패 한 자리를 조커로 바꿈
     */
    public sealed class RoundController : MonoBehaviour
    {
        // 보유 조커 수를 가진 곳 (조커 넣기에서 1장 씀)
        [SerializeField] StageController stage;

        // 라운드마다 덱 시드를 뽑는 난수
        readonly System.Random seedSource = new System.Random();

        // 이번 라운드의 손패·교체 상태 (첫 StartRound 전에는 null)
        RoundContext round;
        // 교체 확률 계산 Worker
        HandOddsWorker oddsWorker;
        // 손패 버전 (손패나 덱이 바뀔 때마다 InvalidateOdds에서 1 증가, 확률 요청이 어느 손패 기준인지 구분용)
        int handVersion;
        // 다음 라운드 덱 맨 위에 올릴 카드 (튜토리얼이 정함, 없으면 null)
        IReadOnlyList<Card> nextTop;

        // 손패가 바뀌었을 때 발생하는 이벤트 (새 라운드·일반 교체·강제 손패)
        public event Action<IReadOnlyList<Card>> HandChanged;
        // 새 라운드(Exchange)·손패 확정(Place) 때 발생하는 이벤트
        public event Action<RoundPhase> PhaseChanged;
        // 족보 확정 때 발생하는 이벤트 (GameFlowController·PlacementController·RunJournal·RoundScreen이 구독)
        public event Action<HandResult> Evaluated;
        // 확률 결과(또는 실패)가 나왔을 때 발생하는 이벤트
        public event Action OddsChanged;
        // 조커를 넣었을 때 발생하는 이벤트 (인자: 넣은 자리, RunJournal이 구독, 손패 갱신은 HandChanged로 따로 옴)
        public event Action<int> JokerPlaced;

        // 지금 확률 계산 상태 (Worker가 아직 없으면 Idle)
        public HandOddsState OddsState => oddsWorker?.State ?? HandOddsState.Idle;
        // 확률 계산 결과 (OddsState가 Ready일 때만 값이 있음)
        public IReadOnlyList<HandOddsEntry> Odds => oddsWorker?.Result;

        // 이번 라운드 덱 셔플 시드 (RunJournal 기록용)
        public int LastSeed { get; private set; }

        // 이번 라운드에서 성공한 행동 기록 (이어하기 저장용, 라운드 시작 전에는 빈 목록)
        public IReadOnlyList<RoundAction> Actions => round == null ? Array.Empty<RoundAction>() : round.Actions;

        // 시드와 행동 기록만으로 이번 라운드를 재현할 수 있는지 (라운드 시작 전이거나 ForceHand를 쓰면 false)
        public bool IsReplayable => round != null && round.IsReplayable;

        public IReadOnlyList<Card> Hand => round.Hand;

        // 고른 자리들을 일반 교체했을 때 족보별 경우의 수를 지금 스레드에서 바로 계산함 (라운드 시작 전 등 계산할 수 없으면 null)
        // 화면이 멈출 수 있어 게임에서는 RequestOdds(Worker 스레드)를 쓰고, 이 메서드는 HandOddsThreadingTests의 기준값으로만 씀
        public IReadOnlyList<HandOddsEntry> FindExchangeOdds(IReadOnlyList<int> indices)
            => round?.FindExchangeOdds(indices);

        // index 자리가 일반 교체로 이미 바뀌어 잠겼는지
        public bool IsLocked(int index) => round != null && round.IsLocked(index);

        // 이번 손패에 조커를 넣었는지
        public bool HasJoker => round != null && round.HasJoker;

        // index 자리가 조커인지
        public bool IsJoker(int index) => round != null && round.JokerIndex == index;

        // 보유 조커가 있고 index 자리에 조커를 넣을 수 있는지
        public bool CanPlaceJoker(int index) => round != null && stage.Stage.Jokers > 0 && round.CanPlaceJoker(index);

        // index 자리에 조커를 넣었을 때의 족보 (확인 창 표시용, 넣을 수 없는 자리면 예외)
        public HandResult PreviewJoker(int index) => round.PreviewJoker(index);

        // 아직 일반 교체할 수 있는 장수
        public int ExchangeableCount => round == null ? 0 : round.ExchangeableCount;

        // 이번 라운드에 교체한 총 장수 (RunJournal 기록용)
        public int UsedExchanges => round == null ? 0 : round.UsedExchanges;

        // 라운드가 아직 안 열렸으면 Draw Phase로 봄
        public RoundPhase Phase => round == null ? RoundPhase.Draw : round.Phase;

        // 확정한 손패의 족보 (아직 확정하지 않았으면 null)
        public HandCategory? ConfirmedHand => Phase == RoundPhase.Place ? round.Result.Category : (HandCategory?)null;

        // 지금 확정하면 어떤 족보가 되는지 표시용
        public HandResult PreviewHand() => HandEvaluator.Evaluate(round.Hand);

        void OnEnable()
        {
            if (oddsWorker == null)
            {
                oddsWorker = new HandOddsWorker();
            }
        }

        // 비활성화되면 진행 중인 계산과 결과를 버림 (Worker는 다시 켜질 때 재사용하도록 남겨 둠)
        void OnDisable()
        {
            oddsWorker?.Cancel();
        }

        void OnDestroy() => oddsWorker?.Dispose();

        // 매 프레임 Worker 스레드 계산이 끝났는지 확인하고, 결과나 실패가 나오면 OddsChanged 발생 (실패면 예외를 콘솔에 남김)
        void Update()
        {
            if (oddsWorker != null && oddsWorker.Poll())
            {
                if (oddsWorker.Error != null)
                {
                    Debug.LogException(oddsWorker.Error, this);
                }

                OddsChanged?.Invoke();
            }
        }

        // CaptureOdds가 null(지금 계산할 수 없는 조건)이면 Submit이 계산을 취소함
        public void RequestOdds(IReadOnlyList<int> indices)
        {
            oddsWorker?.Submit(round?.CaptureOdds(handVersion, indices));
        }

        // 진행 중인 계산과 이전 결과를 버림
        public void CancelOdds()
        {
            oddsWorker?.Cancel();
        }

        // 손패나 덱이 바뀌었을 때 호출 - 손패 버전을 올리고 진행 중인 계산과 이전 결과를 버림
        void InvalidateOdds()
        {
            handVersion++;
            oddsWorker?.Cancel();
        }

        // 다음 StartRound 한 번만 덱 맨 위에 top 카드를 순서대로 둠 (처음 5장이 손패, 그다음이 교체로 나옴)
        // 호출부는 튜토리얼 (TutorialDirector)
        public void SetNextDeckTop(IReadOnlyList<Card> top)
        {
            nextTop = top;
        }

        // 새 라운드가 시작될 때 호출 (호출부는 GameFlowController)
        // 새 시드로 덱을 셔플하고 5장 뽑아 바로 Exchange 단계로 넘김
        public void StartRound()
        {
            InvalidateOdds();
            LastSeed = seedSource.Next();
            round = nextTop == null ? new RoundContext(LastSeed, ExchangeLimit, ExchangeTurns) : new RoundContext(LastSeed, nextTop, ExchangeLimit, ExchangeTurns);
            nextTop = null;
            round.Draw();

            PhaseChanged?.Invoke(round.Phase);
            HandChanged?.Invoke(round.Hand);
        }

        // 라운드마다 교체할 수 있는 장수 (하우스 룰 카드가 줄이지 않으면 손패 전부)
        int ExchangeLimit => stage.House?.Rule?.ExchangeLimit ?? RoundContext.HandSize;

        // 라운드마다 교체할 수 있는 횟수 (하우스 룰 카드가 줄이지 않으면 제한 없음)
        int ExchangeTurns => stage.House?.Rule?.ExchangeTurns ?? int.MaxValue;

        // 이어하기로 복원한 라운드를 화면에 알리는 중인지
        // 이때 오는 이벤트는 플레이어의 새 행동이 아니므로 딜 연출·소환 컷인을 생략함 (RoundScreen·SummonCutIn)
        public bool IsRestoring { get; private set; }

        // 이어하기 - 저장한 시드와 행동 기록으로 라운드를 재현함 (호출부는 RunSaver)
        // 족보를 확정한 라운드여도 Evaluated는 보내지 않음 (배치 대기 유닛과 최고 족보는 따로 복원하므로)
        public void Restore(int seed, IReadOnlyList<RoundAction> actions)
        {
            RoundContext restored = RoundContext.Replay(seed, actions, ExchangeLimit, ExchangeTurns);
            InvalidateOdds();
            LastSeed = seed;
            round = restored;

            IsRestoring = true;
            try
            {
                PhaseChanged?.Invoke(round.Phase);
                HandChanged?.Invoke(round.Hand);
            }
            finally
            {
                IsRestoring = false;
            }
        }

        // 고른 자리 일반 교체 (교체한 자리는 잠김, 일시정지 중이면 무시)
        public void ExchangeCards(IReadOnlyList<int> indices)
        {
            if (GameSession.IsPaused)
            {
                return;
            }
            round.Exchange(indices);
            InvalidateOdds();

            HandChanged?.Invoke(round.Hand);
        }

        // 보유 조커 1장을 써서 index 자리를 조커로 바꿈 (넣을 수 없거나 일시정지 중이면 false)
        // 조커는 넣는 순간 소모되고 되돌릴 수 없음
        public bool PlaceJoker(int index)
        {
            if (GameSession.IsPaused || CanPlaceJoker(index) == false || stage.TryUseJoker() == false)
            {
                return false;
            }
            round.PlaceJoker(index);
            InvalidateOdds();

            JokerPlaced?.Invoke(index);
            HandChanged?.Invoke(round.Hand);
            return true;
        }

        // 교체를 끝내고 족보 확정 (FinishExchange·Evaluate를 한 번에 실행 -> Place 단계)
        // 일시정지 중이거나 이미 확정해 Exchange 단계가 아니면 무시
        // 같은 프레임에 확정 버튼이 두 번 눌리면 두 번째는 이미 Place 단계라 무시됨
        public void ConfirmHand()
        {
            if (GameSession.IsPaused || Phase != RoundPhase.Exchange)
            {
                return;
            }
            round.FinishExchange();
            InvalidateOdds();

            HandResult result = round.Evaluate();
            // 화면이 이벤트를 받아 하우스 룰 효과를 그리기 전에 기록함
            stage.Stage.RecordHand(result.Category);
            PhaseChanged?.Invoke(round.Phase);
            Evaluated?.Invoke(result);
        }

#if UNITY_EDITOR
        // 지금 강제 손패를 쓸 수 있는지 (Exchange 단계에서만, HandCheatWindow 버튼 표시용)
        public bool CanForceHand => round != null && round.Phase == RoundPhase.Exchange;

        // 개발 전용 - 손패를 넘겨받은 5장으로 강제로 바꿈 (HandCheatWindow가 족보별 예시 손패를 넘김)
        public void DevForceHand(IReadOnlyList<Card> cards)
        {
            round.ForceHand(cards);
            InvalidateOdds();

            HandChanged?.Invoke(round.Hand);
        }
#endif // UNITY_EDITOR
    }
}
