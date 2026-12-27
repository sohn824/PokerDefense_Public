#include "Match.h"

#include <algorithm>

namespace match
{
    namespace
    {
        constexpr int TicksPerSecond = 60;

        // 한 판에 받는 보드 조작의 한도 (사람이 15웨이브 동안 하기 어려운 수, 메모리를 채우는 것을 막음)
        constexpr size_t MaxActions = 2000;

        // 전투 시간을 잰 시계(게임 시간)와 서버 시계의 오차로 봐주는 정도
        constexpr Milliseconds ClockTolerance{500};

        Milliseconds Since(Clock::time_point start, Clock::time_point now)
        {
            return std::chrono::duration_cast<Milliseconds>(now - start);
        }
    }

    Match::Match(uint64_t id, MatchMode mode, const std::array<int64_t, 2>& accounts, const MatchTimes& times, Send send)
        : times(times), send(std::move(send))
    {
        record.matchId = id;
        record.mode = mode;
        record.ranked = mode == MatchMode::Classic || HouseRulesRanked;
        for (int seat = 0; seat < 2; seat++)
        {
            record.sides[seat].accountId = accounts[seat];
            seats[seat].bank = times.bank;
        }
    }

    void Match::Start(Clock::time_point now)
    {
        StartWave(now);
    }

