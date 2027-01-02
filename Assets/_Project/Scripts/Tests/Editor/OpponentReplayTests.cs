using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PokerDefense.Game;
using PokerDefense.Poker;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace PokerDefense.Tests
{
    /**
     * OpponentReplayTests - 상대의 조작이 늦게 도착해도 재생 결과가 상대의 실제 전투와 같은지 검사하는 클래스
     * 상대 쪽은 게임이 쓰는 컨트롤러를 그대로 만들어 대전 규칙으로 플레이함
     */
    public class OpponentReplayTests
    {
        const double Frame = 1 / 50.0;

        GameObject root;
        StageController stage;
        RoundController round;
        PlacementController placement;
        CombatController combat;
        OpponentReplay replay;
        Random random;

        // 상대가 한 조작 (도착하는 시각과 함께)
        readonly Queue<(double at, MatchAction action)> sent = new Queue<(double, MatchAction)>();
        Func<double, double> arrive;
        double time;
        int wave;
        bool fought;

        static void SetMode(string name, bool value) => typeof(GameSession).GetProperty(name).SetValue(null, value);

        static void Call(object target, string method)
            => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        static void Link(Component target, params (string name, UnityEngine.Object value)[] fields)
        {
            var serialized = new SerializedObject(target);
            foreach (var (name, value) in fields)
            {
                serialized.FindProperty(name).objectReferenceValue = value;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(root);
            SetMode("IsMatch", false);
            SetMode("IsHouseRules", false);
        }

        // 새 판을 시작함 (오래 버티도록 ★3 유닛을 몇 기 놓고 시작함)
        void NewMatch(bool houseRules)
        {
            UnityEngine.Object.DestroyImmediate(root);
            SetMode("IsMatch", true);
            SetMode("IsHouseRules", houseRules);
            var table = AssetDatabase.LoadAssetAtPath<HandUnitTable>("Assets/_Project/Data/HandUnitTable.asset");
            var definition = AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Data/Stage_1.asset");

            root = new GameObject("OpponentReplayTests");
            stage = root.AddComponent<StageController>();
            round = root.AddComponent<RoundController>();
            placement = root.AddComponent<PlacementController>();
            combat = root.AddComponent<CombatController>();
            var flow = root.AddComponent<GameFlowController>();
            Link(stage, ("definition", definition), ("unitTable", table));
            Link(round, ("stage", stage));
            Link(placement, ("round", round), ("stage", stage), ("unitTable", table), ("combat", combat), ("flow", flow));
            Link(combat, ("round", round), ("placement", placement), ("stageController", stage));
            Call(placement, "Awake");

            replay = new OpponentReplay(table, stage.NewStage());
            for (int i = 0; i < 6; i++)
            {
                UnitInstance unit = UnitInstance.Restore(table.GetDefinition((HandCategory)(i + 1)), 3);
                placement.Board.TryPlace(i, unit);
                replay.Board.TryPlace(i, unit);
            }

            sent.Clear();
            int sequence = 0;
            placement.Acted += (type, from, to) => sent.Enqueue((arrive(time), new MatchAction
            {
                Wave = wave, Sequence = sequence++, Tick = fought ? combat.LatestCombatContext.Ticks : 0, Type = type, From = from, To = to,
            }));
        }

        void Deliver()
        {
            while (sent.Count > 0 && sent.Peek().at <= time)
            {
                replay.Act(sent.Dequeue().action);
            }
        }

        // 아무 조작이나 하나 해 봄 (할 수 없으면 아무 일도 없음)
        void ActRandomly()
        {
            int from = random.Next(GridBoard.SlotCount);
            int to = random.Next(GridBoard.SlotCount);
            switch (random.Next(8))
            {
                case 0: placement.TryMergeSlots(from, to); break;
                case 1: placement.TryCombineSlots(from, to, placement.Board[from], placement.Board[to]); break;
                case 2: placement.TrySwapSlots(from, to); break;
                case 3: if (random.Next(6) == 0) placement.TryRetireSlot(from); break;
                default: placement.TryMoveSlot(from, to); break;
            }
        }

        // 손패를 받아 교체와 조커로 다듬고 확정한 뒤 소환 유닛을 처리함
        MatchHand Prepare()
        {
            fought = false;
            round.SetNextDeckTop(Deck.BuildCards().OrderBy(card => random.Next()).Take(RoundContext.HandSize * 2).ToList());
            round.StartRound();
            ActRandomly();

            HouseRule rule = stage.House?.Rule;
            int limit = rule == null ? RoundContext.HandSize : rule.ExchangeLimit;
            Assert.AreEqual(limit, round.ExchangeableCount, "카드로 줄어든 교체 장수");
            int[] exchanged = Enumerable.Range(0, random.Next(limit + 1)).ToArray();
            if (exchanged.Length > 0)
            {
                round.ExchangeCards(exchanged);
            }

            int joker = random.Next(2) == 0 && round.PlaceJoker(4) ? 4 : MatchHand.NoJoker;
            round.ConfirmHand();
            while (placement.Pending != null)
            {
                int slot = random.Next(GridBoard.SlotCount);
                if (random.Next(20) == 0)
                {
                    placement.TryDiscardPending();
                }
                else if (placement.TryPlace(slot) == false && random.Next(10) == 0)
                {
                    placement.TryReplacePending(slot, placement.Board[slot]);
                }
            }

            return new MatchHand { Wave = wave, Exchanged = exchanged, JokerSlot = joker, Category = round.ConfirmedHand.Value };
        }

        // startLate - 상대의 전투가 늦게 시작하는 시간(초)
        void Fight(double startLate)
        {
            combat.StartCombat();
            fought = true;
            CombatContext context = combat.LatestCombatContext;
            var clock = new CombatClock();
            for (time = 0; context.Outcome == CombatOutcome.InProgress; time += Frame)
            {
                Deliver();
                replay.Advance(Frame);
                if (time >= startLate)
                {
                    clock.Advance(context, (float)Frame);
                    if (context.Outcome == CombatOutcome.InProgress && random.Next(20) == 0)
                    {
                        ActRandomly();
                    }
                }
            }

            Call(combat, "Finish");
        }

        static string State(StageContext stage, GridBoard board) => $"라이프 {stage.Life}/{stage.MaxLife}, 조커 {stage.Jokers}, 퇴장 {stage.RetirePoints}/{stage.RetireGoal} {stage.HasRetired}, "
            + $"연속 {stage.ClearStreak} {stage.HandStreak}, 팟 {stage.PotPower}, 앤티 {stage.AntePower}, 리엔트리 {stage.HasReEntered}, "
            + string.Join(",", board.Slots.Select(unit => unit == null ? "-" : unit.Definition.Id + unit.Star));

        static string ResultOf(CombatContext context) => $"{context.Outcome}, {context.Ticks}틱, 피해 {context.LifeDamage}, 보스 {context.UnresolvedBosses}";

        // 다음 카드 (지금 고를 수 있는 것 중 첫 장, 없으면 NoCard)
        int TakeCard(List<HouseCard> cards)
        {
            HouseCard card = cards.FirstOrDefault(stage.CanPickHouseCard);
            cards.Remove(card);
            return card == null ? MatchHouseTurn.NoCard : Array.IndexOf(HouseCard.All.ToArray(), card);
        }

        // 지연 0.3초, 전투 5초째부터 2초 동안 끊겼다가 밀린 것이 한꺼번에 도착, 상대 게임이 1.5초 늦게 시작
        // 끊긴 판은 전투가 끝난 뒤에 한 조작이 다음 웨이브를 시작한 뒤에 도착함
        // 하우스 룰이면 모든 카드를 한 번씩 고를 때까지 여러 판을 함
        [TestCase(false, false, 0.0)]
        [TestCase(false, true, 0.0)]
        [TestCase(true, false, 1.5)]
        [TestCase(true, true, 0.0)]
        public void 조작이_늦게_와도_상대의_전투와_같다(bool houseRules, bool stall, double startLate)
        {
            random = new Random(5);
            bool ended = false;
            arrive = now => stall && ended ? double.MaxValue : stall && now + 0.3 >= 5 && now + 0.3 < 7 ? 7 : now + 0.3;
            List<HouseCard> cards = houseRules ? HouseCard.All.OrderBy(card => random.Next()).ToList() : new List<HouseCard>();
            int matches = 0;
            do
            {
                NewMatch(houseRules);
                for (wave = 1; wave <= StageController.MatchWaves && stage.Stage.IsGameOver == false; wave++)
                {
                    string label = $"{matches}판 {wave}웨이브";
                    MatchHouseTurn turn = null;
                    if (houseRules && wave > 1)
                    {
                        turn = new MatchHouseTurn { OpponentCard = TakeCard(cards), Random = (uint)random.Next() };
                        if (turn.OpponentCard != MatchHouseTurn.NoCard)
                        {
                            stage.TakeHouseCard(HouseCard.All[turn.OpponentCard], unchecked((int)turn.Random));
                            label += " " + HouseCard.All[turn.OpponentCard].Id;
                        }
                    }

                    replay.BeginWave(wave, turn);
                    replay.Advance(Frame);
                    time = double.MaxValue;
                    Deliver();
                    do
                    {
                        replay.Advance(0);
                    }
                    while (replay.IsCatchingUp);

                    Assert.AreEqual(State(stage.Stage, placement.Board), State(replay.Stage, replay.Board), label + " 시작");

                    time = -1;
                    ended = false;
                    replay.Reveal(Prepare());
                    replay.StartCombat(stage.Stage.CurrentWave);
                    Fight(startLate);
                    ended = true;

                    for (int i = 0; i < 3; i++)
                    {
                        ActRandomly();
                    }

                    // 웨이브 결과를 보여 주는 3초 안에 재생도 끝나야 함
                    for (double end = time + 3; time < end; time += Frame)
                    {
                        Deliver();
                        replay.Advance(Frame);
                    }

                    Assert.AreEqual(ResultOf(combat.LatestCombatContext), ResultOf(replay.Combat), label);
                }

                matches++;
            }
            while (cards.Count > 0 && matches < 30);

            Assert.IsEmpty(cards.Select(card => card.Id), "고르지 못한 카드");
        }
    }
}
