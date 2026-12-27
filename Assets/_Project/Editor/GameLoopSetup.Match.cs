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
        // 타이틀 홈에 대전 버튼을, 메뉴 오버레이에 대전 창을 만들어 MenuScreen에 연결 (이미 있으면 지우고 다시 만듦)
        // 버튼 자리는 MenuScreen.ArrangeTitle이 잡음
        static void InstallMatchMenu(MenuScreen menu, Transform home)
        {
            Transform overlay = ((GameObject)new SerializedObject(menu).FindProperty("overlay").objectReferenceValue).transform;
            foreach (Transform old in new[] { home.Find("Match"), overlay.Find("MatchLobby") })
            {
                if (old != null)
                {
                    UnityEngine.Object.DestroyImmediate(old.gameObject);
                }
            }

            Set(menu, "matchButton", Button("Match", home, "대전", 0f, UiStyle.ButtonSecondary));

            RectTransform page = Page("MatchLobby", overlay);
            TMP_Text title = Label("Title", page, "대전", new Vector2(0f, 260f), new Vector2(800f, 130f), 58f);
            title.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            MenuScreen.StyleWindow(page.gameObject, MatchLobbyScreen.Height);

            TMP_Text headline = Label("Headline", page, "서버에 연결하는 중", new Vector2(0f, 215f), new Vector2(800f, 90f), 48f);
            headline.enableAutoSizing = true;
            headline.fontSizeMin = 32f;
            headline.fontSizeMax = 48f;
            TMP_Text body = Label("Body", page, "", new Vector2(0f, 75f), new Vector2(800f, 190f), UiStyle.BodySize);
            body.color = UiStyle.TextBody;
            body.textWrappingMode = TextWrappingModes.Normal;

            MatchLobbyScreen lobby = page.gameObject.AddComponent<MatchLobbyScreen>();
            Set(lobby, "title", title);
            Set(lobby, "headline", headline);
            Set(lobby, "body", body);

            // 규칙 버튼은 로그인한 뒤에만, 새 계정 버튼은 접속하지 못했을 때만 보이므로 같은 자리를 씀
            Button classic = Button("ClassicMode", page, "클래식", 0f, UiStyle.ButtonSecondary);
            Button house = Button("HouseMode", page, "하우스 룰", 0f, UiStyle.ButtonSecondary);
            Place(classic.transform, new Vector2(-180f, -80f), new Vector2(340f, 104f));
            Place(house.transform, new Vector2(180f, -80f), new Vector2(340f, 104f));
            Set(lobby, "classicButton", classic);
            Set(lobby, "houseButton", house);
            Set(lobby, "newAccountButton", Button("NewAccount", page, "새 계정으로 시작", -80f, UiStyle.ButtonSecondary));
            Set(lobby, "mainButton", Button("MatchMain", page, "상대 찾기", -215f, UiStyle.ButtonPrimary));
            Set(lobby, "closeButton", Button("Cancel", page, "돌아가기", -350f, UiStyle.ButtonSecondary));
            page.gameObject.SetActive(false);
            Set(menu, "matchLobby", lobby);
        }

        // Game 씬의 대전 진행 컴포넌트와 상대 줄, 준비 시간, 상대 화면, 결과 화면만 다시 설치하는 메뉴
        [MenuItem("Tools/Poker Defense/Install Match HUD")]
        public static void InstallMatchHudMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }
            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene game = EditorSceneManager.OpenScene(Scenes + "Game.unity");
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            InstallMatchHud();
            InstallOpponentScreen();
            InstallMatchResult();
            EditorSceneManager.SaveScene(game);
        }

        // 대전 판이 아니면 MatchDirector는 스스로 꺼지고 MatchHud는 만든 글을 숨김
        static void InstallMatchHud()
        {
            GameFlowController flow = UnityEngine.Object.FindAnyObjectByType<GameFlowController>();
            if (flow.TryGetComponent(out MatchDirector director) == false)
            {
                director = flow.gameObject.AddComponent<MatchDirector>();
            }
            Set(director, "flow", flow);
            Set(director, "round", UnityEngine.Object.FindAnyObjectByType<RoundController>());
            Set(director, "placement", UnityEngine.Object.FindAnyObjectByType<PlacementController>());
            Set(director, "combat", UnityEngine.Object.FindAnyObjectByType<CombatController>());
            Set(director, "stage", UnityEngine.Object.FindAnyObjectByType<StageController>());

            Transform screen = GameObject.Find("Canvas/RoundScreen").transform;
            Transform speed = screen.Find("HudBar/SpeedButton");
            foreach (Transform old in new[] { screen.Find("MatchHud"), speed.parent.Find("MatchTimer") })
            {
                if (old != null)
                {
                    UnityEngine.Object.DestroyImmediate(old.gameObject);
                }
            }

            RectTransform root = Rect("MatchHud", screen, Vector2.zero, Vector2.zero);
            Stretch(root);
            root.SetSiblingIndex(screen.Find("SituationCard").GetSiblingIndex());

            // 길과 상태판 사이의 난간
            RectTransform line = Rect("OpponentLine", root, new Vector2(0f, -66f), new Vector2(760f, 50f));
            line.gameObject.AddComponent<CanvasRenderer>();
            ArenaPanelGraphic plate = line.gameObject.AddComponent<ArenaPanelGraphic>();
            plate.Configure(UiStyle.Plate, UiStyle.Border, false);
            plate.raycastTarget = false;
            TMP_Text opponent = Label("Label", line, "", Vector2.zero, new Vector2(730f, 46f), UiStyle.CaptionSize);
            opponent.enableAutoSizing = true;
            opponent.fontSizeMin = 22f;
            opponent.fontSizeMax = UiStyle.CaptionSize;
            opponent.textWrappingMode = TextWrappingModes.NoWrap;

            RectTransform slot = (RectTransform)speed;
            TMP_Text timer = Label("MatchTimer", speed.parent, "", Vector2.zero, slot.sizeDelta, 48f);
            timer.rectTransform.anchorMin = slot.anchorMin;
            timer.rectTransform.anchorMax = slot.anchorMax;
            timer.rectTransform.pivot = slot.pivot;
            timer.rectTransform.anchoredPosition = slot.anchoredPosition;

            MatchHud hud = root.gameObject.AddComponent<MatchHud>();
            Set(hud, "opponentLine", line.gameObject);
            Set(hud, "opponentLabel", opponent);
            Set(hud, "timerLabel", timer);
            Set(hud, "speedButton", speed.gameObject);
        }

        // 상대 화면 (위치와 크기, 안의 유닛과 적은 OpponentScreen이 실행 중에 정함)
        static void InstallOpponentScreen()
        {
            Transform canvas = GameObject.Find("Canvas/RoundScreen").transform;
            Transform old = canvas.Find("OpponentScreen");
            if (old != null)
            {
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            RectTransform root = Rect("OpponentScreen", canvas, Vector2.zero, Vector2.zero);
            Stretch(root);
            root.SetSiblingIndex(canvas.Find("BossHud").GetSiblingIndex());

            // 적이 매 프레임 움직여도 나머지 화면을 다시 그리지 않도록 캔버스를 따로 둠
            RectTransform window = Rect("Window", root, Vector2.zero, new Vector2(476f, 403f));
            window.pivot = new Vector2(0.5f, 1f);
            window.gameObject.AddComponent<Canvas>();
            window.gameObject.AddComponent<GraphicRaycaster>();
            ArenaPanelGraphic plate = window.gameObject.AddComponent<ArenaPanelGraphic>();
            plate.Configure(UiStyle.Plate, UiStyle.Border, false);
            Button button = window.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.transition = Selectable.Transition.None;

            RectTransform board = Rect("Board", window, Vector2.zero, Vector2.zero);
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(0.5f, 1f);
            board.gameObject.AddComponent<RectMask2D>();

            TMP_Text opponent = ViewLabel("Name", window, 0f, 0.6f, TextAlignmentOptions.Left);
            TMP_Text size = ViewLabel("Size", window, 0.6f, 1f, TextAlignmentOptions.Right);
            size.color = UiStyle.TextMuted;

            Button house = Button("OpponentHouseButton", window, "룰 0", 0f, UiStyle.ButtonSecondary);
            RectTransform houseRect = (RectTransform)house.transform;
            houseRect.anchorMin = houseRect.anchorMax = houseRect.pivot = Vector2.one;
            // 적이 걷는 길을 가리지 않게 구석에 붙임
            houseRect.anchoredPosition = new Vector2(-6f, -6f);
            houseRect.sizeDelta = new Vector2(130f, 64f);
            house.GetComponentInChildren<TMP_Text>(true).fontSize = 30f;

            OpponentScreen screen = root.gameObject.AddComponent<OpponentScreen>();
            Set(screen, "round", UnityEngine.Object.FindAnyObjectByType<RoundController>());
            Set(screen, "placement", UnityEngine.Object.FindAnyObjectByType<PlacementController>());
            Set(screen, "stage", UnityEngine.Object.FindAnyObjectByType<StageController>());
            Set(screen, "houseScreen", UnityEngine.Object.FindAnyObjectByType<HouseRuleScreen>());
            Set(screen, "situationCard", canvas.Find("SituationCard"));
            Set(screen, "bottomArea", canvas.Find("BottomActionArea"));
            Set(screen, "background", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Stage/RoyalCasino.png"));
            Set(screen, "tile", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Stage/SlotTile.png"));
            Set(screen, "square", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Sprites/Square.png"));
            Set(screen, "window", window);
            Set(screen, "board", board);
            Set(screen, "nameLabel", opponent);
            Set(screen, "sizeLabel", size);
            Set(screen, "houseButton", house);
            window.gameObject.SetActive(false);
            Set(canvas.Find("PhaseInfo").GetComponent<PhaseInfoPanel>(), "opponent", screen);
        }

        // 상대 화면 아래 이름 줄의 글, 창 폭의 left부터 right까지 씀
        static TMP_Text ViewLabel(string name, RectTransform window, float left, float right, TextAlignmentOptions alignment)
        {
            TMP_Text label = Label(name, window, "", Vector2.zero, Vector2.zero, UiStyle.CaptionSize);
            label.rectTransform.anchorMin = new Vector2(left, 0f);
            label.rectTransform.anchorMax = new Vector2(right, 0f);
            label.rectTransform.pivot = new Vector2(0.5f, 0f);
            label.rectTransform.sizeDelta = new Vector2(-28f, 44f);
            label.alignment = alignment;
            FitOneLine(label);
            return label;
        }

        // 결과 화면과 끊김 안내 캔버스 (메뉴 200보다 위라서 열려 있던 창을 모두 덮음)
        static void InstallMatchResult()
        {
            GameObject old = GameObject.Find("MatchResultCanvas");
            if (old != null)
            {
                UnityEngine.Object.DestroyImmediate(old);
            }

            RectTransform root = Rect("MatchResultCanvas", null, Vector2.zero, Vector2.zero);
            Canvas canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 210;
            CanvasScaler scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0f;
            root.gameObject.AddComponent<GraphicRaycaster>();

            RectTransform overlay = Rect("Overlay", root, Vector2.zero, Vector2.zero);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = UiStyle.WindowShade;
            RectTransform safe = Rect("SafeArea", root, Vector2.zero, Vector2.zero);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // 적 정보 줄 바로 아래, 양옆 버튼 사이
            RectTransform banner = Rect("Reconnecting", safe, new Vector2(0f, -262f), new Vector2(640f, 84f));
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
            banner.gameObject.AddComponent<CanvasRenderer>();
            ArenaPanelGraphic plate = banner.gameObject.AddComponent<ArenaPanelGraphic>();
            plate.Configure(UiStyle.Plate, UiStyle.BorderPrimary, false);
            plate.raycastTarget = false;
            TMP_Text bannerLabel = Label("Label", banner, "", Vector2.zero, new Vector2(600f, 70f), UiStyle.BodySize);
            FitOneLine(bannerLabel);

            RectTransform page = Page("Page", overlay);
            TMP_Text title = Label("Title", page, "승리", Vector2.zero, new Vector2(800f, 130f), UiStyle.TitleSize);
            title.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            MenuScreen.StyleWindow(page.gameObject, MatchResultScreen.Height);
            TMP_Text reason = Label("Reason", page, "", new Vector2(0f, 468f), new Vector2(820f, 60f), UiStyle.BodySize);
            reason.color = UiStyle.TextBody;
            FitOneLine(reason);
            TMP_Text rp = Label("Rp", page, "", new Vector2(0f, 394f), new Vector2(820f, 60f), 40f);
            FitOneLine(rp);

            TMP_Text mine = Label("Mine", page, "", new Vector2(-280f, 208f), new Vector2(290f, 290f), 38f);
            TMP_Text rows = Label("Rows", page, "", new Vector2(0f, 208f), new Vector2(270f, 290f), 32f);
            rows.color = UiStyle.TextMuted;
            TMP_Text opponent = Label("Opponent", page, "", new Vector2(280f, 208f), new Vector2(290f, 290f), 38f);

            TMP_Text barsTitle = Label("BarsTitle", page, "", new Vector2(0f, 14f), new Vector2(800f, 60f), UiStyle.CaptionSize);
            barsTitle.color = UiStyle.TextMuted;
            TMP_Text myBars = Label("MyBars", page, "", new Vector2(-365f, -76f), new Vector2(150f, 90f), UiStyle.CaptionSize);
            TMP_Text opponentBars = Label("OpponentBars", page, "", new Vector2(-365f, -190f), new Vector2(150f, 90f), UiStyle.CaptionSize);
            FitOneLine(myBars);
            FitOneLine(opponentBars);

            MatchResultScreen result = root.gameObject.AddComponent<MatchResultScreen>();
            Set(result, "director", UnityEngine.Object.FindAnyObjectByType<MatchDirector>());
            Set(result, "reconnectBanner", banner.gameObject);
            Set(result, "reconnectLabel", bannerLabel);
            Set(result, "overlay", overlay.gameObject);
            Set(result, "title", title);
            Set(result, "reason", reason);
            Set(result, "rp", rp);
            Set(result, "mine", mine);
            Set(result, "rows", rows);
            Set(result, "opponent", opponent);
            Set(result, "barsTitle", barsTitle);
            Set(result, "myBars", myBars);
            Set(result, "opponentBars", opponentBars);
            Set(result, "rematchButton", Button("Rematch", page, "다시 대전", -350f, UiStyle.ButtonPrimary));
            Set(result, "titleButton", Button("MatchTitle", page, "타이틀로", -500f, UiStyle.ButtonSecondary));
            overlay.gameObject.SetActive(false);
            banner.gameObject.SetActive(false);
        }

        static void FitOneLine(TMP_Text label)
        {
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = 20f;
            label.enableAutoSizing = true;
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}
