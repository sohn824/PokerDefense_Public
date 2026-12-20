using System;
using System.Collections.Generic;
using System.Linq;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * HandUnitTable
     *
     * 족보별 소환 유닛과 이종 조합 레시피를 담은 표 (에셋은 Data/HandUnitTable.asset 1개)
     *
     * 쓰는 곳
     * PlacementController - 족보 소환 유닛과 두 재료에 맞는 조합 레시피를 찾음
     * RoundScreen - 손패를 맞추는 동안 소환될 유닛을 미리 보여줌
     * HandCheatWindow(에디터) - 치트 창에 족보별로 소환될 유닛을 보여줌
     *
     * 족보와 유닛을 코드가 아니라 표로 연결해, 코드 수정 없이 밸런스를 바꿀 수 있음
     * 예) 백스트레이트는 정통 포커에서는 가장 약한 스트레이트지만 스트레이트와 다른 전용 유닛을 줌
     */
    [CreateAssetMenu(menuName = "PokerDefense/Hand Unit Table", fileName = "HandUnitTable")]
    public sealed class HandUnitTable : ScriptableObject
    {
        // 족보 1개와 그 족보로 소환할 유닛
        // category는 에셋에 이름이 아니라 정수 값으로 저장됨 (예: category: 4 = Straight)
        // HandCategory 중간에 새 족보를 끼워 넣으면 뒤쪽 값이 한 칸씩 밀려 엉뚱한 유닛과 연결됨
        // 그러므로 새 족보는 HandCategory 맨 뒤에 추가해야 함
        [Serializable]
        public struct Entry
        {
            public HandCategory category;
            public UnitDefinition unit;
        }

        // 족보별 연결 (족보마다 1줄)
        [SerializeField] Entry[] entries;

        // 재료 두 기를 소비하는 레시피 (재료 순서는 무관함, 같은 유닛 두 기를 쓰는 레시피도 있음)
        // 랭크 있는 재료는 ★3만, 랭크 없는 재료(특수·조합 전용)는 그대로 씀
        // 결과는 랭크 없는 유닛(조합 전용 또는 특수)
        // 조합 전용 유닛은 레시피에 재료로 적힌 것(키커·스플릿 팟)만 다시 재료가 됨
        [Serializable]
        public sealed class Combination
        {
            public UnitDefinition first;
            public UnitDefinition second;
            public UnitDefinition result;

            // 재료 종류·랭크만 검사함 (준비 상태와 슬롯 검사는 Controller·GridBoard가 맡음)
            public bool Matches(UnitInstance a, UnitInstance b)
            {
                return a != null && b != null && IsReady(a) && IsReady(b)
                    && result != null && result.HasStars == false
                    && ((a.Definition == first && b.Definition == second)
                        || (a.Definition == second && b.Definition == first));
            }

            // unit이 이 레시피의 재료로 바로 쓸 수 있는 유닛인지
            public bool Uses(UnitInstance unit)
            {
                return unit != null && IsReady(unit) && (unit.Definition == first || unit.Definition == second);
            }

            // 재료로 쓸 수 있는 랭크인지 (랭크가 있으면 ★3, 없으면 그대로)
            public static bool IsReady(UnitInstance unit)
            {
                return unit.HasStars == false || unit.Star == UnitDefinition.MaxStar;
            }

            // 안내 문구에 쓰는 재료 이름 (랭크 있는 재료는 ★3을 붙임)
            public static string MaterialLabel(UnitDefinition material)
            {
                return material.HasStars ? $"{material.DisplayName} ★3" : material.DisplayName;
            }
        }

        // 등록된 레시피만 지원함 (족보별 entries와 분리함)
        [SerializeField] Combination[] combinations = Array.Empty<Combination>();
        public System.Collections.Generic.IReadOnlyList<Combination> Combinations => combinations;

        // 결과 유닛 희귀도 오름차순의 레시피 (조합표 화면·치트 창용)
        // 같은 희귀도는 패로 바로 만드는 유닛을 앞에, 조합 전용 유닛을 뒤에 둠
        // 그 안에서는 등록 순서
        public List<Combination> CombinationsByRarity() =>
            combinations.OrderBy(recipe => recipe.result == null ? UnitRarity.Common : recipe.result.Rarity)
                .ThenBy(recipe => recipe.result != null && recipe.result.CombinationOnly).ToList();

        // 두 재료에 맞는 첫 레시피를 반환함 (없으면 null)
        public Combination FindCombination(UnitInstance a, UnitInstance b)
        {
            foreach (Combination recipe in combinations)
                if (recipe != null && recipe.Matches(a, b))
                    return recipe;
            return null;
        }

        // 표에 적힌 순서 그대로의 연결 (족보표 화면이 이 순서로 보여줌)
        public System.Collections.Generic.IReadOnlyList<Entry> Entries => entries;

        // 족보 유닛과 조합 결과에서 id가 같은 유닛을 찾음 (이어하기용, 없으면 null)
        public UnitDefinition FindById(string id)
        {
            foreach (Entry entry in entries)
            {
                if (entry.unit != null && entry.unit.Id == id)
                {
                    return entry.unit;
                }
            }

            foreach (Combination recipe in combinations)
            {
                if (recipe != null && recipe.result != null && recipe.result.Id == id)
                    return recipe.result;
            }
            return null;
        }

        // unit을 소환하는 족보 (정보 카드에 족보 이름을 보여줄 때 씀, 없으면 false)
        public bool TryGetCategory(UnitDefinition unit, out HandCategory category)
        {
            foreach (Entry entry in entries)
            {
                if (entry.unit != null && entry.unit == unit)
                {
                    category = entry.category;
                    return true;
                }
            }

            category = default;
            return false;
        }

        // category에 연결된 유닛을 반환함 (맞는 연결이 없거나 유닛이 비어 있으면 예외)
        public UnitDefinition GetDefinition(HandCategory category)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].category == category && entries[i].unit != null)
                {
                    return entries[i].unit;
                }
            }

            throw new InvalidOperationException($"{name}에 {category} 연결이 없음");
        }
    }
}
