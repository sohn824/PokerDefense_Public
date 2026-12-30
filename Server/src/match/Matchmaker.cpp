#include "Matchmaker.h"

#include <algorithm>

namespace match
{
    namespace
    {
        constexpr int64_t RangeStep = 100;                // 처음 허용하는 RP 차이이자, 한 번에 넓히는 폭
        constexpr std::chrono::seconds RangeInterval{5};  // 범위를 넓히는 간격
    }

    void Matchmaker::Join(SessionId session, const std::string& ruleset, MatchMode mode, uint32_t rp, Clock::time_point now)
    {
        waiting.push_back({session, ruleset, mode, rp, now});
    }

    bool Matchmaker::Leave(SessionId session)
    {
        auto found = std::find_if(waiting.begin(), waiting.end(),
            [session](const Entry& entry) { return entry.session == session; });
        if (found == waiting.end())
        {
            return false;
        }

        waiting.erase(found);
        return true;
    }

    std::vector<Matchmaker::Pair> Matchmaker::TakePairs(Clock::time_point now)
    {
        std::vector<Pair> pairs;
        std::vector<bool> taken(waiting.size(), false);
        for (size_t i = 0; i < waiting.size(); i++)
        {
            if (taken[i])
            {
                continue;
            }

            // i가 j보다 먼저 들어왔으므로 i의 범위가 항상 더 넓거나 같음
            const Entry& first = waiting[i];
            int64_t range = RangeStep * (1 + (now - first.joinedAt) / RangeInterval);

            // 조건에 맞는 사람 중 가장 먼저 들어온 사람을 고름 (RP가 가장 가까운 사람이 아님)
            for (size_t j = i + 1; j < waiting.size(); j++)
            {
                const Entry& second = waiting[j];
                int64_t difference = static_cast<int64_t>(first.rp) - static_cast<int64_t>(second.rp);
                if (taken[j] == false && first.ruleset == second.ruleset && first.mode == second.mode
                    && difference <= range && difference >= -range)
                {
                    taken[i] = true;
                    taken[j] = true;
                    pairs.push_back({first.session, second.session});
                    break;
                }
            }
        }

        // 매칭된 사람을 빼고, 남은 사람은 들어온 순서대로 둠
        if (pairs.empty() == false)
        {
            std::vector<Entry> rest;
            for (size_t i = 0; i < waiting.size(); i++)
            {
                if (taken[i] == false)
                {
                    rest.push_back(std::move(waiting[i]));
                }
            }

            waiting = std::move(rest);
        }

        return pairs;
    }
}
