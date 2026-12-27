#pragma once

#include <array>
#include <cstdint>
#include <string>
#include <vector>

#include "Hand.h"
#include "HouseCards.h"

namespace match
{
    /**
     * 대전 프로토콜 v3
     *
     * 프레임([길이 4바이트][본문])과 빅엔디언은 결과 제출 프로토콜(Protocol.h)과 같고, 버전은 따로 셈
     * 본문은 [버전][종류] 뒤에 아래 값을 순서대로 이어 붙임 (문자열은 [길이 1바이트][UTF-8])
     * 각 메시지의 값은 아래 같은 이름의 구조체에 적힌 순서와 같음
     * 구조체가 없는 메시지는 [버전][종류]뿐, 예외로 Ready와 CombatStart는 뒤에 웨이브 번호 1바이트가 붙음
     *
     * 대전 한 판의 흐름
     *   MatchFound -> 웨이브 15번 반복 -> MatchResult
     *   웨이브 = WaveStart -> (HandConfirm -> HandConfirmed) -> 둘 다 확정하면 HandReveal -> Ready -> 둘 다 Ready면 CombatStart -> WaveResult
     *   하우스 룰은 2웨이브부터 WaveStart 앞에 카드를 고름
     *     HouseOffer -> HousePick -> 둘 다 고르면 HouseReveal -> WaveStart
     *   보드 조작(BoardAction)은 웨이브 내내 보냄, 상대에게는 OpponentAction으로 전달됨
     * 다시 접속하면
     *   Login -> LoginResult(matchId) -> MatchResume -> MatchState -> 놓친 메시지들
     *   대전을 기억하지 못하면(게임을 껐다 켬) MatchResume 대신 Surrender를 보냄
     */

    // 프로토콜 형식이 바뀌면 이 값을 올림
    constexpr uint8_t ProtocolVersion = 3;

    // 본문 최대 크기, 넘으면 연결 끊음
    constexpr uint32_t MaxPayloadSize = 1024;

    constexpr size_t MaxRulesetLength = 32;
    constexpr size_t TokenSize = 32;

    enum class MessageType : uint8_t
    {
        Login = 1,        // 접속하고 처음 보냄, 토큰이 없으면 새 게스트 계정을 만듦
        LoginResult = 2,
        QueueJoin = 3,
        QueueLeave = 4,   // 답은 QueueLeft나 MatchFound 중 하나 (먼저 매칭됐으면 취소되지 않음)
        QueueLeft = 5,
        MatchFound = 6,
        Surrender = 7,
        MatchResult = 8,
        Ping = 9,         // 로그인한 뒤 5초마다 보냄, 15초 동안 아무것도 안 오면 서버가 끊음
        Pong = 10,
        WaveStart = 11,
        HandConfirm = 12,    // 손패 확정
        HandConfirmed = 13,  // 서버가 받아들인 내 손패 (시간이 지나 서버가 대신 확정했을 때도 옴)
        HandReveal = 14,     // 상대의 손패, 둘 다 확정한 뒤에만 보냄
        BoardAction = 15,
        OpponentAction = 16, // 상대의 BoardAction, 이번 웨이브 것은 HandReveal 뒤에만 보냄
        Ready = 17,          // 배치까지 마침
        CombatStart = 18,
        WaveResult = 19,
        OpponentState = 20,
        MatchResume = 21,
        MatchState = 22,
        HouseOffer = 23,
        HousePick = 24,
        HouseReveal = 25,    // 두 사람이 고른 카드, 둘 다 고른 뒤에만 보냄
    };

    // 대전 규칙, 규칙이 다르면 만나지 않고 RP도 따로 셈
    enum class MatchMode : uint8_t
    {
        Classic = 0,
        HouseRules = 1,
    };

    constexpr size_t ModeCount = 2;

