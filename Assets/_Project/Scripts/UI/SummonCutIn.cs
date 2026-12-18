using PokerDefense.Game;
using PokerDefense.Poker;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * SummonCutIn
     *
     * 족보 소환 또는 이종 조합 결과 유닛의 원화와 이름을 보여주는 공통 화면
     * 유닛별 원화·문구·색·배치는 SummonVisualTable에서 읽고, 등록되지 않은 유닛은 건너뜀
     * 원화 등장 -> 유지 -> 페이드아웃 순으로 재생하고, 탭하면 닫음
     * 메뉴·안내창이 열리면 숨겼다가 닫힌 뒤 이어서 재생
     *
     * 구독 - RoundController.Evaluated(족보 확정), PhaseChanged(새 라운드에서 닫음)
     * PlacementController.Placed(Combined일 때만 조합 컷인을 재생함)
     * PlacementController.DevSummoned(에디터 전용, DevMode 조합 유닛 소환)
     */
    public sealed class SummonCutIn : MonoBehaviour
    {
        const float Duration = 1.4f;
        const float EnterSeconds = 0.24f;
        const float FadeStart = 1.05f;

        [SerializeField] RoundController round;
        [SerializeField] HandUnitTable unitTable;
        [SerializeField] PlacementController placement;
        [SerializeField] SummonVisualTable visuals;
        [SerializeField] Image portraitImage;
        [SerializeField] TMP_Text categoryLabel;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text subtitleLabel;
        [SerializeField] ArenaPanelGraphic nameplate;
        [SerializeField] GameObject panel;
        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform portrait;
        [SerializeField] RectTransform banner;
        [SerializeField] Image flash;
        [SerializeField] SummonBurstGraphic burst;
        [SerializeField] Button dismiss;

        float elapsed;
        bool showing;
        SummonVisualTable.Entry current;

        void Awake()
        {
            dismiss.onClick.AddListener(Dismiss);
            Close();
        }

        void OnEnable()
        {
            round.Evaluated += OnEvaluated;
            if (placement != null) placement.Placed += OnPlaced;
            round.PhaseChanged += OnPhaseChanged;
#if UNITY_EDITOR
            if (placement != null) placement.DevSummoned += OnDevSummoned;
#endif
        }

        void OnDisable()
        {
            round.Evaluated -= OnEvaluated;
            if (placement != null) placement.Placed -= OnPlaced;
            round.PhaseChanged -= OnPhaseChanged;
#if UNITY_EDITOR
            if (placement != null) placement.DevSummoned -= OnDevSummoned;
#endif
            Close();
        }

        void OnDestroy()
        {
            dismiss.onClick.RemoveListener(Dismiss);
        }

        void OnEvaluated(HandResult result)
        {
            if (round.IsRestoring || GameSession.IsLoading)
            {
                return;
            }

            ShowUnit(unitTable.GetDefinition(result.Category), HandCategoryNames.Of(result.Category));
        }

        void OnPlaced(int index, PlacementResult result)
        {
            if (result == PlacementResult.Combined)
            {
                AudioManager.Instance?.Play(AudioManager.Sfx.UnitSummon);
                ShowUnit(placement.Board[index].Definition, Loc.T("cutin.combination"));
            }
        }

#if UNITY_EDITOR
        // DevMode 조합 유닛 소환 - 손패 확정으로 뜬 족보 컷인을 조합 컷인으로 바꿈
        void OnDevSummoned(UnitDefinition unit)
        {
            ShowUnit(unit, Loc.T("cutin.combination"));
        }
#endif

        // 족보 소환과 조합 소환이 같은 원화·배너 연출을 사용함
        void ShowUnit(UnitDefinition unit, string category)
        {
            Close();
            if (visuals == null || visuals.TryGet(unit, out current) == false)
            {
                return;
            }

            portraitImage.sprite = current.portrait;
            // 족보 이름 앞에 희귀도를 등급색으로 붙임 (족보 이름은 유닛 강조색)
            categoryLabel.text = $"{UnitRarityNames.Tag(unit.Rarity)} · {category}";
            categoryLabel.color = current.accent;
            nameLabel.text = string.IsNullOrWhiteSpace(current.DisplayName) ? unit.DisplayName : current.DisplayName;
            subtitleLabel.text = current.Subtitle;
            nameplate.Configure(new Color(0.025f, 0.02f, 0.02f, 0.97f), current.accent, true);
            burst.color = current.accent;
            elapsed = 0f;
            showing = true;
            panel.SetActive(true);
            AudioManager.Instance?.PlayVoice(current.Voices);
            Draw();
        }

        void OnPhaseChanged(RoundPhase phase)
        {
            if (phase == RoundPhase.Exchange)
            {
                Close();
            }
        }

        void Update()
        {
            if (showing == false)
            {
                return;
            }
            if (GameSession.IsLoading)
            {
                Close();
                return;
            }

            // 일시정지 중에는 컷인을 숨기고 메뉴·안내창을 누를 수 있게 함
            group.blocksRaycasts = GameSession.IsPaused == false;
            if (GameSession.IsPaused)
            {
                group.alpha = 0f;
                return;
            }

            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= Duration)
            {
                Close();
                return;
            }
            Draw();
        }

        // 경과 시간에 맞춰 원화·배너 위치와 투명도를 바꾸고, 처음에만 짧게 번쩍임
        void Draw()
        {
            float enter = Mathf.Clamp01(elapsed / EnterSeconds);
            float eased = 1f - Mathf.Pow(1f - enter, 3f);
            float fade = 1f - Mathf.Clamp01((elapsed - FadeStart) / (Duration - FadeStart));
            group.alpha = Mathf.Clamp01(elapsed / 0.08f) * fade;
            group.blocksRaycasts = true;
            portrait.anchoredPosition = current.portraitOffset + new Vector2(Mathf.Lerp(190f, 0f, eased), 0f);
            portrait.localScale = Vector3.one * Mathf.Lerp(1.06f, 1f, eased) * current.portraitScale;
            banner.anchoredPosition = new Vector2(Mathf.Lerp(-140f, 0f, eased), -350f);
            burst.Progress = elapsed / Duration;
            Color flashColor = current.accent;
            flashColor.a = 0.2f * Mathf.Max(0f, 1f - elapsed / 0.18f);
            flash.color = flashColor;
        }

        void Dismiss()
        {
            // 확정 버튼을 누른 입력으로 바로 닫히지 않게, 등장 연출이 끝난 뒤부터 받음
            if (elapsed >= EnterSeconds)
            {
                Close();
            }
        }

        void Close()
        {
            showing = false;
            current = null;
            group.blocksRaycasts = false;
            group.alpha = 0f;
            panel.SetActive(false);
        }
    }
}
