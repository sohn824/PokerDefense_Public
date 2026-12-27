#pragma once

#include <array>
#include <cstdint>
#include <vector>

namespace match
{
    // 카드 한 장 = 0~51, (숫자 - 2) × 4 + 무늬 (C#의 Rank 2~14, Suit 0~3과 같은 순서)
    using Card = uint8_t;

    constexpr int FullDeckSize = 52;
    constexpr Card Joker = 0xFF;   // 덱에는 없고 손패에만 들어감
    constexpr int HandSize = 5;

    // 한 웨이브에 쓰는 카드 - 손패 5장, 한 자리는 한 번만 바꿀 수 있으므로 교체도 최대 5장
    constexpr int DealSize = HandSize * 2;
    using Deal = std::array<Card, DealSize>;

    // 값과 순서가 C#의 HandCategory와 같음
    enum class HandCategory : uint8_t
    {
        HighCard,
        OnePair,
        TwoPair,
        ThreeOfAKind,
        Straight,
        Flush,
        FullHouse,
        FourOfAKind,
        StraightFlush,
        BackStraight,
        Mountain,
        BackStraightFlush,
        RoyalStraightFlush,
        FiveOfAKind,
    };

    constexpr uint8_t NoSlot = 0xFF;

    // HandPlay - 손패를 받은 뒤 확정할 때까지 한 일
    struct HandPlay
    {
        std::vector<uint8_t> exchanged;  // 교체한 자리들, 바꾼 순서대로 (순서에 따라 받는 카드가 달라짐)
        uint8_t joker = NoSlot;          // 조커를 넣은 자리 (교체한 자리에도 넣을 수 있음)
    };

    // 52장을 섞어 앞의 10장을 돌려줌 (OS의 암호용 난수라 다음 카드를 짐작할 수 없음), 난수를 못 얻으면 false
    bool DrawDeal(Deal& deal);

    // 받은 카드에 행동을 적용해 최종 손패를 구함, 규칙에 어긋난 행동이면 false
    bool ApplyPlay(const Deal& deal, const HandPlay& play, std::array<Card, HandSize>& hand);

    // 족보 판정, 조커가 있으면(한 장까지) 가장 희귀한 족보가 되는 카드로 봄
    // C#의 HandEvaluator.CategoryOf와 모든 손패에서 결과가 같아야 함 (테스트가 전부 비교함)
    HandCategory CategoryOf(const std::array<Card, HandSize>& hand);
}
