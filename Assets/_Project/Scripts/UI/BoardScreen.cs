using System.Collections.Generic;
using System.Linq;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * BoardScreen
     *
     * 보드 Grid의 입력을 받아 PlacementController에 넘기고, 보드 상태를 보여주는 화면
     * 슬롯은 월드 스페이스라 UI 버튼이 아니고 Update에서 포인터 위치를 Physics2D로 직접 검사
     *
     * 슬롯 눌렀을 때 처리
     * Pending(배치 대기)이 있을 때 - 배치·합치기, 다른 유닛이 있는 칸이면 정보 보기 (빈 칸이 없을 때만 교체 확인 창)
     * 정보를 보던 유닛의 조합 짝을 누르면 조합 확인 창 (꽉 찬 보드에서 칸을 비우는 길)
     * 고른 유닛이 없을 때 - 그 유닛 선택
     * 고른 유닛이 있을 때 - 빈 칸이면 이동, 조합 가능하면 확인 창, 같은 유닛·랭크면 머지, 그 외엔 자리 교환
     *
     * 구독 - PlacementController(PendingChanged·Placed·BoardChanged), StageController.Changed, RoundController.PhaseChanged, CombatController.CombatStarted
     */
    public sealed class BoardScreen : MonoBehaviour
    {
        const int NoSelection = -1;

        [SerializeField] PlacementController placement;
        [SerializeField] RoundController round;
        [SerializeField] Camera boardCamera;
        [SerializeField] UnitSlotView[] slots;
        [SerializeField] TMP_Text pendingLabel;
        [SerializeField] Button sellButton;
        [SerializeField] TMP_Text sellLabel;
        [SerializeField] BoardDecisionScreen decision;

        [Tooltip("고른 유닛·배치 대기 유닛을 초상화와 함께 보여주는 카드")]
        [SerializeField] UnitInfoCard unitCard;

        [Tooltip("유닛의 조준 방향·반동을 얻는 CombatController")]
        [SerializeField] CombatController combat;

        [Tooltip("유닛 아트에 쓸 머티리얼 (UnitSprite.mat)\nUnitSprite.shader용")]
        [SerializeField] Material unitMaterial;

        [Tooltip("사거리 링에 쓸 머티리얼 (RangeRing.mat)\nTrackFlow.shader용")]
        [SerializeField] Material ringMaterial;

        // 사거리 링 (LineRenderer로 원을 그리고 점선 무늬는 TrackFlow 셰이더가 그림)
        const int RingSegments = 48;
        const float RingWidth = 0.08f;
        static readonly Color RingColor = new Color(1f, 0.95f, 0.6f, 0.7f);

        // ★3 승급 때 카메라를 살짝 흔드는 세기·시간
        const float ShakePromoteMax = 0.06f;
        const float ShakePromoteMaxSeconds = 0.3f;

        // 조합 표시의 레시피별 모양과 색 (같은 조합의 두 재료에 같은 모양과 색을 붙임, 색을 구분하기 어려워도 모양으로 짝을 찾음)
        static readonly string[] CombineSymbols = { "◆", "●", "▲", "■", "▼" };
        static readonly string[] CombineColors = { "#C98BFF", "#5FE3FF", "#FF9A3D", "#7DFF8A", "#FF7DB8" };

        int selected = NoSelection;

        // 배치 대기 중에 정보를 보고 있는 칸 (대기 유닛을 놓을 때까지만 씀)
        int inspected = NoSelection;

        // 배치 대기 중 포인터가 올라간 칸 (대기 유닛의 사거리를 미리 보여 줌)
        int hovered = NoSelection;

        HoldButton retireHold;

        ScreenShake shake;

        LineRenderer rangeRing;

        // ActionBarController가 퇴장 버튼 노출을 정할 때 참조
        public bool HasSelection => selected != NoSelection;

        void Awake()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].Bind(i, unitMaterial);
            }

            sellButton.onClick.AddListener(OnSell);
            retireHold = sellButton.gameObject.AddComponent<HoldButton>();
            retireHold.Build(sellLabel.transform);
            retireHold.Held += OnRetireHeld;

            BuildRangeRing();
            shake = new ScreenShake(boardCamera != null ? boardCamera.transform : null);

            // PlacementController 이벤트 구독
            placement.PendingChanged += OnPendingChanged;
            placement.Placed += OnPlaced;
            placement.BoardChanged += Refresh;
            placement.GoalChanged += Refresh;
            placement.RetireJokerGained += OnRetireJokerGained;

            // RoundController 이벤트 구독
            round.PhaseChanged += OnPhaseChanged;
            combat.CombatStarted += OnCombatStarted;

            Refresh();
        }

        // 전투가 시작되면 고른 유닛 선택을 해제함
        void OnCombatStarted(CombatContext context)
        {
            selected = NoSelection;
            Refresh();
        }

        // 전투 중에도 보드를 조작할 수 있어 유닛을 고른 채로 전투가 끝날 수 있음
        // 새 라운드 시작(StartRound)과 손패 확정(ConfirmHand) 때 선택 해제
        void OnPhaseChanged(RoundPhase phase)
        {
            selected = NoSelection;
            Refresh();
        }

        // 그리드 슬롯은 UI 버튼이 아니라 월드 스페이스라 마우스·터치를 직접 검사
        void Update()
        {
            UpdateSlotArt();
            shake.Tick();
            UpdateHover();

            if (GameSession.IsPaused || Pointer.current == null || Pointer.current.press.wasPressedThisFrame == false)
            {
                return;
            }

            // 카드 UI 위를 누른 것은 보드 클릭이 아님
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            Vector2 screenPoint = Pointer.current.position.ReadValue();
            Vector2 worldPoint = boardCamera.ScreenToWorldPoint(screenPoint);

            Collider2D hit = Physics2D.OverlapPoint(worldPoint);
            if (hit == null)
            {
                // 빈 배경을 누르면 유닛 선택 해제
                if (selected != NoSelection || inspected != NoSelection)
                {
                    selected = NoSelection;
                    inspected = NoSelection;
                    Refresh();
                }

                return;
            }

            // OverlapPoint로 찾은 오브젝트에서 UnitSlotView 컴포넌트를 가져와서 클릭 처리
            UnitSlotView slot = hit.GetComponent<UnitSlotView>();
            if (slot != null)
            {
                OnSlotClicked(slot);
            }
        }

        // Pending이 생기거나(족보 확정) 없어질 때(배치·교체·소환 포기) 호출
        // 생기면 소환 효과음을 내고, 선택을 해제한 뒤 Refresh
        void OnPendingChanged(UnitInstance pending)
        {
            if (pending != null)
            {
                AudioManager.Instance?.Play(AudioManager.Sfx.UnitSummon);
            }

            selected = NoSelection;
            inspected = NoSelection;
            Refresh();
        }

        // 슬롯 내용이 배치·교체·칸끼리 머지·이종 조합으로 바뀌었을 때 호출
        // 결과에 맞는 효과음·연출을 발생시키고, 선택을 해제한 뒤 Refresh
        void OnPlaced(int index, PlacementResult result)
        {
            if (result == PlacementResult.Placed || result == PlacementResult.Replaced || result == PlacementResult.Combined)
            {
                AudioManager.Instance?.Play(AudioManager.Sfx.UnitPlace);

                // 새 유닛이 들어온 칸에 Appear 연출
                slots[index].PlayAppear();
            }
            else if (result == PlacementResult.Merged)
            {
                UnitInstance merged = placement.Board[index];
                int star = merged != null ? merged.Star : 2;

                if (star >= 3)
                {
                    shake.Add(ShakePromoteMax, ShakePromoteMaxSeconds);
                }

                // 강해진 칸에 Sweep·승급 연출
                slots[index].PlaySweep();

                if (merged != null)
                {
                    slots[index].PlayPromote(merged);
                    AudioManager.Instance?.PlayPromoteVoice(unitCard.VisualOf(merged.Definition)?.PromoteVoices, merged.Star);
                }
            }

            // 배치 대기 중 조합하면 보던 칸이 비므로 정보 보기도 해제
            selected = NoSelection;
            inspected = NoSelection;
            Refresh();
        }

        // 유닛 아트의 방향과 반동을 매 프레임 갱신
        void UpdateSlotArt()
        {
            GridBoard board = placement.Board;
            CombatContext combatContext = combat.LatestCombatContext;
            bool fighting = combat.IsFighting;

            for (int i = 0; i < slots.Length; i++)
            {
                UnitInstance unit = board[i];

                if (unit == null)
                {
                    continue;
                }

                // 전투가 끝나면 마지막 방향은 유지하고 반동과 연격 표시만 초기화함
                if (!fighting)
                {
                    slots[i].SetAim(combatContext?.AimOf(unit) ?? AimDirection.Down, -1f, RateOf(unit, i), 0);
                    continue;
                }

                // 느리게 쏘는 유닛은 발사 직전에 쏠 쪽을 먼저 보고 총구에 빛을 모음
                if (unit.Definition.AttacksPerSecond <= UnitSlotView.ChargeMaxRate)
                {
                    float left = combatContext.SecondsToShot(unit, i, out AimDirection next);
                    float charge = left < 0f ? 0f : Mathf.Clamp01(1f - (left - combat.SecondsSinceTick) / UnitSlotView.ChargeSeconds);

                    if (charge > 0f)
                    {
                        slots[i].SetAim(next, combatContext.SecondsSinceShot(unit), RateOf(unit, i), combatContext.ShotCountOf(unit), charge);
                        continue;
                    }
                }

                // 각 슬롯(UnitSlotView)의 SetAim에
                // CombatContext에서 얻은 조준 방향과 발사 반동 정보를 넘겨줌
                slots[i].SetAim(combatContext.AimOf(unit), combatContext.SecondsSinceShot(unit),
                    RateOf(unit, i), combatContext.ShotCountOf(unit));
            }
        }

        // 그리드 슬롯을 클릭했을 때 호출
        void OnSlotClicked(UnitSlotView slot)
        {
            // 배치 대기 중인 유닛이 있으면 배치 시도
            if (placement.Pending != null)
            {
                // 정보를 보던 유닛과 조합할 수 있는 칸이면 배치보다 조합 확인 창을 먼저 엶
                if (inspected != NoSelection && placement.CombinationFor(inspected, slot.Index) is HandUnitTable.Combination pendingRecipe)
                {
                    OpenCombine(inspected, slot.Index, pendingRecipe);
                    return;
                }

                if (placement.TryPlace(slot.Index) == false)
                {
                    // 보드가 가득 차면 첫 클릭은 비교, 같은 칸을 다시 누르면 교체 확인
                    UnitInstance old = placement.Board[slot.Index];
                    UnitInstance next = placement.Pending;
                    int index = slot.Index;
                    if (old != null && (HasEmptySlot() || inspected != index))
                    {
                        Inspect(index);
                    }
                    else if (old != null)
                    {
                        decision.Open(Loc.F("board.replace_confirm", old.DisplayLabel, next.DisplayLabel, RetireRewardText(old)), () =>
                        {
                            if (placement.Pending == next) placement.TryReplacePending(index, old);
                        });
                    }
                }

                return;
            }

            // 선택한 유닛을 다시 클릭했으면 선택 해제
            if (selected == slot.Index)
            {
                selected = NoSelection;
                Refresh();
                return;
            }

            // 선택한 유닛이 없는 상태면 선택 처리
            if (selected == NoSelection)
            {
                selected = slot.Index;
                UnitInstance picked = placement.Board[selected];

                if (picked != null)
                {
                    AudioManager.Instance?.PlayClickVoice(unitCard.VisualOf(picked.Definition)?.ClickVoices);
                }

                Refresh();
                return;
            }

            // 빈 칸이면 이동, 조합 가능하면 확인 창, 머지 가능하면 머지, 그 외엔 자리 교환
            // 조합은 확인한 뒤에만 실행하며 그때 준비 상태와 두 재료를 다시 검사함
            if (placement.Board[slot.Index] == null)
            {
                placement.TryMoveSlot(selected, slot.Index);
            }
            else if (placement.CombinationFor(selected, slot.Index) is HandUnitTable.Combination recipe)
            {
                OpenCombine(selected, slot.Index, recipe);
            }
            else if (placement.Board.CanMergeSlots(selected, slot.Index))
            {
                placement.TryMergeSlots(selected, slot.Index);
            }
            else
            {
                placement.TrySwapSlots(selected, slot.Index);
            }

            // 자리 교환은 BoardChanged로 Refresh가 선택이 남은 채 먼저 돌았으므로 해제한 뒤 다시 그림
            selected = NoSelection;
            Refresh();
        }

        // 배치 대기 중에 index 유닛의 정보를 보여줌 (같은 칸을 다시 누르면 대기 유닛 정보로 돌아감)
        void Inspect(int index)
        {
            inspected = inspected == index ? NoSelection : index;

            if (inspected != NoSelection)
            {
                AudioManager.Instance?.PlayClickVoice(unitCard.VisualOf(placement.Board[index].Definition)?.ClickVoices);
            }

            Refresh();
        }

        bool HasEmptySlot()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (placement.Board[i] == null)
                {
                    return true;
                }
            }

            return false;
        }

        // index 유닛과 지금 조합할 수 있는 짝이 보드에 있는지
        bool IsCombineMaterial(int index)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (placement.CombinationFor(index, i) != null)
                {
                    return true;
                }
            }

            return false;
        }

        // from·to 두 유닛의 조합 확인 창을 엶
        void OpenCombine(int from, int to, HandUnitTable.Combination recipe)
        {
            UnitInstance a = placement.Board[from];
            UnitInstance b = placement.Board[to];
            string warning = placement.Goal != null && placement.Goal.result != recipe.result
                && (placement.IsGoalMaterial(a.Definition) || placement.IsGoalMaterial(b.Definition))
                ? Loc.F("board.goal_material_warning", placement.Goal.result.DisplayName) : "";
            decision.Open(Loc.F("board.combine_confirm", warning, a.DisplayLabel, b.DisplayLabel, recipe.result.DisplayName, recipe.result.CombinationOnly ? Loc.T("unit.grade_combination_only") : Loc.T("unit.grade_special")),
                () => placement.TryCombineSlots(from, to, a, b));
        }

        // 소환 포기 버튼 (퇴장은 길게 눌러야 해서 OnRetireHeld가 맡음)
        void OnSell()
        {
            UnitInstance pending = placement.Pending;
            if (pending != null)
            {
                decision.Open(Loc.F("board.discard_confirm", pending.DisplayLabel, RetireRewardText(pending)), () =>
                {
                    if (placement.Pending == pending) placement.TryDiscardPending();
                });
            }
        }

        // 퇴장 버튼을 끝까지 길게 눌렀을 때
        void OnRetireHeld()
        {
            if (placement.Pending == null && selected != NoSelection)
            {
                int index = selected;
                UnitInstance unit = placement.Board[index];

                if (NeedsRetireConfirm(unit) == false)
                {
                    placement.TryRetireSlot(index);
                    return;
                }

                decision.Open(Loc.F("board.retire_confirm", unit.DisplayLabel, RetireRewardText(unit)), () =>
                {
                    if (placement.Board[index] == unit) placement.TryRetireSlot(index);
                });
            }
        }

        // 다시 얻기 어려운 유닛만 퇴장 전에 확인 창을 띄움 (목표 재료, 특수·신화·조합 전용 유닛, 최고 랭크)
        bool NeedsRetireConfirm(UnitInstance unit)
        {
            return placement.IsGoalMaterial(unit.Definition) || unit.Definition.Rarity == UnitRarity.Mythic
                || unit.HasStars == false || unit.Star == UnitDefinition.MaxStar;
        }

        // 퇴장·교체·소환 포기로 받는 점수를 확인 창에 적는 문구
        string RetireRewardText(UnitInstance unit)
        {
            int now = placement.RetirePoints;
            int points = placement.RetirePointsOf(unit);
            int next = now + points;
            int goal = placement.RetireGoal;
            string warning = placement.IsGoalMaterial(unit.Definition)
                ? Loc.F("board.goal_material", placement.Goal.result.DisplayName)
                : unit.Definition.Rarity == UnitRarity.Mythic || unit.Definition.Special
                    ? Loc.T("board.rare_unit") : "";
            return warning + (next >= goal
                ? Loc.F("board.retire_joker", points)
                : Loc.F("board.retire_points", points, now, next, goal));
        }

        // 퇴장 점수로 조커를 받으면 효과음을 냄
        void OnRetireJokerGained(int jokers)
        {
            AudioManager.Instance?.Play(AudioManager.Sfx.JokerPromote);
        }

        // 슬롯·버튼 라벨·안내 문구·사거리 링을 지금 보드 상태로 다시 그림
        void Refresh()
        {
            UnitInstance pending = placement.Pending;
            GridBoard board = placement.Board;

            // 고른 칸이 비었으면 선택 상태 초기화
            if (selected != NoSelection && board[selected] == null)
            {
                selected = NoSelection;
            }

            // 퇴장할 때만 길게 누르기를 켬 (소환 포기는 그냥 누름)
            retireHold.enabled = pending == null && selected != NoSelection;

            bool hasEmpty = HasEmptySlot();
            bool learning = GuideProgress.IsLearning;
            List<HandUnitTable.Combination> ready = placement.ReadyCombinations();

            for (int i = 0; i < slots.Length; i++)
            {
                UnitInstance unit = board[i];
                AimDirection direction = unit == null ? AimDirection.Down
                    : combat.LatestCombatContext?.AimOf(unit) ?? AimDirection.Down;
                slots[i].Show(unit, direction);
                slots[i].SetGoalMark(placement.IsGoalMaterial(board[i]?.Definition));
                slots[i].SetCombineMark(CombineMarkFor(board[i], ready));
                slots[i].SetSpotMark(HasSpotEffect(i));

                if (pending != null)
                {
                    // 대기 유닛이 있으면 배치 가능한 슬롯을 하이라이트 (처음 몇 Run에는 빈 칸도 깜빡임)
                    // 정보를 보던 유닛의 조합 짝은 보라로 깜빡이고, 꽉 찬 보드에서는 교체 후보를 먼저 비교함
                    bool placeable = board.CanPlaceAt(i, pending);
                    HandUnitTable.Combination recipe = inspected != NoSelection ? placement.CombinationFor(inspected, i) : null;
                    UnitSlotView.Pulse pulse = recipe != null ? UnitSlotView.Pulse.Combine
                        : board[i] != null ? UnitSlotView.Pulse.Merge
                        : learning ? UnitSlotView.Pulse.Place : UnitSlotView.Pulse.None;
                    slots[i].SetHighlight(placeable || recipe != null || i == inspected, i == inspected, pulse);
                    slots[i].SetInteractable(true);
                    slots[i].SetActionHint(recipe != null ? Loc.F("board.hint_combine", unitCard.ShortNameOf(recipe.result))
                        : board[i] == null ? Loc.T("board.hint_place") : placeable ? Loc.T("board.hint_merge") : hasEmpty ? string.Empty
                        : i != inspected ? Loc.T("board.hint_compare") : Loc.T("board.hint_replace"));
                }
                else if (selected == NoSelection)
                {
                    // 아무것도 안 고른 상태에서는 합칠 수 있는 칸(금색)과 조합할 수 있는 칸(보라)을 깜빡임
                    // 처음 몇 Run에는 그 칸에 할 수 있는 일을 문구로도 보여 줌
                    bool hasUnit = board[i] != null;
                    bool merge = hasUnit && board.HasMergePartner(i);
                    bool combine = hasUnit && merge == false && ready.Exists(recipe => recipe.Uses(board[i]));
                    slots[i].SetHighlight(merge || combine, false, merge ? UnitSlotView.Pulse.Merge : UnitSlotView.Pulse.Combine);
                    slots[i].SetInteractable(hasUnit);
                    slots[i].SetActionHint(learning == false ? string.Empty : merge ? Loc.T("board.hint_merge") : combine ? Loc.T("board.hint_combo") : string.Empty);
                }
                else
                {
                    // 유닛을 고른 상태 - 각 칸을 누르면 무슨 일이 일어나는지 문구로 미리 보여주기
                    slots[i].SetInteractable(true);
                    UnitSlotView.Pulse pulse = board.CanMergeSlots(selected, i) ? UnitSlotView.Pulse.Merge
                        : placement.CombinationFor(selected, i) != null ? UnitSlotView.Pulse.Combine : UnitSlotView.Pulse.None;
                    slots[i].SetHighlight(true, i == selected, pulse);
                    slots[i].SetActionHint(HintFor(board, i));
                }
            }

            UpdateLabels(pending);
            UpdateRangeRing();
        }

        // 대기 유닛이나 고른 유닛을 index 칸에 두면 자리에 따른 하우스 룰 효과를 받는지 (전투 중에는 표시하지 않음)
        bool HasSpotEffect(int index)
        {
            HouseRule rule = combat?.CurrentRule;
            GridBoard board = placement.Board;
            UnitInstance unit = placement.Pending ?? (selected != NoSelection ? board[selected] : null);
            if (rule == null || unit == null || combat.IsFighting)
            {
                return false;
            }

            // 빈 칸이 남았으면 합칠 수 없는 유닛 위에는 놓을 수 없음
            if (placement.Pending != null && board[index] != null && HasEmptySlot() && board.CanPlaceAt(index, unit) == false)
            {
                return false;
            }

            // 조합하면 다른 유닛이 됨
            if (placement.Pending == null && index != selected && placement.CombinationFor(selected, index) != null)
            {
                return false;
            }

            // 옮긴 뒤의 보드로 봄 (합치면 원래 칸이 비고, 아니면 두 칸을 맞바꿈)
            UnitInstance[] after = board.Slots.ToArray();
            if (placement.Pending == null && index != selected)
            {
                after[selected] = board.CanMergeSlots(selected, index) ? null : board[index];
            }

            after[index] = unit;
            return rule.HasSpotEffect(unit.Definition, after, index);
        }

        // 이 유닛이 재료인 조합마다 그 조합의 모양과 색으로 표시를 하나씩 이어 붙임 (없으면 빈 문자열)
        static string CombineMarkFor(UnitInstance unit, List<HandUnitTable.Combination> ready)
        {
            string mark = string.Empty;

            for (int i = 0; i < ready.Count; i++)
            {
                if (ready[i].Uses(unit))
                {
                    mark += $"<color={CombineColors[i % CombineColors.Length]}>{CombineSymbols[i % CombineSymbols.Length]}</color>";
                }
            }

            return mark;
        }

        // 사거리 링용 LineRenderer를 한 번 만들어 두고, 표시할 때 점 위치만 갱신
        void BuildRangeRing()
        {
            GameObject go = new GameObject("RangeRing");
            go.transform.SetParent(transform, false);

            rangeRing = go.AddComponent<LineRenderer>();
            rangeRing.useWorldSpace = true;
            rangeRing.loop = true;
            rangeRing.positionCount = RingSegments;
            rangeRing.widthMultiplier = RingWidth;
            rangeRing.alignment = LineAlignment.View;
            rangeRing.textureMode = LineTextureMode.Stretch;
            rangeRing.sharedMaterial = ringMaterial;

            rangeRing.startColor = RingColor;
            rangeRing.endColor = RingColor;
            rangeRing.sortingOrder = 20;
            rangeRing.enabled = false;
        }

        // 배치 대기 중 포인터가 올라간 칸이 바뀌면 사거리 링을 다시 그림
        void UpdateHover()
        {
            int index = NoSelection;

            if (placement.Pending != null && Pointer.current != null && GameSession.IsPaused == false
                && (EventSystem.current == null || EventSystem.current.IsPointerOverGameObject() == false))
            {
                Vector2 worldPoint = boardCamera.ScreenToWorldPoint(Pointer.current.position.ReadValue());
                Collider2D hit = Physics2D.OverlapPoint(worldPoint);
                UnitSlotView slot = hit != null ? hit.GetComponent<UnitSlotView>() : null;
                if (slot != null)
                {
                    index = slot.Index;
                }
            }

            if (index != hovered)
            {
                hovered = index;
                UpdateRangeRing();
            }
        }

        // 고른 유닛의 사거리를 그 칸 위에 원으로 표시
        // 고른 칸이 없고 배치 대기 중이면 포인터가 올라간 칸에 대기 유닛의 사거리를 표시
        void UpdateRangeRing()
        {
            int shown = selected != NoSelection ? selected : inspected;
            UnitInstance unit = shown != NoSelection ? placement.Board[shown] : null;

            if (unit == null && hovered != NoSelection && placement.Pending != null)
            {
                shown = hovered;
                unit = placement.Pending;
            }

            if (unit == null)
            {
                rangeRing.enabled = false;
                return;
            }

            Vector3 center = slots[shown].transform.position;
            float radius = HouseRule.RangeOf(unit, combat?.CurrentRule);

            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i / (float)RingSegments * Mathf.PI * 2f;
                rangeRing.SetPosition(i, new Vector3(
                    center.x + Mathf.Cos(angle) * radius,
                    center.y + Mathf.Sin(angle) * radius,
                    center.z));
            }

            rangeRing.enabled = true;
        }

        // 고른 유닛 기준으로 슬롯 i를 누르면 일어날 일을 안내하는 문구를 반환
        string HintFor(GridBoard board, int i)
        {
            if (i == selected)
            {
                return Loc.T("board.hint_selected");
            }

            if (board[i] == null)
            {
                return Loc.T("board.hint_move");
            }

            if (board.CanMergeSlots(selected, i))
            {
                return Loc.F("board.hint_merge_to", board[selected].Star + 1);
            }

            HandUnitTable.Combination recipe = placement.CombinationFor(selected, i);
            return recipe != null ? Loc.F("board.hint_combine", unitCard.ShortNameOf(recipe.result)) : Loc.T("board.hint_swap");
        }

        float RateOf(UnitInstance unit, int slot) => combat == null ? unit.AttacksPerSecond : combat.RateOf(unit, slot);
        float SituationBonusOf(UnitInstance unit, int slot) => combat == null ? 0f : combat.SituationBonusOf(unit, slot);

        string EffectsOf(int slot) => HouseListText.UnitLine(combat?.CurrentRule, placement.Board[slot].Definition, placement.Board, slot);

        // 버튼 interactable·라벨 문구·안내 문구 갱신
        void UpdateLabels(UnitInstance pending)
        {
            if (pending != null)
            {
                sellLabel.text = Loc.T("board.discard");

                if (inspected != NoSelection && placement.Board[inspected] != null)
                {
                    if (!HasEmptySlot())
                    {
                        var old = placement.Board[inspected];
                        unitCard.ShowComparison(old, pending, combat?.LatestCombatContext?.DamageShareOf(old),
                            placement.IsGoalMaterial(old.Definition), IsCombineMaterial(inspected), combat?.CurrentRule,
                            SituationBonusOf(old, inspected), SituationBonusOf(pending, inspected), RateOf(old, inspected), RateOf(pending, inspected));
                        return;
                    }
                    string note = IsCombineMaterial(inspected) == false ? Loc.T("board.note_place")
                        : Loc.T("board.note_combine");
                    unitCard.Show(placement.Board[inspected], note, combat?.CurrentRule, SituationBonusOf(placement.Board[inspected], inspected), RateOf(placement.Board[inspected], inspected), EffectsOf(inspected));
                    return;
                }

                unitCard.Show(pending, pending.HasStars == false
                    ? placement.CombinationHint(pending)
                    : Loc.F("board.merge_place", pending.Star + 1), combat?.CurrentRule, SituationBonusOf(pending, NoSelection), RateOf(pending, NoSelection));
                return;
            }

            if (selected != NoSelection)
            {
                sellLabel.text = Loc.F("board.retire_hold", placement.RetirePointsOf(placement.Board[selected]));
                unitCard.Show(placement.Board[selected], MergeHintFor(selected), combat?.CurrentRule, SituationBonusOf(placement.Board[selected], selected), RateOf(placement.Board[selected], selected), EffectsOf(selected));
                return;
            }

            pendingLabel.text = Loc.T(GameSession.IsMatch ? "match.board_pending" : "board.pending");
        }

        // 고른 유닛이 지금 머지할 수 있는지 한 줄로 안내
        string MergeHintFor(int index)
        {
            UnitInstance unit = placement.Board[index];

            string combination = placement.CombinationHint(unit);
            if (combination != null)
                return combination;

            if (unit.CanPromote == false)
            {
                return Loc.T("board.max_star");
            }

            if (placement.Board.HasMergePartner(index))
            {
                return Loc.F("board.merge_partner", unit.Star + 1);
            }

            return Loc.F("board.merge_rule", unit.Star, unit.Star + 1);
        }
    }
}
