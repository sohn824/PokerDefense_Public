using System;
using System.Collections.Generic;
using PokerDefense.Poker;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * GameFlowController
     *
     * 라운드 루프 제어
     * 손패 교체 -> 유닛 배치 -> 전투 -> 라운드 결과 화면 -> 다음 라운드 (게임 오버나 마지막 웨이브 클리어면 Run 종료)
     *
     * 이 클래스는 단계 사이를 잇기만 함
     * - 라운드 시작 (RoundController.StartRound 호출)
     * - 전투가 끝나면 RoundSettled로 라운드 결과 화면을 띄우고, DismissBreak가 올 때까지 다음 라운드를 보류
     * - 하우스 룰 카드를 고를 웨이브면 HousePickRequested로 선택 창을 띄우고, PickHouseCard가 올 때까지 다음 라운드를 보류
     * DismissBreak는 라운드 결과 화면이 닫혔다고 UI가 알릴 때 부르는 메서드
     * 각 단계 안의 플레이어 입력은 RoundController·PlacementController·CombatController가 맡음
     */
    public sealed class GameFlowController : MonoBehaviour
    {
        // 전투 한 판을 마친 직후의 요약 (라운드 결과 화면이 사용)
        public readonly struct RoundSummary
        {
            public RoundSummary(int wave, int lifeLost, int nextAct, CombatContext combat, int surgeWave = 0, bool reEntered = false)
            {
                Wave = wave;
                SurgeWave = surgeWave;
                Cleared = combat.Outcome == CombatOutcome.Cleared;
                EnemiesLeft = combat.UnresolvedEnemies;
                LifeLost = lifeLost;
                JokerGained = Cleared ? combat.JokerReward : combat.LossJokers;
                NextAct = nextAct;
                ReEntered = reEntered;
                BossLeft = combat.UnresolvedBosses;
                Unresolved = combat.CollectUnresolved();
                Damage = combat.CollectDamage();
                TotalDamage = combat.TotalDamage;
                TimeLimit = combat.TimeLimit;
                Elapsed = Mathf.Min(combat.ElapsedTime, TimeLimit);

                // 분모는 남은 적의 최대 체력 합계 (아직 안 나온 적은 체력이 가득 찬 것으로 셈)
                float hp = 0f, max = 0f, bossHp = 0f, bossMax = 0f;
                foreach (var enemy in combat.Enemies)
                {
                    hp += enemy.Hp;
                    max += enemy.MaxHp;
                    if (enemy.Definition.Type == EnemyType.Boss)
                    {
                        bossHp += enemy.Hp;
                        bossMax += enemy.MaxHp;
                    }
                }
                foreach (var spawn in combat.PendingEnemies())
                {
                    hp += spawn.hp;
                    max += spawn.hp;
                    if (spawn.enemy.Type == EnemyType.Boss)
                    {
                        bossHp += spawn.hp;
                        bossMax += spawn.hp;
                    }
                }
                RemainingHp = hp;
                RemainingMaxHp = max;
                BossRatio = bossMax > 0f ? bossHp / bossMax : (float?)null;
            }

            public float TotalDamage { get; }
            public float TimeLimit { get; }
            public float Elapsed { get; }
            public float RemainingHp { get; }
            public float RemainingMaxHp { get; }
            public float? BossRatio { get; }
            public int Wave { get; }
            public bool Cleared { get; }
            public int EnemiesLeft { get; }
            public int LifeLost { get; }
            public int JokerGained { get; }

            // 지고 리엔트리로 이어 가는지
            public bool ReEntered { get; }

            // 다음 라운드가 새 Act를 여는 경우 그 번호(2~5), 아니면 0
            // (Act = 10웨이브씩 나눈 구간, 각 Act는 보스 웨이브로 끝남, 예고는 Act 5까지)
            public int NextAct { get; }

            // 난이도가 급격히 오르기 시작하는 웨이브 번호 (StageContext.SurgeWave, 없으면 0)
            public int SurgeWave { get; }

            // 다음 라운드부터 난이도가 급격히 오르는지 (SurgeWave 바로 앞 웨이브)
            public bool SurgeAhead => SurgeWave > 0 && Wave + 1 == SurgeWave;

            // 이번 웨이브에서 처리하지 못한 보스 수 (아직 나오지 않은 보스 포함)
            public int BossLeft { get; }

            // 처리하지 못한 적을 종류별로 센 스냅샷 (필드에 남은 적 + 아직 나오지 않은 적)
            // 전투가 끝난 순간에 만든 값이라 이후에 바뀌지 않음
            public IReadOnlyList<CombatContext.UnresolvedCount> Unresolved { get; }

            // 전투가 끝난 순간 보드에 있던 유닛이 넣은 피해 (같은 유닛·랭크끼리 합침, 큰 순서, 딜미터용)
            public IReadOnlyList<CombatContext.UnitDamage> Damage { get; }
        }

        [SerializeField] RoundController round;
        [SerializeField] CombatController combat;
        [SerializeField] StageController stage;
        // 이어하기 저장·복원 (없으면 이어하기 없이 늘 새 Run으로 시작)
        [SerializeField] RunSaver saver;

        // 라운드가 새로 열리거나 루프가 멈췄을 때 발생하는 이벤트
        public event Action FlowChanged;

        // 전투 한 판을 마쳐 라운드 결과 화면을 띄워야 할 때 발생 (DismissBreak 전까지 다음 단계로 안 넘어감)
        public event Action<RoundSummary> RoundSettled;

        // 하우스 룰 카드를 골라야 할 때 발생 (PickHouseCard 전까지 다음 라운드를 시작하지 않음)
        public event Action HousePickRequested;

        // 하우스 룰 카드를 고른 직후, 다음 라운드를 시작하기 전에 발생 (대전 제외, RunJournal이 기록함)
        public event Action<HouseCard> HouseCardPicked;

        // 하우스 룰 카드를 고르길 기다리는 중인지
        public bool IsWaitingForHousePick { get; private set; }

        // 지금까지 시작한 라운드 수
        // StageContext.WaveIndex(0부터)와 따로 세지만 라운드 진행 중에는 항상 WaveIndex + 1과 같음
        public int RoundNumber { get; private set; }

        // 게임 오버나 마지막 웨이브 클리어로 루프가 멈췄는지
        public bool IsFinished { get; private set; }

        // 직전 전투의 요약 스냅샷 (라운드 결과 화면·직전 전투 회고(RoundRecap)·최종 결과 화면이 공유)
        // 다음 전투가 끝날 때 교체됨, 첫 전투 전에는 null
        public RoundSummary? LastRound { get; private set; }
        public RunStats.DamageTotal[] RankedDamage() => stage.Stats.RankedDamage();
        public float? RemainingBossRatio => LastRound?.BossRatio;

        // 루프가 멈춘 시점까지 걸린 시간 (최종 결과 화면이 사용)
        public float ElapsedSeconds { get; private set; }

        // 이어하기로 저장한 Run을 되돌려 시작했는지 (RunJournal이 기록 구분에 씀)
        public bool IsResumed { get; private set; }

        // 지금까지 걸린 시간 (Run이 끝났으면 ElapsedSeconds, 이어하기 저장용)
        public float CurrentElapsedSeconds => IsFinished ? ElapsedSeconds : elapsed;

        // 이번 Run에 걸린 실제 시간 (배속과 관계없고 일시정지 중에는 세지 않음)
        float elapsed;

        // 라운드 결과 화면이 닫히길(DismissBreak) 기다리는 중인지
        public bool IsWaitingForBreak => waitingForBreak;

        bool waitingForBreak;
        // DismissBreak가 불릴 때 실행할 작업 (지금은 항상 AdvanceRound)
        Action afterBreak;

        void Awake()
        {
            // 전투 종료를 구독해 라운드 루프 처리, 족보 판정 결과는 Run 통계에 기록
            combat.CombatFinished += OnCombatFinished;
            round.Evaluated += OnEvaluated;
#if UNITY_EDITOR
            // 밸런스 시뮬레이터는 Game 씬을 부르기 전에 이 값을 켬
            // 씬이 뜰 때부터 시뮬레이션 판으로 표시해 첫 프레임부터 저장 파일·안내 진행을 건드리지 않게 함
            IsSimulated = UnityEditor.SessionState.GetBool(SimulationActiveKey, false);
#endif
        }

        // 앱이 백그라운드에서 돌아온 첫 프레임처럼 큰 프레임은 maximumDeltaTime까지만 셈
        void Update()
        {
            if (IsFinished || GameSession.IsPaused)
            {
                return;
            }

            elapsed += Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
        }

        void OnEvaluated(HandResult result)
        {
            stage.Stats.RecordHand(result.Category);
        }

        void Start()
        {
            // 이어하기를 골랐고 저장을 복원했으면 새 라운드를 열지 않음
            if (saver != null && saver.TryResume())
            {
                return;
            }

            // 대전은 서버가 준 카드로 시작함 (씬을 여는 사이에 대전이 끝났으면 Wave가 없고, 결과 화면이 뜸)
            if (GameSession.IsMatch)
            {
                StartMatchRound(MatchSession.Client.Wave?.Deal);
                return;
            }

            // 첫 라운드도 GameFlowController가 제어함
            // (라운드 루프의 책임을 GameFlowController 한 곳에 모으기 위함)
            StartNextRound();
        }

        // 이어하기 - 라운드 번호와 걸린 시간을 되돌림 (호출부는 RunSaver)
        public void RestoreProgress(int roundNumber, float elapsedSeconds, bool usedDevSkip)
        {
            if (roundNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(roundNumber), $"라운드 번호는 1 이상이어야 함: {roundNumber}");
            }

            RoundNumber = roundNumber;
            IsResumed = true;
            elapsed = Mathf.Max(0f, elapsedSeconds);
#if UNITY_EDITOR
            UsedDevSkip = usedDevSkip;
#endif
            FlowChanged?.Invoke();
        }

        // 이어하기 - 라운드 결과 화면을 띄운 채 저장된 Run을 다음 손패부터 이어 감 (결과는 이미 반영됨)
        public void ContinueAfterRestoredBreak()
        {
            AdvanceRound();
        }

        void OnCombatFinished(CombatOutcome outcome, int unresolved)
        {
            // 스냅샷은 게임이 끝났든 아니든 항상 남김 (최종 결과 화면도 이 값을 씀)
            RoundSummary summary = BuildSummary();
            LastRound = summary;
            combat.LatestCombatContext.RecordRunDamage(stage.Stats);

            // 대전은 다음 웨이브와 끝을 서버가 정하므로, 라운드 결과 화면을 닫아도 넘어가지 않고 StartMatchRound를 기다림
            if (GameSession.IsMatch)
            {
                waitingForBreak = true;
                RoundSettled?.Invoke(summary);
                return;
            }

            // 게임이 끝났으면 라운드 결과 화면 없이 최종 결과 화면으로 바로 넘김
            if (ShouldStop())
            {
                AdvanceRound();
                return;
            }

            // 라운드 결과 화면을 띄우고, 닫힐 때 라운드 루프를 이어 감 (전이는 DismissBreak 한 번으로만)
            afterBreak = () => AdvanceRound();
            waitingForBreak = true;
            RoundSettled?.Invoke(summary);
        }

        RoundSummary BuildSummary()
        {
            // 11·21·31·41라운드가 각각 Act 2~5의 시작
            int next = RoundNumber + 1;
            int nextAct = next == 11 || next == 21 || next == 31 || next == 41 ? next / 10 + 1 : 0;

            return new RoundSummary(RoundNumber, stage.Stage.LastLifeLost, nextAct, combat.LatestCombatContext, stage.Stage.SurgeWave,
                stage.HasJustReEntered);
        }

        // DismissBreak - 라운드 결과 화면이 닫혔다는 신호, 대기를 풀고 다음 라운드로 넘김
        // RoundBreakScreen이 자동 타이머 또는 탭으로 호출 (대기 중이 아니면 무시)
        public void DismissBreak()
        {
            if (waitingForBreak == false)
            {
                return;
            }

            waitingForBreak = false;
            Action next = afterBreak;
            afterBreak = null;
            next?.Invoke();
        }

        /**
         * 전투 결과 하나를 라운드 루프에 반영함 (StageContext에는 이미 반영된 뒤)
         * 실전 전투(OnCombatFinished)와 DevMode 웨이브 스킵이 이 판정을 공유함
         */
        void AdvanceRound()
        {
            // 게임 오버나 마지막 웨이브 클리어 시 라운드 루프를 멈춤
            if (ShouldStop())
            {
                IsFinished = true;
                ElapsedSeconds = elapsed;
                FlowChanged?.Invoke();
                return;
            }

            if (stage.House != null && stage.House.NeedsPick(RoundNumber + 1))
            {
                IsWaitingForHousePick = true;
                HousePickRequested?.Invoke();
                return;
            }

            StartNextRound();
        }

        // 대전 - 서버가 보낸 후보에서 고를 차례를 알림 (호출부는 MatchDirector)
        // 카드는 두 사람이 다 고른 뒤 서버가 공개할 때 받고, 바로 StartMatchRound로 이어짐
        public void BeginMatchPick()
        {
            IsWaitingForHousePick = true;
            HousePickRequested?.Invoke();
        }

        // 하우스 룰 후보 중 index번째를 고르고 다음 라운드로 넘김 (고르는 중이 아니면 무시)
        public void PickHouseCard(int index)
        {
            if (IsWaitingForHousePick == false)
            {
                return;
            }

            stage.PickHouseCard(index);
            IsWaitingForHousePick = false;
            HouseCardPicked?.Invoke(stage.House.Picks[stage.House.Picks.Count - 1]);
            AdvanceRound();
        }

        // 게임 오버나 마지막 웨이브 클리어면 루프를 멈춤
        bool ShouldStop()
        {
            StageContext context = stage.Stage;
            return context.IsGameOver || context.IsAllWavesCleared;
        }

        // 대전 - 서버가 준 카드 10장으로 다음 라운드를 엶 (호출부는 MatchDirector, 첫 라운드는 Start)
        public void StartMatchRound(IReadOnlyList<Card> deal)
        {
            waitingForBreak = false;
            IsWaitingForHousePick = false;
            round.SetNextDeckTop(deal);
            StartNextRound();
        }

        void StartNextRound()
        {
            RoundNumber++;
            round.StartRound();
            FlowChanged?.Invoke();
        }

