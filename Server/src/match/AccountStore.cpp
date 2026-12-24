#include "AccountStore.h"

#include <cstdio>
#include <iterator>

#include <windows.h>
#include <bcrypt.h>

#include "sqlite3.h"

namespace match
{
    namespace
    {
        constexpr uint32_t StartRp = 1000;

        using Hash = std::array<uint8_t, 32>;

        // 추측할 수 없는 무작위 값 (OS의 암호용 난수)
        bool FillRandom(void* data, size_t size)
        {
            return BCRYPT_SUCCESS(BCryptGenRandom(nullptr, static_cast<PUCHAR>(data), static_cast<ULONG>(size),
                BCRYPT_USE_SYSTEM_PREFERRED_RNG));
        }

        bool HashToken(const Token& token, Hash& hash)
        {
            return BCRYPT_SUCCESS(BCryptHash(BCRYPT_SHA256_ALG_HANDLE, nullptr, 0,
                const_cast<PUCHAR>(token.data()), static_cast<ULONG>(token.size()),
                hash.data(), static_cast<ULONG>(hash.size())));
        }

        // 포커 용어와 숫자 4자리, 예: River0427 (구별은 계정 번호로 하므로 겹쳐도 됨)
        // 다른 언어를 쓰는 상대에게도 보이므로 영어로 지음
        std::string MakeName(uint32_t random)
        {
            static const char* const Words[] = {"Ace", "King", "Queen", "Jack", "Joker", "Dealer", "Flop", "Turn",
                "River", "Ante", "Blind", "Button", "Bluff", "Raise", "Check", "Pocket"};
            char name[16];
            std::snprintf(name, sizeof(name), "%s%04u", Words[random % std::size(Words)],
                random / static_cast<uint32_t>(std::size(Words)) % 10000);
            return name;
        }

        // 한 번 쓴 SQL문을 다음에 다시 쓸 수 있게 되돌림
        struct ResetOnExit
        {
            sqlite3_stmt* statement;
            ~ResetOnExit()
            {
                sqlite3_reset(statement);
                sqlite3_clear_bindings(statement);
            }
        };
    }

    AccountStore::~AccountStore()
    {
        sqlite3_finalize(insert);
        sqlite3_finalize(select);
        sqlite3_close(database);
    }

    bool AccountStore::Open(const std::string& path)
    {
        // WAL - 바뀐 내용을 별도 파일에 먼저 덧붙이는 방식, 커밋마다 디스크 동기화가 한 번이면 됨
        // synchronous=FULL - 커밋이 끝나면 정전이 나도 남도록 매번 디스크까지 동기화함
        return sqlite3_open(path.c_str(), &database) == SQLITE_OK
            && Execute("PRAGMA journal_mode=WAL")
            && Execute("PRAGMA synchronous=FULL")
            && Execute("CREATE TABLE IF NOT EXISTS accounts ("
                       "id INTEGER PRIMARY KEY, token_hash BLOB NOT NULL UNIQUE, name TEXT NOT NULL,"
                       "rp INTEGER NOT NULL, games INTEGER NOT NULL DEFAULT 0)")
            && sqlite3_prepare_v2(database, "INSERT INTO accounts (token_hash, name, rp) VALUES (?, ?, ?)",
                -1, &insert, nullptr) == SQLITE_OK
            && sqlite3_prepare_v2(database, "SELECT id, name, rp FROM accounts WHERE token_hash = ?",
                -1, &select, nullptr) == SQLITE_OK;
    }

    bool AccountStore::Begin() { return Execute("BEGIN"); }
    bool AccountStore::Commit() { return Execute("COMMIT"); }
    void AccountStore::Rollback() { Execute("ROLLBACK"); }

    bool AccountStore::Create(Account& account)
    {
        uint32_t random = 0;
        Hash hash;
        if (FillRandom(account.token.data(), account.token.size()) == false
            || FillRandom(&random, sizeof(random)) == false
            || HashToken(account.token, hash) == false)
        {
            return false;
        }

        account.name = MakeName(random);
        account.rp = StartRp;

        ResetOnExit reset{insert};
        sqlite3_bind_blob(insert, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);
        sqlite3_bind_text(insert, 2, account.name.c_str(), -1, SQLITE_STATIC);
        sqlite3_bind_int64(insert, 3, account.rp);
        if (sqlite3_step(insert) != SQLITE_DONE)
        {
            return false;
        }

        account.id = sqlite3_last_insert_rowid(database);
        account.created = true;
        return true;
    }

    bool AccountStore::Find(const Token& token, Account& account)
    {
        Hash hash;
        if (HashToken(token, hash) == false)
        {
            return false;
        }

        ResetOnExit reset{select};
        sqlite3_bind_blob(select, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);
        int result = sqlite3_step(select);
        if (result == SQLITE_ROW)
        {
            account.id = sqlite3_column_int64(select, 0);
            account.name = reinterpret_cast<const char*>(sqlite3_column_text(select, 1));
            account.rp = static_cast<uint32_t>(sqlite3_column_int64(select, 2));
        }

        return result == SQLITE_ROW || result == SQLITE_DONE;
    }

    bool AccountStore::Execute(const char* sql)
    {
        return sqlite3_exec(database, sql, nullptr, nullptr, nullptr) == SQLITE_OK;
    }
}
