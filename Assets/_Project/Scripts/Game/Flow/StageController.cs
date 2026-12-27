using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * StageController
     *
     * StageContext와 RunStats를 씬에서 들고 있음
     * 조커 사용과 전투 결과 반영은 여기를 거치고, 상태가 바뀌면 Changed 이벤트를 발생시켜 구독자에게 알림
     */
    public sealed class StageController : MonoBehaviour
    {
        // 튜토리얼 판의 웨이브 수와 시작 라이프 (지는 일이 없게 넉넉히 줌)
        public const int TutorialWaves = 6;
        public const int TutorialLife = 99;

        // 대전 판의 웨이브 수와 시작 라이프 (서버의 MatchRules.h와 같은 값이어야 함)
        public const int MatchWaves = 15;
        public const int MatchLife = 20;

        // 대전 판의 웨이브마다 적 체력에 더 곱하는 배율 (MatchBalanceSim으로 정함)
        // 그대로 두면 둘 다 라이프를 잃지 않아 전투 시간으로 승부가 나는 판이 많음
        // 보스를 놓치면 라이프를 모두 잃으므로 5, 10, 15웨이브는 조금만 올림
        // 11웨이브는 적이 93마리로 많아 그대로 둠
        public static readonly float[] MatchHpScales = { 1f, 1.2f, 1.4f, 1.6f, 1.4f, 2f, 2f, 2.2f, 2.5f, 1.2f, 1f, 2.5f, 2.5f, 2.8f, 1.4f };

        [SerializeField] StageDefinition definition;

        [Tooltip("하우스 룰 카드가 유닛의 족보 계열을 찾을 때 씀")]
        [SerializeField] HandUnitTable unitTable;

        // 라이프·조커 수·퇴장 점수가 바뀌면 알림 (ActionBarController·RoundScreen·RunSaver가 구독)
        public event Action Changed;

        StageContext stage;

        /**
         * 하나의 게임 Run의 StageContext (외부 컴포넌트에서 처음 접근할 때 생성)
         *
         * 다른 컴포넌트가 자기 Awake에서 Stage를 읽을 수 있는데,
         * 컴포넌트 간 Awake 호출 순서는 보장되지 않음
         * 그래서 StageController.Awake에서 미리 만들지 않고 처음 접근하는 쪽에서 만들게 함
         * 튜토리얼 판이면 앞 TutorialWaves웨이브만 라이프 TutorialLife로, 대전 판이면 앞 MatchWaves웨이브만 라이프 MatchLife로 진행함
         */
        public StageContext Stage => stage ?? (stage = new StageContext(
            GameSession.IsTutorial ? StageDefinition.CreateShort(definition, TutorialWaves, TutorialLife)
            : GameSession.IsMatch ? StageDefinition.CreateShort(definition, MatchWaves, MatchLife, MatchHpScales) : definition));

        HouseRun house;

        // 하우스 룰 판의 카드 상태 (처음 접근할 때 새 시드로 만듦, 클래식·튜토리얼은 null)
        public HouseRun House => GameSession.IsHouseRules == false ? null
            : house ?? (house = new HouseRun(new System.Random().Next(1, int.MaxValue), unitTable));

        // 딜러스 초이스가 랭크를 올릴 보드 (PlacementController가 Awake에서 넣음)
        public GridBoard Board { get; set; }

        bool HasPromotable => Board != null && Board.PromotableSlots().Count > 0;

        // 보드 유닛의 랭크를 올리는 카드를 골랐을 때 발생 (인자: 올릴 유닛 수, 유닛을 정할 시드, 구독 - PlacementController)
        public event Action<int, int> PromotionPicked;

        // 다음에 고를 하우스 룰 후보 3장 (선택 창과 시뮬레이터가 읽음)
        public HouseCard[] HouseOffer() => House.Offer(Stage.Life, Stage.MaxLife, HasPromotable);

        // 대전 - 서버가 보낸 후보 card를 지금 고를 수 있는지
        public bool CanPickHouseCard(HouseCard card) => HouseCard.CanPick(card, House.Rule, Stage.Life, Stage.MaxLife, HasPromotable);

        // 대전 - 서버가 공개한 내 카드를 받음 (호출부는 MatchDirector)
        // seed - 랭크를 올릴 유닛을 정하는 시드 (상대 기기에서도 같은 유닛이 되게 서버가 정함)
        public void TakeHouseCard(HouseCard card, int seed)
        {
            House.Add(card);
            ApplyHouseCard(card, seed);
        }

        // 후보 중 index번째 하우스 룰 카드를 고르고, 즉시 바뀌는 조커, 라이프, 퇴장 점수, 랭크가 있으면 반영함 (호출부는 GameFlowController)
        public void PickHouseCard(int index)
        {
            HouseCard card = House.Pick(index, Stage.Life, Stage.MaxLife, HasPromotable);

            // 이어하기로 다시 뽑을 수 없게 판 시드와 고른 횟수로 유닛을 정함
            ApplyHouseCard(card, unchecked(House.Seed * 31 + House.Picks.Count));
        }

        void ApplyHouseCard(HouseCard card, int seed)
        {
            int amount = Mathf.RoundToInt(HouseRule.ValueOf(House.Rule, card));

            if (card.Stat == HouseStat.InstantJokers)
            {
                Stage.AddJokers(amount);
            }
            else if (card.Stat == HouseStat.InstantLife)
            {
                Stage.AddLife(amount);
            }
            else if (card.Stat == HouseStat.InstantRetire)
            {
                Stage.AddRetirePoints(amount);
            }
            else if (card.Stat == HouseStat.InstantPromote)
            {
                PromotionPicked?.Invoke(amount, seed);
            }

            if (card.PenaltyStat == HouseStat.MaxLife)
            {
                Stage.AddLife(Mathf.RoundToInt(HouseRule.PenaltyOf(House.Rule, card)));
            }

            // 인슈어런스를 고르면 이미 줄어든 최대 라이프도 일부 돌아옴
            Stage.SetMaxLifeBonus(House.Rule.MaxLifeBonus);
            Stage.SetRetireGoalBonus(House.Rule.RetireGoalBonus);

            Changed?.Invoke();
        }

        // 이어하기 - 저장한 하우스 룰 카드 상태로 되돌림 (호출부는 RunSaver, 클래식이면 null)
        public void RestoreHouse(HouseRun saved)
        {
            house = saved;
        }

        // 직전 전투에서 지고 리엔트리로 이어 갔는지 (라운드 결과 화면이 읽음)
        public bool HasJustReEntered { get; private set; }

        // Run 결과 기록 (최종 결과 화면·결과 전송이 읽음)
        public RunStats Stats { get; } = new RunStats();

        // 조커 하나 사용 (남은 게 없으면 false, 호출부는 RoundController.PlaceJoker)
        public bool TryUseJoker()
        {
            if (Stage.TryUseJoker() == false)
            {
                return false;
            }

            Changed?.Invoke();
            return true;
        }

        // 튜토리얼 - 조커 단계에 조커가 없으면 1장 줌 (퇴장 점수 한 번 분량을 더하는 것과 같음)
        public void GrantTutorialJoker()
        {
            Stage.AddRetirePoints(StageContext.RetirePointsPerJoker);
            Changed?.Invoke();
        }

        // unit을 퇴장시킬 때 받는 퇴장 점수 (하우스 룰 적용)
        public int RetirePointsOf(UnitInstance unit) => House?.Rule?.RetirePointsOf(unit.RetirePoints) ?? unit.RetirePoints;

        // 퇴장한 유닛만큼 퇴장 점수를 더함 (호출부는 PlacementController)
        // 이번에 받은 조커 수를 반환
        public int RewardRetire(UnitInstance unit)
        {
            Stage.MarkRetired();
            int gained = Stage.AddRetirePoints(RetirePointsOf(unit));
            Changed?.Invoke();
            return gained;
        }

        // 이어하기 - 라이프·조커·웨이브·퇴장 점수와 결과 기록을 되돌림 (호출부는 RunSaver)
        // 값이 범위 밖이면 아무것도 바꾸지 않고 예외
        public void Restore(int life, int jokers, int waveIndex, int summons, HandCategory? bestHand, UnitInstance bestUnit, int combinations, int retirePoints,
            int clearStreak = 0, bool hasReEntered = false)
        {
            if (summons < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(summons), $"소환 수는 0 이상이어야 함: {summons}");
            }

            if (combinations < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(combinations), $"조합 수는 0 이상이어야 함: {combinations}");
            }

            Stage.SetMaxLifeBonus(house?.Rule?.MaxLifeBonus ?? 0);
            Stage.SetRetireGoalBonus(house?.Rule?.RetireGoalBonus ?? 0);
            Stage.Restore(life, jokers, waveIndex, retirePoints, clearStreak, hasReEntered);
            Stats.Restore(summons, bestHand, bestUnit, combinations);
            Changed?.Invoke();
        }

        // 대전 - 조커, 퇴장 점수, 손패 기록을 이번 웨이브를 시작할 때로 되돌림 (호출부는 MatchDirector)
        public void RewindWave(int jokers, int retirePoints, HandCategory? lastHand, int handStreak)
        {
            Stage.Restore(Stage.Life, jokers, Stage.WaveIndex, retirePoints, Stage.ClearStreak);
            Stage.RestoreHouseProgress(false, lastHand, handStreak, Stage.PotPower);
            Changed?.Invoke();
        }

        public void ApplyCombatResult(CombatOutcome outcome, int lifeDamage, int unresolvedBosses, int bonusJokers = 0)
        {
            Stage.ApplyResult(outcome, lifeDamage, unresolvedBosses, bonusJokers);

            if (outcome == CombatOutcome.Cleared)
            {
                Stage.AddPotPower(House?.Rule?.Sum(HouseStat.PotPower) ?? 0f);
            }

            HasJustReEntered = Stage.TryReEnter(House?.Rule?.ReEntryLife ?? 0, bonusJokers);
            Changed?.Invoke();
        }
    }
}
