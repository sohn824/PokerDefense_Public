using System.Collections.Generic;
using System.Text;
using PokerDefense.Game;

namespace PokerDefense.UI
{
    /**
     * EnemyTypeNames
     *
     * 적 종류를 화면에 표시할 문자열로 바꾸는 클래스
     */
    public static class EnemyTypeNames
    {
        public static string Of(EnemyType type) => type switch
        {
            EnemyType.Swarm => Loc.T("enemy.swarm"),
            EnemyType.Runner => Loc.T("enemy.runner"),
            EnemyType.Tank => Loc.T("enemy.tank"),
            EnemyType.Boss => Loc.T("enemy.boss"),
            _ => Loc.T("enemy.normal"),
        };

        // 종류별 특성 한 줄
        public static string TraitOf(EnemyType type) => type switch
        {
            EnemyType.Swarm => Loc.T("enemy_trait.swarm"),
            EnemyType.Runner => Loc.T("enemy_trait.runner"),
            EnemyType.Tank => Loc.T("enemy_trait.tank"),
            EnemyType.Boss => Loc.T("enemy_trait.boss"),
            _ => Loc.T("enemy_trait.normal"),
        };

        // 이 적을 막는 데 유리한 공격 방식 한 줄 (일반 적과 보스는 따로 없어 빈 문자열)
        public static string AdviceOf(EnemyType type) => type switch
        {
            EnemyType.Swarm => Loc.T("enemy_advice.swarm"),
            EnemyType.Runner => Loc.T("enemy_advice.runner"),
            EnemyType.Tank => Loc.T("enemy_advice.tank"),
            _ => string.Empty,
        };

        // 처리하지 못한 적을 표현하는 한 줄의 문자열을 만듦 (없으면 빈 문자열)
        public static string Unresolved(IReadOnlyList<CombatContext.UnresolvedCount> unresolved)
        {
            if (unresolved == null || unresolved.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            int pending = 0;

            for (int i = 0; i < unresolved.Count; i++)
            {
                CombatContext.UnresolvedCount r = unresolved[i];
                pending += r.Pending;

                if (r.Total <= 0)
                {
                    continue;
                }

                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(Of(r.Type)).Append(' ').Append(r.Total);
            }

            if (pending > 0)
            {
                sb.Append(" (").Append(Loc.F("enemy.pending", pending)).Append(')');
            }

            return sb.ToString();
        }
    }
}
