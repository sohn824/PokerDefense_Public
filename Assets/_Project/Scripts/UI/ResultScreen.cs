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
     * 본편을 깨면 계속 도전 버튼도 보여 주고, 누르면 다음 웨이브부터 이어 감 (버튼은 Awake에서 재시작 버튼을 복제해 만듦)
     * 계속 도전이 끝나면 도전 기록(도달 웨이브)을 보여 줌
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
        DamageMeterView meter;

        // 계속 도전 버튼을 보일 때 두 버튼을 좌우로 벌리는 거리
        const float ButtonSpread = 215f;
        Button continueButton;

        void Awake()
        {
            titleY = titleLabel.rectTransform.anchoredPosition.y;
            meter = new DamageMeterView(bodyLabel, 52f);
            BuildContinueButton();
            restartButton.onClick.AddListener(Restart);
            flow.FlowChanged += Refresh;
            if (reporter != null)
            {
                reporter.StatusChanged += Refresh;
            }

            panel.SetActive(false);
        }

        // 재시작 버튼을 복제해 계속 도전 버튼을 만듦 (모양·크기를 그대로 씀)
        void BuildContinueButton()
        {
            continueButton = Instantiate(restartButton, restartButton.transform.parent);
            continueButton.name = "Continue";
            continueButton.GetComponentInChildren<TMP_Text>().text = "계속 도전";
            continueButton.onClick.AddListener(flow.ContinueChallenge);
            continueButton.gameObject.SetActive(false);
        }

        int? priorBest;

        string ChallengeRecord(int wave)
        {
#if UNITY_EDITOR
            if (flow.UsedDevSkip)
                return "연습 기록";
#endif
            if (GameSession.IsTutorial)
                return "연습 기록";
            const string key = "challenge.best." + RunResult.CurrentRuleset;
            if (!priorBest.HasValue)
            {
                priorBest = PlayerPrefs.GetInt(key, 0);
                if (wave > priorBest.Value)
                {
                    PlayerPrefs.SetInt(key, wave);
                    PlayerPrefs.Save();
                }
            }
            if (priorBest == 0)
                return "첫 도전 기록";
            int delta = wave - priorBest.Value;
            return delta > 0 ? $"기기 신기록 +{delta}" : delta == 0 ? "기기 최고 기록과 동률" : $"기기 최고 {priorBest}W ({delta})";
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
            bool canContinue = flow.CanContinueChallenge;
            bool challenge = context.WaveIndex > context.MainWaves;

            // 계속 도전을 고를 수 있으면 두 버튼을 좌우로 나란히 둠
            continueButton.gameObject.SetActive(canContinue);
            PlaceButton(restartButton, canContinue ? -ButtonSpread : 0f);
            PlaceButton(continueButton, ButtonSpread);

            titleLabel.text = challenge ? (context.IsAllWavesCleared && context.IsGameOver == false ? "도전 완료" : "도전 종료")
                : cleared ? "스테이지 클리어" : "게임 오버";

            StringBuilder body = new StringBuilder();
            if (challenge)
            {
                body.AppendLine($"<color=#EBC787>도전 {context.WaveIndex} / {context.TotalWaves}W · {ChallengeRecord(context.WaveIndex)}</color>");
                if (context.IsGameOver && flow.LastRound.HasValue)
                {
                    var last = flow.LastRound.Value;
                    string left = EnemyTypeNames.Unresolved(last.Unresolved);
                    body.Append($"<color=#FFAC99>{(last.BossLeft > 0 ? "보스 생존" : "라이프 소진")} · 남은 적 {last.EnemiesLeft}기");
                    if (flow.RemainingBossRatio.HasValue)
                        body.Append($" · 보스 체력 {Mathf.CeilToInt(flow.RemainingBossRatio.Value * 100)}%");
                    body.AppendLine("</color>");
                    if (!string.IsNullOrEmpty(left)) body.AppendLine($"<size=80%>{left}</size>");
                }
                var mvp = stats.Mvp;
                if (mvp.amount > 0) body.AppendLine($"누적 피해 1위   {mvp.name} · {mvp.amount:N0}");
                string first = stats.FirstMythicWave > 0 ? $"{stats.FirstMythicWave}W" : "기록 없음";
                body.AppendLine($"본편 {context.MainWaves}W 클리어 · 첫 신화 {first}");
            }
            else
            {
                body.AppendLine($"도달 웨이브   {context.WaveIndex} / {context.MainWaves}");
            }
            body.AppendLine($"직접 만든 최고 족보   {BestHand(stats)}");
            body.AppendLine($"최고 유닛   {BestUnit(stats)}");
            body.AppendLine($"총 소환   {stats.Summons}회 · 조합   {stats.Combinations}회");
            body.Append($"남은 라이프   {context.Life}");

            if (challenge)
            {
                body.Append($" · 플레이 {Duration(flow.ElapsedSeconds)}");
            }
            else if (cleared)
            {
                body.AppendLine();
                body.Append($"클리어 시간   {Duration(flow.ElapsedSeconds)}");
                if (canContinue)
                {
                    body.AppendLine();
                    body.Append($"<color=#EBC787>계속 도전하면 {context.MainWaves + 1}~{context.TotalWaves}웨이브에 도전합니다</color>");
                }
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

            var lastRound = flow.LastRound;
            if (lastRound.HasValue)
            {
                body.AppendLine();
                body.Append($"<color=#EBC787>{DamageMeterText.Summary(lastRound.Value)}</color>");
            }

            meter.ShowHistory(lastRound, flow.RankedDamage(), MeterRows);
            bodyLabel.lineSpacing = 0f;
            bodyLabel.text = body.ToString();
            FitResult(challenge);
        }

        // 버튼 위에 딜미터 공간을 먼저 확보하고 남은 높이에 결과 요약을 맞춘다.
        void FitResult(bool challenge)
        {
            RectTransform body = bodyLabel.rectTransform;
            RectTransform button = (RectTransform)restartButton.transform;
            float bottom = button.anchoredPosition.y + button.sizeDelta.y * 0.5f + 22f;
            float top = titleY - TitleGap;
            float available = top - bottom - meter.Height;
            bodyLabel.enableAutoSizing = true;
            bodyLabel.fontSizeMin = 22f;
            bodyLabel.fontSizeMax = challenge ? 33f : 38f;
            body.sizeDelta = new Vector2(body.sizeDelta.x, available);
            body.anchoredPosition = new Vector2(0f, top - available * 0.5f);
            meter.SetTop(bottom + meter.Height);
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

        static void PlaceButton(Button button, float x)
        {
            RectTransform rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
        }

        static void Restart()
        {
            GameSession.Load(GameSession.GameScene);
        }
    }
}
