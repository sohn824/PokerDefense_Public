#pragma once

#include <cstdint>
#include <string>

#include "Match.h"
#include "MatchProtocol.h"
#include "Rating.h"

struct sqlite3;
struct sqlite3_stmt;

namespace match
{
    struct Account
    {
        int64_t id = 0;
        std::string name;
        std::array<uint32_t, ModeCount> rp{};  // MatchMode 순서
        bool created = false;  // 이번에 새로 만들었으면 true
        Token token{};         // 새로 만들었을 때만 채움 (서버는 해시만 저장하므로 다시 알려 줄 수 없음)
    };

    /**
     * Storage - 게스트 계정과 대전 기록을 SQLite 파일에 저장함
     *
     * 토큰은 SHA-256 해시만 저장함 -> DB 파일이 새어 나가도 그 값으로는 로그인할 수 없음
     *   비밀번호와 달리 32바이트 무작위 값이라 대입해서 맞힐 수 없으므로, 솔트나 느린 해시는 필요 없음
     * 디스크를 기다리므로 로직 스레드에서 부르지 않음 (StorageWorker가 자기 스레드에서 부름)
     */
    class Storage
    {
    public:
        Storage() = default;
        ~Storage();

        Storage(const Storage&) = delete;
        Storage& operator=(const Storage&) = delete;

        // 파일을 열고 표가 없으면 만듦
        bool Open(const std::string& path);

        // Begin과 Commit 사이의 변경은 함께 저장되거나 함께 취소됨, Commit이 true면 디스크까지 저장된 것
        bool Begin();
        bool Commit();
        void Rollback();

        // 이름과 토큰을 무작위로 지어 새 계정을 만듦
        bool Create(Account& account);

        // 저장소 오류면 false, 없는 토큰이면 true이고 account.id가 0
        bool Find(const Token& token, Account& account);

        // 대전 기록을 저장하고 두 사람의 그 규칙 RP를 바꿈 (record.ranked가 false면 그대로), 바뀐 RP를 seat 순서로 changes에 담음
        // 같은 대전 번호가 이미 있으면 false -> 같은 결과가 두 번 와도 RP는 한 번만 바뀜
        bool SaveMatch(const MatchRecord& record, std::array<RpChange, 2>& changes);

    private:
        bool Upgrade();
        bool UpdateRatings(const MatchRecord& record, std::array<RpChange, 2>& changes);
        bool Execute(const char* sql);
        bool Prepare(const char* sql, sqlite3_stmt*& statement);

        sqlite3* database = nullptr;
        sqlite3_stmt* insertAccount = nullptr;
        sqlite3_stmt* selectAccount = nullptr;
        std::array<sqlite3_stmt*, ModeCount> selectRating{};  // MatchMode 순서
        std::array<sqlite3_stmt*, ModeCount> updateRating{};
        sqlite3_stmt* insertMatch = nullptr;
        sqlite3_stmt* insertWave = nullptr;
        sqlite3_stmt* insertAction = nullptr;
    };
}
