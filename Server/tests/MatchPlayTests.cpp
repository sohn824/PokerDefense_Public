// 대전 진행 테스트 - 족보 판정, 단계와 시간, 숨기기, 규칙 검사, 승패, 재접속
// 시간을 직접 움직이므로 실제로 기다리지 않음

#include <algorithm>
#include <cstring>
#include <memory>

#include "TestSupport.h"
#include "match/Match.h"

using namespace match;
using namespace test;

namespace
{
    using std::chrono::seconds;

    // C#의 HandEvaluator.CategoryOf를 모든 손패에 돌려 얻은 족보별 개수와 해시 (순서까지 같아야 해시가 같음)
    constexpr uint32_t PlainHash = 0x45ac3cdf;
    constexpr uint32_t JokerHash = 0xed6633b4;
    constexpr int PlainCounts[14] = {1302540, 1098240, 123552, 54912, 8160, 5108, 3744, 624, 32, 1020, 1020, 4, 4, 0};
    constexpr int JokerCounts[14] = {0, 169848, 0, 82368, 7812, 2696, 2808, 2496, 124, 1260, 1260, 20, 20, 13};

    struct CategoryTally
    {
        uint32_t hash = 2166136261u;
        int counts[14] = {};

        void Add(HandCategory category)
        {
            hash = (hash ^ static_cast<uint32_t>(category)) * 16777619u;
            counts[static_cast<int>(category)]++;
        }

        bool Matches(uint32_t expectedHash, const int (&expected)[14]) const
        {
            return hash == expectedHash && std::equal(std::begin(counts), std::end(counts), std::begin(expected));
        }
    };

    // 시간을 직접 움직이는 대전 한 판, 두 사람에게 간 메시지를 모아 둠
    struct Table
    {
        Clock::time_point now = Clock::now();
        std::vector<std::vector<uint8_t>> inbox[2];
        uint16_t sequence[2] = {};
        int extraMs = 0;  // 카드로 늘거나 줄어든 전투 제한 시간
        Match match;

        explicit Table(MatchMode mode = MatchMode::Classic)
            : match(1, mode, {101, 102}, MatchTimes{},
                [this](int seat, const std::vector<uint8_t>& payload) { inbox[seat].push_back(payload); })
        {
            match.Start(now);
            match.OnEntered(0);
            match.OnEntered(1);
        }

        void Advance(Milliseconds time)
        {
            now += time;
            match.Update(now);
        }

        void Send(int seat, const std::vector<uint8_t>& payload)
        {
            MessageType type;
            ReadType(payload, type);
            match.OnMessage(seat, type, payload, now);
        }

        int Count(int seat, MessageType type) const
        {
            return static_cast<int>(std::count_if(inbox[seat].begin(), inbox[seat].end(),
                [type](const std::vector<uint8_t>& payload) { return payload[1] == static_cast<uint8_t>(type); }));
        }

        std::vector<uint8_t> Last(int seat, MessageType type) const
        {
            auto found = std::find_if(inbox[seat].rbegin(), inbox[seat].rend(),
                [type](const std::vector<uint8_t>& payload) { return payload[1] == static_cast<uint8_t>(type); });
            return found == inbox[seat].rend() ? std::vector<uint8_t>{} : *found;
        }

        WaveStart Wave(int seat) const
        {
            WaveStart start;
            CHECK(DecodeWaveStart(Last(seat, MessageType::WaveStart), start));
            return start;
        }

        HandMessage Hand(int seat, const HandPlay& play) const
        {
            WaveStart start = Wave(seat);
            std::array<Card, HandSize> cards;
            CHECK(ApplyPlay(start.deal, play, cards));
            return {start.wave, play, CategoryOf(cards)};
        }

        void Confirm(int seat, const HandPlay& play = {}) { Send(seat, EncodeHandConfirm(Hand(seat, play))); }
        void Ready(int seat) { Send(seat, EncodeReady(Wave(seat).wave)); }

        void Act(int seat, ActionType type, uint16_t tick = 0)
        {
            Send(seat, EncodeBoardAction({Wave(seat).wave, sequence[seat]++, tick, type, 3, 0}));
        }

        void Result(int seat, uint16_t damage, uint32_t combatMs)
        {
            Send(seat, EncodeWaveResult({Wave(seat).wave, damage, combatMs}));
        }

        void StartCombat()
        {
            for (int seat = 0; seat < 2; seat++)
            {
                Confirm(seat);
                Ready(seat);
            }
        }

