#pragma once

#include <cstdint>
#include <functional>
#include <string>
#include <vector>

#include "RankingStore.h"

namespace rank
{
    // HandleSubmit - 다 모인 메시지(제출) 하나를 처리 (메시지 해석 -> 값 검사 -> 저장 -> 보낼 ACK 만들기)
    // 소켓을 모르므로 어떤 방식의 서버에서도 같은 처리를 씀
    // 돌려주는 값 - reply에 담긴 ACK(길이 4바이트 포함)를 보내면 true, ACK 없이 연결을 끊어야 하면 false
    // ACK는 반드시 저장이 끝난 뒤에 만듦
    // (ACK를 먼저 보내면 클라이언트는 결과 파일을 지웠는데 서버는 저장 전에 꺼져, 기록이 양쪽 모두에서 사라질 수 있음)
    bool HandleSubmit(RankingStore& store, const std::vector<uint8_t>& payload,
        const std::function<void(const std::string&)>& logger, std::vector<uint8_t>& reply);
}
