using System.Collections.Generic;
using System.Linq;
using System.Text;
using PokerDefense.Game;

namespace PokerDefense.UI
{
    /**
     * HouseListText
     *
     * 적용 중인 하우스 룰 목록 창에 적는 문구
     * 효과 탭 - 모든 유닛 공격력 합계, 규칙 변화, 조건부 효과(지금 받는 값), 늘 적용되는 효과, 페널티 순서
     * 카드 탭 - 고른 카드의 이름, 장수, 카드에 적힌 효과
     */
    public static class HouseListText
    {
        // 규칙을 바꾸는 효과 (카드 이름과 설명을 적음)
        static readonly HouseStat[] Rules =
        {
            HouseStat.WildFamily, HouseStat.FoldHp, HouseStat.BigHandRate, HouseStat.WaveJokers, HouseStat.DoubleTap, HouseStat.Overkill,
            HouseStat.DoubleUp, HouseStat.ReEntry, HouseStat.NoCommon, HouseStat.PenaltyCut, HouseStat.HighOdds,
            HouseStat.SummonTwice, HouseStat.DoubleStack, HouseStat.HeroPower, HouseStat.RetireGoal,
        };

        // 조건을 채워야 받는 효과 (카드 이름, 조건, 지금 받는 값을 적음, 수에 따라 커지면 하나당 값도 적음)
        static readonly HouseStat[] Conditions =
        {
            HouseStat.UpsetScale, HouseStat.PocketScale, HouseStat.TripsScale, HouseStat.ConnectorScale, HouseStat.MonotoneScale,
            HouseStat.IsolatedScale, HouseStat.ChipScale, HouseStat.JokerBankScale,
            HouseStat.PotPower, HouseStat.AntePower, HouseStat.RushPower, HouseStat.HandStreakPower, HouseStat.KindPower, HouseStat.EmptyPower,
            HouseStat.HighCardPower, HouseStat.CommonPower,
            HouseStat.PairCrowdPower, HouseStat.SetCrowdPower, HouseStat.StraightCrowdPower, HouseStat.FlushCrowdPower,
            HouseStat.TiltPower, HouseStat.ColdCallPower, HouseStat.WildDrawPower, HouseStat.MuckPower, HouseStat.FinalTableRate,
            HouseStat.StandPatPower, HouseStat.BluffPower, HouseStat.ShortStackPower, HouseStat.DeepStackPower,
            HouseStat.HotHandPower, HouseStat.MatePower, HouseStat.CornerRate,
            HouseStat.TopRowPower, HouseStat.SqueezePower, HouseStat.FullRingRate,
        };

        // 유닛 정보에 적는 효과 (그 유닛이 받고 있는 코어와 자리 효과)
        static readonly HouseStat[] UnitEffects =
        {
            HouseStat.UpsetScale, HouseStat.PocketScale, HouseStat.TripsScale, HouseStat.ConnectorScale, HouseStat.IsolatedScale,
            HouseStat.MatePower, HouseStat.TopRowPower, HouseStat.SqueezePower, HouseStat.CornerRate, HouseStat.FullRingRate,
        };

        // 늘 적용되는 효과 (이로우면 항상 적용, 해로우면 카드 페널티에 적음)
        // 고르는 즉시 받는 효과는 이미 받아 제외함
        static readonly HouseStat[] Totals =
        {
            HouseStat.AllPower, HouseStat.PairPower, HouseStat.SetPower, HouseStat.FlushPower, HouseStat.StraightFlushPower,
            HouseStat.SinglePower, HouseStat.MultiPower, HouseStat.MaxStarPower,
            HouseStat.ComboPower, HouseStat.SpecialPower,
            HouseStat.BossPower, HouseStat.SwarmPower, HouseStat.RunnerPower, HouseStat.TankPower, HouseStat.OverbetPower, HouseStat.DeadMoneyPower,
            HouseStat.OpeningPower, HouseStat.ValuePower, HouseStat.RiverPower, HouseStat.EarlyPower, HouseStat.LastCallPower,
            HouseStat.AllRate, HouseStat.StraightRate, HouseStat.StealRate, HouseStat.AllRange, HouseStat.FlushRange, HouseStat.Spread, HouseStat.Area,
            HouseStat.TimeLimit, HouseStat.BossJokers, HouseStat.BossRetire, HouseStat.LossJokers, HouseStat.EnemyHp, HouseStat.EnemyCount,
            HouseStat.LifeDamage, HouseStat.MaxLife, HouseStat.Exchange, HouseStat.ExchangeTurns, HouseStat.RetireRate,
        };

