#pragma once

// 테스트 파일들이 함께 쓰는 검사 매크로와 테스트용 클라이언트

#include <cstdint>
#include <stdexcept>
#include <string>
#include <vector>

#include <winsock2.h>
#include <ws2tcpip.h>
#include <mstcpip.h>

#include "FrameReader.h"
#include "Protocol.h"

namespace test
{
    struct TestCase
    {
        const char* name;
        void (*run)();
    };

    inline std::vector<TestCase>& Registry()
    {
        static std::vector<TestCase> tests;
        return tests;
    }

    struct Registrar
    {
        Registrar(const char* name, void (*run)()) { Registry().push_back({name, run}); }
    };

    struct Failure : std::runtime_error
    {
        using std::runtime_error::runtime_error;
    };
}

#define TEST(name) \
    static void name(); \
    static test::Registrar registrar_##name(#name, name); \
    static void name()

#define CHECK(expression) \
    do \
    { \
        if (!(expression)) \
        { \
            throw test::Failure(std::string(__FILE__) + ":" + std::to_string(__LINE__) + " " + #expression); \
        } \
    } while (false)

namespace test
{
    // 테스트용 블로킹 클라이언트 (응답은 최대 3초 기다림)
    inline SOCKET Connect(uint16_t port)
    {
        SOCKET client = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_port = htons(port);
        inet_pton(AF_INET, "127.0.0.1", &address.sin_addr);

        // 닫힌 포트에 접속하면 Windows가 약 2초 동안 다시 시도하므로, 한 번만 시도하게 함
        TCP_INITIAL_RTO_PARAMETERS once{TCP_INITIAL_RTO_UNSPECIFIED_RTT, TCP_INITIAL_RTO_NO_SYN_RETRANSMISSIONS};
        DWORD bytes = 0;
        WSAIoctl(client, SIO_TCP_INITIAL_RTO, &once, sizeof(once), nullptr, 0, &bytes, nullptr, nullptr);
        if (connect(client, reinterpret_cast<sockaddr*>(&address), sizeof(address)) != 0)
        {
            closesocket(client);
            return INVALID_SOCKET;
        }

        DWORD timeout = 3000;
        setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof(timeout));
        return client;
    }

    inline bool SendAll(SOCKET socket, const uint8_t* data, size_t size)
    {
        size_t sent = 0;
        while (sent < size)
        {
            int result = send(socket, reinterpret_cast<const char*>(data + sent), static_cast<int>(size - sent), 0);
            if (result <= 0)
            {
                return false;
            }

            sent += static_cast<size_t>(result);
        }

        return true;
    }

    // 서버 응답 메시지 하나를 끝까지 받음
    // 연결이 끊기거나, 3초 안에 응답이 없거나, 길이가 잘못되면 false
    inline bool ReceiveFrame(SOCKET socket, std::vector<uint8_t>& payload)
    {
        rank::FrameReader reader(rank::MaxPayloadSize);
        uint8_t buffer[256];
        for (;;)
        {
            rank::FrameReader::Result result = reader.Next(payload);
            if (result != rank::FrameReader::Result::NeedMore)
            {
                return result == rank::FrameReader::Result::Frame;
            }

            int received = recv(socket, reinterpret_cast<char*>(buffer), sizeof(buffer), 0);
            if (received <= 0)
            {
                return false;
            }

            reader.Append(buffer, static_cast<size_t>(received));
        }
    }
}
