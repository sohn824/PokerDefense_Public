using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    // 하우스 룰 카드의 등급 (이름과 색은 유닛 희귀도의 것을 씀, 정수 값이 저장에 들어감)
    public enum HouseGrade
    {
        Rare,
        Legendary,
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
    }

    /**
     * HousePick
     *
     * 하우스 룰 카드 한 장 (카드 종류와 등급)
     * 후보로 보여줄 때와 고른 뒤 저장할 때 같이 씀 (JsonUtility로 저장하므로 public 필드)
     */
    [Serializable]
    public struct HousePick
    {
        public string id;
        public HouseGrade grade;

        public HousePick(string id, HouseGrade grade)
        {
            this.id = id;
            this.grade = grade;
        }
    }

    /**
     * HouseCard
     *
     * 하우스 룰 모드에서 고르는 카드 한 종류의 정의 (이로운 값 하나와 페널티 하나)
     * 값은 등급 순서(희귀·전설·신화)로 적고 배율은 더할 값으로 적음 (0.25 = +25%)
     * 페널티가 있는 카드는 같은 등급의 일반 카드보다 이로운 값이 큼
     */
    public sealed class HouseCard
    {
        // 한 번에 보여주는 후보 수
        public const int OfferSize = 3;

        public static readonly IReadOnlyList<HouseCard> All = new[]
        {
            new HouseCard("pair_table", HouseStat.PairPower, 0.12f, 0.2f, 0.35f),
            new HouseCard("set_table", HouseStat.SetPower, 0.1f, 0.16f, 0.28f),
            new HouseCard("straight_table", HouseStat.StraightRate, 0.1f, 0.16f, 0.28f),
            new HouseCard("flush_table", HouseStat.FlushRange, 0.15f, 0.25f, 0.4f),
            new HouseCard("spread_season", HouseStat.Spread, 1f, 2f, 3f),
            new HouseCard("single_focus", HouseStat.SinglePower, 0.12f, 0.2f, 0.35f),
            new HouseCard("big_pot", HouseStat.Area, 0.06f, 0.1f, 0.16f),
            new HouseCard("house_edge", HouseStat.AllPower, 0.03f, 0.05f, 0.09f),
            new HouseCard("joker_tip", HouseStat.InstantJokers, 1f, 2f, 3f),
            new HouseCard("pair_all_in", HouseStat.PairPower, 0.24f, 0.38f, 0.65f)
                .WithPenalty(HouseStat.StraightFlushPower, -0.08f, -0.12f, -0.2f),
            new HouseCard("splash_the_pot", HouseStat.Spread, 2f, 3f, 4f)
                .WithPenalty(HouseStat.SinglePower, -0.1f, -0.15f, -0.2f),
            new HouseCard("glass_cannon", HouseStat.AllPower, 0.07f, 0.11f, 0.18f)
                .WithPenalty(HouseStat.AllRange, -0.1f, -0.15f, -0.2f),
            new HouseCard("swarm_night", HouseStat.EnemyHp, -0.35f, -0.45f, -0.55f)
                .WithPenalty(HouseStat.EnemyCount, 0.45f, 0.65f, 0.85f),
            new HouseCard("blood_bet", HouseStat.BossJokers, 1f, 2f, 3f)
                .WithPenalty(HouseStat.LifeDamage, 0.5f, 0.75f, 1f),
            new HouseCard("no_change", HouseStat.InstantJokers, 2f, 3f, 5f)
                .WithPenalty(HouseStat.Exchange, -1f, -1f, -2f),
            new HouseCard("flush_draw", HouseStat.FlushPower, 0.1f, 0.16f, 0.28f),
            new HouseCard("bounty_hunter", HouseStat.BossPower, 0.12f, 0.2f, 0.35f),
            new HouseCard("opening_bet", HouseStat.OpeningPower, 0.15f, 0.25f, 0.45f),
            new HouseCard("river", HouseStat.RiverPower, 0.2f, 0.35f, 0.6f),
            new HouseCard("triple_barrel", HouseStat.MaxStarPower, 0.12f, 0.2f, 0.35f),
            new HouseCard("time_bank", HouseStat.TimeLimit, 0.5f, 1f, 1.5f),
            new HouseCard("rebuy", HouseStat.InstantLife, 1f, 2f, 3f),
            new HouseCard("bad_beat", HouseStat.LossJokers, 1f, 1f, 2f),
            new HouseCard("heavy_night", HouseStat.EnemyCount, -0.25f, -0.35f, -0.45f)
                .WithPenalty(HouseStat.EnemyHp, 0.25f, 0.4f, 0.6f),
            new HouseCard("speed_table", HouseStat.AllRate, 0.08f, 0.13f, 0.21f)
                .WithPenalty(HouseStat.TimeLimit, -1f, -1.5f, -2f),
            new HouseCard("stand_pat", HouseStat.StandPatPower, 0.08f, 0.13f, 0.22f),
            new HouseCard("hot_hand", HouseStat.HotHandPower, 0.12f, 0.2f, 0.35f),
            new HouseCard("short_stack", HouseStat.ShortStackPower, 0.1f, 0.16f, 0.28f),
            new HouseCard("table_mate", HouseStat.MatePower, 0.06f, 0.1f, 0.17f),
            new HouseCard("mixed_game", HouseStat.KindPower, 0.005f, 0.008f, 0.014f),
        };

        readonly float[] values;
        float[] penalties;

        HouseCard(string id, HouseStat stat, params float[] values)
        {
            Id = id;
            Stat = stat;
            this.values = values;
        }

        HouseCard WithPenalty(HouseStat stat, params float[] amounts)
        {
            PenaltyStat = stat;
            penalties = amounts;
            return this;
        }

        public string Id { get; }

        // 이로운 값의 종류
        public HouseStat Stat { get; }

        // 페널티 값의 종류 (없으면 null)
        public HouseStat? PenaltyStat { get; private set; }

        public float ValueOf(HouseGrade grade) => values[(int)grade];
        public float PenaltyOf(HouseGrade grade) => penalties == null ? 0f : penalties[(int)grade];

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

        // waveNumber 웨이브를 앞두고 고를 때 등급이 나올 확률 (희귀·전설·신화 순서, 합 1)
        static float[] OddsFor(int waveNumber)
        {
            return waveNumber <= 20 ? new[] { 0.8f, 0.18f, 0.02f }
                : waveNumber <= 50 ? new[] { 0.65f, 0.28f, 0.07f }
                : new[] { 0.45f, 0.4f, 0.15f };
        }

        static bool IsMaxed(HouseCard card, HouseRule rule)
        {
            return rule != null && (rule.IsMaxed(card.Stat, card.ValueOf(HouseGrade.Rare))
                || (card.PenaltyStat.HasValue && rule.IsMaxed(card.PenaltyStat.Value, card.PenaltyOf(HouseGrade.Rare))));
        }

        // 후보 3장 - 판 시드와 지금까지 고른 횟수가 같으면 늘 같음 (이어하기로 다시 뽑을 수 없게)
        // 등급은 장마다 따로 뽑고, 같은 카드는 한 번만, 페널티 카드는 한 장까지만 나옴
        // rule에서 효과나 페널티가 이미 한도에 닿은 카드는 나오지 않음 (골라도 달라지지 않거나 페널티 없이 이득만 받으므로)
        // lifeFull - 라이프가 가득 찼는지 (라이프를 회복하는 카드가 나오지 않음)
        public static HousePick[] Offer(int seed, int pickCount, int waveNumber, HouseRule rule = null, bool lifeFull = false)
        {
            var random = new Random(unchecked(seed * 486187739 + pickCount * 16777619));
            float[] odds = OddsFor(waveNumber);
            var pool = new List<HouseCard>(All);
            pool.RemoveAll(card => IsMaxed(card, rule) || (lifeFull && card.Stat == HouseStat.InstantLife));
            var offer = new HousePick[OfferSize];

            for (int i = 0; i < offer.Length; i++)
            {
                HouseCard card = pool[random.Next(pool.Count)];
                pool.RemoveAll(other => other == card || (card.PenaltyStat.HasValue && other.PenaltyStat.HasValue));

                double roll = random.NextDouble();
                HouseGrade grade = roll < odds[0] ? HouseGrade.Rare
                    : roll < odds[0] + odds[1] ? HouseGrade.Legendary : HouseGrade.Mythic;
                offer[i] = new HousePick(card.Id, grade);
            }

            return offer;
        }
    }
}