        // 한 웨이브를 치름, 피해가 있으면 제한 시간까지 싸운 것으로 봄
        void PlayWave(uint16_t damage0, uint16_t damage1, uint32_t clearMs0 = 1000, uint32_t clearMs1 = 1000)
        {
            StartCombat();
            uint32_t limit = WaveSeconds[Wave(0).wave - 1] * 1000 + extraMs;
            now += Milliseconds(limit);
            Result(0, damage0, damage0 > 0 ? limit : clearMs0);
            Result(1, damage1, damage1 > 0 ? limit : clearMs1);
            Advance(seconds(3));
        }

        bool EndedWith(Outcome first, EndReason reason)
        {
            match.Update(now);
            const MatchRecord& record = match.Record();
            Outcome second = first == Outcome::Win ? Outcome::Lose : first == Outcome::Lose ? Outcome::Win : first;
            return match.IsFinished() && record.reason == reason
                && record.sides[0].outcome == first && record.sides[1].outcome == second;
        }
    };
}

// ---------- 손패 ----------

TEST(모든_손패의_족보_판정이_게임과_같다)
{
    CategoryTally plain;
    CategoryTally joker;
    std::array<Card, HandSize> hand;
    for (Card a = 0; a < 52; a++)
        for (Card b = a + 1; b < 52; b++)
            for (Card c = b + 1; c < 52; c++)
                for (Card d = c + 1; d < 52; d++)
                {
                    hand = {a, b, c, d, Joker};
                    joker.Add(CategoryOf(hand));
                    for (Card e = d + 1; e < 52; e++)
                    {
                        hand[4] = e;
                        plain.Add(CategoryOf(hand));
                    }
                }

    CHECK(plain.Matches(PlainHash, PlainCounts));
    CHECK(joker.Matches(JokerHash, JokerCounts));
}

TEST(교체는_바꾼_순서대로_다음_카드를_받는다)
{
    Deal deal{0, 1, 2, 3, 4, 10, 11, 12, 13, 14};
    std::array<Card, HandSize> hand;
    CHECK(ApplyPlay(deal, {{4, 0}, NoSlot}, hand));
    CHECK((hand == std::array<Card, HandSize>{11, 1, 2, 3, 10}));

    // 교체한 자리에 조커를 넣어도 뽑은 카드는 돌아오지 않음
    CHECK(ApplyPlay(deal, {{4, 0}, 4}, hand));
    CHECK((hand == std::array<Card, HandSize>{11, 1, 2, 3, Joker}));

    CHECK(ApplyPlay(deal, {{1, 1}, NoSlot}, hand) == false);
    CHECK(ApplyPlay(deal, {{5}, NoSlot}, hand) == false);
    CHECK(ApplyPlay(deal, {{}, 5}, hand) == false);
}

TEST(나눠_주는_카드는_겹치지_않고_매번_다르다)
{
    Deal previous{};
    for (int i = 0; i < 100; i++)
    {
        Deal deal;
        CHECK(DrawDeal(deal));
        Deal sorted = deal;
        std::sort(sorted.begin(), sorted.end());
        CHECK(std::adjacent_find(sorted.begin(), sorted.end()) == sorted.end());
        CHECK(sorted.back() < FullDeckSize);
        CHECK(deal != previous);
        previous = deal;
    }
}

// ---------- 진행 ----------

TEST(두_사람이_서로_다른_카드로_15웨이브를_치르고_피해가_적은_쪽이_이긴다)
{
    Table table;
    for (int wave = 1; wave <= WaveCount; wave++)
    {
        CHECK(table.match.IsFinished() == false);
        CHECK(table.Wave(0).wave == wave && table.Wave(1).wave == wave);
        CHECK(table.Wave(0).deal != table.Wave(1).deal);
        table.PlayWave(wave == 3 ? 2 : 0, wave == 7 ? 1 : 0);
    }

    CHECK(table.EndedWith(Outcome::Lose, EndReason::Damage));
    const MatchRecord& record = table.match.Record();
    CHECK(record.sides[0].deals.size() == WaveCount && record.sides[1].deals.size() == WaveCount);
    CHECK(record.sides[1].deals.back() == table.Wave(1).deal);
    CHECK(record.sides[0].waves.size() == WaveCount && record.sides[0].waves.back().life == 18);
    CHECK(record.sides[1].waves.back().life == 19);
}