        // 효과 탭
        public static string Effects(HouseRun house, StageContext stage, GridBoard board, HouseMoment moment)
        {
            HouseRule rule = house.Rule;
            var text = new StringBuilder();

            float shared = rule.SharedPowerOf(board.Slots, moment);
            AppendRow(text, $"<size=115%><b>{Loc.T("house.list_shared")}</b></size>",
                $"<size=135%><b>{HouseCardText.Percent(shared)}</b></size>", ColorOf(shared));

            AppendRules(text, rule, stage);
            AppendConditions(text, rule, board, moment);
            AppendTotals(text, rule, true);
            AppendTotals(text, rule, false);

            // 카드의 페널티가 아니라 웨이브 난이도라 마지막에 흐리게 적음
            text.Append($"\n\n<size=87%><color={UiStyle.MutedHex}>")
                .Append(Loc.F("house.list_enemy_hp", house.Picks.Count + 1, HouseCardText.Percent(rule.EnemyHpBonus))).Append("</color></size>");
            return text.ToString();
        }

        // slot에 있는 unit이 지금 받는 코어와 자리 효과의 이름과 값 (없으면 null)
        public static string UnitLine(HouseRule rule, UnitDefinition unit, GridBoard board, int slot)
        {
            if (rule == null)
            {
                return null;
            }

            var parts = new List<string>();
            foreach (HouseStat stat in UnitEffects)
            {
                float value = rule.UnitEffectOf(stat, unit, board.Slots, slot);
                if (value > 0f)
                {
                    string kind = HouseCardText.IsScale(stat) ? "scale"
                        : stat == HouseStat.CornerRate || stat == HouseStat.FullRingRate ? "rate" : "power";
                    parts.Add(Loc.F($"info.effect_{kind}", HouseCardText.Name(CardOf(stat).Id), HouseCardText.Value(stat, value)));
                }
            }

            return parts.Count == 0 ? null : string.Join(", ", parts);
        }

        // 카드 탭 (높은 등급을 먼저 두고 많이 고른 순서)
        public static string Cards(HouseRun house)
        {
            var text = new StringBuilder();

            foreach (var group in house.Picks.GroupBy(card => card)
                .OrderByDescending(group => group.Key.Grade).ThenByDescending(group => group.Count()))
            {
                HouseCard card = group.Key;
                text.Append(text.Length == 0 ? string.Empty : "\n");
                text.Append($"<color={UnitRarityNames.HexOf(HouseCardText.RarityOf(card.Grade))}><b>{HouseCardText.Name(card.Id)}</b></color>");
                text.Append(group.Count() > 1 ? $" x{group.Count()}" : string.Empty);
                text.Append($"\n<size=87%><color={UiStyle.MutedHex}>{HouseCardText.Effect(card.Stat, card.Value)}");
                text.Append(card.PenaltyStat.HasValue ? $"\n{Loc.F("house.penalty", HouseCardText.Effect(card.PenaltyStat.Value, card.Penalty))}" : string.Empty);
                text.Append("</color></size>");
            }

            return text.ToString();
        }

