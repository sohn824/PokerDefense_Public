using System;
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
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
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

            // 제목과 부제는 굵은 글꼴에 어두운 외곽선·그림자를 넣어 그림 위에서도 읽히게 함
            TMP_FontAsset bold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            Material outlined = TitleTextMaterial(bold);
            TMP_Text titleText = home.Find("Title").GetComponent<TMP_Text>();
            MenuScreen.PlaceTitleItem(titleText.rectTransform, 0f, 249f, 850f, 120f);
            titleText.font = bold;
            titleText.fontSharedMaterial = outlined;
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 52f;
            titleText.fontSizeMax = 104f;
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.color = UiStyle.TitleLogo;
            titleText.characterSpacing = 3f;
            TMP_Text subtitle = home.Find("Subtitle").GetComponent<TMP_Text>();
            MenuScreen.PlaceTitleItem(subtitle.rectTransform, 0f, 160f, 780f, 62f);
            subtitle.font = bold;
            subtitle.fontSharedMaterial = outlined;
            subtitle.fontSize = 38f;
            subtitle.enableAutoSizing = true;
            subtitle.fontSizeMin = 28f;
            subtitle.fontSizeMax = 38f;
            subtitle.textWrappingMode = TextWrappingModes.NoWrap;
            subtitle.color = UiStyle.TitleTagline;
            subtitle.characterSpacing = 2f;

            Transform oldTutorial = home.Find("Tutorial");
            if (oldTutorial != null)
            {
                UnityEngine.Object.DestroyImmediate(oldTutorial.gameObject);
            }
            Button tutorial = Button("Tutorial", home, "튜토리얼", 0f, UiStyle.ButtonSecondary);
            Set(menu, "tutorialButton", tutorial);
            InstallMatchMenu(menu, home);

            // 셋째 줄 버튼은 탭 모양으로 맞추고, 글이 길면(일본어 등) 한 줄에 들어가게 줄임
            foreach (string name in new[] { "Tutorial", "OptionsButton", "HelpButton", "Quit" })
            {
                Transform button = home.Find(name);
                button.GetComponent<ButtonSkin>().StyleTab(false);
                TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
                label.enableAutoSizing = true;
                label.fontSizeMin = 20f;
                label.fontSizeMax = 39f;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.margin = new Vector4(10f, 0f, 10f, 0f);
            }
            menu.ArrangeTitle(false, true);
            EditorUtility.SetDirty(menu);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        }

        // Install New Game Modes - Title 씬 새 게임 창에 클래식·하우스 룰 선택 버튼과 설명 글을 배치함
        // 여러 번 실행해도 됨 (이미 있으면 지우고 다시 만듦)
        [MenuItem("Tools/Poker Defense/Install New Game Modes")]
        public static void InstallNewGameModesMenu()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("Stop Play Mode first.");
            }

            EditorSceneManager.SaveOpenScenes();
            UnityEngine.SceneManagement.Scene title = EditorSceneManager.OpenScene(Scenes + "Title.unity");
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            InstallNewGameModes(UnityEngine.Object.FindAnyObjectByType<MenuScreen>());
            EditorSceneManager.SaveScene(title);
        }

        // 위에서부터 제목, 모드 버튼 둘, 모드 설명, 저장 경고, 시작·돌아가기 순서로 놓음
        // 창 높이·제목 위치는 실행 중에 MenuScreen.StylePage가 같은 값으로 다시 잡음
        static void InstallNewGameModes(MenuScreen menu)
        {
            SerializedObject so = new SerializedObject(menu);
            RectTransform page = (RectTransform)((GameObject)so.FindProperty("newGamePage").objectReferenceValue).transform;

            foreach (string name in new[] { "ClassicMode", "HouseMode", "ModeDescription" })
            {
                Transform old = page.Find(name);
                if (old != null)
                {
                    UnityEngine.Object.DestroyImmediate(old.gameObject);
                }
            }

            MenuScreen.StyleWindow(page.gameObject, MenuScreen.NewGamePageHeight);

            Button classic = Button("ClassicMode", page, "클래식", 0f, UiStyle.ButtonSecondary);
            Button house = Button("HouseMode", page, "하우스 룰", 0f, UiStyle.ButtonSecondary);
            Place(classic.transform, new Vector2(-180f, 270f), new Vector2(340f, 110f));
            Place(house.transform, new Vector2(180f, 270f), new Vector2(340f, 110f));
            classic.GetComponent<ButtonSkin>().StyleTab(true);
            house.GetComponent<ButtonSkin>().StyleTab(false);

            TMP_Text description = Label("ModeDescription", page, "기본 규칙으로 진행합니다.", new Vector2(0f, 120f), new Vector2(800f, 170f), UiStyle.BodySize);
            description.color = UiStyle.TextBody;
            description.textWrappingMode = TextWrappingModes.Normal;

            TMP_Text warning = page.Find("Body").GetComponent<TMP_Text>();
            Place(warning.transform, new Vector2(0f, -15f), new Vector2(780f, 100f));
            warning.color = UiStyle.TextMuted;
            Place(page.Find("NewGameConfirm"), new Vector2(0f, -160f), new Vector2(700f, 116f));
            Place(page.Find("NewGameCancel"), new Vector2(0f, -310f), new Vector2(700f, 116f));

            Set(menu, "classicModeButton", classic);
            Set(menu, "houseModeButton", house);
            Set(menu, "modeDescription", description);
            Set(menu, "newGameWarning", warning);
            EditorUtility.SetDirty(menu);
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        }

        static void Place(Transform item, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)item;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        const string TitleFontPath = "Assets/_Project/Art/Fonts/Heading SDF.asset";
        const string TitleMaterialPath = "Assets/_Project/Art/Fonts/Heading SDF - Title.mat";

        // 굵은 글꼴 머티리얼을 복제해 어두운 외곽선과 아래로 번지는 그림자를 켠 타이틀 전용 머티리얼
        // 일본어 대체 글꼴도 TMP가 이 값을 복사해 같은 모양으로 그림
        static Material TitleTextMaterial(TMP_FontAsset font)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(TitleMaterialPath);
            if (material == null)
            {
                material = new Material(font.material);
                AssetDatabase.CreateAsset(material, TitleMaterialPath);
            }
            // 폰트를 다시 구우면 아틀라스 크기 값이 바뀔 수 있으므로 원본 값부터 다시 받음
            material.CopyPropertiesFromMaterial(font.material);
            material.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(38, 18, 8, 255));
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.16f);
            material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.85f));
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.45f);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.35f);
            material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.55f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