TEST(라이프와_피해와_시간_순으로_승패를_가린다)
{
    Table life;
    life.PlayWave(StartingLife, 5);
    CHECK(life.EndedWith(Outcome::Lose, EndReason::Life));

    // 같은 웨이브에 둘 다 무너지면 넘친 피해까지 비교함
    Table both;
    both.PlayWave(25, 24);
    CHECK(both.EndedWith(Outcome::Lose, EndReason::Damage));

    Table time;
    Table draw;
    for (int wave = 1; wave <= WaveCount; wave++)
    {
        time.PlayWave(0, 0, 1000, wave == 9 ? 1001 : 1000);
        draw.PlayWave(0, 0);
    }

    CHECK(time.EndedWith(Outcome::Win, EndReason::CombatTime));
    CHECK(draw.EndedWith(Outcome::Draw, EndReason::CombatTime));

    Table surrender;
    surrender.Send(0, Encode(MessageType::Surrender));
    CHECK(surrender.EndedWith(Outcome::Lose, EndReason::Surrender));
}

TEST(둘_다_확정하기_전에는_상대의_손패와_조작을_보내지_않는다)
{
    Table table;
    table.PlayWave(0, 0);
    WaveStart start = table.Wave(1);
    table.inbox[1].clear();
    table.sequence[0] = 0;

    // 0번이 손패를 고르고 배치까지 마쳐도 1번은 준비 상태만 앎
    table.Act(0, ActionType::Move);
    table.Confirm(0, {{2, 1}, NoSlot});
    table.Act(0, ActionType::Place);
    table.Ready(0);
    CHECK(table.inbox[1].size() == 2);
    CHECK(table.Count(1, MessageType::OpponentState) == 2);
    OpponentState state;
    CHECK(DecodeOpponentState(table.inbox[1].back(), state));
    CHECK(state.confirmed && state.ready && state.connected && state.life == StartingLife);

    // 확정하는 순간 손패와 밀린 조작을 순서대로 받고, 그 뒤의 조작은 바로 받음
    table.inbox[1].clear();
    std::array<Card, HandSize> cards;
    CHECK(ApplyPlay(start.deal, {}, cards));
    table.Send(1, EncodeHandConfirm({2, {}, CategoryOf(cards)}));
    CHECK(table.inbox[1].size() == 4);
    HandMessage hand;
    CHECK(DecodeHandReveal(table.inbox[1][1], hand));
    CHECK((hand.play.exchanged == std::vector<uint8_t>{2, 1}));
    BoardAction action;
    CHECK(DecodeOpponentAction(table.inbox[1][2], action) && action.type == ActionType::Move);
    CHECK(DecodeOpponentAction(table.inbox[1][3], action) && action.type == ActionType::Place && action.sequence == 1);
    table.Act(0, ActionType::Move);
    CHECK(table.Count(1, MessageType::OpponentAction) == 3);
}

TEST(준비_시간을_넘기면_추가_시간을_깎고_다_쓰면_대신_확정한다)
{
    Table table;

    // 첫 웨이브의 준비 시간은 35초
    // 0번은 바로, 1번은 55초에 준비 -> 1번만 추가 시간 20초를 씀
    table.Confirm(0);
    table.Ready(0);
    table.Advance(seconds(55));
    CHECK(table.Count(0, MessageType::CombatStart) == 0);
    table.Confirm(1);
    table.Ready(1);
    CHECK(table.Count(0, MessageType::CombatStart) == 1);
    table.Result(0, 0, 0);
    table.Result(1, 0, 0);
    table.Advance(seconds(3));
    CHECK(table.Wave(0).prepareMs == 30000 && table.Wave(0).bankMs == 60000 && table.Wave(1).bankMs == 40000);

    // 1번은 30 + 40초(여유 2초)가 지나면 처음 받은 손패로 확정됨
    table.Confirm(0, {{0}, NoSlot});
    table.Ready(0);
    table.Advance(Milliseconds(71900));
    CHECK(table.Count(1, MessageType::CombatStart) == 1);
    table.Advance(Milliseconds(100));
    CHECK(table.Count(1, MessageType::CombatStart) == 2);
    HandConfirmed confirmed;
    CHECK(DecodeHandConfirmed(table.Last(1, MessageType::HandConfirmed), confirmed));
    CHECK(confirmed.automatic && confirmed.hand.play.exchanged.empty());

    // 한발 늦게 도착한 확정과 준비는 잘못이 아님
    table.Confirm(1, {{1}, NoSlot});
    table.Ready(1);
    table.Result(0, 0, 0);
    table.Result(1, 0, 0);
    table.Advance(seconds(3));
    CHECK(table.match.IsFinished() == false);
    CHECK(table.Wave(1).wave == 3 && table.Wave(1).bankMs == 0);
}

// ---------- 규칙 검사 ----------

