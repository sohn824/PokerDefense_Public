#pragma once

#include <array>
#include <functional>
#include <string>
#include <unordered_map>
#include <vector>

#include "AccountStore.h"
#include "MatchProtocol.h"
#include "Matchmaker.h"

namespace match
{
    /**
     * Lobby - 접속한 사람마다 지금 상태(로그인, 대기, 대전)를 들고 메시지를 처리함
     *
     * 로직 스레드 하나에서만 쓰므로 락이 없음
     * 소켓과 DB를 모름 - 할 일은 Output으로 내보내고, 로그인 결과는 OnLoginResult로 돌려받음
     *
     * 상태 이동
     *   Connected --Login--> LoggingIn --저장소 응답--> Idle --QueueJoin--> Queued --짝을 찾음--> Playing
     *   Queued --QueueLeave--> Idle, Playing --한쪽이 항복하거나 끊김--> 둘 다 Idle
     *
     * 유령 방을 막는 방법 - 방과 대기열에서 빼는 일을 Leave 한 곳에서만 함
     *   취소, 항복, 끊김, 다른 기기 로그인이 모두 Leave를 거치고, 로직 스레드가 하나라 취소와 매칭이 동시에 일어나지 않음
     */
    class Lobby
    {
    public:
        struct Output
        {
            std::function<void(SessionId, const std::vector<uint8_t>& payload)> send;
            std::function<void(SessionId)> close;                    // 먼저 보낸 메시지까지 보내고 끊음
            std::function<void(SessionId, const Login&)> requestLogin;  // 저장소에 계정 확인을 맡김
        };

        // firstMatchId - 대전 번호의 시작값 (서버를 다시 켜도 겹치지 않는 값을 넘겨야 함)
        Lobby(Output output, uint64_t firstMatchId);

        void OnConnected(SessionId session);
        void OnMessage(SessionId session, const std::vector<uint8_t>& payload, Clock::time_point now);
        void OnLoginResult(SessionId session, LoginStatus status, const Account& account);
        void OnClosed(SessionId session);

        // 대기열에서 짝을 찾아 방을 만듦, 로직 스레드가 계속 부름
        void Update(Clock::time_point now);

        size_t PlayerCount() const { return players.size(); }
        size_t QueueCount() const { return matchmaker.Count(); }
        size_t RoomCount() const { return rooms.size(); }

    private:
        enum class State
        {
            Connected,
            LoggingIn,
            Idle,
            Queued,
            Playing,
        };

        struct Player
        {
            State state = State::Connected;
            std::string ruleset;
            int64_t accountId = 0;
            std::string name;
            uint32_t rp = 0;
            uint64_t matchId = 0;
        };

        void Leave(SessionId session, Player& player);
        void Remove(SessionId session);

        Output output;
        uint64_t nextMatchId;
        Matchmaker matchmaker;
        std::unordered_map<SessionId, Player> players;
        std::unordered_map<int64_t, SessionId> online;                   // 계정 -> 지금 쓰는 연결
        std::unordered_map<uint64_t, std::array<SessionId, 2>> rooms;    // 대전 번호 -> 두 사람
    };
}
