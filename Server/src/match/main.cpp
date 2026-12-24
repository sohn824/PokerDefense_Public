#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

#include <winsock2.h>
#include <windows.h>

#include "MatchServer.h"

namespace
{
    std::atomic<bool> stopRequested{false};

    // OS가 다른 스레드에서 부르므로 표시만 남기고, 실제 종료는 main이 함
    BOOL WINAPI OnConsoleSignal(DWORD)
    {
        stopRequested = true;
        return TRUE;
    }

    void Log(const std::string& message)
    {
        std::printf("%s\n", message.c_str());
        std::fflush(stdout);
    }
}

// 사용법: MatchServer [--port 7778] [--data match.db]
int main(int argc, char** argv)
{
    SetConsoleOutputCP(CP_UTF8);

    uint16_t port = 7778;
    std::string dataPath = "match.db";
    for (int i = 1; i + 1 < argc; i += 2)
    {
        if (std::strcmp(argv[i], "--port") == 0)
        {
            port = static_cast<uint16_t>(std::atoi(argv[i + 1]));
        }
        else if (std::strcmp(argv[i], "--data") == 0)
        {
            dataPath = argv[i + 1];
        }
    }

    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0)
    {
        Log("WSAStartup 실패");
        return 1;
    }

    int result = 0;
    {
        match::MatchServer server;
        std::string error;
        if (server.Start(port, dataPath, error))
        {
            Log("포트 " + std::to_string(server.Port()) + "에서 대기 중 (" + dataPath + ") - Ctrl+C로 종료");
            SetConsoleCtrlHandler(OnConsoleSignal, TRUE);

            // 상태가 바뀌었을 때만 최대 1초에 한 번 출력
            std::string last;
            auto nextReport = std::chrono::steady_clock::now();
            while (stopRequested == false)
            {
                server.Poll(200);
                if (std::chrono::steady_clock::now() < nextReport)
                {
                    continue;
                }

                nextReport = std::chrono::steady_clock::now() + std::chrono::seconds(1);
                const match::Lobby& lobby = server.State();
                std::string status = "접속 " + std::to_string(lobby.PlayerCount())
                    + ", 대기 " + std::to_string(lobby.QueueCount()) + ", 대전 " + std::to_string(lobby.RoomCount());
                if (status != last)
                {
                    Log(status);
                    last = status;
                }
            }

            server.Stop();
            Log("종료");
        }
        else
        {
            Log(error);
            result = 1;
        }
    }

    WSACleanup();
    return result;
}
