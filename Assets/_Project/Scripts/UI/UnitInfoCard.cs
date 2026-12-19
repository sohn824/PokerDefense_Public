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

        // 초상화 칸의 바탕은 끄고 뒤판의 구분선 왼쪽에 초상화만 보이게 함
        void Awake()
        {
            portrait.transform.parent.GetComponent<Image>().enabled = false;
            bodyLabel.color = UiStyle.TextBody;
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
        public void ShowComparison(UnitInstance current, UnitInstance incoming, float? share, bool goal, bool combine)
        {
            ShowPortrait(VisualOf(incoming.Definition));
            string Name(UnitInstance u) => $"<color={UnitRarityNames.HexOf(u.Definition.Rarity)}>{ShortNameOf(u.Definition)}{(u.HasStars ? u.GradeLabel : "")}</color>";
            string Stats(UnitInstance u) => Loc.F("info.compare_stats", UnitRarityNames.Tag(u.Definition.Rarity), AttackPatternNames.Of(u.Definition.Pattern), u.AttackPower, u.AttacksPerSecond, u.Definition.Pattern == AttackPattern.RoyalSalvo ? Loc.T("info.per_set") : Loc.T("info.per_shot"), u.Range);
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
            bodyLabel.text = Loc.F("info.compare_body", Stats(current), Stats(incoming), shareText, note, hint);
            FitHeight();
        }

        public void Show(UnitInstance unit, string hint)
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
            string prefix = source != null ? $"<color=#EBC787>{source}</color> " : "";
            // 이름 ★ 뒤에 공격 방식을 작게 붙임 (특수 수치가 있는 방식은 수치까지)
            string kind = PatternText(definition) + (definition.TargetHighestHp ? Loc.T("info.highest_hp") : "");
            // 이름은 희귀도 색으로 칠하고 공격 방식 앞에 희귀도를 붙임
            // 공격 방식은 이름보다 옅은 청회색으로 둠
            string rarity = UnitRarityNames.HexOf(definition.Rarity);
            nameLabel.text = $"{prefix}<b><color={rarity}>{displayName}</color></b> <color=#FFD76B>{unit.GradeLabel}</color>  <size=70%>{UnitRarityNames.Tag(definition.Rarity)} <color=#B3C3C0>· {kind}</color></size>";

            float power = unit.AttackPower;
            string body = Loc.F("info.body", power, unit.AttacksPerSecond, power * unit.AttacksPerSecond, unit.Range);

            if (definition.Pattern == AttackPattern.RoyalSalvo)
                body = Loc.F("info.body_salvo", power, unit.AttacksPerSecond, power * CombatContext.SalvoSize * unit.AttacksPerSecond, unit.Range);

            if (definition.Pattern == AttackPattern.Shotgun)
                body = Loc.F("info.body_shotgun", power, unit.AttacksPerSecond, power * definition.MaxPelletsPerTarget * unit.AttacksPerSecond, unit.Range);

            if (string.IsNullOrEmpty(hint) == false)
            {
                body += $"\n<color=#EBC787>{hint}</color>";
            }

            bodyLabel.text = body;
            FitHeight();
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

        static string PatternText(UnitDefinition definition)
        {
            string name = AttackPatternNames.Of(definition.Pattern);

            switch (definition.Pattern)
            {
                case AttackPattern.Shotgun:
                    return Loc.F("info.pattern_shotgun", name, definition.PelletCount, definition.ConeAngle, definition.MaxPelletsPerTarget);
                case AttackPattern.RoyalSalvo:
                    return Loc.F("info.pattern_salvo", name);
                case AttackPattern.Multi:
                    return Loc.F("info.pattern_multi", name, definition.MultiTargets);
                case AttackPattern.Splash:
                    return Loc.F("info.pattern_splash", name, definition.SplashRadius);
                case AttackPattern.Pierce:
                    return Loc.F("info.pattern_pierce", definition.StraightPierce ? Loc.T("info.straight_pierce") : name, definition.PierceLength);
                default:
                    return name;
            }
        }
    }
}
