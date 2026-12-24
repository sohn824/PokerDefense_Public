// IocpServer 테스트 - 여러 스레드가 얽히는 순서, 연결의 수명, 한도

#include <atomic>
#include <chrono>
#include <functional>
#include <map>
#include <thread>

#include "ByteIO.h"
#include "TestSupport.h"
#include "net/IocpServer.h"

using namespace test;
using net::CloseReason;
using net::IocpServer;
using net::NetEvent;
using net::SessionId;

namespace
{
    using Clock = std::chrono::steady_clock;

    std::vector<uint8_t> NumberFrame(uint32_t number)
    {
        std::vector<uint8_t> payload;
        rank::WriteUInt32(payload, number);
        return rank::MakeFrame(payload);
    }

    // 바로 끊음(RST) - 닫은 포트가 몇 분씩 남지 않음
    void Reset(SOCKET socket)
    {
        linger option{1, 0};
        setsockopt(socket, SOL_SOCKET, SO_LINGER, reinterpret_cast<const char*>(&option), sizeof(option));
        closesocket(socket);
    }

    // done이 true가 될 때까지 이벤트를 하나씩 handle에 넘김 (제한 시간이 지나면 false)
    bool Pump(IocpServer& server, const std::function<void(const NetEvent&)>& handle,
        const std::function<bool()>& done, int seconds = 10)
    {
        Clock::time_point deadline = Clock::now() + std::chrono::seconds(seconds);
        std::vector<NetEvent> events;
        while (done() == false)
        {
            if (Clock::now() > deadline)
            {
                return false;
            }

            server.Wait(events, 5);
            for (const NetEvent& event : events)
            {
                handle(event);
            }
        }

        return true;
    }

    // 한 연결이 Closed될 때까지 돌리고 이유를 돌려줌
    CloseReason WaitClosed(IocpServer& server, const std::function<void(const NetEvent&)>& handle = [](const NetEvent&) {})
    {
        CloseReason reason = CloseReason::None;
        Pump(server, [&](const NetEvent& event)
        {
            handle(event);
            if (event.type == NetEvent::Type::Closed)
            {
                reason = event.reason;
            }
        }, [&] { return reason != CloseReason::None; });
        return reason;
    }

    DWORD HandleCount()
    {
        DWORD count = 0;
        GetProcessHandleCount(GetCurrentProcess(), &count);
        return count;
    }
}

TEST(여러_연결이_몰아_보내도_연결마다_순서가_지켜진다)
{
    constexpr int Clients = 20;
    constexpr uint32_t Messages = 5000;
    constexpr uint32_t Batch = 100;

    IocpServer server({});
    CHECK(server.Start(0));

    std::atomic<int> succeeded{0};
    std::vector<std::thread> clients;
    for (int i = 0; i < Clients; i++)
    {
        clients.emplace_back([&]
        {
            SOCKET socket = Connect(server.Port());
            rank::FrameReader reader(rank::MaxPayloadSize);
            std::vector<uint8_t> payload;
            uint8_t buffer[4096];
            uint32_t expected = 0;
            bool ordered = true;

            // 100개씩 붙여 보내고, 그만큼 순서대로 돌아오는지 확인
            for (uint32_t first = 0; first < Messages && ordered; first += Batch)
            {
                std::vector<uint8_t> data;
                for (uint32_t n = first; n < first + Batch; n++)
                {
                    std::vector<uint8_t> frame = NumberFrame(n);
                    data.insert(data.end(), frame.begin(), frame.end());
                }

                SendAll(socket, data.data(), data.size());
                while (ordered && expected < first + Batch)
                {
                    int received = recv(socket, reinterpret_cast<char*>(buffer), sizeof(buffer), 0);
                    if (received <= 0)
                    {
                        ordered = false;
                        break;
                    }

                    reader.Append(buffer, static_cast<size_t>(received));
                    while (reader.Next(payload) == rank::FrameReader::Result::Frame)
                    {
                        ordered = ordered && rank::ByteReader(payload.data(), payload.size()).ReadUInt32() == expected;
                        expected++;
                    }
                }
            }

            succeeded += ordered && expected == Messages ? 1 : 0;
            Reset(socket);
        });
    }

    // 연결마다 Connected -> Frame -> Closed 순서인지도 함께 확인 (0 = 아직 없음, 1 = 연결됨, 2 = 끊김)
    std::map<SessionId, int> states;
    bool lifecycle = true;
    int closed = 0;
    bool finished = Pump(server, [&](const NetEvent& event)
    {
        int& state = states[event.session];
        if (event.type == NetEvent::Type::Connected)
        {
            lifecycle = lifecycle && state == 0;
            state = 1;
        }
        else if (event.type == NetEvent::Type::Frame)
        {
            lifecycle = lifecycle && state == 1;
            server.Send(event.session, rank::MakeFrame(event.payload));
        }
        else
        {
            lifecycle = lifecycle && state == 1;
            state = 2;
            closed++;
        }
    }, [&] { return closed == Clients; }, 30);

    // 클라이언트가 응답을 기다리다 멈추지 않도록 검사 전에 모두 끝냄
    server.Stop();
    for (std::thread& client : clients)
    {
        client.join();
    }

    CHECK(finished);
    CHECK(lifecycle);
    CHECK(succeeded == Clients);
    CHECK(server.LiveSessions() == 0);
}

