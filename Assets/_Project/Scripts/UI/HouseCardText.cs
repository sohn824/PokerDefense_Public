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
        public static string Name(string cardId) => Loc.T($"house.{cardId}.name");

        // 카드 등급에 맞는 유닛 희귀도 (이름과 색을 같이 씀)
        public static UnitRarity RarityOf(HouseGrade grade)
        {
            return grade == HouseGrade.Mythic ? UnitRarity.Mythic
                : grade == HouseGrade.Legendary ? UnitRarity.Legendary
                : grade == HouseGrade.Rare ? UnitRarity.Rare : UnitRarity.Common;
        }

        // 효과 한 줄 (예: 모든 유닛 공격력 +25%)
        public static string Effect(HouseStat stat, float value) => Loc.F($"house.stat.{stat}", Value(stat, value));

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
                case HouseStat.LossJokers:
                case HouseStat.Exchange:
                case HouseStat.WaveJokers:
                    // 인슈어런스로 페널티가 절반이 되면 소수가 됨
                    return value.ToString("+0.#;-0.#;0");
                // 기준이 되는 비율이라 부호를 붙이지 않음
                case HouseStat.FoldHp:
                case HouseStat.WildFamily:
                case HouseStat.PenaltyCut:
                    return $"{value * 100f:0}%";
                case HouseStat.BigHandRate:
                    return $"{1f + value:0.#}";
                case HouseStat.ReEntry:
                    return $"{value:0}";
                // 값이 작아 소수 한 자리까지 적음
                case HouseStat.KindPower:
                case HouseStat.EmptyPower:
                case HouseStat.JokerBankPower:
                    return (value * 100f).ToString("+0.#;-0.#;0") + "%";
                default:
                    return Percent(value);
            }
        }

        public static string Percent(float value) => Mathf.RoundToInt(value * 100f).ToString("+0;-0;0") + "%";
    }
}
