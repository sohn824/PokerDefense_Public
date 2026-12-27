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
            Set(lobby, "newAccountButton", Button("NewAccount", page, "새 계정으로 시작", -80f, UiStyle.ButtonSecondary));
            Set(lobby, "mainButton", Button("MatchMain", page, "상대 찾기", -215f, UiStyle.ButtonPrimary));
            Set(lobby, "closeButton", Button("Cancel", page, "돌아가기", -350f, UiStyle.ButtonSecondary));
            page.gameObject.SetActive(false);
            Set(menu, "matchLobby", lobby);
        }

        // Game 씬의 대전 진행 컴포넌트와 상대 줄, 준비 시간만 다시 설치하는 메뉴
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
    }
}
