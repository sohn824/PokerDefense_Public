// 매칭 서버 테스트 - 메시지 형식, 짝 찾기, 상태 이동, 계정 저장, 실제 소켓으로 여러 명 동시 접속

#include <atomic>
#include <cstdio>
#include <fstream>
#include <functional>
#include <iterator>
#include <map>
#include <memory>
#include <random>
#include <thread>

#include "TestSupport.h"
#include "match/MatchServer.h"

using namespace match;
using namespace test;

namespace
{
    using std::chrono::seconds;

    constexpr const char* Ruleset = "hand-loop-v7";

    std::string Hex(const std::vector<uint8_t>& bytes)
    {
        std::string text;
        char part[3];
        for (uint8_t byte : bytes)
        {
            std::snprintf(part, sizeof(part), "%02x", byte);
            text += part;
        }

        return text;
    }

    // 임시 폴더에 빈 DB 경로를 만들고, 끝나면 지움
    struct TempDatabase
    {
        std::string path;

        explicit TempDatabase(const char* name)
        {
            char folder[MAX_PATH];
            GetTempPathA(MAX_PATH, folder);
            path = std::string(folder) + name;
            Delete();
        }

        ~TempDatabase() { Delete(); }

        void Delete() const
        {
            for (const char* suffix : {"", "-wal", "-shm"})
            {
                std::remove((path + suffix).c_str());
            }
        }
    };

    // Lobby가 내보낸 일을 모아 두는 가짜 통신과 저장소
    struct FakeLobby
    {
        std::map<SessionId, std::vector<std::vector<uint8_t>>> sent;
        std::vector<SessionId> closed;
        std::vector<SessionId> loginRequests;
        Clock::time_point now = Clock::now();
        Lobby lobby;

        FakeLobby()
            : lobby({
                [this](SessionId session, const std::vector<uint8_t>& payload) { sent[session].push_back(payload); },
                [this](SessionId session) { closed.push_back(session); },
                [this](SessionId session, const Login&) { loginRequests.push_back(session); }}, 1)
        {
        }

        void Send(SessionId session, MessageType type) { lobby.OnMessage(session, Encode(type), now); }

        void StartLogin(SessionId session)
        {
            lobby.OnConnected(session);
            lobby.OnMessage(session, EncodeLogin({Ruleset, false, {}}), now);
        }

        void FinishLogin(SessionId session, int64_t accountId)
        {
            Account account;
            account.id = accountId;
            account.name = "Ace000" + std::to_string(accountId);
            account.rp = 1000;
            lobby.OnLoginResult(session, LoginStatus::Ok, account);
        }

        void Enter(SessionId session, int64_t accountId)
        {
            StartLogin(session);
            FinishLogin(session, accountId);
        }

        int Count(SessionId session, MessageType type)
        {
            int count = 0;
            for (const std::vector<uint8_t>& payload : sent[session])
            {
                count += payload[1] == static_cast<uint8_t>(type) ? 1 : 0;
            }

            return count;
        }
    };

    // 테스트용 블로킹 클라이언트 (기다리는 메시지가 아니거나 3초 안에 안 오면 실패)
    struct Client
    {
        SOCKET socket = INVALID_SOCKET;
        rank::FrameReader reader{MaxPayloadSize};
        LoginResult account;

        ~Client() { Disconnect(); }

        void Disconnect()
        {
            if (socket != INVALID_SOCKET)
            {
                // 바로 끊음(RST) - 닫은 포트가 몇 분씩 남지 않음
                linger option{1, 0};
                setsockopt(socket, SOL_SOCKET, SO_LINGER, reinterpret_cast<const char*>(&option), sizeof(option));
                closesocket(socket);
                socket = INVALID_SOCKET;
            }
        }

        bool Send(const std::vector<uint8_t>& payload)
        {
            std::vector<uint8_t> frame = rank::MakeFrame(payload);
            return SendAll(socket, frame.data(), frame.size());
        }

