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
        [Serializable] sealed class Journal { public string ruleset; public List<JournalWave> waves; }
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
                BalanceSimPolicy.PlacementKind kind = policy.ChoosePlacement(board, pending, out int index);
                if (kind == BalanceSimPolicy.PlacementKind.Place)
                {
                    board.TryPlace(index, pending);
                }
                else
                {
                    UnitInstance retired = kind == BalanceSimPolicy.PlacementKind.Replace ? board[index] : pending;
                    if (kind == BalanceSimPolicy.PlacementKind.Replace)
                    {
                        board.TryReplace(index, retired, pending);
                    }

                    stage.AddRetirePoints(retired.RetirePoints);
                }

                Organize(policy, board, table);
                samples.Add(new Sample { Player = strategy, Deal = deal.ToString(), Wave = wave, Slots = BalanceSimPolicy.Snapshot(board) });
                stage.ApplyResult(CombatOutcome.Cleared, 0, 0);
            }

            return samples;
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
                    : BalanceSimRunner.DecideGreedyExchange(round.Hand);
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

        // 대전 길이만큼 진행한 판의 보드만 읽음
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
