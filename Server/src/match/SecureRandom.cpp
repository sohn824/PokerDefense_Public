#include "SecureRandom.h"

#include <windows.h>
#include <bcrypt.h>

namespace match
{
    bool FillRandom(void* data, size_t size)
    {
        return BCRYPT_SUCCESS(BCryptGenRandom(nullptr, static_cast<PUCHAR>(data), static_cast<ULONG>(size),
            BCRYPT_USE_SYSTEM_PREFERRED_RNG));
    }
}