TEST(접속과_끊기를_1만_번_반복해도_세션과_핸들이_남지_않는다)
{
    constexpr int Threads = 8;
    constexpr int PerThread = 1250;

    IocpServer server({});
    CHECK(server.Start(0));
    int connected = 0;
    int closed = 0;
    auto count = [&](const NetEvent& event)
    {
        connected += event.type == NetEvent::Type::Connected ? 1 : 0;
        closed += event.type == NetEvent::Type::Closed ? 1 : 0;
        if (event.type == NetEvent::Type::Frame)
        {
            server.Send(event.session, rank::MakeFrame(event.payload));
        }
    };

    // 처음 접속할 때 OS가 만들어 계속 쓰는 핸들은 빼고 셈
    Reset(Connect(server.Port()));
    CHECK(Pump(server, count, [&] { return closed == 1; }));
    DWORD handlesBefore = HandleCount();

    std::atomic<int> failures{0};
    std::vector<std::thread> clients;
    for (int t = 0; t < Threads; t++)
    {
        clients.emplace_back([&]
        {
            std::vector<uint8_t> frame = NumberFrame(1);
            std::vector<uint8_t> payload;
            for (int i = 0; i < PerThread; i++)
            {
                SOCKET socket = Connect(server.Port());
                if (socket == INVALID_SOCKET)
                {
                    failures++;
                    continue;
                }

                // 네 가지 끊기 - 아무것도 안 보냄, 메시지 중간, 응답을 안 받음, 응답까지 받음
                if (i % 4 == 1) { SendAll(socket, frame.data(), 5); }
                if (i % 4 >= 2) { SendAll(socket, frame.data(), frame.size()); }
                if (i % 4 == 3 && ReceiveFrame(socket, payload) == false) { failures++; }
                Reset(socket);
            }
        });
    }

    constexpr int Total = Threads * PerThread + 1;
    bool finished = Pump(server, count, [&] { return closed == Total; }, 60);
    for (std::thread& client : clients)
    {
        client.join();
    }

    CHECK(failures == 0);
    CHECK(finished);
    CHECK(connected == Total);
    CHECK(server.ConnectionCount() == 0);

    // 끝난 보내기 작업이 Session을 놓을 때까지 잠깐 기다림
    CHECK(Pump(server, count, [&] { return server.LiveSessions() == 0; }));

    // 다른 스레드가 쓰는 핸들이 조금 오르내릴 수 있어 여유를 둠 (연결마다 1개씩 새면 1만 개가 늘어남)
    CHECK(HandleCount() < handlesBefore + 50);
}

TEST(주고받는_도중에_서버를_꺼도_모든_작업이_끝난_뒤_멈춘다)
{
    for (int round = 0; round < 30; round++)
    {
        IocpServer server({});
        CHECK(server.Start(0));

        std::atomic<bool> stopped{false};
        std::vector<std::thread> clients;
        for (int i = 0; i < 8; i++)
        {
            clients.emplace_back([&]
            {
                std::vector<uint8_t> frame = NumberFrame(7);
                while (stopped == false)
                {
                    SOCKET socket = Connect(server.Port());
                    if (socket == INVALID_SOCKET)
                    {
                        continue;
                    }

                    std::vector<uint8_t> payload;
                    for (int n = 0; n < 20; n++)
                    {
                        if (SendAll(socket, frame.data(), frame.size()) == false || ReceiveFrame(socket, payload) == false)
                        {
                            break;
                        }
                    }

                    Reset(socket);
                }
            });
        }

        Clock::time_point until = Clock::now() + std::chrono::milliseconds(20 + round);
        Pump(server, [&](const NetEvent& event)
        {
            if (event.type == NetEvent::Type::Frame)
            {
                server.Send(event.session, rank::MakeFrame(event.payload));
            }
        }, [&] { return Clock::now() > until; });

        server.Stop();
        stopped = true;
        for (std::thread& client : clients)
        {
            client.join();
        }

        CHECK(server.LiveSessions() == 0);
        CHECK(server.ConnectionCount() == 0);
    }
}

