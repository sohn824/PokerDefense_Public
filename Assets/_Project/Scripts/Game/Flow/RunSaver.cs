using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * RunSaver
     *
     * 진행 중인 Run을 파일에 저장하고, 이어하기를 고르면 저장한 상태로 되돌리는 객체
     * 파일 읽기·쓰기는 RunSaveStore, 값 되돌리기는 각 Controller의 Restore가 맡고 이 객체는 순서만 정함
     *
     * 저장 - Run 상태가 바뀌었다는 이벤트가 오면 표시만 해 두고 프레임 끝(LateUpdate)에 한 번 씀
     * 앱이 백그라운드로 가거나 꺼질 때는 바로 씀
     * 저장하지 않는 때 - 라운드 시작 전, ForceHand(치트)를 쓴 라운드, 자동 플레이 시뮬레이션, 튜토리얼 (시뮬레이션·튜토리얼 판은 저장 파일을 지우지도 않음)
     * 지우는 때 - Run이 끝났을 때(게임 오버·마지막 웨이브 클리어), 앱 종료가 아닌데 Game 씬을 벗어날 때(메뉴의 포기)
     * 메뉴의 "저장하고 타이틀로"(SaveAndLeave)로 나갈 때는 지우지 않음
     * 에디터에서 Play를 멈추는 것은 앱 종료로 보므로 지우지 않음
     *
     * 복원 순서 - 값을 모두 만들고 검사한 뒤 스테이지 -> 보드·배치 대기 -> 라운드 -> 진행(라운드 번호·시간)
     * 그다음 전투 중이었으면 남은 전투를 즉시 계산하고, 라운드 결과 화면이나 하우스 룰 선택 창이었으면 그다음 단계부터 시작함
     */
    public sealed class RunSaver : MonoBehaviour
    {
        [SerializeField] GameFlowController flow;
        [SerializeField] RoundController round;
        [SerializeField] PlacementController placement;
        [SerializeField] CombatController combat;
        [SerializeField] StageController stage;
        [SerializeField] HandUnitTable unitTable;

        // 저장 파일 폴더 (타이틀의 이어하기 버튼도 이 폴더를 봄)
        public static string SaveDirectory => Path.Combine(Application.persistentDataPath, "RunSave");

        RunSaveStore store;
        // 마지막 저장 뒤 Run 상태가 바뀌었는지
        bool dirty;
        // 앱이 종료되는 중인지 (종료 중에 Game 씬이 사라지는 것은 포기가 아님)
        bool quitting;
        // 메뉴의 "저장하고 타이틀로"로 나가는 중인지 (이때도 저장을 지우지 않음)
        bool leavingWithSave;
        // 이어하기에서 상태를 바꾸기 시작했는지 (이 뒤에 실패하면 반쯤 복원된 Run이 남음)
        bool restoreStarted;
        // 저장하는 판인지 (씬이 열릴 때 읽어 둠, 튜토리얼이나 대전에서 타이틀로 갈 때 GameSession 값이 먼저 바뀌므로)
        bool recorded;

        void Awake()
        {
            store = new RunSaveStore(SaveDirectory);
            recorded = GameSession.IsRecorded;

            round.HandChanged += OnHandChanged;
            round.PhaseChanged += OnPhaseChanged;
            placement.PendingChanged += OnPendingChanged;
            placement.Placed += OnPlaced;
            placement.BoardChanged += MarkDirty;
            placement.GoalChanged += MarkDirty;
            combat.CombatStarted += OnCombatStarted;
            combat.CombatFinished += OnCombatFinished;
            stage.Changed += MarkDirty;
            flow.FlowChanged += MarkDirty;
        }

        void OnDestroy()
        {
            round.HandChanged -= OnHandChanged;
            round.PhaseChanged -= OnPhaseChanged;
            placement.PendingChanged -= OnPendingChanged;
            placement.Placed -= OnPlaced;
            placement.BoardChanged -= MarkDirty;
            placement.GoalChanged -= MarkDirty;
            combat.CombatStarted -= OnCombatStarted;
            combat.CombatFinished -= OnCombatFinished;
            stage.Changed -= MarkDirty;
            flow.FlowChanged -= MarkDirty;

            // 메뉴에서 포기해 타이틀로 가면 이 Run은 다시 이을 수 없음
            if (quitting == false && leavingWithSave == false && IsSimulated == false && recorded)
            {
                store.Delete();
            }
        }

        // 메뉴의 "저장하고 타이틀로" - 지금 상태를 바로 저장한 뒤 타이틀로 감 (타이틀에서 이어하기로 이어 감)
        public void SaveAndLeave()
        {
            leavingWithSave = true;
            Write();
            GameSession.Load(GameSession.TitleScene);
        }

        // 언어를 바꿀 때 저장하고 이어하기로 다시 열 수 있는지
        // 전투 중이면 이어하기가 남은 전투를 즉시 계산하므로 막음
        public bool CanSaveAndReload => IsSimulated == false && recorded && flow.IsFinished == false
            && combat.IsFighting == false && CanSave();

        // 지금 상태를 저장하고 이어하기로 Game 씬을 다시 엶 (언어를 바꾼 뒤 모든 문구를 다시 그림)
        // 저장하지 못하면 다시 열지 않고 false를 돌려줌
        public bool SaveAndReload()
        {
            if (CanSaveAndReload == false)
            {
                return false;
            }
            try
            {
                store.Save(Capture());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("언어 변경 전 저장을 쓰지 못함: " + e.Message, this);
                return false;
            }
            dirty = false;
            leavingWithSave = true;
            GameSession.LoadContinue();
            return true;
        }

        void MarkDirty() => dirty = true;
        void OnHandChanged(IReadOnlyList<Card> hand) => dirty = true;
        void OnPhaseChanged(RoundPhase phase) => dirty = true;
        void OnPendingChanged(UnitInstance pending) => dirty = true;
        void OnPlaced(int index, PlacementResult result) => dirty = true;
        void OnCombatStarted(CombatContext context) => dirty = true;
        void OnCombatFinished(CombatOutcome outcome, int unresolved) => dirty = true;

        void LateUpdate()
        {
            if (dirty)
            {
                Write();
            }
        }

        // 모바일에서는 백그라운드로 간 뒤 그대로 종료될 수 있으므로 바로 씀
        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Write();
            }
        }

        void OnApplicationQuit()
        {
            quitting = true;
            Write();
        }

        void Write()
        {
            dirty = false;

            // 시뮬레이션, 튜토리얼, 대전 판은 사람이 저장해 둔 Run을 덮어쓰거나 지우지 않음
            if (IsSimulated || recorded == false)
            {
                return;
            }

            try
            {
                if (flow.IsFinished)
                {
                    store.Delete();
                    return;
                }

                if (CanSave() == false)
                {
                    return;
                }

                store.Save(Capture());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 백신·동기화 프로그램이 파일을 잠그면 실패할 수 있음
                // 게임은 계속하고 다음 변경 때 다시 씀 (저장하고 타이틀로 나가는 것도 막지 않게)
                Debug.LogWarning("이어하기 저장을 쓰지 못함: " + e.Message, this);
            }
        }

        bool CanSave() => round.IsReplayable;

        // 밸런스 시뮬레이터가 돌리는 판인지 (이때는 저장 파일을 건드리지 않음)
        bool IsSimulated
        {
            get
            {
#if UNITY_EDITOR
                return flow.IsSimulated;
#else
                return false;
#endif
            }
        }

        RunSaveData Capture()
        {
            StageContext context = stage.Stage;
            RunStats stats = stage.Stats;
            RunSaveData data = new RunSaveData
            {
                life = context.Life,
                jokers = context.Jokers,
                retirePoints = context.RetirePoints,
                waveIndex = context.WaveIndex,
                clearStreak = context.ClearStreak,
                hasReEntered = context.HasReEntered,
                hasRetired = context.HasRetired,
                lastHand = context.LastHand.HasValue ? (int)context.LastHand.Value + 1 : 0,
                handStreak = context.HandStreak,
                potPower = context.PotPower,
                antePower = context.AntePower,
                roundNumber = flow.RoundNumber,
                elapsedSeconds = flow.CurrentElapsedSeconds,
                houseRules = GameSession.IsHouseRules,
                inCombat = combat.IsFighting,
                waitingForBreak = flow.IsWaitingForBreak,
                waitingForHousePick = flow.IsWaitingForHousePick,
                roundSeed = round.LastSeed,
                summons = stats.Summons,
                goalResultId = placement.Goal?.result.Id,
                goalFirstId = placement.Goal?.first.Id,
                firstMythicWave = stats.FirstMythicWave,
                damageTotals = stats.CaptureDamage(),
                combinations = stats.Combinations,
                bestHand = stats.BestHand.HasValue ? (int)stats.BestHand.Value : -1,
            };
            if (stage.House != null)
            {
                data.houseSeed = stage.House.Seed;
                data.houseCards.AddRange(stage.House.Picks.Select(card => card.Id));
            }
#if UNITY_EDITOR
            data.usedDevSkip = flow.UsedDevSkip;
#endif

            foreach (RoundAction action in round.Actions)
            {
                data.roundActions.Add(RoundActionData.From(action));
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                UnitInstance unit = placement.Board[i];
                data.boardUnitIds[i] = unit == null ? string.Empty : unit.Definition.Id;
                data.boardStars[i] = unit == null ? 0 : unit.Star;
                data.summonedSlots |= unit != null && placement.Board.IsSummoned(unit) ? 1 << i : 0;
            }

            if (placement.Pending != null)
            {
                data.pendingUnitId = placement.Pending.Definition.Id;
                data.pendingStar = placement.Pending.Star;
                data.pendingCopies = placement.PendingCopies;
            }

            if (stats.BestUnit != null)
            {
                data.bestUnitId = stats.BestUnit.Definition.Id;
                data.bestUnitStar = stats.BestUnit.Star;
            }

            return data;
        }

        // 이어하기를 골랐고 쓸 수 있는 저장이 있으면 복원하고 true
        // 저장이 없거나 쓸 수 없으면 새 Run으로 시작하도록 false (쓸 수 없는 저장은 지우거나 .bad로 옮김)
        // 되돌리던 중에 실패하면 Game 씬을 다시 열고 true (이 씬에서는 라운드를 열지 않게)
        public bool TryResume()
        {
            if (GameSession.ConsumeContinueRequest() == false)
            {
                return false;
            }

            RunSaveLoadResult result;
            RunSaveData data;

            try
            {
                result = store.TryLoad(out data);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 파일이 잠겨 읽지 못했으면 새 Run으로 시작함 (깨진 저장이 아니므로 .bad로 옮기지 않음)
                Debug.LogWarning("이어하기 저장을 읽지 못해 새 Run으로 시작함: " + e.Message, this);
                return false;
            }

            if (result != RunSaveLoadResult.Loaded)
            {
                if (result == RunSaveLoadResult.Invalid)
                {
                    Debug.LogWarning("이어하기 저장을 읽을 수 없어 새 Run으로 시작함", this);
                }
                return false;
            }

            try
            {
                Apply(data);
            }
            catch (Exception e)
            {
                store.Delete();

                // 검사 단계에서 실패했으면 아무것도 바뀌지 않았으므로 이 씬에서 새 Run을 시작함
                if (restoreStarted == false)
                {
                    Debug.LogWarning("이어하기 저장이 맞지 않아 새 Run으로 시작함: " + e, this);
                    return false;
                }

                // 되돌리던 중 실패하면 일부 값만 바뀐 상태라 Game 씬을 다시 열어 깨끗한 새 Run으로 시작함
                Debug.LogWarning("이어하기 복원 중 실패해 Game 씬을 다시 열어 새 Run으로 시작함: " + e, this);
                GameSession.Load(GameSession.GameScene);
                return true;
            }

            return true;
        }

        void Apply(RunSaveData data)
        {
            // 1. 상태를 바꾸기 전에 값을 모두 만들고 검사함 (중간에 실패해 반쯤 복원된 Run이 남지 않게)
            UnitInstance[] slots = new UnitInstance[GridBoard.SlotCount];

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = FindUnit(data.boardUnitIds[i], data.boardStars[i]);
            }

            UnitInstance pending = FindUnit(data.pendingUnitId, data.pendingStar);
            UnitInstance bestUnit = FindUnit(data.bestUnitId, data.bestUnitStar);
            HandCategory? bestHand = null;

            if (data.bestHand >= 0)
            {
                if (Enum.IsDefined(typeof(HandCategory), data.bestHand) == false)
                {
                    throw new InvalidOperationException($"알 수 없는 족보: {data.bestHand}");
                }
                bestHand = (HandCategory)data.bestHand;
            }

            List<RoundAction> actions = new List<RoundAction>();

            foreach (RoundActionData action in data.roundActions)
            {
                actions.Add(action.ToAction());
            }

            HouseRun house = data.houseRules ? new HouseRun(data.houseSeed, unitTable, data.houseCards.Select(HouseCard.Of)) : null;

            if (house != null && house.Picks.Count != HouseRun.PicksDue(data.roundNumber))
            {
                throw new InvalidOperationException($"고른 하우스 룰 카드 수가 라운드와 맞지 않음: {house.Picks.Count}");
            }

            // 재현해 보고 기록이 맞지 않으면 여기서 예외 (RoundController에 넣기 전에 확인)
            RoundContext replayed = RoundContext.Replay(data.roundSeed, actions, house?.Rule?.ExchangeLimit ?? RoundContext.HandSize,
                house?.Rule?.ExchangeTurns ?? int.MaxValue);

            if (data.roundNumber < 1)
            {
                throw new InvalidOperationException($"라운드 번호가 잘못됨: {data.roundNumber}");
            }

            // 전투 중·라운드 결과 화면은 손패를 확정하고 배치 대기 유닛을 다 놓은 뒤에만 올 수 있음
            if ((data.inCombat || data.waitingForBreak) && (replayed.Phase != RoundPhase.Place || pending != null))
            {
                throw new InvalidOperationException("전투 중·결과 화면 저장인데 배치를 마치지 않은 라운드임");
            }

            // 2. 되돌림 - 여기부터 실패하면 TryResume이 씬을 다시 엶 (Restore가 보내는 이벤트에서 화면 쪽 예외가 날 수 있음)
            restoreStarted = true;
            GameSession.RestoreHouseRules(data.houseRules);
            stage.RestoreHouse(house);
            stage.Restore(data.life, data.jokers, data.waveIndex, data.summons, bestHand, bestUnit, data.combinations, data.retirePoints,
                data.clearStreak, data.hasReEntered);
            stage.Stage.RestoreHouseProgress(data.hasRetired, data.lastHand > 0 ? (HandCategory?)(data.lastHand - 1) : null, data.handStreak, data.potPower,
                data.antePower);
            placement.Restore(slots, pending, data.pendingCopies, slot => (data.summonedSlots & (1 << slot)) != 0);
            stage.Stats.RestoreHighlights(data.firstMythicWave, data.damageTotals);
            placement.RestoreGoal(data.goalResultId, data.goalFirstId);
            round.Restore(data.roundSeed, actions);
            flow.RestoreProgress(data.roundNumber, data.elapsedSeconds, data.usedDevSkip);

            // 3. 끊긴 지점에서 이어 감
            if (data.inCombat)
            {
                combat.ResolveImmediately();
            }
            else if (data.waitingForBreak || data.waitingForHousePick)
            {
                flow.ContinueAfterRestoredBreak();
            }
        }

        // id·랭크로 유닛을 다시 만듦 (id가 비어 있으면 null, 없는 id면 예외)
        UnitInstance FindUnit(string id, int star)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            UnitDefinition definition = unitTable.FindById(id);

            if (definition == null)
            {
                throw new InvalidOperationException($"저장한 유닛을 찾을 수 없음: {id}");
            }

            return UnitInstance.Restore(definition, star);
        }
    }
}
