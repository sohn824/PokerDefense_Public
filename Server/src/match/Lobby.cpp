#include "Lobby.h"

namespace match
{
    Lobby::Lobby(Output output, uint64_t firstMatchId)
        : output(std::move(output)), nextMatchId(firstMatchId)
    {
    }

    void Lobby::OnConnected(SessionId session)
    {
        players[session] = Player{};
    }

    void Lobby::OnMessage(SessionId session, const std::vector<uint8_t>& payload, Clock::time_point now)
    {
        // 이미 내보낸 연결의 메시지가 큐에 남아 있을 수 있음
        auto found = players.find(session);
        if (found == players.end())
        {
            return;
        }

        Player& player = found->second;
        MessageType type;
        bool valid = ReadType(payload, type);

        // 접속하고 처음에는 Login만, 그 뒤에는 Login이 아닌 것만 받음
        if (valid && player.state == State::Connected)
        {
            Login login;
            valid = DecodeLogin(payload, login);
            if (valid)
            {
                player.state = State::LoggingIn;
                player.ruleset = login.ruleset;
                output.requestLogin(session, login);
                return;
            }
        }

        // 나머지 메시지는 [버전][종류]뿐
        if (valid == false || payload.size() != 2)
        {
            Remove(session);
            output.close(session);
            return;
        }

        // 상태에 맞지 않는 요청은 무시함
        // (서버가 보낸 메시지와 엇갈리면 정상 클라이언트도 보낼 수 있음, 예: 상대가 나가 끝난 방에 항복을 보냄)
        switch (type)
        {
        case MessageType::Ping:
            output.send(session, Encode(MessageType::Pong));
            break;

        case MessageType::QueueJoin:
            if (player.state == State::Idle)
            {
                player.state = State::Queued;
                matchmaker.Join(session, player.ruleset, player.rp, now);
            }

            break;

        case MessageType::QueueLeave:
            if (player.state == State::Queued)
            {
                Leave(session, player);
                output.send(session, Encode(MessageType::QueueLeft));
            }

            break;

        case MessageType::Surrender:
            if (player.state == State::Playing)
            {
                Leave(session, player);
            }

            break;

        default:
            Remove(session);
            output.close(session);
            break;
        }
    }

    void Lobby::OnLoginResult(SessionId session, LoginStatus status, const Account& account)
    {
        // 저장소가 처리하는 동안 끊겼으면 버림
        auto found = players.find(session);
        if (found == players.end())
        {
            return;
        }

        LoginResult result;
        result.status = status;
        if (status != LoginStatus::Ok)
        {
            Remove(session);
            output.send(session, EncodeLoginResult(result));
            output.close(session);
            return;
        }

        // 같은 계정이 이미 접속해 있으면 먼저 있던 연결을 내보냄
        // (끊긴 것을 서버가 아직 모르는 옛 연결 때문에 다시 접속하지 못하는 일이 없음)
        auto previous = online.find(account.id);
        if (previous != online.end())
        {
            SessionId old = previous->second;
            Remove(old);
            LoginResult kicked;
            kicked.status = LoginStatus::LoggedInElsewhere;
            output.send(old, EncodeLoginResult(kicked));
            output.close(old);
        }

        Player& player = found->second;
        player.state = State::Idle;
        player.accountId = account.id;
        player.name = account.name;
        player.rp = account.rp;
        online[account.id] = session;

        result.name = account.name;
        result.rp = account.rp;
        result.hasToken = account.created;
        result.token = account.token;
        output.send(session, EncodeLoginResult(result));
    }

    void Lobby::OnClosed(SessionId session)
    {
        Remove(session);
    }

    void Lobby::Update(Clock::time_point now)
    {
        for (const Matchmaker::Pair& pair : matchmaker.TakePairs(now))
        {
            uint64_t matchId = nextMatchId++;
            Player& first = players.at(pair.first);
            Player& second = players.at(pair.second);
            for (Player* player : {&first, &second})
            {
                player->state = State::Playing;
                player->matchId = matchId;
            }

            rooms[matchId] = {pair.first, pair.second};
            output.send(pair.first, EncodeMatchFound({matchId, second.name, second.rp}));
            output.send(pair.second, EncodeMatchFound({matchId, first.name, first.rp}));
        }
    }

    // Leave - 대기열이나 방에서 뺌, 방이면 방을 없애고 두 사람 모두에게 알림
    void Lobby::Leave(SessionId session, Player& player)
    {
        if (player.state == State::Queued)
        {
            matchmaker.Leave(session);
            player.state = State::Idle;
        }
        else if (player.state == State::Playing)
        {
            uint64_t matchId = player.matchId;
            std::array<SessionId, 2> members = rooms.at(matchId);
            rooms.erase(matchId);
            for (SessionId member : members)
            {
                Player& each = players.at(member);
                each.state = State::Idle;
                each.matchId = 0;
                output.send(member, EncodeMatchEnded(matchId));
            }
        }
    }

    // Remove - 접속한 사람 목록에서 완전히 뺌 (이미 뺐으면 아무 일도 하지 않음)
    void Lobby::Remove(SessionId session)
    {
        auto found = players.find(session);
        if (found == players.end())
        {
            return;
        }

        Player& player = found->second;
        Leave(session, player);
        if (player.accountId != 0)
        {
            online.erase(player.accountId);
        }

        players.erase(found);
    }
}
