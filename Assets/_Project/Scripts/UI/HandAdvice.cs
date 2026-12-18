using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;

namespace PokerDefense.UI
{
    /**
     * HandAdvice
     *
     * 교체 안내 문구와 보드 꼬리표를 만드는 함수 모음 (RoundScreen·HandOddsScreen이 함께 씀)
     * 어느 카드를 바꿀지 골라 주지 않고, 고른 교체와 족보가 어떤 결과로 이어지는지만 알려 줌
     *
     * Exchange - 고른 카드를 바꿀 때 지금 족보를 깨는지(깨도 더 높은 족보가 나올 수 있으면 도전으로 알림), 플러시·스트레이트를 노리는지, 족보를 지키는지
     * BoardTag - 그 족보 유닛이 지금 보드에서 합쳐지는지, ★3이 되는지, 조합으로 이어지는지
     * NextGoal - 보드에서 가장 가까운 조합 유닛과 재료마다 남은 횟수
     */
    public static class HandAdvice
    {
        const string Green = "#6FD08C";
        const string Red = "#FF6B6E";

        static readonly HandCategory[] FlushFamily =
        {
            HandCategory.Flush, HandCategory.StraightFlush, HandCategory.BackStraightFlush, HandCategory.RoyalStraightFlush,
        };

        static readonly HandCategory[] StraightFamily =
        {
            HandCategory.Straight, HandCategory.BackStraight, HandCategory.Mountain,
            HandCategory.StraightFlush, HandCategory.BackStraightFlush, HandCategory.RoyalStraightFlush,
        };

        // 고른 카드를 바꿀 때의 안내 한 줄 (해당 없으면 null)
        // odds가 null이면 확률 없이 문구만 만듦 (계산 중·실패)
        public static string Exchange(IReadOnlyList<Card> hand, IReadOnlyList<int> picked, IReadOnlyList<HandOddsEntry> odds)
        {
            HandResult current = HandEvaluator.Evaluate(hand);
            string name = HandCategoryNames.Of(current.Category);
            bool breaks = Breaks(current, hand, picked);
            HandCategory[] draw = DrawFamily(hand, picked, current.Category, out HandCategory target);

            if (breaks && draw != null)
            {
                return Loc.F("advice.discard_try", Red, WithObject(name), Green, HandCategoryNames.Of(target))
                    + Chance(Loc.T("advice.success"), odds, draw);
            }
            HandCategory? higher = breaks && odds != null ? LikeliestHigher(odds, current.Category) : null;
            if (higher.HasValue)
            {
                string goal = HandCategoryNames.Of(higher.Value);
                return Loc.F("advice.discard_try", Red, WithObject(name), Green, goal)
                    + Loc.F("advice.at_least", goal, AtLeast(odds, higher.Value));
            }
            if (breaks)
            {
                return Loc.F("advice.breaks", Red, WithSubject(name))
                    + (odds == null ? "" : Loc.F("advice.again_at_least", name, AtLeast(odds, current.Category)));
            }
            if (draw != null)
            {
                return Loc.F("advice.draw", Green, picked.Count, HandCategoryNames.Of(target)) + Chance(Loc.T("advice.success"), odds, draw);
            }
            if (current.Category != HandCategory.HighCard)
            {
                return Loc.F("advice.keeps", WithTopic(name));
            }
            return null;
        }

