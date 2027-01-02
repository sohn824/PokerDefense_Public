using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    // 하우스 룰 카드의 등급 (카드마다 정해져 있고, 이름과 색은 유닛 희귀도의 것을 씀)
    public enum HouseGrade
    {
        // 수치만 올리는 카드
        Common,
        // 조건이나 가벼운 페널티가 있는 카드
        Rare,
        // 모든 유닛이나 보스에게 두루 듣거나 후보를 바꾸는 카드
        Epic,
        // 효과나 페널티가 큰 카드
        Legendary,
        // 규칙을 바꾸는 카드 (판마다 한 번만 고를 수 있음)
        Mythic,
    }

    // 하우스 룰 카드가 더하는 값의 종류
    public enum HouseStat
    {
        // 원페어·투페어 계열 공격력
        PairPower,
        // 트리플·풀하우스·포카드·파이브카드 계열 공격력
        SetPower,
        // 스트레이트 계열 공격 속도
        StraightRate,
        // 플러시 계열 사거리
        FlushRange,
        // 다중 공격 수와 산탄 수
        Spread,
        // 한 번에 한 적만 맞히는 유닛의 공격력
        SinglePower,
        // 폭발 반경과 관통 길이
        Area,
        // 모든 유닛 공격력
        AllPower,
        // 스트레이트·플러시 계열 공격력
        StraightFlushPower,
        // 모든 유닛 사거리
        AllRange,
        // 보스가 아닌 적의 체력과 수
        EnemyHp,
        EnemyCount,
        // 보스 웨이브를 클리어할 때마다 받는 조커
        BossJokers,
        // 시간 초과 때 깎는 라이프
        LifeDamage,
        // 고르는 즉시 받는 조커
        InstantJokers,
        // 손패마다 교체할 수 있는 장수
        Exchange,
        // 플러시 계열 공격력
        FlushPower,
        // 보스에게 주는 피해
        BossPower,
        // 체력이 많이 남은 적에게 주는 피해
        OpeningPower,
        // 유닛마다 다섯 번째 공격의 피해
        RiverPower,
        // ★3 유닛 공격력
        MaxStarPower,
        // 모든 유닛 공격 속도
        AllRate,
        // 웨이브 제한 시간 (초)
        TimeLimit,
        // 고르는 즉시 회복하는 라이프
        InstantLife,
        // 시간 초과로 라이프를 잃을 때마다 받는 조커
        LossJokers,
        // 교체를 적게 하고 손패를 확정한 웨이브의 모든 유닛 공격력
        StandPatPower,
        // 이번 손패와 같은 족보 계열 유닛의 공격력
        HotHandPower,
        // 라이프가 적을 때 모든 유닛 공격력
        ShortStackPower,
        // 상하좌우에 같은 족보 계열이 있는 유닛의 공격력
        MatePower,
        // 보드에 놓인 유닛 종류 하나마다 모든 유닛 공격력
        KindPower,
        // 자기 계열이 아닌 족보 계열의 효과를 받는 비율
        WildFamily,
        // 보스가 아닌 적을 바로 처치하는 남은 체력 비율
        FoldHp,
        // 플러시 이상으로 확정한 웨이브에 모든 유닛의 공격 속도에 곱하는 배율 (1을 뺀 값)
        BigHandRate,
        // 정해진 웨이브마다 클리어하면 받는 조커
        WaveJokers,
        // 보드의 같은 계열 유닛 하나마다 그 계열 공격력
        PairCrowdPower,
        SetCrowdPower,
        StraightCrowdPower,
        FlushCrowdPower,
        // 보드의 하이카드 유닛 하나마다 하이카드 유닛 공격력
        HighCardPower,
        // 한 번에 여러 적을 맞히는 유닛의 공격력
        MultiPower,
        // 체력이 적게 남은 적에게 주는 피해
        ValuePower,
        // 일반 등급 유닛을 소환한 웨이브마다 쌓이는 일반 등급 유닛 공격력
        AntePower,
        // 낮은 족보로 확정한 웨이브의 모든 유닛 공격력
        BluffPower,
        // 라이프가 가득 차 있을 때 모든 유닛 공격력
        DeepStackPower,
        // 보드의 빈칸 하나마다 모든 유닛 공격력
        EmptyPower,
        // 웨이브 초반 모든 유닛 공격 속도
        StealRate,
        // 웨이브 막바지 모든 유닛 공격력
        LastCallPower,
        // 연속으로 클리어한 웨이브마다 모든 유닛 공격력
        RushPower,
        // 보드 네 모서리에 있는 유닛의 공격 속도
        CornerRate,
        // 보드에 같은 유닛이 3기 이상인 세트 계열 유닛의 최종 공격력에 곱하는 배율 (코어, 1을 뺀 값)
        TripsScale,
        // 정해진 공격마다 한 번 더 쏨 (1이면 켜짐)
        DoubleTap,
        // 처치하고 남은 피해가 뒤의 적에게 넘어감 (1이면 켜짐)
        Overkill,
        // 정해진 웨이브마다 소환 유닛이 ★2로 나옴 (1이면 켜짐)
        DoubleUp,
        // 패배할 때 한 번 이어 가는 라이프
        ReEntry,
        // 후보에 일반 카드가 나오지 않음 (1이면 켜짐)
        NoCommon,
        // 고른 카드의 페널티가 줄어드는 비율
        PenaltyCut,
        // 회복할 수 있는 최대 라이프 (줄어들면 지금 라이프도 같은 만큼 깎임)
        MaxLife,
        // 전설과 신화가 후보에 나올 확률
        HighOdds,
        // 스웜, 러너, 탱커에게 주는 피해
        SwarmPower,
        RunnerPower,
        TankPower,
        // 조합 전용 유닛과 특수 유닛의 공격력
        ComboPower,
        SpecialPower,
        // 보드의 일반 등급 유닛 하나마다 일반 등급 유닛 공격력
        CommonPower,
        // 보드 맨 윗줄에 있는 유닛의 공격력
        TopRowPower,
        // 보스 웨이브를 클리어할 때마다 받는 퇴장 점수
        BossRetire,
        // 직전 웨이브가 시간 초과였던 웨이브의 모든 유닛 공격력
        TiltPower,
        // 5장을 모두 교체하고 확정한 웨이브의 모든 유닛 공격력
        ColdCallPower,
        // 조커를 넣어 확정한 웨이브의 모든 유닛 공격력
        WildDrawPower,
        // 전투 전에 유닛을 퇴장시킨 웨이브의 모든 유닛 공격력
        MuckPower,
        // 보스 웨이브의 모든 유닛 공격 속도
        FinalTableRate,
        // 남은 적이 적을 때의 피해
        DeadMoneyPower,
        // 아직 맞지 않은 적에게 주는 피해
        OverbetPower,
        // 퇴장할 때 받는 퇴장 점수
        RetireRate,
        // 같은 계열 손패를 연속으로 확정할 때마다 모든 유닛 공격력
        HandStreakPower,
        // 유닛으로 꽉 찬 가로줄의 공격 속도
        FullRingRate,
        // 양옆에 모두 유닛이 있는 유닛의 공격력
        SqueezePower,
        // 웨이브 초반 적이 받는 피해
        EarlyPower,
        // 고르는 즉시 랭크가 오르는 유닛 수
        InstantPromote,
        // 조커 1장을 받는 데 필요한 퇴장 점수
        RetireGoal,
        // 고른 뒤 클리어한 웨이브마다 쌓이는 모든 유닛 공격력
        PotPower,
        // 이번 손패로 소환한 유닛의 공격력에 곱하는 배율 (1을 뺀 값)
        HeroPower,
        // 손패마다 교체를 한 번만 할 수 있음 (1이면 한 번, 인슈어런스로 줄면 두 번)
        ExchangeTurns,
        // 정해진 웨이브마다 같은 유닛을 2기 소환함 (1이면 켜짐)
        SummonTwice,
        // 이후 고르는 일반과 희귀 카드의 이로운 값이 2배 (1이면 켜짐)
        DoubleStack,

        // 코어 - 다른 공격력 효과를 모두 더한 뒤에 곱하는 배율 (1을 뺀 값, 한 번만 고름)
        // 보드에 정확히 2기 있는 페어 계열 유닛
        PocketScale,
        // 일반 등급 유닛
        UpsetScale,
        // 가로로 이어진 스트레이트 계열 유닛 (한 줄을 다 이으면 커짐)
        ConnectorScale,
        // 상하좌우가 모두 빈 유닛
        IsolatedScale,
        // 시작 라이프보다 줄어든 라이프 1마다 모든 유닛
        ChipScale,
        // 가진 조커 1장마다 모든 유닛
        JokerBankScale,
        // 플러시 계열 유닛에게 맞은 적이 잠시 모든 유닛에게 받는 피해
        MonotoneScale,
    }

    /**
     * HouseCard
     *
     * 하우스 룰 모드에서 고르는 카드 한 종류의 정의 (등급, 이로운 값 하나와 페널티 하나)
     * 배율은 더할 값으로 적음 (0.25 = +25%)
     * 페널티가 있는 카드는 같은 등급의 일반 카드보다 이로운 값이 큼
     */
    public sealed class HouseCard
    {
        // 한 번에 보여주는 후보 수
        public const int OfferSize = 3;

        public static readonly IReadOnlyList<HouseCard> All = new[]
        {
            Common("pair_table", HouseStat.PairCrowdPower, 0.02f),
            Common("set_table", HouseStat.SetCrowdPower, 0.02f),
            Common("straight_table", HouseStat.StraightRate, 0.1f),
            Common("straight_draw", HouseStat.StraightCrowdPower, 0.02f),
            Common("flush_table", HouseStat.FlushRange, 0.2f),
            Common("flush_draw", HouseStat.FlushCrowdPower, 0.02f),
            Common("light_call", HouseStat.HighCardPower, 0.1f),
            Common("single_focus", HouseStat.SinglePower, 0.17f),
            Common("multiway_pot", HouseStat.MultiPower, 0.1f),
            Common("big_pot", HouseStat.Area, 0.1f),
            Common("house_edge", HouseStat.AllPower, 0.05f),
            Common("quick_bet", HouseStat.AllRate, 0.04f),
            Common("railbird", HouseStat.AllRange, 0.1f),
            Common("bounty_hunter", HouseStat.BossPower, 0.18f),
            Common("opening_bet", HouseStat.OpeningPower, 0.2f),
            Common("value_bet", HouseStat.ValuePower, 0.1f),
            Common("ante", HouseStat.AntePower, 0.02f),
            Common("triple_barrel", HouseStat.MaxStarPower, 0.2f),
            Common("time_bank", HouseStat.TimeLimit, 0.5f),
            Common("joker_tip", HouseStat.InstantJokers, 1f),
            Common("rebuy", HouseStat.InstantLife, 2f),
            Common("small_ball", HouseStat.SwarmPower, 0.2f),
            Common("chase", HouseStat.RunnerPower, 0.2f),
            Common("heavy_call", HouseStat.TankPower, 0.2f),
            Common("combo_draw", HouseStat.ComboPower, 0.12f),
            Common("premium_hand", HouseStat.SpecialPower, 0.12f),
            Common("early_position", HouseStat.TopRowPower, 0.12f),
            Common("comp", HouseStat.BossRetire, 2f),

            Rare("bad_beat", HouseStat.LossJokers, 1f),
            Rare("bluff", HouseStat.BluffPower, 0.2f),
            Rare("short_stack", HouseStat.ShortStackPower, 0.25f),
            Rare("deep_stack", HouseStat.DeepStackPower, 0.1f),
            Rare("table_mate", HouseStat.MatePower, 0.1f),
            Rare("mixed_game", HouseStat.KindPower, 0.008f),
            Rare("short_handed", HouseStat.EmptyPower, 0.03f),
            Rare("last_call", HouseStat.LastCallPower, 0.25f),
            Rare("tilt", HouseStat.TiltPower, 0.4f),
            Rare("cold_call", HouseStat.ColdCallPower, 0.15f),
            Rare("wild_draw", HouseStat.WildDrawPower, 0.25f),
            Rare("muck", HouseStat.MuckPower, 0.12f),
            Rare("final_table", HouseStat.FinalTableRate, 0.15f),
            Rare("underdog", HouseStat.CommonPower, 0.1f),
            Rare("dead_money", HouseStat.DeadMoneyPower, 0.3f),
            Rare("overbet", HouseStat.OverbetPower, 0.4f),
            Rare("pair_all_in", HouseStat.PairPower, 0.32f).WithPenalty(HouseStat.StraightFlushPower, -0.12f),
            Rare("set_mining", HouseStat.SetPower, 0.28f).WithPenalty(HouseStat.PairPower, -0.12f),
            Rare("gutshot", HouseStat.StraightRate, 0.25f).WithPenalty(HouseStat.SetPower, -0.12f),
            Rare("suited", HouseStat.FlushPower, 0.3f).WithPenalty(HouseStat.PairPower, -0.12f),
            Rare("tight_play", HouseStat.SinglePower, 0.28f).WithPenalty(HouseStat.Spread, -1f),
            Rare("late_position", HouseStat.AllRange, 0.3f).WithPenalty(HouseStat.AllRate, -0.06f),
            Rare("loose_call", HouseStat.InstantJokers, 2f).WithPenalty(HouseStat.MaxLife, -2f),
            Rare("straddle", HouseStat.AllPower, 0.12f).WithPenalty(HouseStat.TimeLimit, -0.5f),
            Rare("rake", HouseStat.AllPower, 0.12f).WithPenalty(HouseStat.RetireRate, -0.5f),

            Epic("stand_pat", HouseStat.StandPatPower, 0.13f),
            Epic("steal", HouseStat.StealRate, 0.2f),
            Epic("river", HouseStat.RiverPower, 0.7f),
            Epic("button", HouseStat.CornerRate, 0.25f),
            Epic("vip_table", HouseStat.HighOdds, 0.5f),
            Epic("hot_streak", HouseStat.HandStreakPower, 0.06f),
            Epic("full_ring", HouseStat.FullRingRate, 0.15f),
            Epic("squeeze", HouseStat.SqueezePower, 0.2f),
            Epic("cooler", HouseStat.EarlyPower, 0.25f),
            Epic("dealers_choice", HouseStat.InstantPromote, 1f),
            Epic("vip_comp", HouseStat.RetireGoal, -2f),
            Epic("splash_the_pot", HouseStat.Spread, 3f).WithPenalty(HouseStat.SinglePower, -0.1f),
            Epic("slow_play", HouseStat.TimeLimit, 2f).WithPenalty(HouseStat.AllRate, -0.08f),
            Epic("speed_table", HouseStat.AllRate, 0.13f).WithPenalty(HouseStat.TimeLimit, -1.5f),
            Epic("glass_cannon", HouseStat.AllPower, 0.16f).WithPenalty(HouseStat.AllRange, -0.15f),
            Epic("marker", HouseStat.AllPower, 0.25f).WithPenalty(HouseStat.MaxLife, -5f),
            Epic("knockout", HouseStat.BossPower, 0.6f).WithPenalty(HouseStat.EnemyHp, 0.1f),
            Epic("blood_bet", HouseStat.BossJokers, 2f).WithPenalty(HouseStat.LifeDamage, 0.75f),

            Legendary("spread_season", HouseStat.Spread, 2f),
            Legendary("hot_hand", HouseStat.HotHandPower, 0.2f),
            Legendary("joker_bank", HouseStat.JokerBankScale, 0.04f),
            Legendary("rush", HouseStat.RushPower, 0.02f),
            Legendary("heads_up", HouseStat.IsolatedScale, 0.7f),
            Legendary("build_the_pot", HouseStat.PotPower, 0.005f),
            Legendary("hero_call", HouseStat.HeroPower, 2f),
            Legendary("upset", HouseStat.UpsetScale, 2f),
            Legendary("pocket_pair", HouseStat.PocketScale, 0.5f),
            Legendary("trips", HouseStat.TripsScale, 0.5f),
            Legendary("connector", HouseStat.ConnectorScale, 0.4f),
            Legendary("monotone", HouseStat.MonotoneScale, 0.4f),
            Legendary("chip_and_a_chair", HouseStat.ChipScale, 0.03f),
            Legendary("blind_all_in", HouseStat.AllPower, 0.35f).WithPenalty(HouseStat.Exchange, -1f),
            Legendary("swarm_night", HouseStat.EnemyHp, -0.45f).WithPenalty(HouseStat.EnemyCount, 0.55f),
            Legendary("heavy_night", HouseStat.EnemyCount, -0.35f).WithPenalty(HouseStat.EnemyHp, 0.3f),
            Legendary("no_change", HouseStat.InstantJokers, 6f).WithPenalty(HouseStat.Exchange, -1f),
            Legendary("under_the_gun", HouseStat.AllPower, 0.4f).WithPenalty(HouseStat.ExchangeTurns, 1f),

            Mythic("wild_table", HouseStat.WildFamily, 0.5f),
            Mythic("fold", HouseStat.FoldHp, 0.1f),
            Mythic("big_hand", HouseStat.BigHandRate, 1f),
            Mythic("house_joker", HouseStat.WaveJokers, 1f),
            Mythic("double_tap", HouseStat.DoubleTap, 1f),
            Mythic("overkill", HouseStat.Overkill, 1f),
            Mythic("double_up", HouseStat.DoubleUp, 1f),
            Mythic("re_entry", HouseStat.ReEntry, 10f),
            Mythic("card_counter", HouseStat.NoCommon, 1f),
            Mythic("insurance", HouseStat.PenaltyCut, 0.5f),
            Mythic("run_it_twice", HouseStat.SummonTwice, 1f),
            Mythic("double_stack", HouseStat.DoubleStack, 1f),
        };

        HouseCard(string id, HouseGrade grade, HouseStat stat, float value)
        {
            Id = id;
            Grade = grade;
            Stat = stat;
            Value = value;
        }

        static HouseCard Common(string id, HouseStat stat, float value) => new HouseCard(id, HouseGrade.Common, stat, value);
        static HouseCard Rare(string id, HouseStat stat, float value) => new HouseCard(id, HouseGrade.Rare, stat, value);
        static HouseCard Epic(string id, HouseStat stat, float value) => new HouseCard(id, HouseGrade.Epic, stat, value);
        static HouseCard Legendary(string id, HouseStat stat, float value) => new HouseCard(id, HouseGrade.Legendary, stat, value);
        static HouseCard Mythic(string id, HouseStat stat, float value) => new HouseCard(id, HouseGrade.Mythic, stat, value);

        HouseCard WithPenalty(HouseStat stat, float amount)
        {
            PenaltyStat = stat;
            Penalty = amount;
            return this;
        }

        public string Id { get; }
        public HouseGrade Grade { get; }

        // 이로운 값의 종류와 크기
        public HouseStat Stat { get; }
        public float Value { get; }

        // 페널티 값의 종류와 크기 (없으면 null과 0)
        public HouseStat? PenaltyStat { get; private set; }
        public float Penalty { get; private set; }

        // id에 맞는 카드 (없으면 예외)
        // 앤티에 합친 세컨드 배럴은 예전 저장을 이어 할 수 있게 앤티로 읽음
        public static HouseCard Of(string id)
        {
            id = id == "second_barrel" ? "ante" : id;

            foreach (HouseCard card in All)
            {
                if (card.Id == id)
                {
                    return card;
                }
            }

            throw new ArgumentException($"알 수 없는 하우스 룰 카드: {id}", nameof(id));
        }

        // waveNumber 웨이브를 앞두고 고를 때 등급이 나올 확률 (HouseGrade 순서, 합 1)
        // 신화는 판마다 몇 장만 만나 판마다 조합이 달라지도록 낮게 둠
        // VIP 테이블 - 전설과 신화의 확률을 키우고, 늘어난 만큼 나머지 등급을 같은 비율로 줄임
        // 카드 카운터 - 일반의 몫을 희귀와 영웅에 나눔 (전설과 신화의 확률은 그대로)
        static float[] OddsFor(int waveNumber, HouseRule rule)
        {
            float[] odds = waveNumber <= 20 ? new[] { 0.61f, 0.28f, 0.077f, 0.03f, 0.003f }
                : waveNumber <= 50 ? new[] { 0.48f, 0.33f, 0.143f, 0.04f, 0.007f }
                : new[] { 0.35f, 0.35f, 0.22f, 0.07f, 0.01f };

            if (rule == null)
            {
                return odds;
            }

            odds[(int)HouseGrade.Common] *= rule.Sum(HouseStat.NoCommon) > 0f ? 0f : 1f;
            odds[(int)HouseGrade.Legendary] *= 1f + rule.Sum(HouseStat.HighOdds);
            odds[(int)HouseGrade.Mythic] *= 1f + rule.Sum(HouseStat.HighOdds);

            float high = odds[(int)HouseGrade.Legendary] + odds[(int)HouseGrade.Mythic];
            float low = odds[(int)HouseGrade.Common] + odds[(int)HouseGrade.Rare] + odds[(int)HouseGrade.Epic];
            for (int grade = 0; grade < (int)HouseGrade.Legendary; grade++)
            {
                odds[grade] *= (1f - high) / low;
            }

            return odds;
        }

        // 한 판에 한 번만 고를 수 있는 카드인지 (신화이거나, 한 장으로 효과나 페널티가 한도에 닿음)
        // rule - 지금까지 고른 카드 (인슈어런스로 페널티가 줄면 두 번 고를 수 있는 카드가 있음)
        public static bool IsOnce(HouseCard card, HouseRule rule)
        {
            return card.Grade == HouseGrade.Mythic || FillsLimit(card.Stat, HouseRule.ValueOf(rule, card))
                || (card.PenaltyStat.HasValue && FillsLimit(card.PenaltyStat.Value, HouseRule.PenaltyOf(rule, card)));
        }

        // amount 한 번으로 stat이 한도에 닿아 두 번째부터는 달라지지 않는지
        static bool FillsLimit(HouseStat stat, float amount)
            => HouseRule.SumAfter(null, stat, amount) == HouseRule.SumAfter(null, stat, amount * 2f);

        // 더 고를 수 없는 카드인지 (이미 고른 신화이거나, 효과나 페널티가 한도에 닿았거나, 교체 장수가 줄어 조건을 채울 수 없음)
        static bool IsUsedUp(HouseCard card, HouseRule rule)
        {
            return rule != null && ((card.Grade == HouseGrade.Mythic && rule.Sum(card.Stat) != 0f)
                || rule.IsMaxed(card.Stat, HouseRule.ValueOf(rule, card))
                || (card.Stat == HouseStat.ColdCallPower && rule.ExchangeLimit < RoundContext.HandSize)
                || (card.PenaltyStat.HasValue && rule.IsMaxed(card.PenaltyStat.Value, card.Penalty)));
        }

        // 라이프가 가득 차 회복할 수 없거나, 라이프를 내면 지는 카드인지
        static bool IsLifeBlocked(HouseCard card, HouseRule rule, int life, int maxLife)
        {
            return (card.Stat == HouseStat.InstantLife && life >= maxLife)
                || (card.PenaltyStat == HouseStat.MaxLife && life + HouseRule.PenaltyOf(rule, card) < 1f);
        }

        // 지금 고를 수 있는 카드인지 (인자는 Offer와 같음)
        public static bool CanPick(HouseCard card, HouseRule rule, int life, int maxLife, bool canPromote)
        {
            return IsUsedUp(card, rule) == false && IsLifeBlocked(card, rule, life, maxLife) == false
                && (card.Stat != HouseStat.InstantPromote || canPromote);
        }

        // 후보 3장 - 판 시드와 지금까지 고른 횟수가 같으면 늘 같음 (이어하기로 다시 뽑을 수 없게)
        // 장마다 등급을 먼저 뽑고 그 등급의 카드에서 고름 (남은 카드가 없으면 한 등급 아래에서 고름)
        // 같은 카드는 한 번만, 페널티 카드는 한 장까지만 나옴
        // rule에서 효과나 페널티가 이미 한도에 닿은 카드는 나오지 않음 (골라도 달라지지 않거나 페널티 없이 이득만 받으므로)
        // life, maxLife - 지금 라이프와 최대 라이프 (고를 수 없는 라이프 카드가 나오지 않게 함)
        // canPromote - 보드에 랭크를 올릴 수 있는 유닛이 있는지 (없으면 딜러스 초이스가 나오지 않음)
        public static HouseCard[] Offer(int seed, int pickCount, int waveNumber, HouseRule rule = null, int life = 1, int maxLife = int.MaxValue,
            bool canPromote = true)
        {
            var random = new Random(unchecked(seed * 486187739 + pickCount * 16777619));
            float[] odds = OddsFor(waveNumber, rule);
            var pool = new List<HouseCard>(All);
            pool.RemoveAll(card => CanPick(card, rule, life, maxLife, canPromote) == false);
            var offer = new HouseCard[OfferSize];

            for (int i = 0; i < offer.Length; i++)
            {
                double roll = random.NextDouble();
                HouseGrade grade = HouseGrade.Common;
                while (grade < HouseGrade.Mythic && roll >= odds[(int)grade])
                {
                    roll -= odds[(int)grade];
                    grade++;
                }

                List<HouseCard> choices = pool.FindAll(card => card.Grade == grade);

                while (choices.Count == 0)
                {
                    grade--;
                    choices = pool.FindAll(card => card.Grade == grade);
                }

                HouseCard picked = choices[random.Next(choices.Count)];
                pool.RemoveAll(other => other == picked || (picked.PenaltyStat.HasValue && other.PenaltyStat.HasValue));
                offer[i] = picked;
            }

            return offer;
        }
    }
}
