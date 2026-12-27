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
            int life = 0;           // 이 웨이브가 끝난 뒤 라이프 (0 아래로 내려가지 않음)
            uint8_t card = NoCard;  // 이 웨이브 앞에 고른 하우스 룰 카드
        };

        struct Side
        {
            int64_t accountId = 0;
            Outcome outcome = Outcome::Void;
            std::vector<Deal> deals;  // 웨이브마다 이 사람이 받은 카드
            std::vector<uint8_t> cards;  // 고른 하우스 룰 카드, 2웨이브부터 순서대로 (공개한 것만)
            std::vector<Wave> waves;  // 끝까지 치른 웨이브만
            std::vector<BoardAction> actions;
        };

        uint64_t matchId = 0;
        MatchMode mode = MatchMode::Classic;
        bool ranked = true;               // RP를 바꾸는 대전인지
        EndReason reason = EndReason::Life;
        std::array<Side, 2> sides;
        std::vector<HouseOffer> offers;   // 하우스 룰 후보, 2웨이브부터 순서대로
    };

    /**
     * Match - 1:1 대전 한 판의 진행 (서버가 시간과 순서를 정하고, 받은 행동을 검사함)
     *
     * 준비 --둘 다 Ready--> 전투 --둘 다 WaveResult--> 정산 --settle 뒤--> 다음 웨이브의 준비
     * 하우스 룰은 정산과 다음 준비 사이에 고르기가 있음, 손패는 둘 다 고른 뒤에 나눠 줌
     *   손패를 먼저 보내면 화면에서 가려도 통신을 보는 사람은 손패에 맞춰 카드를 고를 수 있음
     *
     * 멈추지 않는 이유 - 단계마다 끝나는 시각이 정해져 있음
     *   고르기: 시간이 지나면 고를 수 있는 첫 카드로 대신 고름
     *   준비: 시간이 지나면 처음 받은 손패로 대신 확정하고 Ready로 봄 (연결이 끊긴 사람도 같음)
     *   전투: 제한 시간 뒤에도 결과가 없으면 끊긴 사람처럼 reconnect만큼 기다렸다가 짐
     * 숨기는 것 - 둘 다 손패를 확정하기 전에는 상대의 손패와 이번 웨이브의 보드 조작을 보내지 않음
     *   상대의 결과를 보고 내 손패를 정하면, 늦게 고르는 쪽이 유리함
     *   하우스 룰 카드도 같음 (라이프가 바뀌는 것도 공개할 때 반영함)
     *
     * seat - 두 사람을 0과 1로 가리킴
     * 로직 스레드에서만 쓰고, 소켓과 DB를 모름
     */
    class Match
    {
    public:
        using Send = std::function<void(int seat, const std::vector<uint8_t>& payload)>;

        // send - 연결이 끊긴 seat로는 부르지 않음
        Match(uint64_t id, MatchMode mode, const std::array<int64_t, 2>& accounts, const MatchTimes& times, Send send);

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

        // 하우스 룰 후보를 뽑는 함수, 테스트가 정해진 카드를 내려고 바꿈
        std::function<bool(const std::vector<HouseOffer>& previous, HouseOffer& offer)> drawOffer = DrawOffer;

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
            HousePicks picks;
            std::array<Milliseconds, WaveCount> combatLimits{};  // 웨이브마다의 전투 제한 시간 (시작한 웨이브까지)

            // 고르는 중인 카드
            bool picked = false;
            uint8_t slot = NoCard;

            // 이번 웨이브
            bool confirmed = false;
            bool ready = false;
            bool hasResult = false;
            HandConfirmed hand;
            WaveResult result;

            size_t delivered = 0;          // 이 사람의 조작 중 상대에게 보낸 수
        };

        void StartNext(Clock::time_point now);  // 하우스 룰이면 고르기부터, 아니면 바로 다음 웨이브
        void StartPick(Clock::time_point now);
        bool Pick(int seat, const HousePick& pick, Clock::time_point now);
        void SetPick(int seat, uint8_t slot, Clock::time_point now);
        void RevealPicks(Clock::time_point now);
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
        void SendOffer(int seat, Clock::time_point now);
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
