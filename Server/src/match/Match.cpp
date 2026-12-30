#include "Match.h"

#include <algorithm>

namespace match
{
    namespace
    {
        constexpr int TicksPerSecond = 60;

        // 한 사람이 대전 한 판에 보낼 수 있는 보드 조작 수, 넘으면 규칙 위반으로 짐
        // (조작은 대전이 끝날 때까지 메모리에 쌓이므로, 악의적인 클라이언트가 끝없이 보내는 것을 막음)
        constexpr size_t MaxActions = 2000;

        // 클라이언트가 보낸 전투 시간을 검사할 때 허용하는 오차
        // (클라이언트는 게임 시간으로, 서버는 자기 시계로 재므로 조금 다를 수 있음)
        constexpr Milliseconds ClockTolerance{500};

        Milliseconds Since(Clock::time_point start, Clock::time_point now)
        {
            return std::chrono::duration_cast<Milliseconds>(now - start);
        }
    }

    // 대전 기록의 기본 정보를 채우고, 두 사람에게 추가 시간을 줌
    Match::Match(uint64_t id, MatchMode mode, const std::array<int64_t, 2>& accounts, const MatchTimes& times, Send send)
        : times(times), send(std::move(send))
    {
        record.matchId = id;
        record.mode = mode;
        record.ranked = mode == MatchMode::Classic || HouseRulesRanked;
        for (int seat = 0; seat < 2; seat++)
        {
            record.sides[seat].accountId = accounts[seat];
            seats[seat].bank = times.bank;  // 준비 시간을 넘기면 깎이는 추가 시간
        }
    }

    void Match::Start(Clock::time_point now)
    {
        StartWave(now);
    }

    void Match::OnMessage(int seat, MessageType type, const std::vector<uint8_t>& payload, Clock::time_point now)
    {
        // 대전이 끝나 저장을 기다리는 동안 온 메시지는 버림
        if (finished)
        {
            return;
        }

        // 대전 메시지를 보냈으면 대전이 시작된 것을 아는 클라이언트임
        // 항복은 예외 (게임을 껐다 켜서 대전을 기억하지 못하는 클라이언트도 보냄)
        seats[seat].entered |= type != MessageType::Surrender;

        // 형식이나 규칙에 어긋나면 false로 표시 -> 끝에서 Fail로 지게 함 (늦게 와서 무시하는 것은 true)
        bool valid = false;
        switch (type)
        {
            case MessageType::HousePick:
            {
                HousePick pick;
                valid = DecodeHousePick(payload, pick) && Pick(seat, pick, now);
            }
            break;

            case MessageType::HandConfirm:
            {
                HandMessage hand;
                valid = DecodeHandConfirm(payload, hand) && hand.wave >= 1 && hand.wave <= wave;

                // 서버가 대신 확정한 뒤 늦게 도착했거나, 다시 접속하면서 또 보낸 것은 무시함
                if (valid && hand.wave == wave && seats[seat].confirmed == false)
                {
                    valid = Confirm(seat, hand, false);
                }
            }
            break;

            case MessageType::BoardAction:
            {
                BoardAction action;
                valid = DecodeBoardAction(payload, action) && AddAction(seat, action);
            }
            break;

            case MessageType::Ready:
            {
                uint8_t number = 0;
                valid = DecodeReady(payload, number) && number >= 1 && number <= wave;

                // 서버가 대신 Ready로 처리한 뒤 늦게 도착했거나, 다시 접속하면서 또 보낸 것은 무시함
                // 손패를 확정하기 전에 보냈으면 규칙 위반
                if (valid && number == wave && seats[seat].ready == false)
                {
                    valid = seats[seat].confirmed;
                    if (valid)
                    {
                        MarkReady(seat, now);
                    }
                }
            }
            break;

            case MessageType::WaveResult:
            {
                WaveResult result;
                valid = DecodeWaveResult(payload, result) && AddResult(seat, result, now);
            }
            break;

            case MessageType::Surrender:
            {
                Finish(1 - seat, EndReason::Surrender);
            }
            return;

            default:
                break;
        }

        if (valid == false)
        {
            Fail(seat, EndReason::InvalidPlay);
        }
    }

    void Match::OnDisconnected(int seat, Clock::time_point now)
    {
        seats[seat].connected = false;
        seats[seat].disconnectedAt = now;
        SendStateOf(seat);
    }

