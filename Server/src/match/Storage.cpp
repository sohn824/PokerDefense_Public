#include "Storage.h"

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

    Storage::~Storage()
    {
        for (sqlite3_stmt* statement : {insertAccount, selectAccount, insertMatch, insertWave, insertAction})
        {
            sqlite3_finalize(statement);
        }

        sqlite3_close(database);
    }

    bool Storage::Open(const std::string& path)
    {
        // WAL - 바뀐 내용을 별도 파일에 먼저 덧붙이는 방식, 커밋마다 디스크 동기화가 한 번이면 됨
        // synchronous=FULL - 커밋이 끝나면 정전이 나도 남도록 매번 디스크까지 동기화함
        return sqlite3_open(path.c_str(), &database) == SQLITE_OK
            && Execute("PRAGMA journal_mode=WAL")
            && Execute("PRAGMA synchronous=FULL")
            && Execute("CREATE TABLE IF NOT EXISTS accounts ("
                       "id INTEGER PRIMARY KEY, token_hash BLOB NOT NULL UNIQUE, name TEXT NOT NULL,"
                       "rp INTEGER NOT NULL, games INTEGER NOT NULL DEFAULT 0)")
            // winner - 이긴 계정, 무승부와 무효면 NULL (둘은 reason으로 구별함)
            // deals - 웨이브마다 카드 10장씩 이어 붙인 것
            && Execute("CREATE TABLE IF NOT EXISTS matches ("
                       "id INTEGER PRIMARY KEY, ruleset TEXT NOT NULL, account0 INTEGER NOT NULL, account1 INTEGER NOT NULL,"
                       "winner INTEGER, reason INTEGER NOT NULL, ended_at INTEGER NOT NULL, deals BLOB NOT NULL)")
            && Execute("CREATE TABLE IF NOT EXISTS match_waves ("
                       "match_id INTEGER NOT NULL, account_id INTEGER NOT NULL, wave INTEGER NOT NULL,"
                       "hand INTEGER NOT NULL, exchanged BLOB, joker INTEGER, automatic INTEGER NOT NULL,"
                       "damage INTEGER NOT NULL, combat_ms INTEGER NOT NULL, life INTEGER NOT NULL,"
                       "PRIMARY KEY (match_id, account_id, wave)) WITHOUT ROWID")
            && Execute("CREATE TABLE IF NOT EXISTS match_actions ("
                       "match_id INTEGER NOT NULL, account_id INTEGER NOT NULL, sequence INTEGER NOT NULL,"
                       "wave INTEGER NOT NULL, tick INTEGER NOT NULL, type INTEGER NOT NULL,"
                       "from_slot INTEGER NOT NULL, to_slot INTEGER NOT NULL,"
                       "PRIMARY KEY (match_id, account_id, sequence)) WITHOUT ROWID")
            && Prepare("INSERT INTO accounts (token_hash, name, rp) VALUES (?, ?, ?)", insertAccount)
            && Prepare("SELECT id, name, rp FROM accounts WHERE token_hash = ?", selectAccount)
            && Prepare("INSERT INTO matches VALUES (?, ?, ?, ?, ?, ?, unixepoch(), ?)", insertMatch)
            && Prepare("INSERT INTO match_waves VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", insertWave)
            && Prepare("INSERT INTO match_actions VALUES (?, ?, ?, ?, ?, ?, ?, ?)", insertAction);
    }

    bool Storage::Begin() { return Execute("BEGIN"); }
    bool Storage::Commit() { return Execute("COMMIT"); }
    void Storage::Rollback() { Execute("ROLLBACK"); }

    bool Storage::Create(Account& account)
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

        ResetOnExit reset{insertAccount};
        sqlite3_bind_blob(insertAccount, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);
        sqlite3_bind_text(insertAccount, 2, account.name.c_str(), -1, SQLITE_STATIC);
        sqlite3_bind_int64(insertAccount, 3, account.rp);
        if (sqlite3_step(insertAccount) != SQLITE_DONE)
        {
            return false;
        }

        account.id = sqlite3_last_insert_rowid(database);
        account.created = true;
        return true;
    }

    bool Storage::Find(const Token& token, Account& account)
    {
        Hash hash;
        if (HashToken(token, hash) == false)
        {
            return false;
        }

        ResetOnExit reset{selectAccount};
        sqlite3_bind_blob(selectAccount, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);
        int result = sqlite3_step(selectAccount);
        if (result == SQLITE_ROW)
        {
            account.id = sqlite3_column_int64(selectAccount, 0);
            account.name = reinterpret_cast<const char*>(sqlite3_column_text(selectAccount, 1));
            account.rp = static_cast<uint32_t>(sqlite3_column_int64(selectAccount, 2));
        }

        return result == SQLITE_ROW || result == SQLITE_DONE;
    }

    bool Storage::SaveMatch(const MatchRecord& record)
    {
        const sqlite3_int64 matchId = static_cast<sqlite3_int64>(record.matchId);
        std::vector<uint8_t> deals;
        for (const Deal& deal : record.deals)
        {
            deals.insert(deals.end(), deal.begin(), deal.end());
        }

        {
            ResetOnExit reset{insertMatch};
            sqlite3_bind_int64(insertMatch, 1, matchId);
            sqlite3_bind_text(insertMatch, 2, SupportedRuleset, -1, SQLITE_STATIC);
            sqlite3_bind_int64(insertMatch, 3, record.sides[0].accountId);
            sqlite3_bind_int64(insertMatch, 4, record.sides[1].accountId);
            for (const MatchRecord::Side& side : record.sides)
            {
                if (side.outcome == Outcome::Win)
                {
                    sqlite3_bind_int64(insertMatch, 5, side.accountId);
                }
            }

            sqlite3_bind_int(insertMatch, 6, static_cast<int>(record.reason));
            sqlite3_bind_blob(insertMatch, 7, deals.empty() ? "" : reinterpret_cast<const char*>(deals.data()),
                static_cast<int>(deals.size()), SQLITE_STATIC);
            if (sqlite3_step(insertMatch) != SQLITE_DONE)
            {
                return false;
            }
        }

        for (const MatchRecord::Side& side : record.sides)
        {
            for (const MatchRecord::Wave& wave : side.waves)
            {
                const HandPlay& play = wave.hand.hand.play;
                ResetOnExit reset{insertWave};
                sqlite3_bind_int64(insertWave, 1, matchId);
                sqlite3_bind_int64(insertWave, 2, side.accountId);
                sqlite3_bind_int(insertWave, 3, wave.result.wave);
                sqlite3_bind_int(insertWave, 4, static_cast<int>(wave.hand.hand.category));
                sqlite3_bind_blob(insertWave, 5, play.exchanged.data(), static_cast<int>(play.exchanged.size()), SQLITE_STATIC);
                if (play.joker != NoSlot)
                {
                    sqlite3_bind_int(insertWave, 6, play.joker);
                }

                sqlite3_bind_int(insertWave, 7, wave.hand.automatic ? 1 : 0);
                sqlite3_bind_int(insertWave, 8, wave.result.damage);
                sqlite3_bind_int64(insertWave, 9, wave.result.combatMs);
                sqlite3_bind_int(insertWave, 10, wave.life);
                if (sqlite3_step(insertWave) != SQLITE_DONE)
                {
                    return false;
                }
            }

            for (const BoardAction& action : side.actions)
            {
                ResetOnExit reset{insertAction};
                sqlite3_bind_int64(insertAction, 1, matchId);
                sqlite3_bind_int64(insertAction, 2, side.accountId);
                sqlite3_bind_int(insertAction, 3, action.sequence);
                sqlite3_bind_int(insertAction, 4, action.wave);
                sqlite3_bind_int(insertAction, 5, action.tick);
                sqlite3_bind_int(insertAction, 6, static_cast<int>(action.type));
                sqlite3_bind_int(insertAction, 7, action.from);
                sqlite3_bind_int(insertAction, 8, action.to);
                if (sqlite3_step(insertAction) != SQLITE_DONE)
                {
                    return false;
                }
            }
        }

        return true;
    }

    bool Storage::Execute(const char* sql)
    {
        return sqlite3_exec(database, sql, nullptr, nullptr, nullptr) == SQLITE_OK;
    }

    bool Storage::Prepare(const char* sql, sqlite3_stmt*& statement)
    {
        return sqlite3_prepare_v2(database, sql, -1, &statement, nullptr) == SQLITE_OK;
    }
}
