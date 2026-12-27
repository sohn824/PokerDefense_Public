using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * BoardAction
     *
     * 플레이어가 한 보드 조작의 종류 (PlacementController.BoardActed의 인자)
     * Placed·BoardChanged·PendingChanged는 보드가 어떻게 바뀌었는지만 알려서, 어떤 조작이었는지는 이 값으로 구분함
     * RunJournal이 행동 기록에 씀
     */
    public enum BoardAction
    {
        // 유닛을 빈 칸으로 옮김
        Moved,

        // 두 유닛의 자리를 맞바꿈
        Swapped,

        // 보드의 유닛을 퇴장시킴
        Retired,

        // Pending을 놓지 않고 버림 (소환 포기)
        Discarded,
    }

    /**
     * PlacementController
     *
     * 족보에 맞는 유닛을 Pending(배치 대기)으로 소환하고, 보드 조작을 실행해 결과를 이벤트로 알리는 객체
     * 보드 조작은 모두 여기를 거침 (전투 중에도 Place라 합치기·이종 조합 모두 허용함)
     *
     * 1. 족보 확정 -> 그 족보의 ★1 유닛을 Pending에 둠
     * 2. Pending 처리 - 배치·머지(TryPlace), 교체(TryReplacePending), 포기(TryDiscardPending)
     * Pending이 비어야 전투를 시작할 수 있음
     * 3. 배치 후 조정 - 머지(TryMergeSlots), 이동(TryMoveSlot), 교환(TrySwapSlots), 퇴장(TryRetireSlot)
     * 4. 이종 조합(TryCombineSlots) - 준비 상태와 확인 창의 재료를 재검사한 뒤 결과 유닛으로 바꿈
     */
    public sealed class PlacementController : MonoBehaviour
    {
        [SerializeField] RoundController round;
        [SerializeField] StageController stage;
        [SerializeField] HandUnitTable unitTable;
        [SerializeField] CombatController combat;
        [SerializeField] GameFlowController flow;

        // 이 Run의 보드 (라운드가 바뀌어도 유지됨)
        readonly GridBoard board = new GridBoard();

        // Pending이 바뀔 때 발생 (인자: 새 배치 대기 유닛, 배치를 마치거나 교체·포기해서 비면 null, 2기를 소환한 웨이브면 같은 유닛이 한 번 더 옴)
        // 구독 - BoardScreen, ActionBarController
        public event Action<UnitInstance> PendingChanged;

        // 슬롯에 유닛이 놓이거나 랭크가 오를 때 발생 (인자: 바뀐 슬롯 인덱스, 배치 결과)
        // 이종 조합은 목적지 인덱스와 Combined를 알림 (출발지는 이때 이미 비어 있음)
        // 구독 - BoardScreen, ActionBarController, RunJournal, RunSaver, SummonCutIn
        public event Action<int, PlacementResult> Placed;

        // 유닛 수나 랭크는 그대로이고 자리만 바뀌거나 유닛이 빠질 때 발생 (이동·자리 교환·퇴장)
        // 구독 - BoardScreen, ActionBarController
        public event Action BoardChanged;

        // 이동·자리 교환·퇴장·소환 포기가 성공했을 때 발생 (인자: 조작 종류)
        // 구독 - RunJournal
        public event Action<BoardAction> BoardActed;

        // 보드 조작이 성공할 때마다 발생 (인자: 조작 종류, 고른 칸, 목적지 칸), 다른 이벤트보다 나중에 보냄
        // 구독 - MatchDirector (서버에 보냄)
        public event Action<MatchActionType, int, int> Acted;

        public GridBoard Board => board;

        // 족보 -> 유닛 표와 조합 레시피 (튜토리얼이 선물 유닛을 찾을 때 씀)
        public HandUnitTable UnitTable => unitTable;
        public HandUnitTable.Combination Goal { get; private set; }
        public event Action GoalChanged;

        public bool IsGoalMaterial(UnitDefinition unit) =>
            Goal != null && unit != null && (Goal.first == unit || Goal.second == unit);

        public void SetGoal(HandUnitTable.Combination recipe)
        {
            if (Goal == recipe)
                return;
            Goal = recipe;
            GoalChanged?.Invoke();
        }

        // 결과 id와 첫 재료 id로 목표 레시피를 찾음 (첫 재료가 비었거나 맞는 레시피가 없으면 결과가 같은 첫 레시피)
        public void RestoreGoal(string id, string firstId = null)
        {
            HandUnitTable.Combination fallback = null;
            if (!string.IsNullOrEmpty(id))
                foreach (var recipe in unitTable.Combinations)
                    if (recipe.result != null && recipe.result.Id == id)
                    {
                        if (recipe.first != null && recipe.first.Id == firstId)
                        {
                            SetGoal(recipe);
                            return;
                        }
                        fallback ??= recipe;
                    }
            SetGoal(fallback);
        }

        void RecordAcquisition(UnitInstance unit)
        {
            if (unit.Definition.Rarity == UnitRarity.Mythic)
                stage.Stats.RecordMythic(stage.Stage.WaveIndex + 1);
            if (Goal != null && Goal.result == unit.Definition) SetGoal(null);
        }

        // 배치를 기다리는 소환 유닛 (없으면 null)
        public UnitInstance Pending { get; private set; }

        // Pending을 처리한 뒤 이어서 나올 같은 유닛 수 (런 잇 트와이스)
        public int PendingCopies { get; private set; }

        // Pending을 처리한 뒤의 배치 대기 유닛 (남은 유닛이 없으면 null)
        UnitInstance NextPending()
        {
            if (PendingCopies == 0)
            {
                return null;
            }

            PendingCopies--;
            return UnitInstance.Restore(Pending.Definition, Pending.Star);
        }

        void Awake()
        {
            round.Evaluated += OnEvaluated;
            round.PhaseChanged += OnPhaseChanged;
            stage.Board = board;
            stage.PromotionPicked += PromoteRandom;
        }

        // 새 손패를 받으면 직전 손패로 소환한 유닛 표시를 지움
        void OnPhaseChanged(RoundPhase phase)
        {
            if (phase == RoundPhase.Exchange)
            {
                board.ClearSummoned();
            }
        }

        // 딜러스 초이스 - 보드의 무작위 유닛 count기의 랭크를 1씩 올림
        // 이어하기로 다시 뽑을 수 없게 판 시드와 고른 횟수로 유닛을 정함
        void PromoteRandom(int count)
        {
            var random = new System.Random(unchecked(stage.House.Seed * 31 + stage.House.Picks.Count));

            for (int i = 0; i < count; i++)
            {
                List<int> slots = board.PromotableSlots();
                if (slots.Count == 0)
                {
                    return;
                }

                int index = slots[random.Next(slots.Count)];
                board.PromoteAt(index);
                stage.Stats.RecordUnit(board[index], unitTable);
                Placed?.Invoke(index, PlacementResult.Merged);
            }
        }

        // 족보 확정 시 호출 - ★1 유닛(더블 업 웨이브면 ★2)을 Pending에 두고 PendingChanged로 알림
        // 소환 수(RunStats)는 여기가 아니라 Pending을 실제로 놓을 때 셈, 소환을 포기한 유닛은 세지 않기 위함
        void OnEvaluated(HandResult result)
        {
            Pending = new UnitInstance(unitTable.GetDefinition(result.Category));
            if (Pending.HasStars && stage.House?.Rule?.IsDoubleUp(stage.Stage.WaveIndex + 1) == true)
            {
                Pending = Pending.Promoted();
            }
            PendingCopies = stage.House?.Rule?.IsSummonTwice(stage.Stage.WaveIndex + 1) == true ? 1 : 0;
            PendingChanged?.Invoke(Pending);
        }

        // 이어하기 - 빈 보드에 저장한 유닛들을 놓고 배치 대기 유닛을 되돌림 (호출부는 RunSaver)
        // slots - 칸 번호 순서의 유닛 (빈 칸은 null), 보드가 비어 있지 않으면 예외
        // pendingCopies - Pending 뒤에 이어서 나올 같은 유닛 수
        // isSummoned - 칸마다 이번 손패로 소환한 유닛이 있는지
        public void Restore(UnitInstance[] slots, UnitInstance pending, int pendingCopies = 0, Func<int, bool> isSummoned = null)
        {
            if (slots == null || slots.Length != GridBoard.SlotCount)
            {
                throw new ArgumentException($"보드 칸 수는 {GridBoard.SlotCount}이어야 함", nameof(slots));
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null)
                {
                    throw new InvalidOperationException("빈 보드에만 복원할 수 있음");
                }
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (slots[i] != null)
                {
                    board.TryPlace(i, slots[i]);
                    if (isSummoned != null && isSummoned(i))
                    {
                        board.MarkSummoned(i);
                    }
                }
            }

            Pending = pending;
            PendingCopies = pending == null ? 0 : pendingCopies;
            BoardChanged?.Invoke();
            PendingChanged?.Invoke(Pending);
        }

        // 대전 - 보드를 slots로 되돌리고 배치 대기 유닛을 없앰 (호출부는 MatchDirector)
        public void Rewind(UnitInstance[] slots)
        {
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                board.ClearAt(i);
            }

            Restore(slots, null);
        }

        // Pending을 index 슬롯에 배치하거나 머지
        // Pending이 없거나, 그 칸에 합칠 수 없는 유닛(다른 종류·다른 랭크·★3)이 있으면 실패
        public bool TryPlace(int index)
        {
            if (Pending == null)
            {
                return false;
            }

            PlacementResult result = board.TryPlace(index, Pending);

            if (result == PlacementResult.Rejected)
            {
                return false;
            }

            Pending = NextPending();
            board.MarkSummoned(index);
            stage.Stats.RecordSummon(board[index], unitTable);
            RecordAcquisition(board[index]);
            Placed?.Invoke(index, result);
            PendingChanged?.Invoke(Pending);
            Acted?.Invoke(MatchActionType.Place, index, 0);
            return true;
        }

        // from 유닛을 to 유닛에 합침 (from은 빈 칸, to는 랭크 + 1)
        // 같은 슬롯이거나, 빈 칸이 섞였거나, 두 유닛의 종류·랭크가 다르거나 ★3이면 실패
        public bool TryMergeSlots(int from, int to)
        {
            if (board.TryMergeSlots(from, to) == PlacementResult.Rejected)
            {
                return false;
            }

            stage.Stats.RecordUnit(board[to], unitTable);
            Placed?.Invoke(to, PlacementResult.Merged);
            Acted?.Invoke(MatchActionType.Merge, from, to);
            return true;
        }

        // 손패 확정 뒤 두 칸의 레시피를 찾음 (배치 대기 유닛이 있거나 전투 중이어도 찾음)
        // 결과 화면 대기·Run 종료·조건 불일치는 null (일시정지·로딩은 실행할 때 검사함)
        public HandUnitTable.Combination CombinationFor(int from, int to)
        {
            if (from == to || from < 0 || from >= GridBoard.SlotCount || to < 0 || to >= GridBoard.SlotCount
                || round.Phase != RoundPhase.Place
                || flow == null || flow.IsWaitingForBreak || flow.IsFinished)
                return null;
            return unitTable.FindCombination(board[from], board[to]);
        }

        // 지금 보드의 재료로 만들 수 있는 레시피 목록 (등록 순서, 조합 표시용)
        // 손패 확정 뒤가 아니면 빈 목록 (대기 유닛이 있거나 전투 중이어도 보여줌)
        public List<HandUnitTable.Combination> ReadyCombinations()
        {
            List<HandUnitTable.Combination> ready = new List<HandUnitTable.Combination>();

            if (round.Phase != RoundPhase.Place
                || flow == null || flow.IsWaitingForBreak || flow.IsFinished)
            {
                return ready;
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                for (int j = i + 1; j < GridBoard.SlotCount; j++)
                {
                    HandUnitTable.Combination recipe = unitTable.FindCombination(board[i], board[j]);

                    if (recipe != null && ready.Contains(recipe) == false)
                    {
                        ready.Add(recipe);
                    }
                }
            }

            return ready;
        }

        // 정보 카드용 랭크 없음 안내와 재료로 쓰는 레시피 (현재 조합 가능 여부와는 무관함)
        // 둘 다 없는 유닛이면 null
        public string CombinationHint(UnitInstance unit)
        {
            string hint = unit.Definition.CombinationOnly ? Loc.T("unit.hint_combination_only")
                : unit.Definition.Special ? Loc.T("unit.hint_special") : null;
            string self = unit.HasStars ? "★3" : Loc.T("unit.this_unit");
            foreach (HandUnitTable.Combination recipe in unitTable.Combinations)
            {
                UnitDefinition other = recipe.first == unit.Definition ? recipe.second
                    : recipe.second == unit.Definition ? recipe.first : null;
                if (other != null)
                {
                    if (hint != null) hint += "\n";
                    hint += $"<size=80%>{self} + {HandUnitTable.Combination.MaterialLabel(other)} → {recipe.result.DisplayName}</size>";
                }
            }
            return hint;
        }

        // 확인 창을 열 때의 두 재료가 그대로 있으면 소비하고 to에 결과를 놓음
        // 일시정지·로딩·준비 상태·재료가 맞지 않으면 실패함
        // 조합은 손패 소환 횟수에 더하지 않고 조합 수·최고 유닛 통계와 Placed(Combined)를 갱신함
        public bool TryCombineSlots(int from, int to, UnitInstance expectedFrom, UnitInstance expectedTo)
        {
            if (GameSession.IsPaused || GameSession.IsLoading)
                return false;
            HandUnitTable.Combination recipe = CombinationFor(from, to);
            if (!board.TryCombine(from, to, expectedFrom, expectedTo, recipe))
                return false;
            stage.Stats.RecordCombination(board[to], unitTable);
            RecordAcquisition(board[to]);
            Placed?.Invoke(to, PlacementResult.Combined);
            Acted?.Invoke(MatchActionType.Combine, from, to);
            return true;
        }

        // 튜토리얼 선물 - 빈 칸 index에 unit을 놓음 (소환 수에는 세지 않음, 빈 칸이 아니면 false)
        public bool PlaceGift(int index, UnitInstance unit)
        {
            if (unit == null || board[index] != null || board.TryPlace(index, unit) != PlacementResult.Placed)
            {
                return false;
            }

            Placed?.Invoke(index, PlacementResult.Placed);
            return true;
        }

        // from 유닛을 빈 칸 to로 옮김
        // 같은 슬롯이거나, from이 빈 칸이거나, to에 유닛이 있으면 실패
        public bool TryMoveSlot(int from, int to)
        {
            if (board.TryMoveSlot(from, to) == false)
            {
                return false;
            }

            BoardChanged?.Invoke();
            BoardActed?.Invoke(BoardAction.Moved);
            Acted?.Invoke(MatchActionType.Move, from, to);
            return true;
        }

        // 유닛이 있는 두 슬롯의 자리를 맞바꿈
        // 같은 슬롯이거나 둘 중 하나가 빈 칸이면 실패
        public bool TrySwapSlots(int from, int to)
        {
            if (board.TrySwapSlots(from, to) == false)
            {
                return false;
            }

            BoardChanged?.Invoke();
            BoardActed?.Invoke(BoardAction.Swapped);
            Acted?.Invoke(MatchActionType.Swap, from, to);
            return true;
        }

        // index 유닛을 퇴장시킴 (유닛은 사라지고 돌아오지 않음)
        // 일시정지 중이거나, Pending이 있거나, 빈 칸이면 실패
        public bool TryRetireSlot(int index)
        {
            if (GameSession.IsPaused || Pending != null || board[index] == null)
            {
                return false;
            }
            UnitInstance retired = board[index];
            board.ClearAt(index);
            // 화면이 머크를 반영해 그리도록 이벤트보다 먼저 기록함
            RewardRetire(retired);
            BoardChanged?.Invoke();
            BoardActed?.Invoke(BoardAction.Retired);
            Acted?.Invoke(MatchActionType.Retire, index, 0);
            return true;
        }

        // Pending을 놓지 않고 버림 (소환 포기, 이번 라운드에는 다시 소환되지 않음)
        // 일시정지 중이거나 Pending이 없으면 실패
        public bool TryDiscardPending()
        {
            if (GameSession.IsPaused || Pending == null)
            {
                return false;
            }
            UnitInstance discarded = Pending;
            Pending = NextPending();
            RewardRetire(discarded);
            PendingChanged?.Invoke(Pending);
            BoardActed?.Invoke(BoardAction.Discarded);
            Acted?.Invoke(MatchActionType.Discard, 0, 0);
            return true;
        }

        // index 슬롯의 expected를 퇴장시키고 Pending을 그 자리에 놓음
        // expected - 확인 창을 열 때 그 슬롯에 있던 유닛 (창을 연 뒤 바뀌었으면 교체하지 않음)
        // 일시정지 중이거나, Pending이 없거나, GridBoard.TryReplace가 막으면 실패
        public bool TryReplacePending(int index, UnitInstance expected)
        {
            if (GameSession.IsPaused || Pending == null || board.TryReplace(index, expected, Pending) == false)
            {
                return false;
            }
            Pending = NextPending();
            board.MarkSummoned(index);
            stage.Stats.RecordSummon(board[index], unitTable);
            RecordAcquisition(board[index]);
            RewardRetire(expected);
            Placed?.Invoke(index, PlacementResult.Replaced);
            PendingChanged?.Invoke(Pending);
            Acted?.Invoke(MatchActionType.Replace, index, 0);
            return true;
        }

        // 퇴장 점수를 더하고, 조커를 받았으면 알림
        void RewardRetire(UnitInstance unit)
        {
            int jokers = stage.RewardRetire(unit);

            if (jokers > 0)
            {
                RetireJokerGained?.Invoke(jokers);
            }
        }

        // 퇴장 점수를 다 모아 조커를 받았을 때 발생 (인자는 받은 장수, 구독 - BoardScreen)
        public event Action<int> RetireJokerGained;

        // 퇴장·교체·소환 포기 확인 창에 쓰는 값 - 지금 퇴장 점수
        public int RetirePoints => stage.Stage.RetirePoints;

        // unit을 퇴장시킬 때 받는 점수와 조커 1장에 필요한 점수 (하우스 룰 적용)
        public int RetirePointsOf(UnitInstance unit) => stage.RetirePointsOf(unit);
        public int RetireGoal => stage.Stage.RetireGoal;

#if UNITY_EDITOR
        // 지금 DevSummon을 쓸 수 있는지 (손패 확정 뒤 전투 전, HandCheatWindow 버튼 표시용)
        public bool CanDevSummon => round.Phase == RoundPhase.Place && combat != null && combat.IsFighting == false
            && flow != null && flow.IsWaitingForBreak == false && flow.IsFinished == false;

        // DevSummon으로 대기 유닛을 바꿨을 때 발생 (구독 - SummonCutIn, 조합 컷인을 재생함)
        public event Action<UnitDefinition> DevSummoned;

        // 개발 전용 - 배치 대기 유닛을 unit으로 바꿈 (족보로 나오지 않는 조합 유닛 확인용)
        // 대기 유닛이 있으면 덮어쓰고, 이미 배치했으면 새로 대기시킴
        public void DevSummon(UnitDefinition unit)
        {
            Pending = new UnitInstance(unit);
            PendingChanged?.Invoke(Pending);
            DevSummoned?.Invoke(unit);
        }
#endif // UNITY_EDITOR
    }
}
