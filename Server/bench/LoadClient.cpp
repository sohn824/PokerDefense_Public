// 부하 측정 도구 - 이 PC(127.0.0.1)의 BenchServer에 연결을 많이 열고 제출을 보내, 처리량과 응답 시간을 잼

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <string>
#include <thread>
#include <vector>

#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <intrin.h>

#include "FrameReader.h"
#include "Protocol.h"

namespace
{
    using Clock = std::chrono::steady_clock;

    constexpr int Workers = 4;

    struct Options
    {
        uint16_t port = 7790;
        int connections = 50;
        int seconds = 5;
        int intervalMs = 0;  // 0이면 응답을 받자마자 다음 제출을 보냄, 아니면 연결마다 이 간격으로 보냄
        bool unique = false; // true면 제출마다 새 runId를 써서 서버가 매번 저장하게 함
        DWORD pid = 0;       // CPU 사용량을 잴 서버 프로세스
    };

    // Connection - 연결 하나, 응답을 기다리는 제출은 항상 1개까지만 둠
    struct Connection : OVERLAPPED
    {
        Connection()
            : OVERLAPPED{}, reader(rank::MaxPayloadSize)
        {
        }

        SOCKET socket = INVALID_SOCKET;
        rank::FrameReader reader;
        std::vector<uint8_t> frame;
        uint8_t buffer[512];
        Clock::time_point sentAt;
        std::atomic<bool> waiting{false};
        uint32_t count = 0;
        uint32_t index = 0;
    };

    Options options;
    std::atomic<bool> measuring{false};
    std::atomic<bool> stopping{false};
    std::atomic<int> errors{0};

    void SendNext(Connection& connection)
    {
        if (options.unique)
        {
            // runId는 버전과 종류 다음 16바이트 (길이 4바이트까지 앞에 6바이트)
            connection.count++;
            std::copy_n(reinterpret_cast<const uint8_t*>(&connection.index), 4, connection.frame.begin() + 6);
            std::copy_n(reinterpret_cast<const uint8_t*>(&connection.count), 4, connection.frame.begin() + 10);
        }

        connection.waiting = true;
        connection.sentAt = Clock::now();
        int size = static_cast<int>(connection.frame.size());
        if (send(connection.socket, reinterpret_cast<const char*>(connection.frame.data()), size, 0) != size)
        {
            errors++;
        }
    }

    void Receive(Connection& connection)
    {
        static_cast<OVERLAPPED&>(connection) = OVERLAPPED{};
        WSABUF buffer{sizeof(connection.buffer), reinterpret_cast<char*>(connection.buffer)};
        DWORD flags = 0;
        if (WSARecv(connection.socket, &buffer, 1, nullptr, &flags, &connection, nullptr) != 0
            && WSAGetLastError() != WSA_IO_PENDING)
        {
            errors++;
        }
    }

    // 응답을 받아 걸린 시간을 microseconds에 적음 (측정 구간에 받은 것만)
    void Work(HANDLE port, std::vector<float>& microseconds)
    {
        std::vector<uint8_t> payload;
        for (;;)
        {
            DWORD bytes = 0;
            ULONG_PTR key = 0;
            OVERLAPPED* overlapped = nullptr;
            bool succeeded = GetQueuedCompletionStatus(port, &bytes, &key, &overlapped, INFINITE) != FALSE;
            if (overlapped == nullptr)
            {
                return;
            }

            Connection& connection = *static_cast<Connection*>(overlapped);
            if (succeeded == false || bytes == 0)
            {
                if (stopping == false)
                {
                    errors++;
                }

                continue;
            }

            connection.reader.Append(connection.buffer, bytes);
            bool received = false;
            while (connection.reader.Next(payload) == rank::FrameReader::Result::Frame)
            {
                received = true;
                if (measuring)
                {
                    microseconds.push_back(std::chrono::duration<float, std::micro>(Clock::now() - connection.sentAt).count());
                }
            }

            if (received)
            {
                connection.waiting = false;
                if (options.intervalMs == 0 && stopping == false)
                {
                    SendNext(connection);
                }
            }

            Receive(connection);
        }
    }

    // 프로세스의 모든 스레드가 지금까지 쓴 CPU 사이클 수
    // GetProcessTimes는 약 15ms마다 실행 중인 스레드에 시간을 몰아 주는 방식이라,
    // 짧게 자주 깨어나는 서버는 0%로 나오기도 해서 쓰지 않음
    uint64_t CpuCycles(HANDLE process)
    {
        ULONG64 cycles = 0;
        return process != nullptr && QueryProcessCycleTime(process, &cycles) ? cycles : 0;
    }

    SOCKET Connect(uint16_t port)
    {
        SOCKET client = WSASocketW(AF_INET, SOCK_STREAM, IPPROTO_TCP, nullptr, 0, WSA_FLAG_OVERLAPPED);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_port = htons(port);
        address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        if (connect(client, reinterpret_cast<sockaddr*>(&address), sizeof(address)) != 0)
        {
            closesocket(client);
            return INVALID_SOCKET;
        }

        // 끝낼 때 바로 끊어(RST), 닫힌 포트가 몇 분씩 남아 다음 측정을 막지 않게 함
        linger reset{1, 0};
        setsockopt(client, SOL_SOCKET, SO_LINGER, reinterpret_cast<const char*>(&reset), sizeof(reset));
        BOOL noDelay = TRUE;
        setsockopt(client, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&noDelay), sizeof(noDelay));
        return client;
    }

    // 연결마다 intervalMs에 한 번씩, 전체로는 고르게 퍼지도록 보냄
    // 앞 제출의 응답이 아직 안 왔으면 건너뛰고 셈 (서버가 밀리고 있다는 뜻)
    void Pace(std::vector<std::unique_ptr<Connection>>& connections, std::atomic<uint64_t>& skipped)
    {
        auto step = std::chrono::duration<double, std::milli>(static_cast<double>(options.intervalMs) / connections.size());
        Clock::time_point start = Clock::now();
        for (uint64_t i = 0; stopping == false; i++)
        {
            Clock::time_point due = start + std::chrono::duration_cast<Clock::duration>(step * static_cast<double>(i));
            while (Clock::now() < due && stopping == false)
            {
                YieldProcessor();
            }

            Connection& connection = *connections[i % connections.size()];
            if (connection.waiting == false)
            {
                SendNext(connection);
            }
            else if (measuring)
            {
                skipped++;
            }
        }
    }
}

