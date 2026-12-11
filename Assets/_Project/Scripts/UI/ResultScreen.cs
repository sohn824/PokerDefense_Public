using System.Text;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * ResultScreen
     *
     * 게임이 끝나면(클리어 또는 게임 오버) 이번 판 결과를 보여주고, 재시작 버튼으로 새 판을 시작함
     *
     * 재시작하면 이번 판의 진행 상태(웨이브·라이프·덱·보드의 유닛과 적 등)를 하나씩 되돌리지 않고
     * Game 씬을 다시 로드해 통째로 새로 만듦 (상태가 늘어날 때 초기화 누락 방지)
     */
    public sealed class ResultScreen : MonoBehaviour
    {
        // 마지막 전투 딜미터 줄 수 (아래 버튼과 겹치지 않는 만큼)
        const int MeterRows = 5;

        [SerializeField] GameFlowController flow;
        [SerializeField] StageController stage;
        [SerializeField] GameObject panel;
        [SerializeField] TMP_Text titleLabel;
        [SerializeField] TMP_Text bodyLabel;
        [SerializeField] Button restartButton;
        [SerializeField] RunReporter reporter;  // 없으면 랭킹 줄을 표시하지 않음

        // 본문과 제목 중심 사이의 최소 간격, 씬에 놓인 제목 높이
        const float TitleGap = 90f;
        float titleY;

        void Awake()
        {
            titleY = titleLabel.rectTransform.anchoredPosition.y;
            restartButton.onClick.AddListener(Restart);
            flow.FlowChanged += Refresh;
            if (reporter != null)
            {
                reporter.StatusChanged += Refresh;
            }

            panel.SetActive(false);
        }

        void Refresh()
        {
            panel.SetActive(flow.IsFinished);

            if (flow.IsFinished == false)
            {
                return;
            }

            StageContext context = stage.Stage;
            RunStats stats = stage.Stats;
            bool cleared = context.IsCleared;

            titleLabel.text = cleared ? "스테이지 클리어" : "게임 오버";

            StringBuilder body = new StringBuilder();
            body.AppendLine($"도달 웨이브   {context.WaveIndex} / {context.TotalWaves}");
            body.AppendLine($"직접 만든 최고 족보   {BestHand(stats)}");
            body.AppendLine($"최고 유닛   {BestUnit(stats)}");
            body.AppendLine($"총 소환   {stats.Summons}회 · 조합   {stats.Combinations}회");
            body.Append($"남은 라이프   {context.Life}");

            if (cleared)
            {
                body.AppendLine();
                body.Append($"클리어 시간   {Duration(flow.ElapsedSeconds)}");
            }
            else if (flow.LastRound.HasValue)
            {
                string left = EnemyTypeNames.Unresolved(flow.LastRound.Value.Unresolved);

                if (string.IsNullOrEmpty(left) == false)
                {
                    body.AppendLine();
                    body.Append($"마지막 웨이브   남은 적 {left}");
                }
            }

            string ranking = RankingLine();
            if (ranking != null)
            {
                body.AppendLine();
                body.Append(ranking);
            }

            // 마지막 전투의 딜미터 (본문 줄 간격이 넓어 이 부분만 줄 높이를 줄임)
            if (flow.LastRound.HasValue)
            {
                string meter = DamageMeterText.Lines(flow.LastRound.Value.Damage, MeterRows);
                if (meter.Length > 0)
                {
                    body.AppendLine();
                    body.Append($"<size=60%><line-height=110%>\n마지막 전투 유닛별 피해\n{meter}</line-height></size>");
                }
            }

            bodyLabel.text = body.ToString();
            FitTitle();
        }

        // 본문은 가운데를 기준으로 위아래로 늘어나므로, 줄이 많으면 제목을 위로 밀어냄
        void FitTitle()
        {
            RectTransform body = bodyLabel.rectTransform;
            float height = bodyLabel.GetPreferredValues(bodyLabel.text, body.rect.width, 0f).y;
            RectTransform title = titleLabel.rectTransform;
            title.anchoredPosition = new Vector2(title.anchoredPosition.x,
                Mathf.Max(titleY, body.anchoredPosition.y + height * 0.5f + TitleGap));
        }

        // RankingLine - 결과 화면에 넣을 랭킹 줄 문구를 만듦
        // 보여줄 상태가 아니면 null (RunReporter가 없거나 None·Disabled·Skipped일 때)
        string RankingLine()
        {
            if (reporter == null)
            {
                return null;
            }

            switch (reporter.Status)
            {
                case RunReportStatus.Sending:
                    return "랭킹   기록 전송 중...";
                case RunReportStatus.Sent:
                    return $"랭킹   기록 {reporter.Total}개 중 {reporter.Rank}위";
                case RunReportStatus.Offline:
                    return "랭킹   서버 연결 실패 · 다음에 다시 전송";
                case RunReportStatus.Rejected:
                    return "랭킹   서버가 기록을 받지 않음";
                default:
                    return null;
            }
        }

        static string BestHand(RunStats stats)
            => stats.BestHand.HasValue ? HandCategoryNames.Of(stats.BestHand.Value) : "-";

        // 유닛 이름과 희귀도 (성급이 있는 유닛은 별도 붙임)
        static string BestUnit(RunStats stats)
        {
            UnitInstance unit = stats.BestUnit;

            if (unit == null)
            {
                return "-";
            }

            string star = unit.HasStars ? $" {unit.GradeLabel}" : "";
            return $"{unit.Definition.DisplayName}{star} · {UnitRarityNames.Tag(unit.Definition.Rarity)}";
        }

        static string Duration(float seconds)
        {
            int total = Mathf.RoundToInt(seconds);
            return $"{total / 60}분 {total % 60}초";
        }

        static void Restart()
        {
            GameSession.Load(GameSession.GameScene);
        }
    }
}
