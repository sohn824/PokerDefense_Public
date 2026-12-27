#include "Hand.h"

#include <algorithm>

#include <windows.h>
#include <bcrypt.h>

namespace match
{
    namespace
    {
        // 족보의 희귀도 (0~13, 클수록 희귀), HandCategory 순서대로 적음 (C#의 HandRarity와 같은 값)
        constexpr int Rarity[] = {0, 1, 2, 3, 4, 5, 6, 9, 10, 7, 8, 11, 12, 13};

        constexpr int Ace = 12;  // 숫자 번호 (0 = 2, 12 = A)

        HandCategory CategoryWithoutJoker(const std::array<Card, HandSize>& hand)
        {
            int counts[13] = {};
            int mask = 0;
            bool flush = true;
            for (Card card : hand)
            {
                counts[card / 4]++;
                mask |= 1 << (card / 4);
                flush = flush && card % 4 == hand[0] % 4;
            }

            constexpr int FiveInRow = 0b11111;
            if (mask == (0b1111 | 1 << Ace))  // A-2-3-4-5
            {
                return flush ? HandCategory::BackStraightFlush : HandCategory::BackStraight;
            }

            if (mask == FiveInRow << (Ace - 4))  // 10-J-Q-K-A
            {
                return flush ? HandCategory::RoyalStraightFlush : HandCategory::Mountain;
            }

            for (int low = 0; low < Ace - 4; low++)
            {
                if (mask == FiveInRow << low)
                {
                    return flush ? HandCategory::StraightFlush : HandCategory::Straight;
                }
            }

            if (flush)
            {
                return HandCategory::Flush;
            }

            int largest = *std::max_element(std::begin(counts), std::end(counts));
            auto pairs = std::count(std::begin(counts), std::end(counts), 2);
            if (largest == 4)
            {
                return HandCategory::FourOfAKind;
            }

            if (largest == 3)
            {
                return pairs == 1 ? HandCategory::FullHouse : HandCategory::ThreeOfAKind;
            }

            return pairs == 2 ? HandCategory::TwoPair : pairs == 1 ? HandCategory::OnePair : HandCategory::HighCard;
        }
    }

    bool DrawDeal(Deal& deal)
    {
        std::array<uint32_t, DealSize> random;
        if (BCRYPT_SUCCESS(BCryptGenRandom(nullptr, reinterpret_cast<PUCHAR>(random.data()),
                static_cast<ULONG>(sizeof(random)), BCRYPT_USE_SYSTEM_PREFERRED_RNG)) == false)
        {
            return false;
        }

        std::array<Card, FullDeckSize> deck;
        for (int i = 0; i < FullDeckSize; i++)
        {
            deck[i] = static_cast<Card>(i);
        }

        // Fisher-Yates 셔플을 앞의 10장까지만 함
        // (나머지 연산 때문에 생기는 확률 차이는 1억 분의 2 이하라 무시함)
        for (int i = 0; i < DealSize; i++)
        {
            std::swap(deck[i], deck[i + random[i] % (FullDeckSize - i)]);
            deal[i] = deck[i];
        }

        return true;
    }

    bool ApplyPlay(const Deal& deal, const HandPlay& play, std::array<Card, HandSize>& hand)
    {
        std::copy_n(deal.begin(), HandSize, hand.begin());

        bool locked[HandSize] = {};
        size_t next = HandSize;
        for (uint8_t slot : play.exchanged)
        {
            if (slot >= HandSize || locked[slot])
            {
                return false;
            }

            hand[slot] = deal[next++];
            locked[slot] = true;
        }

        if (play.joker != NoSlot)
        {
            if (play.joker >= HandSize)
            {
                return false;
            }

            hand[play.joker] = Joker;
        }

        return true;
    }

    HandCategory CategoryOf(const std::array<Card, HandSize>& hand)
    {
        auto joker = std::find(hand.begin(), hand.end(), Joker);
        if (joker == hand.end())
        {
            return CategoryWithoutJoker(hand);
        }

        // 같은 숫자 네 장과 조커
        size_t index = static_cast<size_t>(joker - hand.begin());
        Card other = hand[index == 0 ? 1 : 0];
        if (std::count_if(hand.begin(), hand.end(),
                [other](Card card) { return card != Joker && card / 4 == other / 4; }) == HandSize - 1)
        {
            return HandCategory::FiveOfAKind;
        }

        // 손패에 없는 카드를 모두 넣어 보고 가장 희귀한 족보를 고름 (웨이브마다 한 번이라 빠를 필요가 없음)
        HandCategory best = HandCategory::HighCard;
        std::array<Card, HandSize> filled = hand;
        for (int card = 0; card < FullDeckSize; card++)
        {
            if (std::find(hand.begin(), hand.end(), static_cast<Card>(card)) != hand.end())
            {
                continue;
            }

            filled[index] = static_cast<Card>(card);
            HandCategory category = CategoryWithoutJoker(filled);
            if (Rarity[static_cast<int>(category)] > Rarity[static_cast<int>(best)])
            {
                best = category;
            }
        }

        return best;
    }
}
