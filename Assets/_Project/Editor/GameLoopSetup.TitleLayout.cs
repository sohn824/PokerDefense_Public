using System;
using System.Linq;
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
        // Install Title Layout - 이미 있는 Title 씬 홈 화면을 지금 배치로 다시 잡음
        // 타이틀 메뉴 전체를 다시 만들지 않으므로 다른 부분은 바뀌지 않음, 여러 번 실행해도 됨
        [MenuItem("Tools/Poker Defense/Install Title Layout")]
        public static void InstallTitleLayoutMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }

            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene title = EditorSceneManager.OpenScene(Scenes + "Title.unity");
            font = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include).First(t => t.font != null).font;
            InstallTitleLayout(UnityEngine.Object.FindAnyObjectByType<MenuScreen>());
            EditorSceneManager.SaveScene(title);
        }

        // 타이틀 그림을 화면에 꽉 채우고 홈 버튼을 아래 테이블 위에 배치함
        // 편집 화면은 저장 없음·종료 버튼 있음 기준이고, 실행 중에는 MenuScreen이 실제 상태로 다시 잡음
        static void InstallTitleLayout(MenuScreen menu)
        {
            SerializedObject so = new SerializedObject(menu);
            RectTransform home = (RectTransform)((GameObject)so.FindProperty("home").objectReferenceValue).transform;

            // 그림 비율을 지키며 화면을 덮도록 함 (남는 쪽은 잘림)
            Image art = menu.transform.Find("ArenaBackground").GetComponent<Image>();
            AspectRatioFitter fitter = art.GetComponent<AspectRatioFitter>();
            if (fitter == null)
            {
                fitter = art.gameObject.AddComponent<AspectRatioFitter>();
            }
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = art.sprite.rect.width / art.sprite.rect.height;

            Stretch(home);
            home.GetComponent<ArenaPanelGraphic>().SetFinish(ArenaPanelGraphic.Finish.TitleShade);

            TMP_Text titleText = home.Find("Title").GetComponent<TMP_Text>();
            MenuScreen.PlaceTitleItem(titleText.rectTransform, 0f, 249f, 850f, 120f);
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 52f;
            titleText.fontSizeMax = 104f;
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.color = UiStyle.TitleLogo;
            titleText.characterSpacing = 3f;
            TMP_Text subtitle = home.Find("Subtitle").GetComponent<TMP_Text>();
            MenuScreen.PlaceTitleItem(subtitle.rectTransform, 0f, 160f, 780f, 62f);
            subtitle.color = UiStyle.TitleTagline;
            subtitle.characterSpacing = 2f;

            Transform oldTutorial = home.Find("Tutorial");
            if (oldTutorial != null)
            {
                UnityEngine.Object.DestroyImmediate(oldTutorial.gameObject);
            }
            Button tutorial = Button("Tutorial", home, "튜토리얼", 0f, UiStyle.ButtonSecondary);
            Set(menu, "tutorialButton", tutorial);
            MenuScreen.PlaceTitleItem(tutorial.transform, 185f, -90f, 350f, 104f);

            // 아래 두 줄 버튼은 탭 모양으로 맞추고 글이 길면 줄여 넣음
            foreach (string name in new[] { "Tutorial", "OptionsButton", "HelpButton", "Quit" })
            {
                Transform button = home.Find(name);
                button.GetComponent<ButtonSkin>().StyleTab(false);
                TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
                label.enableAutoSizing = true;
                label.fontSizeMin = 26f;
                label.fontSizeMax = 39f;
            }
            menu.ArrangeTitle(false, true);
            EditorUtility.SetDirty(menu);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        }
    }
}