    // Ok가 아니면 서버가 LoginResult를 보낸 뒤 연결을 끊음
    enum class LoginStatus : uint8_t
    {
        Ok = 0,
        UnknownToken = 1,     // 서버에 없는 토큰
        ServerError = 2,      // 저장 실패, 잠시 뒤 다시 접속하면 됨
        LoggedInElsewhere = 3, // 같은 계정이 다른 연결로 로그인함 (이때는 로그인한 뒤에도 옴)
        UnsupportedRuleset = 4 // 서버와 규칙 버전이 다름, 게임을 업데이트해야 함
    };

    // RP로 정하는 계급, 구간은 서버만 앎 (Rating.h)
    enum class Tier : uint8_t
    {
        BronzeIII = 0,
        BronzeII = 1,
        BronzeI = 2,
        SilverIII = 3,
        SilverII = 4,
        SilverI = 5,
        GoldIII = 6,
        GoldII = 7,
        GoldI = 8,
        PlatinumIII = 9,
        PlatinumII = 10,
        PlatinumI = 11,
        DiamondIII = 12,
        DiamondII = 13,
        DiamondI = 14,
        Royal = 15,
    };

    // 계정의 주인임을 증명하는 무작위 값, 서버가 만들어 기기에 한 번만 줌
    using Token = std::array<uint8_t, TokenSize>;

    struct Login
    {
        std::string ruleset;
        bool hasToken = false;
        Token token{};
    };

    struct Rating
    {
        uint32_t rp = 0;
        Tier tier = Tier::BronzeIII;
    };

    struct LoginResult
    {
        LoginStatus status = LoginStatus::Ok;
        std::string name;
        std::array<Rating, ModeCount> ratings;  // MatchMode 순서
        uint64_t matchId = 0;   // 이어서 할 대전이 있으면 그 번호, 없으면 0
        bool hasToken = false;  // 계정을 새로 만들었을 때만 true
        Token token{};
    };

    struct MatchFound
    {
        uint64_t matchId = 0;
        MatchMode mode = MatchMode::Classic;
        std::string opponentName;
        Rating opponent;  // 이 규칙의 RP와 계급
    };

    struct HouseOfferMessage
    {
        uint8_t wave = 0;       // 이 웨이브의 손패를 받기 전에 고름
        uint32_t pickMs = 0;    // 고를 수 있는 남은 시간
        HouseOffer offer;       // 두 사람이 같음
    };

    struct HousePick
    {
        uint8_t wave = 0;
        uint8_t slot = NoCard;  // 고른 자리(0~2), 고를 수 있는 카드가 없으면 NoCard
    };

    struct HouseReveal
    {
        uint8_t wave = 0;
        uint8_t slot = NoCard;  // 내가 고른 자리, 시간이 지나 서버가 대신 골랐으면 보낸 것과 다를 수 있음
        uint8_t opponentSlot = NoCard;
    };

    struct WaveStart
    {
        uint8_t wave = 0;         // 1부터
        uint32_t prepareMs = 0;   // 준비 시간
        uint32_t bankMs = 0;      // 준비 시간을 넘기면 깎이는, 내게 남은 추가 시간
        Deal deal{};              // 앞 5장이 손패, 뒤 5장이 교체하면 차례로 나올 카드
    };

    // HandConfirm, HandReveal이 함께 씀
    struct HandMessage
    {
        uint8_t wave = 0;
        HandPlay play;            // 교체한 자리 수, 자리들, 조커 자리
        HandCategory category = HandCategory::HighCard;
    };

    struct HandConfirmed
    {
        bool automatic = false;   // 시간이 지나 서버가 대신 확정함
        HandMessage hand;
    };

    enum class ActionType : uint8_t
    {
        Place = 0,     // 대기 유닛을 from에 놓거나 합침
        Replace = 1,   // from의 유닛을 퇴장시키고 대기 유닛을 놓음
        Discard = 2,   // 대기 유닛을 버림
        Move = 3,      // from -> 빈 칸 to
        Swap = 4,      // from <-> to
        Merge = 5,     // from을 to에 합침
        Combine = 6,   // from과 to를 조합해 to에 놓음
        Retire = 7,    // from을 퇴장시킴
    };