    void Match::OnMessage(int seat, MessageType type, const std::vector<uint8_t>& payload, Clock::time_point now)
    {
        if (finished)
        {
            return;
        }

        // 항복은 대전을 기억하지 못하는 클라이언트도 보냄
        seats[seat].entered |= type != MessageType::Surrender;

        bool valid = false;
        switch (type)
        {
        case MessageType::HousePick:
        {
            HousePick pick;
            valid = DecodeHousePick(payload, pick) && Pick(seat, pick, now);
            break;
        }

        case MessageType::HandConfirm:
        {
            HandMessage hand;
            valid = DecodeHandConfirm(payload, hand) && hand.wave >= 1 && hand.wave <= wave;

            // 서버가 대신 확정한 뒤 늦게 도착한 것은 무시함
            if (valid && hand.wave == wave && seats[seat].confirmed == false)
            {
                valid = Confirm(seat, hand, false);
            }

            break;
        }

        case MessageType::BoardAction:
        {
            BoardAction action;
            valid = DecodeBoardAction(payload, action) && AddAction(seat, action);
            break;
        }

        case MessageType::Ready:
        {
            uint8_t number = 0;
            valid = DecodeReady(payload, number) && number >= 1 && number <= wave;
            if (valid && number == wave && seats[seat].ready == false)
            {
                valid = seats[seat].confirmed;
                if (valid)
                {
                    MarkReady(seat, now);
                }
            }

            break;
        }

        case MessageType::WaveResult:
        {
            WaveResult result;
            valid = DecodeWaveResult(payload, result) && AddResult(seat, result, now);
            break;
        }

        case MessageType::Surrender:
            Finish(1 - seat, EndReason::Surrender);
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
        for (size_t i = 0; i < record.sides[seat].cards.size(); i++)
        {
            state.turns.push_back({record.sides[seat].cards[i], record.sides[1 - seat].cards[i], record.offers[i].random});
        }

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

        // 끊기는 순간에 보낸 조작은 못 받았을 수 있으므로, 클라이언트가 받았다는 데서부터 다시 보냄
        opponent.delivered = std::min<size_t>(opponent.delivered, receivedActions);
        SendActionsOf(1 - seat);
        SendStateOf(1 - seat);
        SendStateOf(seat);
    }

    void Match::Update(Clock::time_point now)
    {
        if (finished)
        {
            return;
        }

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

        // 한 사람만 돌아오지 않으면 상대가 이김
        // 상대도 끊겨 있으면 상대가 돌아올지 정해질 때까지 기다리고, 둘 다 돌아오지 않으면 무효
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
                if (self.ready || now - phaseStart < PrepareTime() + self.bank + times.prepareSlack)
                {
                    continue;
                }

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

    // StartPick - 다음 웨이브(wave + 1)를 앞두고 두 사람에게 같은 후보를 보냄
    void Match::StartPick(Clock::time_point now)
    {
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

        SendStateOf(0);
        SendStateOf(1);
    }

    // Pick - 받은 HousePick을 검사하고 반영함, 규칙에 어긋나면 false
    bool Match::Pick(int seat, const HousePick& pick, Clock::time_point now)
    {
        Seat& self = seats[seat];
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

        if (number != wave + 1 || phase != MatchPhase::Picking
            || (pick.slot != NoCard && self.picks.CanPick(record.offers.back().cards[pick.slot], self.life) == false))
        {
            return false;
        }

        SetPick(seat, pick.slot, now);
        return true;
    }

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

    void Match::StartWave(Clock::time_point now)
    {
        // 두 사람이 서로 다른 덱에서 받음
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
            self.combatLimits[wave - 1] = self.picks.CombatLimit(wave);
            SendTo(seat, EncodeWaveStart(WaveStartFor(seat)));
        }

        SendStateOf(0);
        SendStateOf(1);
    }

    // Confirm - 손패를 확정함, 규칙에 어긋나면 false
    // 클라이언트가 말한 족보를 믿지 않고, 받은 카드와 교체 순서로 다시 판정함
    bool Match::Confirm(int seat, const HandMessage& hand, bool automatic)
    {
        Seat& self = seats[seat];
        std::array<Card, HandSize> cards;
        if (static_cast<int>(hand.play.exchanged.size()) > self.picks.ExchangeLimit()
            || ApplyPlay(record.sides[seat].deals.back(), hand.play, cards) == false || CategoryOf(cards) != hand.category)
        {
            return false;
        }

        if (hand.play.joker != NoSlot)
        {
            self.usedJokers++;
            if (self.usedJokers > self.picks.MaxJokers(self.waveJokers, self.retirePoints, self.retireActions))
            {
                return false;
            }
        }

        self.retirePoints += self.picks.SummonPoints(hand.category, wave);
        self.confirmed = true;
        self.hand.automatic = automatic;
        self.hand.hand = hand;
        SendTo(seat, EncodeHandConfirmed(self.hand));
        SendStateOf(seat);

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

    void Match::MarkReady(int seat, Clock::time_point now)
    {
        Seat& self = seats[seat];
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

    bool Match::AddAction(int seat, const BoardAction& action)
    {
        std::vector<BoardAction>& actions = record.sides[seat].actions;

        // 다시 접속하면서 이미 받은 조작을 또 보낼 수 있음
        if (action.sequence < actions.size())
        {
            return true;
        }

        // 웨이브가 바뀌는 순간에는 앞 웨이브의 조작이 늦게 올 수 있음, 시점은 뒤로 돌아가지 않음
        const BoardAction previous = actions.empty() ? BoardAction{} : actions.back();
        bool inOrder = action.wave > previous.wave || (action.wave == previous.wave && action.tick >= previous.tick);
        if (action.sequence != actions.size() || actions.size() >= MaxActions
            || action.wave < 1 || action.wave > wave || inOrder == false
            || action.tick > seats[seat].combatLimits[action.wave - 1].count() * TicksPerSecond / 1000 + 1
            || action.type > ActionType::Retire || action.from >= BoardSlots || action.to >= BoardSlots)
        {
            return false;
        }

        if (action.type == ActionType::Replace || action.type == ActionType::Discard || action.type == ActionType::Retire)
        {
            seats[seat].retireActions++;
        }

        actions.push_back(action);
        SendActionsOf(seat);
        return true;
    }

    // AddResult - 전투 결과를 받음, 있을 수 없는 값이면 false
    // 전투를 서버가 다시 계산하지는 않으므로, 범위 안에서 속인 값은 걸러 내지 못함
    bool Match::AddResult(int seat, const WaveResult& result, Clock::time_point now)
    {
        Seat& self = seats[seat];
        bool duplicate = result.wave >= 1 && (result.wave < wave || (result.wave == wave && self.hasResult));
        if (duplicate)
        {
            return true;
        }

        Milliseconds combat{result.combatMs};
        Milliseconds limit = self.combatLimits[wave - 1];
        if (result.wave != wave || phase != MatchPhase::Fighting
            || combat > limit + ClockTolerance
            || combat > Since(phaseStart, now) + ClockTolerance      // 시작한 지 5초인데 10초 싸웠을 수 없음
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

    // Settle - 두 사람의 결과를 함께 반영하고, 승부가 났으면 끝냄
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

        SendStateOf(0);
        SendStateOf(1);

        const Seat& first = seats[0];
        const Seat& second = seats[1];
        if ((first.life == 0) != (second.life == 0))
        {
            Finish(first.life == 0 ? 1 : 0, EndReason::Life);
        }
        else if (first.life == 0 || wave == WaveCount)
        {
            // 둘 다 무너졌거나 둘 다 끝까지 버팀 -> 피해 합계, 전투 시간 합계 순으로 적은 쪽이 이김
            // 하우스 룰은 라이프를 회복하거나 내는 카드가 있으므로 남은 라이프부터 비교함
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
                FinishVoid(EndReason::CombatTime);
                record.sides[0].outcome = Outcome::Draw;
                record.sides[1].outcome = Outcome::Draw;
            }
        }
    }

    // Fail - 규칙에 어긋난 행동을 보낸 사람을 지게 함 (실제로 끝내는 일은 Update가 함)
    void Match::Fail(int seat, EndReason reason)
    {
        if (seats[seat].failed == false)
        {
            seats[seat].failed = true;
            seats[seat].failReason = reason;
        }
    }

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

    void Match::FinishVoid(EndReason reason)
    {
        finished = true;
        record.reason = reason;
    }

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
        while (seats[1 - seat].connected && self.delivered < actions.size()
            && (actions[self.delivered].wave < wave || IsRevealed()))
        {
            SendTo(1 - seat, EncodeOpponentAction(actions[self.delivered]));
            self.delivered++;
        }
    }
}
