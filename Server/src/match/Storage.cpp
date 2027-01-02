#include "Storage.h"

#include <cstdio>
#include <iterator>

#include <windows.h>
#include <bcrypt.h>

#include "ByteIO.h"
#include "SecureRandom.h"
#include "sqlite3.h"

namespace match
{
    namespace
    {
        using Hash = std::array<uint8_t, 32>;

        // 토큰의 SHA-256 해시를 계산함 (같은 토큰이면 항상 같은 값이라, 원본 없이도 계정을 찾을 수 있음)
        // BCryptHash - Windows가 제공하는 해시 계산 함수
        bool HashToken(const Token& token, Hash& hash)
        {
            return BCRYPT_SUCCESS(BCryptHash(BCRYPT_SHA256_ALG_HANDLE, nullptr, 0,
                const_cast<PUCHAR>(token.data()), static_cast<ULONG>(token.size()),
                hash.data(), static_cast<ULONG>(hash.size())));
        }

        // 포커 용어와 숫자 4자리를 조합해 무작위 이름을 만듦 (구별은 계정 번호로 하므로 겹쳐도 됨)
        std::string MakeName(uint32_t random)
        {
            static const char* const Words[] = {"Ace", "King", "Queen", "Jack", "Joker", "Dealer", "Flop", "Turn",
                "River", "Ante", "Blind", "Button", "Bluff", "Raise", "Check", "Pocket"};
            char name[16];
            std::snprintf(name, sizeof(name), "%s%04u", Words[random % std::size(Words)],
                random / static_cast<uint32_t>(std::size(Words)) % 10000);
            return name;
        }

        // ResetOnExit - 블록을 벗어날 때 소멸자가 SQL문을 다시 쓸 수 있는 상태로 되돌리는 객체 (std::lock_guard와 같은 RAII 방식)
        struct ResetOnExit
        {
            sqlite3_stmt* statement;
            ~ResetOnExit()
            {
                sqlite3_reset(statement);           // 실행 상태를 처음으로 돌림
                sqlite3_clear_bindings(statement);  // ? 자리의 값을 NULL로 비움 (지난번 값이 다음 저장에 섞이지 않도록)
            }
        };
    }

    // 미리 해석해 둔 SQL문을 모두 해제한 뒤 DB 파일을 닫음
    Storage::~Storage()
    {
        for (sqlite3_stmt* statement : {insertAccount, selectAccount, selectRating[0], selectRating[1],
            updateRating[0], updateRating[1], insertMatch, insertWave, insertAction})
        {
            sqlite3_finalize(statement);
        }

        sqlite3_close(database);
    }

