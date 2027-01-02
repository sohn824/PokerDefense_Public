using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * RoundBreakScreen
     *
     * 전투가 끝나면 라운드 결과 화면을 띄우고, 닫힐 때 다음 라운드로 넘기는 클래스
     * 딜미터를 읽을 수 있게 자동으로 닫지 않고 탭해야 닫힘
     * 대전에서는 두 사람의 전투가 모두 끝나면 잃은 라이프를 나란히 보여 주고, 서버가 다음 웨이브를 시작하면 저절로 닫힘
     * 교체·배치 단계에서 딜미터 버튼(RoundRecap)을 누르면 다시 열림 (이때는 닫아도 라운드를 넘기지 않음)
     */
    public sealed class RoundBreakScreen : MonoBehaviour
    {
        // 전투 직후 결과 화면에 보여줄 딜미터 줄 수 (다시 열 때는 보드 유닛 전부)
        const int MeterRows = 3;

        [SerializeField] GameFlowController flow;
        [SerializeField] GameObject panel;

        [Tooltip("본문이 길어지면 함께 늘리는 배경 판")]
        [SerializeField] RectTransform plate;
        [SerializeField] Button dismissArea;
        [SerializeField] TMP_Text titleLabel;
        [SerializeField] TMP_Text bodyLabel;
        [SerializeField] TMP_Text hintLabel;

        // 직전 전투를 다시 연 상태인지 (닫아도 DismissBreak를 부르지 않음)
        bool reviewing;
        DamageMeterView meter;

        // 대전 - 이번 웨이브에 내가 잃은 라이프
        int matchDamage;

        // 씬에 놓인 배치 (본문이 제목과 안내 문구 사이보다 길면 이 값에서 늘림)
        Vector2 plateSize;
        float titleY;
        float hintY;

        // 본문이 들어갈 세로 구간 (제목 아래 끝 ~ 안내 문구 위 끝)
        float bodyTop;
        float bodyBottom;

        void Awake()
        {
            panel.GetComponent<Image>().color = UiStyle.WindowShade;
            plate.GetComponentInChildren<ArenaPanelGraphic>(true).SetFinish(ArenaPanelGraphic.Finish.Window);
            titleLabel.color = UiStyle.TitleGold;
            hintLabel.color = UiStyle.TitleGold;
            bodyLabel.color = UiStyle.TextBody;
            flow.RoundSettled += OnRoundSettled;
            flow.FlowChanged += OnFlowChanged;
            flow.HousePickRequested += OnFlowChanged;
            dismissArea.onClick.AddListener(Proceed);
            panel.SetActive(false);

            // 결과 화면을 상단 바로가기 버튼보다 위, 메뉴와 안내창보다 아래에 그림
            panel.AddComponent<Canvas>();
            panel.AddComponent<GraphicRaycaster>();

            meter = new DamageMeterView(bodyLabel, 62f);
            plateSize = plate.sizeDelta;
            titleY = titleLabel.rectTransform.anchoredPosition.y;
            hintY = hintLabel.rectTransform.anchoredPosition.y;
            bodyTop = plateSize.y * .5f - 182f;
            bodyBottom = hintY + hintLabel.rectTransform.sizeDelta.y * 0.5f;
        }

        void OpenPanel()
        {
            panel.SetActive(true);
            var overlay = panel.GetComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 100;
        }

        void OnDestroy()
        {
            flow.RoundSettled -= OnRoundSettled;
            flow.FlowChanged -= OnFlowChanged;
            flow.HousePickRequested -= OnFlowChanged;
        }

        // 대전 - 새 라운드가 열리거나 하우스 룰 카드를 고를 차례인데 결과 화면이 남아 있으면 닫음
        void OnFlowChanged()
        {
            if (GameSession.IsMatch)
            {
                panel.SetActive(false);
            }
        }

        void Update()
        {
            if (GameSession.IsMatch && panel.activeSelf && reviewing == false)
            {
                hintLabel.text = MatchHint();
            }
        }

        string MatchHint()
        {
            uint? opponent = MatchSession.Client.OpponentWaveDamage;
            return opponent.HasValue ? Loc.F("match.break_compare", matchDamage, opponent.Value) : Loc.T("match.break_waiting");
        }

        void OnRoundSettled(GameFlowController.RoundSummary s)
        {
            reviewing = false;
            matchDamage = s.LifeLost;
            Show(s, MeterRows, GameSession.IsMatch ? MatchHint() : Loc.T("break.tap_continue"));
        }

        // 교체·배치 단계에서 직전 전투 결과를 다시 띄움 (딜미터는 보드 유닛 전부)
        public void ShowReview(GameFlowController.RoundSummary? s)
        {
            if (panel.activeSelf)
            {
                return;
            }

            reviewing = true;
            var totals = flow.RankedDamage();
            if (!s.HasValue && totals.Length == 0)
            {
                ShowNoRecord();
                return;
            }

            titleLabel.text = Loc.T("break.review_title");
            bodyLabel.text = s.HasValue ? Loc.F("break.review_body", s.Value.Wave, BodyText(s.Value)) : Loc.T("break.review_resumed");
            meter.ShowHistory(s, totals, 10);
            hintLabel.text = Loc.T("break.tap_close");
            FitBody();
            OpenPanel();
        }

        // 직전 전투가 없는 1라운드에 딜미터 버튼을 누르면 기록이 없다는 안내를 띄움
        public void ShowNoRecord()
        {
            if (panel.activeSelf)
            {
                return;
            }

            reviewing = true;
            meter.Show(null, 0);
            titleLabel.text = Loc.T("break.no_record_title");
            bodyLabel.text = Loc.T("break.no_record_body");
            hintLabel.text = Loc.T("break.tap_close");
            FitBody();

            OpenPanel();
        }

        void Show(GameFlowController.RoundSummary s, int meterRows, string hint)
        {
            titleLabel.text = s.Cleared ? Loc.F("break.wave_clear", s.Wave) : Loc.F("break.wave_timeout", s.Wave);
            bodyLabel.text = BodyText(s);
            meter.Show(s, meterRows);
            hintLabel.text = hint;
            FitBody();

            OpenPanel();
        }

        // 본문을 제목과 안내 문구 사이에 두고, 넘치면 넘친 만큼 판을 늘려 제목은 위로, 안내 문구는 아래로 밀어냄
        void FitBody()
        {
            RectTransform body = bodyLabel.rectTransform;
            float space = bodyTop - bodyBottom;
            float extra = Mathf.Max(0f, bodyLabel.GetPreferredValues(bodyLabel.text, body.sizeDelta.x, 0f).y + meter.Height + 18f - space);

            plate.sizeDelta = new Vector2(plateSize.x, plateSize.y + extra);
            body.anchoredPosition = new Vector2(body.anchoredPosition.x, (bodyTop + bodyBottom + meter.Height) * 0.5f);
            body.sizeDelta = new Vector2(body.sizeDelta.x, space + extra - meter.Height);
            meter.SetTop(bodyBottom - extra * 0.5f + meter.Height);
            titleLabel.rectTransform.anchoredPosition = new Vector2(titleLabel.rectTransform.anchoredPosition.x, titleY + extra * 0.5f);
            hintLabel.rectTransform.anchoredPosition = new Vector2(hintLabel.rectTransform.anchoredPosition.x, hintY - extra * 0.5f);
        }

        // 라운드 결과 화면의 본문 문구를 만듦 (전투 결과 요약, 다음 Act 예고, 난이도 급상승 경고)
        static string BodyText(GameFlowController.RoundSummary s)
        {
            string line;

            if (s.Cleared)
            {
                line = s.JokerGained > 0 ? Loc.F("break.wiped_joker", s.JokerGained) : Loc.T("break.wiped");
            }
            else
            {
                line = Loc.F("break.life_lost", s.LifeLost);

                if (s.JokerGained > 0)
                {
                    line += Loc.F("break.loss_joker", s.JokerGained);
                }

                if (s.ReEntered)
                {
                    line += Loc.T("break.re_entry");
                }

                string left = EnemyTypeNames.Unresolved(s.Unresolved);

                if (string.IsNullOrEmpty(left) == false)
                {
                    line += Loc.F("break.left", left) + AdviceText(s);
                }
            }

            line += $"\n<size=82%>{DamageMeterText.Summary(s)}</size>";

            if (s.NextAct > 0)
            {
                line += Loc.F("break.next_act", s.NextAct, ActSubtitle(s.NextAct));
            }

            if (s.SurgeAhead)
            {
                line += Loc.F("break.surge_warning", s.Wave + 1);
            }

            return line;
        }

        // 가장 많이 남은 적의 특성과 유리한 공격 방식 (따로 없는 적이면 빈 문자열)
        static string AdviceText(GameFlowController.RoundSummary s)
        {
            CombatContext.UnresolvedCount most = s.Unresolved[0];

            for (int i = 1; i < s.Unresolved.Count; i++)
            {
                if (s.Unresolved[i].Total > most.Total)
                {
                    most = s.Unresolved[i];
                }
            }

            string advice = EnemyTypeNames.AdviceOf(most.Type);
            return string.IsNullOrEmpty(advice) ? string.Empty : Loc.F("break.left_advice", EnemyTypeNames.Of(most.Type), advice);
        }

        // 새 Act의 적 예고 문구 (Act 2~5, 그 외는 빈 문자열)
        static string ActSubtitle(int act)
        {
            switch (act)
            {
                case 2:
                    return Loc.T("break.act2");
                case 3:
                    return Loc.T("break.act3");
                case 4:
                    return Loc.T("break.act4");
                case 5:
                    return Loc.T("break.act5");
                default:
                    return string.Empty;
            }
        }

        // 패널을 닫고, 전투 직후라면 DismissBreak로 다음 라운드 시작 (이미 닫혔으면 무시)
        void Proceed()
        {
            if (panel.activeSelf == false)
            {
                return;
            }

            panel.SetActive(false);

            if (reviewing == false)
            {
                flow.DismissBreak();
            }
        }
    }
}