TEST(규칙에_어긋난_메시지를_보내면_진다)
{
    auto loses = [](const std::function<void(Table&)>& cheat)
    {
        Table table;
        cheat(table);
        return table.EndedWith(Outcome::Lose, EndReason::InvalidPlay);
    };

    // 손패 - 족보를 속임, 같은 자리를 두 번 바꿈, 없는 조커를 씀, 확정하지 않고 준비함
    CHECK(loses([](Table& table) { HandMessage hand = table.Hand(0, {}); hand.category = HandCategory::FiveOfAKind; table.Send(0, EncodeHandConfirm(hand)); }));
    CHECK(loses([](Table& table) { HandMessage hand = table.Hand(0, {}); hand.play.exchanged = {1, 1}; table.Send(0, EncodeHandConfirm(hand)); }));
    CHECK(loses([](Table& table) { table.Confirm(0, {{}, 0}); }));
    CHECK(loses([](Table& table) { table.Ready(0); }));

    // 조작 - 순서 번호를 건너뜀, 없는 칸, 없는 종류, 아직 오지 않은 웨이브
    CHECK(loses([](Table& table) { table.Send(0, EncodeBoardAction({1, 1, 0, ActionType::Move, 0, 1})); }));
    CHECK(loses([](Table& table) { table.Send(0, EncodeBoardAction({1, 0, 0, ActionType::Move, 0, 15})); }));
    CHECK(loses([](Table& table) { table.Send(0, EncodeBoardAction({1, 0, 0, static_cast<ActionType>(8), 0, 1})); }));
    CHECK(loses([](Table& table) { table.Send(0, EncodeBoardAction({2, 0, 0, ActionType::Move, 0, 1})); }));

    // 결과 - 전투 전에 보냄, 실제보다 오래 싸웠다고 함, 제한 시간 전에 라이프가 깎임
    CHECK(loses([](Table& table) { table.Result(0, 0, 0); }));
    CHECK(loses([](Table& table) { table.StartCombat(); table.now += seconds(5); table.Result(0, 0, 10000); }));
    CHECK(loses([](Table& table) { table.StartCombat(); table.now += seconds(5); table.Result(0, 1, 5000); }));
}

TEST(조커는_얻을_수_있는_만큼만_쓸_수_있다)
{
    // 5웨이브를 막으면 1장, 못 막으면 0장
    Table table;
    for (int wave = 1; wave <= 5; wave++)
    {
        table.PlayWave(0, wave == 5 ? 1 : 0);
    }

    table.Confirm(0, {{0}, 0});
    CHECK(table.Count(0, MessageType::HandConfirmed) == 6);
    table.Confirm(1, {{}, 0});
    CHECK(table.EndedWith(Outcome::Win, EndReason::InvalidPlay));

    // 유닛을 퇴장시켜 얻는 조커 - 소환한 유닛의 점수 합이 8점이 되기 전에는 없음
    // (족보에 따라 1점이나 4점이므로 실제로 받은 족보로 계산함)
    Table retire;
    int points = 0;
    while (points < RetirePointsPerJoker && retire.Wave(0).wave < 5)
    {
        points += RetirePointsOf(retire.Hand(0, {}).category);
        retire.Act(0, ActionType::Retire);
        retire.Act(0, ActionType::Retire);
        retire.PlayWave(0, 0);
    }

    retire.Confirm(0, {{}, 0});
    retire.match.Update(retire.now);
    CHECK(retire.match.IsFinished() == (points < RetirePointsPerJoker));
}

// ---------- 끊김 ----------

TEST(준비_중에_끊겼다_돌아오면_지금_상황과_놓친_조작을_받는다)
{
    Table table;
    table.PlayWave(0, 0);
    table.StartCombat();
    table.now += seconds(28);
    table.Act(1, ActionType::Move, 10);
    table.Act(1, ActionType::Move, 20);
    table.Result(0, 0, 100);
    table.Result(1, 1, 28000);
    table.Advance(seconds(3));

    // 0번이 끊긴 동안 1번은 확정까지 마침
    table.match.OnDisconnected(0, table.now);
    OpponentState state;
    CHECK(DecodeOpponentState(table.Last(1, MessageType::OpponentState), state) && state.connected == false);
    CHECK(state.totalDamage == 0 && state.totalCombatMs == 1100);  // 두 웨이브의 전투 1초 + 0.1초
    size_t received = table.inbox[0].size();
    table.Act(1, ActionType::Move);
    table.Confirm(1);
    table.Advance(seconds(10));
    CHECK(table.inbox[0].size() == received);

    // 조작을 1개만 받았다고 하면 2번째부터 다시 오고, 이번 웨이브의 조작은 아직 숨김
    WaveStart start = table.Wave(0);
    table.inbox[0].clear();
    table.match.OnResumed(0, 1, table.now);
    MatchState resumed;
    CHECK(DecodeMatchState(table.inbox[0].front(), resumed));
    CHECK(resumed.phase == MatchPhase::Preparing && resumed.phaseMs == 10000);
    CHECK(resumed.wave.wave == 3 && resumed.wave.deal == start.deal);
    CHECK(resumed.life == StartingLife && resumed.nextSequence == 0);
    CHECK(resumed.confirmed == false && resumed.ready == false);
    CHECK(table.Count(0, MessageType::HandReveal) == 0);
    CHECK(table.Count(0, MessageType::OpponentAction) == 1);
    CHECK(DecodeOpponentState(table.Last(0, MessageType::OpponentState), state));
    CHECK(state.confirmed && state.connected && state.life == StartingLife - 1);
    CHECK(DecodeOpponentState(table.Last(1, MessageType::OpponentState), state) && state.connected);
}