    // 보드 조작 하나 (BoardAction, OpponentAction이 함께 씀)
    struct BoardAction
    {
        uint8_t wave = 0;
        uint16_t sequence = 0;    // 판 전체에서 0부터 1씩 늘어남
        uint16_t tick = 0;        // 전투 시작 뒤 몇 번째 계산 단계인지 (1초에 60번, 전투 전이면 0)
        ActionType type = ActionType::Place;
        uint8_t from = 0;
        uint8_t to = 0;           // 칸을 하나만 쓰는 조작은 0
    };

    struct WaveResult
    {
        uint8_t wave = 0;
        uint16_t damage = 0;      // 라이프 피해, 막아 냈으면 0 (남은 라이프보다 커도 그대로 보냄)
        uint32_t combatMs = 0;    // 게임 시간으로 잰 전투 시간
    };

    struct OpponentState
    {
        uint8_t life = 0;
        bool confirmed = false;
        bool ready = false;
        bool connected = false;
        bool picked = false;         // 고르는 중인 카드를 골랐는지 (무엇인지는 HouseReveal에서 알림)
        uint32_t totalDamage = 0;    // 끝난 웨이브의 라이프 피해 합계
        uint32_t totalCombatMs = 0;  // 끝난 웨이브의 전투 시간 합계
    };

    enum class Outcome : uint8_t
    {
        Lose = 0,
        Win = 1,
        Draw = 2,
        Void = 3,   // 무효, 기록에는 남지만 승패가 없음
    };

    enum class EndReason : uint8_t
    {
        Life = 0,         // 한쪽만 라이프가 0이 됨
        Damage = 1,       // 라이프 피해 합계로 가림
        CombatTime = 2,   // 피해까지 같아 전투 시간 합계로 가림 (이것도 같으면 무승부)
        Surrender = 3,
        Disconnected = 4,
        InvalidPlay = 5,  // 규칙에 어긋난 행동을 보냄
        ServerError = 6,  // 결과를 저장하지 못함
        LifeLeft = 7,     // 끝까지 버티고 남은 라이프로 가림 (하우스 룰만)
    };

    struct MatchResult
    {
        uint64_t matchId = 0;
        Outcome outcome = Outcome::Void;
        EndReason reason = EndReason::Life;

        // 내 RP와 계급, 무효면 전과 후가 같음
        uint32_t rpBefore = 0;
        uint32_t rpAfter = 0;
        Tier tierBefore = Tier::BronzeIII;
        Tier tierAfter = Tier::BronzeIII;
    };

    // MatchFound를 받자마자 보내고(대전을 받았다는 뜻), 다시 접속했을 때도 보냄
    struct MatchResume
    {
        uint64_t matchId = 0;
        uint16_t receivedActions = 0;  // 지금까지 받은 OpponentAction 수, 서버가 그 뒤부터 다시 보냄
    };

    enum class MatchPhase : uint8_t
    {
        Preparing = 0,
        Fighting = 1,
        Settling = 2,
        Picking = 3,    // 다음 웨이브의 하우스 룰 카드를 고르는 중
    };

    // 한 웨이브에 두 사람이 고른 카드 번호 (받지 않았으면 NoCard)
    struct HouseTurn
    {
        uint8_t card = NoCard;
        uint8_t opponentCard = NoCard;
        uint32_t random = 0;
    };

    // 다시 접속했을 때 지금 상황, 아래에서 false인 것은 서버가 받지 못한 것이므로 다시 보내야 함
    struct MatchState
    {
        uint64_t matchId = 0;
        MatchPhase phase = MatchPhase::Preparing;
        uint32_t phaseMs = 0;       // 이 단계가 시작된 뒤 지난 시간
        uint8_t life = 0;
        uint16_t nextSequence = 0;  // 서버가 다음에 받을 BoardAction의 순서 번호
        bool confirmed = false;
        bool ready = false;
        bool hasResult = false;
        WaveStart wave;             // 이번 웨이브의 WaveStart와 같은 값, Picking이면 끝난 웨이브의 것
        bool picked = false;        // Picking일 때 내 HousePick을 받았는지 (후보는 뒤이어 HouseOffer로 다시 보냄)
        std::vector<HouseTurn> turns;  // 지금까지 공개한 카드, 2웨이브부터 순서대로
    };

