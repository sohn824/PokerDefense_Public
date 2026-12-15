using PokerDefense.Poker;
using System.Collections.Generic;
using System.Linq;

namespace PokerDefense.Game
{
    /**
     * RunStats
     *
     * 한 Run의 성과를 모으는 객체
     * 모으는 값 - 소환 수, 조합 수, 최고 족보, 최고 유닛
     * 쓰는 곳 - ResultScreen(최종 결과 화면), RunReporter(랭킹 서버 전송)
     */
    public sealed class RunStats
    {
        // 소환된 유닛(Pending)을 보드에 놓은 횟수 (배치·머지·교체 모두 포함)
        // 소환을 포기하면 세지 않고, 퇴장해도 줄지 않음
        public int Summons { get; private set; }

        [System.Serializable]
        public struct DamageTotal
        {
            public string id;
            public string name;
            public double amount;
        }

        readonly Dictionary<string, DamageTotal> totals = new Dictionary<string, DamageTotal>();
        public int FirstMythicWave { get; private set; }
        public DamageTotal Mvp => totals.Values.OrderByDescending(t => t.amount).FirstOrDefault();

        public void RecordMythic(int wave)
        {
            if (FirstMythicWave == 0) FirstMythicWave = wave;
        }

        public void RecordDamage(IReadOnlyList<CombatContext.UnitDamage> rows)
        {
            foreach (var row in rows)
            {
                RecordDamage(row.Unit.Definition, row.Amount);
            }
        }

        internal void RecordDamage(UnitDefinition unit, float amount)
        {
            if (amount <= 0f || string.IsNullOrEmpty(unit.Id))
            {
                return;
            }

            totals.TryGetValue(unit.Id, out var total);
            total.id = unit.Id;
            total.name = unit.DisplayName;
            total.amount += amount;
            totals[unit.Id] = total;
        }

        public DamageTotal[] RankedDamage() => totals.Values.OrderByDescending(t => t.amount).ToArray();

        public DamageTotal[] CaptureDamage() => totals.Values.ToArray();

        public void RestoreHighlights(int wave, DamageTotal[] saved)
        {
            FirstMythicWave = wave;
            totals.Clear();
            if (saved == null)
                return;
            foreach (var total in saved)
                if (!string.IsNullOrEmpty(total.id)) totals[total.id] = total;
        }

        // 유닛 두 기를 이종 조합한 횟수 (소환 수에는 더하지 않음)
        public int Combinations { get; private set; }

        // 이번 Run에서 확정한 족보 중 가장 희귀한 것 (HandRarity 기준, 확정한 적이 없으면 null)
        public HandCategory? BestHand { get; private set; }

        // 이번 Run에 보드에 올랐던 유닛 중 가장 높은 유닛 (퇴장한 유닛 포함)
        // 희귀도, 특수 유닛의 족보, DPS(공격력 × 초당 공격 횟수) 순으로 비교함
        public UnitInstance BestUnit { get; private set; }

        // 확정한 족보가 지금 기록보다 희귀하면 BestHand를 바꿈
        public void RecordHand(HandCategory category)
        {
            if (BestHand.HasValue && HandRarity.RankOf(BestHand.Value) >= HandRarity.RankOf(category))
            {
                return;
            }

            BestHand = category;
        }

        // Pending을 보드에 놓은 뒤 소환 수를 늘리고, 그 칸의 유닛이 BestUnit보다 높으면 BestUnit도 바꿈
        public void RecordSummon(UnitInstance unit, HandUnitTable table = null)
        {
            Summons++;
            RecordUnit(unit, table);
        }

        // 이종 조합 뒤 조합 수를 늘리고, 결과 유닛이 BestUnit보다 높으면 BestUnit도 바꿈
        public void RecordCombination(UnitInstance unit, HandUnitTable table = null)
        {
            Combinations++;
            RecordUnit(unit, table);
        }

        // unit이 BestUnit보다 높으면 BestUnit을 바꿈 (소환 수는 그대로)
        // table - 특수 유닛의 족보를 찾을 표 (없으면 족보를 비교하지 않음)
        public void RecordUnit(UnitInstance unit, HandUnitTable table = null)
        {
            if (unit == null)
            {
                return;
            }

            if (BestUnit != null && Compare(BestUnit, unit, table) >= 0)
            {
                return;
            }

            BestUnit = unit;
        }

        // 이어하기 - 저장해 둔 소환 수·조합 수·최고 족보·최고 유닛으로 되돌림 (기록한 적이 없으면 bestHand·bestUnit은 null)
        public void Restore(int summons, HandCategory? bestHand, UnitInstance bestUnit, int combinations = 0)
        {
            if (summons < 0)
            {
                throw new System.ArgumentOutOfRangeException(nameof(summons), $"소환 수는 0 이상이어야 함: {summons}");
            }

            if (combinations < 0)
            {
                throw new System.ArgumentOutOfRangeException(nameof(combinations), $"조합 수는 0 이상이어야 함: {combinations}");
            }

            RestoreHighlights(0, null);
            Summons = summons;
            Combinations = combinations;
            BestHand = bestHand;
            BestUnit = bestUnit;
        }

        // a가 높으면 양수, b가 높으면 음수, 같으면 0
        static int Compare(UnitInstance a, UnitInstance b, HandUnitTable table)
        {
            int result = a.Definition.Rarity.CompareTo(b.Definition.Rarity);

            if (result == 0)
            {
                result = SpecialRank(a, table).CompareTo(SpecialRank(b, table));
            }

            return result != 0 ? result : Dps(a).CompareTo(Dps(b));
        }

        // 특수 유닛이면 그 족보의 희귀도 등수, 아니면 -1
        static int SpecialRank(UnitInstance unit, HandUnitTable table)
            => table != null && unit.Definition.Special && table.TryGetCategory(unit.Definition, out HandCategory category)
                ? HandRarity.RankOf(category)
                : -1;

        static float Dps(UnitInstance unit) => unit.AttackPower * unit.AttacksPerSecond;
    }
}
