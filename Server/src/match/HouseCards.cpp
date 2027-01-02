#include "HouseCards.h"

#include <algorithm>
#include <cstring>
#include <iterator>

#include "SecureRandom.h"

namespace match
{
    using Grade = HouseGrade;
    using Stat = HouseStat;

    const HouseCard HouseCards[HouseCardCount] = {
        {"pair_table", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"set_table", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"straight_table", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"straight_draw", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"flush_table", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"flush_draw", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"light_call", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"single_focus", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"multiway_pot", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"big_pot", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"house_edge", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"quick_bet", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"railbird", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"bounty_hunter", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"opening_bet", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"value_bet", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"ante", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"triple_barrel", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"time_bank", Grade::Common, Stat::TimeLimit, 0.5f, Stat::None, 0},
        {"joker_tip", Grade::Common, Stat::InstantJokers, 1, Stat::None, 0},
        {"rebuy", Grade::Common, Stat::InstantLife, 2, Stat::None, 0},
        {"small_ball", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"chase", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"heavy_call", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"combo_draw", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"premium_hand", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"early_position", Grade::Common, Stat::Other, 0, Stat::None, 0},
        {"comp", Grade::Common, Stat::Other, 0, Stat::None, 0},

        {"bad_beat", Grade::Rare, Stat::LossJokers, 1, Stat::None, 0},
        {"bluff", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"short_stack", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"deep_stack", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"table_mate", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"mixed_game", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"short_handed", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"last_call", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"tilt", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"cold_call", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"wild_draw", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"muck", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"final_table", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"underdog", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"dead_money", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"overbet", Grade::Rare, Stat::Other, 0, Stat::None, 0},
        {"pair_all_in", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"set_mining", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"gutshot", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"suited", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"tight_play", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"late_position", Grade::Rare, Stat::Other, 0, Stat::Other, 0},
        {"loose_call", Grade::Rare, Stat::InstantJokers, 2, Stat::MaxLife, -2},
        {"straddle", Grade::Rare, Stat::Other, 0, Stat::TimeLimit, -0.5f},
        {"rake", Grade::Rare, Stat::Other, 0, Stat::Other, 0},

        {"stand_pat", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"steal", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"river", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"button", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"vip_table", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"hot_streak", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"full_ring", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"squeeze", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"cooler", Grade::Epic, Stat::Other, 0, Stat::None, 0},
        {"dealers_choice", Grade::Epic, Stat::InstantPromote, 1, Stat::None, 0},
        {"vip_comp", Grade::Epic, Stat::RetireGoal, -2, Stat::None, 0},
        {"splash_the_pot", Grade::Epic, Stat::Other, 0, Stat::Other, 0},
        {"slow_play", Grade::Epic, Stat::TimeLimit, 2, Stat::Other, 0},
        {"speed_table", Grade::Epic, Stat::Other, 0, Stat::TimeLimit, -1.5f},
        {"glass_cannon", Grade::Epic, Stat::Other, 0, Stat::Other, 0},
        {"marker", Grade::Epic, Stat::Other, 0, Stat::MaxLife, -5},
        {"knockout", Grade::Epic, Stat::Other, 0, Stat::Other, 0},
        {"blood_bet", Grade::Epic, Stat::BossJokers, 2, Stat::Other, 0},

        {"spread_season", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"hot_hand", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"joker_bank", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"rush", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"heads_up", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"build_the_pot", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"hero_call", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"upset", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"pocket_pair", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"trips", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"connector", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"monotone", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"chip_and_a_chair", Grade::Legendary, Stat::Other, 0, Stat::None, 0},
        {"blind_all_in", Grade::Legendary, Stat::Other, 0, Stat::Exchange, -1},
        {"swarm_night", Grade::Legendary, Stat::Other, 0, Stat::Other, 0},
        {"heavy_night", Grade::Legendary, Stat::Other, 0, Stat::Other, 0},
        {"no_change", Grade::Legendary, Stat::InstantJokers, 6, Stat::Exchange, -1},
        {"under_the_gun", Grade::Legendary, Stat::Other, 0, Stat::ExchangeTurns, 1},

        {"wild_table", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"fold", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"big_hand", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"house_joker", Grade::Mythic, Stat::WaveJokers, 1, Stat::None, 0},
        {"double_tap", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"overkill", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"double_up", Grade::Mythic, Stat::DoubleUp, 1, Stat::None, 0},
        {"re_entry", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"card_counter", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"insurance", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
        {"run_it_twice", Grade::Mythic, Stat::SummonTwice, 1, Stat::None, 0},
        {"double_stack", Grade::Mythic, Stat::Other, 0, Stat::None, 0},
    };

    namespace
    {
        // 대전에 나오지 않는 카드
        // re_entry - 라이프가 0이 되면 끝나는 승패 규칙과 맞지 않음
        // vip_table, card_counter - 후보의 확률을 바꾸는데, 대전은 두 사람의 후보가 같음
        // insurance, double_stack - 다른 카드의 값을 바꿔 서버의 검사가 복잡해짐
        // 아래 열은 대전이 15웨이브라서 빼 둔 카드로, 웨이브를 늘리면 다시 넣을지 봄
        // comp, ante - 웨이브를 거듭하며 쌓이는데, 대전은 짧아 늦게 고르면 받을 것이 없음
        // upset, pocket_pair, trips, connector, heads_up, monotone, chip_and_a_chair, joker_bank - 대전은 빌드를 모을 만큼 길지 않음
        constexpr const char* Excluded[] = {"re_entry", "vip_table", "card_counter", "insurance", "double_stack",
            "comp", "ante", "upset", "pocket_pair", "trips", "connector", "heads_up",
            "monotone", "chip_and_a_chair", "joker_bank"};

        // 등급이 나올 확률, 1000분의 몇인지 (혼자 하는 하우스 룰의 21~50웨이브와 같은 값)
        constexpr uint32_t GradeOdds[] = {480, 330, 143, 40, 7};

        bool IsExcluded(const HouseCard& card)
        {
            return std::any_of(std::begin(Excluded), std::end(Excluded),
                [&card](const char* id) { return std::strcmp(id, card.id) == 0; });
        }

        float Limit(HouseStat stat, float value)
        {
            for (const HouseLimit& limit : HouseLimits)
            {
                if (limit.stat == stat)
                {
                    return std::clamp(value, limit.min, limit.max);
                }
            }

            return value;
        }
    }

    bool DrawOffer(const std::vector<HouseOffer>& previous, HouseOffer& offer)
    {
        // 카드마다 등급과 순서에 하나씩, 마지막 하나는 offer.random
        std::array<uint32_t, OfferSize * 2 + 1> random;
        if (FillRandom(random.data(), sizeof(random)) == false)
        {
            return false;
        }

        std::vector<uint8_t> pool;
        for (int card = 0; card < HouseCardCount; card++)
        {
            bool offered = HouseCards[card].grade == HouseGrade::Mythic
                && std::any_of(previous.begin(), previous.end(), [card](const HouseOffer& each)
                {
                    return std::find(each.cards.begin(), each.cards.end(), card) != each.cards.end();
                });
            if (offered == false && IsExcluded(HouseCards[card]) == false)
            {
                pool.push_back(static_cast<uint8_t>(card));
            }
        }

        for (int i = 0; i < OfferSize; i++)
        {
            int grade = 0;
            for (uint32_t roll = random[i * 2] % 1000; roll >= GradeOdds[grade]; grade++)
            {
                roll -= GradeOdds[grade];
            }

            // 신화가 모두 나왔으면 한 등급 아래에서 고름
            std::vector<uint8_t> choices;
            for (; choices.empty(); grade--)
            {
                std::copy_if(pool.begin(), pool.end(), std::back_inserter(choices),
                    [grade](uint8_t card) { return static_cast<int>(HouseCards[card].grade) == grade; });
            }

            uint8_t picked = choices[random[i * 2 + 1] % choices.size()];
            offer.cards[i] = picked;
            pool.erase(std::remove_if(pool.begin(), pool.end(), [picked](uint8_t card)
            {
                return card == picked || (HasPenalty(HouseCards[card]) && HasPenalty(HouseCards[picked]));
            }), pool.end());
        }

        offer.random = random.back();
        return true;
    }

    float HousePicks::Sum(HouseStat stat) const
    {
        return Limit(stat, sums[static_cast<size_t>(stat)]);
    }

    bool HousePicks::IsMaxed(HouseStat stat, float amount) const
    {
        return stat > HouseStat::Other && Limit(stat, sums[static_cast<size_t>(stat)] + amount) == Sum(stat);
    }

    bool HousePicks::CanPick(uint8_t number, int life) const
    {
        const HouseCard& card = HouseCards[number];
        bool lifeFull = card.stat == HouseStat::InstantLife && life >= MaxLife();
        bool lifeShort = card.penaltyStat == HouseStat::MaxLife && life + card.penalty < 1;
        return lifeFull == false && lifeShort == false
            && IsMaxed(card.stat, card.value) == false && IsMaxed(card.penaltyStat, card.penalty) == false;
    }

    uint8_t HousePicks::FirstSlot(const HouseOffer& offer, int life) const
    {
        for (uint8_t slot = 0; slot < OfferSize; slot++)
        {
            if (CanPick(offer.cards[slot], life))
            {
                return slot;
            }
        }

        return NoCard;
    }

    int HousePicks::Add(uint8_t number, int life)
    {
        if (number == NoCard)
        {
            return life;
        }

        const HouseCard& card = HouseCards[number];
        if (card.stat == HouseStat::InstantLife)
        {
            life = std::min(MaxLife(), life + static_cast<int>(card.value));
        }

        if (card.penaltyStat == HouseStat::MaxLife)
        {
            life += static_cast<int>(card.penalty);
        }

        sums[static_cast<size_t>(card.stat)] += card.value;
        sums[static_cast<size_t>(card.penaltyStat)] += card.penalty;
        return std::min(MaxLife(), life);
    }

    int HousePicks::MaxLife() const
    {
        return std::max(1, StartingLife + static_cast<int>(Sum(HouseStat::MaxLife)));
    }

    int HousePicks::ExchangeLimit() const
    {
        return HandSize + static_cast<int>(Sum(HouseStat::Exchange));
    }

    Milliseconds HousePicks::CombatLimit(int wave) const
    {
        return Milliseconds(WaveSeconds[wave - 1] * 1000 + static_cast<int>(Sum(HouseStat::TimeLimit) * 1000));
    }

    int HousePicks::JokersFor(int wave, bool cleared) const
    {
        if (cleared == false)
        {
            return static_cast<int>(Sum(HouseStat::LossJokers));
        }

        // 보스가 나오는 웨이브 = 조커 보상이 있는 웨이브
        float bonus = (WaveJokers[wave - 1] > 0 ? Sum(HouseStat::BossJokers) : 0)
            + (wave % JokerWaves == 0 ? Sum(HouseStat::WaveJokers) : 0);
        return WaveJokers[wave - 1] + static_cast<int>(bonus);
    }

    int HousePicks::SummonPoints(HandCategory category, int wave) const
    {
        int points = RetirePointsOf(category);
        if (points == 1 && wave % DoubleUpWaves == 0 && Sum(HouseStat::DoubleUp) > 0)
        {
            points = 2;
        }

        return wave % SummonTwiceWaves == 0 && Sum(HouseStat::SummonTwice) > 0 ? points * 2 : points;
    }

    int HousePicks::MaxJokers(int waveJokers, int summonPoints, int retireActions) const
    {
        // 랭크가 오른 유닛은 퇴장 점수가 최대 2점(★2 -> ★3) 늘어남
        int units = summonPoints + 2 * static_cast<int>(Sum(HouseStat::InstantPromote));

        int points = std::min(units, retireActions * RetirePointsOf(HandCategory::FiveOfAKind));
        int goal = RetirePointsPerJoker + static_cast<int>(Sum(HouseStat::RetireGoal));
        return waveJokers + static_cast<int>(Sum(HouseStat::InstantJokers)) + points / goal;
    }
}
