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

    // payload - 메시지 본문 ([버전][종류][값])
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
        // 두 번째 Login은 아래 switch의 default에서 끊음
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

        // 상태에 맞지 않는 요청은 무시함
        // 모르는 종류나 형식이 잘못된 QueueJoin은 끊고, 대전 메시지의 내용은 OnMatchMessage와 Match가 확인함
        switch (type)
        {
            case MessageType::Ping:
            {
                output.send(session, Encode(MessageType::Pong));
            }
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
            }
            break;

            case MessageType::QueueLeave:
            {
                if (player.state == State::Queued)
                {
                    matchmaker.Leave(session);
                    player.state = State::Idle;
                    output.send(session, Encode(MessageType::QueueLeft));
                }
            }
            break;

            case MessageType::HousePick:
            case MessageType::HandConfirm:
            case MessageType::BoardAction:
            case MessageType::Ready:
            case MessageType::WaveResult:
            case MessageType::Surrender:
            case MessageType::MatchResume:
            {
                if (player.state == State::Playing)
                {
                    OnMatchMessage(session, player, type, payload, now);
                }
            }
            break;

            default:
            {
                Remove(session, now);
                output.close(session);
            }
            break;
        }
    }

    // OnMatchMessage - 대전 중인 사람의 메시지를 방으로 넘김
    void Lobby::OnMatchMessage(SessionId session, const Player& player, MessageType type,
        const std::vector<uint8_t>& payload, Clock::time_point now)
    {
        Room& room = rooms.at(player.matchId);
        SessionId& attached = room.sessions[player.seat];
        if (type == MessageType::MatchResume)
        {
            MatchResume resume;
            // 받은 메시지 본문을 MatchResume 구조체로 해석하고, 대전 번호가 지금 하고 있는 대전과 같은지 확인함
            if (DecodeMatchResume(payload, resume) == false || resume.matchId != player.matchId)
            {
                return;
            }

            // 이미 방에 붙어 있는 연결이면 매칭 직후에 보낸 것 (다시 접속하면 연결 번호가 달라짐)
            // 대전을 받았다는 표시만 함
            if (attached == session)
            {
                room.match->OnEntered(player.seat);
                return;
            }

            // 다시 접속해서 보낸 것이라면 이 연결로 대전을 이어 감
            attached = session;
            if (room.match->IsFinished() == false)
            {
                room.match->OnResumed(player.seat, resume.receivedActions, now);
            }
        }
        else if (attached == session || type == MessageType::Surrender)
        {
            // 방에 붙어 있는 연결의 메시지만 Match로 넘김 (Match : 대전을 진행하는 심판 객체)
            // 항복은 예외 (게임을 껐다 켠 사람은 MatchResume 없이 바로 항복함)
            room.match->OnMessage(player.seat, type, payload, now);
        }
    }

    void Lobby::OnClosed(SessionId session, Clock::time_point now)
    {
        Remove(session, now);
    }

    // OnLoginResult - 로그인 결과를 클라이언트에 알리고, 성공이 아니면 연결을 끊음
    // 저장소(StorageWorker)가 DB에서 계정을 확인하고 나면 로직 스레드(메인 스레드)가 부름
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
        // (새 연결을 거절하면, 서버가 끊긴 줄 모르는 옛 연결이 남아 있는 동안 다시 접속할 수 없음)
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

        // 하던 대전이 있으면 그 대전으로 돌아감
        // 방에는 아직 붙지 않음 (MatchResume을 받으면 OnMatchMessage가 붙임)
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

        // 토큰은 계정을 새로 만들었을 때만 보냄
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
            int64_t account = room.accounts[seat];
            playing.erase(account);

            // 방에 적힌 연결이 아니라 계정으로 지금 연결을 찾음
            // (다시 로그인했지만 아직 MatchResume을 보내지 않은 사람도 결과를 받게 함)
            auto session = online.find(account);
            if (session == online.end())
            {
                // 접속하지 않은 사람은 다음에 로그인할 때 바뀐 RP를 받음
                continue;
            }

            Player& player = players.at(session->second);
            player.state = State::Idle;
            player.matchId = 0;

            // 저장에 실패했으면 RP는 그대로 두고, 무효(ServerError)로 알림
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
                // 저장 결과를 기다리는 방 (결과가 오면 OnMatchSaved가 없앰)
                continue;
            }

            room.match->Update(now);

            // 항복처럼 메시지를 처리하다 끝난 대전도 여기서 저장을 맡김
            if (room.match->IsFinished())
            {
                // 한 번만 맡기도록 표시함
                room.saving = true;
                output.saveMatch(room.match->Record());
            }
        }
    }

    // OpenRoom - 매칭된 두 사람으로 방을 만들어 대전을 시작함 (먼저 기다린 사람이 0번 자리)
    void Lobby::OpenRoom(const Matchmaker::Pair& pair, Clock::time_point now)
    {
        uint64_t matchId = nextMatchId++;
        std::array<SessionId, 2> sessions{pair.first, pair.second};
        std::array<Player*, 2> members{&players.at(pair.first), &players.at(pair.second)};
        MatchMode mode = members[0]->mode;  // 규칙이 같은 사람끼리만 매칭되므로 한쪽만 봐도 됨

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

            // 상대의 이름과 RP를 알려 줌 (아래 Start가 보내는 WaveStart보다 먼저 가야 함)
            uint32_t rp = opponent.rp[static_cast<size_t>(mode)];
            output.send(sessions[seat], EncodeMatchFound({matchId, mode, opponent.name, {rp, TierOf(rp, tiers)}}));
        }

        // Match는 자리 번호(seat)만 알고 있으므로, 연결 번호로 바꿔 보내는 함수를 람다로 만들어 넘겨줌
        // room을 참조로 잡아, 다시 접속해 연결이 바뀌면 새 연결로 보냄
        // (unordered_map은 다른 방을 넣고 빼도 원소의 위치가 바뀌지 않으므로 참조가 계속 유효함)
        room.match = std::make_unique<Match>(matchId, mode, room.accounts, times,
            [this, &room](int seat, const std::vector<uint8_t>& payload) { output.send(room.sessions[seat], payload); });
        room.match->Start(now);
    }

    // Remove - 접속한 사람 목록에서 뺌 (이미 뺐으면 아무 일도 하지 않음)
    // 대기 중이면 대기열에서도 빼고, 대전 중이면 방은 두고 Match에 끊겼다고 알림
    // 연결을 끊지는 않으므로, 필요하면 부른 쪽이 output.close를 부름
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

            // 방에 붙어 있던 연결일 때만 알림
            // (다시 로그인하고 MatchResume을 보내기 전에 또 끊겼으면, 재접속을 기다리는 시간이 새로 시작되지 않게 함)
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
