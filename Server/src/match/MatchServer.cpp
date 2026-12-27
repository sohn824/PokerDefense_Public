#include "MatchServer.h"

#include <algorithm>
#include <ctime>

#include "Protocol.h"

namespace match
{
    namespace
    {
        // 짝을 찾고 대전의 시간을 확인하는 간격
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

        net::IocpServer::Config config;
        config.maxPayload = MaxPayloadSize;
        network = std::make_unique<net::IocpServer>(config);
        storageWorker = std::make_unique<StorageWorker>(storage, [this] { network->Wake(); });

        Lobby::Output output;
        output.send = [this](SessionId session, const std::vector<uint8_t>& payload)
        {
            network->Send(session, rank::MakeFrame(payload));
        };
        output.close = [this](SessionId session) { network->Close(session); };
        output.requestLogin = [this](SessionId session, const Login& login) { storageWorker->RequestLogin(session, login); };
        output.saveMatch = [this](const MatchRecord& record) { storageWorker->SaveMatch(record); };

        // 위쪽 32비트는 서버를 켠 시각(초), 아래쪽은 순서 -> 서버를 다시 켜도 대전 번호가 겹치지 않음
        lobby = std::make_unique<Lobby>(output, static_cast<uint64_t>(std::time(nullptr)) << 32, times, tiers);

        if (network->Start(port) == false)
        {
            error = "포트 " + std::to_string(port) + " 열기 실패";
            return false;
        }

        storageWorker->Start();
        return true;
    }

    void MatchServer::Stop()
    {
        // 저장 스레드가 network를 깨우므로 저장 스레드를 먼저 끝냄
        if (storageWorker != nullptr)
        {
            storageWorker->Stop();
            network->Stop();
        }
    }

    void MatchServer::Poll(int timeoutMs)
    {
        // 대전의 마감 시각을 놓치지 않도록 UpdateInterval보다 오래 기다리지 않음
        network->Wait(events, std::min(timeoutMs, static_cast<int>(UpdateInterval.count())));
        Clock::time_point now = Clock::now();
        for (const net::NetEvent& event : events)
        {
            switch (event.type)
            {
            case net::NetEvent::Type::Connected:
                lobby->OnConnected(event.session);
                break;
            case net::NetEvent::Type::Frame:
                lobby->OnMessage(event.session, event.payload, now);
                break;
            case net::NetEvent::Type::Closed:
                lobby->OnClosed(event.session, now);
                break;
            }
        }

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

        // 방을 모두 훑으므로 메시지가 올 때마다 하지 않음
        if (now >= nextUpdate)
        {
            nextUpdate = now + UpdateInterval;
            lobby->Update(now);
        }
    }
}
