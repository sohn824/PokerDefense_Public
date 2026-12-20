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
     * 첫 손패가 스트레이트 이상이거나 카드 교체나 조커 사용으로 족보가 높아지면 보드 하단에 배너를 띄움
     * 카드를 고르면 그 교체가 족보를 깨는지·노리는지·지키는지 한 줄로 알림 (어느 카드를 바꿀지는 골라 주지 않음)
     * 소환될 유닛이 보드에서 합쳐지거나 ★3·조합으로 이어지면 안내 문구에 꼬리표를 붙임
     * 카드를 고르지 않았을 때는 같은 패널에 보드 기준 다음 조합 목표를 보여 주고, 누르면 조합표를 엶
     */
    public sealed class RoundScreen : MonoBehaviour
    {
        // 족보 배너 표시 시간과 사라지기 시작하는 시점 (초)
        const float RankUpSeconds = 1.4f;
        const float RankUpFadeStart = 1.0f;
        // 손패를 가리지 않도록 배너 위치를 보드 하단에 고정함
        static readonly Vector2 RankUpBannerPosition = new Vector2(0f, -16f);
        static readonly Vector2 RankUpBannerSize = new Vector2(720f, 128f);
        static readonly Color RankUpPlateColor = new Color(0.04f, 0.06f, 0.09f, 0.88f);
        static readonly Color RankUpColor = new Color(.79f, 1f, .9f);

        // 스트레이트 이상인 경우 배너 이미지를 불러오지 못했을 때 쓰는 글자색
        static readonly Color RankUpStrongColor = new Color(1f, 0.84f, 0.28f);

        // 하우스 룰 시작 배너 표시 시간과 사라지기 시작하는 시점 (초)
        const float RuleBannerSeconds = 3.2f;
        const float RuleBannerFadeStart = 2.6f;
        // 족보 배너와 겹치지 않도록 보드 가운데에 띄움
        static readonly Vector2 RuleBannerPosition = new Vector2(0f, 420f);
        static readonly Vector2 RuleBannerSize = new Vector2(900f, 230f);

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

        // 화면에 표시된 족보 (카드를 바꾸거나 조커를 넣은 뒤 새 족보와 비교할 때 사용)
        HandCategory shownCategory;

        // 족보 배너의 배경과 장식, 영문 족보명
        RectTransform rankUpBanner;
        CanvasGroup rankUpGroup;
        TextMeshProUGUI rankUpLabel;

        HandCelebration celebration;
        bool celebrating;
        RawImage bannerArt;
        Texture2D royalTexture;
        Texture2D rarePlates;
        Texture2D emeraldTexture;
        Image bannerBackground;
        // 배너 연출 경과 시간 (초). 게임 배속의 영향을 받지 않으며 일시 정지 중에는 멈춤
        float rankUpElapsed = -1f;


        // 배너 연출이 끝나면 복원할 족보명의 글자색
        Color categoryColor;

        // 하우스 룰 시작 배너 (새 규칙이 붙는 웨이브의 교체 단계에 한 번 띄움)
        CanvasGroup ruleBanner;
        TextMeshProUGUI ruleLabel;
        // 배너 경과 시간 (초, 꺼져 있으면 -1)과 마지막으로 배너를 띄운 웨이브
        float ruleElapsed = -1f;
        int ruleBannerWave;

        // 튜토리얼이 누를 곳을 가리키고 그 밖의 입력을 막을 때 씀
        public IReadOnlyList<CardView> Cards => cardViews;
        public Button ExchangeButton => exchangeButton;
        public Button ConfirmButton => confirmButton;
        public Button JokerButton => jokerButton;

        void Awake()
        {
            categoryColor = categoryLabel.color;
            BuildRankUpBanner();
            BuildRuleBanner();
            var layer = new GameObject("HandCelebration", typeof(RectTransform), typeof(HandCelebration));
            celebration = layer.GetComponent<HandCelebration>();
            celebration.raycastTarget = false;
            var rect = celebration.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            layer.SetActive(false);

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
            StopRuleBanner();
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

                ShowRuleBannerIfNew();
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

            // 첫 손패는 스트레이트 이상일 때만, 이후에는 족보가 높아졌을 때만 배너를 표시함
            HandCategory before = shownCategory;
            StopRankUp();
            HandResult preview = controller.PreviewHand();
            shownCategory = preview.Category;

            bool improved = exchanged && HandRarity.RankOf(shownCategory) > HandRarity.RankOf(before);
            bool rare = HandRarity.RankOf(shownCategory) >= HandRarity.RankOf(HandCategory.Straight);
            if (!controller.IsRestoring && phase == RoundPhase.Exchange && (improved || (newHand && rare)))
            {
                PlayRankUp(shownCategory);
                if (rare)
                {
                    celebrating = true;
                    celebration.Begin(cardViews, shownHand, preview);
                    AudioManager.Instance?.PlayHandCelebration(shownCategory);
                }
            }

            Refresh();
        }

        // 배너가 떠 있어도 카드를 선택할 수 있도록 배경과 글자가 클릭을 받지 않게 설정함
        void BuildRankUpBanner()
        {
            GameObject banner = new GameObject("RankUpBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            rankUpBanner = (RectTransform)banner.transform;
            rankUpBanner.SetParent(transform, false);
            rankUpBanner.anchorMin = new Vector2(0.5f, 0.5f);
            rankUpBanner.anchorMax = new Vector2(0.5f, 0.5f);
            rankUpBanner.anchoredPosition = RankUpBannerPosition;
            rankUpBanner.sizeDelta = RankUpBannerSize;

            var ornament = new GameObject("BannerArt", typeof(RectTransform), typeof(RawImage));
            bannerArt = ornament.GetComponent<RawImage>();
            bannerArt.raycastTarget = false;
            bannerArt.rectTransform.SetParent(rankUpBanner, false);
            ornament.SetActive(false);

            bannerBackground = banner.GetComponent<Image>();
            bannerBackground.color = RankUpPlateColor;
            bannerBackground.raycastTarget = false;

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

        // 족보에 맞는 배너 장식과 글자색을 선택하고 연출을 시작함
        void PlayRankUp(HandCategory after)
        {
            bool strong = HandRarity.RankOf(after) >= HandRarity.RankOf(HandCategory.Straight);
            bool crowned = after == HandCategory.RoyalStraightFlush || after == HandCategory.FiveOfAKind;
            bool sapphire = after == HandCategory.StraightFlush || after == HandCategory.BackStraightFlush;
            if (crowned)
            {
                if (royalTexture == null) royalTexture = Resources.Load<Texture2D>("HandFX/Royal");
                bannerArt.texture = royalTexture;
                bannerArt.uvRect = new Rect(0f, 0f, 1f, 1f);
                bannerArt.rectTransform.sizeDelta = new Vector2(930f, 310f);
                bannerArt.rectTransform.anchoredPosition = new Vector2(0f, 29f);
            }
            else if (strong)
            {
                // 한 이미지에 담긴 두 장식 중 위쪽은 금장, 아래쪽은 푸른 날개 장식으로 사용함
                if (rarePlates == null) rarePlates = Resources.Load<Texture2D>("HandFX/RarePlates");
                bannerArt.texture = rarePlates;
                bannerArt.uvRect = new Rect(0f, sapphire ? 0f : .5f, 1f, .5f);
                float width = sapphire ? 920f : after == HandCategory.FourOfAKind ? 880f : 820f;
                bannerArt.rectTransform.sizeDelta = new Vector2(width, width * .25f);
                bannerArt.rectTransform.anchoredPosition = Vector2.zero;
            }
            else
            {
                if (emeraldTexture == null) emeraldTexture = Resources.Load<Texture2D>("HandFX/Emerald");
                bannerArt.texture = emeraldTexture;
                bannerArt.uvRect = new Rect(0f, 0f, 1f, 1f);
                bannerArt.rectTransform.sizeDelta = new Vector2(700f, 233f);
                bannerArt.rectTransform.anchoredPosition = Vector2.zero;
            }
            bool decorated = bannerArt.texture != null;
            bannerArt.rectTransform.localScale = Vector3.one;
            bannerArt.gameObject.SetActive(decorated);
            bannerBackground.enabled = !decorated;
            rankUpBanner.anchoredPosition = RankUpBannerPosition;

            rankUpLabel.color = !strong ? RankUpColor : sapphire ? new Color(.78f, .95f, 1f)
                : decorated ? new Color(1f, .9f, .66f) : RankUpStrongColor;
            rankUpLabel.text = $"<size=44><cspace=4>{HandCategoryNames.BannerTitle(after)}</cspace></size>";
            rankUpBanner.SetAsLastSibling();
            rankUpBanner.gameObject.SetActive(true);
            rankUpElapsed = 0f;
            ApplyRankUp();
        }

        void Update()
        {
            if (GameSession.IsPaused)
                return;

            if (rankUpElapsed >= 0f)
            {
                rankUpElapsed += Time.unscaledDeltaTime;
                ApplyRankUp();
            }

            if (ruleElapsed >= 0f)
            {
                ruleElapsed += Time.unscaledDeltaTime;
                ApplyRuleBanner();
            }
        }

        // 족보 배너와 같은 판에 글자만 얹음, 클릭은 받지 않음
        void BuildRuleBanner()
        {
            GameObject banner = new GameObject("RuleBanner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            RectTransform rect = (RectTransform)banner.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = RuleBannerPosition;
            rect.sizeDelta = RuleBannerSize;

            Image plate = banner.GetComponent<Image>();
            plate.color = RankUpPlateColor;
            plate.raycastTarget = false;

            ruleBanner = banner.GetComponent<CanvasGroup>();
            ruleBanner.blocksRaycasts = false;
            ruleBanner.interactable = false;

            GameObject text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            RectTransform textRect = (RectTransform)text.transform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(32f, 16f);
            textRect.offsetMax = new Vector2(-32f, -16f);

            ruleLabel = text.GetComponent<TextMeshProUGUI>();
            ruleLabel.font = categoryLabel.font;
            ruleLabel.fontSharedMaterial = categoryLabel.fontSharedMaterial;
            ruleLabel.fontSize = 28f;
            ruleLabel.color = categoryColor;
            ruleLabel.alignment = TextAlignmentOptions.Center;
            ruleLabel.textWrappingMode = TextWrappingModes.Normal;
            ruleLabel.raycastTarget = false;

            banner.SetActive(false);
        }

        // 하우스 룰 판에서 새 규칙이 붙는 웨이브의 교체 단계에 들어서면 배너로 알림 (웨이브마다 한 번)
        void ShowRuleBannerIfNew()
        {
            StageContext s = stage.Stage;
            WaveDefinition wave = s.CurrentWave;

            if (GameSession.IsHouseRules == false || wave == null
                || HouseRule.StartsAt(wave.WaveNumber) == false || wave.WaveNumber == ruleBannerWave)
            {
                return;
            }

            HouseRule rule = HouseRule.ForWave(wave.WaveNumber, s.SurgeWave);
            // Act는 10웨이브씩이라 규칙 하나가 Act 하나와 같음
            int act = (wave.WaveNumber - 1) / HouseRule.WavesPerRule + 1;
            string color = rule.Raised ? UiStyle.WarningHex : UiStyle.GoldHex;

            ruleBannerWave = wave.WaveNumber;
            ruleLabel.text = $"{Loc.F("house.banner", act)}\n<size=50><color={color}>{rule.Name}</color></size>\n{rule.Description}";
            ruleBanner.transform.SetAsLastSibling();
            ruleBanner.gameObject.SetActive(true);
            ruleElapsed = 0f;
            ApplyRuleBanner();
            AudioManager.Instance?.Play(AudioManager.Sfx.HandMid);
        }

        // 짧게 나타나 머물다가 서서히 사라짐
        void ApplyRuleBanner()
        {
            if (ruleElapsed >= RuleBannerSeconds)
            {
                StopRuleBanner();
                return;
            }

            float fade = Mathf.Clamp01((ruleElapsed - RuleBannerFadeStart) / (RuleBannerSeconds - RuleBannerFadeStart));
            ruleBanner.alpha = Mathf.Clamp01(ruleElapsed / .15f) * (1f - fade);
        }

        void StopRuleBanner()
        {
            ruleElapsed = -1f;
            ruleBanner.gameObject.SetActive(false);
        }

        // 배너 장식만 좌우로 펼치고 마지막에 배너 전체를 서서히 숨김
        void ApplyRankUp()
        {
            if (rankUpElapsed < 0f)
            {
                return;
            }

            float elapsed = rankUpElapsed;
            if (elapsed >= RankUpSeconds)
            {
                StopRankUp();
                return;
            }

            // 스트레이트 이상이면 배너가 펼쳐지는 동시에 카드도 빛남
            if (celebrating) celebration.Tick(elapsed);
            float spread = Mathf.SmoothStep(0f, 1f, elapsed / .22f);
            bannerArt.rectTransform.localScale = new Vector3(.82f + .18f * spread, 1f, 1f);
            float fade = Mathf.Clamp01((elapsed - RankUpFadeStart) / (RankUpSeconds - RankUpFadeStart));
            rankUpGroup.alpha = Mathf.Clamp01(elapsed / .1f) * (1f - fade);

            categoryLabel.color = Color.Lerp(rankUpLabel.color, categoryColor, elapsed / RankUpSeconds);
        }

        // 배너와 카드 강조 효과를 끄고 족보명의 글자색을 복원함
        void StopRankUp()
        {
            rankUpElapsed = -1f;
            celebrating = false;
            celebration.gameObject.SetActive(false);
            rankUpBanner.gameObject.SetActive(false);
            categoryLabel.color = categoryColor;
        }

        // 족보 확정 결과 표시
        void ShowResult(HandResult result)
        {
            categoryLabel.text = HandCategoryNames.Of(result.Category);

            System.Text.StringBuilder keyCards = new System.Text.StringBuilder(Loc.T("round.key_cards"));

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
            decision.Open(Loc.F("round.joker_confirm", CardText.Of(replaced), unit.DisplayName), () =>
            {
                // 창이 열린 사이 손패가 바뀌었으면 넣지 않음
                if (controller.Phase == RoundPhase.Exchange && controller.Hand[index] == replaced && controller.PlaceJoker(index))
                {
                    AudioManager.Instance?.Play(AudioManager.Sfx.JokerPromote);
                }
            }, Loc.T("round.joker_confirm_title"));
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

                // 남은 교체로는 조커 족보를 만들 수 없을 때만 조커를 넣을 자리를 고르기 전까지 깜빡임 (카드는 크기를 직접 다루므로 테두리만)
                // 교체로도 만들 수 있으면 교체를 먼저 해 볼 수 있도록 깜빡이지 않음
                GuidePulse.Set(card, jokerSlots.Contains(i) && card.Selected == false && JokerOnly(), false);
            }

            SyncFoil();

            confirmButton.interactable = exchanging;

            exchangeButton.interactable = exchanging && picked > 0 && lockedPicked == 0;
            exchangeLabel.text = lockedPicked > 0 ? Loc.T("round.exchange_locked")
                : picked > 0 ? Loc.F("round.exchange_picked", picked)
                : controller.ExchangeableCount == 0 ? Loc.T("round.exchange_none")
                : Loc.T("round.exchange_pick");
            RefreshJoker(exchanging, picked);
            RefreshPulses(exchanging, picked);

            if (exchanging == false)
            {
                controller.CancelOdds();
                confirmLabel.text = Loc.T("round.confirm");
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
            jokerLabel.text = controller.HasJoker ? Loc.T("round.joker_used")
                : ready ? Loc.F("round.joker_ready", held)
                : Loc.F("round.joker_idle", held);
        }

        // 다음에 누를 버튼을 깜빡임
        // 교체·확정은 처음 몇 Run에만 깜빡임
        // 조커는 아껴 두는 것도 전략이므로 버튼을 깜빡이지 않고 안내 문구로만 알림
        void RefreshPulses(bool exchanging, int picked)
        {
            // 튜토리얼에서는 누를 버튼을 튜토리얼이 정하므로 교체·확정·조커를 깜빡이지 않음
            bool learning = exchanging && GuideProgress.IsLearning && GameSession.IsTutorial == false;
            // 조커를 넣을 자리를 골랐으면 교체를 깜빡이지 않음
            bool jokerPicked = picked == 1 && jokerSlots.Contains(SelectedIndices()[0]);
            GuidePulse.Set(exchangeButton, learning && exchangeButton.interactable && jokerPicked == false);
            // 조커로 족보를 올릴 수 있으면 확정도 깜빡이지 않음 (조커를 쓸지는 플레이어가 정함)
            bool jokerHint = exchanging && (jokerSlots.Count > 0 || (controller.ExchangeableCount == 0 && JokerRaisesHand()));
            GuidePulse.Set(confirmButton, learning && picked == 0 && controller.ExchangeableCount == 0 && jokerHint == false);
            GuidePulse.Set(jokerButton, false);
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

        // 남은 교체로는 조커 족보를 만들 수 없는지
        // 교체를 다 썼거나, 조커를 넣을 자리가 모두 이미 교체한 카드라 다시 바꿀 수 없을 때
        bool JokerOnly()
        {
            return jokerSlots.Count > 0 && (controller.ExchangeableCount == 0 || jokerSlots.TrueForAll(controller.IsLocked));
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
            confirmLabel.text = Loc.T("round.confirm_summon");
            string summon = Loc.F("round.summon", unit.DisplayName, TagSuffix(BoardTag(preview.Category)));
            List<int> selected = SelectedIndices();
            bool jokerPicked = picked == 1 && jokerSlots.Contains(selected[0]);
            statusLabel.text = jokerPicked ? Loc.F("round.joker_press", HandCategoryNames.Of(jokerCategory))
                : lockedPicked > 0 ? Loc.T("round.locked_joker_only")
                : picked > 0 ? BoardTarget() ?? Loc.F("round.picked_exchange", picked)
                : GuideProgress.IsLearning == false ? Loc.F("round.status_free", summon, controller.ExchangeableCount)
                : JokerOnly() ? Loc.F("round.status_joker", summon)
                : controller.ExchangeableCount > 0 ? Loc.F("round.status_exchange", summon)
                : Loc.F("round.status_done", summon);

            // 교체할 수 있는 카드만 골랐을 때 그 교체의 확률을 보여줌 (고르기 전에 족보를 추천하지는 않음)
            bool showOdds = picked > 0 && picked <= HandOdds.MaxSlots && lockedPicked == 0;
            // 카드를 고르지 않았으면 확률 대신 조커 안내나 보드 기준 다음 조합 목표를 보여 줌
            // 조커 안내는 할 수 있다는 것만 알리고, 교체로도 그 족보를 만들 수 있으면 교체를 먼저 권함
            string jokerGuide = picked == 0 && jokerSlots.Count > 0
                ? Loc.F("round.joker_guide", HandCategoryNames.Of(jokerCategory), stage.Stage.Jokers)
                    + (JokerOnly() ? Loc.T("round.joker_guide_only") : Loc.T("round.joker_guide_later"))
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
                goalLabel.text = (advice ?? Loc.F("round.if_exchange", picked)) + "\n" + (ready ? HandOddsText.Summary(controller.Odds, preview.Category)
                    : controller.OddsState == HandOddsState.Failed ? Loc.T("round.odds_failed")
                    : Loc.T("round.odds_loading"));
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

            decision.Open(Loc.F("round.skip_exchange_body", controller.ExchangeableCount),
                controller.ConfirmHand, Loc.T("round.skip_exchange_title"));
        }

        void OpenOdds()
        {
            oddsScreen.Open(Loc.F("round.if_exchange", SelectedIndices().Count), BoardTag);
        }

        // category 유닛을 지금 소환하면 보드와 어떻게 이어지는지 (해당 없으면 null)
        string BoardTag(HandCategory category)
        {
            var definition = unitTable.GetDefinition(category);
            string tag = HandAdvice.BoardTag(definition, placement.Board, unitTable);
            return placement.IsGoalMaterial(definition) ? Loc.F("round.goal_material", tag).TrimEnd() : tag;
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
                : Loc.F("round.board_target", HandAdvice.WithSubject(HandCategoryNames.Of(best.Category)), HandOddsText.Percent(best.Count, best.Total), bestTag);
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