        // 고른 자리에 지금 족보를 이루는 카드가 있는지 (하이카드는 깰 족보가 없음)
        public static bool Breaks(HandResult current, IReadOnlyList<Card> hand, IReadOnlyList<int> picked)
        {
            if (current.Category == HandCategory.HighCard)
            {
                return false;
            }
            foreach (int index in picked)
            {
                foreach (Card key in current.KeyCards)
                {
                    if (key == hand[index])
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // 남길 카드 3장 이상이 모두 같은 무늬면 플러시, 서로 다른 숫자가 5칸 안에 모이면 스트레이트를 노리는 교체로 봄
        // 둘 다면 플러시, 지금 족보보다 희귀하지 않으면 노리는 것으로 보지 않음 (조커가 남으면 판정하지 않음)
        public static HandCategory[] DrawFamily(IReadOnlyList<Card> hand, IReadOnlyList<int> picked,
            HandCategory current, out HandCategory target)
        {
            target = default;
            List<Card> kept = new List<Card>();
            for (int i = 0; i < hand.Count; i++)
            {
                if (Contains(picked, i) == false)
                {
                    if (hand[i].IsJoker)
                    {
                        return null;
                    }
                    kept.Add(hand[i]);
                }
            }
            if (kept.Count < 3 || kept.Count >= hand.Count)
            {
                return null;
            }

            int rank = HandRarity.RankOf(current);
            if (SameSuit(kept) && HandRarity.RankOf(HandCategory.Flush) > rank)
            {
                target = HandCategory.Flush;
                return FlushFamily;
            }
            if (StraightReady(kept) && HandRarity.RankOf(HandCategory.Straight) > rank)
            {
                target = HandCategory.Straight;
                return StraightFamily;
            }
            return null;
        }

        // 그 족보 유닛(★1로 소환)이 지금 보드와 어떻게 이어지는지 (해당 없으면 null)
        // 같은 유닛·같은 성급을 차례로 합쳐 오를 수 있는 성급까지 본 뒤
        // 조합 재료가 되면 짝이 보드에 준비됐는지 확인함
        public static string BoardTag(UnitDefinition unit, GridBoard board, HandUnitTable table)
        {
            if (unit == null || board == null || table == null)
            {
                return null;
            }

            int star = unit.HasStars ? 1 : UnitInstance.NoStar;
            bool merged = false;
            while (unit.HasStars && star < UnitDefinition.MaxStar && Has(board, unit, star))
            {
                star++;
                merged = true;
            }
            bool ready = unit.HasStars == false || star == UnitDefinition.MaxStar;

            HandUnitTable.Combination material = null;
            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                UnitDefinition partner = recipe.first == unit ? recipe.second : recipe.second == unit ? recipe.first : null;
                if (partner == null || recipe.result == null || HasReady(board, partner) == false)
                {
                    continue;
                }
                if (ready)
                {
                    return Loc.F("advice.can_combine", recipe.result.DisplayName);
                }
                material ??= recipe;
            }

            string grade = merged && ready ? Loc.T("advice.star3_done") : merged ? Loc.F("advice.merge_to", star) : null;
            string use = material == null ? null : Loc.F("advice.material_of", material.result.DisplayName);
            return grade != null && use != null ? grade + " · " + use : grade ?? use;
        }

        // 보드에서 가장 가까운 조합 목표 한 줄 (노릴 수 있는 레시피가 없으면 null)
        // 남은 횟수가 가장 적은 레시피를 고르고, 같으면 조합표에 등록된 순서를 따름
        // 성급 없는 재료(특수·조합 유닛)가 보드에 없는 레시피는 노리지 않음
        public static string NextGoal(GridBoard board, HandUnitTable table, HandUnitTable.Combination pinned = null)
        {
            if (board == null || table == null)
            {
                return null;
            }

            if (pinned != null && Ready(board, pinned))
                return Loc.F("advice.can_make", Green, WithObject(pinned.result.DisplayName));
            if (pinned != null)
                return Loc.F("advice.goal", pinned.result.DisplayName, RecipeProgress(board, table, pinned));

            HandUnitTable.Combination best = null;
            int bestNeed = int.MaxValue;
            foreach (HandUnitTable.Combination recipe in table.Combinations)
            {
                if (recipe == null || recipe.result == null)
                {
                    continue;
                }
                int need = RecipeNeed(board, recipe);
                if (need >= 0 && need < bestNeed)
                {
                    best = recipe;
                    bestNeed = need;
                }
            }

            if (best == null)
            {
                return null;
            }
            if (Ready(board, best))
            {
                return Loc.F("advice.can_make", Green, WithObject(best.result.DisplayName));
            }
            return Loc.F("advice.next_goal", best.result.DisplayName, RecipeProgress(board, table, best));
        }

        // 같은 유닛 두 기를 쓰는 레시피면 그 재료가 두 기 필요함
        static int Copies(HandUnitTable.Combination recipe) => recipe.first == recipe.second ? 2 : 1;

        // 레시피의 재료가 보드에 모두 준비됐는지
        static bool Ready(GridBoard board, HandUnitTable.Combination recipe)
        {
            return Copies(recipe) == 2 ? ReadyCount(board, recipe.first) >= 2
                : HasReady(board, recipe.first) && HasReady(board, recipe.second);
        }

        // 레시피를 갖추려면 몇 번 더 소환해야 하는지 (성급 없는 재료가 보드에 없으면 -1)
        static int RecipeNeed(GridBoard board, HandUnitTable.Combination recipe)
        {
            if (Copies(recipe) == 2)
            {
                return Need(board, recipe.first, 2);
            }
            int first = Need(board, recipe.first);
            int second = Need(board, recipe.second);
            return first < 0 || second < 0 ? -1 : first + second;
        }

        // 목표 줄에 쓰는 레시피 재료 진행 상황 (같은 재료 두 기면 한 번만 적음)
        static string RecipeProgress(GridBoard board, HandUnitTable table, HandUnitTable.Combination recipe)
        {
            return Copies(recipe) == 2 ? Progress(board, table, recipe.first, 2)
                : $"{Progress(board, table, recipe.first)} · {Progress(board, table, recipe.second)}";
        }

        // 재료 copies기를 갖추려면 같은 유닛을 몇 번 더 소환해야 하는지 (★3 = ★1 네 기)
        // 이미 갖췄거나 합치기만 남았으면 0, 성급 없는 재료가 보드에 없으면 -1
        static int Need(GridBoard board, UnitDefinition material, int copies = 1)
        {
            if (ReadyCount(board, material) >= copies)
            {
                return 0;
            }
            if (material.HasStars == false)
            {
                return -1;
            }

            int have = 0;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null && board[i].Definition == material)
                {
                    have += 1 << (board[i].Star - 1);
                }
            }
            return System.Math.Max(0, 4 * copies - have);
        }