    // OnResumed - 다시 접속한 사람에게 지금 상황(MatchState)과 놓친 메시지를 보냄
    // receivedActions - 이 사람이 지금까지 받은 상대 조작 수
    void Match::OnResumed(int seat, uint16_t receivedActions, Clock::time_point now)
    {
        Seat& self = seats[seat];
        Seat& opponent = seats[1 - seat];
        self.connected = true;
        self.entered = true;

        MatchState state;
        state.matchId = record.matchId;
        state.phase = phase;
        state.phaseMs = static_cast<uint32_t>(Since(phaseStart, now).count());
        state.life = static_cast<uint8_t>(self.life);
        state.nextSequence = static_cast<uint16_t>(record.sides[seat].actions.size());
        state.confirmed = self.confirmed;
        state.ready = self.ready;
        state.hasResult = self.hasResult;
        state.wave = WaveStartFor(seat);
        state.picked = phase == MatchPhase::Picking && self.picked;

        // 지금까지 공개한 하우스 룰 카드 (고르는 중인 후보는 아래에서 SendOffer로 보냄)
        for (size_t i = 0; i < record.sides[seat].cards.size(); i++)
        {
            state.turns.push_back({record.sides[seat].cards[i], record.sides[1 - seat].cards[i], record.offers[i].random});
        }

        // 클라이언트가 지금 상황부터 맞추도록 MatchState를 가장 먼저 보냄
        // 나머지는 대전 중에 보내는 것과 같은 메시지를 다시 보내는 것
        SendTo(seat, EncodeMatchState(state));
        if (phase == MatchPhase::Picking)
        {
            SendOffer(seat, now);
        }

        if (self.confirmed)
        {
            SendTo(seat, EncodeHandConfirmed(self.hand));
        }

        if (IsRevealed())
        {
            SendTo(seat, EncodeHandReveal(opponent.hand.hand));
        }

        // 끊기는 순간에 보낸 상대 조작은 못 받았을 수 있으므로, 받았다고 알려 온 수 다음부터 다시 보냄
        opponent.delivered = std::min<size_t>(opponent.delivered, receivedActions);
        SendActionsOf(1 - seat);

        SendStateOf(1 - seat);  // 돌아온 사람에게 상대의 상태를 알림
        SendStateOf(seat);      // 상대에게 이 사람이 돌아왔다고 알림
    }

    void Match::Update(Clock::time_point now)
    {
        if (finished)
        {
            return;
        }

        // 돌아오지 않거나 전투 결과를 보내지 않는 사람을 failed로 표시함
        for (Seat& seat : seats)
        {
            bool gone = seat.connected == false && now - seat.disconnectedAt >= times.reconnect;

            // 연결은 살아 있어도 결과를 보내지 않으면 끊긴 사람과 같은 시간만 기다림
            bool stalled = phase == MatchPhase::Fighting && seat.hasResult == false
                && now - phaseStart >= seat.combatLimits[wave - 1] + times.combatSlack + times.reconnect;
            if (seat.failed == false && (gone || stalled))
            {
                seat.failed = true;
                seat.failReason = EndReason::Disconnected;
            }
        }

        // failed(돌아오지 않았거나 규칙을 어김)가 한 사람뿐이면 상대가 이김
        // 상대도 끊겨 있으면 돌아올지 정해질 때까지 기다리고, 둘 다 failed면 무효
        for (int seat = 0; seat < 2; seat++)
        {
            if (seats[seat].failed && seats[1 - seat].failed)
            {
                FinishVoid(seats[seat].failReason);
                return;
            }

            if (seats[seat].failed && seats[1 - seat].connected)
            {
                Finish(1 - seat, seats[seat].failReason);
                return;
            }
        }

        if (phase == MatchPhase::Picking && now - phaseStart >= times.pick + times.prepareSlack)
        {
            // 카드를 고르는 시간이 지나면, 고를 수 있는 첫 카드로 대신 고름
            for (int seat = 0; seat < 2; seat++)
            {
                if (seats[seat].picked == false)
                {
                    SetPick(seat, seats[seat].picks.FirstSlot(record.offers.back(), seats[seat].life), now);
                }
            }
        }
        else if (phase == MatchPhase::Preparing)
        {
            for (int seat = 0; seat < 2; seat++)
            {
                Seat& self = seats[seat];

                // 준비 시간과 남은 추가 시간을 다 쓸 때까지 기다림
                // (마감 직전에 보낸 메시지가 늦게 도착할 수 있어 prepareSlack만큼 더 기다림)
                if (self.ready || now - phaseStart < PrepareTime() + self.bank + times.prepareSlack)
                {
                    continue;
                }

                // 손패를 확정하지 않았으면 처음 받은 5장 그대로 확정함
                if (self.confirmed == false)
                {
                    HandMessage hand;
                    hand.wave = static_cast<uint8_t>(wave);
                    std::array<Card, HandSize> cards;
                    ApplyPlay(record.sides[seat].deals.back(), hand.play, cards);
                    hand.category = CategoryOf(cards);
                    Confirm(seat, hand, true);
                }

                MarkReady(seat, now);
            }
        }
        else if (phase == MatchPhase::Settling && now - phaseStart >= times.settle)
        {
            StartNext(now);
        }
    }

