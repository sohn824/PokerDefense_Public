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
        bool mythic;
        SummonVisualTable.Entry current;

        void Awake()
        {
            nameLabel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 500f);
            nameLabel.fontSizeMax = 68f;
            nameLabel.color = new Color32(255, 232, 180, 255);
            categoryLabel.fontSize = 30f;
            subtitleLabel.color = new Color32(243, 230, 210, 255);
            TMP_Text hint = banner.parent.Find("DismissHint")?.GetComponent<TMP_Text>();
            if (hint != null)
            {
                hint.color = new Color32(233, 219, 191, 255);
                hint.fontSize = 28f;
            }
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
            mythic = unit.Rarity == UnitRarity.Mythic;
            bool legendary = unit.Rarity == UnitRarity.Legendary;
            // 배경과 같은 계열의 등급 글자는 작은 화면에서도 읽히도록 밝게 조정한다.
            Color ink = Color.Lerp(UnitRarityNames.ColorOf(unit.Rarity), Color.white, .38f);
            categoryLabel.text = $"<color=#{ColorUtility.ToHtmlStringRGB(ink)}>{UnitRarityNames.Of(unit.Rarity)}</color> · {category}";
            categoryLabel.color = new Color32(255, 241, 212, 255);
            nameLabel.text = string.IsNullOrWhiteSpace(current.DisplayName) ? unit.DisplayName : current.DisplayName;
            subtitleLabel.text = current.Subtitle;
            (Color32 velvet, Color32 metal) = PlateColors(unit.Rarity);
            nameplate.SetFinish(mythic ? ArenaPanelGraphic.Finish.Mythic : ArenaPanelGraphic.Finish.Summon);
            nameplate.Configure(velvet, metal, legendary || mythic);
            nameLabel.color = mythic ? new Color32(255, 227, 210, 255) : Color.Lerp(metal, Color.white, .62f);
            burst.Mythic = mythic;
            burst.color = mythic ? new Color32(255, 34, 76, 255)
                : legendary ? new Color32(255, 177, 45, 255)
                : Color.Lerp(current.accent, metal, .55f);
            elapsed = 0f;
            showing = true;
            panel.SetActive(true);
            AudioManager.Instance?.PlayVoice(current.Voices);
            Draw();
        }

        static (Color32 velvet, Color32 metal) PlateColors(UnitRarity rarity) => rarity switch
        {
            UnitRarity.Uncommon => (new Color32(8, 76, 55, 255), new Color32(169, 218, 141, 255)),
            UnitRarity.Rare => (new Color32(13, 53, 107, 255), new Color32(111, 185, 255, 255)),
            UnitRarity.Epic => (new Color32(70, 27, 109, 255), new Color32(200, 144, 255, 255)),
            UnitRarity.Legendary => (new Color32(118, 60, 7, 255), new Color32(255, 210, 101, 255)),
            UnitRarity.Mythic => (new Color32(145, 9, 41, 255), new Color32(255, 101, 128, 255)),
            _ => (new Color32(47, 50, 58, 255), new Color32(196, 205, 216, 255)),
        };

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
            banner.anchoredPosition = new Vector2(0f, Mathf.Lerp(-398f, -350f, eased));
            burst.Progress = elapsed / Duration;
            nameplate.SetSheen(Mathf.InverseLerp(.12f, FadeStart, elapsed));
            Color flashColor = mythic ? new Color32(255, 195, 145, 255) : burst.color;
            flashColor.a = (mythic ? .32f : .2f) * Mathf.Max(0f, 1f - elapsed / .18f);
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
