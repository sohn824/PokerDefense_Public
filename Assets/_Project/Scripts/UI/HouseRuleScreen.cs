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
     *           대전에서는 서버가 보낸 후보를 띄우고, 두 사람이 다 골라 다음 웨이브가 시작되면 닫힘
     * 목록 창 - 효과 탭과 고른 카드 탭으로 나뉨
     *           고른 카드가 있으면 보이는 "룰 N" 버튼으로 열고, 열려 있는 동안 게임을 멈춤 (전투 중에도 열 수 있음)
     *           대전에서 크게 본 상대 화면의 "룰 N" 버튼으로 열면 상대의 룰을 보여 줌
     */
    public sealed class HouseRuleScreen : MonoBehaviour
    {
        // 결과 화면을 닫은 연타가 카드를 고르지 않게 창이 뜬 직후의 입력을 무시하는 시간 (초)
        const float PickGuardSeconds = 0.4f;

        // 전투 중에 위쪽 버튼을 올리는 거리 (전투 중에는 적 구성 바가 사라지므로 그 자리로 올려 트랙의 적을 가리지 않음)
        const float FightingLift = 60f;

        // 대전에서 고를 수 없는 후보와 고르지 않은 후보의 불투명도
        const float DimmedAlpha = 0.35f;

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

        // 목록 창에 보여 주는 상대 (내 룰이면 null)
        OpponentReplay shownOpponent;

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

            openButton.onClick.AddListener(() => OpenList(null, Loc.T("house.list_title"), false));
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
            else if (pickPanel.activeSelf && GameSession.IsMatch)
            {
                RefreshMatchPick();
            }
        }

        // 대전 - 남은 시간과 상대가 골랐는지를 보여 주고, 고른 뒤에는 나머지 후보를 흐리게 함
        void RefreshMatchPick()
        {
            MatchClient client = MatchSession.Client;
            if (client.HouseOffer == null)
            {
                return;
            }

            int left = Mathf.CeilToInt((float)System.Math.Max(0, client.PickEndsAt - MatchSession.Now));
            pickNote.text = client.IsPicked ? Loc.T(client.PickedSlot == MatchHouseTurn.NoCard ? "match.pick_none" : "match.pick_waiting")
                : Loc.F("match.pick_note", left, Loc.T(client.OpponentState?.Picked == true ? "match.state_card_picked" : "match.state_card_picking"));

            for (int i = 0; i < cards.Length; i++)
            {
                bool lit = client.IsPicked ? client.PickedSlot == i : stage.CanPickHouseCard(HouseCard.All[client.HouseOffer.Cards[i]]);
                cards[i].interactable = lit && client.IsPicked == false;
                cardPlates[i].canvasRenderer.SetAlpha(lit ? 1f : DimmedAlpha);
                cardLabels[i].alpha = lit ? 1f : DimmedAlpha;
            }
        }

        void ShowPick()
        {
            HouseRule rule = stage.House.Rule;
            HouseCard[] offer = GameSession.IsMatch
                ? System.Array.ConvertAll(MatchSession.Client.HouseOffer.Cards, card => HouseCard.All[card]) : stage.HouseOffer();

            // 대전은 목록 창을 열어 둔 채로도 다음 단계로 넘어감
            CloseList();

            pickTitle.text = Loc.T("house.pick_title");
            pickNote.text = Loc.T("house.pick_note");

            for (int i = 0; i < cards.Length; i++)
            {
                cardPlates[i].Configure(UiStyle.Plate, UnitRarityNames.ColorOf(HouseCardText.RarityOf(offer[i].Grade)), false);
                cardLabels[i].text = CardText(offer[i], rule);
            }

            pickOpenedAt = Time.unscaledTime;
            pickPanel.SetActive(true);
            if (GameSession.IsMatch)
            {
                RefreshMatchPick();
            }

            AudioManager.Instance?.Play(AudioManager.Sfx.HandMid);
        }

        // 등급과 이름, 효과, 붉은 페널티(앞에 "페널티"를 붙임), 이미 쌓인 값이 있으면 고른 뒤 합계, 한 번만 고를 수 있으면 그 안내
        static string CardText(HouseCard card, HouseRule rule)
        {
            UnitRarity rarity = HouseCardText.RarityOf(card.Grade);
            var text = new StringBuilder();

            text.Append($"<size=80%>{UnitRarityNames.Tag(rarity)}</size>\n<size=135%><b>{HouseCardText.Name(card.Id)}</b></size>");
            AppendEffect(text, card.Stat, HouseRule.ValueOf(rule, card), rule, HouseCardText.BuffHex);

            if (card.PenaltyStat.HasValue)
            {
                AppendEffect(text, card.PenaltyStat.Value, HouseRule.PenaltyOf(rule, card), rule, UiStyle.WarningHex, true);
            }

            if (HouseCard.IsOnce(card, rule))
            {
                text.Append($"\n<size=85%><color={UiStyle.MutedHex}>{Loc.T("house.once")}</color></size>");
            }

            return text.ToString();
        }

        static void AppendEffect(StringBuilder text, HouseStat stat, float amount, HouseRule rule, string color, bool penalty = false)
        {
            float now = rule == null || HouseCardText.IsInstant(stat) ? 0f : HouseCardText.Applied(stat, rule.Sum(stat));
            float total = HouseCardText.Applied(stat, HouseRule.SumAfter(rule, stat, amount));
            // 인슈어런스로 실제로는 줄지 않는 페널티는 경고색을 쓰지 않음
            if (penalty && HouseCardText.IsWhole(stat) && total == now)
            {
                color = UiStyle.MutedHex;
            }
            string effect = penalty ? HouseCardText.Penalty(stat, amount, now, total)
                : HouseCardText.Effect(stat, HouseCardText.IsWhole(stat) ? total - now : amount);
            text.Append($"\n<color={color}>{effect}</color>");

            // 교체 장수는 효과 줄에 바뀌기 전과 뒤를 이미 적음
            if (now != 0f && stat != HouseStat.Exchange)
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

            if (GameSession.IsMatch)
            {
                MatchSession.Client.PickHouse(index);
                return;
            }

            pickPanel.SetActive(false);
            flow.PickHouseCard(index);
        }

        // 상대가 고른 카드부터 보여 줌
        public void OpenOpponentList(OpponentReplay opponent, string name) => OpenList(opponent, Loc.F("house.list_opponent", name), true);

        // 다른 창이 게임을 멈춘 동안에는 열지 않음
        void OpenList(OpponentReplay opponent, string title, bool showCards)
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

            shownOpponent = opponent;
            listTitle.text = title;
            listPanel.SetActive(true);
            ShowTab(showCards);
            GameSession.SetPaused(true);
        }

        // showCards - 고른 카드 탭이면 true, 효과 탭이면 false
        void ShowTab(bool showCards)
        {
            HouseRun house = shownOpponent == null ? stage.House : shownOpponent.House;
            effectTab.GetComponent<ButtonSkin>().StyleTab(showCards == false);
            cardTab.GetComponent<ButtonSkin>().StyleTab(showCards);
            effectTab.GetComponentInChildren<TMP_Text>(true).text = Loc.T("house.list_total");
            cardTab.GetComponentInChildren<TMP_Text>(true).text = Loc.F("house.list_picks", house.Picks.Count);
            listBody.text = showCards ? HouseListText.Cards(house)
                : shownOpponent == null ? HouseListText.Effects(house, stage.Stage, placement.Board, combat.CurrentMoment)
                : HouseListText.Effects(house, shownOpponent.Stage, shownOpponent.Board, shownOpponent.Combat?.Moment ?? default);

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