TEST(받지_않는_상대에게_보낼_데이터가_한도를_넘으면_끊는다)
{
    IocpServer server({});
    CHECK(server.Start(0));
    SOCKET client = Connect(server.Port());

    SessionId id = 0;
    CHECK(Pump(server, [&](const NetEvent& event) { id = event.session; }, [&] { return id != 0; }));

    // OS 버퍼가 차면 그때부터 서버 쪽에 쌓임, 한도(64KB)가 없으면 200MB가 모두 쌓임
    std::vector<uint8_t> frame = rank::MakeFrame(std::vector<uint8_t>(1000, 1));
    for (int i = 0; i < 200000 && server.ConnectionCount() > 0; i++)
    {
        server.Send(id, frame);
    }

    CHECK(WaitClosed(server) == CloseReason::SendOverflow);
    Reset(client);
}

TEST(로직이_꺼내지_못한_메시지가_한도를_넘으면_끊는다)
{
    IocpServer server({});
    CHECK(server.Start(0));
    SOCKET client = Connect(server.Port());

    // Wait를 부르지 않는 동안 한도(256개)보다 많이 보냄
    std::vector<uint8_t> frame = NumberFrame(1);
    for (int i = 0; i < 1000; i++)
    {
        SendAll(client, frame.data(), frame.size());
    }

    int frames = 0;
    CHECK(WaitClosed(server, [&](const NetEvent& event) { frames += event.type == NetEvent::Type::Frame ? 1 : 0; })
        == CloseReason::ReceiveOverflow);
    CHECK(frames < 1000);
    Reset(client);
}

TEST(Close는_먼저_보낸_데이터를_모두_보낸_뒤_끊는다)
{
    constexpr uint32_t Count = 5000;
    IocpServer server({});
    CHECK(server.Start(0));

    std::atomic<uint32_t> received{0};
    std::thread client([&]
    {
        SOCKET socket = Connect(server.Port());
        rank::FrameReader reader(rank::MaxPayloadSize);
        std::vector<uint8_t> payload;
        uint8_t buffer[512];
        for (;;)
        {
            int size = recv(socket, reinterpret_cast<char*>(buffer), sizeof(buffer), 0);
            if (size <= 0)
            {
                break;
            }

            reader.Append(buffer, static_cast<size_t>(size));
            while (reader.Next(payload) == rank::FrameReader::Result::Frame)
            {
                received++;
            }
        }

        closesocket(socket);
    });

    CloseReason reason = WaitClosed(server, [&](const NetEvent& event)
    {
        if (event.type == NetEvent::Type::Connected)
        {
            for (uint32_t i = 0; i < Count; i++)
            {
                server.Send(event.session, NumberFrame(i));
            }

            server.Close(event.session);
        }
    });

    server.Stop();
    client.join();
    CHECK(reason == CloseReason::Requested);
    CHECK(received == Count);
}

TEST(Close_뒤에_상대가_닫지_않으면_제한_시간_뒤에_끊는다)
{
    IocpServer::Config config;
    config.idleTimeout = std::chrono::milliseconds(200);
    config.closeTimeout = std::chrono::milliseconds(200);
    IocpServer server(config);
    CHECK(server.Start(0));
    SOCKET client = Connect(server.Port());

    CloseReason reason = WaitClosed(server, [&](const NetEvent& event)
    {
        if (event.type == NetEvent::Type::Connected)
        {
            server.Close(event.session);
        }
    });

    CHECK(reason == CloseReason::Requested);
    Reset(client);
}

TEST(동시_연결_한도를_넘는_연결은_받지_않는다)
{
    IocpServer::Config config;
    config.maxSessions = 3;
    IocpServer server(config);
    CHECK(server.Start(0));

    std::vector<SOCKET> clients;
    for (int i = 0; i < 5; i++)
    {
        clients.push_back(Connect(server.Port()));
    }

    // 한도를 넘은 연결은 서버가 바로 닫으므로 recv가 기다리지 않고 끝남
    int refused = 0;
    int connected = 0;
    CHECK(Pump(server, [&](const NetEvent& event) { connected += event.type == NetEvent::Type::Connected ? 1 : 0; },
        [&] { return connected == 3; }));
    for (SOCKET client : clients)
    {
        DWORD timeout = 300;
        setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof(timeout));
        char byte;
        int result = recv(client, &byte, 1, 0);
        refused += result == 0 || WSAGetLastError() != WSAETIMEDOUT ? 1 : 0;
    }

    CHECK(refused == 2);
    CHECK(server.ConnectionCount() == 3);
    for (SOCKET client : clients)
    {
        Reset(client);
    }
}
