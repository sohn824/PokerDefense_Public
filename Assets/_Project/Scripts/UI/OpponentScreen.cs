using System.Collections.Generic;
using PokerDefense.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * OpponentScreen - 대전 판에서 상대의 보드와 전투를 작은 창으로 보여 줌 (대전 판이 아니면 꺼짐)
     *
     * 영상을 받는 것이 아니라 OpponentReplay가 이 기기에서 계산한 상대의 전투를 그림
     * 유닛, 적, 체력 바만 그리고 이펙트, 피해 숫자, 소리는 뺌
     *
     * 두 사람이 모두 손패를 확정한 뒤부터 상황 카드 아래 오른쪽에 보이고, 정보판(PhaseInfoPanel)은 왼쪽 반으로 좁아짐
     * 전투 중에 누르면 아래 펠트를 채우도록 커지고, 다시 누르거나 다음 웨이브가 되면 작아짐
     * (배치 단계에는 아래에 버튼이 있어 커질 자리가 없음)
     * 하우스 룰 대전이면 크게 본 화면의 "룰 N" 버튼으로 상대가 고른 카드 목록을 엶
     */
    public sealed class OpponentScreen : MonoBehaviour
    {
        // 보드 좌표 1칸을 옮긴 크기, 창 크기에 맞춰 content의 배율로 줄임
        const float CellPixels = 100f;

        // 보드 중심에서 잘라 보여 주는 범위 (적이 걷는 길까지)
        const float ViewWidth = 7.1f;
        const float ViewHeight = 5.2f;

        // 배경 그림에서 보드 중심의 높이 (그림 전체를 1로 봄)
        const float BoardCenterV = 0.682f;

        // 작은 창의 폭, 아래 이름 줄의 높이, 이보다 낮으면 창을 숨김
        const float SmallWidth = 476f;
        const float NameHeight = 44f;
        const float MinHeight = 200f;
        const float ScreenMargin = 24f;

        const float StarSize = 30f;
        static readonly Color StarColor = new Color32(255, 214, 92, 255);
        static readonly Color SpecialStarColor = new Color32(190, 225, 255, 255);

        [SerializeField] RoundController round;
        [SerializeField] PlacementController placement;
        [SerializeField] StageController stage;
        [SerializeField] HouseRuleScreen houseScreen;

        [Tooltip("이 아래부터 창을 그림")]
        [SerializeField] RectTransform situationCard;

        [Tooltip("버튼이 보이는 동안에는 이 위까지만 창을 그림")]
        [SerializeField] RectTransform bottomArea;

        [SerializeField] Sprite background;
        [SerializeField] Sprite tile;

        [Tooltip("체력 바에 쓸 네모 스프라이트")]
        [SerializeField] Sprite square;

        [SerializeField] RectTransform window;
        [SerializeField] RectTransform board;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] TMP_Text sizeLabel;
        [SerializeField] Button houseButton;

        sealed class EnemyView
        {
            public GameObject Root;
            public Image Body;
            public Image BarBack;
            public Image BarFill;
        }

        MatchClient client;
        OpponentReplay replay;
        TMP_Text houseLabel;
        double lastNow;
        bool expanded;   // 크게 보기로 했는지
        bool canExpand;  // 아래에 버튼이 없어 커질 자리가 있는지

        RectTransform content;
        readonly Image[] units = new Image[GridBoard.SlotCount];
        readonly TMP_Text[] stars = new TMP_Text[GridBoard.SlotCount];
        readonly UnitInstance[] shownUnits = new UnitInstance[GridBoard.SlotCount];
        readonly List<EnemyView> enemies = new List<EnemyView>();
        readonly Dictionary<EnemyDefinition, float> barOffsets = new Dictionary<EnemyDefinition, float>();

        // 정보판이 자리를 비킬지 정할 때 읽음
        public bool IsShown => window.gameObject.activeSelf;
        public bool IsExpanded => IsShown && expanded && canExpand;
        public float Width => window.rect.width;

        void Awake()
        {
            window.gameObject.SetActive(false);
            if (GameSession.IsMatch == false)
            {
                enabled = false;
                return;
            }

            client = MatchSession.Client;
            replay = new OpponentReplay(placement.UnitTable, stage.NewStage());
            replay.BeginWave(client.Wave.Wave);
            client.WaveStarted += OnWaveStarted;
            client.HandRevealed += OnHandRevealed;
            client.OpponentActed += OnOpponentActed;
            client.CombatStarted += OnCombatStarted;
            window.GetComponent<Button>().onClick.AddListener(() => expanded = canExpand && expanded == false);
            houseButton.onClick.AddListener(() => houseScreen.OpenOpponentList(replay, client.Opponent.OpponentName));
            houseLabel = houseButton.GetComponentInChildren<TMP_Text>(true);
            Build();
        }

        void OnDestroy()
        {
            if (client == null)
            {
                return;
            }

            client.WaveStarted -= OnWaveStarted;
            client.HandRevealed -= OnHandRevealed;
            client.OpponentActed -= OnOpponentActed;
            client.CombatStarted -= OnCombatStarted;
        }

        void OnWaveStarted()
        {
            replay.BeginWave(client.Wave.Wave, client.LastHouseTurn);
            expanded = false;
        }

        void OnHandRevealed(MatchHand hand) => replay.Reveal(hand);
        void OnOpponentActed(MatchAction action) => replay.Act(action);

        // 두 사람은 같은 웨이브를 막고, 내 웨이브는 내 전투가 끝나야 넘어감
        void OnCombatStarted() => replay.StartCombat(stage.Stage.CurrentWave);

        void Update()
        {
            // 대전이 끝나면 결과 화면이 덮으므로 마지막 모습으로 멈춤
            if (client.Wave == null)
            {
                return;
            }

            // 옵션에서 꺼 두면 시간만 흘리고 계산은 쉼, 다시 켜면 그동안의 전투를 따라잡음
            double now = MatchSession.Now;
            replay.Advance(now - lastNow, DisplayPreferences.OpponentView);
            lastNow = now;

            bool show = DisplayPreferences.OpponentView && client.OpponentHand != null
                && round.Phase != RoundPhase.Exchange && Layout();
            if (window.gameObject.activeSelf != show)
            {
                window.gameObject.SetActive(show);
            }

            if (show && replay.IsCatchingUp == false)
            {
                DrawUnits();
                DrawEnemies();
            }
        }

        // 상황 카드 아래의 빈자리에 창을 맞춤 (너무 낮으면 false)
        bool Layout()
        {
            RectTransform parent = (RectTransform)window.parent;
            float top = PhaseInfoPanel.LocalY(situationCard, situationCard.rect.yMin, parent) - PhaseInfoPanel.Gap;
            canExpand = HasButton() == false;
            bool large = expanded && canExpand;
            float bottom = canExpand == false
                ? PhaseInfoPanel.LocalY(bottomArea, bottomArea.rect.yMax, parent) + PhaseInfoPanel.Gap
                : -parent.rect.height * 0.5f + ScreenMargin;
            float space = top - bottom;
            if (space < MinHeight)
            {
                return false;
            }

            float full = situationCard.rect.width - PhaseInfoPanel.Gap * 2f;
            float width = Mathf.Min(large ? full : SmallWidth, (space - NameHeight) * ViewWidth / ViewHeight);
            float height = width * ViewHeight / ViewWidth;
            window.sizeDelta = new Vector2(width, height + NameHeight);
            window.anchoredPosition = new Vector2(large ? 0f : (full - width) * 0.5f, top);
            board.sizeDelta = new Vector2(width, height);
            content.localScale = Vector3.one * (width / (ViewWidth * CellPixels));

            var tier = client.Opponent.OpponentTier;
            string rank = large || tier == MatchTier.Royal ? MatchTierNames.Of(tier) : MatchTierNames.Division(tier);
            nameLabel.text = $"{MatchTierNames.Badge(nameLabel, tier)}<color={UiStyle.GoldHex}>{rank}</color>  {client.Opponent.OpponentName}";
            sizeLabel.text = canExpand == false ? string.Empty : Loc.T(large ? "match.view_shrink" : "match.view_expand");

            int picks = replay.House.Picks.Count;
            houseButton.gameObject.SetActive(large && picks > 0);
            houseLabel.text = Loc.F("house.button", picks);
            return true;
        }

        bool HasButton()
        {
            for (int i = 0; i < bottomArea.childCount; i++)
            {
                if (bottomArea.GetChild(i).gameObject.activeSelf)
                {
                    return true;
                }
            }

            return false;
        }

        // 배경, 칸, 유닛, 적 순서로 쌓이도록 만들어 둠 (적은 나올 때마다 뒤에 더함)
        void Build()
        {
            content = NewRect("Content", board);
            RawImage floor = NewRect("Floor", content).gameObject.AddComponent<RawImage>();
            floor.texture = background.texture;
            Vector2 part = new Vector2(ViewWidth, ViewHeight) / background.bounds.size;
            floor.uvRect = new Rect((1f - part.x) * 0.5f, BoardCenterV - part.y * 0.5f, part.x, part.y);
            floor.raycastTarget = false;
            floor.rectTransform.sizeDelta = new Vector2(ViewWidth, ViewHeight) * CellPixels;

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                Image cell = NewImage("Tile", content);
                cell.sprite = tile;
                cell.rectTransform.anchoredPosition = GridBoard.SlotToLocalPosition(i) * CellPixels;
                cell.rectTransform.sizeDelta = Vector2.one * CellPixels;
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                units[i] = NewImage("Unit", content);
                units[i].enabled = false;
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                TextMeshProUGUI star = NewRect("Star", content).gameObject.AddComponent<TextMeshProUGUI>();
                star.font = nameLabel.font;
                star.fontSize = StarSize;
                star.alignment = TextAlignmentOptions.Center;
                star.textWrappingMode = TextWrappingModes.NoWrap;
                star.raycastTarget = false;
                star.rectTransform.sizeDelta = new Vector2(CellPixels, StarSize);
                star.rectTransform.anchoredPosition = (GridBoard.SlotToLocalPosition(i) + Vector2.up * UnitSlotView.StarTopY) * CellPixels;
                stars[i] = star;
            }
        }

        void DrawUnits()
        {
            for (int i = 0; i < units.Length; i++)
            {
                UnitInstance unit = replay.Board[i];
                if (unit != shownUnits[i])
                {
                    shownUnits[i] = unit;
                    units[i].enabled = unit != null;
                    stars[i].text = unit == null ? string.Empty : unit.HasStars ? unit.GradeLabel : "★";
                    stars[i].color = unit == null || unit.HasStars ? StarColor : SpecialStarColor;
                }

                if (unit == null)
                {
                    continue;
                }

                Sprite art = unit.Definition.ArtFor(replay.Combat == null ? AimDirection.Down : replay.Combat.AimOf(unit));
                float scale = Mathf.Min(UnitSlotView.ArtScale, UnitSlotView.ArtMaxWidth * art.pixelsPerUnit / art.rect.width);
                Draw(units[i], art, GridBoard.SlotToLocalPosition(i) + Vector2.up * UnitSlotView.ArtBottomY, scale);
            }
        }

        void DrawEnemies()
        {
            IReadOnlyList<EnemyInstance> live = replay.Combat?.Enemies;
            int count = live == null ? 0 : live.Count;
            for (int i = 0; i < count; i++)
            {
                if (i == enemies.Count)
                {
                    enemies.Add(NewEnemy());
                }

                DrawEnemy(enemies[i], live[i]);
            }

            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].Root.activeSelf != i < count)
                {
                    enemies[i].Root.SetActive(i < count);
                }
            }
        }

        void DrawEnemy(EnemyView view, EnemyInstance enemy)
        {
            EnemyDefinition definition = enemy.Definition;
            Sprite art = definition.WalkArt(enemy.ProgressAfter(replay.SecondsSinceTick));
            float scale = CombatScreen.BodyScale * definition.VisualScale;
            Vector2 position = enemy.PositionAfter(replay.SecondsSinceTick);
            Draw(view.Body, art, position, scale);

            // 일반 적의 체력 바는 맞은 뒤에만 보임
            bool boss = definition.Type == EnemyType.Boss;
            float ratio = Mathf.Clamp01(enemy.Hp / enemy.MaxHp);
            view.BarBack.enabled = view.BarFill.enabled = boss || ratio < 1f;
            if (view.BarBack.enabled == false)
            {
                return;
            }

            float width = boss ? CombatScreen.BossBarWidth : CombatScreen.BarWidth;
            float height = boss ? CombatScreen.BossBarHeight : CombatScreen.BarHeight;
            if (barOffsets.TryGetValue(definition, out float offset) == false)
            {
                offset = CombatScreen.FeetBarOffset(definition, scale, art, boss ? CombatScreen.BossBarGap : CombatScreen.BarGap, height);
                barOffsets.Add(definition, offset);
            }

            Vector2 center = position + Vector2.up * offset;
            view.BarBack.color = boss ? CombatScreen.BossBarBackColor : CombatScreen.BarBackColor;
            view.BarBack.rectTransform.anchoredPosition = center * CellPixels;
            view.BarBack.rectTransform.sizeDelta = new Vector2(width + CombatScreen.BarBorder, height + CombatScreen.BarBorder) * CellPixels;
            view.BarFill.color = boss ? CombatScreen.BossBarFillColor : CombatScreen.BarFillColor;
            view.BarFill.rectTransform.anchoredPosition = (center + Vector2.left * (width * (1f - ratio) * 0.5f)) * CellPixels;
            view.BarFill.rectTransform.sizeDelta = new Vector2(width * ratio, height) * CellPixels;
        }

        EnemyView NewEnemy()
        {
            RectTransform root = NewRect("Enemy", content);
            EnemyView view = new EnemyView
            {
                Root = root.gameObject,
                Body = NewImage("Body", root),
                BarBack = NewImage("BarBack", root),
                BarFill = NewImage("BarFill", root),
            };
            view.BarBack.sprite = view.BarFill.sprite = square;
            return view;
        }

        // 스프라이트의 pivot을 position에 맞춰 월드에 그린 것과 같은 크기로 놓음
        static void Draw(Image image, Sprite sprite, Vector2 position, float scale)
        {
            if (image.sprite != sprite)
            {
                image.sprite = sprite;
                image.rectTransform.pivot = sprite.pivot / sprite.rect.size;
                image.rectTransform.sizeDelta = sprite.rect.size / sprite.pixelsPerUnit * scale * CellPixels;
            }

            image.rectTransform.anchoredPosition = position * CellPixels;
        }

        static Image NewImage(string name, RectTransform parent)
        {
            Image image = NewRect(name, parent).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        static RectTransform NewRect(string name, RectTransform parent)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
