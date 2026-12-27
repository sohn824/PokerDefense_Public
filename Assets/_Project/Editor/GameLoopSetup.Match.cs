using PokerDefense.UI;
using TMPro;
using UnityEditor;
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
    }
}
