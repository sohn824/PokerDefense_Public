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
        [SerializeField] Button newGameConfirmButton;
        [SerializeField] Button newGameCancelButton;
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
        Slider opacity;
        TMP_Text opacityLabel;

        void BuildEffectOptions()
        {
            opacity = Instantiate(effects, effects.transform.parent);
            opacity.name = "EffectOpacity";
            opacity.wholeNumbers = true;
            opacity.maxValue = 100f;
            opacityLabel = Instantiate(SliderLabel(effects), effects.transform.parent);
            opacityLabel.name = "EffectOpacityLabel";

            LayoutSlider(master, 295f);
            LayoutSlider(music, 150f);
            LayoutSlider(effects, 5f);
            LayoutSlider(opacity, -140f);
            opacity.onValueChanged.AddListener(value =>
            {
                DisplayPreferences.SetOpacity(Mathf.RoundToInt(value));
                RefreshOpacityLabel();
            });

            shakeToggle = Instantiate(mute, mute.transform.parent);
            shakeToggle.name = "ScreenShake";
            shakeToggle.GetComponentInChildren<TMP_Text>(true).text = Loc.T("menu.screen_shake");
            float offset = DisplayPreferences.IsSupported ? 265f : 155f;
            LayoutToggle(mute, -offset);
            LayoutToggle(shakeToggle, DisplayPreferences.IsSupported ? 0f : offset);
            LayoutToggle(fullscreen, offset);
            shakeToggle.onValueChanged.AddListener(DisplayPreferences.SetShake);
        }

        static TMP_Text SliderLabel(Slider slider)
        {
            return slider.transform.parent.Find(slider.name + "Label").GetComponent<TMP_Text>();
        }

        static void LayoutSlider(Slider slider, float y)
        {
            SliderLabel(slider).rectTransform.anchoredPosition = new Vector2(0f, y + 40f);
            ((RectTransform)slider.transform).anchoredPosition = new Vector2(0f, y - 35f);
        }

        void RefreshOpacityLabel()
        {
            opacityLabel.text = Loc.F("menu.effect_opacity", DisplayPreferences.EffectOpacity);
        }

        static void LayoutToggle(Toggle toggle, float x)
        {
            var row = (RectTransform)toggle.transform;
            row.anchoredPosition = new Vector2(x, -286f);
            row.sizeDelta = new Vector2(260f, 95f);
            toggle.targetGraphic.rectTransform.anchoredPosition = new Vector2(-90f, 0f);
            TMP_Text label = toggle.GetComponentInChildren<TMP_Text>(true);
            label.fontSize = 36f;
            label.rectTransform.anchoredPosition = new Vector2(42f, 0f);
            label.rectTransform.sizeDelta = new Vector2(176f, 80f);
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
                BuildTutorialButton();
            }
            if (newGameConfirmButton != null)
            {
                newGameConfirmButton.onClick.AddListener(() =>
                {
                    new RunSaveStore(RunSaver.SaveDirectory).Delete();
                    GameSession.Load(GameSession.GameScene);
                });
                newGameCancelButton.onClick.AddListener(Close);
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
            quitButton.gameObject.SetActive(Application.platform == RuntimePlatform.WindowsPlayer
                || Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.OSXPlayer
                || Application.isEditor);
            quitButton.onClick.AddListener(Application.Quit);
            backButton.onClick.AddListener(Back);
            BuildEffectOptions();
            resetButton.onClick.AddListener(() =>
            {
                AudioPreferences.Set(1f, 1f, 1f, false);
                DisplayPreferences.SetShake(true);
                DisplayPreferences.SetOpacity(100);
                RefreshOptions();
            });
            abandonButton.onClick.AddListener(() => GameSession.Load(GameSession.TitleScene));
            if (saveTitleButton != null)
            {
                // 튜토리얼 판은 저장하지 않으므로 숨김
                saveTitleButton.gameObject.SetActive(saver != null && GameSession.IsTutorial == false);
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
        }

        void Update()
        {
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

        // 이어하기 바로 아래에 튜토리얼 버튼을 넣고, 그 아래 버튼(옵션·도움말·종료)을 버튼 간격만큼 내림
        // 튜토리얼은 이어하기 저장을 건드리지 않으므로 새 게임 확인 없이 바로 시작함
        void BuildTutorialButton()
        {
            RectTransform continueRect = (RectTransform)continueButton.transform;
            float gap = continueRect.anchoredPosition.y - ((RectTransform)optionsButton.transform).anchoredPosition.y;

            foreach (Button below in new[] { optionsButton, helpButton, quitButton })
            {
                ((RectTransform)below.transform).anchoredPosition -= new Vector2(0f, gap);
            }

            Button tutorial = Instantiate(optionsButton, optionsButton.transform.parent);
            tutorial.name = "Tutorial";
            // 복제하면 씬에 저장된 클릭 연결까지 따라오므로 새로 만듦
            tutorial.onClick = new Button.ButtonClickedEvent();
            tutorial.onClick.AddListener(GameSession.LoadTutorial);
            tutorial.GetComponentInChildren<TMP_Text>().text = Loc.T("menu.tutorial");
            ((RectTransform)tutorial.transform).anchoredPosition = continueRect.anchoredPosition - new Vector2(0f, gap);
            tutorial.transform.SetSiblingIndex(continueButton.transform.GetSiblingIndex() + 1);

            // 판 아래 여백이 거의 없어지므로 판을 반 칸 키움 (위 여백은 그대로 두도록 내용을 1/4칸 올림)
            RectTransform panel = (RectTransform)continueRect.parent;
            panel.sizeDelta += new Vector2(0f, gap * 0.5f);
            foreach (RectTransform child in panel)
            {
                child.anchoredPosition += new Vector2(0f, gap * 0.25f);
            }
        }

        // 이어할 저장이 있으면 사라진다고 확인받고, 없으면 바로 새 게임 시작
        void StartNewGame()
        {
            if (newGamePage != null && new RunSaveStore(RunSaver.SaveDirectory).Exists)
            {
                Show(newGamePage);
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
            if (newGamePage != null)
            {
                newGamePage.SetActive(page == newGamePage);
            }
            backButton.gameObject.SetActive(page == optionsPage || page == helpPage);
            if (home != null)
            {
                home.SetActive(false);
            }
        }

        // 옵션·도움말이면 일시정지 페이지로, 타이틀이거나 일시정지 페이지면 닫음
        void Back()
        {
            AudioPreferences.Save();
            if (titleScene || pausePage.activeSelf)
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

        void RefreshOptions()
        {
            master.SetValueWithoutNotify(AudioPreferences.Master);
            music.SetValueWithoutNotify(AudioPreferences.Music);
            effects.SetValueWithoutNotify(AudioPreferences.Effects);
            mute.SetIsOnWithoutNotify(AudioPreferences.Muted);
            shakeToggle.SetIsOnWithoutNotify(DisplayPreferences.ShakeEnabled);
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
            volumeLabel.text = Loc.F("menu.volume_summary", master.value, music.value, effects.value);
        }
    }
}