        bool Receive(std::vector<uint8_t>& payload)
        {
            uint8_t buffer[512];
            while (reader.Next(payload) != rank::FrameReader::Result::Frame)
            {
                int received = recv(socket, reinterpret_cast<char*>(buffer), sizeof(buffer), 0);
                if (received <= 0)
                {
                    return false;
                }

                reader.Append(buffer, static_cast<size_t>(received));
            }

            return true;
        }

        // 처음이면 새 계정, 두 번째부터는 받아 둔 토큰으로 로그인
        bool StartLogin(uint16_t port)
        {
            Disconnect();
            reader = rank::FrameReader(MaxPayloadSize);
            socket = Connect(port);
            return Send(EncodeLogin({Ruleset, account.hasToken, account.token}));
        }

        bool FinishLogin()
        {
            std::vector<uint8_t> payload;
            LoginResult result;
            if (Receive(payload) == false || DecodeLoginResult(payload, result) == false || result.status != LoginStatus::Ok)
            {
                return false;
            }

            // 토큰은 계정을 만들 때 한 번만 옴
            bool firstTime = account.hasToken == false;
            bool expected = result.hasToken == firstTime && (firstTime || result.name == account.name);
            if (firstTime)
            {
                account = result;
            }

            return expected;
        }
    };

    // work를 스레드 count개에서 돌리고, 모두 끝날 때까지 이 스레드에서 서버를 돌림
    void RunClients(MatchServer& server, int count, const std::function<void(int)>& work)
    {
        std::atomic<int> running{count};
        std::vector<std::thread> threads;
        for (int i = 0; i < count; i++)
        {
            threads.emplace_back([&, i]
            {
                work(i);
                running--;
            });
        }

        while (running > 0)
        {
            server.Poll(5);
        }

        for (std::thread& thread : threads)
        {
            thread.join();
        }
    }

    // 모두 나간 뒤 사람, 대기열, 방이 하나도 남지 않는지 확인 (최대 3초 기다림)
    bool Emptied(MatchServer& server)
    {
        Clock::time_point deadline = Clock::now() + seconds(3);
        while (server.State().PlayerCount() > 0 && Clock::now() < deadline)
        {
            server.Poll(5);
        }

        return server.State().PlayerCount() == 0 && server.State().QueueCount() == 0 && server.State().RoomCount() == 0;
    }
}

// ---------- 메시지 형식 ----------

TEST(대전_메시지는_고정_바이트열과_같다)
{
    CHECK(Hex(EncodeLogin({"v7", false, {}})) == "0101" "027637" "00");

    LoginResult result;
    result.name = "Ace1";
    result.rp = 1000;
    result.hasToken = true;
    result.token.fill(0xAB);
    std::string token;
    for (size_t i = 0; i < TokenSize; i++)
    {
        token += "ab";
    }

    CHECK(Hex(EncodeLoginResult(result)) == "0102" "00" "0441636531" "000003e8" "20" + token);
    CHECK(Hex(EncodeMatchFound({0x0102030405060708, "Ace1", 1000})) == "0106" "0102030405060708" "0441636531" "000003e8");
    CHECK(Hex(EncodeMatchEnded(1)) == "0108" "0000000000000001");
}

TEST(로그인_메시지는_길이가_어긋나면_읽지_않는다)
{
    Login login{Ruleset, true, {}};
    login.token[31] = 7;
    std::vector<uint8_t> payload = EncodeLogin(login);

    Login decoded;
    CHECK(DecodeLogin(payload, decoded));
    CHECK(decoded.ruleset == Ruleset && decoded.hasToken && decoded.token == login.token);

    // 어디서 잘려도, 하나가 남아도 읽지 않음
    for (size_t size = 0; size < payload.size(); size++)
    {
        CHECK(DecodeLogin(std::vector<uint8_t>(payload.begin(), payload.begin() + size), decoded) == false);
    }

    payload.push_back(0);
    CHECK(DecodeLogin(payload, decoded) == false);
    CHECK(DecodeLogin(EncodeLogin({"", false, {}}), decoded) == false);
    CHECK(DecodeLogin(EncodeLogin({std::string(MaxRulesetLength + 1, 'a'), false, {}}), decoded) == false);
}

// ---------- 짝 찾기 ----------

