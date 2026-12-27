using PokerDefense.Game;

namespace PokerDefense.UI
{
    // 대전 계급의 이름
    public static class MatchTierNames
    {
        public static string Of(MatchTier tier)
        {
            switch (tier)
            {
                case MatchTier.Rookie: return Loc.T("match.tier_rookie");
                case MatchTier.Regular: return Loc.T("match.tier_regular");
                case MatchTier.HighRoller: return Loc.T("match.tier_high_roller");
                case MatchTier.Shark: return Loc.T("match.tier_shark");
                default: return Loc.T("match.tier_legend");
            }
        }

        // 금색 계급 이름과 RP
        public static string WithRp(MatchTier tier, uint rp) => $"<color={UiStyle.GoldHex}>{Of(tier)}</color> {rp} RP";
    }
}
