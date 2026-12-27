#pragma once

#include <chrono>
#include <cstdint>

#include "Hand.h"

namespace match
{
    using Milliseconds = std::chrono::milliseconds;

    // 이 서버가 아는 규칙 버전, 다른 버전은 로그인할 수 없음
    constexpr const char* SupportedRuleset = "hand-loop-v7";

    constexpr int WaveCount = 15;
    constexpr int StartingLife = 20;
    constexpr int BoardSlots = 15;

    // 웨이브마다 제한 시간(초)과 막아 냈을 때 받는 조커 수
    // 게임의 웨이브 에셋(Data/Waves)과 같은 값이어야 함
    constexpr int WaveSeconds[WaveCount] = {25, 28, 30, 32, 45, 35, 35, 38, 40, 50, 25, 23, 26, 27, 55};
    constexpr int WaveJokers[WaveCount] = {0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};

    // 퇴장 점수 8점마다 조커 1장
    constexpr int RetirePointsPerJoker = 8;

    // 족보로 소환한 유닛의 퇴장 점수 (랭크가 있는 유닛은 1점, 풀 하우스부터 나오는 랭크 없는 유닛은 4점)
    // 유닛을 합치거나 조합해도 점수 합계는 늘지 않으므로, 지금까지 소환한 유닛의 합이 얻을 수 있는 최대 점수
    constexpr int RetirePointsOf(HandCategory category)
    {
        return category >= HandCategory::FullHouse ? 4 : 1;
    }

    // 하우스 룰 대전의 RP를 바꿀지 (적 체력 배율을 하우스 룰에 맞추기 전까지는 연습 대전)
    constexpr bool HouseRulesRanked = false;

    // 대전에서 쓰는 시간, 테스트가 짧게 바꿀 수 있게 구조체로 둠
    struct MatchTimes
    {
        Milliseconds prepare{30000};       // 웨이브마다 주는 준비 시간
        Milliseconds firstWave{5000};      // 첫 웨이브에 더 주는 준비 시간 (매칭되자마자 시작되므로, 게임 화면을 여는 동안 깎이지 않게 함)
        Milliseconds pick{10000};          // 하우스 룰 카드를 고르는 시간 (추가 시간은 쓰지 않음)
        Milliseconds bank{60000};          // 준비 시간을 넘기면 깎는 추가 시간 (판 전체)
        Milliseconds prepareSlack{2000};   // 클라이언트가 마감에 맞춰 보낸 카드나 확정이 도착하기를 기다리는 여유
        Milliseconds combatSlack{5000};    // 전투 제한 시간 뒤 결과를 기다리는 여유
        Milliseconds settle{3000};         // 웨이브 결과를 보여 주는 시간
        Milliseconds reconnect{30000};     // 끊긴 사람을 기다리는 시간
    };
}
