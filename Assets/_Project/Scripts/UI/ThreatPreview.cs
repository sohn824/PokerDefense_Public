using System.Collections.Generic;
using System.Text;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * ThreatPreview
     *
     * 교체·배치 단계에서 이번 웨이브의 적 구성을 종류별 수로 한 줄에 보여주는 클래스
     * 종류마다 칩(그 종류 적의 그림 + 이름과 수) 하나를 쓰고, 탭하면 아래에 종류별 특성을 펼침
     */
    public sealed class ThreatPreview : MonoBehaviour
    {
        // 표시 순서 (보스는 항상 끝)
        static readonly EnemyType[] Order =
        {
            EnemyType.Normal, EnemyType.Swarm, EnemyType.Runner, EnemyType.Tank, EnemyType.Boss,
        };

        static readonly int TypeCount = System.Enum.GetValues(typeof(EnemyType)).Length;

        [SerializeField] StageController stage;
        [SerializeField] CombatController combat;
        [SerializeField] GameFlowController flow;

        [Tooltip("켜고 끌 바 전체")]
        [SerializeField] GameObject root;

        [Tooltip("펼쳤을 때 바 아래에 보여줄 종류별 특성")]
        [SerializeField] TMP_Text label;

        [Tooltip("Order 순서의 적 종류마다 칩 하나 (그 웨이브에 없는 종류는 숨김)")]
        [SerializeField] GameObject[] chips;
        [SerializeField] Image[] icons;
        [SerializeField] TMP_Text[] counts;

        [Tooltip("펼칠 특성이 있을 때 보여주는 ▼·▲")]
        [SerializeField] TMP_Text arrow;

        [Tooltip("바를 탭하면 특성 상세를 펼치고 접음")]
        [SerializeField] Button toggle;

        // 트랙 무늬 위에서도 읽히도록 라벨 뒤에 까는 반투명 판
        static readonly Color PlateColor = new Color(0.04f, 0.05f, 0.07f, 0.82f);
        const float PlatePadding = 8f;

        // 특성 상세를 펼친 상태인지
        bool expanded;

        // 라벨 뒤 판 (라벨이 비면 숨김)
        Image plate;

        // 종류별 적 수와, 칩에 그릴 그 종류의 첫 번째 적 (Update마다 다시 셈)
        readonly int[] count = new int[TypeCount];
        readonly EnemyDefinition[] sample = new EnemyDefinition[TypeCount];

        void Awake()
        {
            toggle.onClick.AddListener(Toggle);
            // 하우스 룰 설명이 바 폭보다 길어 줄을 바꿔 보여줌
            label.textWrappingMode = TextWrappingModes.Normal;
            BuildPlate();
        }

        // 라벨과 같은 폭으로 바 아래에 붙이고 높이는 SetLabel이 글 높이에 맞춤
        void BuildPlate()
        {
            var go = new GameObject("LabelPlate", typeof(RectTransform), typeof(Image));
            RectTransform rect = (RectTransform)go.transform;
            RectTransform labelRect = label.rectTransform;
            rect.SetParent(labelRect.parent, false);
            rect.SetSiblingIndex(labelRect.GetSiblingIndex());
            rect.anchorMin = labelRect.anchorMin;
            rect.anchorMax = labelRect.anchorMax;
            rect.pivot = labelRect.pivot;
            rect.anchoredPosition = labelRect.anchoredPosition + new Vector2(0f, PlatePadding);
            rect.sizeDelta = new Vector2(labelRect.sizeDelta.x + PlatePadding * 2f, 0f);

            plate = go.GetComponent<Image>();
            plate.color = PlateColor;
            plate.raycastTarget = false;
            plate.enabled = false;
        }

        // 글이 바뀔 때만 판 높이를 다시 잼 (Render가 매 프레임 불림)
        void SetLabel(string text)
        {
            if (label.text == text)
            {
                return;
            }

            label.text = text;
            plate.enabled = text.Length > 0;

            if (plate.enabled)
            {
                RectTransform rect = plate.rectTransform;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, label.preferredHeight + PlatePadding * 2f);
            }
        }

        void Toggle()
        {
            expanded = !expanded;
        }

        void Update()
        {
            StageContext s = stage.Stage;
            WaveDefinition wave = s.CurrentWave;

            bool show = wave != null
                        && combat.IsFighting == false
                        && s.IsGameOver == false
                        && flow.IsFinished == false;

            if (root.activeSelf != show)
            {
                root.SetActive(show);
            }

            if (show)
            {
                Render(wave, combat.CurrentRule);
            }
        }

        // 종류별로 수를 묶어 칩을 채우고, 펼친 상태면 특수 적의 특성을 한 줄씩 보여줌
        // 하우스 룰이 붙은 웨이브는 규칙이 바꾼 적 수로 셈
        // 규칙 이름과 효과는 접어도 바 아래에 늘 보이고, 펼치면 특성을 이어서 보여줌
        void Render(WaveDefinition wave, HouseRule rule)
        {
            System.Array.Clear(count, 0, count.Length);
            System.Array.Clear(sample, 0, sample.Length);

            IReadOnlyList<WaveDefinition.SpawnEntry> entries = wave.Entries;

            for (int i = 0; i < entries.Count; i++)
            {
                WaveDefinition.SpawnEntry e = entries[i];

                if (e.enemy != null && e.count > 0)
                {
                    int type = (int)e.enemy.Type;
                    bool scaled = rule != null && e.enemy.Type != EnemyType.Boss;
                    count[type] += scaled ? Mathf.Max(1, Mathf.RoundToInt(e.count * rule.EnemyCount)) : e.count;
                    if (sample[type] == null)
                    {
                        sample[type] = e.enemy;
                    }
                }
            }

            // 특성을 펼칠 만한 특수 적이 있는지
            bool hasDetail = false;
            StringBuilder traits = new StringBuilder();

            for (int i = 0; i < Order.Length; i++)
            {
                EnemyType type = Order[i];
                int n = count[(int)type];
                bool used = n > 0;

                if (chips[i].activeSelf != used)
                {
                    chips[i].SetActive(used);
                }

                if (used == false)
                {
                    continue;
                }

                Sprite art = sample[(int)type].ArtFor(AimDirection.Down);
                icons[i].sprite = art;
                icons[i].enabled = art != null;

                if (type == EnemyType.Boss)
                {
                    counts[i].text = n > 1 ? Loc.F("threat.boss_count", n) : Loc.T("threat.boss");
                }
                else
                {
                    counts[i].text = $"{EnemyTypeNames.Of(type)} {n}";
                }

                if (type != EnemyType.Normal)
                {
                    hasDetail = true;
                    traits.Append(traits.Length > 0 ? "\n" : string.Empty)
                        .Append(EnemyTypeNames.Of(type)).Append(": ").Append(EnemyTypeNames.TraitOf(type));
                }
            }

            arrow.text = hasDetail ? (expanded ? "▲" : "▼") : string.Empty;
            string detail = hasDetail && expanded ? traits.ToString() : string.Empty;

            if (rule == null)
            {
                SetLabel(detail);
                return;
            }

            // 강화판은 난이도 급상승 경고와 같은 붉은색으로 구분함
            string title = $"<color={(rule.Raised ? UiStyle.WarningHex : UiStyle.GoldHex)}>{Loc.F("threat.house_rule", rule.Name)}</color>";
            string effect = $"{title}\n{rule.Description}";
            SetLabel(detail.Length > 0 ? effect + "\n" + detail : effect);
        }
    }
}
