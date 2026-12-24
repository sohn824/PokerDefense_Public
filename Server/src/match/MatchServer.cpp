#include "MatchServer.h"

#include <ctime>

#include "Protocol.h"

namespace match
{
    MatchServer::~MatchServer()
    {
        Stop();
    }

    bool MatchServer::Start(uint16_t port, const std::string& databasePath, std::string& error)
    {
        if (store.Open(databasePath) == false)
        {
            error = "DB 열기 실패 (" + databasePath + ")";
            return false;
        }

        net::IocpServer::Config config;
        config.maxPayload = MaxPayloadSize;
        network = std::make_unique<net::IocpServer>(config);
        accounts = std::make_unique<AccountWorker>(store, [this] { network->Wake(); });

        Lobby::Output output;
        output.send = [this](SessionId session, const std::vector<uint8_t>& payload)
        {
            network->Send(session, rank::MakeFrame(payload));
        };
        output.close = [this](SessionId session) { network->Close(session); };
        output.requestLogin = [this](SessionId session, const Login& login) { accounts->Request(session, login); };

        // 위쪽 32비트는 서버를 켠 시각(초), 아래쪽은 순서 -> 서버를 다시 켜도 대전 번호가 겹치지 않음
        lobby = std::make_unique<Lobby>(output, static_cast<uint64_t>(std::time(nullptr)) << 32);

        if (network->Start(port) == false)
        {
            error = "포트 " + std::to_string(port) + " 열기 실패";
            return false;
        }

        accounts->Start();
        return true;
    }

    void MatchServer::Stop()
    {
        // 저장 스레드가 network를 깨우므로 저장 스레드를 먼저 끝냄
        if (accounts != nullptr)
        {
            accounts->Stop();
            network->Stop();
        }
    }

    void MatchServer::Poll(int timeoutMs)
    {
        network->Wait(events, timeoutMs);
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
                lobby->OnClosed(event.session);
                break;
            }
        }

        for (const AccountWorker::Result& result : accounts->TakeResults())
        {
            lobby->OnLoginResult(result.session, result.status, result.account);
        }

        lobby->Update(now);
    }
}
