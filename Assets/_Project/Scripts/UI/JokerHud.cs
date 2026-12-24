using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * JokerHud
     *
     * 상단 바에 보유 조커 수와 퇴장 점수를 보여주는 부분 (코드로 만들어 붙임)
     *
     * 왼쪽 - 조커 카드 그림 (조커가 없으면 흐리게)
     * 오른쪽 위 - 조커 수와 퇴장 점수
     * 오른쪽 아래 - 다음 조커까지의 퇴장 점수 게이지 (1점에 한 칸, 하우스 룰로 필요한 점수가 줄면 칸도 줄어듦)
     */
    public sealed class JokerHud
    {
        // 상단 바 왼쪽 가운데를 기준으로 한 위치
        const float CardX = 200f;
        const float InfoX = 290f;
        const float InfoWidth = 270f;
        const float TextY = 22f;
        const float GaugeY = -26f;
        const float GaugeHeight = 14f;
        const float GaugeGap = 5f;

        // 손패 카드와 같은 크기로 만들어 줄임 (카드 테두리가 뭉개지지 않게)
        static readonly Vector2 CardSize = new Vector2(160f, 230f);
        const float CardScale = 0.46f;
        const float EmptyAlpha = 0.4f;

        static readonly Color FilledColor = new Color32(214, 170, 255, 255);
        static readonly Color EmptyColor = new Color32(60, 61, 66, 255);

        readonly CanvasGroup card;
        readonly TMP_Text jokerLabel;
        readonly TMP_Text retireLabel;
        readonly Image[] cells = new Image[StageContext.RetirePointsPerJoker];

        int shownJokers = -1;
        int shownPoints = -1;
        int shownGoal = -1;

        // label - 씬에 놓인 조커 글자 (조커 수 표시로 쓰고, 복제해 퇴장 점수 글자를 만듦)
        public JokerHud(TMP_Text label, Sprite cardFront, Sprite emblem)
        {
            Transform bar = label.transform.parent;

            Image front = NewImage("JokerCard", bar, cardFront);
            front.type = Image.Type.Simple;
            Place(front.rectTransform, CardX, 0f, CardSize);
            // 왼쪽 가운데가 기준점이라 줄여도 CardX에서 시작함
            front.rectTransform.localScale = Vector3.one * CardScale;
            card = front.gameObject.AddComponent<CanvasGroup>();
            card.blocksRaycasts = false;

            Image icon = NewImage("Emblem", front.transform, emblem);
            icon.preserveAspect = true;
            icon.rectTransform.anchorMin = new Vector2(0.08f, 0.14f);
            icon.rectTransform.anchorMax = new Vector2(0.92f, 0.86f);
            icon.rectTransform.offsetMin = icon.rectTransform.offsetMax = Vector2.zero;

            jokerLabel = label;
            retireLabel = Object.Instantiate(label, bar);
            retireLabel.name = "RetireLabel";
            SetUpText(jokerLabel, 40f, UiStyle.TextPrimary, TextAlignmentOptions.MidlineLeft);
            SetUpText(retireLabel, 30f, UiStyle.TextBody, TextAlignmentOptions.MidlineRight);

            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = NewImage("RetireCell", bar, null);
            }
        }

        // 조커 1장에 필요한 점수만큼 칸을 폭에 맞춰 늘어놓음
        void LayOutCells(int goal)
        {
            float width = (InfoWidth - GaugeGap * (goal - 1)) / goal;

            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].gameObject.SetActive(i < goal);
                Place(cells[i].rectTransform, InfoX + i * (width + GaugeGap), GaugeY, new Vector2(width, GaugeHeight));
            }
        }

        // 값이 바뀐 때만 다시 그림
        // goal - 조커 1장에 필요한 퇴장 점수
        public void Show(int jokers, int points, int goal)
        {
            if (jokers == shownJokers && points == shownPoints && goal == shownGoal)
            {
                return;
            }

            if (goal != shownGoal)
            {
                shownGoal = goal;
                LayOutCells(goal);
            }

            shownJokers = jokers;
            shownPoints = points;

            card.alpha = jokers > 0 ? 1f : EmptyAlpha;
            jokerLabel.text = Loc.F("hud.joker", jokers);
            retireLabel.text = Loc.F("hud.retire", points, goal);

            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].color = i < points ? FilledColor : EmptyColor;
            }
        }

        static void SetUpText(TMP_Text text, float size, Color color, TextAlignmentOptions alignment)
        {
            text.gameObject.SetActive(true);
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            Place(text.rectTransform, InfoX, TextY, new Vector2(InfoWidth, 50f));
        }

        static Image NewImage(string name, Transform parent, Sprite sprite)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        // 부모의 왼쪽 가운데에서 (x, y)만큼 떨어진 곳에 왼쪽 가운데를 맞춤
        static void Place(RectTransform rect, float x, float y, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = size;
        }
    }
}
