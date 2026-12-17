using PokerDefense.Game;

namespace PokerDefense.UI
{
    /**
     * AttackPatternNames
     *
     * 유닛의 공격 패턴명 (화면 표기용)
     */
    public static class AttackPatternNames
    {
        public static string Of(AttackPattern pattern) => pattern switch
        {
            AttackPattern.RoyalSalvo => Loc.T("pattern.royal_salvo"),
            AttackPattern.Rapid => Loc.T("pattern.rapid"),
            AttackPattern.Heavy => Loc.T("pattern.heavy"),
            AttackPattern.Multi => Loc.T("pattern.multi"),
            AttackPattern.Splash => Loc.T("pattern.splash"),
            AttackPattern.Pierce => Loc.T("pattern.pierce"),
            AttackPattern.Shotgun => Loc.T("pattern.shotgun"),
            _ => pattern.ToString(),
        };
    }
}
