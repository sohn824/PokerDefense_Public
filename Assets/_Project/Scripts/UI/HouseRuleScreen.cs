using System.Linq;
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
     * 목록 창 - 고른 카드가 있으면 보이는 "룰 N" 버튼으로 열고, 열려 있는 동안 게임을 멈춤 (전투 중에도 열 수 있음)
     */
    public sealed class HouseRuleScreen : MonoBehaviour
    {
        // 결과 화면을 닫은 연타가 카드를 고르지 않게 창이 뜬 직후의 입력을 무시하는 시간 (초)
        const float PickGuardSeconds = 0.4f;

        // 전투 중에 버튼을 올리는 거리 (전투 중에는 적 구성 바가 사라지므로 그 자리로 올려 트랙의 적을 가리지 않음)
        const float FightingLift = 60f;

        // 목록 창에서 합산 효과를 보여주는 순서 (신화, 이로운 값, 페널티 순서, 즉시 받는 조커와 라이프는 이미 받아 제외)
        static readonly HouseStat[] TotalOrder =
        {
            HouseStat.WildFamily, HouseStat.FoldHp, HouseStat.BigHandRate, HouseStat.WaveJokers,
            HouseStat.DoubleTap, HouseStat.Overkill, HouseStat.DoubleUp, HouseStat.ReEntry, HouseStat.NoCommon, HouseStat.PenaltyCut,
            HouseStat.AllPower, HouseStat.PairPower, HouseStat.SetPower, HouseStat.StraightPower, HouseStat.FlushPower, HouseStat.HighCardPower,
            HouseStat.SinglePower, HouseStat.MultiPower, HouseStat.OneStarPower, HouseStat.TwoStarPower, HouseStat.MaxStarPower,
            HouseStat.BossPower, HouseStat.OpeningPower, HouseStat.ValuePower, HouseStat.RiverPower, HouseStat.LastCallPower,
            HouseStat.StandPatPower, HouseStat.BluffPower, HouseStat.HotHandPower, HouseStat.ShortStackPower, HouseStat.DeepStackPower,
            HouseStat.JokerBankPower, HouseStat.RushPower,
            HouseStat.MatePower, HouseStat.IsolatedPower, HouseStat.TripsPower, HouseStat.KindPower, HouseStat.EmptyPower,
            HouseStat.AllRate, HouseStat.StraightRate, HouseStat.StealRate, HouseStat.CornerRate, HouseStat.FlushRange, HouseStat.Spread, HouseStat.Area,
            HouseStat.TimeLimit, HouseStat.BossJokers, HouseStat.LossJokers, HouseStat.EnemyHp,
            HouseStat.StraightFlushPower, HouseStat.AllRange, HouseStat.EnemyCount, HouseStat.LifeDamage, HouseStat.Exchange,
        };

        const string BuffHex = "#6FD08C";

        [SerializeField] GameFlowController flow;
        [SerializeField] StageController stage;
        [SerializeField] CombatController combat;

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
        [SerializeField] TMP_Text listBody;
        [SerializeField] ScrollRect listScroll;
        [SerializeField] Button closeButton;

        [Tooltip("목록 창이 열려 있는 동안 막을 입력")]
        [SerializeField] CanvasGroup[] inputGroups;

        TMP_Text openLabel;
        bool[] previousInput;
        float pickOpenedAt;
        // 씬에 놓인 버튼 위치
        Vector2 openPosition;
        // 버튼에 적힌 고른 카드 수
        int shownCount = -1;

        void Awake()
        {
            openLabel = openButton.GetComponentInChildren<TMP_Text>(true);
            openPosition = ((RectTransform)openButton.transform).anchoredPosition;
            closeButton.GetComponent<ButtonSkin>().StyleAction(true);

            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                cards[i].onClick.AddListener(() => Pick(index));
            }

            openButton.onClick.AddListener(OpenList);
            closeButton.onClick.AddListener(CloseList);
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

            ((RectTransform)openButton.transform).anchoredPosition = openPosition + (combat.IsFighting ? new Vector2(0f, FightingLift) : Vector2.zero);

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
            int picked = stage.House.Picks.Count;

            pickTitle.text = Loc.T("house.pick_title");
            pickNote.text = Loc.F("house.pick_note",
                HouseCardText.Percent(HouseRule.EnemyHpBonusFor(picked)), HouseCardText.Percent(HouseRule.EnemyHpBonusFor(picked + 1)));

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
            AppendEffect(text, card.Stat, card.Value, rule, BuffHex);

            if (card.PenaltyStat.HasValue)
            {
                AppendEffect(text, card.PenaltyStat.Value, HouseRule.PenaltyOf(rule, card), rule, UiStyle.WarningHex);
            }

            return text.ToString();
        }

        static void AppendEffect(StringBuilder text, HouseStat stat, float amount, HouseRule rule, string color)
        {
            text.Append($"\n<color={color}>{HouseCardText.Effect(stat, amount)}</color>");

            // 즉시 받는 조커와 라이프는 쌓이는 값이 아니라 합계를 적지 않음
            float now = rule == null || stat == HouseStat.InstantJokers || stat == HouseStat.InstantLife ? 0f : rule.Sum(stat);
            if (now != 0f)
            {
                string after = HouseCardText.Value(stat, HouseRule.SumAfter(rule, stat, amount));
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
            listBody.text = ListText(stage.House);
            listPanel.SetActive(true);
            // 열 때마다 맨 위부터 보여줌
            listScroll.StopMovement();
            listScroll.content.anchoredPosition = Vector2.zero;
            GameSession.SetPaused(true);
        }

        // 위에는 합산 효과, 아래에는 고른 카드 이름과 장수 (한 줄에 두 종류, 높은 등급을 먼저 두고 많이 고른 순서)
        // 이름 색은 카드 등급
        static string ListText(HouseRun house)
        {
            var text = new StringBuilder($"<color={UiStyle.GoldHex}><b>{Loc.T("house.list_total")}</b></color>");
            HouseRule rule = house.Rule;

            foreach (HouseStat stat in TotalOrder)
            {
                float value = rule.Sum(stat);
                if (value != 0f)
                {
                    string color = IsGood(stat, value) ? BuffHex : UiStyle.WarningHex;
                    text.Append($"\n<color={color}>{HouseCardText.Effect(stat, value)}</color>");
                }
            }

            text.Append($"\n<color={UiStyle.WarningHex}>{Loc.F("house.list_enemy_hp", HouseCardText.Percent(rule.EnemyHpBonus))}</color>");
            text.Append($"\n\n<color={UiStyle.GoldHex}><b>{Loc.F("house.list_picks", house.Picks.Count)}</b></color>");

            int shown = 0;
            foreach (var group in house.Picks.GroupBy(card => card)
                .OrderByDescending(group => group.Key.Grade).ThenByDescending(group => group.Count()))
            {
                text.Append(shown++ % 2 == 0 ? "\n" : "<pos=52%>")
                    .Append($"<color={UnitRarityNames.HexOf(HouseCardText.RarityOf(group.Key.Grade))}>{HouseCardText.Name(group.Key.Id)}</color> x{group.Count()}");
            }

            return text.ToString();
        }

        // 적의 수와 라이프 피해는 늘면, 적의 체력은 줄면 이로움이 뒤집히는 값
        static bool IsGood(HouseStat stat, float value)
        {
            bool lowerIsBetter = stat == HouseStat.EnemyHp || stat == HouseStat.EnemyCount || stat == HouseStat.LifeDamage;
            return lowerIsBetter ? value < 0f : value > 0f;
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
