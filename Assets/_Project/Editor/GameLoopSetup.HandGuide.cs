using System;
using System.Linq;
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
        // 족보표 줄 수 (족보 14개)와 한 줄 높이
        const int HandGuideRows = 14;
        const float HandGuideRowHeight = 150f;

        // 족보표 창과 열기 버튼, 위협 미리보기의 적 아이콘만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install Hand Guide and Threat Icons")]
        public static void InstallHandGuideMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallHandGuide();
            InstallThreatIcons();
            EditorSceneManager.SaveScene(game);
        }

        // 왼쪽 위 "족보"·"조합" 버튼(HandGuideButtonCanvas)과 족보표·조합표 탭이 있는 창(HandGuideCanvas)을 새로 만듦
        static void InstallHandGuide()
        {
            foreach (string name in new[] { "HandGuideButtonCanvas", "HandGuideCanvas" })
            {
                GameObject previous = GameObject.Find(name);
                if (previous != null)
                {
                    UnityEngine.Object.DestroyImmediate(previous);
                }
            }

            // 열기 버튼 - 메뉴 버튼(오른쪽 위)과 마주 보는 자리, 메뉴 버튼과 같은 순서(50)
            RectTransform buttonRoot = OverlayCanvas("HandGuideButtonCanvas", 50);
            RectTransform buttonSafe = Rect("SafeArea", buttonRoot, Vector2.zero, Vector2.zero);
            Stretch(buttonSafe);
            buttonSafe.gameObject.AddComponent<SafeAreaFitter>();
            Button open = Button("HandGuideButton", buttonSafe, "족보", 0f, UiStyle.ButtonSecondary);
            RectTransform openRect = (RectTransform)open.transform;
            openRect.anchorMin = openRect.anchorMax = new Vector2(0f, 1f);
            openRect.anchoredPosition = new Vector2(95f, -270f);
            openRect.sizeDelta = new Vector2(160f, 100f);

            // 조합표 버튼 - 족보 버튼 바로 아래, 같은 크기 (같은 창을 조합표 탭으로 엶)
            Button combination = Button("CombinationGuideButton", buttonSafe, "조합", 0f, UiStyle.ButtonSecondary);
            RectTransform combinationRect = (RectTransform)combination.transform;
            combinationRect.anchorMin = combinationRect.anchorMax = new Vector2(0f, 1f);
            combinationRect.anchoredPosition = new Vector2(95f, -385f);
            combinationRect.sizeDelta = new Vector2(160f, 100f);

            // 창 - 안내창(150)보다 위, 메뉴(200)보다 아래 (확률 창과 같은 자리)
            RectTransform root = OverlayCanvas("HandGuideCanvas", 175);
            HandGuideScreen screen = root.gameObject.AddComponent<HandGuideScreen>();

            RectTransform overlay = Rect("Overlay", root, Vector2.zero, Vector2.zero);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = UiStyle.Scrim;
            RectTransform safe = Rect("SafeArea", overlay, Vector2.zero, Vector2.zero);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            RectTransform page = Page("HandGuide", safe);
            page.sizeDelta = new Vector2(940f, 1460f);

            // 제목·설명 문구는 고른 탭에 따라 HandGuideScreen이 바꿈
            TMP_Text title = Label("Title", page, "족보표", new Vector2(0f, 620f), new Vector2(840f, 90f), 56f);

            // 족보표·조합표 탭 - 고른 탭은 금색 글자와 밑줄
            Button handTab = GuideTab("HandTab", page, "족보표", -210f, out GameObject handTabMark);
            Button combinationTab = GuideTab("CombinationTab", page, "조합표", 210f, out GameObject combinationTabMark);

            TMP_Text description = Label("Description", page, "족보마다 소환되는 유닛 · 수치는 ★1 기준", new Vector2(0f, 455f), new Vector2(840f, 44f), 28f);
            description.color = UiStyle.TextMuted;

            // 세로로만 움직이는 스크롤 영역
            RectTransform viewport = Rect("Viewport", page, new Vector2(0f, -55f), new Vector2(840f, 950f));
            viewport.gameObject.AddComponent<Image>().color = UiStyle.Plate;
            viewport.gameObject.AddComponent<RectMask2D>();
            ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            // 휠은 HandGuideScreen이 창 어디서든 직접 받으므로 ScrollRect 자체 휠 처리는 끔
            scroll.scrollSensitivity = 0f;
            RectTransform content = Rect("Content", viewport, Vector2.zero, new Vector2(0f, HandGuideRows * HandGuideRowHeight));
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            scroll.content = content;

            // 스크롤 영역 오른쪽 바깥의 세로 막대 - 목록이 더 있다는 것과 지금 위치를 보여줌 (끌어서 움직일 수도 있음)
            RectTransform track = Rect("Scrollbar", page, new Vector2(444f, -55f), new Vector2(10f, 950f));
            track.gameObject.AddComponent<Image>().color = UiStyle.BorderMuted;
            Scrollbar scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            RectTransform slidingArea = Rect("SlidingArea", track, Vector2.zero, Vector2.zero);
            Stretch(slidingArea);
            RectTransform handle = Rect("Handle", slidingArea, Vector2.zero, Vector2.zero);
            Stretch(handle);
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = UiStyle.TitleGold;
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
            scrollbar.transition = Selectable.Transition.None;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            // 족보마다 한 줄 - 왼쪽 초상화, 오른쪽 위 족보·유닛 이름, 아래 조건과 수치
            const float portraitSize = 120f;
            GameObject[] rows = new GameObject[HandGuideRows];
            RawImage[] portraits = new RawImage[HandGuideRows];
            TMP_Text[] titles = new TMP_Text[HandGuideRows];
            TMP_Text[] details = new TMP_Text[HandGuideRows];
            for (int i = 0; i < HandGuideRows; i++)
            {
                RectTransform row = Rect("Row" + i, content, new Vector2(0f, -HandGuideRowHeight * (i + 0.5f)), new Vector2(800f, HandGuideRowHeight));
                row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f);
                rows[i] = row.gameObject;

                RectTransform frame = Rect("PortraitFrame", row, new Vector2(-400f + portraitSize * 0.5f, 0f), new Vector2(portraitSize, portraitSize));
                Image border = frame.gameObject.AddComponent<Image>();
                border.color = UiStyle.Border;
                border.raycastTarget = false;
                RectTransform face = Rect("Portrait", frame, Vector2.zero, Vector2.zero);
                Stretch(face);
                face.offsetMin = new Vector2(3f, 3f);
                face.offsetMax = new Vector2(-3f, -3f);
                portraits[i] = face.gameObject.AddComponent<RawImage>();
                portraits[i].raycastTarget = false;

                float textLeft = -400f + portraitSize + 20f;
                float textWidth = 400f - textLeft;
                titles[i] = Label("Title", row, "", new Vector2(textLeft + textWidth * 0.5f, 34f), new Vector2(textWidth, 50f), 34f);
                titles[i].alignment = TextAlignmentOptions.MidlineLeft;
                titles[i].textWrappingMode = TextWrappingModes.NoWrap;
                details[i] = Label("Detail", row, "", new Vector2(textLeft + textWidth * 0.5f, -22f), new Vector2(textWidth, 70f), 25f);
                details[i].alignment = TextAlignmentOptions.TopLeft;
                details[i].color = UiStyle.TextBody;

                // 줄 사이 구분선
                RectTransform line = Rect("Divider", row, new Vector2(0f, -HandGuideRowHeight * 0.5f), new Vector2(800f, 2f));
                Image divider = line.gameObject.AddComponent<Image>();
                divider.color = UiStyle.BorderMuted;
                divider.raycastTarget = false;
            }

            Set(screen, "units", AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset"));
            Set(screen, "visuals", AssetDatabase.LoadAssetAtPath<SummonVisualTable>("Assets/_Project/Data/SummonVisualTable.asset"));
            Set(screen, "placement", UnityEngine.Object.FindAnyObjectByType<PlacementController>(FindObjectsInactive.Include));
            Set(screen, "combat", UnityEngine.Object.FindAnyObjectByType<CombatController>(FindObjectsInactive.Include));
            // 손패 화면의 다음 조합 목표 줄을 누르면 조합표를 엶
            Set(UnityEngine.Object.FindAnyObjectByType<RoundScreen>(FindObjectsInactive.Include), "guide", screen);
            Set(screen, "panel", overlay.gameObject);
            Set(screen, "openButton", open);
            Set(screen, "combinationButton", combination);
            Set(screen, "title", title);
            Set(screen, "description", description);
            Set(screen, "handTab", handTab);
            Set(screen, "combinationTab", combinationTab);
            Set(screen, "handTabMark", handTabMark);
            Set(screen, "combinationTabMark", combinationTabMark);
            Set(screen, "closeButton", Button("Close", page, "돌아가기", -640f, UiStyle.ButtonSecondary));
            Set(screen, "scroll", scroll);
            SetArray(screen, "rows", rows);
            SetArray(screen, "portraits", portraits);
            SetArray(screen, "titles", titles);
            SetArray(screen, "details", details);
            // 창이 열려 있는 동안 막을 입력
            SetArray(screen, "inputGroups", new UnityEngine.Object[]
            {
                GameObject.Find("Canvas").GetComponent<CanvasGroup>(),
                buttonRoot.GetComponent<CanvasGroup>(),
            });
            overlay.gameObject.SetActive(false);
        }

        // 족보표 창 위쪽의 탭 버튼 하나와 그 아래 밑줄(mark, 고른 탭에서만 켬)
        static Button GuideTab(string name, Transform page, string text, float x, out GameObject mark)
        {
            Button tab = Button(name, page, text, 0f, UiStyle.ButtonSecondary);
            RectTransform rect = (RectTransform)tab.transform;
            rect.anchoredPosition = new Vector2(x, 530f);
            rect.sizeDelta = new Vector2(400f, 80f);
            tab.GetComponentInChildren<TMP_Text>().fontSize = 34f;

            RectTransform underline = Rect("Mark", rect, new Vector2(0f, -36f), new Vector2(360f, 6f));
            Image image = underline.gameObject.AddComponent<Image>();
            image.color = UiStyle.TitleGold;
            image.raycastTarget = false;
            mark = underline.gameObject;
            return tab;
        }

        // 위협 미리보기 바(ThreatBar)에 "이번 적 · [그림]종류 수 ... ▼" 줄을 만들고 ThreatPreview에 연결
        // 기존 Label은 펼쳤을 때 바 아래에 종류별 특성을 보여주는 데 씀
        static void InstallThreatIcons()
        {
            ThreatPreview preview = UnityEngine.Object.FindAnyObjectByType<ThreatPreview>(FindObjectsInactive.Include);
            Transform bar = ((GameObject)new SerializedObject(preview).FindProperty("root").objectReferenceValue).transform;
            Transform previous = bar.Find("Summary");
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
            }

            RectTransform summary = Rect("Summary", bar, Vector2.zero, Vector2.zero);
            Stretch(summary);
            HorizontalLayoutGroup row = summary.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = 18f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            TMP_Text prefix = Label("Prefix", summary, "이번 적", Vector2.zero, Vector2.zero, 30f);
            prefix.color = UiStyle.TextMuted;
            prefix.textWrappingMode = TextWrappingModes.NoWrap;

            // ThreatPreview.Order와 같은 수(일반·스웜·러너·탱커·보스)
            const int chipCount = 5;
            GameObject[] chips = new GameObject[chipCount];
            Image[] icons = new Image[chipCount];
            TMP_Text[] counts = new TMP_Text[chipCount];
            for (int i = 0; i < chipCount; i++)
            {
                RectTransform chip = Rect("Chip" + i, summary, Vector2.zero, Vector2.zero);
                HorizontalLayoutGroup chipRow = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
                chipRow.childAlignment = TextAnchor.MiddleCenter;
                chipRow.spacing = 4f;
                chipRow.childControlWidth = true;
                chipRow.childControlHeight = true;
                chipRow.childForceExpandWidth = false;
                chipRow.childForceExpandHeight = false;
                chips[i] = chip.gameObject;

                RectTransform icon = Rect("Icon", chip, Vector2.zero, Vector2.zero);
                LayoutElement iconSize = icon.gameObject.AddComponent<LayoutElement>();
                iconSize.preferredWidth = iconSize.minWidth = 44f;
                iconSize.preferredHeight = iconSize.minHeight = 44f;
                icons[i] = icon.gameObject.AddComponent<Image>();
                icons[i].preserveAspect = true;
                icons[i].raycastTarget = false;

                counts[i] = Label("Count", chip, "", Vector2.zero, Vector2.zero, 30f);
                counts[i].textWrappingMode = TextWrappingModes.NoWrap;
            }

            TMP_Text arrow = Label("Arrow", summary, "", Vector2.zero, Vector2.zero, 30f);
            arrow.textWrappingMode = TextWrappingModes.NoWrap;

            // 특성 줄 - 바 바로 아래에 위쪽 정렬로 그림
            TMP_Text label = (TMP_Text)new SerializedObject(preview).FindProperty("label").objectReferenceValue;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -6f);
            labelRect.sizeDelta = new Vector2(-32f, 0f);
            label.alignment = TextAlignmentOptions.Top;
            label.fontSize = 24f;
            label.text = string.Empty;

            SetArray(preview, "chips", chips);
            SetArray(preview, "icons", icons);
            SetArray(preview, "counts", counts);
            Set(preview, "arrow", arrow);
        }

        // 화면 전체를 덮는 Overlay 캔버스 (1080×1920 기준, 입력을 막을 수 있게 CanvasGroup 포함)
        static RectTransform OverlayCanvas(string name, int order)
        {
            RectTransform root = Rect(name, null, Vector2.zero, Vector2.zero);
            Canvas canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<GraphicRaycaster>();
            CanvasScaler scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            return root;
        }
    }
}
