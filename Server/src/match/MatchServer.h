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

        // DB나 포트를 열지 못하면 이유를 error에 담고 false
        // 한 객체로 한 번만 시작할 수 있고, 부르기 전에 WSAStartup을 해 두어야 함
        bool Start(uint16_t port, const std::string& databasePath, std::string& error);

        // 저장을 맡긴 로그인과 대전 결과까지 DB에 저장한 뒤, 모든 연결을 끊음
        // 진행 중이던 대전은 저장하지 않고 버림
        // Poll을 부르던 스레드에서 불러야 하며, 여러 번 불러도 됨 (소멸자에서도 부름)
        void Stop();

        // 새로 생긴 일(접속, 메시지, 끊김, 저장 결과)이 있는지 확인해 처리하고, 매치 상대를 찾고, 대전의 제한 시간을 확인함
        // 한 번 부르면 한 차례만 처리하고 돌아오므로, 외부 루프(main)가 반복해서 불러야 서버가 돌아감
        // 할 일이 없으면 timeoutMs와 UpdateInterval(10ms) 중 짧은 시간까지 기다림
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
