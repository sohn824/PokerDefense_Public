#pragma once

#include <array>
#include <cstdint>
#include <string>
#include <vector>

namespace match
{
    /**
     * 대전 프로토콜 v1
     *
     * 프레임([길이 4바이트][본문])과 빅엔디언은 결과 제출 프로토콜(Protocol.h)과 같고, 버전은 따로 셈
     * 본문은 [버전][종류] 뒤에 아래 값을 순서대로 이어 붙임 (문자열은 [길이 1바이트][UTF-8])
     *   Login        클라 -> 서버: ruleset, 토큰 길이(0 또는 32), 토큰
     *   LoginResult  서버 -> 클라: status, name, rp, 토큰 길이(0 또는 32), 토큰
     *   MatchFound   서버 -> 클라: matchId, 상대 name, 상대 rp
     *   MatchEnded   서버 -> 클라: matchId
     *   나머지는 [버전][종류]뿐
     */

    // 프로토콜 형식이 바뀌면 이 값을 올림
    constexpr uint8_t ProtocolVersion = 1;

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
        MatchEnded = 8,
        Ping = 9,         // 로그인한 뒤 5초마다 보냄, 15초 동안 아무것도 안 오면 서버가 끊음
        Pong = 10,
    };

    // Ok가 아니면 서버가 LoginResult를 보낸 뒤 연결을 끊음
    enum class LoginStatus : uint8_t
    {
        Ok = 0,
        UnknownToken = 1,     // 서버에 없는 토큰
        ServerError = 2,      // 저장 실패, 잠시 뒤 다시 접속하면 됨
        LoggedInElsewhere = 3 // 같은 계정이 다른 연결로 로그인함 (이때는 로그인한 뒤에도 옴)
    };

    // 계정의 주인임을 증명하는 무작위 값, 서버가 만들어 기기에 한 번만 줌
    using Token = std::array<uint8_t, TokenSize>;

    struct Login
    {
        std::string ruleset;
        bool hasToken = false;
        Token token{};
    };

    struct LoginResult
    {
        LoginStatus status = LoginStatus::Ok;
        std::string name;
        uint32_t rp = 0;
        bool hasToken = false;  // 계정을 새로 만들었을 때만 true
        Token token{};
    };

    struct MatchFound
    {
        uint64_t matchId = 0;
        std::string opponentName;
        uint32_t opponentRp = 0;
    };

    // 종류를 읽음, 버전이 다르거나 너무 짧으면 false
    bool ReadType(const std::vector<uint8_t>& payload, MessageType& type);

    // [버전][종류]뿐인 메시지
    std::vector<uint8_t> Encode(MessageType type);

    // [서버가 쓰는 함수]
    bool DecodeLogin(const std::vector<uint8_t>& payload, Login& login);
    std::vector<uint8_t> EncodeLoginResult(const LoginResult& result);
    std::vector<uint8_t> EncodeMatchFound(const MatchFound& found);
    std::vector<uint8_t> EncodeMatchEnded(uint64_t matchId);

    // [테스트에서만 쓰는 함수] 서버 테스트가 클라이언트 역할을 할 때 사용
    std::vector<uint8_t> EncodeLogin(const Login& login);
    bool DecodeLoginResult(const std::vector<uint8_t>& payload, LoginResult& result);
    bool DecodeMatchFound(const std::vector<uint8_t>& payload, MatchFound& found);
    bool DecodeMatchEnded(const std::vector<uint8_t>& payload, uint64_t& matchId);
}
