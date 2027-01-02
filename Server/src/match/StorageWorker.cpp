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
            // 락 없이 stopping을 바꾸면, 저장 스레드가 잠들기 직전에 밑의 notify_one(깨우는 신호)이 먼저 지나가 영영 깨어나지 못할 수 있음
            // 저장 스레드도 이 락이 있어야 끝날 수 있으므로, 밑의 join 전에 풀리도록 블록 안에서 선언함
            std::lock_guard<std::mutex> lock(mutex);
            stopping = true;
        }

        // 자고 있는 저장 스레드를 깨워 stopping을 확인하게 함
        ready.notify_one();

        // 저장 스레드가 남은 할 일을 저장하고 끝날 때까지 기다림 (시작하지 않았거나 이미 끝냈으면 넘어감)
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

    // Add - 할 일을 jobs에 넣고 저장 스레드를 깨움 (DB 작업을 기다리지 않고 바로 돌아감)
    void StorageWorker::Add(Job job)
    {
        {
            std::lock_guard<std::mutex> lock(mutex);
            jobs.push_back(std::move(job));
        }

        ready.notify_one();
    }

    // TakeResults - 쌓인 결과를 모두 꺼내 돌려줌, 없으면 기다리지 않고 빈 목록을 돌려줌
    std::vector<StorageWorker::Result> StorageWorker::TakeResults()
    {
        std::vector<Result> taken;
        std::lock_guard<std::mutex> lock(mutex);
        // 하나씩 옮기지 않고 통째로 맞바꿔, 락을 거는 시간을 줄임
        taken.swap(results);
        return taken;
    }

    // Work - 저장 스레드가 반복하는 일, 할 일이 생길 때까지 자다가 쌓인 것을 한꺼번에 꺼내 처리함
    void StorageWorker::Work()
    {
        for (;;)
        {
            std::vector<Job> batch;
            {
                std::unique_lock<std::mutex> lock(mutex);
                // 끝내라고 하거나 할 일이 생길 때까지 잠 (람다 - 저장 스레드가 일어날 조건)
                ready.wait(lock, [this]() { return stopping || jobs.empty() == false; });

                // 끝내라는 신호를 받았고 남은 일도 없음
                if (jobs.empty())
                {
                    return;
                }

                // 일들을 통째로 꺼내고 락을 풂 (저장하는 동안에도 로직 스레드가 할 일을 넣을 수 있도록 하기 위함)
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

            // 로직 스레드를 깨워, results에 넣은 로그인 결과와 대전 저장 결과를 가져가게 함
            onResults();
        }
    }

    // Process - 꺼낸 할 일을 한 트랜잭션으로 처리함, 하나라도 실패하면 모두 취소하고 모두 실패로 알림
    std::vector<StorageWorker::Result> StorageWorker::Process(const std::vector<Job>& batch)
    {
        std::vector<Result> finished;
        bool saved = storage.Begin();
        for (const Job& job : batch)
        {
            // std::visit - job에 들어 있는 것(로그인 요청이나 대전 기록)에 맞는 Run을 부름
            // 앞에서 실패했어도 끝까지 실행함
            saved = std::visit([&](const auto& each) { return Run(each, finished); }, job) && saved;
        }

        if (saved == false || storage.Commit() == false)
        {
            storage.Rollback();

            // 결과에는 성공으로 적혀 있으므로 모두 실패로 바꿈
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

    // Run - 할 일 하나를 처리해 결과를 finished에 넣음, DB 오류면 false
    bool StorageWorker::Run(const LoginJob& job, std::vector<Result>& finished)
    {
        LoginDone done;
        done.session = job.session;
        // 토큰이 있으면 그 계정을 찾고, 없으면(첫 접속) 새 계정을 만듦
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
