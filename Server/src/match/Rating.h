#pragma once

#include <array>
#include <cstdint>

#include "MatchProtocol.h"

namespace match
{
    constexpr uint32_t StartRp = 1000;

    // 대전 전후의 RP
    struct RpChange
    {
        uint32_t before = 0;
        uint32_t after = 0;
    };

    // 레귤러부터 레전드까지, 계급마다 시작하는 RP (오름차순)
    using TierLimits = std::array<uint32_t, 4>;
    constexpr TierLimits DefaultTiers{900, 1100, 1300, 1500};

    Tier TierOf(uint32_t rp, const TierLimits& limits);

    /**
     * UpdateRp - 대전 결과로 바뀐 RP (Elo 방식)
     *
     * 두 사람의 RP 차이로 내가 이길 확률을 어림하고, 실제 결과가 그보다 좋았던 만큼 올림
     *   RP가 같으면 확률 50%, 400 높으면 약 91% -> 강한 상대를 이길수록 많이 오르고, 약한 상대에게 질수록 많이 내려감
     * games - 지금까지 한 판 수, 처음 10판은 두 배로 움직여 실력에 맞는 RP를 빨리 찾게 함
     */
    uint32_t UpdateRp(uint32_t rp, int64_t games, uint32_t opponentRp, Outcome outcome);
}
