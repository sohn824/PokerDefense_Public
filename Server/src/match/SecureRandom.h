#pragma once

#include <cstddef>

namespace match
{
    // 추측할 수 없는 무작위 값으로 채움 (OS의 암호용 난수), 얻지 못하면 false
    bool FillRandom(void* data, size_t size);
}
