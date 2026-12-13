using System;
using System.Collections.Generic;
using System.Linq;

namespace PokerDefense.Poker
{
    /**
     * HandEvaluator
     *
     * 5장 손패의 족보를 판정
     * 용도에 따라 무거운 판정(Evaluate)과 가벼운 판정(CategoryOf)을 나눠 쓰며, 두 메소드가 내는 족보는 항상 같아야 함
     *
     * Evaluate - 족보와 KeyCards까지 구함 (손패 확정·미리보기처럼 가끔 호출)
     * KeyCards는 손패 확정 후 족보를 만든 카드를 화면에 보여 주는 데 사용 (RoundScreen)
     * LINQ로 랭크별 묶음과 정렬된 배열을 만들므로 호출할 때마다 메모리 할당이 생김
     *
     * CategoryOf - 족보 종류만 구함 (교체 확률 계산 한 번에 최대 약 18만 번 호출)
     * 배열·LINQ 없이 랭크 비트마스크와 정수 변수 몇 개로만 판정하므로 메모리 할당이 없음
     * 랭크 비트마스크 = int의 n번 비트로 "랭크 n이 손패에 있음"을 표시한 값
     * Rank enum 값 2~14를 빼기 없이 그대로 비트 번호로 쓰므로 2~14번 비트만 사용
     * 예) A·K·5·3·3 -> 14·13·5·3번 비트가 켜짐 (3이 두 장이어도 비트는 하나)
     *
     * 조커(Card.Joker)가 있으면 조커 자리에 다른 카드를 넣어 보고 HandRarity로 가장 희귀한 족보를 고름
     * 같은 숫자 네 장과 조커는 파이브 카드로 먼저 판정하고, 나머지는 중복 카드 없이 대체함
     * 조커는 손패에 한 장까지 (RoundContext가 보장함)
     */
    public static class HandEvaluator
    {
        public const int HandSize = 5;

        // 백스트레이트 예외처리 (A는 기본적으로 14이지만 백스트레이트에서만 1로 취급)
        static readonly int[] BackStraightRanks = { 2, 3, 4, 5, (int)Rank.Ace };

        enum StraightKind
        {
            None,
            Normal,
            Back,     // A-2-3-4-5
            Mountain, // A-K-Q-J-10
        }

        public static HandResult Evaluate(IReadOnlyList<Card> hand)
        {
            if (hand == null || hand.Count != HandSize)
            {
                throw new ArgumentException($"HandSize 오류: 핸드는 정확히 {HandSize}장이어야 함", nameof(hand));
            }

            int joker = IndexOfJoker(hand);
            if (joker >= 0)
            {
                return EvaluateWithJoker(hand, joker);
            }

            // 플러시, 스트레이트류 먼저 처리
            bool isFlush = hand.All(c => c.Suit == hand[0].Suit);
            StraightKind straight = GetStraightKind(hand);

            if (straight != StraightKind.None)
            {
                return new HandResult(StraightCategory(straight, isFlush), SortStraight(hand, straight));
            }

            if (isFlush)
            {
                return new HandResult(HandCategory.Flush, SortByRankDescending(hand));
            }

            // 같은 랭크끼리 묶고, 큰 묶음 -> 높은 랭크 순으로 정렬
            List<Card[]> groups = hand
                .GroupBy(c => c.Rank)
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => (int)g.Key)
                .Select(g => g.ToArray())
                .ToList();

            int largest = groups[0].Length;
            int second = groups.Count > 1 ? groups[1].Length : 0;

            // 포카드
            if (largest == 4)
            {
                return new HandResult(HandCategory.FourOfAKind, groups[0]);
            }

            // 풀 하우스
            if (largest == 3 && second == 2)
            {
                return new HandResult(HandCategory.FullHouse, groups[0].Concat(groups[1]).ToArray());
            }

            // 트리플
            if (largest == 3)
            {
                return new HandResult(HandCategory.ThreeOfAKind, groups[0]);
            }

            // 투페어
            if (largest == 2 && second == 2)
            {
                return new HandResult(HandCategory.TwoPair, groups[0].Concat(groups[1]).ToArray());
            }
            
