using System.Text;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * HouseRuleScreen
     *
     * 하우스 룰 판의 카드 선택 창과 지금 적용 중인 룰 목록 창
     * 선택 창 - GameFlowController가 고를 차례를 알리면 후보 3장을 띄우고, 하나를 눌러야 닫힘
     * 목록 창 - 효과 탭과 고른 카드 탭으로 나뉨
     *           고른 카드가 있으면 보이는 "룰 N" 버튼으로 열고, 열려 있는 동안 게임을 멈춤 (전투 중에도 열 수 있음)
     */
    public sealed class HouseRuleScreen : MonoBehaviour
    {
        // 결과 화면을 닫은 연타가 카드를 고르지 않게 창이 뜬 직후의 입력을 무시하는 시간 (초)
        const float PickGuardSeconds = 0.4f;

        // 전투 중에 위쪽 버튼을 올리는 거리 (전투 중에는 적 구성 바가 사라지므로 그 자리로 올려 트랙의 적을 가리지 않음)
        const float FightingLift = 60f;

        [SerializeField] GameFlowController flow;
        [SerializeField] StageController stage;
        [SerializeField] CombatController combat;
        [SerializeField] PlacementController placement;

        [Header("선택 창")]
        [SerializeField] GameObject pickPanel;
        [SerializeField] TMP_Text pickTitle;
        [SerializeField] TMP_Text pickNote;
        [SerializeField] Button[] cards;
        [SerializeField] ArenaPanelGraphic[] cardPlates;
        [SerializeField] TMP_Text[] cardLabels;

        [Header("목록 창")]
        [SerializeField] Button openButton;
        [SerializeField] GameObject listPanel;
        [SerializeField] TMP_Text listTitle;
        [SerializeField] Button effectTab;
        [SerializeField] Button cardTab;
        [SerializeField] TMP_Text listBody;
        [SerializeField] ScrollRect listScroll;
        [SerializeField] Button closeButton;

        [Tooltip("전투 중에 함께 올릴 같은 줄의 버튼 (족보, 룰, 메뉴)")]
        [SerializeField] RectTransform[] topButtons;

        [Tooltip("목록 창이 열려 있는 동안 막을 입력")]
        [SerializeField] CanvasGroup[] inputGroups;

        TMP_Text openLabel;
        bool[] previousInput;
        float pickOpenedAt;
        // 씬에 놓인 topButtons 위치
        Vector2[] topPositions;
        // 버튼에 적힌 고른 카드 수
        int shownCount = -1;

        void Awake()
        {
            openLabel = openButton.GetComponentInChildren<TMP_Text>(true);
            topPositions = System.Array.ConvertAll(topButtons, button => button.anchoredPosition);
            closeButton.GetComponent<ButtonSkin>().StyleAction(true);

            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                cards[i].onClick.AddListener(() => Pick(index));
            }

            openButton.onClick.AddListener(OpenList);
            closeButton.onClick.AddListener(CloseList);
            effectTab.onClick.AddListener(() => ShowTab(false));
            cardTab.onClick.AddListener(() => ShowTab(true));
            flow.HousePickRequested += ShowPick;
            pickPanel.SetActive(false);
            listPanel.SetActive(false);
            openButton.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            flow.HousePickRequested -= ShowPick;
        }

        void OnDisable()
        {
            CloseList();
        }

        void Update()
        {
            int count = stage.House == null || flow.IsFinished ? 0 : stage.House.Picks.Count;

            if (count != shownCount)
            {
                shownCount = count;
                openButton.gameObject.SetActive(count > 0);
                openLabel.text = Loc.F("house.button", count);
            }

            Vector2 lift = combat.IsFighting ? new Vector2(0f, FightingLift) : Vector2.zero;
            for (int i = 0; i < topButtons.Length; i++)
            {
                topButtons[i].anchoredPosition = topPositions[i] + lift;
            }

            // 개발용 웨이브 스킵이 카드를 대신 골랐으면 창을 닫음
            if (pickPanel.activeSelf && flow.IsWaitingForHousePick == false)
            {
                pickPanel.SetActive(false);
            }
        }

        void ShowPick()
        {
            HouseRule rule = stage.House.Rule;
            HouseCard[] offer = stage.HouseOffer();

            pickTitle.text = Loc.T("house.pick_title");
            pickNote.text = Loc.T("house.pick_note");

            for (int i = 0; i < cards.Length; i++)
            {
                cardPlates[i].Configure(UiStyle.Plate, UnitRarityNames.ColorOf(HouseCardText.RarityOf(offer[i].Grade)), false);
                cardLabels[i].text = CardText(offer[i], rule);
            }

            pickOpenedAt = Time.unscaledTime;
            pickPanel.SetActive(true);
            AudioManager.Instance?.Play(AudioManager.Sfx.HandMid);
        }

        // 등급과 이름, 효과, 붉은 페널티, 이미 쌓인 값이 있으면 고른 뒤 합계
        static string CardText(HouseCard card, HouseRule rule)
        {
            UnitRarity rarity = HouseCardText.RarityOf(card.Grade);
            var text = new StringBuilder();

            text.Append($"<size=80%>{UnitRarityNames.Tag(rarity)}</size>\n<size=135%><b>{HouseCardText.Name(card.Id)}</b></size>");
            AppendEffect(text, card.Stat, HouseRule.ValueOf(rule, card), rule, HouseCardText.BuffHex);

            if (card.PenaltyStat.HasValue)
            {
                AppendEffect(text, card.PenaltyStat.Value, HouseRule.PenaltyOf(rule, card), rule, UiStyle.WarningHex);
            }

            return text.ToString();
        }

        static void AppendEffect(StringBuilder text, HouseStat stat, float amount, HouseRule rule, string color)
        {
            float now = rule == null || HouseCardText.IsInstant(stat) ? 0f : HouseCardText.Applied(stat, rule.Sum(stat));
            float total = HouseCardText.Applied(stat, HouseRule.SumAfter(rule, stat, amount));
            // 장수로 세는 값은 실제로 달라지는 만큼 적음 (인슈어런스로 0.5장씩 줄면 두 장을 골라야 1장이 줄어듦)
            bool whole = stat == HouseStat.Exchange || stat == HouseStat.Spread;
            text.Append($"\n<color={color}>{HouseCardText.Effect(stat, whole ? total - now : amount)}</color>");

            if (now != 0f)
            {
                string after = HouseCardText.Value(stat, total);
                text.Append($"\n<size=82%><color={UiStyle.MutedHex}>{Loc.F("house.now", HouseCardText.Value(stat, now), after)}</color></size>");
            }
        }

        void Pick(int index)
        {
            if (GameSession.IsPaused || Time.unscaledTime - pickOpenedAt < PickGuardSeconds)
            {
                return;
            }

            pickPanel.SetActive(false);
            flow.PickHouseCard(index);
        }

        // 다른 창이 게임을 멈춘 동안에는 열지 않음
        void OpenList()
        {
            if (listPanel.activeSelf || GameSession.IsPaused || GameSession.IsLoading)
            {
                return;
            }

            previousInput = new bool[inputGroups.Length];
            for (int i = 0; i < inputGroups.Length; i++)
            {
                previousInput[i] = inputGroups[i].interactable;
                inputGroups[i].interactable = false;
            }

            listTitle.text = Loc.T("house.list_title");
            listPanel.SetActive(true);
            ShowTab(false);
            GameSession.SetPaused(true);
        }

        // showCards - 고른 카드 탭이면 true, 효과 탭이면 false
        void ShowTab(bool showCards)
        {
            effectTab.GetComponent<ButtonSkin>().StyleTab(showCards == false);
            cardTab.GetComponent<ButtonSkin>().StyleTab(showCards);
            effectTab.GetComponentInChildren<TMP_Text>(true).text = Loc.T("house.list_total");
            cardTab.GetComponentInChildren<TMP_Text>(true).text = Loc.F("house.list_picks", stage.House.Picks.Count);
            listBody.text = showCards ? HouseListText.Cards(stage.House)
                : HouseListText.Effects(stage.House, stage.Stage, placement.Board, combat.CurrentMoment);

            // 탭을 바꿀 때마다 맨 위부터 보여줌
            listScroll.StopMovement();
            listScroll.content.anchoredPosition = Vector2.zero;
        }

        void CloseList()
        {
            if (listPanel == null || listPanel.activeSelf == false)
            {
                return;
            }

            listPanel.SetActive(false);
            for (int i = 0; i < inputGroups.Length; i++)
            {
                if (inputGroups[i] != null)
                {
                    inputGroups[i].interactable = previousInput[i];
                }
            }

            // 씬 로딩 중에는 GameSession.Load가 이미 일시정지를 풀었으므로 건드리지 않음
            if (GameSession.IsLoading == false)
            {
                GameSession.SetPaused(false);
            }
        }
    }
}
