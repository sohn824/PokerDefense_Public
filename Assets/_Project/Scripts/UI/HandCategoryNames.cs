using PokerDefense.Poker;

namespace PokerDefense.UI
{
    /**
     * HandCategoryNames
     *
     * 화면 표기용 족보명
     */
    public static class HandCategoryNames
    {
        public static string Of(HandCategory category) => category switch
        {
            HandCategory.HighCard => "하이카드",
            HandCategory.OnePair => "원페어",
            HandCategory.TwoPair => "투페어",
            HandCategory.ThreeOfAKind => "트리플",
            HandCategory.Straight => "스트레이트",
            HandCategory.Flush => "플러시",
            HandCategory.FullHouse => "풀하우스",
            HandCategory.FourOfAKind => "포카드",
            HandCategory.StraightFlush => "스트레이트 플러시",
            HandCategory.BackStraight => "백스트레이트",
            HandCategory.Mountain => "마운틴",
            HandCategory.BackStraightFlush => "백스트레이트 플러시",
            HandCategory.RoyalStraightFlush => "로열 스트레이트 플러시",
            _ => category.ToString(),
        };

        // 족보표에 보여줄 족보 조건 한 줄
        public static string RuleOf(HandCategory category) => category switch
        {
            HandCategory.HighCard => "족보 없음",
            HandCategory.OnePair => "같은 숫자 2장",
            HandCategory.TwoPair => "같은 숫자 2장이 두 쌍",
            HandCategory.ThreeOfAKind => "같은 숫자 3장",
            HandCategory.Straight => "숫자 5장이 이어짐",
            HandCategory.Flush => "같은 무늬 5장",
            HandCategory.FullHouse => "트리플 + 원페어",
            HandCategory.FourOfAKind => "같은 숫자 4장",
            HandCategory.StraightFlush => "같은 무늬로 숫자 5장이 이어짐",
            HandCategory.BackStraight => "A-2-3-4-5",
            HandCategory.Mountain => "A-K-Q-J-10",
            HandCategory.BackStraightFlush => "같은 무늬로 A-2-3-4-5",
            HandCategory.RoyalStraightFlush => "같은 무늬로 A-K-Q-J-10",
            _ => string.Empty,
        };
    }
}
