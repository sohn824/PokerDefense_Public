using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * UnitRarityNames
     *
     * 유닛 희귀도의 이름과 색 (화면 표기용)
     * 랭크 별의 금색(#FFD76B)과 겹치지 않게 전설은 주황으로 둠
     */
    public static class UnitRarityNames
    {
        public static string Of(UnitRarity rarity) => rarity switch
        {
            UnitRarity.Common => Loc.T("rarity.common"),
            UnitRarity.Uncommon => Loc.T("rarity.uncommon"),
            UnitRarity.Rare => Loc.T("rarity.rare"),
            UnitRarity.Epic => Loc.T("rarity.epic"),
            UnitRarity.Legendary => Loc.T("rarity.legendary"),
            UnitRarity.Mythic => Loc.T("rarity.mythic"),
            _ => rarity.ToString(),
        };

        public static Color ColorOf(UnitRarity rarity) => rarity switch
        {
            UnitRarity.Uncommon => new Color(0.42f, 0.84f, 0.42f),
            UnitRarity.Rare => new Color(0.35f, 0.66f, 1f),
            UnitRarity.Epic => new Color(0.71f, 0.49f, 1f),
            UnitRarity.Legendary => new Color(1f, 0.6f, 0.2f),
            UnitRarity.Mythic => new Color(1f, 0.35f, 0.45f),
            _ => new Color(0.75f, 0.78f, 0.82f),
        };

        // TMP 서식 태그 안에 넣는 색 (예: "<color=#5AA8FF>")
        public static string HexOf(UnitRarity rarity) => "#" + ColorUtility.ToHtmlStringRGB(ColorOf(rarity));

        // 등급 이름을 등급색으로 칠한 서식 문자열
        public static string Tag(UnitRarity rarity) => $"<color={HexOf(rarity)}>{Of(rarity)}</color>";
    }
}