        // 목표 줄에 쓰는 재료 하나의 진행 상황 (예: 하이카드 ★3 준비됨, 원페어 3번 더 필요, 원페어 ★3 두 기 준비됨)
        static string Progress(GridBoard board, HandUnitTable table, UnitDefinition material, int copies = 1)
        {
            string name = HandCategoryNames.BriefOf(table, material);
            string count = copies > 1 ? Loc.T("advice.two_units") : "";
            if (ReadyCount(board, material) >= copies)
            {
                return Loc.F("advice.ready", Green, name, material.HasStars ? " ★3" : "", count);
            }
            int need = Need(board, material, copies);
            if (need < 0)
                return Loc.F("advice.needed", name);
            return need == 0 ? Loc.F("advice.merge_done", name) : Loc.F("advice.need_more", name, need);
        }

        // 꼬리표의 우선순위 (조합 가능 > ★3 완성 > 그 밖, 비교용)
        public static int TagWeight(string tag)
        {
            return tag == null ? 0 : IsCombinable(tag) ? 3 : tag.StartsWith("★3") ? 2 : 1;
        }

        // "{0} 조합 가능" 꼴의 꼬리표인지 (이름 앞뒤 문구가 언어마다 달라 서식의 앞뒤로 비교함)
        static bool IsCombinable(string tag)
        {
            string format = Loc.T("advice.can_combine");
            int slot = format.IndexOf("{0}");
            return tag.StartsWith(format.Substring(0, slot)) && tag.EndsWith(format.Substring(slot + 3));
        }