TEST(전투와_정산_중에_끊겨도_이어서_할_수_있다)
{
    Table table;
    table.StartCombat();
    table.match.OnDisconnected(0, table.now);
    table.Advance(seconds(20));
    table.Result(1, 0, 15000);
    table.match.OnResumed(0, 0, table.now);
    MatchState state;
    CHECK(DecodeMatchState(table.Last(0, MessageType::MatchState), state));
    CHECK(state.phase == MatchPhase::Fighting && state.phaseMs == 20000);
    CHECK(state.confirmed && state.ready && state.hasResult == false);
    CHECK(table.Count(0, MessageType::HandReveal) == 2);

    // 정산 중에 끊기면 웨이브는 그대로 넘어가고, 돌아와서 다음 웨이브를 받음
    table.Result(0, 0, 15000);
    table.match.OnDisconnected(0, table.now);
    table.Advance(seconds(3));
    table.Advance(seconds(1));
    table.match.OnResumed(0, 0, table.now);
    CHECK(DecodeMatchState(table.Last(0, MessageType::MatchState), state));
    CHECK(state.phase == MatchPhase::Preparing && state.wave.wave == 2 && state.phaseMs == 1000);
    CHECK(table.match.IsFinished() == false);
}

TEST(돌아오지_않으면_지고_둘_다_돌아오지_않으면_무효다)
{
    Table one;
    one.match.OnDisconnected(0, one.now);
    one.Advance(Milliseconds(29999));
    CHECK(one.match.IsFinished() == false);
    one.Advance(Milliseconds(1));
    CHECK(one.EndedWith(Outcome::Lose, EndReason::Disconnected));

    Table both;
    both.match.OnDisconnected(0, both.now);
    both.Advance(seconds(20));
    both.match.OnDisconnected(1, both.now);
    both.Advance(seconds(29));
    CHECK(both.match.IsFinished() == false);
    both.Advance(seconds(1));
    CHECK(both.EndedWith(Outcome::Void, EndReason::Disconnected));

    // 먼저 끊긴 사람의 시간이 다 된 뒤 상대가 돌아오면 상대가 이김
    Table back;
    back.match.OnDisconnected(0, back.now);
    back.Advance(seconds(20));
    back.match.OnDisconnected(1, back.now);
    back.Advance(seconds(15));
    back.match.OnResumed(1, 0, back.now);
    CHECK(back.EndedWith(Outcome::Lose, EndReason::Disconnected));

    // 연결은 있어도 전투 결과를 보내지 않으면 제한 시간 25초 + 여유 5초 + 30초 뒤에 짐
    Table stalled;
    stalled.StartCombat();
    stalled.Result(1, 0, 0);
    stalled.Advance(Milliseconds(59999));
    CHECK(stalled.match.IsFinished() == false);
    stalled.Advance(Milliseconds(1));
    CHECK(stalled.EndedWith(Outcome::Lose, EndReason::Disconnected));
}

// ---------- 하우스 룰 ----------

namespace
{
    uint8_t CardOf(const char* id)
    {
        for (uint8_t card = 0; card < HouseCardCount; card++)
        {
            if (std::strcmp(HouseCards[card].id, id) == 0)
            {
                return card;
            }
        }

        CHECK(false);
        return NoCard;
    }

    // 후보의 첫 자리에 정해 둔 카드가 차례로 나오는 하우스 룰 대전 (다 나오면 검사에 영향이 없는 house_edge)
    struct HouseTable : Table
    {
        std::vector<const char*> cards;

