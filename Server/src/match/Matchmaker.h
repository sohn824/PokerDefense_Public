#pragma once

#include <chrono>
#include <cstdint>
#include <string>
#include <utility>
#include <vector>

#include "MatchProtocol.h"

namespace match
{
    using Clock = std::chrono::steady_clock;
    using SessionId = uint64_t;  // net::SessionId와 같은 값 (소켓 헤더를 끌어오지 않으려고 따로 둠)

    /**
     * Matchmaker - 대기열에서 서로 매치 상대가 될 두 사람을 찾음
     *
     * 매치 상대의 조건 - 규칙 버전과 대전 규칙이 같고, RP 차이가 허용 범위 안
     * 허용 범위는 100에서 시작해 기다린 시간 5초마다 100씩 넓어짐
     * 두 사람의 범위가 다르면 더 오래 기다린 쪽(넓은 쪽)을 씀 -> 새로 온 사람이 오래 기다린 사람을 바로 구제함
     */
    class Matchmaker
    {
    public:
        using Pair = std::pair<SessionId, SessionId>;

        void Join(SessionId session, const std::string& ruleset, MatchMode mode, uint32_t rp, Clock::time_point now);
        bool Leave(SessionId session);  // 대기열에 없으면 false

        // 매치할 두 사람을 모두 찾아 대기열에서 빼고 돌려줌, 오래 기다린 사람부터 상대를 고름
        // 부른 뒤에는 서로 매치 상대가 될 수 없는 사람만 남으므로, 자주 불러도 훑는 수가 적음
        std::vector<Pair> TakePairs(Clock::time_point now);

        size_t Count() const { return waiting.size(); }

    private:
        struct Entry
        {
            SessionId session;
            std::string ruleset;
            MatchMode mode;
            uint32_t rp;
            Clock::time_point joinedAt;
        };

        std::vector<Entry> waiting;  // 들어온 순서
    };
}