            // 원페어
            if (largest == 2)
            {
                return new HandResult(HandCategory.OnePair, groups[0]);
            }

            // 하이 카드
            return new HandResult(HandCategory.HighCard, new[] { SortByRankDescending(hand)[0] });
        }

        // 확률 계산에는 KeyCards가 필요 없으므로
        // Evaluate처럼 랭크별 묶음과 정렬된 카드 배열을 만들지 않고
        // 비트마스크를 활용해 가볍게 족보 종류만 판정
        public static HandCategory CategoryOf(IReadOnlyList<Card> hand)
        {
            if (hand == null || hand.Count != HandSize)
            {
                throw new ArgumentException("핸드는 정확히 5장이어야 함", nameof(hand));
            }

            int joker = IndexOfJoker(hand);
            if (joker >= 0)
            {
                BestSubstitute(hand, joker, out HandCategory best);
                return best;
            }

            int rankMask = 0;      // 손패에 있는 랭크 집합 (비트마스크) - 중복·백스트레이트 판정용
            int largestGroup = 0;  // 가장 많이 겹친 랭크의 장 수 - 포카드면 4, 트리플·풀하우스면 3
            int pairCards = 0;     // 정확히 2장 겹친 랭크에 속한 카드 수 - 원페어·풀하우스면 2, 투페어면 4

            // 스트레이트 판정용 최소·최대 랭크 (반대쪽 끝값에서 시작해 좁혀 감)
            int minRank = (int)Rank.Ace;
            int maxRank = (int)Rank.Two;

            bool isUnique = true;
            bool isFlush = true;
            // 카드를 한 장씩 보며 랭크 집합·최소/최대 랭크·플러시 여부를 갱신하고,
            // 그 카드와 같은 랭크가 몇 장인지 세어 largestGroup·pairCards에 반영
            for (int i = 0; i < HandSize; i++)
            {
                int rank = (int)hand[i].Rank;
                // 1 << rank = rank번 비트 하나만 켜진 값
                // & 로 그 비트가 이미 켜져 있는지 확인 (켜져 있으면 같은 랭크가 또 나온 것)
                if ((rankMask & (1 << rank)) != 0)
                {
                    isUnique = false;
                }

                // |= 로 rank번 비트를 켬 (이미 켜져 있으면 그대로)
                rankMask |= 1 << rank;
                minRank = Math.Min(minRank, rank);
                maxRank = Math.Max(maxRank, rank);
                isFlush &= hand[i].Suit == hand[0].Suit;
                // 이 카드와 같은 랭크가 몇 장인지 셈 (자기 자신 포함)
                int count = 0;
                for (int j = 0; j < HandSize; j++)
                {
                    if (hand[j].Rank == hand[i].Rank)
                    {
                        count++;
                    }
                }

                largestGroup = Math.Max(largestGroup, count);
                if (count == 2)
                {
                    pairCards++;
                }
            }

            if (isUnique)
            {
                // 백스트레이트(A-2-3-4-5)는 A가 14라 최댓값-최솟값이 12가 되어
                // 아래의 스트레이트용 연속 판정식에 걸리지 않으므로 비트마스크로 따로 확인
                const int BackMask = (1 << 14) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 5);
                if (rankMask == BackMask)
                {
                    return StraightCategory(StraightKind.Back, isFlush);
                }

                // 랭크 5개가 전부 다르고 최댓값-최솟값이 4면, 그 사이가 빈틈없이 연속임 (최댓값이 A면 마운틴)
                if (maxRank - minRank == 4)
                {
                    return StraightCategory(maxRank == (int)Rank.Ace ? StraightKind.Mountain : StraightKind.Normal, isFlush);
                }
            }

            // 플러시면 5장이 같은 무늬라 랭크가 모두 다르므로 포카드·풀하우스와 겹칠 수 없어 먼저 확인해도 됨
            if (isFlush)
            {
                return HandCategory.Flush;
            }

            if (largestGroup == 4)
            {
                return HandCategory.FourOfAKind;
            }

            if (largestGroup == 3)
            {
                // 세 장을 뺀 나머지 두 장이 페어면 풀 하우스
                return pairCards == 2 ? HandCategory.FullHouse : HandCategory.ThreeOfAKind;
            }

