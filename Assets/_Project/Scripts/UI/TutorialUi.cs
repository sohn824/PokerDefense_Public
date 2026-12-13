using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * TutorialUi
     *
     * 튜토리얼 화면(타이틀의 묻는 창, Game 씬의 말풍선·완료 창)을 씬 수정 없이 코드로 만드는 도우미
     * 캔버스 기준 해상도는 다른 화면과 같은 1080x1920
     */
    public static class TutorialUi
    {
        public static readonly Color PlateColor = new Color(0.04f, 0.06f, 0.09f, 0.97f);
        public static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
        public static readonly Color PrimaryColor = new Color(0.98f, 0.78f, 0.3f);
        public static readonly Color SecondaryColor = new Color(0.24f, 0.29f, 0.35f);
        public static readonly Color GoldText = new Color(1f, 0.84f, 0.28f);

        // 화면 위에 뜨는 캔버스를 만듦 (order가 클수록 위)
        public static RectTransform CreateCanvas(string name, int order)
        {
            GameObject root = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;

            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return (RectTransform)root.transform;
        }

        // parent를 꽉 채우는 단색 판 (raycast가 true면 아래 입력을 막음)
        public static Image Fill(Transform parent, string name, Color color, bool raycast)
        {
            Image image = Rect(parent, name, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        // 가운데 기준 위치·크기의 판
        public static Image Panel(Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            Image image = Rect(parent, name, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        // parent 안쪽에 여백 padding을 두고 꽉 차는 글자
        public static TextMeshProUGUI Label(Transform parent, string name, TMP_FontAsset font, float size, float padding)
        {
            TextMeshProUGUI label = Rect(parent, name, Vector2.zero, Vector2.zero).gameObject.AddComponent<TextMeshProUGUI>();
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
            if (font != null)
            {
                label.font = font;
            }
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            return label;
        }

        // 글자 버튼 (primary면 금색 바탕에 어두운 글자)
        public static Button Button(Transform parent, string name, Vector2 position, Vector2 size, TMP_FontAsset font,
            string text, bool primary, Action onClick)
        {
            Image plate = Panel(parent, name, position, size, primary ? PrimaryColor : SecondaryColor);
            Button button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.onClick.AddListener(() => onClick());

            TextMeshProUGUI label = Label(plate.transform, "Label", font, 40f, 8f);
            label.text = text;
            label.enableAutoSizing = true;
            label.fontSizeMin = 20f;
            label.fontSizeMax = 40f;
            label.color = primary ? new Color(0.1f, 0.08f, 0.04f) : Color.white;
            return button;
        }

        // 지금 씬의 글자에서 글꼴을 빌림 (없으면 TMP 기본 글꼴)
        public static TMP_FontAsset FindFont()
        {
            TMP_Text text = UnityEngine.Object.FindAnyObjectByType<TMP_Text>(FindObjectsInactive.Include);
            return text != null ? text.font : TMP_Settings.defaultFontAsset;
        }

        static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
