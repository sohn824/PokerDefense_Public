using System;
using System.Collections;
using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * CardView
     *
     * 손패 카드 한 장을 그리고, 눌리면 RoundScreen에 알리는 클래스
     * 무늬는 CardVisualSet의 스프라이트로, 숫자(rank)는 텍스트로 그림
     *
     * 상태(CardState)는 크기·높이·테두리·아래쪽 배지 문구로 구분
     * 교체한 카드는 흐리게 하지 않고 바탕만 회색으로 바꾸고 체크 표시를 붙임
     * 스트레이트 이상 족보를 이룬 카드는 바탕에 Foil 셰이더 연출
     * 교체로 바뀐 카드는 덮개를 태워 없애며 드러내는 Burn 셰이더 연출
     * 새 손패를 받으면 자리 순서대로 시차를 두고 뒤집히듯 나타남 (PlayDeal)
     */
    public sealed class CardView : MonoBehaviour
    {
        public enum CardState
        {
            // 평소
            Normal,

            // 교체하려고 고른 손패 카드
            Pick,

            // 이번 라운드에 이미 교체한 자리
            Locked,

            // 조커를 넣은 자리 (조커 테두리를 계속 표시)
            Joker,

            // 교체해서 잠긴 자리를 조커 넣을 곳으로 고른 카드
            JokerPick
        }

        static readonly Color RedSuit = new Color32(172, 19, 30, 255);
        static readonly Color BlackSuit = new Color(0.12f, 0.12f, 0.14f);
        static readonly Color JokerInk = new Color(0.45f, 0.22f, 0.72f);

        // 교체한 카드의 바탕색
        static readonly Color LockedFaceColor = new Color32(201, 204, 204, 255);

        const float PickScale = 1.015f;
        const float PickLift = 18f;

        // 새 손패 딜 연출 - 한 장이 뒤집히는 시간과 다음 장까지의 시차
        const float DealSeconds = 0.16f;
        const float DealStagger = 0.07f;

        // 교체 Burn 연출용 상수
        // BurnCoverColor - 덮개 색 (카드 바탕과 비슷한 밝은 크림색)
        const float BurnSeconds = 0.45f;
        static readonly Color BurnCoverColor = new Color(1f, 0.96f, 0.85f, 1f);
        static readonly int BurnProgressId = Shader.PropertyToID("_Progress");

        [SerializeField] TMP_Text rankLabel;
        [SerializeField] Image suitIcon;
        [SerializeField] Image selectionFrame;
        [SerializeField] Button button;

        public event Action<CardView> Clicked;

        // 교체 대상으로 골라져 있는지 (RoundScreen이 고른 자리를 모을 때 씀)
        public bool Selected => state == CardState.Pick || state == CardState.JokerPick;

        CardVisualSet visuals;
        CardState state = CardState.Normal;
        Vector3 baseScale;
        CanvasGroup group;
        Sprite goldFrame;
        Sprite jokerFrame;
        // 교체한 카드 오른쪽 위의 체크 표시
        Image lockedCheck;
        // 들어 올리기 전 높이 (가로 레이아웃이 Awake 뒤에 자리를 잡으므로 올릴 때마다 지금 높이로 다시 읽음)
        float restY;
        bool lifted;

        // 카드 바탕 이미지 (Foil 머티리얼을 씌우는 곳)
        Image face;

        // 조커는 숫자·무늬 대신 카드 중앙에 전용 문양을 표시함
        Image jokerIcon;

        ArenaPanelGraphic badgeBg;
        TMP_Text badgeText;

        // 카드 전체를 덮는 Burn 덮개 (처음 쓸 때 만듦)
        Image burnCover;
        Coroutine burnRoutine;

        // 상태(CardState)에 따른 크기 배율과, 딜 연출 중 가로 배율 (뒤집히는 모양)
        float stateScale = 1f;
        float dealFlip = 1f;
        Coroutine dealRoutine;

        void Awake()
        {
            button.onClick.AddListener(() => Clicked?.Invoke(this));
            baseScale = transform.localScale;
            face = GetComponent<Image>();

            group = GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = gameObject.AddComponent<CanvasGroup>();
            }

            button.transition = Selectable.Transition.None;
            face.type = Image.Type.Simple;
            var shadow = gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0f, -5f);
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            rankLabel.fontSize = 80f;
            goldFrame = selectionFrame.sprite;
            jokerFrame = Resources.Load<Sprite>("Ivory/JokerGlow");
            selectionFrame.type = Image.Type.Simple;
            selectionFrame.rectTransform.sizeDelta = new Vector2(20, 20);
            selectionFrame.color = Color.white;
            lockedCheck = new GameObject("Checked", typeof(RectTransform)).AddComponent<Image>();
            lockedCheck.transform.SetParent(transform, false);
            lockedCheck.sprite = Resources.Load<Sprite>("Ivory/Checked");
            lockedCheck.raycastTarget = false;
            lockedCheck.rectTransform.anchorMin = lockedCheck.rectTransform.anchorMax = Vector2.right;
            lockedCheck.rectTransform.sizeDelta = new Vector2(40, 40);
            lockedCheck.rectTransform.anchoredPosition = new Vector2(-25, 25);
            lockedCheck.enabled = false;
            BuildBadge();
        }

        // 카드 아래쪽에 상태 문구를 띄우는 작은 배지를 코드로 붙임
        void BuildBadge()
        {
            GameObject bg = new GameObject("Badge", typeof(RectTransform), typeof(CanvasRenderer));
            RectTransform bgRT = (RectTransform)bg.transform;
            bgRT.SetParent(transform, false);
            bgRT.anchorMin = new Vector2(0f, 0f);
            bgRT.anchorMax = new Vector2(1f, 0f);
            bgRT.pivot = new Vector2(0.5f, 0f);
            bgRT.anchoredPosition = new Vector2(0f, 9f);
            bgRT.sizeDelta = new Vector2(-26f, 39f);

            badgeBg = bg.AddComponent<ArenaPanelGraphic>();
            badgeBg.SetFinish(ArenaPanelGraphic.Finish.Badge);
            badgeBg.Configure(new Color32(43, 14, 25, 255), UiStyle.TitleGold, false);

            GameObject text = new GameObject("Text", typeof(RectTransform));
            RectTransform textRT = (RectTransform)text.transform;
            textRT.SetParent(bgRT, false);
            textRT.anchorMin = Vector2.zero;
            textRT.anchorMax = Vector2.one;
            textRT.offsetMin = Vector2.zero;
            textRT.offsetMax = Vector2.zero;

            badgeText = text.AddComponent<TextMeshProUGUI>();
            // 배지는 문구라 숫자 전용 글꼴이 아닌 그 폴백(Heading)으로 씀
            List<TMP_FontAsset> fallback = rankLabel.font.fallbackFontAssetTable;
            badgeText.font = fallback != null && fallback.Count > 0 ? fallback[0] : rankLabel.font;
            badgeText.fontSize = UiStyle.CaptionSize;
            badgeText.alignment = TextAlignmentOptions.Center;
            badgeText.color = UiStyle.TitleGold;
            badgeText.raycastTarget = false;

            bg.SetActive(false);
        }

        // 무늬 스프라이트를 꺼낼 CardVisualSet을 연결함 (RoundScreen.Awake가 부름)
        public void Bind(CardVisualSet set)
        {
            visuals = set;
        }

        public void Show(Card card)
        {
            bool hasJokerArt = card.IsJoker && visuals != null && visuals.Joker != null;
            if (hasJokerArt && jokerIcon == null)
            {
                BuildJokerIcon();
            }
            if (jokerIcon != null)
            {
                jokerIcon.enabled = hasJokerArt;
                if (hasJokerArt) jokerIcon.sprite = visuals.Joker;
            }

            // 일반 카드로 돌아오면 숫자·무늬를 복구하고, 조커 아트가 없으면 글자로 대체함
            rankLabel.enabled = hasJokerArt == false;
            suitIcon.enabled = card.IsJoker == false;
            if (card.IsJoker)
            {
                rankLabel.text = CardText.Of(card);
                rankLabel.color = JokerInk;
                return;
            }

            rankLabel.text = CardText.RankOf(card.Rank);

            // 무늬는 이미지에 색이 들어 있지만 숫자는 텍스트라 무늬 색(빨강·검정)에 맞춰 글자색을 바꿈
            rankLabel.color = CardText.IsRed(card.Suit) ? RedSuit : BlackSuit;
            suitIcon.sprite = visuals.SuitOf(card.Suit);
        }

        // 공통 카드 프레임 안에 문양만 얹음 (클릭·선택 테두리·Burn 덮개는 기존 흐름을 따름)
        void BuildJokerIcon()
        {
            GameObject go = new GameObject("JokerIcon", typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(0.1f, 0.1f);
            rect.anchorMax = new Vector2(0.9f, 0.9f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetSiblingIndex(suitIcon.transform.GetSiblingIndex() + 1);

            jokerIcon = go.AddComponent<Image>();
            jokerIcon.preserveAspect = true;
            jokerIcon.raycastTarget = false;
        }

        // 상태를 크기·높이·테두리·배지 문구로 반영함
        // 교체한 카드는 숫자와 무늬가 선명하도록 흐리게 하지 않고 바탕만 어둡게 함
        public void SetState(CardState next)
        {
            state = next;

            bool up = next == CardState.Pick || next == CardState.JokerPick;
            bool locked = next == CardState.Locked;

            stateScale = up ? PickScale : 1f;
            ApplyScale();
            RectTransform rect = (RectTransform)transform;
            if (lifted == false)
            {
                restY = rect.anchoredPosition.y;
            }
            lifted = up;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, restY + (up ? PickLift : 0f));
            rankLabel.rectTransform.anchoredPosition = new Vector2(0, up ? 53 : 42);
            suitIcon.rectTransform.anchoredPosition = new Vector2(0, up ? -29 : -44);
            suitIcon.rectTransform.sizeDelta = new Vector2(150, up ? 66 : 76);
            face.color = locked ? LockedFaceColor : Color.white;
            lockedCheck.enabled = locked;

            // 조커 자리는 버튼 비활성 색으로 어두워지지 않게 버튼은 켜 두고 누르기만 막음
            group.blocksRaycasts = next != CardState.Joker;
            bool joker = next == CardState.JokerPick || next == CardState.Joker;
            selectionFrame.sprite = joker ? jokerFrame : goldFrame;
            selectionFrame.enabled = up || joker;

            string badge = BadgeFor(next);
            badgeBg.gameObject.SetActive(badge.Length > 0);
            badgeText.text = badge;
        }

        void ApplyScale()
        {
            transform.localScale = Vector3.Scale(baseScale * stateScale, new Vector3(dealFlip, 1f, 1f));
        }

        // 새 손패 딜 연출 - order번째 카드는 order × DealStagger초 뒤에 가로로 펼쳐지며 나타남
        public void PlayDeal(int order)
        {
            if (dealRoutine != null)
            {
                StopCoroutine(dealRoutine);
            }

            dealRoutine = StartCoroutine(Deal(order * DealStagger));
        }

        IEnumerator Deal(float delay)
        {
            dealFlip = 0f;
            ApplyScale();

            for (float t = 0f; t < delay; t += Time.deltaTime)
            {
                yield return null;
            }

            for (float t = 0f; t < DealSeconds; t += Time.deltaTime)
            {
                // 처음엔 빠르게, 끝에서 천천히 펼쳐짐
                float k = t / DealSeconds;
                dealFlip = 1f - (1f - k) * (1f - k);
                ApplyScale();
                yield return null;
            }

            dealFlip = 1f;
            ApplyScale();
            dealRoutine = null;
        }

        // 바탕에 Foil 머티리얼을 씌우거나 없앰 (RoundScreen.SyncFoil이 호출)
        // Foil을 없앨 때는 null을 넣어 Image 기본 UI 머티리얼로 되돌림
        public void SetFoil(bool on)
        {
            // 머티리얼을 바꾸면 Canvas를 다시 그리므로 바뀔 때만 넣음
            // null을 넣은 뒤에도 material은 기본 UI 머티리얼을 돌려주므로 null이 아니라 Foil인지로 비교해야 함
            bool isOn = face.material == visuals.Foil;

            if (isOn != on)
            {
                face.material = on ? visuals.Foil : null;
            }
        }

        // 교체로 이 자리 카드가 바뀌었을 때 RoundScreen이 호출하여 Burn 연출을 시작
        // 머티리얼이 없으면 아무것도 하지 않음 (Burn 연출 없음)
        public void PlayBurn()
        {
            if (visuals.Burn == null)
            {
                return;
            }

            if (burnCover == null)
            {
                BuildBurnCover();
            }

            if (burnRoutine != null)
            {
                StopCoroutine(burnRoutine);
            }

            burnRoutine = StartCoroutine(Burn());
        }

        // 카드 바탕과 같은 모양의 덮개를 맨 위 자식으로 만듦 (숫자·무늬·배지까지 덮음)
        void BuildBurnCover()
        {
            GameObject go = new GameObject("BurnCover", typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            burnCover = go.AddComponent<Image>();
            burnCover.sprite = face.sprite;
            burnCover.type = face.type;
            burnCover.color = BurnCoverColor;
            burnCover.raycastTarget = false;
            burnCover.enabled = false;

            // 카드마다 진행도가 달라 머티리얼 에셋 대신 복제본을 씀
            burnCover.material = new Material(visuals.Burn);
        }

        // Burn 연출용 코루틴 - 진행도를 0 -> 1로 올리고 끝나면 덮개를 끔
        IEnumerator Burn()
        {
            burnCover.enabled = true;

            for (float t = 0f; t < BurnSeconds; t += Time.deltaTime)
            {
                burnCover.material.SetFloat(BurnProgressId, t / BurnSeconds);
                yield return null;
            }

            burnCover.enabled = false;
            burnRoutine = null;
        }

        // 손패가 숨겨지면 코루틴이 멈추므로 덮개가 남거나 카드가 접힌 채 남지 않게 함
        void OnDisable()
        {
            if (burnCover != null)
            {
                burnCover.enabled = false;
            }

            burnRoutine = null;

            dealRoutine = null;
            dealFlip = 1f;
            ApplyScale();
        }

        static string BadgeFor(CardState s)
        {
            switch (s)
            {
                case CardState.Pick: return Loc.T("card.state_pick");
                case CardState.JokerPick: return Loc.T("card.state_joker_pick");
                default: return string.Empty;
            }
        }

        public void SetInteractable(bool interactable)
        {
            button.interactable = interactable;
        }
    }
}
