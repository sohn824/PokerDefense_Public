using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * MatchResultScreen - 대전 판의 결과 화면과 끊김 안내 (대전 판이 아니면 꺼짐)
     *
     * 결과 화면 - 승패와 이유, 바뀐 RP와 계급, 두 사람의 기록 비교, 웨이브별 라이프를 보여 줌 (승부를 가른 줄은 금색)
     * 끊김 안내 - 내 연결이 끊긴 동안 화면 위쪽에 남은 시간을 띄움, 게임은 그대로 할 수 있음
     * 열려 있던 창까지 모두 덮도록 다른 캔버스보다 위에 있음
     */
    public sealed class MatchResultScreen : MonoBehaviour
    {
        // 창 높이 (에디터 배치 도구도 이 값을 씀)
        public const float Height = 1340f;

        // 비교표의 줄 간격 (글꼴이 달라도 세 열의 줄이 나란하도록 고정함)
        const string RowHeight = "<line-height=68>";

        // 웨이브별 라이프 막대
        const float BarLeft = -275f;
        const float BarStep = 46f;
        const float BarWidth = 36f;
        const float BarHeight = 90f;

        [SerializeField] MatchDirector director;
        [SerializeField] GameObject reconnectBanner;
        [SerializeField] TMP_Text reconnectLabel;
        [SerializeField] GameObject overlay;
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text reason;
        [SerializeField] TMP_Text rp;

        [Tooltip("비교표의 세 열 - 나, 항목 이름, 상대")]
        [SerializeField] TMP_Text mine;
        [SerializeField] TMP_Text rows;
        [SerializeField] TMP_Text opponent;

        [Tooltip("웨이브별 라이프 - 제목과 두 줄의 이름, 막대는 이름 옆에 코드로 만듦")]
        [SerializeField] TMP_Text barsTitle;
        [SerializeField] TMP_Text myBars;
        [SerializeField] TMP_Text opponentBars;
        [SerializeField] Button rematchButton;
        [SerializeField] Button titleButton;

        void Awake()
        {
            overlay.SetActive(false);
            reconnectBanner.SetActive(false);
            if (GameSession.IsMatch == false)
            {
                gameObject.SetActive(false);
                return;
            }

            rematchButton.GetComponent<ButtonSkin>().StyleAction(true);
            titleButton.GetComponent<ButtonSkin>().StyleAction(false);
            rematchButton.GetComponentInChildren<TMP_Text>().text = Loc.T("match.rematch");
            titleButton.GetComponentInChildren<TMP_Text>().text = Loc.T("scene.to_title");
            rematchButton.onClick.AddListener(MatchSession.Rematch);
            titleButton.onClick.AddListener(() =>
            {
                MatchSession.Client.Disconnect();
                GameSession.Load(GameSession.TitleScene);
            });
        }

        void Update()
        {
            if (overlay.activeSelf)
            {
                return;
            }

            MatchClient client = MatchSession.Client;
            bool reconnecting = client.State == MatchClientState.Reconnecting;
            reconnectBanner.SetActive(reconnecting);
            if (reconnecting)
            {
                double left = System.Math.Max(0, client.ReconnectEndsAt - MatchSession.Now);
                reconnectLabel.text = Loc.F("match.reconnecting", Mathf.CeilToInt((float)left));
            }

            if (MatchSession.IsEnded)
            {
                Show(MatchSession.Result);
            }
        }

        // result - 끊긴 사이에 끝나 결과를 모르면 null
        void Show(MatchResult result)
        {
            GameSession.SetPaused(true);
            overlay.SetActive(true);
            title.text = Loc.T(TitleKey(result));
            reason.text = Loc.T(ReasonKey(result));
            rp.text = RpText(result);
            rematchButton.gameObject.SetActive(result != null);

            MatchOpponentState other = director.Opponent;
            int decided = result == null ? -1
                : result.Reason == MatchEndReason.Life || result.Reason == MatchEndReason.LifeLeft ? 0
                : result.Reason == MatchEndReason.Damage ? 1
                : result.Reason == MatchEndReason.CombatTime ? 2 : -1;
            rows.text = Column("", decided, Loc.T("match.result_life"), Loc.T("match.result_damage_row"), Loc.T("match.result_time_row"));
            mine.text = Column(MatchSession.Client.Name, decided, director.Life.ToString(), director.TotalDamage.ToString(), Seconds(director.TotalCombatMs));
            opponent.text = Column(MatchSession.OpponentName, decided, other.Life.ToString(), other.TotalDamage.ToString(), Seconds(other.TotalCombatMs));

            barsTitle.text = Loc.T("match.result_waves");
            myBars.text = Loc.T("match.result_me");
            opponentBars.text = Loc.T("match.result_opponent");
            BuildBars(myBars.rectTransform, director.LifeByWave, UiStyle.SliderFill);
            BuildBars(opponentBars.rectTransform, director.OpponentLifeByWave, UiStyle.TextMuted);
        }

        // 계급이 바뀌었으면 승급이나 강등으로 적음
        string RpText(MatchResult result)
        {
            if (result == null)
            {
                return string.Empty;
            }

            string tier = MatchTierNames.Of(result.TierAfter);
            string change = result.TierAfter > result.TierBefore ? Loc.F("match.tier_up", tier)
                : result.TierAfter < result.TierBefore ? Loc.F("match.tier_down", tier) : tier;
            return MatchTierNames.Badge(rp, result.TierAfter)
                + $"<color={UiStyle.GoldHex}>{change}</color>   {result.RpAfter} RP ({(long)result.RpAfter - result.RpBefore:+0;-0;0})";
        }

        // 첫 줄은 이름, 그 아래 세 줄 중 승부를 가른 줄(decided)만 금색
        static string Column(string header, int decided, params string[] lines)
        {
            string text = $"{RowHeight}<color={UiStyle.MutedHex}>{header}</color>";
            for (int i = 0; i < lines.Length; i++)
            {
                text += "\n" + (i == decided ? $"<color={UiStyle.GoldHex}>{lines[i]}</color>" : lines[i]);
            }

            return text;
        }

        static string Seconds(uint ms) => Loc.F("match.result_seconds", ms / 1000f);

        // 한 웨이브에 막대 하나, 진행하지 않은 웨이브는 어두운 칸만 남김
        static void BuildBars(RectTransform row, int[] lives, Color color)
        {
            for (int i = 0; i < lives.Length; i++)
            {
                bool played = lives[i] >= 0;
                float x = BarLeft + BarStep * i;
                NewBar(row, x, BarHeight, played ? UiStyle.TabSelected : UiStyle.RowEven);
                if (lives[i] > 0)
                {
                    NewBar(row, x, BarHeight * lives[i] / StageController.MatchLife, color);
                }
            }
        }

        static void NewBar(RectTransform row, float x, float height, Color color)
        {
            Image bar = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            bar.color = color;
            bar.raycastTarget = false;
            RectTransform rect = bar.rectTransform;
            rect.SetParent(row, false);

            // 줄 이름은 창 왼쪽에 있으므로 막대는 창 가운데를 기준으로 놓음
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(x - row.anchoredPosition.x, 0f);
            rect.sizeDelta = new Vector2(BarWidth, height);
        }

        static string TitleKey(MatchResult result)
        {
            switch (result?.Outcome)
            {
                case MatchOutcome.Win: return "match.result_win";
                case MatchOutcome.Lose: return "match.result_lose";
                case MatchOutcome.Draw: return "match.result_draw";
                case MatchOutcome.Void: return "match.result_void";
                default: return "match.result_unknown";
            }
        }

        static string ReasonKey(MatchResult result)
        {
            if (result == null)
            {
                return "match.reason_unknown";
            }

            if (result.Outcome == MatchOutcome.Draw)
            {
                return "match.reason_draw";
            }

            if (result.Outcome == MatchOutcome.Void)
            {
                return "match.reason_void";
            }

            bool won = result.Outcome == MatchOutcome.Win;
            switch (result.Reason)
            {
                case MatchEndReason.Life: return won ? "match.reason_life_win" : "match.reason_life_lose";
                case MatchEndReason.LifeLeft: return "match.reason_life_left";
                case MatchEndReason.Damage: return "match.reason_damage";
                case MatchEndReason.CombatTime: return "match.reason_time";
                case MatchEndReason.Surrender: return won ? "match.reason_surrender_win" : "match.reason_surrender_lose";
                case MatchEndReason.Disconnected: return won ? "match.reason_lost_win" : "match.reason_lost_lose";
                default: return won ? "match.reason_invalid_win" : "match.reason_invalid_lose";
            }
        }
    }
}