TEST(RP_허용_범위는_5초마다_100씩_넓어진다)
{
    Matchmaker matchmaker;
    Clock::time_point start = Clock::now();
    matchmaker.Join(1, Ruleset, 1000, start);
    matchmaker.Join(2, Ruleset, 1250, start);
    CHECK(matchmaker.TakePairs(start).empty());
    CHECK(matchmaker.TakePairs(start + std::chrono::milliseconds(9999)).empty());

    std::vector<Matchmaker::Pair> pairs = matchmaker.TakePairs(start + seconds(10));
    CHECK(pairs.size() == 1 && pairs[0] == Matchmaker::Pair(1, 2));
    CHECK(matchmaker.Count() == 0);

    // 방금 들어온 사람도 오래 기다린 사람의 범위로 만남
    matchmaker.Join(3, Ruleset, 1400, start);
    matchmaker.Join(4, Ruleset, 1000, start + seconds(15));
    CHECK(matchmaker.TakePairs(start + seconds(15)).size() == 1);
}

TEST(오래_기다린_사람부터_같은_규칙끼리만_만난다)
{
    Matchmaker matchmaker;
    Clock::time_point now = Clock::now();
    matchmaker.Join(1, "hand-loop-v6", 1000, now);
    matchmaker.Join(2, Ruleset, 1000, now);
    matchmaker.Join(3, Ruleset, 1090, now);
    matchmaker.Join(4, Ruleset, 1000, now);

    // RP가 같은 4번보다 먼저 온 3번과 만남
    std::vector<Matchmaker::Pair> pairs = matchmaker.TakePairs(now);
    CHECK(pairs.size() == 1 && pairs[0] == Matchmaker::Pair(2, 3));
    CHECK(matchmaker.Count() == 2);
    CHECK(matchmaker.Leave(4));
    CHECK(matchmaker.Leave(4) == false);
}

// ---------- 상태 이동 ----------

TEST(매칭되면_둘_다_알리고_한쪽이_항복하면_방이_없어진다)
{
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Send(1, MessageType::QueueJoin);
    fake.Send(1, MessageType::QueueJoin);  // 두 번 눌러도 한 번만 들어감
    CHECK(fake.lobby.QueueCount() == 1);
    fake.Send(2, MessageType::QueueJoin);
    fake.lobby.Update(fake.now);

    MatchFound first, second;
    CHECK(DecodeMatchFound(fake.sent[1].back(), first));
    CHECK(DecodeMatchFound(fake.sent[2].back(), second));
    CHECK(first.matchId == second.matchId);
    CHECK(first.opponentName == "Ace0002" && second.opponentName == "Ace0001");
    CHECK(fake.lobby.RoomCount() == 1);

    // 둘이 동시에 항복해도 한 번만 끝나고, 바로 다시 대기할 수 있음
    fake.Send(1, MessageType::Surrender);
    fake.Send(2, MessageType::Surrender);
    CHECK(fake.lobby.RoomCount() == 0);
    CHECK(fake.Count(1, MessageType::MatchEnded) == 1);
    CHECK(fake.Count(2, MessageType::MatchEnded) == 1);
    fake.Send(1, MessageType::QueueJoin);
    CHECK(fake.lobby.QueueCount() == 1);
}

TEST(취소는_매칭되기_전에만_받아들인다)
{
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Send(1, MessageType::QueueJoin);
    fake.Send(2, MessageType::QueueJoin);
    fake.Send(1, MessageType::QueueLeave);
    fake.lobby.Update(fake.now);
    CHECK(fake.Count(1, MessageType::QueueLeft) == 1);
    CHECK(fake.lobby.RoomCount() == 0);

    // 매칭된 뒤 도착한 취소는 답하지 않음, 이미 보낸 MatchFound가 답이 됨
    fake.Send(1, MessageType::QueueJoin);
    fake.lobby.Update(fake.now);
    fake.Send(1, MessageType::QueueLeave);
    CHECK(fake.Count(1, MessageType::QueueLeft) == 1);
    CHECK(fake.Count(1, MessageType::MatchFound) == 1);
    CHECK(fake.lobby.RoomCount() == 1);
}

