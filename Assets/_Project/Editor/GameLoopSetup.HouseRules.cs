using System;
using PokerDefense.Game;
using PokerDefense.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.Editor
{
    public static partial class GameLoopSetup
    {
        // 하우스 룰 카드 선택 창과 룰 목록 버튼·창만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install House Rule Screen")]
        public static void InstallHouseRuleScreenMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }

            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            InstallHouseRuleScreen();
            EditorSceneManager.SaveScene(game);
        }

        // 족보 버튼 옆의 "룰" 버튼(HouseRuleButtonCanvas)과 선택 창·목록 창(HouseRuleCanvas)을 새로 만듦
        static void InstallHouseRuleScreen()
        {
            foreach (string name in new[] { "HouseRuleButtonCanvas", "HouseRuleCanvas" })
            {
                GameObject previous = GameObject.Find(name);
                if (previous != null)
                {
                    UnityEngine.Object.DestroyImmediate(previous);
                }
            }

            // 족보 버튼과 같은 높이·크기·순서(50)
            RectTransform buttonRoot = OverlayCanvas("HouseRuleButtonCanvas", 50);
            RectTransform buttonSafe = SafeArea(buttonRoot);
            Button open = Button("HouseRuleButton", buttonSafe, "룰", 0f, UiStyle.ButtonSecondary);
            RectTransform openRect = (RectTransform)open.transform;
            openRect.anchorMin = openRect.anchorMax = new Vector2(0f, 1f);
            openRect.anchoredPosition = new Vector2(265f, -270f);
            openRect.sizeDelta = new Vector2(160f, 100f);

            // 창 - 족보표 창과 같은 순서(175), 메뉴(200)보다 아래
            RectTransform root = OverlayCanvas("HouseRuleCanvas", 175);
            HouseRuleScreen screen = root.gameObject.AddComponent<HouseRuleScreen>();

            RectTransform pickPage = HouseWindow("PickPanel", root, out GameObject pickPanel);
            TMP_Text pickTitle = Label("Title", pickPage, "하우스 룰 선택", new Vector2(0f, 640f), new Vector2(840f, 90f), 56f);
            pickTitle.color = UiStyle.TitleGold;
            TMP_Text pickNote = Label("Note", pickPage, "고른 효과는 끝까지 유지되고 쌓입니다", new Vector2(0f, 515f), new Vector2(840f, 110f), 32f);
            pickNote.color = UiStyle.TextBody;

            var cards = new UnityEngine.Object[HouseCard.OfferSize];
            var plates = new UnityEngine.Object[HouseCard.OfferSize];
            var labels = new UnityEngine.Object[HouseCard.OfferSize];

            for (int i = 0; i < cards.Length; i++)
            {
                RectTransform card = Rect("Card" + i, pickPage, new Vector2(0f, 255f - 380f * i), new Vector2(840f, 356f));
                card.gameObject.AddComponent<Image>().color = Color.clear;
                Button button = card.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;

                RectTransform frame = Rect("Frame", card, Vector2.zero, Vector2.zero);
                Stretch(frame);
                frame.gameObject.AddComponent<CanvasRenderer>();
                ArenaPanelGraphic plate = frame.gameObject.AddComponent<ArenaPanelGraphic>();
                plate.Configure(UiStyle.Plate, UiStyle.Border, false);
                var so = new SerializedObject(plate);
                so.FindProperty("border").floatValue = 4f;
                so.ApplyModifiedPropertiesWithoutUndo();

                TMP_Text label = Label("Label", card, string.Empty, Vector2.zero, Vector2.zero, 34f);
                Stretch(label.rectTransform);
                label.rectTransform.offsetMin = new Vector2(32f, 16f);
                label.rectTransform.offsetMax = new Vector2(-32f, -16f);
                label.alignment = TextAlignmentOptions.Left;
                label.color = UiStyle.TextPrimary;

                cards[i] = button;
                plates[i] = plate;
                labels[i] = label;
            }

            RectTransform listPage = HouseWindow("ListPanel", root, out GameObject listPanel);
            TMP_Text listTitle = Label("Title", listPage, "적용 중인 하우스 룰", new Vector2(0f, 640f), new Vector2(840f, 90f), 56f);
            listTitle.color = UiStyle.TitleGold;
            // 탭 두 개 (효과, 고른 카드)
            Button effectTab = Button("EffectTab", listPage, "효과", 495f, UiStyle.ButtonSecondary);
            Button cardTab = Button("CardTab", listPage, "고른 카드", 495f, UiStyle.ButtonSecondary);
            PlaceTab(effectTab, -215f);
            PlaceTab(cardTab, 215f);

            // 카드 종류가 많으면 창보다 길어지므로 세로로 스크롤함 (투명 Image는 드래그를 받기 위함)
            RectTransform viewport = Rect("Viewport", listPage, new Vector2(0f, -70f), new Vector2(840f, 970f));
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45f;

            TMP_Text listBody = Label("Body", viewport, string.Empty, Vector2.zero, Vector2.zero, 30f);
            RectTransform content = listBody.rectTransform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            listBody.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            listBody.alignment = TextAlignmentOptions.TopLeft;
            listBody.color = UiStyle.TextBody;
            listBody.lineSpacing = 12f;
            Button close = Button("CloseButton", listPage, "닫기", -630f, UiStyle.ButtonPrimary);

            Set(screen, "flow", UnityEngine.Object.FindAnyObjectByType<GameFlowController>());
            Set(screen, "stage", UnityEngine.Object.FindAnyObjectByType<StageController>());
            Set(screen, "combat", UnityEngine.Object.FindAnyObjectByType<CombatController>());
            Set(screen, "placement", UnityEngine.Object.FindAnyObjectByType<PlacementController>());
            Set(screen, "pickPanel", pickPanel);
            Set(screen, "pickTitle", pickTitle);
            Set(screen, "pickNote", pickNote);
            SetArray(screen, "cards", cards);
            SetArray(screen, "cardPlates", plates);
            SetArray(screen, "cardLabels", labels);
            Set(screen, "openButton", open);
            Set(screen, "listPanel", listPanel);
            Set(screen, "listTitle", listTitle);
            Set(screen, "effectTab", effectTab);
            Set(screen, "cardTab", cardTab);
            Set(screen, "listBody", listBody);
            Set(screen, "listScroll", scroll);
            Set(screen, "closeButton", close);
            SetArray(screen, "topButtons", new UnityEngine.Object[]
            {
                GameObject.Find("HandGuideButton").transform, openRect, GameObject.Find("MenuButton").transform,
            });
            SetArray(screen, "inputGroups", MenuInputGroups());

            Set(UnityEngine.Object.FindAnyObjectByType<StageController>(), "unitTable",
                AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset"));

            // 실행 때도 꺼진 채 시작하지만 씬에서 보드를 가리지 않게 꺼 둠
            pickPanel.SetActive(false);
            listPanel.SetActive(false);
        }

        static void PlaceTab(Button tab, float x)
        {
            RectTransform rect = (RectTransform)tab.transform;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
            rect.sizeDelta = new Vector2(410f, 84f);
            tab.GetComponentInChildren<TMP_Text>(true).fontSize = 32f;
        }

        static RectTransform SafeArea(Transform parent)
        {
            RectTransform safe = Rect("SafeArea", parent, Vector2.zero, Vector2.zero);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            return safe;
        }

        // 화면을 덮는 어두운 막과 그 위의 창 (창을 반환하고 켜고 끌 전체는 panel로 넘김)
        static RectTransform HouseWindow(string name, Transform root, out GameObject panel)
        {
            RectTransform overlay = Rect(name, root, Vector2.zero, Vector2.zero);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = UiStyle.WindowShade;
            panel = overlay.gameObject;

            RectTransform page = Page("Window", SafeArea(overlay));
            page.sizeDelta = new Vector2(940f, 1460f);
            ArenaPanelGraphic plate = page.GetComponent<ArenaPanelGraphic>();
            plate.SetFinish(ArenaPanelGraphic.Finish.Window);
            return page;
        }
    }
}