    // 종류를 읽음, 버전이 다르거나 너무 짧으면 false
    bool ReadType(const std::vector<uint8_t>& payload, MessageType& type);

    // [버전][종류]뿐인 메시지
    std::vector<uint8_t> Encode(MessageType type);

    // [서버가 쓰는 함수]
    bool DecodeLogin(const std::vector<uint8_t>& payload, Login& login);
    std::vector<uint8_t> EncodeLoginResult(const LoginResult& result);
    bool DecodeQueueJoin(const std::vector<uint8_t>& payload, MatchMode& mode);
    std::vector<uint8_t> EncodeMatchFound(const MatchFound& found);
    std::vector<uint8_t> EncodeHouseOffer(const HouseOfferMessage& offer);
    bool DecodeHousePick(const std::vector<uint8_t>& payload, HousePick& pick);
    std::vector<uint8_t> EncodeHouseReveal(const HouseReveal& reveal);
    std::vector<uint8_t> EncodeWaveStart(const WaveStart& start);
    bool DecodeHandConfirm(const std::vector<uint8_t>& payload, HandMessage& hand);
    std::vector<uint8_t> EncodeHandConfirmed(const HandConfirmed& confirmed);
    std::vector<uint8_t> EncodeHandReveal(const HandMessage& hand);
    bool DecodeBoardAction(const std::vector<uint8_t>& payload, BoardAction& action);
    std::vector<uint8_t> EncodeOpponentAction(const BoardAction& action);
    bool DecodeReady(const std::vector<uint8_t>& payload, uint8_t& wave);
    std::vector<uint8_t> EncodeCombatStart(uint8_t wave);
    bool DecodeWaveResult(const std::vector<uint8_t>& payload, WaveResult& result);
    std::vector<uint8_t> EncodeOpponentState(const OpponentState& state);
    std::vector<uint8_t> EncodeMatchResult(const MatchResult& result);
    bool DecodeMatchResume(const std::vector<uint8_t>& payload, MatchResume& resume);
    std::vector<uint8_t> EncodeMatchState(const MatchState& state);

    // [테스트에서만 쓰는 함수] 서버 테스트가 클라이언트 역할을 할 때 사용
    std::vector<uint8_t> EncodeLogin(const Login& login);
    bool DecodeLoginResult(const std::vector<uint8_t>& payload, LoginResult& result);
    std::vector<uint8_t> EncodeQueueJoin(MatchMode mode);
    bool DecodeMatchFound(const std::vector<uint8_t>& payload, MatchFound& found);
    bool DecodeHouseOffer(const std::vector<uint8_t>& payload, HouseOfferMessage& offer);
    std::vector<uint8_t> EncodeHousePick(const HousePick& pick);
    bool DecodeHouseReveal(const std::vector<uint8_t>& payload, HouseReveal& reveal);
    bool DecodeWaveStart(const std::vector<uint8_t>& payload, WaveStart& start);
    std::vector<uint8_t> EncodeHandConfirm(const HandMessage& hand);
    bool DecodeHandConfirmed(const std::vector<uint8_t>& payload, HandConfirmed& confirmed);
    bool DecodeHandReveal(const std::vector<uint8_t>& payload, HandMessage& hand);
    std::vector<uint8_t> EncodeBoardAction(const BoardAction& action);
    bool DecodeOpponentAction(const std::vector<uint8_t>& payload, BoardAction& action);
    std::vector<uint8_t> EncodeReady(uint8_t wave);
    std::vector<uint8_t> EncodeWaveResult(const WaveResult& result);
    bool DecodeOpponentState(const std::vector<uint8_t>& payload, OpponentState& state);
    bool DecodeMatchResult(const std::vector<uint8_t>& payload, MatchResult& result);
    std::vector<uint8_t> EncodeMatchResume(const MatchResume& resume);
    bool DecodeMatchState(const std::vector<uint8_t>& payload, MatchState& state);
}
