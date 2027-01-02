#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.EditorTools
{
    /**
     * BalanceSimPolicy
     *
     * BalanceSimRunner가 손패 교체·유닛 배치·조합·자리 이동을 고를 때 쓰는 판단 기준
     * 보드 점수 - 유닛마다 추정 DPS × 트랙 사거리 비율 × 전략 가중치를 더하고 조합 레시피 진행도 보너스를 더함
     * 추정 DPS - 공격력 × 초당 공격 × 한 번에 맞히는 적 수 추정치 (대략값이라 실제 전투 결과와 다를 수 있음)
     * 교체 - 바꿀 자리 묶음마다 남은 카드에서 몬테카를로로 뽑아 소환 유닛이 올려 줄 보드 점수의 기대값을 비교함
     *
     * 전략
     * no_exchange·greedy - 가중치 없음 (교체는 BalanceSimRunner의 기존 규칙)
     * expected - 가중치 없음, 교체를 기대값으로 고름
     * rapid - 기본 초당 공격이 2 이상인 연사형 유닛 가치를 3배로 봄
     * balanced - 같은 공격 방식 묶음 안에서 두 번째 유닛부터 가치를 절반씩 줄여 한 방식에 몰리지 않게 함
     * combo_rush - 조합 결과 보너스를 크게 보고 재료 진행도를 일찍부터 쳐 줌
     * collector - 유닛 종류마다 가장 센 한 기의 가치를 2배로 봐 보드에 없는 유닛을 먼저 노림
     *             보드에 없는 조합 결과로 가는 재료 진행 보너스도 2배로 봄
     */
    public sealed class BalanceSimPolicy
    {
        // 교체 묶음 하나마다 뽑아 보는 횟수
        const int Samples = 300;

        // 사거리 비율을 잴 때 트랙에서 고르게 찍는 점 수
        const int TrackSamples = 400;

        // 사거리 밖 자리라도 0점이 되지 않게 하는 하한
        const float MinCoverage = 0.05f;

        const float RapidAps = 2f;
        const float RapidWeight = 3f;
        const float BalanceDecay = 0.5f;
        const float ComboWeight = 0.5f;
        const float ComboRushWeight = 1.5f;
        const float CollectorWeight = 2f;

        // 이보다 작은 점수 차이는 같은 것으로 봄 (같은 점수 사이를 오가지 않게 함)
        const float Epsilon = 0.01f;

        public enum PlacementKind
        {
            Place,
            Replace,
            Discard,
        }

        // 카드를 고를 때 조커 한 장, 줄어드는 교체 한 장, 라이프 피해 +100%를 보드 점수 비율로 친 값 (대략값)
        const float JokerValue = 0.02f;
        const float ExchangeValue = 0.05f;
        const float LifeDamageValue = 0.05f;

        // 라이프 1, 최대 라이프 1, 시간 초과 때 받는 조커 한 장을 보드 점수 비율로 친 값 (대략값)
        const float LifeValue = 0.02f;
        const float MaxLifeValue = 0.03f;
        const float LossJokerValue = 0.03f;

        // 전체 피해 중 보스에게, 체력이 많이 남은 적에게 들어가는 비율 (대략값)
        const float BossShare = 0.25f;
        const float OpeningShare = 0.25f;

        // 웨이브마다 달라지는 조건을 채우는 비율 (대략값, 숏 스택은 라이프가 아직 많을 때의 값)
        const float StandPatShare = 0.5f;
        const float HotHandShare = 0.35f;
        const float ShortStackShare = 0.03f;
        const float BigHandShare = 0.2f;
        const float BluffShare = 0.15f;
        const float DeepStackShare = 0.7f;

        // 웨이브 시간 중 첫 10초와 마지막 10초에 넣는 피해의 비율, 체력이 적게 남은 적에게 넣는 피해의 비율 (대략값)
        const float StealShare = 0.35f;
        const float LastCallShare = 0.3f;
        const float ValueShare = 0.45f;

        // 적 종류마다, 처음 맞는 적에게, 적이 얼마 남지 않았을 때 넣는 피해의 비율 (대략값)
        const float SwarmShare = 0.25f;
        const float RunnerShare = 0.15f;
        const float TankShare = 0.2f;
        const float OverbetShare = 0.15f;
        const float DeadMoneyShare = 0.35f;

        // 손패와 웨이브 조건을 채우는 비율, 같은 계열 손패가 이어지는 평균 횟수 (대략값)
        const float TiltShare = 0.15f;
        const float ColdCallShare = 0.1f;
        const float WildDrawShare = 0.2f;
        const float MuckShare = 0.6f;
        const float HandStreakAverage = 0.5f;

        // 보드 점수로 잴 수 없는 신화 카드를 보드 점수 비율로 친 값 (대략값)
        const float OverkillValue = 0.1f;
        const float DoubleUpValue = 0.12f;
        const float ReEntryValue = 0.15f;
        const float NoCommonValue = 0.1f;
        const float HighOddsValue = 0.2f;
        const float PenaltyCutValue = 0.02f;
        // 일반 등급 유닛을 소환하는 웨이브의 비율 (어림값)
        const float CommonHandShare = 0.25f;
        const float HeroValue = 0.08f;
        const float MonotoneUnits = 4f;
        const float SummonTwiceValue = 0.1f;
        const float DoubleStackValue = 0.25f;
        const float PromoteValue = 0.05f;
        const float RetirePointValue = 0.0025f;
        const float RetireGoalValue = 0.03f;
        const float ExchangeTurnsValue = 0.1f;

        // 이번 웨이브에만 받는 공격력을 계속 남는 보드 점수와 견줄 때의 비중
        const float WaveBonusWeight = 0.15f;

        // 제한 시간 1초의 값어치를 잴 때 기준으로 삼는 웨이브 길이 (초)
        const float TypicalTimeLimit = 28f;

        // 지금 적용 중인 하우스 룰 (클래식이거나 고른 카드가 없으면 null, BalanceSimRunner가 판단 전에 넣음)
        public HouseRule Rule { get; set; }

        // 지금 라이프가 숏 스택 조건에 드는지 (BalanceSimRunner가 판단 전에 넣음)
        public bool IsShortStack { get; set; }

        // 지금 라이프, 조커, 연속 클리어로 채운 조건 (BalanceSimRunner가 판단 전에 넣음)
        public HouseMoment Now { get; set; }

        readonly string strategy;
        readonly HandUnitTable table;
        readonly Dictionary<HandCategory, UnitDefinition> unitByCategory = new Dictionary<HandCategory, UnitDefinition>();
        readonly Dictionary<long, float> coverageCache = new Dictionary<long, float>();
        readonly System.Random random;

        public BalanceSimPolicy(string strategy, HandUnitTable table, int seed)
        {
            this.strategy = strategy;
            this.table = table;
            random = new System.Random(seed);

            foreach (HandUnitTable.Entry entry in table.Entries)
            {
                if (entry.unit != null)
                {
                    unitByCategory[entry.category] = entry.unit;
                }
            }
        }

        // 교체를 기대값으로 고르는 전략인지 (아니면 BalanceSimRunner의 기존 규칙을 씀)
        public bool UsesExpectedExchange =>
            strategy == "expected" || strategy == "rapid" || strategy == "balanced" || strategy == "combo_rush"
            || strategy == "collector";

        public static UnitInstance[] Snapshot(GridBoard board)
        {
            UnitInstance[] slots = new UnitInstance[GridBoard.SlotCount];
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                slots[i] = board[i];
            }
            return slots;
        }

        // 보드 점수 (클수록 좋은 보드)
        // countReady - 두 재료가 모두 준비된 레시피의 보너스도 셈 (조합할지 고를 때는 빼야 조합 전후를 바르게 비교함)
        public float Score(UnitInstance[] slots, bool countReady = true)
        {
            float total = 0f;
            Dictionary<int, List<float>> groups = strategy == "balanced" ? new Dictionary<int, List<float>>() : null;
            float kindBonus = Rule == null ? 0f : Rule.KindBonusOf(slots) + Rule.EmptyBonusOf(slots);
            // 표식은 플러시 계열이 MonotoneUnits기면 거의 모든 적에게 남는 것으로 침
            float mark = Rule == null ? 1f
                : 1f + Rule.Sum(HouseStat.MonotoneScale) * Mathf.Min(1f, Rule.FamilyCount(HouseStat.MonotoneScale, slots) / MonotoneUnits);
            Dictionary<UnitDefinition, float> kinds = strategy == "collector" ? new Dictionary<UnitDefinition, float>() : null;

            for (int i = 0; i < slots.Length; i++)
            {
                UnitInstance unit = slots[i];
                if (unit == null)
                {
                    continue;
                }

                float boardBonus = Rule == null ? 0f : kindBonus + Rule.MateBonusOf(unit.Definition, slots, i)
                    + Rule.TopRowBonusOf(i) + Rule.SqueezeBonusOf(slots, i) + Rule.CrowdBonusOf(unit.Definition, slots);
                float value = EffectiveDps(unit, boardBonus, Rule == null ? 0f : Rule.BoardRateOf(slots, i)) * Coverage(i, HouseRule.RangeOf(unit, Rule)) * Weight(unit.Definition)
                    * (Rule == null ? 1f : Rule.CoreScaleOf(unit.Definition, slots, i)) * mark;

                // 종류마다 가장 센 한 기만 기억해 두었다가 마지막에 그 가치를 한 번 더 더함 (collector의 2배)
                if (kinds != null && (kinds.TryGetValue(unit.Definition, out float kindBest) == false || value > kindBest))
                {
                    kinds[unit.Definition] = value;
                }

                if (groups == null)
                {
                    total += value;
                    continue;
                }

                int group = Group(unit.Definition.Pattern);
                if (groups.TryGetValue(group, out List<float> list) == false)
                {
                    list = new List<float>();
                    groups[group] = list;
                }
                list.Add(value);
            }

            if (groups != null)
            {
                // 묶음마다 가치가 큰 유닛부터 1, 0.5, 0.25배로 더함
                foreach (List<float> list in groups.Values)
                {
                    float factor = 1f;
                    foreach (float value in list.OrderByDescending(v => v))
                    {
                        total += value * factor;
                        factor *= BalanceDecay;
                    }
                }
            }

            if (kinds != null)
            {
                foreach (float value in kinds.Values)
                {
                    total += value * (CollectorWeight - 1f);
                }
            }

            return total + RecipeBonus(slots, countReady);
        }

        // pending을 어디에 둘지 고름 (빈 칸·합치기·교체·버리기 중 보드 점수가 가장 높은 것)
        public PlacementKind ChoosePlacement(GridBoard board, UnitInstance pending, out int index)
        {
            UnitInstance[] slots = Snapshot(board);
            index = -1;
            PlacementKind kind = PlacementKind.Discard;
            float best = Score(slots);

            for (int i = 0; i < slots.Length; i++)
            {
                UnitInstance before = slots[i];
                bool place = board.CanPlaceAt(i, pending);

                // 합칠 수 있는 칸은 교체가 막히므로 놓기만 봄
                if (place == false && (before == null || before.CanMergeWith(pending)))
                {
                    continue;
                }

                slots[i] = place == false || before == null ? pending : before.Promoted();
                float score = Score(slots);
                slots[i] = before;

                if (score > best + Epsilon)
                {
                    best = score;
                    index = i;
                    kind = place ? PlacementKind.Place : PlacementKind.Replace;
                }
            }

            return kind;
        }

        // 조합할 두 칸을 고름 (결과는 to에 놓임, 보드 점수가 오르는 조합 중 가장 큰 것, 없으면 false)
        // combinationFor - 두 칸의 레시피 (조합할 수 없으면 null, PlacementController.CombinationFor)
        public bool ChooseCombination(UnitInstance[] slots, System.Func<int, int, HandUnitTable.Combination> combinationFor,
            out int from, out int to)
        {
            from = -1;
            to = -1;
            float best = Score(slots, false);

            for (int a = 0; a < slots.Length; a++)
            {
                for (int b = 0; b < slots.Length; b++)
                {
                    if (a == b || slots[a] == null || slots[b] == null)
                    {
                        continue;
                    }

                    HandUnitTable.Combination recipe = combinationFor(a, b);
                    if (recipe == null)
                    {
                        continue;
                    }

                    UnitInstance first = slots[a];
                    UnitInstance second = slots[b];
                    slots[a] = null;
                    slots[b] = new UnitInstance(recipe.result);
                    float score = Score(slots, false);
                    slots[a] = first;
                    slots[b] = second;

                    if (score > best + Epsilon)
                    {
                        best = score;
                        from = a;
                        to = b;
                    }
                }
            }

            return from >= 0;
        }

        // 두 칸을 맞바꾸거나 빈 칸으로 옮겨 보드 점수가 가장 많이 오르는 쌍을 고름 (없으면 false)
        public bool ChooseSwap(UnitInstance[] slots, out int from, out int to)
        {
            from = -1;
            to = -1;
            float best = Score(slots);

            for (int a = 0; a < slots.Length; a++)
            {
                if (slots[a] == null)
                {
                    continue;
                }

                for (int b = 0; b < slots.Length; b++)
                {
                    if (a == b || (slots[b] != null && b < a))
                    {
                        continue;
                    }

                    Swap(slots, a, b);
                    float score = Score(slots);
                    Swap(slots, a, b);

                    if (score > best + Epsilon)
                    {
                        best = score;
                        from = a;
                        to = b;
                    }
                }
            }

            return from >= 0;
        }

        // 바꿀 자리 묶음을 고름 (바꾸지 않는 편이 가장 좋으면 빈 목록)
        // unseen - 아직 보지 않은 카드 (뽑을 후보)
        // limit - 이번 손패에서 더 바꿀 수 있는 장수
        public List<int> ChooseExchange(IReadOnlyList<Card> hand, IReadOnlyList<int> open, List<Card> unseen, GridBoard board, int limit)
        {
            // 족보마다 그 유닛을 가장 좋은 자리에 놓았을 때 오르는 점수
            UnitInstance[] slots = Snapshot(board);
            float baseScore = Score(slots);
            Dictionary<HandCategory, float> gain = new Dictionary<HandCategory, float>();

            foreach (KeyValuePair<HandCategory, UnitDefinition> pair in unitByCategory)
            {
                gain[pair.Key] = Mathf.Max(0f, BestPlacementScore(board, new UnitInstance(pair.Value)) - baseScore)
                    + HandGain(slots, pair.Key) + BigHandGain(slots, pair.Key);
            }

            List<int> bestSet = new List<int>();
            // 스탠드 팻 조건을 지키는 동안만 받는 값
            int used = RoundContext.HandSize - open.Count;
            float standPat = StandPatGain(slots);
            float bestValue = GainOf(gain, HandEvaluator.CategoryOf(hand)) + (used <= HouseMoment.StandPatExchanges ? standPat : 0f);
            Card[] trial = hand.ToArray();
            Card[] pool = unseen.ToArray();

            for (int mask = 1; mask < 1 << open.Count; mask++)
            {
                List<int> picked = new List<int>();
                for (int k = 0; k < open.Count; k++)
                {
                    if ((mask & (1 << k)) != 0)
                    {
                        picked.Add(open[k]);
                    }
                }

                if (picked.Count > pool.Length || picked.Count > limit)
                {
                    continue;
                }

                float sum = 0f;
                for (int s = 0; s < Samples; s++)
                {
                    // 남은 카드 앞쪽 몇 장만 섞어 겹치지 않게 뽑음
                    for (int k = 0; k < picked.Count; k++)
                    {
                        int j = random.Next(k, pool.Length);
                        Card swap = pool[k];
                        pool[k] = pool[j];
                        pool[j] = swap;
                        trial[picked[k]] = pool[k];
                    }

                    sum += GainOf(gain, HandEvaluator.CategoryOf(trial));
                }

                for (int k = 0; k < picked.Count; k++)
                {
                    trial[picked[k]] = hand[picked[k]];
                }

                float value = sum / Samples + (used + picked.Count <= HouseMoment.StandPatExchanges ? standPat : 0f);
                if (value > bestValue + Epsilon)
                {
                    bestValue = value;
                    bestSet = picked;
                }
            }

            return bestSet;
        }

        // 스탠드 팻으로 이번 웨이브에 더 받는 공격력을 보드 점수로 친 값
        float StandPatGain(UnitInstance[] slots)
        {
            float bonus = Rule == null ? 0f : Rule.Sum(HouseStat.StandPatPower);
            return bonus == 0f ? 0f : WaveGain(slots, _ => bonus);
        }

        // hand로 확정하면 핫 핸드와 블러프로 이번 웨이브에 더 받는 공격력을 보드 점수로 친 값
        float HandGain(UnitInstance[] slots, HandCategory hand)
        {
            if (Rule == null || (Rule.Sum(HouseStat.HotHandPower) == 0f && Rule.Sum(HouseStat.BluffPower) == 0f))
            {
                return 0f;
            }

            // 스탠드 팻과 콜드 콜에 들지 않는 교체 장수와 많은 라이프로 두어 손패에 따른 효과만 남김
            var moment = new HouseMoment(hand, RoundContext.HandSize - 1, int.MaxValue);
            return WaveGain(slots, unit => Rule.MomentBonusOf(unit, moment));
        }

        // hand로 확정하면 빅 핸드로 이번 웨이브에 더 받는 공격 속도를 보드 점수로 친 값
        float BigHandGain(UnitInstance[] slots, HandCategory hand)
        {
            float bonus = Rule == null ? 0f : Rule.Sum(HouseStat.BigHandRate);
            if (bonus == 0f || new HouseMoment(hand, RoundContext.HandSize, int.MaxValue).IsBigHand == false)
            {
                return 0f;
            }

            return bonus * WaveBonusWeight * Enumerable.Range(0, slots.Length)
                .Sum(i => slots[i] == null ? 0f : EffectiveDps(slots[i]) * Coverage(i, HouseRule.RangeOf(slots[i], Rule)));
        }

        float WaveGain(UnitInstance[] slots, System.Func<UnitDefinition, float> bonusOf)
        {
            float gain = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    gain += (EffectiveDps(slots[i], bonusOf(slots[i].Definition)) - EffectiveDps(slots[i]))
                        * Coverage(i, HouseRule.RangeOf(slots[i], Rule));
                }
            }

            return gain * WaveBonusWeight;
        }

        float BestPlacementScore(GridBoard board, UnitInstance pending)
        {
            PlacementKind kind = ChoosePlacement(board, pending, out int index);
            UnitInstance[] slots = Snapshot(board);

            if (kind == PlacementKind.Place)
            {
                slots[index] = slots[index] == null ? pending : slots[index].Promoted();
            }
            else if (kind == PlacementKind.Replace)
            {
                slots[index] = pending;
            }

            return Score(slots);
        }

        static float GainOf(Dictionary<HandCategory, float> gain, HandCategory category)
        {
            return gain.TryGetValue(category, out float value) ? value : 0f;
        }

        // 두 재료가 모두 보드에 있을 때만, 재료 진행도에 비례해 조합 결과 가치의 일부를 더함
        float RecipeBonus(UnitInstance[] slots, bool countReady)
        {
            bool rush = strategy == "combo_rush";
            float bonus = 0f;

            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                if (recipe == null || recipe.result == null)
                {
                    continue;
                }

                float progress = recipe.first == recipe.second ? PairProgress(slots, recipe.first)
                    : Progress(slots, recipe.first) * Progress(slots, recipe.second);
                if (progress <= 0f || (countReady == false && progress >= 1f))
                {
                    continue;
                }

                var made = new UnitInstance(recipe.result);
                float result = EffectiveDps(made) * BestCoverage(HouseRule.RangeOf(made, Rule)) * Weight(recipe.result);

                // collector는 보드에 없는 결과 유닛으로 가는 재료 진행도 2배로 봄
                if (strategy == "collector" && slots.Any(unit => unit != null && unit.Definition == recipe.result) == false)
                {
                    result *= CollectorWeight;
                }
                bonus += result * (rush ? ComboRushWeight * Mathf.Sqrt(progress) : ComboWeight * progress);
            }

            return bonus;
        }

        // 재료로 쓸 준비가 된 정도 (★3·랭크 없음 1, ★2 0.5, ★1 0.25, 없음 0)
        static float Progress(UnitInstance[] slots, UnitDefinition material)
        {
            float best = 0f;

            foreach (UnitInstance unit in slots)
            {
                if (unit == null || unit.Definition != material)
                {
                    continue;
                }

                float value = HandUnitTable.Combination.IsReady(unit) ? 1f : unit.Star * 0.25f;
                best = Mathf.Max(best, value);
            }

            return best;
        }

        // 같은 유닛 두 기를 쓰는 레시피의 진행도 (가장 준비된 두 기의 곱)
        static float PairProgress(UnitInstance[] slots, UnitDefinition material)
        {
            float best = 0f;
            float second = 0f;

            foreach (UnitInstance unit in slots)
            {
                if (unit == null || unit.Definition != material)
                {
                    continue;
                }

                float value = HandUnitTable.Combination.IsReady(unit) ? 1f : unit.Star * 0.25f;
                if (value > best)
                {
                    second = best;
                    best = value;
                }
                else if (value > second)
                {
                    second = value;
                }
            }

            return best * second;
        }

        // boardBonus, rateBonus - 보드 배치로 더 받는 공격력과 공격 속도 배율
        float EffectiveDps(UnitInstance unit, float boardBonus = 0f, float rateBonus = 0f)
        {
            // 맞는 적과 공격 순서, 웨이브마다 달라지는 조건에 따른 효과는 평균으로 침
            float average = Rule == null ? 0f : Rule.Sum(HouseStat.BossPower) * BossShare
                + Rule.Sum(HouseStat.OpeningPower) * OpeningShare + Rule.Sum(HouseStat.RiverPower) / HouseRule.RiverShots
                + Rule.Sum(HouseStat.ValuePower) * ValueShare + Rule.Sum(HouseStat.LastCallPower) * LastCallShare
                + Rule.Sum(HouseStat.EarlyPower) * StealShare
                + Rule.Sum(HouseStat.StandPatPower) * StandPatShare + Rule.Sum(HouseStat.BluffPower) * BluffShare
                + (Now.IsDeepStack ? Rule.Sum(HouseStat.DeepStackPower) * DeepStackShare : 0f)
                + Now.ClearStreak * Rule.Sum(HouseStat.RushPower)
                + Rule.Sum(HouseStat.SwarmPower) * SwarmShare + Rule.Sum(HouseStat.RunnerPower) * RunnerShare + Rule.Sum(HouseStat.TankPower) * TankShare
                + Rule.Sum(HouseStat.OverbetPower) * OverbetShare + Rule.Sum(HouseStat.DeadMoneyPower) * DeadMoneyShare
                + Rule.Sum(HouseStat.TiltPower) * TiltShare + Rule.Sum(HouseStat.ColdCallPower) * ColdCallShare
                + Rule.Sum(HouseStat.WildDrawPower) * WildDrawShare + Rule.Sum(HouseStat.MuckPower) * MuckShare
                + Rule.Sum(HouseStat.HandStreakPower) * HandStreakAverage + Now.PotPower
                + (unit.Definition.Rarity == UnitRarity.Common ? Now.AntePower : 0f)
                + Rule.Sum(HouseStat.ShortStackPower) * (IsShortStack ? 1f : ShortStackShare)
                + (Rule.HasFamily(unit.Definition) ? Rule.Sum(HouseStat.HotHandPower) * HotHandShare : 0f);
            float bigHand = Rule == null ? 1f : 1f + Rule.Sum(HouseStat.BigHandRate) * BigHandShare;
            float momentScale = Rule == null ? 1f : Rule.MomentScaleOf(Now);
            float doubleTap = Rule == null ? 1f : 1f + Rule.Sum(HouseStat.DoubleTap) / HouseRule.DoubleTapShots;
            float rate = Rule == null ? 0f : rateBonus + Rule.Sum(HouseStat.StealRate) * StealShare + Rule.Sum(HouseStat.FinalTableRate) * BossShare;
            return HouseRule.PowerOf(unit, Rule, average + boardBonus) * HouseRule.RateOf(unit, Rule, default, rate) * bigHand * doubleTap * momentScale * Targets(unit.Definition);
        }

        // 하우스 룰 후보 중 지금 보드에 가장 이로운 카드를 고름
        // 고른 뒤 보드 점수 × 제한 시간을 적 체력 총량으로 나눈 값에 조커·라이프·페널티의 대략값을 더해 비교함
        // missingLife - 최대 라이프에서 모자란 만큼
        public int ChooseHouseCard(HouseRun house, HouseCard[] offer, UnitInstance[] slots, int wavesLeft, int missingLife)
        {
            HouseRule before = Rule;
            float baseScore = Mathf.Max(1f, Score(slots));
            float commonShare = Score(slots.Select(unit => unit != null && unit.Definition.Rarity == UnitRarity.Common ? unit : null).ToArray(), false) / baseScore;
            int best = 0;
            float bestValue = float.MinValue;

            for (int i = 0; i < offer.Length; i++)
            {
                var after = new HouseRule(house.Picks.Append(offer[i]).ToList(), table);
                Rule = after;
                float value = Score(slots) / baseScore * EnemyLoad(before) / EnemyLoad(after) * TimeOf(after) / TimeOf(before);
                HouseCard card = offer[i];
                float amount = HouseRule.ValueOf(before, card);

                if (card.Stat == HouseStat.InstantJokers)
                {
                    value += amount * JokerValue;
                }

                if (card.Stat == HouseStat.InstantLife)
                {
                    value += Mathf.Min(missingLife, amount) * LifeValue;
                }

                if (card.PenaltyStat == HouseStat.MaxLife)
                {
                    value += HouseRule.PenaltyOf(before, card) * MaxLifeValue;
                }

                value += Change(before, after, HouseStat.BossRetire) * (wavesLeft / 10) * RetirePointValue;
                value += card.Stat == HouseStat.InstantPromote ? PromoteValue : 0f;
                // 웨이브마다 쌓이는 공격력은 남은 웨이브의 평균값으로 침
                value += Change(before, after, HouseStat.PotPower) * wavesLeft * 0.5f / (baseScore / Mathf.Max(1f, BareScore(slots)));
                value += Change(before, after, HouseStat.AntePower) * wavesLeft * 0.5f * CommonHandShare * commonShare;
                value += Change(before, after, HouseStat.HeroPower) * HeroValue;
                value += Change(before, after, HouseStat.SummonTwice) * SummonTwiceValue * wavesLeft / 100f;
                value += Change(before, after, HouseStat.DoubleStack) * DoubleStackValue * wavesLeft / 100f;
                value -= Change(before, after, HouseStat.RetireGoal) * RetireGoalValue * 0.5f;
                value += Change(before, after, HouseStat.RetireRate) * RetireGoalValue * 2f;
                value -= Change(before, after, HouseStat.ExchangeTurns) * ExchangeTurnsValue;
                value += Change(before, after, HouseStat.Overkill) * OverkillValue;
                value += Change(before, after, HouseStat.DoubleUp) * DoubleUpValue * wavesLeft / 100f;
                value += Change(before, after, HouseStat.NoCommon) * NoCommonValue * wavesLeft / 100f;
                value += Change(before, after, HouseStat.HighOdds) * HighOddsValue * wavesLeft / 100f;
                value += card.Stat == HouseStat.ReEntry ? ReEntryValue : 0f;
                value += card.Stat == HouseStat.PenaltyCut ? PenaltyCutValue * house.Picks.Count(pick => pick.PenaltyStat.HasValue) : 0f;
                value += Change(before, after, HouseStat.LossJokers) * LossJokerValue;
                value += Change(before, after, HouseStat.BossJokers) * (wavesLeft / 10) * JokerValue;
                value += Change(before, after, HouseStat.WaveJokers) * (wavesLeft / HouseRule.JokerWaves) * JokerValue;
                value += Change(before, after, HouseStat.Exchange) * ExchangeValue;
                value -= Change(before, after, HouseStat.LifeDamage) * LifeDamageValue;

                if (value > bestValue)
                {
                    bestValue = value;
                    best = i;
                }
            }

            Rule = before;
            return best;
        }

        // 하우스 룰이 없을 때의 보드 점수
        float BareScore(UnitInstance[] slots)
        {
            HouseRule current = Rule;
            Rule = null;
            float score = Score(slots);
            Rule = current;
            return score;
        }

        // 보스가 아닌 적의 체력 총량 배율 (폴드로 깎지 않아도 되는 체력은 뺌)
        static float EnemyLoad(HouseRule rule)
        {
            return rule == null ? 1f : (1f + rule.Sum(HouseStat.EnemyHp)) * rule.EnemyCount * (1f - rule.Sum(HouseStat.FoldHp));
        }

        static float TimeOf(HouseRule rule)
        {
            return TypicalTimeLimit + (rule == null ? 0f : rule.Sum(HouseStat.TimeLimit));
        }

        static float Change(HouseRule before, HouseRule after, HouseStat stat)
        {
            return after.Sum(stat) - (before == null ? 0f : before.Sum(stat));
        }

        // 한 번 공격에 맞는 적 수 추정치
        float Targets(UnitDefinition definition)
        {
            int spread = Rule == null ? 0 : Rule.SpreadBonus;
            float area = Rule == null ? 1f : Rule.AreaScale;

            switch (definition.Pattern)
            {
                case AttackPattern.RoyalSalvo: return CombatContext.SalvoSize;
                case AttackPattern.Multi: return Mathf.Max(1f, (definition.MultiTargets + spread) * 0.7f);
                case AttackPattern.Splash: return 2f * area;
                case AttackPattern.Pierce: return 2f * area;
                case AttackPattern.Shotgun: return Mathf.Max(1f, (definition.PelletCount + spread) * 0.5f);
                default: return 1f;
            }
        }

        float Weight(UnitDefinition definition)
        {
            return strategy == "rapid" && definition.AttacksPerSecond >= RapidAps ? RapidWeight : 1f;
        }

        // 공격 방식 묶음 (Rapid / Multi / Splash / Pierce / Heavy·Shotgun)
        static int Group(AttackPattern pattern)
        {
            return pattern == AttackPattern.Shotgun ? (int)AttackPattern.Heavy : (int)pattern;
        }

        // slot에서 range 안에 드는 트랙 비율
        float Coverage(int slot, float range)
        {
            long key = slot * 100000L + Mathf.RoundToInt(range * 1000f);
            if (coverageCache.TryGetValue(key, out float cached))
            {
                return cached;
            }

            Vector2 center = GridBoard.SlotToLocalPosition(slot);
            int inside = 0;

            for (int k = 0; k < TrackSamples; k++)
            {
                if (Vector2.Distance(GridBoard.TrackPosition((k + 0.5f) / TrackSamples), center) <= range)
                {
                    inside++;
                }
            }

            float coverage = Mathf.Max(MinCoverage, inside / (float)TrackSamples);
            coverageCache[key] = coverage;
            return coverage;
        }

        float BestCoverage(float range)
        {
            float best = 0f;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                best = Mathf.Max(best, Coverage(i, range));
            }
            return best;
        }

        static void Swap(UnitInstance[] slots, int a, int b)
        {
            UnitInstance temp = slots[a];
            slots[a] = slots[b];
            slots[b] = temp;
        }
    }
}
#endif
