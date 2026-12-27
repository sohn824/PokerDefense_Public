#pragma once

#include <array>
#include <cstdint>
#include <vector>

#include "Hand.h"
#include "MatchRules.h"

namespace match
{
    constexpr int HouseCardCount = 97;

    // 한 번에 나오는 후보 수
    constexpr int OfferSize = 3;

    // 고를 수 있는 카드가 없어 받지 않음 (카드 번호와 후보 자리에 함께 씀)
    constexpr uint8_t NoCard = 0xFF;

    enum class HouseGrade : uint8_t
    {
        Common,
        Rare,
        Epic,
        Legendary,
        Mythic,
    };

    // 카드가 바꾸는 값 가운데 서버가 검사에 쓰는 것 (이름은 C#의 HouseStat과 같음)
    // 공격력처럼 전투에만 쓰는 값은 서버가 전투를 계산하지 않으므로 모두 Other
    enum class HouseStat : uint8_t
    {
        None,
        Other,
        InstantLife,     // 바로 회복하는 라이프
        MaxLife,         // 최대 라이프, 지금 라이프도 같은 만큼 깎임
        TimeLimit,       // 웨이브 제한 시간(초)
        InstantJokers,   // 바로 받는 조커
        BossJokers,      // 보스 웨이브를 막으면 더 받는 조커
        LossJokers,      // 웨이브를 막지 못하면 받는 조커
        WaveJokers,      // JokerWaves마다 막으면 받는 조커
        InstantRetire,   // 바로 받는 퇴장 점수
        RetireGoal,      // 조커 1장에 필요한 퇴장 점수에 더하는 값
        InstantPromote,  // 바로 랭크가 오르는 유닛 수
        SummonTwice,     // SummonTwiceWaves마다 유닛을 2기 소환함
        DoubleUp,        // DoubleUpWaves마다 유닛이 ★2로 나옴
        Exchange,        // 교체할 수 있는 장수
        ExchangeTurns,   // 교체를 한 번에 몰아서 해야 함 (HandConfirm에는 몇 번에 나눴는지 없어 검사하지 못함)
        Count,
    };

    // 합산 값의 하한과 상한, 없는 쪽은 100
    struct HouseLimit
    {
        HouseStat stat;
        float min;
        float max;
    };

    constexpr HouseLimit HouseLimits[] = {
        {HouseStat::TimeLimit, -5, 6},
        {HouseStat::BossJokers, -100, 3},
        {HouseStat::LossJokers, -100, 3},
        {HouseStat::RetireGoal, -2, 100},
        {HouseStat::Exchange, -3, 100},
        {HouseStat::ExchangeTurns, -100, 1},
    };

    constexpr int JokerWaves = 3;
    constexpr int DoubleUpWaves = 5;
    constexpr int SummonTwiceWaves = 10;

    struct HouseCard
    {
        const char* id;
        HouseGrade grade;
        HouseStat stat;         // 이로운 값
        float value;
        HouseStat penaltyStat;  // 페널티가 없으면 None
        float penalty;
    };

    // 카드 번호 = 이 배열에서의 순서, C#의 HouseCard.All과 순서와 값이 같아야 함
    extern const HouseCard HouseCards[HouseCardCount];

    constexpr bool HasPenalty(const HouseCard& card) { return card.penaltyStat != HouseStat::None; }

    // 두 사람이 똑같이 받는 후보
    struct HouseOffer
    {
        std::array<uint8_t, OfferSize> cards{};
        uint32_t random = 0;  // 카드 효과가 쓰는 무작위 값 (dealers_choice가 올릴 유닛), 두 클라이언트의 계산이 같아지게 서버가 정함
    };

    // 후보를 무작위로 뽑음, 난수를 못 얻으면 false
    // 한 후보 안에서 같은 카드는 없고 페널티 카드는 한 장까지, previous에 나온 신화는 다시 나오지 않음
    bool DrawOffer(const std::vector<HouseOffer>& previous, HouseOffer& offer);

    /**
     * HousePicks - 한 사람이 고른 카드에서 서버의 검사에 필요한 값을 구함
     *
     * 고른 카드가 없으면 모두 클래식 대전의 값이므로, 클래식 대전도 같은 코드로 검사함
     */
    class HousePicks
    {
    public:
        // 고를 수 있는 카드인지 (라이프가 모자라거나 가득 찼거나, 페널티가 한도에 닿아 이득만 받는 카드는 못 고름)
        // 서버가 모르는 이유(전투 값의 한도, 올릴 유닛 없음)로 못 고르는 카드는 클라이언트만 막음
        bool CanPick(uint8_t card, int life) const;

        // 고를 수 있는 첫 자리, 없으면 NoCard
        uint8_t FirstSlot(const HouseOffer& offer, int life) const;

        // 카드를 더하고 바뀐 라이프를 돌려줌, NoCard면 그대로
        int Add(uint8_t card, int life);

        int MaxLife() const;
        int ExchangeLimit() const;
        Milliseconds CombatLimit(int wave) const;

        // 웨이브가 끝나면 받는 조커
        int JokersFor(int wave, bool cleared) const;

        // 손패로 소환한 유닛의 퇴장 점수 합
        int SummonPoints(HandCategory category, int wave) const;

        // 지금까지 얻을 수 있었던 조커의 최대 장수
        // 퇴장시킨 유닛이 무엇인지는 몰라도, 소환한 유닛의 점수 합과 퇴장 횟수 × 4점을 넘을 수 없음
        int MaxJokers(int waveJokers, int summonPoints, int retireActions) const;

    private:
        float Sum(HouseStat stat) const;
        bool IsMaxed(HouseStat stat, float amount) const;  // amount를 더해도 값이 그대로인지

        std::array<float, static_cast<size_t>(HouseStat::Count)> sums{};
    };
}
