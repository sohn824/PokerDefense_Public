#include "Rating.h"

#include <algorithm>
#include <cmath>

namespace match
{
    namespace
    {
        // 한 판에 바뀔 수 있는 최대 RP
        constexpr double MaxChange = 24;
        constexpr double MaxChangeEarly = 48;
        constexpr int64_t EarlyGames = 10;
    }

    Tier TierOf(uint32_t rp, const TierLimits& limits)
    {
        return static_cast<Tier>(std::upper_bound(limits.begin(), limits.end(), rp) - limits.begin());
    }

    uint32_t UpdateRp(uint32_t rp, int64_t games, uint32_t opponentRp, Outcome outcome)
    {
        if (outcome == Outcome::Void)
        {
            return rp;
        }

        double difference = static_cast<double>(opponentRp) - static_cast<double>(rp);
        double expected = 1.0 / (1.0 + std::pow(10.0, difference / 400.0));
        double score = outcome == Outcome::Win ? 1.0 : outcome == Outcome::Draw ? 0.5 : 0.0;
        double change = (games < EarlyGames ? MaxChangeEarly : MaxChange) * (score - expected);
        return static_cast<uint32_t>(std::max<int64_t>(0, static_cast<int64_t>(rp) + std::lround(change)));
    }
}
