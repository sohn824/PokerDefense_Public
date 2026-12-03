using PokerDefense.Game;
using PokerDefense.Poker;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * HandGuideScreen
     *
     * 족보마다 어떤 유닛이 소환되는지 언제든 열어 보는 족보표 창
     * 처음 안내를 닫은 뒤에도 다시 찾아볼 수 있게 함
     * 줄마다 유닛 초상화(소환 원화의 얼굴), 족보 조건, 공격 방식과 ★1 수치를 보여줌
     * 열려 있는 동안 게임 입력을 끄고 GameSession.SetPaused(true)로 게임을 멈춤
     * 마우스 휠은 포인터 위치와 상관없이 창이 열려 있으면 한 칸에 한 줄씩 목록을 움직임
     */
    public sealed class HandGuideScreen : MonoBehaviour
    {
        [SerializeField] HandUnitTable units;
        [SerializeField] SummonVisualTable visuals;

        [Tooltip("어두운 막부터 창까지 전체 (열고 닫을 때 켜고 끔)")]
        [SerializeField] GameObject panel;
        [SerializeField] Button openButton;
        [SerializeField] Button closeButton;
        [SerializeField] ScrollRect scroll;

        [Tooltip("족보표 표의 순서대로 한 줄씩 (줄 수가 표보다 많으면 남는 줄은 숨김)")]
        [SerializeField] GameObject[] rows;
        [SerializeField] RawImage[] portraits;
        [SerializeField] TMP_Text[] titles;
        [SerializeField] TMP_Text[] details;

        [Tooltip("창이 열려 있는 동안 막을 입력")]
        [SerializeField] CanvasGroup[] inputGroups;

        bool[] previousInput;

        // 휠 한 칸에 움직이는 거리 (족보표 한 줄 높이)
        const float WheelStep = 150f;

        // 한 프레임에 받는 휠 칸 수 상한 (빠르게 굴려도 목록이 튀지 않게)
        const float MaxWheelTicks = 3f;

        void Awake()
        {
            openButton.onClick.AddListener(Open);
            closeButton.onClick.AddListener(Close);
            Fill();
            panel.SetActive(false);
        }

        void OnDisable()
        {
            Close();
        }

        void Update()
        {
            if (panel.activeSelf && Mouse.current != null)
            {
                Scroll(Mouse.current.scroll.ReadValue().y);
            }
        }

        // 휠 값만큼 목록을 움직임 (위로 굴리면 위로)
        // 휠 값은 Input System의 ScrollDeltaBehavior가 UniformAcrossAllPlatforms(기본값)일 때 한 칸에 1
        // ScrollRect 자체 휠 처리(scrollSensitivity)는 설치 때 0으로 꺼서 두 번 움직이지 않게 함
        void Scroll(float wheel)
        {
            float scrollable = scroll.content.rect.height - scroll.viewport.rect.height;
            if (Mathf.Approximately(wheel, 0f) || scrollable <= 0f)
            {
                return;
            }

            float ticks = Mathf.Clamp(wheel, -MaxWheelTicks, MaxWheelTicks);
            scroll.velocity = Vector2.zero;
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + ticks * WheelStep / scrollable);
        }

        // 다른 창이 게임을 멈춘 동안에는 열지 않음
        public void Open()
        {
            if (panel.activeSelf || GameSession.IsPaused || GameSession.IsLoading)
            {
                return;
            }

            previousInput = new bool[inputGroups.Length];
            for (int i = 0; i < inputGroups.Length; i++)
            {
                previousInput[i] = inputGroups[i].interactable;
                inputGroups[i].interactable = false;
            }

            scroll.verticalNormalizedPosition = 1f;
            panel.SetActive(true);
            GameSession.SetPaused(true);
        }

        public void Close()
        {
            if (panel == null || panel.activeSelf == false || previousInput == null)
            {
                return;
            }

            panel.SetActive(false);
            for (int i = 0; i < inputGroups.Length; i++)
            {
                if (inputGroups[i] != null)
                {
                    inputGroups[i].interactable = previousInput[i];
                }
            }

            if (GameSession.IsLoading == false)
            {
                GameSession.SetPaused(false);
            }
        }

        // 족보표 표의 순서대로 줄을 채움 (수치는 유닛 데이터에서 읽어 밸런스를 바꿔도 맞음)
        void Fill()
        {
            int count = units != null ? units.Entries.Count : 0;
            float top = 0f;

            for (int i = 0; i < rows.Length; i++)
            {
                bool used = i < count && units.Entries[i].unit != null;
                rows[i].SetActive(used);

                if (used)
                {
                    FillRow(i, units.Entries[i].category, units.Entries[i].unit);
                    top += FitRow(i, top);
                }
            }
            scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, top);
        }

        // 조합 안내가 여러 줄이면 상세 영역과 행 높이를 함께 늘려 다음 족보와 겹치지 않게 함
        float FitRow(int index, float top)
        {
            RectTransform row = (RectTransform)rows[index].transform;
            RectTransform detail = details[index].rectTransform;
            float needed = details[index].GetPreferredValues(details[index].text, detail.rect.width, Mathf.Infinity).y;
            float extra = Mathf.Max(0f, needed - detail.rect.height);
            float height = row.rect.height + extra;
            foreach (RectTransform child in row)
            {
                child.anchoredPosition += new Vector2(0f, extra * 0.5f);
            }
            detail.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, detail.rect.height + extra);
            detail.anchoredPosition -= new Vector2(0f, extra * 0.5f);
            RectTransform divider = (RectTransform)row.Find("Divider");
            divider.anchoredPosition = new Vector2(divider.anchoredPosition.x, -height * 0.5f);
            row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            row.anchoredPosition = new Vector2(row.anchoredPosition.x, -top - height * 0.5f);
            return height;
        }

        void FillRow(int index, HandCategory category, UnitDefinition unit)
        {
            SummonVisualTable.Entry visual = null;
            if (visuals != null)
            {
                visuals.TryGet(unit, out visual);
            }

            RawImage portrait = portraits[index];
            portrait.enabled = visual != null;
            if (visual != null)
            {
                portrait.texture = visual.portrait.texture;
                portrait.uvRect = visual.FaceUv();
            }

            string unitName = visual != null && string.IsNullOrEmpty(visual.displayName) == false
                ? visual.displayName
                : unit.DisplayName;
            titles[index].text = $"<color=#EBC787>{HandCategoryNames.Of(category)}</color>  <b><color={UnitRarityNames.HexOf(unit.Rarity)}>{unitName}</color></b>  <size=75%>{UnitRarityNames.Tag(unit.Rarity)}</size>";

            details[index].text =
                $"<color=#9AA0B0>{HandCategoryNames.RuleOf(category)}</color>\n" +
                $"{AttackPatternNames.Of(unit.Pattern)} · 공격력 {unit.AttackPower:0.#} · 초당 {unit.AttacksPerSecond:0.#}회 · 사거리 {unit.Range:0.#}";
            if (unit.Special)
            {
                details[index].text += "\n<size=70%>특수 족보 · 성급 없음 · 승급 불가</size>";
            }
            foreach (HandUnitTable.Combination recipe in units.Combinations)
            {
                UnitDefinition other = recipe.first == unit ? recipe.second : recipe.second == unit ? recipe.first : null;
                if (other != null)
                {
                    details[index].text += $"\n<size=70%>양쪽 ★3 + {other.DisplayName} → {recipe.result.DisplayName}</size>";
                }
            }
        }
    }
}
