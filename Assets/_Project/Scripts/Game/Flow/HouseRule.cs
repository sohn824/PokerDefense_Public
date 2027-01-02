using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * HouseMoment
     *
     * 웨이브마다 달라지는 하우스 룰 효과의 조건 (확정한 손패, 라이프, 직전 웨이브 결과 등)
     * 전투를 시작할 때 정해 CombatContext에 넘기므로 전투 중에는 바뀌지 않음
     */
    public readonly struct HouseMoment
    {
        // 교체를 이만큼까지만 하고 확정하면 스탠드 팻
        public const int StandPatExchanges = 2;

        // 라이프가 이 값 이하면 숏 스택
        public const int ShortStackLife = 10;

        // 조커 뱅크가 세는 조커 수와 러시가 세는 연속 클리어 수의 한도
        public const int MaxBankJokers = 10;
        public const int MaxRushStreak = 15;

        // 핫 스트릭이 세는 연속 횟수의 한도
        public const int MaxHandStreak = 5;

        // hand - 확정한 손패의 족보 (아직 확정하지 않았으면 null)
        // clearStreak - 직전까지 연속으로 클리어한 웨이브 수
        // lostLastWave - 직전 웨이브가 시간 초과였는지
        // usedJoker - 이번 손패에 조커를 넣었는지
        // hasRetired - 이번 웨이브에 유닛을 퇴장시켰는지
        // handStreak - 이번 손패까지 같은 계열로 이어서 확정한 횟수 (첫 손패는 0)
        // potPower - 빌드 더 팟으로 지금까지 쌓인 공격력
        // antePower - 앤티로 지금까지 쌓인 일반 등급 유닛 공격력
        // lostLife - 시작 라이프보다 줄어든 라이프
        public HouseMoment(HandCategory? hand, int usedExchanges, int life, bool lifeFull = false, int jokers = 0, int clearStreak = 0,
            bool lostLastWave = false, bool usedJoker = false, bool hasRetired = false, bool isBossWave = false, int handStreak = 0, float potPower = 0f, float antePower = 0f, int lostLife = 0)
        {
            Hand = hand;
            IsStandPat = hand.HasValue && usedExchanges <= StandPatExchanges;
            IsShortStack = life <= ShortStackLife;
            IsBigHand = hand.HasValue && HandRarity.RankOf(hand.Value) >= HandRarity.RankOf(HandCategory.Flush);
            IsBluff = hand == HandCategory.HighCard || hand == HandCategory.OnePair;
            IsDeepStack = lifeFull;
            Jokers = Mathf.Min(jokers, MaxBankJokers);
            ClearStreak = Mathf.Min(clearStreak, MaxRushStreak);
            IsTilted = lostLastWave;
            IsColdCall = hand.HasValue && usedExchanges >= RoundContext.HandSize;
            IsWildDraw = hand.HasValue && usedJoker;
            HasRetired = hasRetired;
            IsBossWave = isBossWave;
            HandStreak = hand.HasValue ? Mathf.Min(handStreak, MaxHandStreak) : 0;
            PotPower = potPower;
            AntePower = antePower;
            LostLife = Mathf.Max(0, lostLife);
        }

        // stage의 진행과 이번 웨이브의 손패로 정한 조건
        public static HouseMoment Of(StageContext stage, HandCategory? hand, int usedExchanges, bool usedJoker)
        {
            return new HouseMoment(hand, usedExchanges, stage.Life, stage.IsLifeFull, stage.Jokers, stage.ClearStreak, stage.LostLastWave,
                usedJoker, stage.HasRetired, stage.CurrentWave != null && stage.CurrentWave.HasBoss, stage.HandStreak, stage.PotPower, stage.AntePower, stage.StartingLife - stage.Life);
        }

        public HandCategory? Hand { get; }
        public bool IsStandPat { get; }
        public bool IsShortStack { get; }

        // 플러시나 그보다 희귀한 족보로 확정했는지
        public bool IsBigHand { get; }

        // 하이카드나 원페어로 확정했는지
        public bool IsBluff { get; }

        // 라이프가 가득 차 있는지
        public bool IsDeepStack { get; }

        // 한도 안에서 센 조커 수와 연속 클리어 수
        public int Jokers { get; }
        public int ClearStreak { get; }

        // 직전 웨이브가 시간 초과였는지
        public bool IsTilted { get; }

        // 5장을 모두 교체하고 확정했는지, 조커를 넣어 확정했는지
        public bool IsColdCall { get; }
        public bool IsWildDraw { get; }

        // 이번 웨이브에 유닛을 퇴장시켰는지 (배치 대기 유닛 포기 포함)
        public bool HasRetired { get; }

        public bool IsBossWave { get; }

        // 한도 안에서 센 같은 계열 손패의 연속 횟수
        public int HandStreak { get; }

        // 빌드 더 팟으로 쌓인 공격력
        public float PotPower { get; }

        // 앤티로 쌓인 일반 등급 유닛 공격력
        public float AntePower { get; }

        // 시작 라이프보다 줄어든 라이프 (줄지 않았으면 0)
        public int LostLife { get; }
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
     * 와일드 테이블을 고르면 다른 계열의 효과도 일부 받음 (페널티도 같은 비율)
     */
    public sealed class HouseRule
    {
        // 공격력·공격 속도·적 체력 배율의 하한
        const float MinMultiplier = 0.3f;
        const float MinRange = 1f;
        const int MinExchange = 2;

        // 웨이브마다 카드 효과가 쌓여 값이 끝없이 커지지 않게 두는 한도
        // 배율은 1을 뺀 값으로 적음 (적 수 1.5면 2.5배)
        // 공격력은 적 체력도 함께 올라 상쇄되므로 상한을 두지 않음 (하한은 MinMultiplier)
        const float MaxEnemyCount = 1.5f;
        const float MinEnemyCount = -0.6f;
        const float MaxSpread = 4f;
        const float MaxRate = 2.5f;
        const float MaxArea = 1f;
        const float MaxFlushRange = 2f;
        const float MinAllRange = -1f;
        const float MaxAllRange = 2f;
        const float MinSpread = -3f;
        const float MaxLifeDamage = 2f;
        const float MaxBossJokers = 3f;
        const float MaxLossJokers = 3f;
        // 전설과 신화의 확률은 두 배까지
        const float MaxHighOdds = 1f;
        // 퇴장 점수 배율 (1을 뺀 값)
        const float MinRetireRate = -0.5f;
        const float MinRetireGoal = -2f;
        // 히어로 콜은 5배까지
        const float MaxHeroPower = 4f;
        // 제한 시간은 초 단위
        const float MinTimeLimit = -5f;
        const float MaxTimeLimit = 6f;

        // 남은 체력이 이 비율 이상인 적에게 OpeningPower를 적용함
        public const float OpeningHp = 0.8f;

        // 남은 체력이 이 비율 이하인 적에게 ValuePower를 적용함
        public const float ValueHp = 0.5f;

        // StealRate와 EarlyPower를 적용하는 웨이브 첫 시간과 LastCallPower를 받는 마지막 시간 (초)
        public const float ClockSeconds = 10f;

        // DoubleTap으로 한 번 더 쏘는 공격 간격
        public const int DoubleTapShots = 4;

        // DoubleUp으로 소환 유닛이 ★2로 나오는 웨이브 간격
        public const int DoubleUpWaves = 5;

        // SummonTwice로 같은 유닛을 2기 소환하는 웨이브 간격
        public const int SummonTwiceWaves = 10;

        // 처치하지 못한 적이 이만큼 이하면 DeadMoneyPower를 적용함
        public const int DeadMoneyEnemies = 5;

        // 더블 스택을 고른 뒤에 고른 일반과 희귀 카드의 이로운 값에 곱하는 배율
        const float StackedValue = 2f;

        // 코어의 한도 (한 장의 값, 트립스와 포켓 페어는 같음)
        const float MaxKindScale = 0.5f;
        const float MaxUpsetScale = 2f;
        const float MaxConnectorScale = 0.4f;
        const float MaxIsolatedScale = 0.7f;
        const float MaxChipScale = 0.03f;
        const float MaxJokerBankScale = 0.04f;
        const float MaxMonotoneScale = 0.4f;

        // 모노톤의 표식이 적에게 남아 있는 시간(초)
        public const float MonotoneSeconds = 2f;

        // TripsScale과 PocketScale을 받는 같은 종류 유닛 수 (트립스는 이만큼 이상, 포켓 페어는 정확히 이만큼)
        public const int TripsCount = 3;
        public const int PocketCount = 2;

        // ConnectorScale을 받는, 가로로 이어진 스트레이트 계열 유닛 수와 한 줄을 다 이었을 때 커지는 배수
        public const int ConnectorCount = 3;
        public const float ConnectorFullRate = 1.75f;

        // RiverPower를 적용하는 공격 간격 (5면 다섯 번째 공격마다)
        public const int RiverShots = 5;

        // WaveJokers를 받는 웨이브 간격 (3이면 3, 6, 9웨이브)
        public const int JokerWaves = 3;

        // 카드를 고를 때마다 늘어나는 적 체력 (보스 포함, 쌓인 효과를 상쇄하는 난이도 보정)
        // 카드가 적은 초반 보스는 조금만, 효과가 많이 쌓인 후반은 크게 오르도록 고른 횟수의 제곱을 더함
        const float EnemyHpPerPick = 0.01f;
        const float EnemyHpGrowth = 0.0014f;

        // 신화 카드가 여러 장 모이는 후반에는 이만큼 고른 뒤부터 적 체력을 더 올림
        const int LatePicks = 60;
        const float EnemyHpLateGrowth = 0.015f;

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

        // 하이카드로 소환하는 유닛 (표가 없으면 null)
        UnitDefinition highCard;

        // 일반 등급 유닛을 소환하는 족보
        readonly HashSet<HandCategory> commonHands = new HashSet<HandCategory>();

        // table이 없으면 족보 계열 효과는 적용되지 않음
        public HouseRule(IReadOnlyList<HouseCard> picks, HandUnitTable table)
        {
            foreach (HouseCard card in picks)
            {
                // 고른 순서대로 더하므로 더블 스택은 그 뒤에 고른 카드에만 적용됨
                sums[(int)card.Stat] += ValueOf(this, card);
            }

            // 인슈어런스는 먼저 고른 카드의 페널티도 줄이므로 이로운 값을 모두 더한 뒤에 셈
            foreach (HouseCard card in picks)
            {
                if (card.PenaltyStat.HasValue)
                {
                    sums[(int)card.PenaltyStat.Value] += PenaltyOf(this, card);
                }
            }

            EnemyHpBonus = EnemyHpBonusFor(picks.Count);

            if (table != null)
            {
                FindFamilies(table);
            }
        }

        // rule에서 card를 고를 때 받는 이로운 값 (rule이 null이면 카드에 적힌 값)
        // 더블 스택을 이미 골랐으면 일반과 희귀 카드는 2배 (페널티는 그대로)
        public static float ValueOf(HouseRule rule, HouseCard card)
        {
            bool stacked = rule != null && card.Grade <= HouseGrade.Rare && rule.Sum(HouseStat.DoubleStack) > 0f;
            return card.Value * (stacked ? StackedValue : 1f);
        }

        // rule에서 card의 페널티로 받는 값 (rule이 null이면 카드에 적힌 값)
        // 라이프는 정수라 이로운 쪽으로 올림
        public static float PenaltyOf(HouseRule rule, HouseCard card)
        {
            float penalty = card.Penalty * (rule == null ? 1f : 1f - rule.Sum(HouseStat.PenaltyCut));
            return card.PenaltyStat == HouseStat.MaxLife ? Mathf.Ceil(penalty) : penalty;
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
                    return Mathf.Clamp(value, MinSpread, MaxSpread);
                case HouseStat.EnemyCount:
                    return Mathf.Clamp(value, MinEnemyCount, MaxEnemyCount);
                case HouseStat.StraightRate:
                case HouseStat.AllRate:
                case HouseStat.StealRate:
                case HouseStat.CornerRate:
                case HouseStat.FullRingRate:
                case HouseStat.FinalTableRate:
                    return Mathf.Clamp(value, MinMultiplier - 1f, MaxRate);
                case HouseStat.Area:
                    return Mathf.Min(MaxArea, value);
                case HouseStat.FlushRange:
                    return Mathf.Min(MaxFlushRange, value);
                case HouseStat.AllRange:
                    return Mathf.Clamp(value, MinAllRange, MaxAllRange);
                case HouseStat.LifeDamage:
                    return Mathf.Min(MaxLifeDamage, value);
                case HouseStat.BossJokers:
                    return Mathf.Min(MaxBossJokers, value);
                case HouseStat.LossJokers:
                    return Mathf.Min(MaxLossJokers, value);
                case HouseStat.HighOdds:
                    return Mathf.Min(MaxHighOdds, value);
                case HouseStat.TimeLimit:
                    return Mathf.Clamp(value, MinTimeLimit, MaxTimeLimit);
                case HouseStat.RetireRate:
                    return Mathf.Max(MinRetireRate, value);
                case HouseStat.RetireGoal:
                    return Mathf.Max(MinRetireGoal, value);
                case HouseStat.HeroPower:
                    return Mathf.Min(MaxHeroPower, value);
                case HouseStat.ExchangeTurns:
                    return Mathf.Min(1f, value);
                // 코어는 한 장이면 한도에 닿아 다시 나오지 않음
                case HouseStat.UpsetScale:
                    return Mathf.Min(MaxUpsetScale, value);
                case HouseStat.TripsScale:
                case HouseStat.PocketScale:
                    return Mathf.Min(MaxKindScale, value);
                case HouseStat.ConnectorScale:
                    return Mathf.Min(MaxConnectorScale, value);
                case HouseStat.IsolatedScale:
                    return Mathf.Min(MaxIsolatedScale, value);
                case HouseStat.ChipScale:
                    return Mathf.Min(MaxChipScale, value);
                case HouseStat.JokerBankScale:
                    return Mathf.Min(MaxJokerBankScale, value);
                case HouseStat.MonotoneScale:
                    return Mathf.Min(MaxMonotoneScale, value);
                case HouseStat.Exchange:
                    return Mathf.Max(MinExchange - RoundContext.HandSize, value);
                default:
                    return value;
            }
        }

        // 카드를 고른 횟수만큼 늘어난 적 체력 (보스 포함, 0.06 = +6%)
        public float EnemyHpBonus { get; }

        // 카드를 pickCount장 골랐을 때의 적 체력 증가
        public static float EnemyHpBonusFor(int pickCount)
        {
            int late = Mathf.Max(0, pickCount - LatePicks);
            return pickCount * (EnemyHpPerPick + pickCount * EnemyHpGrowth) + late * late * EnemyHpLateGrowth;
        }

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

        // waveNumber 웨이브를 클리어할 때 더 받는 조커 (보스 웨이브 보상은 BossJokers)
        public int WaveJokersOf(int waveNumber) => waveNumber % JokerWaves == 0 ? Mathf.RoundToInt(Sum(HouseStat.WaveJokers)) : 0;

        // wave를 클리어할 때 웨이브 보상에 더 받는 조커
        public int ClearJokersOf(WaveDefinition wave) => WaveJokersOf(wave.WaveNumber) + (wave.HasBoss ? BossJokers : 0);

        // 남은 체력이 적어 바로 처치되는 적인지
        public bool IsFolded(EnemyInstance enemy)
        {
            return enemy.Definition.Type != EnemyType.Boss && enemy.Hp <= enemy.MaxHp * Sum(HouseStat.FoldHp);
        }

        // 처치하고 남은 피해가 뒤의 적에게 넘어가는지
        public bool HasOverkill => Sum(HouseStat.Overkill) > 0f;

        // shotCount번째 공격에 한 번 더 쏘는지
        public bool IsDoubleTap(int shotCount) => shotCount % DoubleTapShots == 0 && Sum(HouseStat.DoubleTap) > 0f;

        // waveNumber 웨이브의 소환 유닛이 ★2로 나오는지
        public bool IsDoubleUp(int waveNumber) => waveNumber % DoubleUpWaves == 0 && Sum(HouseStat.DoubleUp) > 0f;

        // waveNumber 웨이브의 손패로 소환하는 유닛 (rule이 없으면 ★1)
        public static UnitInstance SummonOf(UnitDefinition unit, HouseRule rule, int waveNumber)
        {
            var summon = new UnitInstance(unit);
            return summon.HasStars && rule != null && rule.IsDoubleUp(waveNumber) ? summon.Promoted() : summon;
        }

        // 패배할 때 한 번 이어 가는 라이프 (없으면 0)
        public int ReEntryLife => Mathf.RoundToInt(Sum(HouseStat.ReEntry));

        // 회복할 수 있는 최대 라이프에 더하는 값 (0 이하)
        public int MaxLifeBonus => Mathf.RoundToInt(Sum(HouseStat.MaxLife));

        // 손패마다 교체할 수 있는 장수 (인슈어런스로 0.5장이 남으면 이로운 쪽으로 올림)
        public int ExchangeLimit => RoundContext.HandSize + Mathf.CeilToInt(Sum(HouseStat.Exchange));

        // 손패마다 교체할 수 있는 횟수 (언더 더 건이면 한 번, 인슈어런스로 페널티가 줄었으면 두 번, 없으면 제한 없음)
        public int ExchangeTurns
        {
            get
            {
                float penalty = Sum(HouseStat.ExchangeTurns);
                return penalty <= 0f ? int.MaxValue : penalty < 1f ? 2 : 1;
            }
        }

        // waveNumber 웨이브에 같은 유닛을 2기 소환하는지
        public bool IsSummonTwice(int waveNumber) => waveNumber % SummonTwiceWaves == 0 && Sum(HouseStat.SummonTwice) > 0f;

        // 이번 손패로 소환한 유닛의 공격력에 곱하는 배율
        public float HeroScale => 1f + Sum(HouseStat.HeroPower);

        // 조커 1장을 받는 데 필요한 퇴장 점수에 더하는 값 (0 이하)
        public int RetireGoalBonus => Mathf.RoundToInt(Sum(HouseStat.RetireGoal));

        // 퇴장 점수 points에 레이크를 적용한 값 (올림)
        public int RetirePointsOf(int points) => Mathf.CeilToInt(points * (1f + Sum(HouseStat.RetireRate)));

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

        // shotCount번째 공격이 리버의 강한 공격인지
        public bool IsRiver(int shotCount) => shotCount % RiverShots == 0 && Sum(HouseStat.RiverPower) > 0f;

        // 맞는 적과 공격 순서에 따라 공격력 배율에 더하는 값
        // shotCount - 때리는 유닛이 이번 전투에서 쏜 횟수 (이번 공격 포함)
        // unresolved - 처치하지 못한 적 수 (아직 안 나온 적 포함)
        public float HitBonusOf(EnemyInstance enemy, int shotCount, int unresolved)
        {
            float bonus = TypeBonusOf(enemy.Definition.Type);

            // 체력이 그대로면 아직 맞지 않은 적
            if (enemy.Hp >= enemy.MaxHp)
            {
                bonus += Sum(HouseStat.OverbetPower);
            }

            if (unresolved <= DeadMoneyEnemies)
            {
                bonus += Sum(HouseStat.DeadMoneyPower);
            }

            if (enemy.Hp >= enemy.MaxHp * OpeningHp)
            {
                bonus += Sum(HouseStat.OpeningPower);
            }

            if (enemy.Hp <= enemy.MaxHp * ValueHp)
            {
                bonus += Sum(HouseStat.ValuePower);
            }

            if (IsRiver(shotCount))
            {
                bonus += Sum(HouseStat.RiverPower);
            }

            return bonus;
        }

        float TypeBonusOf(EnemyType type)
        {
            switch (type)
            {
                case EnemyType.Boss: return Sum(HouseStat.BossPower);
                case EnemyType.Swarm: return Sum(HouseStat.SwarmPower);
                case EnemyType.Runner: return Sum(HouseStat.RunnerPower);
                case EnemyType.Tank: return Sum(HouseStat.TankPower);
                default: return 0f;
            }
        }

        // 이번 웨이브의 조건에 따라 공격력 배율에 더하는 값
        public float MomentBonusOf(UnitDefinition unit, HouseMoment moment) => SharedMomentBonusOf(moment) + HotHandBonusOf(unit, moment)
            + (unit.Rarity == UnitRarity.Common ? moment.AntePower : 0f);

        // MomentBonusOf 중 모든 유닛이 똑같이 받는 값
        float SharedMomentBonusOf(HouseMoment moment)
        {
            return (moment.IsStandPat ? Sum(HouseStat.StandPatPower) : 0f)
                + (moment.IsBluff ? Sum(HouseStat.BluffPower) : 0f)
                + (moment.IsDeepStack ? Sum(HouseStat.DeepStackPower) : 0f)
                + moment.ClearStreak * Sum(HouseStat.RushPower)
                + (moment.IsTilted ? Sum(HouseStat.TiltPower) : 0f)
                + (moment.IsColdCall ? Sum(HouseStat.ColdCallPower) : 0f)
                + (moment.IsWildDraw ? Sum(HouseStat.WildDrawPower) : 0f)
                + (moment.HasRetired ? Sum(HouseStat.MuckPower) : 0f)
                + moment.HandStreak * Sum(HouseStat.HandStreakPower) + moment.PotPower
                + (moment.IsShortStack ? Sum(HouseStat.ShortStackPower) : 0f);
        }

        // 확정한 손패와 unit의 계열에 따라 공격력 배율에 더하는 값
        public float HotHandBonusOf(UnitDefinition unit, HouseMoment moment)
        {
            return moment.Hand.HasValue ? Sum(HouseStat.HotHandPower) * ShareOf(FamilyOf(unit), FamilyOf(moment.Hand.Value)) : 0f;
        }

        // 종류와 자리에 관계없이 모든 유닛의 공격력 배율에 더하는 값 (목록 창에 보임)
        public float SharedPowerOf(IReadOnlyList<UnitInstance> slots, HouseMoment moment)
        {
            return Sum(HouseStat.AllPower) + SharedMomentBonusOf(moment) + KindBonusOf(slots) + EmptyBonusOf(slots);
        }

        // unit이 slot에 있을 때 상하좌우의 유닛에 따라 공격력 배율에 더하는 값
        // slot이 음수면 아직 놓지 않은 유닛이라 0
        public float MateBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            float bonus = Sum(HouseStat.MatePower);
            return bonus != 0f && slot >= 0 ? bonus * MateShareOf(FamilyOf(unit), slots, slot) : 0f;
        }

        // 보드에 놓인 유닛 종류 수에 따라 모든 유닛의 공격력 배율에 더하는 값 (랭크가 달라도 같은 종류)
        public float KindBonusOf(IReadOnlyList<UnitInstance> slots)
        {
            float bonus = Sum(HouseStat.KindPower);
            return bonus == 0f ? 0f : bonus * KindCount(slots);
        }

        // 보드의 빈칸 수에 따라 모든 유닛의 공격력 배율에 더하는 값
        public float EmptyBonusOf(IReadOnlyList<UnitInstance> slots)
        {
            float bonus = Sum(HouseStat.EmptyPower);
            if (bonus == 0f)
            {
                return 0f;
            }

            int empty = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                empty += slots[i] == null ? 1 : 0;
            }

            return bonus * empty;
        }

        // 코어 카드로 slot에 있는 unit의 최종 공격력에 곱하는 배율 (해당하지 않으면 1, 아직 놓지 않은 유닛이면 slot은 음수)
        // 더하는 효과가 많이 쌓인 뒤에도 묽어지지 않게 따로 곱함
        public float CoreScaleOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            return (1f + UpsetScaleOf(unit)) * (1f + TripsScaleOf(unit, slots)) * (1f + PocketScaleOf(unit, slots))
                * (1f + ConnectorScaleOf(unit, slots, slot)) * (1f + IsolatedScaleOf(slots, slot));
        }

        // 칩 앤 어 체어와 조커 뱅크로 모든 유닛의 최종 공격력에 곱하는 배율
        public float MomentScaleOf(HouseMoment moment)
            => (1f + moment.LostLife * Sum(HouseStat.ChipScale)) * (1f + moment.Jokers * Sum(HouseStat.JokerBankScale));

        // unit에게 맞은 적에게 모노톤의 표식이 남는지 (와일드 테이블로 효과만 받는 유닛은 남기지 않음)
        public bool LeavesMark(UnitDefinition unit) => Sum(HouseStat.MonotoneScale) > 0f && (FamilyOf(unit) & Family.Flush) != 0;

        // 표식이 남은 적이 받는 피해에 곱하는 배율
        public float MarkScale => 1f + Sum(HouseStat.MonotoneScale);

        // 아래 다섯은 1을 (조건에 맞지 않으면 0)
        public float UpsetScaleOf(UnitDefinition unit) => unit.Rarity == UnitRarity.Common ? Sum(HouseStat.UpsetScale) : 0f;

        public float TripsScaleOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots)
        {
            float scale = Sum(HouseStat.TripsScale) * ShareOf(FamilyOf(unit), Family.Set);
            return scale != 0f && SameCount(unit, slots) >= TripsCount ? scale : 0f;
        }

        public float PocketScaleOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots)
        {
            float scale = Sum(HouseStat.PocketScale) * ShareOf(FamilyOf(unit), Family.Pair);
            return scale != 0f && SameCount(unit, slots) == PocketCount ? scale : 0f;
        }

        // 와일드 테이블로 효과만 받는 유닛은 이어진 것으로 보지 않음
        public float ConnectorScaleOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            float scale = Sum(HouseStat.ConnectorScale);
            if (scale == 0f || slot < 0 || (FamilyOf(unit) & Family.Straight) == 0)
            {
                return 0f;
            }

            int column = slot % GridBoard.Columns;
            int left = column, right = column;
            while (left > 0 && IsStraight(slots[slot - column + left - 1])) left--;
            while (right < GridBoard.Columns - 1 && IsStraight(slots[slot - column + right + 1])) right++;

            int count = right - left + 1;
            return count == GridBoard.Columns ? scale * ConnectorFullRate : count >= ConnectorCount ? scale : 0f;
        }

        bool IsStraight(UnitInstance unit) => unit != null && (FamilyOf(unit.Definition) & Family.Straight) != 0;

        public float IsolatedScaleOf(IReadOnlyList<UnitInstance> slots, int slot)
        {
            float scale = Sum(HouseStat.IsolatedScale);
            if (scale == 0f || slot < 0)
            {
                return 0f;
            }

            foreach (int other in NeighborsOf(slot))
            {
                if (slots[other] != null)
                {
                    return 0f;
                }
            }

            return scale;
        }

        // 보드에서 unit과 같은 종류의 수 (랭크가 달라도 같은 종류)
        static int SameCount(UnitDefinition unit, IReadOnlyList<UnitInstance> slots)
        {
            int count = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                count += slots[i] != null && slots[i].Definition == unit ? 1 : 0;
            }

            return count;
        }

        // 같은 무리가 보드에 많을수록 공격력 배율에 더하는 값 (라이트 콜은 하이카드 유닛끼리, 언더독은 일반 등급 유닛끼리, 계열 카드는 그 계열끼리 셈)
        public float CrowdBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots)
        {
            float highCardPower = unit == highCard ? Sum(HouseStat.HighCardPower) : 0f;
            float commonPower = unit.Rarity == UnitRarity.Common ? Sum(HouseStat.CommonPower) : 0f;
            Family family = FamilyOf(unit);
            return (highCardPower == 0f ? 0f : highCardPower * HighCardCount(slots)) + (commonPower == 0f ? 0f : commonPower * CommonCount(slots))
                + FamilyCrowdOf(HouseStat.PairCrowdPower, family, slots) + FamilyCrowdOf(HouseStat.SetCrowdPower, family, slots)
                + FamilyCrowdOf(HouseStat.StraightCrowdPower, family, slots) + FamilyCrowdOf(HouseStat.FlushCrowdPower, family, slots);
        }

        float FamilyCrowdOf(HouseStat stat, Family family, IReadOnlyList<UnitInstance> slots)
        {
            float power = Sum(stat) * ShareOf(family, CrowdFamilyOf(stat));
            return power == 0f ? 0f : power * FamilyCount(stat, slots);
        }

        // stat이 세는 계열의 보드 유닛 수
        // 두 계열에 드는 유닛은 양쪽에 모두 세고, 와일드 테이블로 효과만 받는 유닛은 세지 않음
        public int FamilyCount(HouseStat stat, IReadOnlyList<UnitInstance> slots)
        {
            Family target = CrowdFamilyOf(stat);
            int count = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                count += slots[i] != null && (FamilyOf(slots[i].Definition) & target) != 0 ? 1 : 0;
            }

            return count;
        }

        static Family CrowdFamilyOf(HouseStat stat)
        {
            switch (stat)
            {
                case HouseStat.PairCrowdPower: return Family.Pair;
                case HouseStat.SetCrowdPower: return Family.Set;
                case HouseStat.StraightCrowdPower: return Family.Straight;
                case HouseStat.FlushCrowdPower:
                case HouseStat.MonotoneScale: return Family.Flush;
                default: return Family.None;
            }
        }

        // 보드의 하이카드 유닛 수와 일반 등급 유닛 수 (랭크가 달라도 셈)
        public int HighCardCount(IReadOnlyList<UnitInstance> slots)
        {
            int count = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                count += slots[i] != null && slots[i].Definition == highCard ? 1 : 0;
            }

            return count;
        }

        public static int CommonCount(IReadOnlyList<UnitInstance> slots)
        {
            int count = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                count += slots[i] != null && slots[i].Definition.Rarity == UnitRarity.Common ? 1 : 0;
            }

            return count;
        }

        // slot이 보드 맨 윗줄이면 공격력 배율에 더하는 값
        public float TopRowBonusOf(int slot) => slot >= 0 && slot < GridBoard.Columns ? Sum(HouseStat.TopRowPower) : 0f;

        // slot의 양옆에 모두 유닛이 있으면 공격력 배율에 더하는 값
        public float SqueezeBonusOf(IReadOnlyList<UnitInstance> slots, int slot)
        {
            float bonus = Sum(HouseStat.SqueezePower);
            int column = slot % GridBoard.Columns;
            return bonus != 0f && slot >= 0 && column > 0 && column < GridBoard.Columns - 1
                && slots[slot - 1] != null && slots[slot + 1] != null ? bonus : 0f;
        }

        // unit이 slot에 있을 때 보드 배치에 따라 더하는 값의 합
        public float BoardBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            return MateBonusOf(unit, slots, slot) + KindBonusOf(slots) + EmptyBonusOf(slots)
                + TopRowBonusOf(slot) + SqueezeBonusOf(slots, slot)
                + CrowdBonusOf(unit, slots);
        }

        // 조건과 보드 배치에 따라 더하는 값의 합
        public float SituationBonusOf(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot, HouseMoment moment)
        {
            return MomentBonusOf(unit, moment) + BoardBonusOf(unit, slots, slot);
        }

        // slot에 있는 유닛의 공격 속도 배율에 더하는 값 (보드 네 모서리)
        public float CornerRateOf(int slot)
        {
            const int LastRow = GridBoard.SlotCount - GridBoard.Columns;
            bool corner = slot == 0 || slot == GridBoard.Columns - 1 || slot == LastRow || slot == GridBoard.SlotCount - 1;
            return corner ? Sum(HouseStat.CornerRate) : 0f;
        }

        // slot이 있는 가로줄이 유닛으로 꽉 찼으면 공격 속도 배율에 더하는 값
        public float FullRingRateOf(IReadOnlyList<UnitInstance> slots, int slot)
        {
            float bonus = Sum(HouseStat.FullRingRate);
            if (bonus == 0f || slot < 0)
            {
                return 0f;
            }

            int first = slot - slot % GridBoard.Columns;
            for (int i = first; i < first + GridBoard.Columns; i++)
            {
                if (slots[i] == null)
                {
                    return 0f;
                }
            }

            return bonus;
        }

        // 보드 배치에 따라 공격 속도 배율에 더하는 값의 합
        public float BoardRateOf(IReadOnlyList<UnitInstance> slots, int slot) => CornerRateOf(slot) + FullRingRateOf(slots, slot);

        // 유닛을 놓은 칸에 따라 받고 못 받고가 갈리는 효과
        static readonly HouseStat[] SpotStats =
        {
            HouseStat.ConnectorScale, HouseStat.IsolatedScale, HouseStat.MatePower,
            HouseStat.TopRowPower, HouseStat.SqueezePower, HouseStat.CornerRate, HouseStat.FullRingRate,
        };

        // slot에 있는 unit이 stat으로 받는 값 (유닛마다 받고 못 받고가 갈리는 코어와 자리 효과만, 나머지는 0)
        public float UnitEffectOf(HouseStat stat, UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            switch (stat)
            {
                case HouseStat.UpsetScale: return UpsetScaleOf(unit);
                case HouseStat.PocketScale: return PocketScaleOf(unit, slots);
                case HouseStat.TripsScale: return TripsScaleOf(unit, slots);
                case HouseStat.ConnectorScale: return ConnectorScaleOf(unit, slots, slot);
                case HouseStat.IsolatedScale: return IsolatedScaleOf(slots, slot);
                case HouseStat.MatePower: return MateBonusOf(unit, slots, slot);
                case HouseStat.TopRowPower: return TopRowBonusOf(slot);
                case HouseStat.SqueezePower: return SqueezeBonusOf(slots, slot);
                case HouseStat.CornerRate: return CornerRateOf(slot);
                case HouseStat.FullRingRate: return FullRingRateOf(slots, slot);
                default: return 0f;
            }
        }

        // slot에 있는 unit이 자리에 따라 받는 효과가 하나라도 있는지
        public bool HasSpotEffect(UnitDefinition unit, IReadOnlyList<UnitInstance> slots, int slot)
        {
            foreach (HouseStat stat in SpotStats)
            {
                if (UnitEffectOf(stat, unit, slots, slot) > 0f)
                {
                    return true;
                }
            }

            return false;
        }

        // 웨이브를 시작한 지 elapsed초일 때 공격 속도 배율에 더하는 값
        public float ClockRateOf(float elapsed) => elapsed <= ClockSeconds ? Sum(HouseStat.StealRate) : 0f;

        // 웨이브를 시작한 지 elapsed초이고 제한 시간이 remaining초 남았을 때 공격력 배율에 더하는 값
        public float ClockPowerOf(float elapsed, float remaining)
        {
            return (elapsed <= ClockSeconds ? Sum(HouseStat.EarlyPower) : 0f)
                + (remaining <= ClockSeconds ? Sum(HouseStat.LastCallPower) : 0f);
        }

        // unit이 족보 계열 효과를 받을 수 있는지 (하이카드와 재료에 계열이 없는 유닛은 와일드 테이블이 있어야 함)
        public bool HasFamily(UnitDefinition unit) => FamilyOf(unit) != Family.None || Sum(HouseStat.WildFamily) > 0f;

        // 유닛의 계열(own)이 target 계열의 효과를 받는 비율 (겹치는 계열이 있으면 1, 없으면 와일드 테이블의 비율)
        float ShareOf(Family own, Family target)
        {
            return target == Family.None ? 0f : (own & target) != 0 ? 1f : Sum(HouseStat.WildFamily);
        }

        // 상하좌우 유닛 중 가장 잘 맞는 유닛과의 비율
        float MateShareOf(Family family, IReadOnlyList<UnitInstance> slots, int slot)
        {
            float share = 0f;

            foreach (int other in NeighborsOf(slot))
            {
                if (slots[other] != null)
                {
                    share = Mathf.Max(share, ShareOf(family, FamilyOf(slots[other].Definition)));
                }
            }

            return share;
        }

        // 칸마다 상하좌우 칸 번호 (공격할 때마다 읽으므로 미리 만들어 둠)
        static readonly int[][] Neighbors = BuildNeighbors();

        static int[] NeighborsOf(int slot) => Neighbors[slot];

        static int[][] BuildNeighbors()
        {
            var all = new int[GridBoard.SlotCount][];

            for (int slot = 0; slot < all.Length; slot++)
            {
                var near = new List<int>();
                int column = slot % GridBoard.Columns;

                if (column > 0) near.Add(slot - 1);
                if (column < GridBoard.Columns - 1) near.Add(slot + 1);
                if (slot >= GridBoard.Columns) near.Add(slot - GridBoard.Columns);
                if (slot + GridBoard.Columns < all.Length) near.Add(slot + GridBoard.Columns);
                all[slot] = near.ToArray();
            }

            return all;
        }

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
            float bonus = Sum(HouseStat.AllPower) + extra
                + Sum(HouseStat.PairPower) * ShareOf(family, Family.Pair)
                + Sum(HouseStat.SetPower) * ShareOf(family, Family.Set)
                + Sum(HouseStat.StraightFlushPower) * ShareOf(family, Family.Straight | Family.Flush)
                + Sum(HouseStat.FlushPower) * ShareOf(family, Family.Flush);

            bool single = unit.Pattern == AttackPattern.Rapid || unit.Pattern == AttackPattern.Heavy;
            bonus += Sum(single ? HouseStat.SinglePower : HouseStat.MultiPower);

            bonus += unit.CombinationOnly ? Sum(HouseStat.ComboPower) : unit.Special ? Sum(HouseStat.SpecialPower) : 0f;

            return Mathf.Max(MinMultiplier, 1f + bonus);
        }

        // unit의 공격 속도 배율 (모든 유닛 효과와 스트레이트 효과를 합쳐 하한과 상한을 적용함)
        // extra - 종류만으로 정해지지 않는 값 (보드 위치, 전투 시간)
        public float RateOf(UnitDefinition unit, float extra = 0f)
        {
            float bonus = Sum(HouseStat.AllRate) + extra + Sum(HouseStat.StraightRate) * ShareOf(FamilyOf(unit), Family.Straight);
            return Mathf.Max(MinMultiplier, 1f + Mathf.Min(MaxRate, bonus));
        }

        // unit의 사거리
        public float RangeOf(UnitDefinition unit)
        {
            float bonus = Sum(HouseStat.AllRange) + Sum(HouseStat.FlushRange) * ShareOf(FamilyOf(unit), Family.Flush);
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

        // 빅 핸드의 배율은 다른 공격 속도 효과를 합친 뒤에 곱함
        // bonus - 유닛만으로 정해지지 않는 값 (BoardRateOf와 ClockRateOf, 화면에 보일 공격 속도면 ClockRateOf는 뺌)
        public static float RateOf(UnitInstance unit, HouseRule rule, HouseMoment moment = default, float bonus = 0f)
        {
            if (rule == null)
            {
                return unit.AttacksPerSecond;
            }

            float bigHand = moment.IsBigHand ? 1f + rule.Sum(HouseStat.BigHandRate) : 1f;
            float finalTable = moment.IsBossWave ? rule.Sum(HouseStat.FinalTableRate) : 0f;
            return unit.AttacksPerSecond * rule.RateOf(unit.Definition, bonus + finalTable) * bigHand;
        }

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
                if (entry.unit != null && entry.unit.Rarity == UnitRarity.Common)
                {
                    commonHands.Add(entry.category);
                }

                if (entry.unit != null && handUnits.Add(entry.unit))
                {
                    families[entry.unit] = FamilyOf(entry.category);
                    highCard = entry.category == HandCategory.HighCard ? entry.unit : highCard;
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

        // hand로 일반 등급 유닛을 소환하는지
        public bool IsCommonHand(HandCategory hand) => commonHands.Contains(hand);

        // 두 손패의 계열이 겹치는지 (하이카드는 계열이 없어 늘 false)
        public static bool SharesFamily(HandCategory a, HandCategory b) => (FamilyOf(a) & FamilyOf(b)) != 0;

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
