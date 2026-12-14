using System.Collections.Generic;
using PokerDefense.Game;
using PokerDefense.Poker;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PokerDefense.UI
{
    /**
     * TutorialDirector
     *
     * 튜토리얼 판(GameSession.IsTutorial)의 6단계를 진행하는 객체 (TutorialOffer가 Game 씬이 열릴 때 붙임)
     * 단계 = 웨이브 하나, 매 라운드 덱 맨 위에 정해진 카드를 올려 손패와 교체로 나올 카드를 정함
     * 1 원페어 확정·배치·전투, 2 플러시 노림 교체, 3 페어를 지키는 교체, 4 같은 유닛 합치기, 5 ★3 두 기 조합(선물), 6 빗나간 교체를 조커로 메움
     *
     * 지금 할 일은 매 프레임 게임 상태(손패 단계·잠긴 자리·배치 대기·보드·전투)를 보고 정함
     * 할 일의 대상(카드·버튼·칸)만 누를 수 있게 TutorialBlocker로 나머지 터치를 막고, 대상 위에 화살표를 띄움
     * 라운드 결과 화면·확인 창·메뉴가 떠 있는 동안에는 막지 않음 (메뉴 버튼은 막는 판보다 위 캔버스라 늘 누를 수 있음)
     * 6웨이브를 마치면 완료 창을 띄우고 타이틀로만 보냄
     */
    public sealed class TutorialDirector : MonoBehaviour
    {
        // 메뉴·족보표 버튼 캔버스(50)보다 아래, 본편 화면(0)보다 위
        const int CanvasOrder = 45;

        static readonly Color FinishDimColor = new Color(0f, 0f, 0f, 0.92f);

        // 손패 단계 - 위쪽 모서리 버튼(족보·조합·메뉴·딜미터) 사이, 보드 바로 위
        static readonly Vector2 HandBubblePosition = new Vector2(0f, 600f);
        static readonly Vector2 HandBubbleSize = new Vector2(720f, 290f);
        // 배치·전투 단계 - 손패가 사라져 비는 화면 아래쪽 (보드가 커져 위쪽 칸을 가리지 않게)
        static readonly Vector2 BoardBubblePosition = new Vector2(0f, -470f);
        static readonly Vector2 BoardBubbleSize = new Vector2(1000f, 260f);
        // 전투 중 안내는 시작하고 이 시간(초)만 보여 줌 (위쪽 길을 오래 가리지 않게)
        const float CombatTipSeconds = 5f;
        const float ArrowSize = 72f;
        const float ArrowGap = 16f;
        const float ArrowBob = 14f;
        const float ArrowBobSpeed = 6f;

        // 단계마다 정해 둔 손패와 할 일
        sealed class Lesson
        {
            // 덱 맨 위 카드 (처음 5장이 손패, 그다음이 교체로 나오는 카드)
            public Card[] Deck;
            // 교체할 자리 (없으면 교체 없이 확정)
            public int[] Exchange;
            // 교체가 빗나간 뒤 조커를 넣을 자리 (-1이면 조커 단계 아님)
            public int JokerSlot = -1;
            // 배치 대기 유닛을 놓을 칸 (놓을 수 없으면 PlaceTarget이 다른 칸을 고름)
            public int Slot;
        }

        // 5단계 선물 유닛을 놓을 기본 칸, 차 있으면 가까운 빈 칸에 놓음 (하이카드 ★3을 고른 뒤 원페어 ★3을 누르면 그 칸에 조합 유닛이 놓임)
        const int GiftFirstSlot = 11;
        const int GiftSecondSlot = 13;
        const int GiftLesson = 4;

        static Card C(Rank rank, Suit suit) => new Card(rank, suit);

        static readonly Lesson[] Lessons =
        {
            new Lesson
            {
                Deck = new[] { C(Rank.Seven, Suit.Spade), C(Rank.Seven, Suit.Heart), C(Rank.King, Suit.Diamond), C(Rank.Four, Suit.Club), C(Rank.Two, Suit.Heart) },
                Slot = 7,
            },
            new Lesson
            {
                Deck = new[] { C(Rank.Ace, Suit.Heart), C(Rank.Nine, Suit.Heart), C(Rank.Six, Suit.Heart), C(Rank.Three, Suit.Heart), C(Rank.Queen, Suit.Club),
                    C(Rank.King, Suit.Heart) },
                Exchange = new[] { 4 },
                Slot = 6,
            },
            new Lesson
            {
                Deck = new[] { C(Rank.Seven, Suit.Club), C(Rank.Seven, Suit.Diamond), C(Rank.Jack, Suit.Spade), C(Rank.Eight, Suit.Heart), C(Rank.Three, Suit.Diamond),
                    C(Rank.Seven, Suit.Heart), C(Rank.King, Suit.Club), C(Rank.Two, Suit.Spade) },
                Exchange = new[] { 2, 3, 4 },
                Slot = 8,
            },
            new Lesson
            {
                Deck = new[] { C(Rank.Ten, Suit.Spade), C(Rank.Ten, Suit.Diamond), C(Rank.Five, Suit.Club), C(Rank.Eight, Suit.Diamond), C(Rank.Ace, Suit.Spade) },
                Slot = 7,
            },
            new Lesson
            {
                Deck = new[] { C(Rank.Nine, Suit.Spade), C(Rank.Nine, Suit.Club), C(Rank.Four, Suit.Diamond), C(Rank.Four, Suit.Heart), C(Rank.King, Suit.Spade) },
                Slot = 2,
            },
            new Lesson
            {
                Deck = new[] { C(Rank.Eight, Suit.Spade), C(Rank.Nine, Suit.Diamond), C(Rank.Ten, Suit.Club), C(Rank.Jack, Suit.Heart), C(Rank.Two, Suit.Spade),
                    C(Rank.Three, Suit.Diamond) },
                Exchange = new[] { 4 },
                JokerSlot = 4,
                Slot = 12,
            },
        };

        RoundController round;
        PlacementController placement;
        StageController stage;
        GameFlowController flow;
        CombatController combat;
        RoundScreen roundScreen;
        CombatScreen combatScreen;
        BoardScreen boardScreen;
        readonly Dictionary<int, Collider2D> slots = new Dictionary<int, Collider2D>();
        Camera boardCamera;

        RectTransform canvas;
        TutorialBlocker blocker;
        GameObject bubble;
        RectTransform bubbleRect;
        TextMeshProUGUI bubbleLabel;
        RectTransform arrow;
        GameObject finishPanel;
        TMP_FontAsset font;

        // 지금 누를 수 있는 UI와 칸 (매 프레임 다시 정함)
        readonly List<RectTransform> allowedRects = new List<RectTransform>();
        readonly List<int> allowedSlots = new List<int>();

        // 지금 깜빡이는 버튼과 지난 프레임에 깜빡인 버튼 (더는 누를 곳이 아니면 끔)
        List<Transform> pulsed = new List<Transform>();
        List<Transform> pulsedBefore = new List<Transform>();

        // 화살표가 가리킬 곳 (손패 카드나 보드 칸, 둘 다 없으면 숨김)
        RectTransform arrowRect;
        int arrowSlot = -1;

        bool giftsGiven;
        bool jokerChecked;

        // 선물을 실제로 놓은 칸 (기본 칸이 차 있으면 가까운 빈 칸)
        int giftFirst = GiftFirstSlot;
        int giftSecond = GiftSecondSlot;

        // 이번 프레임에 대상 밖 터치를 막는지 (Decide가 끌 수 있음)
        bool blocking;

        // 이번 전투의 안내를 숨길 시각 (Time.unscaledTime 기준, 전투 중이 아니면 -1)
        float combatTipUntil = -1f;

        static readonly Vector3[] Corners = new Vector3[4];

        void Awake()
        {
            round = FindAnyObjectByType<RoundController>();
            placement = FindAnyObjectByType<PlacementController>();
            stage = FindAnyObjectByType<StageController>();
            flow = FindAnyObjectByType<GameFlowController>();
            combat = FindAnyObjectByType<CombatController>();
            roundScreen = FindAnyObjectByType<RoundScreen>();
            combatScreen = FindAnyObjectByType<CombatScreen>();
            boardScreen = FindAnyObjectByType<BoardScreen>();
            boardCamera = Camera.main;

            foreach (UnitSlotView slot in FindObjectsByType<UnitSlotView>())
            {
                slots[slot.Index] = slot.GetComponent<Collider2D>();
            }

            font = roundScreen.ConfirmButton.GetComponentInChildren<TMP_Text>(true).font;
            BuildUi();

            // 첫 라운드는 GameFlowController.Start에서 열리므로 그 전에 덱을 정함
            round.SetNextDeckTop(Lessons[0].Deck);
            combat.CombatFinished += OnCombatFinished;
        }

        void OnDestroy()
        {
            if (combat != null)
            {
                combat.CombatFinished -= OnCombatFinished;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        // 전투가 끝나면(결과는 이미 반영되어 WaveIndex가 다음 웨이브) 다음 라운드 덱을 정해 둠
        void OnCombatFinished(CombatOutcome outcome, int unresolved)
        {
            int next = stage.Stage.WaveIndex;
            if (next < Lessons.Length)
            {
                round.SetNextDeckTop(Lessons[next].Deck);
            }
        }

        void Update()
        {
            allowedRects.Clear();
            allowedSlots.Clear();
            arrowRect = null;
            arrowSlot = -1;
            (pulsedBefore, pulsed) = (pulsed, pulsedBefore);
            pulsed.Clear();

            if (flow.IsFinished)
            {
                ShowFinish();
                return;
            }

            // 라운드 결과 화면·확인 창·메뉴가 떠 있으면 그 창이 입력을 받으므로 막지 않고 말풍선도 숨김
            bool idle = flow.IsWaitingForBreak || GameSession.IsPaused || round.Phase == RoundPhase.Draw;
            blocking = true;
            string text = idle ? null : Decide(stage.Stage.WaveIndex);

            bubble.SetActive(text != null);
            if (text != null)
            {
                bubbleLabel.text = text;
                bool hand = round.Phase == RoundPhase.Exchange;
                bubbleRect.anchoredPosition = hand ? HandBubblePosition : BoardBubblePosition;
                bubbleRect.sizeDelta = hand ? HandBubbleSize : BoardBubbleSize;
            }

            blocker.raycastTarget = text != null && blocking;
            UpdateArrow();
            UpdatePulses(text != null);
        }

        // 누를 버튼을 깜빡이고, 지난 프레임에 깜빡였지만 이제 누를 곳이 아닌 버튼은 끔
        // 손패 화면도 처음 몇 Run 가이드로 깜빡임을 다루지만, 교체 없이 확정하는 단계의 확정 버튼처럼 비는 경우가 있어 직접 켬
        void UpdatePulses(bool showing)
        {
            if (showing == false)
            {
                pulsed.Clear();
            }

            foreach (Transform target in pulsedBefore)
            {
                if (target != null && pulsed.Contains(target) == false)
                {
                    GuidePulse.Set(target, false);
                }
            }

            foreach (Transform target in pulsed)
            {
                GuidePulse.Set(target, true);
            }
        }

        // 지금 단계에서 할 일을 정하고 말풍선 문구를 돌려줌 (누를 곳은 allowedRects·allowedSlots에 넣음)
        string Decide(int index)
        {
            if (index < 0 || index >= Lessons.Length)
            {
                return null;
            }

            Lesson lesson = Lessons[index];

            if (round.Phase == RoundPhase.Exchange)
            {
                PrepareLesson(index);
                return DecideExchange(index, lesson);
            }

            if (placement.Pending != null)
            {
                int target = PlaceTarget(lesson.Slot, placement.Pending);
                AllowSlot(target);
                return PlaceText(index, placement.Board[target] != null);
            }

            // 전투 중에는 따로 할 일이 없으므로 막지 않음 (배속 버튼 등)
            if (combat.IsFighting)
            {
                blocking = false;
                if (combatTipUntil < 0f)
                {
                    combatTipUntil = Time.unscaledTime + CombatTipSeconds;
                }

                return Time.unscaledTime < combatTipUntil ? CombatText(index) : null;
            }

            combatTipUntil = -1f;

            if (index == GiftLesson && HasCombined() == false)
            {
                return DecideCombine();
            }

            AllowRect(combatScreen.StartButton.transform);
            return StartText(index);
        }

        // 단계를 시작할 때 한 번 하는 준비 (5단계 선물, 6단계 조커 확인)
        void PrepareLesson(int index)
        {
            if (index == GiftLesson && giftsGiven == false)
            {
                giftsGiven = true;
                HandUnitTable table = placement.UnitTable;
                giftFirst = NearestEmpty(GiftFirstSlot);
                placement.PlaceGift(giftFirst, UnitInstance.Restore(table.GetDefinition(HandCategory.HighCard), UnitDefinition.MaxStar));
                giftSecond = NearestEmpty(GiftSecondSlot);
                placement.PlaceGift(giftSecond, UnitInstance.Restore(table.GetDefinition(HandCategory.OnePair), UnitDefinition.MaxStar));
            }

            // 조커는 5웨이브 클리어 보상으로 받음, 5웨이브를 놓쳐 조커가 없으면 1장 줌
            if (Lessons[index].JokerSlot >= 0 && jokerChecked == false)
            {
                jokerChecked = true;
                if (stage.Stage.Jokers == 0)
                {
                    stage.GrantTutorialJoker();
                }
            }
        }

        string DecideExchange(int index, Lesson lesson)
        {
            IReadOnlyList<CardView> cards = roundScreen.Cards;
            IReadOnlyList<Card> hand = round.Hand;

            // 정해진 교체를 아직 안 했으면 그 카드들을 고르고 교체를 누르게 함
            if (lesson.Exchange != null && round.IsLocked(lesson.Exchange[0]) == false)
            {
                bool allPicked = true;
                foreach (int slot in lesson.Exchange)
                {
                    // 고른 카드도 다시 눌러 풀 수 있게 열어 두고, 화살표는 아직 안 고른 카드를 가리킴
                    allowedRects.Add((RectTransform)cards[slot].transform);
                    if (cards[slot].Selected == false)
                    {
                        allPicked = false;
                        arrowRect ??= (RectTransform)cards[slot].transform;
                    }
                }

                if (allPicked)
                {
                    AllowRect(roundScreen.ExchangeButton.transform);
                    return "좋습니다. 이제 <b>교체</b>를 누르세요.\n한 번 바꾼 자리는 이번 손패에서 다시 바꿀 수 없습니다.";
                }

                return ExchangeText(index, hand);
            }

            // 교체가 빗나간 자리에 조커를 넣게 함
            if (lesson.JokerSlot >= 0 && round.HasJoker == false)
            {
                CardView card = cards[lesson.JokerSlot];
                allowedRects.Add((RectTransform)card.transform);
                if (card.Selected)
                {
                    AllowRect(roundScreen.JokerButton.transform);
                    return "<b>조커 넣기</b>를 누르세요.\n조커는 족보를 가장 높게 만드는 카드가 됩니다.";
                }

                arrowRect = (RectTransform)card.transform;
                return $"아쉽게도 {CardText.Of(hand[lesson.JokerSlot])} 카드가 나왔습니다.\n이럴 때는 <b>조커</b>를 쓰세요. 이미 바꾼 자리에도 넣을 수 있습니다.\n방금 받은 {CardText.Of(hand[lesson.JokerSlot])} 카드를 고르세요.";
            }

            AllowRect(roundScreen.ConfirmButton.transform);
            string category = HandCategoryNames.Of(round.PreviewHand().Category);
            return index switch
            {
                0 => $"손패 5장으로 포커 족보를 만들면 그 족보의 유닛이 소환됩니다.\n지금은 7이 두 장이라 <b>{category}</b>입니다. <b>손패 확정</b>을 누르세요.",
                3 => $"이번에도 <b>{category}</b>입니다.\n확정하면 1웨이브에 배치한 {UnitName(HandCategory.OnePair)}와 같은 유닛이 나옵니다.",
                GiftLesson => $"선물로 <b>★3 {UnitName(HandCategory.HighCard)}</b>와 <b>★3 {UnitName(HandCategory.OnePair)}</b>를 보드에 놓아 드렸습니다.\n조합은 잠시 뒤에 해 보고, 먼저 <b>{category}</b>를 확정하세요.",
                _ => $"<b>{category}</b> 완성! <b>손패 확정</b>을 누르세요.",
            };
        }

        // 정해진 교체를 하기 전 설명
        string ExchangeText(int index, IReadOnlyList<Card> hand)
        {
            return index switch
            {
                1 => $"카드를 골라 <b>교체</b>하면 덱에서 새 카드를 받습니다.\n♥가 4장이니 1장만 더 오면 <b>플러시</b>입니다. {CardText.Of(hand[4])} 카드를 고르세요.",
                2 => "7 <b>원페어</b>가 있습니다. 페어는 남기고 나머지를 바꾸면\n족보가 내려가지 않으면서 트리플을 노릴 수 있습니다. 7이 아닌 카드 3장을 고르세요.",
                _ => $"8·9·10·J가 모였습니다. 7이나 Q가 오면 <b>스트레이트</b>입니다.\n{CardText.Of(hand[4])} 카드를 고르세요.",
            };
        }

        // merge - 안내하는 칸에 합칠 유닛이 있음 (4단계에서 원페어를 퇴장시켰으면 빈 칸에 놓게 함)
        string PlaceText(int index, bool merge)
        {
            UnitInstance pending = placement.Pending;
            return index switch
            {
                0 => $"<b>{pending.DisplayLabel}</b> 소환! 유닛은 보드에 놓아야 싸웁니다.\n화살표가 가리키는 칸을 누르세요.",
                3 when merge => $"같은 유닛을 같은 ★끼리 겹쳐 놓으면 ★가 하나 오릅니다.\n{UnitName(HandCategory.OnePair)}가 있는 칸을 눌러 <b>★2</b>로 합치세요.",
                _ => $"<b>{pending.DisplayLabel}</b> 소환! 화살표가 가리키는 칸을 누르세요.",
            };
        }

        // 대기 유닛을 놓게 할 칸
        // 전투 중 이동은 막지 않으므로 정해 둔 칸이 차 있을 수 있음
        // 합칠 수 있는 칸이 있으면 그 칸 (정해 둔 칸 우선), 없으면 정해 둔 칸이나 가장 가까운 빈 칸
        int PlaceTarget(int preferred, UnitInstance pending)
        {
            GridBoard board = placement.Board;
            if (board[preferred] != null && board[preferred].CanMergeWith(pending))
            {
                return preferred;
            }

            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (board[i] != null && board[i].CanMergeWith(pending))
                {
                    return i;
                }
            }

            return NearestEmpty(preferred);
        }

        // preferred에서 가장 가까운 빈 칸 (preferred가 비어 있으면 그 칸, 거리가 같으면 번호가 작은 칸, 빈 칸이 없으면 preferred)
        int NearestEmpty(int preferred)
        {
            int best = preferred;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < GridBoard.SlotCount; i++)
            {
                if (placement.Board[i] != null)
                {
                    continue;
                }

                int dx = i % GridBoard.Columns - preferred % GridBoard.Columns;
                int dy = i / GridBoard.Columns - preferred / GridBoard.Columns;
                int distance = dx * dx + dy * dy;
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            return best;
        }

        // 5단계 - 하이카드 ★3을 고른 뒤 원페어 ★3을 눌러 조합 확인 창을 엶
        string DecideCombine()
        {
            string kicker = placement.UnitTable.FindCombination(placement.Board[giftFirst], placement.Board[giftSecond])?.result.DisplayName ?? "조합 유닛";
            AllowSlot(giftFirst);

            if (boardScreen.HasSelection == false)
            {
                return $"서로 다른 <b>★3 유닛 두 기</b>를 합치면 더 강한 <b>조합 유닛</b>이 됩니다.\n보라색으로 깜빡이는 {UnitName(HandCategory.HighCard)}를 누르세요.";
            }

            AllowSlot(giftSecond);
            arrowSlot = giftSecond;
            return $"이제 {UnitName(HandCategory.OnePair)}를 누르고 확인을 누르면 <b>{kicker}</b> 완성입니다.\n어떤 ★3끼리 조합되는지는 왼쪽 위 <b>조합</b> 버튼에서 볼 수 있습니다.";
        }

        // 선물 두 기 중 하나가 칸에서 사라졌으면 조합한 것 (다른 조작은 막혀 있음)
        bool HasCombined()
        {
            return placement.Board[giftFirst] == null || placement.Board[giftSecond] == null;
        }

        string StartText(int index)
        {
            return index switch
            {
                0 => "<b>전투 시작</b>을 누르면 적이 길을 따라 들어옵니다.\n유닛은 사거리 안의 적을 알아서 공격합니다.",
                3 => "<b>★2</b>가 되었습니다. ★1 두 기를 합치면 ★2, ★2 두 기를 합치면 ★3이 됩니다.\n<b>전투 시작</b>을 누르세요.",
                GiftLesson => "조합 완성! 조합 유닛은 재료 두 기를 합친 것보다 훨씬 강합니다.\n<b>전투 시작</b>을 누르세요.",
                _ => "<b>전투 시작</b>을 누르세요.",
            };
        }

        string CombatText(int index)
        {
            return index switch
            {
                0 => "제한 시간 안에 적을 모두 처치하면 웨이브 클리어입니다.\n놓친 적 수만큼 라이프가 줄어듭니다.",
                1 => "족보가 높을수록 강한 유닛이 나옵니다.\n교체로 더 높은 족보를 노리는 것이 이 게임의 핵심입니다.",
                2 => "교체할 카드를 고르면 손패 아래에\n족보가 오를 확률과 내려갈 확률이 나옵니다.",
                3 => "보드 칸은 15개뿐입니다. 같은 유닛은 합쳐서 칸을 아끼세요.\n필요 없는 유닛은 골라서 퇴장 버튼을 길게 누르면 내보낼 수 있습니다.",
                GiftLesson => "이 웨이브를 깨면 조커 1장을 받습니다.\n조커는 웨이브 보상이나 퇴장 점수로 얻을 수 있습니다.",
                _ => "튜토리얼 마지막 웨이브입니다.",
            };
        }

        string UnitName(HandCategory category) => placement.UnitTable.GetDefinition(category).DisplayName;

        // 버튼은 처음 몇 Run 가이드처럼 금색으로 깜빡이므로 화살표를 띄우지 않음 (버튼 위 안내 문구를 가리지 않게)
        void AllowRect(Transform target)
        {
            allowedRects.Add((RectTransform)target);
            pulsed.Add(target);
        }

        void AllowSlot(int index)
        {
            allowedSlots.Add(index);
            if (arrowSlot < 0)
            {
                arrowSlot = index;
            }
        }

        // TutorialBlocker가 묻는 화면 좌표가 지금 누를 수 있는 곳인지
        bool Passes(Vector2 screenPoint)
        {
            foreach (RectTransform rect in allowedRects)
            {
                if (rect != null && rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null))
                {
                    return true;
                }
            }

            foreach (int index in allowedSlots)
            {
                if (SlotScreenRect(index, out Rect rect) && rect.Contains(screenPoint))
                {
                    return true;
                }
            }

            return false;
        }

        // 칸의 충돌 영역을 화면 좌표 사각형으로 바꿈
        bool SlotScreenRect(int index, out Rect rect)
        {
            rect = default;
            if (boardCamera == null || slots.TryGetValue(index, out Collider2D hitbox) == false || hitbox == null)
            {
                return false;
            }

            Bounds bounds = hitbox.bounds;
            Vector2 min = boardCamera.WorldToScreenPoint(bounds.min);
            Vector2 max = boardCamera.WorldToScreenPoint(bounds.max);
            rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        // 화살표를 UI 대상은 위쪽 가운데에, 보드 칸은 칸 안 위쪽에 띄우고 위아래로 살짝 흔듦
        // (칸 위쪽 바깥에 띄우면 윗줄 칸을 가리키는 것처럼 보임)
        void UpdateArrow()
        {
            Vector2 screenTop;
            float inset = 0f;
            if (bubble.activeSelf && arrowRect != null && arrowRect.gameObject.activeInHierarchy)
            {
                arrowRect.GetWorldCorners(Corners);
                screenTop = new Vector2((Corners[1].x + Corners[2].x) * 0.5f, Corners[1].y);
            }
            else if (bubble.activeSelf && arrowSlot >= 0 && SlotScreenRect(arrowSlot, out Rect rect))
            {
                screenTop = new Vector2(rect.center.x, rect.yMax);
                inset = ArrowSize + ArrowGap * 2f;
            }
            else
            {
                arrow.gameObject.SetActive(false);
                return;
            }

            arrow.gameObject.SetActive(true);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screenTop, null, out Vector2 local);
            float bob = (Mathf.Sin(Time.unscaledTime * ArrowBobSpeed) + 1f) * 0.5f * ArrowBob;
            arrow.anchoredPosition = local + new Vector2(0f, ArrowGap + ArrowSize * 0.5f + bob - inset);
        }

        void ShowFinish()
        {
            bubble.SetActive(false);
            arrow.gameObject.SetActive(false);
            blocker.raycastTarget = false;

            if (finishPanel != null)
            {
                return;
            }

            TutorialOffer.MarkAnswered();
            // 아래에 뜨는 본편 결과 화면(다시 하기 버튼 등)이 비치지 않게 거의 불투명하게 덮음
            finishPanel = TutorialUi.Fill(canvas, "Finish", FinishDimColor, true).gameObject;
            Color plate = TutorialUi.PlateColor;
            plate.a = 1f;
            Transform box = TutorialUi.Panel(finishPanel.transform, "Box", Vector2.zero, new Vector2(900f, 640f), plate).transform;
            TextMeshProUGUI title = TutorialUi.Label(box, "Title", font, 60f, 40f);
            title.alignment = TextAlignmentOptions.Top;
            title.color = TutorialUi.GoldText;
            title.text = "튜토리얼 완료!";

            TextMeshProUGUI body = TutorialUi.Label(box, "Body", font, 38f, 60f);
            body.rectTransform.offsetMax = new Vector2(-60f, -150f);
            body.rectTransform.offsetMin = new Vector2(60f, 170f);
            body.text = "교체, 합치기, 조합, 조커까지 모두 해 보았습니다.\n이제 타이틀에서 본편 50웨이브에 도전해 보세요.";

            TutorialUi.Button(box, "Title", new Vector2(0f, -230f), new Vector2(420f, 120f), font, "타이틀로", true,
                () => GameSession.Load(GameSession.TitleScene));
        }

        void BuildUi()
        {
            canvas = TutorialUi.CreateCanvas("TutorialCanvas", CanvasOrder);

            blocker = new GameObject("Blocker", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<TutorialBlocker>();
            RectTransform blockerRect = blocker.rectTransform;
            blockerRect.SetParent(canvas, false);
            blockerRect.anchorMin = Vector2.zero;
            blockerRect.anchorMax = Vector2.one;
            blockerRect.offsetMin = Vector2.zero;
            blockerRect.offsetMax = Vector2.zero;
            blocker.color = Color.clear;
            blocker.Passes = Passes;

            Image plate = TutorialUi.Panel(canvas, "Bubble", HandBubblePosition, HandBubbleSize, TutorialUi.PlateColor);
            plate.raycastTarget = false;
            bubble = plate.gameObject;
            bubbleRect = plate.rectTransform;
            bubbleLabel = TutorialUi.Label(bubble.transform, "Text", font, 31f, 22f);
            bubbleLabel.rectTransform.offsetMin = new Vector2(22f, 76f);

            Button skip = TutorialUi.Button(bubble.transform, "Skip", Vector2.zero, new Vector2(190f, 60f), font, "건너뛰기", false, () =>
            {
                TutorialOffer.MarkAnswered();
                GameSession.Load(GameSession.TitleScene);
            });
            // 말풍선 크기가 단계마다 바뀌므로 오른쪽 아래 모서리에 붙임
            RectTransform skipRect = (RectTransform)skip.transform;
            skipRect.anchorMin = new Vector2(1f, 0f);
            skipRect.anchorMax = new Vector2(1f, 0f);
            skipRect.anchoredPosition = new Vector2(-110f, 42f);

            Image pointer = TutorialUi.Panel(canvas, "Arrow", Vector2.zero, new Vector2(ArrowSize, ArrowSize), TutorialUi.PrimaryColor);
            pointer.sprite = BuildArrowSprite();
            pointer.raycastTarget = false;
            arrow = pointer.rectTransform;
        }

        // 아래를 가리키는 삼각형 그림을 코드로 만듦
        static Sprite BuildArrowSprite()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                // 아래(y = 0)가 꼭짓점, 위로 갈수록 넓어짐
                float half = (y + 0.5f) / size * size * 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Abs(x + 0.5f - size * 0.5f);
                    float alpha = Mathf.Clamp01(half - distance + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