    void Match::StartNext(Clock::time_point now)
    {
        if (record.mode == MatchMode::HouseRules)
        {
            StartPick(now);
        }
        else
        {
            StartWave(now);
        }
    }

    // StartPick - 다음 웨이브(wave + 1)를 앞두고 카드 고르기 단계를 시작함 (하우스 룰에서만 있는 단계)
    // 두 사람에게 같은 후보를 보냄
    void Match::StartPick(Clock::time_point now)
    {
        // 하우스 룰 카드 후보를 drawOffer 함수로 무작위로 뽑음 (OS에서 난수를 받지 못하면 무효로 끝냄)
        HouseOffer offer;
        if (drawOffer(record.offers, offer) == false)
        {
            FinishVoid(EndReason::ServerError);
            return;
        }

        record.offers.push_back(offer);
        phase = MatchPhase::Picking;
        phaseStart = now;
        for (int seat = 0; seat < 2; seat++)
        {
            seats[seat].picked = false;
            SendOffer(seat, now);
        }

        // 서로에게 상대가 아직 고르지 않았다고 알림
        SendStateOf(0);
        SendStateOf(1);
    }

    // Pick - 받은 HousePick을 검사하고 반영함, 규칙에 어긋나면 false
    bool Match::Pick(int seat, const HousePick& pick, Clock::time_point now)
    {
        Seat& self = seats[seat];

        // 카드는 하우스 룰에서만, 2웨이브부터 각 웨이브를 앞두고 고름
        int number = pick.wave;
        if (record.mode != MatchMode::HouseRules || number < 2)
        {
            return false;
        }

        // 서버가 대신 고른 뒤 늦게 도착했거나, 다시 접속하면서 또 보낸 것은 무시함
        if (number <= wave || (number == wave + 1 && phase == MatchPhase::Picking && self.picked))
        {
            return true;
        }

        // NoCard(고를 카드가 없음)는 검사하지 않고 받음
        if (number != wave + 1 || phase != MatchPhase::Picking
            || (pick.slot != NoCard && self.picks.CanPick(record.offers.back().cards[pick.slot], self.life) == false))
        {
            return false;
        }

        SetPick(seat, pick.slot, now);
        return true;
    }

    // SetPick - 고른 자리를 기록하고, 두 사람이 모두 골랐으면 공개함 (서버가 대신 고를 때도 씀)
    void Match::SetPick(int seat, uint8_t slot, Clock::time_point now)
    {
        seats[seat].picked = true;
        seats[seat].slot = slot;
        SendStateOf(seat);
        if (seats[1 - seat].picked)
        {
            RevealPicks(now);
        }
    }

    // RevealPicks - 고른 카드를 함께 공개하고 효과를 반영한 뒤, 바로 손패를 나눠 줌
    // (손패를 미리 알고 카드를 고르지 못하게, 다 고른 뒤에 보냄)
    void Match::RevealPicks(Clock::time_point now)
    {
        const HouseOffer& offer = record.offers.back();
        for (int seat = 0; seat < 2; seat++)
        {
            Seat& self = seats[seat];
            uint8_t card = self.slot == NoCard ? NoCard : offer.cards[self.slot];
            self.life = self.picks.Add(card, self.life);
            record.sides[seat].cards.push_back(card);
            SendTo(seat, EncodeHouseReveal({static_cast<uint8_t>(wave + 1), self.slot, seats[1 - seat].slot}));
        }

        StartWave(now);
    }