TEST(같은_계정으로_다시_로그인하면_먼저_있던_연결을_내보낸다)
{
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Send(1, MessageType::QueueJoin);
    fake.Send(2, MessageType::QueueJoin);
    fake.lobby.Update(fake.now);

    fake.Enter(3, 1);
    LoginResult kicked;
    CHECK(DecodeLoginResult(fake.sent[1].back(), kicked) && kicked.status == LoginStatus::LoggedInElsewhere);
    CHECK(fake.closed == std::vector<SessionId>{1});
    CHECK(fake.lobby.RoomCount() == 0);
    CHECK(fake.Count(2, MessageType::MatchEnded) == 1);

    // 내보낸 연결의 늦은 메시지와 끊김 알림이 새 연결을 건드리지 않음
    fake.Send(1, MessageType::QueueJoin);
    fake.lobby.OnClosed(1);
    fake.Send(3, MessageType::QueueJoin);
    CHECK(fake.lobby.PlayerCount() == 2);
    CHECK(fake.lobby.QueueCount() == 1);
}

TEST(로그인하지_않았거나_잘못된_메시지는_끊는다)
{
    FakeLobby fake;
    fake.lobby.OnConnected(1);
    fake.Send(1, MessageType::QueueJoin);

    fake.Enter(2, 2);
    fake.lobby.OnMessage(2, EncodeLogin({Ruleset, false, {}}), fake.now);

    fake.Enter(3, 3);
    fake.lobby.OnMessage(3, {ProtocolVersion, 99}, fake.now);
    CHECK((fake.closed == std::vector<SessionId>{1, 2, 3}));
    CHECK(fake.loginRequests.size() == 2);

    // 저장소가 처리하는 동안 끊긴 사람은 결과가 와도 들어오지 않음
    fake.StartLogin(4);
    fake.lobby.OnClosed(4);
    fake.FinishLogin(4, 4);
    CHECK(fake.lobby.PlayerCount() == 0);
}

// ---------- 계정 저장 ----------

