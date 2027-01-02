using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * UnitInfoCard
     *
     * 보드에서 고른 유닛이나 배치 대기 유닛의 정보를 초상화와 함께 보여주는 카드
     * 초상화는 소환 원화에서 얼굴 부분만 잘라 씀 (SummonVisualTable의 faceCenter·faceSize)
     * 켜고 끄는 것은 ActionBarController가, 내용은 BoardScreen이 정함
     * 본문이 기본 높이를 넘으면 카드 높이를 늘림 (부모 SituationCard가 자식 높이에 맞춰 커짐)
     * 하우스 룰 카드가 바꾼 공격력·공격 속도·사거리는 최종값 뒤에 기본값과 변동분을 덧붙임
     */
    public sealed class UnitInfoCard : MonoBehaviour
    {
        [SerializeField] SummonVisualTable visuals;
        [SerializeField] HandUnitTable units;
        [SerializeField] RawImage portrait;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text bodyLabel;

        // 씬에 놓인 카드 높이와 본문 위쪽 여백 (처음 표시할 때 읽음, 본문이 짧으면 이 높이를 유지)
        float baseHeight = -1f;
        float bodyTop;

        // 족보 설명과 같이 쓰는 뒤판 (카드가 켜져 있는 동안만 유닛 정보판 모양)
        ArenaPanelGraphic detailPlate;

        // 수치 칸 글 크기 (이름표는 이 크기의 87%로 보조 글 최소 크기 26을 지킴)
        const float BodySize = 30f;

        // 하우스 룰로 오른 값과 내린 값의 색
        const string BuffHex = "#6FD08C";

        // 수치 네 칸의 시작 위치 (%) - 마지막 사거리 칸은 짧아 앞 세 칸을 조금 넓게 둠
        // 공격력에 기본값과 변동분이 붙으면 첫 칸이 길어져 뒤 칸들을 오른쪽으로 밂
        static readonly int[] Stops = { 0, 26, 52, 78 };
        static readonly int[] WideStops = { 0, 41, 63, 84 };

        // 공격 속도나 사거리에도 변동분이 붙으면 한 줄에 다 들어가지 않아 두 칸씩 두 줄로 나눔
        static readonly int[] TwoRowStops = { 0, 50, 0, 50 };

        // 초상화 칸의 바탕은 끄고 뒤판의 구분선 왼쪽에 초상화만 보이게 함
        void Awake()
        {
            portrait.transform.parent.GetComponent<Image>().enabled = false;
            bodyLabel.color = UiStyle.TextBody;
            bodyLabel.fontSize = BodySize;
            detailPlate = transform.parent.Find("DetailPlate").GetComponentInChildren<ArenaPanelGraphic>(true);
        }

        // 켜지면 뒤판을 유닛 정보판으로, 꺼지면 원래 족보 설명 판(Banner)으로 되돌림
        void OnEnable()
        {
            detailPlate.SetFinish(ArenaPanelGraphic.Finish.UnitInfo);
        }

        void OnDisable()
        {
            if (detailPlate != null)
            {
                detailPlate.SetFinish(ArenaPanelGraphic.Finish.Banner);
            }
        }

        // unit 정보와 아래 안내 한 줄(hint)을 표시
        // rule - 고른 하우스 룰 카드의 합산 값 (없으면 null)
        // currentBonus, incomingBonus - 두 유닛이 조건과 보드 배치로 더 받는 공격력 배율
        // currentRate, incomingRate - 하우스 룰을 적용한 두 유닛의 초당 공격 횟수
        public void ShowComparison(UnitInstance current, UnitInstance incoming, float? share, bool goal, bool combine, HouseRule rule,
            float currentBonus, float incomingBonus, float currentRate, float incomingRate)
        {
            ShowPortrait(VisualOf(incoming.Definition));
            string Name(UnitInstance u) => $"<color={UnitRarityNames.HexOf(u.Definition.Rarity)}>{ShortNameOf(u.Definition)}{(u.HasStars ? u.GradeLabel : "")}</color>";
            string Stats(UnitInstance u, float bonus, float rate) => Loc.F("info.compare_stats", UnitRarityNames.Tag(u.Definition.Rarity), AttackPatternNames.Of(u.Definition.Pattern), HouseRule.PowerOf(u, rule, bonus), rate, u.Definition.Pattern == AttackPattern.RoyalSalvo ? Loc.T("info.per_set") : Loc.T("info.per_shot"), HouseRule.RangeOf(u, rule));
            nameLabel.text = Loc.F("info.compare_title", Name(current), Name(incoming));
            string shareText = share.HasValue ? Loc.F("info.last_share", share.Value * 100) : Loc.T("info.no_last");
            var paths = new System.Collections.Generic.List<string>();
            if (units != null)
                foreach (var recipe in units.Combinations)
                    if (recipe.first == current.Definition || recipe.second == current.Definition)
                        paths.Add(ShortNameOf(recipe.result));
            string note = paths.Count == 0 ? "" : Loc.F("info.material_of", string.Join("/", paths));
            if (goal) note = Loc.T("info.goal_material") + note;
            string hint = combine ? Loc.T("info.hint_compare_combine") : Loc.T("info.hint_compare");
            bodyLabel.text = Loc.F("info.compare_body", Stats(current, currentBonus, currentRate), Stats(incoming, incomingBonus, incomingRate), shareText, note, hint);
            FitHeight();
        }

        // bonus - 조건과 보드 배치로 더 받는 공격력 배율
        // rate - 하우스 룰을 적용한 초당 공격 횟수
        // effects - 놓인 유닛이 받고 있는 코어와 자리 효과 (없으면 null)
        public void Show(UnitInstance unit, string hint, HouseRule rule, float bonus, float rate, string effects = null)
        {
            UnitDefinition definition = unit.Definition;
            SummonVisualTable.Entry visual = null;
            if (visuals != null)
            {
                visuals.TryGet(definition, out visual);
            }

            ShowPortrait(visual);

            string displayName = ShortNameOf(definition);
            // 이름 앞에 나오는 족보(조합 유닛은 재료 족보)를 금색으로 붙임
            string source = units != null ? HandCategoryNames.SourceOf(units, definition) : null;
            // 레시피가 여럿이면 한 줄에 다 들어가지 않으므로 개수만 붙임 (재료는 조합표에서 봄)
            if (source != null && source.Contains("/"))
            {
                source = Loc.F("info.recipe_count", source.Split('/').Length);
            }
            string prefix = source != null ? $"<color={UiStyle.GoldHex}>{source}</color> " : "";
            // 이름 ★ 뒤에 공격 방식을 작게 붙임 (특수 수치가 있는 방식은 수치까지)
            string kind = PatternText(definition, rule) + (definition.TargetHighestHp ? Loc.T("info.highest_hp") : "");
            // 이름은 희귀도 색으로 칠하고 공격 방식 앞에 희귀도를 붙임
            // 공격 방식은 이름보다 옅은 청회색으로 둠
            string rarity = UnitRarityNames.HexOf(definition.Rarity);
            nameLabel.text = $"{prefix}<b><color={rarity}>{displayName}</color></b> <color={UiStyle.GoldHex}>{unit.GradeLabel}</color>  <size=70%>{UnitRarityNames.Tag(definition.Rarity)} <color={UiStyle.MutedHex}>{kind}</color></size>";

            float power = HouseRule.PowerOf(unit, rule, bonus);
            string shown = ChangeText(unit.AttackPower, power, out bool powerChanged);
            string shownRate = ChangeText(unit.AttacksPerSecond, rate, out bool rateChanged);
            string shownRange = ChangeText(unit.Range, HouseRule.RangeOf(unit, rule), out bool rangeChanged);
            bool twoRows = rateChanged || rangeChanged;
            int[] stops = twoRows ? TwoRowStops : powerChanged ? WideStops : Stops;
            string wrap = twoRows ? "\n" : string.Empty;
            string range = Cell(stops, 3, Loc.T("info.cell_range"), shownRange);
            string body;

            if (definition.Pattern == AttackPattern.RoyalSalvo)
                body = Cell(stops, 0, Loc.T("info.cell_per_shot"), $"{shown} × {CombatContext.SalvoSize}")
                       + Cell(stops, 1, Loc.T("info.cell_rate"), Loc.F("info.cell_sets_value", shownRate))
                       + wrap + Cell(stops, 2, Loc.T("info.cell_dps"), $"{power * CombatContext.SalvoSize * rate:0}") + range;
            else if (definition.Pattern == AttackPattern.Shotgun)
                body = Cell(stops, 0, Loc.T("info.cell_per_shot"), shown)
                       + Cell(stops, 1, Loc.T("info.cell_rate"), Loc.F("info.cell_rate_value", shownRate))
                       + wrap + Cell(stops, 2, Loc.T("info.cell_max_dps"), $"{power * definition.MaxPelletsPerTarget * rate:0}") + range;
            else
                body = Cell(stops, 0, Loc.T("info.cell_atk"), shown)
                       + Cell(stops, 1, Loc.T("info.cell_rate"), Loc.F("info.cell_rate_value", shownRate))
                       + wrap + Cell(stops, 2, Loc.T("info.cell_dps"), $"{power * rate:0}") + range;

            if (effects != null)
            {
                body += $"\n<size=87%><color={BuffHex}>{effects}</color></size>";
            }

            if (string.IsNullOrEmpty(hint) == false)
            {
                body += $"\n<color={UiStyle.GoldHex}>{hint}</color>";
            }

            bodyLabel.text = body;
            FitHeight();
        }

        // 하우스 룰로 바뀐 값은 최종값 뒤에 기본값과 변동분을 붙임 (예: 31.2 (20.8+10.4))
        // 변동분은 반올림한 두 값의 차로 구해 괄호 안 합이 최종값과 맞게 함 (소수 한 자리에서 같으면 붙이지 않음)
        static string ChangeText(float baseValue, float value, out bool changed)
        {
            float shownBase = Mathf.Round(baseValue * 10f) / 10f;
            float shown = Mathf.Round(value * 10f) / 10f;
            float diff = shown - shownBase;
            changed = Mathf.Abs(diff) > 0.05f;

            if (changed == false)
            {
                return $"{value:0.#}";
            }

            string color = diff > 0f ? BuffHex : UiStyle.WarningHex;
            return $"{shown:0.#} <size=80%>({shownBase:0.#}<color={color}>{diff:+0.#;-0.#}</color>)</size>";
        }

        // 수치 한 칸 - 네 칸 중 index번째 자리(stops)에 작은 이름표와 굵은 숫자를 둠
        static string Cell(int[] stops, int index, string label, string value)
        {
            return $"<pos={stops[index]}%><size=87%><color={UiStyle.MutedHex}>{label}</color></size> <b><color=#FFFFFF>{value}</color></b>";
        }

        // 처음 켜질 때는 Show 뒤에 레이아웃이 폭을 정하므로 그때 높이를 다시 맞춤
        void OnRectTransformDimensionsChange()
        {
            if (baseHeight >= 0f) FitHeight();
        }

        // 본문이 들어가도록 카드와 본문 칸의 높이를 맞춤 (폭을 아직 모르면 건너뜀)
        void FitHeight()
        {
            var layout = GetComponent<LayoutElement>();
            RectTransform bodyRect = bodyLabel.rectTransform;
            if (baseHeight < 0f)
            {
                baseHeight = layout.preferredHeight;
                bodyTop = -bodyRect.anchoredPosition.y;
            }

            float width = bodyRect.rect.width;
            if (width <= 0f)
                return;

            float height = Mathf.Max(baseHeight, bodyTop + bodyLabel.GetPreferredValues(bodyLabel.text, width, 0f).y);
            layout.minHeight = height;
            layout.preferredHeight = height;
            bodyRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height - bodyTop);
        }

        // 원화 표에 등록된 유닛 항목 (없으면 null)
        public SummonVisualTable.Entry VisualOf(UnitDefinition definition)
        {
            return visuals != null && visuals.TryGet(definition, out SummonVisualTable.Entry visual) ? visual : null;
        }

        // 원화 표에 적힌 짧은 이름 (없으면 유닛 이름)
        public string ShortNameOf(UnitDefinition definition)
        {
            return visuals != null && visuals.TryGet(definition, out SummonVisualTable.Entry visual)
                && string.IsNullOrEmpty(visual.DisplayName) == false
                ? visual.DisplayName
                : definition.DisplayName;
        }

        // 원화에서 얼굴 중심(faceCenter) 둘레의 정사각형(폭 faceSize)만 잘라 보여줌
        void ShowPortrait(SummonVisualTable.Entry visual)
        {
            if (visual == null)
            {
                portrait.enabled = false;
                return;
            }

            portrait.texture = visual.portrait.texture;
            portrait.uvRect = visual.FaceUv();
            portrait.enabled = true;
        }

        // 산탄 수 (하우스 룰로 늘었으면 늘어난 수를 붙임, 예: 7(+2))
        static string PelletText(UnitDefinition definition, HouseRule rule)
        {
            int bonus = rule == null ? 0 : rule.SpreadBonus;
            return bonus > 0 ? $"{definition.PelletCount + bonus}<color={BuffHex}>(+{bonus})</color>" : definition.PelletCount.ToString();
        }

        static string PatternText(UnitDefinition definition, HouseRule rule)
        {
            string name = AttackPatternNames.Of(definition.Pattern);
            float area = rule == null ? 1f : rule.AreaScale;

            switch (definition.Pattern)
            {
                case AttackPattern.Shotgun:
                    return Loc.F("info.pattern_shotgun", name, PelletText(definition, rule), definition.ConeAngle, definition.MaxPelletsPerTarget);
                case AttackPattern.RoyalSalvo:
                    return Loc.F("info.pattern_salvo", name);
                case AttackPattern.Multi:
                    int bonus = rule == null ? 0 : rule.SpreadBonus;
                    string multi = Loc.F("info.pattern_multi", name, definition.MultiTargets + bonus);
                    return bonus > 0 ? $"{multi} <color={BuffHex}>(+{bonus})</color>" : multi;
                case AttackPattern.Splash:
                    return Loc.F("info.pattern_splash", name, definition.SplashRadius * area);
                case AttackPattern.Pierce:
                    return Loc.F("info.pattern_pierce", definition.StraightPierce ? Loc.T("info.straight_pierce") : name, definition.PierceLength * area);
                default:
                    return name;
            }
        }
    }
}
