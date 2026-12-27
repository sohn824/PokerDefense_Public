using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEngine;
using UnityEngine.Serialization;

namespace PokerDefense.UI
{
    /**
     * ActionBarController
     *
     * 지금 단계에 맞춰 행동 버튼과 안내 라벨을 켜고 끄는 클래스
     * 단계 판정은 컨트롤러(Round·Placement·Combat·GameFlow) 이벤트를 받아 하고, 보드 유닛 선택 여부만 BoardScreen에서 매 프레임 읽음
     */
    public sealed class ActionBarController : MonoBehaviour
    {
        // 화면 기준 단계 (RoundPhase와 달리 배치를 Pending 있음·없음으로 나누고 전투·결과를 따로 둠)
        enum Stage { Exchange, PlacePending, PlaceReady, Combat, Result }

        [SerializeField] RoundController round;
        [SerializeField] PlacementController placement;
        [SerializeField] CombatController combat;
        [SerializeField] GameFlowController flow;
        [SerializeField] BoardScreen board;
        [SerializeField] StageController stage;

        [Header("행동 버튼")]
        [SerializeField] GameObject confirmButton;
        [SerializeField] GameObject exchangeButton;
        [SerializeField] GameObject startCombatButton;

        // 소환 포기·퇴장 버튼 (이름은 예전 판매 기능에서 남음)
        [SerializeField] GameObject sellButton;

        // 조커 넣기 버튼 (교체 단계에서 조커가 있거나 이번 손패에 넣었을 때만)
        [SerializeField] GameObject jokerButton;

        [Header("상황 카드")]
        [SerializeField] GameObject situationCard;
        [SerializeField] GameObject handPanel;
        [SerializeField] GameObject categoryLabel;
        [SerializeField] GameObject combatLabel;
        [SerializeField] GameObject statusLabel;
        [SerializeField] GameObject pendingLabel;

        [Tooltip("유닛을 고르거나 배치 대기 유닛이 있으면 위 라벨 대신 보여주는 정보 카드")]
        [SerializeField] GameObject unitCard;

        // 직전 Apply 때의 보드 선택 여부 (바뀌었을 때만 Apply)
        bool lastSelection;

        // 이번 Run 종료를 안내 진행에 셌는지
        bool runCounted;

        void Awake()
        {
            round.PhaseChanged += OnPhase;
            round.HandChanged += OnHand;
            stage.Changed += Apply;
            placement.PendingChanged += OnPending;
            placement.Placed += OnPlaced;
            placement.BoardChanged += Apply;
            combat.CombatStarted += OnCombatStarted;
            combat.CombatFinished += OnCombatFinished;
            flow.FlowChanged += Apply;
            flow.RoundSettled += OnRoundSettled;
        }

        void Start()
        {
            Apply();
        }

        void OnDestroy()
        {
            round.PhaseChanged -= OnPhase;
            round.HandChanged -= OnHand;
            stage.Changed -= Apply;
            placement.PendingChanged -= OnPending;
            placement.Placed -= OnPlaced;
            placement.BoardChanged -= Apply;
            combat.CombatStarted -= OnCombatStarted;
            combat.CombatFinished -= OnCombatFinished;
            flow.FlowChanged -= Apply;
            flow.RoundSettled -= OnRoundSettled;
        }

        // 보드 유닛 선택은 PlacementController 이벤트를 거치지 않으므로 매 프레임 확인함
        void Update()
        {
            if (board.HasSelection != lastSelection)
            {
                Apply();
            }
        }

        void OnPhase(RoundPhase phase) => Apply();
        void OnHand(IReadOnlyList<Card> hand) => Apply();
        void OnPending(UnitInstance unit) => Apply();
        void OnPlaced(int index, PlacementResult result) => Apply();
        void OnCombatStarted(CombatContext context) => Apply();
        void OnCombatFinished(CombatOutcome outcome, int unresolved) => Apply();
        void OnRoundSettled(GameFlowController.RoundSummary summary) => Apply();

        // 지금 단계를 판정하고 버튼·라벨 노출을 거기에 맞춤
        void Apply()
        {
            lastSelection = board.HasSelection;
            Stage stage = Resolve();
            if (stage == Stage.Result && runCounted == false)
            {
                runCounted = true;
#if UNITY_EDITOR
                // 시뮬레이션 판은 사람이 끝낸 판으로 세지 않음
                if (flow.IsSimulated == false)
#endif
                {
                    // 튜토리얼과 대전 판도 세지 않음
                    if (GameSession.IsRecorded)
                    {
                        GuideProgress.FinishRun();
                    }
                }
            }
            // 유닛을 골랐으면 손패 단계·배치 완료 단계·전투 중에도 퇴장 버튼을 보여 줌 (손패 단계에서 퇴장 점수로 받은 조커를 그 손패에 쓸 수 있음)
            bool combatEdit = (stage == Stage.Exchange || stage == Stage.PlaceReady || stage == Stage.Combat) && lastSelection;

            SetActive(confirmButton, stage == Stage.Exchange);
            SetActive(exchangeButton, stage == Stage.Exchange);
            SetActive(startCombatButton, stage == Stage.PlaceReady);
            // 처음 몇 Run에는 배치를 마치면 전투 시작 버튼을 깜빡임 (라운드 결과 화면이 덮고 있으면 끔)
            // 튜토리얼에서는 누를 버튼을 튜토리얼이 정하므로, 대전에서는 준비 완료를 누른 뒤에도 버튼이 남으므로 깜빡이지 않음
            GuidePulse.Set(startCombatButton.transform, stage == Stage.PlaceReady && lastSelection == false
                                                        && flow.IsWaitingForBreak == false && GuideProgress.IsLearning
                                                        && GameSession.IsRecorded);
            // 소환 포기·퇴장 버튼은 Pending이 있거나 유닛을 골랐을 때 보여 줌
            SetActive(sellButton, placement.Pending != null || combatEdit);
            SetActive(jokerButton, stage == Stage.Exchange && (this.stage.Stage.Jokers > 0 || round.HasJoker));

            // 유닛 정보 카드가 보이는 동안에는 상황 카드의 다른 라벨을 숨김 (선택을 풀면 되돌아옴)
            bool showUnit = stage != Stage.Result && (placement.Pending != null || lastSelection);

            SetActive(handPanel, stage == Stage.Exchange);
            SetActive(situationCard, stage != Stage.Result);
            SetActive(unitCard, showUnit);
            SetActive(categoryLabel, showUnit == false && stage == Stage.Exchange);
            SetActive(statusLabel, showUnit == false && stage == Stage.Exchange);
            SetActive(pendingLabel, showUnit == false && stage == Stage.PlaceReady);
            SetActive(combatLabel, showUnit == false && (stage == Stage.Combat || stage == Stage.PlaceReady));
        }

        // 지금 화면 단계를 판정함 (Run 종료 > 전투 > 교체 > 배치 순)
        Stage Resolve()
        {
            if (flow.IsFinished)
            {
                return Stage.Result;
            }

            if (combat.IsFighting)
            {
                return Stage.Combat;
            }

            if (round.Phase == RoundPhase.Exchange)
            {
                return Stage.Exchange;
            }

            return placement.Pending != null ? Stage.PlacePending : Stage.PlaceReady;
        }

        static void SetActive(GameObject go, bool value)
        {
            if (go != null && go.activeSelf != value)
            {
                go.SetActive(value);
            }
        }
    }
}
