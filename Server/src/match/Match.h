#pragma once

#include <array>
#include <functional>
#include <vector>

#include "MatchProtocol.h"
#include "MatchRules.h"
#include "Matchmaker.h"

namespace match
{
    // 끝난 대전의 기록 (DB에 저장함)
    struct MatchRecord
    {
        struct Wave
        {
            HandConfirmed hand;
            WaveResult result;
            int life = 0;  // 이 웨이브가 끝난 뒤 라이프 (0 아래로 내려가지 않음)
        };

        struct Side
        {
            int64_t accountId = 0;
            Outcome outcome = Outcome::Void;
            std::vector<Wave> waves;  // 끝까지 치른 웨이브만
            std::vector<BoardAction> actions;
        };

        uint64_t matchId = 0;
        EndReason reason = EndReason::Life;
        std::vector<Deal> deals;  // 웨이브마다 두 사람이 함께 쓴 카드
        std::array<Side, 2> sides;
    };

    /**
     * Match - 1:1 대전 한 판의 진행 (서버가 시간과 순서를 정하고, 받은 행동을 검사함)
     *
     * 준비 --둘 다 Ready--> 전투 --둘 다 WaveResult--> 정산 --settle 뒤--> 다음 웨이브의 준비
     *
     * 멈추지 않는 이유 - 단계마다 끝나는 시각이 정해져 있음
     *   준비: 시간이 지나면 처음 받은 손패로 대신 확정하고 Ready로 봄 (연결이 끊긴 사람도 같음)
     *   전투: 제한 시간 뒤에도 결과가 없으면 끊긴 사람처럼 reconnect만큼 기다렸다가 짐
     * 숨기는 것 - 둘 다 손패를 확정하기 전에는 상대의 손패와 이번 웨이브의 보드 조작을 보내지 않음
     *   같은 카드를 받으므로, 상대가 먼저 고른 결과를 보면 내가 뽑을 카드를 알게 됨
     *
     * seat - 두 사람을 0과 1로 가리킴
     * 로직 스레드에서만 쓰고, 소켓과 DB를 모름
     */
    class Match
    {
    public:
        using Send = std::function<void(int seat, const std::vector<uint8_t>& payload)>;

        // send - 연결이 끊긴 seat로는 부르지 않음
        Match(uint64_t id, const std::array<int64_t, 2>& accounts, const MatchTimes& times, Send send);

        void Start(Clock::time_point now);

        // 대전 메시지 하나를 처리함 (대전 메시지가 아니거나 규칙에 어긋나면 그 사람이 짐)
        void OnMessage(int seat, MessageType type, const std::vector<uint8_t>& payload, Clock::time_point now);

        // seat의 클라이언트가 MatchFound를 받았다고 알림
        // 매칭되는 순간 끊겨 이것이 오지 않은 채 끝난 대전은 무효 (시작한 줄도 모르는 대전으로 RP를 잃지 않게 함)
        void OnEntered(int seat) { seats[seat].entered = true; }
        void OnDisconnected(int seat, Clock::time_point now);
        void OnResumed(int seat, uint16_t receivedActions, Clock::time_point now);

        // 시간이 지나 바뀌는 일을 처리함, 로직 스레드가 계속 부름
        void Update(Clock::time_point now);

        bool IsFinished() const { return finished; }
        const MatchRecord& Record() const { return record; }  // 끝난 뒤에만 완전함

    private:
        struct Seat
        {
            bool connected = true;
            Clock::time_point disconnectedAt;
            bool entered = false;          // 이 사람의 클라이언트가 대전이 시작된 것을 앎
            bool failed = false;           // 돌아오지 않았거나 규칙을 어겨 이길 수 없음
            EndReason failReason = EndReason::Disconnected;

            int life = StartingLife;
            int totalDamage = 0;
            int64_t totalCombatMs = 0;
            Milliseconds bank{0};
            int waveJokers = 0;            // 웨이브 보상으로 받은 조커
            int usedJokers = 0;
            int retirePoints = 0;          // 지금까지 소환한 유닛의 퇴장 점수 합 (얻을 수 있는 최대)
            int retireActions = 0;

            // 이번 웨이브
            bool confirmed = false;
            bool ready = false;
            bool hasResult = false;
            HandConfirmed hand;
            WaveResult result;

            size_t delivered = 0;          // 이 사람의 조작 중 상대에게 보낸 수
        };

        void StartWave(Clock::time_point now);
        bool Confirm(int seat, const HandMessage& hand, bool automatic);
        void MarkReady(int seat, Clock::time_point now);
        void StartCombat(Clock::time_point now);
        bool AddAction(int seat, const BoardAction& action);
        bool AddResult(int seat, const WaveResult& result, Clock::time_point now);
        void Settle(Clock::time_point now);
        void Fail(int seat, EndReason reason);
        void Finish(int winner, EndReason reason);  // 대전을 받지 못한 사람이 있으면 무효로 끝냄
        void FinishVoid(EndReason reason);

        bool IsRevealed() const { return seats[0].confirmed && seats[1].confirmed; }
        Milliseconds PrepareTime() const { return wave == 1 ? times.prepare + times.firstWave : times.prepare; }
        WaveStart WaveStartFor(int seat) const;
        void SendTo(int seat, const std::vector<uint8_t>& payload);
        void SendStateOf(int seat);     // seat의 상태를 상대에게 보냄
        void SendActionsOf(int seat);   // seat의 조작 중 아직 안 보낸 것을, 보여 줘도 되는 데까지 상대에게 보냄

        const MatchTimes times;
        const Send send;
        MatchPhase phase = MatchPhase::Preparing;
        Clock::time_point phaseStart;
        int wave = 0;
        std::array<Seat, 2> seats;
        bool finished = false;
        MatchRecord record;
    };
}
