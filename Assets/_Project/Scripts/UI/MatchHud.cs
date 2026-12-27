using PokerDefense.Game;
using TMPro;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * MatchHud - 대전 판에만 보이는 상대 줄과 준비 시간 (대전 판이 아니면 숨김)
     *
     * 상대 줄 - 길과 상태판 사이에 상대 이름, 라이프, 지금 하는 일을 한 줄로 보여 줌
     * 준비 시간 - 배속을 쓸 수 없으므로 배속 버튼 자리에 보여 줌, 다 쓰면 빨간색으로 추가 시간을 셈
     */
    public sealed class MatchHud : MonoBehaviour
    {
        // 서버가 끊긴 사람을 기다리는 시간(초), MatchRules.h의 reconnect와 같은 값
        const double ReconnectSeconds = 30;

        // 추가 시간을 세는 글자색
        static readonly Color BankColor = new Color32(240, 112, 92, 255);

        [SerializeField] GameObject opponentLine;
        [SerializeField] TMP_Text opponentLabel;
        [SerializeField] TMP_Text timerLabel;
        [SerializeField] GameObject speedButton;

        MatchClient client;
        double opponentLostAt = -1;  // 상대의 연결이 끊긴 것을 안 시각, 이어져 있으면 -1

        void Awake()
        {
            bool match = GameSession.IsMatch;
            enabled = match;
            opponentLine.SetActive(match);
            timerLabel.gameObject.SetActive(match);
            if (match)
            {
                client = MatchSession.Client;
                speedButton.SetActive(false);
            }
        }

        void Update()
        {
            // 대전이 끝남 (결과 화면이 떠 있음)
            if (client.Wave == null)
            {
                return;
            }

            timerLabel.text = TimerText();
            opponentLabel.text = OpponentText();
        }

        string TimerText()
        {
            if (client.IsReady || client.IsCombatStarted)
            {
                return string.Empty;
            }

            double left = client.PrepareEndsAt - MatchSession.Now;
            bool bank = left <= 0;
            if (bank)
            {
                left = System.Math.Max(0, client.BankEndsAt - MatchSession.Now);
            }

            timerLabel.color = bank ? BankColor : UiStyle.TextPrimary;
            return Mathf.CeilToInt((float)left).ToString();
        }

        string OpponentText()
        {
            MatchOpponentState state = client.OpponentState;
            string name = client.Opponent.OpponentName;
            return state == null ? name : Loc.F("match.opponent", name, state.Life, StatusText(state));
        }

        string StatusText(MatchOpponentState state)
        {
            if (state.Connected)
            {
                opponentLostAt = -1;
            }
            else
            {
                if (opponentLostAt < 0)
                {
                    opponentLostAt = MatchSession.Now;
                }

                double left = System.Math.Max(0, ReconnectSeconds - (MatchSession.Now - opponentLostAt));
                return Loc.F("match.state_lost", Mathf.CeilToInt((float)left));
            }

            if (client.HouseOffer != null)
            {
                return Loc.T(state.Picked ? "match.state_card_picked" : "match.state_card_picking");
            }

            // 상대가 손패를 확정하기 전까지는 이번에 고른 하우스 룰 카드를 보여 줌
            if (client.LastHouseTurn != null && state.Confirmed == false && client.OpponentWaveDamage.HasValue == false)
            {
                int card = client.LastHouseTurn.OpponentCard;
                return card == MatchHouseTurn.NoCard ? Loc.T("match.state_no_card")
                    : Loc.F("match.state_card", HouseCardText.Name(HouseCard.All[card].Id));
            }

            string status = Loc.T(client.OpponentWaveDamage.HasValue ? "match.state_settled"
                : client.IsCombatStarted ? "match.state_fighting"
                : state.Ready ? "match.state_ready"
                : state.Confirmed ? "match.state_confirmed"
                : "match.state_picking");
            return client.OpponentHand == null ? status : $"{status} ({HandCategoryNames.Of(client.OpponentHand.Category)})";
        }
    }
}
