// 매칭 서버 테스트 - 메시지 형식, 매치 상대 찾기, 상태 이동, 저장, 실제 소켓으로 여러 명 동시 접속과 대전

#include <atomic>
#include <cstdio>
#include <fstream>
#include <functional>
#include <algorithm>
#include <iterator>
#include <map>
#include <memory>
#include <random>
#include <thread>

#include "../third_party/sqlite/sqlite3.h"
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

    // 결과가 숫자 하나인 SQL을 실행함 (실패하면 -1)
    int64_t Query(const std::string& path, const char* sql)
    {
        sqlite3* database = nullptr;
        sqlite3_stmt* statement = nullptr;
        int64_t value = -1;
        if (sqlite3_open(path.c_str(), &database) == SQLITE_OK
            && sqlite3_prepare_v2(database, sql, -1, &statement, nullptr) == SQLITE_OK
            && sqlite3_step(statement) == SQLITE_ROW)
        {
            value = sqlite3_column_int64(statement, 0);
        }

        sqlite3_finalize(statement);
        sqlite3_close(database);
        return value;
    }

    // Lobby가 내보낸 일을 모아 두는 가짜 통신과 저장소
    struct FakeLobby
    {
        std::map<SessionId, std::vector<std::vector<uint8_t>>> sent;
        std::vector<SessionId> closed;
        std::vector<SessionId> loginRequests;
        std::vector<uint64_t> saves;
        std::vector<Outcome> outcomes;  // 저장한 대전에서 첫 번째 사람의 결과
        Clock::time_point now = Clock::now();
        Lobby lobby;

        FakeLobby()
            : lobby({
                [this](SessionId session, const std::vector<uint8_t>& payload) { sent[session].push_back(payload); },
                [this](SessionId session) { closed.push_back(session); },
                [this](SessionId session, const Login&) { loginRequests.push_back(session); },
                [this](const MatchRecord& record)
                {
                    saves.push_back(record.matchId);
                    outcomes.push_back(record.sides[0].outcome);
                }}, 1, MatchTimes{}, DefaultTiers)
        {
        }

        void Send(SessionId session, MessageType type) { lobby.OnMessage(session, Encode(type), now); }

        void Queue(SessionId session, MatchMode mode = MatchMode::Classic) { lobby.OnMessage(session, EncodeQueueJoin(mode), now); }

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
            account.rp = {1000, 1000};
            lobby.OnLoginResult(session, LoginStatus::Ok, account, now);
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

    // 로그인한 두 사람을 매칭함
    void EnterMatch(FakeLobby& fake)
    {
        for (SessionId session : {1, 2})
        {
            fake.Enter(session, static_cast<int64_t>(session));
            fake.Queue(session);
        }

        fake.lobby.Update(fake.now);
        for (SessionId session : {1, 2})
        {
            fake.lobby.OnMessage(session, EncodeMatchResume({1, 0}), fake.now);
        }
    }

    // 테스트용 블로킹 클라이언트 (기다리는 메시지가 아니거나 3초 안에 안 오면 실패)
    struct Client
    {
        SOCKET socket = INVALID_SOCKET;
        rank::FrameReader reader{MaxPayloadSize};
        LoginResult account;
        uint64_t matchId = 0;  // 로그인했을 때 이어서 할 대전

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

        // type 메시지가 올 때까지 다른 메시지는 건너뜀
        bool ReceiveUntil(MessageType type, std::vector<uint8_t>& payload)
        {
            while (Receive(payload))
            {
                if (payload[1] == static_cast<uint8_t>(type))
                {
                    return true;
                }
            }

            return false;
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
            matchId = result.matchId;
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
    // 끊긴 대전은 times.reconnect 뒤에 끝나므로, 쓰는 테스트는 그 시간을 줄여야 함
    bool Emptied(MatchServer& server)
    {
        Clock::time_point deadline = Clock::now() + seconds(3);
        while (server.State().PlayerCount() + server.State().RoomCount() > 0 && Clock::now() < deadline)
        {
            server.Poll(5);
        }

        return server.State().PlayerCount() == 0 && server.State().QueueCount() == 0 && server.State().RoomCount() == 0;
    }
}

// ---------- 메시지 형식 ----------

TEST(대전_메시지는_고정_바이트열과_같다)
{
    CHECK(Hex(EncodeLogin({"v7", false, {}})) == "0301" "027637" "00");

    LoginResult result;
    result.name = "Ace1";
    result.ratings = {{{1000, Tier::SilverII}, {1110, Tier::GoldIII}}};
    result.hasToken = true;
    result.token.fill(0xAB);
    std::string token;
    for (size_t i = 0; i < TokenSize; i++)
    {
        token += "ab";
    }

    CHECK(Hex(EncodeLoginResult(result)) == "0302" "00" "0441636531" "000003e8" "04" "00000456" "06" "0000000000000000" "20" + token);
    CHECK(Hex(EncodeQueueJoin(MatchMode::HouseRules)) == "0303" "01");
    CHECK(Hex(EncodeMatchFound({0x0102030405060708, MatchMode::HouseRules, "Ace1", {1000, Tier::SilverII}}))
        == "0306" "0102030405060708" "01" "0441636531" "000003e8" "04");
    CHECK(Hex(EncodeHouseOffer({2, 10000, {{5, 96, 0}, 0x01020304}})) == "0317" "02" "00002710" "056000" "01020304");
    CHECK(Hex(EncodeHousePick({2, 1})) == "0318" "02" "01");
    CHECK(Hex(EncodeHouseReveal({2, 1, NoCard})) == "0319" "02" "01" "ff");
    CHECK(Hex(EncodeMatchResult({1, Outcome::Win, EndReason::Damage, 1090, 1114, Tier::SilverI, Tier::GoldIII}))
        == "0308" "0000000000000001" "01" "01" "00000442" "0000045a" "05" "06");

    Deal deal{0, 1, 2, 3, 4, 5, 6, 7, 8, 51};
    WaveStart wave{3, 30000, 60000, deal};
    const std::string waveHex = "03" "00007530" "0000ea60" "00010203040506070833";
    CHECK(Hex(EncodeWaveStart(wave)) == "030b" + waveHex);

    HandMessage hand{3, {{4, 0}, 2}, HandCategory::Flush};
    CHECK(Hex(EncodeHandConfirm(hand)) == "030c" "03" "020400" "02" "05");
    CHECK(Hex(EncodeHandConfirmed({true, hand})) == "030d" "01" "03" "020400" "02" "05");
    CHECK(Hex(EncodeHandReveal({3, {}, HandCategory::HighCard})) == "030e" "03" "00" "ff" "00");
    BoardAction action{3, 258, 600, ActionType::Merge, 14, 2};
    CHECK(Hex(EncodeBoardAction(action)) == "030f" "03" "0102" "0258" "05" "0e" "02");
    CHECK(Hex(EncodeOpponentAction(action)) == "0310" "03" "0102" "0258" "05" "0e" "02");
    CHECK(Hex(EncodeReady(3)) == "0311" "03");
    CHECK(Hex(EncodeCombatStart(3)) == "0312" "03");
    CHECK(Hex(EncodeWaveResult({3, 7, 30000})) == "0313" "03" "0007" "00007530");
    CHECK(Hex(EncodeOpponentState({20, true, false, true, true, 7, 30000})) == "0314" "14" "01" "00" "01" "01" "00000007" "00007530");
    CHECK(Hex(EncodeMatchResume({1, 9})) == "0315" "0000000000000001" "0009");

    MatchState state;
    state.matchId = 1;
    state.phase = MatchPhase::Fighting;
    state.phaseMs = 1000;
    state.life = 20;
    state.nextSequence = 9;
    state.confirmed = true;
    state.ready = true;
    state.wave = wave;
    state.turns = {{5, NoCard, 0x01020304}};
    CHECK(Hex(EncodeMatchState(state)) == "0316" "0000000000000001" "01" "000003e8" "14" "0009" "01" "01" "00" + waveHex + "00" "01" "05ff01020304");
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

// ---------- 매치 상대 찾기 ----------

TEST(RP_허용_범위는_5초마다_100씩_넓어진다)
{
    Matchmaker matchmaker;
    Clock::time_point start = Clock::now();
    matchmaker.Join(1, Ruleset, MatchMode::Classic, 1000, start);
    matchmaker.Join(2, Ruleset, MatchMode::Classic, 1250, start);
    CHECK(matchmaker.TakePairs(start).empty());
    CHECK(matchmaker.TakePairs(start + std::chrono::milliseconds(9999)).empty());

    std::vector<Matchmaker::Pair> pairs = matchmaker.TakePairs(start + seconds(10));
    CHECK(pairs.size() == 1 && pairs[0] == Matchmaker::Pair(1, 2));
    CHECK(matchmaker.Count() == 0);

    // 방금 들어온 사람도 오래 기다린 사람의 범위로 만남
    matchmaker.Join(3, Ruleset, MatchMode::Classic, 1400, start);
    matchmaker.Join(4, Ruleset, MatchMode::Classic, 1000, start + seconds(15));
    CHECK(matchmaker.TakePairs(start + seconds(15)).size() == 1);
}

TEST(오래_기다린_사람부터_같은_규칙끼리만_만난다)
{
    Matchmaker matchmaker;
    Clock::time_point now = Clock::now();
    matchmaker.Join(1, "hand-loop-v6", MatchMode::Classic, 1000, now);
    matchmaker.Join(2, Ruleset, MatchMode::Classic, 1000, now);
    matchmaker.Join(3, Ruleset, MatchMode::Classic, 1090, now);
    matchmaker.Join(4, Ruleset, MatchMode::Classic, 1000, now);

    // RP가 같은 4번보다 먼저 온 3번과 만남
    std::vector<Matchmaker::Pair> pairs = matchmaker.TakePairs(now);
    CHECK(pairs.size() == 1 && pairs[0] == Matchmaker::Pair(2, 3));
    CHECK(matchmaker.Count() == 2);

    // 하우스 룰은 하우스 룰끼리만 만남
    matchmaker.Join(5, Ruleset, MatchMode::HouseRules, 1000, now);
    CHECK(matchmaker.TakePairs(now + seconds(60)).empty());
    matchmaker.Join(6, Ruleset, MatchMode::HouseRules, 1000, now);
    pairs = matchmaker.TakePairs(now);
    CHECK(pairs.size() == 1 && pairs[0] == Matchmaker::Pair(5, 6));
    CHECK(matchmaker.Leave(4));
    CHECK(matchmaker.Leave(4) == false);
}

// ---------- 상태 이동 ----------

TEST(대전이_끝나면_저장한_뒤에_결과를_알리고_방을_없앤다)
{
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Queue(1);
    fake.Queue(1);  // 두 번 눌러도 한 번만 들어감
    CHECK(fake.lobby.QueueCount() == 1);
    fake.Queue(2);
    fake.lobby.Update(fake.now);

    MatchFound first, second;
    CHECK(DecodeMatchFound(fake.sent[1].at(1), first));
    CHECK(DecodeMatchFound(fake.sent[2].at(1), second));
    CHECK(first.matchId == second.matchId);
    fake.lobby.OnMessage(1, EncodeMatchResume({first.matchId, 0}), fake.now);
    fake.lobby.OnMessage(2, EncodeMatchResume({first.matchId, 0}), fake.now);
    CHECK(first.opponentName == "Ace0002" && second.opponentName == "Ace0001");
    CHECK(fake.Count(1, MessageType::WaveStart) == 1 && fake.Count(2, MessageType::WaveStart) == 1);

    // 둘이 동시에 항복하면 먼저 도착한 쪽이 지고, 저장은 한 번만 맡김
    fake.Send(1, MessageType::Surrender);
    fake.Send(2, MessageType::Surrender);
    fake.lobby.Update(fake.now);
    fake.lobby.Update(fake.now);
    CHECK(fake.saves == std::vector<uint64_t>{first.matchId});
    CHECK(fake.Count(1, MessageType::MatchResult) == 0);
    CHECK(fake.lobby.RoomCount() == 1);

    fake.lobby.OnMatchSaved(first.matchId, true, {{{1000, 890}, {1000, 1110}}});
    MatchResult lost, won;
    CHECK(DecodeMatchResult(fake.sent[1].back(), lost) && lost.outcome == Outcome::Lose);
    CHECK(DecodeMatchResult(fake.sent[2].back(), won) && won.outcome == Outcome::Win && won.reason == EndReason::Surrender);
    CHECK(lost.rpBefore == 1000 && lost.rpAfter == 890 && lost.tierBefore == Tier::SilverII && lost.tierAfter == Tier::BronzeI);
    CHECK(won.rpAfter == 1110 && won.tierAfter == Tier::GoldIII);
    CHECK(fake.lobby.RoomCount() == 0);

    // 늦게 도착한 대전 메시지는 무시하고, 바로 다시 대기할 수 있음
    fake.lobby.OnMessage(1, EncodeReady(1), fake.now);
    fake.Queue(1);
    CHECK(fake.closed.empty());
    CHECK(fake.lobby.QueueCount() == 1);

    // 다음 상대에게는 바뀐 RP를 보여 주고, 바뀐 RP로 매치 상대를 찾음 (차이 220은 바로 매칭되지 않음)
    fake.Queue(2);
    fake.lobby.Update(fake.now);
    CHECK(fake.lobby.RoomCount() == 0);
    fake.now += seconds(10);
    size_t before = fake.sent[1].size();
    fake.lobby.Update(fake.now);
    CHECK(DecodeMatchFound(fake.sent[1].at(before), first) && first.opponent.rp == 1110);
}

TEST(매칭되는_순간_끊겨_대전을_받지_못했으면_무효다)
{
    // 1은 MatchFound를 받지 못하고 다시 접속해, 기억하지 못하는 대전을 항복함
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Queue(1);
    fake.Queue(2);
    fake.lobby.Update(fake.now);
    fake.lobby.OnMessage(2, EncodeMatchResume({1, 0}), fake.now);
    fake.lobby.OnClosed(1, fake.now);
    fake.Enter(3, 1);
    fake.Send(3, MessageType::Surrender);
    fake.lobby.Update(fake.now);
    CHECK(fake.outcomes == std::vector<Outcome>{Outcome::Void});
}

TEST(결과를_저장하지_못하면_무효로_알린다)
{
    FakeLobby fake;
    EnterMatch(fake);
    fake.Send(1, MessageType::Surrender);
    fake.lobby.Update(fake.now);
    fake.lobby.OnMatchSaved(fake.saves.at(0), false, {{{1000, 976}, {1000, 1024}}});
    for (SessionId session : {1, 2})
    {
        MatchResult result;
        CHECK(DecodeMatchResult(fake.sent[session].back(), result));
        CHECK(result.outcome == Outcome::Void && result.reason == EndReason::ServerError);
        CHECK(result.rpBefore == 1000 && result.rpAfter == 1000);
    }
}

TEST(대전_중에_끊겨도_같은_계정으로_돌아와_이어서_한다)
{
    FakeLobby fake;
    EnterMatch(fake);
    fake.lobby.OnClosed(1, fake.now);
    CHECK(fake.lobby.RoomCount() == 1);

    fake.Enter(3, 1);
    LoginResult login;
    CHECK(DecodeLoginResult(fake.sent[3].back(), login) && login.matchId == 1);

    // MatchResume을 보내기 전에는 대전 메시지를 주고받지 않음, 대기열에도 들어갈 수 없음
    fake.lobby.OnMessage(3, EncodeReady(1), fake.now);
    fake.Queue(3);
    CHECK(fake.sent[3].size() == 1 && fake.lobby.QueueCount() == 0);
    fake.lobby.OnMessage(3, EncodeMatchResume({1, 0}), fake.now);
    CHECK(fake.Count(3, MessageType::MatchState) == 1);

    // 돌아왔으므로 30초가 지나도 끝나지 않음
    fake.now += seconds(31);
    fake.lobby.Update(fake.now);
    CHECK(fake.saves.empty());

    // 대전을 기억하지 못하는 클라이언트는 이어 받지 않고 바로 항복할 수 있음
    fake.lobby.OnClosed(3, fake.now);
    fake.Enter(4, 1);
    fake.Send(4, MessageType::Surrender);
    fake.lobby.Update(fake.now);
    fake.lobby.OnMatchSaved(1, true, {});
    MatchResult result;
    CHECK(DecodeMatchResult(fake.sent[4].back(), result) && result.outcome == Outcome::Lose);
}

TEST(취소는_매칭되기_전에만_받아들인다)
{
    FakeLobby fake;
    fake.Enter(1, 1);
    fake.Enter(2, 2);
    fake.Queue(1);
    fake.Queue(2);
    fake.Send(1, MessageType::QueueLeave);
    fake.lobby.Update(fake.now);
    CHECK(fake.Count(1, MessageType::QueueLeft) == 1);
    CHECK(fake.lobby.RoomCount() == 0);

    // 매칭된 뒤 도착한 취소는 답하지 않음, 이미 보낸 MatchFound가 답이 됨
    fake.Queue(1);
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
    fake.Queue(1);
    fake.Queue(2);
    fake.lobby.Update(fake.now);

    fake.Enter(3, 1);
    LoginResult kicked;
    CHECK(DecodeLoginResult(fake.sent[1].back(), kicked) && kicked.status == LoginStatus::LoggedInElsewhere);
    CHECK(fake.closed == std::vector<SessionId>{1});
    CHECK(fake.lobby.RoomCount() == 1);

    // 내보낸 연결의 늦은 메시지와 끊김 알림이 새 연결을 건드리지 않음
    fake.Queue(1);
    fake.lobby.OnMessage(3, EncodeMatchResume({1, 0}), fake.now);
    fake.lobby.OnClosed(1, fake.now);
    fake.now += seconds(31);
    fake.lobby.Update(fake.now);
    CHECK(fake.lobby.PlayerCount() == 2);
    CHECK(fake.saves.empty());
}

TEST(로그인하지_않았거나_잘못된_메시지는_끊는다)
{
    FakeLobby fake;
    fake.lobby.OnConnected(1);
    fake.Queue(1);

    fake.Enter(2, 2);
    fake.lobby.OnMessage(2, EncodeLogin({Ruleset, false, {}}), fake.now);

    fake.Enter(3, 3);
    fake.lobby.OnMessage(3, {ProtocolVersion, 99}, fake.now);
    fake.Enter(6, 6);
    fake.Queue(6, static_cast<MatchMode>(2));
    CHECK((fake.closed == std::vector<SessionId>{1, 2, 3, 6}));
    CHECK(fake.loginRequests.size() == 3);

    // 저장소가 처리하는 동안 끊긴 사람은 결과가 와도 들어오지 않음
    fake.StartLogin(4);
    fake.lobby.OnClosed(4, fake.now);
    fake.FinishLogin(4, 4);
    CHECK(fake.lobby.PlayerCount() == 0);

    // 다른 규칙 버전은 이유를 알리고 끊음
    fake.lobby.OnConnected(5);
    fake.lobby.OnMessage(5, EncodeLogin({"hand-loop-v6", false, {}}), fake.now);
    LoginResult result;
    CHECK(DecodeLoginResult(fake.sent[5].back(), result) && result.status == LoginStatus::UnsupportedRuleset);
    CHECK(fake.closed.back() == 5);
}

// ---------- 계정 저장 ----------

TEST(계정은_다시_열어도_토큰으로_찾고_토큰은_파일에_남지_않는다)
{
    TempDatabase file("match_test_account.db");
    Account created;
    {
        Storage store;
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
        Storage store;
        CHECK(store.Open(file.path));
        Account found;
        CHECK(store.Find(created.token, found));
        CHECK(found.id == created.id && found.name == created.name && found.rp[0] == 1000 && found.rp[1] == 1000);
    }

    std::ifstream input(file.path, std::ios::binary);
    std::string bytes((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
    CHECK(bytes.find(created.name) != std::string::npos);
    CHECK(bytes.find(std::string(created.token.begin(), created.token.end())) == std::string::npos);
}

TEST(RP는_결과와_상대에_따라_바뀐다)
{
    CHECK(UpdateRp(1000, 10, 1000, Outcome::Win) == 1012 && UpdateRp(1000, 10, 1000, Outcome::Lose) == 988);
    CHECK(UpdateRp(1000, 9, 1000, Outcome::Win) == 1024);
    CHECK(UpdateRp(1000, 10, 1000, Outcome::Draw) == 1000);
    CHECK(UpdateRp(1000, 10, 1400, Outcome::Win) == 1022 && UpdateRp(1400, 10, 1000, Outcome::Win) == 1402);
    CHECK(UpdateRp(5, 10, 5, Outcome::Lose) == 0);
    CHECK(UpdateRp(1000, 0, 1000, Outcome::Void) == 1000);
    CHECK(TierOf(899, DefaultTiers) == Tier::BronzeI && TierOf(900, DefaultTiers) == Tier::SilverIII);
    constexpr uint32_t starts[] = {0, 767, 834, 900, 967, 1034, 1100, 1167, 1234, 1300, 1367, 1434, 1500, 1567, 1634, 1700};
    for (int i = 1; i < 16; ++i)
    {
        CHECK(TierOf(starts[i] - 1, DefaultTiers) == static_cast<Tier>(i - 1));
        CHECK(TierOf(starts[i], DefaultTiers) == static_cast<Tier>(i));
    }
    CHECK(TierOf(1000, DefaultTiers) == Tier::SilverII);
    CHECK(TierOf(UINT32_MAX, DefaultTiers) == Tier::Royal);
    CHECK(TierOf(1950, {900, 1050, 1350, 1650}) == Tier::Royal);
    CHECK(TierOf(1200, {900, 1050, 1350, 1650}) == Tier::GoldII);
}

TEST(대전_기록과_RP는_한_번만_함께_저장된다)
{
    TempDatabase file("match_test_record.db");
    MatchRecord record;
    record.matchId = 7;
    record.reason = EndReason::Life;
    {
        // RP를 넣기 전 버전이 만든 파일도 열 수 있어야 함
        sqlite3* old = nullptr;
        CHECK(sqlite3_open(file.path.c_str(), &old) == SQLITE_OK);
        CHECK(sqlite3_exec(old, "CREATE TABLE matches (id INTEGER PRIMARY KEY, ruleset TEXT NOT NULL,"
            "account0 INTEGER NOT NULL, account1 INTEGER NOT NULL, winner INTEGER, reason INTEGER NOT NULL,"
            "ended_at INTEGER NOT NULL, deals BLOB NOT NULL); INSERT INTO matches VALUES (3, 'v7', 1, 2, 1, 0, 0, '')",
            nullptr, nullptr, nullptr) == SQLITE_OK);
        sqlite3_close(old);
    }

    record.sides[0].accountId = 1;
    record.sides[0].outcome = Outcome::Win;
    record.sides[1].accountId = 2;
    record.sides[1].outcome = Outcome::Lose;
    record.sides[1].deals.resize(2);
    record.sides[0].deals = {Deal{51}, Deal{}};
    for (MatchRecord::Side& side : record.sides)
    {
        side.waves.push_back({{false, {1, {{3}, NoSlot}, HandCategory::OnePair}}, {1, 0, 9000}, 20});
        side.waves.push_back({{true, {2, {}, HandCategory::HighCard}}, {2, 5, 28000}, 15});
        side.actions.push_back({1, 0, 0, ActionType::Place, 4, 0});
    }

    {
        Storage store;
        CHECK(store.Open(file.path));
        Account first, second;
        std::array<RpChange, 2> changes;
        CHECK(store.Begin() && store.Create(first) && store.Create(second));
        CHECK(store.SaveMatch(record, changes) && store.Commit());
        CHECK(changes[0].after == 1024 && changes[1].after == 976);

        // 같은 번호는 거절되고 처음 기록과 RP가 그대로 남음
        CHECK(store.Begin() && store.SaveMatch(record, changes) == false);
        store.Rollback();

        // 무효는 기록만 남고 RP와 판 수는 그대로임
        record.matchId = 8;
        record.sides[0].outcome = record.sides[1].outcome = Outcome::Void;
        CHECK(store.Begin() && store.SaveMatch(record, changes) && store.Commit());

        // 하우스 룰은 하우스 룰 RP만 바꾸고, 연습 대전이면 아무 RP도 바꾸지 않음
        record.mode = MatchMode::HouseRules;
        record.matchId = 10;
        record.sides[0].outcome = Outcome::Lose;
        record.sides[1].outcome = Outcome::Win;
        record.offers = {{{5, 96, 0}, 0x01020304}};
        record.sides[0].waves[1].card = 96;
        CHECK(store.Begin() && store.SaveMatch(record, changes) && store.Commit());
        CHECK(changes[0].before == 1000 && changes[0].after == 976);
        record.matchId = 11;
        record.ranked = false;
        CHECK(store.Begin() && store.SaveMatch(record, changes) && store.Commit());
        CHECK(changes[0].before == 976 && changes[0].after == 976);
        record.mode = MatchMode::Classic;
        record.ranked = true;

        // 커밋하기 전에 꺼지면 RP도 기록도 남지 않음
        record.matchId = 9;
        record.sides[0].outcome = Outcome::Win;
        record.sides[1].outcome = Outcome::Lose;
        CHECK(store.Begin() && store.SaveMatch(record, changes));
    }

    // 1024와 976, 판 수는 한 번씩
    CHECK(Query(file.path, "SELECT count(*) FROM accounts WHERE games = 1 AND rp = 1000 + (CASE id WHEN 1 THEN 24 ELSE -24 END)") == 2);
    CHECK(Query(file.path, "SELECT count(*) FROM matches WHERE rp0_after = 1024 AND rp1_after = 976") == 2);
    CHECK(Query(file.path, "SELECT count(*) FROM matches") == 5);
    CHECK(Query(file.path, "SELECT count(*) FROM matches WHERE mode = 0 AND offers IS NULL") == 3);
    CHECK(Query(file.path, "SELECT count(*) FROM accounts WHERE house_games = 1 AND house_rp = 1000 - (CASE id WHEN 1 THEN 24 ELSE -24 END)") == 2);
    CHECK(Query(file.path, "SELECT count(*) FROM matches WHERE mode = 1 AND hex(offers) = '05600001020304'") == 2);
    CHECK(Query(file.path, "SELECT card FROM match_waves WHERE match_id = 10 AND card IS NOT NULL") == 96);

    CHECK(Query(file.path, "SELECT winner FROM matches WHERE id = 7") == 1);
    CHECK(Query(file.path, "SELECT length(deals) + length(deals1) FROM matches WHERE id = 7") == 40);
    CHECK(Query(file.path, "SELECT hex(deals) LIKE '33%' AND deals != deals1 FROM matches WHERE id = 7") == 1);
    CHECK(Query(file.path, "SELECT count(*) FROM match_waves WHERE match_id = 7") == 4);
    CHECK(Query(file.path, "SELECT combat_ms FROM match_waves WHERE account_id = 2 AND wave = 2") == 28000);
    CHECK(Query(file.path, "SELECT from_slot FROM match_actions WHERE account_id = 1 AND sequence = 0") == 4);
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

TEST(동시에_1000명이_대기하면_모두_한_번씩_매칭된다)
{
    constexpr int Threads = 8;
    constexpr int PerThread = 125;

    TempDatabase file("match_test_1000.db");
    MatchServer server;
    server.times.reconnect = Milliseconds(100);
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
        each([&](int i) { return clients[i].Send(EncodeQueueJoin(MatchMode::Classic)); });
        each([&](int i) { return clients[i].Receive(payload) && DecodeMatchFound(payload, found[i]); });

        // 두 번 매칭됐다면 Pong보다 먼저 MatchFound가 또 옴
        each([&](int i) { return clients[i].Send(Encode(MessageType::Ping)); });
        each([&](int i)
        {
            while (clients[i].Receive(payload) && payload[1] != static_cast<uint8_t>(MessageType::MatchFound))
            {
                if (payload == Encode(MessageType::Pong))
                {
                    return true;
                }
            }

            return false;
        });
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
    server.times.reconnect = Milliseconds(100);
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

            // 답을 받지 않고 끊은 사이 매칭됐으면 그 대전부터 끝냄
            if (connected == false && client.matchId != 0
                && (client.Send(Encode(MessageType::Surrender)) == false
                    || client.ReceiveUntil(MessageType::MatchResult, payload) == false))
            {
                failures++;
                return;
            }

            // 대기 직후 취소 - 취소가 매칭보다 먼저인지는 그때그때 다름
            connected = true;
            client.Send(EncodeQueueJoin(MatchMode::Classic));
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

            MatchResult result;
            if (DecodeMatchFound(payload, found) == false
                || client.Send(Encode(MessageType::Surrender)) == false
                || client.ReceiveUntil(MessageType::MatchResult, payload) == false
                || DecodeMatchResult(payload, result) == false
                || result.matchId != found.matchId)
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

namespace
{
    // 서버와 대전 한 판을 끝까지 하는 봇, 아무 때나 끊었다가 돌아옴
    struct Bot
    {
        Client client;
        MatchMode mode = MatchMode::Classic;
        std::mt19937 random;
        uint64_t matchId = 0;
        MatchResult result;
        bool finished = false;
        int reconnects = 0;
        std::string error;

        WaveStart wave;
        int revealedWave = 0;
        std::vector<BoardAction> sent;
        std::vector<BoardAction> received;

        // 하우스 룰 - 고른 카드와 라이프를 서버와 따로 셈
        HouseOfferMessage offer;
        uint8_t slot = NoCard;
        HousePicks picks;
        int turns = 0;
        int life = StartingLife;

        void PickCard()
        {
            do
            {
                slot = static_cast<uint8_t>(random() % OfferSize);
            }
            while (picks.FirstSlot(offer.offer, life) != NoCard && picks.CanPick(offer.offer.cards[slot], life) == false);

            slot = picks.FirstSlot(offer.offer, life) == NoCard ? NoCard : slot;
            client.Send(EncodeHousePick({offer.wave, slot}));
        }

        bool picking = false;  // 다시 접속해 보니 이미 골랐음

        void AddCard(uint8_t card)
        {
            life = picks.Add(card, life);
            turns++;
        }

        void Act(uint16_t tick)
        {
            BoardAction action{wave.wave, static_cast<uint16_t>(sent.size()), tick, ActionType::Move,
                static_cast<uint8_t>(random() % BoardSlots), static_cast<uint8_t>(random() % BoardSlots)};
            sent.push_back(action);
            client.Send(EncodeBoardAction(action));
        }

        void Confirm()
        {
            Act(0);
            HandPlay play;
            for (uint8_t each = 0; each < HandSize; each++)
            {
                if (random() % 2 == 0 && static_cast<int>(play.exchanged.size()) < picks.ExchangeLimit())
                {
                    play.exchanged.push_back(each);
                }
            }

            std::shuffle(play.exchanged.begin(), play.exchanged.end(), random);
            std::array<Card, HandSize> cards;
            ApplyPlay(wave.deal, play, cards);
            client.Send(EncodeHandConfirm({wave.wave, play, CategoryOf(cards)}));
        }

        void Fight()
        {
            Act(30);
            client.Send(EncodeWaveResult({wave.wave, 0, static_cast<uint32_t>(random() % 400)}));
        }

        void Handle(const std::vector<uint8_t>& payload)
        {
            MatchFound found;
            HandMessage hand;
            BoardAction action;
            MatchState state;
            HouseReveal reveal;
            switch (static_cast<MessageType>(payload[1]))
            {
                case MessageType::MatchFound:
                {
                    DecodeMatchFound(payload, found);
                    matchId = found.matchId;
                    error = found.mode == mode ? "" : "다른 규칙으로 매칭됨";
                }
                break;

                case MessageType::HouseOffer:
                {
                    DecodeHouseOffer(payload, offer);
                    if (picking == false)
                    {
                        PickCard();
                    }

                    picking = false;
                }
                break;

                case MessageType::HouseReveal:
                {
                    DecodeHouseReveal(payload, reveal);
                    AddCard(reveal.slot == NoCard ? NoCard : offer.offer.cards[reveal.slot]);
                }
                break;

                case MessageType::WaveStart:
                {
                    DecodeWaveStart(payload, wave);
                    Confirm();
                }
                break;

                case MessageType::HandConfirmed:
                {
                    client.Send(EncodeReady(wave.wave));
                }
                break;

                case MessageType::HandReveal:
                {
                    DecodeHandReveal(payload, hand);
                    revealedWave = hand.wave;
                }
                break;

                case MessageType::OpponentAction:
                {
                    DecodeOpponentAction(payload, action);
                    if (action.sequence != received.size() || (action.wave == wave.wave && revealedWave != wave.wave))
                    {
                        error = "상대 조작의 순서가 어긋나거나 공개 전에 옴";
                    }

                    received.push_back(action);
                }
                break;

                case MessageType::CombatStart:
                {
                    Fight();
                }
                break;

                case MessageType::MatchState:
                {
                    // 서버가 받지 못한 것만 다시 보냄
                    DecodeMatchState(payload, state);
                    wave = state.wave;
                    picking = state.picked;
                    for (size_t i = turns; i < state.turns.size(); i++)
                    {
                        AddCard(state.turns[i].card);
                    }

                    if (life != state.life)
                    {
                        error = "라이프가 서버와 다름";
                    }

                    for (size_t i = state.nextSequence; i < sent.size(); i++)
                    {
                        client.Send(EncodeBoardAction(sent[i]));
                    }

                    if (state.phase == MatchPhase::Preparing && state.confirmed == false)
                    {
                        Confirm();
                    }
                    else if (state.phase == MatchPhase::Fighting && state.hasResult == false)
                    {
                        Fight();
                    }
                }
                break;

                case MessageType::MatchResult:
                {
                    DecodeMatchResult(payload, result);
                    finished = true;
                }
                break;

                default:
                    break;
            }
        }

        void Play(uint16_t port)
        {
            std::vector<uint8_t> payload;
            client.StartLogin(port);
            if (client.FinishLogin() == false)
            {
                error = "로그인 실패";
                return;
            }

            client.Send(EncodeQueueJoin(mode));
            while (finished == false && error.empty())
            {
                if (client.Receive(payload) == false)
                {
                    error = "응답 없음";
                    return;
                }

                Handle(payload);
                if (matchId == 0 || finished || random() % 40 != 0)
                {
                    continue;
                }

                reconnects++;
                client.StartLogin(port);
                if (client.FinishLogin() == false)
                {
                    error = "다시 로그인 실패";
                }
                else if (client.matchId == 0)
                {
                    return;  // 끊긴 사이에 대전이 끝나 결과를 받지 못함
                }
                else
                {
                    client.Send(EncodeMatchResume({matchId, static_cast<uint16_t>(received.size())}));
                }
            }
        }
    };
}

TEST(끊었다_돌아오기를_반복해도_모든_대전이_끝까지_진행된다)
{
    constexpr int Players = 40;

    TempDatabase file("match_test_play.db");
    std::vector<Bot> bots(Players);
    {
        MatchServer server;
        server.times.settle = Milliseconds(10);
        std::string error;
        CHECK(server.Start(0, file.path, error));
        RunClients(server, Players, [&](int index)
        {
            bots[index].random.seed(index);
            bots[index].mode = static_cast<MatchMode>(index % 2);
            bots[index].Play(server.Port());
        });

        CHECK(server.State().RoomCount() == 0);
    }

    std::map<uint64_t, std::vector<const Bot*>> matches;
    int reconnects = 0;
    for (const Bot& bot : bots)
    {
        CHECK(bot.error == "");
        reconnects += bot.reconnects;
        matches[bot.matchId].push_back(&bot);
    }

    CHECK(reconnects > Players);
    CHECK(matches.size() == Players / 2);
    for (const auto& entry : matches)
    {
        CHECK(entry.second.size() == 2);
        const Bot& first = *entry.second[0];
        const Bot& second = *entry.second[1];

        // 규칙을 어기거나 끊겨서가 아니라 15웨이브를 다 치르고 전투 시간(하우스 룰은 남은 라이프도)으로 끝났어야 함
        CHECK(first.mode == second.mode);
        if (first.finished && second.finished)
        {
            CHECK(first.result.reason == second.result.reason);
            CHECK(first.result.reason == EndReason::CombatTime
                || (first.mode == MatchMode::HouseRules && first.result.reason == EndReason::LifeLeft));
            CHECK(static_cast<int>(first.result.outcome) + static_cast<int>(second.result.outcome) == 1
                || (first.result.outcome == Outcome::Draw && second.result.outcome == Outcome::Draw));
        }

        // 받은 상대 조작은 빠지거나 겹치지 않고 상대가 보낸 것과 같음
        for (const auto& pair : {std::make_pair(&first, &second), std::make_pair(&second, &first)})
        {
            CHECK(pair.first->received.size() <= pair.second->sent.size());
            for (size_t i = 0; i < pair.first->received.size(); i++)
            {
                CHECK(EncodeBoardAction(pair.first->received[i]) == EncodeBoardAction(pair.second->sent[i]));
            }
        }
    }

    CHECK(Query(file.path, "SELECT count(*) FROM matches WHERE reason = 2 OR (reason = 7 AND mode = 1)") == Players / 2);

    // 절반은 클래식 RP만, 절반은 하우스 룰 RP만 바뀜
    CHECK(Query(file.path, "SELECT sum(rp) FROM accounts") == Players * StartRp);
    CHECK(Query(file.path, "SELECT sum(house_rp) FROM accounts") == Players * StartRp);
    CHECK(Query(file.path, "SELECT count(*) FROM accounts WHERE games = 1 AND house_games = 0 AND house_rp = 1000") == Players / 2);
    CHECK(Query(file.path, "SELECT count(*) FROM accounts WHERE games = 0 AND house_games = 1 AND rp = 1000") == Players / 2);
    CHECK(Query(file.path, "SELECT count(*) FROM accounts WHERE house_rp <> 1000") > 0);
    CHECK(Query(file.path, "SELECT count(*) FROM matches WHERE mode = 1 AND length(offers) = 14 * 7") == Players / 4);
    CHECK(Query(file.path, "SELECT count(*) FROM match_waves") == Players * WaveCount);
}