        static void AppendRules(StringBuilder text, HouseRule rule, StageContext stage)
        {
            bool titled = false;

            foreach (HouseStat stat in Rules)
            {
                float value = rule.Sum(stat);
                if (value == 0f)
                {
                    continue;
                }

                AppendTitle(text, "house.list_rules", ref titled);
                HouseCard card = CardOf(stat);
                string color = UnitRarityNames.HexOf(HouseCardText.RarityOf(card.Grade));
                string used = stat == HouseStat.ReEntry && stage.HasReEntered ? $" ({Loc.T("house.list_used")})" : string.Empty;
                text.Append($"\n<color={color}>{HouseCardText.Name(card.Id)}</color>{used}");
                text.Append($"\n<size=87%><color={UiStyle.MutedHex}>{HouseCardText.Effect(stat, value)}</color></size>");
            }
        }

        static void AppendConditions(StringBuilder text, HouseRule rule, GridBoard board, HouseMoment moment)
        {
            bool titled = false;

            foreach (HouseStat stat in Conditions)
            {
                float value = rule.Sum(stat);
                if (value == 0f)
                {
                    continue;
                }

                AppendTitle(text, "house.list_conditions", ref titled);
                int count = CountOf(stat, rule, board, moment, out float best);
                // 세는 값마다 더하는 효과는 곱한 합계, 나머지는 조건을 채운 유닛이 받는 값
                bool perCount = stat == HouseStat.RushPower || stat == HouseStat.HandStreakPower
                    || stat == HouseStat.ChipScale || stat == HouseStat.JokerBankScale
                    || stat == HouseStat.KindPower || stat == HouseStat.EmptyPower
                    || stat == HouseStat.HighCardPower || stat == HouseStat.CommonPower || IsFamilyCrowd(stat);
                float total = stat == HouseStat.PotPower ? moment.PotPower : stat == HouseStat.AntePower ? moment.AntePower : perCount ? value * count : best > 0f ? best : value;
                string now = count == 0 ? Loc.T("house.list_off") : HouseCardText.IsScale(stat) ? $"×{1f + total:0.##}" : HouseCardText.Value(stat, total);
                string label = $"{HouseCardText.Name(CardOf(stat).Id)} <size=87%><color={UiStyle.MutedHex}>{Loc.F($"house.when.{stat}", count, HouseCardText.Value(stat, value))}</color></size>";
                AppendRow(text, label, now, count == 0 ? UiStyle.MutedHex : ColorOf(value));
            }
        }

        static void AppendTotals(StringBuilder text, HouseRule rule, bool good)
        {
            bool titled = false;

            foreach (HouseStat stat in Totals)
            {
                float value = HouseCardText.Applied(stat, rule.Sum(stat));
                if (value != 0f && IsGood(stat, value) == good)
                {
                    AppendTitle(text, good ? "house.list_always" : "house.list_penalties", ref titled);
                    AppendRow(text, Loc.T($"house.short.{stat}"), HouseCardText.Value(stat, value), good ? HouseCardText.BuffHex : UiStyle.WarningHex);
                }
            }
        }

