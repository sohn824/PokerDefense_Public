#include "Lobby.h"

namespace match
{
    Lobby::Lobby(Output output, uint64_t firstMatchId, const MatchTimes& times, const TierLimits& tiers)
        : output(std::move(output)), times(times), tiers(tiers), nextMatchId(firstMatchId)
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
                if (login.ruleset == SupportedRuleset)
                {
                    output.requestLogin(session, login);
                }
                else
                {
                    OnLoginResult(session, LoginStatus::UnsupportedRuleset, {}, now);
                }

                return;
            }
        }

        if (valid == false)
        {
            Remove(session, now);
            output.close(session);
            return;
        }

        // 상태에 맞지 않는 요청은 무시하고, 형식이 잘못된 요청은 끊음
        // (서버가 보낸 메시지와 엇갈리면 정상 클라이언트도 보낼 수 있음, 예: 막 끝난 대전에 보드 조작을 보냄)
        switch (type)
        {
        case MessageType::Ping:
            output.send(session, Encode(MessageType::Pong));
            break;

        case MessageType::QueueJoin:
        {
            MatchMode mode;
            if (DecodeQueueJoin(payload, mode) == false)
            {
                Remove(session, now);
                output.close(session);
            }
            else if (player.state == State::Idle)
            {
                player.state = State::Queued;
                player.mode = mode;
                matchmaker.Join(session, player.ruleset, mode, player.rp[static_cast<size_t>(mode)], now);
            }

            break;
        }

        case MessageType::QueueLeave:
            if (player.state == State::Queued)
            {
                matchmaker.Leave(session);
                player.state = State::Idle;
                output.send(session, Encode(MessageType::QueueLeft));
            }

            break;

        case MessageType::HousePick:
        case MessageType::HandConfirm:
        case MessageType::BoardAction:
        case MessageType::Ready:
        case MessageType::WaveResult:
        case MessageType::Surrender:
        case MessageType::MatchResume:
            if (player.state == State::Playing)
            {
                OnMatchMessage(session, player, type, payload, now);
            }

            break;

        default:
            Remove(session, now);
            output.close(session);
            break;
        }
    }

    void Lobby::OnMatchMessage(SessionId session, const Player& player, MessageType type,
        const std::vector<uint8_t>& payload, Clock::time_point now)
    {
        Room& room = rooms.at(player.matchId);
        SessionId& attached = room.sessions[player.seat];
        if (type == MessageType::MatchResume)
        {
            MatchResume resume;
            if (DecodeMatchResume(payload, resume) == false || resume.matchId != player.matchId)
            {
                return;
            }

            if (attached == session)
            {
                room.match->OnEntered(player.seat);
                return;
            }

            attached = session;
            if (room.match->IsFinished() == false)
            {
                room.match->OnResumed(player.seat, resume.receivedActions, now);
            }
        }
        else if (attached == session || type == MessageType::Surrender)
        {
            // 다시 접속한 사람은 MatchResume을 보내기 전에는 항복만 할 수 있음
            room.match->OnMessage(player.seat, type, payload, now);
        }
    }

    void Lobby::OnClosed(SessionId session, Clock::time_point now)
    {
        Remove(session, now);
    }

    void Lobby::OnLoginResult(SessionId session, LoginStatus status, const Account& account, Clock::time_point now)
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
            Remove(session, now);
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
            Remove(old, now);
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

        auto match = playing.find(account.id);
        if (match != playing.end())
        {
            player.state = State::Playing;
            player.matchId = match->second;
            player.seat = rooms.at(player.matchId).accounts[0] == account.id ? 0 : 1;
        }

        result.name = account.name;
        for (size_t mode = 0; mode < ModeCount; mode++)
        {
            result.ratings[mode] = {account.rp[mode], TierOf(account.rp[mode], tiers)};
        }

        result.matchId = player.matchId;
        result.hasToken = account.created;
        result.token = account.token;
        output.send(session, EncodeLoginResult(result));
    }

    void Lobby::OnMatchSaved(uint64_t matchId, bool saved, const std::array<RpChange, 2>& changes)
    {
        const Room& room = rooms.at(matchId);
        const MatchRecord& record = room.match->Record();
        for (int seat = 0; seat < 2; seat++)
        {
            // 끊겼다가 막 돌아와 아직 MatchResume을 보내지 않은 사람에게도 결과를 보냄
            int64_t account = room.accounts[seat];
            playing.erase(account);
            auto session = online.find(account);
            if (session == online.end())
            {
                continue;
            }

            Player& player = players.at(session->second);
            player.state = State::Idle;
            player.matchId = 0;
            uint32_t& rp = player.rp[static_cast<size_t>(record.mode)];
            RpChange change = saved ? changes[seat] : RpChange{rp, rp};
            rp = change.after;

            MatchResult result;
            result.matchId = matchId;
            result.outcome = saved ? record.sides[seat].outcome : Outcome::Void;
            result.reason = saved ? record.reason : EndReason::ServerError;
            result.rpBefore = change.before;
            result.rpAfter = change.after;
            result.tierBefore = TierOf(change.before, tiers);
            result.tierAfter = TierOf(change.after, tiers);
            output.send(session->second, EncodeMatchResult(result));
        }

        rooms.erase(matchId);
    }

    void Lobby::Update(Clock::time_point now)
    {
        for (const Matchmaker::Pair& pair : matchmaker.TakePairs(now))
        {
            OpenRoom(pair, now);
        }

        for (auto& entry : rooms)
        {
            Room& room = entry.second;
            if (room.saving)
            {
                continue;
            }

            room.match->Update(now);
            if (room.match->IsFinished())
            {
                room.saving = true;
                output.saveMatch(room.match->Record());
            }
        }
    }

    void Lobby::OpenRoom(const Matchmaker::Pair& pair, Clock::time_point now)
    {
        uint64_t matchId = nextMatchId++;
        std::array<SessionId, 2> sessions{pair.first, pair.second};
        std::array<Player*, 2> members{&players.at(pair.first), &players.at(pair.second)};
        MatchMode mode = members[0]->mode;

        Room& room = rooms[matchId];
        room.sessions = sessions;
        for (int seat = 0; seat < 2; seat++)
        {
            Player& player = *members[seat];
            const Player& opponent = *members[1 - seat];
            player.state = State::Playing;
            player.matchId = matchId;
            player.seat = seat;
            playing[player.accountId] = matchId;
            room.accounts[seat] = player.accountId;
            uint32_t rp = opponent.rp[static_cast<size_t>(mode)];
            output.send(sessions[seat], EncodeMatchFound({matchId, mode, opponent.name, {rp, TierOf(rp, tiers)}}));
        }

        // unordered_map은 다른 방을 넣고 빼도 원소의 위치가 바뀌지 않으므로 room을 참조로 잡아도 됨
        room.match = std::make_unique<Match>(matchId, mode, room.accounts, times,
            [this, &room](int seat, const std::vector<uint8_t>& payload) { output.send(room.sessions[seat], payload); });
        room.match->Start(now);
    }

    // Remove - 접속한 사람 목록에서 뺌 (이미 뺐으면 아무 일도 하지 않음)
    // 대기 중이면 대기열에서도 빼고, 대전 중이면 방은 두고 끊겼다고만 알림
    void Lobby::Remove(SessionId session, Clock::time_point now)
    {
        auto found = players.find(session);
        if (found == players.end())
        {
            return;
        }

        const Player& player = found->second;
        if (player.state == State::Queued)
        {
            matchmaker.Leave(session);
        }
        else if (player.state == State::Playing)
        {
            Room& room = rooms.at(player.matchId);
            if (room.sessions[player.seat] == session)
            {
                room.sessions[player.seat] = 0;
                room.match->OnDisconnected(player.seat, now);
            }
        }

        if (player.accountId != 0)
        {
            online.erase(player.accountId);
        }

        players.erase(found);
    }
}
