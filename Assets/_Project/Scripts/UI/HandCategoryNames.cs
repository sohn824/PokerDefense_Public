using PokerDefense.Game;
using PokerDefense.Poker;

namespace PokerDefense.UI
{
    /**
     * HandCategoryNames
     *
     * 화면 표기용 족보명
     * 유닛이 어느 족보(조합 유닛은 어느 재료)에서 나오는지 붙이는 이름도 만듦
     */
    public static class HandCategoryNames
    {
        public static string Of(HandCategory category) => category switch
        {
            HandCategory.HighCard => Loc.T("hand.high_card"),
            HandCategory.OnePair => Loc.T("hand.one_pair"),
            HandCategory.TwoPair => Loc.T("hand.two_pair"),
            HandCategory.ThreeOfAKind => Loc.T("hand.three_of_a_kind"),
            HandCategory.Straight => Loc.T("hand.straight"),
            HandCategory.Flush => Loc.T("hand.flush"),
            HandCategory.FullHouse => Loc.T("hand.full_house"),
            HandCategory.FourOfAKind => Loc.T("hand.four_of_a_kind"),
            HandCategory.StraightFlush => Loc.T("hand.straight_flush"),
            HandCategory.BackStraight => Loc.T("hand.back_straight"),
            HandCategory.Mountain => Loc.T("hand.mountain"),
            HandCategory.BackStraightFlush => Loc.T("hand.back_straight_flush"),
            HandCategory.RoyalStraightFlush => Loc.T("hand.royal_straight_flush"),
            HandCategory.FiveOfAKind => Loc.T("hand.five_of_a_kind"),
            _ => category.ToString(),
        };

        public static string BannerTitle(HandCategory category) => category switch
        {
            HandCategory.HighCard => "HIGH CARD",
            HandCategory.OnePair => "ONE PAIR",
            HandCategory.TwoPair => "TWO PAIR",
            HandCategory.ThreeOfAKind => "THREE OF A KIND",
            HandCategory.Straight => "STRAIGHT",
            HandCategory.Flush => "FLUSH",
            HandCategory.FullHouse => "FULL HOUSE",
            HandCategory.FourOfAKind => "FOUR OF A KIND",
            HandCategory.StraightFlush => "STRAIGHT FLUSH",
            HandCategory.BackStraight => "BACK STRAIGHT",
            HandCategory.Mountain => "MOUNTAIN",
            HandCategory.BackStraightFlush => "BACK STRAIGHT FLUSH",
            HandCategory.RoyalStraightFlush => "ROYAL FLUSH",
            HandCategory.FiveOfAKind => "FIVE OF A KIND",
            _ => category.ToString().ToUpperInvariant(),
        };

        // 족보표에 보여줄 족보 조건 한 줄
        public static string RuleOf(HandCategory category) => category switch
        {
            HandCategory.HighCard => Loc.T("hand_rule.high_card"),
            HandCategory.OnePair => Loc.T("hand_rule.one_pair"),
            HandCategory.TwoPair => Loc.T("hand_rule.two_pair"),
            HandCategory.ThreeOfAKind => Loc.T("hand_rule.three_of_a_kind"),
            HandCategory.Straight => Loc.T("hand_rule.straight"),
            HandCategory.Flush => Loc.T("hand_rule.flush"),
            HandCategory.FullHouse => Loc.T("hand_rule.full_house"),
            HandCategory.FourOfAKind => Loc.T("hand_rule.four_of_a_kind"),
            HandCategory.StraightFlush => Loc.T("hand_rule.straight_flush"),
            HandCategory.BackStraight => "A-2-3-4-5",
            HandCategory.Mountain => "A-K-Q-J-10",
            HandCategory.BackStraightFlush => Loc.T("hand_rule.back_straight_flush"),
            HandCategory.RoyalStraightFlush => Loc.T("hand_rule.royal_straight_flush"),
            HandCategory.FiveOfAKind => Loc.T("hand_rule.five_of_a_kind"),
            _ => string.Empty,
        };

        // 유닛이 나오는 족보 이름 (조합으로만 나오는 유닛은 두 재료를 +로 이음, 둘 다 아니면 null)
        // 예) 건슬링어 -> 원페어, 키커 -> 하이카드+원페어, 올인 -> 키커+투페어/백스트레이트+원페어
        // 같은 결과로 가는 레시피가 여럿이면 /로 이음
        public static string SourceOf(HandUnitTable table, UnitDefinition unit)
        {
            if (table.TryGetCategory(unit, out HandCategory category))
            {
                return Of(category);
            }

            string result = null;
            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                if (recipe != null && recipe.result == unit)
                {
                    string pair = $"{BriefOf(table, recipe.first)}+{BriefOf(table, recipe.second)}";
                    result = result == null ? pair : result + "/" + pair;
                }
            }

            return result;
        }

        // 조합 재료 이름 (랭크 있는 재료는 ★3, 조합 유닛은 괄호 안에 재료 족보)
        // 예) 하이카드 스카우트 ★3, 키커(하이카드+원페어)
        public static string MaterialOf(HandUnitTable table, UnitDefinition material)
        {
            if (material.HasStars || table.TryGetCategory(material, out _))
            {
                return HandUnitTable.Combination.MaterialLabel(material);
            }

            string source = SourceOf(table, material);
            return source == null ? material.DisplayName : $"{material.DisplayName}({source})";
        }

        // 족보 유닛은 족보 이름, 그 밖은 유닛 이름
        public static string BriefOf(HandUnitTable table, UnitDefinition unit)
        {
            return table.TryGetCategory(unit, out HandCategory category) ? Of(category) : unit.DisplayName;
        }
    }
}
