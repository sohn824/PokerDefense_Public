using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * PhaseInfoPanel
     *
     * 손패가 없는 배치·전투 단계에 아래 펠트의 빈 자리를 채우는 정보판
     * 배치 단계 - 이번 웨이브의 적 종류별 수와 특성, 제한 시간
     * 전투 단계 - 남은 시간 막대, 남은 적 수(탱커·보스는 따로), 유닛별 피해(상위 몇 기)를 실시간으로 보여줌
     * 대전에서 상대 화면(OpponentScreen)이 옆에 보이면 왼쪽 반으로 좁아지고, 상대 화면을 크게 보면 숨음
     * 위는 상황 카드 아래에 붙이고, 높이는 내용만큼이되 행동 버튼 위를 넘지 않음 (상황 카드는 유닛 정보에 따라 길어짐)
     * 줄과 글은 Awake에서 코드로 만듦 (씬에는 루트와 참조만 둠)
     */
    public sealed class PhaseInfoPanel : MonoBehaviour
    {
        [SerializeField] StageController stage;
        [SerializeField] RoundController round;
        [SerializeField] CombatController combat;
        [SerializeField] GameFlowController flow;

        [Tooltip("유닛 이름·초상화를 읽는 데 씀")]
        [SerializeField] UnitInfoCard info;

        [Tooltip("이 아래부터 판을 그림")]
        [SerializeField] RectTransform situationCard;

        [Tooltip("이 위까지 판을 그림")]
        [SerializeField] RectTransform bottomArea;

        [Tooltip("글꼴을 빌려 올 글")]
        [SerializeField] TMP_Text template;

        [Tooltip("대전에서 옆에 보이는 상대 화면")]
        [SerializeField] OpponentScreen opponent;

        // 판 바깥 여백과 안쪽 여백
        internal const float Gap = 22f;
        const float Pad = 30f;

        // 이보다 낮으면 판을 숨김 (상황 카드가 길게 늘어난 경우)
        const float MinHeight = 220f;

        // 머리 줄, 시간 막대, 줄 높이
        const float HeaderHeight = 52f;
        const float BarHeight = 22f;
        const float RowHeight = 76f;

        // 유닛을 골라 판이 낮아졌을 때 피해 줄을 좁히는 최소 높이 (이보다 더 좁혀야 하면 줄 수를 줄임)
        const float MinRowHeight = 54f;
        const float PortraitSize = 62f;

        // 본문·보조 글 크기 (1080 폭 기준 최소 크기 규칙)
        const float BodySize = 30f;
        const float CaptionSize = 26f;

        // 피해 줄을 다시 셀 간격 (CollectDamage가 목록을 새로 만들므로 매 프레임 부르지 않음)
        const float DamageRefresh = 0.25f;

        // 남은 시간이 이 값(초) 이하면 경고색으로 바꿈 (보스가 남아 있으면 더 일찍)
        const float LowSeconds = 5f;
        const float BossLowSeconds = 10f;

        // 경고 중 1초마다 남은 시간 글을 키우는 비율
        const float PulseScale = 0.15f;

        // 탱커·보스 수를 적는 칩의 그림 크기와 칩 사이 간격, 좁은 판에서 칩이 차지하는 줄 높이
        const float ChipIcon = 44f;
        const float ChipGap = 24f;
        const float ChipRowHeight = 52f;

        // 시간이 다 됐을 때 남아 있기 쉬워 수를 따로 적는 적
        static readonly EnemyType[] ChipTypes = { EnemyType.Tank, EnemyType.Boss };

        // 적 종류 표시 순서 (보스는 항상 끝)
        static readonly EnemyType[] Order =
        {
            EnemyType.Normal, EnemyType.Swarm, EnemyType.Runner, EnemyType.Tank, EnemyType.Boss,
        };

        sealed class Row
        {
            public RectTransform Root;
            public Image Icon;
            public RawImage Portrait;
            public TMP_Text Name;
            public TMP_Text Note;
            public RectTransform Fill;
            public Image Track;
        }

        sealed class Chip
        {
            public Image Icon;
            public TMP_Text Label;
        }

        RectTransform rect;
        ArenaPanelGraphic plate;
        TMP_Text header;
        TMP_Text headerRight;
        RectTransform timeTrack;
        RectTransform timeFill;
        Image timeFillImage;
        readonly Chip[] chips = new Chip[ChipTypes.Length];
        readonly List<Row> rows = new List<Row>();

        // 상대 화면이 옆에 있어 왼쪽 반으로 좁아졌는지
        bool narrow;

        float nextDamage;
        int damageRows;

        // 이번 전투에서 판에 들어간 최대 줄 수 (판이 낮아져도 이만큼은 줄을 좁혀서 보여 줌)
        int combatCapacity;
        CombatContext shownCombat;
        bool lastFighting;

        readonly int[] count = new int[System.Enum.GetValues(typeof(EnemyType)).Length];
        readonly EnemyDefinition[] sample = new EnemyDefinition[System.Enum.GetValues(typeof(EnemyType)).Length];

        void Awake()
        {
            rect = (RectTransform)transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1f);

            gameObject.AddComponent<CanvasRenderer>();
            plate = gameObject.AddComponent<ArenaPanelGraphic>();
            plate.SetFinish(ArenaPanelGraphic.Finish.Odds);
            plate.raycastTarget = false;

            header = Text("Header", BodySize, TextAlignmentOptions.Left);
            header.color = UiStyle.TitleGold;
            header.fontStyle = FontStyles.Bold;
            headerRight = Text("HeaderRight", CaptionSize, TextAlignmentOptions.Right);
            headerRight.color = UiStyle.TextBody;
            LayoutHeader();

            timeTrack = Bar("TimeTrack", rect, out timeFill, UiStyle.SliderFill);
            Place(timeTrack, Pad, -Pad - HeaderHeight - 6f, -Pad * 2f, BarHeight);
            timeFillImage = timeFill.GetComponent<Image>();

            for (int i = 0; i < chips.Length; i++)
            {
                Image icon = NewRect("ChipIcon" + i, rect).gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                chips[i] = new Chip { Icon = icon, Label = Text("ChipLabel" + i, CaptionSize, TextAlignmentOptions.Left) };
            }
        }

        void Update()
        {
            StageContext s = stage.Stage;
            WaveDefinition wave = s.CurrentWave;
            bool fighting = combat.IsFighting;
            bool show = wave != null && flow.IsFinished == false && s.IsGameOver == false
                        && (fighting || round.Phase != RoundPhase.Exchange) && opponent.IsExpanded == false;

            if (show && Layout() == false)
            {
                show = false;
            }

            plate.enabled = show;
            for (int i = 0; i < transform.childCount; i++)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (show == false && child.activeSelf)
                {
                    child.SetActive(false);
                }
            }

            if (show == false)
            {
                lastFighting = false;
                return;
            }

            header.gameObject.SetActive(true);
            headerRight.gameObject.SetActive(true);

            if (fighting)
            {
                // 전투가 막 시작했으면 피해 줄을 바로 채움
                if (lastFighting == false)
                {
                    nextDamage = 0f;
                }
                ShowCombat(combat.LatestCombatContext);
            }
            else
            {
                ShowWave(wave);
            }
            lastFighting = fighting;
        }

        // 상황 카드 아래부터 행동 버튼 위까지로 판 높이를 맞춤 (너무 낮으면 false)
        bool Layout()
        {
            RectTransform parent = (RectTransform)rect.parent;
            float top = LocalY(situationCard, situationCard.rect.yMin, parent) - Gap;
            float bottom = LocalY(bottomArea, bottomArea.rect.yMax, parent) + Gap;
            float height = top - bottom;
            if (height < MinHeight)
            {
                return false;
            }

            if (narrow != opponent.IsShown)
            {
                narrow = opponent.IsShown;
                LayoutHeader();
            }

            float beside = narrow ? opponent.Width + Gap : 0f;
            rect.anchoredPosition = new Vector2(-beside * 0.5f, top);
            rect.sizeDelta = new Vector2(situationCard.rect.width - Gap * 2f - beside, height);
            return true;
        }

        // 머리 줄 - 넓으면 양 끝에 놓고, 좁으면 겹치지 않게 반씩 나눠 넘치는 글을 줄임
        void LayoutHeader()
        {
            foreach (TMP_Text text in new[] { header, headerRight })
            {
                Place(text.rectTransform, Pad, -Pad, -Pad * 2f, HeaderHeight);
                Fit(text, text == header ? BodySize : CaptionSize);
            }

            header.rectTransform.anchorMax = new Vector2(narrow ? 0.5f : 1f, 1f);
            headerRight.rectTransform.anchorMin = new Vector2(narrow ? 0.5f : 0f, 1f);
            if (narrow)
            {
                header.rectTransform.sizeDelta = headerRight.rectTransform.sizeDelta = new Vector2(-Pad - 6f, HeaderHeight);
                headerRight.rectTransform.anchoredPosition = new Vector2(6f, -Pad);
            }
        }

        // 좁은 판에서만 글을 폭에 맞춰 줄임
        void Fit(TMP_Text text, float size)
        {
            text.enableAutoSizing = narrow;
            text.fontSizeMin = 18f;
            text.fontSizeMax = size;
            text.fontSize = size;
        }

        // other 안의 y 위치를 parent 기준 y로 바꿈
        internal static float LocalY(RectTransform other, float y, RectTransform parent)
        {
            Vector3 world = other.TransformPoint(new Vector3(0f, y, 0f));
            return parent.InverseTransformPoint(world).y - parent.rect.center.y;
        }

        // 배치 단계 - 적 종류마다 그림, 이름 × 수, 특성
        void ShowWave(WaveDefinition wave)
        {
            timeTrack.gameObject.SetActive(false);
            HideChips();
            ShowTimeLow(false, 0f);
            header.text = Loc.T("phase.wave_enemies");
            headerRight.text = Loc.F("phase.time_limit", HouseRule.TimeLimitOf(wave, combat.CurrentRule));

            CollectWave(wave);

            int shown = 0;
            int capacity = Capacity(HeaderHeight);
            foreach (EnemyType type in Order)
            {
                int n = count[(int)type];
                if (n == 0 || shown >= capacity)
                {
                    continue;
                }

                Row row = RowAt(shown++, HeaderHeight);
                Sprite art = sample[(int)type].ArtFor(AimDirection.Down);
                row.Icon.gameObject.SetActive(art != null);
                row.Icon.sprite = art;
                row.Portrait.gameObject.SetActive(false);
                row.Track.gameObject.SetActive(false);
                string name = type == EnemyType.Boss ? $"<color=#E8894F>{EnemyTypeNames.Of(type)}</color>" : EnemyTypeNames.Of(type);
                row.Name.text = $"<b>{name}</b> × {n}";
                row.Note.text = narrow ? string.Empty : EnemyTypeNames.TraitOf(type);
            }
            HideRowsFrom(shown);
            FitTo(HeaderHeight + shown * RowHeight);
        }

        // 웨이브의 적 종류별 수와 그림으로 쓸 적을 모음
        void CollectWave(WaveDefinition wave)
        {
            System.Array.Clear(count, 0, count.Length);
            System.Array.Clear(sample, 0, sample.Length);
            foreach (WaveDefinition.SpawnEntry e in wave.Entries)
            {
                if (e.enemy != null && e.count > 0)
                {
                    int type = (int)e.enemy.Type;
                    count[type] += HouseRule.CountOf(e, combat.CurrentRule);
                    sample[type] ??= e.enemy;
                }
            }
        }

        // 적이 남은 채로 시간이 거의 다 됐는지
        internal static bool IsTimeLow(CombatContext context)
        {
            return context.UnresolvedEnemies > 0
                && context.TimeLimit - context.ElapsedTime <= (context.UnresolvedBosses > 0 ? BossLowSeconds : LowSeconds);
        }

        // 시간 막대와 글의 색을 정하고, 경고 중이면 초가 바뀔 때마다 글을 키웠다가 줄임 (좁은 판은 옆 글과 겹치므로 색만 바꿈)
        void ShowTimeLow(bool low, float left)
        {
            header.color = low ? UiStyle.Warning : UiStyle.TitleGold;
            timeFillImage.color = low ? UiStyle.Warning : UiStyle.SliderFill;
            float pulse = low && narrow == false ? Mathf.Pow(Mathf.Repeat(left, 1f), 3f) : 0f;
            header.rectTransform.localScale = Vector3.one * (1f + PulseScale * pulse);
        }

        // 이번 웨이브에 나오는 탱커·보스의 남은 수를 적음 (없으면 false)
        // 넓은 판은 남은 적 글 왼쪽에, 좁은 판은 시간 막대 아래 한 줄에 놓음
        bool ShowChips(CombatContext context)
        {
            bool any = false;
            float iconTop = narrow ? -Pad - HeaderHeight - BarHeight - 14f : -Pad - (HeaderHeight - ChipIcon) * 0.5f;
            float x = narrow ? Pad : rect.rect.width - Pad - headerRight.preferredWidth - ChipGap;

            // 넓은 판은 오른쪽부터 채우므로 거꾸로 돌아 탱커가 왼쪽에 옴
            for (int step = 0; step < chips.Length; step++)
            {
                int i = narrow ? step : chips.Length - 1 - step;
                Chip chip = chips[i];
                EnemyType type = ChipTypes[i];
                bool shown = sample[(int)type] != null;
                chip.Icon.gameObject.SetActive(shown);
                chip.Label.gameObject.SetActive(shown);

                if (shown == false)
                {
                    continue;
                }

                any = true;
                int left = context.UnresolvedOf(type);
                chip.Icon.sprite = sample[(int)type].ArtFor(AimDirection.Down);
                chip.Label.text = $"{EnemyTypeNames.Of(type)} <b>{left}</b>";
                chip.Label.color = left > 0 ? UiStyle.TextPrimary : UiStyle.TextMuted;

                float labelWidth = chip.Label.preferredWidth;
                float width = ChipIcon + 8f + labelWidth;
                float start = narrow ? x : x - width;
                Place(chip.Icon.rectTransform, start, iconTop, ChipIcon, ChipIcon, false);
                Place(chip.Label.rectTransform, start + ChipIcon + 8f, iconTop, labelWidth, ChipIcon, false);
                x = narrow ? x + width + ChipGap : start - ChipGap;
            }

            return any;
        }

        void HideChips()
        {
            foreach (Chip chip in chips)
            {
                chip.Icon.gameObject.SetActive(false);
                chip.Label.gameObject.SetActive(false);
            }
        }

        // 전투 단계 - 남은 시간 막대, 남은 적 수, 유닛별 피해
        void ShowCombat(CombatContext context)
        {
            float limit = context.TimeLimit;
            float left = Mathf.Max(0f, limit - context.ElapsedTime);
            header.text = Loc.F("phase.time_left", left);
            headerRight.text = Loc.F("phase.enemies_left", context.UnresolvedEnemies, context.TotalEnemies);
            timeTrack.gameObject.SetActive(true);
            timeFill.anchorMax = new Vector2(limit > 0f ? left / limit : 0f, 1f);
            ShowTimeLow(IsTimeLow(context), left);

            if (shownCombat != context)
            {
                shownCombat = context;
                combatCapacity = 0;
                CollectWave(context.Wave);
            }

            bool chipRow = ShowChips(context) && narrow;
            float top = HeaderHeight + BarHeight + 20f + (chipRow ? ChipRowHeight : 0f);

            float space = rect.rect.height - Pad * 2f - top;
            combatCapacity = Mathf.Max(combatCapacity, Capacity(top));
            int fit = Mathf.Min(combatCapacity, Mathf.Max(0, Mathf.FloorToInt(space / MinRowHeight)));

            // 유닛을 골라 판 높이가 바뀌면 다음 갱신을 기다리지 않고 바로 다시 맞춤
            if (Time.unscaledTime < nextDamage && damageRows <= fit)
            {
                float kept = FitRowHeight(damageRows, space);
                for (int i = 0; i < damageRows; i++)
                {
                    RowAt(i, top, kept);
                }
                FitTo(top + damageRows * kept);
                return;
            }
            nextDamage = Time.unscaledTime + DamageRefresh;

            List<CombatContext.UnitDamage> damage = context.CollectDamage();
            float best = damage.Count > 0 ? Mathf.Max(1f, damage[0].Amount) : 1f;
            int shown = Mathf.Min(damage.Count, fit);
            float rowHeight = FitRowHeight(shown, space);
            for (int i = 0; i < shown; i++)
            {
                CombatContext.UnitDamage d = damage[i];
                Row row = RowAt(i, top, rowHeight);
                row.Icon.gameObject.SetActive(false);
                SummonVisualTable.Entry visual = info.VisualOf(d.Unit.Definition);
                row.Portrait.gameObject.SetActive(visual != null);
                if (visual != null)
                {
                    row.Portrait.texture = visual.portrait.texture;
                    row.Portrait.uvRect = visual.FaceUv();
                }
                string grade = d.Unit.HasStars ? $" <color={UiStyle.GoldHex}>{d.Unit.GradeLabel}</color>" : "";
                string many = d.Count > 1 ? $" <size=80%>×{d.Count}</size>" : "";
                row.Name.text = $"<color={UnitRarityNames.HexOf(d.Unit.Definition.Rarity)}>{info.ShortNameOf(d.Unit.Definition)}</color>{grade}{many}";
                row.Note.text = $"{d.Amount:N0}";
                row.Track.gameObject.SetActive(true);
                row.Fill.anchorMax = new Vector2(d.Amount / best, 1f);
            }
            HideRowsFrom(shown);
            damageRows = shown;
            FitTo(top + shown * rowHeight);
        }

        // count줄이 space 높이에 들어가는 줄 높이 (넉넉하면 RowHeight)
        static float FitRowHeight(int count, float space)
        {
            return count > 0 ? Mathf.Min(RowHeight, space / count) : RowHeight;
        }

        // 판 높이를 내용(머리 포함 높이 content)에 맞춰 줄임 (Layout이 정한 최대 높이는 넘지 않음)
        void FitTo(float content)
        {
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, Mathf.Min(rect.sizeDelta.y, content + Pad * 2f));
        }

        // 머리 아래 top부터 판 안에 들어가는 줄 수
        int Capacity(float top)
        {
            return Mathf.Max(0, Mathf.FloorToInt((rect.rect.height - Pad * 2f - top) / RowHeight));
        }

        void HideRowsFrom(int index)
        {
            for (int i = index; i < rows.Count; i++)
            {
                if (rows[i].Root.gameObject.activeSelf)
                {
                    rows[i].Root.gameObject.SetActive(false);
                }
            }
        }

        // index번째 줄을 top 아래에 놓고 켬 (없으면 만듦)
        // 줄이 좁아지면 글자 크기는 그대로 두고 그림과 글·막대 사이 여백을 줄임
        Row RowAt(int index, float top, float height = RowHeight)
        {
            while (rows.Count <= index)
            {
                rows.Add(CreateRow(rows.Count));
            }

            Row row = rows[index];
            row.Root.gameObject.SetActive(true);
            Place(row.Root, Pad, -Pad - top - index * height, -Pad * 2f, height);

            float t = Mathf.InverseLerp(MinRowHeight, RowHeight, height);
            float portrait = Mathf.Lerp(MinRowHeight - 6f, PortraitSize, t);
            float textLeft = PortraitSize + 20f;
            float textTop = Mathf.Lerp(0f, -4f, t);
            Place(row.Portrait.rectTransform, (PortraitSize - portrait) * 0.5f, -(height - portrait) * 0.5f, portrait, portrait, false);
            Place(row.Name.rectTransform, textLeft, textTop, -textLeft - (narrow ? 110f : 300f), 42f);
            Fit(row.Name, BodySize);
            Place(row.Note.rectTransform, textLeft, textTop, -textLeft, 42f);
            Place(row.Track.rectTransform, textLeft, Mathf.Lerp(-40f, -50f, t), -textLeft, 10f);
            return row;
        }

        // 왼쪽 그림(적 아이콘 또는 유닛 초상화), 이름, 오른쪽 보조 글, 이름 아래 피해 막대
        Row CreateRow(int index)
        {
            Row row = new Row();
            row.Root = NewRect("Row" + index, rect);

            row.Icon = NewRect("Icon", row.Root).gameObject.AddComponent<Image>();
            row.Icon.preserveAspect = true;
            row.Icon.raycastTarget = false;
            Place(row.Icon.rectTransform, 0f, -(RowHeight - PortraitSize) * 0.5f, PortraitSize, PortraitSize, false);

            row.Portrait = NewRect("Portrait", row.Root).gameObject.AddComponent<RawImage>();
            row.Portrait.raycastTarget = false;

            row.Name = Text("Name", BodySize, TextAlignmentOptions.Left, row.Root);
            row.Note = Text("Note", CaptionSize, TextAlignmentOptions.Right, row.Root);
            row.Note.color = UiStyle.TextMuted;

            row.Track = Bar("Track", row.Root, out row.Fill, UiStyle.TableGold).GetComponent<Image>();
            return row;
        }

        // 바탕 막대와 그 안을 왼쪽부터 채우는 막대 (채움 비율은 fill.anchorMax.x)
        static RectTransform Bar(string name, RectTransform parent, out RectTransform fill, Color tint)
        {
            RectTransform track = NewRect(name, parent);
            Image back = track.gameObject.AddComponent<Image>();
            back.color = new Color(0f, 0f, 0f, 0.45f);
            back.raycastTarget = false;
            fill = NewRect("Fill", track);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Image front = fill.gameObject.AddComponent<Image>();
            front.color = tint;
            front.raycastTarget = false;
            return track;
        }

        TMP_Text Text(string name, float size, TextAlignmentOptions alignment, RectTransform parent = null)
        {
            TextMeshProUGUI text = NewRect(name, parent != null ? parent : rect).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = template.font;
            text.fontSize = size;
            text.color = UiStyle.TextPrimary;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        static RectTransform NewRect(string name, RectTransform parent)
        {
            RectTransform rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        // 부모 왼쪽 위 기준으로 놓음 (stretch면 width는 부모 폭에 더할 값, 아니면 고정 폭)
        static void Place(RectTransform rt, float left, float top, float width, float height, bool stretch = true)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(stretch ? 1f : 0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, top);
            rt.sizeDelta = new Vector2(width, height);
        }
    }
}
