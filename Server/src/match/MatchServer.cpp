#include "MatchServer.h"

#include <algorithm>
#include <ctime>

#include "Protocol.h"

namespace match
{
    namespace
    {
        // 대기열에서 대전할 두 사람을 고르고, 진행 중인 대전의 제한 시간을 확인하는 간격
        constexpr Milliseconds UpdateInterval{10};
    }

    MatchServer::~MatchServer()
    {
        Stop();
    }

    bool MatchServer::Start(uint16_t port, const std::string& databasePath, std::string& error)
    {
        if (storage.Open(databasePath) == false)
        {
            error = "DB 열기 실패 (" + databasePath + ")";
            return false;
        }

        // IocpServer - 클라이언트와 TCP로 메시지를 주고받는 통신 객체 (MatchServer 안에서 TCP 통신을 맡는 부품, 게임 로직은 모름)
        net::IocpServer::Config config;
        config.maxPayload = MaxPayloadSize;
        network = std::make_unique<net::IocpServer>(config);

        // StorageWorker - 저장 스레드를 하나 두고, 로그인 확인과 대전 결과 저장 같은 DB 작업을 대신 처리하는 객체
        // DB 작업이 끝나면 Wake()로 로직 스레드를 깨워 결과를 가져가게 함
        storageWorker = std::make_unique<StorageWorker>(storage, [this] { network->Wake(); });

        Lobby::Output output;
        output.send = [this](SessionId session, const std::vector<uint8_t>& payload)
        {
            network->Send(session, rank::MakeFrame(payload));
        };
        output.close = [this](SessionId session) { network->Close(session); };
        output.requestLogin = [this](SessionId session, const Login& login) { storageWorker->RequestLogin(session, login); };
        output.saveMatch = [this](const MatchRecord& record) { storageWorker->SaveMatch(record); };

        // 대전 번호는 DB의 기본 키라서, 서버를 다시 켜도 이전 번호와 겹치면 안 됨
        // 위쪽 32비트 - 서버를 켠 시각(초), 켤 때마다 달라짐
        // 아래쪽 32비트 - 0부터 시작해 대전이 생길 때마다 1씩 올라감
        lobby = std::make_unique<Lobby>(output, static_cast<uint64_t>(std::time(nullptr)) << 32, times, tiers);

        if (network->Start(port) == false)
        {
            error = "포트 " + std::to_string(port) + " 열기 실패";
            return false;
        }

        // 포트를 열지 못하면 저장 스레드를 켤 필요가 없으므로 마지막에 시작함
        storageWorker->Start();
        return true;
    }

    void MatchServer::Stop()
    {
        // DB를 열지 못했으면 storageWorker와 network가 만들어지지 않아 멈출 것이 없음
        if (storageWorker != nullptr)
        {
            // 저장 스레드가 network의 Wake()를 부르므로, 쓰는 쪽인 저장 스레드부터 끝냄
            storageWorker->Stop();
            network->Stop();
        }
    }

    void MatchServer::Poll(int timeoutMs)
    {
        // 대전의 마감 시각을 놓치지 않도록 UpdateInterval보다 오래 기다리지 않음
        network->Wait(events, std::min(timeoutMs, static_cast<int>(UpdateInterval.count())));
        Clock::time_point now = Clock::now();

        // 클라이언트 연결에 생긴 일(접속, 메시지, 끊김)을 Lobby에 넘김
        for (const net::NetEvent& event : events)
        {
            switch (event.type)
            {
                case net::NetEvent::Type::Connected:
                {
                    lobby->OnConnected(event.session);
                }
                break;

                case net::NetEvent::Type::Frame:
                {
                    lobby->OnMessage(event.session, event.payload, now);
                }
                break;

                case net::NetEvent::Type::Closed:
                {
                    lobby->OnClosed(event.session, now);
                }
                break;
            }
        }

        // 저장 스레드가 끝낸 DB 작업(로그인, 대전 저장)의 결과를 Lobby에 넘김
        for (const StorageWorker::Result& result : storageWorker->TakeResults())
        {
            if (const auto* login = std::get_if<StorageWorker::LoginDone>(&result))
            {
                lobby->OnLoginResult(login->session, login->status, login->account, now);
            }
            else
            {
                const auto& match = std::get<StorageWorker::MatchDone>(result);
                lobby->OnMatchSaved(match.matchId, match.saved, match.changes);
            }
        }

        // 메시지가 몰리면 Poll이 1초에 수천 번 호출될 수 있는데, Update는 부를 때마다 진행 중인 대전(Room)을 모두 훑음
        // Update가 수행하는 매치 상대 찾기와 제한 시간 확인은 조금 늦어도 되므로, UpdateInterval(10ms)에 한 번만 호출
        if (now >= nextUpdate)
        {
            nextUpdate = now + UpdateInterval;
            lobby->Update(now);
        }
    }
}