        explicit HouseTable(std::vector<const char*> first)
            : Table(MatchMode::HouseRules), cards(std::move(first))
        {
            match.drawOffer = [this](const std::vector<HouseOffer>& previous, HouseOffer& offer)
            {
                const char* card = previous.size() < cards.size() ? cards[previous.size()] : "house_edge";
                offer.cards = {CardOf(card), CardOf("house_edge"), CardOf("quick_bet")};
                offer.random = 7;
                return true;
            };
        }

        uint8_t PickWave() const
        {
            HouseOfferMessage offer;
            CHECK(DecodeHouseOffer(Last(0, MessageType::HouseOffer), offer));
            return offer.wave;
        }

        void Pick(int seat, uint8_t slot) { Send(seat, EncodeHousePick({PickWave(), slot})); }

        // 한 웨이브를 치르고 0번은 첫 자리, 1번은 house_edge를 고름
        void Next(uint16_t damage0 = 0)
        {
            PlayWave(damage0, 0);
            Pick(0, 0);
            Pick(1, 1);
        }

        bool Fouled() { return EndedWith(Outcome::Lose, EndReason::InvalidPlay); }
    };

    // card를 고른 뒤 웨이브마다 조커를 써서, 반칙이 될 때까지 쓴 수
    // from - 조커를 쓰기 시작하는 웨이브, damage - 그 앞의 웨이브에서 입는 피해
    int JokersFrom(const char* card, int from, uint16_t damage = 0)
    {
        HouseTable table({card});
        table.Next();
        for (int wave = 2; wave < from; wave++)
        {
            table.Next(damage);
        }

        for (int used = 0;; used++)
        {
            table.Confirm(0, {{}, 0});
            if (table.Fouled())
            {
                return used;
            }

            table.Next();
        }
    }
}

TEST(후보는_겹치지_않고_등급_확률대로_나온다)
{
    constexpr int Offers = 20000;
    int grades[5] = {};
    for (int i = 0; i < Offers; i++)
    {
        HouseOffer offer;
        CHECK(DrawOffer({}, offer));
        int penalties = 0;
        for (uint8_t card : offer.cards)
        {
            CHECK(card < HouseCardCount);
            CHECK(card != CardOf("re_entry") && card != CardOf("double_stack") && card != CardOf("vip_table") && card != CardOf("comp") && card != CardOf("ante"));
            CHECK(card != CardOf("pocket_pair") && card != CardOf("upset") && card != CardOf("trips"));
            CHECK(card != CardOf("connector") && card != CardOf("heads_up"));
            CHECK(card != CardOf("monotone") && card != CardOf("chip_and_a_chair") && card != CardOf("joker_bank"));
            grades[static_cast<int>(HouseCards[card].grade)]++;
            penalties += HasPenalty(HouseCards[card]) ? 1 : 0;
        }

        CHECK(penalties <= 1);
        CHECK(offer.cards[0] != offer.cards[1] && offer.cards[1] != offer.cards[2] && offer.cards[0] != offer.cards[2]);
    }

    // 60000장이면 표준편차가 가장 큰 일반도 0.2%포인트라 1%포인트를 벗어날 일이 없음
    constexpr double Expected[5] = {0.48, 0.33, 0.14, 0.04, 0.01};
    for (int grade = 0; grade < 5; grade++)
    {
        CHECK(std::abs(grades[grade] / (Offers * 3.0) - Expected[grade]) < 0.01);
    }

    // 이미 나온 신화는 다시 나오지 않음
    std::vector<HouseOffer> previous(3);
    previous[0].cards = {CardOf("wild_table"), CardOf("fold"), CardOf("big_hand")};
    previous[1].cards = {CardOf("house_joker"), CardOf("double_tap"), CardOf("overkill")};
    previous[2].cards = {CardOf("double_up"), CardOf("run_it_twice"), CardOf("pair_table")};
    for (int i = 0; i < 2000; i++)
    {
        HouseOffer offer;
        CHECK(DrawOffer(previous, offer));
        for (uint8_t card : offer.cards)
        {
            CHECK(HouseCards[card].grade != HouseGrade::Mythic);
        }
    }
}

