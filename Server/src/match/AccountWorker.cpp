#include "AccountWorker.h"

namespace match
{
    AccountWorker::AccountWorker(AccountStore& store, std::function<void()> onResults)
        : store(store), onResults(std::move(onResults))
    {
    }

    AccountWorker::~AccountWorker()
    {
        Stop();
    }

    void AccountWorker::Start()
    {
        thread = std::thread([this] { Work(); });
    }

    void AccountWorker::Stop()
    {
        {
            std::lock_guard<std::mutex> lock(mutex);
            stopping = true;
        }

        ready.notify_one();
        if (thread.joinable())
        {
            thread.join();
        }
    }

    void AccountWorker::Request(SessionId session, const Login& login)
    {
        {
            std::lock_guard<std::mutex> lock(mutex);
            jobs.push_back({session, login});
        }

        ready.notify_one();
    }

    std::vector<AccountWorker::Result> AccountWorker::TakeResults()
    {
        std::vector<Result> taken;
        std::lock_guard<std::mutex> lock(mutex);
        taken.swap(results);
        return taken;
    }

    void AccountWorker::Work()
    {
        for (;;)
        {
            std::vector<Job> batch;
            {
                std::unique_lock<std::mutex> lock(mutex);
                ready.wait(lock, [this] { return stopping || jobs.empty() == false; });
                if (jobs.empty())
                {
                    return;
                }

                batch.swap(jobs);
            }

            std::vector<Result> finished = Process(batch);
            {
                std::lock_guard<std::mutex> lock(mutex);
                for (Result& result : finished)
                {
                    results.push_back(std::move(result));
                }
            }

            onResults();
        }
    }

    std::vector<AccountWorker::Result> AccountWorker::Process(const std::vector<Job>& batch)
    {
        std::vector<Result> finished(batch.size());
        bool saved = store.Begin();
        for (size_t i = 0; i < batch.size(); i++)
        {
            Result& result = finished[i];
            result.session = batch[i].session;
            if (saved)
            {
                const Login& login = batch[i].login;
                saved = login.hasToken ? store.Find(login.token, result.account) : store.Create(result.account);
                result.status = result.account.id == 0 ? LoginStatus::UnknownToken : LoginStatus::Ok;
            }
        }

        // 하나라도 실패하면 묶음 전체를 취소하고 모두 ServerError로 알림
        if (saved == false || store.Commit() == false)
        {
            store.Rollback();
            for (Result& result : finished)
            {
                result.status = LoginStatus::ServerError;
            }
        }

        return finished;
    }
}
