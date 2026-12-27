using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * MenuScreen
     *
     * 타이틀과 게임 씬에서 함께 쓰는 메뉴를 관리하는 클래스
     * 메뉴 화면 - 일시정지, 오디오 옵션, 도움말, 타이틀로 갈 때의 선택(저장하고 나가기·포기), 새 게임 확인
     * 타이틀 - 이어하기 저장이 없으면 이어하기 버튼을 비활성화하고, 저장이 있으면 새 게임은 저장이 사라진다고 확인받은 뒤 시작함
     * 타이틀 - 이어하기 아래에 튜토리얼 버튼을 코드로 만듦 (옵션 버튼을 복제하고 아래 버튼들을 한 칸씩 내린 뒤 판을 반 칸 키움)
     * 타이틀 - 대전 버튼을 누르면 대전 창을 띄움 (창 안의 일은 MatchLobbyScreen이 맡음)
     * 대전 판 - 타이틀로 대신 항복을 두고, 항복과 게임 종료는 확인 창에서 한 번 더 물음
     * 옵션 판을 한 줄 키워 언어·음성 버튼을 코드로 만듦 (누르면 아래로 목록을 펼침, 언어는 고르면 확인 창을 띄운 뒤 씬을 다시 불러오고 음성은 바로 바뀜)
     * 게임 씬은 지금 판을 저장하고 이어하기로 다시 엶 (전투 중·튜토리얼에서는 막음)
     */
    public sealed class MenuScreen : MonoBehaviour
    {
        [SerializeField] CanvasGroup[] inputGroups;
        bool[] previousInput;
        bool previousPaused;

        [SerializeField] bool titleScene;
        [SerializeField] GameFlowController flow;
        // "저장하고 타이틀로"에 씀 (없으면 그 버튼을 숨김)
        [SerializeField] RunSaver saver;
        [SerializeField] GameObject home;
        [SerializeField] GameObject overlay;
        [SerializeField] GameObject pausePage;
        [SerializeField] GameObject optionsPage;
        [SerializeField] GameObject helpPage;
        [SerializeField] GameObject abandonPage;
        [SerializeField] GameObject newGamePage;
        [SerializeField] Button startButton;
        [SerializeField] Button continueButton;
        [SerializeField] Button tutorialButton;
        [SerializeField] Button matchButton;
        [SerializeField] MatchLobbyScreen matchLobby;
        [SerializeField] Button newGameConfirmButton;
        [SerializeField] Button newGameCancelButton;

        [Tooltip("새 게임 창의 모드 선택 버튼 (타이틀에만 있음)")]
        [SerializeField] Button classicModeButton;
        [SerializeField] Button houseModeButton;

        [Tooltip("새 게임 창에서 고른 모드의 설명")]
        [SerializeField] TMP_Text modeDescription;

        [Tooltip("새 게임 창에서 이어할 저장이 있을 때만 보이는 경고")]
        [SerializeField] TMP_Text newGameWarning;
        [SerializeField] Button menuButton;
        [SerializeField] Button resumeButton;
        [SerializeField] Button optionsButton;
        [SerializeField] Button helpButton;
        [SerializeField] Button titleButton;
        [SerializeField] Button quitButton;
        [SerializeField] Button backButton;
        [SerializeField] Button resetButton;
        [SerializeField] Button abandonButton;
        [SerializeField] Button saveTitleButton;
        [SerializeField] Button cancelButton;
        [SerializeField] Slider master;
        [SerializeField] Slider music;
        [SerializeField] Slider effects;
        [SerializeField] Toggle mute;

        // PC 전용 전체화면 전환 (모바일·에디터에서는 숨김)
        [SerializeField] Toggle fullscreen;
        [SerializeField] TMP_Text volumeLabel;

        Toggle shakeToggle;
        Toggle opponentToggle;
        Slider opacity;

        // 새 게임 창에서 하우스 룰을 골랐는지
        bool houseRulesSelected;
        TMP_Text opacityLabel;

        void BuildEffectOptions()
        {
            opacity = Instantiate(effects, effects.transform.parent);
            opacity.name = "EffectOpacity";
            opacity.wholeNumbers = true;
            opacity.maxValue = 100f;
            opacityLabel = Instantiate(SliderLabel(effects), effects.transform.parent);
            opacityLabel.name = "EffectOpacityLabel";

            LayoutSlider(master, 435f);
            LayoutSlider(music, 293f);
            LayoutSlider(effects, 151f);
            LayoutSlider(opacity, 9f);
            opacity.onValueChanged.AddListener(value =>
            {
                DisplayPreferences.SetOpacity(Mathf.RoundToInt(value));
                RefreshOpacityLabel();
            });

            // 두 줄에 두 개씩 놓음 (전체화면을 고를 수 없는 기기에서는 마지막 칸이 빔)
            shakeToggle = NewToggle("ScreenShake", "menu.screen_shake");
            opponentToggle = NewToggle("OpponentView", "menu.hide_opponent");
            LayoutToggle(mute, 0, 0);
            LayoutToggle(shakeToggle, 1, 0);
            LayoutToggle(opponentToggle, 0, 1);
            LayoutToggle(fullscreen, 1, 1);
            // 체크하면 끄는 "끄기" 칸이라 설정값과 반대로 연결함
            shakeToggle.onValueChanged.AddListener(off => DisplayPreferences.SetShake(!off));
            opponentToggle.onValueChanged.AddListener(off => DisplayPreferences.SetOpponentView(!off));
        }

        Toggle NewToggle(string name, string key)
        {
            Toggle toggle = Instantiate(mute, mute.transform.parent);
            toggle.name = name;
            toggle.GetComponentInChildren<TMP_Text>(true).text = Loc.T(key);
            return toggle;
        }

        static TMP_Text SliderLabel(Slider slider)
        {
            return slider.transform.parent.Find(slider.name + "Label").GetComponent<TMP_Text>();
        }

        static void LayoutSlider(Slider slider, float y)
        {
            TMP_Text label = SliderLabel(slider);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = UiStyle.TextPrimary;
            label.rectTransform.anchoredPosition = new Vector2(0f, y + 34f);
            var rect = (RectTransform)slider.transform;
            rect.anchoredPosition = new Vector2(0f, y - 32f);
            rect.sizeDelta = new Vector2(742f, 66f);
            rect.Find("Track").GetComponent<Image>().color = UiStyle.TabIdle;
            slider.fillRect.GetComponent<Image>().color = UiStyle.SliderFill;
            slider.handleRect.GetComponent<Image>().color = UiStyle.TitleGold;
            slider.handleRect.sizeDelta = new Vector2(32f, -34f);
            slider.handleRect.GetComponent<Image>().sprite = null;
            slider.handleRect.localRotation = Quaternion.Euler(0, 0, 45);
        }

        void RefreshOpacityLabel()
        {
            opacityLabel.text = Loc.T("menu.effect_opacity");
            opacityValue.text = $"{DisplayPreferences.EffectOpacity}%";
        }

        static void LayoutToggle(Toggle toggle, int column, int line)
        {
            var row = (RectTransform)toggle.transform;
            row.anchoredPosition = new Vector2(column == 0 ? -186f : 186f, -110f - 74f * line);
            toggle.targetGraphic.color = UiStyle.TableBronze;
            toggle.targetGraphic.transform.Find("Inner").GetComponent<Image>().color = UiStyle.TabIdle;
            toggle.graphic.color = UiStyle.TitleGold;
            toggle.graphic.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            toggle.graphic.rectTransform.sizeDelta = new Vector2(30, 30);
            row.sizeDelta = new Vector2(370f, 72f);
            toggle.targetGraphic.rectTransform.anchoredPosition = new Vector2(-155f, 0f);
            TMP_Text label = toggle.GetComponentInChildren<TMP_Text>(true);
            label.fontSize = 36f;
            label.rectTransform.anchoredPosition = new Vector2(42f, 0f);
            label.rectTransform.sizeDelta = new Vector2(296f, 70f);
            label.raycastTarget = true;
        }

        void Awake()
        {
            overlay.SetActive(false);
            if (startButton != null)
            {
                startButton.onClick.AddListener(StartNewGame);
            }
            if (continueButton != null)
            {
                bool hasSave = new RunSaveStore(RunSaver.SaveDirectory).Exists;
                // 버튼 배치가 늘 같도록 숨기지 않고, 저장이 없으면 회색으로 눌리지 않게만 함
                continueButton.interactable = hasSave;
                continueButton.onClick.AddListener(GameSession.LoadContinue);
                // 이어하기와 나란히 있을 때는 무엇이 다른지 드러나게 "새 게임"으로 부름
                startButton.GetComponentInChildren<TMP_Text>().text = hasSave ? Loc.T("menu.new_game") : Loc.T("menu.start_game");
                ArrangeTitle(hasSave, CanQuit);
            }
            if (tutorialButton != null)
            {
                // 튜토리얼은 일반 Run 저장을 건드리지 않으므로 확인 없이 바로 시작
                tutorialButton.onClick.AddListener(GameSession.LoadTutorial);
                tutorialButton.GetComponentInChildren<TMP_Text>().text = Loc.T("menu.tutorial");
            }
            if (matchButton != null)
            {
                matchButton.onClick.AddListener(() => Show(matchLobby.gameObject));
                matchButton.GetComponentInChildren<TMP_Text>().text = Loc.T("match.title");
                matchLobby.CloseButton.onClick.AddListener(Back);
            }
            if (newGameConfirmButton != null)
            {
                newGameConfirmButton.onClick.AddListener(() =>
                {
                    new RunSaveStore(RunSaver.SaveDirectory).Delete();
                    LoadNewGame(houseRulesSelected);
                });
                newGameCancelButton.onClick.AddListener(Close);
            }
            if (classicModeButton != null)
            {
                classicModeButton.onClick.AddListener(() => SelectMode(false));
                houseModeButton.onClick.AddListener(() => SelectMode(true));
                classicModeButton.GetComponentInChildren<TMP_Text>().text = Loc.T("menu.mode_classic");
                houseModeButton.GetComponentInChildren<TMP_Text>().text = Loc.T("menu.house_rules");
            }
            if (menuButton != null)
            {
                menuButton.onClick.AddListener(OpenPause);
            }
            if (resumeButton != null)
            {
                resumeButton.onClick.AddListener(Close);
            }
            if (titleButton != null)
            {
                titleButton.onClick.AddListener(RequestTitle);
            }
            optionsButton.onClick.AddListener(OpenOptions);
            helpButton.onClick.AddListener(() => Show(helpPage));
            // 종료 버튼은 PC·에디터에서만 보이도록 함
            // (모바일은 OS가 앱 종료를 맡으므로)
            quitButton.gameObject.SetActive(CanQuit);
            quitButton.onClick.AddListener(RequestQuit);
            backButton.onClick.AddListener(Back);
            BuildEffectOptions();
            resetButton.onClick.AddListener(() =>
            {
                AudioPreferences.Set(1f, 1f, 1f, false);
                DisplayPreferences.SetShake(true);
                DisplayPreferences.SetOpponentView(true);
                DisplayPreferences.SetOpacity(100);
                RefreshOptions();
            });
            abandonButton.onClick.AddListener(OnAbandon);
            if (saveTitleButton != null)
            {
                // 튜토리얼과 대전 판은 저장하지 않으므로 숨김
                saveTitleButton.gameObject.SetActive(saver != null && GameSession.IsRecorded);
                if (saver != null)
                {
                    saveTitleButton.onClick.AddListener(saver.SaveAndLeave);
                }
            }
            cancelButton.onClick.AddListener(OpenPause);
            master.onValueChanged.AddListener(_ => ChangeOptions());
            music.onValueChanged.AddListener(_ => ChangeOptions());
            effects.onValueChanged.AddListener(_ => ChangeOptions());
            mute.onValueChanged.AddListener(_ => ChangeOptions());
            fullscreen.gameObject.SetActive(DisplayPreferences.IsSupported);
            fullscreen.onValueChanged.AddListener(DisplayPreferences.Set);
            BuildLocaleOptions();
            StyleMenu();
            if (GameSession.IsMatch)
            {
                ArrangeMatchMenu();
            }
        }

        // 다시 대전하기로 타이틀에 왔으면 대전 창을 바로 엶
        void Start()
        {
            if (matchLobby != null && MatchSession.IsRematchRequested)
            {
                Show(matchLobby.gameObject);
            }
        }

        // 확인 창이 게임 종료를 묻는 중인지 (아니면 항복)
        bool quitting;

        // 대전 판의 메뉴 - 멈추지 않는다는 안내를 넣고, 저장 버튼이 빠진 확인 창을 줄임
        void ArrangeMatchMenu()
        {
            StylePage(pausePage, 1080f);
            pausePage.transform.Find("Title").GetComponent<TMP_Text>().text = Loc.T("scene.menu");
            TMP_Text note = Instantiate(abandonPage.transform.Find("Body").GetComponent<TMP_Text>(), pausePage.transform);
            note.name = "MatchNote";
            note.text = Loc.T("match.menu_note");
            note.fontSize = UiStyle.CaptionSize;
            note.color = UiStyle.TextMuted;
            note.rectTransform.anchoredPosition = new Vector2(0f, 350f);
            note.rectTransform.sizeDelta = new Vector2(800f, 60f);
            titleButton.GetComponentInChildren<TMP_Text>().text = Loc.T("match.surrender");

            StylePage(abandonPage, 860f);
            ((RectTransform)abandonButton.transform).anchoredPosition = new Vector2(0f, -110f);
            ((RectTransform)cancelButton.transform).anchoredPosition = new Vector2(0f, -260f);
        }

        void ConfirmLeaveMatch(bool quit)
        {
            quitting = quit;
            Transform page = abandonPage.transform;
            page.Find("Title").GetComponent<TMP_Text>().text = Loc.T(quit ? "match.quit_title" : "match.surrender_title");
            page.Find("Body").GetComponent<TMP_Text>().text = Loc.T(quit ? "match.quit_body" : "match.surrender_body");
            abandonButton.GetComponentInChildren<TMP_Text>().text = Loc.T(quit ? "scene.quit_game" : "match.surrender");
            Show(abandonPage);
        }

        void RequestQuit()
        {
            if (GameSession.IsMatch)
            {
                ConfirmLeaveMatch(true);
                return;
            }

            Application.Quit();
        }

        // 항복하면 서버가 결과를 보내 결과 화면이 뜸
        // 끊겨 있으면 보낼 수 없으므로 타이틀로 나가고, 다시 이어졌을 때 MatchSession이 항복함
        void OnAbandon()
        {
            if (GameSession.IsMatch && quitting)
            {
                Application.Quit();
            }
            else if (GameSession.IsMatch && MatchSession.Client.State == MatchClientState.Playing)
            {
                MatchSession.Client.Surrender();
                Close();
            }
            else
            {
                GameSession.Load(GameSession.TitleScene);
            }
        }

        static bool CanQuit => Application.platform == RuntimePlatform.WindowsPlayer
            || Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.OSXPlayer
            || Application.isEditor;

        // 슬라이더 오른쪽 위의 퍼센트 값 (전체 음량 값은 씬의 volumeLabel을 그대로 씀)
        TMP_Text musicValue;
        TMP_Text effectsValue;
        TMP_Text opacityValue;

        // 새 게임 창 높이 (모드 선택 버튼과 설명이 들어감, 에디터 배치 도구도 이 값을 씀)
        public const float NewGamePageHeight = 1000f;

        // 메뉴 창들을 같은 창 모양으로 맞추고 슬라이더 값 글을 만듦
        // 높이는 창마다 내용에 맞춘 값
        void StyleMenu()
        {
            overlay.GetComponent<Image>().color = UiStyle.WindowShade;
            StylePage(pausePage, 1000f);
            StylePage(optionsPage, 1380f);
            StylePage(helpPage, 1400f);
            StylePage(abandonPage, 1060f);
            StylePage(languagePage, 860f);
            if (newGamePage != null)
            {
                StylePage(newGamePage, NewGamePageHeight);
            }
            backButton.GetComponent<ButtonSkin>().StyleAction(true);
            SetupValue(volumeLabel, master);
            musicValue = SetupValue(Instantiate(volumeLabel, optionsPage.transform), music);
            effectsValue = SetupValue(Instantiate(volumeLabel, optionsPage.transform), effects);
            opacityValue = SetupValue(Instantiate(volumeLabel, optionsPage.transform), opacity);
        }

        // 슬라이더 이름과 같은 줄 오른쪽 끝에 값 글을 놓음 (금색은 제목·주 행동에만 씀)
        static TMP_Text SetupValue(TMP_Text value, Slider slider)
        {
            value.name = slider.name + "Value";
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.rectTransform.anchoredPosition = SliderLabel(slider).rectTransform.anchoredPosition;
            value.rectTransform.sizeDelta = new Vector2(720, 70);
            value.fontSize = 36;
            value.color = UiStyle.TextBody;
            value.raycastTarget = false;
            return value;
        }

        // 창 크기·모양과 제목을 맞추고 안의 버튼을 탭(보조)이나 행동(주)으로 칠함
        // 돌아가기·취소·종료처럼 물러나는 버튼은 탭, 계속하기·확인처럼 나아가는 버튼은 행동 모양
        void StylePage(GameObject page, float height)
        {
            StyleWindow(page, height);
            foreach (var button in page.GetComponentsInChildren<Button>(true))
            {
                var skin = button.GetComponent<ButtonSkin>();
                if (skin == null)
                {
                    continue;
                }
                if (button == optionsButton || button == helpButton || button == resetButton ||
                    button == languageButton || button == voiceButton || button == titleButton ||
                    button == cancelButton || button == newGameCancelButton || button == quitButton || button.name == "Cancel")
                {
                    skin.StyleTab(false);
                }
                else
                {
                    skin.StyleAction(button == resumeButton || button == saveTitleButton || button == newGameConfirmButton
                        || button.name == "LanguageConfirmButton");
                }
            }
        }

        // 메뉴 창 공통 모양 - 폭 940, 위쪽 제목 띠에 금색 제목 (길면 줄여 넣음)
        // 다른 확인 창도 같은 모양을 쓰도록 공개함
        public static void StyleWindow(GameObject page, float height)
        {
            var rect = (RectTransform)page.transform;
            rect.sizeDelta = new Vector2(940, height);
            page.GetComponent<ArenaPanelGraphic>().SetFinish(ArenaPanelGraphic.Finish.Window);
            TMP_Text title = rect.Find("Title").GetComponent<TMP_Text>();
            title.color = UiStyle.TitleGold;
            title.rectTransform.anchoredPosition = new Vector2(0, height / 2 - 90);
            title.rectTransform.sizeDelta = new Vector2(560, 110);
            title.fontSizeMax = title.fontSize;
            title.fontSizeMin = 30;
            title.enableAutoSizing = true;
        }

        Button languageButton;
        Button voiceButton;
        OptionDropdown languageList;
        OptionDropdown voiceList;
        GameObject languagePage;
        Loc.Language pendingLanguage;

        // 옵션 창 아래쪽 두 줄의 높이 - 언어·음성 줄, 그 아래 기본값 복원 줄
        const float LocaleRowY = -300f;
        const float ResetRowY = -438f;

        // 기본값 복원 위에 언어와 음성 선택 버튼을 나란히 놓음
        // 언어는 고르면 확인 창을 띄운 뒤 씬을 다시 불러오고, 음성은 바로 바뀜
        void BuildLocaleOptions()
        {
            // 반쪽 버튼은 기본값 복원 자리에 복제되므로 복원 버튼을 언어 줄에 먼저 놓았다가 아래 줄로 내림
            var reset = (RectTransform)resetButton.transform;
            reset.anchoredPosition = new Vector2(0, LocaleRowY);

            languageButton = NewHalfButton("Language", -1f);
            voiceButton = NewHalfButton("Voice", 1f);
            reset.anchoredPosition = new Vector2(0, ResetRowY);

            languageList = new OptionDropdown("LanguageList", overlay.transform, languageButton, resetButton,
                index => RequestLanguage(LanguagePreferences.Available[index]), RefreshLocaleButtons);
            voiceList = new OptionDropdown("VoiceList", overlay.transform, voiceButton, resetButton, PickVoice, RefreshLocaleButtons);
            languageButton.onClick.AddListener(ToggleLanguageList);
            voiceButton.onClick.AddListener(ToggleVoiceList);
            BuildLanguagePage();
        }

        // 타이틀로 갈 때의 확인 창을 복제해 언어 변경 확인 창을 만듦
        // 버튼은 돌아가기만 남기고, 그것을 복제해 바꾸기 버튼을 위에 놓음
        void BuildLanguagePage()
        {
            languagePage = Instantiate(abandonPage, abandonPage.transform.parent);
            languagePage.name = "LanguageConfirm";
            languagePage.SetActive(false);
            Transform page = languagePage.transform;
            // 버튼이 셋에서 둘로 줄어 남는 아래 여백만큼 판을 줄임 (내용은 가운데 기준이라 위아래 여백이 같아짐)
            ((RectTransform)page).sizeDelta = new Vector2(((RectTransform)page).sizeDelta.x, 860f);
            page.Find("Title").GetComponent<TMP_Text>().text = Loc.T("menu.language_confirm_title");
            page.Find("Body").GetComponent<TMP_Text>().text =
                Loc.T(titleScene ? "menu.language_confirm_body_title" : "menu.language_confirm_body_game");

            Button cancel = page.Find("Cancel").GetComponent<Button>();
            foreach (Button button in languagePage.GetComponentsInChildren<Button>(true))
            {
                if (button != cancel)
                {
                    Destroy(button.gameObject);
                }
            }
            Button confirm = Instantiate(cancel, page);
            confirm.name = "LanguageConfirmButton";

            // 복제하면 씬에 저장된 클릭 연결까지 따라오므로 새로 만듦
            confirm.onClick = new Button.ButtonClickedEvent();
            confirm.onClick.AddListener(() => ChangeLanguage(pendingLanguage));
            confirm.GetComponentInChildren<TMP_Text>().text = Loc.T("menu.language_confirm");
            ((RectTransform)confirm.transform).anchoredPosition = new Vector2(0f, -110f);
            cancel.onClick = new Button.ButtonClickedEvent();
            cancel.onClick.AddListener(OpenOptions);
            cancel.GetComponentInChildren<TMP_Text>().text = Loc.T("scene.back");
            ((RectTransform)cancel.transform).anchoredPosition = new Vector2(0f, -260f);
        }

        // 지금 언어를 고르면 그대로 두고, 다른 언어면 다시 불러온다는 확인 창을 띄움
        void RequestLanguage(Loc.Language language)
        {
            if (language == Loc.Current)
            {
                return;
            }
            pendingLanguage = language;
            Show(languagePage);
        }

        // 기본값 복원 버튼을 복제해 같은 줄의 왼쪽(side -1)이나 오른쪽(side 1) 반에 놓음
        Button NewHalfButton(string name, float side)
        {
            const float gap = 20f;
            var resetRect = (RectTransform)resetButton.transform;
            float half = resetRect.sizeDelta.x * 0.5f;

            Button button = Instantiate(resetButton, resetButton.transform.parent);
            button.name = name;
            // 복제하면 씬에 저장된 클릭 연결까지 따라오므로 새로 만듦
            button.onClick = new Button.ButtonClickedEvent();
            button.GetComponentInChildren<TMP_Text>().fontSize = 34f;
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(half - gap * 0.5f, resetRect.sizeDelta.y);
            rect.anchoredPosition = resetRect.anchoredPosition + new Vector2(side * (half + gap) * 0.5f, 0f);
            return button;
        }

        // 지금 언어는 금색으로 표시함
        void ToggleLanguageList()
        {
            if (languageList.IsOpen)
            {
                languageList.Close();
                return;
            }
            voiceList.Close();
            var labels = new List<string>();
            foreach (Loc.Language language in LanguagePreferences.Available)
            {
                labels.Add(LanguagePreferences.NameOf(language));
            }
            languageList.Open(labels, IndexOf(LanguagePreferences.Available, Loc.Current));
        }

        // 녹음된 음성 언어 뒤에 끄기를 둠
        void ToggleVoiceList()
        {
            if (voiceList.IsOpen)
            {
                voiceList.Close();
                return;
            }
            languageList.Close();
            var labels = new List<string>();
            foreach (Loc.Language voice in VoicePreferences.Available)
            {
                labels.Add(LanguagePreferences.NameOf(voice));
            }
            labels.Add(Loc.T("menu.voice_off"));
            Loc.Language? current = VoicePreferences.Current;
            voiceList.Open(labels, current.HasValue ? IndexOf(VoicePreferences.Available, current.Value) : VoicePreferences.Available.Count);
        }

        void PickVoice(int index)
        {
            bool off = index >= VoicePreferences.Available.Count;
            VoicePreferences.Set(off ? (Loc.Language?)null : VoicePreferences.Available[index]);
            if (off)
            {
                AudioManager.Instance?.StopVoice();
            }
            RefreshLocaleButtons();
        }

        static int IndexOf(IReadOnlyList<Loc.Language> list, Loc.Language value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return i;
                }
            }
            return -1;
        }

        void CloseLocaleLists()
        {
            languageList?.Close();
            voiceList?.Close();
        }

        void Update()
        {
            // 대전 결과 화면이 메뉴까지 덮음
            if (MatchSession.IsEnded)
            {
                return;
            }

            // 결과 화면에는 타이틀로 가는 버튼이 따로 있어서 메뉴 버튼을 숨김
            if (menuButton != null && flow != null)
            {
                menuButton.gameObject.SetActive(flow.IsFinished == false);
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (overlay.activeSelf)
                {
                    Back();
                }
                else if (titleScene == false)
                {
                    OpenPause();
                }
            }
        }

        // 앱이 백그라운드로 가면 게임 씬에서는 일시정지 메뉴를 열고, 음량 설정을 저장
        void OnApplicationPause(bool paused)
        {
            if (paused && titleScene == false)
            {
                OpenPause();
            }
            if (paused)
            {
                AudioPreferences.Save();
            }
        }

        void OnDestroy()
        {
            AudioPreferences.Save();
            GameSession.SetPaused(false);
        }

        public void OpenPause()
        {
            Show(pausePage);
        }

        // 저장 유무와 종료 버튼 유무에 맞춰 타이틀 버튼 자리와 모양을 잡음
        // 저장이 있으면 이어하기가 크게 위로, 없으면 게임 시작이 위로 감
        // 둘째 줄은 나머지 하나와 대전, 셋째 줄은 튜토리얼과 옵션·도움말·종료
        public void ArrangeTitle(bool hasSave, bool quit)
        {
            Button main = hasSave ? continueButton : startButton;
            Button alternate = hasSave ? startButton : continueButton;
            PlaceTitleItem(main.transform, 0f, 42f, 720f, 116f);
            PlaceTitleItem(alternate.transform, -185f, -90f, 350f, 104f);
            main.GetComponent<ButtonSkin>().StyleAction(true);
            alternate.GetComponent<ButtonSkin>().StyleAction(false);
            PlaceTitleItem(matchButton.transform, 185f, -90f, 350f, 104f);
            matchButton.GetComponent<ButtonSkin>().StyleAction(false);

            // 네 개일 때는 일본어 글자가 가장 긴 튜토리얼 칸을 넓힘
            const float gap = 16f;
            Button[] row = { tutorialButton, optionsButton, helpButton, quitButton };
            float[] widths = quit ? new[] { 206f, 158f, 150f, 158f } : new[] { 230f, 229f, 229f };
            float left = -360f;
            for (int i = 0; i < widths.Length; i++)
            {
                PlaceTitleItem(row[i].transform, left + widths[i] * 0.5f, -214f, widths[i], 96f);
                left += widths[i] + gap;
            }
        }

        // 타이틀 버튼 기준선 - 화면 아래에서 18% 높이 (타이틀 그늘도 이 높이를 기준으로 그림)
        public const float TitleAnchorY = 0.18f;

        // 기준선에 맞춰 놓아 화면 비율이 달라도 아래 테이블 위 간격을 유지함
        public static void PlaceTitleItem(Transform item, float x, float y, float width, float height)
        {
            var rect = (RectTransform)item;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, TitleAnchorY);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        // 새 게임 창을 열어 클래식·하우스 룰 중 하나를 고르게 함 (처음에는 클래식)
        // 이어할 저장이 있으면 사라진다는 경고도 함께 보여줌
        void StartNewGame()
        {
            if (newGamePage == null)
            {
                LoadNewGame(false);
                return;
            }

            newGameWarning.gameObject.SetActive(new RunSaveStore(RunSaver.SaveDirectory).Exists);
            SelectMode(false);
            Show(newGamePage);
        }

        // 고른 모드를 탭 모양으로 강조하고 그 모드의 설명을 보여줌
        void SelectMode(bool houseRules)
        {
            houseRulesSelected = houseRules;
            classicModeButton.GetComponent<ButtonSkin>().StyleTab(houseRules == false);
            houseModeButton.GetComponent<ButtonSkin>().StyleTab(houseRules);
            modeDescription.text = Loc.T(houseRules ? "menu.mode_house_desc" : "menu.mode_classic_desc");
        }

        static void LoadNewGame(bool houseRules)
        {
            if (houseRules)
            {
                GameSession.LoadHouseRules();
                return;
            }

            GameSession.Load(GameSession.GameScene);
        }

        // Run이 끝났으면 바로 타이틀로, 아니면 포기 확인 페이지 띄우기
        public void RequestTitle()
        {
            if (flow != null && flow.IsFinished)
            {
                GameSession.Load(GameSession.TitleScene);
                return;
            }

            if (GameSession.IsMatch)
            {
                ConfirmLeaveMatch(false);
                return;
            }

            Show(abandonPage);
        }

        void OpenOptions()
        {
            RefreshOptions();
            Show(optionsPage);
        }

        // 오버레이를 처음 열 때만 입력·일시정지 상태를 저장하고 끔
        void Show(GameObject page)
        {
            if (GameSession.IsLoading)
            {
                return;
            }
            CloseLocaleLists();
            if (overlay.activeSelf == false)
            {
                previousPaused = GameSession.IsPaused;
                if (titleScene == false)
                {
                    GameSession.SetPaused(true);
                }
                previousInput = new bool[inputGroups.Length];
                for (int i = 0; i < inputGroups.Length; i++)
                {
                    previousInput[i] = inputGroups[i].interactable;
                    inputGroups[i].interactable = false;
                }
            }
            overlay.SetActive(true);
            pausePage.SetActive(page == pausePage);
            optionsPage.SetActive(page == optionsPage);
            helpPage.SetActive(page == helpPage);
            abandonPage.SetActive(page == abandonPage);
            languagePage.SetActive(page == languagePage);
            if (newGamePage != null)
            {
                newGamePage.SetActive(page == newGamePage);
            }
            if (matchLobby != null)
            {
                matchLobby.gameObject.SetActive(page == matchLobby.gameObject);
            }
            backButton.gameObject.SetActive(page == optionsPage || page == helpPage);
            ((RectTransform)backButton.transform).anchoredPosition = new Vector2(0, -580);
            if (home != null)
            {
                home.SetActive(false);
            }
        }

        // 언어 변경 확인이면 옵션 판으로, 옵션·도움말이면 일시정지 페이지로, 타이틀이거나 일시정지 페이지면 닫음
        void Back()
        {
            AudioPreferences.Save();
            // 상대를 찾은 뒤에는 대전 창을 닫지 못함
            if (matchLobby != null && matchLobby.gameObject.activeSelf && matchLobby.CanClose == false)
            {
                return;
            }
            if (languagePage.activeSelf)
            {
                OpenOptions();
            }
            else if (titleScene || pausePage.activeSelf)
            {
                Close();
            }
            else
            {
                OpenPause();
            }
        }

        public void Close()
        {
            AudioPreferences.Save();
            CloseLocaleLists();
            if (overlay.activeSelf == false)
            {
                return;
            }
            if (previousInput != null)
            {
                for (int i = 0; i < inputGroups.Length; i++)
                {
                    inputGroups[i].interactable = previousInput[i];
                }
            }
            overlay.SetActive(false);
            if (home != null)
            {
                home.SetActive(true);
            }
            // 메뉴를 열기 전에 다른 창이 건 일시정지는 그대로 유지
            GameSession.SetPaused(previousPaused);
        }

        // 타이틀은 타이틀을 다시 불러오고, 게임 씬은 저장 뒤 이어하기로 다시 엶
        // 저장하지 못하면 언어를 되돌리고 옵션 판으로 돌아감
        void ChangeLanguage(Loc.Language language)
        {
            if (language == Loc.Current)
            {
                return;
            }
            Loc.Language previous = Loc.Current;
            LanguagePreferences.Set(language);
            if (titleScene)
            {
                GameSession.Load(GameSession.TitleScene);
                return;
            }
            if (saver == null || saver.SaveAndReload() == false)
            {
                LanguagePreferences.Set(previous);
                OpenOptions();
            }
        }

        // 언어를 바꿀 수 없는 때는 버튼을 끄고 이유를 아래 줄에 적음
        // 음성은 씬을 다시 불러오지 않아 언제든 바꿀 수 있음
        void RefreshLocaleButtons()
        {
            Loc.Language? voice = VoicePreferences.Current;
            string voiceName = voice.HasValue ? LanguagePreferences.NameOf(voice.Value) : Loc.T("menu.voice_off");
            voiceButton.GetComponentInChildren<TMP_Text>().text = Loc.F("menu.voice", voiceName) + Arrow(voiceList);

            bool canChange = titleScene || (saver != null && saver.CanSaveAndReload);
            languageButton.interactable = canChange;
            string text = Loc.F("menu.language", LanguagePreferences.NameOf(Loc.Current));
            if (canChange)
            {
                text += Arrow(languageList);
            }
            else
            {
                string reason = Loc.T(GameSession.IsTutorial ? "menu.language_locked_tutorial"
                    : GameSession.IsMatch ? "match.language_locked" : "menu.language_locked");
                text += $"\n<size=24>{reason}</size>";
            }
            languageButton.GetComponentInChildren<TMP_Text>().text = text;
        }

        static string Arrow(OptionDropdown list) => list.IsOpen ? " ▲" : " ▼";

        void RefreshOptions()
        {
            RefreshLocaleButtons();
            master.SetValueWithoutNotify(AudioPreferences.Master);
            music.SetValueWithoutNotify(AudioPreferences.Music);
            effects.SetValueWithoutNotify(AudioPreferences.Effects);
            mute.SetIsOnWithoutNotify(AudioPreferences.Muted);
            shakeToggle.SetIsOnWithoutNotify(!DisplayPreferences.ShakeEnabled);
            opponentToggle.SetIsOnWithoutNotify(!DisplayPreferences.OpponentView);
            opacity.SetValueWithoutNotify(DisplayPreferences.EffectOpacity);
            RefreshOpacityLabel();
            fullscreen.SetIsOnWithoutNotify(DisplayPreferences.Fullscreen);
            RefreshVolumeLabel();
        }

        void ChangeOptions()
        {
            AudioPreferences.Set(master.value, music.value, effects.value, mute.isOn);
            RefreshVolumeLabel();
        }

        void RefreshVolumeLabel()
        {
            volumeLabel.text = $"{Mathf.RoundToInt(master.value * 100)}%";
            musicValue.text = $"{Mathf.RoundToInt(music.value * 100)}%";
            effectsValue.text = $"{Mathf.RoundToInt(effects.value * 100)}%";
        }
    }
}
