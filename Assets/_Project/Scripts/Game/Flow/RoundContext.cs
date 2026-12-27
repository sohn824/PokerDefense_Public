using System;
using System.Collections.Generic;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    /**
     * RoundContext
     *
     * 한 라운드의 손패를 소유하고, 5장을 뽑고 교체해 족보를 확정하기까지의 순서를 관리하는 객체
     * 라운드마다 RoundController가 새로 만듦
     *
     * 일반 교체 - 고른 자리를 덱의 다음 카드로 바꾸고 그 자리를 잠금
     * 여러 번 나눠 바꿀 수 있지만 한 자리는 라운드당 한 번만 바꿀 수 있음
 *
 * 조커 넣기 - 자리 하나를 조커로 바꾸고 그 자리를 잠금 (손패당 1장)
 * 교체와 별개 행동이라 이미 교체해서 잠긴 자리에도 넣을 수 있음
 * 밀려난 카드는 버리고 덱에서 새로 뽑지 않음
 * 보유 조커 수는 StageContext가 가지므로 여기서는 세지 않음
     *
     * CaptureOdds() - 교체 확률 계산에 넘길 값을 복사해 HandOddsRequest로 만듦
     * 손패 - 지금 손패 5장
     * 남은 덱 - 아직 뽑히지 않은 카드 (교체하면 이 중에서 나옴)
     * 바꿀 자리 - 1~4자리
     * 세 값 모두 복사본이라 계산 중에 손패나 덱이 바뀌어도 계산에 영향 없음
     *
     * 예) 손패 A·B·C·D·E
     * 일반 교체로 A·D를 바꿈 -> A'·B·C·D'·E (A'·D' 자리는 잠김)
 * 조커를 B에 넣음 -> A'·Jk·C·D'·E (Jk 자리도 잠김)
     * 손패 확정 -> 족보 판정
     *
     * Actions - 이번 라운드에서 성공한 행동을 순서대로 기록함 (실패한 행동은 남기지 않음)
     * Replay() - 같은 시드로 새로 만든 뒤 기록을 재현해 손패·덱이 같은 라운드를 만듦
     * 덱은 시드로 한 번 섞은 뒤 순서대로 뽑기만 하므로 시드와 행동만 같으면 결과도 같음
     * 이어하기에서 덱 순서를 따로 저장하지 않고 이 방식으로 복원함
     */
    public sealed class RoundContext
    {
        public const int HandSize = 5;

        readonly Deck deck; // 이번 라운드의 셔플된 52장 덱 (손패·일반 교체 모두 여기서 뽑음)
        readonly Card[] hand = new Card[HandSize]; // 5장 손패
        readonly bool[] locked = new bool[HandSize]; // 일반 교체나 조커 넣기로 잠긴 자리인지 여부

        // 교체한 총 장수
        int exchangedCount;

        // 이번 라운드에 교체할 수 있는 총 장수 (하우스 룰 카드가 줄일 수 있음)
        readonly int exchangeLimit = HandSize;

        // 이번 라운드에 더 교체할 수 있는 횟수 (한 번에 여러 장을 바꿔도 1회, 하우스 룰 카드가 제한함)
        int exchangeTurns = int.MaxValue;

        // 이번 라운드에서 성공한 행동 기록
        readonly List<RoundAction> actions = new List<RoundAction>();

        // 덱을 섞은 시드
        public int Seed { get; }

        public IReadOnlyList<RoundAction> Actions => actions;

        // 시드와 행동 기록만으로 다시 만들 수 있는지
        // ForceHand(치트)는 덱에서 뽑지 않고 손패를 바꾸므로 쓰면 false가 됨
        public bool IsReplayable { get; private set; } = true;

        // seed로 새 RoundContext를 만들고 actions를 순서대로 재현함
        // 기록이 이 시드의 라운드와 맞지 않으면(잠긴 자리 교체 등) 예외
        // exchangeLimit, exchangeTurns - 저장할 때와 같은 교체 가능 장수와 횟수
        public static RoundContext Replay(int seed, IReadOnlyList<RoundAction> actions, int exchangeLimit = HandSize, int exchangeTurns = int.MaxValue)
        {
            if (actions == null)
            {
                throw new ArgumentNullException(nameof(actions));
            }

            RoundContext round = new RoundContext(seed, exchangeLimit, exchangeTurns);

            foreach (RoundAction action in actions)
            {
                switch (action.Type)
                {
                    case RoundActionType.Draw: round.Draw(); break;
                    case RoundActionType.Exchange: round.Exchange(action.Indices); break;
                    case RoundActionType.FinishExchange: round.FinishExchange(); break;
                    case RoundActionType.Evaluate: round.Evaluate(); break;
                    case RoundActionType.PlaceJoker: round.PlaceJoker(action.Indices[0]); break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(actions), $"알 수 없는 행동: {action.Type}");
                }
            }

            return round;
        }

        // 고른 자리들을 한꺼번에 일반 교체했을 때 족보별 경우의 수를 계산해 바로 돌려줌 (테스트용)
        // 호출한 스레드에서 끝날 때까지 계산하므로 게임에서는 쓰지 않음 (4자리면 178,365가지라 화면이 멈춤)
        // 실제 게임에서는 CaptureOdds -> HandOddsWorker로 Worker 스레드에서 계산함
        // HandOddsThreadingTests에서 Worker 스레드 계산 결과가 맞는지 비교하는 기준값으로만 사용
        // Exchange 단계가 아니거나 잠긴 자리가 섞여 있으면 null
        public List<HandOddsEntry> FindExchangeOdds(IReadOnlyList<int> indices)
        {
            if (Phase != RoundPhase.Exchange || indices == null)
            {
                return null;
            }

            for (int i = 0; i < indices.Count; i++)
            {
                if (locked[indices[i]])
                {
                    return null;
                }
            }

            return HandOdds.Find(hand, BuildUnseen(), indices);
        }

        // 교체 확률 계산 요청(HandOddsRequest)을 만듦 - 손패·남은 덱·고른 자리를 복사해 담음
        // version - 손패 버전 (손패나 덱이 바뀔 때마다 RoundController가 1씩 올림)
        //
        // 아래 경우에는 계산할 수 없으므로 null (HandOddsWorker가 null을 받으면 진행 중인 계산을 취소함)
        // Exchange 단계가 아님
        // 자리가 0개거나 HandOdds.MaxSlots(4)보다 많음, 범위 밖 자리, 같은 자리 중복
        // 잠긴 자리가 섞임
        //
        // 위 조건 검사와 손패·남은 덱·고른 자리 복사를 모두 메인 스레드에서 끝냄
        // (Worker 스레드가 원본 hand·덱을 읽는 도중 메인 스레드가 카드를 교체하면 Worker가 읽는 값이 오염되므로)
        public HandOddsRequest CaptureOdds(int version, IReadOnlyList<int> indices)
        {
            if (Phase != RoundPhase.Exchange || indices == null
                || indices.Count == 0 || indices.Count > HandOdds.MaxSlots)
                return null;

            // 이미 확인한 자리 비트마스크 (n번 비트 = n번 자리) - 같은 자리가 두 번 들어왔는지 확인용
            int seen = 0;
            foreach (int index in indices)
            {
                if (index < 0 || index >= HandSize || (seen & (1 << index)) != 0)
                {
                    return null;
                }

                if (locked[index])
                {
                    return null;
                }

                seen |= 1 << index;
            }

            return new HandOddsRequest(version, hand, BuildUnseen(), indices);
        }

        // 교체하면 나올 수 있는, 아직 덱에서 뽑히지 않은 카드 (Unseen = 플레이어가 아직 못 본 카드)
        // 손패 제외 조건은 평소에는 첫 조건에서 이미 걸러지고, ForceHand(치트) 뒤에만 의미 있음
        List<Card> BuildUnseen()
        {
            return Deck.BuildCards().FindAll(card =>
                deck.ContainsRemaining(card)        // 이미 뽑은 카드 제외
                && Array.IndexOf(hand, card) < 0);  // ForceHand로 손패에 들어온 카드 제외 (Array.IndexOf는 없으면 -1 반환)
        }

        public RoundContext(int seed, int exchangeLimit = HandSize, int exchangeTurns = int.MaxValue)
        {
            Seed = seed;
            this.exchangeTurns = exchangeTurns;
            this.exchangeLimit = exchangeLimit;
            deck = new Deck(seed);
        }

        // 덱 맨 위에 top 카드를 순서대로 둔 라운드 (튜토리얼과 대전용, 행동 기록으로 재현할 수 없음)
        public RoundContext(int seed, IReadOnlyList<Card> top, int exchangeLimit = HandSize, int exchangeTurns = int.MaxValue)
        {
            Seed = seed;
            this.exchangeTurns = exchangeTurns;
            this.exchangeLimit = exchangeLimit;
            deck = new Deck(seed, top);
            IsReplayable = false;
        }

        public RoundPhase Phase { get; private set; } = RoundPhase.Draw;

        public IReadOnlyList<Card> Hand => hand;

        // 손패의 족보 - Evaluate로 판정하기 전에는 의미 없는 값
        public HandResult Result { get; private set; }

        public bool IsLocked(int index) => locked[index];

        // 조커를 넣은 자리 (없으면 -1)
        public int JokerIndex { get; private set; } = -1;

        public bool HasJoker => JokerIndex >= 0;

        // index 자리에 조커를 넣을 수 있는지 (교체 단계, 이번 손패에 조커 없음, 손패 범위 안)
        public bool CanPlaceJoker(int index)
            => Phase == RoundPhase.Exchange && HasJoker == false
            && index >= 0 && index < HandSize;

        // index 자리에 조커를 넣었을 때의 족보 (넣을 수 없으면 예외, 손패는 바꾸지 않음)
        public HandResult PreviewJoker(int index)
        {
            RequireJokerSlot(index);
            Card[] copy = (Card[])hand.Clone();
            copy[index] = Card.Joker;
            return HandEvaluator.Evaluate(copy);
        }

        public int UsedExchanges => exchangedCount;

        // 아직 일반 교체할 수 있는 장수 (잠기지 않은 자리 수와 남은 교체 장수 중 작은 값, 남은 횟수가 없으면 0)
        public int ExchangeableCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < HandSize; i++)
                {
                    if (locked[i] == false)
                    {
                        count++;
                    }
                }

                return exchangeTurns <= 0 ? 0 : Math.Min(count, exchangeLimit - exchangedCount);
            }
        }

        // Draw Phase -> 덱에서 카드를 드로우하고 Exchange Phase로 넘김
        public void Draw()
        {
            Require(RoundPhase.Draw);

            for (int i = 0; i < HandSize; i++)
            {
                hand[i] = deck.Draw();
            }

            Phase = RoundPhase.Exchange;
            actions.Add(RoundAction.Of(RoundActionType.Draw));
        }

        // 고른 자리를 덱의 다음 카드로 바꾸고 그 자리를 잠금
        // 남은 교체 장수보다 많이 고르거나, 범위 밖·잠긴 자리·중복 자리가 하나라도 있으면 예외를 던지고 한 장도 바꾸지 않음
        public void Exchange(IReadOnlyList<int> indices)
        {
            Require(RoundPhase.Exchange);

            if (indices == null)
            {
                throw new ArgumentNullException(nameof(indices));
            }

            Validate(indices);
            if (indices.Count > exchangeLimit - exchangedCount)
            {
                throw new InvalidOperationException($"이번 라운드에는 {exchangeLimit}장까지만 교체할 수 있습니다");
            }
            if (exchangeTurns <= 0)
            {
                throw new InvalidOperationException("이번 라운드에는 더 교체할 수 없습니다");
            }
            if (indices.Count > deck.Remaining)
            {
                throw new InvalidOperationException("교체할 카드가 덱에 부족합니다");
            }

            for (int i = 0; i < indices.Count; i++)
            {
                int index = indices[i];
                hand[index] = deck.Draw();
                locked[index] = true;
            }

            exchangedCount += indices.Count;
            exchangeTurns--;
            actions.Add(RoundAction.Exchange(indices));
        }

        // index 자리를 조커로 바꾸고 잠금 (넣을 수 없는 자리면 예외)
        public void PlaceJoker(int index)
        {
            RequireJokerSlot(index);

            hand[index] = Card.Joker;
            locked[index] = true;
            JokerIndex = index;
            actions.Add(RoundAction.Joker(index));
        }

        // Exchange Phase를 끝내고 Evaluate Phase로 넘김
        public void FinishExchange()
        {
            Require(RoundPhase.Exchange);

            Phase = RoundPhase.Evaluate;
            actions.Add(RoundAction.Of(RoundActionType.FinishExchange));
        }

        // Evaluate Phase - 족보를 판정하고 Place Phase로 넘김
        public HandResult Evaluate()
        {
            Require(RoundPhase.Evaluate);

            Result = HandEvaluator.Evaluate(hand);
            Phase = RoundPhase.Place;
            actions.Add(RoundAction.Of(RoundActionType.Evaluate));
            return Result;
        }

