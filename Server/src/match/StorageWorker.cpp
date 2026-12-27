#include "StorageWorker.h"

namespace match
{
    StorageWorker::StorageWorker(Storage& storage, std::function<void()> onResults)
        : storage(storage), onResults(std::move(onResults))
    {
    }

    StorageWorker::~StorageWorker()
    {
        Stop();
    }

    void StorageWorker::Start()
    {
        thread = std::thread([this] { Work(); });
    }

    void StorageWorker::Stop()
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

    void StorageWorker::RequestLogin(SessionId session, const Login& login)
    {
        Add(LoginJob{session, login});
    }

    void StorageWorker::SaveMatch(const MatchRecord& record)
    {
        Add(record);
    }

    void StorageWorker::Add(Job job)
    {
        {
            std::lock_guard<std::mutex> lock(mutex);
            jobs.push_back(std::move(job));
        }

        ready.notify_one();
    }

    std::vector<StorageWorker::Result> StorageWorker::TakeResults()
    {
        std::vector<Result> taken;
        std::lock_guard<std::mutex> lock(mutex);
        taken.swap(results);
        return taken;
    }

    void StorageWorker::Work()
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

    std::vector<StorageWorker::Result> StorageWorker::Process(const std::vector<Job>& batch)
    {
        // 하나라도 실패하면 묶음 전체를 취소하고 모두 실패로 알림
        std::vector<Result> finished;
        bool saved = storage.Begin();
        for (const Job& job : batch)
        {
            saved = std::visit([&](const auto& each) { return Run(each, finished); }, job) && saved;
        }

        if (saved == false || storage.Commit() == false)
        {
            storage.Rollback();
            for (Result& result : finished)
            {
                if (LoginDone* login = std::get_if<LoginDone>(&result))
                {
                    login->status = LoginStatus::ServerError;
                }
                else
                {
                    std::get<MatchDone>(result).saved = false;
                }
            }
        }

        return finished;
    }

    bool StorageWorker::Run(const LoginJob& job, std::vector<Result>& finished)
    {
        LoginDone done;
        done.session = job.session;
        bool succeeded = job.login.hasToken ? storage.Find(job.login.token, done.account) : storage.Create(done.account);
        done.status = done.account.id == 0 ? LoginStatus::UnknownToken : LoginStatus::Ok;
        finished.push_back(done);
        return succeeded;
    }

    bool StorageWorker::Run(const MatchRecord& record, std::vector<Result>& finished)
    {
        MatchDone done{record.matchId, true};
        bool succeeded = storage.SaveMatch(record, done.changes);
        finished.push_back(done);
        return succeeded;
    }
}
