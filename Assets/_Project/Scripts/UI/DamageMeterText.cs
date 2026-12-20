using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    public static class DamageMeterText
    {
        public static string Summary(GameFlowController.RoundSummary round)
        {
            if (round.Cleared)
            {
                float spare = Mathf.Max(0f, round.TimeLimit - round.Elapsed);
                return Loc.F("meter.cleared_time", round.Elapsed, round.TimeLimit, spare);
            }

            if (round.RemainingMaxHp <= 0f)
            {
                return string.Empty;
            }

            float percent = round.RemainingHp / round.RemainingMaxHp * 100f;
            string ratio = Share(percent);
            return Loc.F("meter.remaining_hp", Mathf.CeilToInt(round.RemainingHp), Mathf.CeilToInt(round.RemainingMaxHp), ratio);
        }

        public static string Share(float percent)
        {
            if (percent > 0f && percent < 1f)
            {
                return Loc.T("meter.under_one");
            }
            return $"{percent:0.#}%";
        }
    }

    // 결과 화면별로 행을 한 번만 만들고, 다시 열 때 내용과 표시할 행 수만 바꾼다.
    sealed class DamageMeterView
    {
        const float HeaderHeight = 62f;
        const float TabHeight = 76f;
        Button recentTab, totalTab, previous, next;
        PlacementController placement;
        GameFlowController.RoundSummary? recent;
        RunStats.DamageTotal[] totals;
        double cumulativeDamage;
        int pageSize;
        int page;
        bool cumulative;
        bool history;
        readonly RectTransform root;
        readonly TMP_Text template;
        readonly TMP_Text header;
        readonly UnitInfoCard info;
        readonly List<Row> rows = new List<Row>();
        readonly float rowHeight;

        sealed class Row
        {
            public RectTransform Root;
            public RawImage Portrait;
            public TMP_Text Name;
            public TMP_Text Amount;
            public TMP_Text Share;
            public RectTransform Fill;
            public Image Accent;
        }

        public DamageMeterView(TMP_Text body, float height)
        {
            template = body;
            rowHeight = height;
            info = Object.FindAnyObjectByType<UnitInfoCard>(FindObjectsInactive.Include);
            root = Rect("DamageMeter", body.transform.parent, 0, 0, 880, 0);
            root.pivot = new Vector2(0.5f, 1f);
            root.gameObject.SetActive(false);
            header = Label(root, "Total", 0, -HeaderHeight / 2, 880, 28, TextAlignmentOptions.Center);
        }

        public float Height => root.sizeDelta.y;

        public void Show(GameFlowController.RoundSummary? summary, int limit)
        {
            history = false;
            recent = summary;
            totals = null;
            pageSize = limit;
            SelectTab(false);
        }

        public void ShowHistory(GameFlowController.RoundSummary? summary, RunStats.DamageTotal[] ranked, int limit)
        {
            // 랭킹 서버의 응답으로 결과 창이 다시 그려져도 보던 탭과 페이지를 유지한다.
            bool preserve = history && recent?.Wave == summary?.Wave;
            history = true;
            recent = summary;
            totals = ranked;
            pageSize = limit;
            cumulativeDamage = 0;
            foreach (var entry in totals)
            {
                cumulativeDamage += entry.amount;
            }

            if (recentTab == null)
            {
                placement = Object.FindAnyObjectByType<PlacementController>(FindObjectsInactive.Include);
                recentTab = ButtonAt(Loc.T("meter.tab_recent"), -216, -34, 420, 68, () => SelectTab(false));
                totalTab = ButtonAt(Loc.T("meter.tab_total"), 216, -34, 420, 68, () => SelectTab(true));
                previous = ButtonAt(Loc.T("meter.prev"), -372, -107, 130, 56, () => ChangePage(-1));
                next = ButtonAt(Loc.T("meter.next"), 372, -107, 130, 56, () => ChangePage(1));
            }
            if (!preserve)
            {
                SelectTab(!summary.HasValue);
                return;
            }
            Render();
        }

        Button ButtonAt(string text, float x, float y, float width, float height, UnityEngine.Events.UnityAction click)
        {
            var rect = Rect(text, root, x, y, width, height);
            var button = rect.gameObject.AddComponent<Button>();
            rect.gameObject.AddComponent<CanvasRenderer>();
            var surface = rect.gameObject.AddComponent<ArenaPanelGraphic>();
            surface.SetFinish(ArenaPanelGraphic.Finish.Tab);
            button.targetGraphic = surface;
            StyleButton(button, false);
            button.onClick.AddListener(click);
            Label(rect, "Label", 0, 0, width, 31, TextAlignmentOptions.Center).text = text;
            return button;
        }

        static void StyleButton(Button button, bool selected)
        {
            var surface = (ArenaPanelGraphic)button.targetGraphic;
            surface.Configure(selected ? UiStyle.TabSelected : UiStyle.TabIdle,
                selected ? UiStyle.TableButtonEdge : UiStyle.TabEdge, false);
            surface.raycastTarget = true;
        }

        void SetAvailable(Button button, bool available)
        {
            button.interactable = available;
            button.GetComponentInChildren<TMP_Text>(true).color = available ? template.color : UiStyle.TextDisabled;
        }

        void SelectTab(bool showTotal)
        {
            cumulative = showTotal;
            page = 0;
            Render();
        }

        void ChangePage(int delta)
        {
            page += delta;
            Render();
        }

        void Render()
        {
            var damage = recent?.Damage;
            int recentCount = damage?.Count ?? 0;
            int totalCount = totals?.Length ?? 0;
            int length = cumulative ? totalCount : recentCount;
            int pages = Mathf.Max(1, Mathf.CeilToInt(length / (float)Mathf.Max(1, pageSize)));
            page = Mathf.Clamp(page, 0, pages - 1);
            int offset = page * pageSize;
            int count = Mathf.Min(pageSize, length - offset);
            double total = cumulative ? cumulativeDamage : recent?.TotalDamage ?? 0f;
            bool visible = history || count > 0 || total > 0;
            root.gameObject.SetActive(visible);
            // 두 탭의 높이를 맞춰 탭 전환이나 페이지 이동 중에 버튼이 움직이지 않게 한다.
            int capacity = history ? Mathf.Min(pageSize, Mathf.Max(recentCount, totalCount)) : count;
            float inset = history ? TabHeight : 0f;
            root.sizeDelta = new Vector2(880, visible ? inset + HeaderHeight + rowHeight * capacity : 0f);
            if (!visible)
            {
                return;
            }

            if (recentTab != null)
            {
                recentTab.gameObject.SetActive(history);
                totalTab.gameObject.SetActive(history);
                SetAvailable(recentTab, recent.HasValue);
                StyleButton(recentTab, !cumulative);
                StyleButton(totalTab, cumulative);
                previous.gameObject.SetActive(history && pages > 1);
                next.gameObject.SetActive(history && pages > 1);
                SetAvailable(previous, page > 0);
                SetAvailable(next, page + 1 < pages);
            }

            header.rectTransform.anchoredPosition = new Vector2(0, -inset - HeaderHeight / 2);
            header.rectTransform.sizeDelta = new Vector2(history && pages > 1 ? 598 : 880, 44);
            string title = cumulative ? Loc.T("meter.title_total") : Loc.T("meter.title_recent");
            string suffix = history && pages > 1 ? $"   ·   {page + 1} / {pages}" : "";
            if (!history && count < length)
            {
                suffix = Loc.F("meter.top", count);
            }
            if (!cumulative && damage != null)
            {
                double onBoard = 0;
                foreach (var entry in damage)
                {
                    onBoard += entry.Amount;
                }
                if (total - onBoard > System.Math.Max(0.01, total * 0.00001))
                {
                    title = Loc.T("meter.title_retired");
                }
            }
            header.text = length == 0 && total == 0 ? Loc.T("meter.empty")
                : Loc.F("meter.header", title, total, suffix);
            while (rows.Count < count)
            {
                rows.Add(CreateRow(rows.Count));
            }

            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                row.Root.gameObject.SetActive(i < count);
                if (i >= count)
                {
                    continue;
                }
                row.Root.anchoredPosition = new Vector2(0, -inset - HeaderHeight - (i + 0.5f) * rowHeight);
                if (cumulative)
                {
                    var entry = totals[offset + i];
                    var definition = placement != null ? placement.UnitTable.FindById(entry.id) : null;
                    SetRow(row, definition, entry.name, entry.amount, total);
                }
                else
                {
                    var entry = damage[offset + i];
                    var unit = entry.Unit;
                    string star = unit.HasStars ? $" <color={UiStyle.GoldHex}>★{unit.Star}</color>" : "";
                    string copies = entry.Count > 1 ? $" ×{entry.Count}" : "";
                    SetRow(row, unit.Definition, unit.Definition.DisplayName, entry.Amount, total, star + copies);
                }
            }
        }

        void SetRow(Row row, UnitDefinition definition, string fallback, double amount, double total, string suffix = "")
        {
            var visual = info != null && definition != null ? info.VisualOf(definition) : null;
            row.Portrait.enabled = visual != null;
            if (visual != null)
            {
                row.Portrait.texture = visual.portrait.texture;
                row.Portrait.uvRect = visual.FaceUv();
            }
            string name = visual != null && !string.IsNullOrEmpty(visual.DisplayName) ? visual.DisplayName : fallback;
            SetCell(row.Name, name + suffix);
            SetCell(row.Amount, $"{amount:N0}");
            float share = total > 0 ? Mathf.Clamp01((float)(amount / total)) : 0f;
            SetCell(row.Share, DamageMeterText.Share(share * 100f));
            row.Accent.color = definition != null ? UnitRarityNames.ColorOf(definition.Rarity) : UiStyle.TextMuted;
            row.Fill.anchorMax = new Vector2(share, 1f);
        }

        static void SetCell(TMP_Text label, string value)
        {
            // 페이지 전환으로 행을 재사용할 때 이전 값에 맞춰 줄인 글자 크기를 복원한다.
            label.enableAutoSizing = false;
            label.fontSize = label.fontSizeMax;
            label.text = value;
            float width = label.GetPreferredValues(value, Mathf.Infinity, Mathf.Infinity).x;
            float available = label.rectTransform.sizeDelta.x - 2f;
            if (width > available)
            {
                label.fontSize = Mathf.Max(label.fontSizeMin, label.fontSizeMax * available / width);
            }
        }

        public void SetTop(float y) => root.anchoredPosition = new Vector2(0, y);

        Row CreateRow(int index)
        {
            var line = Rect("Unit", root, 0, -HeaderHeight - (index + 0.5f) * rowHeight, 880, rowHeight);
            var stripe = line.gameObject.AddComponent<Image>();
            stripe.color = index % 2 == 0 ? UiStyle.RowEven : UiStyle.RowOdd;
            stripe.raycastTarget = false;
            float size = rowHeight - 6f;
            var portrait = Rect("Portrait", line, -410, 0, size, size).gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;
            var track = Rect("Track", line, 41, 0, 224, 15).gameObject.AddComponent<Image>();
            track.raycastTarget = false;
            track.color = new Color32(52, 79, 78, 255);
            var fill = Rect("Damage", track.transform, 0, 0, 0, 0);
            fill.anchorMin = fill.pivot = Vector2.zero;
            var accent = fill.gameObject.AddComponent<Image>();
            accent.raycastTarget = false;
            return new Row
            {
                Root = line, Portrait = portrait, Fill = fill, Accent = accent,
                Name = Label(line, "Name", -232, 0, 282, 29, TextAlignmentOptions.MidlineLeft),
                Amount = Label(line, "Amount", 236, 0, 136, 29, TextAlignmentOptions.MidlineRight, Color.white),
                Share = Label(line, "Share", 389, 0, 102, 27, TextAlignmentOptions.MidlineRight, UiStyle.TitleGold),
            };
        }

        TMP_Text Label(Transform parent, string name, float x, float y, float width, float size, TextAlignmentOptions alignment, Color? color = null)
        {
            var label = Rect(name, parent, x, y, width, 44).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = template.font;
            label.fontSharedMaterial = template.fontSharedMaterial;
            label.color = color ?? template.color;
            label.alignment = alignment;
            label.fontSize = size;
            label.enableAutoSizing = true;
            label.fontSizeMin = 20;
            label.fontSizeMax = size;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            return label;
        }

        RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, parent == root ? 1f : .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }
    }
}
