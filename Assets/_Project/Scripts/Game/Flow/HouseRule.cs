using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * HouseMoment
     *
     * 웨이브마다 달라지는 하우스 룰 효과의 조건 (확정한 손패와 라이프)
     * 전투를 시작할 때 정해 CombatContext에 넘기므로 전투 중에는 바뀌지 않음
     */
    public readonly struct HouseMoment
    {
        // 교체를 이만큼까지만 하고 확정하면 스탠드 팻
        public const int StandPatExchanges = 2;

        // 라이프가 이 값 이하면 숏 스택
        public const int ShortStackLife = 10;

        // hand - 확정한 손패의 족보 (아직 확정하지 않았으면 null)
        public HouseMoment(HandCategory? hand, int usedExchanges, int life)
        {
            Hand = hand;
            IsStandPat = hand.HasValue && usedExchanges <= StandPatExchanges;
            IsShortStack = life <= ShortStackLife;
        }

        public HandCategory? Hand { get; }
        public bool IsStandPat { get; }
        public bool IsShortStack { get; }
    }

    /**
     * HouseRule
     *
     * 하우스 룰 모드에서 지금까지 고른 카드의 합산 값
     * 같은 종류의 값은 곱하지 않고 더하고, 합산 뒤 하한과 상한을 적용함
     * 유닛·적 에셋은 바꾸지 않고 CombatContext가 값을 읽을 때 적용함
     * 고른 카드가 없거나 클래식 모드면 null
     *
     * 족보 계열 - 족보 유닛은 자기 족보, 조합 전용 유닛은 재료의 족보를 따름
     * 재료의 계열이 여럿이면 모두 적용함 (예: 페어와 스트레이트 재료면 두 효과를 다 받음)
     */
    public sealed class HouseRule
    {
        // 공격력·공격 속도·적 체력 배율의 하한
        const float MinMultiplier = 0.3f;
        const float MinRange = 1f;
        const int MinExchange = 2;

        // 웨이브마다 카드를 골라 값이 계속 쌓이므로 밸런스나 성능이 망가지지 않게 두는 한도
        // 배율은 1을 뺀 값으로 적음 (적 수 1.5면 2.5배)
        // 공격력은 적 체력도 함께 올라 상쇄되므로 상한을 두지 않음 (하한은 MinMultiplier)
        const float MaxEnemyCount = 1.5f;
        const float MinEnemyCount = -0.6f;
        const float MaxSpread = 4f;
        const float MaxRate = 2.5f;
        const float MaxArea = 1f;
        const float MaxFlushRange = 2f;
        const float MinAllRange = -1f;
        const float MaxLifeDamage = 2f;
        const float MaxBossJokers = 3f;
        const float MaxLossJokers = 3f;
        // 제한 시간은 초 단위
        const float MinTimeLimit = -5f;
        const float MaxTimeLimit = 6f;

        // 남은 체력이 이 비율 이상인 적에게 OpeningPower를 적용함
        public const float OpeningHp = 0.8f;

        // RiverPower를 적용하는 공격 간격 (5면 다섯 번째 공격마다)
        public const int RiverShots = 5;

        // 카드를 고를 때마다 늘어나는 적 체력 (보스 포함, 쌓인 효과를 상쇄하는 난이도 보정)
        // 카드가 적은 초반 보스는 조금만, 효과가 많이 쌓인 후반은 크게 오르도록 고른 횟수의 제곱을 더함
        const float EnemyHpPerPick = 0.025f;
        const float EnemyHpGrowth = 0.0014f;

        [Flags]
        enum Family
        {
            None = 0,
            Pair = 1,
            Set = 2,
            Straight = 4,
            Flush = 8,
        }

        static readonly int StatCount = Enum.GetValues(typeof(HouseStat)).Length;

        readonly float[] sums = new float[StatCount];
        readonly Dictionary<UnitDefinition, Family> families = new Dictionary<UnitDefinition, Family>();

        // table이 없으면 족보 계열 효과는 적용되지 않음
        public HouseRule(IReadOnlyList<HousePick> picks, HandUnitTable table)
        {
            foreach (HousePick pick in picks)
            {
                HouseCard card = HouseCard.Of(pick.id);
                sums[(int)card.Stat] += card.ValueOf(pick.grade);

                if (card.PenaltyStat.HasValue)
                {
                    sums[(int)card.PenaltyStat.Value] += card.PenaltyOf(pick.grade);
                }
            }

            EnemyHpBonus = EnemyHpBonusFor(picks.Count);

            if (table != null)
            {
                FindFamilies(table);
            }
        }

        // stat의 합산 값 (하한과 상한을 적용한 값, 배율은 1을 뺀 값)
        public float Sum(HouseStat stat) => Limit(stat, sums[(int)stat]);

        // rule에 amount를 더 쌓은 뒤의 stat 합산 값 (rule이 null이면 처음 고르는 것)
        public static float SumAfter(HouseRule rule, HouseStat stat, float amount)
        {
            return Limit(stat, (rule == null ? 0f : rule.sums[(int)stat]) + amount);
        }

        // amount를 더 쌓아도 합산 값이 달라지지 않는지 (한도에 닿음)
        public bool IsMaxed(HouseStat stat, float amount) => Limit(stat, sums[(int)stat] + amount) == Sum(stat);

        static float Limit(HouseStat stat, float value)
        {
            switch (stat)
            {
                case HouseStat.PairPower:
                case HouseStat.SetPower:
                case HouseStat.SinglePower:
                case HouseStat.AllPower:
                case HouseStat.StraightFlushPower:
                case HouseStat.EnemyHp:
                    return Mathf.Max(MinMultiplier - 1f, value);
                case HouseStat.Spread:
                    return Mathf.Min(MaxSpread, value);
                case HouseStat.EnemyCount:
                    return Mathf.Clamp(value, MinEnemyCount, MaxEnemyCount);
                case HouseStat.StraightRate:
                case HouseStat.AllRate:
                    return Mathf.Min(MaxRate, value);
                case HouseStat.Area:
                    return Mathf.Min(MaxArea, value);
                case HouseStat.FlushRange:
                    return Mathf.Min(MaxFlushRange, value);
                case HouseStat.AllRange:
                    return Mathf.Max(MinAllRange, value);
                case HouseStat.LifeDamage:
                    return Mathf.Min(MaxLifeDamage, value);
                case HouseStat.BossJokers:
                    return Mathf.Min(MaxBossJokers, value);
                case HouseStat.LossJokers:
                    return Mathf.Min(MaxLossJokers, value);
                case HouseStat.TimeLimit:
                    return Mathf.Clamp(value, MinTimeLimit, MaxTimeLimit);
                case HouseStat.Exchange:
                    return Mathf.Max(MinExchange - RoundContext.HandSize, value);
                default:
                    return value;
            }
        }

        // 카드를 고른 횟수만큼 늘어난 적 체력 (보스 포함, 0.06 = +6%)
        public float EnemyHpBonus { get; }

        // 카드를 pickCount장 골랐을 때의 적 체력 증가
        public static float EnemyHpBonusFor(int pickCount) => pickCount * (EnemyHpPerPick + pickCount * EnemyHpGrowth);

        // 다중 공격(Multi)의 동시 타격 수와 산탄(Shotgun)의 탄 수에 더하는 값 (한 적에게 맞는 최대 탄 수는 그대로)
        public int SpreadBonus => Mathf.RoundToInt(Sum(HouseStat.Spread));

        // 폭발 반경과 관통 길이 배율
        public float AreaScale => 1f + Sum(HouseStat.Area);

        // 보스가 아닌 적의 수 배율 (수가 바뀌어도 같은 시간에 걸쳐 나오도록 나오는 간격을 맞춤)
        public float EnemyCount => 1f + Sum(HouseStat.EnemyCount);

        // 시간 초과 때 깎는 라이프 배율 (보스를 놓쳐 지는 규칙은 그대로)
        public float LifeDamage => 1f + Sum(HouseStat.LifeDamage);

        // 보스 웨이브를 클리어할 때 더 받는 조커
        public int BossJokers => Mathf.RoundToInt(Sum(HouseStat.BossJokers));

        // 시간 초과로 라이프를 잃을 때 받는 조커
        public int LossJokers => Mathf.RoundToInt(Sum(HouseStat.LossJokers));

        // 손패마다 교체할 수 있는 장수
        public int ExchangeLimit => RoundContext.HandSize + Mathf.RoundToInt(Sum(HouseStat.Exchange));

        // 적 종류에 맞는 체력 배율
        // 난이도 보정은 카드 효과에 곱함 (더하면 스웜 나이트의 체력 감소가 후반으로 갈수록 묽어짐)
        public float EnemyHpOf(EnemyType type)
        {
            float card = type == EnemyType.Boss ? 1f : 1f + Sum(HouseStat.EnemyHp);
            return card * (1f + EnemyHpBonus);
        }

        // 합산 값을 적용해 실제로 나오는 적 수 (rule이 없거나 보스면 웨이브에 적힌 수 그대로)
        public static int CountOf(WaveDefinition.SpawnEntry entry, HouseRule rule)
        {
            return rule == null || entry.enemy.Type == EnemyType.Boss
                ? entry.count
                : Mathf.Max(1, Mathf.RoundToInt(entry.count * rule.EnemyCount));
        }

        // 합산 값을 적용한 웨이브 제한 시간 (rule이 없으면 웨이브에 적힌 시간 그대로)
        public static float TimeLimitOf(WaveDefinition wave, HouseRule rule)
        {
            return rule == null ? wave.TimeLimit : wave.TimeLimit + rule.Sum(HouseStat.TimeLimit);
        }

        // 맞는 적과 공격 순서에 따라 공격력 배율에 더하는 값
        // shotCount - 때리는 유닛이 이번 전투에서 쏜 횟수 (이번 공격 포함)
        public float HitBonusOf(EnemyInstance enemy, int shotCount)
        {
            float bonus = enemy.Definition.Type == EnemyType.Boss ? Sum(HouseStat.BossPower) : 0f;

            if (enemy.Hp >= enemy.MaxHp * OpeningHp)
            {
                bonus += Sum(HouseStat.OpeningPower);
            }

            if (shotCount % RiverShots == 0)
            {
                bonus += Sum(HouseStat.RiverPower);
            }

            return bonus;
        }

        // 이번 웨이브의 조건에 따라 공격력 배율에 더하는 값
        public float MomentBonusOf(UnitDefinition unit, HouseMoment moment)
        {
            float bonus = moment.IsStandPat ? Sum(HouseStat.StandPatPower) : 0f;

            if (moment.IsShortStack)
            {
                bonus += Sum(HouseStat.ShortStackPower);
            }

            if (moment.Hand.HasValue && (FamilyOf(unit) & FamilyOf(moment.Hand.Value)) != 0)
            {
                bonus += Sum(HouseStat.HotHandPower);
            }

            return bonus;
        }

        // unit이 slot에 있을 때 상하좌우의 유닛에 따라 공격력 배율에 더하는 값
        // slot이 음수면 아직 놓지 않은 유닛이라 0
        public float MateBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            float bonus = Sum(HouseStat.MatePower);
            return bonus != 0f && slot >= 0 && HasMate(FamilyOf(unit), slots, slot) ? bonus : 0f;
        }

        // 보드에 놓인 유닛 종류 수에 따라 모든 유닛의 공격력 배율에 더하는 값 (랭크가 달라도 같은 종류)
        public float KindBonusOf(IReadOnlyList<UnitInstance> slots)
        {
            float bonus = Sum(HouseStat.KindPower);
            return bonus == 0f ? 0f : bonus * KindCount(slots);
        }

        // 조건과 보드 배치에 따라 더하는 값의 합
        public float SituationBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot, HouseMoment moment)
        {
            return MomentBonusOf(unit, moment) + MateBonusOf(unit, slots, slot) + KindBonusOf(slots);
        }

        // unit에 족보 계열이 있는지 (하이카드와 재료에 계열이 없는 유닛은 false)
        public bool HasFamily(UnitDefinition unit) => FamilyOf(unit) != Family.None;

        bool HasMate(Family family, IReadOnlyList<UnitInstance> slots, int slot)
        {
            int column = slot % GridBoard.Columns;

            return (column > 0 && IsMate(family, slots[slot - 1]))
                || (column < GridBoard.Columns - 1 && IsMate(family, slots[slot + 1]))
                || (slot >= GridBoard.Columns && IsMate(family, slots[slot - GridBoard.Columns]))
                || (slot + GridBoard.Columns < GridBoard.SlotCount && IsMate(family, slots[slot + GridBoard.Columns]));
        }

        bool IsMate(Family family, UnitInstance other) => other != null && (family & FamilyOf(other.Definition)) != 0;

        static int KindCount(IReadOnlyList<UnitInstance> slots)
        {
            int count = 0;

            for (int i = 0; i < slots.Count; i++)
            {
                bool isNew = slots[i] != null;

                for (int j = 0; j < i && isNew; j++)
                {
                    isNew = slots[j] == null || slots[j].Definition != slots[i].Definition;
                }

                count += isNew ? 1 : 0;
            }

            return count;
        }

        // unit의 공격력 배율
        // extra - 종류만으로 정해지지 않는 값 (랭크, 맞는 적 등)
        public float PowerOf(UnitDefinition unit, float extra = 0f)
        {
            Family family = FamilyOf(unit);
            float bonus = Sum(HouseStat.AllPower) + extra;

            if ((family & Family.Pair) != 0)
            {
                bonus += Sum(HouseStat.PairPower);
            }

            if ((family & Family.Set) != 0)
            {
                bonus += Sum(HouseStat.SetPower);
            }

            if ((family & (Family.Straight | Family.Flush)) != 0)
            {
                bonus += Sum(HouseStat.StraightFlushPower);
            }

            if ((family & Family.Flush) != 0)
            {
                bonus += Sum(HouseStat.FlushPower);
            }

            if (unit.Pattern == AttackPattern.Rapid || unit.Pattern == AttackPattern.Heavy)
            {
                bonus += Sum(HouseStat.SinglePower);
            }

            return Mathf.Max(MinMultiplier, 1f + bonus);
        }

        // unit의 공격 속도 배율 (모든 유닛 효과와 스트레이트 효과를 합쳐 상한을 적용함)
        public float RateOf(UnitDefinition unit)
        {
            float bonus = Sum(HouseStat.AllRate);

            if ((FamilyOf(unit) & Family.Straight) != 0)
            {
                bonus += Sum(HouseStat.StraightRate);
            }

            return 1f + Mathf.Min(MaxRate, bonus);
        }

        // unit의 사거리
        public float RangeOf(UnitDefinition unit)
        {
            float bonus = Sum(HouseStat.AllRange);

            if ((FamilyOf(unit) & Family.Flush) != 0)
            {
                bonus += Sum(HouseStat.FlushRange);
            }

            return Mathf.Max(MinRange, unit.Range + bonus);
        }

        // rule을 적용한 유닛의 공격력·초당 공격 횟수·사거리 (rule이 null이면 유닛 값 그대로)
        // bonus - 유닛만으로 정해지지 않는 값 (SituationBonusOf와 HitBonusOf, 화면에 보일 공격력이면 HitBonusOf는 뺌)
        public static float PowerOf(UnitInstance unit, HouseRule rule, float bonus = 0f)
        {
            if (rule == null)
            {
                return unit.AttackPower;
            }

            float star = unit.Star == UnitDefinition.MaxStar ? rule.Sum(HouseStat.MaxStarPower) : 0f;
            return unit.AttackPower * rule.PowerOf(unit.Definition, star + bonus);
        }

        public static float RateOf(UnitInstance unit, HouseRule rule)
            => rule == null ? unit.AttacksPerSecond : unit.AttacksPerSecond * rule.RateOf(unit.Definition);

        public static float RangeOf(UnitInstance unit, HouseRule rule)
            => rule == null ? unit.Range : rule.RangeOf(unit.Definition);

        Family FamilyOf(UnitDefinition unit)
        {
            return families.TryGetValue(unit, out Family family) ? family : Family.None;
        }

        // 족보 유닛은 자기 족보로 정하고, 나머지는 조합식 재료의 계열을 모두 모음
        // 조합 결과가 다른 조합식의 재료일 수 있어 더 바뀌지 않을 때까지 되풀이함
        void FindFamilies(HandUnitTable table)
        {
            var handUnits = new HashSet<UnitDefinition>();

            foreach (HandUnitTable.Entry entry in table.Entries)
            {
                if (entry.unit != null && handUnits.Add(entry.unit))
                {
                    families[entry.unit] = FamilyOf(entry.category);
                }
            }

            bool changed = true;
            while (changed)
            {
                changed = false;

                foreach (HandUnitTable.Combination recipe in table.Combinations)
                {
                    if (handUnits.Contains(recipe.result))
                    {
                        continue;
                    }

                    Family before = FamilyOf(recipe.result);
                    Family after = before | FamilyOf(recipe.first) | FamilyOf(recipe.second);

                    if (after != before)
                    {
                        families[recipe.result] = after;
                        changed = true;
                    }
                }
            }
        }

        static Family FamilyOf(HandCategory hand)
        {
            switch (hand)
            {
                case HandCategory.OnePair:
                case HandCategory.TwoPair:
                    return Family.Pair;
                case HandCategory.ThreeOfAKind:
                case HandCategory.FullHouse:
                case HandCategory.FourOfAKind:
                case HandCategory.FiveOfAKind:
                    return Family.Set;
                case HandCategory.Straight:
                case HandCategory.BackStraight:
                case HandCategory.Mountain:
                    return Family.Straight;
                case HandCategory.Flush:
                    return Family.Flush;
                case HandCategory.StraightFlush:
                case HandCategory.BackStraightFlush:
                case HandCategory.RoyalStraightFlush:
                    return Family.Straight | Family.Flush;
                default:
                    return Family.None;
            }
        }
    }
}