// 사용법: LoadClient [--port 7790] [--connections 50] [--seconds 5] [--interval 0] [--unique 0] [--pid 서버PID]
// 출력: 연결 수, 초당 응답 수, 응답 시간(중앙값, 상위 1%, 최대, 마이크로초), 서버 CPU(코어 1개 = 100%), 건너뛴 수, 오류 수
int main(int argc, char** argv)
{
    for (int i = 1; i + 1 < argc; i += 2)
    {
        std::string name = argv[i];
        int value = std::atoi(argv[i + 1]);
        if (name == "--port") { options.port = static_cast<uint16_t>(value); }
        else if (name == "--connections") { options.connections = value; }
        else if (name == "--seconds") { options.seconds = value; }
        else if (name == "--interval") { options.intervalMs = value; }
        else if (name == "--unique") { options.unique = value != 0; }
        else if (name == "--pid") { options.pid = static_cast<DWORD>(value); }
    }

    WSADATA wsa;
    if (options.connections < 1 || WSAStartup(MAKEWORD(2, 2), &wsa) != 0)
    {
        return 1;
    }

    rank::RunRecord record;
    record.ruleset = "hand-loop-v7";
    record.wave = 37;
    record.totalWaves = 100;
    record.summons = 37;
    record.bestHand = 7;
    record.elapsedMs = 812345;
    std::vector<uint8_t> frame = rank::MakeFrame(rank::EncodeSubmit(record));

    HANDLE port = CreateIoCompletionPort(INVALID_HANDLE_VALUE, nullptr, 0, 0);
    std::vector<std::unique_ptr<Connection>> connections;
    for (int i = 0; i < options.connections; i++)
    {
        auto connection = std::make_unique<Connection>();
        connection->socket = Connect(options.port);
        if (connection->socket == INVALID_SOCKET)
        {
            std::printf("connect failed at %d (error %d)\n", i, WSAGetLastError());
            return 1;
        }

        connection->frame = frame;
        connection->index = static_cast<uint32_t>(i);
        CreateIoCompletionPort(reinterpret_cast<HANDLE>(connection->socket), port, 0, 0);
        Receive(*connection);
        connections.push_back(std::move(connection));
    }

    std::vector<std::vector<float>> times(Workers);
    std::vector<std::thread> workers;
    for (int i = 0; i < Workers; i++)
    {
        workers.emplace_back([&, i] { Work(port, times[i]); });
    }

    std::atomic<uint64_t> skipped{0};
    std::thread pacer;
    if (options.intervalMs > 0)
    {
        pacer = std::thread([&] { Pace(connections, skipped); });
    }
    else
    {
        for (const auto& connection : connections)
        {
            SendNext(*connection);
        }
    }

    // 처음 1초는 준비 구간이라 재지 않음
    std::this_thread::sleep_for(std::chrono::seconds(1));
    HANDLE process = options.pid == 0 ? nullptr : OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, options.pid);
    uint64_t cpuBefore = CpuCycles(process);
    uint64_t clockBefore = __rdtsc();
    Clock::time_point begin = Clock::now();
    measuring = true;
    std::this_thread::sleep_for(std::chrono::seconds(options.seconds));
    measuring = false;
    double elapsed = std::chrono::duration<double>(Clock::now() - begin).count();
    double cpu = static_cast<double>(CpuCycles(process) - cpuBefore) / static_cast<double>(__rdtsc() - clockBefore) * 100;
    int failed = errors;

    stopping = true;
    if (pacer.joinable())
    {
        pacer.join();
    }

    std::this_thread::sleep_for(std::chrono::milliseconds(200));
    for (int i = 0; i < Workers; i++)
    {
        PostQueuedCompletionStatus(port, 0, 0, nullptr);
    }

    for (std::thread& worker : workers)
    {
        worker.join();
    }

    for (const auto& connection : connections)
    {
        closesocket(connection->socket);
    }

    std::vector<float> all;
    for (const std::vector<float>& part : times)
    {
        all.insert(all.end(), part.begin(), part.end());
    }

    std::sort(all.begin(), all.end());
    auto at = [&](double ratio)
    {
        return all.empty() ? 0.0f : all[static_cast<size_t>(ratio * static_cast<double>(all.size() - 1))];
    };
    std::printf("connections=%d rate=%.0f p50=%.0f p99=%.0f max=%.0f cpu=%.1f skipped=%llu errors=%d\n",
        options.connections, static_cast<double>(all.size()) / elapsed, at(0.5), at(0.99), at(1.0),
        cpu, static_cast<unsigned long long>(skipped), failed);
    std::fflush(stdout);

    // 닫은 소켓의 완료 통지가 connections의 메모리를 쓸 수 있으므로 해제하지 않고 바로 끝냄
    ExitProcess(failed == 0 ? 0 : 2);
}
