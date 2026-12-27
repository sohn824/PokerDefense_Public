using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * MatchLobbyScreen - 타이틀의 대전 창
     *
     * 창을 열면 서버에 접속하고, 닫으면 끊음 (상대를 찾은 뒤에는 닫을 수 없음)
     * 접속, 상대 찾기, 오류를 창 하나에서 글과 버튼만 바꿔 보여 줌
     * 클래식과 하우스 룰 중 고른 규칙으로 상대를 찾고, 다음에 열 때도 그 규칙으로 시작함
     * 다시 대전하기로 왔으면 창이 열리자마자 상대를 찾음
     * 상대를 찾은 뒤 게임을 여는 일은 MatchSession이 함
     */
    public sealed class MatchLobbyScreen : MonoBehaviour
    {
        // 창 높이 (에디터 배치 도구도 이 값을 씀)
        public const float Height = 900f;

        const string ModeKey = "PokerDefense.MatchMode";

        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text headline;
        [SerializeField] TMP_Text body;

        [Tooltip("상대를 찾기 전에만 보임")]
        [SerializeField] Button classicButton;
        [SerializeField] Button houseButton;

        [Tooltip("상대 찾기, 취소, 다시 시도로 바뀌는 버튼")]
        [SerializeField] Button mainButton;

        [Tooltip("서버에 없는 계정일 때만 보임")]
        [SerializeField] Button newAccountButton;
        [SerializeField] Button closeButton;

        MatchClient client;
        MatchMode mode;
        double queuedAt;
        bool findNow;  // 로그인되는 대로 상대를 찾을지

        // 닫기 버튼 (창을 닫는 일은 MenuScreen이 함)
        public Button CloseButton => closeButton;

        public bool CanClose => client == null
            || (client.State != MatchClientState.Playing && client.State != MatchClientState.Reconnecting) || MatchSession.IsLeaving;

        void Awake()
        {
            mode = PlayerPrefs.GetInt(ModeKey, 0) == (int)MatchMode.HouseRules ? MatchMode.HouseRules : MatchMode.Classic;
            title.text = Loc.T("match.title");
            classicButton.GetComponentInChildren<TMP_Text>().text = ModeName(MatchMode.Classic);
            houseButton.GetComponentInChildren<TMP_Text>().text = ModeName(MatchMode.HouseRules);
            classicButton.onClick.AddListener(() => SelectMode(MatchMode.Classic));
            houseButton.onClick.AddListener(() => SelectMode(MatchMode.HouseRules));
            newAccountButton.GetComponentInChildren<TMP_Text>().text = Loc.T("match.new_account");
            closeButton.GetComponentInChildren<TMP_Text>().text = Loc.T("scene.back");
            mainButton.GetComponent<ButtonSkin>().StyleAction(true);
            newAccountButton.GetComponent<ButtonSkin>().StyleAction(false);
            closeButton.GetComponent<ButtonSkin>().StyleTab(false);
            mainButton.onClick.AddListener(OnMain);
            newAccountButton.onClick.AddListener(() =>
            {
                client.UseNewAccount();
                client.Connect(MatchSession.Now);
            });
        }

        void OnEnable()
        {
            client = MatchSession.Open();
            client.StateChanged += OnStateChanged;
            findNow = MatchSession.ConsumeRematch();
            OnStateChanged();
        }

        // 상대를 찾아 Game 씬으로 넘어갈 때는 접속을 끊지 않음
        void OnDisable()
        {
            client.StateChanged -= OnStateChanged;
            if (CanClose && MatchSession.IsLeaving == false)
            {
                client.Disconnect();
            }
        }

        // 기다린 시간이 1초마다 바뀌므로 찾는 동안에는 계속 다시 씀
        void Update()
        {
            if (client.State == MatchClientState.Queued)
            {
                Refresh();
            }
        }

        static string ModeName(MatchMode mode) => Loc.T(mode == MatchMode.HouseRules ? "menu.house_rules" : "menu.mode_classic");

        void SelectMode(MatchMode selected)
        {
            mode = selected;
            PlayerPrefs.SetInt(ModeKey, (int)mode);
            Refresh();
        }

        void OnMain()
        {
            switch (client.State)
            {
                case MatchClientState.Offline:
                    client.Connect(MatchSession.Now);
                    break;
                case MatchClientState.Idle:
                    client.JoinQueue(mode);
                    break;
                case MatchClientState.Queued:
                    client.LeaveQueue();
                    break;
            }
        }

        void OnStateChanged()
        {
            if (findNow && client.State == MatchClientState.Idle)
            {
                findNow = false;
                client.JoinQueue(mode);
                return;
            }

            if (client.State == MatchClientState.Queued)
            {
                queuedAt = MatchSession.Now;
            }

            Refresh();
        }

        void Refresh()
        {
            string main = null;
            headline.text = Loc.T("match.connecting");
            body.text = string.Empty;
            switch (client.State)
            {
                case MatchClientState.Offline:
                    headline.text = Loc.T("match.offline");
                    body.text = Loc.T(ErrorKey(client.Error));
                    main = Loc.T("match.retry");
                    break;
                case MatchClientState.Idle:
                    MatchTier tier = client.TierOf(mode);
                    headline.text = $"{MatchTierNames.Badge(headline, tier)}{client.Name}   <size=70%>{MatchTierNames.WithRp(tier, client.RpOf(mode))}</size>";
                    body.text = Loc.T(mode == MatchMode.HouseRules ? "match.rules_house" : "match.rules");
                    main = Loc.T("match.find");
                    break;
                case MatchClientState.Queued:
                    int waited = (int)(MatchSession.Now - queuedAt);
                    headline.text = Loc.T("match.finding");
                    body.text = $"{ModeName(mode)}\n{waited / 60}:{waited % 60:00}";
                    main = Loc.T("match.cancel");
                    break;
                case MatchClientState.Playing when MatchSession.IsLeaving == false:
                    MatchMode played = client.Opponent.Mode;
                    headline.text = Loc.T("match.found");
                    body.text = $"{MatchTierNames.Badge(body, client.TierOf(played))}{client.Name}   {MatchTierNames.WithRp(client.TierOf(played), client.RpOf(played))}\nVS\n"
                        + $"{MatchTierNames.Badge(body, client.Opponent.OpponentTier)}{client.Opponent.OpponentName}   {MatchTierNames.WithRp(client.Opponent.OpponentTier, client.Opponent.OpponentRp)}";
                    break;
            }

            mainButton.gameObject.SetActive(main != null);
            if (main != null)
            {
                mainButton.GetComponentInChildren<TMP_Text>().text = main;
            }

            bool idle = client.State == MatchClientState.Idle;
            classicButton.gameObject.SetActive(idle);
            houseButton.gameObject.SetActive(idle);
            classicButton.GetComponent<ButtonSkin>().StyleTab(mode == MatchMode.Classic);
            houseButton.GetComponent<ButtonSkin>().StyleTab(mode == MatchMode.HouseRules);
            newAccountButton.gameObject.SetActive(client.State == MatchClientState.Offline && client.Error == MatchClientError.UnknownAccount);
            closeButton.gameObject.SetActive(CanClose);
        }

        static string ErrorKey(MatchClientError error)
        {
            switch (error)
            {
                case MatchClientError.ServerError: return "match.error_server";
                case MatchClientError.UnknownAccount: return "match.error_unknown_account";
                case MatchClientError.LoggedInElsewhere: return "match.error_elsewhere";
                case MatchClientError.UnsupportedRuleset: return "match.error_update";
                case MatchClientError.AccountFile: return "match.error_account_file";
                default: return "match.error_disconnected";
            }
        }
    }
}