#if UNITY_EDITOR
        // 전투 중이거나 이미 끝난 Run이면 스킵 불가
        public bool CanDevSkip => combat.IsFighting == false && IsFinished == false;

        // 이번 Run에 웨이브 스킵을 한 번이라도 썼는지 (결과 전송에서 제외하는 데 사용)
        public bool UsedDevSkip { get; private set; }

        // 밸런스 시뮬레이터가 판을 돌리는 동안 켜 두는 SessionState 키
        public const string SimulationActiveKey = "PokerDefense.BalanceSim.Active";

        // 자동 플레이 시뮬레이션이 돌리는 Run인지 (결과 전송·플레이 기록·이어하기 저장·안내 진행에서 제외하는 데 사용)
        public bool IsSimulated { get; private set; }

        // 이번 Run을 시뮬레이션 Run으로 표시 (개발 전용)
        public void MarkSimulated() => IsSimulated = true;

        // 전투 없이 지금 웨이브를 클리어한 것으로 치고 다음 라운드로 넘김 (개발 전용)
        public void DevSkipWave()
        {
            if (CanDevSkip == false || stage.Stage.IsAllWavesCleared)
            {
                return;
            }

            UsedDevSkip = true;
            // 하우스 룰 카드를 고르는 중이면 첫 후보를 고르고 넘어감
            PickHouseCard(0);
            stage.ApplyCombatResult(CombatOutcome.Cleared, 0, 0);
            AdvanceRound();
        }

        // targetWaveIndex에 닿을 때까지 DevSkipWave를 반복 (개발 전용)
        public void DevJumpToWave(int targetWaveIndex)
        {
            while (CanDevSkip && stage.Stage.WaveIndex < targetWaveIndex && stage.Stage.IsAllWavesCleared == false)
            {
                DevSkipWave();
            }
        }
#endif // UNITY_EDITOR
    }
}
