#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.EditorTools
{
    /**
     * MatchBalanceSim
     *
     * 1:1 대전의 웨이브별 적 체력 배율을 정하려고, 같은 보드로 배율만 바꿔 가며 전투를 계산해 CSV로 남기는 클래스
     * 예 - MatchBalanceSim.Run(100, "Artifacts/Balance/match.csv") (Play를 켜지 않고 여러 스레드에서 계산함)
     *
     * 봇은 라이프와 적 체력을 보지 않고 손패와 배치를 고르므로, 배율이 달라도 보드는 같음
     * 그래서 보드를 한 번만 만들고 배율마다 전투만 다시 계산함 (승패는 이 CSV를 읽는 쪽에서 셈)
     * 같은 deal의 봇들은 웨이브마다 같은 순서의 덱을 받으므로, 둘씩 짝지으면 한 대전이 됨
     *
     * 하우스 룰 대전은 카드, 라이프, 조커가 다음 웨이브로 이어지므로 RunMatches가 정한 배율로 판을 끝까지 치름
     * 예 - MatchBalanceSim.RunMatches(100, "Artifacts/Balance/house.csv", StageController.HouseMatchHpScales, CardPick.Best)
     *
     * 사람 기록(RunJournals)에 남은 웨이브별 보드도 함께 계산함 (전투 중에 유닛을 옮긴 것은 반영하지 못함)
     */
    public static class MatchBalanceSim
    {
        const string UnitTablePath = "Assets/_Project/Data/HandUnitTable.asset";
        const string StagePath = "Assets/_Project/Data/Stage_1.asset";
        const int MaxSwaps = 15;

        static readonly string[] Strategies = { "greedy", "expected", "rapid", "balanced", "combo_rush", "collector" };

        static readonly float[] Scales = { 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f, 1.6f, 1.8f, 2f, 2.2f, 2.5f, 2.8f, 3f, 3.5f, 4f, 5f };

        // 보드 하나 (slots는 웨이브 전투를 시작할 때의 모습)
        struct Sample
        {
            public string Player;
            public string Deal;
            public int Wave;
            public UnitInstance[] Slots;
            public float RecordedSeconds;  // 사람이 실제로 걸린 시간 (봇은 0)
        }

        // 사람 기록에서 읽는 부분
        [Serializable] sealed class Journal { public string ruleset; public string mode; public bool usedDevSkip; public List<JournalWave> waves; }
        [Serializable] sealed class JournalWave { public int wave; public float elapsedSeconds; public List<JournalUnit> board; }
        [Serializable] sealed class JournalUnit { public int slot; public string id; public int star; }

        // deals - 봇에게 줄 덱 묶음의 수, firstDeal - 첫 묶음의 번호 (배율을 정할 때 쓰지 않은 덱으로 검사할 때 바꿈)
        public static void Run(int deals, string outputCsvPath, int firstDeal = 0)
        {
            HandUnitTable table = AssetDatabase.LoadAssetAtPath<HandUnitTable>(UnitTablePath);
            StageDefinition stage = AssetDatabase.LoadAssetAtPath<StageDefinition>(StagePath);

            // 에셋은 메인 스레드에서만 만들 수 있으므로 배율별 웨이브를 미리 만들어 둠
            WaveDefinition[][] waves = stage.Waves.Take(StageController.MatchWaves)
                .Select(wave => Scales.Select(scale => WaveDefinition.CreateScaled(wave, scale)).ToArray()).ToArray();

            var samples = new List<Sample>(ReadHumanBoards());
            Parallel.For(0, deals * Strategies.Length, i =>
            {
                List<Sample> played = PlayBot(Strategies[i % Strategies.Length], firstDeal + i / Strategies.Length, stage, table);
                lock (samples)
                {
                    samples.AddRange(played);
                }
            });

            string[] rows = new string[samples.Count];
            Parallel.For(0, samples.Count, i => rows[i] = Fight(samples[i], waves[samples[i].Wave - 1]));

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputCsvPath)));
            File.WriteAllText(outputCsvPath, "player,deal,wave,recorded_sec,scale,damage,bosses,ticks\n" + string.Concat(rows));
            foreach (WaveDefinition wave in waves.SelectMany(scaled => scaled))
            {
                UnityEngine.Object.DestroyImmediate(wave);
            }
        }

        // RunMatches에서 봇이 카드를 고르는 방법
        public enum CardPick
        {
            // 클래식 대전
            None,
            // 보드에 가장 이로운 카드
            Best,
            // 아무 카드나 (후보도 등급 확률 없이 고르게 뽑음, 카드마다 승률을 견줄 때 씀)
            Random,
        }

        // 대전에 나오지 않는 카드와 등급 확률 (서버의 HouseCards.cpp와 같은 값이어야 함)
        // 뒤의 열 장은 대전이 짧은 동안만 빼 둔 카드
        static readonly string[] ExcludedCards = { "re_entry", "vip_table", "card_counter", "insurance", "double_stack",
            "comp", "ante", "upset", "pocket_pair", "trips", "connector", "heads_up",
            "monotone", "chip_and_a_chair", "joker_bank" };
        static readonly float[] GradeOdds = { 0.48f, 0.33f, 0.143f, 0.04f, 0.007f };

        // 봇마다 대전 규칙으로 라이프가 0이 되거나 15웨이브를 마칠 때까지 치름
        // 같은 deal의 봇들은 같은 후보에서 카드를 고르고 손패는 저마다 다르므로, 둘씩 짝지으면 한 대전이 됨
        // hpScales - 적 체력 배율, probe - true면 웨이브마다 다른 배율로도 전투를 계산해 함께 남김
        public static void RunMatches(int deals, string outputCsvPath, float[] hpScales, CardPick pick, int firstDeal = 0, bool probe = false)
        {
            HandUnitTable table = AssetDatabase.LoadAssetAtPath<HandUnitTable>(UnitTablePath);
            StageDefinition source = AssetDatabase.LoadAssetAtPath<StageDefinition>(StagePath);
            StageDefinition match = StageDefinition.CreateShort(source, StageController.MatchWaves, StageController.MatchLife, hpScales);
            WaveDefinition[][] waves = match.Waves.Select((wave, i) => probe == false ? new WaveDefinition[0]
                : Scales.Select(scale => WaveDefinition.CreateScaled(source.Waves[i], scale)).ToArray()).ToArray();

            var rows = new string[deals * Strategies.Length];
            Parallel.For(0, rows.Length, i =>
            {
                rows[i] = PlayMatch(i % Strategies.Length, firstDeal + i / Strategies.Length, new StageContext(match), table, waves, pick);
            });

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputCsvPath)));
            File.WriteAllText(outputCsvPath, "player,deal,wave,scale,offer,card,damage,ticks,life,jokers\n" + string.Concat(rows));
            foreach (WaveDefinition wave in waves.SelectMany(scaled => scaled).Concat(match.Waves))
            {
                UnityEngine.Object.DestroyImmediate(wave);
            }

            UnityEngine.Object.DestroyImmediate(match);
        }

        // 웨이브마다 한 줄 (life, jokers - 전투 뒤의 값), probe면 그 앞에 배율마다 한 줄씩 더함 (life와 jokers는 -1)
        static string PlayMatch(int player, int deal, StageContext stage, HandUnitTable table, WaveDefinition[][] waves, CardPick pick)
        {
            string strategy = Strategies[player];
            var policy = new BalanceSimPolicy(strategy, table, deal * 31 + player);
            var house = new HouseRun(1, table);
            var board = new GridBoard();
            var offerRandom = new System.Random(deal);
            var pickRandom = new System.Random(deal * 31 + player);
            var offered = new HashSet<HouseCard>();
            var rows = new System.Text.StringBuilder();
            while (stage.IsGameOver == false && stage.IsAllWavesCleared == false)
            {
                int number = stage.WaveIndex + 1;
                HouseCard[] offer = pick == CardPick.None || number == 1 ? new HouseCard[0] : DrawOffer(offerRandom, offered, pick == CardPick.Random);
                int seed = offerRandom.Next();
                SetPolicy(policy, stage, house.Rule, default);
                HouseCard card = ChooseCard(policy, house, offer, board, stage, pick == CardPick.Random ? pickRandom : null);
                if (card != null)
                {
                    house.Add(card);
                    var random = new System.Random(seed);
                    for (int left = stage.ApplyHouseCard(house.Rule, card); left > 0 && board.PromoteRandom(random) >= 0; left--)
                    {
                    }
                }

                board.ClearSummoned();
                HouseRule rule = house.Rule;
                SetPolicy(policy, stage, rule, HouseMoment.Of(stage, null, 0, false));
                var round = new RoundContext(deal * 1000 + player * 100 + number, rule?.ExchangeLimit ?? RoundContext.HandSize, rule?.ExchangeTurns ?? int.MaxValue);
                HandCategory hand = PlayHand(strategy, policy, round, board, stage);
                stage.RecordHand(hand);
                for (int left = rule != null && rule.IsSummonTwice(number) ? 2 : 1; left > 0; left--)
                {
                    Summon(policy, board, stage, HouseRule.SummonOf(table.GetDefinition(hand), rule, number), rule);
                }

                Organize(policy, board, table);
                HouseMoment moment = HouseMoment.Of(stage, hand, round.UsedExchanges, round.HasJoker);
                string head = $"{strategy},{deal},{number}";
                string cards = string.Join("|", offer.Select(each => each.Id)) + "," + card?.Id;
                for (int i = 0; i < waves[number - 1].Length; i++)
                {
                    CombatContext probe = Resolve(new CombatContext(board, waves[number - 1][i], null, rule, moment));
                    rows.Append(FormattableString.Invariant($"{head},{Scales[i]},{cards},{DamageOf(probe)},{probe.Ticks},-1,-1\n"));
                }

                CombatContext combat = Resolve(new CombatContext(board, stage.CurrentWave, null, rule, moment));
                stage.ApplyResult(combat.Outcome, combat.LifeDamage, combat.UnresolvedBosses, combat.BonusJokers);
                stage.ApplyHouseResult(rule, combat.Outcome, combat.BonusJokers);
                rows.Append(FormattableString.Invariant($"{head},0,{cards},{Math.Max(combat.LifeDamage, stage.LastLifeLost)},{combat.Ticks},{stage.Life},{stage.Jokers}\n"));
            }

            return rows.ToString();
        }

        // 보스를 놓치면 라이프를 모두 잃으므로 시작 라이프로 침
        static int DamageOf(CombatContext combat) => combat.UnresolvedBosses > 0 ? StageController.MatchLife : combat.LifeDamage;

        static CombatContext Resolve(CombatContext combat)
        {
            while (combat.Outcome == CombatOutcome.InProgress)
            {
                combat.Tick(CombatClock.Step);
            }

            return combat;
        }

        static void SetPolicy(BalanceSimPolicy policy, StageContext stage, HouseRule rule, HouseMoment moment)
        {
            policy.Rule = rule;
            policy.IsShortStack = stage.Life <= HouseMoment.ShortStackLife;
            policy.Now = moment;
        }

        // 서버의 DrawOffer와 같은 규칙 (신화는 판마다 한 번만 나오고, 페널티 카드는 한 번에 한 장까지)
        // even - 등급 확률 없이 모든 카드를 고르게 뽑음
        static HouseCard[] DrawOffer(System.Random random, HashSet<HouseCard> offered, bool even)
        {
            List<HouseCard> pool = HouseCard.All.Where(card => ExcludedCards.Contains(card.Id) == false && offered.Contains(card) == false).ToList();
            var offer = new HouseCard[HouseCard.OfferSize];
            for (int i = 0; i < offer.Length; i++)
            {
                int grade = 0;
                for (double roll = random.NextDouble(); grade < GradeOdds.Length - 1 && roll >= GradeOdds[grade]; grade++)
                {
                    roll -= GradeOdds[grade];
                }

                List<HouseCard> choices = even ? pool : pool.FindAll(card => (int)card.Grade == grade);
                for (; choices.Count == 0; grade--)
                {
                    choices = pool.FindAll(card => (int)card.Grade == grade);
                }

                HouseCard picked = choices[random.Next(choices.Count)];
                pool.RemoveAll(card => card == picked || (card.PenaltyStat.HasValue && picked.PenaltyStat.HasValue));
                offer[i] = picked;
            }

            offered.UnionWith(offer.Where(card => card.Grade == HouseGrade.Mythic));
            return offer;
        }

        // 고를 수 있는 후보 중에서 고름 (없으면 null)
        // random - 있으면 아무 카드나 고름
        static HouseCard ChooseCard(BalanceSimPolicy policy, HouseRun house, HouseCard[] offer, GridBoard board, StageContext stage, System.Random random)
        {
            bool canPromote = board.PromotableSlots().Count > 0;
            HouseCard[] open = offer.Where(card => HouseCard.CanPick(card, house.Rule, stage.Life, stage.MaxLife, canPromote)).ToArray();
            return open.Length == 0 ? null : open[random != null ? random.Next(open.Length) : policy.ChooseHouseCard(house, open,
                BalanceSimPolicy.Snapshot(board), stage.TotalWaves - stage.WaveIndex, stage.MaxLife - stage.Life)];
        }

        // 배율마다 한 줄 (damage - 시간 초과로 잃는 라이프, bosses - 놓친 보스 수)
        static string Fight(Sample sample, WaveDefinition[] scaled)
        {
            string rows = "";
            for (int i = 0; i < scaled.Length; i++)
            {
                var board = new GridBoard();
                for (int slot = 0; slot < GridBoard.SlotCount; slot++)
                {
                    if (sample.Slots[slot] != null)
                    {
                        board.TryPlace(slot, sample.Slots[slot]);
                    }
                }

                var combat = new CombatContext(board, scaled[i]);
                while (combat.Outcome == CombatOutcome.InProgress)
                {
                    combat.Tick(CombatClock.Step);
                }

                rows += string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F1},{4},{5},{6},{7}\n", sample.Player, sample.Deal, sample.Wave,
                    sample.RecordedSeconds, Scales[i], combat.LifeDamage, combat.UnresolvedBosses, combat.Ticks);
            }

            return rows;
        }

        // 봇 한 판의 웨이브별 보드 (라이프를 잃지 않는다고 보고 끝까지 진행함)
        static List<Sample> PlayBot(string strategy, int deal, StageDefinition definition, HandUnitTable table)
        {
            var policy = new BalanceSimPolicy(strategy, table, deal * 31 + strategy.Length);
            var stage = new StageContext(definition);
            var board = new GridBoard();
            var samples = new List<Sample>();
            for (int wave = 1; wave <= StageController.MatchWaves; wave++)
            {
                HandCategory hand = PlayHand(strategy, policy, new RoundContext(deal * 100 + wave), board, stage);
                var pending = new UnitInstance(table.GetDefinition(hand));
                Summon(policy, board, stage, pending, null);
                Organize(policy, board, table);
                samples.Add(new Sample { Player = strategy, Deal = deal.ToString(), Wave = wave, Slots = BalanceSimPolicy.Snapshot(board) });
                stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            }

            return samples;
        }

        // 소환한 유닛을 놓거나, 보드의 유닛과 바꾸거나, 버림
        static void Summon(BalanceSimPolicy policy, GridBoard board, StageContext stage, UnitInstance pending, HouseRule rule)
        {
            BalanceSimPolicy.PlacementKind kind = policy.ChoosePlacement(board, pending, out int index);
            UnitInstance retired = kind == BalanceSimPolicy.PlacementKind.Place ? null
                : kind == BalanceSimPolicy.PlacementKind.Replace ? board[index] : pending;
            if (kind == BalanceSimPolicy.PlacementKind.Place)
            {
                board.TryPlace(index, pending);
            }
            else if (kind == BalanceSimPolicy.PlacementKind.Replace)
            {
                board.TryReplace(index, retired, pending);
            }

            if (index >= 0)
            {
                board.MarkSummoned(index);
            }

            if (retired != null)
            {
                stage.MarkRetired();
                stage.AddRetirePoints(rule?.RetirePointsOf(retired.RetirePoints) ?? retired.RetirePoints);
            }
        }

        static HandCategory PlayHand(string strategy, BalanceSimPolicy policy, RoundContext round, GridBoard board, StageContext stage)
        {
            round.Draw();
            var seen = new HashSet<Card>();
            while (round.ExchangeableCount > 0)
            {
                seen.UnionWith(round.Hand);
                List<int> open = Enumerable.Range(0, RoundContext.HandSize).Where(i => round.IsLocked(i) == false).ToList();
                List<int> exchange = policy.UsesExpectedExchange
                    ? policy.ChooseExchange(round.Hand, open, Deck.BuildCards(seen.ToList()), board, round.ExchangeableCount)
                    : BalanceSimRunner.DecideGreedyExchange(round.Hand).Take(round.ExchangeableCount).ToList();
                if (exchange.Count == 0)
                {
                    break;
                }

                round.Exchange(exchange);
                if (policy.UsesExpectedExchange == false)
                {
                    break;
                }
            }

            // 조커는 BalanceSimRunner와 같은 기준으로 넣음
            if (stage.Jokers > 0)
            {
                int best = Enumerable.Range(0, RoundContext.HandSize).OrderByDescending(i => HandRarity.RankOf(round.PreviewJoker(i).Category)).First();
                int rank = HandRarity.RankOf(round.PreviewJoker(best).Category);
                HandCategory needed = stage.Jokers >= 2 ? HandCategory.ThreeOfAKind : HandCategory.Straight;
                if (rank > HandRarity.RankOf(HandEvaluator.CategoryOf(round.Hand)) && rank >= HandRarity.RankOf(needed) && stage.TryUseJoker())
                {
                    round.PlaceJoker(best);
                }
            }

            round.FinishExchange();
            return round.Evaluate().Category;
        }

        // 합칠 유닛을 모두 합치고, 점수가 오르는 조합과 자리 이동을 함
        static void Organize(BalanceSimPolicy policy, GridBoard board, HandUnitTable table)
        {
            for (int to = 0; to < GridBoard.SlotCount; to++)
            {
                for (int from = to + 1; from < GridBoard.SlotCount; from++)
                {
                    // 합쳐서 오른 랭크끼리 다시 합칠 수 있으므로 처음부터 다시 찾음
                    if (board.CanMergeSlots(from, to) && board.TryMergeSlots(from, to) != PlacementResult.Rejected)
                    {
                        to = 0;
                        from = 0;
                    }
                }
            }

            while (policy.ChooseCombination(BalanceSimPolicy.Snapshot(board), (a, b) => table.FindCombination(board[a], board[b]), out int first, out int second)
                && board.TryCombine(first, second, board[first], board[second], table.FindCombination(board[first], board[second])))
            {
            }

            for (int i = 0; i < MaxSwaps && policy.ChooseSwap(BalanceSimPolicy.Snapshot(board), out int from, out int to); i++)
            {
                if (board[to] == null)
                {
                    board.TryMoveSlot(from, to);
                }
                else
                {
                    board.TrySwapSlots(from, to);
                }
            }
        }

        // 대전 길이만큼 진행한 판의 보드만 읽음 (모드를 적지 않던 예전 기록은 그대로 포함)
        static IEnumerable<Sample> ReadHumanBoards()
        {
            string folder = Path.Combine(Application.persistentDataPath, "RunJournals");
            if (Directory.Exists(folder) == false)
            {
                yield break;
            }

            Dictionary<string, UnitDefinition> units = AssetDatabase.FindAssets("t:UnitDefinition")
                .Select(guid => AssetDatabase.LoadAssetAtPath<UnitDefinition>(AssetDatabase.GUIDToAssetPath(guid))).ToDictionary(unit => unit.Id);
            foreach (string path in Directory.GetFiles(folder, "*.json"))
            {
                Journal journal = JsonUtility.FromJson<Journal>(File.ReadAllText(path));

                // 하우스 룰 보드는 카드 덕에 더 세고, 웨이브 스킵 판은 사람이 끝까지 플레이한 보드가 아님
                if (journal.mode == "house" || journal.usedDevSkip)
                {
                    continue;
                }

                List<JournalWave> waves = journal.waves.Where(wave => wave.wave <= StageController.MatchWaves && wave.board != null && wave.board.Count > 0).ToList();
                if (waves.Count < StageController.MatchWaves)
                {
                    continue;
                }

                foreach (JournalWave wave in waves)
                {
                    var slots = new UnitInstance[GridBoard.SlotCount];
                    foreach (JournalUnit saved in wave.board.Where(saved => units.ContainsKey(saved.id)))
                    {
                        var unit = new UnitInstance(units[saved.id]);
                        while (unit.HasStars && unit.Star < saved.star)
                        {
                            unit = unit.Promoted();
                        }

                        slots[saved.slot] = unit;
                    }

                    yield return new Sample
                    {
                        Player = "human", Deal = Path.GetFileNameWithoutExtension(path) + "/" + journal.ruleset, Wave = wave.wave,
                        Slots = slots, RecordedSeconds = wave.elapsedSeconds,
                    };
                }
            }
        }
    }
}
#endif