TEST(계정은_다시_열어도_토큰으로_찾고_토큰은_파일에_남지_않는다)
{
    TempDatabase file("match_test_account.db");
    Account created;
    {
        AccountStore store;
        CHECK(store.Open(file.path));
        CHECK(store.Begin() && store.Create(created) && store.Commit());

        // 취소한 계정은 남지 않음
        Account cancelled;
        CHECK(store.Begin() && store.Create(cancelled));
        store.Rollback();
        Account missing;
        CHECK(store.Find(cancelled.token, missing) && missing.id == 0);
    }

    {
        AccountStore store;
        CHECK(store.Open(file.path));
        Account found;
        CHECK(store.Find(created.token, found));
        CHECK(found.id == created.id && found.name == created.name && found.rp == 1000);
    }

    std::ifstream input(file.path, std::ios::binary);
    std::string bytes((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
    CHECK(bytes.find(created.name) != std::string::npos);
    CHECK(bytes.find(std::string(created.token.begin(), created.token.end())) == std::string::npos);
}

// ---------- 실제 소켓 ----------

TEST(서버에_없는_토큰은_알리고_끊는다)
{
    TempDatabase file("match_test_token.db");
    MatchServer server;
    std::string error;
    CHECK(server.Start(0, file.path, error));

    LoginResult result;
    bool closed = false;
    RunClients(server, 1, [&](int)
    {
        Client client;
        client.account.hasToken = true;
        std::vector<uint8_t> payload;
        client.StartLogin(server.Port());
        if (client.Receive(payload))
        {
            DecodeLoginResult(payload, result);
            closed = client.Receive(payload) == false;
        }
    });

    CHECK(result.status == LoginStatus::UnknownToken);
    CHECK(closed);
}

TEST(동시에_1000명이_대기하면_모두_한_번씩_짝지어진다)
{
    constexpr int Threads = 8;
    constexpr int PerThread = 125;

    TempDatabase file("match_test_1000.db");
    MatchServer server;
    std::string error;
    CHECK(server.Start(0, file.path, error));

    std::vector<Client> clients(Threads * PerThread);
    std::vector<MatchFound> found(clients.size());
    std::atomic<int> failures{0};
    RunClients(server, Threads, [&](int thread)
    {
        // 서버에 최대한 몰리도록 단계마다 모두 보낸 뒤에 답을 받음
        auto each = [&](const std::function<bool(int)>& step)
        {
            for (int i = thread * PerThread; i < (thread + 1) * PerThread; i++)
            {
                failures += step(i) ? 0 : 1;
            }
        };

        std::vector<uint8_t> payload;
        each([&](int i) { return clients[i].StartLogin(server.Port()); });
        each([&](int i) { return clients[i].FinishLogin(); });
        each([&](int i) { return clients[i].Send(Encode(MessageType::QueueJoin)); });
        each([&](int i) { return clients[i].Receive(payload) && DecodeMatchFound(payload, found[i]); });

        // 두 번 매칭됐다면 Pong보다 먼저 MatchFound가 옴
        each([&](int i) { return clients[i].Send(Encode(MessageType::Ping)); });
        each([&](int i) { return clients[i].Receive(payload) && payload == Encode(MessageType::Pong); });
    });

    CHECK(failures == 0);
    CHECK(server.State().RoomCount() == clients.size() / 2);
    CHECK(server.State().QueueCount() == 0);

    // 대전마다 정확히 두 명이고, 서로의 이름을 받았는지 확인
    std::map<uint64_t, std::vector<int>> matches;
    for (int i = 0; i < static_cast<int>(clients.size()); i++)
    {
        matches[found[i].matchId].push_back(i);
    }

    CHECK(matches.size() == clients.size() / 2);
    for (const auto& entry : matches)
    {
        const std::vector<int>& members = entry.second;
        CHECK(members.size() == 2);
        CHECK(found[members[0]].opponentName == clients[members[1]].account.name);
        CHECK(found[members[1]].opponentName == clients[members[0]].account.name);
    }

    clients.clear();
    CHECK(Emptied(server));
}

TEST(취소와_매칭과_끊김이_겹쳐도_유령_방이_남지_않는다)
{
    constexpr int Clients = 16;
    constexpr int Rounds = 400;

    TempDatabase file("match_test_cancel.db");
    MatchServer server;
    std::string error;
    CHECK(server.Start(0, file.path, error));

    std::atomic<int> failures{0};
    std::atomic<int> cancelled{0};
    std::atomic<int> matched{0};
    RunClients(server, Clients, [&](int index)
    {
        std::mt19937 random(index);
        Client client;
        std::vector<uint8_t> payload;
        bool connected = false;
        for (int round = 0; round < Rounds; round++)
        {
            if (connected == false && (client.StartLogin(server.Port()) == false || client.FinishLogin() == false))
            {
                failures++;
                return;
            }

            // 대기 직후 취소 - 취소가 매칭보다 먼저인지는 그때그때 다름
            connected = true;
            client.Send(Encode(MessageType::QueueJoin));
            if (random() % 2 == 0)
            {
                std::this_thread::sleep_for(std::chrono::microseconds(100));
            }

            client.Send(Encode(MessageType::QueueLeave));
            if (random() % 10 == 0)
            {
                // 답을 받지 않고 끊은 뒤 같은 계정으로 바로 돌아옴
                connected = false;
                continue;
            }

            // 답은 반드시 취소됨과 매칭됨 중 하나
            MatchFound found;
            if (client.Receive(payload) == false)
            {
                failures++;
                return;
            }

            if (payload == Encode(MessageType::QueueLeft))
            {
                cancelled++;
                continue;
            }

            uint64_t ended = 0;
            if (DecodeMatchFound(payload, found) == false
                || client.Send(Encode(MessageType::Surrender)) == false
                || client.Receive(payload) == false
                || DecodeMatchEnded(payload, ended) == false
                || ended != found.matchId)
            {
                failures++;
                return;
            }

            matched++;
        }
    });

    CHECK(failures == 0);
    CHECK(Emptied(server));

    // 두 경우가 모두 충분히 일어났어야 의미가 있는 테스트
    CHECK(cancelled > 100);
    CHECK(matched > 100);
}
