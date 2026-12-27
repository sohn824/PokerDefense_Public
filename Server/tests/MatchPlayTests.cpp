// 대전 진행 테스트 - 족보 판정, 단계와 시간, 숨기기, 규칙 검사, 승패, 재접속
// 시간을 직접 움직이므로 실제로 기다리지 않음

#include <algorithm>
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
        Match match{1, {101, 102}, MatchTimes{},
            [this](int seat, const std::vector<uint8_t>& payload) { inbox[seat].push_back(payload); }};

        Table()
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
            uint32_t limit = WaveSeconds[Wave(0).wave - 1] * 1000;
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
