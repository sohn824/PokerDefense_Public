using System;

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
        // 조커 1장을 받는 데 필요한 퇴장 점수
        public const int RetirePointsPerJoker = 8;

        readonly StageDefinition definition;

        public StageContext(StageDefinition definition)
        {
            this.definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Life = definition.StartingLife;
        }

        public int Life { get; private set; }
        public int Jokers { get; private set; }

        // 다음 조커까지 모은 퇴장 점수 (0~RetirePointsPerJoker - 1)
        public int RetirePoints { get; private set; }
        public int WaveIndex { get; private set; }
        public int TotalWaves => definition.Waves.Count;

        // 난이도가 급격히 오르기 시작하는 웨이브 번호 (없으면 0)
        public int SurgeWave => definition.SurgeWave;

        // 시작 라이프 (회복할 수 있는 최대치)
        public int StartingLife => definition.StartingLife;
        public bool IsLifeFull => Life >= StartingLife;

        // 라이프 위험 기준 (CombatScreen의 Vignette 기준)
        public int DangerLife => definition.DangerLife;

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
                Jokers += IsGameOver ? 0 : bonusJokers;
            }
            else
            {
                LastLifeLost = 0;
                Jokers += CurrentWave.JokerReward + bonusJokers;
            }
            WaveIndex++;
        }

        // 하우스 룰 카드를 고르는 즉시 받는 조커를 더함
        public void AddJokers(int count)
        {
            Jokers += count;
        }

        // 하우스 룰 카드를 고르는 즉시 라이프를 회복함 (시작 라이프까지)
        public void AddLife(int count)
        {
            Life = Math.Min(StartingLife, Life + count);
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
            int gained = total / RetirePointsPerJoker;
            RetirePoints = total % RetirePointsPerJoker;
            Jokers += gained;
            return gained;
        }

        // 이어하기 - 저장해 둔 라이프·조커·웨이브 번호·퇴장 점수로 되돌림
        // 끝난 Run(라이프 0, 모든 웨이브 클리어)은 저장하지 않으므로 그런 값이 오면 예외
        public void Restore(int life, int jokers, int waveIndex, int retirePoints = 0)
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

            if (retirePoints < 0 || retirePoints >= RetirePointsPerJoker)
            {
                throw new ArgumentOutOfRangeException(nameof(retirePoints), $"퇴장 점수는 0~{RetirePointsPerJoker - 1}이어야 함: {retirePoints}");
            }

            Life = life;
            Jokers = jokers;
            RetirePoints = retirePoints;
            WaveIndex = waveIndex;
            LastLifeLost = 0;
        }
    }
}