        // 조건부 효과가 세는 수 (연속 클리어, 조커, 종류, 빈칸, 조건을 채운 유닛, 웨이브 조건이면 0이나 1)
        // best - 조건을 채운 유닛이 받는 가장 큰 값 (유닛을 세지 않는 효과면 0)
        static int CountOf(HouseStat stat, HouseRule rule, GridBoard board, HouseMoment moment, out float best)
        {
            best = 0f;
            switch (stat)
            {
                case HouseStat.RushPower:
                    return moment.ClearStreak;
                case HouseStat.JokerBankScale:
                    return moment.Jokers;
                case HouseStat.ChipScale:
                    return moment.LostLife;
                case HouseStat.HandStreakPower:
                    return moment.HandStreak;
                case HouseStat.PotPower:
                    return moment.PotPower > 0f ? 1 : 0;
                case HouseStat.AntePower:
                    return moment.AntePower > 0f ? 1 : 0;
                case HouseStat.TiltPower:
                    return moment.IsTilted ? 1 : 0;
                case HouseStat.ColdCallPower:
                    return moment.IsColdCall ? 1 : 0;
                case HouseStat.WildDrawPower:
                    return moment.IsWildDraw ? 1 : 0;
                case HouseStat.MuckPower:
                    return moment.HasRetired ? 1 : 0;
                case HouseStat.FinalTableRate:
                    return moment.IsBossWave ? 1 : 0;
                case HouseStat.KindPower:
                    return board.Slots.Where(unit => unit != null).Select(unit => unit.Definition).Distinct().Count();
                case HouseStat.EmptyPower:
                    return board.Slots.Count(unit => unit == null);
                case HouseStat.HighCardPower:
                    return rule.HighCardCount(board.Slots);
                case HouseStat.PairCrowdPower:
                case HouseStat.SetCrowdPower:
                case HouseStat.StraightCrowdPower:
                case HouseStat.FlushCrowdPower:
                case HouseStat.MonotoneScale:
                    return rule.FamilyCount(stat, board.Slots);
                case HouseStat.CommonPower:
                    return HouseRule.CommonCount(board.Slots);
                case HouseStat.StandPatPower:
                    return moment.IsStandPat ? 1 : 0;
                case HouseStat.BluffPower:
                    return moment.IsBluff ? 1 : 0;
                case HouseStat.ShortStackPower:
                    return moment.IsShortStack ? 1 : 0;
                case HouseStat.DeepStackPower:
                    return moment.IsDeepStack ? 1 : 0;
            }

            int units = 0;
            for (int slot = 0; slot < board.Slots.Count; slot++)
            {
                UnitInstance unit = board.Slots[slot];
                if (unit != null)
                {
                    float bonus = stat == HouseStat.HotHandPower ? rule.HotHandBonusOf(unit.Definition, moment)
                        : rule.UnitEffectOf(stat, unit.Definition, board.Slots, slot);
                    best = bonus > best ? bonus : best;
                    units += bonus > 0f ? 1 : 0;
                }
            }

            return units;
        }

        static bool IsFamilyCrowd(HouseStat stat)
        {
            return stat == HouseStat.PairCrowdPower || stat == HouseStat.SetCrowdPower
                || stat == HouseStat.StraightCrowdPower || stat == HouseStat.FlushCrowdPower;
        }

        // 묶음의 첫 줄을 적기 전에 제목을 한 번만 적음
        static void AppendTitle(StringBuilder text, string key, ref bool titled)
        {
            if (titled == false)
            {
                text.Append($"\n\n<color={UiStyle.GoldHex}><b>{Loc.T(key)}</b></color>");
                titled = true;
            }
        }

        // 왼쪽 이름과 오른쪽 값을 한 줄에 적음 (줄 높이를 0으로 두어 값이 같은 줄에 겹쳐 놓임)
        static void AppendRow(StringBuilder text, string label, string value, string color)
        {
            text.Append(text.Length == 0 ? string.Empty : "\n")
                .Append($"{label}<line-height=0>\n<align=right><color={color}>{value}</color></align></line-height>");
        }

        static HouseCard CardOf(HouseStat stat) => HouseCard.All.First(card => card.Stat == stat);

        static string ColorOf(float value) => value < 0f ? UiStyle.WarningHex : HouseCardText.BuffHex;

        // 줄어야 이로운 값 (적의 체력, 수, 라이프 피해)과 늘 해로운 교체 횟수 제한만 부호를 뒤집어 봄
        static bool IsGood(HouseStat stat, float value)
        {
            bool lowerIsBetter = stat == HouseStat.EnemyHp || stat == HouseStat.EnemyCount || stat == HouseStat.LifeDamage || stat == HouseStat.ExchangeTurns;
            return lowerIsBetter ? value < 0f : value > 0f;
        }
    }
}