            if (pairCards == 4)
            {
                return HandCategory.TwoPair;
            }

            return pairCards == 2 ? HandCategory.OnePair : HandCategory.HighCard;
        }

        // 조커 자리에 넣어 볼 카드를 담는 버퍼 (확률 계산이 여러 스레드에서 부르므로 스레드마다 따로 둠)
        [ThreadStatic] static Card[] wildBuffer;

        // 조커 자리 번호 (없으면 -1, 두 장 이상이면 예외)
        static int IndexOfJoker(IReadOnlyList<Card> hand)
        {
            int found = -1;
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].IsJoker)
                {
                    if (found >= 0)
                    {
                        throw new ArgumentException("조커는 손패에 한 장까지만 쓸 수 있음", nameof(hand));
                    }
                    found = i;
                }
            }
            return found;
        }

        // 조커를 대신할 카드 중 가장 희귀한 족보(HandRarity)를 만드는 카드
        // 숫자마다 무늬 하나만 넣어 봄 - 나머지 네 장이 모두 같은 무늬면 그 무늬, 아니면 손패와 겹치지 않는 첫 무늬
        // 네 장이 같은 무늬여도 그 무늬의 같은 카드가 이미 있으면 다른 무늬로 넣음 (같은 카드 두 장 금지)
        static Card BestSubstitute(IReadOnlyList<Card> hand, int joker, out HandCategory best)
        {
            Card[] buffer = wildBuffer ??= new Card[HandSize];
            for (int i = 0; i < HandSize; i++)
            {
                buffer[i] = hand[i];
            }

            int firstOther = joker == 0 ? 1 : 0;
            Suit flushSuit = hand[firstOther].Suit;
            bool othersFlush = true;
            int othersMask = 0; // 조커를 뺀 네 장의 랭크 집합 (비트마스크)
            int groupRank = 0;  // 네 장 중 가장 많이 겹친 숫자 (장 수가 같으면 낮은 숫자)
            int groupSize = 0;
            for (int i = 0; i < HandSize; i++)
            {
                if (i == joker)
                {
                    continue;
                }

                othersFlush &= hand[i].Suit == flushSuit;
                othersMask |= 1 << (int)hand[i].Rank;
                int count = 0;
                for (int j = 0; j < HandSize; j++)
                {
                    if (j != joker && hand[j].Rank == hand[i].Rank)
                    {
                        count++;
                    }
                }

                int rank = (int)hand[i].Rank;
                if (count > groupSize || (count == groupSize && rank < groupRank))
                {
                    groupSize = count;
                    groupRank = rank;
                }
            }

            if (groupSize == 4)
            {
                best = HandCategory.FiveOfAKind;
                return Card.Joker;
            }

            best = HandCategory.HighCard;
            int bestRarity = -1;
            Card bestCard = default;
            bool isAbsentTried = false;
            for (int rank = (int)Rank.Two; rank <= (int)Rank.Ace; rank++)
            {
                // 확률 계산이 조합마다 이 메소드를 부르므로 결과를 바꿀 수 있는 숫자만 넣어 봄
                int bit = 1 << rank;
                if ((othersMask & bit) != 0)
                {
                    // 손패에 있는 숫자는 가장 큰 묶음에 겹칠 때가 가장 희귀하므로 그 숫자만 넣어 봄
                    if (rank != groupRank)
                    {
                        continue;
                    }
                }
                else if (MakesStraight(othersMask | bit) == false)
                {
                    // 손패에 없고 스트레이트도 만들지 않는 숫자는 어느 것을 넣어도 족보가 같으므로 가장 낮은 하나만 넣어 봄
                    if (isAbsentTried)
                    {
                        continue;
                    }
                    isAbsentTried = true;
                }

                Card candidate = othersFlush ? new Card((Rank)rank, flushSuit) : default;
                if ((othersFlush == false || Contains(hand, candidate))
                    && TryFreeCard(hand, (Rank)rank, out candidate) == false)
                {
                    // 그 숫자의 네 무늬가 모두 손패에 있으면 넣을 카드가 없음
                    continue;
                }

                buffer[joker] = candidate;
                HandCategory category = CategoryOf(buffer);
                int rarity = HandRarity.RankOf(category);
                if (rarity > bestRarity)
                {
                    bestRarity = rarity;
                    best = category;
                    bestCard = candidate;
                }
            }
            return bestCard;
        }

        // 랭크 집합에 다섯 숫자가 이어진 구간이 있는지 (A는 1로도 봐서 백스트레이트 포함)
        static bool MakesStraight(int rankMask)
        {
            if ((rankMask & (1 << (int)Rank.Ace)) != 0)
            {
                rankMask |= 1 << 1;
            }

            const int FiveInRow = 0b11111;
            for (int low = 1; low <= (int)Rank.Ten; low++)
            {
                if (((rankMask >> low) & FiveInRow) == FiveInRow)
                {
                    return true;
                }
            }
            return false;
        }

        // rank인 카드 중 손패와 겹치지 않는 첫 카드 (네 무늬가 모두 손패에 있으면 false)
        static bool TryFreeCard(IReadOnlyList<Card> hand, Rank rank, out Card card)
        {
            for (int suit = (int)Suit.Spade; suit <= (int)Suit.Club; suit++)
            {
                card = new Card(rank, (Suit)suit);
                if (Contains(hand, card) == false)
                {
                    return true;
                }
            }
            card = default;
            return false;
        }

        static bool Contains(IReadOnlyList<Card> hand, Card card)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] == card)
                {
                    return true;
                }
            }
            return false;
        }

        // 가장 희귀한 족보를 만드는 카드로 바꿔 판정하고, KeyCards에서 그 카드를 조커로 되돌림
        static HandResult EvaluateWithJoker(IReadOnlyList<Card> hand, int joker)
        {
            Card substitute = BestSubstitute(hand, joker, out HandCategory best);
            if (best == HandCategory.FiveOfAKind)
                return new HandResult(best, hand.ToArray());
            Card[] filled = hand.ToArray();
            filled[joker] = substitute;
            HandResult result = Evaluate(filled);
            Card[] keys = result.KeyCards.Select(c => c == substitute ? Card.Joker : c).ToArray();
            return new HandResult(result.Category, keys);
        }

        static HandCategory StraightCategory(StraightKind kind, bool isFlush) => kind switch
        {
            StraightKind.Mountain => isFlush ? HandCategory.RoyalStraightFlush : HandCategory.Mountain,
            StraightKind.Back => isFlush ? HandCategory.BackStraightFlush : HandCategory.BackStraight,
            _ => isFlush ? HandCategory.StraightFlush : HandCategory.Straight,
        };

        static StraightKind GetStraightKind(IReadOnlyList<Card> hand)
        {
            // 중복 랭크를 뺀 오름차순 배열 (5개가 안 되면 같은 랭크가 있으므로 스트레이트 아님)
            int[] ranks = hand.Select(c => (int)c.Rank).Distinct().OrderBy(v => v).ToArray();
            if (ranks.Length != HandSize)
            {
                return StraightKind.None;
            }

            if (ranks.SequenceEqual(BackStraightRanks))
            {
                return StraightKind.Back;
            }

            for (int i = 1; i < ranks.Length; i++)
            {
                if (ranks[i] != ranks[i - 1] + 1)
                {
                    return StraightKind.None;
                }
            }

            // 오름차순 정렬이므로 가장 마지막이 Ace면 마운틴
            return ranks[^1] == (int)Rank.Ace ? StraightKind.Mountain : StraightKind.Normal;
        }

        // 랭크 내림차순 정렬
        static Card[] SortByRankDescending(IReadOnlyList<Card> hand)
            => hand.OrderByDescending(c => (int)c.Rank).ToArray();

        // 스트레이트 패를 내림차순으로 정렬 (백스트레이트는 예외로 A를 1로 보고 5-4-3-2-A)
        static Card[] SortStraight(IReadOnlyList<Card> hand, StraightKind kind)
        {
            if (kind != StraightKind.Back)
            {
                return SortByRankDescending(hand);
            }

            return hand.OrderByDescending(c => c.Rank == Rank.Ace ? 1 : (int)c.Rank).ToArray();
        }
    }
}
