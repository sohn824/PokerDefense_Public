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
        const auto group = std::upper_bound(limits.begin(), limits.end(), rp) - limits.begin();
        // 브론즈와 다이아는 한쪽 끝이 없어 각각 실버와 플래티넘의 구간 폭을 씀
        const auto interval = std::clamp<int>(static_cast<int>(group), 1, 3);
        const int64_t width = std::max<int64_t>(1, int64_t(limits[interval]) - limits[interval - 1]);
        const int64_t start = group == 0 ? int64_t(limits[0]) - width : limits[group - 1];
        if (static_cast<size_t>(group) == limits.size() && int64_t(rp) >= start + width)
        {
            return Tier::Royal;
        }
        const auto division = std::clamp<int64_t>((int64_t(rp) - start) * 3 / width, 0, 2);
        return static_cast<Tier>(group * 3 + division);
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