    // Open - 파일 열기 -> 설정 -> 테이블 만들기 -> 예전 파일이면 열 더하기 -> SQL문 준비 (하나라도 실패하면 멈추고 false)
    bool Storage::Open(const std::string& path)
    {
        // journal_mode=WAL - 변경을 DB 파일에 바로 쓰지 않고 별도 파일에 먼저 덧붙임 (디스크에 쓰는 횟수가 줄어 커밋이 빠름)
        // synchronous=FULL - 디스크에 다 쓰인 뒤에야 커밋이 끝남 (커밋이 끝났으면 바로 정전이 발생해도 내용이 사라지지 않음)
        return sqlite3_open(path.c_str(), &database) == SQLITE_OK
            && Execute("PRAGMA journal_mode=WAL")
            && Execute("PRAGMA synchronous=FULL")
            // accounts 테이블 만들기 - 계정 정보 (한 줄이 한 사람)
            // id - 계정 번호 (INTEGER PRIMARY KEY라서 넣을 때 비워 두면 SQLite가 정해 줌)
            // token_hash - 토큰의 해시 (로그인할 때 이 값으로 계정을 찾음)
            // name - 상대에게 보이는 이름 (겹쳐도 됨)
            // rp, games - 클래식의 RP와 판 수 (하우스 룰의 house_rp, house_games는 나중에 추가되어 Upgrade에서 더함)
            && Execute("CREATE TABLE IF NOT EXISTS accounts ("
                       "id INTEGER PRIMARY KEY, token_hash BLOB NOT NULL UNIQUE, name TEXT NOT NULL,"
                       "rp INTEGER NOT NULL, games INTEGER NOT NULL DEFAULT 0)")
            // matches 테이블 만들기 - 대전 결과 정보 (한 줄이 한 판)
            // id - 대전 번호 (서버가 매긴 번호를 넣음, 같은 번호를 두 번 넣으면 실패함)
            // ruleset - 게임 규칙 버전 (예: hand-loop-v7)
            // account0, account1 - seat 0과 1의 계정 번호
            // winner - 이긴 계정 번호, 무승부와 무효면 NULL (reason이 CombatTime이면 무승부, 아니면 무효)
            // reason - 끝난 이유 (EndReason 값)
            // ended_at - 저장한 시각 (유닉스 시간, 초)
            // deals - account0이 받은 카드, 웨이브마다 10장씩 이어 붙인 것 (account1의 deals1은 나중에 추가되어 Upgrade에서 더함)
            && Execute("CREATE TABLE IF NOT EXISTS matches ("
                       "id INTEGER PRIMARY KEY, ruleset TEXT NOT NULL, account0 INTEGER NOT NULL, account1 INTEGER NOT NULL,"
                       "winner INTEGER, reason INTEGER NOT NULL, ended_at INTEGER NOT NULL, deals BLOB NOT NULL)")
            // match_waves 테이블 만들기 - 웨이브 기록 정보 (한 줄이 한 사람의 한 웨이브, 끝까지 치른 웨이브만)
            // match_id, account_id - 어느 대전의 누구 기록인지 (matches와 accounts의 id)
            // hand - 확정한 족보 (HandCategory 값)
            // exchanged - 교체한 자리들, 바꾼 순서대로
            // joker - 조커를 넣은 자리, 없으면 NULL
            // automatic - 시간이 지나 서버가 대신 확정했으면 1
            // damage - 이 웨이브에서 입은 라이프 피해, 막아 냈으면 0
            // combat_ms - 전투에 걸린 시간 (게임 시간, 밀리초)
            // life - 웨이브가 끝난 뒤 라이프
            // (고른 하우스 룰 카드인 card는 나중에 추가되어 Upgrade에서 더함)
            // PRIMARY KEY - 대전, 계정, 웨이브를 합쳐 한 줄을 구별함
            && Execute("CREATE TABLE IF NOT EXISTS match_waves ("
                       "match_id INTEGER NOT NULL, account_id INTEGER NOT NULL, wave INTEGER NOT NULL,"
                       "hand INTEGER NOT NULL, exchanged BLOB, joker INTEGER, automatic INTEGER NOT NULL,"
                       "damage INTEGER NOT NULL, combat_ms INTEGER NOT NULL, life INTEGER NOT NULL,"
                       "PRIMARY KEY (match_id, account_id, wave)) WITHOUT ROWID")
            // match_actions 테이블 만들기 - 보드 조작 기록 정보 (한 줄이 조작 하나)
            // match_id, account_id - 어느 대전의 누구 기록인지 (matches와 accounts의 id)
            // sequence - 이 사람이 한 조작의 순서, 0부터 1씩 늘어남 (웨이브가 바뀌어도 이어짐)
            // tick - 전투 시작 뒤 몇 번째 계산 단계에서 했는지 (1초에 60번, 전투 전이면 0)
            // type - 조작의 종류 (ActionType 값)
            // from_slot, to_slot - 조작한 보드 칸, 칸을 하나만 쓰는 조작이면 to_slot은 0
            // PRIMARY KEY - 대전, 계정, 조작 순서를 합쳐 한 줄을 구별함
            && Execute("CREATE TABLE IF NOT EXISTS match_actions ("
                       "match_id INTEGER NOT NULL, account_id INTEGER NOT NULL, sequence INTEGER NOT NULL,"
                       "wave INTEGER NOT NULL, tick INTEGER NOT NULL, type INTEGER NOT NULL,"
                       "from_slot INTEGER NOT NULL, to_slot INTEGER NOT NULL,"
                       "PRIMARY KEY (match_id, account_id, sequence)) WITHOUT ROWID")
            // 위 테이블들에 나중에 추가된 열을 더함 (아래 SQL문이 그 열들을 쓰므로 먼저 부름)
            && Upgrade()
            // 자주 쓰는 SQL문을 미리 해석해 둠 (실행은 하지 않음), 쓸 때는 ? 자리에 값만 넣어 실행함
            // selectRating, updateRating - 모드마다 RP를 저장하는 열이 달라 SQL문도 하나씩 둠 ([0] 클래식, [1] 하우스 룰)
            && Prepare("INSERT INTO accounts (token_hash, name, rp) VALUES (?, ?, ?)", insertAccount)
            && Prepare("SELECT id, name, rp, house_rp FROM accounts WHERE token_hash = ?", selectAccount)
            && Prepare("SELECT rp, games FROM accounts WHERE id = ?", selectRating[0])
            && Prepare("SELECT house_rp, house_games FROM accounts WHERE id = ?", selectRating[1])
            && Prepare("UPDATE accounts SET rp = ?, games = games + 1 WHERE id = ?", updateRating[0])
            && Prepare("UPDATE accounts SET house_rp = ?, house_games = house_games + 1 WHERE id = ?", updateRating[1])
            && Prepare("INSERT INTO matches VALUES (?, ?, ?, ?, ?, ?, unixepoch(), ?, ?, ?, ?, ?, ?, ?, ?)", insertMatch)
            && Prepare("INSERT INTO match_waves VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", insertWave)
            && Prepare("INSERT INTO match_actions VALUES (?, ?, ?, ?, ?, ?, ?, ?)", insertAction);
    }

