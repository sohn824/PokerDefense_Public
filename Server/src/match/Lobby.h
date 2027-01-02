#pragma once

#include <array>
#include <functional>
#include <memory>
#include <string>
#include <unordered_map>
#include <vector>

#include "Match.h"
#include "MatchProtocol.h"
#include "Matchmaker.h"
#include "Storage.h"

namespace match
{
    /**
     * Lobby - 접속한 사람마다 지금 상태(로그인, 대기, 대전)를 들고 메시지를 처리함
     *
     * 로직 스레드 하나에서만 쓰므로 락이 없음
     * 소켓과 DB를 모름 - 할 일은 Output으로 내보내고, 저장소의 답은 OnLoginResult와 OnMatchSaved로 돌려받음
     *
     * 상태 이동
     *   Connected --Login--> LoggingIn --저장소 응답--> Idle --QueueJoin--> Queued --매치 상대를 찾음--> Playing
     *   Queued --QueueLeave--> Idle, Playing --대전이 끝나 저장됨--> Idle
     *
     * 방은 연결이 아니라 계정에 묶임
     *   끊겨도 방은 남고, 같은 계정이 다시 로그인하면 Playing으로 돌아와 MatchResume으로 이어서 함
     *   방을 없애는 곳은 OnMatchSaved 하나, Match가 정해진 시간 안에 반드시 끝나므로 유령 방이 남지 않음
     */
    class Lobby
    {
    public:
        struct Output
        {
            std::function<void(SessionId, const std::vector<uint8_t>& payload)> send;
            std::function<void(SessionId)> close;                       // 먼저 보낸 메시지까지 보내고 끊음
            std::function<void(SessionId, const Login&)> requestLogin;  // 저장소에 계정 확인을 맡김
            std::function<void(const MatchRecord&)> saveMatch;          // 저장소에 대전 기록을 맡김
        };

        // firstMatchId - 대전 번호의 시작값 (서버를 다시 켜도 겹치지 않는 값을 넘겨야 함)
        Lobby(Output output, uint64_t firstMatchId, const MatchTimes& times, const TierLimits& tiers);

        void OnConnected(SessionId session);
        void OnMessage(SessionId session, const std::vector<uint8_t>& payload, Clock::time_point now);
        void OnClosed(SessionId session, Clock::time_point now);
        void OnLoginResult(SessionId session, LoginStatus status, const Account& account, Clock::time_point now);

        // 저장이 끝난 뒤에 결과를 알리고 방을 없앰, 저장에 실패했으면 RP가 그대로인 무효로 알림
        void OnMatchSaved(uint64_t matchId, bool saved, const std::array<RpChange, 2>& changes);

        // 매치 상대를 찾아 방을 열고, 대전마다 제한 시간을 확인하고, 끝난 대전의 저장을 맡김
        // 로직 스레드가 10ms마다 부름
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
            std::array<uint32_t, ModeCount> rp{};  // 모드별 RP (MatchMode 값이 배열 번호)
            MatchMode mode = MatchMode::Classic;   // 대기 중인 규칙
            uint64_t matchId = 0;
            int seat = 0;
        };

        struct Room
        {
            std::array<int64_t, 2> accounts{};
            std::array<SessionId, 2> sessions{};  // 대전 메시지를 주고받는 연결, 끊겼으면 0
            std::unique_ptr<Match> match;
            bool saving = false;
        };

        void OnMatchMessage(SessionId session, const Player& player, MessageType type,
            const std::vector<uint8_t>& payload, Clock::time_point now);
        void OpenRoom(const Matchmaker::Pair& pair, Clock::time_point now);
        void Remove(SessionId session, Clock::time_point now);

        const Output output;
        const MatchTimes times;
        const TierLimits tiers;
        uint64_t nextMatchId;
        Matchmaker matchmaker;
        std::unordered_map<SessionId, Player> players;
        std::unordered_map<int64_t, SessionId> online;    // 계정 -> 지금 쓰는 연결
        std::unordered_map<int64_t, uint64_t> playing;    // 계정 -> 하고 있는 대전 (끊겨 있어도 남음)
        std::unordered_map<uint64_t, Room> rooms;         // 대전 번호 -> 방
    };
}
