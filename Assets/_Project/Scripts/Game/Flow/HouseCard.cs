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
        // 스트레이트 계열 공격력
        StraightPower,
        // 하이카드 유닛 공격력
        HighCardPower,
        // 한 번에 여러 적을 맞히는 유닛의 공격력
        MultiPower,
        // 체력이 적게 남은 적에게 주는 피해
        ValuePower,
        // ★1, ★2 유닛 공격력
        OneStarPower,
        TwoStarPower,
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
        // 가진 조커 한 장마다 모든 유닛 공격력
        JokerBankPower,
        // 연속으로 클리어한 웨이브마다 모든 유닛 공격력
        RushPower,
        // 상하좌우가 모두 빈 유닛의 공격력
        IsolatedPower,
        // 보드 네 모서리에 있는 유닛의 공격 속도
        CornerRate,
        // 보드에 같은 종류가 여럿인 유닛의 공격력
        TripsPower,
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
            Common("pair_table", HouseStat.PairPower, 0.12f),
            Common("set_table", HouseStat.SetPower, 0.1f),
            Common("straight_table", HouseStat.StraightRate, 0.1f),
            Common("straight_draw", HouseStat.StraightPower, 0.12f),
            Common("flush_table", HouseStat.FlushRange, 0.2f),
            Common("flush_draw", HouseStat.FlushPower, 0.12f),
            Common("light_call", HouseStat.HighCardPower, 0.25f),
            Common("single_focus", HouseStat.SinglePower, 0.17f),
            Common("multiway_pot", HouseStat.MultiPower, 0.1f),
            Common("big_pot", HouseStat.Area, 0.1f),
            Common("house_edge", HouseStat.AllPower, 0.05f),
            Common("quick_bet", HouseStat.AllRate, 0.04f),
            Common("railbird", HouseStat.AllRange, 0.1f),
            Common("bounty_hunter", HouseStat.BossPower, 0.18f),
            Common("opening_bet", HouseStat.OpeningPower, 0.2f),
            Common("value_bet", HouseStat.ValuePower, 0.1f),
            Common("ante", HouseStat.OneStarPower, 0.15f),
            Common("second_barrel", HouseStat.TwoStarPower, 0.15f),
            Common("triple_barrel", HouseStat.MaxStarPower, 0.2f),
            Common("time_bank", HouseStat.TimeLimit, 0.5f),
            Common("joker_tip", HouseStat.InstantJokers, 1f),
            Common("rebuy", HouseStat.InstantLife, 2f),

            Rare("bad_beat", HouseStat.LossJokers, 1f),
            Rare("stand_pat", HouseStat.StandPatPower, 0.13f),
            Rare("bluff", HouseStat.BluffPower, 0.2f),
            Rare("short_stack", HouseStat.ShortStackPower, 0.25f),
            Rare("deep_stack", HouseStat.DeepStackPower, 0.1f),
            Rare("table_mate", HouseStat.MatePower, 0.1f),
            Rare("mixed_game", HouseStat.KindPower, 0.008f),
            Rare("short_handed", HouseStat.EmptyPower, 0.01f),
            Rare("steal", HouseStat.StealRate, 0.2f),
            Rare("last_call", HouseStat.LastCallPower, 0.25f),
            Rare("pair_all_in", HouseStat.PairPower, 0.32f).WithPenalty(HouseStat.StraightFlushPower, -0.12f),
            Rare("set_mining", HouseStat.SetPower, 0.28f).WithPenalty(HouseStat.PairPower, -0.12f),
            Rare("gutshot", HouseStat.StraightRate, 0.25f).WithPenalty(HouseStat.SetPower, -0.12f),
            Rare("suited", HouseStat.FlushPower, 0.3f).WithPenalty(HouseStat.PairPower, -0.12f),
            Rare("tight_play", HouseStat.SinglePower, 0.28f).WithPenalty(HouseStat.Spread, -1f),
            Rare("splash_the_pot", HouseStat.Spread, 3f).WithPenalty(HouseStat.SinglePower, -0.1f),
            Rare("late_position", HouseStat.AllRange, 0.3f).WithPenalty(HouseStat.AllRate, -0.06f),
            Rare("slow_play", HouseStat.TimeLimit, 2f).WithPenalty(HouseStat.AllRate, -0.08f),
            Rare("speed_table", HouseStat.AllRate, 0.13f).WithPenalty(HouseStat.TimeLimit, -1.5f),
            Rare("loose_call", HouseStat.InstantJokers, 2f).WithPenalty(HouseStat.InstantLife, -2f),

            Legendary("river", HouseStat.RiverPower, 0.3f),
            Legendary("spread_season", HouseStat.Spread, 2f),
            Legendary("hot_hand", HouseStat.HotHandPower, 0.2f),
            Legendary("joker_bank", HouseStat.JokerBankPower, 0.015f),
            Legendary("rush", HouseStat.RushPower, 0.02f),
            Legendary("heads_up", HouseStat.IsolatedPower, 0.4f),
            Legendary("button", HouseStat.CornerRate, 0.25f),
            Legendary("trips", HouseStat.TripsPower, 0.18f),
            Legendary("glass_cannon", HouseStat.AllPower, 0.16f).WithPenalty(HouseStat.AllRange, -0.15f),
            Legendary("blind_all_in", HouseStat.AllPower, 0.22f).WithPenalty(HouseStat.Exchange, -1f),
            Legendary("marker", HouseStat.AllPower, 0.25f).WithPenalty(HouseStat.InstantLife, -5f),
            Legendary("knockout", HouseStat.BossPower, 0.6f).WithPenalty(HouseStat.EnemyHp, 0.1f),
            Legendary("swarm_night", HouseStat.EnemyHp, -0.45f).WithPenalty(HouseStat.EnemyCount, 0.55f),
            Legendary("heavy_night", HouseStat.EnemyCount, -0.35f).WithPenalty(HouseStat.EnemyHp, 0.3f),
            Legendary("blood_bet", HouseStat.BossJokers, 2f).WithPenalty(HouseStat.LifeDamage, 0.75f),
            Legendary("no_change", HouseStat.InstantJokers, 4f).WithPenalty(HouseStat.Exchange, -1f),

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
        public static HouseCard Of(string id)
        {
            foreach (HouseCard card in All)
            {
                if (card.Id == id)
                {
                    return card;
                }
            }

            throw new ArgumentException($"알 수 없는 하우스 룰 카드: {id}", nameof(id));
        }

        // waveNumber 웨이브를 앞두고 고를 때 등급이 나올 확률 (일반·희귀·전설·신화 순서, 합 1)
        // 신화는 판마다 몇 장만 만나 판마다 조합이 달라지도록 낮게 둠
        static float[] OddsFor(int waveNumber)
        {
            return waveNumber <= 20 ? new[] { 0.6f, 0.3f, 0.085f, 0.015f }
                : waveNumber <= 50 ? new[] { 0.45f, 0.35f, 0.17f, 0.03f }
                : new[] { 0.3f, 0.38f, 0.27f, 0.05f };
        }

        // 더 고를 수 없는 카드인지 (이미 고른 신화이거나 효과나 페널티가 한도에 닿음)
        static bool IsUsedUp(HouseCard card, HouseRule rule)
        {
            return rule != null && ((card.Grade == HouseGrade.Mythic && rule.Sum(card.Stat) != 0f)
                || rule.IsMaxed(card.Stat, card.Value)
                || (card.PenaltyStat.HasValue && rule.IsMaxed(card.PenaltyStat.Value, card.Penalty)));
        }

        // 라이프가 가득 차 회복할 수 없거나, 라이프를 내면 지는 카드인지
        static bool IsLifeBlocked(HouseCard card, HouseRule rule, int life, int maxLife)
        {
            return (card.Stat == HouseStat.InstantLife && life >= maxLife)
                || (card.PenaltyStat == HouseStat.InstantLife && life + HouseRule.PenaltyOf(rule, card) < 1f);
        }

        // 후보 3장 - 판 시드와 지금까지 고른 횟수가 같으면 늘 같음 (이어하기로 다시 뽑을 수 없게)
        // 장마다 등급을 먼저 뽑고 그 등급의 카드에서 고름 (남은 카드가 없으면 한 등급 아래에서 고름)
        // 같은 카드는 한 번만, 페널티 카드는 한 장까지만 나옴
        // rule에서 효과나 페널티가 이미 한도에 닿은 카드는 나오지 않음 (골라도 달라지지 않거나 페널티 없이 이득만 받으므로)
        // life, maxLife - 지금 라이프와 시작 라이프 (고를 수 없는 라이프 카드가 나오지 않게 함)
        public static HouseCard[] Offer(int seed, int pickCount, int waveNumber, HouseRule rule = null, int life = 1, int maxLife = int.MaxValue)
        {
            var random = new Random(unchecked(seed * 486187739 + pickCount * 16777619));
            float[] odds = OddsFor(waveNumber);
            var pool = new List<HouseCard>(All);
            pool.RemoveAll(card => IsUsedUp(card, rule) || IsLifeBlocked(card, rule, life, maxLife));
            var offer = new HouseCard[OfferSize];
            // 카드 카운터 - 일반을 빼고 남은 등급의 비율대로 뽑음
            float skipped = rule != null && rule.Sum(HouseStat.NoCommon) > 0f ? odds[0] : 0f;

            for (int i = 0; i < offer.Length; i++)
            {
                double roll = skipped + random.NextDouble() * (1f - skipped);
                HouseGrade grade = roll < odds[0] ? HouseGrade.Common
                    : roll < odds[0] + odds[1] ? HouseGrade.Rare
                    : roll < odds[0] + odds[1] + odds[2] ? HouseGrade.Legendary : HouseGrade.Mythic;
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
