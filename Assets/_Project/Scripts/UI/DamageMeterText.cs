using System.Collections.Generic;
using System.Text;
using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * DamageMeterText
     *
     * 직전 전투에서 유닛마다 넣은 피해를 막대와 수치로 적은 문구 (라운드 결과 화면·직전 전투 줄이 사용)
     * 같은 유닛·같은 성급은 한 줄로 합쳐 ×N으로 적음
     * 막대는 가장 많이 넣은 유닛을 꽉 찬 칸으로 두고 나머지를 비율대로 채움
     * 막대 색은 유닛 희귀도 색, 괄호 안은 전체 피해 중 비율
     */
    public static class DamageMeterText
    {
        // 막대 칸 수
        const int BarCells = 10;

        // 막대 한 칸 (정적 글꼴에 있는 글자여야 함)
        const char Cell = '■';

        // 빈 막대 칸 색
        const string EmptyColor = "#3A3F4A";

        // 문구 왼쪽 여백 (문구 폭의 비율, 긴 유닛 이름도 한 줄에 들어가게 맞춘 값)
        const string LeftMargin = "6%";

        // damage의 앞에서부터 최대 limit줄을 적음 (유닛이 없으면 빈 문자열)
        public static string Lines(IReadOnlyList<CombatContext.UnitDamage> damage, int limit)
        {
            if (damage == null || damage.Count == 0)
            {
                return "";
            }

            // damage는 큰 순서라 첫 유닛이 가장 많이 넣은 유닛
            float top = damage[0].Amount;
            float total = 0f;
            for (int i = 0; i < damage.Count; i++)
            {
                total += damage[i].Amount;
            }

            // 쓰는 두 화면 모두 가운데 정렬이라 줄마다 막대 시작점이 달라짐
            // 이 문구만 왼쪽 정렬하고 왼쪽 여백을 줘서 막대를 한 줄로 맞춤
            StringBuilder text = new StringBuilder($"<align=left><margin-left={LeftMargin}>");
            int count = Mathf.Min(limit, damage.Count);

            for (int i = 0; i < count; i++)
            {
                CombatContext.UnitDamage entry = damage[i];
                UnitDefinition definition = entry.Unit.Definition;

                // 조금이라도 넣었으면 한 칸은 채워서 0과 구분함
                int filled = top > 0f ? Mathf.RoundToInt(BarCells * entry.Amount / top) : 0;
                if (entry.Amount > 0f && filled == 0)
                {
                    filled = 1;
                }

                int percent = total > 0f ? Mathf.RoundToInt(100f * entry.Amount / total) : 0;
                string star = definition.HasStars ? $" ★{entry.Unit.Star}" : "";
                string copies = entry.Count > 1 ? $" ×{entry.Count}" : "";

                if (i > 0)
                {
                    text.Append('\n');
                }

                text.Append($"<color={UnitRarityNames.HexOf(definition.Rarity)}>{new string(Cell, filled)}</color>");
                text.Append($"<color={EmptyColor}>{new string(Cell, BarCells - filled)}</color>");
                text.Append($" {definition.DisplayName}{star}{copies}  {entry.Amount:N0} ({percent}%)");
            }

            text.Append("</margin></align>");
            return text.ToString();
        }
    }
}
