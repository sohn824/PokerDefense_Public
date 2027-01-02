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
    // 계정 하나의 정보 (Create, Find가 채워 줌)
    struct Account
    {
        int64_t id = 0;
        std::string name;
        std::array<uint32_t, ModeCount> rp{};   // 모드별 RP (MatchMode 값이 배열 번호)
        bool created = false;  // 이번에 새로 만들었으면 true

        // token - 로그인할 때 계정을 알아보는 값, 새로 만들었을 때만 채움
        // (DB에는 토큰 원본 대신 해시(원본으로 되돌릴 수 없게 계산한 값)만 저장하므로, 나중에는 원본을 알려 줄 수 없음)
        Token token{};
    };

    /**
     * Storage - 게스트 계정과 대전 기록을 SQLite 파일에 저장함
     *
     * 토큰은 SHA-256 해시만 저장함 -> DB 파일이 새어 나가도 그 값으로는 로그인할 수 없도록 하기 위한 조치
     * 비밀번호와 달리 32바이트 무작위 값이라 대입해서 맞힐 수 없으므로, 솔트나 느린 해시는 필요 없음
     * 멤버 함수는 디스크를 기다리므로 로직 스레드(= 메인 스레드)에서 직접 부르지 않고, StorageWorker가 저장 스레드에서 부름
     * (Open만 예외 - 서버를 켤 때 저장 스레드를 시작하기 전에 메인 스레드에서 한 번 부름)
     */
    class Storage
    {
    public:
        Storage() = default;
        ~Storage();

        Storage(const Storage&) = delete;
        Storage& operator=(const Storage&) = delete;

        // 파일을 열고 테이블이 없으면 만듦
        bool Open(const std::string& path);

        // 트랜잭션 - 반드시 함께 처리되어야 하는 쿼리들을 묶은 것 (하나라도 실패하면 전부 취소함)
        bool Begin();       // 트랜잭션을 시작함
        bool Commit();      // 변경을 확정함, true면 디스크까지 저장된 것
        void Rollback();    // Begin 뒤의 변경을 모두 취소함

        // 새 게스트 계정을 만듦 (이메일이나 비밀번호 없이, 이름과 토큰을 무작위로 지음)
        bool Create(Account& account);

        // 토큰으로 계정을 찾아 account에 채움, 그런 계정이 없으면 account.id가 0
        // 반환값은 찾았는지가 아니라 DB 조회에 성공했는지를 표현함 (계정이 없어도 true, DB 오류일 때만 false)
        bool Find(const Token& token, Account& account);

        // 대전 기록을 저장하고 두 사람의 RP를 바꿈 (무효이거나 RP를 걸지 않은 대전이면 기록만 저장)
        // changes - 바뀌기 전과 후의 RP, seat 순서
        // 실패하면 false, 부른 쪽이 Rollback해야 함
        bool SaveMatch(const MatchRecord& record, std::array<RpChange, 2>& changes);

    private:
        bool Upgrade();
        bool UpdateRatings(const MatchRecord& record, std::array<RpChange, 2>& changes);
        bool Execute(const char* sql);
        bool Prepare(const char* sql, sqlite3_stmt*& statement);

        sqlite3* database = nullptr;
        sqlite3_stmt* insertAccount = nullptr;
        sqlite3_stmt* selectAccount = nullptr;
        std::array<sqlite3_stmt*, ModeCount> selectRating{};  // MatchMode 값이 배열 번호
        std::array<sqlite3_stmt*, ModeCount> updateRating{};
        sqlite3_stmt* insertMatch = nullptr;
        sqlite3_stmt* insertWave = nullptr;
        sqlite3_stmt* insertAction = nullptr;
    };
}
