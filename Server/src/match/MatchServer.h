#pragma once

#include <memory>
#include <string>
#include <vector>

#include "Lobby.h"
#include "StorageWorker.h"
#include "net/IocpServer.h"

namespace match
{
    /**
     * MatchServer - 통신(IocpServer), 로비(Lobby), 저장(StorageWorker)을 이어 붙인 매칭 서버
     *
     * Poll을 부르는 스레드가 로직 스레드가 됨
     */
    class MatchServer
    {
    public:
        ~MatchServer();

        // 실패하면 이유를 error에 담고 false
        bool Start(uint16_t port, const std::string& databasePath, std::string& error);
        void Stop();

        // 받은 메시지와 저장 결과를 처리하고 짝을 찾음, 할 일이 없으면 최대 timeoutMs 기다림
        void Poll(int timeoutMs);

        uint16_t Port() const { return network->Port(); }
        const Lobby& State() const { return *lobby; }

        MatchTimes times;  // 바꾸려면 Start 전에 (테스트용)
        TierLimits tiers = DefaultTiers;  // 바꾸려면 Start 전에

    private:
        Storage storage;
        std::unique_ptr<net::IocpServer> network;
        std::unique_ptr<StorageWorker> storageWorker;
        std::unique_ptr<Lobby> lobby;
        std::vector<net::NetEvent> events;
        Clock::time_point nextUpdate;
    };
}
