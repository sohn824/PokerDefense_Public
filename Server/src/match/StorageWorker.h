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
     * StorageWorker - 저장 스레드를 하나 가지고, DB 작업(로그인, 대전 저장)을 그 스레드에서 처리하는 객체
     *
     * 로직 스레드가 할 일을 맡김 -> 저장 스레드가 DB에서 처리함 -> 로직 스레드가 결과를 가져감
     *   디스크를 기다리는 동안에도 다른 사람의 매칭과 대전이 멈추지 않음
     * 처리하는 동안 쌓인 요청은 다음 차례에 한 트랜잭션으로 묶음 (디스크를 묶음마다 한 번만 기다리므로, 한꺼번에 몰려도 밀리지 않음)
     * 결과는 커밋이 끝난 뒤에 돌려줌 (토큰이나 승패를 받았는데 저장되지 않은 일이 없음)
     */
    class StorageWorker
    {
    public:
        // 로그인 결과 (Lobby::OnLoginResult로 넘어감)
        struct LoginDone
        {
            SessionId session = 0;
            LoginStatus status = LoginStatus::ServerError;
            Account account;
        };

        // 대전 저장 결과 (Lobby::OnMatchSaved로 넘어감)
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

        // 로직 스레드가 부름 - 할 일을 넣고 바로 돌아옴, 끝난 결과는 TakeResults로 가져감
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

        // 저장 스레드에서 실행됨
        void Work();
        std::vector<Result> Process(const std::vector<Job>& batch);
        bool Run(const LoginJob& job, std::vector<Result>& finished);
        bool Run(const MatchRecord& record, std::vector<Result>& finished);

        Storage& storage;
        std::function<void()> onResults;
        std::thread thread;             // 저장 스레드 (Start에서 시작해 Work를 실행함)

        std::mutex mutex;               // 두 스레드가 함께 쓰는 jobs, results, stopping을 한 번에 한 스레드만 쓰게 하기 위한 뮤텍스
        std::condition_variable ready;  // 저장 스레드를 재우고 깨우기 위한 조건 변수 (할 일이 생겼거나 끝낼 때 깨움)
        std::vector<Job> jobs;          // 할 일 (로직 스레드가 넣고 저장 스레드가 꺼냄)
        std::vector<Result> results;    // 처리한 결과 (저장 스레드가 넣고 로직 스레드가 꺼냄)
        bool stopping = false;
    };
}
