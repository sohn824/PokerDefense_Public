#pragma once

#include <condition_variable>
#include <functional>
#include <mutex>
#include <thread>
#include <variant>
#include <vector>

#include "Storage.h"

namespace match
{
    /**
     * StorageWorker - 로그인, 대전 기록과 RP 저장을 저장 스레드에서 처리함
     *
     * 디스크를 기다리는 동안 다른 사람의 매칭과 대전이 멈추지 않게, 로직 스레드와 나눔
     * 처리하는 동안 쌓인 요청은 다음 차례에 한 트랜잭션으로 묶어 저장함
     *   디스크 동기화가 요청마다가 아니라 묶음마다 한 번이라, 한꺼번에 몰려도 밀리지 않음
     *   결과는 저장이 끝난 뒤에 돌려줌 (토큰이나 승패를 받았는데 저장되지 않은 일이 없음)
     */
    class StorageWorker
    {
    public:
        struct LoginDone
        {
            SessionId session = 0;
            LoginStatus status = LoginStatus::ServerError;
            Account account;
        };

        struct MatchDone
        {
            uint64_t matchId = 0;
            bool saved = false;
            std::array<RpChange, 2> changes{};
        };

        using Result = std::variant<LoginDone, MatchDone>;

        // onResults - 결과가 생기면 저장 스레드에서 부름 (로직 스레드를 깨우는 용도)
        StorageWorker(Storage& storage, std::function<void()> onResults);
        ~StorageWorker();

        void Start();

        // 받아 둔 요청까지 저장하고 스레드를 끝냄
        void Stop();

        void RequestLogin(SessionId session, const Login& login);
        void SaveMatch(const MatchRecord& record);
        std::vector<Result> TakeResults();

    private:
        struct LoginJob
        {
            SessionId session;
            Login login;
        };

        using Job = std::variant<LoginJob, MatchRecord>;

        void Add(Job job);
        void Work();
        std::vector<Result> Process(const std::vector<Job>& batch);
        bool Run(const LoginJob& job, std::vector<Result>& finished);
        bool Run(const MatchRecord& record, std::vector<Result>& finished);

        Storage& storage;
        std::function<void()> onResults;
        std::thread thread;

        std::mutex mutex;  // jobs, results, stopping을 지킴
        std::condition_variable ready;
        std::vector<Job> jobs;
        std::vector<Result> results;
        bool stopping = false;
    };
}
