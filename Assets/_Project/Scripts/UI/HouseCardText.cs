using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * HouseCardText
     *
     * 하우스 룰 카드의 이름·등급·효과 문구 (선택 창과 적용 목록이 같이 씀)
     */
    public static class HouseCardText
    {
        // 이로운 값의 글자색
        public const string BuffHex = "#6FD08C";

        public static string Name(string cardId) => Loc.T($"house.{cardId}.name");

        // 카드 등급에 맞는 유닛 희귀도 (이름과 색을 같이 씀)
        public static UnitRarity RarityOf(HouseGrade grade)
        {
            return grade == HouseGrade.Mythic ? UnitRarity.Mythic
                : grade == HouseGrade.Legendary ? UnitRarity.Legendary
                : grade == HouseGrade.Epic ? UnitRarity.Epic
                : grade == HouseGrade.Rare ? UnitRarity.Rare : UnitRarity.Common;
        }

        // 효과 한 줄 (예: 모든 유닛 공격력 +25%)
        // 커넥터는 한 줄을 다 이었을 때의 값도 적음
        public static string Effect(HouseStat stat, float value) => stat == HouseStat.ConnectorScale
            ? Loc.F($"house.stat.{stat}", Value(stat, value), Value(stat, value * HouseRule.ConnectorFullRate))
            : Loc.F($"house.stat.{stat}", Value(stat, value));

        // 최종 공격력에 곱하는 코어의 값인지
        public static bool IsScale(HouseStat stat) => stat == HouseStat.UpsetScale || stat == HouseStat.PocketScale
            || stat == HouseStat.TripsScale || stat == HouseStat.ConnectorScale || stat == HouseStat.IsolatedScale
            || stat == HouseStat.ChipScale || stat == HouseStat.JokerBankScale || stat == HouseStat.MonotoneScale;

        // 카드의 페널티 한 줄 (지금 합계 now에서 total이 됨, amount는 카드 한 장의 값)
        // 교체 장수는 줄어든 뒤의 장수까지 적음 (줄어드는 수만 적으면 남는 장수로 읽힘)
        // 장수로 세는 페널티가 인슈어런스로 실제로는 줄지 않으면 페널티가 없다고 적음
        public static string Penalty(HouseStat stat, float amount, float now, float total)
        {
            if (IsWhole(stat) && total == now)
            {
                return Loc.F("house.penalty_none", Name("insurance"));
            }

            string effect = stat == HouseStat.Exchange
                ? Loc.F("house.exchange_change", RoundContext.HandSize + now, RoundContext.HandSize + total)
                : Effect(stat, IsWhole(stat) ? total - now : amount);
            return Loc.F("house.penalty", effect);
        }

        // 장수로 세어 정수로만 적용되는 값인지 (인슈어런스로 0.5장씩 줄면 두 장을 골라야 1장이 줄어듦)
        public static bool IsWhole(HouseStat stat) => stat == HouseStat.Exchange || stat == HouseStat.Spread;

        // 배율은 퍼센트, 사거리와 제한 시간은 소수, 나머지는 장수나 마릿수로 부호와 함께 적음 (신화 카드의 기준값과 곱하는 배율은 부호 없이)
        public static string Value(HouseStat stat, float value)
        {
            switch (stat)
            {
                case HouseStat.FlushRange:
                case HouseStat.AllRange:
                case HouseStat.TimeLimit:
                    return value.ToString("+0.##;-0.##;0");
                case HouseStat.Spread:
                case HouseStat.BossJokers:
                case HouseStat.InstantJokers:
                case HouseStat.InstantLife:
                case HouseStat.MaxLife:
                case HouseStat.LossJokers:
                case HouseStat.Exchange:
                case HouseStat.WaveJokers:
                case HouseStat.BossRetire:
                case HouseStat.RetireGoal:
                    return value.ToString("+0;-0;0");
                // 기준이 되는 비율이라 부호를 붙이지 않음
                case HouseStat.FoldHp:
                case HouseStat.WildFamily:
                case HouseStat.PenaltyCut:
                    return $"{value * 100f:0}%";
                case HouseStat.BigHandRate:
                case HouseStat.HeroPower:
                case HouseStat.TripsScale:
                case HouseStat.PocketScale:
                case HouseStat.UpsetScale:
                case HouseStat.ConnectorScale:
                case HouseStat.IsolatedScale:
                case HouseStat.MonotoneScale:
                    return $"{1f + value:0.#}";
                // 인슈어런스로 페널티가 줄면 두 번까지 교체할 수 있음
                case HouseStat.ExchangeTurns:
                    return value < 1f ? "2" : "1";
                case HouseStat.ReEntry:
                    return $"{value:0}";
                // 값이 작아 소수 한 자리까지 적음
                case HouseStat.KindPower:
                case HouseStat.EmptyPower:
                case HouseStat.PotPower:
                case HouseStat.PairCrowdPower:
                case HouseStat.SetCrowdPower:
                case HouseStat.StraightCrowdPower:
                case HouseStat.FlushCrowdPower:
                    return (value * 100f).ToString("+0.#;-0.#;0") + "%";
                default:
                    return Percent(value);
            }
        }

        // 고르는 즉시 반영되고 쌓이지 않는 효과인지 (합계를 적지 않음)
        public static bool IsInstant(HouseStat stat)
        {
            return stat == HouseStat.InstantJokers || stat == HouseStat.InstantLife || stat == HouseStat.InstantPromote;
        }

        // 합산 값 중 실제로 적용되는 값 (인슈어런스로 소수가 된 장수를 게임이 쓰는 정수로 맞춤, 나머지는 그대로)
        public static float Applied(HouseStat stat, float value)
        {
            return stat == HouseStat.Exchange ? Mathf.Ceil(value)
                : stat == HouseStat.Spread ? Mathf.Round(value) : value;
        }

        public static string Percent(float value) => Mathf.RoundToInt(value * 100f).ToString("+0;-0;0") + "%";
    }
}