TEST(둘_다_고르기_전에는_상대의_카드와_손패를_보내지_않는다)
{
    HouseTable table({"marker"});
    table.PlayWave(0, 0);
    HouseOfferMessage offers[2];
    CHECK(DecodeHouseOffer(table.Last(0, MessageType::HouseOffer), offers[0]));
    CHECK(DecodeHouseOffer(table.Last(1, MessageType::HouseOffer), offers[1]));
    CHECK(offers[0].wave == 2 && offers[0].pickMs == 10000);
    CHECK(offers[0].offer.cards == offers[1].offer.cards && offers[0].offer.random == offers[1].offer.random);

    // 라이프를 내는 카드를 골라도 공개하기 전에는 상대가 받는 라이프가 그대로임
    table.inbox[1].clear();
    table.Pick(0, 0);
    CHECK(table.inbox[1].size() == 1);
    OpponentState state;
    CHECK(DecodeOpponentState(table.inbox[1].back(), state) && state.picked && state.life == StartingLife);
    CHECK(table.Wave(0).wave == 1);

    // 고르는 중에 끊었다 돌아와도 후보와 내가 고른 사실을 다시 받음
    table.match.OnDisconnected(0, table.now);
    table.Advance(seconds(4));
    table.match.OnResumed(0, 0, table.now);
    MatchState resumed;
    CHECK(DecodeMatchState(table.Last(0, MessageType::MatchState), resumed));
    CHECK(resumed.phase == MatchPhase::Picking && resumed.picked && resumed.turns.empty() && resumed.wave.wave == 1);
    CHECK(DecodeHouseOffer(table.Last(0, MessageType::HouseOffer), offers[0]) && offers[0].pickMs == 6000);
    table.Pick(0, 1);  // 다시 보낸 것은 무시함

    // 1번은 10초(여유 2초)가 지나면 고를 수 있는 첫 카드로 정해지고, 공개한 뒤 바로 손패를 받음
    table.Advance(Milliseconds(7999));
    CHECK(table.Count(0, MessageType::HouseReveal) == 0);
    table.Advance(Milliseconds(1));
    HouseReveal reveal;
    CHECK(DecodeHouseReveal(table.Last(1, MessageType::HouseReveal), reveal));
    CHECK(reveal.wave == 2 && reveal.slot == 0 && reveal.opponentSlot == 0);
    CHECK(table.Wave(0).wave == 2 && table.Wave(1).wave == 2);
    CHECK(DecodeOpponentState(table.Last(1, MessageType::OpponentState), state) && state.life == 15 && state.picked == false);
    table.Send(1, EncodeHousePick({2, 1}));  // 한발 늦게 도착한 것은 잘못이 아님
    table.match.OnResumed(1, 0, table.now);
    CHECK(DecodeMatchState(table.Last(1, MessageType::MatchState), resumed));
    CHECK(resumed.turns.size() == 1 && resumed.turns[0].opponentCard == CardOf("marker") && resumed.turns[0].random == 7);
    CHECK(table.match.IsFinished() == false);
}

TEST(라이프와_시간과_교체를_바꾸는_카드를_검사에_반영한다)
{
    // 라이프 - 20에서 4를 잃고 +2, 최대 라이프 15로 줄어든 뒤 5를 냄, 가득 차면 회복할 수 없음
    HouseTable life({"rebuy", "marker", "rebuy", "loose_call", "marker", "marker"});
    life.PlayWave(4, 0);
    life.Pick(0, 0);
    life.Pick(1, 1);
    life.Next();
    life.Next();
    life.Next();
    life.Next();
    CHECK(life.match.Record().sides[0].waves.back().life == 13);  // 18 -> 13 -> 15 -> 13
    life.PlayWave(4, 0);  // 13 - 5 - 4 = 4, 5를 내면 짐
    CHECK(life.match.Record().sides[0].waves.back().life == 4);
    life.Pick(1, 1);
    life.Pick(0, 0);
    CHECK(life.Fouled());
    HouseTable full({"rebuy"});
    full.PlayWave(0, 0);
    full.Pick(0, 0);
    CHECK(full.Fouled());

    // 전투 시간 - 바뀐 제한 시간까지 싸우고 조작해도 되고, 그보다 일찍 라이프가 깎이거나 늦게 조작하면 안 됨
    const std::pair<const char*, int> times[] = {{"time_bank", 500}, {"straddle", -500}, {"slow_play", 2000}, {"speed_table", -1500}};
    for (const auto& [card, extra] : times)
    {
        for (int late : {0, 1})
        {
            HouseTable table({card});
            table.Next();
            table.StartCombat();
            int limit = 28000 + extra;
            table.now += Milliseconds(limit);
            table.Act(0, ActionType::Move, static_cast<uint16_t>(limit * 60 / 1000 + 1 + late));
            table.Result(0, 1, limit);
            CHECK(table.Fouled() == (late == 1));
        }

        HouseTable early({card});
        early.Next();
        early.StartCombat();
        early.now += seconds(40);
        early.Result(0, 1, 28000 + extra - 600);
        CHECK(early.Fouled());
    }

    // 교체 장수 - 4장까지, 두 번 고르면 3장까지, 페널티가 한도에 닿으면 고를 수 없음
    HouseTable exchange({"no_change", "blind_all_in", "no_change", "blind_all_in"});
    exchange.Next();
    exchange.Confirm(0, {{0, 1, 2, 3}, NoSlot});
    CHECK(exchange.Count(0, MessageType::HandConfirmed) == 2);
    exchange.Next();
    exchange.Confirm(0, {{0, 1, 2, 3}, NoSlot});
    CHECK(exchange.Fouled());
    HouseTable maxed({"no_change", "blind_all_in", "no_change", "blind_all_in"});
    for (int wave = 1; wave <= 3; wave++)
    {
        maxed.Next();
    }

    CHECK(maxed.match.IsFinished() == false);
    maxed.Next();
    CHECK(maxed.Fouled());
    HouseTable turns({"under_the_gun", "under_the_gun"});
    turns.Next();
    CHECK(turns.match.IsFinished() == false);
    turns.Next();
    CHECK(turns.Fouled());
}