    // StartWave - 다음 웨이브의 준비 단계를 시작하고, 두 사람에게 카드를 나눠 줌
    void Match::StartWave(Clock::time_point now)
    {
        // 손패 5장과 교체하면 나올 5장을 사람마다 다른 덱에서 뽑음 (OS에서 난수를 받지 못하면 무효로 끝냄)
        std::array<Deal, 2> deals;
        if (DrawDeal(deals[0]) == false || DrawDeal(deals[1]) == false)
        {
            FinishVoid(EndReason::ServerError);
            return;
        }

        wave++;
        phase = MatchPhase::Preparing;
        phaseStart = now;
        for (int seat = 0; seat < 2; seat++)
        {
            Seat& self = seats[seat];
            record.sides[seat].deals.push_back(deals[seat]);
            self.confirmed = false;
            self.ready = false;
            self.hasResult = false;
            self.combatLimits[wave - 1] = self.picks.CombatLimit(wave);  // 고른 하우스 룰 카드에 따라 사람마다 다름
            SendTo(seat, EncodeWaveStart(WaveStartFor(seat)));
        }

        // 서로에게 상대가 아직 확정도 Ready도 하지 않았다고 알림
        SendStateOf(0);
        SendStateOf(1);
    }

    // Confirm - 손패를 확정함, 규칙에 어긋나면 false
    // 클라이언트가 보낸 족보는 조작됐을 수 있으므로, 서버가 나눠 준 카드로 직접 판정해 비교함
    bool Match::Confirm(int seat, const HandMessage& hand, bool automatic)
    {
        Seat& self = seats[seat];
        std::array<Card, HandSize> cards;
        if (static_cast<int>(hand.play.exchanged.size()) > self.picks.ExchangeLimit()
            || ApplyPlay(record.sides[seat].deals.back(), hand.play, cards) == false || CategoryOf(cards) != hand.category)
        {
            return false;
        }

        // 지금까지 쓴 조커가 얻을 수 있었던 최대 장수보다 많으면 규칙 위반
        // (어떤 유닛을 퇴장시켰는지 서버는 모르므로 정확한 장수는 알 수 없음)
        if (hand.play.joker != NoSlot)
        {
            self.usedJokers++;
            if (self.usedJokers > self.picks.MaxJokers(self.waveJokers, self.retirePoints, self.retireActions))
            {
                return false;
            }
        }

        // 이 손패로 소환한 유닛을 퇴장시켜 얻을 수 있는 점수 (다음 웨이브부터 조커 수 검사에 씀)
        self.retirePoints += self.picks.SummonPoints(hand.category, wave);
        self.confirmed = true;
        self.hand.automatic = automatic;
        self.hand.hand = hand;
        SendTo(seat, EncodeHandConfirmed(self.hand));
        SendStateOf(seat);

        // 둘 다 확정했으면 서로의 손패를 공개하고, 그동안 미뤄 둔 유닛 배치도 보냄
        if (IsRevealed())
        {
            for (int each = 0; each < 2; each++)
            {
                SendTo(1 - each, EncodeHandReveal(seats[each].hand.hand));
                SendActionsOf(each);
            }
        }

        return true;
    }

    // MarkReady - 배치를 마친 것으로 표시하고, 둘 다 Ready면 전투를 시작함
    void Match::MarkReady(int seat, Clock::time_point now)
    {
        Seat& self = seats[seat];

        // 준비 시간을 넘긴 만큼 추가 시간(bank)을 깎음 (일찍 마쳐도 늘어나지 않고, 0 밑으로도 내려가지 않음)
        Milliseconds over = Since(phaseStart, now) - PrepareTime();
        self.bank -= std::clamp(over, Milliseconds{0}, self.bank);
        self.ready = true;
        SendStateOf(seat);
        if (seats[1 - seat].ready)
        {
            StartCombat(now);
        }
    }

    void Match::StartCombat(Clock::time_point now)
    {
        phase = MatchPhase::Fighting;
        phaseStart = now;
        for (int seat = 0; seat < 2; seat++)
        {
            SendTo(seat, EncodeCombatStart(static_cast<uint8_t>(wave)));
        }
    }