        static bool Has(GridBoard board, UnitDefinition unit, int star)
        {
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null && board[i].Definition == unit && board[i].Star == star)
                {
                    return true;
                }
            }
            return false;
        }

        // 보드에서 재료로 바로 쓸 수 있는 unit 수
        static int ReadyCount(GridBoard board, UnitDefinition unit)
        {
            int count = 0;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null && board[i].Definition == unit && HandUnitTable.Combination.IsReady(board[i]))
                {
                    count++;
                }
            }
            return count;
        }

        static bool HasReady(GridBoard board, UnitDefinition unit)
        {
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null && board[i].Definition == unit && HandUnitTable.Combination.IsReady(board[i]))
                {
                    return true;
                }
            }
            return false;
        }

        // family에 드는 족보가 나올 확률 문구 (odds가 없으면 빈 문자열)
        static string Chance(string prefix, IReadOnlyList<HandOddsEntry> odds, HandCategory[] family)
        {
            if (odds == null || odds.Count == 0)
            {
                return "";
            }
            int count = 0;
            foreach (HandOddsEntry entry in odds)
            {
                if (System.Array.IndexOf(family, entry.Category) >= 0)
                {
                    count += entry.Count;
                }
            }
            return prefix + HandOddsText.Percent(count, odds[0].Total);
        }

        // current보다 희귀한 족보 중 나올 확률이 가장 높은 족보 (나올 수 없으면 null)
        // 같은 확률이면 덜 희귀한 쪽
        static HandCategory? LikeliestHigher(IReadOnlyList<HandOddsEntry> odds, HandCategory current)
        {
            int rank = HandRarity.RankOf(current);
            HandCategory? best = null;
            int bestCount = 0;
            foreach (HandOddsEntry entry in odds)
            {
                int entryRank = HandRarity.RankOf(entry.Category);
                if (entryRank <= rank || entry.Count <= 0)
                {
                    continue;
                }
                if (entry.Count > bestCount
                    || (entry.Count == bestCount && entryRank < HandRarity.RankOf(best.Value)))
                {
                    best = entry.Category;
                    bestCount = entry.Count;
                }
            }
            return best;
        }

        // current 이상(희귀도 기준) 족보가 나올 확률 문구
        static string AtLeast(IReadOnlyList<HandOddsEntry> odds, HandCategory current)
        {
            if (odds.Count == 0)
            {
                return "0%";
            }
            int rank = HandRarity.RankOf(current);
            int count = 0;
            foreach (HandOddsEntry entry in odds)
            {
                if (HandRarity.RankOf(entry.Category) >= rank)
                {
                    count += entry.Count;
                }
            }
            return HandOddsText.Percent(count, odds[0].Total);
        }

        static bool SameSuit(List<Card> cards)
        {
            foreach (Card card in cards)
            {
                if (card.Suit != cards[0].Suit)
                {
                    return false;
                }
            }
            return true;
        }

        // 서로 다른 숫자이고 가장 큰 수와 작은 수의 차가 4 이하인지 (A는 14와 1로 모두 봄)
        static bool StraightReady(List<Card> cards)
        {
            return Within(cards, false) || Within(cards, true);
        }

        static bool Within(List<Card> cards, bool aceLow)
        {
            int mask = 0;
            int low = int.MaxValue;
            int high = int.MinValue;
            foreach (Card card in cards)
            {
                int value = aceLow && card.Rank == Rank.Ace ? 1 : (int)card.Rank;
                if ((mask & (1 << value)) != 0)
                {
                    return false;
                }
                mask |= 1 << value;
                low = System.Math.Min(low, value);
                high = System.Math.Max(high, value);
            }
            return high - low <= 4;
        }

        static bool Contains(IReadOnlyList<int> values, int value)
        {
            foreach (int item in values)
            {
                if (item == value)
                {
                    return true;
                }
            }
            return false;
        }

        // 받침 유무로 목적격 조사를 붙임 (원페어를, 트리플을)
        static string WithObject(string word) => Particle(word, "을", "를");

        // 받침 유무로 주격 조사를 붙임 (원페어가, 트리플이)
        public static string WithSubject(string word) => Particle(word, "이", "가");

        // 받침 유무로 보조사를 붙임 (원페어는, 트리플은)
        static string WithTopic(string word) => Particle(word, "은", "는");

        // 한국어가 아니면 조사 없이 단어만 돌려줌
        static string Particle(string word, string withBatchim, string withoutBatchim)
        {
            if (Loc.Current != Loc.Language.Ko)
            {
                return word;
            }
            return word + (HasBatchim(word) ? withBatchim : withoutBatchim);
        }

        static bool HasBatchim(string word)
        {
            char last = word[word.Length - 1];
            return last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
        }
    }
}
