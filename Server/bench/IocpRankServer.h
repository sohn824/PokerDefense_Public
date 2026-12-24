#pragma once

#include <memory>
#include <vector>

#include "SubmitHandler.h"
#include "net/IocpServer.h"

namespace rank
{
    /**
     * IocpRankServer - 결과 수신 서버를 IocpServer 위에 올린 것 (select 방식의 TcpServer와 비교하는 용도)
     *
     * 쓰는 법을 TcpServer와 똑같이 맞춰, 같은 테스트와 같은 부하 측정을 두 서버에 돌림
     */
    class IocpRankServer
    {
    public:
        using Logger = std::function<void(const std::string&)>;

        IocpRankServer(RankingStore& store, Logger logger)
            : store(store), logger(std::move(logger))
        {
        }

        bool Start(uint16_t port)
        {
            config.maxPayload = MaxPayloadSize;
            config.idleTimeout = idleTimeout;
            server = std::make_unique<net::IocpServer>(config);
            return server->Start(port);
        }

        void Stop() { server->Stop(); }

        void Poll(int timeoutMs)
        {
            server->Wait(events, timeoutMs);
            for (const net::NetEvent& event : events)
            {
                if (event.type != net::NetEvent::Type::Frame)
                {
                    continue;
                }

                std::vector<uint8_t> reply;
                if (HandleSubmit(store, event.payload, logger, reply))
                {
                    server->Send(event.session, reply);
                }
                else
                {
                    server->Close(event.session);
                }
            }
        }

        uint16_t Port() const { return server->Port(); }
        size_t ConnectionCount() const { return server->ConnectionCount(); }

        std::chrono::milliseconds idleTimeout{10000};
        net::IocpServer::Config config;

    private:
        RankingStore& store;
        Logger logger;
        std::unique_ptr<net::IocpServer> server;
        std::vector<net::NetEvent> events;
    };
}