    // AddAction - 보드 조작을 기록하고 상대에게 전함, 있을 수 없는 값이면 false
    // (서버는 보드 상태를 모르므로, 그 칸에 유닛이 있는지까지는 확인하지 못함)
    bool Match::AddAction(int seat, const BoardAction& action)
    {
        std::vector<BoardAction>& actions = record.sides[seat].actions;

        // 다시 접속하면서 또 보낸, 이미 받은 조작은 무시함
        if (action.sequence < actions.size())
        {
            return true;
        }

        // 보드 조작은 플레이어가 실행한 순서대로 와야 하고, 전투가 끝난 뒤의 시점(tick)일 수 없음
        // (다음 웨이브로 넘어간 직후에 도착한 앞 웨이브의 보드 조작은 정상으로 봄)
        const BoardAction previous = actions.empty() ? BoardAction{} : actions.back();
        bool inOrder = action.wave > previous.wave || (action.wave == previous.wave && action.tick >= previous.tick);
        if (action.sequence != actions.size() || actions.size() >= MaxActions
            || action.wave < 1 || action.wave > wave || inOrder == false
            || action.tick > seats[seat].combatLimits[action.wave - 1].count() * TicksPerSecond / 1000 + 1
            || action.type > ActionType::Retire || action.from >= BoardSlots || action.to >= BoardSlots)
        {
            return false;
        }

        // 유닛이 퇴장하는 보드 조작의 수를 셈 (Confirm에서 조커 수를 검사할 때 씀)
        if (action.type == ActionType::Replace || action.type == ActionType::Discard || action.type == ActionType::Retire)
        {
            seats[seat].retireActions++;
        }

        actions.push_back(action);
        SendActionsOf(seat);
        return true;
    }

    // AddResult - 전투 결과를 받고, 둘 다 받았으면 정산함, 있을 수 없는 값이면 false
    // (서버가 전투를 직접 계산하지는 않으므로, 클라이언트가 있을 법한 값으로 속이는 경우까지 알아내지는 못함)
    bool Match::AddResult(int seat, const WaveResult& result, Clock::time_point now)
    {
        Seat& self = seats[seat];

        // 다시 접속하면서 또 보낸, 이미 받은 결과는 무시함
        bool duplicate = result.wave >= 1 && (result.wave < wave || (result.wave == wave && self.hasResult));
        if (duplicate)
        {
            return true;
        }

        // 보내온 전투 시간이 실제로 가능한 값인지 확인함 (시계 차이는 ClockTolerance만큼 봐줌)
        Milliseconds combat{result.combatMs};
        Milliseconds limit = self.combatLimits[wave - 1];
        if (result.wave != wave || phase != MatchPhase::Fighting
            || combat > limit + ClockTolerance
            || combat > Since(phaseStart, now) + ClockTolerance         // 예를 들어 시작한 지 5초인데 10초를 싸웠을 수 없음
            || (result.damage > 0 && combat < limit - ClockTolerance))  // 라이프는 제한 시간이 다 돼야 깎임
        {
            return false;
        }

        self.result = result;
        self.hasResult = true;
        if (seats[1 - seat].hasResult)
        {
            Settle(now);
        }

        return true;
    }

