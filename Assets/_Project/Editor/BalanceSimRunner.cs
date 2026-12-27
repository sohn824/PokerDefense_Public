#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.EditorTools
{
    /**
     * BalanceSimRunner
     *
     * 스테이지를 자동으로 끝까지 플레이해 웨이브별 라이프·랭크 변화를 CSV로 남기는 클래스
     * Game 씬을 연 상태에서 StartRun으로 시작함
     * 예 - StartRun("greedy", "run1", "Artifacts/Balance/run1.csv", 10f)
     * 여러 판 - StartBatch("greedy,greedy,rapid", "b", "Artifacts/Balance/b.csv", 20f)는 판을 차례로 돌림 (run_id는 b1, b2, b3)
     * 전략 - no_exchange : 교체하지 않음, 목록에 없는 문자열은 모두 greedy
     * greedy - 페어·같은 무늬를 남기고 나머지를 교체함
     * expected·rapid·balanced·combo_rush - 교체할 자리를 기대값으로 고름 (전략별 가치 기준은 BalanceSimPolicy)
     * 하우스 룰 - 전략 뒤에 +best나 +random을 붙이면 하우스 룰 판으로 돌림 (예: greedy+best)
     * best는 지금 보드에 가장 이로운 카드를, random은 아무 카드나 고름
     * HouseStat 이름(예: greedy+PairPower)을 붙이면 그 효과의 카드가 나올 때마다 고르고, 없으면 best처럼 고름
     * 조커 - 모든 전략이 교체 뒤 스트레이트 이상이 될 때만 넣음 (2장 이상 들고 있으면 트리플 이상에도 넣음)
     * 배치·조합 - 모든 전략이 BalanceSimPolicy의 보드 점수로 놓을 자리·교체·조합·자리 이동을 고름
     * made 열 - 그 웨이브 동안 만든 조합 결과와 ★3이 된 유닛 (웨이브 끝 보드에 남지 않고 바로 재료로 쓰인 것도 셈)
     *
     * 배속은 GameSession.SetSpeed로만 올림
     * 전투는 CombatController.ResolveImmediately로 한 프레임에 끝까지 계산함 (화면 없이 1/60초 단위로 진행)
     * combat.Tick을 직접 부르면 CombatController와 순서가 어긋나 결과가 빠질 수 있음
     */
    [InitializeOnLoad]
    public static class BalanceSimRunner
    {
        const string ActiveKey = GameFlowController.SimulationActiveKey;
        const string StrategyKey = "PokerDefense.BalanceSim.Strategy";
        const string RunIdKey = "PokerDefense.BalanceSim.RunId";
        const string TimeScaleKey = "PokerDefense.BalanceSim.TimeScale";
        const string LogPathKey = "PokerDefense.BalanceSim.LogPath";
        const string QueueKey = "PokerDefense.BalanceSim.Queue";
        const string BatchKey = "PokerDefense.BalanceSim.Batch";
        const string UnitTablePath = "Assets/_Project/Data/HandUnitTable.asset";

        // 한 라운드에 자리 이동을 최대 몇 번 할지 (점수가 계속 오르는 경우를 끊음)
        const int MaxSwaps = 30;

        static GameFlowController flow;
        static RoundController round;
        static PlacementController placement;
        static CombatController combat;
        static StageController stageCtrl;

        static bool setupDone;
        static string strategy;
        static string runId;
        static string logPath;
        static IReadOnlyList<Card> cachedHand;
        static float startedRealtime;
        static BalanceSimPolicy policy;

        // 하우스 룰 카드를 고르는 방식 (best나 random이나 HouseStat 이름, 클래식 판이면 빈 문자열)
        static string cardPolicy;
        static System.Random cardRandom;

        // 이번 라운드에 본 카드 (교체 기대값을 계산할 때 남은 카드에서 뺌)
        static readonly HashSet<Card> seenCards = new HashSet<Card>();

        // 이번 라운드에 조합·자리 이동을 마쳤는지
        static bool organized;
        static int combos;

        // 판 전체에서 받은 조커 수와 직전에 본 보유 조커 수 (요약 파일에 씀)
        static int jokersGained;
        static int lastJokers;

        // 하우스 룰 조건을 채운 웨이브 수 (스탠드 팻, 숏 스택, 빅 핸드)와 핫 핸드를 받은 유닛 비율, 유닛 종류 수의 합 (요약 파일에 웨이브 평균으로 씀)
        static int foughtWaves;
        static int standPatWaves;
        static int bigHandWaves;
        static int shortStackWaves;
        static float hotHandSum;
        static float mateSum;
        static int kindSum;

        // 핫 핸드와 테이블 메이트를 받는 유닛을 세려고 두 카드만 고른 값
        static HouseRule conditionProbe;

        // 이번 웨이브에 만든 조합 결과·★3 유닛과 판 전체 누적 (made 열과 요약 파일에 씀)
        static readonly List<string> madeThisWave = new List<string>();
        static readonly Dictionary<string, int> madeTotal = new Dictionary<string, int>();
        static int firstLegendaryWave;
        static int firstMythicWave;

        // 이번 전투에서 보스가 트랙을 돈 바퀴 수 (보스가 살아 있는 동안 본 가장 큰 진행도, 보스가 없으면 0)
        static float bossLaps;

        static BalanceSimRunner()
        {
            EditorApplication.update += Tick;
        }

        public static void StartRun(string strategyId, string runIdentifier, string outputCsvPath, float timeScale = 10f)
        {
            // 폴더가 없으면 헤더 쓰기가 매 프레임 실패하므로 시작 전에 만들어 둠
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputCsvPath)));

            SessionState.SetBool(ActiveKey, true);
            SessionState.SetString(StrategyKey, strategyId);
            SessionState.SetString(RunIdKey, runIdentifier);
            SessionState.SetString(LogPathKey, outputCsvPath);
            SessionState.SetFloat(TimeScaleKey, timeScale);
            setupDone = false;
            flow = null;

            if (EditorApplication.isPlaying == false)
            {
                EditorApplication.isPlaying = true;
            }
        }

        // 쉼표로 나눈 전략을 한 판씩 차례로 돌림 (Play를 켠 채 판이 끝날 때마다 Game 씬을 다시 불러 다음 판을 시작함)
        public static void StartBatch(string strategies, string runPrefix, string outputCsvPath, float timeScale = 10f)
        {
            SessionState.SetString(QueueKey, strategies);
            SessionState.SetString(BatchKey, runPrefix + "|" + outputCsvPath + "|" + timeScale.ToString(CultureInfo.InvariantCulture) + "|0");
            StartNextInQueue();
        }

        // 대기 중인 다음 판을 시작함 (남은 판이 없으면 false)
        static bool StartNextInQueue()
        {
            string queue = SessionState.GetString(QueueKey, "");
            if (queue.Length == 0)
            {
                return false;
            }

            int comma = queue.IndexOf(',');
            string next = comma < 0 ? queue : queue.Substring(0, comma);
            SessionState.SetString(QueueKey, comma < 0 ? "" : queue.Substring(comma + 1));

            string[] batch = SessionState.GetString(BatchKey, "").Split('|');
            int index = int.Parse(batch[3]) + 1;
            SessionState.SetString(BatchKey, batch[0] + "|" + batch[1] + "|" + batch[2] + "|" + index);
            StartRun(next.Trim(), batch[0] + index, batch[1], float.Parse(batch[2], CultureInfo.InvariantCulture));
            return true;
        }

        public static void StopActiveRun()
        {
            SessionState.SetString(QueueKey, "");
            SessionState.SetBool(ActiveKey, false);
            setupDone = false;
            flow = null;

            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
            }
        }

        static void Tick()
        {
            if (SessionState.GetBool(ActiveKey, false) == false)
            {
                // 앞 판이 끝나 Play가 완전히 멈춘 뒤 다음 판을 시작함
                if (EditorApplication.isPlayingOrWillChangePlaymode == false)
                {
                    StartNextInQueue();
                }
                return;
            }

            if (EditorApplication.isPlaying == false || EditorApplication.isPaused)
            {
                return;
            }

            // 씬이 아직 준비되지 않음, 다음 프레임에 재시도
            if (setupDone == false && TrySetup() == false)
            {
                return;
            }

            Drive();
        }

        static bool TrySetup()
        {
            // 다음 판을 위해 씬을 다시 부르는 중이면 이전 씬의 컨트롤러를 잡지 않도록 기다림
            if (GameSession.IsLoading)
            {
                return false;
            }

            flow = Object.FindAnyObjectByType<GameFlowController>();
            round = Object.FindAnyObjectByType<RoundController>();
            placement = Object.FindAnyObjectByType<PlacementController>();
            combat = Object.FindAnyObjectByType<CombatController>();
            stageCtrl = Object.FindAnyObjectByType<StageController>();

            // 끝난 판의 컨트롤러가 아직 남아 있으면 새 씬이 뜰 때까지 기다림
            if (flow == null || round == null || placement == null || combat == null || stageCtrl == null || flow.IsFinished)
            {
                return false;
            }

            string[] parts = SessionState.GetString(StrategyKey, "no_exchange").Split('+');
            strategy = parts[0];
            cardPolicy = parts.Length > 1 ? parts[1] : "";

            // Play는 늘 클래식 판으로 시작하므로 모드가 다르면 맞는 모드로 씬을 다시 부름
            if (GameSession.IsHouseRules != (cardPolicy.Length > 0))
            {
                if (cardPolicy.Length > 0)
                {
                    GameSession.LoadHouseRules();
                }
                else
                {
                    GameSession.Load(GameSession.GameScene);
                }
                return false;
            }

            runId = SessionState.GetString(RunIdKey, "run");
            logPath = SessionState.GetString(LogPathKey, "");

            Application.targetFrameRate = 250;
            QualitySettings.vSyncCount = 0;
            // Time.timeScale을 직접 바꾸면 안내창을 닫을 때 GameSession이 기존 배속으로 되돌림
            GameSession.SetSpeed(SessionState.GetFloat(TimeScaleKey, 10f));
            flow.MarkSimulated();

            HandUnitTable table = AssetDatabase.LoadAssetAtPath<HandUnitTable>(UnitTablePath);
            conditionProbe = new HouseRule(new[] { HouseCard.Of("hot_hand"), HouseCard.Of("table_mate") }, table);
            policy = new BalanceSimPolicy(strategy, table, runId.GetHashCode());
            cardRandom = new System.Random(runId.GetHashCode());
            organized = false;
            combos = 0;
            jokersGained = 0;
            foughtWaves = standPatWaves = shortStackWaves = bigHandWaves = kindSum = 0;
            hotHandSum = mateSum = 0f;
            lastJokers = stageCtrl.Stage.Jokers;
            stageCtrl.Changed += () =>
            {
                jokersGained += Mathf.Max(0, stageCtrl.Stage.Jokers - lastJokers);
                lastJokers = stageCtrl.Stage.Jokers;
            };
            madeThisWave.Clear();
            madeTotal.Clear();
            firstLegendaryWave = 0;
            firstMythicWave = 0;

            cachedHand = null;
            round.HandChanged += h => cachedHand = h;
            placement.Placed += (index, result) =>
            {
                UnitInstance unit = placement.Board[index];
                if (result == PlacementResult.Combined)
                {
                    combos++;
                    RecordMade(unit.Definition.Id);
                }
                else if (result == PlacementResult.Merged && unit != null && unit.Star == UnitDefinition.MaxStar)
                {
                    RecordMade(UnitLabel(unit));
                }
            };
            combat.CombatFinished += (outcome, unresolved) => LogWaveRow(outcome);

            EnsureHeader();
            startedRealtime = Time.realtimeSinceStartup;
            setupDone = true;
            return true;
        }

        // 지금 상태에서 한 프레임에 플레이어가 할 일 하나를 함
        static void Drive()
        {
            if (flow.IsFinished)
            {
                FinalizeRun();
                return;
            }

            policy.Rule = stageCtrl.House?.Rule;
            policy.IsShortStack = stageCtrl.Stage.Life <= HouseMoment.ShortStackLife;
            policy.Now = combat.CurrentMoment;

            if (flow.IsWaitingForHousePick)
            {
                HouseCard[] offer = stageCtrl.HouseOffer();
                int left = stageCtrl.Stage.TotalWaves - stageCtrl.Stage.WaveIndex;
                int wanted = System.Array.FindIndex(offer, card => card.Stat.ToString() == cardPolicy);
                flow.PickHouseCard(cardPolicy == "random" ? cardRandom.Next(HouseCard.OfferSize)
                    : wanted >= 0 ? wanted : policy.ChooseHouseCard(stageCtrl.House, offer, BalanceSimPolicy.Snapshot(placement.Board),
                        left, stageCtrl.Stage.MaxLife - stageCtrl.Stage.Life));
                return;
            }

            if (flow.IsWaitingForBreak)
            { 
                flow.DismissBreak();
                return;
            }

            if (placement.Pending != null)
            {
                DoPlacement();
                return;
            }

            if (round.Phase == RoundPhase.Exchange)
            {
                DoHandDecision();
                return;
            }

            if (organized == false && round.Phase == RoundPhase.Place)
            {
                OrganizeBoard();
                organized = true;
                return;
            }

            // 전투는 기다리지 않고 바로 끝까지 계산함
            if (combat.CanStart)
            {
                bossLaps = 0f;
                RecordConditions();
                combat.ResolveImmediately(TrackBoss);
            }
        }

        // 전투 직전에 하우스 룰 조건을 얼마나 채웠는지 기록함 (카드를 고르지 않았어도 셈)
        static void RecordConditions()
        {
            if (stageCtrl.House == null)
            {
                return;
            }

            HouseMoment moment = combat.CurrentMoment;
            UnitInstance[] slots = BalanceSimPolicy.Snapshot(placement.Board);
            List<UnitInstance> units = slots.Where(unit => unit != null).ToList();
            foughtWaves++;
            standPatWaves += moment.IsStandPat ? 1 : 0;
            shortStackWaves += moment.IsShortStack ? 1 : 0;
            bigHandWaves += moment.IsBigHand ? 1 : 0;
            kindSum += units.Select(unit => unit.Definition).Distinct().Count();

            if (units.Count > 0 && moment.Hand.HasValue)
            {
                var hot = new HouseMoment(moment.Hand, RoundContext.HandSize, int.MaxValue);
                hotHandSum += units.Count(unit => conditionProbe.MomentBonusOf(unit.Definition, hot) > 0f) / (float)units.Count;
                mateSum += Enumerable.Range(0, slots.Length)
                    .Count(i => slots[i] != null && conditionProbe.MateBonusOf(slots[i].Definition, slots, i) > 0f) / (float)units.Count;
            }
        }

        // 전투 중 살아 있는 보스의 진행도를 기록함 (보스가 죽은 Tick 직전 값이 처치까지 돈 바퀴 수)
        static void TrackBoss(CombatContext context)
        {
            foreach (EnemyInstance enemy in context.Enemies)
            {
                if (enemy.Definition.Type == EnemyType.Boss)
                {
                    bossLaps = Mathf.Max(bossLaps, enemy.Progress);
                }
            }
        }

        // 소환된 유닛을 보드 점수가 가장 높아지는 곳에 놓음 (빈 칸·합치기·기존 유닛 교체·소환 포기 중 고름)
        // 놓은 뒤 보드 안에서 합칠 수 있는 유닛을 합침
        static void DoPlacement()
        {
            UnitInstance pending = placement.Pending;
            BalanceSimPolicy.PlacementKind kind = policy.ChoosePlacement(placement.Board, pending, out int index);
            bool done = kind == BalanceSimPolicy.PlacementKind.Place ? placement.TryPlace(index)
                : kind == BalanceSimPolicy.PlacementKind.Replace && placement.TryReplacePending(index, placement.Board[index]);

            if (done == false)
            {
                placement.TryDiscardPending();
            }

            MergeBoardPairs();
        }

        // 전투 전에 점수가 오르는 조합을 모두 하고, 점수가 오르는 자리 이동을 함
        static void OrganizeBoard()
        {
            MergeBoardPairs();

            while (policy.ChooseCombination(BalanceSimPolicy.Snapshot(placement.Board), placement.CombinationFor, out int from, out int to))
            {
                if (placement.TryCombineSlots(from, to, placement.Board[from], placement.Board[to]) == false)
                {
                    break;
                }
            }

            for (int i = 0; i < MaxSwaps && policy.ChooseSwap(BalanceSimPolicy.Snapshot(placement.Board), out int from, out int to); i++)
            {
                bool moved = placement.Board[to] == null ? placement.TryMoveSlot(from, to) : placement.TrySwapSlots(from, to);
                if (moved == false)
                {
                    break;
                }
            }
        }

        static void RecordMade(string label)
        {
            madeThisWave.Add(label);
            madeTotal.TryGetValue(label, out int count);
            madeTotal[label] = count + 1;
        }

        // 보드에서 합칠 수 있는 두 유닛(같은 종류·같은 랭크)을 더 없을 때까지 앞 칸으로 합침
        // 합쳐서 오른 랭크끼리 다시 합칠 수 있으므로 처음부터 다시 찾음
        static void MergeBoardPairs()
        {
            GridBoard board = placement.Board;
            bool merged = true;

            while (merged)
            {
                merged = false;

                for (int to = 0; to < GridBoard.SlotCount && merged == false; to++)
                {
                    for (int from = to + 1; from < GridBoard.SlotCount; from++)
                    {
                        if (board.CanMergeSlots(from, to) && placement.TryMergeSlots(from, to))
                        {
                            merged = true;
                            break;
                        }
                    }
                }
            }
        }

        // 받은 손패를 전략에 따라 교체하고 확정해 이번 손패를 결정함
        // 교체 -> 조커 넣기 -> 손패 확정 순으로 처리
        // (전략이 no_exchange일 경우 교체 없이 바로 확정함)
        static void DoHandDecision()
        {
            organized = false;

            if (policy.UsesExpectedExchange)
            {
                DoExpectedExchange();
                return;
            }

            List<int> exchange = strategy == "no_exchange" || cachedHand == null
                ? new List<int>()
                : DecideGreedyExchange(cachedHand).Take(round.ExchangeableCount).ToList();

            if (exchange.Count > 0)
            {
                round.ExchangeCards(exchange);
            }

            TryPlaceJoker();
            round.ConfirmHand();
        }

        // 기대값이 가장 큰 자리 묶음을 교체하고, 바꾸지 않는 편이 낫거나 바꿀 자리가 없으면 확정함
        // 교체한 자리는 잠기므로 남은 자리로 다음 프레임에 다시 고름
        static void DoExpectedExchange()
        {
            if (round.UsedExchanges == 0)
            {
                seenCards.Clear();
            }
            seenCards.UnionWith(round.Hand);

            List<int> open = Enumerable.Range(0, RoundContext.HandSize).Where(i => round.IsLocked(i) == false).ToList();
            List<int> exchange = open.Count == 0 ? new List<int>()
                : policy.ChooseExchange(round.Hand, open, Deck.BuildCards(seenCards.ToList()), placement.Board, round.ExchangeableCount);

            if (exchange.Count > 0)
            {
                round.ExchangeCards(exchange);
                return;
            }

            TryPlaceJoker();
            round.ConfirmHand();
        }

        // 조커를 넣으면 가장 희귀한 족보가 되는 자리를 찾아, 기준 이상이면 넣음
        // 기준 - 스트레이트 이상, 2장 이상 들고 있으면 트리플 이상 (조커를 쌓아 두기만 하지 않도록 조금 일찍 씀)
        static void TryPlaceJoker()
        {
            int held = stageCtrl.Stage.Jokers;
            if (held == 0)
            {
                return;
            }

            int best = -1;
            int bestRank = HandRarity.RankOf(HandEvaluator.CategoryOf(round.Hand));

            for (int i = 0; i < RoundContext.HandSize; i++)
            {
                if (round.CanPlaceJoker(i) == false)
                {
                    continue;
                }

                int rank = HandRarity.RankOf(round.PreviewJoker(i).Category);
                if (rank > bestRank)
                {
                    best = i;
                    bestRank = rank;
                }
            }

            HandCategory needed = held >= 2 ? HandCategory.ThreeOfAKind : HandCategory.Straight;
            if (best >= 0 && bestRank >= HandRarity.RankOf(needed))
            {
                round.PlaceJoker(best);
            }
        }

        // 다섯 장이 모두 족보를 이루므로 한 장이라도 바꾸면 깨지는 족보
        static readonly HashSet<HandCategory> CompleteHands = new HashSet<HandCategory>
        {
            HandCategory.Straight, HandCategory.BackStraight, HandCategory.Mountain, HandCategory.Flush, HandCategory.FullHouse,
            HandCategory.StraightFlush, HandCategory.BackStraightFlush, HandCategory.RoyalStraightFlush,
        };

        // 확률을 따지지 않고 지금 손패에서 이미 맞은 쪽만 남기고 나머지를 교체할 자리로 고름
        // 같은 숫자가 2장 이상이면 그 묶음을 남기고 나머지를 교체함
        // 페어가 없으면 같은 무늬 3장 이상을, 그것도 없으면 숫자가 높은 2장을 남김
        // 다섯 장이 모두 쓰이는 족보(스트레이트 계열·플러시·풀하우스)가 이미 완성돼 있으면 바꾸지 않음
        internal static List<int> DecideGreedyExchange(IReadOnlyList<Card> hand)
        {
            if (CompleteHands.Contains(HandEvaluator.CategoryOf(hand)))
            {
                return new List<int>();
            }

            // 같은 숫자끼리 자리 번호를 모음
            Dictionary<Rank, List<int>> byRank = new Dictionary<Rank, List<int>>();

            for (int i = 0; i < hand.Count; i++)
            {
                if (byRank.TryGetValue(hand[i].Rank, out List<int> list) == false)
                {
                    list = new List<int>();
                    byRank[hand[i].Rank] = list;
                }

                list.Add(i);
            }

            // 장수가 많은 묶음부터, 장수가 같으면 숫자가 높은 묶음부터 둠
            List<List<int>> groups = byRank.Values
                .OrderByDescending(g => g.Count)
                .ThenByDescending(g => (int)hand[g[0]].Rank)
                .ToList();

            HashSet<int> keep = new HashSet<int>();

            // 페어 이상이 있으면 가장 큰 묶음을 남김
            if (groups[0].Count >= 2)
            {
                keep.UnionWith(groups[0]);

                // 투페어·풀하우스면 두 번째 묶음도 남김
                if (groups.Count > 1 && groups[1].Count >= 2)
                {
                    keep.UnionWith(groups[1]);
                }
            }
            else
            {
                // 페어가 없으면 같은 무늬끼리 자리 번호를 모음
                Dictionary<Suit, List<int>> bySuit = new Dictionary<Suit, List<int>>();

                for (int i = 0; i < hand.Count; i++)
                {
                    if (bySuit.TryGetValue(hand[i].Suit, out List<int> list) == false)
                    {
                        list = new List<int>();
                        bySuit[hand[i].Suit] = list;
                    }

                    list.Add(i);
                }

                List<int> bestSuit = bySuit.Values.OrderByDescending(g => g.Count).First();

                // 가장 많은 무늬가 3장 이상이면 플러시를 노리고 그 무늬를 남김
                if (bestSuit.Count >= 3)
                {
                    keep.UnionWith(bestSuit);
                }
                else
                {
                    // 노릴 것이 없으면 숫자가 높은 2장만 남김
                    keep.UnionWith(Enumerable.Range(0, hand.Count).OrderByDescending(i => (int)hand[i].Rank).Take(2));
                }
            }

            // 남기지 않은 자리를 교체 목록으로 돌려줌
            return Enumerable.Range(0, hand.Count).Where(i => keep.Contains(i) == false).ToList();
        }

        // 웨이브 전투가 끝날 때마다 CSV에 로그 한 줄을 추가함
        static void LogWaveRow(CombatOutcome outcome)
        {
            StageContext stage = stageCtrl.Stage;
            GridBoard board = placement.Board;
            int star1 = 0, star2 = 0, star3 = 0, occupied = 0, legendary = 0, mythic = 0;
            List<string> roster = new List<string>();

            // 보드의 유닛 수를 랭크별로 셈 (랭크 없는 유닛은 occupied에만 셈)
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                UnitInstance u = board[i];
                if (u == null) continue;
                occupied++;
                roster.Add(UnitLabel(u));
                if (u.Star == 1) star1++;
                else if (u.Star == 2) star2++;
                else if (u.Star == 3) star3++;
                if (u.Definition.Rarity == UnitRarity.Legendary) legendary++;
                else if (u.Definition.Rarity == UnitRarity.Mythic) mythic++;
            }

            if (legendary + mythic > 0 && firstLegendaryWave == 0) firstLegendaryWave = stage.WaveIndex;
            if (mythic > 0 && firstMythicWave == 0) firstMythicWave = stage.WaveIndex;

            // 이번 전투에서 피해를 가장 많이 넣은 유닛 한 기와 그 비율
            // 같은 유닛을 여러 기 두어도 묶지 않고 한 기씩 셈
            List<(UnitInstance Unit, float Amount)> damage = new List<(UnitInstance Unit, float Amount)>();
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                UnitInstance u = board[i];
                if (u == null) continue;
                damage.Add((u, combat.LatestCombatContext.DamageOf(u)));
            }
            damage = damage.OrderByDescending(d => d.Amount).ToList();
            float totalDamage = damage.Sum(d => d.Amount);
            string topUnit = damage.Count > 0 ? UnitLabel(damage[0].Unit) : "";
            float topShare = damage.Count > 0 && totalDamage > 0f ? damage[0].Amount / totalDamage : 0f;

            // 값 순서가 EnsureHeader의 열 이름 순서와 같아야 하므로 열을 바꾸면 FinalizeRun까지 세 곳을 함께 고침
            string row = string.Join(",", new[]
            {
                runId, StrategyLabel, stage.WaveIndex.ToString(), outcome.ToString(),
                combat.LatestCombatContext.ElapsedTime.ToString("F1", CultureInfo.InvariantCulture),
                combat.LatestCombatContext.TimeLimit.ToString("F0", CultureInfo.InvariantCulture),
                stage.Life.ToString(), stage.Jokers.ToString(),
                star1.ToString(), star2.ToString(), star3.ToString(), occupied.ToString(),
                (Time.realtimeSinceStartup - startedRealtime).ToString("F1", CultureInfo.InvariantCulture),
                combos.ToString(), legendary.ToString(), mythic.ToString(),
                topUnit, topShare.ToString("F2", CultureInfo.InvariantCulture),
                bossLaps.ToString("F2", CultureInfo.InvariantCulture),
                string.Join(";", roster.OrderBy(r => r)),
                // 유닛 한 기마다 피해, 큰 순서 (예: one_pair*3:1200;kicker:850;kicker:700)
                string.Join(";", damage.Select(d => UnitLabel(d.Unit) + ":" + d.Amount.ToString("F0", CultureInfo.InvariantCulture))),
                // 이번 웨이브에 만든 조합 결과·★3 유닛 (예: kicker;two_pair*3)
                string.Join(";", madeThisWave),
            });
            madeThisWave.Clear();

            File.AppendAllText(logPath, row + "\n");
        }

        // 로그용 전략 표기 (예: greedy, greedy+best)
        static string StrategyLabel => cardPolicy.Length > 0 ? strategy + "+" + cardPolicy : strategy;

        // 로그용 유닛 표기 (예: one_pair*3, kicker)
        static string UnitLabel(UnitInstance unit)
        {
            return unit.HasStars ? unit.Definition.Id + "*" + unit.Star : unit.Definition.Id;
        }

        // 파일이 없을 때만 헤더를 쓰고, 있으면 기존 결과 아래에 이어 씀
        static void EnsureHeader()
        {
            if (File.Exists(logPath))
            {
                return;
            }

            File.WriteAllText(logPath,
                "run_id,strategy,wave,outcome,combat_sec,time_limit,life,jokers,star1,star2,star3,occupied,wall_sec,"
                + "combos,legendary,mythic,top_unit,top_share,boss_laps,roster,damage,made\n");
        }

        // 하우스 룰 판에서 고른 카드 종류별 장수와 합산 값 (클래식 판이면 빈 값)
        static string HouseSummary()
        {
            HouseRun house = stageCtrl.House;
            if (house?.Rule == null)
            {
                return "house=";
            }

            IEnumerable<string> picks = house.Picks.GroupBy(p => p.Id).Select(g => g.Key + ":" + g.Count());
            IEnumerable<string> sums = System.Enum.GetValues(typeof(HouseStat)).Cast<HouseStat>()
                .Select(stat => stat + ":" + house.Rule.Sum(stat).ToString("F2", CultureInfo.InvariantCulture));
            string Average(float total) => (total / Mathf.Max(1, foughtWaves)).ToString("F2", CultureInfo.InvariantCulture);
            return $"house={cardPolicy},picks={string.Join(";", picks)},sums={string.Join(";", sums)}"
                + $",standPat={Average(standPatWaves)},shortStack={Average(shortStackWaves)},bigHand={Average(bigHandWaves)},hotHand={Average(hotHandSum)},mate={Average(mateSum)},kinds={Average(kindSum)},reEntered={stageCtrl.Stage.HasReEntered}";
        }

        static void FinalizeRun()
        {
            StageContext stage = stageCtrl.Stage;
            string reason = stage.IsGameOver ? "GameOver" : "Cleared";

            // 값 순서가 EnsureHeader의 열 이름 순서와 같아야 하므로 열을 바꾸면 LogWaveRow까지 세 곳을 함께 고침
            // 보드 집계 칸은 비워 둠 (누적 조합 수만 채움)
            string summary = string.Join(",", new[]
            {
                runId, StrategyLabel, "FINAL", reason, "", "",
                stage.Life.ToString(), stage.Jokers.ToString(),
                "", "", "", "",
                (Time.realtimeSinceStartup - startedRealtime).ToString("F1", CultureInfo.InvariantCulture),
                combos.ToString(), "", "", "", "", "", "", "", "",
            });

            File.AppendAllText(logPath, summary + "\n");

            string best = stageCtrl.Stats.BestUnit != null ? stageCtrl.Stats.BestUnit.ToString() : "none";
            File.AppendAllText(logPath + ".summary.txt",
                $"{runId},{StrategyLabel},{reason},wave={stage.WaveIndex}/{stage.TotalWaves},life={stage.Life},summons={stageCtrl.Stats.Summons},bestHand={stageCtrl.Stats.BestHand},bestUnit={best},combos={combos},jokers={jokersGained},firstLegendary={firstLegendaryWave},firstMythic={firstMythicWave},cleared={stage.IsCleared},made={string.Join(";", madeTotal.OrderBy(m => m.Key).Select(m => m.Key + ":" + m.Value))},{HouseSummary()}\n");

            GameSession.SetSpeed(1f);
            SessionState.SetBool(ActiveKey, false);
            setupDone = false;
            flow = null;

            // 남은 판이 있으면 Play를 유지한 채 Game 씬을 다시 불러 다음 판을 시작함 (Play 진입·종료 시간을 아낌)
            if (StartNextInQueue())
            {
                GameSession.Load(GameSession.GameScene);
                return;
            }

            EditorApplication.isPlaying = false;
        }
    }
}
#endif
