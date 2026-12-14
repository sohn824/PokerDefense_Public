using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * RoundScreen
     *
     * 손패 교체 단계 화면 - 손패 5장, 족보·유닛 미리보기, 조커·교체·확정 버튼
     * 조커 넣기 - 카드 1장을 고르고 조커 버튼을 누르면 확인 창에 그 자리의 결과를 보여준 뒤 넣음
     * RoundController 이벤트를 받아 갱신하고, 입력은 RoundController 메서드로만 넘김
     * 손패 크기가 상수 5라 카드 칸을 씬에 고정해 두고 생성하지 않음
     * 교체·조커로 족보가 오르면 손패 위에 족보 상승 배너를 잠깐 띄움 (배너는 Awake에서 코드로 만듦)
     * 카드를 고르면 그 교체가 족보를 깨는지·노리는지·지키는지 한 줄로 알림 (어느 카드를 바꿀지는 골라 주지 않음)
     * 소환될 유닛이 보드에서 합쳐지거나 ★3·조합으로 이어지면 안내 문구에 꼬리표를 붙임
     * 카드를 고르지 않았을 때는 같은 패널에 보드 기준 다음 조합 목표를 보여 주고, 누르면 조합표를 엶
     */
    public sealed class RoundScreen : MonoBehaviour
    {
        // 족보 상승 배너 연출용 상수
        const float RankUpSeconds = 1.4f;
        const float RankUpPopSeconds = 0.2f;
        const float RankUpFadeStart = 1.0f;
        const float RankUpPopScale = 1.25f;
        const float RankUpLabelPopScale = 1.35f;
        // 손패 카드 위에 겹쳐 띄움 (위의 안내 문구를 가리지 않게)
        static readonly Vector2 RankUpBannerPosition = new Vector2(0f, -420f);
        static readonly Vector2 RankUpBannerSize = new Vector2(720f, 128f);
        static readonly Color RankUpPlateColor = new Color(0.04f, 0.06f, 0.09f, 0.88f);
        static readonly Color RankUpColor = new Color(0.45f, 1f, 0.55f);

        // 스트레이트 이상으로 오르면 금색으로 더 크게 보여줌
        static readonly Color RankUpStrongColor = new Color(1f, 0.84f, 0.28f);
        const float RankUpStrongScale = 1.15f;

        [SerializeField] RoundController controller;

        // 고른 카드를 교체할 때의 확률 요약 (이름은 예전 목표 족보 표시 기능에서 남음)
        [SerializeField] TMP_Text goalLabel;
        [SerializeField] Button oddsButton;
        [SerializeField] HandOddsScreen oddsScreen;

        // goalLabel을 담은 패널 (이름은 예전 목표 족보 표시 기능에서 남음)
        [SerializeField] GameObject goalPanel;
        [SerializeField] HandUnitTable unitTable;
        [SerializeField] CardVisualSet cardVisuals;
        [SerializeField] CardView[] cardViews;
        [SerializeField] TMP_Text categoryLabel;
        [SerializeField] TMP_Text statusLabel;
        [SerializeField] Button exchangeButton;
        [SerializeField] TMP_Text exchangeLabel;
        [SerializeField] Button confirmButton;
        [SerializeField] TMP_Text confirmLabel;
        [SerializeField] StageController stage;
        [SerializeField] Button jokerButton;
        [SerializeField] TMP_Text jokerLabel;
        [SerializeField] BoardDecisionScreen decision;

        [Tooltip("다음 조합 목표 줄을 누르면 여는 족보표 창 (조합표 탭)")]
        [SerializeField] HandGuideScreen guide;

        // 패널에 확률 요약 대신 다음 조합 목표를 보여 주는 중인지
        bool showingGoal;

        // 조커를 넣으면 스트레이트 이상이 되는 자리와 그 족보 (Refresh마다 다시 셈, 없으면 비어 있음)
        readonly List<int> jokerSlots = new List<int>();
        HandCategory jokerCategory;

        // 족보 유닛이 지금 보드와 어떻게 이어지는지 보여줄 때 씀
        [SerializeField] PlacementController placement;

        RoundPhase phase;

        // 지금 화면에 보여 주는 손패 (교체로 바뀐 자리를 찾을 때 비교함, 처음 받기 전에는 null)
        Card[] shownHand;

        // 새 손패를 받는 중인지 (이때 바뀐 카드는 교체가 아니라 Burn 연출을 하지 않음)
        bool dealing;

        // 지금 화면의 손패 족보 (교체·조커 전후를 비교해 족보 상승을 찾음)
        HandCategory shownCategory;

        // 족보 상승 배너 (판·문구)
        RectTransform rankUpBanner;
        CanvasGroup rankUpGroup;
        TextMeshProUGUI rankUpLabel;

        // 족보 상승 연출을 시작한 Time.time (재생 중이 아니면 -1)
        float rankUpStartedAt = -1f;

        // 이번 족보 상승 배너의 최대 배율 (스트레이트 이상이면 더 큼)
        float rankUpScale = 1f;

        // 족보 이름 글자의 원래 색 (족보 상승 때 잠깐 바꿨다가 되돌림)
        Color categoryColor;

        // 튜토리얼이 누를 곳을 가리키고 그 밖의 입력을 막을 때 씀
        public IReadOnlyList<CardView> Cards => cardViews;
        public Button ExchangeButton => exchangeButton;
        public Button ConfirmButton => confirmButton;
        public Button JokerButton => jokerButton;

        void Awake()
        {
            categoryColor = categoryLabel.color;
            BuildRankUpBanner();

            for (int i = 0; i < cardViews.Length; i++)
            {
                cardViews[i].Bind(cardVisuals);
                cardViews[i].Clicked += OnCardClicked;
            }

            exchangeButton.onClick.AddListener(OnExchange);
            jokerButton.onClick.AddListener(OnJoker);
            oddsButton.onClick.AddListener(OnSummaryClicked);
            confirmButton.onClick.AddListener(OnConfirm);

            controller.PhaseChanged += ShowPhase;
            controller.HandChanged += ShowHand;
            controller.Evaluated += ShowResult;
            controller.OddsChanged += Refresh;
            stage.Changed += Refresh;
            placement.GoalChanged += Refresh;
        }

        void OnDisable()
        {
            controller.CancelOdds();
            goalPanel.SetActive(false);
            StopRankUp();
        }

        void OnEnable()
        {
            if (controller.Phase == RoundPhase.Exchange)
            {
                phase = controller.Phase;
                Refresh();
            }
        }

        void OnDestroy()
        {
            controller.PhaseChanged -= ShowPhase;
            controller.HandChanged -= ShowHand;
            controller.Evaluated -= ShowResult;
            controller.OddsChanged -= Refresh;
            stage.Changed -= Refresh;
            placement.GoalChanged -= Refresh;
        }

        // 페이즈 전환 반영 - 새 교체 단계에서 결과 문구를 비우고 딜 사운드 재생
        void ShowPhase(RoundPhase newPhase)
        {
            phase = newPhase;

            if (phase == RoundPhase.Exchange)
            {
                categoryLabel.text = string.Empty;

                // 새 손패가 깔릴 때 딜 사운드를 한 번 재생
                AudioManager.Instance?.Play(AudioManager.Sfx.CardDeal);

                // 바로 이어서 오는 ShowHand는 새 손패라 Burn 연출을 하지 않음
                dealing = true;
            }
            else
            {
                // 손패를 확정하면 족보 상승 배너는 소환 컷인과 겹치지 않게 바로 닫음
                StopRankUp();
            }

            Refresh();
        }

        // 손패 5장을 새로 표시하고 고른 카드를 모두 풂 (카드 상태는 이어서 부르는 Refresh가 다시 맞춤)
        // 새 손패는 자리 순서대로 뒤집히는 딜 연출, 교체로 바뀐 자리는 Burn 연출
        void ShowHand(IReadOnlyList<Card> hand)
        {
            // 같은 라운드 안에서 바뀐 자리만 교체로 보고 Burn 연출 (이어하기 복원은 제외)
            bool exchanged = shownHand != null && dealing == false && controller.IsRestoring == false;
            bool newHand = dealing;
            dealing = false;

            if (shownHand == null)
            {
                shownHand = new Card[cardViews.Length];
            }

            for (int i = 0; i < cardViews.Length; i++)
            {
                cardViews[i].Show(hand[i]);
                cardViews[i].SetState(CardView.CardState.Normal);

                if (exchanged && hand[i] != shownHand[i])
                {
                    cardViews[i].PlayBurn();
                }
                else if (newHand)
                {
                    cardViews[i].PlayDeal(i);
                }

                shownHand[i] = hand[i];
            }

            // 교체·조커 전후 족보를 비교해 올랐으면 족보 상승 연출
            HandCategory before = shownCategory;
            shownCategory = controller.PreviewHand().Category;

            if (exchanged && HandRarity.RankOf(shownCategory) > HandRarity.RankOf(before))
            {
                PlayRankUp(before, shownCategory);
            }

            Refresh();
        }

        // 족보 상승 배너를 만듦 (어두운 판 위에 두 줄 문구, 누르기를 막지 않음)
        void BuildRankUpBanner()
        {
            GameObject banner = new GameObject("RankUpBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            rankUpBanner = (RectTransform)banner.transform;
            rankUpBanner.SetParent(transform, false);
            rankUpBanner.anchorMin = new Vector2(0.5f, 0.5f);
            rankUpBanner.anchorMax = new Vector2(0.5f, 0.5f);
            rankUpBanner.anchoredPosition = RankUpBannerPosition;
            rankUpBanner.sizeDelta = RankUpBannerSize;

            Image plate = banner.GetComponent<Image>();
            plate.color = RankUpPlateColor;
            plate.raycastTarget = false;

            rankUpGroup = banner.GetComponent<CanvasGroup>();
            rankUpGroup.blocksRaycasts = false;
            rankUpGroup.interactable = false;

            GameObject text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            RectTransform textRect = (RectTransform)text.transform;
            textRect.SetParent(rankUpBanner, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            // 글꼴은 족보 이름 글자와 같은 것을 씀
            rankUpLabel = text.GetComponent<TextMeshProUGUI>();
            rankUpLabel.font = categoryLabel.font;
            rankUpLabel.fontSharedMaterial = categoryLabel.fontSharedMaterial;
            rankUpLabel.fontSize = 34f;
            rankUpLabel.alignment = TextAlignmentOptions.Center;
            rankUpLabel.textWrappingMode = TextWrappingModes.NoWrap;
            rankUpLabel.raycastTarget = false;

            banner.SetActive(false);
        }

        // 족보 상승 배너를 띄우고 족보 이름 글자를 강조함
        void PlayRankUp(HandCategory before, HandCategory after)
        {
            bool strong = HandRarity.RankOf(after) >= HandRarity.RankOf(HandCategory.Straight);
            Color color = strong ? RankUpStrongColor : RankUpColor;
            rankUpScale = strong ? RankUpStrongScale : 1f;

            rankUpLabel.color = color;
            rankUpLabel.text = $"더 높은 족보!\n<size=52>{HandCategoryNames.Of(before)} → {HandCategoryNames.Of(after)}</size>";
            rankUpBanner.SetAsLastSibling();
            rankUpBanner.gameObject.SetActive(true);
            rankUpStartedAt = Time.time;
            ApplyRankUp();
        }

        void Update()
        {
            ApplyRankUp();
        }

        // 족보 상승 연출 진행 - 배너와 족보 이름 글자가 커졌다 돌아오고, 배너는 끝에서 흐려짐
        void ApplyRankUp()
        {
            if (rankUpStartedAt < 0f)
            {
                return;
            }

            float elapsed = Time.time - rankUpStartedAt;

            if (elapsed >= RankUpSeconds)
            {
                StopRankUp();
                return;
            }

            // 처음 RankUpPopSeconds 동안 크게 튀었다가 원래 크기로 돌아옴
            float pop = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / RankUpPopSeconds));
            float scale = rankUpScale * (1f + (RankUpPopScale - 1f) * pop);
            rankUpBanner.localScale = new Vector3(scale, scale, 1f);
            rankUpGroup.alpha = 1f - Mathf.Clamp01((elapsed - RankUpFadeStart) / (RankUpSeconds - RankUpFadeStart));

            float labelScale = 1f + (RankUpLabelPopScale - 1f) * pop;
            categoryLabel.transform.localScale = new Vector3(labelScale, labelScale, 1f);
            categoryLabel.color = Color.Lerp(rankUpLabel.color, categoryColor, elapsed / RankUpSeconds);
        }

        // 족보 상승 연출을 끝내고 배너를 숨기며 족보 이름 글자를 원래대로 되돌림
        void StopRankUp()
        {
            rankUpStartedAt = -1f;
            rankUpBanner.gameObject.SetActive(false);
            categoryLabel.transform.localScale = Vector3.one;
            categoryLabel.color = categoryColor;
        }

        // 족보 확정 결과 표시
        void ShowResult(HandResult result)
        {
            categoryLabel.text = HandCategoryNames.Of(result.Category);

            System.Text.StringBuilder keyCards = new System.Text.StringBuilder("키카드");

            for (int i = 0; i < result.KeyCards.Count; i++)
            {
                keyCards.Append(' ').Append(CardText.Of(result.KeyCards[i]));
            }

            statusLabel.text = keyCards.ToString();

        }

        void OnCardClicked(CardView card)
        {
            // 누른 카드를 교체 대상으로 고르거나 고른 것을 풂
            AudioManager.Instance?.Play(AudioManager.Sfx.CardSelect);
            card.SetState(card.Selected ? CardView.CardState.Normal : CardView.CardState.Pick);
            Refresh();
        }

        void OnExchange()
        {
            List<int> indices = SelectedIndices();

            // 고른 카드가 없거나 교체 완료한 카드가 섞여 있으면 아무것도 하지 않음
            // 같은 프레임에 두 번 눌리면 두 번째는 선택이 이미 풀려 빈 교체가 기록되기 때문
            if (indices.Count == 0 || indices.Exists(controller.IsLocked))
            {
                return;
            }

            controller.ExchangeCards(indices);
            AudioManager.Instance?.Play(AudioManager.Sfx.Exchange);
        }

        // 고른 카드 1장 자리에 조커를 넣었을 때의 족보·유닛을 확인 창에 보여주고, 확인하면 넣음
        void OnJoker()
        {
            List<int> indices = SelectedIndices();
            if (indices.Count != 1 || controller.CanPlaceJoker(indices[0]) == false)
            {
                return;
            }

            int index = indices[0];
            Card replaced = controller.Hand[index];
            HandResult preview = controller.PreviewJoker(index);
            UnitDefinition unit = unitTable.GetDefinition(preview.Category);
            decision.Open($"{CardText.Of(replaced)} 자리에 조커를 넣을까요?\n↓\n{unit.DisplayName} 소환"
                + $"\n\n조커 1장을 쓰며 되돌릴 수 없습니다.\n{CardText.Of(replaced)} 카드는 버려집니다.", () =>
            {
                // 창이 열린 사이 손패가 바뀌었으면 넣지 않음
                if (controller.Phase == RoundPhase.Exchange && controller.Hand[index] == replaced && controller.PlaceJoker(index))
                {
                    AudioManager.Instance?.Play(AudioManager.Sfx.JokerPromote);
                }
            }, "조커 넣기 확인");
        }

        // 카드 상태, 조작 가능 여부, 버튼 상태, 안내 문구를 현재 상태에 맞춤
        void Refresh()
        {
            if (isActiveAndEnabled == false)
            {
                return;
            }
            bool exchanging = phase == RoundPhase.Exchange;
            goalPanel.SetActive(exchanging);
            int picked = 0;
            // 고른 카드 중 교체해서 잠긴 카드 수 (조커로만 바꿀 수 있음)
            int lockedPicked = 0;
            bool jokerReady = stage.Stage.Jokers > 0 && controller.HasJoker == false;
            FindJokerSlots(exchanging);

            for (int i = 0; i < cardViews.Length; i++)
            {
                CardView card = cardViews[i];
                bool locked = controller.IsLocked(i);
                bool joker = controller.IsJoker(i);
                bool jokerTarget = locked && joker == false && jokerReady;

                // 교체 단계에서 잠기지 않은 카드를 누를 수 있고, 조커를 넣을 수 있으면 교체 완료한 카드도 누를 수 있음
                // 조커 자리는 CardView가 누르기를 막음
                card.SetInteractable(exchanging && (locked == false || joker || jokerTarget));

                if (joker)
                {
                    card.SetState(CardView.CardState.Joker);
                }
                else if (jokerTarget && card.Selected)
                {
                    card.SetState(CardView.CardState.JokerPick);
                    picked++;
                    lockedPicked++;
                }
                else if (locked)
                {
                    card.SetState(CardView.CardState.Locked);
                }
                else if (card.Selected)
                {
                    card.SetState(CardView.CardState.Pick);
                    picked++;
                }
                else
                {
                    card.SetState(CardView.CardState.Normal);
                }

                // 조커를 넣을 자리는 고르기 전까지 깜빡임 (카드는 크기를 직접 다루므로 테두리만)
                GuidePulse.Set(card, jokerSlots.Contains(i) && card.Selected == false, false);
            }

            SyncFoil();

            confirmButton.interactable = exchanging;

            exchangeButton.interactable = exchanging && picked > 0 && lockedPicked == 0;
            exchangeLabel.text = lockedPicked > 0 ? "교체\n<size=30>이미 바꾼 카드 포함</size>"
                : picked > 0 ? $"교체\n<size=30>고른 {picked}장 바꾸기</size>"
                : controller.ExchangeableCount == 0 ? "교체\n<size=30>교체할 카드 없음</size>"
                : "교체\n<size=30>손패에서 카드 선택</size>";
            RefreshJoker(exchanging, picked);
            RefreshPulses(exchanging, picked);

            if (exchanging == false)
            {
                controller.CancelOdds();
                confirmLabel.text = "손패 확정";
                return;
            }

            ShowPreview(picked, lockedPicked);
        }

        // 조커 버튼 - 카드를 1장만 골랐고 그 자리에 넣을 수 있을 때만 누를 수 있음
        void RefreshJoker(bool exchanging, int picked)
        {
            int held = stage.Stage.Jokers;
            bool ready = exchanging && picked == 1 && controller.CanPlaceJoker(SelectedIndices()[0]);
            jokerButton.interactable = ready;
            jokerLabel.text = controller.HasJoker ? "조커\n<size=30>이번 손패에 넣음</size>"
                : ready ? $"조커 넣기\n<size=30>보유 {held}장</size>"
                : $"조커\n<size=30><nobr>카드 1장 선택</nobr> · <nobr>보유 {held}장</nobr></size>";
        }

        // 다음에 누를 버튼을 깜빡임
        // 교체·확정은 처음 몇 Run에만, 조커는 스트레이트 이상이 되거나 교체를 다 쓴 뒤 족보가 오를 때 항상
        void RefreshPulses(bool exchanging, int picked)
        {
            // 튜토리얼에서는 누를 버튼을 튜토리얼이 정하므로 교체·확정·조커를 깜빡이지 않음
            bool learning = exchanging && GuideProgress.IsLearning && GameSession.IsTutorial == false;
            // 조커를 넣을 자리를 골랐으면 교체 대신 조커만 깜빡임
            bool jokerPicked = picked == 1 && jokerSlots.Contains(SelectedIndices()[0]);
            GuidePulse.Set(exchangeButton, learning && exchangeButton.interactable && jokerPicked == false);
            // 조커로 족보를 올릴 수 있으면 조커만 깜빡임 (확정과 함께 깜빡이면 무엇을 누를지 모호함)
            // 스트레이트 이상이 되면 교체가 남아 있어도 깜빡임
            bool jokerHint = exchanging && (jokerSlots.Count > 0 || (controller.ExchangeableCount == 0 && JokerRaisesHand()));
            GuidePulse.Set(confirmButton, learning && picked == 0 && controller.ExchangeableCount == 0 && jokerHint == false);
            GuidePulse.Set(jokerButton, jokerHint && GameSession.IsTutorial == false);
        }

        // 조커를 넣어 스트레이트 이상(지금보다 희귀한 족보)이 되는 자리를 찾음
        // 자리가 여럿이면 가장 희귀한 족보가 되는 자리만 남김
        void FindJokerSlots(bool exchanging)
        {
            jokerSlots.Clear();
            if (exchanging == false || stage.Stage.Jokers <= 0 || controller.HasJoker)
            {
                return;
            }

            int best = Mathf.Max(HandRarity.RankOf(controller.PreviewHand().Category) + 1, HandRarity.RankOf(HandCategory.Straight));
            for (int i = 0; i < cardViews.Length; i++)
            {
                if (controller.CanPlaceJoker(i) == false)
                {
                    continue;
                }
                HandCategory category = controller.PreviewJoker(i).Category;
                int rank = HandRarity.RankOf(category);
                if (rank < best)
                {
                    continue;
                }
                if (rank > best || jokerSlots.Count == 0)
                {
                    jokerSlots.Clear();
                    best = rank;
                    jokerCategory = category;
                }
                jokerSlots.Add(i);
            }
        }

        // 조커가 있고 아직 안 넣었을 때, 어느 자리에 넣어도 지금보다 희귀한 족보가 되는지
        bool JokerRaisesHand()
        {
            if (stage.Stage.Jokers <= 0 || controller.HasJoker)
            {
                return false;
            }

            int current = HandRarity.RankOf(controller.PreviewHand().Category);

            for (int i = 0; i < cardViews.Length; i++)
            {
                if (controller.CanPlaceJoker(i) && HandRarity.RankOf(controller.PreviewJoker(i).Category) > current)
                {
                    return true;
                }
            }

            return false;
        }

        // 지금 손패가 스트레이트 이상이면 그 족보를 이룬 키카드에 Foil 연출
        // 교체 단계에서만 켜고 손패가 바뀔 때마다 다시 정함 (다른 단계에서는 카드가 숨겨져 모두 끔)
        void SyncFoil()
        {
            bool strong = false;
            HandResult current = default;

            if (phase == RoundPhase.Exchange)
            {
                current = controller.PreviewHand();
                strong = HandRarity.RankOf(current.Category) >= HandRarity.RankOf(HandCategory.Straight);
            }

            for (int i = 0; i < cardViews.Length; i++)
            {
                // 이 자리의 카드가 키카드에 들어 있는지 확인
                bool isKey = false;

                for (int k = 0; strong && k < current.KeyCards.Count; k++)
                {
                    if (current.KeyCards[k] == controller.Hand[i])
                    {
                        isKey = true;
                        break;
                    }
                }

                cardViews[i].SetFoil(isKey);
            }
        }

        // 교체 단계 미리보기 - 지금 확정하면 나올 족보와 유닛, 카드를 골랐으면 그 교체의 확률 요약을 보여줌
        void ShowPreview(int picked, int lockedPicked)
        {
            HandResult preview = controller.PreviewHand();
            UnitDefinition unit = unitTable.GetDefinition(preview.Category);
            categoryLabel.text = HandCategoryNames.Of(preview.Category);
            confirmLabel.text = "손패 확정\n<size=30>유닛 소환</size>";
            string summon = unit.DisplayName + " 소환" + TagSuffix(BoardTag(preview.Category));
            List<int> selected = SelectedIndices();
            bool jokerPicked = picked == 1 && jokerSlots.Contains(selected[0]);
            statusLabel.text = jokerPicked ? $"<color=#6FD08C>조커 넣기를 누르면 {HandCategoryNames.Of(jokerCategory)}</color>"
                : lockedPicked > 0 ? "이미 바꾼 카드는 조커로만 바꿀 수 있습니다"
                : picked > 0 ? BoardTarget() ?? $"고른 {picked}장을 새 카드로 바꿉니다"
                : GuideProgress.IsLearning == false ? $"지금 확정하면 {summon} · 남은 교체 {controller.ExchangeableCount}장"
                : controller.ExchangeableCount > 0 ? $"바꿀 카드를 고르고 교체를 누르세요 · 지금 확정하면 {summon}"
                : $"교체를 다 썼습니다 · 손패 확정을 누르면 {summon}";

            // 교체할 수 있는 카드만 골랐을 때 그 교체의 확률을 보여줌 (고르기 전에 족보를 추천하지는 않음)
            bool showOdds = picked > 0 && picked <= HandOdds.MaxSlots && lockedPicked == 0;
            // 카드를 고르지 않았으면 확률 대신 조커 안내나 보드 기준 다음 조합 목표를 보여 줌
            string jokerGuide = picked == 0 && jokerSlots.Count > 0
                ? $"<color=#6FD08C>조커를 넣으면 {HandCategoryNames.Of(jokerCategory)}</color>\n깜빡이는 카드를 고른 뒤 조커를 누르세요"
                : null;
            string goal = picked == 0 && jokerGuide == null ? HandAdvice.NextGoal(placement.Board, unitTable, placement.Goal) : null;
            showingGoal = goal != null;
            goalPanel.SetActive(showOdds || showingGoal || jokerGuide != null);

            if (showOdds)
            {
                controller.RequestOdds(selected);
                bool ready = controller.OddsState == HandOddsState.Ready;
                oddsButton.interactable = ready;
                string advice = HandAdvice.Exchange(controller.Hand, selected, ready ? controller.Odds : null);
                goalLabel.text = (advice ?? $"고른 {picked}장을 바꾸면") + "\n" + (ready ? HandOddsText.Summary(controller.Odds, preview.Category)
                    : controller.OddsState == HandOddsState.Failed ? "확률을 계산하지 못했지만 교체는 할 수 있습니다."
                    : "교체 확률 계산 중...");
            }
            else
            {
                controller.CancelOdds();
                if (jokerGuide != null)
                {
                    oddsButton.interactable = false;
                    goalLabel.text = jokerGuide;
                }
                else if (showingGoal)
                {
                    oddsButton.interactable = true;
                    goalLabel.text = goal;
                }
            }
        }

        // 패널을 누르면 확률 요약일 때는 확률 창, 다음 목표일 때는 조합표를 엶
        void OnSummaryClicked()
        {
            if (showingGoal)
            {
                guide.Open(HandGuideScreen.Tab.Combinations);
                return;
            }
            OpenOdds();
        }

        // 손패 확정 버튼 - 한 번도 교체하지 않았고 족보가 트리플 이하면 확정 전에 한 번 물음
        // 낮은 족보는 남길 카드를 두고 바꿔도 족보가 내려가지 않아, 교체 없이 확정하면 거의 늘 손해임
        // 튜토리얼은 일부러 교체 없이 확정하는 단계가 있어 묻지 않음
        void OnConfirm()
        {
            HandCategory category = controller.PreviewHand().Category;
            if (controller.UsedExchanges > 0 || controller.ExchangeableCount == 0 || controller.HasJoker
                || category > HandCategory.ThreeOfAKind || GameSession.IsTutorial)
            {
                controller.ConfirmHand();
                return;
            }

            decision.Open($"남은 교체 {controller.ExchangeableCount}장으로 더 높은 족보를 노릴 수 있습니다.",
                controller.ConfirmHand, "교체하지 않고 확정할까요?");
        }

        void OpenOdds()
        {
            oddsScreen.Open($"고른 {SelectedIndices().Count}장을 바꾸면", BoardTag);
        }

        // category 유닛을 지금 소환하면 보드와 어떻게 이어지는지 (해당 없으면 null)
        string BoardTag(HandCategory category)
        {
            var definition = unitTable.GetDefinition(category);
            string tag = HandAdvice.BoardTag(definition, placement.Board, unitTable);
            return placement.IsGoalMaterial(definition) ? ("목표 재료 " + tag).TrimEnd() : tag;
        }

        static string TagSuffix(string tag)
        {
            return tag == null ? "" : $" <color=#6FD08C>({tag})</color>";
        }

        // 이번 교체로 나올 수 있는 족보 중 보드와 이어지는 것 (조합 가능 > ★3 완성 > 그 밖, 같으면 확률 높은 쪽)
        // 확률 계산이 끝나지 않았거나 이어지는 족보가 없으면 null
        string BoardTarget()
        {
            if (controller.OddsState != HandOddsState.Ready || controller.Odds == null)
            {
                return null;
            }

            HandOddsEntry best = default;
            string bestTag = null;
            foreach (HandOddsEntry entry in controller.Odds)
            {
                string tag = entry.Count > 0 ? BoardTag(entry.Category) : null;
                int weight = HandAdvice.TagWeight(tag);
                int bestWeight = HandAdvice.TagWeight(bestTag);
                if (weight > bestWeight || (weight > 0 && weight == bestWeight && entry.Count > best.Count))
                {
                    best = entry;
                    bestTag = tag;
                }
            }

            return bestTag == null ? null
                : $"{HandAdvice.WithSubject(HandCategoryNames.Of(best.Category))} 나오면({HandOddsText.Percent(best.Count, best.Total)}) <color=#6FD08C>{bestTag}</color>";
        }

        List<int> SelectedIndices()
        {
            List<int> indices = new List<int>();

            for (int i = 0; i < cardViews.Length; i++)
            {
                if (cardViews[i].Selected)
                {
                    indices.Add(i);
                }
            }

            return indices;
        }
    }
}