    // Settle - 두 사람의 전투 결과를 함께 반영하고, 승부가 났으면 끝냄
    // (승부가 나지 않았으면 잠시 뒤 Update가 다음 웨이브로 넘어감)
    void Match::Settle(Clock::time_point now)
    {
        phase = MatchPhase::Settling;
        phaseStart = now;
        for (int seat = 0; seat < 2; seat++)
        {
            Seat& self = seats[seat];
            self.life = std::max(0, self.life - self.result.damage);
            self.totalDamage += self.result.damage;
            self.totalCombatMs += self.result.combatMs;
            self.waveJokers += self.picks.JokersFor(wave, self.result.damage == 0);
            const std::vector<uint8_t>& cards = record.sides[seat].cards;
            record.sides[seat].waves.push_back({self.hand, self.result, self.life, cards.empty() ? NoCard : cards.back()});
        }

        // 서로에게 상대의 남은 라이프를 알림
        SendStateOf(0);
        SendStateOf(1);

        const Seat& first = seats[0];
        const Seat& second = seats[1];

        // 한 사람만 라이프가 다 떨어졌으면 상대가 이김
        if ((first.life == 0) != (second.life == 0))
        {
            Finish(first.life == 0 ? 1 : 0, EndReason::Life);
        }
        else if (first.life == 0 || wave == WaveCount)
        {
            // 둘 다 죽었거나 둘 다 끝까지 버팀 -> 피해 합계, 전투 시간 합계 순으로 적은 쪽이 이김
            // 하우스 룰은 라이프를 회복하거나 깎는 카드가 있으므로 남은 라이프부터 비교함
            if (record.mode == MatchMode::HouseRules && first.life != second.life)
            {
                Finish(first.life > second.life ? 0 : 1, EndReason::LifeLeft);
            }
            else if (first.totalDamage != second.totalDamage)
            {
                Finish(first.totalDamage < second.totalDamage ? 0 : 1, EndReason::Damage);
            }
            else if (first.totalCombatMs != second.totalCombatMs)
            {
                Finish(first.totalCombatMs < second.totalCombatMs ? 0 : 1, EndReason::CombatTime);
            }
            else
            {
                // 모두 같으면 무승부 (FinishVoid로 끝낸 뒤 승패만 무승부로 바꿈)
                FinishVoid(EndReason::CombatTime);
                record.sides[0].outcome = Outcome::Draw;
                record.sides[1].outcome = Outcome::Draw;
            }
        }
    }

    // Fail - 규칙에 어긋난 행동을 보낸 사람을 failed로 표시함 (승패는 Update가 상대의 상태까지 보고 정함)
    void Match::Fail(int seat, EndReason reason)
    {
        if (seats[seat].failed == false)
        {
            seats[seat].failed = true;
            seats[seat].failReason = reason;
        }
    }

    // Finish - 우선 무효로 끝낸 뒤, 두 사람 모두 대전을 받았을 때만 승패를 적음
    void Match::Finish(int winner, EndReason reason)
    {
        FinishVoid(reason);
        if (seats[0].entered == false || seats[1].entered == false)
        {
            return;
        }

        record.sides[winner].outcome = Outcome::Win;
        record.sides[1 - winner].outcome = Outcome::Lose;
    }

    // FinishVoid - 대전을 무효로 끝냄 (승패(outcome)는 처음부터 Void라 바꾸지 않아도 됨)
    void Match::FinishVoid(EndReason reason)
    {
        finished = true;
        record.reason = reason;
    }

    // WaveStartFor - seat에게 보낼 WaveStart의 내용을 만듦 (웨이브를 시작할 때와 재접속했을 때 함께 씀)
    WaveStart Match::WaveStartFor(int seat) const
    {
        WaveStart start;
        start.wave = static_cast<uint8_t>(wave);
        start.prepareMs = static_cast<uint32_t>(PrepareTime().count());
        start.bankMs = static_cast<uint32_t>(seats[seat].bank.count());
        start.deal = record.sides[seat].deals.back();
        return start;
    }

    void Match::SendTo(int seat, const std::vector<uint8_t>& payload)
    {
        if (seats[seat].connected)
        {
            send(seat, payload);
        }
    }

    void Match::SendOffer(int seat, Clock::time_point now)
    {
        Milliseconds left = std::max(Milliseconds{0}, times.pick - Since(phaseStart, now));
        SendTo(seat, EncodeHouseOffer({static_cast<uint8_t>(wave + 1), static_cast<uint32_t>(left.count()), record.offers.back()}));
    }

    void Match::SendStateOf(int seat)
    {
        const Seat& self = seats[seat];
        SendTo(1 - seat, EncodeOpponentState({static_cast<uint8_t>(self.life), self.confirmed, self.ready, self.connected,
            phase == MatchPhase::Picking && self.picked,
            static_cast<uint32_t>(self.totalDamage), static_cast<uint32_t>(self.totalCombatMs)}));
    }

    void Match::SendActionsOf(int seat)
    {
        const std::vector<BoardAction>& actions = record.sides[seat].actions;
        Seat& self = seats[seat];

        // 이번 웨이브의 보드 조작은 둘 다 손패를 확정해 공개된 뒤에만 보냄 (앞 웨이브의 보드 조작은 바로 보냄)
        while (seats[1 - seat].connected && self.delivered < actions.size()
            && (actions[self.delivered].wave < wave || IsRevealed()))
        {
            SendTo(1 - seat, EncodeOpponentAction(actions[self.delivered]));
            self.delivered++;
        }
    }
}
