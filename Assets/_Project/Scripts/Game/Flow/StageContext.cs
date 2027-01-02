using System;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    /**
     * StageContext
     *
     * 한 Run의 웨이브 진행(WaveIndex)과 라이프·보유 조커 카드 수를 소유함
     * 조커는 웨이브 클리어 보상이나 퇴장 점수로 받고 손패에 넣어 씀 (넣는 동작은 RoundContext)
     * 손패와 교체 상태는 라운드마다 새로 만드는 RoundContext가 소유함
     * TotalWaves웨이브를 모두 치르고 라이프가 남으면 스테이지 클리어
     */
    public sealed class StageContext
    {
        // 조커 1장을 받는 데 필요한 퇴장 점수 (하우스 룰이 줄이기 전의 값)
        public const int RetirePointsPerJoker = 8;

        readonly StageDefinition definition;

        public StageContext(StageDefinition definition)
        {
            this.definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Life = MaxLife = definition.StartingLife;
        }

        // 지금 상태를 그대로 가진 새 객체 (상대 화면이 웨이브 시작 때로 되돌릴 때 씀)
        public StageContext Copy() => (StageContext)MemberwiseClone();

        public int Life { get; private set; }
        public int Jokers { get; private set; }

        // 지금 조커 1장을 받는 데 필요한 퇴장 점수
        public int RetireGoal { get; private set; } = RetirePointsPerJoker;

        // 다음 조커까지 모은 퇴장 점수 (0~RetireGoal - 1)
        public int RetirePoints { get; private set; }
        public int WaveIndex { get; private set; }
        public int TotalWaves => definition.Waves.Count;

        // 난이도가 급격히 오르기 시작하는 웨이브 번호 (없으면 0)
        public int SurgeWave => definition.SurgeWave;

        public int StartingLife => definition.StartingLife;

        // 회복할 수 있는 최대 라이프 (시작 라이프에서 하우스 룰 페널티만큼 줄어듦)
        public int MaxLife { get; private set; }
        public bool IsLifeFull => Life >= MaxLife;

        // 라이프 위험 기준 (CombatScreen의 Vignette 기준)
        public int DangerLife => definition.DangerLife;

        // 직전까지 연속으로 클리어한 웨이브 수 (시간 초과면 0으로 돌아감)
        public int ClearStreak { get; private set; }

        // 직전 웨이브가 시간 초과였는지
        public bool LostLastWave => WaveIndex > 0 && ClearStreak == 0;

        // 이번 웨이브에 유닛을 퇴장시켰는지 (전투 결과를 반영하면 지움)
        public bool HasRetired { get; private set; }

        // 마지막으로 확정한 손패와, 같은 계열로 이어서 확정한 횟수
        public HandCategory? LastHand { get; private set; }
        public int HandStreak { get; private set; }

        // 빌드 더 팟으로 쌓인 공격력
        public float PotPower { get; private set; }

        // 앤티로 쌓인 일반 등급 유닛 공격력
        public float AntePower { get; private set; }

        // 리엔트리로 이미 한 번 이어 갔는지
        public bool HasReEntered { get; private set; }

        // 마지막 전투 결과로 깎인 라이프 (클리어면 0)
        public int LastLifeLost { get; private set; }

        public bool IsGameOver => Life <= 0;
        public bool IsAllWavesCleared => WaveIndex >= TotalWaves;

        // 스테이지 클리어 - 모든 웨이브를 치르고 라이프가 남음
        // 마지막 웨이브에서 라이프가 0이 되면(보스를 놓친 경우 포함) 모든 웨이브를 치렀어도 패배
        public bool IsCleared => IsAllWavesCleared && IsGameOver == false;
        public WaveDefinition CurrentWave => IsAllWavesCleared ? null : definition.Waves[WaveIndex];

        // 시간 초과면 라이프를 깎고, 클리어면 조커 보상을 줌 (어느 쪽이든 다음 웨이브로 넘어감)
        // 깎는 라이프 - lifeDamage(CombatContext.LifeDamage)만큼 (상한 없음), 보스가 하나라도 남으면 남은 라이프 전부 (패배)
        // bonusJokers - 하우스 룰로 더 받는 조커 (클리어면 웨이브 보상에 얹고, 시간 초과면 라이프가 남았을 때만 받음)
        public void ApplyResult(CombatOutcome outcome, int lifeDamage, int unresolvedBosses, int bonusJokers = 0)
        {
            if (outcome == CombatOutcome.InProgress || IsGameOver || IsAllWavesCleared)
            {
                throw new InvalidOperationException("종료된 전투의 결과만 한 번 적용할 수 있습니다");
            }
            if (lifeDamage < 0 || unresolvedBosses < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lifeDamage));
            }
            if (outcome == CombatOutcome.TimedOut)
            {
                LastLifeLost = unresolvedBosses > 0 ? Life : Math.Min(lifeDamage, Life);
                Life -= LastLifeLost;
                ClearStreak = 0;
                Jokers += IsGameOver ? 0 : bonusJokers;
            }
            else
            {
                LastLifeLost = 0;
                ClearStreak++;
                Jokers += CurrentWave.JokerReward + bonusJokers;
            }
            HasRetired = false;
            WaveIndex++;
        }

        // 하우스 룰 - 웨이브 결과에 따라 앤티, 빌드 더 팟, 콤프의 퇴장 점수를 쌓고, 졌으면 리엔트리로 이어 감 (ApplyResult 바로 뒤에 부름, 이어 갔으면 true)
        // rule - 고른 카드의 합산 값 (없으면 null)
        public bool ApplyHouseResult(HouseRule rule, CombatOutcome outcome, int bonusJokers)
        {
            // 앤티는 웨이브를 막지 못해도 쌓임
            if (rule != null && LastHand.HasValue && rule.IsCommonHand(LastHand.Value))
            {
                AntePower += rule.Sum(HouseStat.AntePower);
            }

            if (outcome == CombatOutcome.Cleared && rule != null)
            {
                PotPower += rule.Sum(HouseStat.PotPower);

                // ApplyResult가 웨이브를 넘겼으므로 방금 치른 웨이브는 바로 앞 웨이브
                if (definition.Waves[WaveIndex - 1].HasBoss)
                {
                    AddRetirePoints((int)Math.Round(rule.Sum(HouseStat.BossRetire)));
                }
            }

            return TryReEnter(rule?.ReEntryLife ?? 0, bonusJokers);
        }

        // 하우스 룰 - 방금 고른 card로 즉시 바뀌는 조커와 라이프를 반영함
        // rule - card까지 더한 합산 값
        // 랭크를 올릴 유닛 수를 반환 (올리는 일은 보드를 가진 쪽이 함)
        public int ApplyHouseCard(HouseRule rule, HouseCard card)
        {
            int amount = (int)Math.Round(HouseRule.ValueOf(rule, card));
            if (card.Stat == HouseStat.InstantJokers)
            {
                AddJokers(amount);
            }
            else if (card.Stat == HouseStat.InstantLife)
            {
                AddLife(amount);
            }

            if (card.PenaltyStat == HouseStat.MaxLife)
            {
                AddLife((int)Math.Round(HouseRule.PenaltyOf(rule, card)));
            }

            // 인슈어런스를 고르면 이미 줄어든 최대 라이프도 일부 돌아옴
            SetMaxLifeBonus(rule.MaxLifeBonus);
            SetRetireGoalBonus(rule.RetireGoalBonus);
            return card.Stat == HouseStat.InstantPromote ? amount : 0;
        }

        // 확정한 손패를 기록하고 직전 손패와 계열이 같으면 연속 횟수를 늘림
        public void RecordHand(HandCategory hand)
        {
            HandStreak = LastHand.HasValue && HouseRule.SharesFamily(LastHand.Value, hand) ? HandStreak + 1 : 0;
            LastHand = hand;
        }

        public void MarkRetired()
        {
            HasRetired = true;
        }

        // 하우스 룰 카드를 고르는 즉시 받는 조커를 더함
        public void AddJokers(int count)
        {
            Jokers += count;
        }

        // 리엔트리 - 진 판을 라이프 life로 한 번만 이어 감 (이어 갔으면 true)
        // 마지막 웨이브에서 지면 이어 갈 웨이브가 없으므로 쓰지 않음
        // lossJokers - 시간 초과로 받을 조커 (ApplyResult는 진 판에 주지 않으므로 이어 갈 때 줌)
        public bool TryReEnter(int life, int lossJokers = 0)
        {
            if (life <= 0 || HasReEntered || IsGameOver == false || IsAllWavesCleared)
            {
                return false;
            }

            Life = Math.Min(MaxLife, life);
            HasReEntered = true;
            Jokers += lossJokers;
            return true;
        }

        // 하우스 룰 카드를 고르는 즉시 라이프를 더하거나 뺌 (최대 라이프까지)
        public void AddLife(int count)
        {
            Life = Math.Min(MaxLife, Life + count);
        }

        // 최대 라이프를 시작 라이프에 bonus를 더한 값으로 정함 (1 이상, 넘치는 라이프는 버림)
        public void SetMaxLifeBonus(int bonus)
        {
            MaxLife = Math.Max(1, StartingLife + bonus);
            Life = Math.Min(MaxLife, Life);
        }

        // 조커 1장에 필요한 퇴장 점수를 기본값에 bonus를 더한 값으로 정함 (이미 모은 점수가 넘으면 바로 조커를 받음)
        public void SetRetireGoalBonus(int bonus)
        {
            RetireGoal = RetirePointsPerJoker + bonus;
            AddRetirePoints(0);
        }

        public bool TryUseJoker()
        {
            if (Jokers <= 0)
                return false;
            Jokers--;
            return true;
        }

        // 퇴장 점수를 더하고, 다 모을 때마다 조커를 1장 받음 (남은 점수는 이월)
        // 받은 조커 수를 반환
        public int AddRetirePoints(int points)
        {
            if (points < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(points), $"퇴장 점수는 0 이상이어야 함: {points}");
            }

            int total = RetirePoints + points;
            int gained = total / RetireGoal;
            RetirePoints = total % RetireGoal;
            Jokers += gained;
            return gained;
        }

        // 이어하기 - 저장해 둔 라이프·조커·웨이브 번호·퇴장 점수로 되돌림
        // 최대 라이프와 퇴장 점수 기준은 먼저 SetMaxLifeBonus와 SetRetireGoalBonus로 정해 두어야 함 (넘치는 라이프는 버림)
        // 끝난 Run(라이프 0, 모든 웨이브 클리어)은 저장하지 않으므로 그런 값이 오면 예외
        public void Restore(int life, int jokers, int waveIndex, int retirePoints = 0, int clearStreak = 0, bool hasReEntered = false)
        {
            if (life <= 0 || life > definition.StartingLife)
            {
                throw new ArgumentOutOfRangeException(nameof(life), $"라이프는 1~{definition.StartingLife}이어야 함: {life}");
            }
            if (jokers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(jokers), $"조커는 0장 이상이어야 함: {jokers}");
            }
            if (waveIndex < 0 || waveIndex >= TotalWaves)
            {
                throw new ArgumentOutOfRangeException(nameof(waveIndex), $"웨이브 번호는 0~{TotalWaves - 1}이어야 함: {waveIndex}");
            }

            if (retirePoints < 0 || retirePoints >= RetireGoal)
            {
                throw new ArgumentOutOfRangeException(nameof(retirePoints), $"퇴장 점수는 0~{RetireGoal - 1}이어야 함: {retirePoints}");
            }

            if (clearStreak < 0 || clearStreak > waveIndex)
            {
                throw new ArgumentOutOfRangeException(nameof(clearStreak), $"연속 클리어는 0~{waveIndex}이어야 함: {clearStreak}");
            }

            Life = Math.Min(MaxLife, life);
            Jokers = jokers;
            ClearStreak = clearStreak;
            HasReEntered = hasReEntered;
            RetirePoints = retirePoints;
            WaveIndex = waveIndex;
            LastLifeLost = 0;
        }

        // 이어하기 - 하우스 룰 조건이 보는 기록을 되돌림
        public void RestoreHouseProgress(bool hasRetired, HandCategory? lastHand, int handStreak, float potPower, float antePower)
        {
            if (handStreak < 0 || potPower < 0f || antePower < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(handStreak), $"하우스 룰 기록은 0 이상이어야 함: {handStreak}, {potPower}, {antePower}");
            }

            HasRetired = hasRetired;
            LastHand = lastHand;
            HandStreak = handStreak;
            PotPower = potPower;
            AntePower = antePower;
        }
    }
}
