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
     * 족보마다 어떤 유닛이 소환되는지, 어떤 유닛을 합쳐 조합 유닛을 만드는지 언제든 열어 보는 창
     * 처음 안내를 닫은 뒤에도 다시 찾아볼 수 있게 함
     * 족보표·조합표 두 탭이 같은 줄들을 나눠 씀 ("족보" 버튼은 족보표, "조합" 버튼은 조합표로 엶)
     * "조합" 버튼은 전투 중에는 숨김 (트랙 모서리를 가리고, 전투 중에는 조합할 수 없음)
     * 족보표 - 줄마다 유닛 초상화(소환 원화의 얼굴), 족보 조건, 공격 방식과 ★1 수치
     * 조합표 - 줄마다 결과 유닛 초상화, 재료 두 기(보드에 재료로 쓸 수 있는 유닛이 있으면 초록색), 고정 수치
     * 목표 조합은 줄 오른쪽 버튼으로만 정하거나 끔 (줄을 눌러도 바뀌지 않음), 정한 목표는 목록 위에 고정해 보여줌
     * 결과 유닛이 이미 보드에 있으면 이름 옆에 "보유"(여러 기면 "보유 N")를 붙임
     * 열려 있는 동안 게임 입력을 끄고 GameSession.SetPaused(true)로 게임을 멈춤
     * 마우스 휠은 포인터 위치와 상관없이 창이 열려 있으면 한 칸에 한 줄씩 목록을 움직임
     */
    public sealed class HandGuideScreen : MonoBehaviour
    {
        // 창에 보여주는 표
        public enum Tab
        {
            Hands,
            Combinations,
        }

        [SerializeField] HandUnitTable units;
        [SerializeField] SummonVisualTable visuals;

        [Tooltip("조합표에서 재료로 쓸 수 있는 유닛이 보드에 있는지 표시하는 데 씀")]
        [SerializeField] PlacementController placement;

        [Tooltip("전투 중에는 조합 버튼을 숨김 (버튼이 트랙 모서리를 가리고, 전투 중에는 조합할 수 없음)")]
        [SerializeField] CombatController combat;

        [Tooltip("어두운 막부터 창까지 전체 (열고 닫을 때 켜고 끔)")]
        [SerializeField] GameObject panel;
        [SerializeField] Button openButton;
        [SerializeField] Button combinationButton;
        [SerializeField] Button closeButton;
        [SerializeField] ScrollRect scroll;

        [Header("탭")]
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text description;
        [SerializeField] Button handTab;
        [SerializeField] Button combinationTab;

        [Tooltip("고른 탭 아래에 켜는 밑줄")]
        [SerializeField] GameObject handTabMark;
        [SerializeField] GameObject combinationTabMark;

        [Tooltip("표의 순서대로 한 줄씩 (줄 수가 표보다 많으면 남는 줄은 숨김)")]
        [SerializeField] GameObject[] rows;
        [SerializeField] RawImage[] portraits;
        [SerializeField] TMP_Text[] titles;
        [SerializeField] TMP_Text[] details;

        [Tooltip("창이 열려 있는 동안 막을 입력")]
        [SerializeField] CanvasGroup[] inputGroups;

        bool[] previousInput;

        // 결과 화면이 뜨면 버튼을 숨기려고 봄
        GameFlowController flow;

        // 상세 글 크기 (1080 폭 기준 본문 최소 크기에 맞춤, 작게 붙이는 줄도 26 이상)
        const float DetailSize = 28f;

        // 휠 한 칸에 움직이는 거리 (족보표 한 줄 높이)
        const float WheelStep = 150f;

        // 한 프레임에 받는 휠 칸 수 상한 (빠르게 굴려도 목록이 튀지 않게)
        const float MaxWheelTicks = 3f;

        // 고른 탭·고르지 않은 탭 글자색, 보드에 있는 재료 색
        const string ReadyColor = "#7BD88F";
        // 조합 결과 유닛이 이미 보드에 있을 때 표시하는 색
        const string OwnedColor = "#8FC7FF";
        static readonly Color TabOn = UiStyle.TitleGold;
        static readonly Color TabOff = UiStyle.TextBody;

        // 줄 오른쪽 위 목표 버튼의 크기, 줄 오른쪽 끝·위쪽 끝과의 간격, 위아래로 더 눌리는 범위
        static readonly Vector2 GoalButtonSize = new Vector2(176f, 52f);
        const float GoalButtonMargin = 8f;
        const float GoalButtonPadding = 14f;

        // 정한 목표를 보여주는 줄의 높이와 목록과의 간격
        const float GoalBarHeight = 76f;
        const float GoalBarGap = 12f;

        // 줄마다 넣는 목표 버튼과 목표 테두리 (줄이 복제될 수 있어 이름으로 찾음)
        const string GoalButtonName = "GoalButton";
        const string GoalFrameName = "GoalFrame";

        // 목록 위에 고정해 두는 현재 목표 줄 (처음 쓸 때 만듦)
        GameObject goalBar;
        TMP_Text goalBarLabel;
        TMP_Text goalClearLabel;

        // 현재 목표 줄이 없을 때의 목록 배치
        Vector2 listPosition;
        float listHeight;

        void Awake()
        {
            listPosition = scroll.viewport.anchoredPosition;
            listHeight = scroll.viewport.rect.height;
            flow = FindAnyObjectByType<GameFlowController>();
            panel.GetComponent<Image>().color = UiStyle.WindowShade;
            var window = title.transform.parent.GetComponent<ArenaPanelGraphic>();
            window.SetFinish(ArenaPanelGraphic.Finish.Window);
            window.TitleRule = false;
            title.color = UiStyle.TitleGold;
            title.rectTransform.anchoredPosition = new Vector2(0, 640);
            description.color = UiStyle.TextBody;
            foreach (TMP_Text detail in details)
            {
                detail.fontSize = DetailSize;
            }
            scroll.viewport.GetComponent<Image>().color = UiStyle.RowOdd;
            scroll.verticalScrollbar.targetGraphic.color = UiStyle.TableGold;
            closeButton.GetComponent<ButtonSkin>().StyleAction(true);
            openButton.onClick.AddListener(Open);
            combinationButton.onClick.AddListener(OpenCombinations);
            closeButton.onClick.AddListener(Close);
            handTab.onClick.AddListener(() => Show(Tab.Hands));
            combinationTab.onClick.AddListener(() => Show(Tab.Combinations));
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

            bool finished = flow != null && flow.IsFinished;
            if (openButton.gameObject.activeSelf == finished)
            {
                openButton.gameObject.SetActive(finished == false);
            }

            bool showCombination = finished == false && (combat == null || combat.IsFighting == false);
            if (combinationButton.gameObject.activeSelf != showCombination)
            {
                combinationButton.gameObject.SetActive(showCombination);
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

        // 족보표 탭으로 엶
        public void Open() => Open(Tab.Hands);

        void OpenCombinations() => Open(Tab.Combinations);

        // 다른 창이 게임을 멈춘 동안에는 열지 않음
        public void Open(Tab tab)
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

            panel.SetActive(true);
            // 조합표의 재료 표시는 지금 보드를 읽으므로 열 때마다 다시 채움
            Show(tab);
            GameSession.SetPaused(true);
        }

        // tab의 표로 줄을 다시 채우고 탭 표시·제목을 바꾼 뒤 맨 위로 올림
        void Show(Tab tab)
        {
            bool hands = tab == Tab.Hands;
            handTabMark.SetActive(false);
            combinationTabMark.SetActive(false);
            handTab.GetComponent<ButtonSkin>().StyleTab(hands);
            combinationTab.GetComponent<ButtonSkin>().StyleTab(!hands);
            handTab.GetComponentInChildren<TMP_Text>().color = hands ? TabOn : TabOff;
            combinationTab.GetComponentInChildren<TMP_Text>().color = hands ? TabOff : TabOn;
            title.text = hands ? Loc.T("guide.hands_title") : Loc.T("guide.combos_title");
            description.text = hands
                ? Loc.T("guide.hands_desc")
                : GameSession.IsTutorial ? Loc.T("guide.combos_desc_tutorial")
                : Loc.T("guide.combos_desc");


            var recipes = units == null || hands ? null : units.CombinationsByRarity();
            int count = units == null ? 0 : hands ? units.Entries.Count : recipes.Count;
            if (count > rows.Length)
            {
                int start = rows.Length;
                System.Array.Resize(ref rows, count);
                System.Array.Resize(ref portraits, count);
                System.Array.Resize(ref titles, count);
                System.Array.Resize(ref details, count);
                for (int i = start; i < count; i++)
                {
                    var row = Instantiate(rows[0], rows[0].transform.parent);
                    rows[i] = row;
                    portraits[i] = row.transform.Find("PortraitFrame/Portrait").GetComponent<RawImage>();
                    titles[i] = row.transform.Find("Title").GetComponent<TMP_Text>();
                    details[i] = row.transform.Find("Detail").GetComponent<TMP_Text>();
                }
                baseRowSizes = null;
            }
            foreach (GameObject row in rows)
            {
                AddGoalParts(row.transform);
            }
            SaveBaseLayout();
            ShowGoalBar(hands == false && CanSetGoal ? placement.Goal : null);
            float top = 0f;

            for (int i = 0; i < rows.Length; i++)
            {
                RestoreBaseLayout(i);
                bool used = i < count && (hands ? units.Entries[i].unit != null : recipes[i].result != null);
                rows[i].SetActive(used);

                if (used == false)
                {
                    continue;
                }

                BindGoal(i, hands ? null : recipes[i]);
                if (hands)
                {
                    FillRow(i, units.Entries[i].category, units.Entries[i].unit);
                }
                else
                {
                    FillCombinationRow(i, recipes[i]);
                }
                top += FitRow(i, top);
            }
            scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, top);
            scroll.velocity = Vector2.zero;
            scroll.verticalNormalizedPosition = 1f;
        }

        bool CanSetGoal => placement != null && GameSession.IsTutorial == false;

        // 줄에 목표 테두리(글 뒤)와 목표 버튼을 넣음 (이미 있으면 그대로)
        void AddGoalParts(Transform row)
        {
            if (row.Find(GoalButtonName) != null)
            {
                return;
            }

            var frame = new GameObject(GoalFrameName, typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<ArenaPanelGraphic>();
            frame.transform.SetParent(row, false);
            frame.transform.SetAsFirstSibling();
            frame.rectTransform.anchorMin = Vector2.zero;
            frame.rectTransform.anchorMax = Vector2.one;
            frame.rectTransform.sizeDelta = Vector2.zero;
            frame.SetFinish(ArenaPanelGraphic.Finish.Tab);
            frame.Configure(UiStyle.TabSelected, UiStyle.Goal, false);

            Button button = CloneButton(row, GoalButtonName);
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-GoalButtonMargin, -GoalButtonMargin);
            button.GetComponent<Image>().raycastPadding = new Vector4(0f, -GoalButtonPadding, 0f, -GoalButtonPadding);
        }

        // 탭 버튼을 복제해 같은 모양의 작은 버튼을 만듦
        Button CloneButton(Transform parent, string objectName)
        {
            Button button = Instantiate(handTab, parent);
            button.name = objectName;
            button.onClick = new Button.ButtonClickedEvent();
            ((RectTransform)button.transform).sizeDelta = GoalButtonSize;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = new Vector2(-16f, 0f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSizeMax = DetailSize;
            label.fontSizeMin = DetailSize * 0.8f;
            label.enableAutoSizing = true;
            return button;
        }

        // recipe 줄의 목표 버튼과 테두리를 맞춤 (족보표나 튜토리얼이면 recipe와 관계없이 숨김)
        void BindGoal(int index, HandUnitTable.Combination recipe)
        {
            Transform row = rows[index].transform;
            var background = row.GetComponent<Image>();
            if (background == null)
            {
                background = row.gameObject.AddComponent<Image>();
                row.Find("Divider").GetComponent<Image>().color = UiStyle.TabEdge;
            }
            background.color = index % 2 == 0 ? UiStyle.RowEven : UiStyle.RowOdd;

            bool usable = recipe != null && CanSetGoal;
            bool isGoal = usable && placement.Goal == recipe;
            var button = row.Find(GoalButtonName).GetComponent<Button>();
            button.gameObject.SetActive(usable);
            row.Find(GoalFrameName).gameObject.SetActive(isGoal);

            // 이름이 길면 버튼 앞까지만 쓰도록 줄임
            TMP_Text rowTitle = titles[index];
            rowTitle.margin = new Vector4(0f, 0f, usable ? GoalButtonSize.x + GoalButtonMargin : 0f, 0f);
            rowTitle.textWrappingMode = TextWrappingModes.NoWrap;
            if (rowTitle.enableAutoSizing == false)
            {
                rowTitle.fontSizeMax = rowTitle.fontSize;
                rowTitle.fontSizeMin = rowTitle.fontSize * 0.7f;
                rowTitle.enableAutoSizing = true;
            }

            button.onClick.RemoveAllListeners();
            if (usable)
            {
                button.GetComponentInChildren<TMP_Text>().text = Loc.T(isGoal ? "guide.goal_clear" : "guide.goal_set");
                button.GetComponent<ButtonSkin>().StyleTab(isGoal);
                button.onClick.AddListener(() => ChangeGoal(isGoal ? null : recipe));
            }
        }

        // 목표를 바꾸고 보던 위치 그대로 목록을 다시 채움
        void ChangeGoal(HandUnitTable.Combination recipe)
        {
            Vector2 position = scroll.content.anchoredPosition;
            placement.SetGoal(recipe);
            Show(Tab.Combinations);
            float scrollable = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
            scroll.content.anchoredPosition = new Vector2(position.x, Mathf.Clamp(position.y, 0f, scrollable));
        }

        // 목록 위에 현재 목표와 해제 버튼을 보여주고, 그만큼 목록을 줄임 (goal이 null이면 숨김)
        void ShowGoalBar(HandUnitTable.Combination goal)
        {
            if (goalBar == null)
            {
                if (goal == null)
                {
                    return;
                }
                BuildGoalBar();
            }

            goalBar.SetActive(goal != null);
            if (goal != null)
            {
                string unitName = $"<color={UnitRarityNames.HexOf(goal.result.Rarity)}>{goal.result.DisplayName}</color>";
                goalBarLabel.text = Loc.F("guide.goal_now", unitName);
                goalClearLabel.text = Loc.T("guide.goal_clear");
            }

            float used = goal == null ? 0f : GoalBarHeight + GoalBarGap;
            RectTransform bar = (RectTransform)scroll.verticalScrollbar.transform;
            foreach (RectTransform rect in new[] { scroll.viewport, bar })
            {
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight - used);
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, listPosition.y - used * 0.5f);
            }
        }

        void BuildGoalBar()
        {
            var plate = new GameObject("GoalBar", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<ArenaPanelGraphic>();
            goalBar = plate.gameObject;
            plate.transform.SetParent(scroll.viewport.parent, false);
            plate.rectTransform.sizeDelta = new Vector2(((RectTransform)rows[0].transform).rect.width, GoalBarHeight);
            plate.rectTransform.anchoredPosition = new Vector2(listPosition.x, listPosition.y + (listHeight - GoalBarHeight) * 0.5f);
            plate.SetFinish(ArenaPanelGraphic.Finish.Tab);
            plate.Configure(UiStyle.TabSelected, UiStyle.Goal, false);

            goalBarLabel = Instantiate(description, plate.transform);
            goalBarLabel.name = "Label";
            goalBarLabel.alignment = TextAlignmentOptions.MidlineLeft;
            goalBarLabel.textWrappingMode = TextWrappingModes.NoWrap;
            goalBarLabel.fontSizeMax = goalBarLabel.fontSize;
            goalBarLabel.fontSizeMin = goalBarLabel.fontSize * 0.7f;
            goalBarLabel.enableAutoSizing = true;
            goalBarLabel.rectTransform.anchorMin = Vector2.zero;
            goalBarLabel.rectTransform.anchorMax = Vector2.one;
            goalBarLabel.rectTransform.offsetMin = new Vector2(24f, 0f);
            goalBarLabel.rectTransform.offsetMax = new Vector2(-GoalButtonSize.x - GoalButtonMargin * 2f, 0f);

            Button clear = CloneButton(plate.transform, "Clear");
            RectTransform rect = (RectTransform)clear.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-GoalButtonMargin, 0f);
            clear.GetComponent<Image>().raycastPadding = new Vector4(0f, -GoalButtonPadding, 0f, -GoalButtonPadding);
            clear.GetComponent<ButtonSkin>().StyleTab(true);
            goalClearLabel = clear.GetComponentInChildren<TMP_Text>();
            clear.onClick.AddListener(() => ChangeGoal(null));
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

        // 줄마다 설치 때의 배치 (FitRow가 늘린 높이·위치를 탭을 바꿀 때 되돌리는 데 씀)
        Vector2[] baseRowSizes;
        Vector2[] baseDetailSizes;
        Vector2[][] baseChildPositions;

        // 처음 한 번만 설치 때의 배치를 기억함
        void SaveBaseLayout()
        {
            if (baseRowSizes != null)
            {
                return;
            }

            baseRowSizes = new Vector2[rows.Length];
            baseDetailSizes = new Vector2[rows.Length];
            baseChildPositions = new Vector2[rows.Length][];
            for (int i = 0; i < rows.Length; i++)
            {
                RectTransform row = (RectTransform)rows[i].transform;
                baseRowSizes[i] = row.sizeDelta;
                baseDetailSizes[i] = details[i].rectTransform.sizeDelta;
                baseChildPositions[i] = new Vector2[row.childCount];
                for (int c = 0; c < row.childCount; c++)
                {
                    baseChildPositions[i][c] = ((RectTransform)row.GetChild(c)).anchoredPosition;
                }
            }
        }

        void RestoreBaseLayout(int index)
        {
            RectTransform row = (RectTransform)rows[index].transform;
            row.sizeDelta = baseRowSizes[index];
            details[index].rectTransform.sizeDelta = baseDetailSizes[index];
            for (int c = 0; c < row.childCount; c++)
            {
                ((RectTransform)row.GetChild(c)).anchoredPosition = baseChildPositions[index][c];
            }
        }

        const float DividerThickness = 2f;  // 줄 사이 구분선 두께 (기준 해상도 1080x1920에서의 값)

        // 조합 안내가 여러 줄이면 상세 영역과 행 높이를 함께 늘려 다음 족보와 겹치지 않게 함
        float FitRow(int index, float top)
        {
            RectTransform row = (RectTransform)rows[index].transform;
            RectTransform detail = details[index].rectTransform;
            float needed = details[index].GetPreferredValues(details[index].text, detail.rect.width, Mathf.Infinity).y;
            float extra = Mathf.Max(0f, needed - detail.rect.height);
            float height = row.rect.height + extra;
            // 안내 문구가 늘어나도 초상화는 행의 세로 중앙에 둠
            // 목표 테두리와 버튼은 줄 크기를 따라 스스로 늘어나거나 위쪽에 붙어 있음
            Transform portraitFrame = portraits[index].transform.parent;
            foreach (RectTransform child in row)
            {
                if (child == portraitFrame || child.name == GoalFrameName || child.name == GoalButtonName)
                {
                    continue;
                }
                child.anchoredPosition += new Vector2(0f, extra * 0.5f);
            }
            detail.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, detail.rect.height + extra);
            detail.anchoredPosition -= new Vector2(0f, extra * 0.5f);
            RectTransform divider = (RectTransform)row.Find("Divider");
            // 다음 줄 배경에 가려지지 않도록 선 전체를 자기 줄 안쪽 맨 아래에 둠
            // 두께가 화면 픽셀의 정수배(최소 1픽셀)여야 스크롤 위치와 관계없이 같은 굵기로 그려짐
            float scale = row.GetComponentInParent<Canvas>(true).rootCanvas.scaleFactor;
            float thickness = Mathf.Max(1f, Mathf.Round(DividerThickness * scale)) / scale;
            divider.sizeDelta = new Vector2(divider.sizeDelta.x, thickness);
            divider.anchoredPosition = new Vector2(divider.anchoredPosition.x, (thickness - height) * 0.5f);
            row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            row.anchoredPosition = new Vector2(row.anchoredPosition.x, -top - height * 0.5f);
            return height;
        }

        void FillRow(int index, HandCategory category, UnitDefinition unit)
        {
            string unitName = ShowPortrait(index, unit);
            titles[index].text = $"<color={UiStyle.GoldHex}>{HandCategoryNames.Of(category)}</color>  {NameText(unit, unitName)}";

            details[index].text =
                $"<color={UiStyle.MutedHex}>{HandCategoryNames.RuleOf(category)}</color>\n" +
                StatsText(unit);
            if (unit.Special)
            {
                details[index].text += $"\n<size=93%>{Loc.T("unit.hint_special")}</size>";
            }
            // 이 유닛을 재료로 쓰는 조합은 조합표 탭에서 봄 (족보표는 족보 조건과 수치만)
        }

        // unit을 재료로 쓰는 레시피를 한 줄씩 (줄마다 앞에 줄바꿈, 없으면 빈 문자열)
        string RecipeLines(UnitDefinition unit)
        {
            string lines = "";
            string self = unit.HasStars ? "★3" : Loc.T("unit.this_unit");
            foreach (HandUnitTable.Combination recipe in units.Combinations)
            {
                UnitDefinition other = recipe.first == unit ? recipe.second : recipe.second == unit ? recipe.first : null;
                if (other != null)
                {
                    lines += $"\n<size=93%>{self} + {HandCategoryNames.MaterialOf(units, other)} → {recipe.result.DisplayName}</size>";
                }
            }
            return lines;
        }

        // 조합표 한 줄 - 결과 유닛, 재료 두 기(보드에 재료로 쓸 수 있는 유닛이 있으면 초록색), 고정 수치, 다음 단계 레시피
        void FillCombinationRow(int index, HandUnitTable.Combination recipe)
        {
            UnitDefinition unit = recipe.result;
            string unitName = ShowPortrait(index, unit);
            int owned = CountOnBoard(unit);
            string ownedText = owned > 1 ? Loc.F("guide.owned_count", OwnedColor, owned) : owned == 1 ? Loc.F("guide.owned", OwnedColor) : "";
            titles[index].text = $"<color={UiStyle.GoldHex}>{(placement != null && placement.Goal == recipe ? Loc.T("guide.goal") : Loc.T("guide.combo"))}</color>  {NameText(unit, unitName)}{ownedText}";

            // 같은 유닛 두 기를 쓰는 레시피면 두 번째 재료는 두 기째가 있어야 준비됨
            bool firstReady = ReadyOnBoard(recipe.first) >= 1;
            bool secondReady = ReadyOnBoard(recipe.second) >= (recipe.first == recipe.second ? 2 : 1);
            string materials = $"{MaterialText(recipe.first, firstReady)} + {MaterialText(recipe.second, secondReady)}";
            if (firstReady && secondReady)
            {
                materials += Loc.F("guide.ready_now", ReadyColor);
            }

            details[index].text = materials + "\n" + StatsText(unit) + $"\n<size=93%>{(unit.CombinationOnly ? Loc.T("unit.hint_combination_only") : Loc.T("unit.hint_special"))}</size>"
                + RecipeLines(unit);
        }

        // 초상화를 채우고 화면에 쓸 유닛 이름을 돌려줌 (원화 표에 이름이 있으면 그 이름)
        string ShowPortrait(int index, UnitDefinition unit)
        {
            SummonVisualTable.Entry visual = null;
            if (visuals != null)
            {
                visuals.TryGet(unit, out visual);
            }

            RawImage portrait = portraits[index];
            portrait.transform.parent.GetComponent<Image>().enabled = false;
            portrait.enabled = visual != null;
            if (visual != null)
            {
                portrait.texture = visual.portrait.texture;
                portrait.uvRect = visual.FaceUv();
            }

            return visual != null && string.IsNullOrEmpty(visual.DisplayName) == false
                ? visual.DisplayName
                : unit.DisplayName;
        }

        // 희귀도 색으로 칠한 유닛 이름과 희귀도
        static string NameText(UnitDefinition unit, string unitName)
        {
            return $"<b><color={UnitRarityNames.HexOf(unit.Rarity)}>{unitName}</color></b>  <size=75%>{UnitRarityNames.Tag(unit.Rarity)}</size>";
        }

        static string StatsText(UnitDefinition unit)
        {
            if (unit.Pattern == AttackPattern.RoyalSalvo)
                return Loc.F("guide.stats_salvo", AttackPatternNames.Of(unit.Pattern), unit.AttackPower, unit.AttacksPerSecond, unit.Range);
            return Loc.F("guide.stats", AttackPatternNames.Of(unit.Pattern), unit.AttackPower, unit.AttacksPerSecond, unit.Range);
        }

        string MaterialText(UnitDefinition material, bool ready)
        {
            return $"<color={(ready ? ReadyColor : UiStyle.MutedHex)}>{HandCategoryNames.MaterialOf(units, material)}</color>";
        }

        // 보드에 재료로 쓸 수 있는 material 수 (랭크 있으면 ★3)
        int ReadyOnBoard(UnitDefinition material)
        {
            if (placement == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                UnitInstance unit = placement.Board[i];
                if (unit != null && unit.Definition == material && HandUnitTable.Combination.IsReady(unit))
                {
                    count++;
                }
            }

            return count;
        }

        // 보드에 있는 unit 수 (조합표에서 이미 가진 결과 유닛 표시용)
        int CountOnBoard(UnitDefinition unit)
        {
            if (placement == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (placement.Board[i] != null && placement.Board[i].Definition == unit)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
