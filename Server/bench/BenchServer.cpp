// 부하 측정용 서버 - 같은 제출 처리를 select 방식과 IOCP 방식으로 돌림
// 이 프로젝트는 TcpServer.cpp를 FD_SETSIZE를 키워 따로 컴파일함 (실제 랭킹 서버의 63개 한도는 그대로)

#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

#include <winsock2.h>
#include <windows.h>

#include "IocpRankServer.h"
#include "TcpServer.h"

namespace
{
    std::atomic<bool> stopRequested{false};

    BOOL WINAPI OnConsoleSignal(DWORD)
    {
        stopRequested = true;
        return TRUE;
    }

    template <typename Server>
    int Run(Server& server, uint16_t port)
    {
        // 측정하는 동안 조용한 연결이 끊기지 않게 함
        server.idleTimeout = std::chrono::minutes(10);
        if (server.Start(port) == false)
        {
            std::printf("failed to open port %u\n", port);
            return 1;
        }

        std::printf("ready\n");
        std::fflush(stdout);
        while (stopRequested == false)
        {
            server.Poll(200);
        }

        server.Stop();
        return 0;
    }
}

// 사용법: BenchServer --mode select|iocp [--port 7790] [--workers 4] [--data 파일]
// --data를 생략하면 기록을 메모리에만 두어, 디스크를 뺀 통신 비용만 잼
int main(int argc, char** argv)
{
    std::string mode = "iocp";
    std::string data;
    uint16_t port = 7790;
    int workers = 4;
    for (int i = 1; i + 1 < argc; i += 2)
    {
        std::string name = argv[i];
        if (name == "--mode") { mode = argv[i + 1]; }
        else if (name == "--data") { data = argv[i + 1]; }
        else if (name == "--port") { port = static_cast<uint16_t>(std::atoi(argv[i + 1])); }
        else if (name == "--workers") { workers = std::atoi(argv[i + 1]); }
    }

    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0)
    {
        return 1;
    }

    SetConsoleCtrlHandler(OnConsoleSignal, TRUE);
    rank::RankingStore store(data);
    auto ignore = [](const std::string&) {};
    int result = 1;
    if (mode == "select")
    {
        rank::TcpServer server(store, ignore);
        result = Run(server, port);
    }
    else if (mode == "iocp")
    {
        rank::IocpRankServer server(store, ignore);
        server.config.workers = workers;
        result = Run(server, port);
    }

    WSACleanup();
    return result;
}
