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

        void Awake()
        {
            panel.GetComponent<Image>().color = UiStyle.WindowShade;
            var frame = panel.transform.Find("ArenaModalFrame").GetComponent<ArenaPanelGraphic>();
            frame.SetFinish(ArenaPanelGraphic.Finish.Window);
            frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = new Vector2(.5f, .5f);
            frame.rectTransform.sizeDelta = new Vector2(980, 1460);
            titleY = 640f;
            titleLabel.rectTransform.anchoredPosition = new Vector2(0, titleY);
            titleLabel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 580);
            titleLabel.color = UiStyle.TitleGold;
            bodyLabel.color = UiStyle.TextBody;
            restartButton.GetComponent<ButtonSkin>().StyleAction(true);
            var back = panel.transform.Find("ReturnTitle");
            if (back != null)
            {
                back.GetComponent<ButtonSkin>().StyleAction(false);
                ((RectTransform)back).sizeDelta = new Vector2(700, 116);
                ((RectTransform)restartButton.transform).sizeDelta = new Vector2(700, 116);
            }
            meter = new DamageMeterView(bodyLabel, 52f);
            restartButton.onClick.AddListener(Restart);
            flow.FlowChanged += Refresh;
            if (reporter != null)
            {
                reporter.StatusChanged += Refresh;
            }

            panel.SetActive(false);
        }

        int? priorBest;

        string ChallengeRecord(int wave)
        {
#if UNITY_EDITOR
            if (flow.UsedDevSkip)
                return Loc.T("result.practice");
#endif
            if (GameSession.IsTutorial)
                return Loc.T("result.practice");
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
                return Loc.T("result.first_record");
            int delta = wave - priorBest.Value;
            return delta > 0 ? Loc.F("result.new_best", delta) : delta == 0 ? Loc.T("result.tie_best") : Loc.F("result.below_best", priorBest, delta);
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
            bool challenge = context.WaveIndex > context.MainWaves;

            titleLabel.text = challenge ? (context.IsAllWavesCleared && context.IsGameOver == false ? Loc.T("result.challenge_done") : Loc.T("result.challenge_end"))
                : cleared ? Loc.T("result.stage_clear") : Loc.T("result.game_over");

            StringBuilder body = new StringBuilder();
            if (challenge)
            {
                body.AppendLine(Loc.F("result.challenge_line", context.WaveIndex, context.TotalWaves, ChallengeRecord(context.WaveIndex)));
                if (context.IsGameOver && flow.LastRound.HasValue)
                {
                    var last = flow.LastRound.Value;
                    string left = EnemyTypeNames.Unresolved(last.Unresolved);
                    body.Append(Loc.F("result.fail_line", last.BossLeft > 0 ? Loc.T("result.boss_alive") : Loc.T("result.life_out"), last.EnemiesLeft));
                    if (flow.RemainingBossRatio.HasValue)
                        body.Append(Loc.F("result.boss_hp", Mathf.CeilToInt(flow.RemainingBossRatio.Value * 100)));
                    body.AppendLine("</color>");
                    if (!string.IsNullOrEmpty(left)) body.AppendLine($"<size=80%>{left}</size>");
                }
                var mvp = stats.Mvp;
                if (mvp.amount > 0) body.AppendLine(Loc.F("result.mvp", mvp.name, mvp.amount));
                string first = stats.FirstMythicWave > 0 ? Loc.F("result.wave_short", stats.FirstMythicWave) : Loc.T("result.no_record");
                body.AppendLine(Loc.F("result.main_clear", context.MainWaves, first));
            }
            else
            {
                body.AppendLine(Loc.F("result.reached", context.WaveIndex, context.MainWaves));
            }
            body.AppendLine(Loc.F("result.best_hand", BestHand(stats)));
            body.AppendLine(Loc.F("result.best_unit", BestUnit(stats)));
            body.AppendLine(Loc.F("result.summons", stats.Summons, stats.Combinations));
            body.Append(Loc.F("result.life", context.Life));

            if (challenge)
            {
                body.Append(Loc.F("result.play_time", Duration(flow.ElapsedSeconds)));
            }
            else if (cleared)
            {
                body.AppendLine();
                body.Append(Loc.F("result.clear_time", Duration(flow.ElapsedSeconds)));
            }
            else if (flow.LastRound.HasValue)
            {
                string left = EnemyTypeNames.Unresolved(flow.LastRound.Value.Unresolved);

                if (string.IsNullOrEmpty(left) == false)
                {
                    body.AppendLine();
                    body.Append(Loc.F("result.last_wave_left", left));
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
                body.Append($"<color={UiStyle.GoldHex}>{DamageMeterText.Summary(lastRound.Value)}</color>");
            }

            meter.ShowHistory(lastRound, flow.RankedDamage(), MeterRows);
            bodyLabel.lineSpacing = 6f;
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
                    return Loc.T("result.rank_sending");
                case RunReportStatus.Sent:
                    return Loc.F("result.rank_sent", reporter.Total, reporter.Rank);
                case RunReportStatus.Offline:
                    return Loc.T("result.rank_offline");
                case RunReportStatus.Rejected:
                    return Loc.T("result.rank_rejected");
                default:
                    return null;
            }
        }

        static string BestHand(RunStats stats)
            => stats.BestHand.HasValue ? HandCategoryNames.Of(stats.BestHand.Value) : "-";

        // 유닛 이름과 희귀도 (랭크가 있는 유닛은 별도 붙임)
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
            return Loc.F("result.duration", total / 60, total % 60);
        }

        static void Restart()
        {
            GameSession.Load(GameSession.GameScene);
        }
    }
}
