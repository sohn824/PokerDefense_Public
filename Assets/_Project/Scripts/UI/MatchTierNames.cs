using PokerDefense.Game;
using TMPro;
using UnityEngine;

namespace PokerDefense.UI
{
    // 대전 계급의 이름과 배지
    public static class MatchTierNames
    {
        static readonly string[] Divisions = { "III", "II", "I" };
        static readonly string[] Keys = { "match.tier_bronze", "match.tier_silver", "match.tier_gold", "match.tier_platinum", "match.tier_diamond" };

        static TMP_SpriteAsset badges;

        static int Group(MatchTier tier) => (int)tier / Divisions.Length;

        // 글자 앞에 붙이는 배지 그림, 배지 순서는 브론즈부터 로열까지
        public static string Badge(TMP_Text label, MatchTier tier)
        {
            if (badges == null)
            {
                badges = Resources.Load<TMP_SpriteAsset>("MatchTierBadges");
            }
            if (label.spriteAsset != badges)
            {
                label.spriteAsset = badges;
            }
            return $"<sprite={Group(tier)}>";
        }

        // 로열은 단계가 없음
        public static string Division(MatchTier tier) => Divisions[(int)tier % Divisions.Length];

        public static string Of(MatchTier tier)
        {
            if (tier == MatchTier.Royal)
            {
                return Loc.T("match.tier_royal");
            }
            return $"{Loc.T(Keys[Group(tier)])} {Division(tier)}";
        }

        // 금색 계급 이름과 RP
        public static string WithRp(MatchTier tier, uint rp) => $"<color={UiStyle.GoldHex}>{Of(tier)}</color> {rp} RP";
    }
}
