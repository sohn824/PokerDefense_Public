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

        // 씬에 놓인 배치 (본문이 제목과 안내 문구 사이보다 길면 이 값에서 늘림)
        Vector2 plateSize;
        float titleY;
        float hintY;

        // 본문이 들어갈 세로 구간 (제목 아래 끝 ~ 안내 문구 위 끝)
        float bodyTop;
        float bodyBottom;

        void Awake()
        {
            flow.RoundSettled += OnRoundSettled;
            dismissArea.onClick.AddListener(Proceed);
            panel.SetActive(false);

            meter = new DamageMeterView(bodyLabel, 62f);
            plateSize = plate.sizeDelta;
            titleY = titleLabel.rectTransform.anchoredPosition.y;
            hintY = hintLabel.rectTransform.anchoredPosition.y;
            bodyTop = titleY - titleLabel.rectTransform.sizeDelta.y * 0.5f;
            bodyBottom = hintY + hintLabel.rectTransform.sizeDelta.y * 0.5f;
        }

        void OnDestroy()
        {
            flow.RoundSettled -= OnRoundSettled;
        }

        void OnRoundSettled(GameFlowController.RoundSummary s)
        {
            reviewing = false;
            Show(s, MeterRows, "탭하여 계속");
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

            titleLabel.text = "피해 기록";
            bodyLabel.text = s.HasValue ? $"웨이브 {s.Value.Wave} · {BodyText(s.Value)}" : "이어서 진행 중인 판의 누적 기록입니다";
            meter.ShowHistory(s, totals, 10);
            hintLabel.text = "탭하여 닫기";
            FitBody();
            panel.SetActive(true);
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
            titleLabel.text = "전투 기록 없음";
            bodyLabel.text = "첫 전투가 끝나면 유닛별 피해가 표시됩니다";
            hintLabel.text = "탭하여 닫기";
            FitBody();

            panel.SetActive(true);
        }

        void Show(GameFlowController.RoundSummary s, int meterRows, string hint)
        {
            titleLabel.text = s.OpensChallenge ? "본편 클리어!"
                : s.Cleared ? $"웨이브 {s.Wave} 클리어" : $"웨이브 {s.Wave} 시간 초과";
            bodyLabel.text = BodyText(s);
            meter.Show(s, meterRows);
            hintLabel.text = hint;
            FitBody();

            panel.SetActive(true);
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

        // 라운드 결과 화면의 본문 문구를 만듦 (전투 결과 요약, 다음 Act 예고, 계속 도전 경고)
        static string BodyText(GameFlowController.RoundSummary s)
        {
            string line;

            if (s.Cleared)
            {
                line = s.JokerGained > 0 ? $"적 전멸 · 조커 +{s.JokerGained}" : "적 전멸";
            }
            else
            {
                line = $"라이프 -{s.LifeLost}";

                string left = EnemyTypeNames.Unresolved(s.Unresolved);

                if (string.IsNullOrEmpty(left) == false)
                {
                    line += $"\n<size=80%>남은 적: {left}</size>";
                }
            }

            line += $"\n<size=82%>{DamageMeterText.Summary(s)}</size>";

            if (s.NextAct > 0)
            {
                line += $"\n<size=80%>다음 · ACT {s.NextAct} · {ActSubtitle(s.NextAct)}</size>";
            }

            if (s.OpensChallenge)
            {
                line += $"\n<color=#FF6B5A><b>경고 · {s.Wave + 1}라운드부터 도전 구간</b>\n<size=85%>적 체력이 크게 오릅니다 · 100라운드까지 버텨 보세요</size></color>";
            }

            return line;
        }

        // 새 Act의 적 예고 문구 (Act 2~5, 그 외는 빈 문자열)
        static string ActSubtitle(int act)
        {
            switch (act)
            {
                case 2:
                    return "여러 종류의 적 출현";
                case 3:
                    return "체력이 높은 적 출현";
                case 4:
                    return "다수의 적 출현";
                case 5:
                    return "총력전 예고";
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