    // Upgrade - 테이블을 만든 뒤에 추가된 열을 더함 (새로 만든 파일도 똑같이 거침)
    // user_version - DB 파일에 적어 두는 버전 번호, 새 파일은 0 -> 이 번호보다 뒤의 버전만 차례로 적용함
    bool Storage::Upgrade()
    {
        sqlite3_stmt* statement = nullptr;
        bool read = Prepare("PRAGMA user_version", statement) && sqlite3_step(statement) == SQLITE_ROW;
        int version = read ? sqlite3_column_int(statement, 0) : 0;
        sqlite3_finalize(statement);

        // 버전마다 BEGIN과 COMMIT 사이에 열 추가와 버전 번호 변경을 함께 묶음 (트랜잭션)
        // -> 도중에 서버가 꺼지면 모두 취소되고, 다음에 켤 때 그 버전부터 다시 함
        //
        // 버전 1 - 대전 전후의 RP (rp0_before ~ rp1_after), 그 전의 대전은 NULL
        // 버전 2 - account1이 받은 카드 (deals1), 두 사람이 같은 카드를 받던 때의 대전은 NULL
        // 버전 3 - 하우스 룰
        //   house_rp, house_games - 하우스 룰의 RP와 판 수, RP는 1000(StartRp)에서 시작함
        //   mode - MatchMode 값, 그 전의 대전은 모두 클래식
        //   offers - 2웨이브부터 웨이브마다 후보의 카드 번호 3바이트와 무작위 값 4바이트(빅엔디언), 클래식은 NULL
        //   card - 그 웨이브 앞에 고른 카드 번호, 고르지 않았으면 NULL
        return read && (version >= 1 || Execute("BEGIN;"
            "ALTER TABLE matches ADD COLUMN rp0_before INTEGER; ALTER TABLE matches ADD COLUMN rp0_after INTEGER;"
            "ALTER TABLE matches ADD COLUMN rp1_before INTEGER; ALTER TABLE matches ADD COLUMN rp1_after INTEGER;"
            "PRAGMA user_version=1;"
            "COMMIT"))
            && (version >= 2 || Execute("BEGIN;"
            "ALTER TABLE matches ADD COLUMN deals1 BLOB;"
            "PRAGMA user_version=2;"
            "COMMIT"))
            && (version >= 3 || Execute("BEGIN;"
            "ALTER TABLE accounts ADD COLUMN house_rp INTEGER NOT NULL DEFAULT 1000;"
            "ALTER TABLE accounts ADD COLUMN house_games INTEGER NOT NULL DEFAULT 0;"
            "ALTER TABLE matches ADD COLUMN mode INTEGER NOT NULL DEFAULT 0; ALTER TABLE matches ADD COLUMN offers BLOB;"
            "ALTER TABLE match_waves ADD COLUMN card INTEGER;"
            "PRAGMA user_version=3;"
            "COMMIT"));
    }