#if UNITY_EDITOR
        // 개발 전용 메소드 (HandCheatWindow)
        // 손패를 원하는 5장으로 갈아끼움
        // 덱에서 빼지 않으므로 이후 교체에서 같은 카드가 또 나올 수 있음
        public void ForceHand(IReadOnlyList<Card> cards)
        {
            Require(RoundPhase.Exchange);

            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            if (cards.Count != HandSize)
            {
                throw new ArgumentException($"손패는 {HandSize}장이어야 합니다. 받은 수: {cards.Count}", nameof(cards));
            }

            for (int i = 0; i < HandSize; i++)
            {
                hand[i] = cards[i];
            }
            JokerIndex = Array.FindIndex(hand, c => c.IsJoker);

            IsReplayable = false;
        }
#endif // UNITY_EDITOR

        // 교체할 자리 목록 검증 - 범위 밖·잠긴 자리·같은 자리 중복이면 예외
        void Validate(IReadOnlyList<int> indices)
        {
            for (int i = 0; i < indices.Count; i++)
            {
                int index = indices[i];

                if (index < 0 || index >= HandSize)
                {
                    throw new ArgumentOutOfRangeException(nameof(indices), $"손패 범위를 벗어난 인덱스 입니다: {index}");
                }

                if (locked[index])
                {
                    throw new InvalidOperationException($"이미 교체한 자리는 이번 라운드에 다시 바꿀 수 없습니다: {index}");
                }

                for (int j = i + 1; j < indices.Count; j++)
                {
                    if (indices[j] == index)
                    {
                        throw new ArgumentException($"같은 인덱스를 두 번 교체할 수 없습니다: {index}", nameof(indices));
                    }
                }
            }
        }

        void RequireJokerSlot(int index)
        {
            if (CanPlaceJoker(index) == false)
            {
                throw new InvalidOperationException($"조커를 넣을 수 없는 자리입니다: {index}");
            }
        }

        // 단계별 동작(Draw·Exchange·FinishExchange·Evaluate·ForceHand)을 지금 해도 되는지 맨 앞에서 확인
        // 지금 단계가 인자로 들어온 expected가 아니면 예외
        void Require(RoundPhase expected)
        {
            if (Phase != expected)
            {
                throw new InvalidOperationException($"{expected} 페이즈에서만 가능한 동작입니다. 현재: {Phase}");
            }
        }
    }
}
