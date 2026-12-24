#pragma once

#include <condition_variable>
#include <functional>
#include <mutex>
#include <thread>
#include <vector>

#include "AccountStore.h"
#include "Matchmaker.h"

namespace match
{
    /**
     * AccountWorker - 로그인 요청을 저장 스레드에서 처리함
     *
     * 디스크를 기다리는 동안 다른 사람의 매칭과 대전이 멈추지 않게, 로직 스레드와 나눔
     * 처리하는 동안 쌓인 요청은 다음 차례에 한 트랜잭션으로 묶어 저장함
     *   디스크 동기화가 요청마다가 아니라 묶음마다 한 번이라, 한꺼번에 몰려도 밀리지 않음
     *   결과는 저장이 끝난 뒤에 돌려줌 (토큰을 받았는데 계정이 없는 일이 없음)
     */
    class AccountWorker
    {
    public:
        struct Result
        {
            SessionId session = 0;
            LoginStatus status = LoginStatus::ServerError;
            Account account;
        };

        // onResults - 결과가 생기면 저장 스레드에서 부름 (로직 스레드를 깨우는 용도)
        AccountWorker(AccountStore& store, std::function<void()> onResults);
        ~AccountWorker();

        void Start();

        // 받아 둔 요청까지 저장하고 스레드를 끝냄
        void Stop();

        void Request(SessionId session, const Login& login);
        std::vector<Result> TakeResults();

    private:
        struct Job
        {
            SessionId session;
            Login login;
        };

        void Work();
        std::vector<Result> Process(const std::vector<Job>& jobs);

        AccountStore& store;
        std::function<void()> onResults;
        std::thread thread;

        std::mutex mutex;  // 아래 셋을 지킴
        std::condition_variable ready;
        std::vector<Job> jobs;
        std::vector<Result> results;
        bool stopping = false;
    };
}