    bool Storage::Begin() { return Execute("BEGIN"); }
    bool Storage::Commit() { return Execute("COMMIT"); }
    void Storage::Rollback() { Execute("ROLLBACK"); }

    // Create - 토큰 원본은 account에 담아 클라이언트에게 보내고, DB에는 해시만 저장함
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
        account.rp.fill(StartRp);

        // 클래식의 RP만 넣음 (하우스 룰의 house_rp는 열의 기본값 1000이 들어감, StartRp와 같아야 함)
        ResetOnExit reset{insertAccount};
        sqlite3_bind_blob(insertAccount, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);
        sqlite3_bind_text(insertAccount, 2, account.name.c_str(), -1, SQLITE_STATIC);
        sqlite3_bind_int64(insertAccount, 3, StartRp);
        if (sqlite3_step(insertAccount) != SQLITE_DONE)
        {
            return false;
        }

        // 방금 넣은 줄에 SQLite가 정해 준 계정 번호
        account.id = sqlite3_last_insert_rowid(database);
        account.created = true;
        return true;
    }

    // Find - 토큰을 해시로 바꾼 뒤, DB에서 같은 해시를 가진 계정을 찾아 account에 채움
    bool Storage::Find(const Token& token, Account& account)
    {
        Hash hash;
        if (HashToken(token, hash) == false)
        {
            return false;
        }

        ResetOnExit reset{selectAccount};
        sqlite3_bind_blob(selectAccount, 1, hash.data(), static_cast<int>(hash.size()), SQLITE_STATIC);

        // SQLITE_ROW - 계정을 찾음, SQLITE_DONE - 그런 계정이 없음, 그 밖은 DB 오류
        int result = sqlite3_step(selectAccount);
        if (result == SQLITE_ROW)
        {
            // 열 번호는 SELECT에 적은 순서 (0 id, 1 name, 2 rp, 3 house_rp)
            account.id = sqlite3_column_int64(selectAccount, 0);
            account.name = reinterpret_cast<const char*>(sqlite3_column_text(selectAccount, 1));
            for (int mode = 0; mode < static_cast<int>(ModeCount); mode++)
            {
                account.rp[mode] = static_cast<uint32_t>(sqlite3_column_int64(selectAccount, 2 + mode));
            }
        }

        return result == SQLITE_ROW || result == SQLITE_DONE;
    }

    // UpdateRatings - 대전 결과로 두 사람의 RP를 새로 계산해 DB에 씀, 판 수도 1 늘림
    // (무효이거나 RP를 걸지 않은 대전은 RP와 판 수 모두 그대로)
    bool Storage::UpdateRatings(const MatchRecord& record, std::array<RpChange, 2>& changes)
    {
        std::array<int64_t, 2> games{};
        sqlite3_stmt* select = selectRating[static_cast<size_t>(record.mode)];
        sqlite3_stmt* update = updateRating[static_cast<size_t>(record.mode)];

        // 두 사람의 지금 RP와 판 수를 먼저 모두 읽음 (RP를 계산할 때 상대의 RP도 필요함)
        for (int seat = 0; seat < 2; seat++)
        {
            ResetOnExit reset{select};
            sqlite3_bind_int64(select, 1, record.sides[seat].accountId);
            if (sqlite3_step(select) != SQLITE_ROW)
            {
                return false;
            }

            changes[seat].before = static_cast<uint32_t>(sqlite3_column_int64(select, 0));
            games[seat] = sqlite3_column_int64(select, 1);
        }

        // 둘 다 바뀌기 전의 RP로 계산해서 씀
        for (int seat = 0; seat < 2; seat++)
        {
            const MatchRecord::Side& side = record.sides[seat];
            // RP를 걸지 않은 대전은 무효와 똑같이 처리함
            Outcome outcome = record.ranked ? side.outcome : Outcome::Void;
            changes[seat].after = UpdateRp(changes[seat].before, games[seat], changes[1 - seat].before, outcome);
            if (outcome == Outcome::Void)
            {
                continue;
            }

            ResetOnExit reset{update};
            sqlite3_bind_int64(update, 1, changes[seat].after);
            sqlite3_bind_int64(update, 2, side.accountId);
            if (sqlite3_step(update) != SQLITE_DONE)
            {
                return false;
            }
        }

        return true;
    }

    // SaveMatch - RP 변경 -> 대전 결과(matches) -> 웨이브와 보드 조작 기록(match_waves, match_actions) 순으로 DB에 씀
    // 이 과정은 모두 한 트랜잭션으로 묶임 (StorageWorker가 시작하고 끝냄) -> 도중에 실패하거나 서버가 꺼지면 전부 취소됨
    bool Storage::SaveMatch(const MatchRecord& record, std::array<RpChange, 2>& changes)
    {
        if (UpdateRatings(record, changes) == false)
        {
            return false;
        }

        const sqlite3_int64 matchId = static_cast<sqlite3_int64>(record.matchId);

        // 받은 카드와 하우스 룰 후보를 BLOB 하나에 넣을 수 있게 바이트로 이어 붙임
        std::array<std::vector<uint8_t>, 2> deals;
        for (int seat = 0; seat < 2; seat++)
        {
            for (const Deal& deal : record.sides[seat].deals)
            {
                deals[seat].insert(deals[seat].end(), deal.begin(), deal.end());
            }
        }

        std::vector<uint8_t> offers;
        for (const HouseOffer& offer : record.offers)
        {
            offers.insert(offers.end(), offer.cards.begin(), offer.cards.end());
            rank::WriteUInt32(offers, offer.random);
        }

        // 대전 결과를 저장함
        // bind 함수의 두 번째 인자 - SQL문의 몇 번째 ?에 넣을지 (1부터 셈, 테이블의 열 순서와 같음)
        //   ended_at은 ? 대신 unixepoch()로 넣으므로 세지 않음
        //   나중에 추가된 열은 맨 뒤에 있음 -> 8~11 대전 전후의 RP, 12 deals1, 13 mode, 14 offers
        // 값을 넣지 않은 ?는 NULL이 됨 (무승부와 무효의 winner, 클래식의 offers)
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
            for (int seat = 0; seat < 2; seat++)
            {
                // 카드를 나눠 주기 전에 끝난 대전은 빈 값을 넣음 (nullptr을 넣으면 NULL이 되어 NOT NULL인 deals에 저장할 수 없음)
                sqlite3_bind_blob(insertMatch, seat == 0 ? 7 : 12, deals[seat].empty() ? "" : reinterpret_cast<const char*>(deals[seat].data()),
                    static_cast<int>(deals[seat].size()), SQLITE_STATIC);
                sqlite3_bind_int64(insertMatch, 8 + seat * 2, changes[seat].before);
                sqlite3_bind_int64(insertMatch, 9 + seat * 2, changes[seat].after);
            }

            sqlite3_bind_int(insertMatch, 13, static_cast<int>(record.mode));
            if (offers.empty() == false)
            {
                sqlite3_bind_blob(insertMatch, 14, offers.data(), static_cast<int>(offers.size()), SQLITE_STATIC);
            }

            if (sqlite3_step(insertMatch) != SQLITE_DONE)
            {
                return false;
            }
        }

        // 두 사람의 웨이브 기록과 보드 조작 기록을 저장함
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
                if (wave.card != NoCard)
                {
                    sqlite3_bind_int(insertWave, 11, wave.card);
                }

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

    // Execute - SQL문을 바로 실행함, 값을 넣거나 결과를 읽을 필요가 없을 때 씀 (;으로 나눈 여러 개도 됨)
    bool Storage::Execute(const char* sql)
    {
        return sqlite3_exec(database, sql, nullptr, nullptr, nullptr) == SQLITE_OK;
    }

    // Prepare - SQL문을 해석만 해서 statement에 담아 둠 (실행은 나중에 ?에 값을 넣고 sqlite3_step으로 함)
    bool Storage::Prepare(const char* sql, sqlite3_stmt*& statement)
    {
        return sqlite3_prepare_v2(database, sql, -1, &statement, nullptr) == SQLITE_OK;
    }
}