TEST(조커와_퇴장_점수를_바꾸는_카드를_검사에_반영한다)
{
    CHECK(JokersFrom("house_edge", 2) == 0);
    CHECK(JokersFrom("joker_tip", 2) == 1);
    CHECK(JokersFrom("loose_call", 2) == 2);
    CHECK(JokersFrom("no_change", 2) == 7);    // 6장에 5웨이브 보상 1장
    CHECK(JokersFrom("house_joker", 4) == 1);  // 3웨이브
    CHECK(JokersFrom("bad_beat", 4, 1) == 3);  // 막지 못한 2, 3웨이브에 1장씩과 5웨이브 보상 1장
    CHECK(JokersFrom("blood_bet", 6) == 3);    // 5웨이브 보스 보상 1장에 2장

    // 퇴장 점수 - 소환한 유닛의 점수 합과 퇴장 횟수에서 얻을 수 있는 최대 장수
    auto with = [](std::initializer_list<const char*> cards)
    {
        HousePicks picks;
        for (const char* card : cards)
        {
            picks.Add(CardOf(card), StartingLife);
        }

        return picks;
    };

    CHECK(with({}).MaxJokers(0, 7, 9) == 0 && with({}).MaxJokers(0, 8, 9) == 1 && with({}).MaxJokers(0, 8, 1) == 0);
    CHECK(with({"vip_comp"}).MaxJokers(0, 6, 2) == 1 && with({"vip_comp"}).MaxJokers(0, 5, 2) == 0);
    CHECK(with({"dealers_choice"}).MaxJokers(0, 6, 2) == 1);
    CHECK(with({"double_up"}).SummonPoints(HandCategory::HighCard, 5) == 2);
    CHECK(with({"double_up"}).SummonPoints(HandCategory::HighCard, 6) == 1);
    CHECK(with({"double_up"}).SummonPoints(HandCategory::FullHouse, 5) == 4);
    CHECK(with({"run_it_twice"}).SummonPoints(HandCategory::FullHouse, 10) == 8);
    CHECK(with({"run_it_twice", "double_up"}).SummonPoints(HandCategory::HighCard, 10) == 4);
}

TEST(하우스_룰은_남은_라이프부터_비교하고_클래식에서는_고를_수_없다)
{
    // 0번은 피해를 더 입었지만 회복해서 라이프가 더 많음
    HouseTable table({"rebuy", "rebuy"});
    table.PlayWave(4, 1);
    table.Pick(0, 0);
    table.Pick(1, 1);
    for (int wave = 2; wave < WaveCount; wave++)
    {
        table.Next();
    }

    table.PlayWave(0, 0);
    CHECK(table.EndedWith(Outcome::Win, EndReason::LifeLeft));
    const MatchRecord& record = table.match.Record();
    CHECK(record.ranked && record.offers.size() == WaveCount - 1);
    CHECK(record.sides[0].waves[0].card == NoCard && record.sides[0].waves[1].card == CardOf("rebuy"));
    CHECK(record.sides[1].cards.size() == WaveCount - 1);

    Table classic;
    classic.PlayWave(0, 0);
    CHECK(classic.Wave(0).wave == 2 && classic.Count(0, MessageType::HouseOffer) == 0);
    classic.Send(0, EncodeHousePick({3, 0}));
    CHECK(classic.EndedWith(Outcome::Lose, EndReason::InvalidPlay));
}
