using System;
using System.Collections.Generic;
using System.IO;
using PokerDefense.Poker;
using Unity.Profiling;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * RunJournal
     *
     * 사람이 플레이한 한 Run의 행동과 단계별 소요 시간을 JSON으로 남기는 분석용 로그
     * 게임 이벤트를 받아 기록만 하고 게임 진행에는 관여하지 않음
     * 분석용 기록이라 이 파일로 Run을 이어서 할 수는 없음
     *
     * 저장 위치 - persistentDataPath/RunJournals (Run마다 파일 하나)
     * 저장 시점 - Run 종료, 앱이 백그라운드로 갈 때, 씬을 떠날 때(재시작·메뉴로 나가기·앱 종료)
     * 저장할 때마다 같은 파일을 덮어씀
     * 폴더에는 최근 KeptJournals개만 남기고 오래된 기록은 지움 (Run마다 처음 저장할 때 한 번)
     * 실기기 성능을 보려고 기기 정보와 웨이브마다 전투 중 프레임·메모리·배터리도 남김
     */
    public sealed class RunJournal : MonoBehaviour
    {
        // 이벤트 1건과 그 순간의 상태
        [Serializable]
        sealed class Entry
        {
            // 무슨 일이 있었는지 ("종류:세부" 형식)
            // hand:족보
            // combat:start, combat:전투 결과(Cleared·TimedOut)
            // board:배치 결과(PlacementResult), board:보드 조작(BoardAction)
            // round:joker(조커를 넣음, 손패에 Jk로 보임)
            // rule:고른 하우스 룰 카드 id
            // round:start, run:finished, run:resumed(이어하기로 시작한 기록의 첫 줄)
            public string action;

            // 라운드 번호 (GameFlowController.RoundNumber)
            public int wave;

            // Run 시작부터 지난 시간(초), 일시정지 시간은 빠짐
            public float seconds;

            // 이번 라운드 덱 셔플 시드
            public int seed;

            // 그 순간의 손패 (Draw 단계면 빈 문자열)
            public string hand;

            // 이번 라운드에 교체한 장수
            public int exchanges;

            public int life;
        }

        [Serializable]
        public struct UnitRecord
        {
            public int slot;
            public string id;
            public string name;
            public int star;
            public float damage;
        }

        [Serializable]
        public struct EnemyRecord
        {
            public string id;
            public string type;
            public bool pending;
            public float hp;
            public float maxHp;
        }

        // 전투가 끝난 시점의 보드와 남은 적, 프레임 통계
        [Serializable]
        public sealed class WaveRecord
        {
            public string outcome;
            public float elapsedSeconds;
            public List<UnitRecord> board = new List<UnitRecord>();
            public List<EnemyRecord> remainingEnemies = new List<EnemyRecord>();
            public float remainingHp;

            public WaveRecord(int number, GridBoard grid, CombatContext context)
            {
                wave = number;
                outcome = context.Outcome.ToString();
                elapsedSeconds = context.ElapsedTime;

                // 빈 칸은 생략하고, 같은 유닛도 슬롯 번호(0부터 시작)로 구분함
                for (int slot = 0; slot < GridBoard.SlotCount; slot++)
                {
                    UnitInstance unit = grid[slot];
                    if (unit == null)
                    {
                        continue;
                    }

                    board.Add(new UnitRecord
                    {
                        slot = slot,
                        id = unit.Definition.Id,
                        name = unit.Definition.DisplayName,
                        star = unit.HasStars ? unit.Star : 0,
                        damage = context.DamageOf(unit),
                    });
                }

                foreach (EnemyInstance enemy in context.Enemies)
                {
                    AddEnemy(enemy.Definition, enemy.Hp, enemy.MaxHp, false);
                }
                foreach (var spawn in context.PendingEnemies())
                {
                    AddEnemy(spawn.enemy, spawn.hp, spawn.hp, true);
                }
            }

            void AddEnemy(EnemyDefinition enemy, float hp, float maxHp, bool pending)
            {
                remainingEnemies.Add(new EnemyRecord
                {
                    id = enemy.Id, type = enemy.Type.ToString(), hp = hp, maxHp = maxHp, pending = pending,
                });
                remainingHp += hp;
            }

            public int wave;
            public int frames;

            // 평균 FPS와 가장 느린 1% 프레임의 FPS
            public float averageFps;
            public float low1Fps;

            // 가장 긴 프레임(밀리초)과 33밀리초(30FPS)를 넘긴 프레임 수
            public float maxFrameMs;
            public int slowFrames;

            // 전투 중 앱이 쓴 메모리의 최댓값(MB), 읽을 수 없는 기기면 0
            public float peakMemoryMb;

            // 전투가 끝난 순간의 배터리 잔량 (0~1, 알 수 없으면 -1)
            public float battery = -1f;

            public int enemies;
        }

        // 하우스 룰 카드를 한 번 고른 기록
        [Serializable]
        public sealed class HousePickRecord
        {
            // 고른 뒤 시작하는 웨이브
            public int wave;

            // 함께 나온 후보 3장과 그중 고른 카드의 id
            public string[] offer;
            public string pick;

            // 창이 뜬 뒤 고를 때까지 걸린 시간(초), 배속과 상관없는 실제 시간이고 일시정지 시간은 빠짐
            public float seconds;

            public HousePickRecord(int wave, HouseCard[] offer, HouseCard pick, float seconds)
            {
                this.wave = wave;
                this.offer = Array.ConvertAll(offer, card => card.Id);
                this.pick = pick.Id;
                this.seconds = seconds;
            }
        }

        // 파일 하나에 저장되는 한 Run의 기록
        [Serializable]
        sealed class Journal
        {
            public string startedUtc;

            // 규칙 식별자 (다른 규칙의 로그와 섞지 않기 위함)
            public string ruleset = RunResult.CurrentRuleset;

            // 판 모드 (classic, house), 규칙 식별자가 같아서 따로 남김 (2027-01-02 전 기록에는 없음)
            public string mode;

            // 에디터에서 웨이브 스킵을 쓴 판인지 (사람 기록으로 셀 때 뺌)
            public bool usedDevSkip;

            // 트랙 길이 (트랙이 바뀐 버전의 로그를 구분하기 위함)
            public float trackLength;

            // 단계별 누적 시간(초), 일시정지 시간은 빠짐 (하우스 룰 카드를 고른 시간은 housePicks에 따로 남김)
            public float exchangeSeconds;
            public float placementSeconds;
            public float combatSeconds;
            public float breakSeconds;

            // 기기 정보 (SystemInfo는 직렬화 중에 읽을 수 없어 Awake에서 채움)
            public string device;
            public string os;
            public string gpu;
            public int systemMemoryMb;
            public string screen;
            public int targetFrameRate;

            public List<Entry> entries = new List<Entry>();
            public List<WaveRecord> waves = new List<WaveRecord>();

            // 이어하기로 시작한 기록이면 그 전에 고른 하우스 룰 카드 id (고른 순서대로)
            public List<string> resumedHouseCards = new List<string>();

            // 이 기록에서 고른 하우스 룰 카드
            public List<HousePickRecord> housePicks = new List<HousePickRecord>();
        }

        // 이보다 긴 프레임은 앱이 백그라운드에 갔다 온 것으로 보고 성능 집계에서 뺌
        const float MaxCountedFrame = 1f;

        const float SlowFrame = 1f / 30f;

        [SerializeField] RoundController round;
        [SerializeField] StageController stage;
        [SerializeField] CombatController combat;
        [SerializeField] GameFlowController flow;
        [SerializeField] PlacementController placement;

        Journal journal;
        float elapsed;
        string fileName;
        // 이번 Run에서 오래된 기록을 정리했는지
        bool pruned;

        // 저장하는 판인지 (씬이 열릴 때 읽어 둠, 튜토리얼이나 대전에서 타이틀로 갈 때 GameSession 값이 먼저 바뀌므로)
        bool recorded;

        // 폴더에 남길 기록 수
        const int KeptJournals = 100;

        // 지금 고르는 하우스 룰 후보와 창이 뜬 뒤 지난 실제 시간(초)
        HouseCard[] houseOffer;
        float housePickSeconds;

        // run:resumed를 이미 남겼는지
        bool resumeRecorded;

        // 이번 전투의 프레임 시간(초)과 메모리 최댓값(바이트)
        readonly List<float> frameTimes = new List<float>();
        long peakMemory;
        int peakEnemies;

        // 앱이 쓰는 전체 메모리 (릴리스 빌드에서도 읽힘)
        ProfilerRecorder memoryRecorder;

        void Awake()
        {
            recorded = GameSession.IsRecorded;
            journal = new Journal
            {
                startedUtc = DateTime.UtcNow.ToString("O"),
                mode = ModeName(),
                trackLength = GridBoard.TrackLength,
                device = SystemInfo.deviceModel,
                os = SystemInfo.operatingSystem,
                gpu = SystemInfo.graphicsDeviceName,
                systemMemoryMb = SystemInfo.systemMemorySize,
                screen = Screen.width + "x" + Screen.height,
                targetFrameRate = Application.targetFrameRate,
            };
            fileName = "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".json";
            round.Evaluated += OnEvaluated;
            round.JokerPlaced += OnJokerPlaced;
            flow.FlowChanged += OnFlow;
            flow.HousePickRequested += OnHousePickRequested;
            flow.HouseCardPicked += OnHouseCardPicked;
            combat.CombatStarted += OnCombat;
            combat.CombatFinished += OnFinished;
            placement.Placed += OnPlaced;
            placement.BoardActed += OnBoardActed;
            memoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
        }

        // 일시정지 중이나 Run 종료 뒤가 아니면 프레임 시간을 지금 단계에 더함
        // 우선순위 - 결과 화면 대기 > 하우스 룰 카드 고르기 > 전투 > 교체 > 그 밖(배치)
        void Update()
        {
            if (flow.IsFinished || GameSession.IsPaused)
            {
                return;
            }
            float delta = Time.deltaTime;
            elapsed += delta;
            if (flow.IsWaitingForBreak)
            {
                journal.breakSeconds += delta;
            }
            else if (flow.IsWaitingForHousePick)
            {
                // 앱이 백그라운드에 갔다 온 긴 프레임은 고민한 시간이 아니므로 뺌
                if (Time.unscaledDeltaTime < MaxCountedFrame)
                {
                    housePickSeconds += Time.unscaledDeltaTime;
                }
            }
            else if (combat.IsFighting)
            {
                journal.combatSeconds += delta;
                SampleFrame();
            }
            else if (round.Phase == RoundPhase.Exchange)
            {
                journal.exchangeSeconds += delta;
            }
            else journal.placementSeconds += delta;
        }

        void OnEvaluated(HandResult result) => Record("hand:" + result.Category);
        void OnCombat(CombatContext context)
        {
            Record("combat:start");
            frameTimes.Clear();
            peakMemory = 0;
            peakEnemies = 0;
        }

        void OnFinished(CombatOutcome outcome, int unresolved)
        {
            Record("combat:" + outcome);
            var result = new WaveRecord(flow.RoundNumber, placement.Board, combat.LatestCombatContext);
            RecordPerf(result);
            journal.waves.Add(result);

            // 종료 알림이 먼저 와서 저장한 경우에도 마지막 전투 결과를 반영함
            if (flow.IsFinished)
            {
                Save();
            }
        }

        // 전투 중 한 프레임의 시간·메모리·적 수를 모음 (배속과 상관없는 실제 시간)
        void SampleFrame()
        {
            float frame = Time.unscaledDeltaTime;

            if (frame > 0f && frame < MaxCountedFrame)
            {
                frameTimes.Add(frame);
            }

            if (memoryRecorder.Valid)
            {
                peakMemory = Math.Max(peakMemory, memoryRecorder.LastValue);
            }

            if (combat.LatestCombatContext != null)
            {
                peakEnemies = Math.Max(peakEnemies, combat.LatestCombatContext.RemainingEnemies);
            }
        }

        void RecordPerf(WaveRecord result)
        {
            if (frameTimes.Count == 0)
            {
                return;
            }

            float total = 0f;
            int slow = 0;

            foreach (float frame in frameTimes)
            {
                total += frame;
                slow += frame > SlowFrame ? 1 : 0;
            }

            // 가장 느린 1%의 평균 프레임 시간으로 FPS를 셈
            frameTimes.Sort();
            int worst = Math.Max(1, frameTimes.Count / 100);
            float worstTotal = 0f;

            for (int i = frameTimes.Count - worst; i < frameTimes.Count; i++)
            {
                worstTotal += frameTimes[i];
            }

            result.frames = frameTimes.Count;
            result.averageFps = frameTimes.Count / total;
            result.low1Fps = worst / worstTotal;
            result.maxFrameMs = frameTimes[frameTimes.Count - 1] * 1000f;
            result.slowFrames = slow;
            result.peakMemoryMb = peakMemory / (1024f * 1024f);
            result.battery = SystemInfo.batteryLevel;
            result.enemies = peakEnemies;
        }
        void OnJokerPlaced(int index) => Record("round:joker");
        void OnPlaced(int index, PlacementResult result) => Record("board:" + result);
        void OnBoardActed(BoardAction action) => Record("board:" + action);
        void OnHousePickRequested()
        {
            // 대전 후보는 서버가 정하고 기록도 남기지 않음
            if (recorded)
            {
                houseOffer = stage.HouseOffer();
                housePickSeconds = 0f;
            }
        }

        void OnHouseCardPicked(HouseCard card)
        {
            journal.housePicks.Add(new HousePickRecord(flow.RoundNumber + 1, houseOffer, card, housePickSeconds));
            Record("rule:" + card.Id);
        }

        static string ModeName() => GameSession.IsHouseRules ? "house" : "classic";

        void OnFlow()
        {
            // 이어하기로 복원할 때 오는 첫 FlowChanged는 새 라운드가 아니라 이어서 시작한 것임
            if (flow.IsResumed && resumeRecorded == false)
            {
                resumeRecorded = true;

                // 이어하기의 모드와 카드는 Awake 뒤에 복원되므로 여기서 다시 읽음
                journal.mode = ModeName();
                if (stage.House != null)
                {
                    foreach (HouseCard card in stage.House.Picks)
                    {
                        journal.resumedHouseCards.Add(card.Id);
                    }
                }

                Record("run:resumed");
                return;
            }

            Record(flow.IsFinished ? "run:finished" : "round:start");
            if (flow.IsFinished)
            {
                Save();
            }
        }

        // action과 그 순간의 상태를 Entry 한 건으로 남김
        void Record(string action)
        {
            string hand = "";
            if (round.Phase != RoundPhase.Draw)
                foreach (Card card in round.Hand)
                {
                    hand += card + " ";
                }
            journal.entries.Add(new Entry { action = action, wave = flow.RoundNumber, seconds = elapsed,
                seed = round.LastSeed, hand = hand.Trim(), exchanges = round.UsedExchanges,
                life = stage.Stage.Life });
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Save();
            }
        }

        void OnDestroy()
        {
            round.Evaluated -= OnEvaluated;
            round.JokerPlaced -= OnJokerPlaced;
            flow.FlowChanged -= OnFlow;
            flow.HousePickRequested -= OnHousePickRequested;
            flow.HouseCardPicked -= OnHouseCardPicked;
            combat.CombatStarted -= OnCombat;
            combat.CombatFinished -= OnFinished;
            placement.Placed -= OnPlaced;
            placement.BoardActed -= OnBoardActed;
            memoryRecorder.Dispose();
            Save();
        }

        // 기록을 JSON 파일로 씀 (기록이 없으면 건너뜀, 저장 실패는 경고만 남김)
        void Save()
        {
            // 튜토리얼과 대전 판은 사람 플레이 기록과 섞이지 않게 저장하지 않음
            if (journal == null || journal.entries.Count == 0 || recorded == false)
            {
                return;
            }
#if UNITY_EDITOR
            // 시뮬레이션 판은 사람 플레이 기록과 섞이지 않게 저장하지 않음
            if (flow.IsSimulated)
            {
                return;
            }

            journal.usedDevSkip = flow.UsedDevSkip;
#endif // UNITY_EDITOR
            try
            {
                string directory = Path.Combine(Application.persistentDataPath, "RunJournals");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, fileName), JsonUtility.ToJson(journal, true));

                if (pruned == false)
                {
                    pruned = true;
                    PruneOld(directory);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("플레이 기록을 저장하지 못함: " + exception.Message);
            }
        }

        // 파일 이름이 시각 순(run-yyyyMMdd-HHmmss-fff)이라 이름순으로 앞쪽이 오래된 기록임
        static void PruneOld(string directory)
        {
            string[] files = Directory.GetFiles(directory, "run-*.json");

            if (files.Length <= KeptJournals)
            {
                return;
            }

            Array.Sort(files, StringComparer.Ordinal);

            for (int i = 0; i < files.Length - KeptJournals; i++)
            {
                File.Delete(files[i]);
            }
        }
    }
}
